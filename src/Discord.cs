using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Xanyap
{
    enum PasteResult { Pasted, Sent, NotOpen, Blocked }

    /// <summary>Puts the copied file into the open Discord chat, and can tell when it has been sent.</summary>
    static class Discord
    {
        delegate bool WindowCallback(IntPtr h, IntPtr state);

        [StructLayout(LayoutKind.Sequential)]
        struct KeyInput
        {
            public int Type; // 1 = keyboard
            int pad;
            public ushort Key, Scan;
            public int Flags, Time;
            public IntPtr Extra;
            long unionPadding; // INPUT is as big as its mouse variant
        }

        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int process);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern int SendInput(int count, KeyInput[] inputs, int size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileUser
        {
            public int Process;
            public System.Runtime.InteropServices.ComTypes.FILETIME Started;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
            public int Type, Status, Session, Restartable;
        }

        // Windows' Restart Manager knows which programs have a file open, without disturbing them.
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out int session, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(int session, int files, string[] names, int a, IntPtr apps, int s, IntPtr services);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmGetList(int session, out int needed, ref int count, [In, Out] FileUser[] users, out int reasons);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(int session);

        const int Enter = 0x0D, Shift = 0x10, Ctrl = 0x11, Alt = 0x12, V = 0x56, LeftWin = 0x5B, RightWin = 0x5C;

        static IntPtr lastWindow;

        public static async Task<PasteResult> Paste(bool send)
        {
            IntPtr window = Find();
            if (window == IntPtr.Zero) return PasteResult.NotOpen;

            // A key still held down would change Ctrl+V, and a held Enter would send the message.
            if (!await Until(() => !Held(Enter, Shift, Ctrl, Alt, LeftWin, RightWin))) return PasteResult.Blocked;

            bool minimized = IsIconic(window);
            if (minimized) ShowWindow(window, 9); // SW_RESTORE
            SetForegroundWindow(window);
            if (!await Until(() => GetForegroundWindow() == window)) return PasteResult.Blocked;
            await Task.Delay(minimized ? 500 : 200); // Discord puts the cursor back in the chat box
            if (GetForegroundWindow() != window) return PasteResult.Blocked;

            var keys = new[] { Key(Ctrl, false), Key(V, false), Key(V, true), Key(Ctrl, true) };
            if (!Press(keys)) return PasteResult.Blocked;
            lastWindow = window;
            if (!send) return PasteResult.Pasted;

            await Task.Delay(1000); // the file has to appear in the chat box first
            if (Held(Enter, Shift, Ctrl, Alt, LeftWin, RightWin) || GetForegroundWindow() != window) return PasteResult.Pasted;
            return Press(Key(Enter, false), Key(Enter, true)) ? PasteResult.Sent : PasteResult.Pasted;
        }

        /// <summary>Waits for Enter in the chat used last. Only looks at that one key, and only while Discord is in front.</summary>
        public static async Task<bool> WaitForEnter(Func<bool> stillWanted)
        {
            GetAsyncKeyState(Enter); // forget earlier presses
            while (stillWanted())
            {
                bool pressed = GetAsyncKeyState(Enter) != 0;
                if (pressed && GetForegroundWindow() == lastWindow && !Held(Shift)) return true;
                await Task.Delay(30);
            }
            return false;
        }

        /// <summary>
        /// Waits until nobody has had the file open for a while. Discord closes it when up to about 1 MB is still
        /// on its way, so the wait leaves time for that on a slow connection.
        /// </summary>
        public static async Task<bool> WaitForUpload(string path, long size, Func<bool> stillWanted)
        {
            var quiet = TimeSpan.FromSeconds(5 + Math.Min(size, 1048576) / 100000.0);
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < quiet)
            {
                if (!stillWanted()) return false;
                if (await Task.Run(() => InUse(path)) || !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) clock.Restart();
                await Task.Delay(150);
            }
            return stillWanted();
        }

        static bool InUse(string path)
        {
            int session, needed, reasons, count = 0;
            if (RmStartSession(out session, 0, new StringBuilder(64)) != 0) return true; // can't tell, so keep waiting
            try
            {
                if (RmRegisterResources(session, 1, new[] { path }, 0, IntPtr.Zero, 0, IntPtr.Zero) != 0) return true;
                return RmGetList(session, out needed, ref count, null, out reasons) != 0 || needed > 0;
            }
            finally { RmEndSession(session); }
        }

        /// <summary>The Discord window used last: the app, or a browser that is showing Discord.</summary>
        static IntPtr Find()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((h, state) =>
            {
                if (!IsWindowVisible(h)) return true;
                var text = new StringBuilder(512);
                GetWindowText(h, text, text.Capacity);
                string title = text.ToString();
                if (title.IndexOf("Discord", StringComparison.Ordinal) < 0) return true;
                if (!IsDiscord(ProcessName(h), title)) return true;
                found = h;
                return false; // windows come front to back, so the first is the latest one used
            }, IntPtr.Zero);
            return found;
        }

        static bool IsDiscord(string process, string title)
        {
            switch (process.ToLowerInvariant())
            {
                case "discord": case "discordptb": case "discordcanary": case "vesktop":
                    return title.EndsWith("Discord", StringComparison.Ordinal);
                case "chrome": case "msedge": case "firefox": case "brave": case "opera": case "vivaldi":
                    return Regex.IsMatch(title, @"^(\(\d+\) |\u2022 )?Discord \| ");
                default: return false;
            }
        }

        static string ProcessName(IntPtr window)
        {
            int id;
            GetWindowThreadProcessId(window, out id);
            try { using (var p = Process.GetProcessById(id)) return p.ProcessName; }
            catch (ArgumentException) { return ""; } // it just closed
            catch (InvalidOperationException) { return ""; }
            catch (Win32Exception) { return ""; }
        }

        static bool Held(params int[] keys)
        {
            foreach (int key in keys) if (GetAsyncKeyState(key) < 0) return true;
            return false;
        }

        static async Task<bool> Until(Func<bool> ready)
        {
            for (int i = 0; i < 40; i++)
            {
                if (ready()) return true;
                await Task.Delay(50);
            }
            return false;
        }

        static bool Press(params KeyInput[] keys)
        {
            return SendInput(keys.Length, keys, Marshal.SizeOf(typeof(KeyInput))) == keys.Length;
        }

        static KeyInput Key(int key, bool up)
        {
            return new KeyInput { Type = 1, Key = (ushort)key, Flags = up ? 2 : 0 };
        }
    }
}
