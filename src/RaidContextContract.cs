using System;
using System.Collections.Generic;
using System.Drawing;

namespace OpenRaid
{
    enum GearNeedCategory
    {
        BringInRaid = 0, // Keys, markers, Wi-Fi cameras, items to plant
        FindInRaid = 1,  // Items needed for handover/FIR
        BuyOrTurnIn = 2  // Non-FIR items to hand over
    }

    sealed class RaidGearRequirement
    {
        public string ItemId = "";
        public string Name = "";
        public string ShortName = "";
        public int Quantity = 1;
        public bool FoundInRaid;
        public GearNeedCategory Category = GearNeedCategory.BringInRaid;
        public readonly List<string> QuestNames = new List<string>();
    }

    sealed class RaidObjectiveTask
    {
        public Quest Quest;
        public QuestObjective Objective;
        public int CurrentProgress;
        public int RequiredCount;
        public bool HasMapCoordinates;
        public bool HasAlternativeSpawns;
        public string FloorLabel = "";
        public readonly List<string> RequiredKeys = new List<string>();
    }

    sealed class RaidLocationContext
    {
        public string MapKey = "";
        public string MapTitle = "";
        public string ProfileMode = "pvp";
        public readonly List<Quest> ActiveQuests = new List<Quest>();
        public readonly List<Quest> ReadyToTurnInQuests = new List<Quest>();
        public readonly List<RaidObjectiveTask> RemainingObjectives = new List<RaidObjectiveTask>();
        public readonly List<RaidObjectiveTask> UnmappedObjectives = new List<RaidObjectiveTask>();
        public readonly List<RaidGearRequirement> GearRequirements = new List<RaidGearRequirement>();
        public readonly List<MapPoint> Extracts = new List<MapPoint>();
        public PointF? PlayerPosition;
        public List<QuestRouteStop> PlannedRoute = new List<QuestRouteStop>();
    }

    static class RaidContextService
    {
        public static RaidLocationContext BuildForMap(DataStore data, State state, string mapKey, string profileMode)
        {
            RaidLocationContext ctx = new RaidLocationContext();
            ctx.MapKey = mapKey ?? "";
            ctx.MapTitle = data != null ? data.MapTitle(mapKey) : mapKey;
            ctx.ProfileMode = profileMode ?? "pvp";
            if (data == null || state == null) return ctx;

            PointF player;
            if (state.Player.TryGetValue(mapKey, out player)) ctx.PlayerPosition = player;

            foreach (MapPoint ex in data.Maps.Extracts)
                if (string.Equals(ex.MapKey, mapKey, StringComparison.OrdinalIgnoreCase)) ctx.Extracts.Add(ex);

            Dictionary<string, RaidGearRequirement> gear = new Dictionary<string, RaidGearRequirement>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < data.Quests.Count; i++)
            {
                Quest q = data.Quests[i];
                if (!QuestAvailabilityEngine.SupportsMode(q, profileMode)) continue;
                int st = state.GetQuest(q.Id);
                if (st != 1 && st != 3) continue;
                if (!string.Equals(q.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(q.MapKey, "any", StringComparison.OrdinalIgnoreCase))
                {
                    // Also include if an objective has locations on this map
                    bool hasLocOnMap = false;
                    for (int oi = 0; oi < q.Objectives.Count; oi++)
                        for (int li = 0; li < q.Objectives[oi].Locations.Count; li++)
                            if (string.Equals(q.Objectives[oi].Locations[li].MapKey, mapKey, StringComparison.OrdinalIgnoreCase))
                            { hasLocOnMap = true; break; }
                    if (!hasLocOnMap) continue;
                }

                if (st == 3) ctx.ReadyToTurnInQuests.Add(q);
                else ctx.ActiveQuests.Add(q);

                CollectQuestGear(data, state, q, mapKey, gear);

                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    int req = Math.Max(1, obj.Count);
                    int cur = string.IsNullOrEmpty(obj.Id) ? 0 : Math.Min(req, state.GetObjective(q.Id, obj.Id));
                    if (cur >= req) continue;

                    RaidObjectiveTask task = new RaidObjectiveTask();
                    task.Quest = q;
                    task.Objective = obj;
                    task.CurrentProgress = cur;
                    task.RequiredCount = req;
                    for (int ki = 0; ki < obj.RequiredKeyIds.Count; ki++)
                    {
                        Item it = data.FindItem(obj.RequiredKeyIds[ki]);
                        task.RequiredKeys.Add(it != null && !string.IsNullOrEmpty(it.Short) ? it.Short : (it != null ? it.Name : obj.RequiredKeyIds[ki]));
                    }
                    for (int li = 0; li < obj.Locations.Count; li++)
                    {
                        QuestLocationPoint lp = obj.Locations[li];
                        if (!string.Equals(lp.MapKey, mapKey, StringComparison.OrdinalIgnoreCase)) continue;
                        task.HasMapCoordinates = true;
                        if (lp.IsAlternative) task.HasAlternativeSpawns = true;
                        if (task.FloorLabel.Length == 0)
                        {
                            string fl;
                            data.Maps.ResolveFloorViewId(mapKey, lp.X, lp.Y, lp.Z, out fl);
                            task.FloorLabel = fl;
                        }
                    }
                    ctx.RemainingObjectives.Add(task);
                    if (!task.HasMapCoordinates && (obj.MapKeys.Count == 0 || obj.MapKeys.Contains(mapKey)))
                        ctx.UnmappedObjectives.Add(task);
                }
            }

            ctx.GearRequirements.AddRange(gear.Values);
            ctx.GearRequirements.Sort(delegate(RaidGearRequirement a, RaidGearRequirement b)
            {
                int c = a.Category.CompareTo(b.Category);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            });
            return ctx;
        }

        public static List<RaidGearRequirement> BuildAllActiveGear(DataStore data, State state, string profileMode)
        {
            Dictionary<string, RaidGearRequirement> gear = new Dictionary<string, RaidGearRequirement>(StringComparer.OrdinalIgnoreCase);
            if (data == null || state == null) return new List<RaidGearRequirement>();
            for (int i = 0; i < data.Quests.Count; i++)
            {
                Quest q = data.Quests[i];
                if (!QuestAvailabilityEngine.SupportsMode(q, profileMode)) continue;
                int st = state.GetQuest(q.Id);
                if (st != 1 && st != 3) continue;
                CollectQuestGear(data, state, q, null, gear);
            }
            List<RaidGearRequirement> result = new List<RaidGearRequirement>(gear.Values);
            result.Sort(delegate(RaidGearRequirement a, RaidGearRequirement b)
            {
                int c = a.Category.CompareTo(b.Category);
                if (c != 0) return c;
                if (a.Quantity != b.Quantity) return b.Quantity.CompareTo(a.Quantity);
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            });
            return result;
        }

        static void CollectQuestGear(DataStore data, State state, Quest q, string filterMapKey, Dictionary<string, RaidGearRequirement> gear)
        {
            for (int oi = 0; oi < q.Objectives.Count; oi++)
            {
                QuestObjective obj = q.Objectives[oi];
                int req = Math.Max(1, obj.Count);
                int cur = string.IsNullOrEmpty(obj.Id) ? 0 : Math.Min(req, state.GetObjective(q.Id, obj.Id));
                if (cur >= req) continue;
                if (!string.IsNullOrEmpty(filterMapKey) && obj.MapKeys.Count > 0 && !obj.MapKeys.Contains(filterMapKey)) continue;

                for (int ki = 0; ki < obj.RequiredKeyIds.Count; ki++)
                    AddGear(data, gear, obj.RequiredKeyIds[ki], 1, false, GearNeedCategory.BringInRaid, q.Name);

                if (obj.Kind == ObjectiveKind.Plant || obj.Kind == ObjectiveKind.Mark)
                {
                    for (int ai = 0; ai < obj.ActionItemIds.Count; ai++)
                        AddGear(data, gear, obj.ActionItemIds[ai], Math.Max(1, req - cur), false, GearNeedCategory.BringInRaid, q.Name);
                }
                else if (obj.Kind == ObjectiveKind.Collect || obj.Kind == ObjectiveKind.Handover)
                {
                    GearNeedCategory cat = obj.FoundInRaid ? GearNeedCategory.FindInRaid : GearNeedCategory.BuyOrTurnIn;
                    for (int ai = 0; ai < obj.ActionItemIds.Count; ai++)
                        AddGear(data, gear, obj.ActionItemIds[ai], Math.Max(1, req - cur), obj.FoundInRaid, cat, q.Name);
                }
            }
            // Also include quest-level HandoverItems if objectives lacked actionItemIds
            for (int ii = 0; ii < q.Items.Count; ii++)
            {
                string key = GearNeedCategory.BuyOrTurnIn + ":" + q.Items[ii].ItemId;
                string firKey = GearNeedCategory.FindInRaid + ":" + q.Items[ii].ItemId;
                if (!gear.ContainsKey(key) && !gear.ContainsKey(firKey))
                    AddGear(data, gear, q.Items[ii].ItemId, q.Items[ii].Count, false, GearNeedCategory.BuyOrTurnIn, q.Name);
            }
        }

        static void AddGear(DataStore data, Dictionary<string, RaidGearRequirement> gear, string itemId, int qty, bool fir, GearNeedCategory cat, string questName)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            string dictKey = cat + ":" + itemId;
            RaidGearRequirement r;
            if (!gear.TryGetValue(dictKey, out r))
            {
                Item it = data.FindItem(itemId);
                r = new RaidGearRequirement();
                r.ItemId = itemId;
                r.Name = it != null ? it.Name : itemId;
                r.ShortName = it != null ? it.Short : "";
                r.Quantity = 0;
                r.Category = cat;
                r.FoundInRaid = fir;
                gear[dictKey] = r;
            }
            if (cat == GearNeedCategory.BringInRaid && r.Name.IndexOf("ключ", StringComparison.OrdinalIgnoreCase) >= 0)
                r.Quantity = 1; // one key suffices across stops
            else
                r.Quantity += qty;
            if (fir) r.FoundInRaid = true;
            if (!string.IsNullOrEmpty(questName) && !r.QuestNames.Contains(questName))
                r.QuestNames.Add(questName);
        }
    }
}
