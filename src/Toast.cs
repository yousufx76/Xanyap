using System;
using System.Drawing;
using System.Windows.Forms;

namespace Xanyap
{
    /// <summary>A small notification in Xanyap's own style. Windows' version shows the logo in the wrong colours.</summary>
    sealed class Toast : Form
    {
        readonly Timer life = new Timer { Interval = 4500 };
        readonly float scale;
        readonly string title, detail;
        readonly Font big = new Font("Segoe UI Semibold", 10.5f), small = new Font("Segoe UI", 9f);

        public Toast(float scale, string title, string detail, Action clicked)
        {
            this.scale = scale;
            this.title = title;
            this.detail = detail;
            Text = "Xanyap notification";
            AccessibleName = title + " " + detail;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Theme.Back;
            Cursor = Cursors.Hand;
            int text = Math.Max(TextRenderer.MeasureText(title, big).Width, TextRenderer.MeasureText(detail, small).Width);
            Size = new Size(Math.Max((int)(330 * scale), text + (int)(92 * scale)), (int)(78 * scale));
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - (int)(16 * scale), area.Bottom - Height - (int)(16 * scale));
            life.Tick += delegate { Close(); };
            Click += delegate { Close(); clicked(); };
        }

        // Never takes the keyboard away from Discord or a game.
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80; // no activate, not in Alt+Tab
                p.ClassStyle |= 0x20000;        // drop shadow
                return p;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.RoundCorners(Handle);
            life.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float logo = 46 * scale;
            Logo.Draw(e.Graphics, new RectangleF(16 * scale, (Height - logo) / 2, logo, logo));
            int left = (int)(76 * scale), width = Width - left - (int)(12 * scale);
            var flags = TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, title, big, new Rectangle(left, (int)(17 * scale), width, (int)(22 * scale)), Theme.Text, flags);
            TextRenderer.DrawText(e.Graphics, detail, small, new Rectangle(left, (int)(41 * scale), width, (int)(20 * scale)), Theme.Muted, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { life.Dispose(); big.Dispose(); small.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
