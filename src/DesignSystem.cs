using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenRaid
{
    static class UiFonts
    {
        static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>(StringComparer.Ordinal);
        static readonly object Sync = new object();
        static readonly PrivateFontCollection PrivateFonts = new PrivateFontCollection();
        static FontFamily _family;
        static bool _fontInitialized;
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern int AddFontResourceEx(string filename, uint flags, IntPtr reserved);

        static void EnsureFont()
        {
            if (_fontInitialized) return;
            _fontInitialized = true;
            string[] dirs = {
                Path.GetFullPath(Path.Combine(Application.StartupPath, "..", "data", "fonts")),
                Path.Combine(Application.StartupPath, "data", "fonts")
            };
            foreach (string dir in dirs)
            {
                string regular = Path.Combine(dir, "Inter-Regular.ttf");
                if (!File.Exists(regular)) continue;
                try
                {
                    string[] names = { "Inter-Regular.ttf", "Inter-Bold.ttf", "Inter-Italic.ttf" };
                    foreach (string name in names)
                    {
                        string path = Path.Combine(dir, name);
                        if (!File.Exists(path)) continue;
                        PrivateFonts.AddFontFile(path);
                        AddFontResourceEx(path, 0x10, IntPtr.Zero); // FR_PRIVATE for WinForms/GDI text
                    }
                    foreach (FontFamily family in PrivateFonts.Families)
                        if (family.Name.IndexOf("Inter", StringComparison.OrdinalIgnoreCase) >= 0) { _family = family; break; }
                    if (_family != null) return;
                }
                catch (Exception) { _family = null; }
            }
        }

        public static Font Get(float size, FontStyle style)
        {
            string key = size.ToString("0.##", CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (Sync)
            {
                Font f;
                if (Cache.TryGetValue(key, out f)) return f;
                EnsureFont();
                try { f = _family == null ? new Font("Segoe UI", size, style, GraphicsUnit.Point) : new Font(_family, size, style, GraphicsUnit.Point); }
                catch (Exception) { f = new Font("Segoe UI", size, style, GraphicsUnit.Point); }
                Cache[key] = f;
                return f;
            }
        }

        public static Font Regular(float size) { return Get(size, FontStyle.Regular); }
        public static Font Bold(float size) { return Get(size, FontStyle.Bold); }
        public static Font Italic(float size) { return Get(size, FontStyle.Italic); }
    }

    static class Palette
    {
        public static Color PmcGreen { get { return Color.FromArgb(72, 224, 120); } }
        public static Color ScavAmber { get { return Color.FromArgb(245, 198, 56); } }
        public static Color SharedCyan { get { return Color.FromArgb(76, 196, 245); } }
        public static Color QuestGold { get { return Color.FromArgb(245, 188, 72); } }
        public static Color QuestAltCyan { get { return Color.FromArgb(108, 206, 240); } }
        public static Color KeyViolet { get { return Color.FromArgb(196, 138, 255); } }
        public static Color SwitchElectric { get { return Color.FromArgb(255, 214, 70); } }
        public static Color TransitSky { get { return Color.FromArgb(106, 178, 255); } }
        public static Color BossCrimson { get { return Color.FromArgb(242, 86, 98); } }
        public static Color HazardRed { get { return Color.FromArgb(232, 72, 72); } }
        public static Color InfoBlue { get { return Color.FromArgb(104, 178, 242); } }

        public static Color Surface { get { return Theme.Current != null ? Theme.Current.Panel : Color.FromArgb(22, 27, 19); } }
        public static Color Elevated { get { return Theme.Current != null ? Theme.Current.PanelAlt : Color.FromArgb(29, 35, 25); } }
        public static Color BorderSubtle { get { return Theme.Current != null ? Ui.A(Theme.Current.Border, 140) : Color.Gray; } }
        public static Color AccentSoft { get { return Theme.Current != null ? Ui.A(Theme.Current.Accent, 28) : Color.Gray; } }
    }

    class TabItem
    {
        public string Key;
        public string Title;
        public string Badge = "";
        public Color BadgeColor = Color.Empty;
        public Rectangle HitRect;
    }

    class SegmentedTabs : Control
    {
        readonly List<TabItem> _tabs = new List<TabItem>();
        int _selected = 0;
        int _hover = -1;
        public event EventHandler SelectedChanged;

        public SegmentedTabs()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 36;
            Cursor = Cursors.Hand;
            BackColor = Theme.Current.Panel;
        }

        public void SetTabs(params TabItem[] items)
        {
            string prevKey = SelectedKey;
            _tabs.Clear();
            if (items != null) _tabs.AddRange(items);
            _selected = 0;
            if (!string.IsNullOrEmpty(prevKey))
            {
                for (int i = 0; i < _tabs.Count; i++)
                    if (string.Equals(_tabs[i].Key, prevKey, StringComparison.OrdinalIgnoreCase)) { _selected = i; break; }
            }
            Invalidate();
        }

        public void UpdateBadge(string key, string badge)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (string.Equals(_tabs[i].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (_tabs[i].Badge != (badge ?? ""))
                    {
                        _tabs[i].Badge = badge ?? "";
                        Invalidate();
                    }
                    return;
                }
            }
        }

        public string SelectedKey
        {
            get { return _selected >= 0 && _selected < _tabs.Count ? _tabs[_selected].Key : ""; }
        }

        public void SelectKey(string key)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (string.Equals(_tabs[i].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (_selected != i)
                    {
                        _selected = i;
                        Invalidate();
                        if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
                    }
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle outer = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, outer, 8, Theme.Current.Bg);
            Ui.DrawRound(g, outer, 8, Theme.Current.Border, 1f);

            int count = _tabs.Count;
            if (count == 0) return;
            int pad = 3;
            float tabW = (float)(Width - pad * 2) / count;
            Font fontReg = UiFonts.Regular(8.8f);
            Font fontBold = UiFonts.Bold(8.8f);
            Font fontBadge = UiFonts.Bold(7.6f);

            for (int i = 0; i < count; i++)
            {
                int x = pad + (int)Math.Round(i * tabW);
                int nextX = pad + (int)Math.Round((i + 1) * tabW);
                Rectangle r = new Rectangle(x, pad, Math.Max(10, nextX - x - (i < count - 1 ? 2 : 0)), Height - pad * 2);
                _tabs[i].HitRect = r;
                bool sel = i == _selected;
                bool hov = i == _hover && !sel;
                if (sel)
                {
                    Ui.FillRound(g, r, 6, Theme.Current.PanelAlt);
                    Ui.DrawRound(g, r, 6, Ui.A(Theme.Current.Accent, 120), 1f);
                }
                else if (hov)
                {
                    Ui.FillRound(g, r, 6, Ui.A(Theme.Current.PanelAlt, 140));
                }

                TabItem t = _tabs[i];
                Color fg = sel ? Theme.Current.Text : Theme.Current.Muted;
                if (!string.IsNullOrEmpty(t.Badge))
                {
                    Size bs = TextRenderer.MeasureText(t.Badge, fontBadge);
                    int bw = Math.Max(18, bs.Width + 10);
                    int textW = Math.Max(10, r.Width - bw - 10);
                    Rectangle tr = new Rectangle(r.X + 4, r.Y, textW, r.Height);
                    TextRenderer.DrawText(g, t.Title, sel ? fontBold : fontReg, tr, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    Rectangle br = new Rectangle(r.Right - bw - 5, r.Y + (r.Height - 17) / 2, bw, 17);
                    Color bc = t.BadgeColor != Color.Empty ? t.BadgeColor : (sel ? Theme.Current.Accent : Theme.Current.Muted);
                    Ui.DrawChip(g, br, t.Badge, sel ? bc : Theme.Current.Muted, Ui.A(bc, sel ? 34 : 20), fontBadge);
                }
                else
                {
                    TextRenderer.DrawText(g, t.Title, sel ? fontBold : fontReg, r, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = -1;
            for (int i = 0; i < _tabs.Count; i++)
                if (_tabs[i].HitRect.Contains(e.Location)) { h = i; break; }
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i].HitRect.Contains(e.Location))
                {
                    if (_selected != i)
                    {
                        _selected = i;
                        Invalidate();
                        if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
                    }
                    return;
                }
            }
        }
    }

    class FilterPill : Control
    {
        public bool Checked;
        public Color Accent = Color.Empty;
        public Color DotColor = Color.Empty;
        public string CountText = "";
        public event EventHandler Changed;
        bool _hover;

        public FilterPill(string text, bool value, Color dotColor)
        {
            Text = text;
            Checked = value;
            DotColor = dotColor;
            Height = 26;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, 5, 5);
            AutoFitWidth();
        }

        public void AutoFitWidth()
        {
            Font f = UiFonts.Regular(8.4f);
            int w = TextRenderer.MeasureText(Text, f).Width + 18;
            if (DotColor != Color.Empty) w += 11;
            if (!string.IsNullOrEmpty(CountText)) w += TextRenderer.MeasureText(CountText, UiFonts.Bold(7.8f)).Width + 8;
            Width = Math.Max(54, w);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color accent = Accent != Color.Empty ? Accent : (DotColor != Color.Empty ? DotColor : Theme.Current.Accent);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = Checked ? Ui.A(accent, _hover ? 44 : 30) : (_hover ? Theme.Current.PanelAlt : Theme.Current.Bg);
            Color border = Checked ? Ui.A(accent, 150) : Theme.Current.Border;
            Ui.FillRound(g, r, Height / 2, fill);
            Ui.DrawRound(g, r, Height / 2, border, 1f);

            int x = 9;
            if (DotColor != Color.Empty)
            {
                Color dc = Checked ? DotColor : Ui.A(DotColor, 95);
                using (SolidBrush db = new SolidBrush(dc))
                    g.FillEllipse(db, x, (Height - 7) / 2f, 7f, 7f);
                x += 11;
            }
            int rightPad = 7;
            if (!string.IsNullOrEmpty(CountText))
            {
                Font cf = UiFonts.Bold(7.8f);
                Size cs = TextRenderer.MeasureText(CountText, cf);
                Rectangle cr = new Rectangle(Width - cs.Width - 9, 0, cs.Width + 2, Height);
                TextRenderer.DrawText(g, CountText, cf, cr, Checked ? accent : Theme.Current.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                rightPad += cs.Width + 4;
            }
            Rectangle tr = new Rectangle(x, 0, Math.Max(8, Width - x - rightPad), Height);
            TextRenderer.DrawText(g, Text, UiFonts.Regular(8.4f), tr, Checked ? Theme.Current.Text : Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    enum BannerKind { Info, Warn, Bad, Good }

    class BannerAlert : Control
    {
        public BannerKind Kind = BannerKind.Info;
        public string Message = "";
        public string ActionText = "";
        public event EventHandler ActionClick;
        Rectangle _actionRect;
        bool _hoverAction;

        public BannerAlert()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 36;
            BackColor = Theme.Current.Panel;
        }

        Color KindColor()
        {
            if (Kind == BannerKind.Warn) return Theme.Current.Warn;
            if (Kind == BannerKind.Bad) return Theme.Current.Bad;
            if (Kind == BannerKind.Good) return Theme.Current.Good;
            return Palette.InfoBlue;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = KindColor();
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Ui.FillRound(g, r, 7, Ui.A(c, 22));
            Ui.DrawRound(g, r, 7, Ui.A(c, 110), 1f);

            int textRight = Width - 10;
            if (!string.IsNullOrEmpty(ActionText))
            {
                Font bf = UiFonts.Bold(8.2f);
                Size bs = TextRenderer.MeasureText(ActionText, bf);
                int bw = bs.Width + 18;
                _actionRect = new Rectangle(Width - bw - 8, (Height - 24) / 2, bw, 24);
                Ui.FillRound(g, _actionRect, 5, _hoverAction ? Ui.A(c, 65) : Ui.A(c, 40));
                Ui.DrawRound(g, _actionRect, 5, Ui.A(c, 160), 1f);
                TextRenderer.DrawText(g, ActionText, bf, _actionRect, Theme.Current.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                textRight = _actionRect.X - 8;
            }
            else _actionRect = Rectangle.Empty;

            Rectangle tr = new Rectangle(10, 2, Math.Max(10, textRight - 10), Height - 4);
            TextRenderer.DrawText(g, Message, UiFonts.Regular(8.4f), tr, Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = !_actionRect.IsEmpty && _actionRect.Contains(e.Location);
            Cursor = h ? Cursors.Hand : Cursors.Default;
            if (h != _hoverAction) { _hoverAction = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverAction) { _hoverAction = false; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !_actionRect.IsEmpty && _actionRect.Contains(e.Location))
                if (ActionClick != null) ActionClick(this, EventArgs.Empty);
        }
    }
}
