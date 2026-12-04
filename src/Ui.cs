using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenRaid
{
    class ModernButton : Button
    {
        public int Radius = 7;
        public bool IsAccent;
        public bool IsNav;
        public string NavKey = "";
        public bool NavActive;
        public bool NavCollapsed;
        bool _hover;
        bool _pressed;

        public ModernButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override bool ShowFocusCues { get { return false; } }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            if (_pressed) { _pressed = false; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = Parent != null ? Parent.BackColor : Theme.Current.Bg;
            using (SolidBrush pb = new SolidBrush(parentBg))
                g.FillRectangle(pb, ClientRectangle);

            if (IsNav)
            {
                PaintNav(g);
                return;
            }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (r.Width < 2 || r.Height < 2) return;

            int rad = Math.Min(Radius, Math.Min(r.Width, r.Height) / 2);
            Color baseFill = BackColor;
            if (!Enabled)
                baseFill = Ui.Mix(Theme.Current.Panel, Theme.Current.Bg, 0.45f);
            else if (_pressed)
                baseFill = Ui.Mix(baseFill, Color.Black, 0.16f);
            else if (_hover)
                baseFill = IsAccent ? Ui.Mix(baseFill, Color.White, 0.14f) : Ui.Mix(baseFill, Theme.Current.PanelAlt, 0.75f);

            Color top = Enabled ? Ui.Mix(baseFill, Color.White, IsAccent ? 0.12f : 0.05f) : baseFill;
            Color bot = Enabled ? Ui.Mix(baseFill, Color.Black, IsAccent ? 0.06f : 0.04f) : baseFill;

            using (GraphicsPath path = Ui.RoundPath(r, rad))
            using (LinearGradientBrush lb = new LinearGradientBrush(r, top, bot, 90f))
            {
                g.FillPath(lb, path);
            }

            // Subtle top inner sheen
            if (Enabled && Height >= 18)
            {
                Rectangle sheen = new Rectangle(r.X + rad, r.Y + 1, Math.Max(1, r.Width - rad * 2), 1);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(IsAccent ? 55 : 18, 255, 255, 255)))
                    g.FillRectangle(sb, sheen);
            }

            Color borderCol = FlatAppearance.BorderColor;
            if (borderCol == Color.Empty || borderCol == Color.Transparent)
                borderCol = IsAccent ? Theme.Current.Accent : Theme.Current.Border;
            if (!Enabled)
                borderCol = Ui.A(Theme.Current.Border, 100);
            else if (_hover && !IsAccent)
                borderCol = Ui.Mix(borderCol, Theme.Current.Accent, 0.35f);

            if (FlatAppearance.BorderSize > 0 || IsAccent)
                Ui.DrawRound(g, r, rad, borderCol, 1f);
            else
                Ui.DrawRound(g, r, rad, Ui.A(borderCol, 130), 1f);

            Color fg = Enabled ? ForeColor : Theme.Current.Muted;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            if (TextAlign == ContentAlignment.MiddleLeft) flags |= TextFormatFlags.Left;
            else if (TextAlign == ContentAlignment.MiddleRight) flags |= TextFormatFlags.Right;
            else flags |= TextFormatFlags.HorizontalCenter;

            Rectangle tr = new Rectangle(Padding.Left + 4, Padding.Top, Math.Max(4, Width - Padding.Horizontal - 8), Math.Max(4, Height - Padding.Vertical));
            TextRenderer.DrawText(g, Text, Font, tr, fg, flags);
        }

        void PaintNav(Graphics g)
        {
            Rectangle r = new Rectangle(8, 2, Math.Max(8, Width - 16), Math.Max(8, Height - 4));
            if (NavActive)
            {
                Ui.FillRound(g, r, 8, Ui.A(Theme.Current.Accent, 32));
                Ui.DrawRound(g, r, 8, Ui.A(Theme.Current.Accent, 96), 1f);
                Rectangle bar = new Rectangle(r.X + 1, r.Y + 7, 3, Math.Max(6, r.Height - 14));
                Ui.FillRound(g, bar, 2, Theme.Current.Accent);
            }
            else if (_hover)
            {
                Ui.FillRound(g, r, 8, Ui.A(Color.White, 12));
                Ui.DrawRound(g, r, 8, Ui.A(Color.White, 20), 1f);
            }

            Color iconColor = NavActive ? Theme.Current.Accent : (_hover ? Theme.Current.Text : Theme.Current.Muted);
            if (NavCollapsed)
            {
                Rectangle ir = new Rectangle((Width - 16) / 2, (Height - 16) / 2, 16, 16);
                Ui.DrawNavIcon(g, NavKey, ir, iconColor);
            }
            else
            {
                Rectangle ir = new Rectangle(r.X + 13, (Height - 16) / 2, 16, 16);
                Ui.DrawNavIcon(g, NavKey, ir, iconColor);
                Rectangle tr = new Rectangle(ir.Right + 11, r.Y, Math.Max(10, r.Right - ir.Right - 16), r.Height);
                TextRenderer.DrawText(g, Text, Font, tr, NavActive ? Theme.Current.Text : (_hover ? Theme.Current.Text : Theme.Current.Muted),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    class ModernComboBox : ComboBox
    {
        bool _hover;

        public ModernComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 24;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.ApplyDarkScrollbars(this);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = Parent != null ? Parent.BackColor : Theme.Current.Bg;
            using (SolidBrush pb = new SolidBrush(parentBg))
                g.FillRectangle(pb, ClientRectangle);

            Rectangle outer = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = _hover ? Theme.Current.PanelAlt : Theme.Current.Panel;
            Color border = Focused ? Theme.Current.Accent : (_hover ? Ui.Mix(Theme.Current.Border, Theme.Current.Accent, 0.35f) : Theme.Current.Border);
            Ui.FillRound(g, outer, 6, fill);
            Ui.DrawRound(g, outer, 6, border, 1f);

            string text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? GetItemText(Items[SelectedIndex]) : Text;
            Rectangle tr = new Rectangle(9, 1, Math.Max(10, Width - 30), Math.Max(10, Height - 2));
            TextRenderer.DrawText(g, text ?? "", Font, tr, Enabled ? Theme.Current.Text : Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            float cx = Width - 13f;
            float cy = Height / 2f - 1.5f;
            using (Pen cp = new Pen(Enabled ? Theme.Current.Muted : Theme.Current.Border, 1.6f))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                cp.LineJoin = LineJoin.Round;
                g.DrawLines(cp, new PointF[]
                {
                    new PointF(cx - 4f, cy),
                    new PointF(cx, cy + 4f),
                    new PointF(cx + 4f, cy)
                });
            }
        }
    }

    static class Ui
    {
        const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int EM_SETMARGINS = 0x00D3;
        const int EC_LEFTMARGIN = 0x0001;
        const int EC_RIGHTMARGIN = 0x0002;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wp, IntPtr lp);

        public static void ApplyDarkWindow(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            try
            {
                int val = 1;
                if (DwmSetWindowAttribute(f.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(f.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref val, sizeof(int));
            }
            catch { }
            ApplyDarkScrollbars(f);
        }

        public static void ApplyDarkScrollbars(Control c)
        {
            if (c == null) return;
            if (c.IsHandleCreated)
            {
                try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
                catch { }
            }
            else
            {
                c.HandleCreated += delegate
                {
                    try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
                    catch { }
                };
            }
        }

        public static GraphicsPath RoundPath(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawNavIcon(Graphics g, string key, Rectangle r, Color c)
        {
            using (Pen p = new Pen(c, 1.5f))
            using (SolidBrush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                float x = r.X, y = r.Y, w = r.Width, h = r.Height;
                if (key == "overview")
                {
                    g.DrawRectangle(p, x + 1.5f, y + 1.5f, 5.5f, 5.5f);
                    g.DrawRectangle(p, x + 9f, y + 1.5f, 5.5f, 5.5f);
                    g.DrawRectangle(p, x + 1.5f, y + 9f, 5.5f, 5.5f);
                    g.DrawRectangle(p, x + 9f, y + 9f, 5.5f, 5.5f);
                }
                else if (key == "maps")
                {
                    g.DrawPolygon(p, new PointF[] {
                        new PointF(x + 1.5f, y + 3.5f),
                        new PointF(x + 6f, y + 1.5f),
                        new PointF(x + 10.5f, y + 3.5f),
                        new PointF(x + 14.5f, y + 1.5f),
                        new PointF(x + 14.5f, y + 12.5f),
                        new PointF(x + 10.5f, y + 14.5f),
                        new PointF(x + 6f, y + 12.5f),
                        new PointF(x + 1.5f, y + 14.5f)
                    });
                    g.DrawLine(p, x + 6f, y + 1.5f, x + 6f, y + 12.5f);
                    g.DrawLine(p, x + 10.5f, y + 3.5f, x + 10.5f, y + 14.5f);
                }
                else if (key == "prep")
                {
                    g.DrawRectangle(p, x + 2.5f, y + 2f, 11f, 12.5f);
                    g.DrawLine(p, x + 5.5f, y + 6f, x + 11f, y + 6f);
                    g.DrawLine(p, x + 5.5f, y + 9.5f, x + 11f, y + 9.5f);
                    g.DrawLine(p, x + 5.5f, y + 12.5f, x + 9f, y + 12.5f);
                }
                else if (key == "quests")
                {
                    g.DrawEllipse(p, x + 1.5f, y + 1.5f, 13f, 13f);
                    g.DrawLines(p, new PointF[] {
                        new PointF(x + 5f, y + 8.2f),
                        new PointF(x + 7.2f, y + 10.5f),
                        new PointF(x + 11.5f, y + 5.5f)
                    });
                }
                else if (key == "items")
                {
                    g.DrawPolygon(p, new PointF[] {
                        new PointF(x + w / 2f, y + 1.5f),
                        new PointF(x + w - 1.5f, y + h / 2f),
                        new PointF(x + w / 2f, y + h - 1.5f),
                        new PointF(x + 1.5f, y + h / 2f)
                    });
                    g.FillEllipse(b, x + w / 2f - 1.5f, y + h / 2f - 1.5f, 3f, 3f);
                }
                else if (key == "kappa")
                {
                    PointF[] star = new PointF[10];
                    double cx = x + w / 2.0, cy = y + h / 2.0 + 0.5;
                    for (int i = 0; i < 10; i++)
                    {
                        double rad = (i % 2 == 0) ? 7.0 : 3.2;
                        double ang = -Math.PI / 2 + i * Math.PI / 5;
                        star[i] = new PointF((float)(cx + rad * Math.Cos(ang)), (float)(cy + rad * Math.Sin(ang)));
                    }
                    g.DrawPolygon(p, star);
                }
                else if (key == "bosses")
                {
                    g.DrawEllipse(p, x + 2.5f, y + 2.5f, 11f, 11f);
                    g.DrawLine(p, x + 8f, y + 1f, x + 8f, y + 4.5f);
                    g.DrawLine(p, x + 8f, y + 11.5f, x + 8f, y + 15f);
                    g.DrawLine(p, x + 1f, y + 8f, x + 4.5f, y + 8f);
                    g.DrawLine(p, x + 11.5f, y + 8f, x + 15f, y + 8f);
                    g.FillEllipse(b, x + 6.5f, y + 6.5f, 3f, 3f);
                }
                else if (key == "weapons")
                {
                    g.DrawLine(p, x + 2f, y + 13.5f, x + 13.5f, y + 2f);
                    g.DrawLine(p, x + 9.5f, y + 2f, x + 13.5f, y + 2f);
                    g.DrawLine(p, x + 13.5f, y + 2f, x + 13.5f, y + 6f);
                    g.DrawLine(p, x + 3f, y + 4f, x + 7f, y + 8f);
                }
                else
                {
                    g.DrawLine(p, x + 2f, y + 4.5f, x + 14f, y + 4.5f);
                    g.DrawLine(p, x + 2f, y + 8f, x + 14f, y + 8f);
                    g.DrawLine(p, x + 2f, y + 11.5f, x + 14f, y + 11.5f);
                    g.FillEllipse(b, x + 4f, y + 3f, 3f, 3f);
                    g.FillEllipse(b, x + 9.5f, y + 6.5f, 3f, 3f);
                    g.FillEllipse(b, x + 5.5f, y + 10f, 3f, 3f);
                }
            }
        }

        public static Font FontRegular(float size)
        {
            return UiFonts.Regular(size);
        }

        public static Font FontBold(float size)
        {
            return UiFonts.Bold(size);
        }

        public static Button Button(string text, int width)
        {
            ModernButton b = new ModernButton();
            b.Text = text;
            b.Width = width;
            b.Height = 32;
            b.Margin = new Padding(0, 0, 8, 0);
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Theme.Current.Border;
            b.BackColor = Theme.Current.Panel;
            b.ForeColor = Theme.Current.Text;
            b.Font = FontRegular(9f);
            return b;
        }

        public static Button AccentButton(string text, int width)
        {
            ModernButton b = (ModernButton)Button(text, width);
            b.IsAccent = true;
            b.BackColor = Theme.Current.Accent;
            b.ForeColor = Theme.Current.OnAccent;
            b.FlatAppearance.BorderColor = Theme.Current.Accent;
            b.Font = FontBold(9f);
            return b;
        }

        public static CheckBox Check(string text, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Checked = value;
            c.AutoSize = true;
            c.ForeColor = Theme.Current.Text;
            c.BackColor = Color.Transparent;
            c.Margin = new Padding(6, 6, 10, 0);
            c.Cursor = Cursors.Hand;
            c.Font = FontRegular(9f);
            return c;
        }

        public static Label Label(string text, float size, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            l.Font = bold ? FontBold(size) : FontRegular(size);
            return l;
        }

        public static Label Title(string text)
        {
            Label l = Label(text, 22f, Theme.Current.Text, true);
            l.Margin = new Padding(0, 0, 0, 2);
            return l;
        }

        public static Label Subtitle(string text)
        {
            Label l = Label(text, 9.5f, Theme.Current.Muted, false);
            l.Margin = new Padding(0, 0, 0, 10);
            return l;
        }

        public static TextBox SearchBox(int width)
        {
            TextBox t = new TextBox();
            t.Width = width;
            t.Height = 30;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Theme.Current.PanelAlt;
            t.ForeColor = Theme.Current.Text;
            t.Font = FontRegular(9.5f);
            t.Margin = new Padding(0, 4, 8, 0);
            t.HandleCreated += delegate
            {
                try
                {
                    SendMessage(t.Handle, EM_SETMARGINS, (IntPtr)(EC_LEFTMARGIN | EC_RIGHTMARGIN), (IntPtr)((8 << 16) | 8));
                    SetWindowTheme(t.Handle, "DarkMode_CFD", null);
                }
                catch { }
            };
            return t;
        }

        public static ComboBox Combo(int width)
        {
            ModernComboBox c = new ModernComboBox();
            c.Width = width;
            c.BackColor = Theme.Current.Panel;
            c.ForeColor = Theme.Current.Text;
            c.Font = FontRegular(9.2f);
            c.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                Color background = selected ? Theme.Current.PanelAlt : Theme.Current.Panel;
                Color foreground = c.Enabled ? Theme.Current.Text : Theme.Current.Muted;
                using (SolidBrush brush = new SolidBrush(background)) e.Graphics.FillRectangle(brush, e.Bounds);
                if (e.Index >= 0 && e.Index < c.Items.Count)
                {
                    Rectangle tr = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(4, e.Bounds.Width - 22), e.Bounds.Height);
                    TextRenderer.DrawText(e.Graphics, c.GetItemText(c.Items[e.Index]), c.Font, tr, foreground,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            };
            c.Margin = new Padding(0, 4, 8, 0);
            return c;
        }

        public static DarkList List()
        {
            DarkList l = new DarkList();
            l.BackColor = Theme.Current.Panel;
            l.Dock = DockStyle.Fill;
            return l;
        }

        public static CardPanel Card()
        {
            CardPanel p = new CardPanel();
            p.BackColor = Theme.Current.Panel;
            p.BorderColor = Theme.Current.Border;
            p.Padding = new Padding(14);
            return p;
        }

        public static void SetDoubleBuffered(Control c)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(c, true, null);
            }
            catch { }
        }

        // ------------------------------------------------------------- paint helpers

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Color A(Color c, int alpha)
        {
            return Color.FromArgb(alpha, c);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0)
            {
                p.AddRectangle(r);
                return p;
            }
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, int radius, Color color)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Rectangle r, int radius, Color color, float width)
        {
            if (r.Width <= 1 || r.Height <= 1) return;
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, p);
        }

        public static void DrawCover(Graphics g, Image img, Rectangle dest, int radius)
        {
            if (img == null || dest.Width <= 0 || dest.Height <= 0) return;
            GraphicsState state = g.Save();
            if (radius > 0)
            {
                using (GraphicsPath p = Round(dest, radius))
                    g.SetClip(p);
            }
            float s = Math.Min((float)img.Width / dest.Width, (float)img.Height / dest.Height);
            float sw = dest.Width * s;
            float sh = dest.Height * s;
            RectangleF src = new RectangleF((img.Width - sw) / 2f, (img.Height - sh) / 2f, sw, sh);
            InterpolationMode old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
            g.InterpolationMode = old;
            g.Restore(state);
        }

        public static void DrawContain(Graphics g, Image img, Rectangle dest)
        {
            if (img == null) return;
            float s = Math.Min((float)dest.Width / img.Width, (float)dest.Height / img.Height);
            int w = (int)(img.Width * s);
            int h = (int)(img.Height * s);
            Rectangle r = new Rectangle(dest.X + (dest.Width - w) / 2, dest.Y + (dest.Height - h) / 2, w, h);
            InterpolationMode old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, r);
            g.InterpolationMode = old;
        }

        public static void DrawGradient(Graphics g, Rectangle r, Color from, Color to, float angle)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (LinearGradientBrush b = new LinearGradientBrush(r, from, to, angle))
                g.FillRectangle(b, r);
        }

        public static string Money(long value)
        {
            return value.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " \u20BD";
        }

        public static string ShortNumber(long value)
        {
            if (value >= 1000000) return (value / 1000000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (value >= 1000) return (value / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static void DrawChip(Graphics g, Rectangle r, string text, Color fore, Color fill, Font font)
        {
            FillRound(g, r, r.Height / 2, fill);
            TextRenderer.DrawText(g, text, font, r, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        public static Color QuestStatusColor(int status)
        {
            if (status == 1) return Theme.Current.Warn;
            if (status == 3) return Palette.InfoBlue;
            if (status == 2) return Theme.Current.Good;
            return Theme.Current.Muted;
        }

        public static string QuestStatusText(int status)
        {
            if (status == 1) return "Активно";
            if (status == 3) return "Готово к сдаче";
            if (status == 2) return "Выполнено";
            return "Не начато";
        }
    }

    // ---------------------------------------------------------------- scroll host

    class ScrollHost : Panel
    {
        public readonly FlowLayoutPanel Flow;
        int _scroll;
        bool _dragging;
        int _dragY;
        int _dragScroll;
        public int Step = 90;

        public ScrollHost(bool topDown)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Bg;
            Flow = new FlowLayoutPanel();
            Flow.FlowDirection = topDown ? FlowDirection.TopDown : FlowDirection.LeftToRight;
            Flow.WrapContents = !topDown;
            Flow.AutoScroll = false;
            Flow.BackColor = BackColor;
            Flow.Margin = Padding.Empty;
            Flow.Padding = Padding.Empty;
            Flow.Location = Point.Empty;
            Controls.Add(Flow);
            Flow.MouseWheel += Wheel;
        }

        void Wheel(object sender, MouseEventArgs e)
        {
            ScrollBy(-e.Delta / 120 * Step);
        }

        public void Attach(Control c)
        {
            c.MouseWheel += Wheel;
            for (int i = 0; i < c.Controls.Count; i++) Attach(c.Controls[i]);
        }

        public int ViewWidth()
        {
            return Math.Max(10, Width - (NeedsScroll() ? 12 : 0));
        }

        public int ContentHeight()
        {
            if (Flow.Controls.Count == 0) return 0;
            Size pref = Flow.GetPreferredSize(new Size(Math.Max(10, Width - 12), 0));
            return pref.Height;
        }

        public bool NeedsScroll()
        {
            return ContentHeight() > Height;
        }

        public void Relayout()
        {
            Flow.Width = ViewWidth();
            Size pref = Flow.GetPreferredSize(new Size(Flow.Width, 0));
            Flow.Height = Math.Max(pref.Height, Height);
            Clamp();
            Flow.Top = -_scroll;
            Invalidate();
        }

        void Clamp()
        {
            int max = Math.Max(0, Flow.Height - Height);
            if (_scroll < 0) _scroll = 0;
            if (_scroll > max) _scroll = max;
        }

        public void ScrollBy(int dy)
        {
            _scroll += dy;
            Clamp();
            Flow.Top = -_scroll;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(BackColor))
                g.FillRectangle(b, ClientRectangle);
            if (!NeedsScroll()) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int trackH = Height - 8;
            int thumbH = Math.Max(36, (int)((float)Height / Math.Max(1, Flow.Height) * trackH));
            int max = Math.Max(1, Flow.Height - Height);
            int y = 4 + (int)((float)_scroll / max * (trackH - thumbH));
            Rectangle track = new Rectangle(Width - 8, 4, 5, trackH);
            Rectangle thumb = new Rectangle(Width - 9, y, 7, thumbH);
            Ui.FillRound(g, track, 2, Ui.A(Theme.Current.Text, 10));
            Ui.FillRound(g, thumb, 3, Ui.A(Theme.Current.Text, 42));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !NeedsScroll() || e.X < Width - 14) return;
            _dragging = true;
            _dragY = e.Y;
            _dragScroll = _scroll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            int trackH = Height - 8;
            int thumbH = Math.Max(36, (int)((float)Height / Math.Max(1, Flow.Height) * trackH));
            int max = Math.Max(1, Flow.Height - Height);
            int delta = e.Y - _dragY;
            _scroll = _dragScroll + (int)((float)delta / Math.Max(1, trackH - thumbH) * max);
            Clamp();
            Flow.Top = -_scroll;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-e.Delta / 120 * Step);
            base.OnMouseWheel(e);
        }
    }

    // ---------------------------------------------------------------- page

    class PageBase : Panel    {
        public MainForm Host;

        public PageBase(MainForm host)
        {
            Host = host;
            Dock = DockStyle.Fill;
            BackColor = Theme.Current.Bg;
            Padding = new Padding(22, 18, 22, 18);
        }

        public virtual void OnShow() { }
    }

    // ---------------------------------------------------------------- card

    class CardPanel : Panel
    {
        public Color BorderColor = Color.Gray;
        public int Radius = 10;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parent = Parent != null ? Parent.BackColor : Theme.Current.Bg;
            using (SolidBrush b = new SolidBrush(parent))
                g.FillRectangle(b, ClientRectangle);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (r.Width > 2 && r.Height > 2)
            {
                Color top = Ui.Mix(BackColor, Color.White, 0.03f);
                using (GraphicsPath path = Ui.RoundPath(r, Radius))
                using (LinearGradientBrush lb = new LinearGradientBrush(r, top, BackColor, 90f))
                    g.FillPath(lb, path);
                if (Height >= 24)
                {
                    int rad = Math.Min(Radius, r.Width / 2);
                    using (SolidBrush sheen = new SolidBrush(Color.FromArgb(14, 255, 255, 255)))
                        g.FillRectangle(sheen, r.X + rad, r.Y + 1, Math.Max(1, r.Width - rad * 2), 1);
                }
                Ui.DrawRound(g, r, Radius, BorderColor, 1f);
            }
            base.OnPaint(e);
        }
    }

    // ---------------------------------------------------------------- list

    class Row
    {
        public string Title = "";
        public string Subtitle = "";
        public string Right = "";
        public string Badge = "";
        public Color BadgeColor = Color.Empty;
        public string IconId = "";
        public string ImagePath = "";
        public Image Image;
        public object Tag;
        public bool Dim = false;
    }

    class DarkList : Control
    {
        readonly List<Row> _rows = new List<Row>();
        readonly HashSet<string> _requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int _selected = -1;
        int _hover = -1;
        readonly ToolTip _rowTip = new ToolTip();
        int _scroll;
        bool _drag;
        int _dragY;
        int _dragScroll;

        public int RowHeight = 58;
        public int ImageWidth = 40;
        public int ImageHeight = 40;
        public bool AutoSelectFirst = true;
        public bool ShowScrollbar = true;
        public string EmptyText = "Ничего не найдено";
        public Color SelectionColor = Color.Empty;
        public event EventHandler SelectionChanged;
        public event EventHandler ItemActivated;

        public DarkList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Current.Panel;
            ForeColor = Theme.Current.Text;
            Font = Ui.FontRegular(9.5f);
            Cursor = Cursors.Default;
        }

        public List<Row> Rows { get { return _rows; } }
        public int SelectedIndex { get { return _selected; } }
        public Row SelectedRow
        {
            get { return _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null; }
        }
        public object SelectedTag
        {
            get { Row r = SelectedRow; return r == null ? null : r.Tag; }
        }

        public void SetRows(List<Row> rows)
        {
            object old = SelectedTag;
            _rows.Clear();
            _hover = -1;
            _rowTip.SetToolTip(this, "");
            if (rows != null) _rows.AddRange(rows);
            _selected = -1;
            _scroll = 0;
            if (old != null)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (object.Equals(_rows[i].Tag, old)) { _selected = i; break; }
                }
            }
            if (_selected < 0 && AutoSelectFirst && _rows.Count > 0) _selected = 0;
            EnsureVisible();
            Invalidate();
        }

        public void SelectTag(object tag)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (object.Equals(_rows[i].Tag, tag))
                {
                    _selected = i;
                    EnsureVisible();
                    Invalidate();
                    RaiseSelection();
                    return;
                }
            }
        }

        void EnsureVisible()
        {
            if (_selected < 0) return;
            int top = _selected * RowHeight;
            int view = Height - (ShowScrollbar ? 10 : 0);
            if (top < _scroll) _scroll = top;
            else if (top + RowHeight > _scroll + view) _scroll = top + RowHeight - view;
            ClampScroll();
        }

        void ClampScroll()
        {
            int max = Math.Max(0, _rows.Count * RowHeight - Height + 4);
            if (_scroll < 0) _scroll = 0;
            if (_scroll > max) _scroll = max;
        }

        void RaiseSelection()
        {
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(BackColor))
                g.FillRectangle(b, ClientRectangle);

            int viewH = Height;
            int first = Math.Max(0, _scroll / RowHeight);
            int last = Math.Min(_rows.Count - 1, (_scroll + viewH) / RowHeight + 1);
            int rightPad = ShowScrollbar && NeedsScroll() ? 12 : 4;

            for (int i = first; i <= last; i++)
            {
                Row row = _rows[i];
                int y = i * RowHeight - _scroll;
                Rectangle rr = new Rectangle(2, y + 1, Width - 4, RowHeight - 2);
                if (i == _selected)
                {
                    Color sel = SelectionColor == Color.Empty ? Theme.Current.Accent : SelectionColor;
                    Ui.FillRound(g, rr, 8, Ui.A(sel, 22));
                    using (SolidBrush b = new SolidBrush(sel))
                        g.FillRectangle(b, rr.X, rr.Y + 8, 3, rr.Height - 16);
                }
                else if (i == _hover)
                {
                    Ui.FillRound(g, rr, 8, Theme.Current.PanelAlt);
                }
                else if (i % 2 == 1)
                {
                    using (SolidBrush b = new SolidBrush(Ui.Mix(BackColor, Color.White, 0.018f)))
                        g.FillRectangle(b, rr);
                }

                int x = 12;
                if (ImageWidth > 0 && ImageHeight > 0)
                {
                    Rectangle ir = new Rectangle(x, y + (RowHeight - ImageHeight) / 2, ImageWidth, ImageHeight);
                    Image img = row.Image;
                    if (img == null && row.ImagePath != "") img = Images.Get(row.ImagePath);
                    if (img == null && row.IconId != "") img = RequestIcon(row);
                    if (img != null)
                    {
                        Ui.DrawCover(g, img, ir, 6);
                        Ui.DrawRound(g, ir, 6, Ui.A(Theme.Current.Text, 18), 1f);
                    }
                    else
                    {
                        Ui.FillRound(g, ir, 6, Theme.Current.PanelAlt);
                        Ui.DrawRound(g, ir, 6, Theme.Current.Border, 1f);
                    }
                    x = ir.Right + 12;
                }

                int rightLimit = Width - rightPad - 10;
                int badgeW = 0;
                if (row.Badge != "")
                {
                    Size bs = TextRenderer.MeasureText(row.Badge, Ui.FontBold(8f));
                    badgeW = bs.Width + 16;
                    Rectangle br = new Rectangle(rightLimit - badgeW, y + (RowHeight - 20) / 2, badgeW, 20);
                    Color bc = row.BadgeColor == Color.Empty ? Theme.Current.Accent : row.BadgeColor;
                    Ui.DrawChip(g, br, row.Badge, bc, Ui.A(bc, 26), Ui.FontBold(8f));
                    rightLimit = br.X - 10;
                }
                if (row.Right != "")
                {
                    Rectangle tr = new Rectangle(x, y, rightLimit - x, RowHeight);
                    TextRenderer.DrawText(g, row.Right, Ui.FontBold(9.5f), tr,
                        row.Dim ? Theme.Current.Muted : Theme.Current.Text,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    Size rs = TextRenderer.MeasureText(row.Right, Ui.FontBold(9.5f));
                    rightLimit -= rs.Width + 18;
                }

                int tw = Math.Max(10, rightLimit - x);
                Rectangle titleR = new Rectangle(x, y + 9, tw, 22);
                Rectangle subR = new Rectangle(x, y + 30, tw, 18);
                if (ImageHeight >= 48)
                {
                    titleR = new Rectangle(x, y + 12, tw, 24);
                    subR = new Rectangle(x, y + 36, tw, 18);
                }
                TextRenderer.DrawText(g, row.Title, Ui.FontBold(10f), titleR,
                    row.Dim ? Theme.Current.Muted : Theme.Current.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if (row.Subtitle != "")
                {
                    TextRenderer.DrawText(g, row.Subtitle, Ui.FontRegular(8.5f), subR,
                        Theme.Current.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }

                using (Pen p = new Pen(Ui.A(Theme.Current.Border, 110)))
                    g.DrawLine(p, rr.X + 10, rr.Bottom, rr.Right - 10, rr.Bottom);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, Ui.FontRegular(10f),
                    ClientRectangle, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            DrawScrollbar(g);
        }

        Image RequestIcon(Row row)
        {
            // Rows are rebuilt after filtering; their icon may already be cached.
            Image cached = IconCache.GetCached(row.IconId);
            if (cached != null) return cached;
            if (_requested.Contains(row.IconId)) return null;
            _requested.Add(row.IconId);
            IconCache.LoadAsync(row.IconId, this, delegate(Image img)
            {
                row.Image = img;
                Invalidate();
            });
            return IconCache.GetCached(row.IconId);
        }

        bool NeedsScroll()
        {
            return _rows.Count * RowHeight > Height;
        }

        void DrawScrollbar(Graphics g)
        {
            if (!ShowScrollbar || !NeedsScroll()) return;
            int trackH = Height - 8;
            int thumbH = Math.Max(30, (int)((float)Height / (_rows.Count * RowHeight) * trackH));
            int max = Math.Max(1, _rows.Count * RowHeight - Height + 4);
            int y = 4 + (int)((float)_scroll / max * (trackH - thumbH));
            Rectangle track = new Rectangle(Width - 8, 4, 5, trackH);
            Rectangle thumb = new Rectangle(Width - 9, y, 7, thumbH);
            Ui.FillRound(g, track, 2, Ui.A(Theme.Current.Text, 10));
            Ui.FillRound(g, thumb, 3, Ui.A(Theme.Current.Text, 42));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= (e.Delta / 120) * RowHeight * 3;
            _hover = -1;
            _rowTip.SetToolTip(this, "");
            ClampScroll();
            Invalidate();
        }

        int HitTest(Point p)
        {
            int i = (p.Y + _scroll) / RowHeight;
            return i >= 0 && i < _rows.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = HitTest(e.Location);
            if (i != _hover)
            {
                _hover = i;
                string tip = "";
                if (i >= 0)
                {
                    Row row = _rows[i];
                    tip = row.Title;
                    if (row.Right != "") tip += "  " + row.Right;
                    if (row.Subtitle != "") tip += "\n" + row.Subtitle;
                }
                _rowTip.SetToolTip(this, tip);
                Invalidate();
            }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (_drag)
            {
                int trackH = Height - 8;
                int thumbH = Math.Max(30, (int)((float)Height / Math.Max(1, _rows.Count * RowHeight) * trackH));
                int max = Math.Max(1, _rows.Count * RowHeight - Height + 4);
                int delta = e.Y - _dragY;
                _scroll = _dragScroll + (int)((float)delta / Math.Max(1, trackH - thumbH) * max);
                ClampScroll();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            _rowTip.SetToolTip(this, "");
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _rowTip.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (ShowScrollbar && NeedsScroll() && e.X >= Width - 12)
            {
                _drag = true;
                _dragY = e.Y;
                _dragScroll = _scroll;
                return;
            }
            int i = HitTest(e.Location);
            if (i >= 0)
            {
                _selected = i;
                Invalidate();
                RaiseSelection();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _drag = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && HitTest(e.Location) >= 0 && ItemActivated != null)
                ItemActivated(this, EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.PageUp ||
                keyData == Keys.PageDown || keyData == Keys.Home || keyData == Keys.End || keyData == Keys.Enter)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_rows.Count == 0) return;
            if (e.KeyCode == Keys.Down) _selected = Math.Min(_rows.Count - 1, _selected + 1);
            else if (e.KeyCode == Keys.Up) _selected = Math.Max(0, _selected - 1);
            else if (e.KeyCode == Keys.PageDown) _selected = Math.Min(_rows.Count - 1, _selected + 8);
            else if (e.KeyCode == Keys.PageUp) _selected = Math.Max(0, _selected - 8);
            else if (e.KeyCode == Keys.Home) _selected = 0;
            else if (e.KeyCode == Keys.End) _selected = _rows.Count - 1;
            else if (e.KeyCode == Keys.Enter && ItemActivated != null)
            {
                ItemActivated(this, EventArgs.Empty);
                return;
            }
            else return;
            EnsureVisible();
            Invalidate();
            RaiseSelection();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ClampScroll();
        }
    }

    // ---------------------------------------------------------------- chips

    class Chip : Control
    {
        public bool Checked;
        public Color Accent = Color.Empty;
        public event EventHandler Changed;

        public Chip(string text, bool value)
        {
            Text = text;
            Checked = value;
            Height = 30;
            Font = Ui.FontRegular(9f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, 8, 0);
            Width = TextRenderer.MeasureText(text, Font).Width + 28;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color accent = Accent == Color.Empty ? Theme.Current.Accent : Accent;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Checked)
            {
                Ui.FillRound(g, r, Height / 2, Ui.A(accent, 34));
                Ui.DrawRound(g, r, Height / 2, Ui.A(accent, 150), 1f);
            }
            else
            {
                Ui.FillRound(g, r, Height / 2, Theme.Current.PanelAlt);
                Ui.DrawRound(g, r, Height / 2, Theme.Current.Border, 1f);
            }
            TextRenderer.DrawText(g, Text, Font, r, Checked ? accent : Theme.Current.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Invalidate();
        }
    }

    // ---------------------------------------------------------------- stat card

    class StatCard : Control
    {
        public string Caption = "";
        public string Value = "0";
        public string Hint = "";
        public string Glyph = "";
        public Color Accent = Color.Empty;

        public StatCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Panel;
            Height = 96;
            Margin = new Padding(0, 0, 12, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parent = Parent != null ? Parent.BackColor : Theme.Current.Bg;
            using (SolidBrush pb = new SolidBrush(parent))
                g.FillRectangle(pb, ClientRectangle);
            Color accent = Accent == Color.Empty ? Theme.Current.Accent : Accent;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color top = Ui.Mix(BackColor, Color.White, 0.035f);
            using (GraphicsPath path = Ui.RoundPath(r, 10))
            using (LinearGradientBrush lb = new LinearGradientBrush(r, top, BackColor, 90f))
                g.FillPath(lb, path);
            using (SolidBrush sheen = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                g.FillRectangle(sheen, r.X + 10, r.Y + 1, Math.Max(1, r.Width - 20), 1);
            Ui.DrawRound(g, r, 10, Theme.Current.Border, 1f);

            Rectangle accentPill = new Rectangle(6, 14, 3, Math.Max(12, Height - 28));
            Ui.FillRound(g, accentPill, 2, accent);

            if (Glyph != "")
            {
                Font f = Ui.FontBold(30f);
                using (SolidBrush b = new SolidBrush(Ui.A(accent, 28)))
                {
                    SizeF sz = g.MeasureString(Glyph, f);
                    g.DrawString(Glyph, f, b, Width - sz.Width - 16, (Height - sz.Height) / 2f);
                }
            }

            TextRenderer.DrawText(g, Value, Ui.FontBold(24f),
                new Rectangle(20, 12, Width - 72, 38), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Caption, Ui.FontRegular(8.8f),
                new Rectangle(21, 50, Width - 32, 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Hint != "")
            {
                TextRenderer.DrawText(g, Hint, Ui.FontRegular(8f),
                    new Rectangle(21, 68, Width - 32, 16), Ui.A(Theme.Current.Muted, 190),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    // ---------------------------------------------------------------- hero

    class HeroPanel : Control
    {
        public string ImagePath = "";
        public string Kicker = "";
        public string Title = "";
        public string Meta = "";
        public string Stat1Value = "", Stat1Caption = "";
        public string Stat2Value = "", Stat2Caption = "";

        public HeroPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Panel;
            Height = 238;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath clip = Ui.Round(r, 12))
                g.SetClip(clip);
            using (SolidBrush b = new SolidBrush(Theme.Current.PanelAlt))
                g.FillRectangle(b, r);

            Image img = ImagePath == "" ? null : Images.Get(ImagePath);
            if (img != null)
                Ui.DrawCover(g, img, r, 0);

            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height),
                Ui.A(Theme.Current.Bg, 250), Ui.A(Theme.Current.Bg, 40), 0f);
            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height),
                Ui.A(Theme.Current.Bg, 40), Ui.A(Theme.Current.Bg, 235), 90f);

            int x = 30;
            TextRenderer.DrawText(g, Kicker, Ui.FontBold(8.5f),
                new Rectangle(x, 24, Width - 60, 20), Theme.Current.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Title, Ui.FontBold(31f),
                new Rectangle(x, 42, Width - 60, 52), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Meta, Ui.FontRegular(9.5f),
                new Rectangle(x, 94, Width - 60, 22), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            int sx = Width - 300;
            DrawHeroStat(g, sx, 44, Stat1Value, Stat1Caption);
            DrawHeroStat(g, sx, 112, Stat2Value, Stat2Caption);

            g.ResetClip();
            using (SolidBrush sheen = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                g.FillRectangle(sheen, r.X + 12, r.Y + 1, Math.Max(1, r.Width - 24), 1);
            Ui.DrawRound(g, r, 12, Ui.Mix(Theme.Current.Border, Theme.Current.Text, 0.14f), 1f);
        }

        void DrawHeroStat(Graphics g, int x, int y, string value, string caption)
        {
            if (value == "") return;
            Font f = Ui.FontBold(23f);
            using (SolidBrush b = new SolidBrush(Theme.Current.Text))
                g.DrawString(value, f, b, x, y);
            TextRenderer.DrawText(g, caption, Ui.FontRegular(8.5f),
                new Rectangle(x, y + 36, 230, 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // ---------------------------------------------------------------- map card

    class MapCard : Control
    {
        public string MapKey = "";
        public string MapTitle = "";
        public int Active;
        public int Total;
        public string ImagePath = "";

        public MapCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Current.Panel;
            Height = 118;
            Margin = new Padding(0, 0, 12, 12);
        }

        bool _hover;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, r, 9, _hover ? Theme.Current.PanelAlt : BackColor);

            Rectangle imgR = new Rectangle(1, 1, Width - 2, Height - 34);
            Image img = ImagePath == "" ? null : Images.Get(ImagePath);
            using (GraphicsPath clip = Ui.Round(new Rectangle(1, 1, Width - 2, Height - 2), 9))
                g.SetClip(clip);
            if (img != null) Ui.DrawCover(g, img, imgR, 0);
            Ui.DrawGradient(g, imgR, Ui.A(Theme.Current.Bg, 30), Ui.A(Theme.Current.Bg, 220), 90f);
            g.ResetClip();

            TextRenderer.DrawText(g, MapTitle, Ui.FontBold(11f),
                new Rectangle(12, Height - 54, Width - 24, 22), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string counts = Active + " активных  ·  " + Total + " всего";
            TextRenderer.DrawText(g, counts, Ui.FontRegular(8.2f),
                new Rectangle(12, Height - 32, Width - 24, 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (Total > 0)
            {
                Rectangle bar = new Rectangle(12, Height - 12, Width - 24, 3);
                Ui.FillRound(g, bar, 2, Ui.A(Theme.Current.Text, 24));
                int w = (int)(bar.Width * Math.Min(1f, (float)Active / Total));
                if (w > 0) Ui.FillRound(g, new Rectangle(bar.X, bar.Y, w, bar.Height), 2, Theme.Current.Accent);
            }

            if (Active > 0)
            {
                string badge = Active.ToString(CultureInfo.InvariantCulture);
                Size bs = TextRenderer.MeasureText(badge, Ui.FontBold(8.5f));
                Rectangle br = new Rectangle(Width - bs.Width - 26, 10, bs.Width + 16, 20);
                Ui.DrawChip(g, br, badge, Theme.Current.OnAccent, Theme.Current.Accent, Ui.FontBold(8.5f));
            }

            Ui.DrawRound(g, r, 9, _hover ? Ui.A(Theme.Current.Accent, 110) : Theme.Current.Border, 1f);
        }
    }

    // ---------------------------------------------------------------- map tab

    class MapTab : Control
    {
        public string MapKey = "";
        public string MapTitle = "";
        public string ImagePath = "";
        public bool Selected;

        public MapTab()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 32;
            Width = 142;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 0, 3);
            BackColor = Theme.Current.Panel;
        }

        bool _hover;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = Selected ? Ui.A(Theme.Current.Accent, 26) : (_hover ? Theme.Current.PanelAlt : BackColor);
            Ui.FillRound(g, r, 8, bg);
            if (Selected)
                using (SolidBrush b = new SolidBrush(Theme.Current.Accent))
                    g.FillRectangle(b, 1, 10, 3, Height - 20);

            using (SolidBrush dot = new SolidBrush(Selected ? Theme.Current.Accent : Theme.Current.Muted))
                g.FillRectangle(dot, 10, 13, 5, 5);
            TextRenderer.DrawText(g, MapTitle, Ui.FontRegular(9f),
                new Rectangle(23, 0, Width - 29, Height), Selected ? Theme.Current.Text : Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Ui.DrawRound(g, r, 8, Selected ? Ui.A(Theme.Current.Accent, 120) : Theme.Current.Border, 1f);
        }
    }

    // ---------------------------------------------------------------- kappa card

    class KappaCard : Control
    {
        public string ItemId = "";
        public string ItemName = "";
        public string ItemShort = "";
        public int Count = 1;
        public bool Checked;
        public Image ItemImage;
        public event EventHandler Changed;

        public KappaCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 112;
            Width = 224;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 10, 10);
            BackColor = Theme.Current.Panel;
        }

        bool _hover;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, r, 9, Checked ? Ui.A(Theme.Current.Good, 16) : (_hover ? Theme.Current.PanelAlt : BackColor));

            Rectangle ir = new Rectangle(10, 14, 84, 84);
            Ui.FillRound(g, ir, 7, Ui.A(Theme.Current.Bg, 110));
            Image img = ItemImage;
            if (img == null && ItemId != "")
            {
                img = IconCache.GetCached(ItemId);
                if (img == null && !_asked)
                {
                    _asked = true;
                    IconCache.LoadAsync(ItemId, this, delegate(Image got)
                    {
                        ItemImage = got;
                        Invalidate();
                    });
                }
            }
            if (img != null) Ui.DrawContain(g, img, new Rectangle(ir.X + 8, ir.Y + 8, ir.Width - 16, ir.Height - 16));

            int tx = 104;
            TextRenderer.DrawText(g, ItemName, Ui.FontBold(8.8f),
                new Rectangle(tx, 14, Width - tx - 12, 52), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            string sub = ItemShort;
            if (Count > 1) sub += "  ×" + Count;
            TextRenderer.DrawText(g, sub, Ui.FontRegular(8.2f),
                new Rectangle(tx, Height - 34, Width - tx - 12, 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle cb = new Rectangle(Width - 30, 10, 20, 20);
            if (Checked)
            {
                Ui.FillRound(g, cb, 10, Theme.Current.Good);
                using (Pen p = new Pen(Theme.Current.OnAccent, 2f))
                {
                    g.DrawLine(p, cb.X + 5, cb.Y + 10, cb.X + 9, cb.Y + 14);
                    g.DrawLine(p, cb.X + 9, cb.Y + 14, cb.X + 15, cb.Y + 6);
                }
            }
            else
            {
                Ui.DrawRound(g, cb, 10, Ui.A(Theme.Current.Text, 70), 1.4f);
            }

            Ui.DrawRound(g, r, 9, Checked ? Ui.A(Theme.Current.Good, 130) : Theme.Current.Border, 1f);
        }

        bool _asked;
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
    }

    // ---------------------------------------------------------------- boss card

    class BossCard : Control
    {
        public string BossName = "";
        public string Maps = "";
        public string MapImagePath = "";
        public string PortraitPath = "";
        public int Hp;
        public int Chance;
        public string MapKey = "";

        public BossCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 226;
            Width = 360;
            Margin = new Padding(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            BackColor = Theme.Current.Panel;
        }

        bool _hover;
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, r, 10, _hover ? Theme.Current.PanelAlt : BackColor);

            using (GraphicsPath clip = Ui.Round(r, 10))
                g.SetClip(clip);

            Image bg = MapImagePath == "" ? null : Images.Get(MapImagePath);
            if (bg != null) Ui.DrawCover(g, bg, new Rectangle(0, 0, Width, Height), 0);
            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height), Ui.A(Theme.Current.Bg, 200), Ui.A(Theme.Current.Bg, 245), 90f);
            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height), Ui.A(Theme.Current.Bg, 230), Ui.A(Theme.Current.Bg, 90), 0f);

            Image portrait = PortraitPath == "" ? null : Images.Get(PortraitPath);
            if (portrait != null)
            {
                Rectangle pr = new Rectangle(Width - 150, 12, 138, 138);
                Ui.DrawCover(g, portrait, pr, 8);
                Ui.DrawRound(g, pr, 8, Ui.A(Theme.Current.Text, 26), 1f);
            }
            else
            {
                Font f = Ui.FontBold(64f);
                using (SolidBrush b = new SolidBrush(Ui.A(Theme.Current.Accent, 55)))
                    g.DrawString("☠", f, b, Width - 138, 28);
            }

            TextRenderer.DrawText(g, BossName, Ui.FontBold(18f),
                new Rectangle(18, 18, Width - 180, 34), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string chance = Chance > 0 ? "на отметках до " + Chance + "%" : "шанс неизвестен";
            Rectangle cr = new Rectangle(18, 56, 148, 22);
            Ui.DrawChip(g, cr, chance, Theme.Current.Warn, Ui.A(Theme.Current.Warn, 30), Ui.FontBold(8.2f));

            TextRenderer.DrawText(g, Hp > 0 ? Hp + " HP" : "HP нет данных", Ui.FontRegular(9f),
                new Rectangle(18, 86, Width - 190, 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            Rectangle bar = new Rectangle(18, 110, Width - 190, 5);
            Ui.FillRound(g, bar, 3, Ui.A(Theme.Current.Text, 22));
            if (Hp > 0)
            {
                int w = (int)(bar.Width * Math.Min(1f, Hp / 1700f));
                Ui.FillRound(g, new Rectangle(bar.X, bar.Y, Math.Max(6, w), bar.Height), 3, Theme.Current.Bad);
            }

            TextRenderer.DrawText(g, Maps, Ui.FontRegular(8.4f),
                new Rectangle(18, Height - 46, Width - 36, 34), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            g.ResetClip();
            Ui.DrawRound(g, r, 10, _hover ? Ui.A(Theme.Current.Accent, 110) : Theme.Current.Border, 1f);
        }
    }

    // ---------------------------------------------------------------- progress

    class ThinProgress : Control
    {
        public int Value;
        public int Max = 100;
        public Color BarColor = Color.Empty;

        public ThinProgress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 8;
            BackColor = Theme.Current.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width, Height);
            Ui.FillRound(g, r, Height / 2, Ui.A(Theme.Current.Text, 22));
            if (Max > 0 && Value > 0)
            {
                int w = (int)(Width * Math.Min(1f, (float)Value / Max));
                Ui.FillRound(g, new Rectangle(0, 0, Math.Max(Height, w), Height), Height / 2,
                    BarColor == Color.Empty ? Theme.Current.Accent : BarColor);
            }
        }
    }

    // ---------------------------------------------------------------- image header

    class ImageHeader : Control
    {
        public string ImagePath = "";
        public string Kicker = "";
        public string Title = "";
        public string Subtitle = "";
        public string Badge = "";
        public Color BadgeColor = Color.Empty;

        public ImageHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 176;
            BackColor = Theme.Current.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath clip = Ui.Round(r, 9))
                g.SetClip(clip);
            using (SolidBrush b = new SolidBrush(Theme.Current.PanelAlt))
                g.FillRectangle(b, r);
            Image img = ImagePath == "" ? null : Images.Get(ImagePath);
            if (img != null) Ui.DrawCover(g, img, r, 0);
            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height), Ui.A(Theme.Current.Bg, 30), Ui.A(Theme.Current.Bg, 245), 90f);
            Ui.DrawGradient(g, new Rectangle(0, 0, Width, Height), Ui.A(Theme.Current.Bg, 60), Ui.A(Theme.Current.Bg, 210), 0f);

            if (Kicker != "")
                TextRenderer.DrawText(g, Kicker, Ui.FontBold(8f),
                    new Rectangle(18, Height - 78, Width - 36, 18), Theme.Current.Accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Title, Ui.FontBold(18f),
                new Rectangle(18, Height - 60, Width - 36, 30), Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Subtitle != "")
                TextRenderer.DrawText(g, Subtitle, Ui.FontRegular(8.8f),
                    new Rectangle(18, Height - 29, Width - 36, 20), Theme.Current.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (Badge != "")
            {
                Size bs = TextRenderer.MeasureText(Badge, Ui.FontBold(8.5f));
                Rectangle br = new Rectangle(Width - bs.Width - 34, 14, bs.Width + 18, 22);
                Color bc = BadgeColor == Color.Empty ? Theme.Current.Accent : BadgeColor;
                Ui.DrawChip(g, br, Badge, bc, Ui.A(bc, 40), Ui.FontBold(8.5f));
            }
            g.ResetClip();
            Ui.DrawRound(g, r, 9, Ui.A(Theme.Current.Text, 22), 1f);
        }
    }

    // ---------------------------------------------------------------- round avatar

    class RoundAvatar : Control
    {
        public string ImagePath = "";
        public string Fallback = "?";

        public RoundAvatar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = 40;
            Height = 40;
            BackColor = Theme.Current.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Image img = ImagePath == "" ? null : Images.Get(ImagePath);
            if (img != null)
            {
                Ui.DrawCover(g, img, r, Width / 2);
            }
            else
            {
                Ui.FillRound(g, r, Width / 2, Theme.Current.PanelAlt);
                TextRenderer.DrawText(g, Fallback, Ui.FontBold(Width / 3f), r, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            Ui.DrawRound(g, r, Width / 2, Ui.A(Theme.Current.Text, 26), 1f);
        }
    }

    // ---------------------------------------------------------------- item preview

    class ItemPreview : Control
    {
        public string IconId = "";
        public string ItemName = "";
        public Image Image;

        public ItemPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Panel;
        }

        public void Load()
        {
            string requestedId = IconId;
            Image = requestedId == "" ? null : IconCache.GetCached(requestedId);
            if (Image == null && requestedId != "" && _pendingId != requestedId)
            {
                _pendingId = requestedId;
                IconCache.LoadAsync(requestedId, this, delegate(Image img)
                {
                    if (_pendingId == requestedId) _pendingId = "";
                    if (IconId != requestedId) return;
                    Image = img;
                    Invalidate();
                });
            }
            Invalidate();
        }

        string _pendingId = "";
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, r, 10, Ui.Mix(Theme.Current.Panel, Theme.Current.Bg, 0.45f));
            using (Pen p = new Pen(Ui.A(Theme.Current.Text, 8)))
            {
                for (int x = 24; x < Width; x += 24) g.DrawLine(p, x, 6, x, Height - 6);
                for (int y = 24; y < Height; y += 24) g.DrawLine(p, 6, y, Width - 6, y);
            }
            if (Image != null)
                Ui.DrawContain(g, Image, new Rectangle(18, 18, Width - 36, Height - 36));
            Ui.DrawRound(g, r, 10, Theme.Current.Border, 1f);
        }
    }


    // ---------------------------------------------------------------- local images

    static class Images
    {
        public static string Root = "";
        static readonly Dictionary<string, Image> Cache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();
        static readonly Queue<string> Order = new Queue<string>();
        const int Limit = 90;

        public static string Path(string relative)
        {
            if (Root == "" || relative == "") return "";
            return System.IO.Path.Combine(Root, relative);
        }

        public static Image Get(string path)
        {
            if (path == "") return null;
            lock (Sync)
            {
                Image img;
                if (Cache.TryGetValue(path, out img)) return img;
            }
            if (!System.IO.File.Exists(path)) return null;
            try
            {
                using (System.IO.FileStream fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    Image copy = new Bitmap(src);
                    lock (Sync)
                    {
                        Cache[path] = copy;
                        Order.Enqueue(path);
                        while (Order.Count > Limit)
                        {
                            string old = Order.Dequeue();
                            if (old != path)
                            {
                                Image gone;
                                if (Cache.TryGetValue(old, out gone))
                                {
                                    Cache.Remove(old);
                                    gone.Dispose();
                                }
                            }
                        }
                    }
                    return copy;
                }
            }
            catch { return null; }
        }

        public static Image Quest(string id)
        {
            return Get(QuestPath(id));
        }

        public static Image Map(string key)
        {
            return Get(MapPath(key));
        }

        public static Image Trader(string name, DataStore data)
        {
            return Get(TraderPath(name, data));
        }

        public static Image Boss(string slug)
        {
            return Get(BossPath(slug));
        }

        public static Image Marker(string name)
        {
            return Get(Path("raidos\\markers\\" + name + ".png"));
        }

        public static string QuestPath(string id)
        {
            string jpg = Path("img\\quest\\" + id + ".jpg");
            if (System.IO.File.Exists(jpg)) return jpg;
            string png = Path("img\\quest\\" + id + ".png");
            return System.IO.File.Exists(png) ? png : jpg;
        }

        public static string MapPath(string key)
        {
            return Path("img\\maps\\" + key + ".jpg");
        }

        public static string TraderPath(string name, DataStore data)
        {
            if (data == null) return "";
            string file;
            if (!data.Traders.TryGetValue(name, out file)) return "";
            return Path("img\\traders\\" + file);
        }

        public static string BossPath(string slug)
        {
            if (string.IsNullOrEmpty(slug)) return "";
            return Path("img\\bosses\\" + slug + ".jpg");
        }
    }
}
