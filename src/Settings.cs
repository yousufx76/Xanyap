using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Xanyap
{
    static class Settings
    {
        const string Key = @"HKEY_CURRENT_USER\" + Installation.SettingsPath;
        public const int MinVolume = 25, MaxVolume = 300;

        /// <summary>Percent. 100 leaves the voice as it is.</summary>
        public static int Volume
        {
            get { return Math.Max(MinVolume, Math.Min(MaxVolume, Number("Volume", 100))); }
            set { Registry.SetValue(Key, "Volume", value); }
        }

        public static bool AutoBoost
        {
            get { return Number("AutoBoost", 1) != 0; }
            set { Registry.SetValue(Key, "AutoBoost", value ? 1 : 0); }
        }

        // These three act on the chat, so they stay off until someone asks for them.
        public static bool AutoPut
        {
            get { return Number("AutoPut", 0) != 0; }
            set { Registry.SetValue(Key, "AutoPut", value ? 1 : 0); }
        }

        public static bool PressEnter
        {
            get { return Number("PressEnter", 0) != 0; }
            set { Registry.SetValue(Key, "PressEnter", value ? 1 : 0); }
        }

        public static bool DeleteAfterSend
        {
            get { return Number("DeleteAfterSend", 0) != 0; }
            set { Registry.SetValue(Key, "DeleteAfterSend", value ? 1 : 0); }
        }

        /// <summary>Empty means whatever Windows uses.</summary>
        public static string Microphone
        {
            get { return Registry.GetValue(Key, "Microphone", "") as string ?? ""; }
            set { Registry.SetValue(Key, "Microphone", value); }
        }

        /// <summary>Goes up by one each time, so greetings don't repeat straight away.</summary>
        public static int NextGreeting()
        {
            int n = Number("Greeting", 0);
            Registry.SetValue(Key, "Greeting", (n + 1) % 1000);
            return n;
        }

        static int Number(string name, int fallback)
        {
            object saved = Registry.GetValue(Key, name, null);
            return saved is int ? (int)saved : fallback;
        }
    }

    sealed class Slider : Control
    {
        readonly float scale;
        int value;
        public int Minimum, Maximum, Step = 5;
        public event Action Changed;

        public Slider(float scale)
        {
            this.scale = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
        }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(Minimum, Math.Min(Maximum, (int)Math.Round(value / (double)Step) * Step));
                if (v == this.value) return;
                this.value = v;
                AccessibleDescription = v + "%";
                Invalidate();
                if (Changed != null) Changed();
            }
        }

        float Knob { get { return 9 * scale; } }

        void Follow(int x) { Value = Minimum + (int)((x - Knob) / (Width - 2 * Knob) * (Maximum - Minimum)); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Follow(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Follow(e.X); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value += Step;
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value -= Step;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            float y = Height / 2f, right = Width - Knob;
            float x = Knob + (right - Knob) * (value - Minimum) / (Maximum - Minimum);
            using (var rest = new Pen(Theme.Card, 6 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var done = new Pen(Theme.Blurple, 6 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(rest, Knob, y, right, y);
                if (x > Knob) g.DrawLine(done, Knob, y, x, y);
            }
            float r = Knob - 1;
            using (var knob = new SolidBrush(Theme.Text)) g.FillEllipse(knob, x - r, y - r, r * 2, r * 2);
            if (Focused)
                using (var ring = new Pen(Theme.Wave, 2 * scale)) g.DrawEllipse(ring, x - r, y - r, r * 2, r * 2);
        }
    }

    /// <summary>Live microphone level.</summary>
    sealed class Meter : Control
    {
        float shown;

        public Meter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void Show(float level)
        {
            shown = Math.Max(Math.Min(1, level), shown * 0.82f); // jumps up, falls slowly
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Parent.BackColor);
            Bar(e.Graphics, Theme.Card, Width - 1);
            Bar(e.Graphics, Theme.Online, (float)Math.Sqrt(shown) * (Width - 1));
        }

        void Bar(Graphics g, Color color, float width)
        {
            if (width < Height) return;
            using (var path = Theme.Round(new RectangleF(0, 0, width, Height - 1), (Height - 1) / 2f))
            using (var b = new SolidBrush(color)) g.FillPath(b, path);
        }
    }

    sealed class SettingsWindow : Form
    {
        const string Hint = "Say something. The bar should move.";
        readonly float scale;
        readonly Label percent, hint;
        readonly Meter meter;
        readonly PickList microphone;
        readonly Slider volume;
        Recorder listener;

        public SettingsWindow(float scale, Action openFolder)
        {
            this.scale = scale;
            Text = "Xanyap Settings";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI Semibold", 10f);
            ClientSize = new Size(S(348), S(438));
            var small = new Font("Segoe UI", 9f);

            Label_("Settings", 14, 13, 160, Theme.Text, Font);
            var close = new FlatButton { Text = "\u2715", Bounds = Box(308, 8, 30, 30), Fill = Theme.Back, Radius = 8 * scale };
            close.AccessibleName = "Close settings";
            close.Click += delegate { Close(); };
            Controls.Add(close);

            var folder = new FlatButton { Text = "Open folder", Bounds = Box(202, 8, 98, 30), Fill = Theme.Button, Radius = 8 * scale, Font = small };
            folder.Click += delegate { openFolder(); };
            Controls.Add(folder);
            new ToolTip().SetToolTip(folder, "Xanyap's files, and your recordings");

            Label_("Microphone", 16, 48, 200, Theme.Muted, small);
            microphone = new PickList(scale) { Font = small, Bounds = Box(16, 68, 316, 30), AccessibleName = "Microphone" };
            microphone.Items.Add("Use Windows default");
            foreach (string name in Recorder.Microphones()) microphone.Items.Add(name);
            int saved = microphone.Items.IndexOf(Settings.Microphone);
            microphone.SelectedIndex = saved > 0 ? saved : 0;
            microphone.Picked += delegate
            {
                Settings.Microphone = microphone.SelectedIndex == 0 ? "" : microphone.Items[microphone.SelectedIndex];
                Listen();
            };
            Controls.Add(microphone);

            Label_("Voice volume", 16, 108, 200, Theme.Muted, small);
            percent = Label_("", 252, 108, 80, Theme.Text, small);
            percent.TextAlign = ContentAlignment.TopRight;
            volume = new Slider(scale)
            {
                Minimum = Settings.MinVolume, Maximum = Settings.MaxVolume, Bounds = Box(12, 128, 324, 26), AccessibleName = "Voice volume"
            };
            volume.Value = Settings.Volume;
            volume.Changed += delegate { Settings.Volume = volume.Value; percent.Text = volume.Value + "%"; };
            percent.Text = volume.Value + "%";
            Controls.Add(volume);

            meter = new Meter { Bounds = Box(20, 164, 308, 9) };
            Controls.Add(meter);
            hint = Label_(Hint, 16, 178, 316, Theme.Muted, small);

            var auto = new TickBox(scale) { Text = "Boost quiet voices automatically", Bounds = Box(16, 212, 316, 30), Checked = Settings.AutoBoost };
            auto.CheckedChanged += delegate { Settings.AutoBoost = auto.Checked; };
            Controls.Add(auto);
            var startup = new TickBox(scale) { Text = "Start with Windows", Bounds = Box(16, 248, 316, 30), Checked = Installation.StartsWithWindows };
            startup.CheckedChanged += delegate { Installation.SetStartup(startup.Checked, Application.ExecutablePath); };
            Controls.Add(startup);

            Label_("After recording", 16, 290, 316, Theme.Muted, small);
            var warning = Label_("", 16, 410, 316, Theme.Muted, small);
            Action warn = delegate { warning.Text = Settings.PressEnter ? "Check which chat is open. I won't." : ""; };
            Tick("Put it in the open Discord chat", 310, Settings.AutoPut, on => Settings.AutoPut = on);
            Tick("Press Enter to send it too", 342, Settings.PressEnter, on => { Settings.PressEnter = on; warn(); });
            Tick("Delete the file once it's sent", 374, Settings.DeleteAfterSend, on => Settings.DeleteAfterSend = on);
            warn();
        }

        int S(float v) { return (int)Math.Round(v * scale); }
        Rectangle Box(float x, float y, float w, float h) { return new Rectangle(S(x), S(y), S(w), S(h)); }

        void Tick(string text, int y, bool on, Action<bool> changed)
        {
            var box = new TickBox(scale) { Text = text, Bounds = Box(16, y, 316, 30), Checked = on };
            box.CheckedChanged += delegate { changed(box.Checked); };
            Controls.Add(box);
        }

        Label Label_(string text, int x, int y, int w, Color color, Font font)
        {
            var l = new Label { Text = text, Bounds = Box(x, y, w, 20), ForeColor = color, Font = font };
            Controls.Add(l);
            return l;
        }

        /// <summary>Sits above the popup, or below it when there is no room.</summary>
        public void PlaceBy(Form popup)
        {
            var area = Screen.FromControl(popup).WorkingArea;
            int y = popup.Top - Height - S(8);
            if (y < area.Top) y = Math.Min(popup.Bottom + S(8), area.Bottom - Height);
            Location = new Point(popup.Left, y);
        }

        // The microphone is only listened to while this window is open, and nothing is saved.
        void Listen()
        {
            StopListening();
            try
            {
                var next = new Recorder();
                next.Level += OnLevel;
                next.Start(null, Settings.Microphone);
                listener = next;
                hint.Text = Hint;
            }
            catch (InvalidOperationException ex) { hint.Text = ex.Message; }
        }

        void StopListening()
        {
            if (listener == null) return;
            listener.Level -= OnLevel;
            try { listener.Stop(); } catch (IOException) { }
            listener = null;
        }

        void OnLevel(float level)
        {
            if (IsHandleCreated) BeginInvoke((Action)delegate { meter.Show(level * volume.Value / 100f); });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.RoundCorners(Handle);
            Listen();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopListening();
            base.OnFormClosing(e);
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } // drop shadow
        }
    }
}
