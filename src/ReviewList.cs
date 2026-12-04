using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenRaid
{
    // Scrollable review list retaining the source object for safe import previews.
    sealed class ReviewList : Control
    {
        sealed class Entry { public object Value; public bool Checked; }
        readonly List<Entry> _entries = new List<Entry>();
        readonly VScrollBar _scroll = new VScrollBar();
        int _selected = -1, _hover = -1, _checkedCount;
        public event EventHandler CheckedCountChanged;
        public int CheckedCount { get { return _checkedCount; } }
        void NotifyCount() { if (CheckedCountChanged != null) CheckedCountChanged(this, EventArgs.Empty); }
        readonly ToolTip _tip = new ToolTip();
        const int RowHeight = 48;
        public bool CheckOnClick = true;
        public IEnumerable<object> CheckedItems { get { foreach (Entry e in _entries) if (e.Checked) yield return e.Value; } }
        public int Count { get { return _entries.Count; } }
        public ReviewList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Current.Panel; ForeColor = Theme.Current.Text; TabStop = true; AccessibleName = "Список изменений для проверки";
            _scroll.Dock = DockStyle.Right; _scroll.Scroll += delegate { Invalidate(); }; _scroll.ValueChanged += delegate { _hover = -1; _tip.Hide(this); Invalidate(); }; Controls.Add(_scroll);
            Ui.ApplyDarkScrollbars(_scroll);
        }
        public void Add(object value, bool selected) { _entries.Add(new Entry { Value = value, Checked = selected }); if (selected) _checkedCount++; UpdateScroll(); Invalidate(); NotifyCount(); }
        public void Clear() { _entries.Clear(); _selected = -1; _checkedCount = 0; _scroll.Value = 0; UpdateScroll(); Invalidate(); NotifyCount(); }
        void UpdateScroll()
        {
            int visible = Math.Max(1, ClientSize.Height / RowHeight);
            _scroll.Visible = _entries.Count > visible;
            _scroll.Minimum = 0; _scroll.LargeChange = visible; _scroll.SmallChange = 1;
            _scroll.Maximum = Math.Max(0, _entries.Count - 1);
            int maximum = Math.Max(0, _scroll.Maximum - _scroll.LargeChange + 1);
            if (_scroll.Value > maximum) _scroll.Value = maximum;
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateScroll(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (_entries.Count == 0)
            {
                TextRenderer.DrawText(e.Graphics, "Нет изменений для отображения", Ui.FontRegular(9f), ClientRectangle, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix); return;
            }
            int first = _scroll.Visible ? _scroll.Value : 0;
            int width = ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0);
            for (int i = first; i < _entries.Count && (i-first)*RowHeight < Height; i++)
            {
                int y = (i-first)*RowHeight; Entry entry = _entries[i];
                Rectangle tile = new Rectangle(4, y+3, Math.Max(1,width-8), RowHeight-6);
                Color fill = i == _selected ? Theme.Current.PanelAlt : Ui.Mix(Theme.Current.Panel, Theme.Current.Bg, 0.18f);
                Ui.FillRound(e.Graphics, tile, 7, fill);
                Ui.DrawRound(e.Graphics, tile, 7, i == _selected ? Ui.A(Theme.Current.Accent, 130) : Ui.A(Theme.Current.Border, 120), 1f);
                Rectangle box = new Rectangle(tile.X+12, tile.Y+(tile.Height-18)/2, 18, 18);
                Ui.FillRound(e.Graphics, box, 4, entry.Checked ? Theme.Current.Accent : Theme.Current.Bg);
                Ui.DrawRound(e.Graphics, box, 4, entry.Checked ? Theme.Current.Accent : Theme.Current.Border, 1f);
                if (entry.Checked) using (Pen p = new Pen(Theme.Current.OnAccent, 2f)) { p.StartCap=LineCap.Round; p.EndCap=LineCap.Round; e.Graphics.DrawLines(p,new Point[]{new Point(box.X+4,box.Y+9),new Point(box.X+7,box.Y+12),new Point(box.X+14,box.Y+5)}); }
                string text = entry.Value == null ? "" : entry.Value.ToString();
                Color fg = text.StartsWith("[КОНФЛИКТ]", StringComparison.Ordinal) ? Theme.Current.Warn : Theme.Current.Text;
                TextRenderer.DrawText(e.Graphics, text, Ui.FontRegular(9f), new Rectangle(box.Right+12,tile.Y,Math.Max(1,tile.Right-box.Right-22),tile.Height), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = (_scroll.Visible ? _scroll.Value : 0) + e.Y / RowHeight;
            if (e.X >= ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0) || index < 0 || index >= _entries.Count) index = -1;
            if (index == _hover) return;
            _hover = index;
            _tip.SetToolTip(this, index < 0 || _entries[index].Value == null ? "" : _entries[index].Value.ToString());
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; _tip.Hide(this); }
        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if(e.Button!=MouseButtons.Left) return; Focus();
            int index=(_scroll.Visible?_scroll.Value:0)+e.Y/RowHeight;
            if(index<0 || index>=_entries.Count || e.X>=ClientSize.Width-(_scroll.Visible?_scroll.Width:0)) return;
            _selected=index; if(CheckOnClick) Toggle(index); Invalidate();
        }
        void Toggle(int index)
        {
            Entry entry = _entries[index]; entry.Checked = !entry.Checked; _checkedCount += entry.Checked ? 1 : -1; NotifyCount();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e); if(!_scroll.Visible)return;
            int maximum=Math.Max(0,_scroll.Maximum-_scroll.LargeChange+1);
            _scroll.Value=Math.Max(0,Math.Min(maximum,_scroll.Value-(e.Delta/120)*3));
        }
        protected override bool IsInputKey(Keys keyData)
        {
            Keys key=keyData&Keys.KeyCode;
            return key==Keys.Up || key==Keys.Down || key==Keys.Space || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if(_entries.Count==0)return;
            if(e.KeyCode==Keys.Space && _selected>=0) { Toggle(_selected); e.Handled=true; }
            else if(e.KeyCode==Keys.Down || e.KeyCode==Keys.Up)
            {
                _selected=Math.Max(0,Math.Min(_entries.Count-1,_selected+(e.KeyCode==Keys.Down?1:-1)));
                if(_scroll.Visible) {int max=Math.Max(0,_scroll.Maximum-_scroll.LargeChange+1);if(_selected<_scroll.Value)_scroll.Value=_selected;else if(_selected>=_scroll.Value+_scroll.LargeChange)_scroll.Value=Math.Min(max,_selected-_scroll.LargeChange+1);}
                e.Handled=true;
            }
            Invalidate();
        }
    }
}
