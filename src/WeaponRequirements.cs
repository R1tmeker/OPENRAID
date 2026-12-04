using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenRaid
{
    static class WeaponRequirements
    {
        public static Dictionary<string, string> LoadParents(string path)
        {
            if (!File.Exists(path)) return null;
            Dictionary<string, string> parents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t'); if (p.Length >= 2 && p[0].Length > 0) parents[p[0]] = p[1];
            }
            return parents;
        }
        public static bool HasPart(WeaponAssembly assembly, string id)
        {
            foreach (string part in assembly.Installed.Values)
                if (string.Equals(part, id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public static bool? HasCategory(WeaponAssembly assembly, string category, Dictionary<string, string> parents)
        {
            if (parents == null) return null;
            bool unknown = false;
            foreach (string part in assembly.Installed.Values)
            {
                string current = part;
                HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (!string.IsNullOrEmpty(current) && visited.Add(current))
                {
                    if (string.Equals(current, category, StringComparison.OrdinalIgnoreCase)) return true;
                    string next;
                    if (!parents.TryGetValue(current, out next)) { unknown = true; break; }
                    current = next;
                }
                if (!string.IsNullOrEmpty(current) && visited.Contains(current)) unknown = true;
            }
            return unknown ? (bool?)null : false;
        }
    }
}
