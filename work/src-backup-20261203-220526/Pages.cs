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
        Label _activeEmpty, _itemsEmpty;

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
                int v;
                if (!mapTotal.TryGetValue(q.MapKey, out v)) v = 0;
                mapTotal[q.MapKey] = v + 1;
                if (Host.St.GetQuest(q.Id) == 1)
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
                Row r = new Row();
                r.Title = q.Name;
                r.Subtitle = q.Trader + "  ·  " + q.MapName;
                r.Badge = "Активно";
                r.BadgeColor = Theme.Current.Warn;
                r.ImagePath = PageKit.QuestThumb(q, Host.Data);
                r.Tag = q.Id;
                rows.Add(r);
            }
            _activeList.SetRows(rows);
        }

        void BuildItems(List<Quest> activeQuests)
        {
            Dictionary<string, int> need = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < activeQuests.Count; i++)
            {
                Quest q = activeQuests[i];
                for (int k = 0; k < q.Items.Count; k++)
                {
                    string id = q.Items[k].ItemId;
                    int v;
                    if (!need.TryGetValue(id, out v)) v = 0;
                    need[id] = v + q.Items[k].Count;
                }
            }
            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(need);
            list.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                if (a.Value != b.Value) return b.Value.CompareTo(a.Value);
                return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
            });
            List<Row> rows = new List<Row>();
            for (int i = 0; i < list.Count && i < 80; i++)
            {
                Item it = Host.Data.FindItem(list[i].Key);
                Row r = new Row();
                r.Title = it != null ? it.Name : list[i].Key;
                r.Subtitle = "нужно ×" + list[i].Value;
                r.Right = it != null && it.Price > 0 ? Ui.ShortNumber(it.Price) : "";
                r.IconId = list[i].Key;
                r.Tag = list[i].Key;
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
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "Профиль SPT (user/profiles/*.json)";
            dlg.Filter = "Профиль SPT (*.json)|*.json|Все файлы (*.*)|*.*";
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string report;
            int changed = SptImport.Import(dlg.FileName, Host.Data, Host.St, out report);
            if (changed > 0) Host.St.Save();
            Host.Notify(report);
            MessageBox.Show(report, "Импорт SPT", MessageBoxButtons.OK,
                changed > 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            OnShow();
        }
    }

    // ====================================================================== maps

    class MapPage : PageBase
    {
        MapData _data;
        Dictionary<string, Image> _images = new Dictionary<string, Image>();
        List<string> _imageOrder = new List<string>();
        string _mapKey = "";
        string _floorId = "";
        MapView _view;
        Label _status, _hover, _routeInfo;
        Panel _top;
        FlowLayoutPanel _floorFlow, _toggleFlow, _routeFlow, _railFlow;
        List<MapTab> _mapTabs = new List<MapTab>();
        List<Chip> _floorChips = new List<Chip>();
        List<FloorInfo> _curFloors = new List<FloorInfo>();
        Chip _chPmc, _chScav, _chShared, _chPlaces, _chBoss, _chZone, _chMine, _chTop;
        ComboBox _route;
        Button _routeBtn, _clearPlayer;
        TableLayoutPanel _mapLayout;
        Panel _questPanel;
        DarkList _mapQuests, _questRouteList;
        bool _questRouteActive;
        string _routeQuestId = "";
        Button _routeBack;
        TextBox _questSearch;
        Label _questHeading;
        bool _showQuestPanel = true;
        ScreenshotTracker _screenshotTracker;
        string _screenshotFolder = ScreenshotTracker.DefaultFolder();
        Button _screenshotToggle;
        bool _trackingScreenshots;

        public MapPage(MainForm host) : base(host)
        {
            if (!string.IsNullOrEmpty(Host.Cfg.ScreenshotFolder)) _screenshotFolder = Host.Cfg.ScreenshotFolder;
            Padding = new Padding(0);
            _data = host.Data.Maps;

            TableLayoutPanel root = new TableLayoutPanel();
            _mapLayout = root;
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 3;
            root.RowCount = 1;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 228f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            Panel rail = new Panel();
            rail.Dock = DockStyle.Fill;
            rail.BackColor = Theme.Current.Panel;
            rail.Padding = new Padding(10, 12, 6, 12);
            root.Controls.Add(rail, 0, 0);

            _railFlow = new FlowLayoutPanel();
            _railFlow.Dock = DockStyle.Fill;
            _railFlow.FlowDirection = FlowDirection.TopDown;
            _railFlow.WrapContents = false;
            _railFlow.AutoScroll = true;
            _railFlow.BackColor = Theme.Current.Panel;
            rail.Controls.Add(_railFlow);

            Label railCap = Ui.Label("КАРТЫ", 8f, Theme.Current.Muted, true);
            railCap.Width = 125;
            railCap.Height = 20;
            railCap.Margin = new Padding(2, 0, 0, 8);
            _railFlow.Controls.Add(railCap);

            foreach (MapInfo mi in _data.Maps)
            {
                MapTab tab = new MapTab();
                tab.Width = 130;
                tab.MapKey = mi.Key;
                tab.MapTitle = _data.Title(mi.Key);
                tab.ImagePath = Images.MapPath(mi.Key);
                string key = mi.Key;
                tab.Click += delegate { ShowMap(key); };
                _railFlow.Controls.Add(tab);
                _mapTabs.Add(tab);
            }

            _questPanel = new Panel();
            _questPanel.Dock = DockStyle.Fill;
            _questPanel.BackColor = Theme.Current.Panel;
            _questPanel.Padding = new Padding(10, 12, 10, 12);
            root.Controls.Add(_questPanel, 2, 0);

            _questHeading = new Label();
            _questHeading.Dock = DockStyle.Top;
            _questHeading.Height = 36;
            _questHeading.ForeColor = Theme.Current.Text;
            _questHeading.Font = Ui.FontBold(9f);
            _questHeading.TextAlign = ContentAlignment.MiddleLeft;
            _questSearch = Ui.SearchBox(200);
            _questSearch.Dock = DockStyle.Top;
            _questSearch.TextChanged += delegate { RebuildMapQuests(); };
            Label questHint = Ui.Label("Поиск по активным заданиям", 8f, Theme.Current.Muted, false);
            questHint.Dock = DockStyle.Top;
            questHint.Height = 24;
            questHint.TextAlign = ContentAlignment.MiddleLeft;
            _questPanel.Controls.Add(questHint);
            _questPanel.Controls.Add(_questSearch);
            _questPanel.Controls.Add(_questHeading);
            _mapQuests = Ui.List();
            _mapQuests.RowHeight = 62;
            _mapQuests.ImageWidth = 0;
            _mapQuests.ImageHeight = 0;
            _mapQuests.EmptyText = "Нет активных заданий\nдля этой карты";
            _mapQuests.SelectionChanged += delegate { FocusSelectedQuest(); };
            _mapQuests.ItemActivated += delegate
            {
                Quest selected = _mapQuests.SelectedTag as Quest;
                if (selected != null) Host.OpenQuest(selected.Id);
            };
            Button mapPhotos = Ui.Button("Фото выбранного задания", 200);
            mapPhotos.Dock = DockStyle.Bottom;
            mapPhotos.Height = 36;
            mapPhotos.Click += delegate {
                QuestRouteStop selectedStop = _questRouteList.Visible ? _questRouteList.SelectedTag as QuestRouteStop : null;
                Quest selected = selectedStop != null && selectedStop.Quests.Count > 0 ? selectedStop.Quests[0] : _mapQuests.SelectedTag as Quest;
                OpenQuestPhotos(selected);
            };
            Button routeAll = Ui.Button("Маршрут: все квесты", 200);
            routeAll.Dock = DockStyle.Bottom; routeAll.Height = 36;
            routeAll.Click += delegate { _routeQuestId = ""; BuildQuestRoute(true); };
            Button routeOne = Ui.Button("Маршрут: выбранный", 200);
            routeOne.Dock = DockStyle.Bottom; routeOne.Height = 36;
            routeOne.Click += delegate {
                Quest selected = _mapQuests.SelectedTag as Quest;
                if (selected == null) { MessageBox.Show("Выберите активное задание в списке.", "Маршрут"); return; }
                _routeQuestId = selected.Id; BuildQuestRoute(true);
            };
            _routeBack = Ui.Button("Скрыть маршрут", 200);
            _routeBack.Dock = DockStyle.Bottom; _routeBack.Height = 36; _routeBack.Visible = false;
            _routeBack.Click += delegate { ClearQuestRoute(); };
            _questRouteList = Ui.List();
            _questRouteList.RowHeight = 62; _questRouteList.ImageWidth = 0; _questRouteList.ImageHeight = 0;
            _questRouteList.AutoSelectFirst = false;
            _questRouteList.EmptyText = "Нет точек для маршрута";
            _questRouteList.SelectionChanged += delegate {
                QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
                if (stop != null && _view != null) { _view.CenterOnWorld(stop.Point); _hover.Text = "Центр зоны: " + stop.Title; }
            };
            _questRouteList.ItemActivated += delegate {
                QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
                if (stop == null) return;
                if (stop.Objectives.Count == 0)
                {
                    MessageBox.Show(stop.Title + "\n\nТочная цель для этой зоны пока не сопоставлена. Откройте описание задания и фотографии.", "Точка маршрута");
                    return;
                }
                List<string> descriptions = new List<string>();
                foreach (QuestObjectivePoint goal in stop.Objectives)
                    descriptions.Add((goal.Optional ? "Необязательно: " : "") + goal.Text);
                MessageBox.Show(stop.Title + "\n\n" + string.Join("\n\n", descriptions.ToArray()) + "\n\nСопоставлено по координатам. Проверьте этаж и условия задания. Источник: tarkov.dev", "Что сделать", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            _questRouteList.Visible = false;
            _questPanel.Controls.Add(mapPhotos);
            _questPanel.Controls.Add(routeAll);
            _questPanel.Controls.Add(routeOne);
            _questPanel.Controls.Add(_routeBack);
            _questPanel.Controls.Add(_mapQuests);
            _questPanel.Controls.Add(_questRouteList);
            _mapQuests.BringToFront();

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Theme.Current.Bg;
            right.Padding = new Padding(6, 12, 12, 12);
            root.Controls.Add(right, 1, 0);

            _top = new Panel();
            _top.Dock = DockStyle.Top;
            _top.Height = 124;
            _top.BackColor = Theme.Current.Panel;
            _top.Padding = new Padding(10, 8, 10, 6);
            right.Controls.Add(_top);
            _top.SizeChanged += delegate { LayoutMapToolbar(); };

            _floorFlow = new FlowLayoutPanel();
            _floorFlow.Dock = DockStyle.Top;
            _floorFlow.Height = 32;
            _floorFlow.WrapContents = true;
            _floorFlow.BackColor = Color.Transparent;
            _top.Controls.Add(_floorFlow);

            _toggleFlow = new FlowLayoutPanel();
            _toggleFlow.Width = 130;
            _toggleFlow.Height = 240;
            _toggleFlow.FlowDirection = FlowDirection.TopDown;
            _toggleFlow.WrapContents = false;
            _toggleFlow.BackColor = Color.Transparent;

            _routeFlow = new FlowLayoutPanel();
            _routeFlow.Dock = DockStyle.Top;
            _routeFlow.Height = 40;
            _routeFlow.WrapContents = true;
            _routeFlow.BackColor = Color.Transparent;
            _routeFlow.Padding = new Padding(0, 3, 0, 0);
            _top.Controls.Add(_routeFlow);

            _chPmc = new Chip("ЧВК", Host.Cfg.ShowPmc);
            _chScav = new Chip("Дикие", Host.Cfg.ShowScav);
            _chShared = new Chip("Совм.", Host.Cfg.ShowShared);
            _chPlaces = new Chip("Названия мест", Host.Cfg.ShowPlaces);
            _chBoss = new Chip("Боссы", Host.Cfg.ShowBosses);
            _chZone = new Chip("Квест-зоны", Host.Cfg.ShowZones);
            _chMine = new Chip("Только мои квесты", Host.Cfg.OnlyMyQuests);
            _chTop = new Chip("Поверх всех", Host.Cfg.TopMost);
            Chip[] toggles = new Chip[] { _chPmc, _chScav, _chShared, _chPlaces, _chBoss, _chZone, _chMine, _chTop };
            for (int i = 0; i < toggles.Length; i++)
            {
                toggles[i].Width = 126;
                toggles[i].Height = 30;
                toggles[i].Margin = Padding.Empty;
                _toggleFlow.Controls.Add(toggles[i]);
                toggles[i].Changed += delegate { ApplyFilters(); };
            }
            Label layers = Ui.Label("ТОЧКИ НА КАРТЕ", 8f, Theme.Current.Muted, true);
            layers.Width = 125;
            layers.Height = 28;
            layers.Margin = new Padding(2, 12, 0, 0);
            _railFlow.Controls.Add(layers);
            _railFlow.Controls.Add(_toggleFlow);
            Label positionHeading = Ui.Label("ПОЗИЦИЯ ПО СНИМКУ", 8f, Theme.Current.Muted, true);
            positionHeading.Width = 125; positionHeading.Height = 28; positionHeading.Margin = new Padding(2, 12, 0, 0);
            _railFlow.Controls.Add(positionHeading);
            _screenshotToggle = Ui.Button("Снимки: выкл", 130);
            _screenshotToggle.Margin = new Padding(0, 0, 0, 5);
            _screenshotToggle.Click += delegate {
                SetScreenshotTracking(!_trackingScreenshots);
                Host.Cfg.ScreenshotTracking = _trackingScreenshots;
                Host.Cfg.Save();
            };
            _railFlow.Controls.Add(_screenshotToggle);
            Button folderButton = Ui.Button("Папка снимков…", 130);
            folderButton.Margin = new Padding(0, 0, 0, 5);
            folderButton.Click += delegate {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "Папка игровых скриншотов Escape from Tarkov";
                    if (Directory.Exists(_screenshotFolder)) dialog.SelectedPath = _screenshotFolder;
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    _screenshotFolder = dialog.SelectedPath;
                    SetScreenshotTracking(true);
                    Host.Cfg.ScreenshotFolder = _screenshotFolder;
                    Host.Cfg.ScreenshotTracking = _trackingScreenshots;
                    Host.Cfg.Save();
                }
            };
            _railFlow.Controls.Add(folderButton);
            _chTop.Changed += delegate
            {
                Host.TopMost = _chTop.Checked;
                Host.Cfg.TopMost = _chTop.Checked;
            };

            Label routeCap = Ui.Label("Расстояние до выхода:", 8.5f, Theme.Current.Muted, false);
            routeCap.Margin = new Padding(2, 9, 8, 0);
            _routeFlow.Controls.Add(routeCap);
            _route = Ui.Combo(250);
            _routeFlow.Controls.Add(_route);
            _routeBtn = Ui.Button("Показать", 92);
            _routeBtn.Height = 30;
            _routeBtn.Margin = new Padding(0, 3, 8, 0);
            _routeBtn.Click += delegate { ApplyRoute(); };
            _routeFlow.Controls.Add(_routeBtn);
            _clearPlayer = Ui.Button("Сброс точки", 112);
            _clearPlayer.Height = 30;
            _clearPlayer.Margin = new Padding(0, 3, 0, 0);
            _clearPlayer.Click += delegate { ClearPlayer(); };
            _routeFlow.Controls.Add(_clearPlayer);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 72;
            bottom.BackColor = Theme.Current.Panel;
            bottom.Padding = new Padding(10, 4, 10, 4);
            right.Controls.Add(bottom);

            TableLayoutPanel info = new TableLayoutPanel();
            info.Dock = DockStyle.Fill;
            info.ColumnCount = 1;
            info.RowCount = 3;
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            info.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            info.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.Controls.Add(info);

            _status = new Label();
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.BackColor = Color.Transparent;
            _status.ForeColor = Theme.Current.Muted;
            _status.Font = Ui.FontRegular(8.5f);
            info.Controls.Add(_status, 0, 0);

            _routeInfo = new Label();
            _routeInfo.Dock = DockStyle.Fill;
            _routeInfo.TextAlign = ContentAlignment.MiddleLeft;
            _routeInfo.BackColor = Color.Transparent;
            _routeInfo.ForeColor = Theme.Current.Accent;
            _routeInfo.Font = Ui.FontRegular(8.5f);
            info.Controls.Add(_routeInfo, 0, 1);

            _hover = new Label();
            _hover.Dock = DockStyle.Fill;
            _hover.TextAlign = ContentAlignment.MiddleLeft;
            _hover.BackColor = Color.Transparent;
            _hover.ForeColor = Theme.Current.Warn;
            _hover.Font = Ui.FontRegular(8.3f);
            info.Controls.Add(_hover, 0, 2);

            _view = new MapView();
            _view.Dock = DockStyle.Fill;
            _view.Hover += delegate { _hover.Text = _view.HoverText; };
            _view.QuestMarkerActivated += delegate
            {
                foreach (Quest q in Host.Data.Quests)
                    if (Host.St.GetQuest(q.Id) == 1 && (q.MapKey == _mapKey || q.MapKey == "any") &&
                        MapView.QuestNamesMatch(q.Name, _view.ActivatedQuestName))
                    {
                        OpenQuestPhotos(q);
                        return;
                    }
            };
            _view.PlayerChanged += delegate { SavePlayer(); };
            right.Controls.Add(_view);
            _view.BringToFront();

            if (_data.Maps.Count > 0)
            {
                string start = Host.Cfg.LastMap;
                if (_data.GetMap(start) == null) start = _data.Maps[0].Key;
                ShowMap(start);
            }
            if (Host.Cfg.ScreenshotTracking && Directory.Exists(_screenshotFolder)) SetScreenshotTracking(true);
        }

        void SetScreenshotTracking(bool enabled)
        {
            if (_screenshotTracker == null) _screenshotTracker = new ScreenshotTracker(Host, ApplyScreenshotPosition);
            _screenshotTracker.Stop();
            _trackingScreenshots = false;
            if (enabled)
            {
                if (!Directory.Exists(_screenshotFolder))
                {
                    MessageBox.Show("Папка скриншотов не найдена. Выберите её кнопкой «Папка снимков…».", "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    try { _screenshotTracker.Start(_screenshotFolder); _trackingScreenshots = true; }
                    catch (Exception ex) { MessageBox.Show("Не удалось следить за снимками: " + ex.Message, "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            }
            if (_screenshotToggle != null) _screenshotToggle.Text = _trackingScreenshots ? "Снимки: вкл" : "Снимки: выкл";
        }

        void ApplyScreenshotPosition(PointF point, PointF? direction, string filename)
        {
            MapInfo map = _data.GetMap(_mapKey);
            if (map == null || _view.Img == null) return;
            double minX = Math.Min(map.B0X, map.B1X), maxX = Math.Max(map.B0X, map.B1X);
            double minZ = Math.Min(map.B0Z, map.B1Z), maxZ = Math.Max(map.B0Z, map.B1Z);
            if (point.X < minX || point.X > maxX || point.Y < minZ || point.Y > maxZ)
            {
                Host.Notify("Координаты снимка вне границ выбранной карты. Выберите нужную локацию.");
                _routeInfo.Text = "Снимок вне выбранной карты. Локацию нужно выбрать вручную.";
                return;
            }
            _view.PlayerWorld = point;
            _view.PlayerDirection = direction;
            SavePlayer();
            _view.CenterOnWorld(point);
            _routeInfo.Text = "Позиция из снимка: " + Math.Round(point.X) + ", " + Math.Round(point.Y) +
                " · карта выбрана вручную · " + DateTime.Now.ToString("HH:mm:ss");
            Host.Notify("Позиция обновлена по игровому скриншоту; проверьте выбранную карту.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _screenshotTracker != null) _screenshotTracker.Dispose();
            base.Dispose(disposing);
        }

        public void SelectMap(string key)
        {
            if (_data.GetMap(key) != null) ShowMap(key);
        }

        void ShowMap(string key)
        {
            MapInfo mi = _data.GetMap(key);
            if (mi == null) return;
            bool enteringMap = !string.Equals(_mapKey, key, StringComparison.OrdinalIgnoreCase);
            if (enteringMap && _questRouteActive) ClearQuestRoute();
            _mapKey = key;
            if (_view != null) _view.FocusedQuestName = "";
            Host.Cfg.LastMap = key;

            _curFloors = _data.FloorsFor(key);
            string detailedMap = key + "__sat.png";
            bool satelliteAvailable = File.Exists(Path.Combine(Host.Data.DataDir, detailedMap));
            if (satelliteAvailable)
                _curFloors.Insert(0, new FloorInfo { MapKey = key, ViewId = "sat", Png = detailedMap, Label = "Подробная" });
            RebuildFloorChips();
            RebuildMapQuests();

            string floor = satelliteAvailable && enteringMap ? "sat" : Host.Cfg.LastFloor;
            bool ok = false;
            for (int i = 0; i < _curFloors.Count; i++)
                if (_curFloors[i].ViewId == floor) ok = true;
            if (!ok && _curFloors.Count > 0) floor = _curFloors[0].ViewId;
            ShowFloor(floor);

            for (int i = 0; i < _mapTabs.Count; i++)
            {
                _mapTabs[i].Selected = string.Equals(_mapTabs[i].MapKey, key, StringComparison.OrdinalIgnoreCase);
                _mapTabs[i].Invalidate();
            }
        }

        void RebuildFloorChips()
        {
            PageKit.Clear(_floorFlow);
            _floorChips.Clear();
            Label cap = Ui.Label("Уровень:", 8.5f, Theme.Current.Muted, false);
            cap.Margin = new Padding(2, 8, 8, 0);
            _floorFlow.Controls.Add(cap);
            for (int i = 0; i < _curFloors.Count; i++)
            {
                FloorInfo fi = _curFloors[i];
                Chip c = new Chip(fi.Label, false);
                c.Height = 28;
                string id = fi.ViewId;
                c.Tag = id;
                c.Changed += delegate { ShowFloor(id); };
                _floorFlow.Controls.Add(c);
                _floorChips.Add(c);
            }
            Button fit = Ui.Button("По размеру", 100);
            fit.Height = 28;
            fit.Margin = new Padding(12, 3, 6, 0);
            fit.Click += delegate { _view.Fit(); };
            _floorFlow.Controls.Add(fit);
            Button zin = Ui.Button("+", 32);
            zin.Height = 28;
            zin.Margin = new Padding(0, 3, 6, 0);
            zin.Click += delegate { _view.ZoomBy(1.25f, new Point(_view.Width / 2, _view.Height / 2)); };
            _floorFlow.Controls.Add(zin);
            Button zout = Ui.Button("−", 32);
            zout.Height = 28;
            zout.Margin = new Padding(0, 3, 0, 0);
            zout.Click += delegate { _view.ZoomBy(1f / 1.25f, new Point(_view.Width / 2, _view.Height / 2)); };
            _floorFlow.Controls.Add(zout);
            Button quests = Ui.Button(_showQuestPanel ? "Задания ◀" : "Задания ▶", 112);
            quests.Height = 28;
            quests.Margin = new Padding(10, 3, 0, 0);
            quests.Click += delegate
            {
                _showQuestPanel = !_showQuestPanel;
                _questPanel.Visible = _showQuestPanel;
                _mapLayout.ColumnStyles[2].Width = _showQuestPanel ? 228f : 0f;
                quests.Text = _showQuestPanel ? "Задания ◀" : "Задания ▶";
                LayoutMapToolbar();
            };
            _floorFlow.Controls.Add(quests);
            LayoutMapToolbar();
        }

        // Size each row from its actual controls, including margins, after wrapping.
        void LayoutMapToolbar()
        {
            if (_top == null || _floorFlow == null || _toggleFlow == null || _routeFlow == null) return;
            int width = _top.ClientSize.Width - _top.Padding.Horizontal;
            if (width <= 0) return;
            int floors = ToolbarHeight(_floorFlow, width);
            int route = ToolbarHeight(_routeFlow, width);
            _floorFlow.Height = floors;
            _routeFlow.Height = route;
            int height = _top.Padding.Vertical + floors + route;
            if (_top.Height != height) _top.Height = height;
        }

        static int ToolbarHeight(FlowLayoutPanel flow, int width)
        {
            int available = Math.Max(1, width - flow.Padding.Horizontal);
            int used = 0, rowHeight = 0, total = flow.Padding.Vertical;
            foreach (Control c in flow.Controls)
            {
                int itemWidth = c.Width + c.Margin.Horizontal;
                int itemHeight = c.Height + c.Margin.Vertical;
                if (used > 0 && used + itemWidth > available)
                {
                    total += rowHeight;
                    used = 0;
                    rowHeight = 0;
                }
                used += itemWidth;
                rowHeight = Math.Max(rowHeight, itemHeight);
            }
            return total + rowHeight;
        }

        void ShowFloor(string viewId)
        {
            MapInfo mi = _data.GetMap(_mapKey);
            if (mi == null) return;

            string png = _mapKey + ".png";
            FloorInfo fi = null;
            for (int i = 0; i < _curFloors.Count; i++)
                if (_curFloors[i].ViewId == viewId) { fi = _curFloors[i]; png = fi.Png; }
            if (_curFloors.Count > 0 && fi == null) return;

            _floorId = fi != null ? fi.ViewId : "";
            Host.Cfg.LastFloor = _floorId;
            for (int i = 0; i < _floorChips.Count; i++)
            {
                _floorChips[i].Checked = string.Equals((string)_floorChips[i].Tag, _floorId);
                _floorChips[i].Invalidate();
            }

            Image img = LoadImage(png);
            if (img == null)
            {
                // Never leave a previous location visible under the new map name.
                _view.SetImage(null);
                _view.Proj = null;
                _view.PlayerWorld = null;
                _view.RouteTarget = null;
                _view.Extracts.Clear();
                _route.Items.Clear();
                _routeInfo.Text = "";
                _hover.Text = "";
                _status.Text = "Нет файла карты: data\\" + png;
                _view.Invalidate();
                return;
            }

            bool sameSize = _view.Img != null && _view.Img.Width == img.Width && _view.Img.Height == img.Height;
            float keepZoom = _view.Zoom;
            PointF keepOffset = _view.Offset;

            List<MapPoint> ex = new List<MapPoint>();
            foreach (MapPoint p in _data.Extracts)
                if (string.Equals(p.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) ex.Add(p);
            List<MapPoint> pl = new List<MapPoint>();
            foreach (MapPoint p in _data.Landmarks)
                if (string.Equals(p.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) pl.Add(p);
            List<BossSpawn> bz = new List<BossSpawn>();
            foreach (BossSpawn b in _data.Bosses)
                if (string.Equals(b.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) bz.Add(b);
            List<QuestZone> zn = new List<QuestZone>();
            foreach (QuestZone z in _data.Zones)
                if (string.Equals(z.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) zn.Add(z);

            _view.Extracts = ex;
            _view.Places = pl;
            _view.Bosses = bz;
            _view.Zones = zn;
            _view.Proj = new Projector(mi, img.Width, img.Height);
            _view.SetImage(img);
            if (sameSize && keepZoom > 0)
            {
                _view.Zoom = keepZoom;
                _view.Offset = keepOffset;
            }

            _route.Items.Clear();
            _route.Items.Add("— выберите выход —");
            for (int i = 0; i < ex.Count; i++) _route.Items.Add(ex[i].Name);
            _route.SelectedIndex = 0;

            int pmc = 0, scav = 0, shared = 0;
            foreach (MapPoint p in ex)
            {
                if (p.Faction == "pmc") pmc++;
                else if (p.Faction == "scav") scav++;
                else shared++;
            }
            string fl = fi != null ? fi.Label : "";
            _status.Text = string.Format("{0}{1}   ·   выходов {2} (ЧВК {3}, дикие {4}, совм. {5})   ·   боссы {6}   ·   квест-зоны {7}",
                _data.Title(_mapKey), fl.Length > 0 ? " · " + fl : "", ex.Count, pmc, scav, shared, bz.Count, zn.Count);
            if (_floorId == "sat") _status.Text += "   ·   изображения: tarkov.dev";

            ApplyFilters();
            LoadPlayer();
            if (_questRouteActive) BuildQuestRoute(false);
            _view.Invalidate();
        }

        Image LoadImage(string png)
        {
            Image img;
            if (_images.TryGetValue(png, out img))
            {
                _imageOrder.Remove(png);
                _imageOrder.Add(png);
                return img;
            }
            string p = Path.Combine(Host.Data.DataDir, png);
            if (!File.Exists(p)) return null;
            try { img = Image.FromFile(p); }
            catch { return null; }
            _images[png] = img;
            _imageOrder.Add(png);
            while (_imageOrder.Count > 3)
            {
                string old = _imageOrder[0];
                Image oi;
                if (!_images.TryGetValue(old, out oi)) { _imageOrder.RemoveAt(0); continue; }
                if (oi == _view.Img) break;
                _images.Remove(old);
                _imageOrder.RemoveAt(0);
                try { oi.Dispose(); } catch { }
            }
            return img;
        }

        void ApplyFilters()
        {
            if (_view == null) return;
            _view.ShowPmc = _chPmc.Checked;
            _view.ShowScav = _chScav.Checked;
            _view.ShowShared = _chShared.Checked;
            _view.ShowPlaces = _chPlaces.Checked;
            _view.ShowBosses = _chBoss.Checked;
            _view.ShowZones = _chZone.Checked;
            _view.ShowOnlyMyQuests = _chMine.Checked;
            Host.Cfg.ShowPmc = _chPmc.Checked;
            Host.Cfg.ShowScav = _chScav.Checked;
            Host.Cfg.ShowShared = _chShared.Checked;
            Host.Cfg.ShowPlaces = _chPlaces.Checked;
            Host.Cfg.ShowBosses = _chBoss.Checked;
            Host.Cfg.ShowZones = _chZone.Checked;
            Host.Cfg.OnlyMyQuests = _chMine.Checked;
            RefreshActiveQuestNames();
            _view.Invalidate();
        }

        void RefreshActiveQuestNames()
        {
            if (_view == null) return;
            _view.ActiveQuestNames.Clear();
            _view.ActiveQuestImages.Clear();
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (Host.St.GetQuest(q.Id) != 1) continue;
                if (q.MapKey != _mapKey && q.MapKey != "any") continue;
                _view.ActiveQuestNames.Add(q.Name);
                string image = PageKit.QuestThumb(q, Host.Data);
                if (File.Exists(image)) _view.ActiveQuestImages[q.Name] = image;
            }
        }

        void LoadPlayer()
        {
            _view.PlayerDirection = null;
            PointF p;
            if (Host.St.Player.TryGetValue(_mapKey, out p))
            {
                _view.PlayerWorld = p;
                _routeInfo.Text = "Ваша точка: " + Math.Round(p.X) + ", " + Math.Round(p.Y) + "   ·   ПКМ по карте — переставить";
            }
            else
            {
                _view.PlayerWorld = null;
                _routeInfo.Text = "ПКМ по карте — поставить точку и измерить расстояние до выхода";
            }
            _view.RouteTarget = null;
            _view.Invalidate();
        }

        void SavePlayer()
        {
            PointF? pw = _view.PlayerWorld;
            if (pw.HasValue)
            {
                Host.St.Player[_mapKey] = pw.Value;
                Host.St.Save();
                PointF p = pw.Value;
                _routeInfo.Text = "Ваша точка: " + Math.Round(p.X) + ", " + Math.Round(p.Y) + "   ·   ПКМ по карте — переставить";
            }
            ApplyRoute();
        }

        void ClearPlayer()
        {
            Host.St.Player.Remove(_mapKey);
            Host.St.Save();
            _view.PlayerWorld = null;
            _view.PlayerDirection = null;
            _view.RouteTarget = null;
            if (_questRouteActive) ClearQuestRoute();
            _routeInfo.Text = "Точка убрана. ПКМ по карте — поставить заново.";
            _view.Invalidate();
        }

        void ApplyRoute()
        {
            if (_questRouteActive) { BuildQuestRoute(false); return; }
            PointF? pw = _view.PlayerWorld;
            if (!pw.HasValue)
            {
                _routeInfo.Text = "Сначала поставьте точку: ПКМ по карте.";
                _view.RouteTarget = null;
                _view.Invalidate();
                return;
            }
            int idx = _route.SelectedIndex;
            if (idx <= 0)
            {
                _view.RouteTarget = null;
                _routeInfo.Text = "Выход не выбран.";
                _view.Invalidate();
                return;
            }
            List<MapPoint> ex = _view.Extracts;
            if (idx - 1 >= ex.Count) return;
            MapPoint target = ex[idx - 1];
            _view.RouteTarget = target;
            double dx = target.X - pw.Value.X;
            double dz = target.Z - pw.Value.Y;
            double m = Math.Sqrt(dx * dx + dz * dz);
            _routeInfo.Text = "До выхода «" + target.Name + "» — " + Math.Round(m) + " м по прямой.";
            _view.Invalidate();
        }

        void ClearQuestRoute()
        {
            _questRouteActive = false;
            if (_view != null) { _view.QuestRoute.Clear(); _view.RouteTarget = null; _view.Invalidate(); }
            if (_routeBack != null) _routeBack.Visible = false;
            if (_questRouteList != null) _questRouteList.Visible = false;
            if (_mapQuests != null) { _mapQuests.Visible = true; _mapQuests.BringToFront(); }
            if (_questSearch != null) _questSearch.Enabled = true;
            if (_questHeading != null) RebuildMapQuests();
        }

        void BuildQuestRoute(bool explain)
        {
            if (_view == null || !_view.PlayerWorld.HasValue)
            {
                if (explain) MessageBox.Show("Сначала поставьте свою точку правой кнопкой мыши или сделайте игровой скриншот.", "Маршрут");
                if (_questRouteActive) ClearQuestRoute();
                return;
            }
            List<Quest> quests = new List<Quest>();
            foreach (Quest q in Host.Data.Quests)
                if (Host.St.GetQuest(q.Id) == 1 && (q.MapKey == _mapKey || q.MapKey == "any") &&
                    (_routeQuestId.Length == 0 || q.Id == _routeQuestId)) quests.Add(q);
            List<QuestRouteStop> stops = QuestRoutePlanner.Stops(quests, _view.Zones);
            if (stops.Count == 0)
            {
                if (explain) MessageBox.Show("Для выбранных активных заданий не найдено квестовых зон на этой карте. Проверьте статус задания и локацию.", "Маршрут");
                if (_questRouteActive) ClearQuestRoute();
                return;
            }
            QuestRoutePlanner.MatchObjectives(stops, _data.ObjectivePoints, _mapKey);
            int exitIndex = _route.SelectedIndex - 1;
            MapPoint exit = exitIndex >= 0 && exitIndex < _view.Extracts.Count ? _view.Extracts[exitIndex] : null;
            PointF? end = exit == null ? (PointF?)null : new PointF((float)exit.X, (float)exit.Z);
            List<QuestRouteStop> ordered = QuestRoutePlanner.Order(_view.PlayerWorld.Value, stops, end);
            _questRouteActive = true; _view.QuestRoute = ordered; _view.RouteTarget = exit;
            _mapQuests.Visible = false; _questRouteList.Visible = true; _questRouteList.BringToFront();
            _routeBack.Visible = true; _questSearch.Enabled = false;
            List<Row> rows = new List<Row>();
            HashSet<string> mapped = new HashSet<string>();
            PointF previous = _view.PlayerWorld.Value;
            for (int i = 0; i < ordered.Count; i++)
            {
                QuestRouteStop stop = ordered[i];
                foreach (Quest q in stop.Quests) mapped.Add(q.Id);
                Row row = new Row(); row.Title = (i + 1) + ". " + stop.Title;
                row.Right = Math.Round(QuestRoutePlanner.Distance(previous, stop.Point)) + " м";
                row.Subtitle = stop.Objectives.Count > 0 ? (stop.Objectives[0].Optional ? "Необязательно: " : "") + stop.Objectives[0].Text : "Зона · цель не уточнена";
                if (stop.Objectives.Count > 1) row.Subtitle += " · целей: " + stop.Objectives.Count;
                row.Tag = stop; rows.Add(row); previous = stop.Point;
            }
            _questRouteList.SetRows(rows);
            int missing = quests.Count - mapped.Count;
            _questHeading.Text = "МАРШРУТ  ·  " + ordered.Count + " ТОЧЕК";
            double length = QuestRoutePlanner.Length(_view.PlayerWorld.Value, ordered, end);
            _routeInfo.Text = "Маршрут: " + Math.Round(length) + " м по прямой" + (exit != null ? " · выход: " + exit.Name : " · без выхода");
            _hover.Text = missing > 0 ? "Нет зон для заданий: " + missing + ". Двойной щелчок по точке — цели." : "Двойной щелчок по точке — цели. Линия по прямой, без учёта препятствий.";
            _view.Invalidate();
        }

        void OpenQuestPhotos(Quest quest)
        {
            if (quest == null)
            {
                MessageBox.Show("Выберите активное задание в списке справа.", "Фото задания");
                return;
            }
            string wiki = QuestGallery.FindWiki(Host.Data.DataDir, quest.Id);
            if (wiki == null)
            {
                MessageBox.Show("Для этого задания ссылка на Wiki пока не найдена.", "Фото задания");
                return;
            }
            using (QuestGallery gallery = new QuestGallery(quest.Name, wiki)) gallery.ShowDialog(this);
        }

        void FocusSelectedQuest()
        {
            Quest quest = _mapQuests == null ? null : _mapQuests.SelectedTag as Quest;
            if (quest == null || _view == null) return;
            _chZone.Checked = true;
            _chZone.Invalidate();
            ApplyFilters();
            bool found = _view.FocusQuestZone(quest.Name);
            _hover.Text = found ? "Зона задания: " + quest.Name + " · нажмите метку, чтобы открыть фото" :
                "Для задания «" + quest.Name + "» зона на этой карте не найдена.";
        }

        void RebuildMapQuests()
        {
            if (_mapQuests == null || _questHeading == null) return;
            string search = _questSearch == null ? "" : _questSearch.Text.Trim();
            List<Row> rows = new List<Row>();
            int active = 0;
            foreach (Quest q in Host.Data.Quests)
            {
                if (Host.St.GetQuest(q.Id) != 1 || (q.MapKey != _mapKey && q.MapKey != "any")) continue;
                active++;
                if (search.Length > 0 && q.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    q.Trader.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Row row = new Row();
                row.Title = q.Name;
                row.Subtitle = q.Trader + (q.Level > 0 ? " · ур. " + q.Level : "");
                row.Tag = q;
                rows.Add(row);
            }
            _questHeading.Text = "АКТИВНЫЕ ЗАДАНИЯ  " + active;
            _mapQuests.EmptyText = search.Length > 0 ? "Ничего не найдено" : "Нет активных заданий\nдля этой карты";
            _mapQuests.SetRows(rows);
        }

        public override void OnShow()
        {
            RefreshActiveQuestNames();
            RebuildMapQuests();
            if (_questRouteActive) BuildQuestRoute(false);
            if (_view != null) _view.Invalidate();
        }
    }

    // ==================================================================== quests

    class QuestsPage : PageBase
    {
        DarkList _list;
        Label _count;
        TextBox _search;
        ComboBox _mapCombo, _traderCombo;
        string _mapFilter = "";
        string _traderFilter = "";
        int _statusFilter;
        Chip[] _statusChips;

        ImageHeader _header;
        RoundAvatar _avatar;
        Label _metaName, _metaInfo, _desc, _objCap;
        DarkList _objList;
        Button _btnActive, _btnDone, _btnReset;

        public QuestsPage(MainForm host) : base(host)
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
            root.Controls.Add(PageKit.Header("Квесты",
                "Отмечайте задания: активные попадают в обзор и на карту.", new Control[] { actions }), 0, 0);

            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Fill;
            // Filters wrap onto a second line at smaller window widths.
            filters.WrapContents = true;
            filters.BackColor = Theme.Current.Bg;
            filters.Padding = new Padding(0, 2, 0, 0);
            root.Controls.Add(filters, 0, 1);

            _search = Ui.SearchBox(280);
            _search.TextChanged += delegate { Rebuild(); };
            filters.Controls.Add(_search);

            _mapCombo = Ui.Combo(170);
            _mapCombo.SelectedIndexChanged += delegate
            {
                _mapFilter = _mapCombo.SelectedIndex <= 0 ? "" : (string)_mapCombo.SelectedItem;
                Rebuild();
            };
            filters.Controls.Add(_mapCombo);

            _traderCombo = Ui.Combo(170);
            _traderCombo.SelectedIndexChanged += delegate
            {
                _traderFilter = _traderCombo.SelectedIndex <= 0 ? "" : (string)_traderCombo.SelectedItem;
                Rebuild();
            };
            filters.Controls.Add(_traderCombo);

            Chip all = new Chip("Все", true);
            Chip active = new Chip("Активные", false);
            Chip done = new Chip("Выполненные", false);
            Chip fresh = new Chip("Не начатые", false);
            _statusChips = new Chip[] { all, active, done, fresh };
            all.Changed += delegate { _statusFilter = 0; PageKit.SetExclusive(_statusChips, all); Rebuild(); };
            active.Changed += delegate { _statusFilter = 1; PageKit.SetExclusive(_statusChips, active); Rebuild(); };
            done.Changed += delegate { _statusFilter = 2; PageKit.SetExclusive(_statusChips, done); Rebuild(); };
            fresh.Changed += delegate { _statusFilter = 3; PageKit.SetExclusive(_statusChips, fresh); Rebuild(); };
            for (int i = 0; i < _statusChips.Length; i++) filters.Controls.Add(_statusChips[i]);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.ColumnCount = 2;
            body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(body, 0, 2);

            CardPanel listCard = Ui.Card();
            listCard.Margin = new Padding(0, 0, 12, 0);
            listCard.Padding = new Padding(8);
            listCard.Dock = DockStyle.Fill;
            _list = Ui.List();
            _list.RowHeight = 62;
            _list.ImageWidth = 62;
            _list.ImageHeight = 38;
            _list.EmptyText = "Ничего не найдено";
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
            d.RowCount = 7;
            d.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 176f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            d.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
            d.RowStyles.Add(new RowStyle(SizeType.Absolute, 78f));
            detail.Controls.Add(d);

            _header = new ImageHeader();
            _header.Dock = DockStyle.Fill;
            d.Controls.Add(_header, 0, 0);

            Panel meta = new Panel();
            meta.Dock = DockStyle.Fill;
            meta.BackColor = Theme.Current.Panel;
            d.Controls.Add(meta, 0, 1);

            _avatar = new RoundAvatar();
            _avatar.Location = new Point(0, 8);
            _avatar.Width = 40;
            _avatar.Height = 40;
            meta.Controls.Add(_avatar);

            _metaName = Ui.Label("", 10f, Theme.Current.Text, true);
            _metaName.Location = new Point(50, 6);
            meta.Controls.Add(_metaName);

            _metaInfo = Ui.Label("", 8.5f, Theme.Current.Muted, false);
            _metaInfo.Location = new Point(50, 27);
            meta.Controls.Add(_metaInfo);

            _desc = new Label();
            _desc.Dock = DockStyle.Fill;
            _desc.AutoSize = false;
            _desc.AutoEllipsis = true;
            _desc.ForeColor = Theme.Current.Muted;
            _desc.BackColor = Theme.Current.Panel;
            _desc.Font = Ui.FontRegular(9f);
            _desc.Padding = new Padding(0, 2, 0, 0);
            d.Controls.Add(_desc, 0, 2);

            _objCap = Ui.Label("Цели и предметы", 9.5f, Theme.Current.Text, true);
            d.Controls.Add(_objCap, 0, 3);

            _objList = Ui.List();
            _objList.RowHeight = 42;
            _objList.ImageWidth = 28;
            _objList.ImageHeight = 28;
            _objList.AutoSelectFirst = false;
            _objList.EmptyText = "Нет данных о целях и предметах";
            _objList.ItemActivated += delegate
            {
                object selected = _objList.SelectedTag;
                string id = selected as string;
                if (id != null) { Host.OpenItem(id); return; }
                QuestObjective objective = selected as QuestObjective;
                if (objective != null) EditObjective(objective);
            };
            d.Controls.Add(_objList, 0, 4);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.WrapContents = true;
            buttons.Padding = new Padding(0, 5, 0, 0);
            d.Controls.Add(buttons, 0, 6);

            _btnActive = Ui.AccentButton("Активно", 104);
            _btnActive.Click += delegate { MarkSelected(1); };
            buttons.Controls.Add(_btnActive);
            _btnDone = Ui.Button("Выполнено", 112);
            _btnDone.Click += delegate { MarkSelected(2); };
            buttons.Controls.Add(_btnDone);
            _btnReset = Ui.Button("Сброс", 88);
            _btnReset.Click += delegate { MarkSelected(0); };
            buttons.Controls.Add(_btnReset);
            Button photos = Ui.Button("Фото мест", 110);
            photos.Click += delegate
            {
                Quest q = _list.SelectedTag as Quest;
                if (q == null) return;
                string wiki = QuestGallery.FindWiki(Host.Data.DataDir, q.Id);
                if (wiki == null) { MessageBox.Show("Для этого задания ссылка на Wiki пока не найдена."); return; }
                using (QuestGallery gallery = new QuestGallery(q.Name, wiki)) gallery.ShowDialog(this);
            };
            buttons.Controls.Add(photos);

            BuildCombos();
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
            _statusFilter = 0;
            PageKit.SetExclusive(_statusChips, _statusChips[0]);
            Rebuild();
            _list.SelectTag(q);
            ShowDetails();
        }

        void Rebuild()
        {
            if (_list == null) return;
            string search = _search.Text.Trim();
            List<Row> rows = new List<Row>();
            int total = Host.Data.Quests.Count;
            for (int i = 0; i < total; i++)
            {
                Quest q = Host.Data.Quests[i];
                int st = Host.St.GetQuest(q.Id);
                if (_statusFilter == 1 && st != 1) continue;
                if (_statusFilter == 2 && st != 2) continue;
                if (_statusFilter == 3 && st != 0) continue;
                if (_mapFilter != "" && !string.Equals(q.MapName, _mapFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (_traderFilter != "" && !string.Equals(q.Trader, _traderFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (search != "" &&
                    q.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    q.Trader.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    q.MapName.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                Row r = new Row();
                r.Title = q.Name;
                string sub = q.Trader + "  ·  " + q.MapName;
                if (q.Level > 0) sub += "  ·  " + q.Level + " ур.";
                r.Subtitle = sub;
                if (st == 1) { r.Badge = "Активно"; r.BadgeColor = Theme.Current.Warn; }
                else if (st == 2) { r.Badge = "Выполнено"; r.BadgeColor = Theme.Current.Good; }
                r.ImagePath = PageKit.QuestThumb(q, Host.Data);
                r.Tag = q;
                rows.Add(r);
            }
            _count.Text = "Найдено: " + rows.Count + " из " + total;
            _list.SetRows(rows);
            ShowDetails();
        }

        void ShowDetails()
        {
            Quest q = _list.SelectedTag as Quest;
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
                _desc.Text = "Слева выберите задание, чтобы увидеть описание и список предметов.";
                _objCap.Text = "Цели и предметы";
                _objList.SetRows(new List<Row>());
                _btnActive.Enabled = false;
                _btnDone.Enabled = false;
                _btnReset.Enabled = false;
                return;
            }

            int st = Host.St.GetQuest(q.Id);
            string img = Images.QuestPath(q.Id);
            if (!File.Exists(img)) img = Images.TraderPath(q.Trader, Host.Data);
            _header.ImagePath = img;
            _header.Kicker = q.Trader.ToUpperInvariant() + "  ·  " + q.MapName.ToUpperInvariant();
            _header.Title = q.Name;
            _header.Subtitle = q.Level > 0 ? "Требуется уровень " + q.Level : "Без ограничения по уровню";
            _header.Badge = Ui.QuestStatusText(st);
            _header.BadgeColor = Ui.QuestStatusColor(st);
            _header.Invalidate();

            _avatar.ImagePath = Images.TraderPath(q.Trader, Host.Data);
            _avatar.Fallback = q.Trader.Length > 0 ? q.Trader.Substring(0, 1) : "?";
            _avatar.Invalidate();
            _metaName.Text = q.Trader;
            _metaInfo.Text = q.MapName + "   ·   " + q.Type + (q.Level > 0 ? "   ·   " + q.Level + " ур." : "");

            _desc.Text = string.IsNullOrEmpty(q.Desc)
                ? "Описание отсутствует."
                : PageKit.Truncate(q.Desc, 460);

            int doneObjectives = 0;
            foreach (QuestObjective objective in q.Objectives)
                if (!string.IsNullOrEmpty(objective.Id) && Host.St.GetObjective(q.Id, objective.Id) >= Math.Max(1, objective.Count)) doneObjectives++;
            _objCap.Text = "Цели: " + doneObjectives + "/" + q.Objectives.Count + " · двойной щелчок — отметить";
            List<Row> rows = new List<Row>();
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                QuestObjective objective = q.Objectives[i];
                Row row = new Row();
                row.Title = objective.Text;
                int required = Math.Max(1, objective.Count);
                int completed = Math.Min(required, Host.St.GetObjective(q.Id, objective.Id));
                row.Right = string.IsNullOrEmpty(objective.Id) ? "" : completed + "/" + required;
                if (completed >= required) { row.Badge = "Готово"; row.BadgeColor = Theme.Current.Good; }
                row.Tag = objective;
                rows.Add(row);
            }
            for (int i = 0; i < q.Items.Count; i++)
            {
                QuestItem qi = q.Items[i];
                Item it = Host.Data.FindItem(qi.ItemId);
                Row r = new Row();
                r.Title = it != null ? it.Name : qi.ItemId;
                r.Subtitle = "Предмет для сдачи" + (it != null && it.Short.Length > 0 ? " · " + it.Short : "");
                r.Right = "×" + qi.Count;
                r.IconId = qi.ItemId;
                r.Tag = qi.ItemId;
                rows.Add(r);
            }
            _objList.SetRows(rows);

            _btnActive.Enabled = true;
            _btnDone.Enabled = true;
            _btnReset.Enabled = true;
            _btnActive.BackColor = st == 1 ? Theme.Current.Accent : Theme.Current.PanelAlt;
            _btnDone.BackColor = st == 2 ? Theme.Current.Good : Theme.Current.PanelAlt;
            _btnDone.ForeColor = st == 2 ? Theme.Current.OnAccent : Theme.Current.Text;
        }

        void EditObjective(QuestObjective objective)
        {
            Quest quest = _list.SelectedTag as Quest;
            if (quest == null) return;
            if (string.IsNullOrEmpty(objective.Id))
            {
                MessageBox.Show(objective.Text + "\n\nДля этой цели нет идентификатора — отметка недоступна.", "Цель задания");
                return;
            }
            int maximum = Math.Max(1, objective.Count);
            using (Form dialog = new Form())
            {
                dialog.Text = "Прогресс цели"; dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(560, 245); dialog.MinimumSize = new Size(460, 220);
                dialog.BackColor = Theme.Current.Bg; dialog.ForeColor = Theme.Current.Text; dialog.Font = Ui.FontRegular(9.5f);
                Label description = new Label(); description.Dock = DockStyle.Fill; description.Padding = new Padding(16, 16, 16, 8);
                description.Text = objective.Text + "\n\nОтметка сохраняется вручную и не изменяет прогресс в игре.";
                FlowLayoutPanel controls = new FlowLayoutPanel(); controls.Dock = DockStyle.Bottom; controls.Height = 54; controls.Padding = new Padding(16, 8, 8, 4);
                Label label = Ui.Label("Выполнено:", 9f, Theme.Current.Text, false); label.Margin = new Padding(0, 7, 8, 0); controls.Controls.Add(label);
                NumericUpDown count = new NumericUpDown(); count.Width = 76; count.Minimum = 0; count.Maximum = maximum;
                count.Value = Math.Min(maximum, Host.St.GetObjective(quest.Id, objective.Id)); controls.Controls.Add(count);
                Label total = Ui.Label("из " + maximum, 9f, Theme.Current.Muted, false); total.Margin = new Padding(8, 7, 20, 0); controls.Controls.Add(total);
                Button save = Ui.AccentButton("Сохранить", 112); save.DialogResult = DialogResult.OK; controls.Controls.Add(save);
                Button cancel = Ui.Button("Отмена", 90); cancel.DialogResult = DialogResult.Cancel; controls.Controls.Add(cancel);
                dialog.Controls.Add(description); dialog.Controls.Add(controls); dialog.AcceptButton = save; dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Host.St.SetObjective(quest.Id, objective.Id, (int)count.Value);
                Host.St.Save(); ShowDetails();
            }
        }

        void MarkSelected(int value)
        {
            Quest q = _list.SelectedTag as Quest;
            if (q == null) return;
            Host.St.SetQuest(q.Id, value);
            Host.St.Save();
            Host.Notify("«" + q.Name + "» — " + Ui.QuestStatusText(value).ToLowerInvariant());
            Rebuild();
            Host.RefreshAll();
        }

        public override void OnShow()
        {
            Rebuild();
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
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Title = "Профиль SPT (user/profiles/*.json)";
                dlg.Filter = "Профиль SPT (*.json)|*.json|Все файлы (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string report;
                int changed = SptImport.Import(dlg.FileName, Host.Data, Host.St, out report);
                if (changed > 0) Host.St.Save();
                Host.Notify(report);
                MessageBox.Show(report, "Импорт SPT", MessageBoxButtons.OK,
                    changed > 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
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
            CardPanel c = PageKit.Section("Данные", "Локальная база приложения", out body);
            c.Width = 540;
            c.Height = 190;
            c.Margin = new Padding(0, 0, 12, 12);

            _dataInfo = Ui.Label("", 8.8f, Theme.Current.Muted, false);
            _dataInfo.Location = new Point(0, 0);
            body.Controls.Add(_dataInfo);

            Button open = Ui.Button("Открыть папку данных", 190);
            open.Location = new Point(0, 74);
            open.Click += delegate
            {
                try { Process.Start("explorer.exe", Host.Data.DataDir); }
                catch { }
            };
            body.Controls.Add(open);

            Button clear = Ui.Button("Очистить прогресс", 170);
            clear.Location = new Point(200, 74);
            clear.Click += delegate
            {
                if (MessageBox.Show("Сбросить активные/выполненные задания, Каппу и точки на картах?",
                    "OpenRaid", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Host.St.ClearProgress();
                Host.St.Save();
                Host.RefreshAll();
                Host.Notify("Прогресс очищен.");
            };
            body.Controls.Add(clear);

            Label hint = Ui.Label("Файлы: %APPDATA%\\OpenRaid\\state.ini и config.ini\nДанные пересобираются: python tools\\fetch_data.py",
                8.3f, Theme.Current.Muted, false);
            hint.Location = new Point(0, 116);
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
