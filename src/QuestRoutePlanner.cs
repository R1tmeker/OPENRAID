using System;
using System.Collections.Generic;
using System.Drawing;

namespace OpenRaid
{
    sealed class StopObjectiveEntry
    {
        public Quest Quest;
        public QuestObjective Objective;
        public QuestLocationPoint Location;
        public bool IsAlternative;
        public string FloorLabel = "";
        public string Landmark = "";
        public readonly List<string> RequiredKeys = new List<string>();
        public readonly List<string> ActionItems = new List<string>();
    }

    sealed class UnmappedObjective
    {
        public Quest Quest;
        public QuestObjective Objective;
        public string Reason = "";
    }

    sealed class RouteLegPath
    {
        public readonly List<PointF> Waypoints = new List<PointF>();
        public double DistanceMeters;
        public bool UsedPassage;
        public readonly List<string> Warnings = new List<string>();
        public bool IsStraightEstimate = true;
    }

    sealed class QuestRouteStop
    {
        public string StopId = "";
        public PointF Point;
        public float ElevationY;
        public string FloorLabel = "";
        public string Landmark = "";
        public bool IsAlternative;
        public int ActiveAlternativeIndex;
        public readonly List<QuestLocationPoint> Alternatives = new List<QuestLocationPoint>();
        public readonly List<Quest> Quests = new List<Quest>();
        public readonly List<QuestObjectivePoint> Objectives = new List<QuestObjectivePoint>();
        public readonly List<StopObjectiveEntry> Entries = new List<StopObjectiveEntry>();
        public RouteLegPath IncomingPath;

        public string Title
        {
            get
            {
                List<string> names = new List<string>();
                foreach (Quest q in Quests)
                    if (!names.Contains(q.Name)) names.Add(q.Name);
                return string.Join(" · ", names.ToArray());
            }
        }

        public string PrimaryActionSummary
        {
            get
            {
                if (Entries.Count > 0)
                {
                    StopObjectiveEntry e = Entries[0];
                    string prefix = IsAlternative ? "[Альт.] " : "";
                    string t = e.Objective != null ? e.Objective.Text : "";
                    if (Entries.Count > 1) t += " (+" + (Entries.Count - 1) + ")";
                    return prefix + t;
                }
                if (Objectives.Count > 0)
                {
                    string t = (Objectives[0].Optional ? "Необязательно: " : "") + Objectives[0].Text;
                    if (Objectives.Count > 1) t += " · целей: " + Objectives.Count;
                    return t;
                }
                return "Зона задания";
            }
        }
    }

    static class QuestRoutePlanner
    {
        public static double Distance(PointF a, PointF b)
        {
            double dx = a.X - b.X, dz = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public static List<QuestRouteStop> Stops(List<Quest> quests, List<QuestZone> zones)
        {
            List<QuestRouteStop> result = new List<QuestRouteStop>();
            foreach (QuestZone zone in zones)
            {
                if (zone.Points.Count == 0) continue;
                List<Quest> matches = new List<Quest>();
                foreach (Quest quest in quests) if (MapView.QuestNamesMatch(quest.Name, zone.Name)) matches.Add(quest);
                if (matches.Count == 0) continue;
                double x = 0, z = 0;
                foreach (PointF point in zone.Points) { x += point.X; z += point.Y; }
                PointF center = new PointF((float)(x / zone.Points.Count), (float)(z / zone.Points.Count));
                QuestRouteStop stop = null;
                foreach (QuestRouteStop existing in result) if (Distance(existing.Point, center) <= 3) { stop = existing; break; }
                if (stop == null) { stop = new QuestRouteStop(); stop.Point = center; result.Add(stop); }
                foreach (Quest match in matches) if (!stop.Quests.Contains(match)) stop.Quests.Add(match);
            }
            return result;
        }

        public static void MatchObjectives(List<QuestRouteStop> stops, List<QuestObjectivePoint> points, string mapKey)
        {
            foreach (QuestRouteStop stop in stops)
            {
                stop.Objectives.Clear();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (QuestObjectivePoint point in points)
                {
                    if (!string.Equals(point.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) ||
                        Distance(stop.Point, point.Point) > 8) continue;
                    bool sameQuest = false;
                    foreach (Quest quest in stop.Quests)
                        if (string.Equals(quest.Id, point.QuestId, StringComparison.OrdinalIgnoreCase)) { sameQuest = true; break; }
                    if (!sameQuest || !seen.Add(point.QuestId + ":" + point.ObjectiveId)) continue;
                    stop.Objectives.Add(point);
                }
            }
        }

        public static List<QuestRouteStop> BuildObjectiveStops(
            DataStore data, State state, string mapKey, List<Quest> quests, PointF? playerPos,
            out List<UnmappedObjective> unmapped)
        {
            unmapped = new List<UnmappedObjective>();
            List<QuestRouteStop> stops = new List<QuestRouteStop>();
            if (data == null || quests == null) return stops;

            for (int qi = 0; qi < quests.Count; qi++)
            {
                Quest q = quests[qi];
                if (q == null) continue;
                if (q.Objectives.Count == 0)
                {
                    unmapped.Add(new UnmappedObjective { Quest = q, Objective = null, Reason = "Нет данных о целях задания" });
                    continue;
                }

                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    int reqCount = Math.Max(1, obj.Count);
                    if (!string.IsNullOrEmpty(obj.Id) && state != null && state.GetObjective(q.Id, obj.Id) >= reqCount)
                        continue; // already completed

                    List<QuestLocationPoint> mapLocs = new List<QuestLocationPoint>();
                    for (int li = 0; li < obj.Locations.Count; li++)
                    {
                        if (string.Equals(obj.Locations[li].MapKey, mapKey, StringComparison.OrdinalIgnoreCase))
                            mapLocs.Add(obj.Locations[li]);
                    }

                    if (mapLocs.Count == 0)
                    {
                        // Check if objective actually belongs to another map when quest is 'any'
                        if (obj.MapKeys.Count == 0 || obj.MapKeys.Contains(mapKey))
                        {
                            string reason = obj.Kind == ObjectiveKind.Handover ? "Сдача предмета торговцу (вне рейда)"
                                : (obj.Kind == ObjectiveKind.Eliminate ? "Боевая цель (нет фиксированной точки)"
                                : (obj.Kind == ObjectiveKind.Extract ? "Условие выхода с локации"
                                : "Нет точных координат на этой карте"));
                            unmapped.Add(new UnmappedObjective { Quest = q, Objective = obj, Reason = reason });
                        }
                        continue;
                    }

                    // Split mandatory locations vs alternative spawns/zones
                    List<QuestLocationPoint> mandatory = new List<QuestLocationPoint>();
                    List<QuestLocationPoint> alternatives = new List<QuestLocationPoint>();
                    for (int li = 0; li < mapLocs.Count; li++)
                    {
                        if (mapLocs[li].IsAlternative) alternatives.Add(mapLocs[li]);
                        else mandatory.Add(mapLocs[li]);
                    }

                    // Group all alternatives for this objective into ONE stop (picking nearest to player if known)
                    if (alternatives.Count > 0)
                    {
                        int bestIdx = 0;
                        if (playerPos.HasValue)
                        {
                            double bestD = double.PositiveInfinity;
                            for (int ai = 0; ai < alternatives.Count; ai++)
                            {
                                double d = Distance(playerPos.Value, new PointF(alternatives[ai].X, alternatives[ai].Z));
                                if (d < bestD) { bestD = d; bestIdx = ai; }
                            }
                        }
                        QuestLocationPoint chosen = alternatives[bestIdx];
                        QuestRouteStop stop = CreateStopForLocation(data, mapKey, q, obj, chosen, true);
                        stop.ActiveAlternativeIndex = bestIdx;
                        stop.Alternatives.AddRange(alternatives);
                        stops.Add(stop);
                    }

                    for (int mi = 0; mi < mandatory.Count; mi++)
                    {
                        QuestLocationPoint loc = mandatory[mi];
                        PointF pt = new PointF(loc.X, loc.Z);
                        // Combine nearby mandatory objectives (<= 12m, same elevation band) across quests
                        QuestRouteStop mergeInto = null;
                        for (int si = 0; si < stops.Count; si++)
                        {
                            QuestRouteStop ex = stops[si];
                            if (ex.IsAlternative) continue;
                            if (Distance(ex.Point, pt) <= 12.0 && Math.Abs(ex.ElevationY - loc.Y) <= 4.0f)
                            {
                                mergeInto = ex;
                                break;
                            }
                        }
                        if (mergeInto != null)
                        {
                            AddEntryToStop(data, mapKey, mergeInto, q, obj, loc, false);
                        }
                        else
                        {
                            stops.Add(CreateStopForLocation(data, mapKey, q, obj, loc, false));
                        }
                    }
                }
            }
            return stops;
        }

        static QuestRouteStop CreateStopForLocation(DataStore data, string mapKey, Quest q, QuestObjective obj, QuestLocationPoint loc, bool isAlt)
        {
            QuestRouteStop stop = new QuestRouteStop();
            stop.StopId = q.Id + ":" + obj.Id + ":" + Math.Round(loc.X) + "," + Math.Round(loc.Z);
            stop.Point = new PointF(loc.X, loc.Z);
            stop.ElevationY = loc.Y;
            stop.IsAlternative = isAlt;
            string fl;
            data.Maps.ResolveFloorViewId(mapKey, loc.X, loc.Y, loc.Z, out fl);
            stop.FloorLabel = fl;
            double lmDist;
            string lm = data.Maps.NearestLandmark(mapKey, loc.X, loc.Z, out lmDist);
            stop.Landmark = (!string.IsNullOrEmpty(lm) && lmDist < 250) ? (lm + " (~" + Math.Round(lmDist) + " м)") : "";
            AddEntryToStop(data, mapKey, stop, q, obj, loc, isAlt);
            return stop;
        }

        static void AddEntryToStop(DataStore data, string mapKey, QuestRouteStop stop, Quest q, QuestObjective obj, QuestLocationPoint loc, bool isAlt)
        {
            if (!stop.Quests.Contains(q)) stop.Quests.Add(q);
            StopObjectiveEntry entry = new StopObjectiveEntry();
            entry.Quest = q;
            entry.Objective = obj;
            entry.Location = loc;
            entry.IsAlternative = isAlt;
            string fl;
            data.Maps.ResolveFloorViewId(mapKey, loc.X, loc.Y, loc.Z, out fl);
            entry.FloorLabel = fl;
            double lmDist;
            string lm = data.Maps.NearestLandmark(mapKey, loc.X, loc.Z, out lmDist);
            entry.Landmark = (!string.IsNullOrEmpty(lm) && lmDist < 250) ? (lm + " (~" + Math.Round(lmDist) + " м)") : "";

            for (int i = 0; i < obj.RequiredKeyIds.Count; i++)
            {
                Item it = data.FindItem(obj.RequiredKeyIds[i]);
                string kn = it != null ? (!string.IsNullOrEmpty(it.Short) ? it.Short + " (" + it.Name + ")" : it.Name) : obj.RequiredKeyIds[i];
                if (!entry.RequiredKeys.Contains(kn)) entry.RequiredKeys.Add(kn);
            }
            for (int i = 0; i < obj.ActionItemIds.Count; i++)
            {
                Item it = data.FindItem(obj.ActionItemIds[i]);
                if (it != null)
                {
                    string an = !string.IsNullOrEmpty(it.Short) ? it.Short : it.Name;
                    if (!entry.ActionItems.Contains(an)) entry.ActionItems.Add(an);
                }
            }
            stop.Entries.Add(entry);
            stop.Objectives.Add(new QuestObjectivePoint
            {
                QuestId = q.Id, MapKey = mapKey, ObjectiveId = obj.Id,
                Point = new PointF(loc.X, loc.Z), Optional = obj.Optional,
                Type = obj.Kind.ToString(), Text = obj.Text
            });
        }

        public static double Length(PointF start, List<QuestRouteStop> stops, PointF? end)
        {
            double total = 0; PointF last = start;
            foreach (QuestRouteStop stop in stops) { total += Distance(last, stop.Point); last = stop.Point; }
            if (end.HasValue) total += Distance(last, end.Value);
            return total;
        }

        public static List<QuestRouteStop> Order(PointF start, List<QuestRouteStop> input, PointF? end)
        {
            int n = input.Count;
            if (n <= 1) return new List<QuestRouteStop>(input);
            if (n <= 12)
            {
                int count = 1 << n;
                double[,] dp = new double[count, n]; int[,] prev = new int[count, n];
                for (int mask = 0; mask < count; mask++) for (int j = 0; j < n; j++) { dp[mask, j] = double.PositiveInfinity; prev[mask, j] = -1; }
                for (int j = 0; j < n; j++) dp[1 << j, j] = Distance(start, input[j].Point);
                for (int mask = 1; mask < count; mask++) for (int j = 0; j < n; j++)
                {
                    if ((mask & (1 << j)) == 0 || double.IsPositiveInfinity(dp[mask, j])) continue;
                    for (int k = 0; k < n; k++) if ((mask & (1 << k)) == 0)
                    {
                        int next = mask | (1 << k); double cost = dp[mask, j] + Distance(input[j].Point, input[k].Point);
                        if (cost < dp[next, k]) { dp[next, k] = cost; prev[next, k] = j; }
                    }
                }
                int full = count - 1, last = 0; double best = double.PositiveInfinity;
                for (int j = 0; j < n; j++) { double cost = dp[full, j] + (end.HasValue ? Distance(input[j].Point, end.Value) : 0); if (cost < best) { best = cost; last = j; } }
                List<QuestRouteStop> exact = new List<QuestRouteStop>();
                while (last >= 0) { exact.Add(input[last]); int next = prev[full, last]; full ^= 1 << last; last = next; }
                exact.Reverse(); return exact;
            }
            List<QuestRouteStop> remaining = new List<QuestRouteStop>(input), ordered = new List<QuestRouteStop>(); PointF current = start;
            while (remaining.Count > 0)
            {
                int nearest = 0; double best = double.PositiveInfinity;
                for (int i = 0; i < remaining.Count; i++) { double cost = Distance(current, remaining[i].Point); if (cost < best) { best = cost; nearest = i; } }
                QuestRouteStop stop = remaining[nearest]; remaining.RemoveAt(nearest); ordered.Add(stop); current = stop.Point;
            }
            for (int pass = 0; pass < 4; pass++)
            {
                bool improved = false;
                for (int i = 0; i < n - 1; i++) for (int j = i + 1; j < n; j++)
                {
                    PointF before = i == 0 ? start : ordered[i - 1].Point;
                    double old = Distance(before, ordered[i].Point), alternative = Distance(before, ordered[j].Point);
                    if (j + 1 < n) { old += Distance(ordered[j].Point, ordered[j + 1].Point); alternative += Distance(ordered[i].Point, ordered[j + 1].Point); }
                    else if (end.HasValue) { old += Distance(ordered[j].Point, end.Value); alternative += Distance(ordered[i].Point, end.Value); }
                    if (alternative + 0.001 < old) { ordered.Reverse(i, j - i + 1); improved = true; }
                }
                if (!improved) break;
            }
            return ordered;
        }

        public static RouteLegPath FindPath(DataStore data, string mapKey, PointF from, PointF to)
        {
            RouteLegPath leg = new RouteLegPath();
            leg.IsStraightEstimate = true;
            double direct = Distance(from, to);

            List<NavNode> nodes;
            List<NavEdge> edges;
            if (data == null || data.Maps == null ||
                !data.Maps.NavNodes.TryGetValue(mapKey, out nodes) ||
                !data.Maps.NavEdges.TryGetValue(mapKey, out edges) ||
                nodes.Count == 0 || direct < 25.0)
            {
                leg.Waypoints.Add(from);
                leg.Waypoints.Add(to);
                leg.DistanceMeters = direct;
                return leg;
            }

            Dictionary<string, int> idToIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < nodes.Count; i++) idToIdx[nodes[i].Id] = i;

            int n = nodes.Count;
            int startIdx = n;
            int endIdx = n + 1;
            List<KeyValuePair<int, NavEdge>>[] adj = new List<KeyValuePair<int, NavEdge>>[n + 2];
            for (int i = 0; i < n + 2; i++) adj[i] = new List<KeyValuePair<int, NavEdge>>();

            for (int i = 0; i < edges.Count; i++)
            {
                NavEdge e = edges[i];
                int a, b;
                if (!idToIdx.TryGetValue(e.IdA, out a) || !idToIdx.TryGetValue(e.IdB, out b)) continue;
                adj[a].Add(new KeyValuePair<int, NavEdge>(b, e));
                adj[b].Add(new KeyValuePair<int, NavEdge>(a, e));
            }

            // Connect virtual start and end to up to 5 nearest safe nodes
            List<MapHazard> mapHazards = new List<MapHazard>();
            for (int i = 0; i < data.Maps.Hazards.Count; i++)
                if (string.Equals(data.Maps.Hazards[i].MapKey, mapKey, StringComparison.OrdinalIgnoreCase))
                    mapHazards.Add(data.Maps.Hazards[i]);

            ConnectVirtual(startIdx, from, nodes, mapHazards, adj);
            ConnectVirtual(endIdx, to, nodes, mapHazards, adj);

            // Dijkstra over n + 2 nodes
            double[] dist = new double[n + 2];
            int[] prev = new int[n + 2];
            NavEdge[] viaEdge = new NavEdge[n + 2];
            bool[] vis = new bool[n + 2];
            for (int i = 0; i < n + 2; i++) { dist[i] = double.PositiveInfinity; prev[i] = -1; }
            dist[startIdx] = 0;

            for (int iter = 0; iter < n + 2; iter++)
            {
                int u = -1;
                double best = double.PositiveInfinity;
                for (int i = 0; i < n + 2; i++)
                    if (!vis[i] && dist[i] < best) { best = dist[i]; u = i; }
                if (u < 0 || u == endIdx) break;
                vis[u] = true;
                List<KeyValuePair<int, NavEdge>> list = adj[u];
                for (int k = 0; k < list.Count; k++)
                {
                    int v = list[k].Key;
                    NavEdge edge = list[k].Value;
                    double penalty = !string.IsNullOrEmpty(edge.KeyId) ? 65.0 : 0.0;
                    double nd = dist[u] + edge.Dist + penalty;
                    if (nd < dist[v]) { dist[v] = nd; prev[v] = u; viaEdge[v] = edge; }
                }
            }

            if (double.IsPositiveInfinity(dist[endIdx]))
            {
                leg.Waypoints.Add(from);
                leg.Waypoints.Add(to);
                leg.DistanceMeters = direct;
                return leg;
            }

            List<int> path = new List<int>();
            int cur = endIdx;
            while (cur >= 0) { path.Add(cur); cur = prev[cur]; }
            path.Reverse();

            leg.Waypoints.Add(from);
            double totalDist = 0;
            PointF lastPt = from;
            for (int i = 1; i < path.Count - 1; i++)
            {
                int idx = path[i];
                NavNode nn = nodes[idx];
                PointF wp = new PointF(nn.X, nn.Z);
                if (nn.NodeType == "passage") leg.UsedPassage = true;
                NavEdge ve = viaEdge[idx];
                if (ve != null && !string.IsNullOrEmpty(ve.KeyId))
                {
                    Item keyItem = data.FindItem(ve.KeyId);
                    string kname = keyItem != null ? (!string.IsNullOrEmpty(keyItem.Short) ? keyItem.Short : keyItem.Name) : ve.KeyId;
                    string warn = "Дверь на пути: " + kname + (ve.NeedsPower ? " (нужно питание)" : "");
                    if (!leg.Warnings.Contains(warn)) leg.Warnings.Add(warn);
                }
                if (Distance(lastPt, wp) > 4.0)
                {
                    totalDist += Distance(lastPt, wp);
                    leg.Waypoints.Add(wp);
                    lastPt = wp;
                }
            }
            totalDist += Distance(lastPt, to);
            leg.Waypoints.Add(to);
            leg.DistanceMeters = totalDist;
            return leg;
        }

        static void ConnectVirtual(int vIdx, PointF pt, List<NavNode> nodes, List<MapHazard> hazards, List<KeyValuePair<int, NavEdge>>[] adj)
        {
            List<KeyValuePair<double, int>> cands = new List<KeyValuePair<double, int>>();
            for (int i = 0; i < nodes.Count; i++)
            {
                PointF np = new PointF(nodes[i].X, nodes[i].Z);
                if (SegmentHitsHazards(pt, np, hazards)) continue;
                cands.Add(new KeyValuePair<double, int>(Distance(pt, np), i));
            }
            cands.Sort(delegate(KeyValuePair<double, int> a, KeyValuePair<double, int> b) { return a.Key.CompareTo(b.Key); });
            int limit = Math.Min(5, cands.Count);
            if (limit == 0 && nodes.Count > 0)
            {
                // Fallback to single closest node if enclosed by hazard check
                int closest = 0; double best = double.PositiveInfinity;
                for (int i = 0; i < nodes.Count; i++)
                {
                    double d = Distance(pt, new PointF(nodes[i].X, nodes[i].Z));
                    if (d < best) { best = d; closest = i; }
                }
                cands.Add(new KeyValuePair<double, int>(best, closest));
                limit = 1;
            }
            for (int k = 0; k < limit; k++)
            {
                int ni = cands[k].Value;
                float dist = (float)cands[k].Key;
                NavEdge e = new NavEdge { IdA = "v", IdB = nodes[ni].Id, Dist = dist, Verified = false };
                adj[vIdx].Add(new KeyValuePair<int, NavEdge>(ni, e));
                adj[ni].Add(new KeyValuePair<int, NavEdge>(vIdx, e));
            }
        }

        static bool SegmentHitsHazards(PointF a, PointF b, List<MapHazard> hazards)
        {
            for (int h = 0; h < hazards.Count; h++)
            {
                List<PointF> poly = hazards[h].Outline;
                if (poly.Count < 3) continue;
                for (double t = 0.2; t <= 0.85; t += 0.2)
                {
                    float mx = (float)(a.X + (b.X - a.X) * t);
                    float mz = (float)(a.Y + (b.Y - a.Y) * t);
                    if (PointInPoly(mx, mz, poly)) return true;
                }
            }
            return false;
        }

        static bool PointInPoly(float x, float z, List<PointF> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = poly[i].X, zi = poly[i].Y;
                float xj = poly[j].X, zj = poly[j].Y;
                if (((zi > z) != (zj > z)) && (x < (xj - xi) * (z - zi) / ((zj - zi) == 0 ? 1e-6f : (zj - zi)) + xi))
                    inside = !inside;
            }
            return inside;
        }
    }
}
