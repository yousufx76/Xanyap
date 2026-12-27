using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Xanyap
{
    /// <summary>The app's own menu: dark, rounded, with a blurple highlight.</summary>
    sealed class DarkMenu : ContextMenuStrip
    {
        static int closedAt;
        readonly float scale;

        public DarkMenu(float scale)
        {
            this.scale = scale;
            Renderer = new Painter(scale);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Padding = new Padding((int)(4 * scale));
            DropShadowEnabled = true;
        }

        /// <summary>True right after a menu closed, so clicking its button again closes it instead of reopening it.</summary>
        public static bool JustClosed { get { return unchecked(Environment.TickCount - closedAt) < 200; } }

        public ToolStripMenuItem Add(string text, bool ticked, Action click)
        {
            var item = new ToolStripMenuItem(text.Replace("&", "&&"), null, delegate { click(); })
            {
                Checked = ticked,
                Padding = new Padding(0, (int)(4 * scale), 0, (int)(4 * scale))
            };
            Items.Add(item);
            return item;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            closedAt = Environment.TickCount;
            base.OnClosed(e);
        }

        sealed class Painter : ToolStripRenderer
        {
            readonly float scale;
            public Painter(float scale) { this.scale = scale; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Card); }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (var pen = new Pen(Theme.Button)) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(new RectangleF(3 * scale, 1, e.Item.Width - 6 * scale, e.Item.Height - 2), 5 * scale))
                using (var b = new SolidBrush(Theme.Blurple)) e.Graphics.FillPath(b, path);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float x = e.ImageRectangle.X + e.ImageRectangle.Width / 2f, y = e.Item.Height / 2f;
                using (var pen = new Pen(Theme.Text, 2 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    e.Graphics.DrawLines(pen, new[]
                    {
                        new PointF(x - 4.5f * scale, y), new PointF(x - 1.5f * scale, y + 3.5f * scale), new PointF(x + 4.5f * scale, y - 3.5f * scale)
                    });
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var row = new Rectangle(e.TextRectangle.X, 0, e.Item.Width - e.TextRectangle.X, e.Item.Height);
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, row, e.Item.Enabled ? Theme.Text : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(Theme.Button)) e.Graphics.DrawLine(pen, 8 * scale, y, e.Item.Width - 8 * scale, y);
            }
        }
    }

    /// <summary>A drop-down list that uses DarkMenu. The Windows one repaints itself on hover and flickers.</summary>
    sealed class PickList : Control
    {
        readonly float scale;
        readonly List<string> items = new List<string>();
        int selected;
        bool hover;
        public event Action Picked;

        public PickList(float scale)
        {
            this.scale = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ComboBox;
        }

        public List<string> Items { get { return items; } }

        public int SelectedIndex
        {
            get { return selected; }
            set { selected = value; Text = AccessibleDescription = items[value]; Invalidate(); }
        }

        void Open()
        {
            if (DarkMenu.JustClosed) return;
            var menu = new DarkMenu(scale) { MinimumSize = new Size(Width, 0) };
            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                var item = menu.Add(items[i], i == selected, delegate
                {
                    SelectedIndex = index;
                    if (Picked != null) Picked();
                });
                item.AutoSize = false; // fill the row, so the highlight does too
                item.Size = new Size(Width - menu.Padding.Horizontal, menu.Font.Height + (int)(12 * scale));
            }
            menu.Show(this, new Point(0, Height + (int)(4 * scale)));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Open(); }
        protected override bool IsInputKey(Keys key) { return key == Keys.Down || key == Keys.Enter || base.IsInputKey(key); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Open();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            using (var path = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 6 * scale))
            {
                using (var b = new SolidBrush(hover ? Theme.CardHover : Theme.Card)) g.FillPath(b, path);
                if (Focused && ShowFocusCues) using (var ring = new Pen(Theme.Wave, 1.5f * scale)) g.DrawPath(ring, path);
            }
            float x = Width - 17 * scale, y = Height / 2f, d = 4 * scale;
            using (var pen = new Pen(Theme.Muted, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(x - d, y - d / 2), new PointF(x, y + d / 2), new PointF(x + d, y - d / 2) });
            int left = (int)(10 * scale);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, (int)(Width - 30 * scale) - left, Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
