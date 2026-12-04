using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace OpenRaid
{
    // Quest specifications are a starting point for the weapon-build workflow.
    class WeaponSpec
    {
        public string QuestId, WeaponId, Objective, Stats, Parts, Categories;
    }

    class WeaponsPage : PageBase
    {
        readonly List<WeaponSpec> _specs = new List<WeaponSpec>();
        readonly DarkList _list, _requirements;
        readonly TextBox _search;
        readonly Label _title, _subtitle;
        readonly ItemPreview _preview;
        readonly Button _openQuest;

        public WeaponsPage(MainForm host) : base(host)
        {
            LoadSpecs();
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1; root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);
            root.Controls.Add(PageKit.Header("Оружейник", "Требования к оружию из локальной базы SPT · проверьте актуальность в игре", new Control[0]), 0, 0);
            FlowLayoutPanel searchRow = new FlowLayoutPanel(); searchRow.Dock = DockStyle.Fill;
            Label searchLabel = Ui.Label("Поиск:", 9, Theme.Current.Muted, false);
            searchLabel.Margin = new Padding(0, 6, 8, 0); searchRow.Controls.Add(searchLabel);
            _search = Ui.SearchBox(350);
            _search.TextChanged += delegate { Rebuild(); };
            searchRow.Controls.Add(_search); root.Controls.Add(searchRow, 0, 1);
            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill; body.ColumnCount = 2;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            root.Controls.Add(body, 0, 2);
            CardPanel left = Ui.Card(); left.Dock = DockStyle.Fill; left.Padding = new Padding(8); left.Margin = new Padding(0, 0, 12, 0);
            _list = Ui.List(); _list.RowHeight = 58; _list.ImageWidth = 0; _list.ImageHeight = 0;
            _list.EmptyText = _specs.Count == 0 ? "Нет данных weapon_specs.tsv" : "Ничего не найдено";
            _list.SelectionChanged += delegate { ShowSpec(); };
            left.Controls.Add(_list); body.Controls.Add(left, 0, 0);
            CardPanel right = Ui.Card(); right.Dock = DockStyle.Fill; right.Padding = new Padding(14);
            body.Controls.Add(right, 1, 0);
            TableLayoutPanel detail = new TableLayoutPanel(); detail.Dock = DockStyle.Fill; detail.ColumnCount = 1; detail.RowCount = 6;
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 145));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            right.Controls.Add(detail);
            _preview = new ItemPreview(); _preview.Dock = DockStyle.Fill; detail.Controls.Add(_preview, 0, 0);
            _title = new Label(); _title.Dock = DockStyle.Fill; _title.Font = Ui.FontBold(14); _title.ForeColor = Theme.Current.Text; _title.AutoEllipsis = true;
            detail.Controls.Add(_title, 0, 1);
            _subtitle = new Label(); _subtitle.Dock = DockStyle.Fill; _subtitle.Font = Ui.FontRegular(9); _subtitle.ForeColor = Theme.Current.Muted; _subtitle.AutoEllipsis = true;
            detail.Controls.Add(_subtitle, 0, 2);
            detail.Controls.Add(Ui.Label("УСЛОВИЯ И ДЕТАЛИ", 9, Theme.Current.Accent, true), 0, 3);
            _requirements = Ui.List(); _requirements.RowHeight = 48; _requirements.ImageWidth = 0; _requirements.ImageHeight = 0;
            _requirements.AutoSelectFirst = false; _requirements.EmptyText = "Нет данных об условиях";
            _requirements.ItemActivated += delegate { string id = _requirements.SelectedTag as string; if (id != null) Host.OpenItem(id); };
            detail.Controls.Add(_requirements, 0, 4);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Dock = DockStyle.Fill; actions.WrapContents = false;
            _openQuest = Ui.Button("Открыть задание", 170);
            _openQuest.Click += delegate { WeaponSpec spec = _list.SelectedTag as WeaponSpec; if (spec != null) Host.OpenQuest(spec.QuestId); };
            actions.Controls.Add(_openQuest);
            Button slots = Ui.AccentButton("Детали по слотам", 170);
            slots.Click += delegate {
                WeaponSpec selected = _list.SelectedTag as WeaponSpec;
                if (selected == null) return;
                using (SlotBrowser browser = new SlotBrowser(Host, selected.WeaponId, selected)) browser.ShowDialog(Host);
            };
            actions.Controls.Add(slots); detail.Controls.Add(actions, 0, 5);
            Rebuild();
        }

        void LoadSpecs()
        {
            string path = Path.Combine(Host.Data.DataDir, "weapon_specs.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 6 || Host.Data.FindQuest(p[0]) == null) continue;
                _specs.Add(new WeaponSpec { QuestId=p[0], WeaponId=p[1], Objective=p[2], Stats=p[3], Parts=p[4], Categories=p[5] });
            }
            _specs.Sort(delegate(WeaponSpec a, WeaponSpec b)
            {
                string an = Host.Data.FindQuest(a.QuestId).Name, bn = Host.Data.FindQuest(b.QuestId).Name;
                int ap = PartNumber(an), bp = PartNumber(bn);
                int order = ap.CompareTo(bp);
                return order != 0 ? order : string.Compare(an, bn, StringComparison.CurrentCulture);
            });
        }

        static int PartNumber(string name)
        {
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(name, @"Часть\s+(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int number;
            return match.Success && int.TryParse(match.Groups[1].Value, out number) ? number : int.MaxValue;
        }

        void Rebuild()
        {
            if (_list == null) return;
            string search = _search.Text.Trim();
            List<Row> rows = new List<Row>();
            foreach (WeaponSpec spec in _specs)
            {
                Quest quest = Host.Data.FindQuest(spec.QuestId);
                Item weapon = Host.Data.FindItem(spec.WeaponId);
                string name = weapon == null ? spec.WeaponId : weapon.Name;
                if (search.Length > 0 && quest.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (weapon == null || weapon.Short.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                Row row = new Row(); row.Title = quest.Name; row.Subtitle = name; row.Tag = spec; rows.Add(row);
            }
            _list.SetRows(rows); ShowSpec();
        }

        void ShowSpec()
        {
            WeaponSpec spec = _list.SelectedTag as WeaponSpec;
            _openQuest.Enabled = spec != null;
            List<Row> rows = new List<Row>();
            if (spec == null)
            {
                _title.Text = "Выберите задание"; _subtitle.Text = ""; _preview.IconId = ""; _preview.Load();
                _requirements.SetRows(rows); return;
            }
            Quest quest = Host.Data.FindQuest(spec.QuestId);
            Item weapon = Host.Data.FindItem(spec.WeaponId);
            _title.Text = weapon == null ? spec.WeaponId : weapon.Name;
            _subtitle.Text = quest.Name + " · " + spec.Objective;
            _preview.IconId = spec.WeaponId; _preview.Load();
            Dictionary<string, string> labels = new Dictionary<string, string> {
                {"durability","Прочность"},{"effectiveDistance","Эффективная дальность, м"},{"ergonomics","Эргономика"},
                {"magazineCapacity","Вместимость магазина"},{"recoil","Суммарная отдача"},{"weight","Вес, кг"},
                {"height","Высота, клеток"},{"width","Ширина, клеток"},{"baseAccuracy","Точность"},
                {"muzzleVelocity","Скорость пули"},{"emptyTacticalSlot","Свободные тактические слоты"}
            };
            foreach (string part in spec.Stats.Split(';'))
            {
                string[] fields = part.Split('|'); string label;
                if (fields.Length != 3 || !labels.TryGetValue(fields[0], out label)) continue;
                Row row = new Row(); row.Title = label; row.Right = fields[1] + " " + fields[2];
                if (fields[0] == "recoil") row.Subtitle = "Горизонтальная + вертикальная отдача";
                else if (fields[0] == "effectiveDistance") row.Subtitle = "Прицельная дальность из условий задания";
                rows.Add(row);
            }
            foreach (string id in spec.Parts.Split(','))
            {
                if (id.Length == 0) continue;
                Item item = Host.Data.FindItem(id);
                Row row = new Row(); row.Title = item == null ? id : item.Name; row.Subtitle = "Деталь из условий задания · открыть двойным щелчком";
                if (item != null) row.Tag = id; rows.Add(row);
            }
            Dictionary<string, string> categoryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                {"550aa4cd4bdc2dd8348b456c", "Глушитель"},
                {"55818b164bdc2ddc698b456c", "Комбинированное тактическое устройство"},
                {"55818af64bdc2d5b648b4570", "Тактическая рукоять"}
            };
            foreach (string id in spec.Categories.Split(','))
            {
                if (id.Length == 0) continue;
                string name;
                Item category = Host.Data.FindItem(id);
                if (!categoryNames.TryGetValue(id, out name)) name = category == null ? id : category.Name;
                Row row = new Row(); row.Title = name;
                row.Subtitle = "Нужна деталь этой категории"; rows.Add(row);
            }
            _requirements.SetRows(rows);
        }

        public override void OnShow() { Rebuild(); }
    }
}
