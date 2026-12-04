using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace OpenRaid
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // Write next to the destination and atomically replace it only after the
    // complete content is on disk. Keep the previous state for recovery.
    static class SafeFile
    {
        public static void Write(string path, string content, bool backup)
        {
            // Avoid replacing a useful backup when nothing has changed.
            if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == content) return;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(true)))
                {
                    writer.Write(content);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temp, path, backup ? path + ".bak" : null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch { }
            }
        }
    }

    class StateConflictException : IOException
    {
        public StateConflictException() : base("Файл прогресса был изменён другой копией приложения.") { }
    }

    static class StateFile
    {
        public static string Read(string path)
        {
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }

        public static void WriteIfUnchanged(string path, string expected, string content)
        {
            using (Mutex mutex = new Mutex(false, @"Local\OpenRaid.StateFile"))
            {
                bool acquired = false;
                try
                {
                    try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (!acquired) throw new IOException("Файл прогресса занят другой копией OpenRaid.");
                    string current = Read(path);
                    if (!string.Equals(current, expected, StringComparison.Ordinal) &&
                        !string.Equals(current, content, StringComparison.Ordinal))
                        throw new StateConflictException();
                    SafeFile.Write(path, content, true);
                }
                finally { if (acquired) mutex.ReleaseMutex(); }
            }
        }
    }

    // ---------------------------------------------------------------- config

    class Config
    {
        public string Theme = "olive";
        public string ActiveProfile = "pvp";
        public bool TopMost;
        public int X = -1, Y = -1, W = 1420, H = 900;
        public string LastMap = "customs";
        public string LastFloor = "";
        public bool ShowPmc = true, ShowScav = true, ShowShared = true;
        public bool ShowTransitions = true, ShowKeys = true, ShowHazards = true;
        public bool ShowPlaces = true, ShowBosses = true, ShowZones = true;
        public bool OnlyMyQuests;
        public int QuestScope = 0; // 0 = active, 1 = selected, 2 = all
        public bool SidebarCollapsed;
        public string LogsPath = "";
        public string ScreenshotFolder = "";
        public bool ScreenshotTracking = true;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "config.ini");
            }
        }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "theme") c.Theme = v;
                    else if (k == "profile") c.ActiveProfile = (v == "pve" || v == "spt") ? v : "pvp";
                    else if (k == "topmost") c.TopMost = v == "1";
                    else if (k == "x") c.X = Int(v, -1);
                    else if (k == "y") c.Y = Int(v, -1);
                    else if (k == "w") c.W = Int(v, 1420);
                    else if (k == "h") c.H = Int(v, 900);
                    else if (k == "map") c.LastMap = v;
                    else if (k == "floor") c.LastFloor = v;
                    else if (k == "pmc") c.ShowPmc = v == "1";
                    else if (k == "scav") c.ShowScav = v == "1";
                    else if (k == "shared") c.ShowShared = v == "1";
                    else if (k == "transitions") c.ShowTransitions = v == "1";
                    else if (k == "keys") c.ShowKeys = v == "1";
                    else if (k == "hazards") c.ShowHazards = v == "1";
                    else if (k == "places") c.ShowPlaces = v == "1";
                    else if (k == "bosses") c.ShowBosses = v == "1";
                    else if (k == "zones") c.ShowZones = v == "1";
                    else if (k == "onlymy") c.OnlyMyQuests = v == "1";
                    else if (k == "quest_scope") c.QuestScope = Int(v, 0);
                    else if (k == "sidebar_collapsed") c.SidebarCollapsed = v == "1";
                    else if (k == "logs") c.LogsPath = v;
                    else if (k == "screenshot_folder") c.ScreenshotFolder = v;
                    else if (k == "screenshot_tracking") c.ScreenshotTracking = v == "1";
                }
                if (c.OnlyMyQuests && c.QuestScope == 0) c.QuestScope = 0;
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("theme=" + Theme);
                sb.AppendLine("profile=" + ActiveProfile);
                sb.AppendLine("topmost=" + (TopMost ? "1" : "0"));
                sb.AppendLine("x=" + X);
                sb.AppendLine("y=" + Y);
                sb.AppendLine("w=" + W);
                sb.AppendLine("h=" + H);
                sb.AppendLine("map=" + LastMap);
                sb.AppendLine("floor=" + LastFloor);
                sb.AppendLine("pmc=" + (ShowPmc ? "1" : "0"));
                sb.AppendLine("scav=" + (ShowScav ? "1" : "0"));
                sb.AppendLine("shared=" + (ShowShared ? "1" : "0"));
                sb.AppendLine("transitions=" + (ShowTransitions ? "1" : "0"));
                sb.AppendLine("keys=" + (ShowKeys ? "1" : "0"));
                sb.AppendLine("hazards=" + (ShowHazards ? "1" : "0"));
                sb.AppendLine("places=" + (ShowPlaces ? "1" : "0"));
                sb.AppendLine("bosses=" + (ShowBosses ? "1" : "0"));
                sb.AppendLine("zones=" + (ShowZones ? "1" : "0"));
                sb.AppendLine("onlymy=" + (OnlyMyQuests ? "1" : "0"));
                sb.AppendLine("quest_scope=" + QuestScope);
                sb.AppendLine("sidebar_collapsed=" + (SidebarCollapsed ? "1" : "0"));
                sb.AppendLine("logs=" + LogsPath);
                sb.AppendLine("screenshot_folder=" + ScreenshotFolder);
                sb.AppendLine("screenshot_tracking=" + (ScreenshotTracking ? "1" : "0"));
                SafeFile.Write(FilePath, sb.ToString(), false);
            }
            catch { }
        }

        static int Int(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }

    // ----------------------------------------------------------------- state

    class State
    {
        public Dictionary<string, int> QuestState = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> ObjectiveState = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Kappa = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PointF> Player = new Dictionary<string, PointF>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, float> PlayerElevation = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public int CharacterLevel = 0;
        public string CharacterFaction = "";
        public Dictionary<string, int> TraderLoyalty = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> TraderStanding = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> SelectedRouteQuests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool _loadFailed;
        string _filePath;
        string ProgressPath { get { return _filePath ?? FilePath; } }
        string _loadedContent;
        string _recoveryPath;
        bool _conflictWarned;

        static string FilePath { get { return PathForProfile("pvp"); } }

        public static string PathForProfile(string profile)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
            Directory.CreateDirectory(dir);
            if (string.Equals(profile, "pve", StringComparison.OrdinalIgnoreCase)) return Path.Combine(dir, "state-pve.ini");
            if (string.Equals(profile, "spt", StringComparison.OrdinalIgnoreCase)) return Path.Combine(dir, "state-spt.ini");
            return Path.Combine(dir, "state.ini");
        }

        public static State Load() { return LoadFrom(FilePath); }
        public static State LoadProfile(string profile) { return LoadFrom(PathForProfile(profile)); }
        public static State LoadFrom(string path)
        {
            State s = new State();
            s._filePath = path;
            try
            {
                s._loadedContent = StateFile.Read(s.ProgressPath);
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
                    if (k.StartsWith("quest.", StringComparison.OrdinalIgnoreCase))
                    {
                        int st;
                        if (int.TryParse(v, out st) && st != 0)
                            s.QuestState[k.Substring(6)] = st;
                    }
                    else if (k.StartsWith("objective.", StringComparison.OrdinalIgnoreCase))
                    {
                        int progress;
                        if (int.TryParse(v, out progress) && progress > 0) s.ObjectiveState[k.Substring(10)] = progress;
                    }
                    else if (k.StartsWith("kappa.", StringComparison.OrdinalIgnoreCase))
                    {
                        if (v == "1") s.Kappa.Add(k.Substring(6));
                    }
                    else if (k.StartsWith("player.y.", StringComparison.OrdinalIgnoreCase))
                    {
                        float py;
                        if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                            s.PlayerElevation[k.Substring(9)] = py;
                    }
                    else if (string.Equals(k, "player.level", StringComparison.OrdinalIgnoreCase))
                    {
                        int lvl;
                        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out lvl) && lvl >= 0)
                            s.CharacterLevel = lvl;
                    }
                    else if (string.Equals(k, "player.faction", StringComparison.OrdinalIgnoreCase))
                    {
                        s.CharacterFaction = v;
                    }
                    else if (k.StartsWith("trader.ll.", StringComparison.OrdinalIgnoreCase))
                    {
                        int ll;
                        if (int.TryParse(v, out ll) && ll > 0) s.TraderLoyalty[k.Substring(10)] = ll;
                    }
                    else if (k.StartsWith("trader.rep.", StringComparison.OrdinalIgnoreCase))
                    {
                        double rep;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out rep))
                            s.TraderStanding[k.Substring(11)] = rep;
                    }
                    else if (k.StartsWith("route.quest.", StringComparison.OrdinalIgnoreCase))
                    {
                        if (v == "1") s.SelectedRouteQuests.Add(k.Substring(12));
                    }
                    else if (k.StartsWith("player.", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] p = v.Split(',');
                        float x, z;
                        if (p.Length == 2 && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                            && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                            s.Player[k.Substring(7)] = new PointF(x, z);
                    }
                    }
                }
            }
            catch (Exception ex)
            {
                s._loadFailed = true;
                MessageBox.Show("Не удалось прочитать прогресс. Сохранение отключено до перезапуска, чтобы не перезаписать файл.\n\n" + ex.Message,
                    "OpenRaid — ошибка загрузки", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return s;
        }

        public void Save()
        {
            if (_loadFailed) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                if (CharacterLevel > 0) sb.AppendLine("player.level=" + CharacterLevel.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(CharacterFaction)) sb.AppendLine("player.faction=" + CharacterFaction);
                foreach (KeyValuePair<string, int> kv in TraderLoyalty)
                    if (kv.Value > 0) sb.AppendLine("trader.ll." + kv.Key + "=" + kv.Value);
                foreach (KeyValuePair<string, double> kv in TraderStanding)
                    sb.AppendLine("trader.rep." + kv.Key + "=" + kv.Value.ToString("0.###", CultureInfo.InvariantCulture));
                foreach (KeyValuePair<string, int> kv in QuestState)
                    if (kv.Value != 0) sb.AppendLine("quest." + kv.Key + "=" + kv.Value);
                foreach (KeyValuePair<string, int> kv in ObjectiveState)
                    if (kv.Value > 0) sb.AppendLine("objective." + kv.Key + "=" + kv.Value);
                foreach (string id in Kappa)
                    sb.AppendLine("kappa." + id + "=1");
                foreach (string id in SelectedRouteQuests)
                    sb.AppendLine("route.quest." + id + "=1");
                foreach (KeyValuePair<string, PointF> kv in Player)
                    sb.AppendLine("player." + kv.Key + "=" +
                        kv.Value.X.ToString("0.###", CultureInfo.InvariantCulture) + "," +
                        kv.Value.Y.ToString("0.###", CultureInfo.InvariantCulture));
                foreach (KeyValuePair<string, float> kv in PlayerElevation)
                    sb.AppendLine("player.y." + kv.Key + "=" + kv.Value.ToString("0.###", CultureInfo.InvariantCulture));
                string content = sb.ToString();
                try
                {
                    StateFile.WriteIfUnchanged(ProgressPath, _loadedContent, content);
                    _loadedContent = content;
                }
                catch (StateConflictException)
                {
                    if (_recoveryPath == null)
                        _recoveryPath = Path.Combine(Path.GetDirectoryName(ProgressPath),
                            "state-conflict-" + Guid.NewGuid().ToString("N") + ".ini");
                    SafeFile.Write(_recoveryPath, content, false);
                    if (!_conflictWarned)
                    {
                        _conflictWarned = true;
                        MessageBox.Show("Прогресс изменился в другой копии OpenRaid. Основной файл сохранён без изменений.\n\n" +
                            "Отметки этой копии записаны отдельно: " + _recoveryPath +
                            "\n\nЗакройте лишние копии и сравните файлы перед восстановлением.",
                            "OpenRaid — конфликт прогресса", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось сохранить прогресс. Проверьте доступ к папке OpenRaid.\n\n" + ex.Message,
                    "OpenRaid — ошибка сохранения", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public int GetQuest(string id)
        {
            int v;
            return QuestState.TryGetValue(id, out v) ? v : 0;
        }

        public bool IsQuestActiveOrReady(string id)
        {
            int v = GetQuest(id);
            return v == 1 || v == 3;
        }

        public bool IsQuestCompleted(string id)
        {
            return GetQuest(id) == 2;
        }

        public void SetQuest(string id, int value)
        {
            if (value == 0) QuestState.Remove(id);
            else QuestState[id] = value;
        }

        public int GetTraderLoyalty(string trader)
        {
            int v;
            return !string.IsNullOrEmpty(trader) && TraderLoyalty.TryGetValue(trader, out v) ? v : 0;
        }

        public int GetObjective(string questId, string objectiveId)
        {
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(objectiveId)) return 0;
            int value; return ObjectiveState.TryGetValue(questId + "." + objectiveId, out value) ? value : 0;
        }
        public void SetObjective(string questId, string objectiveId, int progress)
        {
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(objectiveId)) return;
            string key = questId + "." + objectiveId;
            if (progress <= 0) ObjectiveState.Remove(key); else ObjectiveState[key] = progress;
        }
        public void ClearProgress()
        {
            QuestState.Clear();
            ObjectiveState.Clear();
            Kappa.Clear();
            Player.Clear();
            PlayerElevation.Clear();
            SelectedRouteQuests.Clear();
            TraderLoyalty.Clear();
            TraderStanding.Clear();
            CharacterLevel = 0;
            CharacterFaction = "";
        }
    }

    // ----------------------------------------------------------------- theme

    class Theme
    {
        public Color Bg, Panel, PanelAlt, Border, Text, Muted, Accent, AccentDark, OnAccent, Good, Bad, Warn;

        public static Theme Current;

        public static readonly string[] Keys = { "olive", "blackmc", "metal", "telnyashka" };
        public static readonly string[] Names = { "Олива", "Чёрный мультикам", "Металл", "Тельняшка" };

        public static int IndexOf(string key)
        {
            for (int i = 0; i < Keys.Length; i++)
                if (Keys[i] == key) return i;
            return 0;
        }

        public static Theme Get(string key)
        {
            Theme t = new Theme();
            if (key == "blackmc")
            {
                t.Bg = Color.FromArgb(10, 12, 16);
                t.Panel = Color.FromArgb(17, 21, 27);
                t.PanelAlt = Color.FromArgb(24, 30, 38);
                t.Border = Color.FromArgb(42, 51, 63);
                t.Text = Color.FromArgb(236, 241, 247);
                t.Muted = Color.FromArgb(148, 161, 176);
                t.Accent = Color.FromArgb(136, 178, 214);
                t.AccentDark = Color.FromArgb(58, 86, 112);
                t.OnAccent = Color.FromArgb(10, 12, 16);
                t.Good = Color.FromArgb(106, 206, 138);
                t.Bad = Color.FromArgb(232, 102, 114);
                t.Warn = Color.FromArgb(238, 182, 86);
            }
            else if (key == "metal")
            {
                t.Bg = Color.FromArgb(16, 18, 22);
                t.Panel = Color.FromArgb(24, 28, 35);
                t.PanelAlt = Color.FromArgb(32, 37, 46);
                t.Border = Color.FromArgb(52, 60, 72);
                t.Text = Color.FromArgb(235, 240, 246);
                t.Muted = Color.FromArgb(154, 164, 178);
                t.Accent = Color.FromArgb(196, 206, 220);
                t.AccentDark = Color.FromArgb(88, 98, 112);
                t.OnAccent = Color.FromArgb(16, 18, 22);
                t.Good = Color.FromArgb(116, 200, 142);
                t.Bad = Color.FromArgb(228, 108, 118);
                t.Warn = Color.FromArgb(228, 184, 98);
            }
            else if (key == "telnyashka")
            {
                t.Bg = Color.FromArgb(9, 13, 20);
                t.Panel = Color.FromArgb(15, 22, 32);
                t.PanelAlt = Color.FromArgb(22, 32, 46);
                t.Border = Color.FromArgb(38, 56, 78);
                t.Text = Color.FromArgb(234, 242, 250);
                t.Muted = Color.FromArgb(146, 168, 190);
                t.Accent = Color.FromArgb(86, 178, 242);
                t.AccentDark = Color.FromArgb(38, 86, 126);
                t.OnAccent = Color.FromArgb(8, 12, 18);
                t.Good = Color.FromArgb(106, 206, 152);
                t.Bad = Color.FromArgb(234, 106, 118);
                t.Warn = Color.FromArgb(238, 188, 92);
            }
            else
            {
                t.Bg = Color.FromArgb(12, 15, 11);
                t.Panel = Color.FromArgb(19, 24, 17);
                t.PanelAlt = Color.FromArgb(27, 34, 24);
                t.Border = Color.FromArgb(46, 57, 41);
                t.Text = Color.FromArgb(235, 241, 226);
                t.Muted = Color.FromArgb(152, 166, 140);
                t.Accent = Color.FromArgb(172, 208, 104);
                t.AccentDark = Color.FromArgb(78, 98, 44);
                t.OnAccent = Color.FromArgb(12, 15, 11);
                t.Good = Color.FromArgb(118, 204, 124);
                t.Bad = Color.FromArgb(230, 104, 114);
                t.Warn = Color.FromArgb(236, 182, 88);
            }
            return t;
        }
    }

    // ---------------------------------------------------------------- models

    class QuestItem
    {
        public string ItemId;
        public int Count;
    }

    class QuestObjective
    {
        public string Id, Text;
        public int Count;
        public ObjectiveKind Kind = ObjectiveKind.Other;
        public bool FoundInRaid;
        public bool Optional;
        public List<string> MapKeys = new List<string>();
        public List<string> RequiredKeyIds = new List<string>();
        public List<string> ActionItemIds = new List<string>();
        public int PlantTime;
        public string Modes = "all";
        public List<QuestLocationPoint> Locations = new List<QuestLocationPoint>();

        public QuestObjective()
        {
            Id = "";
            Text = "";
        }
    }

    class Quest
    {
        public string Id, Name, Trader, MapKey, MapName, Type, Desc;
        public int Level;
        public List<QuestItem> Items = new List<QuestItem>();
        public List<QuestObjective> Objectives = new List<QuestObjective>();
        public QuestRequirements Requirements;
    }

    class Item
    {
        public string Id, Name, Short;
        public long Price;
        public bool Kappa;
        public List<string> Quests = new List<string>();
    }

    class KappaItem
    {
        public string Id, Name, Short;
        public int Count, Order;
    }

    class Boss
    {
        public string Name, Maps, Image;
        public int Hp, Chance;
    }

    class ItemProps
    {
        public string Id;
        public int Width = 1, Height = 1, GridCells, ArmorClass, MaxUsage, Penetration, Damage, HpResource, Energy, Hydration;
        public string Caliber = "";
    }

    class QuestKeyEntry
    {
        public string QuestId, ObjectiveId, MapKey, KeyItemId;
        public int AltGroup;
    }

    // ------------------------------------------------------------- data store

    class DataStore
    {
        public string DataDir;
        public Dictionary<string, string> Meta = new Dictionary<string, string>();
        public List<Quest> Quests = new List<Quest>();
        public Dictionary<string, Quest> QuestById = new Dictionary<string, Quest>(StringComparer.OrdinalIgnoreCase);
        public List<Item> Items = new List<Item>();
        public Dictionary<string, Item> ItemById = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        public List<KappaItem> Kappa = new List<KappaItem>();
        public List<Boss> Bosses = new List<Boss>();
        public Dictionary<string, string> Traders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> ItemParents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ItemProps> ItemProps = new Dictionary<string, ItemProps>(StringComparer.OrdinalIgnoreCase);
        public List<QuestKeyEntry> QuestKeys = new List<QuestKeyEntry>();
        public bool HasKeyData;
        public MapData Maps = new MapData();
        public List<string> DataWarnings = new List<string>();

        public static string FindDataDir()
        {
            string[] candidates = new string[]
            {
                Path.Combine(Application.StartupPath, "data"),
                Path.Combine(Application.StartupPath, "..", "data"),
                Path.Combine(Application.StartupPath, "..", "..", "data"),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                string p = Path.GetFullPath(candidates[i]);
                if (File.Exists(Path.Combine(p, "quests.tsv")) && File.Exists(Path.Combine(p, "tmap-data.txt")))
                    return p;
            }
            // An incomplete data folder is still more useful than an unrelated
            // non-existent default: load what is present and report the rest.
            for (int i = 0; i < candidates.Length; i++)
            {
                string p = Path.GetFullPath(candidates[i]);
                if (File.Exists(Path.Combine(p, "quests.tsv")) || File.Exists(Path.Combine(p, "tmap-data.txt"))) return p;
            }
            return Path.GetFullPath(Path.Combine(Application.StartupPath, "data"));
        }

        public static DataStore Load()
        {
            return LoadFrom(FindDataDir());
        }

        public static DataStore LoadFrom(string directory)
        {
            DataStore d = new DataStore();
            d.DataDir = directory;
            Images.Root = directory;
            d.LoadPart("tmap-data.txt", true, delegate { d.Maps = MapData.Load(Path.Combine(directory, "tmap-data.txt")); });
            d.LoadPart("meta.txt", false, d.LoadMeta);
            d.LoadPart("quests.tsv", true, d.LoadQuests);
            d.LoadPart("objectives.tsv", false, d.LoadObjectives);
            d.LoadPart("quest_locations.tsv", false, d.LoadQuestLocations);
            d.LoadPart("quest_requirements.tsv", false, d.LoadQuestRequirements);
            d.LoadPart("items.tsv", true, d.LoadItems);
            d.LoadPart("kappa.tsv", true, d.LoadKappa);
            d.LoadPart("bosses.tsv", true, d.LoadBosses);
            d.LoadPart("traders.tsv", false, d.LoadTraders);
            d.LoadPart("item_parents.tsv", false, d.LoadItemParents);
            d.LoadPart("item_props.tsv", false, d.LoadItemProps);
            d.LoadPart("quest_keys.tsv", false, d.LoadQuestKeys);
            return d;
        }

        void LoadPart(string name, bool required, Action load)
        {
            if (!File.Exists(Path.Combine(DataDir, name)))
            {
                if (required) DataWarnings.Add(name + ": файл отсутствует");
                return;
            }
            try { load(); }
            catch (Exception ex) { DataWarnings.Add(name + ": " + ex.Message); }
        }

        void LoadMeta()
        {
            string path = Path.Combine(DataDir, "meta.txt");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) Meta[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
        }

        static string[] Row(string line)
        {
            return line.Split('\t');
        }

        void LoadQuests()
        {
            string path = Path.Combine(DataDir, "quests.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length < 9) continue;
                Quest q = new Quest();
                q.Id = p[0];
                q.Name = p[1];
                q.Trader = p[2];
                q.MapKey = p[3];
                q.MapName = p[4];
                int level;
                int.TryParse(p[5], out level);
                q.Level = level;
                q.Type = p[6];
                q.Desc = p[7];
                if (p[8].Length > 0)
                {
                    foreach (string part in p[8].Split(','))
                    {
                        string[] kv = part.Split(':');
                        if (kv.Length != 2) continue;
                        QuestItem qi = new QuestItem();
                        qi.ItemId = kv[0];
                        int count;
                        int.TryParse(kv[1], out count);
                        qi.Count = Math.Max(1, count);
                        q.Items.Add(qi);
                    }
                }
                Quests.Add(q);
                QuestById[q.Id] = q;
            }
        }

        static List<string> SplitCsv(string s)
        {
            List<string> r = new List<string>();
            if (string.IsNullOrEmpty(s)) return r;
            string[] parts = s.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0 && !r.Contains(t)) r.Add(t);
            }
            return r;
        }

        void LoadObjectives()
        {
            string path = Path.Combine(DataDir, "objectives.tsv");
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = Row(line);
                Quest quest;
                if (p.Length < 3 || !QuestById.TryGetValue(p[0], out quest) || p[1].Length == 0) continue;
                int count;
                int.TryParse(p[2], out count);
                QuestObjective obj = new QuestObjective { Id = p.Length > 3 ? p[3] : "", Text = p[1], Count = count };
                if (p.Length >= 12)
                {
                    obj.Kind = ObjectiveKindHelper.Parse(p[4]);
                    obj.FoundInRaid = p[5] == "1";
                    obj.Optional = p[6] == "1";
                    obj.MapKeys = SplitCsv(p[7]);
                    obj.RequiredKeyIds = SplitCsv(p[8]);
                    obj.ActionItemIds = SplitCsv(p[9]);
                    int pt;
                    if (int.TryParse(p[10], out pt)) obj.PlantTime = pt;
                    obj.Modes = string.IsNullOrEmpty(p[11]) ? "all" : p[11];
                }
                quest.Objectives.Add(obj);
            }
        }

        void LoadQuestLocations()
        {
            string path = Path.Combine(DataDir, "quest_locations.tsv");
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = Row(line);
                if (p.Length < 11) continue;
                Quest q = FindQuest(p[0]);
                if (q == null) continue;
                float x, y, z, top, bottom;
                if (!float.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                    !float.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out y) ||
                    !float.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) continue;
                float.TryParse(p[9], NumberStyles.Float, CultureInfo.InvariantCulture, out top);
                float.TryParse(p[10], NumberStyles.Float, CultureInfo.InvariantCulture, out bottom);

                QuestLocationPoint loc = new QuestLocationPoint();
                loc.QuestId = p[0];
                loc.ObjectiveId = p[1];
                loc.MapKey = p[2];
                loc.ZoneId = p[3];
                loc.PointKind = p[4];
                loc.IsAlternative = p[5] == "1";
                loc.X = x; loc.Y = y; loc.Z = z;
                loc.Top = top; loc.Bottom = bottom;
                if (p.Length >= 12 && p[11].Length > 0)
                {
                    string[] pts = p[11].Split(' ');
                    for (int k = 0; k < pts.Length; k++)
                    {
                        string[] xy = pts[k].Split(',');
                        float ox, oz;
                        if (xy.Length == 2 &&
                            float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out ox) &&
                            float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out oz))
                            loc.Outline.Add(new PointF(ox, oz));
                    }
                }

                for (int i = 0; i < q.Objectives.Count; i++)
                {
                    if (string.Equals(q.Objectives[i].Id, loc.ObjectiveId, StringComparison.OrdinalIgnoreCase))
                    {
                        q.Objectives[i].Locations.Add(loc);
                        break;
                    }
                }
            }
        }

        void LoadQuestRequirements()
        {
            string path = Path.Combine(DataDir, "quest_requirements.tsv");
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = Row(line);
                if (p.Length < 11) continue;
                Quest q = FindQuest(p[0]);
                if (q == null) continue;
                QuestRequirements r = new QuestRequirements();
                r.QuestId = p[0];
                int lvl;
                int.TryParse(p[1], out lvl);
                r.MinLevel = lvl;
                r.Faction = p[2];
                r.Modes = string.IsNullOrEmpty(p[3]) ? "all" : p[3];
                r.KappaRequired = p[4] == "1";
                r.LightkeeperRequired = p[5] == "1";
                if (p[6].Length > 0)
                {
                    foreach (string tok in p[6].Split(';'))
                    {
                        string[] f = tok.Split(':');
                        if (f.Length < 3) continue;
                        QuestPrereq pr = new QuestPrereq();
                        pr.QuestId = f[0];
                        foreach (string stCode in f[1].Split(','))
                        {
                            int code;
                            if (int.TryParse(stCode, out code)) pr.RequiredStatuses.Add(code);
                        }
                        int delay;
                        int.TryParse(f[2], out delay);
                        pr.DelaySeconds = delay;
                        r.Prereqs.Add(pr);
                    }
                }
                if (p[7].Length > 0)
                {
                    foreach (string tok in p[7].Split(';'))
                    {
                        string[] f = tok.Split(':');
                        if (f.Length < 4) continue;
                        double val;
                        if (!double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out val)) continue;
                        r.TraderReqs.Add(new TraderReq { Trader = f[0], Kind = f[1], Compare = f[2], Value = val });
                    }
                }
                if (p[8].Length > 0)
                {
                    foreach (string fid in p[8].Split(';'))
                        if (fid.Length > 0) r.FailQuests.Add(fid);
                }
                r.OtherUncertain = p[9];
                r.WikiUrl = p[10];
                q.Requirements = r;
            }
        }

        void LoadItems()
        {
            string path = Path.Combine(DataDir, "items.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length < 6) continue;
                Item it = new Item();
                it.Id = p[0];
                it.Name = p[1];
                it.Short = p[2];
                long price;
                long.TryParse(p[3], out price);
                it.Price = price;
                it.Kappa = p[4] == "1";
                if (p[5].Length > 0)
                    it.Quests.AddRange(p[5].Split(','));
                Items.Add(it);
                ItemById[it.Id] = it;
            }
        }

        void LoadKappa()
        {
            string path = Path.Combine(DataDir, "kappa.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length < 5) continue;
                KappaItem k = new KappaItem();
                k.Id = p[0];
                k.Name = p[1];
                k.Short = p[2];
                int count, order;
                int.TryParse(p[3], out count);
                int.TryParse(p[4], out order);
                k.Count = Math.Max(1, count);
                k.Order = order;
                Kappa.Add(k);
            }
            Kappa.Sort(delegate(KappaItem a, KappaItem b) { return a.Order.CompareTo(b.Order); });
        }

        void LoadBosses()
        {
            string path = Path.Combine(DataDir, "bosses.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length < 4) continue;
                Boss b = new Boss();
                b.Name = p[0];
                int hp, chance;
                int.TryParse(p[1], out hp);
                int.TryParse(p[3], out chance);
                b.Hp = hp;
                b.Maps = p[2];
                b.Chance = chance;
                if (p.Length >= 5) b.Image = p[4];
                Bosses.Add(b);
            }
        }

        void LoadTraders()
        {
            string path = Path.Combine(DataDir, "traders.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length >= 2) Traders[p[0]] = p[1];
            }
        }

        void LoadItemParents()
        {
            string path = Path.Combine(DataDir, "item_parents.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length >= 2 && p[0].Length > 0) ItemParents[p[0]] = p[1];
            }
        }

        void LoadItemProps()
        {
            string path = Path.Combine(DataDir, "item_props.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                if (p.Length < 12 || p[0].Length == 0) continue;
                ItemProps ip = new ItemProps();
                ip.Id = p[0];
                int.TryParse(p[1], out ip.Width); if (ip.Width < 1) ip.Width = 1;
                int.TryParse(p[2], out ip.Height); if (ip.Height < 1) ip.Height = 1;
                int.TryParse(p[3], out ip.GridCells);
                int.TryParse(p[4], out ip.ArmorClass);
                int.TryParse(p[5], out ip.MaxUsage);
                ip.Caliber = p[6];
                int.TryParse(p[7], out ip.Penetration);
                int.TryParse(p[8], out ip.Damage);
                int.TryParse(p[9], out ip.HpResource);
                int.TryParse(p[10], out ip.Energy);
                int.TryParse(p[11], out ip.Hydration);
                ItemProps[ip.Id] = ip;
            }
        }

        void LoadQuestKeys()
        {
            string path = Path.Combine(DataDir, "quest_keys.tsv");
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = Row(line);
                if (p.Length < 5 || p[0].Length == 0 || p[4].Length == 0) continue;
                int alt = 0;
                int.TryParse(p[3], out alt);
                QuestKeys.Add(new QuestKeyEntry
                {
                    QuestId = p[0],
                    ObjectiveId = p[1],
                    MapKey = p[2],
                    AltGroup = alt,
                    KeyItemId = p[4]
                });
            }
            HasKeyData = QuestKeys.Count > 0;
        }

        public bool IsInCategory(string itemId, string categoryId)
        {
            if (string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(categoryId)) return false;
            string cur = itemId;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrEmpty(cur) && seen.Add(cur))
            {
                if (string.Equals(cur, categoryId, StringComparison.OrdinalIgnoreCase)) return true;
                string next;
                if (!ItemParents.TryGetValue(cur, out next)) break;
                cur = next;
            }
            return false;
        }

        public string MapTitle(string key)
        {
            if (Maps != null && Maps.GetMap(key) != null) return Maps.Title(key);
            for (int i = 0; i < Quests.Count; i++)
                if (string.Equals(Quests[i].MapKey, key, StringComparison.OrdinalIgnoreCase) && Quests[i].MapName.Length > 0)
                    return Quests[i].MapName;
            return key;
        }

        public Item FindItem(string id)
        {
            Item it;
            return ItemById.TryGetValue(id, out it) ? it : null;
        }

        public Quest FindQuest(string id)
        {
            Quest q;
            return QuestById.TryGetValue(id, out q) ? q : null;
        }
    }

    // ------------------------------------------------------------- icon cache

    static class IconCache
    {
        static readonly Dictionary<string, Image> Memory = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        class IconWaiter
        {
            public Control Owner;
            public Action<Image> Done;
        }
        static readonly Dictionary<string, List<IconWaiter>> Loading =
            new Dictionary<string, List<IconWaiter>>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();
        static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid", "icons");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static Image GetCached(string id)
        {
            lock (Sync)
            {
                Image img;
                if (Memory.TryGetValue(id, out img)) return img;
            }
            string path = Path.Combine(Dir, id + ".jpg");
            if (!File.Exists(path)) return null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    Image copy = new Bitmap(src);
                    lock (Sync) Memory[id] = copy;
                    return copy;
                }
            }
            catch { return null; }
        }

        public static void LoadAsync(string id, Control owner, Action<Image> done)
        {
            Image cached = GetCached(id);
            if (cached != null)
            {
                done(cached);
                return;
            }
            lock (Sync)
            {
                List<IconWaiter> waiters;
                if (Loading.TryGetValue(id, out waiters))
                {
                    waiters.Add(new IconWaiter { Owner = owner, Done = done });
                    return;
                }
                Loading[id] = new List<IconWaiter> { new IconWaiter { Owner = owner, Done = done } };
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image image = null;
                try
                {
                    string path = Path.Combine(Dir, id + ".jpg");
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "OpenRaid/1.0";
                        wc.DownloadFile("https://assets.tarkov.dev/" + id + "-icon.jpg", path);
                    }
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image src = Image.FromStream(fs))
                        image = new Bitmap(src);
                    lock (Sync) Memory[id] = image;
                }
                catch { }
                List<IconWaiter> waiters;
                lock (Sync)
                {
                    waiters = Loading[id];
                    Loading.Remove(id);
                }
                foreach (IconWaiter waiter in waiters)
                {
                    IconWaiter current = waiter;
                    if (current.Owner == null || !current.Owner.IsHandleCreated || current.Owner.IsDisposed) continue;
                    try
                    {
                        current.Owner.BeginInvoke((MethodInvoker)delegate
                        {
                            if (!current.Owner.IsDisposed) current.Done(image);
                        });
                    }
                    catch { }
                }
            });
        }

        public static Bitmap Placeholder(string name, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (SolidBrush bg = new SolidBrush(Theme.Current.PanelAlt))
                    g.FillRectangle(bg, 0, 0, size, size);
                using (Pen p = new Pen(Theme.Current.Border))
                    g.DrawRectangle(p, 0, 0, size - 1, size - 1);
                string letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
                using (Font f = new Font("Segoe UI", size * 0.38f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Theme.Current.Muted))
                {
                    SizeF sz = g.MeasureString(letter, f);
                    g.DrawString(letter, f, b, (size - sz.Width) / 2f, (size - sz.Height) / 2f);
                }
            }
            return bmp;
        }
    }

    // --------------------------------------------------------------- log sync

    static class LogSync
    {
        static readonly Regex IdRx = new Regex(@"\b[0-9a-fA-F]{24}\b", RegexOptions.Compiled);

        public static string DefaultPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Temp", "Battlestate Games", "EscapeFromTarkov", "Logs");
        }

        public static List<string> FindCandidatePaths(string configured)
        {
            List<string> paths = new List<string>();
            Action<string> add = delegate(string p)
            {
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !paths.Contains(p)) paths.Add(p);
            };
            add(configured);
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov"))
                {
                    if (k != null)
                    {
                        string loc = k.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc)) add(Path.Combine(loc, "Logs"));
                    }
                }
            }
            catch { }
            add(@"C:\Battlestate Games\EFT\Logs");
            add(@"C:\Battlestate Games\EFT (live)\Logs");
            add(@"C:\Games\EFT\Logs");
            add(DefaultPath());
            return paths;
        }

        public static string ResolveRoot(string configured)
        {
            List<string> c = FindCandidatePaths(configured);
            if (c.Count > 0) return c[0];
            return string.IsNullOrEmpty(configured) ? DefaultPath() : configured;
        }

        public static string DetectRecentMap(DataStore data, string configuredRoot)
        {
            if (data == null || data.Maps == null || data.Maps.Scenes.Count == 0) return null;
            string root = ResolveRoot(configuredRoot);
            if (!Directory.Exists(root)) return null;
            try
            {
                string[] files = Directory.GetFiles(root, "*application*.log", SearchOption.AllDirectories);
                if (files.Length == 0) return null;
                Array.Sort(files, delegate(string a, string b)
                {
                    return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                });
                string latest = files[0];
                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(latest)).TotalHours > 12) return null;
                string[] lines = File.ReadAllLines(latest, Encoding.UTF8);
                for (int i = lines.Length - 1; i >= Math.Max(0, lines.Length - 300); i--)
                {
                    string line = lines[i];
                    if (line.IndexOf("Location", StringComparison.OrdinalIgnoreCase) < 0 &&
                        line.IndexOf("scene", StringComparison.OrdinalIgnoreCase) < 0 &&
                        line.IndexOf(".bundle", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string found = null;
                    int hits = 0;
                    foreach (SceneMapping sm in data.Maps.Scenes)
                    {
                        bool match = (!string.IsNullOrEmpty(sm.NameId) && line.IndexOf(sm.NameId, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                     (!string.IsNullOrEmpty(sm.ScenePath) && line.IndexOf(sm.ScenePath, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (match && found != sm.MapKey)
                        {
                            found = sm.MapKey;
                            hits++;
                        }
                    }
                    if (hits == 1) return found;
                    if (hits > 1) return null;
                }
            }
            catch { }
            return null;
        }

        public static int Sync(DataStore data, State state, string root, out string report)
        {
            report = "";
            if (string.IsNullOrEmpty(root)) root = ResolveRoot(root);
            if (!Directory.Exists(root))
            {
                report = "Папка логов не найдена:\n" + root +
                    "\n\nУкажите путь вручную в настройках. Для SPT используйте импорт профиля.";
                return 0;
            }
            string[] files;
            try { files = Directory.GetFiles(root, "*.log", SearchOption.AllDirectories); }
            catch (Exception ex) { report = "Не удалось прочитать логи: " + ex.Message; return 0; }
            Array.Sort(files, delegate(string a, string b)
            {
                return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
            });
            HashSet<string> changedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int scanned = 0;
            int limit = Math.Min(files.Length, 200);
            // Select the newest files, then process them oldest to newest so that
            // later events win over earlier events for the same quest.
            for (int i = limit - 1; i >= 0; i--)
            {
                string[] lines;
                try { lines = File.ReadAllLines(files[i], Encoding.UTF8); }
                catch { continue; }
                scanned++;
                for (int n = 0; n < lines.Length; n++)
                {
                    string line = lines[n];
                    MatchCollection ids = IdRx.Matches(line);
                    if (ids.Count == 0) continue;
                    string context = line.ToLowerInvariant();
                    int value = -1;
                    if (Regex.IsMatch(context, @"(availableforfinish|ready.*turn|готов.*сдач)"))
                        value = 3;
                    else if (Regex.IsMatch(context, @"(complete|completed|success|finish|finished|выполн|заверш)"))
                        value = 2;
                    else if (Regex.IsMatch(context, @"(accept|accepted|start|started|принят|взят)"))
                        value = 1;
                    else if (Regex.IsMatch(context, @"(fail|failed|провал)"))
                        value = 0;
                    if (value < 0) continue;
                    for (int k = 0; k < ids.Count; k++)
                    {
                        string id = ids[k].Value.ToLowerInvariant();
                        Quest q = data.FindQuest(id);
                        if (q == null) continue;
                        if (state.GetQuest(id) != value)
                        {
                            state.SetQuest(id, value);
                            changedIds.Add(id);
                        }
                    }
                }
            }
            int changed = changedIds.Count;
            report = string.Format("Просмотрено файлов: {0}. Обновлено квестов: {1}.", scanned, changed);
            if (changed == 0)
                report += "\n\nСовпадений не найдено. Логи EFT не всегда содержат ID квестов — отметьте задания вручную на вкладке «Квесты».";
            return changed;
        }
    }

    // --------------------------------------------------------------- SPT import

    class SptQuestDelta
    {
        public string QuestId = "";
        public string QuestName = "";
        public int BeforeStatus;
        public int AfterStatus;
        public bool IsManualConflict;
    }

    class SptObjectiveDelta
    {
        public string QuestId = "";
        public string ObjectiveId = "";
        public string Text = "";
        public int BeforeProgress;
        public int AfterProgress;
        public bool IsManualConflict;
    }

    class SptPreviewResult
    {
        public bool Ok;
        public string Error = "";
        public int DetectedLevel;
        public string DetectedFaction = "";
        public readonly Dictionary<string, int> DetectedTraderLoyalty = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> DetectedTraderRep = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public readonly List<SptQuestDelta> QuestChanges = new List<SptQuestDelta>();
        public readonly List<SptObjectiveDelta> ObjectiveChanges = new List<SptObjectiveDelta>();
        public int TotalQuestRecords;
    }

    static class SptImport
    {
        static readonly Dictionary<string, string> TraderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "54cb50c76803fa8b248b4571", "Прапор" },
            { "54cb57776803fa99248b456e", "Терапевт" },
            { "579dc571d53a0658a154fbec", "Скупщик" },
            { "58330581ace78e27b8b10cee", "Лыжник" },
            { "5935c25fb3acc3127c3d8cd9", "Миротворец" },
            { "5a7c2eca46aef81a7ca2145d", "Механик" },
            { "5ac3b934156ae10c4430e83c", "Барахольщик" },
            { "5c0647fdd443bc2504c2d371", "Егерь" },
            { "638f541a29ffd1183d187f57", "Смотритель" },
            { "656f0f98d80a697f855d34b1", "БТР" },
            { "6617beeaa9cfa777ca915b7c", "Реф" },
        };

        public static SptPreviewResult Preview(string path, DataStore data, State state)
        {
            SptPreviewResult res = new SptPreviewResult();
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                string text = File.ReadAllText(path, Encoding.UTF8);
                object root = js.DeserializeObject(text);
                object pmc = FindPmcObject(root);
                IList<object> quests = pmc != null ? GetField(pmc, "quests") as IList<object> : FindPmcQuests(root);
                if (quests == null || quests.Count == 0)
                {
                    res.Error = "В профиле не найден список квестов (characters → pmc → Quests).";
                    return res;
                }
                res.Ok = true;
                res.TotalQuestRecords = quests.Count;

                if (pmc != null)
                {
                    Dictionary<string, object> info = GetField(pmc, "Info") as Dictionary<string, object>;
                    if (info != null)
                    {
                        int lvl = Int(info, "Level", 0);
                        if (lvl > 0) res.DetectedLevel = lvl;
                        string side = Str(info, "Side");
                        if (string.Equals(side, "Usec", StringComparison.OrdinalIgnoreCase)) res.DetectedFaction = "USEC";
                        else if (string.Equals(side, "Bear", StringComparison.OrdinalIgnoreCase)) res.DetectedFaction = "BEAR";
                    }
                    Dictionary<string, object> traders = GetField(pmc, "TradersInfo") as Dictionary<string, object>;
                    if (traders != null)
                    {
                        foreach (KeyValuePair<string, object> kv in traders)
                        {
                            string tname;
                            if (!TraderIds.TryGetValue(kv.Key, out tname)) continue;
                            Dictionary<string, object> ti = kv.Value as Dictionary<string, object>;
                            if (ti == null) continue;
                            int ll = Int(ti, "loyaltyLevel", 0);
                            if (ll > 0) res.DetectedTraderLoyalty[tname] = ll;
                            object repObj;
                            if (ti.TryGetValue("standing", out repObj) && repObj != null)
                            {
                                double rep;
                                if (double.TryParse(Convert.ToString(repObj, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out rep))
                                    res.DetectedTraderRep[tname] = rep;
                            }
                        }
                    }
                }

                // Collect TaskConditionCounters (conditionId -> counter value)
                Dictionary<string, int> counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (pmc != null)
                {
                    Dictionary<string, object> tcc = GetField(pmc, "TaskConditionCounters") as Dictionary<string, object>;
                    if (tcc != null)
                    {
                        foreach (KeyValuePair<string, object> kv in tcc)
                        {
                            Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                            if (entry == null) continue;
                            string cid = Str(entry, "id");
                            if (cid.Length == 0) cid = kv.Key;
                            int val = Int(entry, "value", 0);
                            if (cid.Length > 0 && val > 0) counters[cid] = val;
                        }
                    }
                }

                for (int i = 0; i < quests.Count; i++)
                {
                    Dictionary<string, object> q = quests[i] as Dictionary<string, object>;
                    if (q == null) continue;
                    string id = Str(q, "_id");
                    if (id.Length == 0) id = Str(q, "id");
                    if (id.Length == 0) continue;
                    Quest quest = data.FindQuest(id);
                    if (quest == null) continue;

                    int status = Int(q, "status", -1);
                    int value = 0;
                    // SPT QuestStatus: Started=2, AvailableForFinish=3, Success=4.
                    if (status == 2) value = 1;
                    else if (status == 3) value = 3;
                    else if (status == 4) value = 2;
                    else if (status == 0 || status == 1 || (status >= 5 && status <= 9)) value = 0;
                    else continue;

                    int before = state.GetQuest(id);
                    if (before != value)
                    {
                        SptQuestDelta d = new SptQuestDelta();
                        d.QuestId = id;
                        d.QuestName = quest.Name;
                        d.BeforeStatus = before;
                        d.AfterStatus = value;
                        d.IsManualConflict = before != 0 && (value == 0 || (before == 2 && value != 2));
                        res.QuestChanges.Add(d);
                    }

                    // Individual objectives from completedConditions + TaskConditionCounters
                    HashSet<string> completedConds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    IList<object> cc = GetField(q, "completedConditions") as IList<object>;
                    if (cc != null)
                    {
                        for (int k = 0; k < cc.Count; k++)
                        {
                            string cid = cc[k] as string;
                            if (!string.IsNullOrEmpty(cid)) completedConds.Add(cid);
                        }
                    }

                    for (int oi = 0; oi < quest.Objectives.Count; oi++)
                    {
                        QuestObjective obj = quest.Objectives[oi];
                        if (string.IsNullOrEmpty(obj.Id)) continue;
                        int maxReq = Math.Max(1, obj.Count);
                        int afterObj = 0;
                        if (value == 2 || completedConds.Contains(obj.Id))
                            afterObj = maxReq;
                        else
                        {
                            int cnt;
                            if (counters.TryGetValue(obj.Id, out cnt)) afterObj = Math.Min(maxReq, cnt);
                        }
                        int beforeObj = state.GetObjective(id, obj.Id);
                        if (afterObj > 0 && beforeObj != afterObj)
                        {
                            SptObjectiveDelta od = new SptObjectiveDelta();
                            od.QuestId = id;
                            od.ObjectiveId = obj.Id;
                            od.Text = quest.Name + " — " + obj.Text;
                            od.BeforeProgress = beforeObj;
                            od.AfterProgress = afterObj;
                            od.IsManualConflict = beforeObj > afterObj;
                            res.ObjectiveChanges.Add(od);
                        }
                    }
                }
                return res;
            }
            catch (Exception ex)
            {
                res.Error = "Ошибка чтения профиля: " + ex.Message;
                return res;
            }
        }

        public static int Import(string path, DataStore data, State state, out string report)
        {
            SptPreviewResult preview = Preview(path, data, state);
            if (!preview.Ok)
            {
                report = preview.Error;
                return 0;
            }
            if (preview.DetectedLevel > 0 && state.CharacterLevel == 0)
                state.CharacterLevel = preview.DetectedLevel;
            if (!string.IsNullOrEmpty(preview.DetectedFaction) && string.IsNullOrEmpty(state.CharacterFaction))
                state.CharacterFaction = preview.DetectedFaction;

            int changed = 0;
            for (int i = 0; i < preview.QuestChanges.Count; i++)
            {
                SptQuestDelta d = preview.QuestChanges[i];
                if (d.IsManualConflict) continue; // preserve manual progress
                state.SetQuest(d.QuestId, d.AfterStatus);
                changed++;
            }
            int objChanged = 0;
            for (int i = 0; i < preview.ObjectiveChanges.Count; i++)
            {
                SptObjectiveDelta od = preview.ObjectiveChanges[i];
                if (od.IsManualConflict) continue;
                state.SetObjective(od.QuestId, od.ObjectiveId, od.AfterProgress);
                objChanged++;
            }
            report = "Импортировано квестов: " + changed + ", целей: " + objChanged + " (из " + preview.TotalQuestRecords + " записей).";
            return changed + objChanged;
        }

        static object GetField(object node, string key)
        {
            Dictionary<string, object> dict = node as Dictionary<string, object>;
            if (dict == null) return null;
            foreach (KeyValuePair<string, object> entry in dict)
                if (string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) return entry.Value;
            return null;
        }

        static object FindPmcObject(object root)
        {
            object characters = GetField(root, "characters");
            if (characters != null) return GetField(characters, "pmc");
            object pmc = GetField(root, "pmc");
            if (pmc != null) return pmc;
            return root;
        }

        static IList<object> FindPmcQuests(object root)
        {
            object characters = GetField(root, "characters");
            if (characters != null)
                return GetField(GetField(characters, "pmc"), "quests") as IList<object>;
            object pmc = GetField(root, "pmc");
            if (pmc != null) return GetField(pmc, "quests") as IList<object>;
            return GetField(root, "quests") as IList<object>;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        static int Int(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        public static int ImportInventory(string path, DataStore data, out Dictionary<string, int> counts, out string report)
        {
            counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            report = "";
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                string text = File.ReadAllText(path, Encoding.UTF8);
                object root = js.DeserializeObject(text);
                object characters = GetField(root, "characters");
                object pmc = characters != null ? GetField(characters, "pmc") : GetField(root, "pmc");
                if (pmc == null) pmc = root;
                object inventory = GetField(pmc, "Inventory");
                IList<object> items = GetField(inventory, "items") as IList<object>;
                if (items == null || items.Count == 0)
                {
                    report = "В профиле SPT не найден инвентарь (characters → pmc → Inventory → items).";
                    return 0;
                }
                int totalUnits = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    Dictionary<string, object> it = items[i] as Dictionary<string, object>;
                    if (it == null) continue;
                    string tpl = Str(it, "_tpl");
                    if (tpl.Length == 0) continue;
                    int stack = 1;
                    Dictionary<string, object> upd = GetField(it, "upd") as Dictionary<string, object>;
                    if (upd != null)
                    {
                        int sc = Int(upd, "StackObjectsCount", 1);
                        if (sc > 1) stack = sc;
                    }
                    int cur;
                    counts.TryGetValue(tpl, out cur);
                    counts[tpl] = cur + stack;
                    totalUnits += stack;
                }
                report = "Импортировано позиций из SPT: " + counts.Count + " (всего ед.: " + totalUnits + ").";
                return counts.Count;
            }
            catch (Exception ex)
            {
                report = "Ошибка чтения инвентаря SPT: " + ex.Message;
                return 0;
            }
        }
    }
}
