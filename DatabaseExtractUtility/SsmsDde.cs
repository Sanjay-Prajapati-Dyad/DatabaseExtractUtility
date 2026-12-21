using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Minimal DDE client that talks straight to the running SSMS (its hidden "DDEMLMom" window) instead of using
    /// DdeConnect. DdeConnect broadcasts to EVERY top-level window on the desktop, and a single hung program
    /// (e.g. a stuck installer) makes that take 15 seconds per hung window - minutes in total.
    /// Sends the same "Open(file)" command Explorer sends when a .sql file is double-clicked.
    /// </summary>
    internal static class SsmsDde
    {
        private const uint WM_DDE_INITIATE = 0x3E0, WM_DDE_TERMINATE = 0x3E1, WM_DDE_ACK = 0x3E4, WM_DDE_EXECUTE = 0x3E8;
        private const uint GMEM_MOVEABLE = 2, GMEM_DDESHARE = 0x2000, PM_REMOVE = 1;

        private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        private delegate bool EnumProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASS
        {
            public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground;
            public string lpszMenuName, lpszClassName;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassW(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool PeekMessageW(out MSG m, IntPtr h, uint min, uint max, uint remove);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref MSG m);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr PackDDElParam(uint msg, UIntPtr lo, UIntPtr hi);
        [DllImport("user32.dll")] private static extern bool UnpackDDElParam(uint msg, IntPtr l, out UIntPtr lo, out UIntPtr hi);
        [DllImport("user32.dll")] private static extern bool FreeDDElParam(uint msg, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern ushort GlobalAddAtomW(string s);
        [DllImport("kernel32.dll")] private static extern ushort GlobalDeleteAtom(ushort a);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string n);

        private const string ClassName = "DatabaseExtractUtility.DdeClient";
        private static readonly WndProc _proc = OnMessage;
        private static bool _registered;

        // State of the single conversation in progress (only one runs at a time; see TryOpenFile)
        private static int _state;            // 0 waiting for initiate ack, 1 connected, 2 waiting for execute ack, 3 acked, 4 refused
        private static IntPtr _server;

        private static IntPtr OnMessage(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            if (msg == WM_DDE_ACK)
            {
                if (_state == 0) { _server = w; _state = 1; }
                else if (_state == 2)
                {
                    UIntPtr lo, hi;
                    bool ok = false;
                    if (UnpackDDElParam(WM_DDE_ACK, l, out lo, out hi))
                    {
                        ok = (lo.ToUInt64() & 0x8000) != 0;   // DDEACK.fAck
                        FreeDDElParam(WM_DDE_ACK, l);
                        if (hi != UIntPtr.Zero) GlobalFree(unchecked((IntPtr)(long)hi.ToUInt64()));
                    }
                    _state = ok ? 3 : 4;
                }
                return IntPtr.Zero;
            }
            return DefWindowProcW(h, msg, w, l);
        }

        private static List<IntPtr> FindDdeWindows()
        {
            var pids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName("Ssms")) pids.Add((uint)p.Id);
            var list = new List<IntPtr>();
            EnumProc cb = (h, l) =>
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pids.Contains(pid))
                {
                    // SSMS answers WM_DDE_INITIATE on one of its own top-level windows; ask all of them (a few dozen,
                    // all in the same process, so this is instant). Likely candidates first.
                    var sb = new StringBuilder(64); GetClassNameW(h, sb, 64);
                    string cn = sb.ToString();
                    if (cn == "DDEMLMom" || cn == "OleDdeWndClass") list.Insert(0, h); else list.Add(h);
                }
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        private static bool Pump(Func<bool> done, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                MSG m;
                while (PeekMessageW(out m, IntPtr.Zero, 0, 0, PM_REMOVE)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
                if (done()) return true;
                Thread.Sleep(10);
            }
            return done();
        }

        /// <summary>Asks a running SSMS (DDE service name e.g. "ssms.14.0") to open the file. False if none answers.</summary>
        public static bool TryOpenFile(string service, string file)
        {
            bool result = false;
            // Own thread: the DDE window needs its own message loop and must not depend on the UI thread being free.
            var t = new Thread(() => { try { result = Run(service, file); } catch (Exception ex) { SsmsAutomation.Log("DDE error: " + ex.GetType().Name); } });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            if (!t.Join(20000)) { SsmsAutomation.Log("DDE thread timed out"); return false; }
            return result;
        }

        private static bool Run(string service, string file)
        {
            var targets = FindDdeWindows();
            SsmsAutomation.Log("DDE targets: " + targets.Count);
            if (targets.Count == 0) return false;

            IntPtr inst = GetModuleHandleW(null);
            if (!_registered)
            {
                var wc = new WNDCLASS { lpfnWndProc = _proc, hInstance = inst, lpszClassName = ClassName };
                RegisterClassW(ref wc);
                _registered = true;
            }
            IntPtr me = CreateWindowExW(0, ClassName, "DDE", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            if (me == IntPtr.Zero) return false;

            ushort aApp = GlobalAddAtomW(service), aTopic = GlobalAddAtomW("system");
            try
            {
                _state = 0; _server = IntPtr.Zero;
                var sw = Stopwatch.StartNew();
                IntPtr lp = unchecked((IntPtr)(int)(((uint)aTopic << 16) | aApp));   // MAKELPARAM; atoms are >= 0xC000 so keep the sign bit
                foreach (var mom in targets)
                {
                    SendMessageW(mom, WM_DDE_INITIATE, me, lp);
                    Pump(() => _state == 1, 20);
                    if (_state == 1) break;
                }
                SsmsAutomation.Log("DDE connect took " + sw.ElapsedMilliseconds + " ms (" + (_state == 1) + ")");
                if (_state != 1) return false;

                byte[] cmd = Encoding.Unicode.GetBytes("Open(\"" + file + "\")\0");
                IntPtr hCmd = GlobalAlloc(GMEM_MOVEABLE | GMEM_DDESHARE, (UIntPtr)(uint)cmd.Length);
                IntPtr ptr = GlobalLock(hCmd);
                Marshal.Copy(cmd, 0, ptr, cmd.Length);
                GlobalUnlock(hCmd);

                _state = 2;
                sw.Restart();
                IntPtr lParam = PackDDElParam(WM_DDE_EXECUTE, UIntPtr.Zero, unchecked((UIntPtr)(ulong)(long)hCmd));
                if (!PostMessageW(_server, WM_DDE_EXECUTE, me, lParam)) { FreeDDElParam(WM_DDE_EXECUTE, lParam); GlobalFree(hCmd); return false; }
                bool acked = Pump(() => _state >= 3, 10000);
                SsmsAutomation.Log("DDE execute took " + sw.ElapsedMilliseconds + " ms (" + (_state == 3) + ")");
                PostMessageW(_server, WM_DDE_TERMINATE, me, IntPtr.Zero);
                Pump(() => false, 50);
                return acked && _state == 3;
            }
            finally
            {
                GlobalDeleteAtom(aApp); GlobalDeleteAtom(aTopic);
                DestroyWindow(me);
            }
        }
    }
}
