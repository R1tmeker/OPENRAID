using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OpenRaid
{
    sealed class InventoryPickerDialog : Form
    {
        readonly DataStore _data;
        readonly TextBox _search;
        readonly DarkList _list;
        readonly Label _count;
        readonly Button _select;
        public string SelectedItemId { get { return _list.SelectedTag as string; } }
        public InventoryPickerDialog(DataStore data, string mode)
        {
            _data = data; Text = "Добавить предмет"; AccessibleName = "Добавить предмет в инвентарь";
            StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            ClientSize = new Size(620, 560); Padding = new Padding(1); BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text;
            Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width-1, Height-1); };
            Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 75; header.Padding = new Padding(20, 10, 18, 5);
            Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Закрыть"; close.DialogResult = DialogResult.Cancel;
            Label title = new Label(); title.Dock = DockStyle.Fill; title.Font = Ui.FontBold(14f); title.ForeColor = Theme.Current.Text;
            title.Text = "Добавить предмет"; title.TextAlign = ContentAlignment.MiddleLeft; header.Controls.Add(title); header.Controls.Add(close);
            Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = 66; footer.BackColor = Theme.Current.Panel; footer.Padding = new Padding(18, 12, 18, 12);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill; actions.FlowDirection = FlowDirection.RightToLeft; actions.WrapContents = false;
            _select = Ui.AccentButton("Выбрать", 118); _select.DialogResult = DialogResult.OK;
            Button cancel = Ui.Button("Отмена", 104); cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(_select); actions.Controls.Add(cancel); footer.Controls.Add(actions); AcceptButton = _select; CancelButton = cancel;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; body.Padding = new Padding(20, 0, 20, 12);
            Label subtitle = new Label(); subtitle.Dock = DockStyle.Top; subtitle.Height = 27; subtitle.Font = Ui.FontRegular(9f); subtitle.ForeColor = Theme.Current.Muted;
            subtitle.Text = "Профиль " + mode.ToUpperInvariant() + " · выберите предмет, чтобы указать количество";
            Panel searchPanel = new Panel(); searchPanel.Dock = DockStyle.Top; searchPanel.Height = 42;
            _search = Ui.SearchBox(300); _search.Dock = DockStyle.Fill; _search.AccessibleName = "Поиск предмета"; searchPanel.Controls.Add(_search);
            _count = new Label(); _count.Dock = DockStyle.Top; _count.Height = 27; _count.Font = Ui.FontRegular(8.5f); _count.ForeColor = Theme.Current.Muted; _count.TextAlign = ContentAlignment.MiddleLeft;
            _list = Ui.List(); _list.RowHeight = 52; _list.ImageWidth = 38; _list.ImageHeight = 38; _list.EmptyText = "Ничего не найдено. Попробуйте другое название.";
            _list.SelectionChanged += delegate { _select.Enabled = SelectedItemId != null; };
            _list.ItemActivated += delegate { if (SelectedItemId != null) { DialogResult = DialogResult.OK; Close(); } };
            _search.TextChanged += delegate { Rebuild(); };
            body.Controls.Add(_list); body.Controls.Add(_count); body.Controls.Add(searchPanel); body.Controls.Add(subtitle);
            Controls.Add(body); Controls.Add(footer); Controls.Add(header);
            Rebuild(); Shown += delegate { _search.Focus(); };
        }
        void Rebuild()
        {
            string query = _search.Text.Trim(); int total = 0;
            List<Row> rows = new List<Row>();
            foreach (Item item in _data.Items)
            {
                if (query.Length > 0 && item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 && item.Short.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                total++;
                if (rows.Count < 80) rows.Add(new Row { Title = item.Name, Subtitle = item.Short, IconId = item.Id, Tag = item.Id });
            }
            _list.SetRows(rows); _select.Enabled = SelectedItemId != null;
            _count.Text = total > rows.Count ? "Найдено: " + total + " · показаны первые " + rows.Count : "Найдено: " + total;
        }
    }
}
