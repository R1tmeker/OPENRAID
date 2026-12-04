using System;
using System.Drawing;
using System.Windows.Forms;

namespace OpenRaid
{
    sealed class TextPromptDialog : Form
    {
        readonly TextBox _input;
        public string Value { get { return _input.Text.Trim(); } }
        public TextPromptDialog(string titleText, string caption, string initial)
        {
            Text = titleText; AccessibleName = titleText; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; ClientSize = new Size(520, 244); Padding = new Padding(1);
            BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text;
            Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width-1, Height-1); };
            Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 66; header.Padding = new Padding(20, 10, 18, 5);
            Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Закрыть"; close.DialogResult = DialogResult.Cancel;
            Label title = new Label(); title.Dock = DockStyle.Fill; title.Font = Ui.FontBold(14f); title.ForeColor = Theme.Current.Text; title.AutoEllipsis = true;
            title.Text = titleText; title.TextAlign = ContentAlignment.MiddleLeft; header.Controls.Add(title); header.Controls.Add(close);
            Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = 66; footer.BackColor = Theme.Current.Panel; footer.Padding = new Padding(18, 12, 18, 12);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill; actions.FlowDirection = FlowDirection.RightToLeft; actions.WrapContents = false;
            Button save = Ui.AccentButton("Готово", 118); save.DialogResult = DialogResult.OK;
            Button cancel = Ui.Button("Отмена", 104); cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(save); actions.Controls.Add(cancel); footer.Controls.Add(actions); AcceptButton = save; CancelButton = cancel;
            Panel body = new Panel(); body.Dock = DockStyle.Fill; body.Padding = new Padding(20, 0, 20, 8);
            Label description = new Label(); description.Dock = DockStyle.Top; description.Height = 39; description.Text = caption;
            description.Font = Ui.FontRegular(9.5f); description.ForeColor = Theme.Current.Muted; description.TextAlign = ContentAlignment.MiddleLeft;
            _input = Ui.SearchBox(300); _input.Dock = DockStyle.Top; _input.Text = initial ?? ""; _input.AccessibleName = caption;
            body.Controls.Add(_input); body.Controls.Add(description); Controls.Add(body); Controls.Add(footer); Controls.Add(header);
            Shown += delegate { _input.Focus(); _input.SelectAll(); };
        }
    }
}
