using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenRaid
{
    class QuestCardEntry
    {
        public Quest Quest;
        public int Status;
        public int DoneObjectives;
        public int TotalObjectives;
        public string ImagePath = "";
        public QuestAvailabilityResult Availability;
    }

    class QuestCardList : Control
    {
        readonly List<QuestCardEntry> _items = new List<QuestCardEntry>();
        int _selected = -1;
        int _hover = -1;
        int _scroll;
        bool _drag;
        int _dragY, _dragScroll;
        public int RowHeight = 74;
        public string EmptyText = "Ничего не найдено";
        public event EventHandler SelectionChanged;

        public QuestCardList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Current.Panel;
            ForeColor = Theme.Current.Text;
        }

        public Quest SelectedQuest
        {
            get { return _selected >= 0 && _selected < _items.Count ? _items[_selected].Quest : null; }
        }

        public void SetItems(List<QuestCardEntry> items)
        {
            string prevId = SelectedQuest != null ? SelectedQuest.Id : "";
            _items.Clear();
            _hover = -1;
            if (items != null) _items.AddRange(items);
            _selected = -1;
            _scroll = 0;
            if (!string.IsNullOrEmpty(prevId))
            {
                for (int i = 0; i < _items.Count; i++)
                    if (string.Equals(_items[i].Quest.Id, prevId, StringComparison.OrdinalIgnoreCase)) { _selected = i; break; }
            }
            if (_selected < 0 && _items.Count > 0) _selected = 0;
            EnsureVisible();
            Invalidate();
        }

        public void SelectQuestId(string questId)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Quest.Id, questId, StringComparison.OrdinalIgnoreCase))
                {
                    _selected = i;
                    EnsureVisible();
                    Invalidate();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                    return;
                }
            }
        }

        void EnsureVisible()
        {
            if (_selected < 0) return;
            int top = _selected * RowHeight;
            if (top < _scroll) _scroll = top;
            else if (top + RowHeight > _scroll + Height) _scroll = top + RowHeight - Height;
            ClampScroll();
        }

        void ClampScroll()
        {
            int max = Math.Max(0, _items.Count * RowHeight - Height + 4);
            if (_scroll < 0) _scroll = 0;
            if (_scroll > max) _scroll = max;
        }

        bool NeedsScroll() { return _items.Count * RowHeight > Height; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

            if (_items.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, UiFonts.Regular(10f), ClientRectangle, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }

            int rightPad = NeedsScroll() ? 12 : 4;
            int first = Math.Max(0, _scroll / RowHeight);
            int last = Math.Min(_items.Count - 1, (_scroll + Height) / RowHeight + 1);

            for (int i = first; i <= last; i++)
            {
                QuestCardEntry item = _items[i];
                Quest q = item.Quest;
                int y = i * RowHeight - _scroll;
                Rectangle rr = new Rectangle(3, y + 2, Width - rightPad - 6, RowHeight - 5);

                if (i == _selected)
                {
                    Ui.FillRound(g, rr, 8, Ui.A(Theme.Current.Accent, 24));
                    Ui.DrawRound(g, rr, 8, Ui.A(Theme.Current.Accent, 140), 1f);
                }
                else if (i == _hover)
                {
                    Ui.FillRound(g, rr, 8, Theme.Current.PanelAlt);
                    Ui.DrawRound(g, rr, 8, Theme.Current.Border, 1f);
                }
                else
                {
                    Ui.FillRound(g, rr, 8, Ui.Mix(BackColor, Theme.Current.PanelAlt, 0.35f));
                    Ui.DrawRound(g, rr, 8, Ui.A(Theme.Current.Border, 100), 1f);
                }

                Rectangle imgR = new Rectangle(rr.X + 8, rr.Y + 11, 56, 42);
                Image img = string.IsNullOrEmpty(item.ImagePath) ? null : Images.Get(item.ImagePath);
                if (img != null)
                {
                    Ui.DrawCover(g, img, imgR, 5);
                    Ui.DrawRound(g, imgR, 5, Ui.A(Theme.Current.Text, 24), 1f);
                }
                else
                {
                    Ui.FillRound(g, imgR, 5, Theme.Current.PanelAlt);
                }

                // Badge on top-right
                string badge = "";
                Color badgeCol = Theme.Current.Muted;
                if (item.Status == 1) { badge = "Активно"; badgeCol = Theme.Current.Warn; }
                else if (item.Status == 3) { badge = "К сдаче!"; badgeCol = Palette.InfoBlue; }
                else if (item.Status == 2) { badge = "Сдано"; badgeCol = Theme.Current.Good; }
                else if (item.Availability != null)
                {
                    if (item.Availability.Status == AvailabilityStatus.Unlocked) { badge = "Доступно"; badgeCol = Theme.Current.Good; }
                    else if (item.Availability.Status == AvailabilityStatus.PotentiallyAvailable) { badge = "Проверить"; badgeCol = Theme.Current.Warn; }
                    else if (item.Availability.Status == AvailabilityStatus.BlockedExclusive) { badge = "Исключено"; badgeCol = Theme.Current.Bad; }
                    else if (item.Availability.Status == AvailabilityStatus.WrongMode) { badge = "Режим"; badgeCol = Theme.Current.Muted; }
                    else { badge = "Закрыто"; badgeCol = Theme.Current.Bad; }
                }

                int textLeft = imgR.Right + 10;
                int rightLim = rr.Right - 8;
                if (!string.IsNullOrEmpty(badge))
                {
                    Font bf = UiFonts.Bold(7.8f);
                    int bw = Math.Min(110, TextRenderer.MeasureText(badge, bf).Width + 14);
                    Rectangle br = new Rectangle(rr.Right - bw - 8, rr.Y + 8, bw, 19);
                    Ui.DrawChip(g, br, badge, badgeCol, Ui.A(badgeCol, 28), bf);
                    rightLim = br.X - 6;
                }

                bool kappaReq = q.Requirements != null && q.Requirements.KappaRequired;
                string title = (kappaReq ? "★ " : "") + q.Name;
                TextRenderer.DrawText(g, title, UiFonts.Bold(9.5f),
                    new Rectangle(textLeft, rr.Y + 7, Math.Max(20, rightLim - textLeft), 20),
                    Theme.Current.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                string sub = q.Trader + " · " + q.MapName + (q.Level > 0 ? " · ур. " + q.Level : "");
                TextRenderer.DrawText(g, sub, UiFonts.Regular(8.2f),
                    new Rectangle(textLeft, rr.Y + 27, Math.Max(20, rightLim - textLeft), 16),
                    Theme.Current.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                // Progress bar + text at bottom of card
                int totalObj = Math.Max(1, item.TotalObjectives);
                int doneObj = item.Status == 2 ? totalObj : Math.Min(totalObj, item.DoneObjectives);
                string progText = item.TotalObjectives > 0
                    ? doneObj + " из " + item.TotalObjectives + " целей"
                    : "Нет подцелей";
                int progW = 92;
                Rectangle progLblR = new Rectangle(rr.Right - progW - 8, rr.Bottom - 19, progW, 15);
                TextRenderer.DrawText(g, progText, UiFonts.Regular(7.8f), progLblR,
                    doneObj >= totalObj && item.TotalObjectives > 0 ? Theme.Current.Good : Theme.Current.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                Rectangle barBg = new Rectangle(textLeft, rr.Bottom - 13, Math.Max(30, progLblR.X - textLeft - 8), 4);
                Ui.FillRound(g, barBg, 2, Ui.A(Theme.Current.Text, 22));
                if (item.TotalObjectives > 0 && doneObj > 0)
                {
                    int w = (int)Math.Round(barBg.Width * ((float)doneObj / totalObj));
                    if (w > 0)
                    {
                        Color barCol = doneObj >= totalObj ? Theme.Current.Good : Theme.Current.Accent;
                        Ui.FillRound(g, new Rectangle(barBg.X, barBg.Y, Math.Max(4, w), barBg.Height), 2, barCol);
                    }
                }
            }

            if (NeedsScroll())
            {
                int trackH = Height - 8;
                int thumbH = Math.Max(30, (int)((float)Height / (_items.Count * RowHeight) * trackH));
                int max = Math.Max(1, _items.Count * RowHeight - Height + 4);
                int sy = 4 + (int)((float)_scroll / max * (trackH - thumbH));
                Ui.FillRound(g, new Rectangle(Width - 8, 4, 5, trackH), 2, Ui.A(Theme.Current.Text, 10));
                Ui.FillRound(g, new Rectangle(Width - 9, sy, 7, thumbH), 3, Ui.A(Theme.Current.Text, 45));
            }
        }

        int HitIndex(Point p)
        {
            int idx = (p.Y + _scroll) / RowHeight;
            return idx >= 0 && idx < _items.Count ? idx : -1;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= (e.Delta / 120) * RowHeight * 2;
            ClampScroll();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitIndex(e.Location);
            if (idx != _hover) { _hover = idx; Invalidate(); }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            if (_drag)
            {
                int trackH = Height - 8;
                int thumbH = Math.Max(30, (int)((float)Height / Math.Max(1, _items.Count * RowHeight) * trackH));
                int max = Math.Max(1, _items.Count * RowHeight - Height + 4);
                _scroll = _dragScroll + (int)((float)(e.Y - _dragY) / Math.Max(1, trackH - thumbH) * max);
                ClampScroll();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (NeedsScroll() && e.X >= Width - 12)
            {
                _drag = true; _dragY = e.Y; _dragScroll = _scroll; return;
            }
            int idx = HitIndex(e.Location);
            if (idx >= 0)
            {
                _selected = idx;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; }
        protected override void OnResize(EventArgs e) { base.OnResize(e); ClampScroll(); }
    }

    class ObjectiveRowRow
    {
        public QuestObjective Objective;
        public int Current;
        public int Required;
        public string KeysText = "";
        public bool HasMapLocations;
        public string FirstMapKey = "";
        public Rectangle CheckRect;
        public Rectangle MinusRect;
        public Rectangle PlusRect;
        public Rectangle CountRect;
        public Rectangle MapRect;
    }

    class ObjectiveChecklistControl : Control
    {
        readonly List<ObjectiveRowRow> _rows = new List<ObjectiveRowRow>();
        int _scroll;
        int _rowH = 60;
        public event Action<QuestObjective, int> ProgressChanged;
        public event Action<QuestObjective, string> MapRequested;

        public ObjectiveChecklistControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Panel;
            ForeColor = Theme.Current.Text;
        }

        public void SetObjectives(DataStore data, State st, Quest q)
        {
            _rows.Clear();
            _scroll = 0;
            if (q != null)
            {
                for (int i = 0; i < q.Objectives.Count; i++)
                {
                    QuestObjective o = q.Objectives[i];
                    int req = Math.Max(1, o.Count);
                    int cur = string.IsNullOrEmpty(o.Id) ? 0 : Math.Min(req, st.GetObjective(q.Id, o.Id));
                    if (st.GetQuest(q.Id) == 2) cur = req;
                    ObjectiveRowRow row = new ObjectiveRowRow();
                    row.Objective = o;
                    row.Current = cur;
                    row.Required = req;
                    if (o.RequiredKeyIds.Count > 0 && data != null)
                    {
                        List<string> kn = new List<string>();
                        for (int k = 0; k < o.RequiredKeyIds.Count; k++)
                        {
                            Item it = data.FindItem(o.RequiredKeyIds[k]);
                            kn.Add(it != null && !string.IsNullOrEmpty(it.Short) ? it.Short : (it != null ? it.Name : o.RequiredKeyIds[k]));
                        }
                        row.KeysText = "Ключ: " + string.Join(", ", kn.ToArray());
                    }
                    if (o.Locations.Count > 0)
                    {
                        row.HasMapLocations = true;
                        row.FirstMapKey = o.Locations[0].MapKey;
                    }
                    _rows.Add(row);
                }
            }
            Invalidate();
        }

        void ClampScroll()
        {
            int max = Math.Max(0, _rows.Count * _rowH - Height + 4);
            if (_scroll < 0) _scroll = 0;
            if (_scroll > max) _scroll = max;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(g, "Нет данных о целях задания", UiFonts.Regular(9.5f), ClientRectangle, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }

            bool needScroll = _rows.Count * _rowH > Height;
            int rightPad = needScroll ? 12 : 2;
            int first = Math.Max(0, _scroll / _rowH);
            int last = Math.Min(_rows.Count - 1, (_scroll + Height) / _rowH + 1);

            for (int i = first; i <= last; i++)
            {
                ObjectiveRowRow row = _rows[i];
                QuestObjective o = row.Objective;
                int y = i * _rowH - _scroll;
                Rectangle rr = new Rectangle(2, y + 2, Width - rightPad - 4, _rowH - 4);
                bool done = row.Current >= row.Required;

                Ui.FillRound(g, rr, 7, done ? Ui.A(Theme.Current.Good, 16) : Theme.Current.PanelAlt);
                Ui.DrawRound(g, rr, 7, done ? Ui.A(Theme.Current.Good, 90) : Ui.A(Theme.Current.Border, 130), 1f);

                // Checkbox on left
                Rectangle cb = new Rectangle(rr.X + 8, rr.Y + (rr.Height - 20) / 2, 20, 20);
                row.CheckRect = cb;
                if (done)
                {
                    Ui.FillRound(g, cb, 5, Theme.Current.Good);
                    using (Pen p = new Pen(Theme.Current.OnAccent, 2f))
                    {
                        g.DrawLine(p, cb.X + 4, cb.Y + 10, cb.X + 8, cb.Y + 14);
                        g.DrawLine(p, cb.X + 8, cb.Y + 14, cb.X + 15, cb.Y + 6);
                    }
                }
                else
                {
                    Ui.DrawRound(g, cb, 5, string.IsNullOrEmpty(o.Id) ? Theme.Current.Border : Theme.Current.Muted, 1.5f);
                }

                // Right-side controls: [Map] [ - ] [3/5] [ + ]
                int rx = rr.Right - 8;
                row.MapRect = Rectangle.Empty;
                if (row.HasMapLocations)
                {
                    Rectangle mr = new Rectangle(rx - 62, rr.Y + (rr.Height - 24) / 2, 62, 24);
                    row.MapRect = mr;
                    Ui.FillRound(g, mr, 5, Ui.A(Theme.Current.Accent, 24));
                    Ui.DrawRound(g, mr, 5, Ui.A(Theme.Current.Accent, 120), 1f);
                    TextRenderer.DrawText(g, "На карте", UiFonts.Bold(7.6f), mr, Theme.Current.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    rx = mr.X - 6;
                }

                row.MinusRect = Rectangle.Empty;
                row.PlusRect = Rectangle.Empty;
                row.CountRect = Rectangle.Empty;

                if (!string.IsNullOrEmpty(o.Id))
                {
                    if (row.Required > 1)
                    {
                        Rectangle pr = new Rectangle(rx - 22, rr.Y + (rr.Height - 24) / 2, 22, 24);
                        row.PlusRect = pr;
                        Ui.FillRound(g, pr, 4, Theme.Current.Bg);
                        Ui.DrawRound(g, pr, 4, Theme.Current.Border, 1f);
                        TextRenderer.DrawText(g, "+", UiFonts.Bold(9f), pr, Theme.Current.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                        string ctxt = row.Current + "/" + row.Required;
                        Rectangle cr = new Rectangle(pr.X - 44, rr.Y + (rr.Height - 24) / 2, 42, 24);
                        row.CountRect = cr;
                        TextRenderer.DrawText(g, ctxt, UiFonts.Bold(8.4f), cr, done ? Theme.Current.Good : Theme.Current.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                        Rectangle mnr = new Rectangle(cr.X - 24, rr.Y + (rr.Height - 24) / 2, 22, 24);
                        row.MinusRect = mnr;
                        Ui.FillRound(g, mnr, 4, Theme.Current.Bg);
                        Ui.DrawRound(g, mnr, 4, Theme.Current.Border, 1f);
                        TextRenderer.DrawText(g, "−", UiFonts.Bold(9f), mnr, Theme.Current.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                        rx = mnr.X - 8;
                    }
                    else
                    {
                        string stTxt = done ? "Выполнено" : "0/1";
                        Rectangle cr = new Rectangle(rx - 64, rr.Y + (rr.Height - 24) / 2, 64, 24);
                        TextRenderer.DrawText(g, stTxt, UiFonts.Bold(8f), cr, done ? Theme.Current.Good : Theme.Current.Muted,
                            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                        rx = cr.X - 6;
                    }
                }

                // Objective text + badges
                int tx = cb.Right + 9;
                int tw = Math.Max(30, rx - tx);
                TextRenderer.DrawText(g, o.Text, UiFonts.Regular(8.7f),
                    new Rectangle(tx, rr.Y + 4, tw, 32),
                    done ? Theme.Current.Muted : Theme.Current.Text,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                // Bottom metadata strip: kind + FIR + keys
                int bx = tx;
                string kindLbl = ObjectiveKindHelper.Title(o.Kind);
                Color kindCol = ObjectiveKindHelper.ColorFor(o.Kind, false);
                Size ks = TextRenderer.MeasureText(kindLbl, UiFonts.Bold(7.4f));
                Rectangle krect = new Rectangle(bx, rr.Bottom - 19, ks.Width + 10, 15);
                Ui.DrawChip(g, krect, kindLbl, kindCol, Ui.A(kindCol, 24), UiFonts.Bold(7.4f));
                bx = krect.Right + 5;

                if (o.FoundInRaid)
                {
                    Rectangle firR = new Rectangle(bx, rr.Bottom - 19, 34, 15);
                    Ui.DrawChip(g, firR, "FIR", Palette.SharedCyan, Ui.A(Palette.SharedCyan, 26), UiFonts.Bold(7.4f));
                    bx = firR.Right + 5;
                }
                if (o.Optional)
                {
                    Rectangle optR = new Rectangle(bx, rr.Bottom - 19, 64, 15);
                    Ui.DrawChip(g, optR, "Необяз.", Theme.Current.Muted, Ui.A(Theme.Current.Muted, 20), UiFonts.Regular(7.4f));
                    bx = optR.Right + 5;
                }
                if (!string.IsNullOrEmpty(row.KeysText) && bx < rx - 20)
                {
                    TextRenderer.DrawText(g, row.KeysText, UiFonts.Regular(7.8f),
                        new Rectangle(bx, rr.Bottom - 19, Math.Max(10, rx - bx), 15), Palette.KeyViolet,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }
            }

            if (needScroll)
            {
                int trackH = Height - 8;
                int thumbH = Math.Max(24, (int)((float)Height / (_rows.Count * _rowH) * trackH));
                int max = Math.Max(1, _rows.Count * _rowH - Height + 4);
                int sy = 4 + (int)((float)_scroll / max * (trackH - thumbH));
                Ui.FillRound(g, new Rectangle(Width - 7, 4, 5, trackH), 2, Ui.A(Theme.Current.Text, 10));
                Ui.FillRound(g, new Rectangle(Width - 8, sy, 6, thumbH), 3, Ui.A(Theme.Current.Text, 45));
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll -= (e.Delta / 120) * _rowH;
            ClampScroll();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hand = false;
            for (int i = 0; i < _rows.Count; i++)
            {
                ObjectiveRowRow r = _rows[i];
                if (r.CheckRect.Contains(e.Location) || r.MinusRect.Contains(e.Location) ||
                    r.PlusRect.Contains(e.Location) || r.MapRect.Contains(e.Location) || r.CountRect.Contains(e.Location))
                { hand = true; break; }
            }
            Cursor = hand ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < _rows.Count; i++)
            {
                ObjectiveRowRow r = _rows[i];
                if (r.MapRect.Contains(e.Location) && MapRequested != null)
                {
                    MapRequested(r.Objective, r.FirstMapKey);
                    return;
                }
                if (string.IsNullOrEmpty(r.Objective.Id)) continue;
                if (r.CheckRect.Contains(e.Location))
                {
                    int next = r.Current >= r.Required ? 0 : r.Required;
                    if (ProgressChanged != null) ProgressChanged(r.Objective, next);
                    return;
                }
                if (r.MinusRect.Contains(e.Location))
                {
                    int next = Math.Max(0, r.Current - 1);
                    if (ProgressChanged != null) ProgressChanged(r.Objective, next);
                    return;
                }
                if (r.PlusRect.Contains(e.Location))
                {
                    int next = Math.Min(r.Required, r.Current + 1);
                    if (ProgressChanged != null) ProgressChanged(r.Objective, next);
                    return;
                }
                if (r.CountRect.Contains(e.Location))
                {
                    ShowInlineCounterInput(r);
                    return;
                }
            }
        }

        void ShowInlineCounterInput(ObjectiveRowRow r)
        {
            TextBox tb = new TextBox();
            tb.Bounds = new Rectangle(r.CountRect.X, r.CountRect.Y, Math.Max(46, r.CountRect.Width), 22);
            tb.Text = r.Current.ToString(CultureInfo.InvariantCulture);
            tb.BackColor = Theme.Current.Bg;
            tb.ForeColor = Theme.Current.Text;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.TextAlign = HorizontalAlignment.Center;
            Controls.Add(tb);
            tb.BringToFront();
            tb.Focus();
            tb.SelectAll();

            bool committed = false;
            Action commit = delegate
            {
                if (committed) return;
                committed = true;
                int v;
                if (int.TryParse(tb.Text.Trim(), out v))
                {
                    v = Math.Max(0, Math.Min(r.Required, v));
                    if (ProgressChanged != null) ProgressChanged(r.Objective, v);
                }
                Controls.Remove(tb);
                tb.Dispose();
            };
            tb.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.SuppressKeyPress = true; commit(); }
                else if (ke.KeyCode == Keys.Escape) { committed = true; Controls.Remove(tb); tb.Dispose(); }
            };
            tb.LostFocus += delegate { commit(); };
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ClampScroll(); }
    }

    class QuestsPage : PageBase
    {
        // Top profile & character bar
        SegmentedTabs _modeTabs;
        Label _levelValLbl;
        Button _factionBtn;
        SegmentedTabs _mainTabs;
        int _activeTab = 0; // 0 = Active, 1 = Available, 2 = Completed, 3 = All

        // Filter row
        TextBox _search;
        ComboBox _mapCombo, _traderCombo, _availCombo;
        FilterPill _kappaPill;
        Label _countLbl;

        // Left list
        QuestCardList _list;

        // Right details
        ImageHeader _header;
        RoundAvatar _avatar;
        Label _metaName, _metaInfo, _desc;
        BannerAlert _availBanner;
        FlowLayoutPanel _prereqFlow;
        ObjectiveChecklistControl _checklist;
        DarkList _itemsList;
        Button _btnActive, _btnReady, _btnDone, _btnReset, _btnOpenMap, _btnOpenPrep, _btnPhotos;

        string _mapFilter = "";
        string _traderFilter = "";
        bool _suppressEvents;

        public QuestsPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            // Row 0: Title + Count
            Panel hdr = new Panel();
            hdr.Dock = DockStyle.Fill;
            root.Controls.Add(hdr, 0, 0);

            Label title = Ui.Title("Квесты");
            title.Location = new Point(0, -2);
            hdr.Controls.Add(title);
            _countLbl = Ui.Label("", 8.8f, Theme.Current.Muted, false);
            _countLbl.Location = new Point(124, 14);
            hdr.Controls.Add(_countLbl);

            // Row 1: Character, Mode, Sync & Backup Bar
            FlowLayoutPanel charBar = new FlowLayoutPanel();
            charBar.Dock = DockStyle.Fill;
            charBar.WrapContents = false;
            charBar.Padding = new Padding(0, 2, 0, 2);
            root.Controls.Add(charBar, 0, 1);

            _modeTabs = new SegmentedTabs();
            _modeTabs.Width = 166;
            _modeTabs.Height = 30;
            _modeTabs.Margin = new Padding(0, 0, 10, 0);
            _modeTabs.SetTabs(
                new TabItem { Key = "pvp", Title = "PvP" },
                new TabItem { Key = "pve", Title = "PvE" },
                new TabItem { Key = "spt", Title = "SPT" }
            );
            _modeTabs.SelectKey(Host.Cfg.ActiveProfile);
            _modeTabs.SelectedChanged += delegate
            {
                if (_suppressEvents) return;
                Host.SwitchProfile(_modeTabs.SelectedKey);
            };
            charBar.Controls.Add(_modeTabs);

            Button lvlMinus = Ui.Button("−", 28); lvlMinus.Height = 30; lvlMinus.Margin = new Padding(0, 0, 2, 0);
            lvlMinus.Click += delegate { ChangeLevel(-1); };
            _levelValLbl = Ui.Label("Ур.: не задан", 8.8f, Theme.Current.Text, true);
            _levelValLbl.AutoSize = false;
            _levelValLbl.Width = 86;
            _levelValLbl.Height = 30;
            _levelValLbl.TextAlign = ContentAlignment.MiddleCenter;
            _levelValLbl.Margin = new Padding(0, 0, 2, 0);
            Button lvlPlus = Ui.Button("+", 28); lvlPlus.Height = 30; lvlPlus.Margin = new Padding(0, 0, 8, 0);
            lvlPlus.Click += delegate { ChangeLevel(1); };
            charBar.Controls.Add(lvlMinus);
            charBar.Controls.Add(_levelValLbl);
            charBar.Controls.Add(lvlPlus);

            _factionBtn = Ui.Button("ЧВК: Любая", 92);
            _factionBtn.Height = 30;
            _factionBtn.Margin = new Padding(0, 0, 6, 0);
            _factionBtn.Click += delegate { CycleFaction(); };
            charBar.Controls.Add(_factionBtn);

            Button tradersBtn = Ui.Button("Торговцы…", 90);
            tradersBtn.Height = 30;
            tradersBtn.Margin = new Padding(0, 0, 6, 0);
            tradersBtn.Click += delegate { EditTradersDialog(); };
            charBar.Controls.Add(tradersBtn);

            Button sptBtn = Ui.Button("Импорт SPT", 94);
            sptBtn.Height = 30;
            sptBtn.Margin = new Padding(0, 0, 6, 0);
            sptBtn.Click += delegate { ProgressActions.ImportSptInteractive(Host, this); };
            charBar.Controls.Add(sptBtn);

            Button backupBtn = Ui.Button("Копия ▾", 78);
            backupBtn.Height = 30;
            backupBtn.Margin = new Padding(0, 0, 0, 0);
            backupBtn.Click += delegate { ShowBackupMenu(backupBtn); };
            charBar.Controls.Add(backupBtn);

            // Row 2: Primary 4 Tabs
            _mainTabs = new SegmentedTabs();
            _mainTabs.Dock = DockStyle.Fill;
            _mainTabs.Margin = new Padding(0, 2, 0, 4);
            _mainTabs.SetTabs(
                new TabItem { Key = "0", Title = "Мои активные" },
                new TabItem { Key = "1", Title = "Доступные" },
                new TabItem { Key = "2", Title = "Выполненные" },
                new TabItem { Key = "3", Title = "Все квесты" }
            );
            _mainTabs.SelectedChanged += delegate
            {
                int t;
                if (int.TryParse(_mainTabs.SelectedKey, out t)) { _activeTab = t; Rebuild(); }
            };
            root.Controls.Add(_mainTabs, 0, 2);

            // Row 3: Search + Filters
            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            filters.Margin = Padding.Empty;
            filters.WrapContents = true;
            filters.Padding = new Padding(0, 3, 0, 0);
            root.Controls.Add(filters, 0, 3);

            _search = Ui.SearchBox(230);
            _search.TextChanged += delegate { Rebuild(); };
            filters.Controls.Add(_search);

            _mapCombo = Ui.Combo(148);
            _mapCombo.SelectedIndexChanged += delegate
            {
                _mapFilter = _mapCombo.SelectedIndex <= 0 ? "" : (string)_mapCombo.SelectedItem;
                Rebuild();
            };
            filters.Controls.Add(_mapCombo);

            _traderCombo = Ui.Combo(148);
            _traderCombo.SelectedIndexChanged += delegate
            {
                _traderFilter = _traderCombo.SelectedIndex <= 0 ? "" : (string)_traderCombo.SelectedItem;
                Rebuild();
            };
            filters.Controls.Add(_traderCombo);

            _availCombo = Ui.Combo(165);
            _availCombo.Items.Add("Любая доступность");
            _availCombo.Items.Add("Разблокировано");
            _availCombo.Items.Add("Проверить условия");
            _availCombo.Items.Add("Заблокировано");
            _availCombo.SelectedIndex = 0;
            _availCombo.SelectedIndexChanged += delegate { Rebuild(); };
            filters.Controls.Add(_availCombo);

            _kappaPill = new FilterPill("★ Каппа", false, Theme.Current.Warn);
            _kappaPill.Margin = new Padding(0, 4, 0, 0);
            _kappaPill.Changed += delegate { Rebuild(); };
            filters.Controls.Add(_kappaPill);
            // Keep filters on one line by giving search the remaining width.
            EventHandler layoutFilters = delegate {
                int available = filters.ClientSize.Width - filters.Padding.Horizontal;
                if (available < 1) return;
                int fixedWidth = 0;
                foreach (Control control in filters.Controls)
                    if (control != _search) fixedWidth += control.Width + control.Margin.Horizontal;
                int searchWidth = Math.Max(110, Math.Min(230, available - fixedWidth - _search.Margin.Horizontal));
                if (_search.Width != searchWidth) _search.Width = searchWidth;
            };
            filters.SizeChanged += layoutFilters;
            filters.HandleCreated += layoutFilters;

            // Row 4: Split Body (Quest Cards Left + Detail Panel Right)
            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 2;
            body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47f));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53f));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(body, 0, 4);

            CardPanel listCard = Ui.Card();
            listCard.Margin = new Padding(0, 0, 12, 0);
            listCard.Padding = new Padding(8);
            listCard.Dock = DockStyle.Fill;
            _list = new QuestCardList();
            _list.Dock = DockStyle.Fill;
            _list.SelectionChanged += delegate { ShowDetails(); };
            listCard.Controls.Add(_list);
            body.Controls.Add(listCard, 0, 0);

            CardPanel detail = Ui.Card();
            detail.Padding = new Padding(14);
            detail.Dock = DockStyle.Fill;
            body.Controls.Add(detail, 1, 0);

            BuildDetailPanel(detail);
            BuildCombos();
        }

        void BuildDetailPanel(CardPanel detail)
        {
            Panel detailScroll = new Panel();
            detailScroll.Dock = DockStyle.Fill;
            detailScroll.AutoScroll = true;
            detailScroll.BackColor = Theme.Current.Panel;
            Ui.ApplyDarkScrollbars(detailScroll);
            detail.Controls.Add(detailScroll);
            TableLayoutPanel d = new TableLayoutPanel();
            d.Dock = DockStyle.Top;
            d.Height = 620;
            detailScroll.Resize += delegate { d.Height = Math.Max(620, detailScroll.ClientSize.Height); };
            d.ColumnCount = 1;
            d.RowCount = 8;
            d.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 134f)); // Header
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));  // Trader meta + quick buttons
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));  // Availability banner
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));  // Prereq chips
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));  // Description
            d.RowStyles.Add(new RowStyle(SizeType.Percent, 62f));   // Interactive checklist
            d.RowStyles.Add(new RowStyle(SizeType.Percent, 38f));   // Keys & items
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));  // Separated status buttons
            detailScroll.Controls.Add(d);

            _header = new ImageHeader();
            _header.Dock = DockStyle.Fill;
            d.Controls.Add(_header, 0, 0);

            Panel meta = new Panel();
            meta.Dock = DockStyle.Fill;
            meta.BackColor = Theme.Current.Panel;
            d.Controls.Add(meta, 0, 1);

            _avatar = new RoundAvatar();
            _avatar.Location = new Point(0, 4);
            _avatar.Width = 38;
            _avatar.Height = 38;
            meta.Controls.Add(_avatar);

            _metaName = Ui.Label("", 9.5f, Theme.Current.Text, true);
            _metaName.Location = new Point(46, 4);
            meta.Controls.Add(_metaName);

            _metaInfo = Ui.Label("", 8.2f, Theme.Current.Muted, false);
            _metaInfo.Location = new Point(46, 23);
            meta.Controls.Add(_metaInfo);

            FlowLayoutPanel quickLinks = new FlowLayoutPanel();
            quickLinks.Dock = DockStyle.Right;
            quickLinks.AutoSize = true;
            quickLinks.WrapContents = false;
            quickLinks.Padding = new Padding(0, 7, 0, 0);
            meta.Controls.Add(quickLinks);

            _btnOpenMap = Ui.Button("Карта →", 74); _btnOpenMap.Height = 28;
            _btnOpenMap.Click += delegate { Quest q = _list.SelectedQuest; if (q != null && !string.IsNullOrEmpty(q.MapKey) && q.MapKey != "any") Host.OpenMap(q.MapKey); };
            _btnOpenPrep = Ui.Button("Сборы →", 74); _btnOpenPrep.Height = 28;
            _btnOpenPrep.Click += delegate { Quest q = _list.SelectedQuest; if (q != null && !string.IsNullOrEmpty(q.MapKey) && q.MapKey != "any") Host.OpenPrep(q.MapKey); };
            _btnPhotos = Ui.Button("Фото", 62); _btnPhotos.Height = 28;
            _btnPhotos.Click += delegate { OpenPhotos(); };
            quickLinks.Controls.Add(_btnOpenMap);
            quickLinks.Controls.Add(_btnOpenPrep);
            quickLinks.Controls.Add(_btnPhotos);

            _availBanner = new BannerAlert();
            _availBanner.Dock = DockStyle.Fill;
            _availBanner.Margin = new Padding(0, 2, 0, 2);
            d.Controls.Add(_availBanner, 0, 2);

            _prereqFlow = new FlowLayoutPanel();
            _prereqFlow.Dock = DockStyle.Fill;
            _prereqFlow.WrapContents = true;
            _prereqFlow.AutoScroll = true;
            _prereqFlow.BackColor = Theme.Current.Panel;
            Ui.ApplyDarkScrollbars(_prereqFlow);
            d.Controls.Add(_prereqFlow, 0, 3);

            _desc = new Label();
            _desc.Dock = DockStyle.Fill;
            _desc.AutoSize = false;
            _desc.AutoEllipsis = true;
            _desc.ForeColor = Theme.Current.Muted;
            _desc.Font = UiFonts.Regular(8.6f);
            d.Controls.Add(_desc, 0, 4);

            _checklist = new ObjectiveChecklistControl();
            _checklist.Dock = DockStyle.Fill;
            _checklist.ProgressChanged += OnObjectiveProgressChanged;
            _checklist.MapRequested += OnObjectiveMapRequested;
            d.Controls.Add(_checklist, 0, 5);

            _itemsList = Ui.List();
            _itemsList.Dock = DockStyle.Fill;
            _itemsList.RowHeight = 40;
            _itemsList.ImageWidth = 28;
            _itemsList.ImageHeight = 28;
            _itemsList.AutoSelectFirst = false;
            _itemsList.EmptyText = "Нет требуемых предметов или ключей";
            _itemsList.ItemActivated += delegate
            {
                string id = _itemsList.SelectedTag as string;
                if (!string.IsNullOrEmpty(id)) Host.OpenItem(id);
            };
            d.Controls.Add(_itemsList, 0, 6);

            FlowLayoutPanel statusBtns = new FlowLayoutPanel();
            statusBtns.Dock = DockStyle.Fill;
            statusBtns.WrapContents = false;
            statusBtns.Padding = new Padding(0, 6, 0, 0);
            d.Controls.Add(statusBtns, 0, 7);

            _btnActive = Ui.AccentButton("Активно", 76);
            _btnActive.Click += delegate { MarkSelected(1); };
            _btnReady = Ui.Button("К сдаче", 76);
            _btnReady.Click += delegate { MarkSelected(3); };
            _btnDone = Ui.Button("✓ Сдано", 92);
            _btnDone.Click += delegate { MarkSelected(2); };
            _btnReset = Ui.Button("Сброс", 62);
            _btnReset.Click += delegate { MarkSelected(0); };

            _btnActive.Margin = _btnReady.Margin = _btnDone.Margin = _btnReset.Margin = new Padding(0, 0, 4, 0);
            statusBtns.Controls.Add(_btnActive);
            statusBtns.Controls.Add(_btnReady);
            statusBtns.Controls.Add(_btnDone);
            statusBtns.Controls.Add(_btnReset);
        }

        void BuildCombos()
        {
            _mapCombo.Items.Clear();
            _mapCombo.Items.Add("Все карты");
            Dictionary<string, string> maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (q.MapKey != "" && q.MapName != "" && !maps.ContainsKey(q.MapKey)) maps[q.MapKey] = q.MapName;
            }
            List<string> keys = new List<string>(maps.Keys);
            keys.Sort(delegate(string a, string b) { return string.Compare(maps[a], maps[b], StringComparison.CurrentCulture); });
            for (int i = 0; i < keys.Count; i++) _mapCombo.Items.Add(maps[keys[i]]);
            _mapCombo.SelectedIndex = 0;

            _traderCombo.Items.Clear();
            _traderCombo.Items.Add("Все торговцы");
            List<string> traders = new List<string>();
            for (int i = 0; i < Host.Data.Quests.Count; i++)
                if (Host.Data.Quests[i].Trader != "" && !traders.Contains(Host.Data.Quests[i].Trader))
                    traders.Add(Host.Data.Quests[i].Trader);
            traders.Sort(StringComparer.CurrentCulture);
            for (int i = 0; i < traders.Count; i++) _traderCombo.Items.Add(traders[i]);
            _traderCombo.SelectedIndex = 0;
        }

        public void SelectQuest(string id)
        {
            Quest q = Host.Data.FindQuest(id);
            if (q == null) return;
            _search.Text = "";
            _mapCombo.SelectedIndex = 0;
            _traderCombo.SelectedIndex = 0;
            _availCombo.SelectedIndex = 0;
            _kappaPill.Checked = false;
            _kappaPill.Invalidate();
            _activeTab = 3;
            _mainTabs.SelectKey("3");
            Rebuild();
            _list.SelectQuestId(id);
            ShowDetails();
        }

        void Rebuild()
        {
            if (_list == null) return;
            UpdateCharBar();

            string search = _search.Text.Trim();
            int availFilter = _availCombo != null ? _availCombo.SelectedIndex : 0;
            List<QuestCardEntry> rows = new List<QuestCardEntry>();

            int cntActive = 0, cntAvail = 0, cntDone = 0, cntAll = 0;

            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (_activeTab != 3 && !QuestAvailabilityEngine.SupportsMode(q, Host.Cfg.ActiveProfile)) continue;

                int st = Host.St.GetQuest(q.Id);
                QuestAvailabilityResult avail = QuestAvailabilityEngine.Evaluate(q, Host.Data, Host.St, Host.Cfg.ActiveProfile);
                cntAll++;
                if (st == 1 || st == 3) cntActive++;
                else if (st == 2) cntDone++;
                else if (avail.Status == AvailabilityStatus.Unlocked || avail.Status == AvailabilityStatus.PotentiallyAvailable) cntAvail++;

                if (_activeTab == 0 && st != 1 && st != 3) continue;
                if (_activeTab == 1 && (st != 0 || (avail.Status != AvailabilityStatus.Unlocked && avail.Status != AvailabilityStatus.PotentiallyAvailable))) continue;
                if (_activeTab == 2 && st != 2) continue;

                if (availFilter == 1 && avail.Status != AvailabilityStatus.Unlocked) continue;
                if (availFilter == 2 && avail.Status != AvailabilityStatus.PotentiallyAvailable) continue;
                if (availFilter == 3 && avail.Status != AvailabilityStatus.Locked && avail.Status != AvailabilityStatus.BlockedExclusive) continue;

                if (_kappaPill.Checked && (q.Requirements == null || !q.Requirements.KappaRequired)) continue;
                if (_mapFilter != "" && !string.Equals(q.MapName, _mapFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (_traderFilter != "" && !string.Equals(q.Trader, _traderFilter, StringComparison.OrdinalIgnoreCase)) continue;

                if (search != "" && !MatchesSearch(q, search)) continue;

                int doneObj = 0;
                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective o = q.Objectives[oi];
                    if (st == 2 || (!string.IsNullOrEmpty(o.Id) && Host.St.GetObjective(q.Id, o.Id) >= Math.Max(1, o.Count)))
                        doneObj++;
                }

                rows.Add(new QuestCardEntry
                {
                    Quest = q,
                    Status = st,
                    DoneObjectives = doneObj,
                    TotalObjectives = q.Objectives.Count,
                    ImagePath = PageKit.QuestThumb(q, Host.Data),
                    Availability = avail
                });
            }

            _mainTabs.UpdateBadge("0", cntActive.ToString(CultureInfo.InvariantCulture));
            _mainTabs.UpdateBadge("1", cntAvail.ToString(CultureInfo.InvariantCulture));
            _mainTabs.UpdateBadge("2", cntDone.ToString(CultureInfo.InvariantCulture));
            _mainTabs.UpdateBadge("3", cntAll.ToString(CultureInfo.InvariantCulture));

            _countLbl.Text = "Показано: " + rows.Count + " из " + cntAll;
            _list.SetItems(rows);
            ShowDetails();
        }

        bool MatchesSearch(Quest q, string search)
        {
            if (q.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                q.Trader.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                q.MapName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (int i = 0; i < q.Objectives.Count; i++)
                if (q.Objectives[i].Text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (int i = 0; i < q.Items.Count; i++)
            {
                Item it = Host.Data.FindItem(q.Items[i].ItemId);
                if (it != null && (it.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    it.Short.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            }
            return false;
        }

        void ShowDetails()
        {
            Quest q = _list.SelectedQuest;
            PageKit.Clear(_prereqFlow);
            if (q == null)
            {
                _header.ImagePath = "";
                _header.Title = "Выберите задание";
                _header.Kicker = "";
                _header.Subtitle = "";
                _header.Badge = "";
                _header.Invalidate();
                _avatar.ImagePath = "";
                _metaName.Text = "";
                _metaInfo.Text = "";
                _desc.Text = "Выберите задание слева, чтобы увидеть цели, ключи, условия открытия и награду.";
                _availBanner.Kind = BannerKind.Info;
                _availBanner.Message = "Нет выбранного задания.";
                _availBanner.Invalidate();
                _checklist.SetObjectives(Host.Data, Host.St, null);
                _itemsList.SetRows(new List<Row>());
                _btnActive.Enabled = _btnReady.Enabled = _btnDone.Enabled = _btnReset.Enabled = false;
                _btnOpenMap.Enabled = _btnOpenPrep.Enabled = _btnPhotos.Enabled = false;
                return;
            }

            int st = Host.St.GetQuest(q.Id);
            _header.ImagePath = PageKit.QuestThumb(q, Host.Data);
            _header.Kicker = q.Trader.ToUpperInvariant() + "  ·  " + q.MapName.ToUpperInvariant();
            _header.Title = q.Name;
            _header.Subtitle = q.Level > 0 ? "Требуется уровень ЧВК " + q.Level : "Без ограничения по уровню";
            _header.Badge = Ui.QuestStatusText(st);
            _header.BadgeColor = Ui.QuestStatusColor(st);
            _header.Invalidate();

            _avatar.ImagePath = Images.TraderPath(q.Trader, Host.Data);
            _avatar.Fallback = q.Trader.Length > 0 ? q.Trader.Substring(0, 1) : "?";
            _avatar.Invalidate();
            _metaName.Text = q.Trader;
            _metaInfo.Text = q.MapName + " · " + q.Type + (q.Requirements != null && q.Requirements.KappaRequired ? " · ★ Каппа" : "");

            _btnOpenMap.Enabled = !string.IsNullOrEmpty(q.MapKey) && q.MapKey != "any";
            _btnOpenPrep.Enabled = !string.IsNullOrEmpty(q.MapKey) && q.MapKey != "any";
            _btnPhotos.Enabled = true;

            QuestAvailabilityResult avail = QuestAvailabilityEngine.Evaluate(q, Host.Data, Host.St, Host.Cfg.ActiveProfile);
            if (st == 2)
            {
                _availBanner.Kind = BannerKind.Good;
                _availBanner.Message = "Задание сдано торговцу, награда получена. Открывает следующие задания в цепочке.";
            }
            else if (st == 3)
            {
                _availBanner.Kind = BannerKind.Info;
                _availBanner.Message = "Цели выполнены! Сдайте задание торговцу «" + q.Trader + "» в игре и нажмите «✓ Сдано».";
            }
            else if (avail.Status == AvailabilityStatus.Unlocked)
            {
                _availBanner.Kind = BannerKind.Good;
                _availBanner.Message = "Доступно для выполнения — все известные требования выполнены.";
            }
            else if (avail.Status == AvailabilityStatus.PotentiallyAvailable)
            {
                _availBanner.Kind = BannerKind.Warn;
                _availBanner.Message = "Потенциально доступно — проверьте условия: " + string.Join("; ", avail.Reasons.ToArray());
            }
            else
            {
                _availBanner.Kind = BannerKind.Bad;
                _availBanner.Message = string.Join("; ", avail.Reasons.ToArray());
            }
            _availBanner.Invalidate();

            // Clickable prerequisite chips
            if (q.Requirements != null)
            {
                for (int i = 0; i < q.Requirements.Prereqs.Count; i++)
                {
                    string pid = q.Requirements.Prereqs[i].QuestId;
                    Quest pq = Host.Data.FindQuest(pid);
                    if (pq == null) continue;
                    bool done = Host.St.GetQuest(pid) == 2;
                    Button chip = Ui.Button((done ? "✓ " : "• ") + PageKit.Truncate(pq.Name, 26), 175);
                    chip.Height = 24;
                    chip.Margin = new Padding(0, 2, 6, 2);
                    chip.ForeColor = done ? Theme.Current.Good : Theme.Current.Warn;
                    string jumpId = pid;
                    chip.Click += delegate { SelectQuest(jumpId); };
                    _prereqFlow.Controls.Add(chip);
                }
            }

            _desc.Text = string.IsNullOrEmpty(q.Desc) ? "Описание отсутствует." : PageKit.Truncate(q.Desc, 320);
            _checklist.SetObjectives(Host.Data, Host.St, q);

            // Build required keys & items summary
            List<Row> itemRows = new List<Row>();
            HashSet<string> addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int oi = 0; oi < q.Objectives.Count; oi++)
            {
                QuestObjective o = q.Objectives[oi];
                for (int ki = 0; ki < o.RequiredKeyIds.Count; ki++)
                {
                    string kid = o.RequiredKeyIds[ki];
                    if (!addedKeys.Add(kid)) continue;
                    Item kit = Host.Data.FindItem(kid);
                    itemRows.Add(new Row
                    {
                        Title = kit != null ? kit.Name : kid,
                        Subtitle = "Ключ · взять в рейд",
                        Badge = "Ключ",
                        BadgeColor = Palette.KeyViolet,
                        IconId = kid,
                        Tag = kid
                    });
                }
            }
            for (int i = 0; i < q.Items.Count; i++)
            {
                QuestItem qi = q.Items[i];
                Item it = Host.Data.FindItem(qi.ItemId);
                bool fir = false;
                for (int oi = 0; oi < q.Objectives.Count; oi++)
                    if (q.Objectives[oi].FoundInRaid && q.Objectives[oi].ActionItemIds.Contains(qi.ItemId)) { fir = true; break; }
                itemRows.Add(new Row
                {
                    Title = it != null ? it.Name : qi.ItemId,
                    Subtitle = fir ? "Найти в рейде (FIR) и сдать" : "Предмет для сдачи",
                    Right = "×" + qi.Count,
                    Badge = fir ? "FIR" : "",
                    BadgeColor = Palette.SharedCyan,
                    IconId = qi.ItemId,
                    Tag = qi.ItemId
                });
            }
            _itemsList.SetRows(itemRows);

            _btnActive.Enabled = _btnReady.Enabled = _btnDone.Enabled = _btnReset.Enabled = true;
            _btnActive.BackColor = st == 1 ? Theme.Current.Accent : Theme.Current.PanelAlt;
            _btnReady.BackColor = st == 3 ? Palette.InfoBlue : Theme.Current.PanelAlt;
            _btnReady.ForeColor = st == 3 ? Theme.Current.OnAccent : Theme.Current.Text;
            _btnDone.BackColor = st == 2 ? Theme.Current.Good : Theme.Current.PanelAlt;
            _btnDone.ForeColor = st == 2 ? Theme.Current.OnAccent : Theme.Current.Text;
        }

        void OnObjectiveProgressChanged(QuestObjective obj, int nextCount)
        {
            Quest q = _list.SelectedQuest;
            if (q == null || obj == null || string.IsNullOrEmpty(obj.Id)) return;
            Host.St.SetObjective(q.Id, obj.Id, nextCount);
            if (Host.St.GetQuest(q.Id) == 0 && nextCount > 0)
                Host.St.SetQuest(q.Id, 1);

            if (Host.St.GetQuest(q.Id) == 1)
            {
                bool allDone = q.Objectives.Count > 0;
                for (int i = 0; i < q.Objectives.Count; i++)
                {
                    QuestObjective o = q.Objectives[i];
                    if (o.Optional || string.IsNullOrEmpty(o.Id)) continue;
                    if (Host.St.GetObjective(q.Id, o.Id) < Math.Max(1, o.Count)) { allDone = false; break; }
                }
                if (allDone)
                {
                    Host.St.SetQuest(q.Id, 3); // Ready to turn in!
                    Host.Notify("Все цели выполнены! Сдайте задание «" + q.Name + "» торговцу.");
                }
            }
            Host.St.Save();
            Rebuild();
            Host.RefreshAll();
        }

        void OnObjectiveMapRequested(QuestObjective obj, string mapKey)
        {
            Quest q = _list.SelectedQuest;
            if (q == null || obj == null) return;
            Host.OpenMapObjective(mapKey, q.Id, obj.Id);
        }

        void MarkSelected(int value)
        {
            Quest q = _list.SelectedQuest;
            if (q == null) return;
            Host.St.SetQuest(q.Id, value);
            if (value == 2)
            {
                for (int i = 0; i < q.Objectives.Count; i++)
                    if (!string.IsNullOrEmpty(q.Objectives[i].Id))
                        Host.St.SetObjective(q.Id, q.Objectives[i].Id, Math.Max(1, q.Objectives[i].Count));
            }
            else if (value == 0)
            {
                for (int i = 0; i < q.Objectives.Count; i++)
                    if (!string.IsNullOrEmpty(q.Objectives[i].Id))
                        Host.St.SetObjective(q.Id, q.Objectives[i].Id, 0);
            }
            Host.St.Save();
            Host.Notify("«" + q.Name + "» — " + Ui.QuestStatusText(value).ToLowerInvariant());
            Rebuild();
            Host.RefreshAll();
        }

        void OpenPhotos()
        {
            Quest q = _list.SelectedQuest;
            if (q == null) return;
            string wiki = WikiPhotoService.FindWiki(Host.Data, q.Id);
            if (string.IsNullOrEmpty(wiki))
            {
                MessageBox.Show("Для этого задания ссылка на Wiki пока не найдена.");
                return;
            }
            using (QuestGallery gallery = new QuestGallery(q.Id, q.Name, wiki, ""))
                gallery.ShowDialog(this);
        }

        void UpdateCharBar()
        {
            _suppressEvents = true;
            _modeTabs.SelectKey(Host.Cfg.ActiveProfile);
            _suppressEvents = false;
            _levelValLbl.Text = Host.St.CharacterLevel > 0
                ? "Ур. ЧВК: " + Host.St.CharacterLevel
                : "Ур.: не задан";
            _factionBtn.Text = string.IsNullOrEmpty(Host.St.CharacterFaction)
                ? "ЧВК: Любая"
                : "ЧВК: " + Host.St.CharacterFaction;
        }

        void ChangeLevel(int delta)
        {
            int cur = Host.St.CharacterLevel;
            int next = Math.Max(0, Math.Min(79, cur + delta));
            Host.St.CharacterLevel = next;
            Host.St.Save();
            Rebuild();
        }

        void CycleFaction()
        {
            string f = Host.St.CharacterFaction;
            if (string.IsNullOrEmpty(f)) Host.St.CharacterFaction = "USEC";
            else if (string.Equals(f, "USEC", StringComparison.OrdinalIgnoreCase)) Host.St.CharacterFaction = "BEAR";
            else Host.St.CharacterFaction = "";
            Host.St.Save();
            Rebuild();
        }

        void EditTradersDialog()
        {
            string[] traders = { "Прапор", "Терапевт", "Скупщик", "Лыжник", "Миротворец", "Механик", "Барахольщик", "Егерь", "Реф" };
            using (Form f = new Form())
            {
                f.Text = "Уровни лояльности торговцев";
                f.StartPosition = FormStartPosition.CenterParent;
                f.Size = new Size(420, 420);
                f.BackColor = Theme.Current.Bg;
                f.ForeColor = Theme.Current.Text;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = false;

                TableLayoutPanel grid = new TableLayoutPanel();
                grid.Dock = DockStyle.Fill;
                grid.Padding = new Padding(14);
                grid.ColumnCount = 2;
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));

                Dictionary<string, ComboBox> boxes = new Dictionary<string, ComboBox>();
                for (int i = 0; i < traders.Length; i++)
                {
                    string t = traders[i];
                    Label lbl = Ui.Label(t, 9.5f, Theme.Current.Text, false);
                    lbl.Margin = new Padding(0, 6, 0, 6);
                    ComboBox cb = Ui.Combo(130);
                    cb.Items.Add("Не задан");
                    cb.Items.Add("УЛ 1");
                    cb.Items.Add("УЛ 2");
                    cb.Items.Add("УЛ 3");
                    cb.Items.Add("УЛ 4");
                    int cur = Host.St.GetTraderLoyalty(t);
                    cb.SelectedIndex = Math.Max(0, Math.Min(4, cur));
                    boxes[t] = cb;
                    grid.Controls.Add(lbl, 0, i);
                    grid.Controls.Add(cb, 1, i);
                }
                f.Controls.Add(grid);

                Panel bottom = new Panel(); bottom.Dock = DockStyle.Bottom; bottom.Height = 46; bottom.Padding = new Padding(14, 6, 14, 6);
                Button ok = Ui.AccentButton("Сохранить", 110); ok.Dock = DockStyle.Right; ok.DialogResult = DialogResult.OK;
                bottom.Controls.Add(ok);
                f.Controls.Add(bottom);
                f.AcceptButton = ok;

                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (KeyValuePair<string, ComboBox> kv in boxes)
                    {
                        if (kv.Value.SelectedIndex <= 0) Host.St.TraderLoyalty.Remove(kv.Key);
                        else Host.St.TraderLoyalty[kv.Key] = kv.Value.SelectedIndex;
                    }
                    Host.St.Save();
                    Rebuild();
                }
            }
        }

        void ShowBackupMenu(Control anchor)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Сохранить резервную копию / перенос…", null, delegate
            {
                Host.St.Save();
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "Экспорт резервной копии прогресса";
                    dlg.Filter = "OpenRaid Backup (*.openraid.json)|*.openraid.json";
                    dlg.FileName = "OpenRaid-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".openraid.json";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    ProgressBackupService.ExportBundle(dlg.FileName, Host.Cfg);
                    Host.Notify("Резервная копия сохранена: " + Path.GetFileName(dlg.FileName));
                }
            });
            menu.Items.Add("Восстановить из файла копии…", null, delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "Восстановление прогресса OpenRaid";
                    dlg.Filter = "OpenRaid Backup (*.openraid.json;*.json)|*.openraid.json;*.json";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string report;
                    bool ok = ProgressBackupService.ImportBundle(dlg.FileName, Host.Cfg, out report);
                    if (ok) Host.SwitchProfile(Host.Cfg.ActiveProfile);
                    MessageBox.Show(report, "Восстановление прогресса", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            });
            menu.Items.Add("Открыть папку автокопий", null, delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", ProgressBackupService.BackupDir); } catch { }
            });
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        public override void OnShow()
        {
            Rebuild();
        }
    }
}
