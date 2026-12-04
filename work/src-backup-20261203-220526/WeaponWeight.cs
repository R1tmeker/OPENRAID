using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenRaid
{
    static class WeaponWeight
    {
        public static Dictionary<string, decimal> Load(string path)
        {
            if (!File.Exists(path)) return null;
            Dictionary<string, decimal> weights = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t'); decimal value;
                if (p.Length >= 2 && decimal.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0)
                    weights[p[0]] = value;
            }
            return weights;
        }
        public static decimal? Total(WeaponAssembly assembly, Dictionary<string, decimal> weights)
        {
            if (weights == null) return null;
            decimal total, value;
            if (!weights.TryGetValue(assembly.Root, out total)) return null;
            foreach (string id in assembly.Installed.Values)
            {
                if (!weights.TryGetValue(id, out value)) return null;
                total += value;
            }
            return total;
        }
        public static bool? Compare(decimal value, string stats, out string limit)
        {
            limit = "";
            foreach (string condition in (stats ?? "").Split(';'))
            {
                string[] p = condition.Split('|'); decimal target;
                if (p.Length != 3 || p[0] != "weight" || !decimal.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out target)) continue;
                limit = p[1] + " " + target.ToString("0.###", CultureInfo.InvariantCulture) + " кг";
                if (p[1] == "<=") return value <= target;
                if (p[1] == ">=") return value >= target;
                if (p[1] == "<") return value < target;
                if (p[1] == ">") return value > target;
                if (p[1] == "=") return value == target;
                limit = ""; return null;
            }
            return null;
        }
    }
}
