using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace OpenRaid
{
    class WeaponAssembly
    {
        readonly string _root;
        public string Root { get { return _root; } }
        readonly Dictionary<string, HashSet<string>> _conflicts = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool HasConflictData;

        public WeaponAssembly(string root, string conflictFile)
        {
            _root = root;
            if (!File.Exists(conflictFile)) return;
            foreach (string line in File.ReadAllLines(conflictFile, Encoding.UTF8))
            {
                string[] p = line.Split('\t'); if (p.Length < 2) continue;
                _conflicts[p[0]] = new HashSet<string>(p[1].Split(','), StringComparer.OrdinalIgnoreCase);
            }
            HasConflictData = true;
        }
        public bool Install(string parentPath, WeaponSlot slot, string item, out string error)
        {
            error = "";
            string parent;
            if (parentPath.Length == 0) parent = _root;
            else if (!Installed.TryGetValue(parentPath, out parent)) { error = "Родительская деталь отсутствует."; return false; }
            if (!string.Equals(parent, slot.Owner, StringComparison.OrdinalIgnoreCase) || !slot.Allowed.Contains(item))
            { error = "Деталь не входит в список выбранного слота."; return false; }
            string path = parentPath.Length == 0 ? slot.Name : parentPath + "/" + slot.Name;
            if (path.Split('/').Length > 16) { error = "Превышена глубина сборки."; return false; }
            string previous;
            if (Installed.TryGetValue(path, out previous) && string.Equals(previous, item, StringComparison.OrdinalIgnoreCase)) return true;
            if (Conflicts(item, _root)) { error = _root; return false; }
            foreach (KeyValuePair<string,string> entry in Installed)
            {
                if (entry.Key == path || entry.Key.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)) continue;
                if (Conflicts(item, entry.Value)) { error = entry.Value; return false; }
            }
            Remove(path);
            Installed[path] = item;
            return true;
        }
        bool Conflicts(string a, string b)
        {
            HashSet<string> set;
            return (_conflicts.TryGetValue(a, out set) && set.Contains(b)) ||
                   (_conflicts.TryGetValue(b, out set) && set.Contains(a));
        }
        public int MissingRequired(Dictionary<string, List<WeaponSlot>> slots)
        {
            int count = 0;
            count += MissingFor("", _root, slots);
            foreach (KeyValuePair<string, string> entry in Installed)
                count += MissingFor(entry.Key, entry.Value, slots);
            return count;
        }
        int MissingFor(string parentPath, string owner, Dictionary<string, List<WeaponSlot>> slots)
        {
            List<WeaponSlot> list;
            if (!slots.TryGetValue(owner, out list)) return 0;
            int missing = 0;
            foreach (WeaponSlot slot in list)
            {
                string path = parentPath.Length == 0 ? slot.Name : parentPath + "/" + slot.Name;
                if (slot.Required && !Installed.ContainsKey(path)) missing++;
            }
            return missing;
        }
        public void SaveFile(string path)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["version"] = 1; data["weaponId"] = _root; data["parts"] = Installed;
            SafeFile.Write(path, new JavaScriptSerializer().Serialize(data), false);
        }
        public static WeaponAssembly LoadFile(string path, string root, string conflicts,
                                              Dictionary<string, List<WeaponSlot>> slots)
        {
            if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Файл сборки слишком велик.");
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            object parsed = serializer.DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
            Dictionary<string, object> data = parsed as Dictionary<string, object>;
            if (data == null || !data.ContainsKey("version") || Convert.ToInt32(data["version"]) != 1 ||
                !data.ContainsKey("weaponId") || !string.Equals(data["weaponId"] as string, root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Файл относится к другому оружию или имеет неизвестный формат.");
            object raw;
            Dictionary<string, object> parts = data.TryGetValue("parts", out raw) ? raw as Dictionary<string, object> : null;
            if (parts == null) throw new InvalidDataException("Не найден список деталей.");
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, object> pair in parts)
            {
                string value = pair.Value as string;
                if (string.IsNullOrEmpty(value) || values.ContainsKey(pair.Key)) throw new InvalidDataException("Некорректная запись детали.");
                values.Add(pair.Key, value);
            }
            return FromParts(root, conflicts, slots, values);
        }
        public static WeaponAssembly LoadPreset(string presetFile, string root, string conflicts,
                                                Dictionary<string, List<WeaponSlot>> slots)
        {
            if (!File.Exists(presetFile)) throw new FileNotFoundException("База штатных комплектаций не найдена.");
            Dictionary<string, string> parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(presetFile, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 4 || !string.Equals(p[0], root, StringComparison.OrdinalIgnoreCase)) continue;
                if (p[2].Length == 0 || p[3].Length == 0 || parts.ContainsKey(p[2]))
                    throw new InvalidDataException("Некорректная штатная комплектация.");
                parts.Add(p[2], p[3]);
            }
            if (parts.Count == 0) throw new InvalidDataException("Для этого оружия штатная комплектация не найдена.");
            return FromParts(root, conflicts, slots, parts);
        }
        public static WeaponAssembly FromParts(string root, string conflicts, Dictionary<string, List<WeaponSlot>> slots,
                                                Dictionary<string, string> parts)
        {
            WeaponAssembly result = new WeaponAssembly(root, conflicts);
            List<string> paths = new List<string>(parts.Keys);
            paths.Sort(delegate(string a, string b) { int d = a.Split('/').Length.CompareTo(b.Split('/').Length); return d != 0 ? d : string.Compare(a, b, StringComparison.Ordinal); });
            foreach (string partPath in paths)
            {
                int sep = partPath.LastIndexOf('/');
                string parentPath = sep < 0 ? "" : partPath.Substring(0, sep);
                string slotName = sep < 0 ? partPath : partPath.Substring(sep + 1);
                string parent = root;
                if (parentPath.Length > 0 && !result.Installed.TryGetValue(parentPath, out parent)) throw new InvalidDataException("Не найдена родительская деталь: " + partPath);
                List<WeaponSlot> ownerSlots;
                WeaponSlot slot = null;
                if (slots.TryGetValue(parent, out ownerSlots)) slot = ownerSlots.Find(x => string.Equals(x.Name, slotName, StringComparison.OrdinalIgnoreCase));
                string item = parts[partPath], error = "";
                if (slot == null || string.IsNullOrEmpty(item) || !result.Install(parentPath, slot, item, out error))
                    throw new InvalidDataException("Деталь больше не подходит к слоту " + partPath + ". " + error);
            }
            return result;
        }

        public void Remove(string path)
        {
            List<string> remove = new List<string>();
            foreach (string key in Installed.Keys)
                if (string.Equals(key, path, StringComparison.OrdinalIgnoreCase) || key.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)) remove.Add(key);
            foreach (string key in remove) Installed.Remove(key);
        }
    }
}
