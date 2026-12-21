using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Drives a running SSMS (2012-2022, WinForms connect dialog) so the query tab that was just opened
    /// is switched to the wanted server/login: Query > Connection > Change Connection..., fill the
    /// "Connect to Database Engine" dialog, Connect, then run the tab's USE statement.
    /// The menus are reached through UI Automation (English names); the connect dialog is driven through
    /// plain window handles because its accessibility tree is empty until something has queried it.
    /// Every step has a timeout; any failure returns false.
    /// </summary>
    internal static class SsmsAutomation
    {
        private const int WM_SETTEXT = 0x000C, WM_GETTEXT = 0x000D, WM_GETTEXTLENGTH = 0x000E, WM_COMMAND = 0x0111;
        private const int BM_CLICK = 0x00F5, CB_SETCURSEL = 0x014E, CB_FINDSTRINGEXACT = 0x0158, CBN_SELCHANGE = 1;
        private const string DialogTitle = "Connect to Database Engine";

        private delegate bool EnumProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageStr(IntPtr h, int m, IntPtr w, string l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageSb(IntPtr h, int m, IntPtr w, StringBuilder l);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessagePtr(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")]
        private static extern bool PostMessagePtr(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);

        /// <summary>Switches the active query tab (the one whose title contains fileName) to the given connection.</summary>
        public static bool ConnectActiveQueryWindow(string fileName, string server, string user, string password, bool runUse)
        {
            _loggedWindows = false;
            try
            {
                Log("start: tab '" + fileName + "', server " + server + ", user '" + user + "'");
                var main = WaitMainWindow(fileName, 8000);
                if (main == null) { Log("FAILED: SSMS window with the new tab not found"); return false; }
                int pid = main.Current.ProcessId;
                Thread.Sleep(200);

                if (!InvokeMenu(main, "Query", "Connection", "Change Connection...")) { Log("FAILED: menu Query > Connection > Change Connection... not found"); return false; }

                IntPtr hDlg = IntPtr.Zero;
                var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 8000 && (hDlg = FindDialog(pid)) == IntPtr.Zero) Thread.Sleep(50);
                if (hDlg == IntPtr.Zero) { Log("FAILED: Connect dialog did not appear"); return false; }
                Log("dialog found after " + wait.ElapsedMilliseconds + " ms");
                Thread.Sleep(100);   // the window exists before its controls do (fill below retries anyway)

                bool filled = false;
                var fill = Stopwatch.StartNew();
                while (fill.ElapsedMilliseconds < 8000 && !filled)
                {
                    try { filled = FillDialog(hDlg, server, user, password, true); }
                    catch (Exception ex) { Log("fill attempt error: " + ex.GetType().Name); }
                    if (!filled) Thread.Sleep(150);
                }
                if (!filled) { Log("FAILED: could not fill the Connect dialog"); return false; }
                Log("dialog filled, Connect clicked");

                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 25000 && IsWindow(hDlg) && IsWindowVisible(hDlg)) { DismissAddinPopups(pid); Thread.Sleep(100); }
                if (IsWindow(hDlg) && IsWindowVisible(hDlg)) { Log("FAILED: dialog still open after 25s (connect failed or needs the user)"); return false; }

                if (runUse)
                {
                    // Execute is greyed out while SSMS is still finishing the connection: retry until it is enabled.
                    bool ran = false;
                    var ex2 = Stopwatch.StartNew();
                    while (!ran && ex2.ElapsedMilliseconds < 6000)
                    {
                        try { ran = InvokeMenu(main, "Query", "Execute"); }   // runs the tab's "USE [database]" so the database is selected
                        catch (Exception) { }
                        if (!ran) { DismissAddinPopups(pid); Thread.Sleep(150); }
                    }
                    Log(ran ? "USE executed" : "could not run Query > Execute");
                }
                Log("done");
                return true;
            }
            catch (Exception ex)
            {
                Log("FAILED: " + ex.GetType().Name + " " + ex.Message);
                return false;
            }
        }

        /// <summary>Window handle of SSMS's visible "Connect to Database Engine" dialog, or Zero.</summary>
        internal static IntPtr FindDialog(int pid)
        {
            IntPtr found = IntPtr.Zero;
            EnumProc cb = (h, l) =>
            {
                uint p; GetWindowThreadProcessId(h, out p);
                if (p == (uint)pid && IsWindowVisible(h) && WindowText(h) == DialogTitle) { found = h; return false; }
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        /// <summary>Fills the Connect to Database Engine dialog. Optionally clicks Connect.</summary>
        internal static bool FillDialog(IntPtr hDlg, string server, string user, string password, bool clickConnect)
        {
            var kids = ChildWindows(hDlg);

            // Top to bottom: Server type, Server name, Authentication, Login
            var combos = kids.Where(k => k.Visible && k.Class.IndexOf("COMBOBOX", StringComparison.OrdinalIgnoreCase) >= 0)
                             .OrderBy(k => k.Top).ThenBy(k => k.Left).ToList();
            var pwd = kids.FirstOrDefault(k => k.Visible && k.Class.StartsWith("WindowsForms", StringComparison.Ordinal)
                                               && k.Class.IndexOf(".EDIT.", StringComparison.OrdinalIgnoreCase) >= 0);
            var connect = kids.FirstOrDefault(k => k.Class.IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0
                                                   && k.Text.Replace("&", "") == "Connect");
            if (combos.Count < 4 || pwd.H == IntPtr.Zero || connect.H == IntPtr.Zero)
            {
                Log("fill: controls not ready (child windows " + kids.Count + ", combos " + combos.Count +
                    ", password " + (pwd.H != IntPtr.Zero) + ", connect " + (connect.H != IntPtr.Zero) + ")");
                return false;
            }

            IntPtr hServer = combos[1].H, hAuth = combos[2].H, hLogin = combos[3].H, hPwd = pwd.H;
            bool windowsAuth = string.IsNullOrEmpty(user);

            if (!SelectCombo(hAuth, windowsAuth ? "Windows Authentication" : "SQL Server Authentication"))
            {
                Log("fill: authentication item not found in the combo");
                return false;
            }
            Thread.Sleep(120);

            SendMessageStr(hServer, WM_SETTEXT, IntPtr.Zero, server);
            if (!windowsAuth)
            {
                SendMessageStr(hLogin, WM_SETTEXT, IntPtr.Zero, user);
                SendMessageStr(hPwd, WM_SETTEXT, IntPtr.Zero, password ?? "");
            }

            // "Remember password" must be ticked for SQL logins (only enabled for SQL Server Authentication)
            if (!windowsAuth)
            {
                var remember = ChildWindows(hDlg).FirstOrDefault(k => k.Class.IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0
                                                                       && k.Text.Replace("&", "").StartsWith("Remember password", StringComparison.OrdinalIgnoreCase));
                if (remember.H == IntPtr.Zero) Log("fill: 'Remember password' checkbox not found");
                else
                {
                    // The WinForms check box is drawn by .NET, so BM_GETCHECK is unreliable: use its UI Automation toggle state
                    try
                    {
                        var box = AutomationElement.FromHandle(remember.H);
                        var tog = (TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern);
                        if (tog.Current.ToggleState != ToggleState.On) tog.Toggle();
                        if (tog.Current.ToggleState != ToggleState.On) Log("fill: 'Remember password' still not ticked");
                    }
                    catch (Exception ex) { Log("fill: 'Remember password' toggle failed: " + ex.GetType().Name); }
                }
            }

            // Read back what the dialog now holds (not the password)
            string gotServer = GetText(hServer), gotLogin = GetText(hLogin);
            if (!string.Equals(gotServer, server, StringComparison.Ordinal))
            {
                Log("fill: server read back as '" + gotServer + "' (wanted '" + server + "')");
                return false;
            }
            if (!windowsAuth && !string.Equals(gotLogin, user, StringComparison.Ordinal))
            {
                Log("fill: login read back as '" + gotLogin + "' (wanted '" + user + "')");
                return false;
            }

            if (clickConnect) PostMessagePtr(connect.H, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            return true;
        }

        // ── helpers ──────────────────────────────────────────────────
        private struct Kid { public IntPtr H; public string Class; public string Text; public int Top, Left; public bool Visible; }

        private static List<Kid> ChildWindows(IntPtr parent)
        {
            var list = new List<Kid>();
            EnumProc cb = (h, l) =>
            {
                var sb = new StringBuilder(256);
                GetClassName(h, sb, sb.Capacity);
                RECT r; GetWindowRect(h, out r);
                list.Add(new Kid { H = h, Class = sb.ToString(), Text = WindowText(h), Top = r.Top, Left = r.Left, Visible = IsWindowVisible(h) });
                return true;
            };
            EnumChildWindows(parent, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        private static string WindowText(IntPtr h)
        {
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        // Troubleshooting log (never contains the password): %TEMP%\DatabaseExtractUtility\SSMS\automation.log
        internal static void Log(string line)
        {
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DatabaseExtractUtility", "SSMS");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "automation.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + "\r\n");
            }
            catch { }
        }

        private static string GetText(IntPtr h)
        {
            int len = (int)SendMessagePtr(h, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
            var sb = new StringBuilder(len + 2);
            SendMessageSb(h, WM_GETTEXT, new IntPtr(sb.Capacity), sb);
            return sb.ToString();
        }

        private static bool SelectCombo(IntPtr combo, string text)
        {
            int idx = (int)SendMessageStr(combo, CB_FINDSTRINGEXACT, new IntPtr(-1), text);
            if (idx < 0) return false;
            SendMessagePtr(combo, CB_SETCURSEL, new IntPtr(idx), IntPtr.Zero);
            // WinForms only reacts to the change when the parent receives the notification
            int id = GetDlgCtrlID(combo);
            SendMessagePtr(GetParent(combo), WM_COMMAND, new IntPtr((CBN_SELCHANGE << 16) | (id & 0xFFFF)), combo);
            return true;
        }

        private static AutomationElement FindByName(AutomationElement scope, string name, ControlType type)
        {
            return scope.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(AutomationElement.ControlTypeProperty, type)));
        }

        /// <summary>
        /// A third-party SSMS add-in (dbForge SQL Complete) pops a modal "server version ... is not supported" box
        /// when connecting to a newer SQL Server. While it is open every SSMS menu stays greyed out, so click its OK.
        /// </summary>
        private static void DismissAddinPopups(int pid)
        {
            try
            {
                var wins = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                foreach (AutomationElement w in wins)
                {
                    string n = w.Current.Name ?? "";
                    if (n.IndexOf("dbForge", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var ok = FindByName(w, "OK", ControlType.Button);
                    if (ok == null) continue;
                    Log("closing add-in popup '" + n + "'");
                    ((InvokePattern)ok.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                }
            }
            catch { }

            // Win32 fallback (works for any window type): visible top-level window of SSMS titled "dbForge ..."
            try
            {
                var found = new List<IntPtr>();
                var seen = new List<string>();
                EnumProc cb = (h, l) =>
                {
                    uint p; GetWindowThreadProcessId(h, out p);
                    if (p == (uint)pid && IsWindowVisible(h))
                    {
                        string title = WindowText(h);
                        var cls = new StringBuilder(64); GetClassName(h, cls, 64);
                        seen.Add("'" + title + "' [" + cls + "]");
                        if (title.IndexOf("dbForge", StringComparison.OrdinalIgnoreCase) >= 0) found.Add(h);
                    }
                    return true;
                };
                EnumWindows(cb, IntPtr.Zero);
                GC.KeepAlive(cb);
                if (!_loggedWindows) { _loggedWindows = true; Log("visible SSMS windows while a menu is disabled: " + string.Join(", ", seen)); }
                foreach (var h in found)
                {
                    var ok = ChildWindows(h).FirstOrDefault(k => k.Class.IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0 && k.Text.Replace("&", "") == "OK");
                    Log("closing add-in popup (win32) '" + WindowText(h) + "'");
                    if (ok.H != IntPtr.Zero) PostMessagePtr(ok.H, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                    else PostMessagePtr(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch { }
        }
        private static bool _loggedWindows;

        private static AutomationElement Wait(Func<AutomationElement> find, int ms)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                try { var e = find(); if (e != null) return e; }
                catch (ElementNotAvailableException) { }
                Thread.Sleep(50);
            } while (sw.ElapsedMilliseconds < ms);
            return null;
        }

        private static AutomationElement WaitMainWindow(string fileName, int ms)
        {
            return Wait(() =>
            {
                foreach (var p in Process.GetProcessesByName("Ssms"))
                {
                    try
                    {
                        p.Refresh();
                        if (p.MainWindowHandle != IntPtr.Zero &&
                            p.MainWindowTitle.IndexOf(fileName, StringComparison.OrdinalIgnoreCase) >= 0)
                            return AutomationElement.FromHandle(p.MainWindowHandle);
                    }
                    catch { }
                }
                return null;
            }, ms);
        }

        private static bool InvokeMenu(AutomationElement main, params string[] path)
        {
            AutomationElement scope = main;
            for (int i = 0; i < path.Length; i++)
            {
                string name = path[i];
                var item = Wait(() => FindByName(scope, name, ControlType.MenuItem) ?? FindByName(main, name, ControlType.MenuItem), 3000);
                if (item == null) return false;

                if (i < path.Length - 1)
                {
                    ((ExpandCollapsePattern)item.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
                    Thread.Sleep(300);   // SSMS refreshes the enabled/disabled state of the entries only after the menu has opened
                    scope = item;
                }
                else
                {
                    // Greyed out while SSMS is still setting up the new tab (or showing an add-in pop-up). The element
                    // we hold can keep reporting its first (disabled) state, so look the item up again each time and
                    // re-open the parent menu now and then.
                    var en = Stopwatch.StartNew();
                    int lastNote = 0, lastReopen = 0;
                    while (true)
                    {
                        bool enabled = false;
                        try { enabled = item.Current.IsEnabled; } catch (ElementNotAvailableException) { }
                        if (enabled) break;
                        if (en.ElapsedMilliseconds > 45000) { Log("'" + name + "' never became enabled"); return false; }

                        DismissAddinPopups(main.Current.ProcessId);
                        if (en.ElapsedMilliseconds / 5000 > lastNote) { lastNote = (int)(en.ElapsedMilliseconds / 5000); Log("still waiting for '" + name + "' to be enabled (" + en.ElapsedMilliseconds + " ms)"); _loggedWindows = false; }

                        if (en.ElapsedMilliseconds / 1500 > lastReopen)
                        {
                            lastReopen = (int)(en.ElapsedMilliseconds / 1500);
                            try
                            {
                                var pat = (ExpandCollapsePattern)scope.GetCurrentPattern(ExpandCollapsePattern.Pattern);
                                pat.Collapse(); Thread.Sleep(150); pat.Expand(); Thread.Sleep(300);
                            }
                            catch { }
                        }
                        var again = FindByName(scope, name, ControlType.MenuItem) ?? FindByName(main, name, ControlType.MenuItem);
                        if (again != null) item = again;
                        Thread.Sleep(100);
                    }
                    ((InvokePattern)item.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                }
            }
            return true;
        }
    }
}
