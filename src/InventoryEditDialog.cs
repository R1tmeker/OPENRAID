using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace OpenRaid
{
    sealed class NumberStepper : UserControl
    {
        readonly TextBox _value;
        int _maximum = 10000000;
        public int Maximum { get { return _maximum; } set { _maximum = Math.Max(0, value); Value = Value; } }
        public int Value
        {
            get { int n; return int.TryParse(_value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? Math.Max(0, Math.Min(_maximum, n)) : 0; }
            set { _value.Text = Math.Max(0, Math.Min(_maximum, value)).ToString(CultureInfo.InvariantCulture); }
        }
        public NumberStepper()
        {
            Size = new Size(164, 34); BackColor = Theme.Current.Panel;
            Button minus = Ui.Button("−", 34); minus.Dock = DockStyle.Left; minus.AccessibleName = "Уменьшить";
            Button plus = Ui.Button("+", 34); plus.Dock = DockStyle.Right; plus.AccessibleName = "Увеличить";
            _value = new TextBox(); _value.Dock = DockStyle.Fill; _value.BorderStyle = BorderStyle.FixedSingle;
            _value.BackColor = Theme.Current.Panel; _value.ForeColor = Theme.Current.Text; _value.Font = Ui.FontRegular(11f);
            _value.TextAlign = HorizontalAlignment.Center; _value.AccessibleName = "Количество"; _value.MaxLength = 8; _value.Text = "0";
            _value.KeyPress += delegate(object sender, KeyPressEventArgs e) { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            _value.Leave += delegate { Value = Value; };
            _value.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Up) { Value = Value + 1; e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Value = Value - 1; e.Handled = true; }
            };
            minus.Click += delegate { Value = Value - 1; }; plus.Click += delegate { if (Value < Maximum) Value = Value + 1; };
            Controls.Add(_value); Controls.Add(plus); Controls.Add(minus);
        }
    }

    sealed class InventoryEditDialog : Form
    {
        readonly NumberStepper _quantity, _uses;
        public int Quantity { get { return _quantity.Value; } }
        public int Uses { get { return _uses == null ? 0 : _uses.Value; } }
        public InventoryEditDialog(string itemName, string mode, int quantity, int maxUses, int uses)
        {
            Text = "Инвентарь"; AccessibleName = "Инвентарь: " + itemName;
            StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            ClientSize = new Size(500, maxUses > 0 ? 310 : 254); Padding = new Padding(1);
            BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text;
            Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width-1, Height-1); };
            Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 75; header.Padding = new Padding(20, 10, 18, 5);
            Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Закрыть"; close.DialogResult = DialogResult.Cancel;
            Label title = new Label(); title.Dock = DockStyle.Fill; title.Font = Ui.FontBold(14f); title.ForeColor = Theme.Current.Text; title.AutoEllipsis = true;
            title.Text = itemName; title.TextAlign = ContentAlignment.MiddleLeft; header.Controls.Add(title); header.Controls.Add(close);
            Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = 66; footer.BackColor = Theme.Current.Panel; footer.Padding = new Padding(18, 12, 18, 12);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill; actions.FlowDirection = FlowDirection.RightToLeft; actions.WrapContents = false;
            Button save = Ui.AccentButton("Сохранить", 118); save.DialogResult = DialogResult.OK;
            Button cancel = Ui.Button("Отмена", 104); cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(save); actions.Controls.Add(cancel); footer.Controls.Add(actions); AcceptButton = save; CancelButton = cancel;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; body.Padding = new Padding(20, 0, 20, 0);
            Label subtitle = Ui.Label("ПРОФИЛЬ " + mode.ToUpperInvariant(), 8f, Theme.Current.Muted, true); subtitle.Location = new Point(20, 0); body.Controls.Add(subtitle);
            Label qtyLabel = Ui.Label("Количество в наличии", 9.5f, Theme.Current.Text, true); qtyLabel.Location = new Point(20, 36); body.Controls.Add(qtyLabel);
            _quantity = new NumberStepper(); _quantity.Location = new Point(300, 29); _quantity.Value = quantity; body.Controls.Add(_quantity);
            if (maxUses > 0)
            {
                Label useLabel = Ui.Label("Осталось использований из " + maxUses, 9.2f, Theme.Current.Text, false); useLabel.Location = new Point(20, 91); body.Controls.Add(useLabel);
                _uses = new NumberStepper(); _uses.Location = new Point(300, 84); _uses.Maximum = maxUses; _uses.Value = uses; body.Controls.Add(_uses);
            }
            Controls.Add(body); Controls.Add(footer); Controls.Add(header);
        }
    }
}
