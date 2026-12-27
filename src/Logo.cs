using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Xanyap
{
    /// <summary>The Xanyap logo: a chat bubble with a deadpan face and a voice wave for a mouth.</summary>
    static class Logo
    {
        /// <summary>Draws into a square. Small sizes get a simpler, bolder version so they stay readable.</summary>
        public static void Draw(Graphics g, RectangleF box, bool blink = false, bool eyebrow = false)
        {
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 100f, box.Height / 100f);
            bool small = box.Width <= 28;

            using (var bubble = Bubble())
            using (var fill = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 100),
                Color.FromArgb(128, 140, 255), Color.FromArgb(70, 80, 226)))
                g.FillPath(fill, bubble);

            using (var white = new SolidBrush(Color.White))
            {
                float r = small ? 13 : 10;
                foreach (float x in new[] { 32f, 68f })
                {
                    if (blink) Bar(g, white, x, 40, r * 2, 5);
                    else g.FillPie(white, x - r, 34 - r, r * 2, r * 2, 0, 180); // flat eyelids: not impressed
                }
                if (eyebrow) // raised, and slightly judging
                    using (var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(pen, 59, 22, 76, 17);

                if (small)
                {
                    Bar(g, white, 50, 63, 44, 9); // a wave turns to mush at tray size, a straight mouth doesn't
                }
                else
                {
                    float[] wave = { 5, 10, 17, 8, 14, 9, 5 };
                    for (int i = 0; i < wave.Length; i++)
                        Bar(g, white, 50 + (i - 3) * 8, 64, 5, wave[i]);
                }
            }
            g.Restore(saved);
        }

        static GraphicsPath Bubble()
        {
            var p = new GraphicsPath(FillMode.Winding);
            const float left = 3, top = 3, right = 97, bottom = 85, d = 58;
            p.AddArc(left, top, d, d, 180, 90);
            p.AddArc(right - d, top, d, d, 270, 90);
            p.AddArc(right - d, bottom - d, d, d, 0, 90);
            p.AddLine(right - d / 2, bottom, 44, bottom);
            p.AddBezier(44, bottom, 37, 93, 28, 97, 19, 98); // tail
            p.AddBezier(19, 98, 22.5f, 93, 23, 88, 21.1f, 82.9f);
            p.AddArc(left, bottom - d, d, d, 112, 68);
            p.CloseFigure();
            return p;
        }

        static void Bar(Graphics g, Brush brush, float x, float y, float w, float h)
        {
            float d = Math.Min(w, h);
            using (var p = new GraphicsPath())
            {
                p.AddArc(x - w / 2, y - h / 2, d, d, 180, 90);
                p.AddArc(x + w / 2 - d, y - h / 2, d, d, 270, 90);
                p.AddArc(x + w / 2 - d, y + h / 2 - d, d, d, 0, 90);
                p.AddArc(x - w / 2, y + h / 2 - d, d, d, 90, 90);
                p.CloseFigure();
                g.FillPath(brush, p);
            }
        }
    }
}
