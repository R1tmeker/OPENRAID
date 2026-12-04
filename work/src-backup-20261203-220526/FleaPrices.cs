using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace OpenRaid
{
    sealed class FleaPrice
    {
        public long Last, Average;
        public int Width, Height;
        public bool SlotEstimate;
        public string Updated;
    }
    sealed class FleaPrices
    {
        public readonly Dictionary<string, FleaPrice> Items = new Dictionary<string, FleaPrice>(StringComparer.OrdinalIgnoreCase);
        public DateTime FetchedUtc;
        public bool HasSlotData;
        static string CacheFile(string mode)
        {
            if (mode != "regular" && mode != "pve") throw new ArgumentException("Unknown mode");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "flea-" + mode + ".tsv");
        }
        static long Number(Dictionary<string, object> obj, string name)
        {
            object v;
            if (!obj.TryGetValue(name, out v) || v == null) return 0;
            try { long n = Convert.ToInt64(v, CultureInfo.InvariantCulture); return n > 0 && n < 1000000000000L ? n : 0; }
            catch (Exception) { return 0; }
        }
        public static FleaPrices Parse(string jsonText)
        {
            JavaScriptSerializer json = new JavaScriptSerializer(); json.MaxJsonLength = 50000000; json.RecursionLimit = 200;
            var root = (Dictionary<string, object>)json.DeserializeObject(jsonText);
            var data = (Dictionary<string, object>)root["data"];
            var all = (Dictionary<string, object>)data["items"];
            if (all.Count < 100) throw new InvalidDataException("Неполный ответ источника цен.");
            FleaPrices result = new FleaPrices(); result.FetchedUtc = DateTime.UtcNow; result.HasSlotData = true;
            foreach (var pair in all)
            {
                var item = pair.Value as Dictionary<string, object>;
                if (item == null || pair.Key.Length != 24) continue;
                object types;
                bool banned = false, simple = false, variable = false;
                if (item.TryGetValue("types", out types) && types is object[])
                    foreach (object type in (object[])types)
                    {
                        string kind = type as string;
                        if (string.Equals(kind, "noFlea", StringComparison.OrdinalIgnoreCase)) banned = true;
                        if (kind == "barter" || kind == "keys" || kind == "meds" || kind == "provisions" || kind == "injectors") simple = true;
                        if (kind == "gun" || kind == "preset" || kind == "wearable" || kind == "container" || kind == "mods") variable = true;
                    }
                if (banned) continue;
                long last = Number(item, "lastLowPrice"), avg = Number(item, "avg24hPrice");
                if (last == 0 && avg == 0) continue;
                object raw;
                string updated = item.TryGetValue("updated", out raw) ? raw as string : null;
                int width = (int)Math.Min(100, Number(item, "width"));
                int height = (int)Math.Min(100, Number(item, "height"));
                result.Items[pair.Key] = new FleaPrice { Last = last, Average = avg, Width = width, Height = height, SlotEstimate = simple && !variable, Updated = updated ?? "" };
            }
            if (result.Items.Count < 100) throw new InvalidDataException("Источник вернул слишком мало цен.");
            return result;
        }
        public static FleaPrices Fetch(string mode)
        {
            if (mode != "regular" && mode != "pve") throw new ArgumentException("Unknown mode");
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create("https://json.tarkov.dev/" + mode + "/items");
            request.UserAgent = "OpenRaid/1.0"; request.Timeout = 30000; request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            string content;
            using (WebResponse response = request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) content = reader.ReadToEnd();
            FleaPrices prices = Parse(content);
            try { prices.Save(mode); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return prices;
        }
        void Save(string mode)
        {
            StringBuilder output = new StringBuilder();
            output.AppendLine("#" + FetchedUtc.ToString("o", CultureInfo.InvariantCulture));
            foreach (var pair in Items)
            {
                FleaPrice p = pair.Value;
                output.Append(pair.Key).Append('\t').Append(p.Last).Append('\t').Append(p.Average).Append('\t')
                    .Append(p.Width).Append('\t').Append(p.Height).Append('\t').Append((p.Updated ?? "").Replace("\t", "").Replace("\r", "").Replace("\n", ""))
                    .Append('\t').Append(p.SlotEstimate ? "1" : "0").AppendLine();
            }
            SafeFile.Write(CacheFile(mode), output.ToString(), false);
        }
        public static FleaPrices Load(string mode)
        {
            try
            {
                string path = CacheFile(mode);
                if (!File.Exists(path)) return null;
                FleaPrices result = new FleaPrices();
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (line.StartsWith("#")) { DateTime.TryParse(line.Substring(1), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out result.FetchedUtc); continue; }
                    string[] p = line.Split('\t'); long last, avg; int width, height;
                    if (p.Length < 6 || p[0].Length != 24 || !long.TryParse(p[1], out last) || !long.TryParse(p[2], out avg) || !int.TryParse(p[3], out width) || !int.TryParse(p[4], out height)) continue;
                    if (p.Length >= 7) result.HasSlotData = true;
                    result.Items[p[0]] = new FleaPrice { Last = last, Average = avg, Width = width, Height = height, Updated = p[5], SlotEstimate = p.Length >= 7 && p[6] == "1" };
                }
                return result.Items.Count >= 100 ? result : null;
            }
            catch (Exception) { return null; }
        }
    }
}
