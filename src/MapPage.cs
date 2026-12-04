using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenRaid
{
    class MapSearchEntry
    {
        public string MapKey = "";
        public string Title = "";
        public string Subtitle = "";
        public string Badge = "";
        public Color BadgeColor = Color.Empty;
        public PointF WorldPoint;
        public float ElevationY;
        public MapSelection Selection;
    }

    class MapPage : PageBase
    {
        readonly MapData _data;
        readonly Dictionary<string, Image> _images = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> _imageOrder = new List<string>();

        string _mapKey = "";
        string _floorId = "";
        bool _suppressEvents;
        bool _panelsCollapsed;

        // Layout
        TableLayoutPanel _rootLayout;
        Panel _leftRail, _centerArea, _rightRail;
        Panel _topBar, _topRow1, _bottomStrip;
        Label _mapTitleTop;
        FlowLayoutPanel _floorFlow, _mapListFlow, _filterFlow, _zoomFlow;
        BannerAlert _locationBanner;
        MapView _view;
        Label _statusLbl, _routeSummaryLbl, _hoverLbl;

        // Left rail controls
        readonly List<MapTab> _mapTabs = new List<MapTab>();
        TextBox _pointSearch;
        DarkList _pointSearchResults;
        FilterPill _pPmc, _pScav, _pShared, _pTransit, _pQuest, _pKeys, _pBoss, _pHazard, _pPlace, _pTop;
        Label _trackStatusLbl, _trackLastLbl, _trackCoordLbl;
        Button _trackToggleBtn, _centerPlayerBtn;

        // Top bar floor & action buttons
        readonly List<FilterPill> _floorPills = new List<FilterPill>();
        List<FloorInfo> _curFloors = new List<FloorInfo>();
        Button _prepBtn, _panelsBtn, _fullscreenBtn;

        // Right rail tabs & views
        SegmentedTabs _rightTabs;
        Panel _tabQuests, _tabRoute, _tabDetails;

        // Right Tab 1: Quests
        SegmentedTabs _questScopeTabs;
        int _questScope; // 0 = active, 1 = selected, 2 = all
        TextBox _questSearch;
        DarkList _mapQuestsList;
        Label _questCountLbl;

        // Right Tab 2: Route
        BannerAlert _routeWarningBanner;
        ComboBox _extractCombo;
        Label _extractCondLbl;
        DarkList _questRouteList;
        Label _unmappedHeader;
        DarkList _unmappedList;
        Button _btnCompleteStop, _btnMoveUp, _btnMoveDown, _btnRemoveStop, _btnCycleAlt;
        bool _questRouteActive;
        string _routeQuestId = "";
        List<QuestRouteStop> _manualRouteStops = new List<QuestRouteStop>();
        List<UnmappedObjective> _unmappedObjectives = new List<UnmappedObjective>();

        // Right Tab 3: Point Details
        Panel _detailsScroll;
        Label _detBadge, _detTitle, _detSubtitle, _detWhere, _detReq, _detMeta;
        Button _detCompleteBtn, _detSetExitBtn, _detRouteBtn, _detOpenQuestBtn, _detCenterBtn, _detBackRouteBtn;
        PointPhotoPanel _photoPanel;
        MapSelection _currentSelection;

        // Screenshot tracking
        ScreenshotTracker _screenshotTracker;
        string _screenshotFolder = ScreenshotTracker.DefaultFolder();
        bool _trackingScreenshots;
        string _lastScreenshotName = "";
        DateTime _lastScreenshotTime = DateTime.MinValue;
        string _suggestedSwitchMap = "";

        public MapPage(MainForm host) : base(host)
        {
            if (!string.IsNullOrEmpty(Host.Cfg.ScreenshotFolder)) _screenshotFolder = Host.Cfg.ScreenshotFolder;
            _questScope = Host.Cfg.QuestScope;
            Padding = new Padding(0);
            _data = host.Data.Maps;

            _rootLayout = new TableLayoutPanel();
            _rootLayout.Dock = DockStyle.Fill;
            _rootLayout.ColumnCount = 3;
            _rootLayout.RowCount = 1;
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218f));
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 336f));
            _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(_rootLayout);

            BuildLeftRail();
            BuildCenterArea();
            BuildRightRail();

            if (_data.Maps.Count > 0)
            {
                string start = Host.Cfg.LastMap;
                if (_data.GetMap(start) == null) start = _data.Maps[0].Key;
                ShowMap(start);
            }
            if (Host.Cfg.ScreenshotTracking && Directory.Exists(_screenshotFolder))
                SetScreenshotTracking(true);
            else
                UpdateTrackingStatusUi();
        }

        void BuildLeftRail()
        {
            _leftRail = new Panel();
            _leftRail.Dock = DockStyle.Fill;
            _leftRail.BackColor = Theme.Current.Panel;
            _leftRail.Padding = new Padding(10, 10, 8, 10);
            _rootLayout.Controls.Add(_leftRail, 0, 0);

            // Search box at top
            Label searchCap = Ui.Label("ПОИСК ТОЧЕК (Ctrl+F)", 7.8f, Theme.Current.Muted, true);
            searchCap.Dock = DockStyle.Top;
            searchCap.Height = 18;
            _pointSearch = Ui.SearchBox(194);
            _pointSearch.Dock = DockStyle.Top;
            _pointSearch.TextChanged += delegate { UpdatePointSearch(); };

            _pointSearchResults = Ui.List();
            _pointSearchResults.Dock = DockStyle.Fill;
            _pointSearchResults.RowHeight = 46;
            _pointSearchResults.ImageWidth = 0;
            _pointSearchResults.ImageHeight = 0;
            _pointSearchResults.Visible = false;
            _pointSearchResults.EmptyText = "Точки не найдены";
            _pointSearchResults.ItemActivated += delegate { ActivateSearchEntry(); };
            _pointSearchResults.SelectionChanged += delegate { };

            // Tracking footer at bottom
            Panel trackBox = new Panel();
            trackBox.Dock = DockStyle.Bottom;
            trackBox.Height = 148;
            trackBox.BackColor = Theme.Current.PanelAlt;
            trackBox.Padding = new Padding(8, 7, 8, 6);

            _trackStatusLbl = Ui.Label("○ Снимки: выкл", 8.2f, Theme.Current.Muted, true);
            _trackStatusLbl.Location = new Point(8, 7);
            _trackStatusLbl.AutoSize = false;
            _trackStatusLbl.Width = 182;
            _trackStatusLbl.Height = 18;
            trackBox.Controls.Add(_trackStatusLbl);

            _trackLastLbl = Ui.Label("Нет полученных снимков", 7.8f, Theme.Current.Muted, false);
            _trackLastLbl.Location = new Point(8, 26);
            _trackLastLbl.AutoSize = false;
            _trackLastLbl.Width = 182;
            _trackLastLbl.Height = 16;
            trackBox.Controls.Add(_trackLastLbl);

            _trackCoordLbl = Ui.Label("ПКМ — точка вручную", 7.8f, Theme.Current.Text, false);
            _trackCoordLbl.Location = new Point(8, 43);
            _trackCoordLbl.AutoSize = false;
            _trackCoordLbl.Width = 182;
            _trackCoordLbl.Height = 16;
            trackBox.Controls.Add(_trackCoordLbl);

            _centerPlayerBtn = Ui.AccentButton("Моё положение (C)", 182);
            _centerPlayerBtn.Height = 26;
            _centerPlayerBtn.Location = new Point(8, 65);
            _centerPlayerBtn.Click += delegate { CenterOnPlayer(); };
            trackBox.Controls.Add(_centerPlayerBtn);

            Button pickShot = Ui.Button("Выбрать снимок…", 182);
            pickShot.Height = 24;
            pickShot.Location = new Point(8, 94);
            pickShot.Click += delegate { PickManualScreenshot(); };
            trackBox.Controls.Add(pickShot);

            _trackToggleBtn = Ui.Button("Снимки: вкл", 118);
            _trackToggleBtn.Height = 24;
            _trackToggleBtn.Location = new Point(8, 121);
            _trackToggleBtn.Click += delegate
            {
                SetScreenshotTracking(!_trackingScreenshots);
                Host.Cfg.ScreenshotTracking = _trackingScreenshots;
                Host.Cfg.Save();
            };
            trackBox.Controls.Add(_trackToggleBtn);

            Button folderBtn = Ui.Button("Папка", 60);
            folderBtn.Height = 24;
            folderBtn.Location = new Point(130, 121);
            folderBtn.Click += delegate { ChooseScreenshotFolder(); };
            trackBox.Controls.Add(folderBtn);

            // Scrollable middle: Maps + Filters
            Panel midScroll = new Panel();
            midScroll.Dock = DockStyle.Fill;
            midScroll.AutoScroll = true;
            midScroll.BackColor = Theme.Current.Panel;
            Ui.ApplyDarkScrollbars(midScroll);

            _filterFlow = new FlowLayoutPanel();
            _filterFlow.Dock = DockStyle.Top;
            _filterFlow.AutoSize = true;
            _filterFlow.WrapContents = true;
            _filterFlow.Padding = new Padding(0, 4, 0, 6);
            _filterFlow.BackColor = Theme.Current.Panel;

            _pPmc = new FilterPill("ЧВК", Host.Cfg.ShowPmc, Palette.PmcGreen);
            _pScav = new FilterPill("Дикие", Host.Cfg.ShowScav, Palette.ScavAmber);
            _pShared = new FilterPill("Совм.", Host.Cfg.ShowShared, Palette.SharedCyan);
            _pTransit = new FilterPill("Переходы", Host.Cfg.ShowTransitions, Palette.TransitSky);
            _pQuest = new FilterPill("Цели", Host.Cfg.ShowZones, Palette.QuestGold);
            _pKeys = new FilterPill("Ключи", Host.Cfg.ShowKeys, Palette.KeyViolet);
            _pBoss = new FilterPill("Боссы", Host.Cfg.ShowBosses, Palette.BossCrimson);
            _pHazard = new FilterPill("Опасности", Host.Cfg.ShowHazards, Palette.HazardRed);
            _pPlace = new FilterPill("Места", Host.Cfg.ShowPlaces, Theme.Current.Muted);
            _pTop = new FilterPill("Поверх окон", Host.Cfg.TopMost, Theme.Current.Accent);
            FilterPill[] pills = { _pPmc, _pScav, _pShared, _pTransit, _pQuest, _pKeys, _pBoss, _pHazard, _pPlace, _pTop };
            for (int i = 0; i < pills.Length; i++)
            {
                _filterFlow.Controls.Add(pills[i]);
                if (pills[i] != _pTop) pills[i].Changed += delegate { ApplyFilters(); };
            }
            Button legend = Ui.Button("Обозначения карты", 176);
            legend.Margin = new Padding(0, 8, 0, 4);
            legend.Click += delegate { using (MapLegendForm window = new MapLegendForm(_view)) window.ShowDialog(Host); };
            _filterFlow.Controls.Add(legend);
            _pTop.Changed += delegate
            {
                Host.TopMost = _pTop.Checked;
                Host.Cfg.TopMost = _pTop.Checked;
                Host.Cfg.Save();
            };

            Label filtersCap = Ui.Label("СЛОИ КАРТЫ", 7.8f, Theme.Current.Muted, true);
            filtersCap.Dock = DockStyle.Top;
            filtersCap.Height = 20;
            filtersCap.Padding = new Padding(0, 4, 0, 0);

            _mapListFlow = new FlowLayoutPanel();
            _mapListFlow.Dock = DockStyle.Top;
            _mapListFlow.AutoSize = true;
            _mapListFlow.FlowDirection = FlowDirection.TopDown;
            _mapListFlow.WrapContents = false;
            _mapListFlow.Padding = new Padding(0, 2, 0, 4);
            _mapListFlow.BackColor = Theme.Current.Panel;

            foreach (MapInfo mi in _data.Maps)
            {
                MapTab tab = new MapTab();
                tab.Width = 186;
                tab.Height = 29;
                tab.MapKey = mi.Key;
                tab.MapTitle = _data.Title(mi.Key);
                string key = mi.Key;
                tab.Click += delegate { ShowMap(key); };
                _mapListFlow.Controls.Add(tab);
                _mapTabs.Add(tab);
            }

            Label mapsCap = Ui.Label("ЛОКАЦИИ", 7.8f, Theme.Current.Muted, true);
            mapsCap.Dock = DockStyle.Top;
            mapsCap.Height = 20;
            mapsCap.Padding = new Padding(0, 6, 0, 0);

            midScroll.Controls.Add(_filterFlow);
            midScroll.Controls.Add(filtersCap);
            midScroll.Controls.Add(_mapListFlow);
            midScroll.Controls.Add(mapsCap);

            _leftRail.Controls.Add(midScroll);
            _leftRail.Controls.Add(_pointSearchResults);
            _leftRail.Controls.Add(trackBox);
            _leftRail.Controls.Add(_pointSearch);
            _leftRail.Controls.Add(searchCap);
            midScroll.BringToFront();
        }

        void BuildCenterArea()
        {
            _centerArea = new Panel();
            _centerArea.Dock = DockStyle.Fill;
            _centerArea.BackColor = Theme.Current.Bg;
            _centerArea.Padding = new Padding(6, 6, 6, 6);
            _rootLayout.Controls.Add(_centerArea, 1, 0);

            // Top bar (2 compact rows: Title+Zoom on Row 1, Floor pills on Row 2)
            _topBar = new Panel();
            _topBar.Dock = DockStyle.Top;
            _topBar.Height = 68;
            _topBar.BackColor = Theme.Current.Panel;
            _topBar.Padding = new Padding(8, 5, 8, 4);
            _centerArea.Controls.Add(_topBar);

            _topRow1 = new Panel();
            _topRow1.Dock = DockStyle.Top;
            _topRow1.Height = 31;
            _topRow1.BackColor = Color.Transparent;
            _topBar.Controls.Add(_topRow1);

            _mapTitleTop = Ui.Label("", 10.5f, Theme.Current.Text, true);
            _mapTitleTop.Dock = DockStyle.Left;
            _mapTitleTop.AutoSize = false;
            _mapTitleTop.Width = 170;
            _mapTitleTop.TextAlign = ContentAlignment.MiddleLeft;
            _topRow1.Controls.Add(_mapTitleTop);

            _zoomFlow = new FlowLayoutPanel();
            _zoomFlow.Dock = DockStyle.Right;
            _zoomFlow.AutoSize = true;
            _zoomFlow.WrapContents = false;
            _zoomFlow.BackColor = Color.Transparent;

            Button zout = Ui.Button("−", 26); zout.Height = 26; zout.Margin = new Padding(0, 2, 3, 0);
            zout.Click += delegate { _view.ZoomBy(1f / 1.25f, new Point(_view.Width / 2, _view.Height / 2)); };
            Button zin = Ui.Button("+", 26); zin.Height = 26; zin.Margin = new Padding(0, 2, 3, 0);
            zin.Click += delegate { _view.ZoomBy(1.25f, new Point(_view.Width / 2, _view.Height / 2)); };
            Button fit = Ui.Button("Вписать", 68); fit.Height = 26; fit.Margin = new Padding(0, 2, 4, 0);
            fit.Click += delegate { _view.Fit(); };
            Button me = Ui.Button("Позиция", 68); me.Height = 26; me.Margin = new Padding(0, 2, 4, 0);
            me.Click += delegate { CenterOnPlayer(); };

            _prepBtn = Ui.Button("Подготовка →", 104);
            _prepBtn.Height = 26;
            _prepBtn.Margin = new Padding(0, 2, 4, 0);
            _prepBtn.Click += delegate { Host.OpenPrep(_mapKey); };

            _panelsBtn = Ui.Button("Панели", 64);
            _panelsBtn.Height = 26;
            _panelsBtn.Margin = new Padding(0, 2, 4, 0);
            _panelsBtn.Click += delegate { ToggleSidePanels(); };

            _fullscreenBtn = Ui.Button("⛶", 28);
            _fullscreenBtn.Height = 26;
            _fullscreenBtn.Margin = new Padding(0, 2, 0, 0);
            _fullscreenBtn.Click += delegate { Host.SetMapFullscreen(!Host.IsMapFullscreen); };

            _zoomFlow.Controls.Add(zout);
            _zoomFlow.Controls.Add(zin);
            _zoomFlow.Controls.Add(fit);
            _zoomFlow.Controls.Add(me);
            _zoomFlow.Controls.Add(_prepBtn);
            _zoomFlow.Controls.Add(_panelsBtn);
            _zoomFlow.Controls.Add(_fullscreenBtn);
            _topRow1.Controls.Add(_zoomFlow);

            _floorFlow = new FlowLayoutPanel();
            _floorFlow.Dock = DockStyle.Fill;
            _floorFlow.WrapContents = true;
            _floorFlow.AutoScroll = false;
            _floorFlow.BackColor = Color.Transparent;
            _floorFlow.Padding = new Padding(0, 2, 0, 0);
            _topBar.Controls.Add(_floorFlow);
            _floorFlow.BringToFront();

            // Conditional Location Mismatch Banner
            _locationBanner = new BannerAlert();
            _locationBanner.Dock = DockStyle.Top;
            _locationBanner.Height = 36;
            _locationBanner.Kind = BannerKind.Warn;
            _locationBanner.Visible = false;
            _locationBanner.ActionClick += delegate
            {
                if (!string.IsNullOrEmpty(_suggestedSwitchMap) && _data.GetMap(_suggestedSwitchMap) != null)
                {
                    string target = _suggestedSwitchMap;
                    _locationBanner.Visible = false;
                    ShowMap(target);
                }
            };
            _centerArea.Controls.Add(_locationBanner);

            // Bottom status strip
            _bottomStrip = new Panel();
            _bottomStrip.Dock = DockStyle.Bottom;
            _bottomStrip.Height = 42;
            _bottomStrip.BackColor = Theme.Current.Panel;
            _bottomStrip.Padding = new Padding(8, 3, 8, 3);
            _centerArea.Controls.Add(_bottomStrip);

            _statusLbl = new Label();
            _statusLbl.Dock = DockStyle.Top;
            _statusLbl.Height = 18;
            _statusLbl.ForeColor = Theme.Current.Muted;
            _statusLbl.Font = UiFonts.Regular(8f);
            _statusLbl.AutoEllipsis = true;
            _bottomStrip.Controls.Add(_statusLbl);

            _hoverLbl = new Label();
            _hoverLbl.Dock = DockStyle.Right;
            _hoverLbl.Width = 280;
            _hoverLbl.ForeColor = Theme.Current.Warn;
            _hoverLbl.Font = UiFonts.Regular(8f);
            _hoverLbl.TextAlign = ContentAlignment.MiddleRight;
            _hoverLbl.AutoEllipsis = true;

            _routeSummaryLbl = new Label();
            _routeSummaryLbl.Dock = DockStyle.Fill;
            _routeSummaryLbl.ForeColor = Theme.Current.Accent;
            _routeSummaryLbl.Font = UiFonts.Regular(8.2f);
            _routeSummaryLbl.AutoEllipsis = true;

            Panel row2 = new Panel();
            row2.Dock = DockStyle.Fill;
            row2.Controls.Add(_routeSummaryLbl);
            row2.Controls.Add(_hoverLbl);
            _bottomStrip.Controls.Add(row2);
            row2.BringToFront();

            // MapView
            _view = new MapView();
            _view.Dock = DockStyle.Fill;
            _view.Hover += delegate { _hoverLbl.Text = _view.HoverText; };
            _view.PlayerChanged += delegate { OnManualPlayerPlaced(); };
            _view.PointSelected += delegate { OnMapPointSelected(_view.SelectedPoint); };
            _centerArea.Controls.Add(_view);
            _view.BringToFront();
        }

        void BuildRightRail()
        {
            _rightRail = new Panel();
            _rightRail.Dock = DockStyle.Fill;
            _rightRail.BackColor = Theme.Current.Panel;
            _rightRail.Padding = new Padding(10, 10, 10, 10);
            _rootLayout.Controls.Add(_rightRail, 2, 0);

            _rightTabs = new SegmentedTabs();
            _rightTabs.Dock = DockStyle.Top;
            _rightTabs.Height = 36;
            _rightTabs.SetTabs(
                new TabItem { Key = "quests", Title = "Квесты" },
                new TabItem { Key = "route", Title = "Маршрут" },
                new TabItem { Key = "details", Title = "Детали" }
            );
            _rightTabs.SelectedChanged += delegate { SwitchRightTab(_rightTabs.SelectedKey); };
            _rightRail.Controls.Add(_rightTabs);

            Panel tabHost = new Panel();
            tabHost.Dock = DockStyle.Fill;
            tabHost.Padding = new Padding(0, 8, 0, 0);
            _rightRail.Controls.Add(tabHost);
            tabHost.BringToFront();

            BuildRightQuestsTab(tabHost);
            BuildRightRouteTab(tabHost);
            BuildRightDetailsTab(tabHost);
            SwitchRightTab("quests");
        }

        void BuildRightQuestsTab(Panel host)
        {
            _tabQuests = new Panel();
            _tabQuests.Dock = DockStyle.Fill;
            host.Controls.Add(_tabQuests);

            _questScopeTabs = new SegmentedTabs();
            _questScopeTabs.Dock = DockStyle.Top;
            _questScopeTabs.Height = 32;
            _questScopeTabs.SetTabs(
                new TabItem { Key = "0", Title = "Активные" },
                new TabItem { Key = "1", Title = "Выбранные" },
                new TabItem { Key = "2", Title = "Все" }
            );
            _questScopeTabs.SelectKey(_questScope.ToString(CultureInfo.InvariantCulture));
            _questScopeTabs.SelectedChanged += delegate
            {
                int sc;
                if (int.TryParse(_questScopeTabs.SelectedKey, out sc))
                {
                    _questScope = sc;
                    Host.Cfg.QuestScope = sc;
                    Host.Cfg.OnlyMyQuests = (sc == 0);
                    Host.Cfg.Save();
                    RefreshMapObjectiveMarkers();
                    RebuildMapQuests();
                }
            };

            _questSearch = Ui.SearchBox(300);
            _questSearch.Dock = DockStyle.Top;
            _questSearch.TextChanged += delegate { RebuildMapQuests(); };

            _questCountLbl = Ui.Label("Активные задания", 8f, Theme.Current.Muted, false);
            _questCountLbl.Dock = DockStyle.Top;
            _questCountLbl.Height = 20;

            Panel actions = new Panel();
            actions.Dock = DockStyle.Bottom;
            actions.Height = 76;
            actions.Padding = new Padding(0, 6, 0, 0);

            Button btnRouteSel = Ui.AccentButton("Маршрут: выбранные", 152);
            btnRouteSel.Height = 32;
            btnRouteSel.Location = new Point(0, 6);
            btnRouteSel.Click += delegate { _routeQuestId = ""; BuildQuestRoute(true, true); };

            Button btnRouteAll = Ui.Button("Все активные", 152);
            btnRouteAll.Height = 32;
            btnRouteAll.Location = new Point(160, 6);
            btnRouteAll.Click += delegate { _routeQuestId = ""; BuildQuestRoute(true, false); };

            Button btnRouteOne = Ui.Button("Маршрут: только этот квест", 312);
            btnRouteOne.Height = 30;
            btnRouteOne.Location = new Point(0, 43);
            btnRouteOne.Click += delegate
            {
                Quest q = _mapQuestsList.SelectedTag as Quest;
                if (q == null) { MessageBox.Show("Выберите задание в списке.", "Маршрут"); return; }
                _routeQuestId = q.Id;
                BuildQuestRoute(true, false);
            };
            actions.Controls.Add(btnRouteSel);
            actions.Controls.Add(btnRouteAll);
            actions.Controls.Add(btnRouteOne);

            _mapQuestsList = Ui.List();
            _mapQuestsList.Dock = DockStyle.Fill;
            _mapQuestsList.RowHeight = 62;
            _mapQuestsList.ImageWidth = 0;
            _mapQuestsList.ImageHeight = 0;
            _mapQuestsList.EmptyText = "Нет заданий для этой карты";
            _mapQuestsList.SelectionChanged += delegate { FocusSelectedQuestFromList(); };
            _mapQuestsList.ItemActivated += delegate
            {
                Quest q = _mapQuestsList.SelectedTag as Quest;
                if (q == null) return;
                // Double-click toggles custom selection for multi-quest routing
                if (Host.St.SelectedRouteQuests.Contains(q.Id)) Host.St.SelectedRouteQuests.Remove(q.Id);
                else Host.St.SelectedRouteQuests.Add(q.Id);
                Host.St.Save();
                RebuildMapQuests();
                if (_questScope == 1) RefreshMapObjectiveMarkers();
            };

            _tabQuests.Controls.Add(_mapQuestsList);
            _tabQuests.Controls.Add(actions);
            _tabQuests.Controls.Add(_questCountLbl);
            _tabQuests.Controls.Add(_questSearch);
            _tabQuests.Controls.Add(_questScopeTabs);
            _mapQuestsList.BringToFront();
        }

        void BuildRightRouteTab(Panel host)
        {
            _tabRoute = new Panel();
            _tabRoute.Dock = DockStyle.Fill;
            host.Controls.Add(_tabRoute);

            _routeWarningBanner = new BannerAlert();
            _routeWarningBanner.Dock = DockStyle.Top;
            _routeWarningBanner.Height = 42;
            _routeWarningBanner.Kind = BannerKind.Info;
            _routeWarningBanner.Message = "Оценка по прямой / обходу мин и рек. Учитывайте стены и закрытые двери.";

            Panel exBox = new Panel();
            exBox.Dock = DockStyle.Top;
            exBox.Height = 56;
            exBox.Padding = new Padding(0, 6, 0, 2);
            Label exCap = Ui.Label("Выход в конце маршрута:", 8f, Theme.Current.Muted, false);
            exCap.Dock = DockStyle.Top;
            exCap.Height = 16;
            _extractCombo = Ui.Combo(312);
            _extractCombo.Dock = DockStyle.Top;
            _extractCombo.SelectedIndexChanged += delegate
            {
                if (_suppressEvents) return;
                SyncExtractSelectionToPrep();
                if (_questRouteActive) RecalculateManualRoutePaths();
                else ApplyExtractDistanceOnly();
            };
            _extractCondLbl = Ui.Label("", 7.8f, Theme.Current.Warn, false);
            _extractCondLbl.Dock = DockStyle.Top;
            _extractCondLbl.Height = 16;
            _extractCondLbl.AutoEllipsis = true;
            exBox.Controls.Add(_extractCondLbl);
            exBox.Controls.Add(_extractCombo);
            exBox.Controls.Add(exCap);

            Panel stopActions = new Panel();
            stopActions.Dock = DockStyle.Bottom;
            stopActions.Height = 68;
            stopActions.Padding = new Padding(0, 6, 0, 0);

            _btnCompleteStop = Ui.AccentButton("✓ Выполнено", 118);
            _btnCompleteStop.Height = 28;
            _btnCompleteStop.Location = new Point(0, 4);
            _btnCompleteStop.Click += delegate { CompleteSelectedStop(); };

            _btnMoveUp = Ui.Button("▲", 32); _btnMoveUp.Height = 28; _btnMoveUp.Location = new Point(124, 4);
            _btnMoveUp.Click += delegate { MoveSelectedStop(-1); };
            _btnMoveDown = Ui.Button("▼", 32); _btnMoveDown.Height = 28; _btnMoveDown.Location = new Point(160, 4);
            _btnMoveDown.Click += delegate { MoveSelectedStop(1); };
            _btnRemoveStop = Ui.Button("✕ Убрать", 82); _btnRemoveStop.Height = 28; _btnRemoveStop.Location = new Point(196, 4);
            _btnRemoveStop.Click += delegate { RemoveSelectedStop(); };

            _btnCycleAlt = Ui.Button("Альт. точка ↻", 120);
            _btnCycleAlt.Height = 26;
            _btnCycleAlt.Location = new Point(0, 38);
            _btnCycleAlt.Visible = false;
            _btnCycleAlt.Click += delegate { CycleSelectedAlternative(); };

            Button btnOpt = Ui.Button("↻ Оптимиз.", 96); btnOpt.Height = 26; btnOpt.Location = new Point(126, 38);
            btnOpt.Click += delegate { BuildQuestRoute(true, _questScope == 1); };
            Button btnClear = Ui.Button("Сбросить", 84); btnClear.Height = 26; btnClear.Location = new Point(226, 38);
            btnClear.Click += delegate { ClearQuestRoute(); };

            stopActions.Controls.Add(_btnCompleteStop);
            stopActions.Controls.Add(_btnMoveUp);
            stopActions.Controls.Add(_btnMoveDown);
            stopActions.Controls.Add(_btnRemoveStop);
            stopActions.Controls.Add(_btnCycleAlt);
            stopActions.Controls.Add(btnOpt);
            stopActions.Controls.Add(btnClear);

            Panel unmappedBox = new Panel();
            unmappedBox.Dock = DockStyle.Bottom;
            unmappedBox.Height = 138;
            unmappedBox.Padding = new Padding(0, 6, 0, 0);

            _unmappedHeader = Ui.Label("БЕЗ КООРДИНАТ НА КАРТЕ (0)", 7.8f, Theme.Current.Warn, true);
            _unmappedHeader.Dock = DockStyle.Top;
            _unmappedHeader.Height = 18;

            _unmappedList = Ui.List();
            _unmappedList.Dock = DockStyle.Fill;
            _unmappedList.RowHeight = 44;
            _unmappedList.ImageWidth = 0;
            _unmappedList.ImageHeight = 0;
            _unmappedList.AutoSelectFirst = false;
            _unmappedList.EmptyText = "Все цели маршрута имеют точки";
            _unmappedList.ItemActivated += delegate
            {
                UnmappedObjective u = _unmappedList.SelectedTag as UnmappedObjective;
                if (u != null && u.Quest != null) Host.OpenQuest(u.Quest.Id);
            };
            unmappedBox.Controls.Add(_unmappedList);
            unmappedBox.Controls.Add(_unmappedHeader);

            _questRouteList = Ui.List();
            _questRouteList.Dock = DockStyle.Fill;
            _questRouteList.RowHeight = 66;
            _questRouteList.ImageWidth = 0;
            _questRouteList.ImageHeight = 0;
            _questRouteList.EmptyText = "Маршрут не построен.\nНажмите «Маршрут» на вкладке «Квесты»\nи поставьте вашу позицию (ПКМ).";
            _questRouteList.SelectionChanged += delegate { OnRouteStopSelected(); };
            _questRouteList.ItemActivated += delegate
            {
                QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
                if (stop != null)
                {
                    OpenStopDetails(stop);
                    SwitchRightTab("details");
                }
            };

            _tabRoute.Controls.Add(_questRouteList);
            _tabRoute.Controls.Add(stopActions);
            _tabRoute.Controls.Add(unmappedBox);
            _tabRoute.Controls.Add(exBox);
            _tabRoute.Controls.Add(_routeWarningBanner);
            _questRouteList.BringToFront();
        }

        void BuildRightDetailsTab(Panel host)
        {
            _tabDetails = new Panel();
            _tabDetails.Dock = DockStyle.Fill;
            host.Controls.Add(_tabDetails);

            _detailsScroll = new Panel();
            _detailsScroll.Dock = DockStyle.Fill;
            _detailsScroll.AutoScroll = true;
            _detailsScroll.BackColor = Theme.Current.Panel;
            Ui.ApplyDarkScrollbars(_detailsScroll);
            _tabDetails.Controls.Add(_detailsScroll);

            int y = 0;
            _detBackRouteBtn = Ui.Button("← К маршруту", 120);
            _detBackRouteBtn.Height = 26;
            _detBackRouteBtn.Location = new Point(0, y);
            _detBackRouteBtn.Visible = false;
            _detBackRouteBtn.Click += delegate { SwitchRightTab("route"); };
            _detailsScroll.Controls.Add(_detBackRouteBtn);

            _detBadge = Ui.Label("ВЫБЕРИТЕ МЕТКУ НА КАРТЕ", 8f, Theme.Current.Accent, true);
            _detBadge.Location = new Point(0, 32);
            _detBadge.AutoSize = false;
            _detBadge.Width = 304;
            _detBadge.Height = 18;
            _detailsScroll.Controls.Add(_detBadge);

            _detTitle = Ui.Label("Нажмите на любой объект карты", 12f, Theme.Current.Text, true);
            _detTitle.Location = new Point(0, 52);
            _detTitle.AutoSize = false;
            _detTitle.Width = 304;
            _detTitle.Height = 42;
            _detailsScroll.Controls.Add(_detTitle);

            _detSubtitle = Ui.Label("Здесь появятся точные действия, ключи, этаж и фотографии места из Wiki.", 8.8f, Theme.Current.Muted, false);
            _detSubtitle.Location = new Point(0, 96);
            _detSubtitle.AutoSize = false;
            _detSubtitle.Width = 304;
            _detSubtitle.Height = 52;
            _detailsScroll.Controls.Add(_detSubtitle);

            _detWhere = Ui.Label("", 8.4f, Theme.Current.Text, false);
            _detWhere.Location = new Point(0, 152);
            _detWhere.AutoSize = false;
            _detWhere.Width = 304;
            _detWhere.Height = 38;
            _detailsScroll.Controls.Add(_detWhere);

            _detReq = Ui.Label("", 8.4f, Theme.Current.Warn, false);
            _detReq.Location = new Point(0, 192);
            _detReq.AutoSize = false;
            _detReq.Width = 304;
            _detReq.Height = 40;
            _detailsScroll.Controls.Add(_detReq);

            _detMeta = Ui.Label("", 8f, Theme.Current.Muted, false);
            _detMeta.Location = new Point(0, 234);
            _detMeta.AutoSize = false;
            _detMeta.Width = 304;
            _detMeta.Height = 20;
            _detailsScroll.Controls.Add(_detMeta);

            // Action buttons
            _detCompleteBtn = Ui.AccentButton("✓ Цель выполнена", 148);
            _detCompleteBtn.Height = 30;
            _detCompleteBtn.Location = new Point(0, 258);
            _detCompleteBtn.Visible = false;
            _detCompleteBtn.Click += delegate { CompleteSelectedDetailPoint(); };
            _detailsScroll.Controls.Add(_detCompleteBtn);

            _detSetExitBtn = Ui.AccentButton("Выбрать выходом", 148);
            _detSetExitBtn.Height = 30;
            _detSetExitBtn.Location = new Point(0, 258);
            _detSetExitBtn.Visible = false;
            _detSetExitBtn.Click += delegate { SetSelectedExtractAsTarget(); };
            _detailsScroll.Controls.Add(_detSetExitBtn);

            _detRouteBtn = Ui.Button("Маршрут к цели", 148);
            _detRouteBtn.Height = 30;
            _detRouteBtn.Location = new Point(156, 258);
            _detRouteBtn.Visible = false;
            _detRouteBtn.Click += delegate
            {
                if (_currentSelection != null && _currentSelection.ObjectiveMarker != null && _currentSelection.ObjectiveMarker.Quest != null)
                {
                    _routeQuestId = _currentSelection.ObjectiveMarker.Quest.Id;
                    BuildQuestRoute(true, false);
                }
            };
            _detailsScroll.Controls.Add(_detRouteBtn);

            _detOpenQuestBtn = Ui.Button("Открыть квест ↗", 148);
            _detOpenQuestBtn.Height = 28;
            _detOpenQuestBtn.Location = new Point(0, 294);
            _detOpenQuestBtn.Visible = false;
            _detOpenQuestBtn.Click += delegate
            {
                string qid = SelectedQuestId();
                if (!string.IsNullOrEmpty(qid)) Host.OpenQuest(qid);
            };
            _detailsScroll.Controls.Add(_detOpenQuestBtn);

            _detCenterBtn = Ui.Button("Центрировать", 148);
            _detCenterBtn.Height = 28;
            _detCenterBtn.Location = new Point(156, 294);
            _detCenterBtn.Visible = false;
            _detCenterBtn.Click += delegate
            {
                if (_currentSelection != null) _view.FocusWorldPoint(_currentSelection.WorldPoint, 1.1f);
            };
            _detailsScroll.Controls.Add(_detCenterBtn);

            _photoPanel = new PointPhotoPanel();
            _photoPanel.Location = new Point(0, 330);
            _photoPanel.Width = 306;
            _detailsScroll.Controls.Add(_photoPanel);
        }

        void SwitchRightTab(string key)
        {
            _rightTabs.SelectKey(key);
            _tabQuests.Visible = key == "quests";
            _tabRoute.Visible = key == "route";
            _tabDetails.Visible = key == "details";
        }

        public void SelectMap(string key)
        {
            if (_data.GetMap(key) != null) ShowMap(key);
        }

        public void FocusObjective(string mapKey, string questId, string objectiveId)
        {
            if (!string.IsNullOrEmpty(mapKey) && _data.GetMap(mapKey) != null &&
                !string.Equals(_mapKey, mapKey, StringComparison.OrdinalIgnoreCase))
            {
                ShowMap(mapKey);
            }
            Quest q = Host.Data.FindQuest(questId);
            if (q == null) return;
            _pQuest.Checked = true;
            _pQuest.Invalidate();
            ApplyFilters();

            // Find matching objective marker
            MapObjectiveMarker target = null;
            for (int i = 0; i < _view.ObjectiveMarkers.Count; i++)
            {
                MapObjectiveMarker om = _view.ObjectiveMarkers[i];
                if (string.Equals(om.Quest.Id, questId, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(objectiveId) || string.Equals(om.Objective.Id, objectiveId, StringComparison.OrdinalIgnoreCase)))
                {
                    target = om;
                    break;
                }
            }
            if (target != null)
            {
                string targetFloor, lbl;
                targetFloor = _data.ResolveFloorViewId(_mapKey, target.Location.X, target.Location.Y, target.Location.Z, out lbl);
                if (!string.IsNullOrEmpty(targetFloor) && targetFloor != "g" && HasFloor(targetFloor))
                    ShowFloor(targetFloor);
                _view.FocusedQuestName = q.Name;
                _view.FocusedObjectiveId = target.Objective.Id;
                _view.FocusWorldPoint(new PointF(target.Location.X, target.Location.Z), 1.15f);
                MapSelection sel = new MapSelection
                {
                    Category = MapPointCategory.Objective,
                    Title = q.Name,
                    Subtitle = target.Objective.Text,
                    FloorLabel = target.FloorLabel,
                    WorldPoint = new PointF(target.Location.X, target.Location.Z),
                    ElevationY = target.Location.Y,
                    ObjectiveMarker = target
                };
                _view.SelectedPoint = sel;
                OnMapPointSelected(sel);
            }
            else
            {
                _view.FocusQuestZone(q.Name);
            }
        }

        bool HasFloor(string viewId)
        {
            for (int i = 0; i < _curFloors.Count; i++)
                if (string.Equals(_curFloors[i].ViewId, viewId, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void ShowMap(string key)
        {
            MapInfo mi = _data.GetMap(key);
            if (mi == null) return;
            bool enteringMap = !string.Equals(_mapKey, key, StringComparison.OrdinalIgnoreCase);
            if (enteringMap && _questRouteActive) ClearQuestRoute();
            _mapKey = key;
            _suggestedSwitchMap = "";
            if (_locationBanner != null) _locationBanner.Visible = false;
            if (_view != null)
            {
                _view.CurrentMapKey = key;
                _view.FocusedQuestName = "";
                _view.FocusedObjectiveId = "";
                _view.SelectedPoint = null;
            }
            Host.Cfg.LastMap = key;

            _curFloors = _data.FloorsFor(key);
            string detailedMap = key + "__sat.png";
            bool satelliteAvailable = File.Exists(Path.Combine(Host.Data.DataDir, detailedMap));
            if (satelliteAvailable)
                _curFloors.Insert(0, new FloorInfo { MapKey = key, ViewId = "sat", Png = detailedMap, Label = key == "lab" ? "1 этаж" : "Подробная" });
            RebuildFloorPills();
            RefreshMapObjectiveMarkers();
            RebuildMapQuests();

            string floor = satelliteAvailable && enteringMap ? "sat" : Host.Cfg.LastFloor;
            if (!HasFloor(floor) && _curFloors.Count > 0) floor = _curFloors[0].ViewId;
            ShowFloor(floor);

            UpdateMapTabBadges();
        }

        void UpdateMapTabBadges()
        {
            Dictionary<string, int> activeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (!QuestAvailabilityEngine.SupportsMode(q, Host.Cfg.ActiveProfile)) continue;
                if (!Host.St.IsQuestActiveOrReady(q.Id)) continue;
                int v;
                activeCounts.TryGetValue(q.MapKey, out v);
                activeCounts[q.MapKey] = v + 1;
            }
            for (int i = 0; i < _mapTabs.Count; i++)
            {
                string mk = _mapTabs[i].MapKey;
                int c;
                activeCounts.TryGetValue(mk, out c);
                string baseTitle = _data.Title(mk);
                _mapTabs[i].MapTitle = c > 0 ? baseTitle + " (" + c + ")" : baseTitle;
                _mapTabs[i].Selected = string.Equals(mk, _mapKey, StringComparison.OrdinalIgnoreCase);
                _mapTabs[i].Invalidate();
            }
        }

        void RebuildFloorPills()
        {
            PageKit.Clear(_floorFlow);
            _floorPills.Clear();
            if (_mapTitleTop != null) _mapTitleTop.Text = _data.Title(_mapKey);

            for (int i = 0; i < _curFloors.Count; i++)
            {
                FloorInfo fi = _curFloors[i];
                FilterPill pill = new FilterPill(fi.Label, false, Theme.Current.Accent);
                pill.Height = 24;
                pill.Margin = new Padding(0, 1, 4, 0);
                string id = fi.ViewId;
                pill.Tag = id;
                pill.Changed += delegate { ShowFloor(id); };
                _floorFlow.Controls.Add(pill);
                _floorPills.Add(pill);
            }
        }

        void ShowFloor(string viewId)
        {
            MapInfo mi = _data.GetMap(_mapKey);
            if (mi == null) return;

            string png = _mapKey + ".png";
            FloorInfo fi = null;
            for (int i = 0; i < _curFloors.Count; i++)
                if (string.Equals(_curFloors[i].ViewId, viewId, StringComparison.OrdinalIgnoreCase)) { fi = _curFloors[i]; png = fi.Png; break; }
            if (_curFloors.Count > 0 && fi == null) return;

            _floorId = fi != null ? fi.ViewId : "";
            Host.Cfg.LastFloor = _floorId;
            if (_view != null) _view.CurrentFloorId = _floorId;

            for (int i = 0; i < _floorPills.Count; i++)
            {
                _floorPills[i].Checked = string.Equals((string)_floorPills[i].Tag, _floorId, StringComparison.OrdinalIgnoreCase);
                _floorPills[i].Invalidate();
            }

            Image img = LoadImage(png);
            if (img == null)
            {
                _view.SetImage(null);
                _view.Proj = null;
                _statusLbl.Text = "Нет файла карты: data\\" + png;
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
            List<MapTransit> tr = new List<MapTransit>();
            foreach (MapTransit t in _data.Transits)
                if (string.Equals(t.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) tr.Add(t);
            List<MapLock> lk = new List<MapLock>();
            foreach (MapLock l in _data.Locks)
                if (string.Equals(l.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) lk.Add(l);
            List<MapSwitch> sw = new List<MapSwitch>();
            foreach (MapSwitch s in _data.Switches)
                if (string.Equals(s.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) sw.Add(s);
            List<MapHazard> hz = new List<MapHazard>();
            foreach (MapHazard h in _data.Hazards)
                if (string.Equals(h.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) hz.Add(h);

            _view.Extracts = ex;
            _view.Places = pl;
            _view.Bosses = bz;
            _view.Zones = zn;
            _view.Transits = tr;
            _view.Locks = lk;
            _view.Switches = sw;
            _view.Hazards = hz;
            _view.Proj = new Projector(mi, img.Width, img.Height);
            _view.SetImage(img);
            if (sameSize && keepZoom > 0)
            {
                _view.Zoom = keepZoom;
                _view.Offset = keepOffset;
            }

            // Populate Extracts dropdown preserving current selection if possible
            _suppressEvents = true;
            _extractCombo.Items.Clear();
            _extractCombo.Items.Add("— без выбора выхода —");
            int selIdx = 0;
            string wanted = Host.Prep != null ? Host.Prep.SelectedExtract : "";
            for (int i = 0; i < ex.Count; i++)
            {
                string tag = ex[i].Faction == "scav" ? "[Дикий] " : (ex[i].Faction == "shared" ? "[Совм.] " : "[ЧВК] ");
                _extractCombo.Items.Add(tag + ex[i].Name);
                if (!string.IsNullOrEmpty(wanted) && string.Equals(ex[i].Name, wanted, StringComparison.OrdinalIgnoreCase))
                    selIdx = i + 1;
            }
            _extractCombo.SelectedIndex = selIdx;
            _suppressEvents = false;
            UpdateExtractConditionLabel();

            string fl = fi != null ? fi.Label : "";
            _statusLbl.Text = string.Format("{0}{1} · выходов {2} · ключей {3} · переходов {4} · боссов {5}",
                _data.Title(_mapKey), fl.Length > 0 ? " (" + fl + ")" : "", ex.Count, lk.Count, tr.Count, bz.Count);

            ApplyFilters();
            LoadPlayer();
            if (_questRouteActive) RecalculateManualRoutePaths();
            RefreshMiniPrep();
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
            try
            {
                using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                    img = new Bitmap(src);
            }
            catch { return null; }
            _images[png] = img;
            _imageOrder.Add(png);
            while (_imageOrder.Count > 4)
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
            _view.ShowPmc = _pPmc.Checked;
            _view.ShowScav = _pScav.Checked;
            _view.ShowShared = _pShared.Checked;
            _view.ShowTransitions = _pTransit.Checked;
            _view.ShowZones = _pQuest.Checked;
            _view.ShowKeys = _pKeys.Checked;
            _view.ShowBosses = _pBoss.Checked;
            _view.ShowHazards = _pHazard.Checked;
            _view.ShowPlaces = _pPlace.Checked;
            _view.ShowOnlyMyQuests = _questScope != 2;

            Host.Cfg.ShowPmc = _pPmc.Checked;
            Host.Cfg.ShowScav = _pScav.Checked;
            Host.Cfg.ShowShared = _pShared.Checked;
            Host.Cfg.ShowTransitions = _pTransit.Checked;
            Host.Cfg.ShowZones = _pQuest.Checked;
            Host.Cfg.ShowKeys = _pKeys.Checked;
            Host.Cfg.ShowBosses = _pBoss.Checked;
            Host.Cfg.ShowHazards = _pHazard.Checked;
            Host.Cfg.ShowPlaces = _pPlace.Checked;
            Host.Cfg.OnlyMyQuests = _questScope != 2;

            RefreshMapObjectiveMarkers();
            _view.Invalidate();
        }

        List<Quest> QuestsForScope(int scope)
        {
            List<Quest> list = new List<Quest>();
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (!QuestAvailabilityEngine.SupportsMode(q, Host.Cfg.ActiveProfile)) continue;
                bool onMap = string.Equals(q.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(q.MapKey, "any", StringComparison.OrdinalIgnoreCase);
                if (!onMap)
                {
                    for (int oi = 0; oi < q.Objectives.Count && !onMap; oi++)
                        for (int li = 0; li < q.Objectives[oi].Locations.Count; li++)
                            if (string.Equals(q.Objectives[oi].Locations[li].MapKey, _mapKey, StringComparison.OrdinalIgnoreCase))
                            { onMap = true; break; }
                }
                if (!onMap) continue;
                int st = Host.St.GetQuest(q.Id);
                if (scope == 0 && st != 1) continue;
                if (scope == 1 && !Host.St.SelectedRouteQuests.Contains(q.Id)) continue;
                list.Add(q);
            }
            return list;
        }

        void RefreshMapObjectiveMarkers()
        {
            if (_view == null) return;
            _view.ActiveQuestNames.Clear();
            _view.ActiveQuestImages.Clear();
            _view.ObjectiveMarkers.Clear();

            List<Quest> quests = QuestsForScope(_questScope);
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                _view.ActiveQuestNames.Add(q.Name);
                string img = PageKit.QuestThumb(q, Host.Data);
                if (File.Exists(img)) _view.ActiveQuestImages[q.Name] = img;

                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    int req = Math.Max(1, obj.Count);
                    if (_questScope != 2 && !string.IsNullOrEmpty(obj.Id) && Host.St.GetObjective(q.Id, obj.Id) >= req)
                        continue; // display only remaining objectives!

                    for (int li = 0; li < obj.Locations.Count; li++)
                    {
                        QuestLocationPoint lp = obj.Locations[li];
                        if (!string.Equals(lp.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) continue;
                        MapObjectiveMarker om = new MapObjectiveMarker();
                        om.Quest = q;
                        om.Objective = obj;
                        om.Location = lp;
                        string fl;
                        _data.ResolveFloorViewId(_mapKey, lp.X, lp.Y, lp.Z, out fl);
                        om.FloorLabel = fl;
                        double lmDist;
                        string lm = _data.NearestLandmark(_mapKey, lp.X, lp.Z, out lmDist);
                        om.Landmark = (!string.IsNullOrEmpty(lm) && lmDist < 250) ? (lm + " (~" + Math.Round(lmDist) + " м)") : "";
                        for (int ki = 0; ki < obj.RequiredKeyIds.Count; ki++)
                        {
                            Item kit = Host.Data.FindItem(obj.RequiredKeyIds[ki]);
                            om.RequiredKeys.Add(kit != null && !string.IsNullOrEmpty(kit.Short) ? kit.Short : (kit != null ? kit.Name : obj.RequiredKeyIds[ki]));
                        }
                        for (int ai = 0; ai < obj.ActionItemIds.Count; ai++)
                        {
                            Item ait = Host.Data.FindItem(obj.ActionItemIds[ai]);
                            if (ait != null) om.ActionItems.Add(!string.IsNullOrEmpty(ait.Short) ? ait.Short : ait.Name);
                        }
                        _view.ObjectiveMarkers.Add(om);
                    }
                }
            }
        }

        void RebuildMapQuests()
        {
            if (_mapQuestsList == null || _questCountLbl == null) return;
            string search = _questSearch == null ? "" : _questSearch.Text.Trim();
            List<Quest> quests = QuestsForScope(_questScope);
            List<Row> rows = new List<Row>();
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                if (search.Length > 0 &&
                    q.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    q.Trader.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;

                int totalObj = q.Objectives.Count;
                int doneObj = 0;
                bool hasCoords = false;
                for (int oi = 0; oi < totalObj; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    if (!string.IsNullOrEmpty(obj.Id) && Host.St.GetObjective(q.Id, obj.Id) >= Math.Max(1, obj.Count)) doneObj++;
                    for (int li = 0; li < obj.Locations.Count; li++)
                        if (string.Equals(obj.Locations[li].MapKey, _mapKey, StringComparison.OrdinalIgnoreCase)) { hasCoords = true; break; }
                }

                bool selectedForRoute = Host.St.SelectedRouteQuests.Contains(q.Id);
                Row row = new Row();
                row.Title = (selectedForRoute ? "☑ " : "☐ ") + q.Name;
                row.Subtitle = q.Trader + (totalObj > 0 ? " · " + doneObj + "/" + totalObj + " целей" : "") + (hasCoords ? "" : " · нет точек на карте");
                if (!hasCoords) { row.Badge = "Нет точек"; row.BadgeColor = Theme.Current.Warn; }
                else if (selectedForRoute) { row.Badge = "В маршруте"; row.BadgeColor = Theme.Current.Accent; }
                row.Tag = q;
                rows.Add(row);
            }
            string scopeTitle = _questScope == 0 ? "Активных" : (_questScope == 1 ? "Выбранных" : "Всего на карте");
            _questCountLbl.Text = scopeTitle + ": " + quests.Count + "  ·  двойной щелчок — выбрать для маршрута";
            _mapQuestsList.EmptyText = search.Length > 0 ? "Ничего не найдено" : "Нет заданий в выбранном фильтре";
            _mapQuestsList.SetRows(rows);
            _rightTabs.UpdateBadge("quests", quests.Count > 0 ? quests.Count.ToString(CultureInfo.InvariantCulture) : "");
        }

        void FocusSelectedQuestFromList()
        {
            Quest q = _mapQuestsList != null ? _mapQuestsList.SelectedTag as Quest : null;
            if (q == null || _view == null) return;
            _view.FocusQuestZone(q.Name);
        }

        // ------------------------------------------------------------- Unified Search

        void UpdatePointSearch()
        {
            string q = _pointSearch.Text.Trim();
            bool searching = q.Length >= 2;
            _pointSearchResults.Visible = searching;
            if (!searching) return;

            List<MapSearchEntry> hits = new List<MapSearchEntry>();
            // 1. Current map extracts, locks, transitions, switches, bosses, quests, landmarks
            CollectSearchMatches(_mapKey, q, false, hits);
            // 2. If few results on current map, include other maps
            if (hits.Count < 8)
            {
                foreach (MapInfo mi in _data.Maps)
                {
                    if (string.Equals(mi.Key, _mapKey, StringComparison.OrdinalIgnoreCase)) continue;
                    CollectSearchMatches(mi.Key, q, true, hits);
                    if (hits.Count >= 35) break;
                }
            }

            List<Row> rows = new List<Row>();
            for (int i = 0; i < hits.Count && i < 40; i++)
            {
                MapSearchEntry e = hits[i];
                Row r = new Row();
                r.Title = e.Title;
                r.Subtitle = e.Subtitle;
                r.Badge = e.Badge;
                r.BadgeColor = e.BadgeColor;
                r.Tag = e;
                rows.Add(r);
            }
            _pointSearchResults.SetRows(rows);
        }

        void CollectSearchMatches(string mk, string query, bool otherMap, List<MapSearchEntry> hits)
        {
            string mapTitle = _data.Title(mk);
            foreach (MapPoint ex in _data.Extracts)
            {
                if (!string.Equals(ex.MapKey, mk, StringComparison.OrdinalIgnoreCase)) continue;
                if (ex.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    ex.Requirement.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                MapPoint p = ex;
                hits.Add(new MapSearchEntry
                {
                    MapKey = mk, Title = p.Name,
                    Subtitle = (otherMap ? mapTitle + " · " : "") + (p.Faction == "scav" ? "Выход Диких" : "Выход ЧВК"),
                    Badge = otherMap ? mapTitle : "Выход", BadgeColor = Palette.PmcGreen,
                    WorldPoint = new PointF((float)p.X, (float)p.Z), ElevationY = (float)p.Y,
                    Selection = new MapSelection { Category = MapPointCategory.Extract, Title = p.Name, Subtitle = p.Requirement, WorldPoint = new PointF((float)p.X, (float)p.Z), ElevationY = (float)p.Y, Extract = p }
                });
            }
            foreach (MapLock lk in _data.Locks)
            {
                if (!string.Equals(lk.MapKey, mk, StringComparison.OrdinalIgnoreCase)) continue;
                if (lk.KeyName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    lk.KeyShort.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                MapLock lck = lk;
                hits.Add(new MapSearchEntry
                {
                    MapKey = mk, Title = !string.IsNullOrEmpty(lck.KeyShort) ? lck.KeyShort : lck.KeyName,
                    Subtitle = (otherMap ? mapTitle + " · " : "") + lck.KeyName,
                    Badge = "Ключ", BadgeColor = Palette.KeyViolet,
                    WorldPoint = new PointF((float)lck.X, (float)lck.Z), ElevationY = (float)lck.Y,
                    Selection = new MapSelection { Category = MapPointCategory.Lock, Title = lck.KeyName, Subtitle = lck.KeyShort, WorldPoint = new PointF((float)lck.X, (float)lck.Z), ElevationY = (float)lck.Y, Lock = lck }
                });
            }
            foreach (MapTransit tr in _data.Transits)
            {
                if (!string.Equals(tr.MapKey, mk, StringComparison.OrdinalIgnoreCase)) continue;
                if (tr.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                MapTransit t = tr;
                hits.Add(new MapSearchEntry
                {
                    MapKey = mk, Title = t.Name, Subtitle = (otherMap ? mapTitle + " · " : "") + "Переход",
                    Badge = "Переход", BadgeColor = Palette.TransitSky,
                    WorldPoint = new PointF((float)t.X, (float)t.Z), ElevationY = (float)t.Y,
                    Selection = new MapSelection { Category = MapPointCategory.Transit, Title = t.Name, Subtitle = t.Conditions, WorldPoint = new PointF((float)t.X, (float)t.Z), ElevationY = (float)t.Y, Transit = t }
                });
            }
            foreach (BossSpawn bs in _data.Bosses)
            {
                if (!string.Equals(bs.MapKey, mk, StringComparison.OrdinalIgnoreCase)) continue;
                if (bs.Names.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                BossSpawn b = bs;
                hits.Add(new MapSearchEntry
                {
                    MapKey = mk, Title = b.Names, Subtitle = (otherMap ? mapTitle + " · " : "") + "Босс",
                    Badge = "Босс", BadgeColor = Palette.BossCrimson,
                    WorldPoint = new PointF((float)b.X, (float)b.Z),
                    Selection = new MapSelection { Category = MapPointCategory.Boss, Title = b.Names, Subtitle = b.Chance > 0 ? b.Chance + "%" : "", WorldPoint = new PointF((float)b.X, (float)b.Z), Boss = b }
                });
            }
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    bool match = q.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 obj.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match) continue;
                    for (int li = 0; li < obj.Locations.Count; li++)
                    {
                        QuestLocationPoint lp = obj.Locations[li];
                        if (!string.Equals(lp.MapKey, mk, StringComparison.OrdinalIgnoreCase)) continue;
                        hits.Add(new MapSearchEntry
                        {
                            MapKey = mk, Title = q.Name,
                            Subtitle = (otherMap ? mapTitle + " · " : "") + obj.Text,
                            Badge = "Квест", BadgeColor = Palette.QuestGold,
                            WorldPoint = new PointF(lp.X, lp.Z), ElevationY = lp.Y,
                            Selection = new MapSelection
                            {
                                Category = MapPointCategory.Objective, Title = q.Name, Subtitle = obj.Text,
                                WorldPoint = new PointF(lp.X, lp.Z), ElevationY = lp.Y,
                                ObjectiveMarker = new MapObjectiveMarker { Quest = q, Objective = obj, Location = lp }
                            }
                        });
                        break;
                    }
                }
            }
        }

        void ActivateSearchEntry()
        {
            MapSearchEntry entry = _pointSearchResults.SelectedTag as MapSearchEntry;
            if (entry == null) return;
            _pointSearch.Text = "";
            _pointSearchResults.Visible = false;
            if (!string.Equals(entry.MapKey, _mapKey, StringComparison.OrdinalIgnoreCase))
                ShowMap(entry.MapKey);

            if (entry.Selection != null && entry.Selection.Category == MapPointCategory.Objective && entry.Selection.ObjectiveMarker != null)
            {
                // Ensure quests layer shows this quest if hidden
                _pQuest.Checked = true;
                FocusObjective(entry.MapKey, entry.Selection.ObjectiveMarker.Quest.Id, entry.Selection.ObjectiveMarker.Objective.Id);
                return;
            }
            string lbl;
            string fl = _data.ResolveFloorViewId(_mapKey, entry.WorldPoint.X, entry.ElevationY, entry.WorldPoint.Y, out lbl);
            if (!string.IsNullOrEmpty(fl) && fl != "g" && HasFloor(fl)) ShowFloor(fl);
            _view.FocusWorldPoint(entry.WorldPoint, 1.2f);
            if (entry.Selection != null)
            {
                _view.SelectedPoint = entry.Selection;
                OnMapPointSelected(entry.Selection);
            }
        }

        // ------------------------------------------------------------- Player & Screenshots

        void LoadPlayer()
        {
            _view.PlayerDirection = null;
            PointF p;
            if (Host.St.Player.TryGetValue(_mapKey, out p))
            {
                float py = 0f;
                Host.St.PlayerElevation.TryGetValue(_mapKey, out py);
                _view.PlayerWorld = p;
                _view.PlayerElevationY = py;
                _trackCoordLbl.Text = string.Format("Позиция: {0}, {1} (Y:{2})", Math.Round(p.X), Math.Round(p.Y), Math.Round(py));
            }
            else
            {
                _view.PlayerWorld = null;
                _view.PlayerElevationY = 0f;
                _trackCoordLbl.Text = "ПКМ — поставить вручную";
            }
            _view.RouteTarget = null;
            _view.Invalidate();
        }

        void OnManualPlayerPlaced()
        {
            PointF? pw = _view.PlayerWorld;
            if (pw.HasValue)
            {
                Host.St.Player[_mapKey] = pw.Value;
                Host.St.Save();
                _trackCoordLbl.Text = "Точка: " + Math.Round(pw.Value.X) + ", " + Math.Round(pw.Value.Y);
                _trackLastLbl.Text = "Ручная отметка · " + DateTime.Now.ToString("HH:mm:ss");
            }
            if (_questRouteActive) RecalculateManualRoutePaths();
            else ApplyExtractDistanceOnly();
        }

        void CenterOnPlayer()
        {
            if (_view == null || !_view.PlayerWorld.HasValue)
            {
                Host.Notify("Позиция игрока не задана. Сделайте снимок в игре или кликните ПКМ по карте.");
                return;
            }
            string lbl;
            string fl = _data.ResolveFloorViewId(_mapKey, _view.PlayerWorld.Value.X, _view.PlayerElevationY, _view.PlayerWorld.Value.Y, out lbl);
            if (!string.IsNullOrEmpty(fl) && fl != "g" && HasFloor(fl) && _floorId != "sat")
                ShowFloor(fl);
            _view.FocusWorldPoint(_view.PlayerWorld.Value, 1.0f);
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
                    MessageBox.Show("Папка скриншотов не найдена. Выберите её кнопкой «Папка».", "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    try { _screenshotTracker.Start(_screenshotFolder); _trackingScreenshots = true; }
                    catch (Exception ex) { MessageBox.Show("Не удалось следить за снимками: " + ex.Message, "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            }
            UpdateTrackingStatusUi();
        }

        void UpdateTrackingStatusUi()
        {
            if (_trackStatusLbl == null) return;
            if (!Directory.Exists(_screenshotFolder))
            {
                _trackStatusLbl.Text = "⚠ Папка снимков не найдена";
                _trackStatusLbl.ForeColor = Theme.Current.Warn;
            }
            else if (_trackingScreenshots)
            {
                _trackStatusLbl.Text = "● Авто-снимки: активны";
                _trackStatusLbl.ForeColor = Theme.Current.Good;
            }
            else
            {
                _trackStatusLbl.Text = "○ Авто-снимки: выкл";
                _trackStatusLbl.ForeColor = Theme.Current.Muted;
            }
            if (_trackToggleBtn != null) _trackToggleBtn.Text = _trackingScreenshots ? "Снимки: вкл" : "Снимки: выкл";
            if (!string.IsNullOrEmpty(_lastScreenshotName))
                _trackLastLbl.Text = _lastScreenshotTime.ToString("HH:mm:ss") + " · " + PageKit.Truncate(_lastScreenshotName, 22);
        }

        void ChooseScreenshotFolder()
        {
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
        }

        void PickManualScreenshot()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Выберите игровой скриншот Escape from Tarkov";
                dlg.Filter = "Скриншоты (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|Все файлы (*.*)|*.*";
                if (Directory.Exists(_screenshotFolder)) dlg.InitialDirectory = _screenshotFolder;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                PointF pt;
                float y;
                if (!ScreenshotTracker.TryParse3D(dlg.FileName, out pt, out y))
                {
                    MessageBox.Show("В имени файла не найдены координаты EFT (формат ГГГГ-ММ-ДД[ЧЧ-ММ]_X, Y, Z_...).",
                        "OpenRaid", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ApplyScreenshotPosition(pt, y, ScreenshotTracker.TryParseDirection(dlg.FileName), Path.GetFileName(dlg.FileName));
            }
        }

        void ApplyScreenshotPosition(PointF point, float elevationY, PointF? direction, string filename)
        {
            _lastScreenshotName = filename ?? "";
            _lastScreenshotTime = DateTime.Now;
            UpdateTrackingStatusUi();

            MapInfo map = _data.GetMap(_mapKey);
            if (map == null || _view.Img == null) return;
            double minX = Math.Min(map.B0X, map.B1X), maxX = Math.Max(map.B0X, map.B1X);
            double minZ = Math.Min(map.B0Z, map.B1Z), maxZ = Math.Max(map.B0Z, map.B1Z);

            if (point.X < minX || point.X > maxX || point.Y < minZ || point.Y > maxZ)
            {
                string logMap = LogSync.DetectRecentMap(Host.Data, Host.Cfg.LogsPath);
                if (!string.IsNullOrEmpty(logMap) && !string.Equals(logMap, _mapKey, StringComparison.OrdinalIgnoreCase))
                {
                    _suggestedSwitchMap = logMap;
                    _locationBanner.Message = "Координаты снимка вне текущей карты. По логам EFT активна локация «" + _data.Title(logMap) + "».";
                    _locationBanner.ActionText = "Перейти: " + _data.Title(logMap);
                }
                else
                {
                    _suggestedSwitchMap = "";
                    _locationBanner.Message = "Координаты снимка вне границ текущей карты. Автопереключение отключено — выберите локацию вручную.";
                    _locationBanner.ActionText = "";
                }
                _locationBanner.Visible = true;
                Host.Notify("Снимок вне границ карты «" + _data.Title(_mapKey) + "». Локация не переключена автоматически.");
                return;
            }

            _locationBanner.Visible = false;
            _view.PlayerWorld = point;
            _view.PlayerDirection = direction;
            _view.PlayerElevationY = elevationY;
            Host.St.Player[_mapKey] = point;
            Host.St.PlayerElevation[_mapKey] = elevationY;
            Host.St.Save();

            string flLabel;
            string fl = _data.ResolveFloorViewId(_mapKey, point.X, elevationY, point.Y, out flLabel);
            _trackCoordLbl.Text = string.Format("X:{0} Z:{1} ({2})", Math.Round(point.X), Math.Round(point.Y), flLabel);

            _view.CenterOnWorld(point);
            if (_questRouteActive)
                BuildQuestRoute(false, _questScope == 1);
            else
                ApplyExtractDistanceOnly();

            Host.Notify("Позиция обновлена по снимку: " + Math.Round(point.X) + ", " + Math.Round(point.Y) + " (" + flLabel + ").");
        }

        // ------------------------------------------------------------- Routing

        MapPoint SelectedExtract()
        {
            if (_extractCombo == null || _view == null) return null;
            int idx = _extractCombo.SelectedIndex - 1;
            return idx >= 0 && idx < _view.Extracts.Count ? _view.Extracts[idx] : null;
        }

        void SyncExtractSelectionToPrep()
        {
            MapPoint ex = SelectedExtract();
            UpdateExtractConditionLabel();
            if (Host.Prep != null)
            {
                Host.Prep.SelectedMap = _mapKey;
                Host.Prep.SelectedExtract = ex != null ? ex.Name : "";
                Host.Prep.Save();
                RefreshMiniPrep();
            }
        }

        void UpdateExtractConditionLabel()
        {
            MapPoint ex = SelectedExtract();
            if (ex == null)
            {
                _extractCondLbl.Text = "Выберите точку выхода для расчёта финала маршрута.";
                _extractCondLbl.ForeColor = Theme.Current.Muted;
            }
            else if (!string.IsNullOrEmpty(ex.Requirement))
            {
                _extractCondLbl.Text = "Условие: " + ex.Requirement;
                _extractCondLbl.ForeColor = Theme.Current.Warn;
            }
            else
            {
                _extractCondLbl.Text = (ex.Faction == "scav" ? "Выход Диких" : (ex.Faction == "shared" ? "Совместный выход" : "Выход ЧВК")) + " · без особых условий";
                _extractCondLbl.ForeColor = Theme.Current.Good;
            }
        }

        void ApplyExtractDistanceOnly()
        {
            MapPoint ex = SelectedExtract();
            _view.RouteTarget = ex;
            if (!_view.PlayerWorld.HasValue)
            {
                _routeSummaryLbl.Text = "ПКМ по карте или снимок — поставить вашу позицию";
            }
            else if (ex == null)
            {
                _routeSummaryLbl.Text = "Ваша позиция отмечена. Выберите выход или постройте квестовый маршрут.";
            }
            else
            {
                double d = QuestRoutePlanner.Distance(_view.PlayerWorld.Value, new PointF((float)ex.X, (float)ex.Z));
                _routeSummaryLbl.Text = "До выхода «" + ex.Name + "» ~" + Math.Round(d) + " м (оценка по прямой)";
            }
            _view.Invalidate();
        }

        void ClearQuestRoute()
        {
            _questRouteActive = false;
            _manualRouteStops.Clear();
            _unmappedObjectives.Clear();
            if (_view != null) { _view.QuestRoute.Clear(); _view.RouteTarget = null; _view.Invalidate(); }
            if (_questRouteList != null) _questRouteList.SetRows(new List<Row>());
            if (_unmappedList != null) _unmappedList.SetRows(new List<Row>());
            if (_unmappedHeader != null) _unmappedHeader.Text = "БЕЗ КООРДИНАТ НА КАРТЕ (0)";
            _rightTabs.UpdateBadge("route", "");
            ApplyExtractDistanceOnly();
        }

        void BuildQuestRoute(bool explain, bool useSelectedScope)
        {
            if (_view == null || !_view.PlayerWorld.HasValue)
            {
                if (explain)
                    MessageBox.Show("Сначала поставьте свою позицию правой кнопкой мыши на карте или загрузите игровой скриншот.", "Маршрут");
                if (_questRouteActive) ClearQuestRoute();
                return;
            }

            List<Quest> quests = new List<Quest>();
            if (!string.IsNullOrEmpty(_routeQuestId))
            {
                Quest one = Host.Data.FindQuest(_routeQuestId);
                if (one != null) quests.Add(one);
            }
            else
            {
                int sc = useSelectedScope ? 1 : 0;
                quests = QuestsForScope(sc);
                if (useSelectedScope && quests.Count == 0 && explain)
                {
                    MessageBox.Show("Нет выбранных квестов. Сделайте двойной щелчок по квестам на вкладке «Квесты» или выберите «Все активные».", "Маршрут");
                    return;
                }
            }

            List<UnmappedObjective> unmapped;
            List<QuestRouteStop> rawStops = QuestRoutePlanner.BuildObjectiveStops(
                Host.Data, Host.St, _mapKey, quests, _view.PlayerWorld, out unmapped);

            // Fallback to legacy Zone matching if structured objective_points lacked zones for a quest
            if (rawStops.Count == 0)
            {
                List<QuestRouteStop> legacy = QuestRoutePlanner.Stops(quests, _view.Zones);
                if (legacy.Count > 0)
                {
                    QuestRoutePlanner.MatchObjectives(legacy, _data.ObjectivePoints, _mapKey);
                    rawStops.AddRange(legacy);
                }
            }

            if (rawStops.Count == 0 && unmapped.Count == 0)
            {
                if (explain) MessageBox.Show("Для выбранных заданий не найдено невыполненных целей на этой карте.", "Маршрут");
                if (_questRouteActive) ClearQuestRoute();
                return;
            }

            MapPoint exit = SelectedExtract();
            PointF? end = exit == null ? (PointF?)null : new PointF((float)exit.X, (float)exit.Z);
            _manualRouteStops = QuestRoutePlanner.Order(_view.PlayerWorld.Value, rawStops, end);
            _unmappedObjectives = unmapped;
            _questRouteActive = true;

            RecalculateManualRoutePaths();
            SwitchRightTab("route");
        }

        void RecalculateManualRoutePaths()
        {
            if (!_questRouteActive || _view == null || !_view.PlayerWorld.HasValue) return;
            MapPoint exit = SelectedExtract();
            PointF prev = _view.PlayerWorld.Value;
            double totalDist = 0;
            bool usedPassage = false;
            List<string> allLockWarnings = new List<string>();

            for (int i = 0; i < _manualRouteStops.Count; i++)
            {
                QuestRouteStop stop = _manualRouteStops[i];
                RouteLegPath leg = QuestRoutePlanner.FindPath(Host.Data, _mapKey, prev, stop.Point);
                stop.IncomingPath = leg;
                totalDist += leg.DistanceMeters;
                if (leg.UsedPassage) usedPassage = true;
                for (int w = 0; w < leg.Warnings.Count; w++)
                    if (!allLockWarnings.Contains(leg.Warnings[w])) allLockWarnings.Add(leg.Warnings[w]);
                prev = stop.Point;
            }
            if (exit != null)
            {
                RouteLegPath exLeg = QuestRoutePlanner.FindPath(Host.Data, _mapKey, prev, new PointF((float)exit.X, (float)exit.Z));
                totalDist += exLeg.DistanceMeters;
                if (exLeg.UsedPassage) usedPassage = true;
            }

            _view.QuestRoute = new List<QuestRouteStop>(_manualRouteStops);
            _view.RouteTarget = exit;

            List<Row> rows = new List<Row>();
            for (int i = 0; i < _manualRouteStops.Count; i++)
            {
                QuestRouteStop stop = _manualRouteStops[i];
                Row r = new Row();
                r.Title = (i + 1) + ". " + stop.Title;
                List<string> sub = new List<string>();
                sub.Add(stop.PrimaryActionSummary);
                if (!string.IsNullOrEmpty(stop.FloorLabel)) sub.Add(stop.FloorLabel);
                if (stop.Entries.Count > 0 && stop.Entries[0].RequiredKeys.Count > 0)
                    sub.Add("Ключ: " + string.Join(", ", stop.Entries[0].RequiredKeys.ToArray()));
                r.Subtitle = string.Join(" · ", sub.ToArray());
                r.Right = "~" + Math.Round(stop.IncomingPath != null ? stop.IncomingPath.DistanceMeters : 0) + " м";
                if (i == 0) { r.Badge = "Далее"; r.BadgeColor = Palette.QuestGold; }
                else if (stop.IsAlternative) { r.Badge = "Альт."; r.BadgeColor = Palette.QuestAltCyan; }
                r.Tag = stop;
                rows.Add(r);
            }
            _questRouteList.SetRows(rows);
            if (_manualRouteStops.Count > 0 && _questRouteList.SelectedIndex < 0)
                _questRouteList.SelectTag(_manualRouteStops[0]);

            List<Row> uRows = new List<Row>();
            for (int i = 0; i < _unmappedObjectives.Count; i++)
            {
                UnmappedObjective u = _unmappedObjectives[i];
                Row r = new Row();
                r.Title = u.Quest != null ? u.Quest.Name : "";
                r.Subtitle = u.Objective != null ? u.Objective.Text : u.Reason;
                r.Badge = u.Objective != null ? ObjectiveKindHelper.Title(u.Objective.Kind) : "Инфо";
                r.BadgeColor = Theme.Current.Warn;
                r.Tag = u;
                uRows.Add(r);
            }
            _unmappedHeader.Text = "БЕЗ КООРДИНАТ НА КАРТЕ (" + uRows.Count + ")";
            _unmappedList.SetRows(uRows);

            _rightTabs.UpdateBadge("route", _manualRouteStops.Count > 0 ? _manualRouteStops.Count.ToString(CultureInfo.InvariantCulture) : "");

            if (allLockWarnings.Count > 0)
            {
                _routeWarningBanner.Kind = BannerKind.Warn;
                _routeWarningBanner.Message = string.Join(" · ", allLockWarnings.ToArray());
            }
            else
            {
                _routeWarningBanner.Kind = BannerKind.Info;
                _routeWarningBanner.Message = usedPassage
                    ? "Оценка через мосты/проходы и обход мин. Проверяйте стены и закрытые двери."
                    : "Оценка расстояний по прямой (стены и закрытые помещения не учтены).";
            }

            _routeSummaryLbl.Text = string.Format("Маршрут: {0} точек · ~{1} м{2}",
                _manualRouteStops.Count, Math.Round(totalDist), exit != null ? " · выход: " + exit.Name : "");
            OnRouteStopSelected();
            _view.Invalidate();
        }

        void OnRouteStopSelected()
        {
            QuestRouteStop stop = _questRouteList != null ? _questRouteList.SelectedTag as QuestRouteStop : null;
            bool has = stop != null;
            if (_btnCompleteStop != null) _btnCompleteStop.Enabled = has;
            if (_btnMoveUp != null) _btnMoveUp.Enabled = has && _manualRouteStops.IndexOf(stop) > 0;
            if (_btnMoveDown != null) _btnMoveDown.Enabled = has && _manualRouteStops.IndexOf(stop) >= 0 && _manualRouteStops.IndexOf(stop) < _manualRouteStops.Count - 1;
            if (_btnRemoveStop != null) _btnRemoveStop.Enabled = has;
            if (_btnCycleAlt != null)
            {
                _btnCycleAlt.Visible = has && stop.IsAlternative && stop.Alternatives.Count > 1;
                if (_btnCycleAlt.Visible)
                    _btnCycleAlt.Text = "Альт. " + (stop.ActiveAlternativeIndex + 1) + "/" + stop.Alternatives.Count + " ↻";
            }
            if (has && _view != null)
            {
                _view.CenterOnWorld(stop.Point);
            }
        }

        void MoveSelectedStop(int delta)
        {
            QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
            if (stop == null) return;
            int idx = _manualRouteStops.IndexOf(stop);
            int target = idx + delta;
            if (idx < 0 || target < 0 || target >= _manualRouteStops.Count) return;
            _manualRouteStops.RemoveAt(idx);
            _manualRouteStops.Insert(target, stop);
            RecalculateManualRoutePaths();
            _questRouteList.SelectTag(stop);
        }

        void RemoveSelectedStop()
        {
            QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
            if (stop == null) return;
            _manualRouteStops.Remove(stop);
            if (_manualRouteStops.Count == 0 && _unmappedObjectives.Count == 0) ClearQuestRoute();
            else RecalculateManualRoutePaths();
        }

        void CycleSelectedAlternative()
        {
            QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
            if (stop == null || stop.Alternatives.Count <= 1) return;
            stop.ActiveAlternativeIndex = (stop.ActiveAlternativeIndex + 1) % stop.Alternatives.Count;
            QuestLocationPoint lp = stop.Alternatives[stop.ActiveAlternativeIndex];
            stop.Point = new PointF(lp.X, lp.Z);
            stop.ElevationY = lp.Y;
            string fl;
            _data.ResolveFloorViewId(_mapKey, lp.X, lp.Y, lp.Z, out fl);
            stop.FloorLabel = fl;
            if (stop.Entries.Count > 0) stop.Entries[0].Location = lp;
            RecalculateManualRoutePaths();
            _questRouteList.SelectTag(stop);
        }

        void CompleteSelectedStop()
        {
            QuestRouteStop stop = _questRouteList.SelectedTag as QuestRouteStop;
            if (stop == null) return;
            MarkStopCompleted(stop);
        }

        void MarkStopCompleted(QuestRouteStop stop)
        {
            if (stop == null) return;
            for (int i = 0; i < stop.Entries.Count; i++)
            {
                StopObjectiveEntry e = stop.Entries[i];
                if (e.Quest != null && e.Objective != null && !string.IsNullOrEmpty(e.Objective.Id))
                {
                    int req = Math.Max(1, e.Objective.Count);
                    Host.St.SetObjective(e.Quest.Id, e.Objective.Id, req);
                    CheckAutoReadyForTurnIn(e.Quest);
                }
            }
            Host.St.Save();
            _manualRouteStops.Remove(stop);
            RefreshMapObjectiveMarkers();
            RebuildMapQuests();
            if (_manualRouteStops.Count == 0)
            {
                RecalculateManualRoutePaths();
                Host.Notify("Все точки маршрута выполнены! Проверьте выход.");
            }
            else
            {
                RecalculateManualRoutePaths();
                Host.Notify("Точка выполнена. Следующая цель: " + _manualRouteStops[0].Title);
            }
            Host.RefreshAll();
        }

        void CheckAutoReadyForTurnIn(Quest q)
        {
            if (q == null || Host.St.GetQuest(q.Id) != 1 || q.Objectives.Count == 0) return;
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                QuestObjective obj = q.Objectives[i];
                if (obj.Optional || string.IsNullOrEmpty(obj.Id)) continue;
                if (Host.St.GetObjective(q.Id, obj.Id) < Math.Max(1, obj.Count)) return;
            }
            Host.St.SetQuest(q.Id, 3); // ReadyToTurnIn
        }

        // ------------------------------------------------------------- Point Details Card

        void OpenStopDetails(QuestRouteStop stop)
        {
            if (stop == null) return;
            MapSelection sel = new MapSelection
            {
                Category = MapPointCategory.RouteStop,
                Title = stop.Title,
                Subtitle = stop.PrimaryActionSummary,
                FloorLabel = stop.FloorLabel,
                WorldPoint = stop.Point,
                ElevationY = stop.ElevationY,
                RouteStop = stop
            };
            OnMapPointSelected(sel);
        }

        void OnMapPointSelected(MapSelection sel)
        {
            if (sel == null) return;
            _currentSelection = sel;
            _detBackRouteBtn.Visible = _questRouteActive;

            string questId = "";
            string objText = "";
            string zoneId = "";
            string landmark = "";
            List<string> keys = new List<string>();
            List<string> items = new List<string>();

            if (sel.Category == MapPointCategory.Extract && sel.Extract != null)
            {
                MapPoint ex = sel.Extract;
                _detBadge.Text = ex.Faction == "scav" ? "ВЫХОД ДИКИХ" : (ex.Faction == "shared" ? "СОВМЕСТНЫЙ ВЫХОД" : "ВЫХОД ЧВК");
                _detBadge.ForeColor = ex.Faction == "scav" ? Palette.ScavAmber : (ex.Faction == "shared" ? Palette.SharedCyan : Palette.PmcGreen);
                _detTitle.Text = ex.Name;
                _detSubtitle.Text = string.IsNullOrEmpty(ex.Requirement) ? "Стандартный выход без дополнительных условий." : "Требование выхода: " + ex.Requirement;
                double lmD;
                string lm = _data.NearestLandmark(_mapKey, ex.X, ex.Z, out lmD);
                string fl;
                _data.ResolveFloorViewId(_mapKey, (float)ex.X, (float)ex.Y, (float)ex.Z, out fl);
                _detWhere.Text = "Этаж: " + fl + (lm.Length > 0 ? " · Ориентир: " + lm + " (~" + Math.Round(lmD) + " м)" : "");
                _detReq.Text = string.IsNullOrEmpty(ex.Requirement) ? "" : "Условие: " + ex.Requirement;
                _detCompleteBtn.Visible = false;
                _detRouteBtn.Visible = false;
                _detOpenQuestBtn.Visible = false;
                _detSetExitBtn.Visible = true;
                _detCenterBtn.Visible = true;
                _photoPanel.ShowEmpty("Для выходов фото не загружаются. Нажмите «Выбрать выходом», чтобы проложить маршрут.");
            }
            else if (sel.Category == MapPointCategory.Objective && sel.ObjectiveMarker != null)
            {
                MapObjectiveMarker om = sel.ObjectiveMarker;
                questId = om.Quest.Id;
                objText = om.Objective.Text;
                zoneId = om.Location.ZoneId;
                landmark = om.Landmark;
                keys.AddRange(om.RequiredKeys);
                items.AddRange(om.ActionItems);

                _detBadge.Text = ObjectiveKindHelper.Title(om.Objective.Kind).ToUpperInvariant() +
                    (om.Location.IsAlternative ? " · ВОЗМОЖНЫЙ СПАВН (АЛЬТ.)" : " · ОБЯЗАТЕЛЬНАЯ ТОЧКА");
                _detBadge.ForeColor = ObjectiveKindHelper.ColorFor(om.Objective.Kind, om.Location.IsAlternative);
                _detTitle.Text = om.Quest.Name;
                _detSubtitle.Text = om.Objective.Text;
                _detWhere.Text = "Этаж: " + (string.IsNullOrEmpty(om.FloorLabel) ? "Улица" : om.FloorLabel) +
                    (string.IsNullOrEmpty(om.Landmark) ? "" : " · " + om.Landmark);

                List<string> reqParts = new List<string>();
                if (keys.Count > 0) reqParts.Add("Ключ: " + string.Join(", ", keys.ToArray()));
                if (items.Count > 0) reqParts.Add("Предмет: " + string.Join(", ", items.ToArray()));
                if (om.Objective.PlantTime > 0) reqParts.Add("Установка: " + om.Objective.PlantTime + " сек");
                if (om.Objective.FoundInRaid) reqParts.Add("✓ Найти в рейде (FIR)");
                _detReq.Text = string.Join(" · ", reqParts.ToArray());

                _detCompleteBtn.Visible = !string.IsNullOrEmpty(om.Objective.Id);
                _detRouteBtn.Visible = true;
                _detSetExitBtn.Visible = false;
                _detOpenQuestBtn.Visible = true;
                _detCenterBtn.Visible = true;
                _photoPanel.LoadForQuestObjective(Host.Data, questId, om.Quest.Name, objText, zoneId, landmark);
            }
            else if (sel.Category == MapPointCategory.RouteStop && sel.RouteStop != null)
            {
                QuestRouteStop st = sel.RouteStop;
                StopObjectiveEntry first = st.Entries.Count > 0 ? st.Entries[0] : null;
                if (first != null && first.Quest != null)
                {
                    questId = first.Quest.Id;
                    objText = first.Objective != null ? first.Objective.Text : "";
                    zoneId = first.Location != null ? first.Location.ZoneId : "";
                    landmark = st.Landmark;
                    keys.AddRange(first.RequiredKeys);
                    items.AddRange(first.ActionItems);
                }
                _detBadge.Text = st.IsAlternative ? "ТОЧКА МАРШРУТА · АЛЬТЕРНАТИВА" : "ТОЧКА МАРШРУТА";
                _detBadge.ForeColor = Palette.QuestGold;
                _detTitle.Text = st.Title;
                List<string> actions = new List<string>();
                for (int i = 0; i < st.Entries.Count; i++)
                    if (st.Entries[i].Objective != null) actions.Add("• " + st.Entries[i].Objective.Text);
                _detSubtitle.Text = actions.Count > 0 ? string.Join("\n", actions.ToArray()) : st.PrimaryActionSummary;
                _detWhere.Text = "Этаж: " + (string.IsNullOrEmpty(st.FloorLabel) ? "Улица" : st.FloorLabel) +
                    (string.IsNullOrEmpty(st.Landmark) ? "" : " · " + st.Landmark);
                List<string> reqParts = new List<string>();
                if (keys.Count > 0) reqParts.Add("Ключ: " + string.Join(", ", keys.ToArray()));
                if (items.Count > 0) reqParts.Add("Предмет: " + string.Join(", ", items.ToArray()));
                _detReq.Text = string.Join(" · ", reqParts.ToArray());

                _detCompleteBtn.Visible = true;
                _detRouteBtn.Visible = false;
                _detSetExitBtn.Visible = false;
                _detOpenQuestBtn.Visible = !string.IsNullOrEmpty(questId);
                _detCenterBtn.Visible = true;
                if (!string.IsNullOrEmpty(questId))
                    _photoPanel.LoadForQuestObjective(Host.Data, questId, st.Title, objText, zoneId, landmark);
                else
                    _photoPanel.ShowEmpty("Нет связанного задания Wiki для этой точки.");
            }
            else if (sel.Category == MapPointCategory.Lock && sel.Lock != null)
            {
                MapLock lk = sel.Lock;
                _detBadge.Text = "ЗАПЕРТАЯ ДВЕРЬ / КОНТЕЙНЕР";
                _detBadge.ForeColor = Palette.KeyViolet;
                _detTitle.Text = lk.KeyName;
                _detSubtitle.Text = "Сокращение: " + lk.KeyShort + (lk.NeedsPower ? "\nДля открытия требуется подача электропитания." : "");
                string fl;
                _data.ResolveFloorViewId(_mapKey, (float)lk.X, (float)lk.Y, (float)lk.Z, out fl);
                _detWhere.Text = "Этаж: " + fl;
                _detReq.Text = "Необходим ключ: " + lk.KeyName;
                _detCompleteBtn.Visible = false;
                _detRouteBtn.Visible = false;
                _detSetExitBtn.Visible = false;
                _detOpenQuestBtn.Visible = false;
                _detCenterBtn.Visible = true;
                _photoPanel.ShowEmpty("Точка закрытого замка из данных карты. Нужен ключ: " + lk.KeyShort);
            }
            else
            {
                _detBadge.Text = sel.Category == MapPointCategory.Boss ? "ВОЗМОЖНЫЙ СПАВН БОССА"
                    : (sel.Category == MapPointCategory.Transit ? "ПЕРЕХОД МЕЖДУ ЛОКАЦИЯМИ" : "ПЕРЕКЛЮЧАТЕЛЬ");
                _detBadge.ForeColor = sel.Category == MapPointCategory.Boss ? Palette.BossCrimson : Palette.TransitSky;
                _detTitle.Text = sel.Title;
                _detSubtitle.Text = sel.Subtitle;
                _detWhere.Text = string.Format("Координаты: X {0}, Z {1}", Math.Round(sel.WorldPoint.X), Math.Round(sel.WorldPoint.Y));
                _detReq.Text = "";
                _detCompleteBtn.Visible = false;
                _detRouteBtn.Visible = false;
                _detSetExitBtn.Visible = false;
                _detOpenQuestBtn.Visible = false;
                _detCenterBtn.Visible = true;
                _photoPanel.ShowEmpty("Для этого объекта фотографии Wiki не привязаны.");
            }

            string distTxt = "";
            if (_view.PlayerWorld.HasValue)
                distTxt = " · ~" + Math.Round(QuestRoutePlanner.Distance(_view.PlayerWorld.Value, sel.WorldPoint)) + " м от вас";
            _detMeta.Text = string.Format("Координаты: {0:0.#}, {1:0.#}{2}", sel.WorldPoint.X, sel.WorldPoint.Y, distTxt);
            SwitchRightTab("details");
        }

        string SelectedQuestId()
        {
            if (_currentSelection == null) return "";
            if (_currentSelection.ObjectiveMarker != null && _currentSelection.ObjectiveMarker.Quest != null)
                return _currentSelection.ObjectiveMarker.Quest.Id;
            if (_currentSelection.RouteStop != null && _currentSelection.RouteStop.Quests.Count > 0)
                return _currentSelection.RouteStop.Quests[0].Id;
            return "";
        }

        void CompleteSelectedDetailPoint()
        {
            if (_currentSelection == null) return;
            if (_currentSelection.RouteStop != null)
            {
                MarkStopCompleted(_currentSelection.RouteStop);
                SwitchRightTab("route");
                return;
            }
            if (_currentSelection.ObjectiveMarker != null)
            {
                MapObjectiveMarker om = _currentSelection.ObjectiveMarker;
                if (om.Quest != null && om.Objective != null && !string.IsNullOrEmpty(om.Objective.Id))
                {
                    Host.St.SetObjective(om.Quest.Id, om.Objective.Id, Math.Max(1, om.Objective.Count));
                    CheckAutoReadyForTurnIn(om.Quest);
                    Host.St.Save();
                    RefreshMapObjectiveMarkers();
                    RebuildMapQuests();
                    if (_questRouteActive) BuildQuestRoute(false, _questScope == 1);
                    Host.RefreshAll();
                    Host.Notify("Цель отмечена выполненной: " + om.Objective.Text);
                }
            }
        }

        void SetSelectedExtractAsTarget()
        {
            if (_currentSelection == null || _currentSelection.Extract == null) return;
            for (int i = 0; i < _view.Extracts.Count; i++)
            {
                if (_view.Extracts[i] == _currentSelection.Extract)
                {
                    _extractCombo.SelectedIndex = i + 1;
                    break;
                }
            }
        }

        // ------------------------------------------------------------- Shortcuts & Chrome

        void ToggleSidePanels()
        {
            _panelsCollapsed = !_panelsCollapsed;
            ApplyPanelWidths();
        }

        public void OnFullscreenChanged(bool full)
        {
            _panelsCollapsed = full;
            ApplyPanelWidths();
            if (_fullscreenBtn != null) _fullscreenBtn.Text = full ? "✕" : "⛶";
        }

        void ApplyPanelWidths()
        {
            _leftRail.Visible = !_panelsCollapsed;
            _rightRail.Visible = !_panelsCollapsed;
            bool compact = Width < 1200;
            _rootLayout.ColumnStyles[0].Width = _panelsCollapsed ? 0f : (compact ? 196f : 218f);
            _rootLayout.ColumnStyles[2].Width = _panelsCollapsed ? 0f : (compact ? 302f : 336f);
            if (_panelsBtn != null) _panelsBtn.Text = _panelsCollapsed ? "Панели ▶" : "Панели";
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_rootLayout != null && !_panelsCollapsed) ApplyPanelWidths();
        }

        public bool HandleShortcut(Keys keyData)
        {
            bool typing = _pointSearch.Focused || _questSearch.Focused;
            if (keyData == (Keys.Control | Keys.F))
            {
                if (_panelsCollapsed) ToggleSidePanels();
                _pointSearch.Focus();
                _pointSearch.SelectAll();
                return true;
            }
            if (keyData == Keys.F11)
            {
                Host.SetMapFullscreen(!Host.IsMapFullscreen);
                return true;
            }
            if (typing) return false;

            if (keyData == Keys.F) { Host.SetMapFullscreen(!Host.IsMapFullscreen); return true; }
            if (keyData == Keys.C) { CenterOnPlayer(); return true; }
            if (keyData == Keys.R) { BuildQuestRoute(true, _questScope == 1); return true; }
            if (keyData == Keys.Oemplus || keyData == Keys.Add) { _view.ZoomBy(1.25f, new Point(_view.Width / 2, _view.Height / 2)); return true; }
            if (keyData == Keys.OemMinus || keyData == Keys.Subtract) { _view.ZoomBy(1f / 1.25f, new Point(_view.Width / 2, _view.Height / 2)); return true; }
            if (keyData == Keys.D0 || keyData == Keys.NumPad0 || keyData == Keys.Home) { _view.Fit(); return true; }

            int floorIdx = -1;
            if (keyData >= Keys.D1 && keyData <= Keys.D6) floorIdx = keyData - Keys.D1;
            else if (keyData >= Keys.NumPad1 && keyData <= Keys.NumPad6) floorIdx = keyData - Keys.NumPad1;
            if (floorIdx >= 0 && floorIdx < _curFloors.Count)
            {
                ShowFloor(_curFloors[floorIdx].ViewId);
                return true;
            }
            return false;
        }

        void RefreshMiniPrep()
        {
            if (_prepBtn == null || Host.Prep == null || string.IsNullOrEmpty(_mapKey)) return;
            MapPoint ex = SelectedExtract();
            string exName = ex != null ? ex.Name : "";
            RaidAnalysisResult res = RaidRequirements.Analyze(
                Host.Data, Host.St, Host.Prep, Host.GetPrepPrices(Host.Prep.Mode), _mapKey, exName, null, 0);
            int total = res.MandatoryTotal + res.OptionalTotal;
            int prep = res.MandatoryPrepared + res.OptionalPrepared;
            int pct = total > 0 ? (int)Math.Round(100.0 * prep / total) : 0;
            if (res.IncludedQuests.Count == 0) { _prepBtn.Text = "Подготовка →"; _prepBtn.ForeColor = Theme.Current.Muted; }
            else if (res.IsReadyForRaid) { _prepBtn.Text = "Готов " + pct + "% ✓"; _prepBtn.ForeColor = Theme.Current.Good; }
            else { _prepBtn.Text = "Сборы: " + pct + "%"; _prepBtn.ForeColor = Theme.Current.Warn; }
        }

        public override void OnShow()
        {
            UpdateMapTabBadges();
            RefreshMapObjectiveMarkers();
            RebuildMapQuests();
            if (_questRouteActive) BuildQuestRoute(false, _questScope == 1);
            RefreshMiniPrep();
            if (_view != null) _view.Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _screenshotTracker != null) _screenshotTracker.Dispose();
            base.Dispose(disposing);
        }
    }
}
