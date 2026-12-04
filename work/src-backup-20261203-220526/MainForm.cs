using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenRaid
{
    class MainForm : Form
    {
        const int WM_HOTKEY = 0x0312;
        const int HOTKEY_ID = 0x4F52;

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public Config Cfg;
        public State St;
        public DataStore Data;

        Panel _content;
        Panel _sidebar;
        Label _status;
        Dictionary<string, PageBase> _pages = new Dictionary<string, PageBase>();
        Dictionary<string, Button> _nav = new Dictionary<string, Button>();
        string _current = "";
        bool _hotkeyRegistered;

        static readonly string[] NavKeys = { "overview", "maps", "quests", "items", "kappa", "bosses", "weapons", "settings" };
        static readonly string[] NavText = { "●  Обзор", "▤  Карты", "✓  Квесты", "◈  Предметы", "★  Каппа", "☠  Боссы", "⌁  Оружейник", "⚙  Настройки" };

        public MainForm()
        {
            Cfg = Config.Load();
            Theme.Current = Theme.Get(Cfg.Theme);
            St = State.Load();
            try { Data = DataStore.Load(); }
            catch (Exception ex)
            {
                Data = new DataStore();
                Data.DataDir = DataStore.FindDataDir();
                Data.DataWarnings.Add("Не удалось загрузить данные: " + ex.Message);
            }

            Text = "OpenRaid — открытый помощник для Escape from Tarkov";
            BackColor = Theme.Current.Bg;
            ForeColor = Theme.Current.Text;
            Font = Ui.FontRegular(9.5f);
            MinimumSize = new Size(1080, 700);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Ui.SetDoubleBuffered(this);

            if (Cfg.X >= 0 && Cfg.Y >= 0)
            {
                Rectangle b = new Rectangle(Cfg.X, Cfg.Y, Cfg.W, Cfg.H);
                bool ok = false;
                foreach (Screen s in Screen.AllScreens)
                    if (s.WorkingArea.IntersectsWith(b)) ok = true;
                if (ok) Bounds = b;
                else Size = new Size(1420, 900);
            }
            else
            {
                Size = new Size(1420, 900);
            }
            TopMost = Cfg.TopMost;

            BuildUi();
            ShowPage("overview");

        }

        void BuildUi()
        {
            _sidebar = new Panel();
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = 224;
            _sidebar.BackColor = Theme.Current.Panel;
            _sidebar.Padding = new Padding(0, 0, 0, 0);
            Controls.Add(_sidebar);

            Panel logo = new Panel();
            logo.Dock = DockStyle.Top;
            logo.Height = 88;
            logo.BackColor = Theme.Current.Panel;
            _sidebar.Controls.Add(logo);

            Label brand = Ui.Label("OPEN RAID", 17f, Theme.Current.Accent, true);
            brand.Location = new Point(20, 22);
            logo.Controls.Add(brand);
            Label tag = Ui.Label("помощник в рейдах", 8.5f, Theme.Current.Muted, false);
            tag.Location = new Point(21, 51);
            logo.Controls.Add(tag);

            Label footer = Ui.Label(FooterText(), 8f, Theme.Current.Muted, false);
            footer.Dock = DockStyle.Bottom;
            footer.Height = 54;
            footer.Padding = new Padding(18, 8, 8, 0);
            footer.TextAlign = ContentAlignment.TopLeft;
            _sidebar.Controls.Add(footer);

            for (int i = 0; i < NavKeys.Length; i++)
            {
                Button b = new Button();
                b.Text = NavText[i];
                b.Tag = NavKeys[i];
                b.Dock = DockStyle.Top;
                b.Height = 44;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Theme.Current.PanelAlt;
                b.BackColor = Theme.Current.Panel;
                b.ForeColor = Theme.Current.Muted;
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(18, 0, 0, 0);
                b.Font = Ui.FontRegular(10.5f);
                b.Cursor = Cursors.Hand;
                b.Click += NavClick;
                _sidebar.Controls.Add(b);
                _nav[NavKeys[i]] = b;
                b.BringToFront();
            }
            logo.BringToFront();

            _status = new Label();
            _status.Dock = DockStyle.Bottom;
            _status.Height = 27;
            _status.BackColor = Theme.Current.Panel;
            _status.ForeColor = Theme.Current.Muted;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Padding = new Padding(26, 0, 0, 0);
            _status.Font = Ui.FontRegular(8.5f);
            Controls.Add(_status);

            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            _content.BackColor = Theme.Current.Bg;
            Controls.Add(_content);
            _content.BringToFront();

            AddPage("overview", new OverviewPage(this));
            AddPage("maps", new MapPage(this));
            AddPage("quests", new QuestsPage(this));
            AddPage("items", new ItemsPage(this));
            AddPage("kappa", new KappaPage(this));
            AddPage("bosses", new BossesPage(this));
            AddPage("weapons", new WeaponsPage(this));
            AddPage("settings", new SettingsPage(this));
        }

        string FooterText()
        {
            string built = "нет данных";
            string count = "";
            string v;
            if (Data.Meta.TryGetValue("built", out v)) built = v;
            if (Data.Meta.TryGetValue("quests", out v)) count = v + " квестов";
            return "Данные: " + built + "\n" + count + "\nCtrl+M — свернуть";
        }

        void AddPage(string key, PageBase page)
        {
            page.Visible = false;
            _pages[key] = page;
            _content.Controls.Add(page);
        }

        void NavClick(object sender, EventArgs e)
        {
            Button b = (Button)sender;
            ShowPage((string)b.Tag);
        }

        public void ShowPage(string key)
        {
            PageBase page;
            if (!_pages.TryGetValue(key, out page)) return;
            foreach (KeyValuePair<string, PageBase> kv in _pages)
                kv.Value.Visible = false;
            page.Visible = true;
            page.BringToFront();
            _current = key;

            foreach (KeyValuePair<string, Button> kv in _nav)
            {
                bool sel = kv.Key == key;
                kv.Value.BackColor = sel ? Theme.Current.PanelAlt : Theme.Current.Panel;
                kv.Value.ForeColor = sel ? Theme.Current.Accent : Theme.Current.Muted;
            }
            try { page.OnShow(); } catch { }
        }

        public void Notify(string text)
        {
            _status.Text = "  " + text;
        }

        public void OpenMap(string mapKey)
        {
            ShowPage("maps");
            MapPage p = _pages["maps"] as MapPage;
            if (p != null) p.SelectMap(mapKey);
        }

        public void OpenQuest(string questId)
        {
            ShowPage("quests");
            QuestsPage p = _pages["quests"] as QuestsPage;
            if (p != null) p.SelectQuest(questId);
        }

        public void OpenItem(string itemId)
        {
            ShowPage("items");
            ItemsPage p = _pages["items"] as ItemsPage;
            if (p != null) p.SelectItem(itemId);
        }

        public void RefreshAll()
        {
            PageBase page;
            if (_pages.TryGetValue(_current, out page)) page.OnShow();
            PageBase overview;
            if (_pages.TryGetValue("overview", out overview)) overview.OnShow();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _hotkeyRegistered = RegisterHotKey(Handle, HOTKEY_ID, 0x0002 /* Ctrl */, 0x4D /* M */);
            if (!_hotkeyRegistered)
                Notify("Ctrl+M занято. Окно можно вернуть через панель задач.");
            if (Data.DataWarnings.Count > 0)
            {
                MessageBox.Show("Некоторые данные не загрузились:\n\n" +
                    string.Join("\n", Data.DataWarnings.ToArray()) +
                    "\n\nПапка данных: " + Data.DataDir +
                    "\n\nПроверьте файлы или запустите в папке проекта python tools\\fetch_data.py, затем перезапустите OpenRaid.",
                    "OpenRaid — данные", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            if (_hotkeyRegistered) UnregisterHotKey(Handle, HOTKEY_ID);
            _hotkeyRegistered = false;
            Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Cfg.X = b.X; Cfg.Y = b.Y; Cfg.W = b.Width; Cfg.H = b.Height;
            Cfg.Save();
            St.Save();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus)
                {
                    WindowState = FormWindowState.Minimized;
                }
                else
                {
                    Show();
                    WindowState = FormWindowState.Normal;
                    Activate();
                    BringToFront();
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                WindowState = FormWindowState.Minimized;
                return true;
            }
            if (keyData == Keys.F1)
            {
                MessageBox.Show(
                    "OpenRaid — подсказка\n\n" +
                    "Ctrl+M — свернуть/показать окно\n" +
                    "Esc — свернуть окно в панель задач\n" +
                    "F1 — эта подсказка\n\n" +
                    "Карты: колесо — зум, ЛКМ — сдвиг, двойной щелчок — вписать.\n" +
                    "ПКМ по карте — поставить свою точку.\n" +
                    "В «Квестах» отмечайте задания: активно / выполнено.\n" +
                    "ПКМ на карте и выбор выхода покажут расстояние по прямой.\n\n" +
                    "Приложение не вмешивается в игру: только окно рядом.",
                    "OpenRaid");
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
