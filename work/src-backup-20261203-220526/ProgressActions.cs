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
            using (Form dialog = new Form())
            using (CheckedListBox list = new CheckedListBox())
            {
                dialog.Text = "Проверка изменений из логов";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(780, 520);
                dialog.MinimumSize = new Size(560, 360);
                dialog.ShowInTaskbar = false;
                dialog.BackColor = Theme.Current.Bg;
                dialog.ForeColor = Theme.Current.Text;
                dialog.Font = Ui.FontRegular(9.5f);
                Label description = new Label();
                description.Dock = DockStyle.Top;
                description.Height = 75;
                description.Padding = new Padding(12, 8, 12, 4);
                description.Text = "Совпадения в логах приблизительные и могут быть ошибочными. " +
                    "Проверьте каждую строку и отметьте только те изменения, которые хотите применить.\n" +
                    "Изначально ничего не выбрано. Найдено изменений: " + changes.Count + ".";
                dialog.Controls.Add(description);
                FlowLayoutPanel buttons = new FlowLayoutPanel();
                buttons.Dock = DockStyle.Bottom;
                buttons.Height = 52;
                buttons.FlowDirection = FlowDirection.RightToLeft;
                buttons.Padding = new Padding(8);
                Button cancel = Ui.Button("Отмена", 110);
                cancel.DialogResult = DialogResult.Cancel;
                Button apply = Ui.AccentButton("Применить выбранные", 190);
                apply.DialogResult = DialogResult.OK;
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(apply);
                dialog.Controls.Add(buttons);
                list.Dock = DockStyle.Fill;
                list.CheckOnClick = true;
                list.HorizontalScrollbar = true;
                list.BackColor = Theme.Current.Panel;
                list.ForeColor = Theme.Current.Text;
                list.BorderStyle = BorderStyle.FixedSingle;
                foreach (Change change in changes) list.Items.Add(change, false);
                dialog.Controls.Add(list);
                list.BringToFront();
                dialog.AcceptButton = apply;
                dialog.CancelButton = cancel;
                if (dialog.ShowDialog(host) != DialogResult.OK) return;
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
