using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenRaid
{
    class MapInfo
    {
        public string Key;
        public string Svg;
        public double VbW;
        public double VbH;
        public double T0, T1, T2, T3;
        public double Rotation;
        public double B0X, B0Z, B1X, B1Z;
    }

    class MapPoint
    {
        public string MapKey;
        public string Name;
        public string Faction;
        public string Requirement = "";
        public double X;
        public double Z;
    }

    class FloorInfo
    {
        public string MapKey;
        public string ViewId;
        public string Png;
        public string Label;
    }

    class BossSpawn
    {
        public string MapKey;
        public double X;
        public double Z;
        public string Names;
        public int Chance;
    }

    class QuestZone
    {
        public string MapKey;
        public string Name;
        public List<PointF> Points = new List<PointF>();
    }

    class QuestObjectivePoint
    {
        public string QuestId, MapKey, ObjectiveId, Type, Text;
        public PointF Point;
        public bool Optional;
    }

    class MapData
    {
        public List<MapInfo> Maps = new List<MapInfo>();
        public List<MapPoint> Extracts = new List<MapPoint>();
        public List<MapPoint> Landmarks = new List<MapPoint>();
        public List<FloorInfo> Floors = new List<FloorInfo>();
        public List<BossSpawn> Bosses = new List<BossSpawn>();
        public List<QuestZone> Zones = new List<QuestZone>();
        public List<QuestObjectivePoint> ObjectivePoints = new List<QuestObjectivePoint>();
        public Dictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Title(string key)
        {
            string s;
            if (DisplayNames.TryGetValue(key, out s)) return s;
            return key;
        }

        static double D(string s)
        {
            return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        public MapInfo GetMap(string key)
        {
            for (int i = 0; i < Maps.Count; i++)
                if (string.Equals(Maps[i].Key, key, StringComparison.OrdinalIgnoreCase)) return Maps[i];
            return null;
        }

        public List<FloorInfo> FloorsFor(string key)
        {
            List<FloorInfo> r = new List<FloorInfo>();
            for (int i = 0; i < Floors.Count; i++)
                if (string.Equals(Floors[i].MapKey, key, StringComparison.OrdinalIgnoreCase)) r.Add(Floors[i]);
            return r;
        }

        public static MapData Load(string path)
        {
            MapData d = new MapData();
            if (!File.Exists(path)) return d;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p.Length < 2) continue;
                if (p[0] == "MAP" && p.Length >= 14)
                {
                    MapInfo m = new MapInfo();
                    m.Key = p[1];
                    m.Svg = p[2];
                    m.VbW = D(p[3]);
                    m.VbH = D(p[4]);
                    m.T0 = D(p[5]); m.T1 = D(p[6]); m.T2 = D(p[7]); m.T3 = D(p[8]);
                    m.Rotation = D(p[9]);
                    m.B0X = D(p[10]); m.B0Z = D(p[11]);
                    m.B1X = D(p[12]); m.B1Z = D(p[13]);
                    d.Maps.Add(m);
                }
                else if (p[0] == "EX" && p.Length >= 6)
                {
                    MapPoint e = new MapPoint();
                    e.MapKey = p[1];
                    e.Faction = p[2];
                    e.X = D(p[3]);
                    e.Z = D(p[4]);
                    e.Name = p[5];
                    if (p.Length >= 7) e.Requirement = p[6];
                    d.Extracts.Add(e);
                }
                else if (p[0] == "MAPNAME" && p.Length >= 3)
                {
                    d.DisplayNames[p[1]] = p[2];
                }
                else if (p[0] == "FLOOR" && p.Length >= 5)
                {
                    FloorInfo f = new FloorInfo();
                    f.MapKey = p[1];
                    f.ViewId = p[2];
                    f.Png = p[3];
                    f.Label = p[4];
                    d.Floors.Add(f);
                }
                else if (p[0] == "BOSS" && p.Length >= 6)
                {
                    BossSpawn b = new BossSpawn();
                    b.MapKey = p[1];
                    b.X = D(p[2]);
                    b.Z = D(p[3]);
                    b.Names = p[4];
                    try { b.Chance = (int)Math.Round(D(p[5])); } catch { b.Chance = 0; }
                    d.Bosses.Add(b);
                }
                else if (p[0] == "ZONE" && p.Length >= 4)
                {
                    QuestZone z = new QuestZone();
                    z.MapKey = p[1];
                    z.Name = p[2];
                    string[] pts = p[3].Split(' ');
                    for (int k = 0; k < pts.Length; k++)
                    {
                        string[] q = pts[k].Split(',');
                        if (q.Length != 2) continue;
                        try
                        {
                            z.Points.Add(new PointF((float)D(q[0]), (float)D(q[1])));
                        }
                        catch { }
                    }
                    if (z.Points.Count >= 3) d.Zones.Add(z);
                }
                else if (p[0] == "LBL" && p.Length >= 5)
                {
                    MapPoint l = new MapPoint();
                    l.MapKey = p[1];
                    l.X = D(p[2]);
                    l.Z = D(p[3]);
                    l.Name = p[4];
                    d.Landmarks.Add(l);
                }
            }
            d.LoadObjectivePoints(Path.Combine(Path.GetDirectoryName(path), "quest_objective_points.tsv"));
            return d;
        }
        void LoadObjectivePoints(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('\t');
                float x, z;
                if (p.Length < 8 || !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                    !float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out z) ||
                    float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) continue;
                ObjectivePoints.Add(new QuestObjectivePoint { QuestId = p[0], MapKey = p[1], ObjectiveId = p[2],
                    Point = new PointF(x, z), Optional = p[5] == "1", Type = p[6], Text = p[7] });
            }
        }
    }

    class Projector
    {
        readonly double _cos, _sin;
        readonly double _t0, _t1, _t2, _t3;
        readonly double _minX, _minY, _w, _h;
        readonly double _kx, _ky;

        public Projector(MapInfo m, double pngW, double pngH)
        {
            double r = m.Rotation * Math.PI / 180.0;
            _cos = Math.Cos(r);
            _sin = Math.Sin(r);
            _t0 = m.T0; _t1 = m.T1; _t2 = m.T2; _t3 = m.T3;

            double ax, ay, bx, by;
            Raw(m, m.B0X, m.B0Z, out ax, out ay);
            Raw(m, m.B1X, m.B1Z, out bx, out by);

            _minX = Math.Min(ax, bx);
            _minY = Math.Min(ay, by);
            _w = Math.Abs(bx - ax);
            _h = Math.Abs(by - ay);
            _kx = _w == 0 ? 0 : pngW / _w;
            _ky = _h == 0 ? 0 : pngH / _h;
        }

        void Raw(MapInfo m, double x, double z, out double px, out double py)
        {
            double lng = x * _cos - z * _sin;
            double lat = x * _sin + z * _cos;
            px = _t0 * lng + _t1;
            py = -_t2 * lat + _t3;
        }

        public PointF ToImage(double x, double z)
        {
            double px = _t0 * (x * _cos - z * _sin) + _t1;
            double py = -_t2 * (x * _sin + z * _cos) + _t3;
            double ix = _w == 0 ? 0 : (px - _minX) * _kx;
            double iy = _h == 0 ? 0 : (py - _minY) * _ky;
            return new PointF((float)ix, (float)iy);
        }

        public PointF ToWorld(float imageX, float imageY)
        {
            if (_kx == 0 || _ky == 0 || _t0 == 0 || _t2 == 0) return PointF.Empty;
            double px = imageX / _kx + _minX;
            double py = imageY / _ky + _minY;
            double lng = (px - _t1) / _t0;
            double lat = (_t3 - py) / _t2;
            double x = lng * _cos + lat * _sin;
            double z = -lng * _sin + lat * _cos;
            return new PointF((float)x, (float)z);
        }
    }
}
