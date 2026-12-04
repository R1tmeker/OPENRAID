using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenRaid
{
    sealed class CustomLoadoutPreset
    {
        public string Id = "";
        public string Name = "";
        public string ArmorId = "";
        public string HelmetId = "";
        public string HeadsetId = "";
        public string RigId = "";
        public string BackpackId = "";
        public string WeaponId = "";
        public string AmmoId = "";
        public List<string> ExtraItemIds = new List<string>();
    }

    sealed class PlannedRaid
    {
        public string Id = "";
        public string Name = "";
        public string MapKey = "";
        public string ExtractName = "";
        public List<string> QuestIds = new List<string>();
    }

    sealed class RaidPrepStore
    {
        public string SelectedMap = "customs";
        public string SelectedExtract = "";
        public bool AutoIncludeActiveQuests = true;
        public HashSet<string> SelectedQuests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExcludedQuests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExcludedObjectives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> PreparedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> CollapsedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Mode = "pvp"; // "pvp", "pve", "spt"
        public long MaxBudget; // 0 = no limit
        public string ActivePreset = "balanced";
        public Dictionary<string, CustomLoadoutPreset> CustomPresets = new Dictionary<string, CustomLoadoutPreset>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Dictionary<string, int>> InventoryByMode = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Dictionary<string, int>> KeyUsesByMode = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> InventorySourceByMode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<PlannedRaid> PlannedRaids = new List<PlannedRaid>();

        string _filePath;
        string _loadedContent;
        bool _loadFailed;

        public string StorePath { get { return _filePath ?? DefaultPath; } }

        static string DefaultPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "raidprep.ini");
            }
        }

        public static RaidPrepStore Load() { return LoadFrom(DefaultPath); }

        public static RaidPrepStore LoadFrom(string path)
        {
            RaidPrepStore s = new RaidPrepStore();
            s._filePath = path;
            s.EnsureModeBuckets();
            try
            {
                s._loadedContent = StateFile.Read(s.StorePath);
                if (s._loadedContent == null) return s;
                using (StringReader reader = new StringReader(s._loadedContent))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        if (k == "map") s.SelectedMap = v;
                        else if (k == "extract") s.SelectedExtract = v;
                        else if (k == "auto_active") s.AutoIncludeActiveQuests = v == "1";
                        else if (k == "mode")
                        {
                            string mv = v.ToLowerInvariant();
                            if (mv == "pvp" || mv == "pve" || mv == "spt") s.Mode = mv;
                        }
                        else if (k == "budget")
                        {
                            long b;
                            if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out b) && b >= 0) s.MaxBudget = b;
                        }
                        else if (k == "preset") s.ActivePreset = v;
                        else if (k == "sel_quests") SplitSet(v, s.SelectedQuests);
                        else if (k == "exc_quests") SplitSet(v, s.ExcludedQuests);
                        else if (k == "exc_objectives") SplitSet(v, s.ExcludedObjectives);
                        else if (k == "prepared") SplitSet(v, s.PreparedKeys);
                        else if (k == "collapsed") SplitSet(v, s.CollapsedCategories);
                        else if (k.StartsWith("inv.", StringComparison.OrdinalIgnoreCase))
                        {
                            string rest = k.Substring(4);
                            int dot = rest.IndexOf('.');
                            if (dot > 0)
                            {
                                string mode = rest.Substring(0, dot).ToLowerInvariant();
                                string itemId = rest.Substring(dot + 1);
                                int cnt;
                                if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) && cnt > 0)
                                    s.ModeDict(s.InventoryByMode, mode)[itemId] = cnt;
                            }
                        }
                        else if (k.StartsWith("keyuse.", StringComparison.OrdinalIgnoreCase))
                        {
                            string rest = k.Substring(7);
                            int dot = rest.IndexOf('.');
                            if (dot > 0)
                            {
                                string mode = rest.Substring(0, dot).ToLowerInvariant();
                                string itemId = rest.Substring(dot + 1);
                                int uses;
                                if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out uses) && uses >= 0)
                                    s.ModeDict(s.KeyUsesByMode, mode)[itemId] = uses;
                            }
                        }
                        else if (k.StartsWith("invsrc.", StringComparison.OrdinalIgnoreCase))
                        {
                            string mode = k.Substring(7).ToLowerInvariant();
                            s.InventorySourceByMode[mode] = v;
                        }
                        else if (k.StartsWith("cpreset.", StringComparison.OrdinalIgnoreCase))
                        {
                            string id = k.Substring(8);
                            CustomLoadoutPreset cp = DecodePreset(id, v);
                            if (cp != null) s.CustomPresets[cp.Id] = cp;
                        }
                        else if (k.StartsWith("plan.", StringComparison.OrdinalIgnoreCase))
                        {
                            string id = k.Substring(5);
                            PlannedRaid pr = DecodePlan(id, v);
                            if (pr != null) s.PlannedRaids.Add(pr);
                        }
                    }
                }
            }
            catch
            {
                s._loadFailed = true;
            }
            s.EnsureModeBuckets();
            return s;
        }

        void EnsureModeBuckets()
        {
            ModeDict(InventoryByMode, "pvp");
            ModeDict(InventoryByMode, "pve");
            ModeDict(InventoryByMode, "spt");
            ModeDict(KeyUsesByMode, "pvp");
            ModeDict(KeyUsesByMode, "pve");
            ModeDict(KeyUsesByMode, "spt");
        }

        Dictionary<string, int> ModeDict(Dictionary<string, Dictionary<string, int>> root, string mode)
        {
            string m = string.IsNullOrEmpty(mode) ? "pvp" : mode.ToLowerInvariant();
            Dictionary<string, int> d;
            if (!root.TryGetValue(m, out d))
            {
                d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                root[m] = d;
            }
            return d;
        }

        public Dictionary<string, int> CurrentInventory() { return ModeDict(InventoryByMode, Mode); }
        public Dictionary<string, int> CurrentKeyUses() { return ModeDict(KeyUsesByMode, Mode); }

        public int GetOwned(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            int v;
            return CurrentInventory().TryGetValue(itemId, out v) ? v : 0;
        }

        public void SetOwned(string itemId, int count)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            Dictionary<string, int> inv = CurrentInventory();
            if (count <= 0) inv.Remove(itemId);
            else inv[itemId] = count;
            if (!InventorySourceByMode.ContainsKey(Mode)) InventorySourceByMode[Mode] = "ручной ввод";
        }

        public int GetKeyUses(string itemId, int defaultMax)
        {
            int v;
            if (CurrentKeyUses().TryGetValue(itemId, out v)) return v;
            return defaultMax;
        }

        public void SetKeyUses(string itemId, int uses)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            if (uses < 0) CurrentKeyUses().Remove(itemId);
            else CurrentKeyUses()[itemId] = uses;
        }

        public string CurrentInventorySource()
        {
            string s;
            if (InventorySourceByMode.TryGetValue(Mode, out s) && !string.IsNullOrEmpty(s)) return s;
            if (CurrentInventory().Count > 0) return "ручной ввод";
            return "не указан (предполагается покупка)";
        }

        public void Save()
        {
            if (_loadFailed) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("map=" + SelectedMap);
                sb.AppendLine("extract=" + SelectedExtract);
                sb.AppendLine("auto_active=" + (AutoIncludeActiveQuests ? "1" : "0"));
                sb.AppendLine("mode=" + Mode);
                sb.AppendLine("budget=" + MaxBudget.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("preset=" + ActivePreset);
                sb.AppendLine("sel_quests=" + JoinSet(SelectedQuests));
                sb.AppendLine("exc_quests=" + JoinSet(ExcludedQuests));
                sb.AppendLine("exc_objectives=" + JoinSet(ExcludedObjectives));
                sb.AppendLine("prepared=" + JoinSet(PreparedKeys));
                sb.AppendLine("collapsed=" + JoinSet(CollapsedCategories));
                foreach (KeyValuePair<string, string> kv in InventorySourceByMode)
                    if (!string.IsNullOrEmpty(kv.Value)) sb.AppendLine("invsrc." + kv.Key + "=" + SafeVal(kv.Value));
                foreach (KeyValuePair<string, Dictionary<string, int>> modeKv in InventoryByMode)
                    foreach (KeyValuePair<string, int> itemKv in modeKv.Value)
                        if (itemKv.Value > 0) sb.AppendLine("inv." + modeKv.Key + "." + itemKv.Key + "=" + itemKv.Value.ToString(CultureInfo.InvariantCulture));
                foreach (KeyValuePair<string, Dictionary<string, int>> modeKv in KeyUsesByMode)
                    foreach (KeyValuePair<string, int> itemKv in modeKv.Value)
                        sb.AppendLine("keyuse." + modeKv.Key + "." + itemKv.Key + "=" + itemKv.Value.ToString(CultureInfo.InvariantCulture));
                foreach (KeyValuePair<string, CustomLoadoutPreset> kv in CustomPresets)
                    sb.AppendLine("cpreset." + kv.Key + "=" + EncodePreset(kv.Value));
                for (int i = 0; i < PlannedRaids.Count; i++)
                    sb.AppendLine("plan." + PlannedRaids[i].Id + "=" + EncodePlan(PlannedRaids[i]));
                string content = sb.ToString();
                string dir = Path.GetDirectoryName(StorePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                SafeFile.Write(StorePath, content, true);
                _loadedContent = content;
            }
            catch { }
        }

        static void SplitSet(string v, HashSet<string> target)
        {
            if (string.IsNullOrEmpty(v)) return;
            string[] parts = v.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length > 0) target.Add(p);
            }
        }

        static string JoinSet(HashSet<string> set)
        {
            List<string> items = new List<string>(set);
            items.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(",", items.ToArray());
        }

        static string SafeVal(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Replace("=", " ");
        }

        static string EncodePreset(CustomLoadoutPreset p)
        {
            return string.Join("|", new string[] {
                SafeVal(p.Name), SafeVal(p.ArmorId), SafeVal(p.HelmetId),
                SafeVal(p.HeadsetId), SafeVal(p.RigId), SafeVal(p.BackpackId),
                SafeVal(p.WeaponId), SafeVal(p.AmmoId),
                string.Join(",", p.ExtraItemIds.ToArray())
            });
        }

        static CustomLoadoutPreset DecodePreset(string id, string v)
        {
            string[] p = v.Split('|');
            if (p.Length < 8) return null;
            CustomLoadoutPreset cp = new CustomLoadoutPreset();
            cp.Id = id;
            cp.Name = p[0];
            cp.ArmorId = p[1];
            cp.HelmetId = p[2];
            cp.HeadsetId = p[3];
            cp.RigId = p[4];
            cp.BackpackId = p[5];
            cp.WeaponId = p[6];
            cp.AmmoId = p[7];
            if (p.Length >= 9 && p[8].Length > 0)
            {
                string[] ex = p[8].Split(',');
                for (int i = 0; i < ex.Length; i++)
                    if (ex[i].Trim().Length > 0) cp.ExtraItemIds.Add(ex[i].Trim());
            }
            return cp;
        }

        static string EncodePlan(PlannedRaid r)
        {
            return string.Join("|", new string[] {
                SafeVal(r.Name), SafeVal(r.MapKey), SafeVal(r.ExtractName),
                string.Join(",", r.QuestIds.ToArray())
            });
        }

        static PlannedRaid DecodePlan(string id, string v)
        {
            string[] p = v.Split('|');
            if (p.Length < 4) return null;
            PlannedRaid r = new PlannedRaid();
            r.Id = id;
            r.Name = p[0];
            r.MapKey = p[1];
            r.ExtractName = p[2];
            if (p[3].Length > 0)
            {
                string[] qs = p[3].Split(',');
                for (int i = 0; i < qs.Length; i++)
                    if (qs[i].Trim().Length > 0) r.QuestIds.Add(qs[i].Trim());
            }
            return r;
        }
    }
}
