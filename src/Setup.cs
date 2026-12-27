using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Xanyap
{
    /// <summary>A poker face that never reacts. It only blinks.</summary>
    sealed class PokerFace : Control
    {
        readonly Timer blink = new Timer { Interval = 2600 };
        bool closed;
        /// <summary>One eyebrow goes up. That is as emotional as it gets.</summary>
        public bool Eyebrow;

        public PokerFace()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            blink.Tick += delegate { closed = !closed; blink.Interval = closed ? 130 : 2600; Invalidate(); };
            blink.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Logo.Draw(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), closed, Eyebrow);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) blink.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class SetupWindow : Form
    {
        readonly float scale;
        readonly PokerFace face;
        readonly Label headline, body, tease;
        readonly TickBox startup;
        readonly FlatButton install, open, finish, close;
        readonly Panel track, bar;
        bool busy;
        int unticks;

        static readonly string[] UntickLines =
        {
            "Oh, and later you're gonna blame Master Kaizo??",
            "Again?? Master Kaizo saw that.",
            "Fine. Go back to your phone. Master Kaizo warned you.",
        };

        public SetupWindow()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Text = "Xanyap Setup";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI Semibold", 10f);
            ClientSize = new Size(S(460), S(312));
            MouseDown += Drag;

            Text_("Xanyap Setup, a XANIN XZ project", 16, 14, 300, 22, Theme.Muted, new Font("Segoe UI", 9f));
            face = new PokerFace { Bounds = Box(24, 58, 84, 84) };
            Controls.Add(face);
            headline = Text_("We need to talk.", 128, 52, 312, 32, Theme.Text, new Font("Segoe UI Semibold", 15f));
            body = Text_("You recorded on your phone. Sent it to yourself. Downloaded it. Then uploaded it to Discord.\n\nFor every. Single. Voice message.",
                128, 88, 312, 84, Theme.Muted, new Font("Segoe UI", 10f));

            startup = new TickBox(scale) { Text = "Start with Windows", Bounds = Box(24, 180, 200, 30) };
            // On by default, but a reinstall respects an earlier choice to turn it off.
            startup.Checked = !File.Exists(Installation.Exe) || Installation.StartsWithWindows;
            startup.CheckedChanged += delegate { React(); };
            Controls.Add(startup);
            tease = Text_("", 54, 209, 386, 22, Theme.Muted, new Font("Segoe UI", 9f));

            track = new Panel { Bounds = Box(24, 200, 412, 6), BackColor = Theme.Card, Visible = false };
            bar = new Panel { Height = track.Height, Width = 0, BackColor = Theme.Blurple };
            track.Controls.Add(bar);
            Controls.Add(track);

            install = Button_("Install", 24, 412, Theme.Blurple, delegate { Install(); });
            open = Button_("Open Xanyap", 24, 268, Theme.Blurple, delegate { Process.Start(Installation.Exe); Close(); });
            finish = Button_("Close", 300, 136, Theme.Button, delegate { Close(); });
            open.Visible = finish.Visible = false;
            close = Button_("\u2715", 420, 30, Theme.Back, delegate { Close(); });
            close.Bounds = Box(420, 8, 30, 30);
            close.AccessibleName = "Close setup";
            AcceptButton = install;
            React();
        }

        int S(float v) { return (int)Math.Round(v * scale); }
        Rectangle Box(float x, float y, float w, float h) { return new Rectangle(S(x), S(y), S(w), S(h)); }

        Label Text_(string text, int x, int y, int w, int h, Color color, Font font)
        {
            var l = new Label { Text = text, Bounds = Box(x, y, w, h), ForeColor = color, Font = font, UseMnemonic = false };
            l.MouseDown += Drag;
            Controls.Add(l);
            return l;
        }

        FlatButton Button_(string text, int x, int w, Color fill, EventHandler click)
        {
            var b = new FlatButton { Text = text, Bounds = Box(x, 246, w, 46), Fill = fill, Radius = 8 * scale };
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ((Control)sender).Capture = false;
            var m = Message.Create(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            WndProc(ref m);
        }

        void React()
        {
            if (!startup.Checked) tease.Text = UntickLines[unticks++ % UntickLines.Length];
            else if (unticks > 0) tease.Text = "Smart. Master Kaizo forgives you. This time.";
            else tease.Text = "I ticked it for you. We both know you'd have missed it.";
            face.Eyebrow = !startup.Checked;
            face.Invalidate();
        }

        async void Install()
        {
            busy = true;
            install.Visible = startup.Visible = tease.Visible = close.Visible = false;
            track.Visible = true;
            face.Eyebrow = false;
            headline.Text = "Installing.";
            bool atStartup = startup.Checked;
            string problem = null;
            try
            {
                var work = Task.Run(() =>
                {
                    using (var app = Assembly.GetExecutingAssembly().GetManifestResourceStream("Xanyap.exe"))
                        Installation.Install(app, atStartup);
                });
                // The work takes a blink. The jokes need a little longer.
                await Step("Adding one (1) record button...", 0.30f);
                await Step("Telling your phone it can rest now...", 0.62f);
                await Step("Looking for a reason you didn't do this sooner... none found.", 0.9f);
                await work;
                await Step("Done. That was it. That was the whole thing.", 1f);
                Process.Start(Installation.Exe, "--tray");
            }
            catch (Exception ex) { problem = ex.Message; }

            busy = false;
            track.Visible = false;
            close.Visible = true;
            if (problem != null)
            {
                headline.Text = "That didn't work.";
                body.Text = problem;
                install.Text = "Try again";
                bar.Width = 0;
                install.Visible = startup.Visible = tease.Visible = true;
                return;
            }
            headline.Text = "Installed. I'm thrilled.";
            body.Text = "This is my thrilled face.\n\nI live next to the clock now. Click the little ^ arrow and look for me. "
                + "Ctrl+Alt+V works too." + (atStartup ? "\nI'll be there every time the PC turns on." : "");
            body.Height = S(130);
            open.Visible = finish.Visible = true;
            AcceptButton = open;
            open.Focus();
        }

        async Task Step(string text, float progress)
        {
            body.Text = text;
            int from = bar.Width, to = (int)(track.Width * progress);
            for (int i = 1; i <= 20; i++)
            {
                bar.Width = from + (to - from) * i / 20;
                await Task.Delay(16);
            }
            await Task.Delay(850);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWindow());
        }
    }
}
