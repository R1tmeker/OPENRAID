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
        public RaidPrepStore Prep;
        public DataStore Data;

        Panel _content;
        Panel _sidebar;
        Label _status;
        Label _brand, _tag, _footer;
        Button _collapseBtn;
        Dictionary<string, PageBase> _pages = new Dictionary<string, PageBase>();
        Dictionary<string, Button> _nav = new Dictionary<string, Button>();
        Dictionary<string, FleaPrices> _prepPrices = new Dictionary<string, FleaPrices>(StringComparer.OrdinalIgnoreCase);
        string _current = "";
        bool _hotkeyRegistered;
        public bool IsMapFullscreen { get; private set; }

        static readonly string[] NavKeys = { "overview", "maps", "prep", "quests", "items", "kappa", "bosses", "weapons", "settings" };
        static readonly string[] NavText = { "Обзор", "Карты", "Подготовка", "Квесты", "Предметы", "Каппа", "Боссы", "Оружейник", "Настройки" };

        public MainForm()
        {
            Cfg = Config.Load();
            Theme.Current = Theme.Get(Cfg.Theme);
            Prep = RaidPrepStore.Load();
            if (Prep != null && !string.IsNullOrEmpty(Prep.Mode))
                Cfg.ActiveProfile = Prep.Mode;
            St = State.LoadProfile(Cfg.ActiveProfile);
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
            ApplySidebarCollapse(Cfg.SidebarCollapsed);
            ShowPage("overview");
            HandleCreated += delegate { Ui.ApplyDarkWindow(this); };
            if (IsHandleCreated) Ui.ApplyDarkWindow(this);
        }

        void BuildUi()
        {
            _sidebar = new Panel();
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = 224;
            _sidebar.BackColor = Theme.Current.Panel;
            _sidebar.Padding = new Padding(0, 0, 1, 0);
            _sidebar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen p = new Pen(Ui.A(Theme.Current.Border, 140), 1f))
                    e.Graphics.DrawLine(p, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };
            Controls.Add(_sidebar);

            Panel logo = new Panel();
            logo.Dock = DockStyle.Top;
            logo.Height = 82;
            logo.BackColor = Theme.Current.Panel;
            _sidebar.Controls.Add(logo);

            _brand = Ui.Label("OPEN RAID", 17f, Theme.Current.Accent, true);
            _brand.Location = new Point(20, 20);
            logo.Controls.Add(_brand);
            _tag = Ui.Label("помощник в рейдах", 8.5f, Theme.Current.Muted, false);
            _tag.Location = new Point(21, 49);
            logo.Controls.Add(_tag);

            _collapseBtn = Ui.Button("◀", 28);
            _collapseBtn.Height = 26;
            _collapseBtn.Location = new Point(186, 24);
            _collapseBtn.Margin = Padding.Empty;
            _collapseBtn.Click += delegate { ToggleSidebarCollapse(); };
            logo.Controls.Add(_collapseBtn);

            _footer = Ui.Label(FooterText(), 8f, Theme.Current.Muted, false);
            _footer.Dock = DockStyle.Bottom;
            _footer.Height = 58;
            _footer.Padding = new Padding(18, 6, 8, 4);
            _footer.TextAlign = ContentAlignment.TopLeft;
            _sidebar.Controls.Add(_footer);

            for (int i = 0; i < NavKeys.Length; i++)
            {
                ModernButton b = new ModernButton();
                b.IsNav = true;
                b.NavKey = NavKeys[i];
                b.Text = NavText[i];
                b.Tag = NavKeys[i];
                b.Dock = DockStyle.Top;
                b.Height = 40;
                b.BackColor = Theme.Current.Panel;
                b.ForeColor = Theme.Current.Muted;
                b.Font = Ui.FontRegular(9.8f);
                b.Click += NavClick;
                _sidebar.Controls.Add(b);
                _nav[NavKeys[i]] = b;
                b.BringToFront();
            }
            logo.BringToFront();

            _status = new Label();
            _status.Dock = DockStyle.Bottom;
            _status.Height = 28;
            _status.BackColor = Theme.Current.Panel;
            _status.ForeColor = Theme.Current.Muted;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Padding = new Padding(20, 0, 0, 0);
            _status.Font = Ui.FontRegular(8.5f);
            _status.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen p = new Pen(Ui.A(Theme.Current.Border, 120), 1f))
                    e.Graphics.DrawLine(p, 0, 0, _status.Width, 0);
            };
            Controls.Add(_status);

            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            _content.BackColor = Theme.Current.Bg;
            Controls.Add(_content);
            _content.BringToFront();

            AddPage("overview", new OverviewPage(this));
            AddPage("maps", new MapPage(this));
            AddPage("prep", new RaidPrepPage(this));
            AddPage("quests", new QuestsPage(this));
            AddPage("items", new ItemsPage(this));
            AddPage("kappa", new KappaPage(this));
            AddPage("bosses", new BossesPage(this));
            AddPage("weapons", new WeaponsPage(this));
            AddPage("settings", new SettingsPage(this));
        }

        void ToggleSidebarCollapse()
        {
            ApplySidebarCollapse(!Cfg.SidebarCollapsed);
            Cfg.Save();
        }

        void ApplySidebarCollapse(bool collapsed)
        {
            Cfg.SidebarCollapsed = collapsed;
            _sidebar.Width = collapsed ? 58 : 224;
            _brand.Visible = !collapsed;
            _tag.Visible = !collapsed;
            _footer.Visible = !collapsed;
            _collapseBtn.Text = collapsed ? "»" : "«";
            _collapseBtn.Location = collapsed ? new Point(14, 24) : new Point(182, 24);
            for (int i = 0; i < NavKeys.Length; i++)
            {
                ModernButton b = _nav[NavKeys[i]] as ModernButton;
                if (b != null)
                {
                    b.NavCollapsed = collapsed;
                    b.Text = NavText[i];
                    b.Invalidate();
                }
            }
        }

        public void SetMapFullscreen(bool full)
        {
            if (IsMapFullscreen == full) return;
            IsMapFullscreen = full;
            _sidebar.Visible = !full;
            _status.Visible = !full;
            MapPage mp = _pages["maps"] as MapPage;
            if (mp != null) mp.OnFullscreenChanged(full);
        }

        public void SwitchProfile(string profile)
        {
            string norm = (profile ?? "pvp").ToLowerInvariant();
            if (norm != "pvp" && norm != "pve" && norm != "spt") norm = "pvp";
            if (St != null) St.Save();
            Cfg.ActiveProfile = norm;
            Cfg.Save();
            St = State.LoadProfile(norm);
            if (Prep != null && !string.Equals(Prep.Mode, norm, StringComparison.OrdinalIgnoreCase))
            {
                Prep.Mode = norm;
                Prep.Save();
            }
            if (_footer != null) _footer.Text = FooterText();
            RefreshAll();
            Notify("Профиль переключён: " + norm.ToUpperInvariant());
        }

        string FooterText()
        {
            string built = "нет данных";
            string count = "";
            string v;
            if (Data.Meta.TryGetValue("built", out v)) built = v;
            if (Data.Meta.TryGetValue("quests", out v)) count = v + " квестов";
            return "Профиль: " + Cfg.ActiveProfile.ToUpperInvariant() + "\nДанные: " + built + " · " + count + "\nCtrl+M — свернуть";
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
            if (key != "maps" && IsMapFullscreen) SetMapFullscreen(false);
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
                ModernButton mb = kv.Value as ModernButton;
                if (mb != null)
                {
                    mb.NavActive = sel;
                    mb.Font = sel ? Ui.FontBold(9.8f) : Ui.FontRegular(9.8f);
                    mb.Invalidate();
                }
                else
                {
                    kv.Value.BackColor = sel ? Theme.Current.PanelAlt : Theme.Current.Panel;
                    kv.Value.ForeColor = sel ? Theme.Current.Accent : Theme.Current.Muted;
                }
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

        public void OpenMapObjective(string mapKey, string questId, string objectiveId)
        {
            ShowPage("maps");
            MapPage p = _pages["maps"] as MapPage;
            if (p != null) p.FocusObjective(mapKey, questId, objectiveId);
        }

        public void OpenPrep(string mapKey)
        {
            if (Prep != null && !string.IsNullOrEmpty(mapKey))
            {
                Prep.SelectedMap = mapKey;
                Prep.Save();
            }
            ShowPage("prep");
            RaidPrepPage p = _pages["prep"] as RaidPrepPage;
            if (p != null) p.OpenWithMap(mapKey);
        }

        public FleaPrices GetPrepPrices(string mode)
        {
            string key = string.Equals(mode, "pve", StringComparison.OrdinalIgnoreCase) ? "pve" : "regular";
            if (string.Equals(mode, "spt", StringComparison.OrdinalIgnoreCase)) return null;
            FleaPrices cached;
            if (!_prepPrices.TryGetValue(key, out cached))
            {
                cached = FleaPrices.Load(key);
                _prepPrices[key] = cached;
            }
            return cached;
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
            if (_footer != null) _footer.Text = FooterText();
            PageBase page;
            if (_pages.TryGetValue(_current, out page)) page.OnShow();
            PageBase overview;
            if (_pages.TryGetValue("overview", out overview) && _current != "overview") overview.OnShow();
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
            if (Prep != null) Prep.Save();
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
                if (IsMapFullscreen) { SetMapFullscreen(false); return true; }
                WindowState = FormWindowState.Minimized;
                return true;
            }
            if (_current == "maps")
            {
                MapPage mp = _pages["maps"] as MapPage;
                if (mp != null && mp.HandleShortcut(keyData)) return true;
            }
            if (keyData == Keys.F1)
            {
                MessageBox.Show(
                    "OpenRaid — подсказка\n\n" +
                    "Ctrl+M — свернуть/показать окно\n" +
                    "Esc — выйти из полного экрана / свернуть окно\n" +
                    "F1 — эта подсказка\n\n" +
                    "Карты:\n" +
                    "  Колесо мыши / + / − — масштаб, 0 — вписать карту\n" +
                    "  ЛКМ — сдвиг карты, клик по метке — детали и фото\n" +
                    "  ПКМ по карте — поставить свою позицию вручную\n" +
                    "  C — вернуться к моей позиции, R — пересчитать маршрут\n" +
                    "  F11 / F — полноэкранный режим, Ctrl+F — поиск точки\n" +
                    "  1–6 — быстрое переключение этажей\n\n" +
                    "Приложение не вмешивается в игру: только окно рядом.",
                    "OpenRaid");
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
