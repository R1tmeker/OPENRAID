using System;
using System.Collections.Generic;

namespace OpenRaid
{
    sealed class MultiRaidBatch
    {
        public int Index;
        public string Name = "";
        public string MapKey = "";
        public string MapTitle = "";
        public string ExtractName = "";
        public List<Quest> Quests = new List<Quest>();
        public int UnlocksScore;
        public int RemainingObjectives;
        public RaidAnalysisResult Analysis;
        public List<QuestRouteStop> RouteStops = new List<QuestRouteStop>();
        public string SplitReason = "";
    }

    static class MultiRaidPlanner
    {
        public static Dictionary<string, int> ComputeUnlockCounts(DataStore data, State state)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            bool fromRaw;
            Dictionary<string, RawQuestMeta> raw = RaidRequirements.GetRawQuests(data, out fromRaw);
            if (raw == null) return counts;
            foreach (KeyValuePair<string, RawQuestMeta> kv in raw)
            {
                if (state.GetQuest(kv.Key) == 2) continue;
                List<string> prereqs = kv.Value.PrerequisiteQuestIds;
                for (int i = 0; i < prereqs.Count; i++)
                {
                    int cur;
                    counts.TryGetValue(prereqs[i], out cur);
                    counts[prereqs[i]] = cur + 1;
                }
            }
            return counts;
        }

        public static List<MultiRaidBatch> BuildPlan(DataStore data, State state, RaidPrepStore store, FleaPrices flea)
        {
            List<MultiRaidBatch> batches = new List<MultiRaidBatch>();
            Dictionary<string, int> unlocks = ComputeUnlockCounts(data, state);

            // Gather active quests with remaining objectives
            Dictionary<string, List<Quest>> byMap = new Dictionary<string, List<Quest>>(StringComparer.OrdinalIgnoreCase);
            List<Quest> anyQuests = new List<Quest>();

            for (int i = 0; i < data.Quests.Count; i++)
            {
                Quest q = data.Quests[i];
                if (state.GetQuest(q.Id) != 1) continue;
                if (store.ExcludedQuests.Contains(q.Id)) continue;
                int rem = CountRemainingObjectives(state, store, q);
                if (rem <= 0 && q.Objectives.Count > 0) continue;

                if (string.Equals(q.MapKey, "any", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(q.MapKey))
                {
                    anyQuests.Add(q);
                }
                else
                {
                    List<Quest> bucket;
                    if (!byMap.TryGetValue(q.MapKey, out bucket))
                    {
                        bucket = new List<Quest>();
                        byMap[q.MapKey] = bucket;
                    }
                    bucket.Add(q);
                }
            }

            // Sort maps by total unlock score + active quest count descending
            List<string> mapKeys = new List<string>(byMap.Keys);
            mapKeys.Sort(delegate(string a, string b)
            {
                int ua = SumUnlocks(byMap[a], unlocks), ub = SumUnlocks(byMap[b], unlocks);
                if (ua != ub) return ub.CompareTo(ua);
                return byMap[b].Count.CompareTo(byMap[a].Count);
            });

            int idx = 1;
            for (int mi = 0; mi < mapKeys.Count; mi++)
            {
                string mk = mapKeys[mi];
                List<Quest> pool = new List<Quest>(byMap[mk]);
                // Sort quests in map: highest unlock count first, then level
                pool.Sort(delegate(Quest a, Quest b)
                {
                    int ua, ub;
                    unlocks.TryGetValue(a.Id, out ua);
                    unlocks.TryGetValue(b.Id, out ub);
                    if (ua != ub) return ub.CompareTo(ua);
                    return a.Level.CompareTo(b.Level);
                });

                List<List<Quest>> groups = PartitionCompatible(data, state, store, flea, mk, pool);
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    List<Quest> grp = groups[gi];
                    // Pick first PMC/shared extract on this map
                    string extractName = PickDefaultExtract(data, mk);
                    RaidAnalysisResult analysis = RaidRequirements.Analyze(
                        data, state, store, flea, mk, extractName, grp, 0);

                    List<QuestZone> mapZones = new List<QuestZone>();
                    for (int zi = 0; zi < data.Maps.Zones.Count; zi++)
                        if (string.Equals(data.Maps.Zones[zi].MapKey, mk, StringComparison.OrdinalIgnoreCase))
                            mapZones.Add(data.Maps.Zones[zi]);

                    List<QuestRouteStop> stops = QuestRoutePlanner.Stops(grp, mapZones);
                    if (stops.Count > 0)
                    {
                        QuestRoutePlanner.MatchObjectives(stops, data.Maps.ObjectivePoints, mk);
                        System.Drawing.PointF start = stops[0].Point;
                        if (state.Player.ContainsKey(mk)) start = state.Player[mk];
                        stops = QuestRoutePlanner.Order(start, stops, null);
                    }

                    MultiRaidBatch batch = new MultiRaidBatch();
                    batch.Index = idx++;
                    batch.MapKey = mk;
                    batch.MapTitle = data.MapTitle(mk);
                    batch.ExtractName = extractName;
                    batch.Quests.AddRange(grp);
                    batch.UnlocksScore = SumUnlocks(grp, unlocks);
                    for (int qi = 0; qi < grp.Count; qi++)
                        batch.RemainingObjectives += Math.Max(1, CountRemainingObjectives(state, store, grp[qi]));
                    batch.Analysis = analysis;
                    batch.RouteStops = stops;
                    if (groups.Count > 1)
                        batch.SplitReason = gi == 0 ? "Основная совместимая группа" : "Отдельный рейд из-за конфликта требований";
                    batch.Name = batch.MapTitle + (groups.Count > 1 ? " · Рейд " + (gi + 1) : "");
                    batches.Add(batch);
                }
            }

            if (anyQuests.Count > 0)
            {
                MultiRaidBatch anyBatch = new MultiRaidBatch();
                anyBatch.Index = idx++;
                anyBatch.MapKey = "any";
                anyBatch.MapTitle = "Любая локация";
                anyBatch.Name = "Общие задания (на любой карте)";
                anyBatch.Quests.AddRange(anyQuests);
                anyBatch.UnlocksScore = SumUnlocks(anyQuests, unlocks);
                for (int qi = 0; qi < anyQuests.Count; qi++)
                    anyBatch.RemainingObjectives += Math.Max(1, CountRemainingObjectives(state, store, anyQuests[qi]));
                anyBatch.Analysis = RaidRequirements.Analyze(data, state, store, flea, "", "", anyQuests, 0);
                batches.Add(anyBatch);
            }

            return batches;
        }

        static List<List<Quest>> PartitionCompatible(
            DataStore data, State state, RaidPrepStore store, FleaPrices flea,
            string mapKey, List<Quest> pool)
        {
            List<List<Quest>> groups = new List<List<Quest>>();
            for (int i = 0; i < pool.Count; i++)
            {
                Quest q = pool[i];
                bool placed = false;
                for (int g = 0; g < groups.Count; g++)
                {
                    List<Quest> candidate = new List<Quest>(groups[g]);
                    candidate.Add(q);
                    RaidAnalysisResult check = RaidRequirements.Analyze(data, state, store, flea, mapKey, "", candidate, 0);
                    bool hasGearConflict = false;
                    for (int ci = 0; ci < check.Conflicts.Count; ci++)
                    {
                        RaidConflict rc = check.Conflicts[ci];
                        if (rc.QuestIds.Count >= 2 && (rc.Title.IndexOf("Конфликт экипировки", StringComparison.Ordinal) >= 0 ||
                            rc.Title.IndexOf("Разное требуемое оружие", StringComparison.Ordinal) >= 0 ||
                            rc.IsHard))
                        {
                            hasGearConflict = true;
                            break;
                        }
                    }
                    if (!hasGearConflict)
                    {
                        groups[g].Add(q);
                        placed = true;
                        break;
                    }
                }
                if (!placed)
                {
                    groups.Add(new List<Quest> { q });
                }
            }
            return groups;
        }

        public static void SyncSavedPlansWithProgress(DataStore data, State state, RaidPrepStore store)
        {
            bool changed = false;
            for (int i = store.PlannedRaids.Count - 1; i >= 0; i--)
            {
                PlannedRaid pr = store.PlannedRaids[i];
                for (int q = pr.QuestIds.Count - 1; q >= 0; q--)
                {
                    if (state.GetQuest(pr.QuestIds[q]) == 2)
                    {
                        pr.QuestIds.RemoveAt(q);
                        changed = true;
                    }
                }
                if (pr.QuestIds.Count == 0)
                {
                    store.PlannedRaids.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) store.Save();
        }

        static int CountRemainingObjectives(State state, RaidPrepStore store, Quest q)
        {
            int rem = 0;
            for (int i = 0; i < q.Objectives.Count; i++)
            {
                QuestObjective o = q.Objectives[i];
                if (RaidRequirements.IsObjectiveDone(state, q, o)) continue;
                if (!string.IsNullOrEmpty(o.Id) && store.ExcludedObjectives.Contains(q.Id + "." + o.Id)) continue;
                rem++;
            }
            return rem;
        }

        static int SumUnlocks(List<Quest> list, Dictionary<string, int> unlocks)
        {
            int s = 0;
            for (int i = 0; i < list.Count; i++)
            {
                int v;
                if (unlocks.TryGetValue(list[i].Id, out v)) s += v;
            }
            return s;
        }

        static string PickDefaultExtract(DataStore data, string mapKey)
        {
            for (int i = 0; i < data.Maps.Extracts.Count; i++)
            {
                MapPoint mp = data.Maps.Extracts[i];
                if (string.Equals(mp.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) &&
                    (mp.Faction == "pmc" || mp.Faction == "shared"))
                    return mp.Name;
            }
            return "";
        }
    }
}
