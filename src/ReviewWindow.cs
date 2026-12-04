using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenRaid
{
    // Shared, resizable shell for review workflows. The caller owns contents and actions.
    sealed class ReviewWindow : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr handle, int message, int wParam, int lParam);
        public readonly Panel Content;
        public ReviewWindow(string title, Size initial, Size minimum)
        {
            Text = title; AccessibleName = title; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; MinimumSize = minimum; Size = initial;
            Padding = new Padding(1); BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text; Font = Ui.FontRegular(9.5f);
            SetStyle(ControlStyles.ResizeRedraw, true);
            Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width-1, Height-1); };
            Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 62; header.BackColor = Theme.Current.Panel; header.Padding = new Padding(20, 10, 16, 8);
            Label caption = new Label(); caption.Dock = DockStyle.Fill; caption.Text = title; caption.Font = Ui.FontBold(14f); caption.ForeColor = Theme.Current.Text; caption.AutoEllipsis = true; caption.TextAlign = ContentAlignment.MiddleLeft;
            Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Отменить и закрыть"; close.DialogResult = DialogResult.Cancel;
            header.Controls.Add(caption); header.Controls.Add(close);
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };
            header.MouseDown += drag; caption.MouseDown += drag;
            Content = new Panel(); Content.Dock = DockStyle.Fill; Content.Padding = new Padding(14, 8, 14, 0); Content.BackColor = Theme.Current.Bg;
            Controls.Add(Content); Controls.Add(header);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || (int)m.Result != 1) return;
            long pos = m.LParam.ToInt64(); int x = unchecked((short)(pos & 0xffff)); int y = unchecked((short)((pos >> 16) & 0xffff));
            Point p = PointToClient(new Point(x,y)); const int edge = 7;
            bool left = p.X < edge, right = p.X >= ClientSize.Width-edge, top = p.Y < edge, bottom = p.Y >= ClientSize.Height-edge;
            if (top && left) m.Result = (IntPtr)13; else if (top && right) m.Result = (IntPtr)14;
            else if (bottom && left) m.Result = (IntPtr)16; else if (bottom && right) m.Result = (IntPtr)17;
            else if (left) m.Result = (IntPtr)10; else if (right) m.Result = (IntPtr)11;
            else if (top) m.Result = (IntPtr)12; else if (bottom) m.Result = (IntPtr)15;
        }
    }
}
