using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace OpenRaid
{
    class RaidPrepPage : PageBase
    {
        // Header & mode
        Chip _modePvp, _modePve, _modeSpt;
        Button _budgetBtn, _saveRaidBtn, _openMapBtn;

        // Top controls & summary
        ComboBox _mapCombo, _extractCombo, _presetCombo;
        Button _presetManageBtn;
        Label _readyTitle, _readySub, _progressLbl, _mandatoryLbl, _cargoLbl, _costHeroLbl;
        ThinProgress _progressBar;
        Panel _readyBanner;

        // Sub-tabs
        Chip _tabChecklist, _tabInventory, _tabQuests, _tabPlanner;
        Panel _tabBody;
        Panel _viewChecklist, _viewInventory, _viewQuests, _viewPlanner;

        // Tab 1: Checklist
        ScrollHost _checkScroll;
        Label _costBreakdownLbl, _costSourceLbl, _costMissingLbl, _rewardLbl, _warningsLbl;

        // Tab 2: Inventory & Shopping list
        TextBox _invSearch;
        Label _invSourceLbl, _shopTotalLbl;
        DarkList _invList, _shopList;

        // Tab 3: Quests & Objectives
        DarkList _questPickList, _objPickList;

        // Tab 4: Multi-raid planner
        DarkList _batchList, _savedPlanList;
        Label _batchDetailLbl;
        DarkList _batchItemsList, _batchRouteList;

        RaidAnalysisResult _current;
        List<MultiRaidBatch> _batches = new List<MultiRaidBatch>();
        bool _suppressEvents;
        int _activeTab;

        public RaidPrepPage(MainForm host) : base(host)
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 146f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            // 1. Header
            FlowLayoutPanel hdrActions = new FlowLayoutPanel();
            hdrActions.AutoSize = true;
            hdrActions.WrapContents = false;
            hdrActions.BackColor = Theme.Current.Bg;

            _modePvp = new Chip("PvP", host.Prep.Mode == "pvp");
            _modePve = new Chip("PvE", host.Prep.Mode == "pve");
            _modeSpt = new Chip("SPT", host.Prep.Mode == "spt");
            _modePvp.Changed += delegate { SetMode("pvp"); };
            _modePve.Changed += delegate { SetMode("pve"); };
            _modeSpt.Changed += delegate { SetMode("spt"); };
            hdrActions.Controls.Add(_modePvp);
            hdrActions.Controls.Add(_modePve);
            hdrActions.Controls.Add(_modeSpt);

            _budgetBtn = Ui.Button("Бюджет: без лимита", 156);
            _budgetBtn.Click += delegate { EditBudget(); };
            hdrActions.Controls.Add(_budgetBtn);

            _saveRaidBtn = Ui.Button("Сохранить рейд", 132);
            _saveRaidBtn.Click += delegate { SaveCurrentAsPlannedRaid(); };
            hdrActions.Controls.Add(_saveRaidBtn);

            _openMapBtn = Ui.AccentButton("Открыть карту →", 142);
            _openMapBtn.Click += delegate { Host.OpenMap(Host.Prep.SelectedMap); };
            hdrActions.Controls.Add(_openMapBtn);

            root.Controls.Add(PageKit.Header("Подготовка к рейду",
                "Требования квестов, проверка конфликтов, сборка снаряжения и стоимость выхода.",
                new Control[] { hdrActions }), 0, 0);

            // 2. Summary Card
            CardPanel summary = Ui.Card();
            summary.Dock = DockStyle.Fill;
            summary.Padding = new Padding(14, 10, 14, 10);
            summary.Margin = new Padding(0, 0, 0, 8);
            root.Controls.Add(summary, 0, 1);

            TableLayoutPanel sumGrid = new TableLayoutPanel();
            sumGrid.Dock = DockStyle.Fill;
            sumGrid.ColumnCount = 2;
            sumGrid.RowCount = 2;
            sumGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f));
            sumGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
            sumGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            sumGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            summary.Controls.Add(sumGrid);

            FlowLayoutPanel selectors = new FlowLayoutPanel();
            selectors.Dock = DockStyle.Fill;
            selectors.WrapContents = false;
            selectors.BackColor = summary.BackColor;

            Label lblMap = Ui.Label("Локация:", 8.5f, Theme.Current.Muted, false);
            lblMap.Margin = new Padding(0, 9, 6, 0);
            selectors.Controls.Add(lblMap);
            _mapCombo = Ui.Combo(168);
            _mapCombo.SelectedIndexChanged += OnMapChanged;
            selectors.Controls.Add(_mapCombo);

            Label lblEx = Ui.Label("Выход:", 8.5f, Theme.Current.Muted, false);
            lblEx.Margin = new Padding(6, 9, 6, 0);
            selectors.Controls.Add(lblEx);
            _extractCombo = Ui.Combo(200);
            _extractCombo.SelectedIndexChanged += OnExtractChanged;
            selectors.Controls.Add(_extractCombo);

            Label lblPr = Ui.Label("Пресет:", 8.5f, Theme.Current.Muted, false);
            lblPr.Margin = new Padding(6, 9, 6, 0);
            selectors.Controls.Add(lblPr);
            _presetCombo = Ui.Combo(190);
            _presetCombo.SelectedIndexChanged += OnPresetChanged;
            selectors.Controls.Add(_presetCombo);

            _presetManageBtn = Ui.Button("Пресеты…", 94);
            _presetManageBtn.Height = 28;
            _presetManageBtn.Margin = new Padding(0, 4, 0, 0);
            _presetManageBtn.Click += delegate { ManagePresets(); };
            selectors.Controls.Add(_presetManageBtn);

            sumGrid.Controls.Add(selectors, 0, 0);

            // Top-right Ready Banner
            _readyBanner = new Panel();
            _readyBanner.Dock = DockStyle.Fill;
            _readyBanner.BackColor = Theme.Current.PanelAlt;
            _readyBanner.Padding = new Padding(10, 4, 10, 4);
            sumGrid.Controls.Add(_readyBanner, 1, 0);

            _readyTitle = Ui.Label("ПОДГОТОВКА", 9.5f, Theme.Current.Warn, true);
            _readyTitle.Dock = DockStyle.Top;
            _readyTitle.Height = 18;
            _readyBanner.Controls.Add(_readyTitle);

            _readySub = Ui.Label("", 8f, Theme.Current.Muted, false);
            _readySub.Dock = DockStyle.Fill;
            _readySub.AutoEllipsis = true;
            _readyBanner.Controls.Add(_readySub);
            _readyTitle.BringToFront();

            // Bottom-left progress & stats
            Panel progPanel = new Panel();
            progPanel.Dock = DockStyle.Fill;
            progPanel.BackColor = summary.BackColor;
            progPanel.Padding = new Padding(0, 6, 16, 0);
            sumGrid.Controls.Add(progPanel, 0, 1);

            _progressLbl = Ui.Label("Чек-лист: 0/0 (0%)", 9.5f, Theme.Current.Text, true);
            _progressLbl.Location = new Point(0, 4);
            progPanel.Controls.Add(_progressLbl);

            _mandatoryLbl = Ui.Label("Обязательно: 0/0", 8.5f, Theme.Current.Accent, false);
            _mandatoryLbl.Location = new Point(280, 5);
            progPanel.Controls.Add(_mandatoryLbl);

            _cargoLbl = Ui.Label("Объём: 0 / 0 яч.", 8.5f, Theme.Current.Muted, false);
            _cargoLbl.Location = new Point(470, 5);
            progPanel.Controls.Add(_cargoLbl);

            _progressBar = new ThinProgress();
            _progressBar.Location = new Point(0, 29);
            _progressBar.Width = 560;
            _progressBar.Height = 9;
            _progressBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            progPanel.Controls.Add(_progressBar);

            Label sumHint = Ui.Label("Нажмите на карточку предмета, чтобы отметить подготовку. Двойной клик по названию — открыть предмет.", 8.2f, Theme.Current.Muted, false);
            sumHint.Location = new Point(0, 46);
            progPanel.Controls.Add(sumHint);

            // Bottom-right cost hero
            Panel costHero = new Panel();
            costHero.Dock = DockStyle.Fill;
            costHero.BackColor = summary.BackColor;
            costHero.Padding = new Padding(6, 4, 0, 0);
            sumGrid.Controls.Add(costHero, 1, 1);

            _costHeroLbl = Ui.Label("", 9f, Theme.Current.Text, false);
            _costHeroLbl.Dock = DockStyle.Fill;
            costHero.Controls.Add(_costHeroLbl);

            // 3. Sub-tabs bar
            FlowLayoutPanel tabs = new FlowLayoutPanel();
            tabs.Dock = DockStyle.Fill;
            tabs.BackColor = Theme.Current.Bg;
            tabs.Padding = new Padding(0, 6, 0, 0);
            root.Controls.Add(tabs, 0, 2);

            _tabChecklist = new Chip("Чек-лист и сборка", true);
            _tabInventory = new Chip("Инвентарь и покупки", false);
            _tabQuests = new Chip("Квесты и цели", false);
            _tabPlanner = new Chip("План на несколько рейдов", false);
            _tabChecklist.Changed += delegate { SwitchTab(0); };
            _tabInventory.Changed += delegate { SwitchTab(1); };
            _tabQuests.Changed += delegate { SwitchTab(2); };
            _tabPlanner.Changed += delegate { SwitchTab(3); };
            tabs.Controls.Add(_tabChecklist);
            tabs.Controls.Add(_tabInventory);
            tabs.Controls.Add(_tabQuests);
            tabs.Controls.Add(_tabPlanner);

            // 4. Tab Body
            _tabBody = new Panel();
            _tabBody.Dock = DockStyle.Fill;
            _tabBody.BackColor = Theme.Current.Bg;
            root.Controls.Add(_tabBody, 0, 3);

            BuildChecklistTab();
            BuildInventoryTab();
            BuildQuestsTab();
            BuildPlannerTab();
            PopulateSelectors();
            SwitchTab(0);
        }

        void BuildChecklistTab()
        {
            _viewChecklist = new Panel();
            _viewChecklist.Dock = DockStyle.Fill;
            _viewChecklist.BackColor = Theme.Current.Bg;
            _tabBody.Controls.Add(_viewChecklist);

            TableLayoutPanel cols = new TableLayoutPanel();
            cols.Dock = DockStyle.Fill;
            cols.ColumnCount = 2;
            cols.RowCount = 1;
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68f));
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
            cols.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _viewChecklist.Controls.Add(cols);

            _checkScroll = new ScrollHost(true);
            _checkScroll.Dock = DockStyle.Fill;
            _checkScroll.BackColor = Theme.Current.Bg;
            _checkScroll.Margin = new Padding(0, 0, 12, 0);
            cols.Controls.Add(_checkScroll, 0, 0);

            // Right summary column
            Panel rightCol = new Panel();
            rightCol.Dock = DockStyle.Fill;
            rightCol.BackColor = Theme.Current.Bg;
            rightCol.Padding = new Padding(10, 0, 0, 0);
            cols.Controls.Add(rightCol, 1, 0);

            TableLayoutPanel rightStack = new TableLayoutPanel();
            rightStack.Dock = DockStyle.Fill;
            rightStack.ColumnCount = 1;
            rightStack.RowCount = 3;
            rightStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
            rightStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
            rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
            rightCol.Controls.Add(rightStack);

            Panel costBody;
            CardPanel costCard = PageKit.Section("Стоимость рейда", "Разделение на многоразовое, расходники и докупку", out costBody);
            costCard.Dock = DockStyle.Fill;
            rightStack.Controls.Add(costCard, 0, 0);

            _costBreakdownLbl = Ui.Label("", 8.8f, Theme.Current.Text, false);
            _costBreakdownLbl.Dock = DockStyle.Top;
            _costBreakdownLbl.AutoSize = true;
            costBody.Controls.Add(_costBreakdownLbl);

            _costSourceLbl = Ui.Label("", 8f, Theme.Current.Muted, false);
            _costSourceLbl.Dock = DockStyle.Bottom;
            _costSourceLbl.Height = 36;
            costBody.Controls.Add(_costSourceLbl);

            _costMissingLbl = Ui.Label("", 8f, Theme.Current.Warn, false);
            _costMissingLbl.Dock = DockStyle.Bottom;
            _costMissingLbl.Height = 46;
            costBody.Controls.Add(_costMissingLbl);

            Panel rewBody;
            CardPanel rewCard = PageKit.Section("Награды и предупреждения", "Ожидаемая выгода и полнота данных", out rewBody);
            rewCard.Dock = DockStyle.Fill;
            rightStack.Controls.Add(rewCard, 0, 2);

            _rewardLbl = Ui.Label("", 8.8f, Theme.Current.Good, false);
            _rewardLbl.Dock = DockStyle.Top;
            _rewardLbl.AutoSize = true;
            rewBody.Controls.Add(_rewardLbl);

            _warningsLbl = Ui.Label("", 8.2f, Theme.Current.Warn, false);
            _warningsLbl.Dock = DockStyle.Fill;
            _warningsLbl.Padding = new Padding(0, 10, 0, 0);
            rewBody.Controls.Add(_warningsLbl);
        }

        void BuildInventoryTab()
        {
            _viewInventory = new Panel();
            _viewInventory.Dock = DockStyle.Fill;
            _viewInventory.BackColor = Theme.Current.Bg;
            _tabBody.Controls.Add(_viewInventory);

            TableLayoutPanel split = new TableLayoutPanel();
            split.Dock = DockStyle.Fill;
            split.ColumnCount = 2;
            split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _viewInventory.Controls.Add(split);

            Panel invBody;
            CardPanel invCard = PageKit.Section("Личный инвентарь", "Двойной щелчок — указать количество и остаток использований ключа", out invBody);
            invCard.Margin = new Padding(0, 0, 12, 0);
            invCard.Dock = DockStyle.Fill;
            split.Controls.Add(invCard, 0, 0);

            FlowLayoutPanel invBar = new FlowLayoutPanel();
            invBar.Dock = DockStyle.Top;
            invBar.Height = 38;
            invBar.WrapContents = false;
            invBar.BackColor = invCard.BackColor;
            invBody.Controls.Add(invBar);

            _invSearch = Ui.SearchBox(220);
            _invSearch.TextChanged += delegate { RebuildInventoryLists(); };
            invBar.Controls.Add(_invSearch);

            Button importSpt = Ui.Button("Импорт SPT-инвентаря", 168);
            importSpt.Click += delegate { ImportSptInventory(); };
            invBar.Controls.Add(importSpt);

            Button addInvItem = Ui.Button("+ Предмет", 96);
            addInvItem.Click += delegate { AddInventoryItemDialog(); };
            invBar.Controls.Add(addInvItem);

            _invSourceLbl = Ui.Label("", 8.2f, Theme.Current.Muted, false);
            _invSourceLbl.Dock = DockStyle.Bottom;
            _invSourceLbl.Height = 24;
            invBody.Controls.Add(_invSourceLbl);

            _invList = Ui.List();
            _invList.RowHeight = 48;
            _invList.ImageWidth = 32;
            _invList.ImageHeight = 32;
            _invList.EmptyText = "Инвентарь пуст.\nУкажите предметы вручную или импортируйте профиль SPT.";
            _invList.ItemActivated += delegate { EditInventoryRow(_invList.SelectedTag as string); };
            invBody.Controls.Add(_invList);
            _invList.BringToFront();

            Panel shopBody;
            CardPanel shopCard = PageKit.Section("Список покупок", "Только недостающие предметы для текущего рейда", out shopBody);
            shopCard.Dock = DockStyle.Fill;
            split.Controls.Add(shopCard, 1, 0);

            _shopTotalLbl = Ui.Label("", 9.2f, Theme.Current.Accent, true);
            _shopTotalLbl.Dock = DockStyle.Bottom;
            _shopTotalLbl.Height = 28;
            shopBody.Controls.Add(_shopTotalLbl);

            _shopList = Ui.List();
            _shopList.RowHeight = 48;
            _shopList.ImageWidth = 32;
            _shopList.ImageHeight = 32;
            _shopList.EmptyText = "Всё необходимое уже есть в инвентаре.";
            _shopList.ItemActivated += delegate
            {
                RaidRequirementItem it = _shopList.SelectedTag as RaidRequirementItem;
                if (it != null && !string.IsNullOrEmpty(it.ItemId)) Host.OpenItem(it.ItemId);
            };
            shopBody.Controls.Add(_shopList);
            _shopList.BringToFront();
        }

        void BuildQuestsTab()
        {
            _viewQuests = new Panel();
            _viewQuests.Dock = DockStyle.Fill;
            _viewQuests.BackColor = Theme.Current.Bg;
            _tabBody.Controls.Add(_viewQuests);

            TableLayoutPanel split = new TableLayoutPanel();
            split.Dock = DockStyle.Fill;
            split.ColumnCount = 2;
            split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _viewQuests.Controls.Add(split);

            Panel qBody;
            CardPanel qCard = PageKit.Section("Задания для этого рейда", "Двойной щелчок — включить или исключить квест из подготовки", out qBody);
            qCard.Margin = new Padding(0, 0, 12, 0);
            qCard.Dock = DockStyle.Fill;
            split.Controls.Add(qCard, 0, 0);

            _questPickList = Ui.List();
            _questPickList.RowHeight = 56;
            _questPickList.ImageWidth = 54;
            _questPickList.ImageHeight = 34;
            _questPickList.EmptyText = "Нет незавершённых заданий для выбранной карты.";
            _questPickList.SelectionChanged += delegate { RebuildObjectivePicker(); };
            _questPickList.ItemActivated += delegate { ToggleQuestIncluded(); };
            qBody.Controls.Add(_questPickList);

            Panel oBody;
            CardPanel oCard = PageKit.Section("Цели выбранного задания", "Двойной щелчок — исключить цель (если нет ключа/снаряжения)", out oBody);
            oCard.Dock = DockStyle.Fill;
            split.Controls.Add(oCard, 1, 0);

            _objPickList = Ui.List();
            _objPickList.RowHeight = 52;
            _objPickList.ImageWidth = 0;
            _objPickList.ImageHeight = 0;
            _objPickList.EmptyText = "Выберите задание слева.";
            _objPickList.ItemActivated += delegate { ToggleObjectiveExcluded(); };
            oBody.Controls.Add(_objPickList);
        }

        void BuildPlannerTab()
        {
            _viewPlanner = new Panel();
            _viewPlanner.Dock = DockStyle.Fill;
            _viewPlanner.BackColor = Theme.Current.Bg;
            _tabBody.Controls.Add(_viewPlanner);

            TableLayoutPanel split = new TableLayoutPanel();
            split.Dock = DockStyle.Fill;
            split.ColumnCount = 2;
            split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _viewPlanner.Controls.Add(split);

            // Left: auto batches + saved plans
            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.ColumnCount = 1;
            left.RowCount = 3;
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 10f));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
            left.Margin = new Padding(0, 0, 12, 0);
            split.Controls.Add(left, 0, 0);

            Panel autoBody;
            CardPanel autoCard = PageKit.Section("Умный план по рейдам", "Группировка совместимых квестов по локациям и приоритету разблокировок", out autoBody);
            autoCard.Dock = DockStyle.Fill;
            left.Controls.Add(autoCard, 0, 0);

            _batchList = Ui.List();
            _batchList.RowHeight = 58;
            _batchList.ImageWidth = 0;
            _batchList.ImageHeight = 0;
            _batchList.EmptyText = "Отметьте активные задания на вкладке «Квесты».";
            _batchList.SelectionChanged += delegate { ShowSelectedBatch(); };
            _batchList.ItemActivated += delegate { LoadSelectedBatchToPrep(); };
            autoBody.Controls.Add(_batchList);

            Panel savedBody;
            CardPanel savedCard = PageKit.Section("Сохранённые планы рейдов", "Автоматически обновляются при выполнении заданий", out savedBody);
            savedCard.Dock = DockStyle.Fill;
            left.Controls.Add(savedCard, 0, 2);

            FlowLayoutPanel savedBar = new FlowLayoutPanel();
            savedBar.Dock = DockStyle.Bottom;
            savedBar.Height = 36;
            savedBar.BackColor = savedCard.BackColor;
            Button loadPlan = Ui.AccentButton("Открыть в подготовке", 162);
            loadPlan.Click += delegate { LoadSavedPlan(); };
            Button delPlan = Ui.Button("Удалить", 88);
            delPlan.Click += delegate { DeleteSavedPlan(); };
            savedBar.Controls.Add(loadPlan);
            savedBar.Controls.Add(delPlan);
            savedBody.Controls.Add(savedBar);

            _savedPlanList = Ui.List();
            _savedPlanList.RowHeight = 48;
            _savedPlanList.ImageWidth = 0;
            _savedPlanList.ImageHeight = 0;
            _savedPlanList.EmptyText = "Сохранённых рейдов пока нет.";
            _savedPlanList.ItemActivated += delegate { LoadSavedPlan(); };
            savedBody.Controls.Add(_savedPlanList);
            _savedPlanList.BringToFront();

            // Right: batch details (items + route)
            Panel detBody;
            CardPanel detCard = PageKit.Section("Детали запланированного рейда", "Чек-лист и порядок точек маршрута", out detBody);
            detCard.Dock = DockStyle.Fill;
            split.Controls.Add(detCard, 1, 0);

            _batchDetailLbl = Ui.Label("", 8.8f, Theme.Current.Text, false);
            _batchDetailLbl.Dock = DockStyle.Top;
            _batchDetailLbl.Height = 64;
            detBody.Controls.Add(_batchDetailLbl);

            FlowLayoutPanel detBtns = new FlowLayoutPanel();
            detBtns.Dock = DockStyle.Bottom;
            detBtns.Height = 38;
            detBtns.BackColor = detCard.BackColor;
            Button applyBatch = Ui.AccentButton("Подготовить этот рейд", 180);
            applyBatch.Click += delegate { LoadSelectedBatchToPrep(); };
            Button saveBatch = Ui.Button("Сохранить в мои планы", 174);
            saveBatch.Click += delegate { SaveSelectedBatch(); };
            detBtns.Controls.Add(applyBatch);
            detBtns.Controls.Add(saveBatch);
            detBody.Controls.Add(detBtns);

            TableLayoutPanel detLists = new TableLayoutPanel();
            detLists.Dock = DockStyle.Fill;
            detLists.ColumnCount = 2;
            detLists.RowCount = 1;
            detLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            detLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            detLists.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            detBody.Controls.Add(detLists);
            detLists.BringToFront();

            _batchItemsList = Ui.List();
            _batchItemsList.RowHeight = 44;
            _batchItemsList.ImageWidth = 28;
            _batchItemsList.ImageHeight = 28;
            _batchItemsList.EmptyText = "Выберите рейд слева.";
            detLists.Controls.Add(_batchItemsList, 0, 0);

            _batchRouteList = Ui.List();
            _batchRouteList.RowHeight = 44;
            _batchRouteList.ImageWidth = 0;
            _batchRouteList.ImageHeight = 0;
            _batchRouteList.EmptyText = "Нет зон маршрута.";
            detLists.Controls.Add(_batchRouteList, 1, 0);
        }

        void PopulateSelectors()
        {
            _suppressEvents = true;
            try
            {
                _mapCombo.Items.Clear();
                foreach (MapInfo mi in Host.Data.Maps.Maps)
                    _mapCombo.Items.Add(new KeyLabel(mi.Key, Host.Data.MapTitle(mi.Key)));
                SelectComboByKey(_mapCombo, Host.Prep.SelectedMap);
                if (_mapCombo.SelectedIndex < 0 && _mapCombo.Items.Count > 0) _mapCombo.SelectedIndex = 0;
                RefreshExtractCombo();
                RefreshPresetCombo();
            }
            finally { _suppressEvents = false; }
        }

        void RefreshExtractCombo()
        {
            _extractCombo.Items.Clear();
            _extractCombo.Items.Add(new KeyLabel("", "— любой выход —"));
            string mk = Host.Prep.SelectedMap;
            for (int i = 0; i < Host.Data.Maps.Extracts.Count; i++)
            {
                MapPoint mp = Host.Data.Maps.Extracts[i];
                if (string.Equals(mp.MapKey, mk, StringComparison.OrdinalIgnoreCase))
                    _extractCombo.Items.Add(new KeyLabel(mp.Name, mp.Name));
            }
            SelectComboByKey(_extractCombo, Host.Prep.SelectedExtract);
            if (_extractCombo.SelectedIndex < 0) _extractCombo.SelectedIndex = 0;
        }

        void RefreshPresetCombo()
        {
            _presetCombo.Items.Clear();
            List<PresetOption> opts = RaidPresets.AllOptions(Host.Prep);
            for (int i = 0; i < opts.Count; i++)
                _presetCombo.Items.Add(new KeyLabel(opts[i].Id, opts[i].Name));
            SelectComboByKey(_presetCombo, Host.Prep.ActivePreset);
            if (_presetCombo.SelectedIndex < 0 && _presetCombo.Items.Count > 0) _presetCombo.SelectedIndex = 1;
        }

        static void SelectComboByKey(ComboBox cb, string key)
        {
            for (int i = 0; i < cb.Items.Count; i++)
            {
                KeyLabel kl = cb.Items[i] as KeyLabel;
                if (kl != null && string.Equals(kl.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    cb.SelectedIndex = i;
                    return;
                }
            }
        }

        void OnMapChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            KeyLabel kl = _mapCombo.SelectedItem as KeyLabel;
            if (kl == null) return;
            Host.Prep.SelectedMap = kl.Key;
            Host.Prep.SelectedExtract = "";
            Host.Prep.Save();
            _suppressEvents = true;
            RefreshExtractCombo();
            _suppressEvents = false;
            Recalculate();
        }

        void OnExtractChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            KeyLabel kl = _extractCombo.SelectedItem as KeyLabel;
            Host.Prep.SelectedExtract = kl != null ? kl.Key : "";
            Host.Prep.Save();
            Recalculate();
        }

        void OnPresetChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            KeyLabel kl = _presetCombo.SelectedItem as KeyLabel;
            if (kl == null) return;
            Host.Prep.ActivePreset = kl.Key;
            Host.Prep.Save();
            Recalculate();
        }

        void SetMode(string mode)
        {
            Host.Prep.Mode = mode;
            Host.Prep.Save();
            _modePvp.Checked = mode == "pvp"; _modePvp.Invalidate();
            _modePve.Checked = mode == "pve"; _modePve.Invalidate();
            _modeSpt.Checked = mode == "spt"; _modeSpt.Invalidate();
            Recalculate();
        }

        void SwitchTab(int tab)
        {
            _activeTab = tab;
            _tabChecklist.Checked = tab == 0; _tabChecklist.Invalidate();
            _tabInventory.Checked = tab == 1; _tabInventory.Invalidate();
            _tabQuests.Checked = tab == 2; _tabQuests.Invalidate();
            _tabPlanner.Checked = tab == 3; _tabPlanner.Invalidate();

            _viewChecklist.Visible = tab == 0;
            _viewInventory.Visible = tab == 1;
            _viewQuests.Visible = tab == 2;
            _viewPlanner.Visible = tab == 3;
            if (tab == 0) _viewChecklist.BringToFront();
            else if (tab == 1) { _viewInventory.BringToFront(); RebuildInventoryLists(); }
            else if (tab == 2) { _viewQuests.BringToFront(); RebuildQuestPicker(); }
            else if (tab == 3) { _viewPlanner.BringToFront(); RebuildPlanner(); }
        }

        public void OpenWithMap(string mapKey)
        {
            if (!string.IsNullOrEmpty(mapKey))
            {
                Host.Prep.SelectedMap = mapKey;
                Host.Prep.Save();
            }
            OnShow();
        }

        public override void OnShow()
        {
            MultiRaidPlanner.SyncSavedPlansWithProgress(Host.Data, Host.St, Host.Prep);
            _suppressEvents = true;
            SelectComboByKey(_mapCombo, Host.Prep.SelectedMap);
            RefreshExtractCombo();
            RefreshPresetCombo();
            _modePvp.Checked = Host.Prep.Mode == "pvp"; _modePvp.Invalidate();
            _modePve.Checked = Host.Prep.Mode == "pve"; _modePve.Invalidate();
            _modeSpt.Checked = Host.Prep.Mode == "spt"; _modeSpt.Invalidate();
            _budgetBtn.Text = Host.Prep.MaxBudget > 0 ? "Бюджет: " + Ui.ShortNumber(Host.Prep.MaxBudget) + " ₽" : "Бюджет: без лимита";
            _suppressEvents = false;
            Recalculate();
        }

        void Recalculate()
        {
            string mk = Host.Prep.SelectedMap;
            double routeLen = ComputeCurrentRouteLength(mk, Host.Prep.SelectedExtract);
            FleaPrices flea = Host.GetPrepPrices(Host.Prep.Mode);
            _current = RaidRequirements.Analyze(
                Host.Data, Host.St, Host.Prep, flea, mk, Host.Prep.SelectedExtract, null, routeLen);

            UpdateSummaryUi();
            RebuildChecklistCards();
            if (_activeTab == 1) RebuildInventoryLists();
            if (_activeTab == 2) RebuildQuestPicker();
            if (_activeTab == 3) RebuildPlanner();
        }

        double ComputeCurrentRouteLength(string mapKey, string extractName)
        {
            List<Quest> quests = RaidRequirements.ResolveSelectedQuests(Host.Data, Host.St, Host.Prep, mapKey);
            List<QuestZone> zones = new List<QuestZone>();
            for (int i = 0; i < Host.Data.Maps.Zones.Count; i++)
                if (string.Equals(Host.Data.Maps.Zones[i].MapKey, mapKey, StringComparison.OrdinalIgnoreCase))
                    zones.Add(Host.Data.Maps.Zones[i]);
            List<QuestRouteStop> stops = QuestRoutePlanner.Stops(quests, zones);
            if (stops.Count == 0) return 0;
            PointF start = stops[0].Point;
            PointF p;
            if (Host.St.Player.TryGetValue(mapKey, out p)) start = p;
            PointF? end = null;
            if (!string.IsNullOrEmpty(extractName))
            {
                for (int i = 0; i < Host.Data.Maps.Extracts.Count; i++)
                {
                    MapPoint mp = Host.Data.Maps.Extracts[i];
                    if (string.Equals(mp.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(mp.Name, extractName, StringComparison.OrdinalIgnoreCase))
                    { end = new PointF((float)mp.X, (float)mp.Z); break; }
                }
            }
            List<QuestRouteStop> ordered = QuestRoutePlanner.Order(start, stops, end);
            return QuestRoutePlanner.Length(start, ordered, end);
        }

        void UpdateSummaryUi()
        {
            RaidAnalysisResult r = _current;
            int totalItems = r.MandatoryTotal + r.OptionalTotal;
            int prepItems = r.MandatoryPrepared + r.OptionalPrepared;
            int pct = totalItems > 0 ? (int)Math.Round(100.0 * prepItems / totalItems) : 0;
            int mPct = r.MandatoryTotal > 0 ? (int)Math.Round(100.0 * r.MandatoryPrepared / r.MandatoryTotal) : (r.IncludedQuests.Count > 0 ? 100 : 0);

            _progressLbl.Text = string.Format("Подготовлено {0}/{1} предметов — {2}% готово", prepItems, totalItems, pct);
            _mandatoryLbl.Text = string.Format("Обязательно: {0}/{1} ({2}%)", r.MandatoryPrepared, r.MandatoryTotal, mPct);
            _mandatoryLbl.ForeColor = r.MandatoryPrepared == r.MandatoryTotal ? Theme.Current.Good : Theme.Current.Warn;
            _cargoLbl.Text = string.Format("Груз: {0} / {1} яч. · ~{2} мин", r.RequiredBringCells, r.AvailableCargoCells, r.EstimatedMinutes);
            _cargoLbl.ForeColor = r.RequiredBringCells > r.AvailableCargoCells ? Theme.Current.Bad : Theme.Current.Muted;

            _progressBar.Max = Math.Max(1, totalItems);
            _progressBar.Value = prepItems;
            _progressBar.BarColor = r.IsReadyForRaid ? Theme.Current.Good : Theme.Current.Accent;
            _progressBar.Invalidate();

            if (r.IsReadyForRaid)
            {
                _readyTitle.Text = "ГОТОВ К РЕЙДУ  ✓";
                _readyTitle.ForeColor = Theme.Current.Good;
                _readySub.Text = string.Format("{0} · {1} квест(а) · {2} целей", r.MapTitle, r.IncludedQuests.Count, r.ActiveObjectiveCount);
            }
            else
            {
                _readyTitle.Text = r.IncludedQuests.Count == 0 ? "НЕТ ВЫБРАННЫХ КВЕСТОВ" : "ТРЕБУЕТСЯ ПОДГОТОВКА";
                _readyTitle.ForeColor = Theme.Current.Warn;
                _readySub.Text = r.UnresolvedReasons.Count > 0 ? r.UnresolvedReasons[0] : "Проверьте обязательные позиции";
            }

            _costHeroLbl.Text =
                "Сборка: " + Ui.Money(r.Costs.TotalLoadoutValue) +
                "   ·   Докупить: " + Ui.Money(r.Costs.ToBuyCost) + "\n" +
                "Риск при смерти: " + Ui.Money(r.Costs.ReplacementAfterDeathCost) +
                "   ·   Квестов: " + r.IncludedQuests.Count + " / целей: " + r.ActiveObjectiveCount;

            _costBreakdownLbl.Text =
                "Снаряжение и оружие: " + Ui.Money(r.Costs.EquipmentCost) + "\n" +
                "Боеприпасы: " + Ui.Money(r.Costs.AmmoCost) + "\n" +
                "Медицина: " + Ui.Money(r.Costs.MedicalCost) + "   ·   Еда/вода: " + Ui.Money(r.Costs.FoodCost) + "\n" +
                "Квестовые расходники: " + Ui.Money(r.Costs.QuestConsumablesCost) + "\n" +
                "Ключи и ключ-карты: " + Ui.Money(r.Costs.KeysCost) + "\n" +
                "Выход: " + Ui.Money(r.Costs.ExtractionCost) + "\n\n" +
                "Многоразовое: " + Ui.Money(r.Costs.ReusableCost) + "   ·   Расходники: " + Ui.Money(r.Costs.ConsumableCost) + "\n" +
                "Уже есть в схроне: " + Ui.Money(r.Costs.OwnedValue) + "\n" +
                "Остаётся докупить: " + Ui.Money(r.Costs.ToBuyCost) + "\n" +
                "Риск потери при смерти: " + Ui.Money(r.Costs.ReplacementAfterDeathCost);

            _costSourceLbl.Text = string.Format("Источник: {0} ({1}) · Режим: {2}",
                r.Costs.PriceSourceName, r.Costs.PriceFreshness, r.Costs.GameModeLabel);

            if (r.Costs.MissingPriceCount > 0)
            {
                _costMissingLbl.Text = "Нет цены для " + r.Costs.MissingPriceCount + " поз. (не учтены как 0): " +
                    string.Join(", ", r.Costs.MissingPriceNames.ToArray());
                _costMissingLbl.ForeColor = Theme.Current.Warn;
            }
            else
            {
                _costMissingLbl.Text = "Все оценочные цены найдены.";
                _costMissingLbl.ForeColor = Theme.Current.Muted;
            }

            List<string> rewParts = new List<string>();
            if (r.Costs.RewardRub > 0) rewParts.Add(Ui.Money(r.Costs.RewardRub));
            if (r.Costs.RewardUsd > 0) rewParts.Add("$" + r.Costs.RewardUsd.ToString("N0", CultureInfo.InvariantCulture));
            if (r.Costs.RewardEur > 0) rewParts.Add("€" + r.Costs.RewardEur.ToString("N0", CultureInfo.InvariantCulture));
            if (r.Costs.RewardItemsValue > 0) rewParts.Add("предметы ~" + Ui.Money(r.Costs.RewardItemsValue));
            if (r.Costs.RewardXp > 0) rewParts.Add(r.Costs.RewardXp + " XP");
            _rewardLbl.Text = rewParts.Count > 0
                ? "Награды за выбранные квесты:\n" + string.Join(" · ", rewParts.ToArray())
                : "Награды: нет данных для выбранных квестов.";

            List<string> warns = new List<string>(r.Warnings);
            for (int i = 0; i < r.UnresolvedReasons.Count && i < 4; i++)
                warns.Add("• " + r.UnresolvedReasons[i]);
            _warningsLbl.Text = warns.Count > 0 ? string.Join("\n", warns.ToArray()) : "Все обязательные условия закрыты.";
        }

        void RebuildChecklistCards()
        {
            _checkScroll.SuspendLayout();
            PageKit.Clear(_checkScroll.Flow);
            int cardWidth = Math.Max(420, _checkScroll.ViewWidth() - 16);

            // Empty state
            if (_current.IncludedQuests.Count == 0 && _current.Items.Count == 0)
            {
                CardPanel empty = Ui.Card();
                empty.Width = cardWidth;
                empty.Height = 130;
                empty.Margin = new Padding(0, 0, 0, 12);
                Label el = Ui.Label(
                    "На локации «" + _current.MapTitle + "» нет выбранных активных заданий.\n" +
                    "Отметьте задания на вкладке «Квесты» или добавьте их на подвкладке «Квесты и цели».",
                    9.5f, Theme.Current.Muted, false);
                el.Location = new Point(16, 22);
                empty.Controls.Add(el);
                Button goQ = Ui.AccentButton("Выбрать квесты →", 160);
                goQ.Location = new Point(16, 76);
                goQ.Click += delegate { SwitchTab(2); };
                empty.Controls.Add(goQ);
                _checkScroll.Flow.Controls.Add(empty);
                _checkScroll.Relayout();
                _checkScroll.ResumeLayout();
                return;
            }

            // Missing mandatory highlight card
            List<RaidRequirementItem> missingMandatory = new List<RaidRequirementItem>();
            for (int i = 0; i < _current.Items.Count; i++)
            {
                RaidRequirementItem it = _current.Items[i];
                if (it.Priority == ReqPriority.Mandatory && !Host.Prep.PreparedKeys.Contains(it.PreparedKey))
                    missingMandatory.Add(it);
            }
            if (missingMandatory.Count > 0)
            {
                CardPanel warn = Ui.Card();
                warn.Width = cardWidth;
                warn.BackColor = Ui.Mix(Theme.Current.Panel, Theme.Current.Warn, 0.10f);
                warn.BorderColor = Theme.Current.Warn;
                warn.Margin = new Padding(0, 0, 0, 10);
                warn.Padding = new Padding(14, 10, 14, 10);
                List<string> names = new List<string>();
                for (int i = 0; i < missingMandatory.Count && i < 6; i++)
                    names.Add(missingMandatory[i].Name + " ×" + missingMandatory[i].Quantity);
                if (missingMandatory.Count > 6) names.Add("и ещё " + (missingMandatory.Count - 6) + "…");
                Label wt = Ui.Label("Не подготовлены обязательные предметы (" + missingMandatory.Count + ")", 9.5f, Theme.Current.Warn, true);
                wt.Location = new Point(14, 10);
                warn.Controls.Add(wt);
                Label ws = Ui.Label(string.Join("  ·  ", names.ToArray()), 8.5f, Theme.Current.Text, false);
                ws.Location = new Point(14, 32);
                ws.MaximumSize = new Size(cardWidth - 28, 0);
                warn.Controls.Add(ws);
                warn.Height = 46 + ws.PreferredHeight;
                _checkScroll.Flow.Controls.Add(warn);
            }

            // Conflicts card
            if (_current.Conflicts.Count > 0)
            {
                CardPanel conf = Ui.Card();
                conf.Width = cardWidth;
                conf.BackColor = Ui.Mix(Theme.Current.Panel, Theme.Current.Bad, 0.11f);
                conf.BorderColor = Theme.Current.Bad;
                conf.Margin = new Padding(0, 0, 0, 10);
                int y = 12;
                Label ct = Ui.Label("Обнаружены конфликты (" + _current.Conflicts.Count + ")", 10f, Theme.Current.Bad, true);
                ct.Location = new Point(14, y);
                conf.Controls.Add(ct);
                y += 26;
                for (int i = 0; i < _current.Conflicts.Count; i++)
                {
                    RaidConflict rc = _current.Conflicts[i];
                    string tag = rc.IsHard ? "[Жёсткий конфликт] " : "[Можно решить в рейде] ";
                    Label cl = Ui.Label(tag + rc.Title + ": " + rc.Explanation, 8.5f, Theme.Current.Text, false);
                    cl.Location = new Point(14, y);
                    cl.MaximumSize = new Size(cardWidth - 28, 0);
                    conf.Controls.Add(cl);
                    y += cl.PreferredHeight + 6;
                }
                Button splitBtn = Ui.Button("Разделить на совместимые рейды →", 248);
                splitBtn.Location = new Point(14, y + 2);
                splitBtn.Click += delegate { SwitchTab(3); };
                conf.Controls.Add(splitBtn);
                conf.Height = y + 46;
                _checkScroll.Flow.Controls.Add(conf);
            }

            // Group items by 8 checklist categories
            for (int c = 0; c < 8; c++)
            {
                ChecklistCategory cat = (ChecklistCategory)c;
                List<RaidRequirementItem> items = new List<RaidRequirementItem>();
                int catPrep = 0;
                for (int i = 0; i < _current.Items.Count; i++)
                {
                    if (_current.Items[i].Category != cat) continue;
                    items.Add(_current.Items[i]);
                    if (Host.Prep.PreparedKeys.Contains(_current.Items[i].PreparedKey)) catPrep++;
                }
                if (items.Count == 0) continue;

                string catKey = "cat:" + c;
                bool collapsed = Host.Prep.CollapsedCategories.Contains(catKey);

                // Category header bar
                Panel hdr = new Panel();
                hdr.Width = cardWidth;
                hdr.Height = 36;
                hdr.BackColor = Theme.Current.PanelAlt;
                hdr.Margin = new Padding(0, 4, 0, 4);
                hdr.Cursor = Cursors.Hand;

                Label catLbl = Ui.Label(
                    (collapsed ? "▸  " : "▾  ") + RaidRequirements.CategoryGlyph(cat) + "  " +
                    RaidRequirements.CategoryTitle(cat) + "   (" + catPrep + "/" + items.Count + ")",
                    9.5f, Theme.Current.Text, true);
                catLbl.Location = new Point(12, 8);
                catLbl.Click += delegate { ToggleCategoryCollapse(catKey); };
                hdr.Controls.Add(catLbl);
                hdr.Click += delegate { ToggleCategoryCollapse(catKey); };

                bool allDone = catPrep == items.Count;
                Button markAll = Ui.Button(allDone ? "Снять отметки" : "Отметить всё", 118);
                markAll.Height = 26;
                markAll.Location = new Point(cardWidth - 128, 5);
                markAll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                List<RaidRequirementItem> capturedItems = items;
                bool targetState = !allDone;
                markAll.Click += delegate
                {
                    for (int k = 0; k < capturedItems.Count; k++)
                    {
                        if (targetState) Host.Prep.PreparedKeys.Add(capturedItems[k].PreparedKey);
                        else Host.Prep.PreparedKeys.Remove(capturedItems[k].PreparedKey);
                    }
                    Host.Prep.Save();
                    Recalculate();
                };
                hdr.Controls.Add(markAll);
                _checkScroll.Flow.Controls.Add(hdr);

                if (collapsed) continue;

                FlowLayoutPanel grid = new FlowLayoutPanel();
                grid.Width = cardWidth;
                grid.AutoSize = true;
                grid.WrapContents = true;
                grid.BackColor = Theme.Current.Bg;
                grid.Margin = new Padding(0, 0, 0, 8);

                int itemW = cardWidth > 760 ? (cardWidth - 14) / 2 : cardWidth;
                for (int i = 0; i < items.Count; i++)
                {
                    PrepItemCard card = new PrepItemCard(items[i], Host.Prep.PreparedKeys.Contains(items[i].PreparedKey));
                    card.Width = itemW;
                    RaidRequirementItem captured = items[i];
                    card.ToggleClicked += delegate
                    {
                        if (Host.Prep.PreparedKeys.Contains(captured.PreparedKey))
                            Host.Prep.PreparedKeys.Remove(captured.PreparedKey);
                        else
                            Host.Prep.PreparedKeys.Add(captured.PreparedKey);
                        Host.Prep.Save();
                        Recalculate();
                    };
                    card.InspectClicked += delegate
                    {
                        if (!string.IsNullOrEmpty(captured.ItemId)) Host.OpenItem(captured.ItemId);
                    };
                    grid.Controls.Add(card);
                }
                _checkScroll.Flow.Controls.Add(grid);
            }

            _checkScroll.Attach(_checkScroll.Flow);
            _checkScroll.Relayout();
            _checkScroll.ResumeLayout();
        }

        void ToggleCategoryCollapse(string catKey)
        {
            if (Host.Prep.CollapsedCategories.Contains(catKey)) Host.Prep.CollapsedCategories.Remove(catKey);
            else Host.Prep.CollapsedCategories.Add(catKey);
            Host.Prep.Save();
            RebuildChecklistCards();
        }

        void RebuildInventoryLists()
        {
            _invSourceLbl.Text = "Режим: " + Host.Prep.Mode.ToUpperInvariant() + "  ·  Источник: " + Host.Prep.CurrentInventorySource();
            string search = _invSearch.Text.Trim();

            Dictionary<string, int> inv = Host.Prep.CurrentInventory();
            List<Row> invRows = new List<Row>();
            HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Show current raid needed items first, then other owned items
            if (_current != null)
            {
                for (int i = 0; i < _current.Items.Count; i++)
                {
                    RaidRequirementItem it = _current.Items[i];
                    if (string.IsNullOrEmpty(it.ItemId) || !shown.Add(it.ItemId)) continue;
                    if (search.Length > 0 && it.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int owned = Host.Prep.GetOwned(it.ItemId);
                    Row r = new Row();
                    r.Title = it.Name;
                    string sub = "Нужно: ×" + it.Quantity + "  ·  В наличии: " + owned;
                    if (it.MaxUses > 0) sub += "  ·  Использ.: " + Host.Prep.GetKeyUses(it.ItemId, it.MaxUses) + "/" + it.MaxUses;
                    r.Subtitle = sub;
                    r.Right = owned >= it.Quantity ? "Хватает" : "Не хватает " + (it.Quantity - owned);
                    r.Badge = owned > 0 ? "×" + owned : "0";
                    r.BadgeColor = owned >= it.Quantity ? Theme.Current.Good : Theme.Current.Warn;
                    r.IconId = it.ItemId;
                    r.Tag = it.ItemId;
                    invRows.Add(r);
                }
            }
            foreach (KeyValuePair<string, int> kv in inv)
            {
                if (!shown.Add(kv.Key)) continue;
                Item info = Host.Data.FindItem(kv.Key);
                string name = info != null ? info.Name : kv.Key;
                if (search.Length > 0 && name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Row r = new Row();
                r.Title = name;
                r.Subtitle = "В личном инвентаре (" + Host.Prep.Mode.ToUpperInvariant() + ")";
                r.Badge = "×" + kv.Value;
                r.BadgeColor = Theme.Current.Accent;
                r.IconId = kv.Key;
                r.Tag = kv.Key;
                invRows.Add(r);
            }
            _invList.SetRows(invRows);

            // Shopping list (only ToBuyCount > 0)
            List<Row> shopRows = new List<Row>();
            long buyTotal = 0;
            int missingPrice = 0;
            if (_current != null)
            {
                for (int i = 0; i < _current.Items.Count; i++)
                {
                    RaidRequirementItem it = _current.Items[i];
                    if (it.Priority == ReqPriority.Incompatible || it.ToBuyCount <= 0) continue;
                    Row r = new Row();
                    r.Title = it.Name;
                    r.Subtitle = RaidRequirements.CategoryTitle(it.Category) + "  ·  докупить ×" + it.ToBuyCount;
                    if (it.HasPrice)
                    {
                        long line = it.UnitPrice * it.ToBuyCount;
                        buyTotal += line;
                        r.Right = Ui.Money(line);
                    }
                    else
                    {
                        missingPrice++;
                        r.Right = "нет цены";
                    }
                    r.Badge = it.Priority == ReqPriority.Mandatory ? "Обязат." : "Рек.";
                    r.BadgeColor = it.Priority == ReqPriority.Mandatory ? Theme.Current.Bad : Theme.Current.Muted;
                    r.IconId = it.ItemId;
                    r.Tag = it;
                    shopRows.Add(r);
                }
            }
            _shopList.SetRows(shopRows);
            _shopTotalLbl.Text = "Итого к покупке: " + Ui.Money(buyTotal) +
                (missingPrice > 0 ? "  (+ " + missingPrice + " поз. без цены)" : "");
        }

        void EditInventoryRow(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            Item info = Host.Data.FindItem(itemId);
            ItemProps ip;
            Host.Data.ItemProps.TryGetValue(itemId, out ip);
            int maxUse = ip != null ? ip.MaxUsage : 0;

            using (InventoryEditDialog dlg = new InventoryEditDialog(info != null ? info.Name : itemId,
                Host.Prep.Mode, Host.Prep.GetOwned(itemId), maxUse,
                maxUse > 0 ? Host.Prep.GetKeyUses(itemId, maxUse) : 0))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Host.Prep.SetOwned(itemId, dlg.Quantity);
                if (maxUse > 0) Host.Prep.SetKeyUses(itemId, dlg.Uses);
                Host.Prep.Save();
                Recalculate();
            }
        }

        void AddInventoryItemDialog()
        {
            using (InventoryPickerDialog dlg = new InventoryPickerDialog(Host.Data, Host.Prep.Mode))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string chosenId = dlg.SelectedItemId;
                if (!string.IsNullOrEmpty(chosenId)) EditInventoryRow(chosenId);
            }
        }

        void ImportSptInventory()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Профиль SPT (user/profiles/*.json)";
                dlg.Filter = "Профиль SPT (*.json)|*.json|Все файлы (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Dictionary<string, int> counts;
                string report;
                int n = SptImport.ImportInventory(dlg.FileName, Host.Data, out counts, out report);
                if (n > 0)
                {
                    Host.Prep.Mode = "spt";
                    Dictionary<string, int> target = Host.Prep.CurrentInventory();
                    target.Clear();
                    foreach (KeyValuePair<string, int> kv in counts) target[kv.Key] = kv.Value;
                    Host.Prep.InventorySourceByMode["spt"] = "импорт SPT (" + Path.GetFileName(dlg.FileName) + ")";
                    Host.Prep.Save();
                    SetMode("spt");
                }
                MessageBox.Show(report, "Импорт инвентаря SPT", MessageBoxButtons.OK,
                    n > 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        void RebuildQuestPicker()
        {
            string mk = Host.Prep.SelectedMap;
            List<Row> rows = new List<Row>();
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (Host.St.GetQuest(q.Id) == 2) continue;
                if (!string.Equals(q.MapKey, mk, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(q.MapKey, "any", StringComparison.OrdinalIgnoreCase)) continue;
                bool active = Host.St.GetQuest(q.Id) == 1;
                bool included = ((Host.Prep.AutoIncludeActiveQuests && active) || Host.Prep.SelectedQuests.Contains(q.Id))
                    && !Host.Prep.ExcludedQuests.Contains(q.Id);
                Row r = new Row();
                r.Title = q.Name;
                r.Subtitle = q.Trader + " · " + Ui.QuestStatusText(Host.St.GetQuest(q.Id));
                r.Badge = included ? "В рейде" : "Исключён";
                r.BadgeColor = included ? Theme.Current.Good : Theme.Current.Muted;
                r.ImagePath = PageKit.QuestThumb(q, Host.Data);
                r.Tag = q;
                rows.Add(r);
            }
            _questPickList.SetRows(rows);
            RebuildObjectivePicker();
        }

        void RebuildObjectivePicker()
        {
            Quest q = _questPickList.SelectedTag as Quest;
            List<Row> rows = new List<Row>();
            if (q != null)
            {
                for (int i = 0; i < q.Objectives.Count; i++)
                {
                    QuestObjective o = q.Objectives[i];
                    bool done = RaidRequirements.IsObjectiveDone(Host.St, q, o);
                    bool excl = !string.IsNullOrEmpty(o.Id) && Host.Prep.ExcludedObjectives.Contains(q.Id + "." + o.Id);
                    Row r = new Row();
                    r.Title = o.Text;
                    r.Subtitle = done ? "Уже выполнена" : (excl ? "Исключена из этого рейда" : "Активна для подготовки");
                    r.Badge = done ? "Готово" : (excl ? "Пропуск" : "В рейде");
                    r.BadgeColor = done ? Theme.Current.Good : (excl ? Theme.Current.Warn : Theme.Current.Accent);
                    r.Tag = new KeyValuePair<Quest, QuestObjective>(q, o);
                    rows.Add(r);
                }
            }
            _objPickList.SetRows(rows);
        }

        void ToggleQuestIncluded()
        {
            Quest q = _questPickList.SelectedTag as Quest;
            if (q == null) return;
            bool active = Host.St.GetQuest(q.Id) == 1;
            bool included = ((Host.Prep.AutoIncludeActiveQuests && active) || Host.Prep.SelectedQuests.Contains(q.Id))
                && !Host.Prep.ExcludedQuests.Contains(q.Id);
            if (included)
            {
                Host.Prep.SelectedQuests.Remove(q.Id);
                Host.Prep.ExcludedQuests.Add(q.Id);
            }
            else
            {
                Host.Prep.ExcludedQuests.Remove(q.Id);
                Host.Prep.SelectedQuests.Add(q.Id);
            }
            Host.Prep.Save();
            Recalculate();
        }

        void ToggleObjectiveExcluded()
        {
            if (_objPickList.SelectedTag == null) return;
            KeyValuePair<Quest, QuestObjective> pair = (KeyValuePair<Quest, QuestObjective>)_objPickList.SelectedTag;
            if (string.IsNullOrEmpty(pair.Value.Id)) return;
            string key = pair.Key.Id + "." + pair.Value.Id;
            if (Host.Prep.ExcludedObjectives.Contains(key)) Host.Prep.ExcludedObjectives.Remove(key);
            else Host.Prep.ExcludedObjectives.Add(key);
            Host.Prep.Save();
            Recalculate();
        }

        void RebuildPlanner()
        {
            FleaPrices flea = Host.GetPrepPrices(Host.Prep.Mode);
            _batches = MultiRaidPlanner.BuildPlan(Host.Data, Host.St, Host.Prep, flea);
            List<Row> rows = new List<Row>();
            for (int i = 0; i < _batches.Count; i++)
            {
                MultiRaidBatch b = _batches[i];
                Row r = new Row();
                r.Title = b.Index + ". " + b.Name;
                r.Subtitle = b.Quests.Count + " квест(а) · " + b.RemainingObjectives + " целей · разблокирует: " + b.UnlocksScore;
                if (b.SplitReason.Length > 0) r.Subtitle += " · " + b.SplitReason;
                r.Right = b.Analysis != null ? Ui.Money(b.Analysis.Costs.ToBuyCost) : "";
                r.Badge = b.Analysis != null && b.Analysis.Conflicts.Count > 0 ? "Конфл." : "Совм.";
                r.BadgeColor = b.Analysis != null && b.Analysis.Conflicts.Count > 0 ? Theme.Current.Warn : Theme.Current.Good;
                r.Tag = b;
                rows.Add(r);
            }
            _batchList.SetRows(rows);
            ShowSelectedBatch();

            List<Row> sRows = new List<Row>();
            for (int i = 0; i < Host.Prep.PlannedRaids.Count; i++)
            {
                PlannedRaid pr = Host.Prep.PlannedRaids[i];
                Row r = new Row();
                r.Title = pr.Name;
                r.Subtitle = Host.Data.MapTitle(pr.MapKey) + " · квестов: " + pr.QuestIds.Count +
                    (pr.ExtractName.Length > 0 ? " · выход: " + pr.ExtractName : "");
                r.Tag = pr;
                sRows.Add(r);
            }
            _savedPlanList.SetRows(sRows);
        }

        void ShowSelectedBatch()
        {
            MultiRaidBatch b = _batchList.SelectedTag as MultiRaidBatch;
            if (b == null)
            {
                _batchDetailLbl.Text = "Выберите запланированный рейд слева, чтобы увидеть чек-лист и маршрут.";
                _batchItemsList.SetRows(new List<Row>());
                _batchRouteList.SetRows(new List<Row>());
                return;
            }
            List<string> qNames = new List<string>();
            for (int i = 0; i < b.Quests.Count; i++) qNames.Add(b.Quests[i].Name);
            _batchDetailLbl.Text = b.Name + "  ·  Квесты: " + string.Join(", ", qNames.ToArray()) + "\n" +
                "Оценка покупки: " + Ui.Money(b.Analysis.Costs.ToBuyCost) + "  ·  Суммарная стоимость: " + Ui.Money(b.Analysis.Costs.TotalLoadoutValue);

            List<Row> iRows = new List<Row>();
            for (int i = 0; i < b.Analysis.Items.Count; i++)
            {
                RaidRequirementItem it = b.Analysis.Items[i];
                if (it.Priority == ReqPriority.Optional && it.Kind == ReqKind.RecommendedLoadout) continue;
                Row r = new Row();
                r.Title = it.Name + " ×" + it.Quantity;
                r.Subtitle = RaidRequirements.CategoryTitle(it.Category);
                r.Right = it.HasPrice ? Ui.Money(it.UnitPrice * it.Quantity) : "нет цены";
                r.IconId = it.ItemId;
                iRows.Add(r);
            }
            _batchItemsList.SetRows(iRows);

            List<Row> rRows = new List<Row>();
            for (int i = 0; i < b.RouteStops.Count; i++)
            {
                QuestRouteStop st = b.RouteStops[i];
                Row r = new Row();
                r.Title = (i + 1) + ". " + st.Title;
                r.Subtitle = st.Objectives.Count > 0 ? st.Objectives[0].Text : "Квестовая зона";
                rRows.Add(r);
            }
            _batchRouteList.SetRows(rRows);
        }

        void LoadSelectedBatchToPrep()
        {
            MultiRaidBatch b = _batchList.SelectedTag as MultiRaidBatch;
            if (b == null) return;
            ApplyBatchSelection(b.MapKey, b.ExtractName, b.Quests);
        }

        void SaveSelectedBatch()
        {
            MultiRaidBatch b = _batchList.SelectedTag as MultiRaidBatch;
            if (b == null) return;
            PlannedRaid pr = new PlannedRaid();
            pr.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            pr.Name = b.Name;
            pr.MapKey = b.MapKey;
            pr.ExtractName = b.ExtractName;
            for (int i = 0; i < b.Quests.Count; i++) pr.QuestIds.Add(b.Quests[i].Id);
            Host.Prep.PlannedRaids.Add(pr);
            Host.Prep.Save();
            RebuildPlanner();
        }

        void SaveCurrentAsPlannedRaid()
        {
            if (_current == null || _current.IncludedQuests.Count == 0)
            {
                MessageBox.Show("Сначала выберите хотя бы одно задание для рейда.", "Сохранить рейд");
                return;
            }
            string defName = _current.MapTitle + " · " + _current.IncludedQuests.Count + " квеста";
            string name = PromptText("Название запланированного рейда", "Введите имя плана:", defName);
            if (string.IsNullOrEmpty(name)) return;
            PlannedRaid pr = new PlannedRaid();
            pr.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            pr.Name = name;
            pr.MapKey = _current.MapKey;
            pr.ExtractName = _current.ExtractName;
            for (int i = 0; i < _current.IncludedQuests.Count; i++) pr.QuestIds.Add(_current.IncludedQuests[i].Id);
            Host.Prep.PlannedRaids.Add(pr);
            Host.Prep.Save();
            Host.Notify("План рейда «" + name + "» сохранён.");
            if (_activeTab == 3) RebuildPlanner();
        }

        void LoadSavedPlan()
        {
            PlannedRaid pr = _savedPlanList.SelectedTag as PlannedRaid;
            if (pr == null) return;
            List<Quest> qs = new List<Quest>();
            for (int i = 0; i < pr.QuestIds.Count; i++)
            {
                Quest q = Host.Data.FindQuest(pr.QuestIds[i]);
                if (q != null) qs.Add(q);
            }
            ApplyBatchSelection(pr.MapKey, pr.ExtractName, qs);
        }

        void DeleteSavedPlan()
        {
            PlannedRaid pr = _savedPlanList.SelectedTag as PlannedRaid;
            if (pr == null) return;
            Host.Prep.PlannedRaids.Remove(pr);
            Host.Prep.Save();
            RebuildPlanner();
        }

        void ApplyBatchSelection(string mapKey, string extractName, List<Quest> batchQuests)
        {
            if (!string.IsNullOrEmpty(mapKey) && mapKey != "any")
                Host.Prep.SelectedMap = mapKey;
            Host.Prep.SelectedExtract = extractName ?? "";
            Host.Prep.SelectedQuests.Clear();
            Host.Prep.ExcludedQuests.Clear();

            HashSet<string> want = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < batchQuests.Count; i++)
            {
                want.Add(batchQuests[i].Id);
                Host.Prep.SelectedQuests.Add(batchQuests[i].Id);
            }
            // Exclude other active quests on this map so only the batch is prepared
            for (int i = 0; i < Host.Data.Quests.Count; i++)
            {
                Quest q = Host.Data.Quests[i];
                if (Host.St.GetQuest(q.Id) == 1 &&
                    string.Equals(q.MapKey, Host.Prep.SelectedMap, StringComparison.OrdinalIgnoreCase) &&
                    !want.Contains(q.Id))
                    Host.Prep.ExcludedQuests.Add(q.Id);
            }
            Host.Prep.Save();
            OnShow();
            SwitchTab(0);
        }

        void EditBudget()
        {
            string val = PromptText("Максимальный бюджет на рейд", "Введите лимит в рублях (0 — без ограничений):",
                Host.Prep.MaxBudget.ToString(CultureInfo.InvariantCulture));
            if (val == null) return;
            long b;
            if (long.TryParse(val.Replace(" ", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out b) && b >= 0)
            {
                Host.Prep.MaxBudget = b;
                Host.Prep.Save();
                OnShow();
            }
        }

        void ManagePresets()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Управление пресетами снаряжения";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.None;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(620, 420);
                dlg.Padding = new Padding(1);
                dlg.Paint += delegate(object sender, PaintEventArgs e) { using (Pen p = new Pen(Theme.Current.Border)) e.Graphics.DrawRectangle(p, 0, 0, dlg.Width - 1, dlg.Height - 1); };
                dlg.BackColor = Theme.Current.Bg;
                dlg.ForeColor = Theme.Current.Text;
                dlg.Font = Ui.FontRegular(9.5f);

                Label title = new Label(); title.Text = "Пресеты снаряжения"; title.Font = Ui.FontBold(14f); title.ForeColor = Theme.Current.Text;
                title.Location = new Point(22, 18); title.Size = new Size(510, 30); dlg.Controls.Add(title);
                Label hint = new Label(); hint.Text = "Выберите сохранённую сборку или создайте новую"; hint.ForeColor = Theme.Current.Muted;
                hint.Font = Ui.FontRegular(9f); hint.Location = new Point(22, 52); hint.Size = new Size(500, 22); dlg.Controls.Add(hint);
                Button dismiss = Ui.Button("×", 36); dismiss.Location = new Point(564, 14); dismiss.AccessibleName = "Закрыть";
                dismiss.DialogResult = DialogResult.Cancel; dlg.Controls.Add(dismiss); dlg.CancelButton = dismiss;
                ListBox lb = new ListBox();
                lb.Location = new Point(22, 88);
                lb.Size = new Size(370, 290);
                lb.BackColor = Theme.Current.Panel;
                lb.ForeColor = Theme.Current.Text;
                lb.BorderStyle = BorderStyle.FixedSingle;
                lb.DrawMode = DrawMode.OwnerDrawFixed; lb.ItemHeight = 42; lb.IntegralHeight = false;
                lb.DrawItem += delegate(object sender, DrawItemEventArgs e)
                {
                    bool selected = (e.State & DrawItemState.Selected) != 0;
                    using (SolidBrush bg = new SolidBrush(selected ? Theme.Current.PanelAlt : Theme.Current.Panel)) e.Graphics.FillRectangle(bg, e.Bounds);
                    if (e.Index >= 0 && e.Index < lb.Items.Count)
                    {
                        if (selected) using (SolidBrush accent = new SolidBrush(Theme.Current.Accent)) e.Graphics.FillRectangle(accent, e.Bounds.X + 2, e.Bounds.Y + 7, 3, e.Bounds.Height - 14);
                        Rectangle text = new Rectangle(e.Bounds.X + 14, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 22), e.Bounds.Height);
                        TextRenderer.DrawText(e.Graphics, lb.Items[e.Index].ToString(), Ui.FontRegular(9.5f), text, selected ? Theme.Current.Text : Theme.Current.Muted,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    }
                    if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
                };
                dlg.Controls.Add(lb);
                Label empty = new Label(); empty.Location = lb.Location; empty.Size = lb.Size; empty.BackColor = Theme.Current.Panel;
                empty.ForeColor = Theme.Current.Muted; empty.Font = Ui.FontRegular(9f); empty.TextAlign = ContentAlignment.MiddleCenter;
                empty.Text = "Пока нет сохранённых сборок.\nНажмите «Сохранить текущую»."; dlg.Controls.Add(empty); empty.BringToFront();

                Action reload = delegate
                {
                    lb.Items.Clear();
                    foreach (CustomLoadoutPreset cp in Host.Prep.CustomPresets.Values)
                        lb.Items.Add(new KeyLabel(cp.Id, cp.Name));
                    empty.Visible = lb.Items.Count == 0;
                    lb.Visible = lb.Items.Count > 0;
                };
                reload();

                Button saveCur = Ui.AccentButton("Сохранить текущую", 188);
                saveCur.Location = new Point(410, 88);
                saveCur.Click += delegate
                {
                    string name = PromptText("Новый пресет", "Название пресета:", "Моя сборка");
                    if (string.IsNullOrEmpty(name)) return;
                    CustomLoadoutPreset cp = CaptureCurrentAsPreset(name);
                    Host.Prep.CustomPresets[cp.Id] = cp;
                    Host.Prep.ActivePreset = "custom:" + cp.Id;
                    Host.Prep.Save();
                    reload();
                };
                dlg.Controls.Add(saveCur);

                Button dup = Ui.Button("Дублировать", 188);
                dup.Location = new Point(410, 130);
                dup.Click += delegate
                {
                    KeyLabel kl = lb.SelectedItem as KeyLabel;
                    if (kl == null) return;
                    CustomLoadoutPreset src;
                    if (!Host.Prep.CustomPresets.TryGetValue(kl.Key, out src)) return;
                    CustomLoadoutPreset copy = CaptureCurrentAsPreset(src.Name + " (копия)");
                    copy.ArmorId = src.ArmorId; copy.HelmetId = src.HelmetId; copy.HeadsetId = src.HeadsetId;
                    copy.RigId = src.RigId; copy.BackpackId = src.BackpackId; copy.WeaponId = src.WeaponId;
                    copy.AmmoId = src.AmmoId; copy.ExtraItemIds.AddRange(src.ExtraItemIds);
                    Host.Prep.CustomPresets[copy.Id] = copy;
                    Host.Prep.Save();
                    reload();
                };
                dlg.Controls.Add(dup);

                Button ren = Ui.Button("Переименовать", 188);
                ren.Location = new Point(410, 172);
                ren.Click += delegate
                {
                    KeyLabel kl = lb.SelectedItem as KeyLabel;
                    if (kl == null) return;
                    CustomLoadoutPreset cp;
                    if (!Host.Prep.CustomPresets.TryGetValue(kl.Key, out cp)) return;
                    string n = PromptText("Переименовать пресет", "Новое название:", cp.Name);
                    if (string.IsNullOrEmpty(n)) return;
                    cp.Name = n;
                    Host.Prep.Save();
                    reload();
                };
                dlg.Controls.Add(ren);

                Button del = Ui.Button("Удалить", 188);
                del.Location = new Point(410, 214);
                del.Click += delegate
                {
                    KeyLabel kl = lb.SelectedItem as KeyLabel;
                    if (kl == null) return;
                    Host.Prep.CustomPresets.Remove(kl.Key);
                    if (Host.Prep.ActivePreset == "custom:" + kl.Key) Host.Prep.ActivePreset = "balanced";
                    Host.Prep.Save();
                    reload();
                };
                dlg.Controls.Add(del);

                Button close = Ui.Button("Закрыть", 188);
                close.Location = new Point(410, 344);
                close.DialogResult = DialogResult.OK;
                dlg.Controls.Add(close);
                EventHandler updateActions = delegate { bool selected = lb.SelectedItem != null; dup.Enabled = selected; ren.Enabled = selected; del.Enabled = selected; };
                lb.SelectedIndexChanged += updateActions; updateActions(lb, EventArgs.Empty);

                dlg.ShowDialog(this);
                OnShow();
            }
        }

        CustomLoadoutPreset CaptureCurrentAsPreset(string name)
        {
            CustomLoadoutPreset cp = new CustomLoadoutPreset();
            cp.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            cp.Name = name;
            if (_current != null)
            {
                for (int i = 0; i < _current.Items.Count; i++)
                {
                    RaidRequirementItem it = _current.Items[i];
                    if (string.IsNullOrEmpty(it.ItemId)) continue;
                    if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatWeapon) && cp.WeaponId.Length == 0) cp.WeaponId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatAmmo) && cp.AmmoId.Length == 0) cp.AmmoId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatArmor) && cp.ArmorId.Length == 0) cp.ArmorId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatHeadwear) && cp.HelmetId.Length == 0) cp.HelmetId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatHeadphones) && cp.HeadsetId.Length == 0) cp.HeadsetId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatVest) && cp.RigId.Length == 0) cp.RigId = it.ItemId;
                    else if (Host.Data.IsInCategory(it.ItemId, RaidRequirements.CatBackpack) && cp.BackpackId.Length == 0) cp.BackpackId = it.ItemId;
                }
            }
            return cp;
        }

        string PromptText(string title, string caption, string initial)
        {
            using (TextPromptDialog dlg = new TextPromptDialog(title, caption, initial))
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.Value : null;
        }

        sealed class KeyLabel
        {
            public readonly string Key, Label;
            public KeyLabel(string k, string l) { Key = k; Label = l; }
            public override string ToString() { return Label; }
        }
    }

    sealed class PrepItemCard : Control
    {
        public readonly RaidRequirementItem Item;
        public readonly bool Prepared;
        public event EventHandler ToggleClicked;
        public event EventHandler InspectClicked;
        Image _icon;
        bool _asked;
        bool _hover;

        public PrepItemCard(RaidRequirementItem item, bool prepared)
        {
            Item = item;
            Prepared = prepared;
            Height = 76;
            Margin = new Padding(0, 0, 6, 6);
            Cursor = Cursors.Hand;
            BackColor = Theme.Current.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Right && InspectClicked != null) InspectClicked(this, EventArgs.Empty);
            else if (ToggleClicked != null) ToggleClicked(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

            Color bg = Prepared
                ? Ui.Mix(Theme.Current.Panel, Theme.Current.Good, 0.08f)
                : (Item.Priority == ReqPriority.Incompatible
                    ? Ui.Mix(Theme.Current.Panel, Theme.Current.Bad, 0.10f)
                    : (_hover ? Theme.Current.PanelAlt : Theme.Current.Panel));
            Color border = Prepared ? Ui.A(Theme.Current.Good, 130)
                : (Item.Priority == ReqPriority.Incompatible ? Theme.Current.Bad
                : (_hover ? Ui.A(Theme.Current.Accent, 110) : Theme.Current.Border));

            Ui.FillRound(g, r, 8, bg);
            Ui.DrawRound(g, r, 8, border, 1f);

            // Icon box
            Rectangle ir = new Rectangle(10, 14, 48, 48);
            Ui.FillRound(g, ir, 6, Ui.A(Theme.Current.Bg, 130));
            if (_icon == null && !string.IsNullOrEmpty(Item.ItemId))
            {
                _icon = IconCache.GetCached(Item.ItemId);
                if (_icon == null && !_asked)
                {
                    _asked = true;
                    IconCache.LoadAsync(Item.ItemId, this, delegate(Image img) { _icon = img; Invalidate(); });
                }
            }
            if (_icon != null) Ui.DrawContain(g, _icon, new Rectangle(ir.X + 4, ir.Y + 4, ir.Width - 8, ir.Height - 8));
            else
            {
                using (Bitmap ph = IconCache.Placeholder(Item.Name, 36))
                    Ui.DrawContain(g, ph, new Rectangle(ir.X + 6, ir.Y + 6, ir.Width - 12, ir.Height - 12));
            }

            // Text area
            int tx = 68;
            int rightPad = 112;
            string title = Item.Name + (Item.Quantity > 1 ? "  ×" + Item.Quantity : "");
            TextRenderer.DrawText(g, title, Ui.FontBold(9f),
                new Rectangle(tx, 9, Math.Max(40, Width - tx - rightPad), 20),
                Prepared ? Theme.Current.Muted : Theme.Current.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string meta = Item.IsReusable ? "Многоразовый" : "Расходник";
            if (Item.IsFindInRaid) meta = Item.OnlyFir ? "Найти в рейде (FIR)" : "Найти в рейде";
            else if (Item.IsHandover && !Item.IsBringInRaid) meta = "Сдать торговцу";
            if (!string.IsNullOrEmpty(Item.Note)) meta += " · " + Item.Note;
            if (Item.Alternatives.Count > 0) meta += " · или: " + Item.Alternatives[0];
            TextRenderer.DrawText(g, meta, Ui.FontRegular(8f),
                new Rectangle(tx, 30, Math.Max(40, Width - tx - rightPad), 18), Theme.Current.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string qText = "";
            if (Item.Sources.Count > 0)
            {
                qText = Item.Sources[0].QuestName;
                if (Item.Sources.Count > 1) qText += " (+" + (Item.Sources.Count - 1) + ")";
            }
            if (Item.OwnedCount > 0)
                qText = (qText.Length > 0 ? qText + "  ·  " : "") + "Есть: " + Item.OwnedCount;
            if (Item.MaxUses > 0)
                qText += " · Исп. " + Item.RemainingUses + "/" + Item.MaxUses;
            TextRenderer.DrawText(g, qText, Ui.FontRegular(7.8f),
                new Rectangle(tx, 49, Math.Max(40, Width - tx - rightPad), 17), Theme.Current.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // Right side: price + status chip + checkbox
            string price = Item.HasPrice ? Ui.Money(Item.UnitPrice * Item.Quantity) : "нет цены";
            TextRenderer.DrawText(g, price, Ui.FontRegular(8.2f),
                new Rectangle(Width - 110, 10, 74, 18), Item.HasPrice ? Theme.Current.Text : Theme.Current.Warn,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            string pText = Item.Priority == ReqPriority.Mandatory ? "Обязат."
                : (Item.Priority == ReqPriority.Recommended ? "Реком."
                : (Item.Priority == ReqPriority.Incompatible ? "Конфл." : "Опц."));
            Color pCol = Item.Priority == ReqPriority.Mandatory ? Theme.Current.Bad
                : (Item.Priority == ReqPriority.Recommended ? Theme.Current.Accent
                : (Item.Priority == ReqPriority.Incompatible ? Theme.Current.Bad : Theme.Current.Muted));
            Ui.DrawChip(g, new Rectangle(Width - 102, 42, 66, 20), pText, pCol, Ui.A(pCol, 32), Ui.FontBold(7.6f));

            Rectangle cb = new Rectangle(Width - 28, 28, 18, 18);
            if (Prepared)
            {
                Ui.FillRound(g, cb, 5, Theme.Current.Good);
                using (Pen p = new Pen(Theme.Current.OnAccent, 2f))
                {
                    g.DrawLine(p, cb.X + 4, cb.Y + 9, cb.X + 7, cb.Y + 12);
                    g.DrawLine(p, cb.X + 7, cb.Y + 12, cb.X + 14, cb.Y + 5);
                }
            }
            else
            {
                Ui.DrawRound(g, cb, 5, Ui.A(Theme.Current.Text, 85), 1.4f);
            }
        }
    }
}
