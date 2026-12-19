using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Minimal DDE client. Older SSMS (up to 2012-2022 builds that register a DDE "Open" verb for .sql files)
    /// opens a file in the already running instance when it receives  Open("file")  on service "ssms.NN.0".
    /// This is the same message Explorer sends when a .sql file is double-clicked.
    /// </summary>
    internal static class SsmsDde
    {
        private delegate IntPtr DdeCallback(uint type, uint fmt, IntPtr hconv, IntPtr hsz1, IntPtr hsz2,
                                            IntPtr hdata, IntPtr dw1, IntPtr dw2);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DdeInitializeW(ref uint inst, DdeCallback cb, uint cmd, uint res);
        [DllImport("user32.dll")] private static extern bool DdeUninitialize(uint inst);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DdeCreateStringHandleW(uint inst, string s, int codePage);
        [DllImport("user32.dll")] private static extern bool DdeFreeStringHandle(uint inst, IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr DdeConnect(uint inst, IntPtr service, IntPtr topic, IntPtr ctx);
        [DllImport("user32.dll")] private static extern bool DdeDisconnect(IntPtr conv);
        [DllImport("user32.dll")]
        private static extern IntPtr DdeClientTransaction(byte[] data, uint cb, IntPtr conv, IntPtr item,
                                                          uint fmt, uint type, uint timeout, out uint result);

        private const uint APPCMD_CLIENTONLY = 0x10;
        private const uint XTYP_EXECUTE = 0x4050;
        private const int  CP_WINUNICODE = 1200;

        // Kept in a field so the delegate is not garbage collected while DDEML holds it
        private static readonly DdeCallback _callback = (t, f, c, h1, h2, d, a, b) => IntPtr.Zero;

        /// <summary>Asks a running SSMS (DDE service name e.g. "ssms.14.0") to open the file. False if none answers.</summary>
        public static bool TryOpenFile(string service, string file)
        {
            uint inst = 0;
            if (DdeInitializeW(ref inst, _callback, APPCMD_CLIENTONLY, 0) != 0) return false;

            IntPtr hService = IntPtr.Zero, hTopic = IntPtr.Zero, conv = IntPtr.Zero;
            try
            {
                hService = DdeCreateStringHandleW(inst, service, CP_WINUNICODE);
                hTopic   = DdeCreateStringHandleW(inst, "system", CP_WINUNICODE);
                conv     = DdeConnect(inst, hService, hTopic, IntPtr.Zero);
                if (conv == IntPtr.Zero) return false;

                byte[] cmd = Encoding.Unicode.GetBytes("Open(\"" + file + "\")\0");
                uint result;
                IntPtr r = DdeClientTransaction(cmd, (uint)cmd.Length, conv, IntPtr.Zero, 0, XTYP_EXECUTE, 10000, out result);
                return r != IntPtr.Zero;
            }
            finally
            {
                if (conv != IntPtr.Zero) DdeDisconnect(conv);
                if (hService != IntPtr.Zero) DdeFreeStringHandle(inst, hService);
                if (hTopic != IntPtr.Zero) DdeFreeStringHandle(inst, hTopic);
                DdeUninitialize(inst);
            }
        }
    }
}
