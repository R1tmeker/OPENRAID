using System;
using System.Drawing;
using System.Windows.Forms;

namespace OpenRaid
{
    // Shared in-app dialog; preserve native message boxes during early startup.
    static class MessageBox
    {
        public static DialogResult Show(string text) { return Show(text, "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.None); }
        public static DialogResult Show(string text, string title) { return Show(text, title, MessageBoxButtons.OK, MessageBoxIcon.None); }
        public static DialogResult Show(string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (Theme.Current == null || (buttons != MessageBoxButtons.OK && buttons != MessageBoxButtons.OKCancel && buttons != MessageBoxButtons.YesNo && buttons != MessageBoxButtons.YesNoCancel))
                return System.Windows.Forms.MessageBox.Show(text, title, buttons, icon);
            using (Form dialog = new Form())
            {
                dialog.Text = title; dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None; dialog.MaximizeBox = false; dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
                int width = Math.Min(560, Math.Max(360, work.Width - 48));
                Size measured = TextRenderer.MeasureText(text ?? "", Ui.FontRegular(10f), new Size(width - 48, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int height = Math.Min(Math.Max(230, measured.Height + 164), Math.Max(230, work.Height - 80));
                dialog.ClientSize = new Size(width, height);
                dialog.Padding = new Padding(1);
                dialog.Paint += delegate(object sender, PaintEventArgs e) { using (Pen border = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(border, 0, 0, dialog.Width - 1, dialog.Height - 1); };
                dialog.BackColor = Theme.Current.Bg; dialog.ForeColor = Theme.Current.Text; dialog.Font = Ui.FontRegular(9.5f);
                dialog.HandleCreated += delegate { Ui.ApplyDarkWindow(dialog); };
                Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 66; header.Padding = new Padding(22, 14, 22, 4);
                Color signal = icon == MessageBoxIcon.Error ? Theme.Current.Bad : icon == MessageBoxIcon.Warning ? Theme.Current.Warn : Theme.Current.Accent;
                Panel marker = new Panel(); marker.Dock = DockStyle.Left; marker.Width = 4; marker.BackColor = signal;
                Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Закрыть";
                close.Click += delegate { dialog.DialogResult = buttons == MessageBoxButtons.YesNo ? DialogResult.No : (buttons == MessageBoxButtons.OK ? DialogResult.OK : DialogResult.Cancel); dialog.Close(); };
                Label heading = new Label(); heading.Dock = DockStyle.Fill; heading.Text = title; heading.Font = Ui.FontBold(14f); heading.ForeColor = Theme.Current.Text;
                heading.Padding = new Padding(12, 0, 8, 0); heading.AutoEllipsis = true;
                heading.TextAlign = ContentAlignment.MiddleLeft; header.Controls.Add(heading); header.Controls.Add(close); header.Controls.Add(marker);
                Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = 70; footer.Padding = new Padding(18, 12, 18, 14); footer.BackColor = Theme.Current.Panel;
                FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill; actions.FlowDirection = FlowDirection.RightToLeft; actions.WrapContents = false;
                footer.Controls.Add(actions);
                TextBox body = new TextBox(); body.Multiline = true; body.ReadOnly = true; body.BorderStyle = BorderStyle.None;
                body.BackColor = Theme.Current.Bg; body.ForeColor = Theme.Current.Text; body.Font = Ui.FontRegular(10f); body.Text = text ?? "";
                body.ScrollBars = measured.Height > height - 164 ? ScrollBars.Vertical : ScrollBars.None;
                body.TabStop = false; body.Dock = DockStyle.Fill;
                Panel content = new Panel(); content.Dock = DockStyle.Fill; content.Padding = new Padding(22, 8, 22, 8); content.Controls.Add(body);
                dialog.Controls.Add(content); dialog.Controls.Add(footer); dialog.Controls.Add(header);
                if (buttons == MessageBoxButtons.YesNo || buttons == MessageBoxButtons.YesNoCancel)
                {
                    Button no = Ui.Button("Нет", 100); no.DialogResult = DialogResult.No; actions.Controls.Add(no); dialog.CancelButton = no;
                    Button yes = Ui.AccentButton("Да", 100); yes.DialogResult = DialogResult.Yes; actions.Controls.Add(yes); dialog.AcceptButton = no;
                    if (buttons == MessageBoxButtons.YesNoCancel) { Button cancel = Ui.Button("Отмена", 100); cancel.DialogResult = DialogResult.Cancel; actions.Controls.Add(cancel); dialog.CancelButton = cancel; }
                }
                else
                {
                    Button ok = Ui.AccentButton("Понятно", 110); ok.DialogResult = DialogResult.OK; actions.Controls.Add(ok); dialog.AcceptButton = ok;
                    if (buttons == MessageBoxButtons.OKCancel) { Button cancel = Ui.Button("Отмена", 100); cancel.DialogResult = DialogResult.Cancel; actions.Controls.Add(cancel); dialog.CancelButton = cancel; dialog.AcceptButton = cancel; }
                    else dialog.CancelButton = ok;
                }
                dialog.Shown += delegate { body.Select(0, 0); if (dialog.CancelButton is Control) ((Control)dialog.CancelButton).Focus(); };
                Form owner = Form.ActiveForm;
                return owner == null || owner.IsDisposed ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            }
        }
    }
}
