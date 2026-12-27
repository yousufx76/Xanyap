using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Xanyap
{
    static class Theme
    {
        // Discord's dark palette
        public static readonly Color Back = Color.FromArgb(49, 51, 56);
        public static readonly Color Card = Color.FromArgb(30, 31, 34);
        public static readonly Color CardHover = Color.FromArgb(43, 45, 49);
        public static readonly Color Button = Color.FromArgb(78, 80, 88);
        public static readonly Color Text = Color.FromArgb(242, 243, 245);
        public static readonly Color Muted = Color.FromArgb(181, 186, 193);
        public static readonly Color Blurple = Color.FromArgb(88, 101, 242);
        public static readonly Color Green = Color.FromArgb(36, 128, 70);
        public static readonly Color Red = Color.FromArgb(218, 55, 60);
        public static readonly Color Online = Color.FromArgb(35, 165, 90);
        public static readonly Color Wave = Color.FromArgb(148, 156, 247);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        /// <summary>Windows 11 only. Older versions keep square corners.</summary>
        public static void RoundCorners(IntPtr window)
        {
            int round = 2;
            try { DwmSetWindowAttribute(window, 33, ref round, 4); } catch (Exception) { }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    sealed class FlatButton : Button
    {
        bool hover, down;
        public Color Fill = Theme.Card;
        public float Radius = 8;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            Color c = down ? ControlPaint.Dark(Fill, 0.02f) : hover ? ControlPaint.Light(Fill, 0.25f) : Fill;
            using (var path = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Radius))
            using (var b = new SolidBrush(c))
            {
                g.FillPath(b, path);
                if (Focused && ShowFocusCues)
                    using (var pen = new Pen(Theme.Text, 2)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    sealed class TickBox : CheckBox
    {
        readonly float scale;
        public TickBox(float scale)
        {
            this.scale = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            float box = 20 * scale, top = (Height - box) / 2;
            using (var path = Theme.Round(new RectangleF(1, top, box, box), 5 * scale))
            using (var fill = new SolidBrush(Checked ? Theme.Blurple : Theme.Card))
            using (var edge = new Pen(Focused && ShowFocusCues ? Theme.Text : Checked ? Theme.Blurple : Theme.Muted, 1.5f * scale))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            if (Checked)
                using (var pen = new Pen(Color.White, 2.4f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLines(pen, new[]
                    {
                        new PointF(1 + box * 0.25f, top + box * 0.52f), new PointF(1 + box * 0.43f, top + box * 0.70f),
                        new PointF(1 + box * 0.76f, top + box * 0.32f)
                    });
            int left = (int)(30 * scale);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left, Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
