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
        public string Id = "";
        public string MapKey;
        public string Name;
        public string Faction;
        public string Requirement = "";
        public double X;
        public double Y;
        public double Z;
    }

    class FloorInfo
    {
        public string MapKey;
        public string ViewId;
        public string Png;
        public string Label;
    }

    class FloorExtent
    {
        public string MapKey = "";
        public string ViewId = "";
        public float MinY, MaxY;
        public bool HasBounds;
        public float MinX, MinZ, MaxX, MaxZ;
        public string Hint = "";
    }

    class SceneMapping
    {
        public string MapKey = "";
        public string NameId = "";
        public string ScenePath = "";
    }

    class MapTransit
    {
        public string MapKey = "";
        public string TargetMapKey = "";
        public double X, Y, Z;
        public string Name = "";
        public string Conditions = "";
    }

    class MapLock
    {
        public string MapKey = "";
        public string LockType = "door";
        public string KeyId = "";
        public string KeyName = "";
        public string KeyShort = "";
        public bool NeedsPower;
        public double X, Y, Z;
    }

    class MapSwitch
    {
        public string MapKey = "";
        public string Id = "";
        public double X, Y, Z;
        public string Name = "";
    }

    class MapHazard
    {
        public string MapKey = "";
        public string HazardType = "";
        public double X, Y, Z;
        public string Name = "";
        public List<PointF> Outline = new List<PointF>();
    }

    class NavNode
    {
        public string MapKey = "";
        public string Id = "";
        public string NodeType = "";
        public float X, Y, Z;
        public string Label = "";
        public string KeyId = "";
        public bool NeedsPower;
    }

    class NavEdge
    {
        public string MapKey = "";
        public string IdA = "";
        public string IdB = "";
        public float Dist;
        public bool Verified;
        public string KeyId = "";
        public bool NeedsPower;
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

        public List<FloorExtent> FloorExtents = new List<FloorExtent>();
        public List<SceneMapping> Scenes = new List<SceneMapping>();
        public List<MapTransit> Transits = new List<MapTransit>();
        public List<MapLock> Locks = new List<MapLock>();
        public List<MapSwitch> Switches = new List<MapSwitch>();
        public List<MapHazard> Hazards = new List<MapHazard>();
        public Dictionary<string, List<NavNode>> NavNodes = new Dictionary<string, List<NavNode>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<NavEdge>> NavEdges = new Dictionary<string, List<NavEdge>>(StringComparer.OrdinalIgnoreCase);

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

        static float F(string s, float fallback)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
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

        public string ResolveFloorViewId(string mapKey, float x, float y, float z, out string floorLabel)
        {
            floorLabel = "";
            List<FloorInfo> floors = FloorsFor(mapKey);
            string bestView = "";
            for (int i = 0; i < FloorExtents.Count; i++)
            {
                FloorExtent fe = FloorExtents[i];
                if (!string.Equals(fe.MapKey, mapKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (fe.ViewId == "g") continue;
                if (y < fe.MinY || y > fe.MaxY) continue;
                if (fe.HasBounds)
                {
                    if (x < fe.MinX || x > fe.MaxX || z < fe.MinZ || z > fe.MaxZ) continue;
                    bestView = fe.ViewId;
                    break;
                }
                if (bestView == "") bestView = fe.ViewId;
            }
            if (bestView == "")
            {
                if (y < -2.0f) bestView = "u";
                else bestView = "g";
            }
            for (int i = 0; i < floors.Count; i++)
            {
                if (string.Equals(floors[i].ViewId, bestView, StringComparison.OrdinalIgnoreCase))
                {
                    floorLabel = floors[i].Label;
                    return floors[i].ViewId;
                }
            }
            if (bestView == "g" && floors.Count > 0)
            {
                floorLabel = floors[0].Label;
                return floors[0].ViewId;
            }
            floorLabel = bestView == "u" ? "Подвал" : (bestView == "f2" ? "2 этаж" : (bestView == "f3" ? "3 этаж" : "Улица / 1 этаж"));
            return bestView;
        }

        public string NearestLandmark(string mapKey, double x, double z, out double distMeters)
        {
            distMeters = double.PositiveInfinity;
            string best = "";
            for (int i = 0; i < Landmarks.Count; i++)
            {
                MapPoint lm = Landmarks[i];
                if (!string.Equals(lm.MapKey, mapKey, StringComparison.OrdinalIgnoreCase)) continue;
                double d = Math.Sqrt((lm.X - x) * (lm.X - x) + (lm.Z - z) * (lm.Z - z));
                if (d < distMeters) { distMeters = d; best = lm.Name; }
            }
            return best;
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
                    l.Name = p[4].Trim();
                    d.Landmarks.Add(l);
                }
            }
            string dir = Path.GetDirectoryName(path);
            d.LoadObjectivePoints(Path.Combine(dir, "quest_objective_points.tsv"));
            d.LoadOverlays(Path.Combine(dir, "map_overlays.tsv"));
            d.LoadNavGraph(Path.Combine(dir, "nav_graph.tsv"));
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

        void LoadOverlays(string path)
        {
            if (!File.Exists(path)) return;
            List<MapPoint> enrichedExtracts = new List<MapPoint>();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('\t');
                if (p.Length < 2) continue;
                if (p[0] == "SCENE" && p.Length >= 4)
                {
                    Scenes.Add(new SceneMapping { MapKey = p[1], NameId = p[2], ScenePath = p[3] });
                }
                else if (p[0] == "FLOOREXT" && p.Length >= 10)
                {
                    FloorExtent fe = new FloorExtent();
                    fe.MapKey = p[1];
                    fe.ViewId = p[2];
                    fe.MinY = F(p[3], -10000f);
                    fe.MaxY = F(p[4], 10000f);
                    if (p[5].Length > 0 && p[6].Length > 0 && p[7].Length > 0 && p[8].Length > 0)
                    {
                        fe.HasBounds = true;
                        fe.MinX = F(p[5], 0f); fe.MinZ = F(p[6], 0f);
                        fe.MaxX = F(p[7], 0f); fe.MaxZ = F(p[8], 0f);
                    }
                    fe.Hint = p[9];
                    FloorExtents.Add(fe);
                }
                else if (p[0] == "EXTRACT" && p.Length >= 9)
                {
                    MapPoint ex = new MapPoint();
                    ex.MapKey = p[1];
                    ex.Id = p[2];
                    ex.Faction = p[3];
                    ex.X = F(p[4], 0f);
                    ex.Y = F(p[5], 0f);
                    ex.Z = F(p[6], 0f);
                    ex.Name = p[7];
                    ex.Requirement = p[8];
                    enrichedExtracts.Add(ex);
                }
                else if (p[0] == "TRANSIT" && p.Length >= 8)
                {
                    MapTransit tr = new MapTransit();
                    tr.MapKey = p[1];
                    tr.TargetMapKey = p[2];
                    tr.X = F(p[3], 0f);
                    tr.Y = F(p[4], 0f);
                    tr.Z = F(p[5], 0f);
                    tr.Name = p[6];
                    tr.Conditions = p[7];
                    Transits.Add(tr);
                }
                else if (p[0] == "LOCK" && p.Length >= 10)
                {
                    MapLock lk = new MapLock();
                    lk.MapKey = p[1];
                    lk.LockType = p[2];
                    lk.KeyId = p[3];
                    lk.KeyName = p[4];
                    lk.KeyShort = p[5];
                    lk.NeedsPower = p[6] == "1";
                    lk.X = F(p[7], 0f);
                    lk.Y = F(p[8], 0f);
                    lk.Z = F(p[9], 0f);
                    Locks.Add(lk);
                }
                else if (p[0] == "SWITCH" && p.Length >= 7)
                {
                    MapSwitch sw = new MapSwitch();
                    sw.MapKey = p[1];
                    sw.Id = p[2];
                    sw.X = F(p[3], 0f);
                    sw.Y = F(p[4], 0f);
                    sw.Z = F(p[5], 0f);
                    sw.Name = p[6];
                    Switches.Add(sw);
                }
                else if (p[0] == "HAZARD" && p.Length >= 8)
                {
                    MapHazard hz = new MapHazard();
                    hz.MapKey = p[1];
                    hz.HazardType = p[2];
                    hz.X = F(p[3], 0f);
                    hz.Y = F(p[4], 0f);
                    hz.Z = F(p[5], 0f);
                    hz.Name = p[6];
                    if (p[7].Length > 0)
                    {
                        foreach (string tok in p[7].Split(' '))
                        {
                            string[] xy = tok.Split(',');
                            if (xy.Length == 2) hz.Outline.Add(new PointF(F(xy[0], 0f), F(xy[1], 0f)));
                        }
                    }
                    Hazards.Add(hz);
                }
            }
            if (enrichedExtracts.Count > 0)
            {
                // Merge enriched Y/ID onto tmap extracts, or replace per map where enriched has clean data
                HashSet<string> enrichedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (MapPoint ex in enrichedExtracts) enrichedMaps.Add(ex.MapKey);
                List<MapPoint> merged = new List<MapPoint>(enrichedExtracts);
                foreach (MapPoint legacy in Extracts)
                    if (!enrichedMaps.Contains(legacy.MapKey)) merged.Add(legacy);
                Extracts = merged;
            }
        }

        void LoadNavGraph(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('\t');
                if (p[0] == "NODE" && p.Length >= 10)
                {
                    NavNode n = new NavNode();
                    n.MapKey = p[1]; n.Id = p[2]; n.NodeType = p[3];
                    n.X = F(p[4], 0f); n.Y = F(p[5], 0f); n.Z = F(p[6], 0f);
                    n.Label = p[7]; n.KeyId = p[8]; n.NeedsPower = p[9] == "1";
                    List<NavNode> list;
                    if (!NavNodes.TryGetValue(n.MapKey, out list)) { list = new List<NavNode>(); NavNodes[n.MapKey] = list; }
                    list.Add(n);
                }
                else if (p[0] == "EDGE" && p.Length >= 8)
                {
                    NavEdge e = new NavEdge();
                    e.MapKey = p[1]; e.IdA = p[2]; e.IdB = p[3];
                    e.Dist = F(p[4], 0f); e.Verified = p[5] == "1";
                    e.KeyId = p[6]; e.NeedsPower = p[7] == "1";
                    List<NavEdge> list;
                    if (!NavEdges.TryGetValue(e.MapKey, out list)) { list = new List<NavEdge>(); NavEdges[e.MapKey] = list; }
                    list.Add(e);
                }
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
