using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OpenRaid
{
    static class ProgressActions
    {
        class Change
        {
            public string Id, Name;
            public int Before, After;
            public override string ToString()
            {
                return Name + "   ·   " + Ui.QuestStatusText(Before) + " → " + Ui.QuestStatusText(After);
            }
        }

        class SptEntry
        {
            public SptQuestDelta Quest;
            public SptObjectiveDelta Objective;
            public override string ToString()
            {
                if (Quest != null)
                {
                    string prefix = Quest.IsManualConflict ? "[КОНФЛИКТ] " : "";
                    return prefix + Quest.QuestName + "  ·  " + Ui.QuestStatusText(Quest.BeforeStatus) + " → " + Ui.QuestStatusText(Quest.AfterStatus);
                }
                if (Objective != null)
                {
                    string prefix = Objective.IsManualConflict ? "[КОНФЛИКТ] " : "";
                    return prefix + Objective.Text + "  (" + Objective.BeforeProgress + " → " + Objective.AfterProgress + ")";
                }
                return "";
            }
        }

        public static void ImportSptInteractive(MainForm host, Control owner)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Профиль SPT (user/profiles/*.json)";
                dlg.Filter = "Профиль SPT (*.json)|*.json|Все файлы (*.*)|*.*";
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;

                State target = string.Equals(host.Cfg.ActiveProfile, "spt", StringComparison.OrdinalIgnoreCase)
                    ? host.St
                    : State.LoadProfile("spt");
                SptPreviewResult preview = SptImport.Preview(dlg.FileName, host.Data, target);
                if (!preview.Ok)
                {
                    MessageBox.Show(preview.Error, "Импорт SPT", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                using (ReviewWindow form = new ReviewWindow("Проверка импорта профиля SPT", new Size(820, 620), new Size(620, 480)))
                {

                    Panel top = new Panel();
                    top.Dock = DockStyle.Top;
                    top.Height = 136;
                    top.Padding = new Padding(4, 6, 4, 6);
                    form.Content.Controls.Add(top);

                    string info = string.Format(
                        "Найдено в профиле: квестов {0}, изменений статусов {1}, изменений целей {2}.",
                        preview.TotalQuestRecords, preview.QuestChanges.Count, preview.ObjectiveChanges.Count);
                    if (preview.DetectedLevel > 0)
                        info += " Уровень ЧВК: " + preview.DetectedLevel + (string.IsNullOrEmpty(preview.DetectedFaction) ? "" : " (" + preview.DetectedFaction + ")") + ".";
                    Label summary = new Label();
                    summary.Dock = DockStyle.Top;
                    summary.Height = 60;
                    summary.ForeColor = Theme.Current.Muted;
                    summary.Text = info + "\nРучной прогресс с пометкой [КОНФЛИКТ] по умолчанию снят, чтобы не перезаписать ваши отметки.";
                    top.Controls.Add(summary);

                    RadioButton rbSpt = new RadioButton();
                    rbSpt.Text = "Импортировать в изолированный профиль SPT (рекомендуется)";
                    rbSpt.Checked = true;
                    rbSpt.AutoSize = true;
                    rbSpt.Location = new Point(4, 69);
                    top.Controls.Add(rbSpt);

                    RadioButton rbCur = new RadioButton();
                    rbCur.Text = "Применить в текущий профиль (" + host.Cfg.ActiveProfile.ToUpperInvariant() + ")";
                    rbCur.Checked = false;
                    rbCur.AutoSize = true;
                    rbCur.Location = new Point(4, 100);
                    rbCur.Visible = !string.Equals(host.Cfg.ActiveProfile, "spt", StringComparison.OrdinalIgnoreCase);
                    top.Controls.Add(rbCur);

                    FlowLayoutPanel bottom = new FlowLayoutPanel();
                    bottom.Dock = DockStyle.Bottom;
                    bottom.Height = 62;
                    bottom.BackColor = Theme.Current.Panel;
                    bottom.FlowDirection = FlowDirection.RightToLeft;
                    bottom.Padding = new Padding(10, 8, 10, 8);
                    Button cancel = Ui.Button("Отмена", 110);
                    cancel.DialogResult = DialogResult.Cancel;
                    Button apply = Ui.AccentButton("Применить выбранное", 190);
                    apply.DialogResult = DialogResult.OK;
                    bottom.Controls.Add(cancel);
                    bottom.Controls.Add(apply);
                    form.Content.Controls.Add(bottom);

                    ReviewList list = new ReviewList();
                    list.Dock = DockStyle.Fill;
                    list.CheckOnClick = true;
                    list.BackColor = Theme.Current.Panel;
                    list.ForeColor = Theme.Current.Text;
                    form.Content.Controls.Add(list);
                    list.BringToFront();

                    Label selectedCount = Ui.Label("", 8.5f, Theme.Current.Muted, false);
                    selectedCount.AutoSize = false; selectedCount.Width = 180; selectedCount.Height = 32;
                    selectedCount.TextAlign = ContentAlignment.MiddleRight;
                    bottom.Controls.Add(selectedCount);
                    EventHandler refreshCount = delegate { selectedCount.Text = "Выбрано: " + list.CheckedCount + " / " + list.Count; };
                    list.CheckedCountChanged += refreshCount;

                    Action populate = delegate
                    {
                        list.Clear();
                        State cmp = rbSpt.Checked
                            ? (string.Equals(host.Cfg.ActiveProfile, "spt", StringComparison.OrdinalIgnoreCase) ? host.St : State.LoadProfile("spt"))
                            : host.St;
                        SptPreviewResult p = SptImport.Preview(dlg.FileName, host.Data, cmp);
                        for (int i = 0; i < p.QuestChanges.Count; i++)
                        {
                            SptQuestDelta d = p.QuestChanges[i];
                            list.Add(new SptEntry { Quest = d }, !d.IsManualConflict);
                        }
                        for (int i = 0; i < p.ObjectiveChanges.Count; i++)
                        {
                            SptObjectiveDelta od = p.ObjectiveChanges[i];
                            list.Add(new SptEntry { Objective = od }, !od.IsManualConflict);
                        }
                    };
                    rbSpt.CheckedChanged += delegate { if (rbSpt.Checked) populate(); };
                    rbCur.CheckedChanged += delegate { if (rbCur.Checked) populate(); };
                    populate();

                    form.AcceptButton = apply;
                    form.CancelButton = cancel;
                    if (form.ShowDialog(host) != DialogResult.OK) return;

                    ProgressBackupService.CreateAutoBackup("pre-spt");
                    bool switchToSpt = rbSpt.Checked && !string.Equals(host.Cfg.ActiveProfile, "spt", StringComparison.OrdinalIgnoreCase);
                    State dest = switchToSpt ? State.LoadProfile("spt") : host.St;

                    if (preview.DetectedLevel > 0 && dest.CharacterLevel == 0)
                        dest.CharacterLevel = preview.DetectedLevel;
                    if (!string.IsNullOrEmpty(preview.DetectedFaction) && string.IsNullOrEmpty(dest.CharacterFaction))
                        dest.CharacterFaction = preview.DetectedFaction;
                    foreach (KeyValuePair<string, int> kv in preview.DetectedTraderLoyalty)
                        if (!dest.TraderLoyalty.ContainsKey(kv.Key)) dest.TraderLoyalty[kv.Key] = kv.Value;
                    foreach (KeyValuePair<string, double> kv in preview.DetectedTraderRep)
                        if (!dest.TraderStanding.ContainsKey(kv.Key)) dest.TraderStanding[kv.Key] = kv.Value;

                    int applied = 0;
                    foreach (object item in list.CheckedItems)
                    {
                        SptEntry entry = item as SptEntry;
                        if (entry == null) continue;
                        if (entry.Quest != null)
                        {
                            dest.SetQuest(entry.Quest.QuestId, entry.Quest.AfterStatus);
                            applied++;
                        }
                        else if (entry.Objective != null)
                        {
                            dest.SetObjective(entry.Objective.QuestId, entry.Objective.ObjectiveId, entry.Objective.AfterProgress);
                            applied++;
                        }
                    }
                    dest.Save();
                    if (switchToSpt)
                        host.SwitchProfile("spt");
                    else
                        host.RefreshAll();
                    host.Notify("Импорт SPT завершён: применено изменений — " + applied + ".");
                }
            }
        }

        public static void ReviewLogs(MainForm host)
        {
            // Scan a detached copy; nothing changes until the user chooses entries.
            State candidate = new State();
            foreach (KeyValuePair<string, int> entry in host.St.QuestState)
                candidate.QuestState[entry.Key] = entry.Value;
            string report;
            LogSync.Sync(host.Data, candidate, host.Cfg.LogsPath, out report);
            List<Change> changes = new List<Change>();
            foreach (Quest quest in host.Data.Quests)
            {
                int before = host.St.GetQuest(quest.Id);
                int after = candidate.GetQuest(quest.Id);
                if (before != after)
                    changes.Add(new Change { Id = quest.Id, Name = quest.Name, Before = before, After = after });
            }
            if (changes.Count == 0)
            {
                MessageBox.Show(report + "\n\nИзменений для проверки нет.", "Проверка логов",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            changes.Sort(delegate(Change a, Change b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
            using (ReviewWindow dialog = new ReviewWindow("Проверка изменений из логов", new Size(780, 560), new Size(600, 420)))
            using (ReviewList list = new ReviewList())
            {
                Label description = new Label();
                description.Dock = DockStyle.Top;
                description.Height = 75;
                description.Padding = new Padding(4, 8, 4, 4);
                description.ForeColor = Theme.Current.Muted;
                description.Text = "Совпадения в логах приблизительные и могут быть ошибочными. " +
                    "Проверьте каждую строку и отметьте только те изменения, которые хотите применить.\n" +
                    "Изначально ничего не выбрано. Найдено изменений: " + changes.Count + ".";
                dialog.Content.Controls.Add(description);
                FlowLayoutPanel buttons = new FlowLayoutPanel();
                buttons.Dock = DockStyle.Bottom;
                buttons.Height = 62;
                buttons.BackColor = Theme.Current.Panel;
                buttons.FlowDirection = FlowDirection.RightToLeft;
                buttons.Padding = new Padding(8);
                Button cancel = Ui.Button("Отмена", 110);
                cancel.DialogResult = DialogResult.Cancel;
                Button apply = Ui.AccentButton("Применить выбранные", 190);
                apply.DialogResult = DialogResult.OK;
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(apply);
                dialog.Content.Controls.Add(buttons);
                list.Dock = DockStyle.Fill;
                list.CheckOnClick = true;
                list.BackColor = Theme.Current.Panel;
                list.ForeColor = Theme.Current.Text;
                foreach (Change change in changes) list.Add(change, false);
                dialog.Content.Controls.Add(list);
                list.BringToFront();
                Label selectedCount = Ui.Label("", 8.5f, Theme.Current.Muted, false);
                selectedCount.AutoSize = false; selectedCount.Width = 180; selectedCount.Height = 32; selectedCount.TextAlign = ContentAlignment.MiddleRight;
                buttons.Controls.Add(selectedCount);
                EventHandler refreshCount = delegate { selectedCount.Text = "Выбрано: " + list.CheckedCount + " / " + list.Count; };
                list.CheckedCountChanged += refreshCount; refreshCount(list, EventArgs.Empty);
                dialog.AcceptButton = apply;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(host) != DialogResult.OK) return;
                ProgressBackupService.CreateAutoBackup("pre-logs");
                int applied = 0;
                foreach (Change change in list.CheckedItems)
                {
                    host.St.SetQuest(change.Id, change.After);
                    applied++;
                }
                if (applied > 0) host.St.Save();
                host.RefreshAll();
                host.Notify("Из логов применено изменений: " + applied + ".");
            }
        }
    }
}
