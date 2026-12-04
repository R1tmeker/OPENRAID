using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenRaid
{
    static class PageKit
    {
        public static Panel Header(string title, string subtitle, Control[] actions)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Theme.Current.Bg;
            Label t = Ui.Title(title);
            t.Location = new Point(0, 0);
            p.Controls.Add(t);
            Label s = Ui.Subtitle(subtitle);
            s.Location = new Point(1, 38);
            p.Controls.Add(s);
            if (actions != null && actions.Length > 0)
            {
                FlowLayoutPanel f = new FlowLayoutPanel();
                f.FlowDirection = FlowDirection.LeftToRight;
                f.WrapContents = false;
                f.AutoSize = true;
                f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                f.Dock = DockStyle.Right;
                f.Padding = new Padding(0, 8, 0, 0);
                f.BackColor = Theme.Current.Bg;
                for (int i = 0; i < actions.Length; i++) f.Controls.Add(actions[i]);
                p.Controls.Add(f);
            }
            return p;
        }

        public static CardPanel Section(string title, string subtitle, out Panel body)
        {
            CardPanel c = Ui.Card();
            c.Padding = new Padding(14, 52, 14, 14);
            Label t = Ui.Label(title, 11f, Theme.Current.Text, true);
            t.Location = new Point(15, 12);
            c.Controls.Add(t);
            if (subtitle != "")
            {
                Label s = Ui.Label(subtitle, 8.3f, Theme.Current.Muted, false);
                s.Location = new Point(15, 33);
                c.Controls.Add(s);
            }
            body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = c.BackColor;
            c.Controls.Add(body);
            return c;
        }

        public static string QuestThumb(Quest q, DataStore data)
        {
            string p = Images.QuestPath(q.Id);
            if (File.Exists(p)) return p;
            return Images.TraderPath(q.Trader, data);
        }

        public static void Clear(Control parent)
        {
            while (parent.Controls.Count > 0)
            {
                Control c = parent.Controls[0];
                parent.Controls.RemoveAt(0);
                c.Dispose();
            }
        }

        public static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= max) return s;
            int cut = s.LastIndexOf(' ', Math.Min(max, s.Length - 1));
            if (cut < max / 2) cut = max;
            return s.Substring(0, cut).TrimEnd(',', '.', ' ') + "…";
        }

        public static void SetExclusive(Chip[] chips, Chip on)
        {
            for (int i = 0; i < chips.Length; i++)
            {
                chips[i].Checked = chips[i] == on;
                chips[i].Invalidate();
            }
        }

        public static Label Small(string text, Color color)
        {
            Label l = Ui.Label(text, 8.5f, color, false);
            l.Margin = new Padding(0, 0, 0, 0);
            return l;
        }
    }

    // ================================================================== overview

    class OverviewPage : PageBase
    {
        StatCard _statQuests, _statMaps, _statKappa, _statItems;
        HeroPanel _hero;
        string _heroMap = "";
        FlowLayoutPanel _mapFlow;
        DarkList _activeList, _itemsList;

        public OverviewPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 238f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 14f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            Button sync = Ui.AccentButton("Синхронизировать логи", 192);
            sync.Click += SyncLogs;
            Button import = Ui.Button("Импорт SPT", 116);
            import.Click += ImportSpt;
            Button all = Ui.Button("Все квесты", 116);
            all.Click += delegate { Host.ShowPage("quests"); };
            root.Controls.Add(PageKit.Header("Обзор",
                "Что делать в следующем рейде: карты, активные задания и предметы.", new Control[] { sync, import, all }), 0, 0);

            _hero = new HeroPanel();
            _hero.Dock = DockStyle.Fill;
            _hero.Kicker = "СЛЕДУЮЩИЙ РЕЙД";
            root.Controls.Add(_hero, 0, 1);

            Button open = Ui.AccentButton("Открыть карту", 154);
            open.Location = new Point(30, 238 - 58);
            open.Click += delegate { if (_heroMap != "") Host.OpenMap(_heroMap); };
            _hero.Controls.Add(open);
            Button quests = Ui.Button("Все задания", 130);
            quests.Location = new Point(194, 238 - 58);
            quests.Click += delegate { Host.ShowPage("quests"); };
            _hero.Controls.Add(quests);

            TableLayoutPanel stats = new TableLayoutPanel();
            stats.Dock = DockStyle.Fill;
            stats.ColumnCount = 4;
            stats.RowCount = 1;
            for (int i = 0; i < 4; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _statQuests = new StatCard(); _statQuests.Caption = "Активных квестов"; _statQuests.Glyph = "✓";
            _statMaps = new StatCard(); _statMaps.Caption = "Карт с заданиями"; _statMaps.Glyph = "▤";
            _statKappa = new StatCard(); _statKappa.Caption = "Собрано для Каппы"; _statKappa.Glyph = "★"; _statKappa.Accent = Theme.Current.Warn;
            _statItems = new StatCard(); _statItems.Caption = "Предметов в базе"; _statItems.Glyph = "◈"; _statItems.Accent = Theme.Current.Good;
            StatCard[] statCards = new StatCard[] { _statQuests, _statMaps, _statKappa, _statItems };
            for (int i = 0; i < statCards.Length; i++) statCards[i].Dock = DockStyle.Fill;
            stats.Controls.Add(_statQuests, 0, 0);
            stats.Controls.Add(_statMaps, 1, 0);
            stats.Controls.Add(_statKappa, 2, 0);
            stats.Controls.Add(_statItems, 3, 0);
            root.Controls.Add(stats, 0, 3);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 3;
            body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29f));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23f));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(body, 0, 5);

            Panel mapBody;
            CardPanel mapCard = PageKit.Section("Приоритет карт", "Где больше всего ваших активных заданий", out mapBody);
            mapCard.Margin = new Padding(0, 0, 12, 0);
            mapCard.Dock = DockStyle.Fill;
            _mapFlow = new FlowLayoutPanel();
            _mapFlow.Dock = DockStyle.Fill;
            _mapFlow.WrapContents = true;
            _mapFlow.AutoScroll = false;
            _mapFlow.BackColor = mapCard.BackColor;
            _mapFlow.Resize += delegate { SizeMapCards(); };
            mapBody.Controls.Add(_mapFlow);
            body.Controls.Add(mapCard, 0, 0);

            Panel activeBody;
            CardPanel activeCard = PageKit.Section("Активные задания", "Двойной щелчок — открыть", out activeBody);
            activeCard.Margin = new Padding(0, 0, 12, 0);
            activeCard.Dock = DockStyle.Fill;
            _activeList = Ui.List();
            _activeList.RowHeight = 56;
            _activeList.ImageWidth = 58;
            _activeList.ImageHeight = 32;
            _activeList.EmptyText = "Нет активных заданий.\nОтметьте задания на вкладке «Квесты».";
            _activeList.ItemActivated += delegate { OpenSelectedQuest(); };
            activeBody.Controls.Add(_activeList);
            body.Controls.Add(activeCard, 1, 0);

            Panel itemsBody;
            CardPanel itemsCard = PageKit.Section("Взять в рейд", "Предметы для активных заданий", out itemsBody);
            itemsCard.Dock = DockStyle.Fill;
            _itemsList = Ui.List();
            _itemsList.RowHeight = 50;
            _itemsList.ImageWidth = 34;
            _itemsList.ImageHeight = 34;
            _itemsList.EmptyText = "Пока нечего брать.";
            _itemsList.ItemActivated += delegate { OpenSelectedItem(); };
            itemsBody.Controls.Add(_itemsList);
            body.Controls.Add(itemsCard, 2, 0);
        }

        void OpenSelectedQuest()
        {
            string id = _activeList.SelectedTag as string;
            if (id != null) Host.OpenQuest(id);
        }

        void OpenSelectedItem()
        {
            string id = _itemsList.SelectedTag as string;
            if (id != null) Host.OpenItem(id);
        }

        public override void OnShow()
        {
            int active = 0;
            Dictionary<string, int> mapActive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> mapTotal = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<Quest> activeQuests = new List<Quest>();
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (!QuestAvailabilityEngine.SupportsMode(q, Host.Cfg.ActiveProfile)) continue;
                int v;
                if (!mapTotal.TryGetValue(q.MapKey, out v)) v = 0;
                mapTotal[q.MapKey] = v + 1;
                if (Host.St.IsQuestActiveOrReady(q.Id))
                {
                    active++;
                    activeQuests.Add(q);
                    if (!mapActive.TryGetValue(q.MapKey, out v)) v = 0;
                    mapActive[q.MapKey] = v + 1;
                }
            }

            int kappa = 0;
            foreach (KappaItem item in Host.Data.Kappa)
                if (Host.St.Kappa.Contains(item.Id)) kappa++;
            _statQuests.Value = active.ToString(CultureInfo.InvariantCulture);
            _statQuests.Hint = "из " + Host.Data.Quests.Count + " всего";
            _statMaps.Value = mapActive.Count.ToString(CultureInfo.InvariantCulture);
            _statMaps.Hint = "карт в приоритете";
            _statKappa.Value = kappa + " / " + Host.Data.Kappa.Count;
            _statKappa.Hint = "предметов собрано";
            _statItems.Value = Host.Data.Items.Count.ToString(CultureInfo.InvariantCulture);
            _statItems.Hint = "с ценами SPT";
            _statQuests.Invalidate(); _statMaps.Invalidate(); _statKappa.Invalidate(); _statItems.Invalidate();

            _heroMap = Host.Cfg.LastMap;
            if (Host.Data.Maps.GetMap(_heroMap) == null)
            {
                int best = -1;
                foreach (MapInfo mi in Host.Data.Maps.Maps)
                {
                    int v;
                    if (mapActive.TryGetValue(mi.Key, out v) && v > best)
                    {
                        best = v;
                        _heroMap = mi.Key;
                    }
                }
                if (best < 0 && Host.Data.Maps.Maps.Count > 0) _heroMap = Host.Data.Maps.Maps[0].Key;
            }
            _hero.Title = Host.Data.MapTitle(_heroMap);
            int ma, mt;
            mapActive.TryGetValue(_heroMap, out ma);
            mapTotal.TryGetValue(_heroMap, out mt);
            _hero.Meta = mt + " заданий на карте   ·   " + ma + " активных   ·   ПКМ на карте — расстояние до выхода";
            _hero.Stat1Value = active.ToString(CultureInfo.InvariantCulture);
            _hero.Stat1Caption = "активных заданий";
            _hero.Stat2Value = kappa + " / " + Host.Data.Kappa.Count;
            _hero.Stat2Caption = "прогресс Каппы";
            _hero.ImagePath = Images.MapPath(_heroMap);
            _hero.Invalidate();

            BuildMapCards(mapActive, mapTotal);
            BuildActive(activeQuests);
            BuildItems(activeQuests);
        }

        void BuildMapCards(Dictionary<string, int> active, Dictionary<string, int> total)
        {
            PageKit.Clear(_mapFlow);
            List<MapInfo> maps = new List<MapInfo>(Host.Data.Maps.Maps);
            maps.Sort(delegate(MapInfo a, MapInfo b)
            {
                int av, bv;
                active.TryGetValue(a.Key, out av);
                active.TryGetValue(b.Key, out bv);
                if (av != bv) return bv.CompareTo(av);
                int at, bt;
                total.TryGetValue(a.Key, out at);
                total.TryGetValue(b.Key, out bt);
                return bt.CompareTo(at);
            });
            int shown = Math.Min(4, maps.Count);
            for (int i = 0; i < shown; i++)
            {
                MapInfo mi = maps[i];
                MapCard c = new MapCard();
                c.Width = 238;
                c.Height = 112;
                c.MapKey = mi.Key;
                c.MapTitle = Host.Data.Maps.Title(mi.Key);
                int av, tv;
                active.TryGetValue(mi.Key, out av);
                total.TryGetValue(mi.Key, out tv);
                c.Active = av;
                c.Total = tv;
                c.ImagePath = Images.MapPath(mi.Key);
                string key = mi.Key;
                c.Click += delegate { Host.OpenMap(key); };
                _mapFlow.Controls.Add(c);
            }
            SizeMapCards();
        }

        void SizeMapCards()
        {
            int avail = _mapFlow.ClientSize.Width;
            if (avail < 120) return;
            int w = (avail - 28) / 2;
            if (w < 150) w = avail;
            for (int i = 0; i < _mapFlow.Controls.Count; i++)
            {
                MapCard c = _mapFlow.Controls[i] as MapCard;
                if (c != null) c.Width = w;
            }
        }

        void BuildActive(List<Quest> activeQuests)
        {
            List<Row> rows = new List<Row>();
            activeQuests.Sort(delegate(Quest a, Quest b) { return a.Level.CompareTo(b.Level); });
            for (int i = 0; i < activeQuests.Count && i < 80; i++)
            {
                Quest q = activeQuests[i];
                int st = Host.St.GetQuest(q.Id);
                Row r = new Row();
                r.Title = q.Name;
                r.Subtitle = q.Trader + "  ·  " + q.MapName;
                r.Badge = st == 3 ? "К сдаче" : "Активно";
                r.BadgeColor = st == 3 ? Palette.InfoBlue : Theme.Current.Warn;
                r.ImagePath = PageKit.QuestThumb(q, Host.Data);
                r.Tag = q.Id;
                rows.Add(r);
            }
            _activeList.SetRows(rows);
        }

        void BuildItems(List<Quest> activeQuests)
        {
            List<RaidGearRequirement> gear = RaidContextService.BuildAllActiveGear(Host.Data, Host.St, Host.Cfg.ActiveProfile);
            List<Row> rows = new List<Row>();
            for (int i = 0; i < gear.Count && i < 80; i++)
            {
                RaidGearRequirement g = gear[i];
                Item it = Host.Data.FindItem(g.ItemId);
                Row r = new Row();
                r.Title = g.Name;
                string kind = g.Category == GearNeedCategory.BringInRaid
                    ? "Взять в рейд"
                    : (g.FoundInRaid ? "Найти в рейде (FIR)" : "Сдать торговцу");
                r.Subtitle = kind + " · ×" + g.Quantity;
                r.Right = it != null && it.Price > 0 ? Ui.ShortNumber(it.Price) : "";
                r.Badge = g.Category == GearNeedCategory.BringInRaid ? "С собой" : (g.FoundInRaid ? "FIR" : "");
                r.BadgeColor = g.Category == GearNeedCategory.BringInRaid ? Theme.Current.Accent : Palette.SharedCyan;
                r.IconId = g.ItemId;
                r.Tag = g.ItemId;
                rows.Add(r);
            }
            _itemsList.SetRows(rows);
        }

        void SyncLogs(object sender, EventArgs e)
        {
            ProgressActions.ReviewLogs(Host);
        }

        void ImportSpt(object sender, EventArgs e)
        {
            ProgressActions.ImportSptInteractive(Host, this);
        }
    }

    // ===================================================================== items

    class ItemsPage : PageBase
    {
        DarkList _list, _questList;
        Label _count, _name, _short, _price, _kappa, _questCap;
        TextBox _search;
        ComboBox _sort, _priceMode;
        Button _refreshPrices;
        Label _priceInfo;
        FleaPrices _flea;
        bool _refreshing, _firstShow = true;
        Chip _onlyKappa;
        ItemPreview _preview;
        Item _current;

        public ItemsPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            _count = Ui.Label("", 8.8f, Theme.Current.Muted, false);
            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.AutoSize = true;
            actions.WrapContents = false;
            actions.Controls.Add(_count);
            root.Controls.Add(PageKit.Header("Предметы",
                "Поиск предметов, цены барахолки и использование в заданиях.", new Control[] { actions }), 0, 0);

            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            filters.WrapContents = true;
            filters.BackColor = Theme.Current.Bg;
            filters.Padding = new Padding(0, 2, 0, 0);
            root.Controls.Add(filters, 0, 1);

            _search = Ui.SearchBox(320);
            _search.TextChanged += delegate { Rebuild(); };
            filters.Controls.Add(_search);

            _sort = Ui.Combo(180);
            _sort.Items.Add("По имени");
            _sort.Items.Add("Сначала дорогие");
            _sort.Items.Add("Сначала дешёвые");
            _sort.Items.Add("Цена за ячейку");
            _sort.SelectedIndex = 0;
            _sort.SelectedIndexChanged += delegate { Rebuild(); };
            filters.Controls.Add(_sort);

            _onlyKappa = new Chip("Только Каппа", false);
            _onlyKappa.Changed += delegate { Rebuild(); };
            filters.Controls.Add(_onlyKappa);

            _priceMode = Ui.Combo(145);
            _priceMode.Items.Add("Барахолка PvP");
            _priceMode.Items.Add("Барахолка PvE");
            _priceMode.Items.Add("Базовая SPT");
            _priceMode.SelectedIndex = 0;
            _priceMode.SelectedIndexChanged += delegate { LoadPriceMode(); };
            filters.Controls.Add(_priceMode);
            _refreshPrices = Ui.Button("Обновить цены", 132);
            _refreshPrices.Click += delegate { RefreshPrices(); };
            filters.Controls.Add(_refreshPrices);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 2;
            body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(body, 0, 2);

            CardPanel listCard = Ui.Card();
            listCard.Margin = new Padding(0, 0, 12, 0);
            listCard.Padding = new Padding(8);
            listCard.Dock = DockStyle.Fill;
            _list = Ui.List();
            _list.RowHeight = 54;
            _list.ImageWidth = 38;
            _list.ImageHeight = 38;
            _list.SelectionChanged += delegate { ShowDetails(); };
            _list.ItemActivated += delegate { ShowDetails(); };
            listCard.Controls.Add(_list);
            body.Controls.Add(listCard, 0, 0);

            CardPanel detail = Ui.Card();
            detail.Padding = new Padding(14);
            detail.Dock = DockStyle.Fill;
            body.Controls.Add(detail, 1, 0);

            TableLayoutPanel d = new TableLayoutPanel();
            d.Dock = DockStyle.Fill;
            d.ColumnCount = 1;
            d.RowCount = 8;
            d.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 210f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));
            d.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
            detail.Controls.Add(d);

            _preview = new ItemPreview();
            _preview.Dock = DockStyle.Fill;
            d.Controls.Add(_preview, 0, 0);

            _name = new Label();
            _name.Dock = DockStyle.Fill;
            _name.AutoSize = false;
            _name.AutoEllipsis = true;
            _name.ForeColor = Theme.Current.Text;
            _name.Font = Ui.FontBold(15f);
            _name.TextAlign = ContentAlignment.MiddleLeft;
            d.Controls.Add(_name, 0, 1);

            _short = new Label();
            _short.Dock = DockStyle.Fill;
            _short.AutoSize = false;
            _short.AutoEllipsis = true;
            _short.ForeColor = Theme.Current.Muted;
            _short.Font = Ui.FontRegular(8.8f);
            d.Controls.Add(_short, 0, 2);

            _price = new Label();
            _price.Dock = DockStyle.Fill;
            _price.AutoSize = false;
            _price.ForeColor = Theme.Current.Accent;
            _price.Font = Ui.FontBold(19f);
            d.Controls.Add(_price, 0, 3);

            _kappa = Ui.Label("", 8.5f, Theme.Current.Warn, true);
            d.Controls.Add(_kappa, 0, 4);

            _questCap = Ui.Label("Нужен для заданий", 9.5f, Theme.Current.Text, true);
            d.Controls.Add(_questCap, 0, 5);

            _questList = Ui.List();
            _questList.RowHeight = 48;
            _questList.ImageWidth = 48;
            _questList.ImageHeight = 28;
            _questList.AutoSelectFirst = false;
            _questList.EmptyText = "Этот предмет не нужен для заданий";
            _questList.ItemActivated += delegate
            {
                Quest q = _questList.SelectedTag as Quest;
                if (q != null) Host.OpenQuest(q.Id);
            };
            d.Controls.Add(_questList, 0, 6);

            _priceInfo = new Label();
            _priceInfo.Dock = DockStyle.Fill;
            _priceInfo.ForeColor = Theme.Current.Muted;
            _priceInfo.Font = Ui.FontRegular(8f);
            d.Controls.Add(_priceInfo, 0, 7);
            _flea = FleaPrices.Load("regular");
        }

        string PriceModeKey { get { return _priceMode.SelectedIndex == 1 ? "pve" : "regular"; } }
        long DisplayPrice(Item item)
        {
            if (_priceMode.SelectedIndex == 2) return item.Price;
            FleaPrice price;
            return _flea != null && _flea.Items.TryGetValue(item.Id, out price) ? price.Last : 0;
        }
        long SlotPrice(Item item)
        {
            if (_priceMode.SelectedIndex == 2 || _flea == null) return 0;
            FleaPrice p;
            if (!_flea.Items.TryGetValue(item.Id, out p) || !p.SlotEstimate || p.Last <= 0 || p.Width <= 0 || p.Height <= 0) return 0;
            return p.Last / (p.Width * p.Height);
        }
        void LoadPriceMode()
        {
            if (_priceMode == null || _list == null) return;
            _flea = _priceMode.SelectedIndex == 2 ? null : FleaPrices.Load(PriceModeKey);
            if (_refreshPrices != null) _refreshPrices.Enabled = !_refreshing && _priceMode.SelectedIndex != 2;
            Rebuild();
            if (IsHandleCreated && _priceMode.SelectedIndex != 2 && (_flea == null || !_flea.HasSlotData || (DateTime.UtcNow - _flea.FetchedUtc).TotalMinutes > 30)) RefreshPrices();
        }
        void RefreshPrices()
        {
            if (_refreshing || _priceMode.SelectedIndex == 2) return;
            string mode = PriceModeKey;
            _refreshing = true; _refreshPrices.Enabled = false; _priceMode.Enabled = false;
            _priceInfo.Text = "Загрузка цен tarkov.dev…";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                FleaPrices loaded = null; string error = null;
                try { loaded = FleaPrices.Fetch(mode); }
                catch (Exception ex) { error = ex.Message; }
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke((MethodInvoker)delegate {
                    _refreshing = false; _priceMode.Enabled = true; _refreshPrices.Enabled = _priceMode.SelectedIndex != 2;
                    if (loaded != null)
                    {
                        if (PriceModeKey == mode && _priceMode.SelectedIndex != 2) _flea = loaded;
                        Rebuild();
                        Host.Notify("Цены " + (mode == "pve" ? "PvE" : "PvP") + " обновлены: " + loaded.Items.Count + " предметов.");
                    }
                    else
                    {
                        ShowDetails();
                        Host.Notify("Не удалось обновить цены. Сохранённые данные оставлены без изменений.");
                        MessageBox.Show("Не удалось загрузить цены: " + error, "Барахолка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }); } catch (InvalidOperationException) { }
            });
        }

        public void SelectItem(string id)
        {
            Item it = Host.Data.FindItem(id);
            if (it == null) return;
            _search.Text = "";
            _sort.SelectedIndex = 0;
            _onlyKappa.Checked = false;
            _onlyKappa.Invalidate();
            Rebuild();
            _list.SelectTag(it);
            ShowDetails();
        }

        void Rebuild()
        {
            if (_list == null) return;
            string search = _search.Text.Trim();
            List<Item> items = new List<Item>();
            for (int i = 0; i < Host.Data.Items.Count; i++)
            {
                Item it = Host.Data.Items[i];
                if (_onlyKappa.Checked && !it.Kappa) continue;
                if (search != "" &&
                    it.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    it.Short.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                items.Add(it);
            }
            int mode = _sort.SelectedIndex;
            if (mode == 1) items.Sort(delegate(Item a, Item b) { return DisplayPrice(b).CompareTo(DisplayPrice(a)); });
            else if (mode == 2) items.Sort(delegate(Item a, Item b) {
                long pa = DisplayPrice(a), pb = DisplayPrice(b);
                if (pa == 0) return pb == 0 ? 0 : 1;
                if (pb == 0) return -1;
                return pa.CompareTo(pb);
            });
            else if (mode == 3) items.Sort(delegate(Item a, Item b) {
                int result = SlotPrice(b).CompareTo(SlotPrice(a));
                return result != 0 ? result : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            });
            else items.Sort(delegate(Item a, Item b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });

            _count.Text = "Найдено: " + items.Count + " из " + Host.Data.Items.Count;
            List<Row> rows = new List<Row>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                Item it = items[i];
                Row r = new Row();
                r.Title = it.Name;
                long slotPrice = SlotPrice(it);
                r.Subtitle = it.Short + (slotPrice > 0 ? " · " + Ui.Money(slotPrice) + "/яч." : "");
                long shownPrice = DisplayPrice(it);
                r.Right = shownPrice > 0 ? Ui.Money(shownPrice) : "";
                if (it.Kappa)
                {
                    r.Badge = "Каппа";
                    r.BadgeColor = Theme.Current.Warn;
                }
                r.IconId = it.Id;
                r.Tag = it;
                rows.Add(r);
            }
            Item selected = _list.SelectedTag as Item;
            _list.SetRows(rows);
            if (selected != null) _list.SelectTag(selected);
            ShowDetails();
        }

        void ShowDetails()
        {
            Item it = _list.SelectedTag as Item;
            _current = it;
            if (it == null)
            {
                _preview.IconId = "";
                _preview.Image = null;
                _preview.Load();
                _name.Text = "Выберите предмет";
                _short.Text = "";
                _price.Text = "";
                if (_priceInfo != null) _priceInfo.Text = "";
                _kappa.Text = "";
                _questCap.Text = "Нужен для заданий";
                _questList.SetRows(new List<Row>());
                return;
            }
            _preview.IconId = it.Id;
            _preview.Image = null;
            _preview.Load();
            _name.Text = it.Name;
            _short.Text = it.Short;
            long shown = DisplayPrice(it);
            _price.Text = shown > 0 ? Ui.Money(shown) : "Цена неизвестна";
            if (_priceMode.SelectedIndex == 2)
                _priceInfo.Text = "Базовая цена SPT · не цена барахолки";
            else
            {
                FleaPrice entry;
                string modeName = _priceMode.SelectedIndex == 1 ? "PvE" : "PvP";
                if (_flea != null && _flea.Items.TryGetValue(it.Id, out entry))
                {
                    DateTime date;
                    string updated = DateTime.TryParse(entry.Updated, null, DateTimeStyles.AdjustToUniversal, out date) ? date.ToLocalTime().ToString("dd.MM HH:mm") : "неизвестно";
                    long perSlot = SlotPrice(it);
                    string slotText = perSlot > 0 ? " · " + Ui.Money(perSlot) + "/яч. (" + entry.Width + "×" + entry.Height + ")" : "";
                    _priceInfo.Text = "Барахолка " + modeName + " · минимум" + slotText + "\n" +
                        "Средняя за 24 ч: " + (entry.Average > 0 ? Ui.Money(entry.Average) : "нет данных") + " · обновлено: " + updated + "\nБез комиссии · цена за один предмет · tarkov.dev";
                }
                else _priceInfo.Text = "Барахолка " + modeName + ": цена недоступна.\nНажмите «Обновить цены» или выберите базовую цену SPT.";
            }
            _kappa.Text = it.Kappa ? "★  Нужен для Каппы" : "";
            _questCap.Text = "Нужен для заданий  ·  " + it.Quests.Count;

            List<Row> rows = new List<Row>();
            for (int i = 0; i < it.Quests.Count; i++)
            {
                Quest q = Host.Data.FindQuest(it.Quests[i]);
                if (q == null) continue;
                Row r = new Row();
                r.Title = q.Name;
                r.Subtitle = q.Trader + "  ·  " + q.MapName;
                r.ImagePath = PageKit.QuestThumb(q, Host.Data);
                r.Tag = q;
                rows.Add(r);
            }
            _questList.SetRows(rows);
        }

        public override void OnShow()
        {
            Rebuild();
            if (_firstShow)
            {
                _firstShow = false;
                if (_priceMode.SelectedIndex != 2 && (_flea == null || !_flea.HasSlotData || (DateTime.UtcNow - _flea.FetchedUtc).TotalMinutes > 30)) RefreshPrices();
            }
        }
    }

    // ===================================================================== kappa

    class KappaPage : PageBase
    {
        ScrollHost _scroll;
        FlowLayoutPanel _flow;
        Label _counter, _hint;
        ThinProgress _bar;
        TextBox _search;
        Chip _remainingOnly;
        bool _built;

        public KappaPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            Button markAll = Ui.Button("Отметить всё", 132);
            markAll.Click += delegate { SetAll(true); };
            Button clear = Ui.Button("Снять всё", 116);
            clear.Click += delegate { SetAll(false); };
            root.Controls.Add(PageKit.Header("Каппа",
                "Для «Сборщика»: предметы должны быть найдены в рейде.",
                new Control[] { markAll, clear }), 0, 0);

            TableLayoutPanel progress = new TableLayoutPanel();
            progress.Dock = DockStyle.Fill;
            progress.ColumnCount = 3;
            progress.RowCount = 1;
            progress.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110f));
            progress.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            progress.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260f));
            progress.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(progress, 0, 1);

            _counter = Ui.Label("0 / 0", 16f, Theme.Current.Accent, true);
            _counter.Margin = new Padding(0, 8, 0, 0);
            progress.Controls.Add(_counter, 0, 0);

            _bar = new ThinProgress();
            _bar.Dock = DockStyle.Fill;
            _bar.Height = 10;
            _bar.Margin = new Padding(0, 20, 20, 20);
            progress.Controls.Add(_bar, 1, 0);

            _hint = Ui.Label("", 8.5f, Theme.Current.Muted, false);
            _hint.Margin = new Padding(0, 12, 0, 0);
            progress.Controls.Add(_hint, 2, 0);

            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            filters.WrapContents = false;
            Label searchLabel = Ui.Label("Поиск:", 9f, Theme.Current.Muted, false);
            searchLabel.Margin = new Padding(0, 7, 8, 0);
            filters.Controls.Add(searchLabel);
            _search = Ui.SearchBox(280);
            _search.TextChanged += delegate { ApplyFilter(); };
            filters.Controls.Add(_search);
            _remainingOnly = new Chip("Только оставшиеся", false);
            _remainingOnly.Changed += delegate { ApplyFilter(); };
            filters.Controls.Add(_remainingOnly);
            root.Controls.Add(filters, 0, 2);

            _scroll = new ScrollHost(false);
            _scroll.Dock = DockStyle.Fill;
            _scroll.BackColor = Theme.Current.Bg;
            _flow = _scroll.Flow;
            _flow.BackColor = Theme.Current.Bg;
            root.Controls.Add(_scroll, 0, 3);
        }

        void Build()
        {
            PageKit.Clear(_flow);
            for (int i = 0; i < Host.Data.Kappa.Count; i++)
            {
                KappaItem k = Host.Data.Kappa[i];
                KappaCard c = new KappaCard();
                c.Width = 216;
                c.Height = 112;
                c.ItemId = k.Id;
                c.ItemName = k.Name;
                c.ItemShort = k.Short;
                c.Count = k.Count;
                c.Checked = Host.St.Kappa.Contains(k.Id);
                KappaCard card = c;
                string id = k.Id;
                c.Changed += delegate
                {
                    if (card.Checked) Host.St.Kappa.Add(id);
                    else Host.St.Kappa.Remove(id);
                    Host.St.Save();
                    RefreshProgress();
                    ApplyFilter();
                };
                _flow.Controls.Add(c);
                _scroll.Attach(c);
            }
            _built = true;
            _scroll.Relayout();
        }

        void SetAll(bool value)
        {
            for (int i = 0; i < Host.Data.Kappa.Count; i++)
            {
                string id = Host.Data.Kappa[i].Id;
                if (value) Host.St.Kappa.Add(id);
                else Host.St.Kappa.Remove(id);
            }
            Host.St.Save();
            for (int i = 0; i < _flow.Controls.Count; i++)
            {
                KappaCard c = _flow.Controls[i] as KappaCard;
                if (c != null) { c.Checked = value; c.Invalidate(); }
            }
            RefreshProgress();
            ApplyFilter();
        }

        void ApplyFilter()
        {
            if (!_built || _search == null || _remainingOnly == null) return;
            string search = _search.Text.Trim();
            foreach (Control control in _flow.Controls)
            {
                KappaCard card = control as KappaCard;
                if (card == null) continue;
                bool matches = search.Length == 0 || card.ItemName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    card.ItemShort.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                card.Visible = matches && (!_remainingOnly.Checked || !card.Checked);
            }
            _scroll.Relayout();
        }

        void RefreshProgress()
        {
            int total = Host.Data.Kappa.Count;
            int done = 0;
            for (int i = 0; i < Host.Data.Kappa.Count; i++)
                if (Host.St.Kappa.Contains(Host.Data.Kappa[i].Id)) done++;
            _counter.Text = done + " / " + total;
            _bar.Max = total;
            _bar.Value = done;
            _bar.Invalidate();
            int percent = total == 0 ? 0 : (int)Math.Round(done * 100.0 / total);
            _hint.Text = percent + "%  ·  осталось позиций: " + (total - done);
        }

        public override void OnShow()
        {
            if (!_built) Build();
            for (int i = 0; i < _flow.Controls.Count; i++)
            {
                KappaCard c = _flow.Controls[i] as KappaCard;
                if (c != null)
                {
                    c.Checked = Host.St.Kappa.Contains(c.ItemId);
                    c.Invalidate();
                }
            }
            RefreshProgress();
            ApplyFilter();
        }
    }

    // ===================================================================== bosses

    class BossesPage : PageBase
    {
        ScrollHost _scroll;
        FlowLayoutPanel _flow;

        public BossesPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            root.Controls.Add(PageKit.Header("Боссы",
                "HP из SPT; проценты — максимум по отметкам карты и могут устареть.",
                new Control[0]), 0, 0);

            _scroll = new ScrollHost(false);
            _scroll.Dock = DockStyle.Fill;
            _scroll.BackColor = Theme.Current.Bg;
            _flow = _scroll.Flow;
            _flow.BackColor = Theme.Current.Bg;
            root.Controls.Add(_scroll, 0, 1);
        }

        void Build()
        {
            PageKit.Clear(_flow);
            for (int i = 0; i < Host.Data.Bosses.Count; i++)
            {
                Boss b = Host.Data.Bosses[i];
                BossCard c = new BossCard();
                c.Width = 356;
                c.Height = 220;
                c.BossName = b.Name;
                c.Hp = b.Hp;
                c.Chance = b.Chance;
                c.Maps = b.Maps;
                c.PortraitPath = Images.BossPath(b.Image);
                List<string> mapKeys = FindMapKeys(b.Maps);
                string firstMap = mapKeys.Count > 0 ? mapKeys[0] : "";
                c.MapKey = firstMap;
                c.MapImagePath = firstMap != "" ? Images.MapPath(firstMap) : "";
                ContextMenuStrip menu = new ContextMenuStrip();
                foreach (string key in mapKeys)
                {
                    string open = key;
                    menu.Items.Add(Host.Data.MapTitle(key), null, delegate { Host.OpenMap(open); });
                }
                c.Disposed += delegate { menu.Dispose(); };
                c.Click += delegate
                {
                    if (mapKeys.Count == 1) Host.OpenMap(mapKeys[0]);
                    else if (mapKeys.Count > 1) menu.Show(c, new Point(12, c.Height - 12));
                };
                _flow.Controls.Add(c);
                _scroll.Attach(c);
            }
            _scroll.Relayout();
        }

        List<string> FindMapKeys(string maps)
        {
            List<string> result = new List<string>();
            string[] parts = maps.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string name = parts[i].Trim();
                for (int k = 0; k < Host.Data.Maps.Maps.Count; k++)
                {
                    string key = Host.Data.Maps.Maps[k].Key;
                    if (string.Equals(Host.Data.MapTitle(key), name, StringComparison.OrdinalIgnoreCase) && !result.Contains(key))
                        result.Add(key);
                }
            }
            return result;
        }

        public override void OnShow()
        {
            Build();
        }
    }

    // =================================================================== settings

    class SettingsPage : PageBase
    {
        Label _dataInfo;
        TextBox _logs;
        FlowLayoutPanel _flow;

        public SettingsPage(MainForm host) : base(host)
        {
            _flow = new FlowLayoutPanel();
            _flow.Dock = DockStyle.Fill;
            _flow.WrapContents = true;
            _flow.AutoScroll = true;
            _flow.BackColor = Theme.Current.Bg;
            Ui.ApplyDarkScrollbars(_flow);
            Controls.Add(_flow);

            _flow.Controls.Add(BuildThemeCard());
            _flow.Controls.Add(BuildLogsCard());
            _flow.Controls.Add(BuildSptCard());
            _flow.Controls.Add(BuildDataCard());
            _flow.Controls.Add(BuildAboutCard());
        }

        CardPanel MakeCard(string title, string subtitle, int height)
        {
            Panel body;
            CardPanel c = PageKit.Section(title, subtitle, out body);
            c.Width = 540;
            c.Height = height;
            c.Margin = new Padding(0, 0, 12, 12);
            return c;
        }

        Control BuildThemeCard()
        {
            Panel body;
            CardPanel c = PageKit.Section("Оформление", "Тема применяется сразу", out body);
            c.Width = 540;
            c.Height = 152;
            c.Margin = new Padding(0, 0, 12, 12);

            FlowLayoutPanel themes = new FlowLayoutPanel();
            themes.Location = new Point(0, 0);
            themes.Size = new Size(500, 40);
            themes.WrapContents = false;
            body.Controls.Add(themes);
            for (int i = 0; i < Theme.Keys.Length; i++)
            {
                string key = Theme.Keys[i];
                Chip chip = new Chip(Theme.Names[i], key == Host.Cfg.Theme);
                chip.Changed += delegate
                {
                    Host.Cfg.Theme = key;
                    Host.Cfg.Save();
                    Application.Restart();
                };
                themes.Controls.Add(chip);
            }

            Chip top = new Chip("Поверх всех окон", Host.Cfg.TopMost);
            top.Location = new Point(0, 42);
            top.Changed += delegate
            {
                Host.TopMost = top.Checked;
                Host.Cfg.TopMost = top.Checked;
                Host.Cfg.Save();
            };
            body.Controls.Add(top);

            Label hint = Ui.Label("Esc — свернуть в панель задач, Ctrl+M — свернуть/показать.", 8.5f, Theme.Current.Muted, false);
            hint.Location = new Point(0, 78);
            body.Controls.Add(hint);
            return c;
        }

        Control BuildLogsCard()
        {
            Panel body;
            CardPanel c = PageKit.Section("Логи игры", "Синхронизация прогресса по логам EFT", out body);
            c.Width = 540;
            c.Height = 190;
            c.Margin = new Padding(0, 0, 12, 12);

            _logs = Ui.SearchBox(370);
            _logs.Location = new Point(0, 0);
            _logs.Text = Host.Cfg.LogsPath;
            _logs.TextChanged += delegate { Host.Cfg.LogsPath = _logs.Text; Host.Cfg.Save(); };
            body.Controls.Add(_logs);

            Button browse = Ui.Button("…", 36);
            browse.Location = new Point(380, 0);
            browse.Click += delegate
            {
                FolderBrowserDialog dlg = new FolderBrowserDialog();
                dlg.Description = "Папка с логами Escape from Tarkov";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _logs.Text = dlg.SelectedPath;
                    Host.Cfg.LogsPath = dlg.SelectedPath;
                    Host.Cfg.Save();
                }
            };
            body.Controls.Add(browse);

            Button save = Ui.Button("Сохранить путь", 150);
            save.Location = new Point(0, 44);
            save.Click += delegate { Host.Cfg.LogsPath = _logs.Text; Host.Cfg.Save(); Host.Notify("Путь к логам сохранён."); };
            body.Controls.Add(save);

            Button sync = Ui.AccentButton("Синхронизировать логи", 192);
            sync.Location = new Point(160, 44);
            sync.Click += delegate
            {
                ProgressActions.ReviewLogs(Host);
            };
            body.Controls.Add(sync);

            Label hint = Ui.Label("Ищет возможные изменения квестов в логах.\nПеред применением проверьте найденные совпадения.",
                8.3f, Theme.Current.Muted, false);
            hint.Location = new Point(0, 86);
            body.Controls.Add(hint);
            return c;
        }

        Control BuildSptCard()
        {
            Panel body;
            CardPanel c = PageKit.Section("Профиль SPT", "Импорт прогресса из одиночной игры", out body);
            c.Width = 540;
            c.Height = 152;
            c.Margin = new Padding(0, 0, 12, 12);

            Button import = Ui.AccentButton("Импорт SPT", 150);
            import.Location = new Point(0, 0);
            import.Click += delegate
            {
                ProgressActions.ImportSptInteractive(Host, this);
            };
            body.Controls.Add(import);

            Label hint = Ui.Label("<Папка SPT>\\user\\profiles\\*.json\nИмпорт отмечает выполненные задания и активные квесты.",
                8.3f, Theme.Current.Muted, false);
            hint.Location = new Point(0, 44);
            body.Controls.Add(hint);
            return c;
        }

        Control BuildDataCard()
        {
            Panel body;
            CardPanel c = PageKit.Section("Данные и резервные копии", "Локальная база, резервное копирование и перенос", out body);
            c.Width = 540;
            c.Height = 220;
            c.Margin = new Padding(0, 0, 12, 12);

            _dataInfo = Ui.Label("", 8.8f, Theme.Current.Muted, false);
            _dataInfo.Location = new Point(0, 0);
            body.Controls.Add(_dataInfo);

            Button open = Ui.Button("Папка данных", 136);
            open.Location = new Point(0, 66);
            open.Click += delegate
            {
                try { Process.Start("explorer.exe", Host.Data.DataDir); }
                catch { }
            };
            body.Controls.Add(open);

            Button export = Ui.Button("Экспорт копии…", 142);
            export.Location = new Point(144, 66);
            export.Click += delegate
            {
                Host.St.Save();
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "Сохранить резервную копию прогресса";
                    dlg.Filter = "OpenRaid Backup (*.openraid.json)|*.openraid.json";
                    dlg.FileName = "OpenRaid-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".openraid.json";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    ProgressBackupService.ExportBundle(dlg.FileName, Host.Cfg);
                    Host.Notify("Резервная копия сохранена.");
                }
            };
            body.Controls.Add(export);

            Button restore = Ui.Button("Восстановить…", 132);
            restore.Location = new Point(294, 66);
            restore.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "Восстановить прогресс из копии";
                    dlg.Filter = "OpenRaid Backup (*.openraid.json;*.json)|*.openraid.json;*.json";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string rep;
                    bool ok = ProgressBackupService.ImportBundle(dlg.FileName, Host.Cfg, out rep);
                    if (ok) Host.SwitchProfile(Host.Cfg.ActiveProfile);
                    MessageBox.Show(rep, "Восстановление", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            };
            body.Controls.Add(restore);

            Button clear = Ui.Button("Сбросить профиль", 150);
            clear.Location = new Point(0, 106);
            clear.Click += delegate
            {
                if (MessageBox.Show("Сбросить активные/выполненные задания, Каппу и точки на картах в текущем профиле?",
                    "OpenRaid", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                ProgressBackupService.CreateAutoBackup("pre-clear");
                Host.St.ClearProgress();
                Host.St.Save();
                Host.RefreshAll();
                Host.Notify("Прогресс текущего профиля очищен (копия сохранена в backups).");
            };
            body.Controls.Add(clear);

            Label hint = Ui.Label("Профили (PvP/PvE/SPT) хранятся отдельно в %APPDATA%\\OpenRaid.\nАвтокопии создаются перед импортом, сбросом и восстановлением.",
                8.3f, Theme.Current.Muted, false);
            hint.Location = new Point(0, 146);
            body.Controls.Add(hint);
            return c;
        }

        Control BuildAboutCard()
        {
            Panel body;
            CardPanel c = PageKit.Section("О программе", "OpenRaid — открытый помощник для Escape from Tarkov", out body);
            c.Width = 540;
            c.Height = 190;
            c.Margin = new Padding(0, 0, 12, 12);

            Label text = Ui.Label(
                "Приложение не читает память игры и не вмешивается в процесс.\n" +
                "Карты и данные — из открытых источников (SPT, tarkov.dev, TarkovMap).\n" +
                "Иконки предметов загружаются с assets.tarkov.dev и кешируются.\n\n" +
                "Код распространяется по лицензии MIT. Игровой контент принадлежит Battlestate Games.",
                8.5f, Theme.Current.Muted, false);
            text.Location = new Point(0, 0);
            body.Controls.Add(text);
            return c;
        }

        public override void OnShow()
        {
            if (_logs != null) _logs.Text = Host.Cfg.LogsPath;
            string built = "—";
            string v;
            if (Host.Data.Meta.TryGetValue("built", out v)) built = v;
            _dataInfo.Text =
                "Папка: " + Host.Data.DataDir + "\n" +
                "Квестов: " + Host.Data.Quests.Count + "   ·   предметов: " + Host.Data.Items.Count +
                "   ·   боссов: " + Host.Data.Bosses.Count + "\n" +
                "Сборка данных: " + built;
        }
    }
}
