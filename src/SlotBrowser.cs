using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace OpenRaid
{
    class WeaponSlot
    {
        public string Owner, Name;
        public bool Required;
        public string InstalledName;
        public List<string> Allowed = new List<string>();
        public override string ToString()
        {
            return SlotBrowser.SlotName(Name) + (Required ? " · обязательный" : "") +
                (string.IsNullOrEmpty(InstalledName) ? " · пусто" : " · " + InstalledName);
        }
    }

    class SlotBrowser : Form
    {
        readonly MainForm _host;
        readonly Dictionary<string, List<WeaponSlot>> _slots = new Dictionary<string, List<WeaponSlot>>(StringComparer.OrdinalIgnoreCase);
        class BrowserLocation { public string Owner, Path; }
        class InstalledRow { public string Path, Name; public override string ToString() { return Name; } }
        readonly Stack<BrowserLocation> _history = new Stack<BrowserLocation>();
        readonly WeaponAssembly _assembly;
        readonly ListBox _slotList, _partList, _assemblyList;
        readonly TextBox _search;
        readonly Label _heading, _status;
        readonly Button _back, _children, _item, _remove;
        readonly string _rootId;
        readonly WeaponSpec _spec;
        string _owner, _path = "";

        public SlotBrowser(MainForm host, string owner) : this(host, owner, null) { }

        public SlotBrowser(MainForm host, string owner, WeaponSpec spec)
        {
            _host = host; _owner = owner; _rootId = owner; _spec = spec;
            _assembly = new WeaponAssembly(owner, Path.Combine(host.Data.DataDir, "weapon_conflicts.tsv"));
            string path = Path.Combine(host.Data.DataDir, "weapon_slots.tsv");
            if (File.Exists(path))
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string[] p = line.Split('\t'); if (p.Length < 4) continue;
                    WeaponSlot slot = new WeaponSlot { Owner = p[0], Name = p[1], Required = p[2] == "1" };
                    if (p[3].Length > 0) slot.Allowed.AddRange(p[3].Split(','));
                    List<WeaponSlot> list; if (!_slots.TryGetValue(slot.Owner, out list)) _slots[slot.Owner] = list = new List<WeaponSlot>();
                    list.Add(slot);
                }
            Text = "Сборка по слотам"; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1120, 680); MinimumSize = new Size(820, 480);
            BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text; Font = Ui.FontRegular(9.5f);
            TableLayoutPanel root = new TableLayoutPanel(); root.Dock = DockStyle.Fill; root.Padding = new Padding(16);
            root.ColumnCount = 1; root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82)); Controls.Add(root);
            _heading = new Label(); _heading.Dock = DockStyle.Fill; _heading.Font = Ui.FontBold(14); _heading.ForeColor = Theme.Current.Text;
            root.Controls.Add(_heading, 0, 0);
            FlowLayoutPanel bar = new FlowLayoutPanel(); bar.Dock = DockStyle.Fill; bar.WrapContents = false;
            _back = Ui.Button("← Назад", 100); _back.Click += delegate { if (_history.Count > 0) { BrowserLocation location = _history.Pop(); _owner = location.Owner; _path = location.Path; RefreshOwner(); } }; bar.Controls.Add(_back);
            Label searchLabel = Ui.Label("Поиск:", 9, Theme.Current.Muted, false);
            searchLabel.Margin = new Padding(0, 7, 6, 0); bar.Controls.Add(searchLabel);
            _search = Ui.SearchBox(175); _search.TextChanged += delegate { RefreshParts(); }; bar.Controls.Add(_search);
            Button save = Ui.Button("Сохранить", 110); save.Click += delegate { SaveBuild(); }; bar.Controls.Add(save);
            Button load = Ui.Button("Открыть", 110); load.Click += delegate { LoadBuild(); }; bar.Controls.Add(load);
            Button check = Ui.Button("Проверить задание", 150); check.Enabled = spec != null;
            check.Click += delegate { CheckRequirements(); }; bar.Controls.Add(check);
            root.Controls.Add(bar, 0, 1);
            TableLayoutPanel columns = new TableLayoutPanel(); columns.Dock = DockStyle.Fill; columns.ColumnCount = 3; columns.RowCount = 2;
            columns.RowStyles.Add(new RowStyle(SizeType.Absolute, 26)); columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27)); columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33)); root.Controls.Add(columns, 0, 2);
            _slotList = MakeList(); _partList = MakeList(); _slotList.SelectedIndexChanged += delegate { RefreshParts(); };
            _partList.SelectedIndexChanged += delegate { RefreshButtons(); };
            _partList.DoubleClick += delegate { NavigatePart(); };
            columns.Controls.Add(Ui.Label("СЛОТЫ", 8, Theme.Current.Muted, true), 0, 0);
            columns.Controls.Add(Ui.Label("ДОСТУПНЫЕ ДЕТАЛИ", 8, Theme.Current.Muted, true), 1, 0);
            columns.Controls.Add(Ui.Label("ТЕКУЩАЯ СБОРКА", 8, Theme.Current.Muted, true), 2, 0);
            columns.Controls.Add(_slotList, 0, 1); columns.Controls.Add(_partList, 1, 1);
            _assemblyList = MakeList(); _assemblyList.SelectedIndexChanged += delegate { RefreshButtons(); };
            _assemblyList.DoubleClick += delegate { JumpToInstalled(); };
            columns.Controls.Add(_assemblyList, 2, 1);
            TableLayoutPanel bottom = new TableLayoutPanel(); bottom.Dock = DockStyle.Fill; bottom.RowCount = 2; bottom.ColumnCount = 1;
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.Controls.Add(bottom, 0, 3);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill;
            _children = Ui.Button("Установить →", 145); _children.Click += delegate { NavigatePart(); }; actions.Controls.Add(_children);
            _item = Ui.Button("Карточка предмета", 160); _item.Click += delegate { PartRow part = _partList.SelectedItem as PartRow; if (part != null) { Close(); _host.OpenItem(part.Id); } }; actions.Controls.Add(_item);
            _remove = Ui.Button("Убрать из сборки", 155); _remove.Click += delegate {
                InstalledRow row = _assemblyList.SelectedItem as InstalledRow;
                if (row == null) return;
                _assembly.Remove(row.Path);
                _history.Clear(); _path = ""; _owner = owner;
                RefreshOwner(); RefreshAssembly();
            }; actions.Controls.Add(_remove);
            Button standard = Ui.Button("Штатная сборка", 150);
            standard.Click += delegate { LoadStandard(); }; actions.Controls.Add(standard);
            bottom.Controls.Add(actions, 0, 0);
            _status = new Label(); _status.Dock = DockStyle.Fill; _status.ForeColor = Theme.Current.Muted; _status.Font = Ui.FontRegular(8);
            _status.AutoEllipsis = true;
            bottom.Controls.Add(_status, 0, 1);
            RefreshOwner(); RefreshAssembly();
        }

        static ListBox MakeList()
        {
            ListBox box = new ListBox(); box.Dock = DockStyle.Fill; box.BackColor = Theme.Current.Panel;
            box.ForeColor = Theme.Current.Text; box.BorderStyle = BorderStyle.FixedSingle;
            box.IntegralHeight = false; box.DrawMode = DrawMode.OwnerDrawFixed; box.ItemHeight = 30;
            box.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= box.Items.Count) return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                Color background = selected ? Ui.Mix(Theme.Current.Panel, Theme.Current.Accent, 0.18f) :
                    (e.Index % 2 == 0 ? Theme.Current.Panel : Ui.Mix(Theme.Current.Panel, Color.White, 0.02f));
                using (SolidBrush fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
                if (selected) using (SolidBrush accent = new SolidBrush(Theme.Current.Accent))
                    e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);
                Rectangle text = new Rectangle(e.Bounds.X + 9, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 16), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, box.Items[e.Index].ToString(), box.Font, text,
                    selected ? Theme.Current.Text : Theme.Current.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
            };
            ToolTip tip = new ToolTip(); int hovered = -1;
            box.MouseMove += delegate(object sender, MouseEventArgs e) {
                int index = box.IndexFromPoint(e.Location);
                if (index == hovered) return;
                hovered = index; tip.SetToolTip(box, index >= 0 ? box.Items[index].ToString() : "");
            };
            box.MouseLeave += delegate { hovered = -1; tip.SetToolTip(box, ""); };
            box.Disposed += delegate { tip.Dispose(); };
            return box;
        }
        class PartRow
        {
            public string Id, Name;
            public override string ToString() { return Name; }
        }
        public static string SlotName(string name)
        {
            Dictionary<string,string> labels = new Dictionary<string,string> {
                {"mod_pistol_grip","Пистолетная рукоять"},{"mod_magazine","Магазин"},{"mod_reciever","Ствольная коробка"},
                {"mod_stock","Приклад"},{"mod_handguard","Цевьё"},{"mod_barrel","Ствол"},{"mod_muzzle","Дульное устройство"},
                {"mod_gas_block","Газовый блок"},{"mod_sight_rear","Целик"},{"mod_sight_front","Мушка"},
                {"mod_scope","Прицел"},{"mod_mount","Крепление"},{"mod_tactical","Тактический модуль"},
                {"mod_foregrip","Передняя рукоять"},{"mod_charge","Рукоять затвора"}
            };
            string result; return labels.TryGetValue(name, out result) ? result : name;
        }
        void RefreshOwner()
        {
            Item item = _host.Data.FindItem(_owner);
            _heading.Text = item == null ? _owner : item.Name;
            _back.Enabled = _history.Count > 0; _search.Text = ""; _slotList.Items.Clear();
            List<WeaponSlot> slots;
            if (_slots.TryGetValue(_owner, out slots)) foreach (WeaponSlot slot in slots)
            {
                string id;
                string slotPath = _path.Length == 0 ? slot.Name : _path + "/" + slot.Name;
                slot.InstalledName = "";
                if (_assembly.Installed.TryGetValue(slotPath, out id))
                {
                    Item selected = _host.Data.FindItem(id);
                    slot.InstalledName = selected == null ? id : selected.Short;
                    if (string.IsNullOrEmpty(slot.InstalledName)) slot.InstalledName = selected == null ? id : selected.Name;
                }
                _slotList.Items.Add(slot);
            }
            if (_slotList.Items.Count > 0) _slotList.SelectedIndex = 0; else RefreshParts();
        }
        void RefreshParts()
        {
            _partList.Items.Clear(); WeaponSlot slot = _slotList.SelectedItem as WeaponSlot;
            if (slot != null)
            {
                List<PartRow> parts = new List<PartRow>(); string search = _search.Text.Trim();
                foreach (string id in slot.Allowed)
                {
                    Item item = _host.Data.FindItem(id); string name = item == null ? id : item.Name;
                    if (search.Length > 0 && name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 && id.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    parts.Add(new PartRow { Id = id, Name = name });
                }
                parts.Sort(delegate(PartRow a, PartRow b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
                string installed;
                string slotPath = _path.Length == 0 ? slot.Name : _path + "/" + slot.Name;
                _assembly.Installed.TryGetValue(slotPath, out installed);
                foreach (PartRow part in parts)
                {
                    int index = _partList.Items.Add(part);
                    if (string.Equals(part.Id, installed, StringComparison.OrdinalIgnoreCase)) _partList.SelectedIndex = index;
                }
            }
            RefreshButtons();
        }
        void RefreshButtons()
        {
            PartRow part = _partList.SelectedItem as PartRow;
            _children.Enabled = part != null && _slotList.SelectedItem != null;
            _remove.Enabled = _assemblyList.SelectedItem != null;
            _item.Enabled = part != null && _host.Data.FindItem(part.Id) != null;
        }
        void RefreshAssembly()
        {
            _assemblyList.Items.Clear();
            List<string> paths = new List<string>(_assembly.Installed.Keys);
            paths.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                Item item = _host.Data.FindItem(_assembly.Installed[path]);
                string name = item == null ? _assembly.Installed[path] : item.Name;
                int level = path.Split('/').Length - 1;
                _assemblyList.Items.Add(new InstalledRow { Path = path, Name = new string(' ', level * 2) + "• " + name });
            }
            RefreshButtons();
            if (_slots.Count == 0) _status.Text = "Нет данных weapon_slots.tsv. Соберите базу с data/raw/items.json.";
            else _status.Text = "Не заполнено обязательных слотов: " + _assembly.MissingRequired(_slots) +
                (_assembly.HasConflictData ? " · известные конфликты SPT проверяются" : " · нет базы конфликтов") +
                " · двойной щелчок по детали — изменить · характеристики не рассчитаны";
        }
        void CheckRequirements()
        {
            if (_spec == null) return;
            StringBuilder report = new StringBuilder();
            report.AppendLine("Обязательные слоты не заполнены: " + _assembly.MissingRequired(_slots));
            Dictionary<string, decimal> weights = WeaponWeight.Load(Path.Combine(_host.Data.DataDir, "item_weights.tsv"));
            decimal? weight = WeaponWeight.Total(_assembly, weights);
            if (weight.HasValue)
            {
                report.AppendLine("Вес выбранных деталей без патронов: " +
                    weight.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " кг.");
                string limit;
                bool? matches = WeaponWeight.Compare(weight.Value, _spec.Stats, out limit);
                if (matches.HasValue)
                    report.AppendLine("Условие задания " + limit + ": " +
                        (matches.Value ? "текущий вес укладывается" : "текущий вес не укладывается") + ".");
                report.AppendLine("Вес может измениться после заполнения слотов и магазина.");
            }
            else report.AppendLine("Вес неизвестен: не найдены данные хотя бы для одной детали.");
            report.AppendLine();
            int requirements = 0;
            foreach (string id in _spec.Parts.Split(','))
            {
                if (id.Length == 0) continue;
                Item part = _host.Data.FindItem(id);
                report.AppendLine((WeaponRequirements.HasPart(_assembly, id) ? "✓ " : "○ ") +
                    (part == null ? id : part.Name));
                requirements++;
            }
            Dictionary<string, string> parents = WeaponRequirements.LoadParents(Path.Combine(_host.Data.DataDir, "item_parents.tsv"));
            foreach (string id in _spec.Categories.Split(','))
            {
                if (id.Length == 0) continue;
                Item category = _host.Data.FindItem(id);
                bool? found = WeaponRequirements.HasCategory(_assembly, id, parents);
                report.AppendLine((!found.HasValue ? "? " : found.Value ? "✓ " : "○ ") +
                    "Категория: " + (category == null ? id : category.Name));
                requirements++;
            }
            if (requirements == 0) report.AppendLine("Конкретные детали и категории в источнике не указаны.");
            report.AppendLine();
            report.AppendLine("✓ найдено в сборке; ○ не найдено; ? нет данных для проверки.");
            report.AppendLine("Прочность, отдача, эргономика и другие числовые условия не рассчитаны — проверьте их в игре.");
            MessageBox.Show(report.ToString(), "Проверка задания · частичная", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void SaveBuild()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Сохранить сборку"; dialog.Filter = "Сборка OpenRaid (*.json)|*.json";
                dialog.FileName = "openraid-build.json";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { _assembly.SaveFile(dialog.FileName); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка сохранения", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
        void LoadStandard()
        {
            try
            {
                WeaponAssembly loaded = WeaponAssembly.LoadPreset(Path.Combine(_host.Data.DataDir, "weapon_presets.tsv"), _rootId,
                    Path.Combine(_host.Data.DataDir, "weapon_conflicts.tsv"), _slots);
                if (_assembly.Installed.Count > 0 && MessageBox.Show(
                    "Заменить текущую сборку штатной комплектацией из базы SPT?", "Штатная сборка",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                _assembly.Installed.Clear();
                foreach (KeyValuePair<string, string> part in loaded.Installed) _assembly.Installed.Add(part.Key, part.Value);
                _history.Clear(); _path = ""; _owner = _rootId; RefreshOwner(); RefreshAssembly();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Не удалось загрузить комплектацию", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void LoadBuild()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Открыть сборку"; dialog.Filter = "Сборка OpenRaid (*.json)|*.json";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WeaponAssembly loaded = WeaponAssembly.LoadFile(dialog.FileName, _rootId,
                        Path.Combine(_host.Data.DataDir, "weapon_conflicts.tsv"), _slots);
                    _assembly.Installed.Clear();
                    foreach (KeyValuePair<string, string> part in loaded.Installed) _assembly.Installed.Add(part.Key, part.Value);
                    _history.Clear(); _path = ""; _owner = _rootId; RefreshOwner(); RefreshAssembly();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка загрузки", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
        void JumpToInstalled()
        {
            InstalledRow row = _assemblyList.SelectedItem as InstalledRow;
            if (row == null) return;
            string[] segments = row.Path.Split('/');
            _history.Clear(); _path = ""; _owner = _rootId;
            for (int i = 0; i < segments.Length - 1; i++)
            {
                string nextPath = _path.Length == 0 ? segments[i] : _path + "/" + segments[i];
                string nextOwner;
                if (!_assembly.Installed.TryGetValue(nextPath, out nextOwner)) return;
                _history.Push(new BrowserLocation { Owner = _owner, Path = _path });
                _owner = nextOwner; _path = nextPath;
            }
            RefreshOwner();
            for (int i = 0; i < _slotList.Items.Count; i++)
            {
                WeaponSlot slot = _slotList.Items[i] as WeaponSlot;
                if (slot != null && string.Equals(slot.Name, segments[segments.Length - 1], StringComparison.OrdinalIgnoreCase))
                { _slotList.SelectedIndex = i; break; }
            }
            _partList.Focus();
        }
        void NavigatePart()
        {
            PartRow part = _partList.SelectedItem as PartRow;
            WeaponSlot slot = _slotList.SelectedItem as WeaponSlot;
            if (part == null || slot == null) return;
            string childPath = _path.Length == 0 ? slot.Name : _path + "/" + slot.Name;
            string previous;
            if (_assembly.Installed.TryGetValue(childPath, out previous) &&
                !string.Equals(previous, part.Id, StringComparison.OrdinalIgnoreCase))
            {
                bool hasChildren = false;
                foreach (string key in _assembly.Installed.Keys)
                    if (key.StartsWith(childPath + "/", StringComparison.OrdinalIgnoreCase)) { hasChildren = true; break; }
                if (hasChildren && MessageBox.Show("Замена детали удалит её вложенные модули. Продолжить?", "Замена детали",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            string error;
            if (!_assembly.Install(_path, slot, part.Id, out error))
            {
                Item conflicting = _host.Data.FindItem(error);
                MessageBox.Show(conflicting == null ? error : "Конфликт с деталью: " + conflicting.Name,
                    "Нельзя установить", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RefreshAssembly();
            if (_slots.ContainsKey(part.Id))
            {
                _history.Push(new BrowserLocation { Owner = _owner, Path = _path });
                _owner = part.Id; _path = childPath; RefreshOwner();
            }
            else
            {
                string selectedSlot = slot.Name;
                RefreshOwner();
                for (int i = 0; i < _slotList.Items.Count; i++)
                {
                    WeaponSlot candidate = _slotList.Items[i] as WeaponSlot;
                    if (candidate != null && candidate.Name == selectedSlot) { _slotList.SelectedIndex = i; break; }
                }
            }
        }
    }
}
