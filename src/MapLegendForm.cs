using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenRaid
{
    sealed class MapLegendForm : Form
    {
        public MapLegendForm(MapView map)
        {
            Text = "Обозначения карты"; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            ClientSize = new Size(570, 514); Padding = new Padding(1);
            BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text;
            AccessibleName = "Обозначения карты";
            Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width-1, Height-1); };
            Panel header = new Panel(); header.Dock = DockStyle.Top; header.Height = 66; header.Padding = new Padding(22, 10, 20, 0);
            Button close = Ui.Button("×", 36); close.Dock = DockStyle.Right; close.AccessibleName = "Закрыть"; close.Click += delegate { Close(); };
            Label title = new Label(); title.Dock = DockStyle.Fill; title.Text = "Обозначения карты"; title.Font = Ui.FontBold(15f); title.ForeColor = Theme.Current.Text; title.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(title); header.Controls.Add(close);
            Panel footer = new Panel(); footer.Dock = DockStyle.Bottom; footer.Height = 65; footer.BackColor = Theme.Current.Panel; footer.Padding = new Padding(16, 12, 16, 12);
            Button done = Ui.AccentButton("Понятно", 110); done.Dock = DockStyle.Right; done.DialogResult = DialogResult.OK; footer.Controls.Add(done); CancelButton = done; AcceptButton = done;
            Label note = new Label(); note.Dock = DockStyle.Bottom; note.Height = 64; note.Padding = new Padding(22, 6, 20, 8); note.Font = Ui.FontRegular(8.5f); note.ForeColor = Theme.Current.Muted;
            note.Text = "Оранжевая точка — есть условие. Пунктирная рамка квеста — альтернативное место. Нажмите на метку карты, чтобы увидеть подробности.";
            LegendGrid grid = new LegendGrid(map); grid.Dock = DockStyle.Fill;
            Controls.Add(grid); Controls.Add(note); Controls.Add(footer); Controls.Add(header);
        }
        sealed class LegendGrid : Control
        {
            readonly MapView _map;
            readonly string[] _titles = { "Выход ЧВК", "Выход дикого", "Совместный выход", "Переход", "Нужен ключ", "Рубильник", "Выход с условием", "Найти место", "Забрать предмет", "Заложить предмет", "Пометить объект", "Устранить цель" };
            public LegendGrid(MapView map) { _map = map; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int colWidth = Math.Max(1, (ClientSize.Width - 40) / 2);
                int rowHeight = Math.Max(38, ClientSize.Height / 6);
                for (int i = 0; i < _titles.Length; i++)
                {
                    int x = 20 + (i / 6) * colWidth, y = (i % 6) * rowHeight;
                    Rectangle tile = new Rectangle(x, y + 3, colWidth - 8, rowHeight - 6);
                    Ui.FillRound(e.Graphics, tile, 7, Theme.Current.Panel);
                    _map.DrawLegendMarker(e.Graphics, new PointF(x + 24, y + rowHeight / 2f), i);
                    TextRenderer.DrawText(e.Graphics, _titles[i], Ui.FontRegular(9f), new Rectangle(x + 46, y, colWidth - 55, rowHeight), Theme.Current.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
