using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Xanyap
{
    /// <summary>Everything Xanyap puts on a PC, and how to take it off again. Per user, so no admin rights.</summary>
    static class Installation
    {
        public const string Name = "Xanyap";
        public const string Version = "1.2";
        public const string SettingsPath = @"Software\Xanyap";
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Xanyap";
        const string ShowSignal = @"Local\Xanyap.Show", QuitSignal = @"Local\Xanyap.Quit";

        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public static readonly string Exe = Path.Combine(Folder, "Xanyap.exe");
        static readonly string Shortcut = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Xanyap.lnk");

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, int flags, IntPtr a, IntPtr b);

        // ---- Start with Windows ----

        public static bool StartsWithWindows
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunPath)) return k != null && k.GetValue(Name) != null; }
        }

        public static void SetStartup(bool on, string exe)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunPath))
            {
                if (on) k.SetValue(Name, "\"" + exe + "\" --tray");
                else k.DeleteValue(Name, false);
            }
        }

        // ---- Talking to a running copy ----

        public static EventWaitHandle CreateShowSignal(out bool first)
        {
            return new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal, out first);
        }

        public static EventWaitHandle CreateQuitSignal()
        {
            return new EventWaitHandle(false, EventResetMode.AutoReset, QuitSignal);
        }

        /// <summary>Asks a running copy to close and waits. Returns false if it is still running.</summary>
        static bool CloseRunningCopy()
        {
            for (int i = 0; i < 60; i++)
            {
                EventWaitHandle quit;
                if (!EventWaitHandle.TryOpenExisting(QuitSignal, out quit)) return true;
                using (quit) if (i % 10 == 0) quit.Set();
                Thread.Sleep(100);
            }
            return false;
        }

        // ---- Install and uninstall ----

        public static void Install(Stream app, bool startup)
        {
            if (!CloseRunningCopy()) throw new IOException("Xanyap is still running. Close it and try again.");
            Directory.CreateDirectory(Folder);
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    app.Position = 0;
                    using (var file = File.Create(Exe)) app.CopyTo(file);
                    break;
                }
                catch (IOException)
                {
                    if (attempt == 10) throw; // the old copy can take a moment to let go of its file
                    Thread.Sleep(200);
                }
            }

            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(Shortcut);
            link.TargetPath = Exe;
            link.WorkingDirectory = Folder;
            link.Description = "Voice messages for Discord";
            link.Save();

            using (var k = Registry.CurrentUser.CreateSubKey(UninstallPath))
            {
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "XANIN XZ");
                k.SetValue("URLInfoAbout", "https://apps.xaninxz.com/xanyap/");
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("InstallLocation", Folder);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + Exe + "\" --uninstall --quiet");
                k.SetValue("EstimatedSize", (int)(app.Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            SetStartup(startup, Exe);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // drop any cached older icon
        }

        /// <summary>Runs inside the installed exe, started from Windows Settings.</summary>
        public static void Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show("Remove Xanyap?\n\nIt's fine. Your phone missed you anyway.", "Uninstall Xanyap",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!CloseRunningCopy())
            {
                if (!quiet) MessageBox.Show("Xanyap is still running. Close it and try again.", "Uninstall Xanyap");
                return;
            }
            SetStartup(false, Exe);
            Registry.CurrentUser.DeleteSubKeyTree(SettingsPath, false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallPath, false);
            File.Delete(Shortcut);

            if (string.Equals(Application.ExecutablePath, Exe, StringComparison.OrdinalIgnoreCase))
            {
                // A running program can't delete itself, but it can move to the temp folder, which Windows cleans.
                try { File.Move(Exe, Path.Combine(Path.GetTempPath(), "xanyap-removed-" + Guid.NewGuid().ToString("N") + ".exe")); }
                catch (IOException) { }
                Directory.SetCurrentDirectory(Path.GetTempPath());
                RemoveIfEmpty(Path.Combine(Folder, "Recordings"));
                RemoveIfEmpty(Folder);
            }
            if (!quiet) MessageBox.Show("Xanyap is gone.\n\nGood luck with the downloading and re-uploading.", "Uninstall Xanyap");
        }

        static void RemoveIfEmpty(string folder)
        {
            try { Directory.Delete(folder); } catch (IOException) { } // keeps anything the user put there
        }
    }
}
