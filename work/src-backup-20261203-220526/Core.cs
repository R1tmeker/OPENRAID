using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace OpenRaid
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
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
        public bool TopMost;
        public int X = -1, Y = -1, W = 1420, H = 900;
        public string LastMap = "customs";
        public string LastFloor = "";
        public bool ShowPmc = true, ShowScav = true, ShowShared = true;
        public bool ShowPlaces = true, ShowBosses = true, ShowZones = true;
        public bool OnlyMyQuests;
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
                    else if (k == "places") c.ShowPlaces = v == "1";
                    else if (k == "bosses") c.ShowBosses = v == "1";
                    else if (k == "zones") c.ShowZones = v == "1";
                    else if (k == "onlymy") c.OnlyMyQuests = v == "1";
                    else if (k == "logs") c.LogsPath = v;
                    else if (k == "screenshot_folder") c.ScreenshotFolder = v;
                    else if (k == "screenshot_tracking") c.ScreenshotTracking = v == "1";
                }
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
                sb.AppendLine("places=" + (ShowPlaces ? "1" : "0"));
                sb.AppendLine("bosses=" + (ShowBosses ? "1" : "0"));
                sb.AppendLine("zones=" + (ShowZones ? "1" : "0"));
                sb.AppendLine("onlymy=" + (OnlyMyQuests ? "1" : "0"));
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
        bool _loadFailed;
        string _filePath;
        string ProgressPath { get { return _filePath ?? FilePath; } }
        string _loadedContent;
        string _recoveryPath;
        bool _conflictWarned;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "state.ini");
            }
        }

        public static State Load() { return LoadFrom(FilePath); }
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
                foreach (KeyValuePair<string, int> kv in QuestState)
                    if (kv.Value != 0) sb.AppendLine("quest." + kv.Key + "=" + kv.Value);
                foreach (KeyValuePair<string, int> kv in ObjectiveState)
                    if (kv.Value > 0) sb.AppendLine("objective." + kv.Key + "=" + kv.Value);
                foreach (string id in Kappa)
                    sb.AppendLine("kappa." + id + "=1");
                foreach (KeyValuePair<string, PointF> kv in Player)
                    sb.AppendLine("player." + kv.Key + "=" +
                        kv.Value.X.ToString("0.###", CultureInfo.InvariantCulture) + "," +
                        kv.Value.Y.ToString("0.###", CultureInfo.InvariantCulture));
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

        public void SetQuest(string id, int value)
        {
            if (value == 0) QuestState.Remove(id);
            else QuestState[id] = value;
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
                t.Bg = Color.FromArgb(11, 13, 15);
                t.Panel = Color.FromArgb(18, 22, 26);
                t.PanelAlt = Color.FromArgb(24, 30, 36);
                t.Border = Color.FromArgb(38, 46, 54);
                t.Text = Color.FromArgb(232, 238, 243);
                t.Muted = Color.FromArgb(148, 160, 172);
                t.Accent = Color.FromArgb(143, 168, 188);
                t.AccentDark = Color.FromArgb(74, 94, 110);
                t.OnAccent = Color.FromArgb(10, 12, 14);
                t.Good = Color.FromArgb(116, 196, 132);
                t.Bad = Color.FromArgb(224, 108, 117);
                t.Warn = Color.FromArgb(226, 176, 90);
            }
            else if (key == "metal")
            {
                t.Bg = Color.FromArgb(20, 22, 26);
                t.Panel = Color.FromArgb(27, 31, 38);
                t.PanelAlt = Color.FromArgb(34, 39, 47);
                t.Border = Color.FromArgb(54, 61, 72);
                t.Text = Color.FromArgb(230, 235, 241);
                t.Muted = Color.FromArgb(152, 161, 173);
                t.Accent = Color.FromArgb(192, 199, 209);
                t.AccentDark = Color.FromArgb(96, 104, 116);
                t.OnAccent = Color.FromArgb(18, 20, 24);
                t.Good = Color.FromArgb(126, 190, 140);
                t.Bad = Color.FromArgb(218, 112, 120);
                t.Warn = Color.FromArgb(218, 178, 104);
            }
            else if (key == "telnyashka")
            {
                t.Bg = Color.FromArgb(10, 14, 20);
                t.Panel = Color.FromArgb(17, 24, 33);
                t.PanelAlt = Color.FromArgb(23, 32, 44);
                t.Border = Color.FromArgb(38, 54, 72);
                t.Text = Color.FromArgb(231, 240, 249);
                t.Muted = Color.FromArgb(144, 164, 184);
                t.Accent = Color.FromArgb(90, 169, 230);
                t.AccentDark = Color.FromArgb(42, 86, 120);
                t.OnAccent = Color.FromArgb(8, 12, 18);
                t.Good = Color.FromArgb(112, 198, 148);
                t.Bad = Color.FromArgb(230, 110, 120);
                t.Warn = Color.FromArgb(232, 184, 96);
            }
            else
            {
                t.Bg = Color.FromArgb(15, 18, 13);
                t.Panel = Color.FromArgb(22, 27, 19);
                t.PanelAlt = Color.FromArgb(29, 35, 25);
                t.Border = Color.FromArgb(48, 58, 42);
                t.Text = Color.FromArgb(232, 238, 222);
                t.Muted = Color.FromArgb(154, 166, 142);
                t.Accent = Color.FromArgb(168, 198, 108);
                t.AccentDark = Color.FromArgb(84, 102, 50);
                t.OnAccent = Color.FromArgb(15, 18, 13);
                t.Good = Color.FromArgb(126, 196, 126);
                t.Bad = Color.FromArgb(224, 108, 117);
                t.Warn = Color.FromArgb(228, 178, 92);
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
    }

    class Quest
    {
        public string Id, Name, Trader, MapKey, MapName, Type, Desc;
        public int Level;
        public List<QuestItem> Items = new List<QuestItem>();
        public List<QuestObjective> Objectives = new List<QuestObjective>();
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
            d.LoadPart("items.tsv", true, d.LoadItems);
            d.LoadPart("kappa.tsv", true, d.LoadKappa);
            d.LoadPart("bosses.tsv", true, d.LoadBosses);
            d.LoadPart("traders.tsv", false, d.LoadTraders);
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

        void LoadObjectives()
        {
            string path = Path.Combine(DataDir, "objectives.tsv");
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = Row(line);
                Quest quest;
                if (p.Length < 3 || !QuestById.TryGetValue(p[0], out quest) || p[1].Length == 0) continue;
                int count;
                int.TryParse(p[2], out count);
                quest.Objectives.Add(new QuestObjective { Id = p.Length > 3 ? p[3] : "", Text = p[1], Count = count });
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

        public static int Sync(DataStore data, State state, string root, out string report)
        {
            report = "";
            if (string.IsNullOrEmpty(root)) root = DefaultPath();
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
                    if (Regex.IsMatch(context, @"(complete|completed|success|finish|finished|выполн|заверш)"))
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

    static class SptImport
    {
        public static int Import(string path, DataStore data, State state, out string report)
        {
            report = "";
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                string text = File.ReadAllText(path, Encoding.UTF8);
                object root = js.DeserializeObject(text);
                IList<object> quests = FindPmcQuests(root);
                if (quests == null || quests.Count == 0)
                {
                    report = "В профиле не найден список квестов (characters → pmc → Quests).";
                    return 0;
                }
                int changed = 0;
                for (int i = 0; i < quests.Count; i++)
                {
                    Dictionary<string, object> q = quests[i] as Dictionary<string, object>;
                    if (q == null) continue;
                    string id = Str(q, "_id");
                    if (id.Length == 0) id = Str(q, "id");
                    if (id.Length == 0) continue;
                    if (data.FindQuest(id) == null) continue;
                    int status = Int(q, "status", -1);
                    int value = 0;
                    // SPT QuestStatus: Started=2, AvailableForFinish=3, Success=4.
                    // All known non-active states map to OpenRaid's unmarked state.
                    if (status == 2 || status == 3) value = 1;
                    else if (status == 4) value = 2;
                    else if (status == 0 || status == 1 || (status >= 5 && status <= 9)) value = 0;
                    else continue;
                    if (state.GetQuest(id) != value)
                    {
                        state.SetQuest(id, value);
                        changed++;
                    }
                }
                report = "Импортировано квестов: " + changed + " из " + quests.Count + " записей.";
                return changed;
            }
            catch (Exception ex)
            {
                report = "Ошибка чтения профиля: " + ex.Message;
                return 0;
            }
        }

        static object GetField(object node, string key)
        {
            Dictionary<string, object> dict = node as Dictionary<string, object>;
            if (dict == null) return null;
            foreach (KeyValuePair<string, object> entry in dict)
                if (string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) return entry.Value;
            return null;
        }

        static IList<object> FindPmcQuests(object root)
        {
            // Full SPT profile: never fall back to another character if PMC is absent.
            object characters = GetField(root, "characters");
            if (characters != null)
                return GetField(GetField(characters, "pmc"), "quests") as IList<object>;
            // Also support an exported character or a wrapper containing pmc.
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
    }
}
