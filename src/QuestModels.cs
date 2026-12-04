using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace OpenRaid
{
    enum ObjectiveKind
    {
        Other = 0,
        Locate = 1,
        Collect = 2,
        Handover = 3,
        Plant = 4,
        Mark = 5,
        Eliminate = 6,
        Extract = 7,
        Weapon = 8
    }

    static class ObjectiveKindHelper
    {
        public static ObjectiveKind Parse(string s)
        {
            if (string.Equals(s, "locate", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Locate;
            if (string.Equals(s, "collect", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Collect;
            if (string.Equals(s, "handover", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Handover;
            if (string.Equals(s, "plant", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Plant;
            if (string.Equals(s, "mark", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Mark;
            if (string.Equals(s, "eliminate", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Eliminate;
            if (string.Equals(s, "extract", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Extract;
            if (string.Equals(s, "weapon", StringComparison.OrdinalIgnoreCase)) return ObjectiveKind.Weapon;
            return ObjectiveKind.Other;
        }

        public static string Title(ObjectiveKind kind)
        {
            if (kind == ObjectiveKind.Locate) return "Разведка";
            if (kind == ObjectiveKind.Collect) return "Найти";
            if (kind == ObjectiveKind.Handover) return "Сдать";
            if (kind == ObjectiveKind.Plant) return "Заложить";
            if (kind == ObjectiveKind.Mark) return "Пометить";
            if (kind == ObjectiveKind.Eliminate) return "Устранить";
            if (kind == ObjectiveKind.Extract) return "Выйти";
            if (kind == ObjectiveKind.Weapon) return "Сборка";
            return "Цель";
        }

        public static string Glyph(ObjectiveKind kind)
        {
            if (kind == ObjectiveKind.Locate) return "◎";
            if (kind == ObjectiveKind.Collect) return "◈";
            if (kind == ObjectiveKind.Handover) return "⇄";
            if (kind == ObjectiveKind.Plant) return "▼";
            if (kind == ObjectiveKind.Mark) return "⚑";
            if (kind == ObjectiveKind.Eliminate) return "⌖";
            if (kind == ObjectiveKind.Extract) return "⎆";
            if (kind == ObjectiveKind.Weapon) return "⌁";
            return "•";
        }

        public static Color ColorFor(ObjectiveKind kind, bool alternative)
        {
            if (alternative) return Palette.QuestAltCyan;
            if (kind == ObjectiveKind.Mark || kind == ObjectiveKind.Plant) return Palette.QuestGold;
            if (kind == ObjectiveKind.Collect) return Color.FromArgb(146, 218, 128);
            if (kind == ObjectiveKind.Eliminate) return Palette.BossCrimson;
            if (kind == ObjectiveKind.Extract) return Palette.PmcGreen;
            if (kind == ObjectiveKind.Locate) return Palette.SharedCyan;
            return Palette.QuestGold;
        }
    }

    class QuestLocationPoint
    {
        public string QuestId = "";
        public string ObjectiveId = "";
        public string MapKey = "";
        public string ZoneId = "";
        public string PointKind = "zone";
        public bool IsAlternative;
        public float X;
        public float Y;
        public float Z;
        public float Top;
        public float Bottom;
        public List<PointF> Outline = new List<PointF>();
    }

    class QuestPrereq
    {
        public string QuestId = "";
        public int DelaySeconds;
        public List<int> RequiredStatuses = new List<int>();
    }

    class TraderReq
    {
        public string Trader = "";
        public string Kind = "LL"; // LL or REP
        public string Compare = ">=";
        public double Value;
    }

    class QuestRequirements
    {
        public string QuestId = "";
        public int MinLevel;
        public string Faction = "Any";
        public string Modes = "all"; // all, pvp, pve
        public bool KappaRequired;
        public bool LightkeeperRequired;
        public List<QuestPrereq> Prereqs = new List<QuestPrereq>();
        public List<TraderReq> TraderReqs = new List<TraderReq>();
        public List<string> FailQuests = new List<string>();
        public string OtherUncertain = "";
        public string WikiUrl = "";
    }

    enum AvailabilityStatus
    {
        Unlocked = 0,
        PotentiallyAvailable = 1,
        Locked = 2,
        BlockedExclusive = 3,
        WrongMode = 4
    }

    class QuestAvailabilityResult
    {
        public AvailabilityStatus Status = AvailabilityStatus.Unlocked;
        public readonly List<string> Reasons = new List<string>();
        public readonly List<string> MissingPrereqIds = new List<string>();
        public string Summary = "Доступно";
    }

    static class QuestAvailabilityEngine
    {
        public static bool SupportsMode(Quest q, string profileMode)
        {
            if (q == null || q.Requirements == null) return true;
            string m = q.Requirements.Modes;
            if (string.IsNullOrEmpty(m) || m == "all") return true;
            if (profileMode == "pve") return m == "pve";
            return m == "pvp";
        }

        public static QuestAvailabilityResult Evaluate(Quest q, DataStore data, State st, string profileMode)
        {
            QuestAvailabilityResult res = new QuestAvailabilityResult();
            if (q == null) return res;
            QuestRequirements req = q.Requirements;
            if (req == null)
            {
                if (st.CharacterLevel > 0 && q.Level > 1 && st.CharacterLevel < q.Level)
                {
                    res.Status = AvailabilityStatus.Locked;
                    res.Reasons.Add("Требуется уровень " + q.Level + " (у вас " + st.CharacterLevel + ")");
                    res.Summary = "Нужен ур. " + q.Level;
                }
                else if (st.CharacterLevel <= 0 && q.Level > 1)
                {
                    res.Status = AvailabilityStatus.PotentiallyAvailable;
                    res.Reasons.Add("Требуется уровень " + q.Level + " (укажите уровень ЧВК)");
                    res.Summary = "Потенциально доступно — проверьте уровень";
                }
                return res;
            }

            if (!SupportsMode(q, profileMode))
            {
                res.Status = AvailabilityStatus.WrongMode;
                string modeLabel = req.Modes == "pve" ? "только для PvE" : "только для PvP";
                res.Reasons.Add("Задание " + modeLabel);
                res.Summary = modeLabel;
                return res;
            }

            // Mutually exclusive quests
            for (int i = 0; i < req.FailQuests.Count; i++)
            {
                string fid = req.FailQuests[i];
                if (st.GetQuest(fid) == 2)
                {
                    Quest fq = data.FindQuest(fid);
                    string fname = fq != null ? fq.Name : fid;
                    res.Status = AvailabilityStatus.BlockedExclusive;
                    res.Reasons.Add("Заблокировано: выполнено «" + fname + "»");
                    res.Summary = "Взаимоисключающее задание";
                    return res;
                }
            }

            bool hardLocked = false;
            bool uncertain = false;

            // Faction
            if (req.Faction == "USEC" || req.Faction == "BEAR")
            {
                if (!string.IsNullOrEmpty(st.CharacterFaction) &&
                    !string.Equals(st.CharacterFaction, req.Faction, StringComparison.OrdinalIgnoreCase))
                {
                    hardLocked = true;
                    res.Reasons.Add("Только для фракции " + req.Faction);
                }
                else if (string.IsNullOrEmpty(st.CharacterFaction))
                {
                    uncertain = true;
                    res.Reasons.Add("Только для фракции " + req.Faction + " (фракция не указана)");
                }
            }

            // Level
            int minLvl = Math.Max(q.Level, req.MinLevel);
            if (minLvl > 1)
            {
                if (st.CharacterLevel > 0 && st.CharacterLevel < minLvl)
                {
                    hardLocked = true;
                    res.Reasons.Add("Требуется уровень " + minLvl + " (сейчас " + st.CharacterLevel + ")");
                }
                else if (st.CharacterLevel <= 0)
                {
                    uncertain = true;
                    res.Reasons.Add("Нужен уровень " + minLvl + " (уровень ЧВК не указан)");
                }
            }

            // Prerequisites
            for (int i = 0; i < req.Prereqs.Count; i++)
            {
                QuestPrereq pr = req.Prereqs[i];
                int pst = st.GetQuest(pr.QuestId);
                bool allowsStarted = pr.RequiredStatuses.Contains(2);
                bool ok = pst == 2 || (allowsStarted && (pst == 1 || pst == 3));
                Quest pq = data.FindQuest(pr.QuestId);
                string pname = pq != null ? pq.Name : pr.QuestId;
                if (!ok)
                {
                    hardLocked = true;
                    res.MissingPrereqIds.Add(pr.QuestId);
                    res.Reasons.Add("Требуется выполнить: «" + pname + "»");
                }
                else if (pr.DelaySeconds > 0)
                {
                    uncertain = true;
                    int hours = Math.Max(1, pr.DelaySeconds / 3600);
                    res.Reasons.Add("Задержка ~" + hours + " ч после «" + pname + "»");
                }
            }

            // Trader requirements
            for (int i = 0; i < req.TraderReqs.Count; i++)
            {
                TraderReq tr = req.TraderReqs[i];
                if (tr.Kind == "LL")
                {
                    int ll = st.GetTraderLoyalty(tr.Trader);
                    if (ll <= 0)
                    {
                        uncertain = true;
                        res.Reasons.Add("Требуется " + tr.Trader + " УЛ " + tr.Compare + " " + (int)tr.Value + " (уровень лояльности не задан)");
                    }
                    else if (!CompareNum(ll, tr.Compare, tr.Value))
                    {
                        hardLocked = true;
                        res.Reasons.Add("Требуется " + tr.Trader + " УЛ " + tr.Compare + " " + (int)tr.Value + " (сейчас УЛ " + ll + ")");
                    }
                }
                else
                {
                    double rep;
                    if (!st.TraderStanding.TryGetValue(tr.Trader, out rep))
                    {
                        uncertain = true;
                        res.Reasons.Add("Репутация " + tr.Trader + " " + tr.Compare + " " + tr.Value.ToString("0.##", CultureInfo.InvariantCulture));
                    }
                    else if (!CompareNum(rep, tr.Compare, tr.Value))
                    {
                        hardLocked = true;
                        res.Reasons.Add("Нужна репутация " + tr.Trader + " " + tr.Compare + " " + tr.Value.ToString("0.##", CultureInfo.InvariantCulture));
                    }
                }
            }

            if (!string.IsNullOrEmpty(req.OtherUncertain))
            {
                uncertain = true;
                res.Reasons.Add(req.OtherUncertain);
            }

            if (hardLocked)
            {
                res.Status = AvailabilityStatus.Locked;
                res.Summary = res.Reasons.Count > 0 ? res.Reasons[0] : "Условия не выполнены";
            }
            else if (uncertain)
            {
                res.Status = AvailabilityStatus.PotentiallyAvailable;
                res.Summary = "Потенциально доступно — проверьте условия";
            }
            else
            {
                res.Status = AvailabilityStatus.Unlocked;
                res.Summary = "Доступно";
            }
            return res;
        }

        static bool CompareNum(double actual, string op, double expected)
        {
            if (op == ">=") return actual >= expected - 1e-6;
            if (op == ">") return actual > expected + 1e-6;
            if (op == "<=") return actual <= expected + 1e-6;
            if (op == "<") return actual < expected - 1e-6;
            return Math.Abs(actual - expected) < 1e-5;
        }
    }

    static class ProgressBackupService
    {
        public static string AppDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string BackupDir
        {
            get
            {
                string d = Path.Combine(AppDir, "backups");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string CreateAutoBackup(string reasonTag)
        {
            try
            {
                string name = "auto-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
                    (string.IsNullOrEmpty(reasonTag) ? "" : "-" + reasonTag) + ".openraid.json";
                string path = Path.Combine(BackupDir, name);
                ExportBundle(path, null);
                PruneOldBackups(15);
                return path;
            }
            catch { return ""; }
        }

        static void PruneOldBackups(int keep)
        {
            try
            {
                string[] files = Directory.GetFiles(BackupDir, "auto-*.openraid.json");
                if (files.Length <= keep) return;
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length - keep; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                }
            }
            catch { }
        }

        public static void ExportBundle(string path, Config cfg)
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["format"] = "OpenRaid.ProgressBackup";
            root["version"] = 2;
            root["exportedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

            Dictionary<string, object> profiles = new Dictionary<string, object>();
            string[] modes = { "pvp", "pve", "spt" };
            for (int i = 0; i < modes.Length; i++)
            {
                string m = modes[i];
                string p = State.PathForProfile(m);
                if (File.Exists(p))
                    profiles[m] = File.ReadAllText(p, Encoding.UTF8);
            }
            root["profiles"] = profiles;
            if (cfg != null)
            {
                Dictionary<string, object> c = new Dictionary<string, object>();
                c["activeProfile"] = cfg.ActiveProfile;
                c["theme"] = cfg.Theme;
                c["logsPath"] = cfg.LogsPath;
                c["screenshotFolder"] = cfg.ScreenshotFolder;
                root["config"] = c;
            }
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            SafeFile.Write(path, js.Serialize(root), false);
        }

        public static bool ImportBundle(string path, Config cfg, out string report)
        {
            report = "";
            try
            {
                CreateAutoBackup("pre-restore");
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                Dictionary<string, object> root = js.DeserializeObject(raw) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("profiles"))
                {
                    report = "Неверный формат файла резервной копии OpenRaid.";
                    return false;
                }
                Dictionary<string, object> profiles = root["profiles"] as Dictionary<string, object>;
                if (profiles == null || profiles.Count == 0)
                {
                    report = "В резервной копии нет сохранённых профилей.";
                    return false;
                }
                int restored = 0;
                foreach (KeyValuePair<string, object> kv in profiles)
                {
                    string mode = kv.Key.ToLowerInvariant();
                    if (mode != "pvp" && mode != "pve" && mode != "spt") continue;
                    string iniText = kv.Value as string;
                    if (iniText == null) continue;
                    string dest = State.PathForProfile(mode);
                    SafeFile.Write(dest, iniText, true);
                    restored++;
                }
                if (cfg != null && root.ContainsKey("config"))
                {
                    Dictionary<string, object> c = root["config"] as Dictionary<string, object>;
                    if (c != null)
                    {
                        object v;
                        if (c.TryGetValue("activeProfile", out v) && v is string) cfg.ActiveProfile = (string)v;
                        if (c.TryGetValue("logsPath", out v) && v is string && !string.IsNullOrEmpty((string)v)) cfg.LogsPath = (string)v;
                        if (c.TryGetValue("screenshotFolder", out v) && v is string && !string.IsNullOrEmpty((string)v)) cfg.ScreenshotFolder = (string)v;
                        cfg.Save();
                    }
                }
                report = "Восстановлено профилей: " + restored + ". Предыдущее состояние сохранено в backups.";
                return restored > 0;
            }
            catch (Exception ex)
            {
                report = "Ошибка восстановления резервной копии: " + ex.Message;
                return false;
            }
        }
    }
}
