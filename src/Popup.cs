using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Xanyap
{
    enum Stage { Idle, Recording, Saving, Ready }

    /// <summary>The middle area: hint, live waveform, or the finished file that can be dragged out.</summary>
    sealed class Card : Control
    {
        const int Bars = 56;
        readonly Queue<float> levels = new Queue<float>();
        readonly float scale;
        readonly Font big, small;
        Point pressed;
        bool hover;

        public Stage Stage;
        public string Title = "", Detail = "", FilePath;

        public Card(float scale)
        {
            this.scale = scale;
            big = new Font("Segoe UI Semibold", 11f);
            small = new Font("Segoe UI", 9f);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void ClearLevels() { levels.Clear(); }

        public void Push(float level)
        {
            levels.Enqueue(level);
            while (levels.Count > Bars) levels.Dequeue();
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Location; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Stage != Stage.Ready || e.Button != MouseButtons.Left || FilePath == null) return;
            var slop = SystemInformation.DragSize;
            if (Math.Abs(e.X - pressed.X) < slop.Width && Math.Abs(e.Y - pressed.Y) < slop.Height) return;
            if (File.Exists(FilePath))
                DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { FilePath }), DragDropEffects.Copy);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            bool ready = Stage == Stage.Ready;
            using (var path = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 10 * scale))
            using (var b = new SolidBrush(ready && hover ? Theme.CardHover : Theme.Card))
                g.FillPath(b, path);

            int pad = (int)(14 * scale);
            if (Stage == Stage.Recording)
            {
                int timeWidth = (int)(62 * scale);
                TextRenderer.DrawText(g, Title, big, new Rectangle(pad, 0, timeWidth, Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
                float left = pad + timeWidth, step = (Width - pad - left) / Bars;
                float x = left + (Bars - levels.Count) * step;
                using (var b = new SolidBrush(Theme.Wave))
                    foreach (float level in levels)
                    {
                        // Square root makes normal speech clearly visible.
                        float h = Math.Max(3 * scale, (float)Math.Sqrt(level) * (Height - 2 * pad));
                        g.FillRectangle(b, x, (Height - h) / 2, step * 0.55f, h);
                        x += step;
                    }
                return;
            }

            int textLeft = pad;
            if (ready)
            {
                // Grip dots: this card can be dragged.
                using (var b = new SolidBrush(Theme.Muted))
                    for (int row = 0; row < 3; row++)
                        for (int col = 0; col < 2; col++)
                            g.FillEllipse(b, pad + col * 7 * scale, Height / 2f + (row - 1) * 8 * scale - 2 * scale, 4 * scale, 4 * scale);
                textLeft += (int)(24 * scale);
            }
            var flags = TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int w = Width - textLeft - pad, line = (int)(24 * scale);
            TextRenderer.DrawText(g, Title, big, new Rectangle(textLeft, (int)(12 * scale), w, line), Theme.Text, flags);
            TextRenderer.DrawText(g, Detail, small, new Rectangle(textLeft, (int)(38 * scale), w, (int)(38 * scale)), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
        }
    }

    sealed class Popup : Form
    {
        const string RecordingHint = "Recording. Enter = Done, Esc = Cancel";
        const int HotkeyId = 1;
        const float QuietPeak = 0.01f; // speech normally peaks well above this
        const string SettingsKey = @"HKEY_CURRENT_USER\" + Installation.SettingsPath;
        static readonly int[] DeleteChoices = { 1, 5, 10, 30, 60 };
        const long DiscordFreeLimit = 10L * 1024 * 1024;

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool repaint);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);

        readonly float scale;
        readonly Card card;
        readonly Label status;
        readonly FlatButton close, gear, record, cancel, pause, done, chat, again, play, delete, expiry;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem startup, exit;
        readonly System.Windows.Forms.Timer playTimer = new System.Windows.Forms.Timer { Interval = 200 };
        readonly System.Windows.Forms.Timer deleteTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        int deleteMinutes = LoadDeleteMinutes();
        readonly string saveFolder = FindSaveFolder();
        Stage stage;
        Recorder recorder;
        Toast toast;
        SettingsWindow settings;
        bool trayTipShown, hotkeyOk, startHidden, greeted, quitting, pasting;
        int pasteTurn; // a newer paste replaces the wait for an older one
        string folderShown;
        IntPtr folderWindow; // the folder window this app opened, closed again on exit

        public Popup(bool trayOnly)
        {
            startHidden = trayOnly;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Text = "Xanyap";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            BackColor = Theme.Back;
            Font = new Font("Segoe UI Semibold", 10f);
            ClientSize = new Size(S(348), S(222));
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - S(20), area.Bottom - Height - S(20));

            var title = new Label { Text = "Xanyap", ForeColor = Theme.Text, AutoSize = true, Location = new Point(S(40), S(13)) };
            title.MouseDown += DragWindow;
            MouseDown += DragWindow;
            Controls.Add(title);

            card = new Card(scale) { Bounds = Box(16, 46, 316, 80) };
            Controls.Add(card);

            record = Add("Record", 16, 136, 316, Theme.Blurple, delegate { StartRecording(); });
            cancel = Add("Cancel", 16, 136, 84, Theme.Button, delegate { CancelRecording(); });
            pause = Add("Pause", 108, 136, 84, Theme.Button, delegate { TogglePause(); });
            done = Add("Done", 200, 136, 132, Theme.Green, delegate { Finish(); });
            chat = Add("Put in chat", 16, 136, 108, Theme.Blurple, delegate { PutInChat(); });
            play = Add("Play", 132, 136, 56, Theme.Button, delegate { TogglePlay(); });
            again = Add("Again", 196, 136, 64, Theme.Button, delegate { StartRecording(); });
            delete = Add("Delete", 268, 136, 64, Theme.Red, delegate { DeleteCurrent(); });
            close = Add("\u2715", 308, 8, 30, Theme.Back, delegate { Close(); });
            close.Height = S(30);
            close.AccessibleName = "Hide Xanyap";
            gear = Add("\uE713", 276, 8, 30, Theme.Back, delegate { ToggleSettings(); });
            gear.Height = S(30);
            gear.Font = new Font("Segoe MDL2 Assets", 10f);
            gear.AccessibleName = "Settings";
            expiry = Add("", 186, 187, 148, Theme.Back, delegate { ShowDeleteMenu(); });
            expiry.Height = S(26);
            expiry.Font = new Font("Segoe UI", 9f);
            expiry.ForeColor = Theme.Muted;

            status = new Label
            {
                ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9f), Bounds = Box(16, 188, 316, 24),
                TextAlign = ContentAlignment.MiddleLeft
            };
            status.MouseDown += DragWindow;
            Controls.Add(status);

            var tips = new ToolTip();
            tips.SetToolTip(gear, "Settings");
            tips.SetToolTip(chat, "Goes to the Discord chat you have open.");
            tips.SetToolTip(again, "Record again");
            tips.SetToolTip(close, "Hide next to the clock. To exit, right-click the icon there.");

            var menu = new DarkMenu(scale);
            menu.Add("Open Xanyap", false, ShowPopup);
            menu.Add("Open recordings folder", false, delegate { ShowFolder(saveFolder); });
            startup = menu.Add("Start with Windows", false,
                delegate { Installation.SetStartup(!Installation.StartsWithWindows, Application.ExecutablePath); });
            menu.Items.Add(new ToolStripSeparator());
            exit = menu.Add("Exit", false, Quit);
            menu.Opening += delegate
            {
                startup.Checked = Installation.StartsWithWindows;
                exit.Enabled = stage == Stage.Idle || stage == Stage.Ready;
            };
            tray = new NotifyIcon { Icon = TrayIcon(), Text = "Xanyap", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowPopup(); };

            CleanTemp();
            DeleteOld(TimeSpan.FromMinutes(deleteMinutes)); // left over if the PC lost power
            deleteTimer.Tick += delegate { DeleteOld(TimeSpan.FromMinutes(deleteMinutes)); UpdateExpiry(); };
            deleteTimer.Start();
            playTimer.Tick += delegate { if (!IsPlaying()) StopPlaying(); };
        }

        /// <summary>Drawn at the exact tray size, because Windows blurs a larger icon when shrinking it.</summary>
        static Icon TrayIcon()
        {
            var size = SystemInformation.SmallIconSize;
            using (var image = new Bitmap(size.Width, size.Height))
            {
                using (var g = Graphics.FromImage(image)) Logo.Draw(g, new RectangleF(PointF.Empty, size));
                return Icon.FromHandle(image.GetHicon()); // kept for as long as the app runs
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Logo.Draw(e.Graphics, new RectangleF(S(14), S(12), S(22), S(22)));
        }

        int S(float v) { return (int)Math.Round(v * scale); }
        Rectangle Box(float x, float y, float w, float h) { return new Rectangle(S(x), S(y), S(w), S(h)); }

        FlatButton Add(string text, int x, int y, int w, Color fill, EventHandler click)
        {
            var b = new FlatButton { Text = text, Bounds = Box(x, y, w, 44), Fill = fill, Radius = 8 * scale };
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        // ---- Recording ----

        void StartRecording()
        {
            if (settings != null) settings.Close(); // it is listening to the microphone
            StopPlaying();
            try
            {
                var next = new Recorder();
                next.Level += OnLevel;
                next.Start(Path.Combine(Path.GetTempPath(), "xanyap-" + Guid.NewGuid().ToString("N") + ".wav"), Settings.Microphone);
                recorder = next;
            }
            catch (Exception ex)
            {
                SetStage(Stage.Idle);
                card.Title = "Can't record";
                card.Detail = ex.Message;
                return;
            }
            card.ClearLevels();
            card.Title = "0:00";
            SetStage(Stage.Recording);
        }

        void OnLevel(float level)
        {
            if (!IsHandleCreated) return;
            BeginInvoke((Action)delegate
            {
                if (stage != Stage.Recording || recorder.Paused) return;
                card.Title = Clock(recorder.Duration);
                card.Push(Math.Min(1, level * Settings.Volume / 100f));
                if (recorder.Duration.TotalSeconds > 2)
                    status.Text = recorder.Peak < QuietPeak ? "No sound yet. Is your mic muted?" : RecordingHint;
            });
        }

        void TogglePause()
        {
            recorder.Paused = !recorder.Paused;
            pause.Text = recorder.Paused ? "Resume" : "Pause";
            pause.Invalidate();
            status.Text = recorder.Paused ? "Paused. Click Resume to continue" : RecordingHint;
        }

        void CancelRecording()
        {
            try { recorder.Stop(); } catch (IOException) { }
            TryDelete(recorder.WavPath);
            SetStage(Stage.Idle);
        }

        async void Finish()
        {
            if (stage != Stage.Recording) return;
            var r = recorder;
            SetStage(Stage.Saving);
            string saved = null, problem = null;
            try
            {
                string name = Path.Combine(saveFolder, "Voice " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
                double volume = Settings.Volume / 100.0;
                bool boost = Settings.AutoBoost;
                saved = await Task.Run(() =>
                {
                    r.Stop();
                    try { Loudness.Apply(r.WavPath, volume, boost); }
                    catch (IOException) { } // a quiet voice is better than a lost one
                    Directory.CreateDirectory(saveFolder);
                    try
                    {
                        Mp3.Convert(r.WavPath, name + ".mp3");
                        TryDelete(r.WavPath);
                        return name + ".mp3";
                    }
                    catch (Exception)
                    {
                        // Some Windows editions have no MP3 encoder. Discord plays WAV too.
                        TryDelete(name + ".mp3");
                        File.Move(r.WavPath, name + ".wav");
                        return name + ".wav";
                    }
                });
            }
            catch (Exception ex) { problem = ex.Message; }

            if (saved == null)
            {
                SetStage(Stage.Idle);
                card.Title = "Couldn't save";
                card.Detail = problem;
                return;
            }

            CopyFile(saved); // so Ctrl+V works too
            long size = new FileInfo(saved).Length;
            card.FilePath = saved;
            card.Title = "Voice message, " + Clock(r.Duration);
            SetStage(Stage.Ready);
            if (size > DiscordFreeLimit) status.Text = "Too big for free Discord";
            else if (r.Peak < QuietPeak) status.Text = "Sounds silent. Check mic";
            else status.Text = "Saved, " + (size < 1048576 ? (size / 1024) + " KB" : (size / 1048576.0).ToString("0.0") + " MB");
            if (Settings.AutoPut && r.Peak >= QuietPeak) PutInChat();
        }

        void SetStage(Stage s)
        {
            stage = s;
            card.Stage = s;
            card.Cursor = s == Stage.Ready ? Cursors.SizeAll : Cursors.Default;
            if (s == Stage.Idle)
            {
                card.Title = "Ready when you are";
                card.Detail = "Click Record, talk, then click Done.";
                status.Text = hotkeyOk ? "Ctrl+Alt+V to open" : "Open from the tray icon";
            }
            else if (s == Stage.Recording) status.Text = RecordingHint;
            else if (s == Stage.Saving)
            {
                card.Title = "Saving\u2026";
                card.Detail = "";
                status.Text = "";
            }
            else NameChatButton();

            // Show the new buttons first so keyboard focus never jumps to the close button.
            var focus = s == Stage.Idle ? record : s == Stage.Recording ? done : s == Stage.Ready ? chat : null;
            if (focus != null) { focus.Visible = true; focus.Focus(); }
            record.Visible = s == Stage.Idle;
            if (s == Stage.Recording) pause.Text = "Pause";
            cancel.Visible = pause.Visible = done.Visible = s == Stage.Recording;
            chat.Visible = again.Visible = play.Visible = delete.Visible = s == Stage.Ready;
            bool resting = s == Stage.Idle || s == Stage.Ready;
            // Never keep recording while hidden. (Reading Visible back is false until the form is shown.)
            expiry.Visible = gear.Visible = close.Visible = resting;
            status.Width = S(resting ? 170 : 316);
            UpdateExpiry();
            card.Invalidate();
        }

        void NameChatButton()
        {
            chat.Text = Settings.PressEnter ? "Send to chat" : "Put in chat";
            card.Detail = "Click " + chat.Text + ", or drag\nthis card into Discord.";
            chat.Invalidate();
            card.Invalidate();
        }

        // ---- Auto-delete ----

        static int LoadDeleteMinutes()
        {
            object saved = Registry.GetValue(SettingsKey, "DeleteMinutes", null);
            return saved is int && Array.IndexOf(DeleteChoices, (int)saved) >= 0 ? (int)saved : 5;
        }

        static string Minutes(int m) { return m == 60 ? "1 hour" : m + " min"; }

        void ShowDeleteMenu()
        {
            if (DarkMenu.JustClosed) return;
            var menu = new DarkMenu(scale);
            foreach (int choice in DeleteChoices)
            {
                int m = choice;
                menu.Add("Delete after " + Minutes(m), m == deleteMinutes, delegate
                {
                    deleteMinutes = m;
                    Registry.SetValue(SettingsKey, "DeleteMinutes", m);
                    UpdateExpiry();
                });
            }
            menu.Show(expiry, new Point(expiry.Width, -S(4)), ToolStripDropDownDirection.AboveLeft);
        }

        void UpdateExpiry()
        {
            string text = "Deletes after " + Minutes(deleteMinutes);
            if (stage == Stage.Ready && File.Exists(card.FilePath))
            {
                var left = File.GetLastWriteTimeUtc(card.FilePath).AddMinutes(deleteMinutes) - DateTime.UtcNow;
                text = "Deletes in " + Clock(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
            text += " \u25BE";
            if (expiry.Text != text) { expiry.Text = text; expiry.Invalidate(); }
        }

        /// <summary>Permanently deletes this app's own recordings older than the given age. Other files are never touched.</summary>
        void DeleteOld(TimeSpan age)
        {
            if (!Directory.Exists(saveFolder)) return;
            foreach (string path in Directory.GetFiles(saveFolder, "Voice *"))
            {
                if (!Regex.IsMatch(Path.GetFileName(path), @"^Voice \d{4}-\d\d-\d\d \d\d-\d\d-\d\d\.(mp3|wav)$")) continue;
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < age) continue;
                DeleteVoice(path);
            }
        }

        void DeleteCurrent()
        {
            if (!DeleteVoice(card.FilePath)) status.Text = "In use. Try again soon";
        }

        /// <summary>Returns false if the file is in use, for example while Discord uploads it.</summary>
        bool DeleteVoice(string path)
        {
            bool current = stage == Stage.Ready && path == card.FilePath;
            if (current) StopPlaying(); // playback keeps the file open
            TryDelete(path);
            if (File.Exists(path)) return false; // the timer tries again
            ForgetClipboard(path);
            if (current)
            {
                SetStage(Stage.Idle);
                card.Title = "Voice deleted";
                card.Detail = "Click Record to make a new one.";
            }
            return true;
        }

        static void ForgetClipboard(string path)
        {
            try
            {
                if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Contains(path)) Clipboard.Clear();
            }
            catch (ExternalException) { }
        }

        static void CleanTemp()
        {
            foreach (string path in Directory.GetFiles(Path.GetTempPath(), "xanyap-*.wav")) TryDelete(path);
        }

        // ---- Sharing ----

        static bool CopyFile(string path)
        {
            try
            {
                var data = new DataObject(DataFormats.FileDrop, new[] { path });
                data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
                Clipboard.SetDataObject(data, true, 8, 100);
                return true;
            }
            catch (ExternalException) { return false; }
        }

        async void PutInChat()
        {
            if (pasting) return;
            string path = card.FilePath;
            StopPlaying();
            // Copied again, because something else may have been copied since.
            if (!CopyFile(path)) { status.Text = "Clipboard is busy. Try again"; return; }
            pasting = true;
            long size = new FileInfo(path).Length;
            // Discord may ask about a big file first, and Enter would answer that instead.
            var result = await Discord.Paste(Settings.PressEnter && size <= DiscordFreeLimit);
            pasting = false;
            if (stage != Stage.Ready || card.FilePath != path) return;
            status.Text = result == PasteResult.Sent ? "Pressed Enter for you"
                : result == PasteResult.Pasted ? "Press Enter there to send"
                : result == PasteResult.NotOpen ? "Open a Discord chat first" : "Didn't work. Drag it instead";
            if (result == PasteResult.Sent || result == PasteResult.Pasted) DeleteOnceSent(path, size, result == PasteResult.Sent);
        }

        /// <summary>If the setting is on. Otherwise, or if it is never sent, the usual timer deletes it.</summary>
        async void DeleteOnceSent(string path, long size, bool sent)
        {
            int turn = ++pasteTurn;
            Func<bool> wanted = () => turn == pasteTurn && !pasting && stage == Stage.Ready && card.FilePath == path && Settings.DeleteAfterSend;
            if (!sent && !await Discord.WaitForEnter(wanted)) return;
            if (!wanted()) return;
            status.Text = "Sent. Deleting it soon";
            if (!await Discord.WaitForUpload(path, size, wanted) || !DeleteVoice(path)) return;
            card.Title = "Sent, and deleted here";
            card.Invalidate();
        }

        /// <summary>The app's own folder, which has the recordings inside. If they had to go elsewhere, that place instead.</summary>
        void OpenAppFolder()
        {
            string app = Application.StartupPath;
            ShowFolder(string.Equals(Path.GetDirectoryName(saveFolder), app, StringComparison.OrdinalIgnoreCase) ? app : saveFolder);
        }

        /// <summary>Opens a folder as a small window beside the popup.</summary>
        async void ShowFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(saveFolder);
                bool alreadyOpen = FindFolderWindow(path) != IntPtr.Zero;
                System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");

                for (int i = 0; i < 20 && !alreadyOpen; i++)
                {
                    await Task.Delay(150);
                    IntPtr h = FindFolderWindow(path);
                    if (h == IntPtr.Zero) continue;
                    folderWindow = h;
                    folderShown = path;
                    var area = Screen.FromControl(this).WorkingArea;
                    int w = S(620), hgt = S(400);
                    int x = Left - w - S(12);
                    if (x < area.Left) x = Math.Min(Right + S(12), area.Right - w);
                    int y = Math.Max(area.Top, Math.Min(Bottom - hgt, area.Bottom - hgt));
                    ShowWindow(h, 9); // Explorer may open maximised; restore it first
                    MoveWindow(h, x, y, w, hgt, true);
                    break;
                }
            }
            catch (Exception) { status.Text = "Couldn't open the folder"; }
        }

        void CloseFolderWindow()
        {
            // Only if this app opened it and it still shows the same folder.
            if (folderWindow != IntPtr.Zero && FindFolderWindow(folderShown) == folderWindow)
                PostMessage(folderWindow, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
        }

        static IntPtr FindFolderWindow(string path)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic w in shell.Windows())
                {
                    try
                    {
                        string open = w.Document.Folder.Self.Path;
                        if (string.Equals(open, path, StringComparison.OrdinalIgnoreCase)) return new IntPtr((long)w.HWND);
                    }
                    catch (Exception) { } // windows that are not folders
                }
            }
            catch (Exception) { }
            return IntPtr.Zero;
        }

        static string FindSaveFolder()
        {
            string beside = Path.Combine(Application.StartupPath, "Recordings");
            try
            {
                Directory.CreateDirectory(beside);
                string probe = Path.Combine(beside, ".write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return beside;
            }
            catch (Exception)
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Xanyap Recordings");
            }
        }

        static void TryDelete(string path)
        {
            try { File.Delete(path); } catch (Exception) { }
        }

        static string Clock(TimeSpan t) { return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        // ---- Playback ----

        void TogglePlay()
        {
            if (playTimer.Enabled) { StopPlaying(); return; }
            string type = card.FilePath.EndsWith(".mp3") ? "mpegvideo" : "waveaudio";
            if (mciSendString("open \"" + card.FilePath + "\" type " + type + " alias xanyap", null, 0, IntPtr.Zero) != 0
                || mciSendString("play xanyap", null, 0, IntPtr.Zero) != 0)
            {
                StopPlaying();
                status.Text = "Couldn't play this file.";
                return;
            }
            play.Text = "Stop";
            playTimer.Start();
        }

        static bool IsPlaying()
        {
            var mode = new StringBuilder(64);
            mciSendString("status xanyap mode", mode, mode.Capacity, IntPtr.Zero);
            return mode.ToString() == "playing";
        }

        void StopPlaying()
        {
            playTimer.Stop();
            mciSendString("close xanyap", null, 0, IntPtr.Zero);
            play.Text = "Play";
        }

        // ---- Window ----

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden && value)
            {
                if (!IsHandleCreated) CreateHandle(); // the shortcut needs a window, even a hidden one
                value = false;
                if (!greeted) { greeted = true; Greet(); }
            }
            base.SetVisibleCore(value);
        }

        public void ShowPopup()
        {
            startHidden = false;
            if (toast != null) toast.Close();
            Show();
            Activate();
        }

        void ToggleSettings()
        {
            if (settings != null) { settings.Close(); return; }
            StopPlaying();
            settings = new SettingsWindow(scale, OpenAppFolder);
            settings.FormClosed += delegate { settings = null; if (stage == Stage.Ready) NameChatButton(); };
            settings.PlaceBy(this);
            settings.Show(this);
        }

        static readonly string[][] Greetings =
        {
            new[] { "Master Kaizo built me for people like you.", "Yes, there are more of you. He checked." },
            new[] { "Oh. You're back.", "Master Kaizo told me to act happy." },
            new[] { "Reporting for yap duty.", "Master Kaizo gave me one job. It's you." },
            new[] { "Your phone called. I hung up.", "You have a real microphone now. Act like it." },
            new[] { "I start faster than you reply.", "Master Kaizo noticed that too." },
        };

        /// <summary>A short hello when Windows starts Xanyap.</summary>
        async void Greet()
        {
            await Task.Delay(1500);
            if (!startHidden || IsDisposed) return; // already opened by hand
            var hello = Greetings[Settings.NextGreeting() % Greetings.Length];
            ShowToast(hello[0], hello[1]);
        }

        void ShowToast(string title, string detail)
        {
            if (toast != null) toast.Close();
            toast = new Toast(scale, title, detail, ShowPopup);
            toast.Show();
        }

        /// <summary>Really exits, and deletes the recordings.</summary>
        public void Quit()
        {
            quitting = true;
            Close();
        }

        void HidePopup()
        {
            if (settings != null) settings.Close();
            CloseFolderWindow();
            StopPlaying();
            Hide();
            if (trayTipShown) return;
            trayTipShown = true;
            ShowToast("Still here. Just hiding.", hotkeyOk ? "Ctrl+Alt+V brings me back." : "Click me next to the clock to open me.");
        }

        void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ((Control)sender).Capture = false;
            var m = Message.Create(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN on the caption
            WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
            hotkeyOk = RegisterHotKey(Handle, HotkeyId, 0x4003, (int)Keys.V); // Ctrl+Alt, no repeat
            SetStage(stage);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape)
            {
                if (stage == Stage.Recording) CancelRecording();
                return true;
            }
            // Holding Enter must not run on from Done to the next button.
            if (key == Keys.Enter && ((long)msg.LParam & 0x40000000) != 0) return true;
            if (key == Keys.Enter && stage == Stage.Recording && !cancel.Focused && !pause.Focused) { Finish(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312) // WM_HOTKEY
            {
                if (Visible && (stage == Stage.Idle || stage == Stage.Ready) && ContainsFocus) HidePopup();
                else ShowPopup();
            }
            base.WndProc(ref m);
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } // drop shadow
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && (!quitting || stage == Stage.Saving))
            {
                // Closing only puts the popup away, so the tray icon and the shortcut keep working.
                e.Cancel = true;
                quitting = false;
                if (stage == Stage.Idle || stage == Stage.Ready) HidePopup();
                return;
            }
            if (stage == Stage.Recording) CancelRecording();
            StopPlaying();
            deleteTimer.Stop();
            CloseFolderWindow();
            DeleteOld(TimeSpan.MinValue); // nothing stays behind when the app exits
            UnregisterHotKey(Handle, HotkeyId);
            tray.Visible = false;
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Array.IndexOf(args, "--uninstall") >= 0)
            {
                Installation.Uninstall(Array.IndexOf(args, "--quiet") >= 0);
                return;
            }

            bool trayOnly = Array.IndexOf(args, "--tray") >= 0; // how Windows starts it
            bool first;
            using (var show = Installation.CreateShowSignal(out first))
            {
                if (!first) // already running: bring that one up
                {
                    if (!trayOnly) show.Set();
                    return;
                }
                using (var quit = Installation.CreateQuitSignal())
                {
                    var popup = new Popup(trayOnly);
                    var onShow = ThreadPool.RegisterWaitForSingleObject(show, delegate { Post(popup, popup.ShowPopup); }, null, -1, false);
                    var onQuit = ThreadPool.RegisterWaitForSingleObject(quit, delegate { Post(popup, popup.Quit); }, null, -1, false);
                    Application.Run(popup);
                    onShow.Unregister(null);
                    onQuit.Unregister(null);
                }
            }
        }

        static void Post(Control control, Action action)
        {
            if (control.IsHandleCreated) control.BeginInvoke(action);
        }
    }
}
