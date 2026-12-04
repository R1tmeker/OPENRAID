using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace OpenRaid
{
    enum ChecklistCategory
    {
        QuestItems = 0,
        Keys = 1,
        WeaponsAmmo = 2,
        ArmorGear = 3,
        Medical = 4,
        FoodWater = 5,
        Extraction = 6,
        Optional = 7
    }

    enum ReqPriority
    {
        Mandatory = 0,
        Recommended = 1,
        Optional = 2,
        Incompatible = 3
    }

    enum ReqKind
    {
        PlaceOrStash,
        Key,
        RequiredWeapon,
        RequiredMod,
        RequiredEquipment,
        HandoverStash,
        FindInRaid,
        ExtractionItem,
        RecommendedLoadout
    }

    sealed class RequirementSource
    {
        public string QuestId = "";
        public string QuestName = "";
        public string ObjectiveId = "";
        public string ObjectiveText = "";
    }

    sealed class RaidRequirementItem
    {
        public string Key = ""; // merge key
        public string ItemId = ""; // 24-char template id if known, else empty for condition-only
        public string Name = "";
        public string ShortName = "";
        public ChecklistCategory Category;
        public ReqPriority Priority;
        public ReqKind Kind;
        public int Quantity = 1;
        public bool IsReusable;
        public bool IsBringInRaid;
        public bool IsFindInRaid;
        public bool IsHandover;
        public bool OnlyFir;
        public long UnitPrice;
        public bool HasPrice;
        public string PriceSource = "";
        public int OwnedCount;
        public int ToBuyCount;
        public int RemainingUses;
        public int MaxUses;
        public int CellsPerUnit = 1;
        public string Note = "";
        public List<string> Alternatives = new List<string>();
        public List<RequirementSource> Sources = new List<RequirementSource>();

        public string PreparedKey
        {
            get { return !string.IsNullOrEmpty(ItemId) ? "item:" + ItemId + ":" + (int)Category : "cond:" + Key; }
        }
    }

    sealed class RaidConflict
    {
        public string Title = "";
        public string Explanation = "";
        public bool IsHard;
        public bool CanResolveInRaid;
        public List<string> QuestIds = new List<string>();
        public string SuggestedAction = "";
    }

    sealed class RaidCostSummary
    {
        public long EquipmentCost;
        public long AmmoCost;
        public long MedicalCost;
        public long FoodCost;
        public long QuestConsumablesCost;
        public long KeysCost;
        public long ExtractionCost;
        public long ReusableCost;
        public long ConsumableCost;
        public long OwnedValue;
        public long ToBuyCost;
        public long TotalLoadoutValue;
        public long ReplacementAfterDeathCost;
        public long RewardRub;
        public long RewardUsd;
        public long RewardEur;
        public long RewardItemsValue;
        public int RewardXp;
        public int MissingPriceCount;
        public List<string> MissingPriceNames = new List<string>();
        public string PriceSourceName = "Базовая цена SPT";
        public string PriceFreshness = "";
        public string GameModeLabel = "PvP";
    }

    sealed class QuestRewardInfo
    {
        public long Rub, Usd, Eur;
        public int Xp;
        public List<QuestItem> Items = new List<QuestItem>();
    }

    sealed class RawObjectiveCondition
    {
        public string ObjectiveId = "";
        public string Text = "";
        public string ConditionType = "";
        public int Value = 1;
        public bool OnlyFir;
        public List<string> TargetItems = new List<string>();
        public string ZoneId = "";
        public int PlantTime;
        // CounterCreator extracted constraints
        public List<string> WeaponIds = new List<string>();
        public List<string> WeaponCalibers = new List<string>();
        public List<List<string>> WeaponModsInclusive = new List<List<string>>();
        public List<List<string>> WeaponModsExclusive = new List<List<string>>();
        public List<List<string>> EquipmentInclusive = new List<List<string>>();
        public List<List<string>> EquipmentExclusive = new List<List<string>>();
        public int MinDistance;
        public int MaxDistance;
        public bool NightOnly;
        public string ExitName = "";
        public List<string> BodyParts = new List<string>();
        public bool HasLaunchFlare;
        public string FlareZone = "";
    }

    sealed class RawQuestMeta
    {
        public string QuestId = "";
        public List<string> PrerequisiteQuestIds = new List<string>();
        public List<RawObjectiveCondition> Conditions = new List<RawObjectiveCondition>();
        public QuestRewardInfo Rewards = new QuestRewardInfo();
    }

    sealed class RaidAnalysisResult
    {
        public string MapKey = "";
        public string MapTitle = "";
        public string ExtractName = "";
        public string ExtractRequirement = "";
        public List<Quest> IncludedQuests = new List<Quest>();
        public int ActiveObjectiveCount;
        public List<RaidRequirementItem> Items = new List<RaidRequirementItem>();
        public List<RaidConflict> Conflicts = new List<RaidConflict>();
        public RaidCostSummary Costs = new RaidCostSummary();
        public int RequiredBringCells;
        public int AvailableCargoCells;
        public int MandatoryTotal;
        public int MandatoryPrepared;
        public int OptionalTotal;
        public int OptionalPrepared;
        public bool IsReadyForRaid;
        public List<string> UnresolvedReasons = new List<string>();
        public List<string> Warnings = new List<string>();
        public int MinEngagementDistance;
        public bool PreferCloseQuarters;
        public bool PreferLongRange;
        public double RouteLengthMeters;
        public int EstimatedMinutes;
    }

    static class RaidRequirements
    {
        static string _cachedDir = "";
        static Dictionary<string, RawQuestMeta> _rawQuests;
        static Dictionary<string, long> _rawPrices;
        static readonly object CacheLock = new object();

        // SPT category template IDs (verified from items.json)
        public const string CatWeapon = "5422acb9af1c889c16000029";
        public const string CatAmmo = "5485a8684bdc2da71d8b4567";
        public const string CatAmmoBox = "543be5cb4bdc2deb348b4568";
        public const string CatMagazine = "5448bc234bdc2d3c308b4569";
        public const string CatMod = "5448fe124bdc2da5018b4567";
        public const string CatKey = "543be5e94bdc2df1348b4568";
        public const string CatKeycard = "5c164d2286f774194c5e69fa";
        public const string CatKeyMech = "5c99f98d86f7745c314214b3";
        public const string CatArmor = "5448e54d4bdc2dcc718b4568";
        public const string CatArmorPlate = "644120aa86ffbe10ee032b6f";
        public const string CatHeadwear = "5a341c4086f77401f2541505";
        public const string CatHeadphones = "5645bcb74bdc2ded0b8b4578";
        public const string CatVest = "5448e5284bdc2dcb718b4567";
        public const string CatBackpack = "5448e53e4bdc2d60728b4567";
        public const string CatMeds = "543be5664bdc2dd4348b4569";
        public const string CatFoodDrink = "543be6674bdc2df1348b4569";
        public const string CatFood = "5448e8d04bdc2ddf718b4569";
        public const string CatDrink = "5448e8d64bdc2dce718b4568";
        public const string CatSpecItem = "5447e0e74bdc2d3c308b4567";
        public const string IdRoubles = "5449016a4bdc2d6f028b456f";
        public const string IdUsd = "5696686a4bdc2da3298b456a";
        public const string IdEur = "569668774bdc2da2298b4568";
        public const string IdParacord = "5c12688486f77426843c7d32";
        public const string IdRedRebel = "5c0126f40db834002a125382";
        public const string IdGreenFlare = "62178c4d4ecf2210376c2271";
        public const string IdYellowFlare = "62178be9d43740036a465475";

        public static Dictionary<string, RawQuestMeta> GetRawQuests(DataStore data, out bool fromRawJson)
        {
            lock (CacheLock)
            {
                if (_rawQuests != null && string.Equals(_cachedDir, data.DataDir, StringComparison.OrdinalIgnoreCase))
                {
                    fromRawJson = true;
                    return _rawQuests;
                }
                string qPath = Path.Combine(data.DataDir, "raw", "quests.json");
                if (File.Exists(qPath))
                {
                    try
                    {
                        _rawQuests = ParseRawQuests(qPath, data);
                        _cachedDir = data.DataDir;
                        string pPath = Path.Combine(data.DataDir, "raw", "prices.json");
                        if (File.Exists(pPath)) _rawPrices = ParseRawPrices(pPath);
                        fromRawJson = true;
                        return _rawQuests;
                    }
                    catch { }
                }
            }
            fromRawJson = false;
            return null;
        }

        static Dictionary<string, long> ParseRawPrices(string path)
        {
            Dictionary<string, long> map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 50000000;
            Dictionary<string, object> dict = js.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (dict == null) return map;
            foreach (KeyValuePair<string, object> kv in dict)
            {
                try
                {
                    long v = Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture);
                    if (v > 0) map[kv.Key] = v;
                }
                catch { }
            }
            return map;
        }

        static Dictionary<string, RawQuestMeta> ParseRawQuests(string path, DataStore data)
        {
            Dictionary<string, RawQuestMeta> result = new Dictionary<string, RawQuestMeta>(StringComparer.OrdinalIgnoreCase);
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 50000000;
            js.RecursionLimit = 200;
            Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (root == null) return result;

            foreach (KeyValuePair<string, object> kv in root)
            {
                Dictionary<string, object> qObj = kv.Value as Dictionary<string, object>;
                if (qObj == null) continue;
                RawQuestMeta meta = new RawQuestMeta();
                meta.QuestId = kv.Key;
                Quest known = data.FindQuest(kv.Key);

                Dictionary<string, object> conds = GetDict(qObj, "conditions");
                if (conds != null)
                {
                    IList<object> start = GetList(conds, "AvailableForStart");
                    if (start != null)
                    {
                        for (int i = 0; i < start.Count; i++)
                        {
                            Dictionary<string, object> sc = start[i] as Dictionary<string, object>;
                            if (sc == null) continue;
                            if (string.Equals(GetStr(sc, "conditionType"), "Quest", StringComparison.OrdinalIgnoreCase))
                            {
                                string target = GetStr(sc, "target");
                                if (target.Length > 0) meta.PrerequisiteQuestIds.Add(target);
                            }
                        }
                    }

                    IList<object> finish = GetList(conds, "AvailableForFinish");
                    if (finish != null)
                    {
                        for (int i = 0; i < finish.Count; i++)
                        {
                            Dictionary<string, object> fc = finish[i] as Dictionary<string, object>;
                            if (fc == null) continue;
                            RawObjectiveCondition oc = ParseFinishCondition(fc, known);
                            if (oc != null) meta.Conditions.Add(oc);
                        }
                    }
                }

                Dictionary<string, object> rewards = GetDict(qObj, "rewards");
                if (rewards != null)
                {
                    IList<object> succ = GetList(rewards, "Success");
                    if (succ != null) ParseRewards(succ, meta.Rewards);
                }

                result[kv.Key] = meta;
            }
            return result;
        }

        static RawObjectiveCondition ParseFinishCondition(Dictionary<string, object> fc, Quest known)
        {
            RawObjectiveCondition oc = new RawObjectiveCondition();
            oc.ObjectiveId = GetStr(fc, "id");
            oc.ConditionType = GetStr(fc, "conditionType");
            oc.Value = Math.Max(1, GetInt(fc, "value", 1));
            oc.OnlyFir = GetBool(fc, "onlyFoundInRaid");
            oc.ZoneId = GetStr(fc, "zoneId");
            oc.PlantTime = GetInt(fc, "plantTime", 0);
            if (known != null)
            {
                for (int i = 0; i < known.Objectives.Count; i++)
                {
                    if (string.Equals(known.Objectives[i].Id, oc.ObjectiveId, StringComparison.OrdinalIgnoreCase))
                    {
                        oc.Text = known.Objectives[i].Text;
                        break;
                    }
                }
            }
            ReadStringList(fc, "target", oc.TargetItems);

            if (string.Equals(oc.ConditionType, "WeaponAssembly", StringComparison.OrdinalIgnoreCase))
            {
                // containsItems are required mods
                List<string> contains = new List<string>();
                ReadStringList(fc, "containsItems", contains);
                for (int i = 0; i < contains.Count; i++)
                    oc.WeaponModsInclusive.Add(new List<string> { contains[i] });
            }

            Dictionary<string, object> counter = GetDict(fc, "counter");
            if (counter != null)
            {
                IList<object> sub = GetList(counter, "conditions");
                if (sub != null)
                {
                    for (int i = 0; i < sub.Count; i++)
                    {
                        Dictionary<string, object> sc = sub[i] as Dictionary<string, object>;
                        if (sc == null) continue;
                        string st = GetStr(sc, "conditionType");
                        if (string.Equals(st, "Kills", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(st, "Shots", StringComparison.OrdinalIgnoreCase))
                        {
                            ReadStringList(sc, "weapon", oc.WeaponIds);
                            ReadStringList(sc, "weaponCaliber", oc.WeaponCalibers);
                            ReadNestedStringList(sc, "weaponModsInclusive", oc.WeaponModsInclusive);
                            ReadNestedStringList(sc, "weaponModsExclusive", oc.WeaponModsExclusive);
                            ReadStringList(sc, "bodyPart", oc.BodyParts);
                            Dictionary<string, object> dist = GetDict(sc, "distance");
                            if (dist != null)
                            {
                                string cmp = GetStr(dist, "compareMethod");
                                int dv = GetInt(dist, "value", 0);
                                if (dv > 0)
                                {
                                    if (cmp == ">=" || cmp == ">") oc.MinDistance = Math.Max(oc.MinDistance, dv);
                                    else if (cmp == "<=" || cmp == "<") oc.MaxDistance = oc.MaxDistance == 0 ? dv : Math.Min(oc.MaxDistance, dv);
                                }
                            }
                            Dictionary<string, object> dt = GetDict(sc, "daytime");
                            if (dt != null)
                            {
                                int fromH = GetInt(dt, "from", 0);
                                int toH = GetInt(dt, "to", 0);
                                if (fromH != toH && (fromH >= 20 || toH <= 7)) oc.NightOnly = true;
                            }
                        }
                        else if (string.Equals(st, "Equipment", StringComparison.OrdinalIgnoreCase))
                        {
                            ReadNestedStringList(sc, "equipmentInclusive", oc.EquipmentInclusive);
                            ReadNestedStringList(sc, "equipmentExclusive", oc.EquipmentExclusive);
                        }
                        else if (string.Equals(st, "ExitName", StringComparison.OrdinalIgnoreCase))
                        {
                            oc.ExitName = GetStr(sc, "exitName");
                        }
                        else if (string.Equals(st, "LaunchFlare", StringComparison.OrdinalIgnoreCase))
                        {
                            oc.HasLaunchFlare = true;
                            oc.FlareZone = GetStr(sc, "target");
                        }
                    }
                }
            }
            return oc;
        }

        static void ParseRewards(IList<object> list, QuestRewardInfo info)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> rw = list[i] as Dictionary<string, object>;
                if (rw == null) continue;
                string type = GetStr(rw, "type");
                if (string.Equals(type, "Experience", StringComparison.OrdinalIgnoreCase))
                {
                    info.Xp += GetInt(rw, "value", 0);
                }
                else if (string.Equals(type, "Item", StringComparison.OrdinalIgnoreCase))
                {
                    int val = Math.Max(1, GetInt(rw, "value", 1));
                    string target = GetStr(rw, "target");
                    if (target.Length == 0)
                    {
                        IList<object> items = GetList(rw, "items");
                        if (items != null && items.Count > 0)
                        {
                            Dictionary<string, object> first = items[0] as Dictionary<string, object>;
                            if (first != null) target = GetStr(first, "_tpl");
                        }
                    }
                    if (target == IdRoubles) info.Rub += val;
                    else if (target == IdUsd) info.Usd += val;
                    else if (target == IdEur) info.Eur += val;
                    else if (target.Length == 24) info.Items.Add(new QuestItem { ItemId = target, Count = val });
                }
            }
        }

        public static bool IsObjectiveDone(State state, Quest quest, QuestObjective obj)
        {
            if (state == null || quest == null) return false;
            if (state.GetQuest(quest.Id) == 2) return true;
            if (obj == null || string.IsNullOrEmpty(obj.Id)) return false;
            return state.GetObjective(quest.Id, obj.Id) >= Math.Max(1, obj.Count);
        }

        public static List<Quest> ResolveSelectedQuests(DataStore data, State state, RaidPrepStore store, string mapKey)
        {
            List<Quest> list = new List<Quest>();
            for (int i = 0; i < data.Quests.Count; i++)
            {
                Quest q = data.Quests[i];
                if (state.GetQuest(q.Id) == 2) continue;
                if (!string.IsNullOrEmpty(mapKey) &&
                    !string.Equals(q.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(q.MapKey, "any", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (store.ExcludedQuests.Contains(q.Id)) continue;
                bool active = state.GetQuest(q.Id) == 1;
                bool explicitlySelected = store.SelectedQuests.Contains(q.Id);
                if ((store.AutoIncludeActiveQuests && active) || explicitlySelected)
                    list.Add(q);
            }
            return list;
        }

        public static RaidAnalysisResult Analyze(
            DataStore data,
            State state,
            RaidPrepStore store,
            FleaPrices fleaPrices,
            string mapKey,
            string extractName,
            List<Quest> overrideQuests,
            double routeLengthMeters)
        {
            RaidAnalysisResult res = new RaidAnalysisResult();
            res.MapKey = mapKey ?? "";
            res.MapTitle = data.MapTitle(res.MapKey);
            res.ExtractName = extractName ?? "";
            res.RouteLengthMeters = routeLengthMeters;
            res.EstimatedMinutes = EstimateDurationMinutes(res.MapKey, routeLengthMeters);

            bool fromRaw;
            Dictionary<string, RawQuestMeta> rawQuests = GetRawQuests(data, out fromRaw);
            if (!fromRaw)
                res.Warnings.Add("Файл data\\raw\\quests.json не найден — используются только базовые данные TSV.");
            if (!data.HasKeyData)
                res.Warnings.Add("Данные о требуемых ключах (quest_keys.tsv) отсутствуют.");

            List<Quest> quests = overrideQuests ?? ResolveSelectedQuests(data, state, store, res.MapKey);
            res.IncludedQuests.AddRange(quests);

            PriceContext priceCtx = BuildPriceContext(data, store, fleaPrices);
            res.Costs.PriceSourceName = priceCtx.SourceName;
            res.Costs.PriceFreshness = priceCtx.Freshness;
            res.Costs.GameModeLabel = store.Mode.ToUpperInvariant();

            Dictionary<string, RaidRequirementItem> merged = new Dictionary<string, RaidRequirementItem>(StringComparer.OrdinalIgnoreCase);

            // Track per-quest constraints for conflict detection
            List<QuestConstraintSummary> questConstraints = new List<QuestConstraintSummary>();

            for (int qi = 0; qi < quests.Count; qi++)
            {
                Quest q = quests[qi];
                RawQuestMeta raw = null;
                if (rawQuests != null) rawQuests.TryGetValue(q.Id, out raw);

                QuestConstraintSummary qcs = new QuestConstraintSummary();
                qcs.Quest = q;

                // Rewards
                if (raw != null)
                {
                    res.Costs.RewardRub += raw.Rewards.Rub;
                    res.Costs.RewardUsd += raw.Rewards.Usd;
                    res.Costs.RewardEur += raw.Rewards.Eur;
                    res.Costs.RewardXp += raw.Rewards.Xp;
                    for (int ri = 0; ri < raw.Rewards.Items.Count; ri++)
                    {
                        QuestItem rItem = raw.Rewards.Items[ri];
                        long up;
                        string src;
                        if (priceCtx.TryGetPrice(rItem.ItemId, out up, out src))
                            res.Costs.RewardItemsValue += up * rItem.Count;
                    }
                }

                // Determine active (uncompleted & unexcluded) objectives
                HashSet<string> activeObjIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> findItemIdsInQuest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int oi = 0; oi < q.Objectives.Count; oi++)
                {
                    QuestObjective obj = q.Objectives[oi];
                    if (IsObjectiveDone(state, q, obj)) continue;
                    if (!string.IsNullOrEmpty(obj.Id) && store.ExcludedObjectives.Contains(q.Id + "." + obj.Id)) continue;
                    res.ActiveObjectiveCount++;
                    if (!string.IsNullOrEmpty(obj.Id)) activeObjIds.Add(obj.Id);
                }

                if (raw != null)
                {
                    for (int ci = 0; ci < raw.Conditions.Count; ci++)
                    {
                        RawObjectiveCondition c = raw.Conditions[ci];
                        if (!string.IsNullOrEmpty(c.ObjectiveId) && q.Objectives.Count > 0 && !activeObjIds.Contains(c.ObjectiveId))
                        {
                            // Objective is completed or excluded!
                            bool existsInQuest = false;
                            for (int oi = 0; oi < q.Objectives.Count; oi++)
                                if (string.Equals(q.Objectives[oi].Id, c.ObjectiveId, StringComparison.OrdinalIgnoreCase))
                                    existsInQuest = true;
                            if (existsInQuest) continue;
                        }
                        if (string.Equals(c.ConditionType, "FindItem", StringComparison.OrdinalIgnoreCase))
                            for (int ti = 0; ti < c.TargetItems.Count; ti++)
                                findItemIdsInQuest.Add(c.TargetItems[ti]);
                    }

                    for (int ci = 0; ci < raw.Conditions.Count; ci++)
                    {
                        RawObjectiveCondition c = raw.Conditions[ci];
                        if (!string.IsNullOrEmpty(c.ObjectiveId) && store.ExcludedObjectives.Contains(q.Id + "." + c.ObjectiveId))
                            continue;
                        if (!string.IsNullOrEmpty(c.ObjectiveId) && state.GetObjective(q.Id, c.ObjectiveId) > 0)
                        {
                            int reqCnt = c.Value;
                            for (int oi = 0; oi < q.Objectives.Count; oi++)
                                if (string.Equals(q.Objectives[oi].Id, c.ObjectiveId, StringComparison.OrdinalIgnoreCase) && q.Objectives[oi].Count > 0)
                                    reqCnt = q.Objectives[oi].Count;
                            if (state.GetObjective(q.Id, c.ObjectiveId) >= Math.Max(1, reqCnt)) continue;
                        }

                        RequirementSource src = new RequirementSource
                        {
                            QuestId = q.Id,
                            QuestName = q.Name,
                            ObjectiveId = c.ObjectiveId,
                            ObjectiveText = c.Text
                        };

                        if (string.Equals(c.ConditionType, "PlaceBeacon", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.ConditionType, "LeaveItemAtLocation", StringComparison.OrdinalIgnoreCase))
                        {
                            for (int ti = 0; ti < c.TargetItems.Count; ti++)
                            {
                                string itemId = c.TargetItems[ti];
                                string note = c.ConditionType == "PlaceBeacon" ? "Установить маяк" : "Закладка в локации";
                                if (c.PlantTime > 0) note += " (" + c.PlantTime + " с)";
                                AddMergedItem(merged, data, store, priceCtx, itemId, ChecklistCategory.QuestItems,
                                    ReqPriority.Mandatory, ReqKind.PlaceOrStash, c.Value, false, true, false, false, false, note, null, src);
                            }
                        }
                        else if (string.Equals(c.ConditionType, "FindItem", StringComparison.OrdinalIgnoreCase))
                        {
                            for (int ti = 0; ti < c.TargetItems.Count; ti++)
                            {
                                string itemId = c.TargetItems[ti];
                                string note = c.OnlyFir ? "Найти в рейде (FIR)" : "Найти предмет в рейде";
                                AddMergedItem(merged, data, store, priceCtx, itemId, ChecklistCategory.QuestItems,
                                    ReqPriority.Optional, ReqKind.FindInRaid, c.Value, false, false, true, false, c.OnlyFir, note, null, src);
                            }
                        }
                        else if (string.Equals(c.ConditionType, "HandoverItem", StringComparison.OrdinalIgnoreCase))
                        {
                            for (int ti = 0; ti < c.TargetItems.Count; ti++)
                            {
                                string itemId = c.TargetItems[ti];
                                bool alsoFind = findItemIdsInQuest.Contains(itemId);
                                if (c.OnlyFir || alsoFind)
                                {
                                    string note = c.OnlyFir ? "Найти в рейде (FIR) и сдать" : "Найти в рейде и сдать";
                                    AddMergedItem(merged, data, store, priceCtx, itemId, ChecklistCategory.QuestItems,
                                        ReqPriority.Optional, ReqKind.FindInRaid, c.Value, false, false, true, true, c.OnlyFir, note, null, src);
                                }
                                else
                                {
                                    AddMergedItem(merged, data, store, priceCtx, itemId, ChecklistCategory.QuestItems,
                                        ReqPriority.Mandatory, ReqKind.HandoverStash, c.Value, false, false, false, true, false,
                                        "Передать торговцу (можно купить/из схрона)", null, src);
                                }
                            }
                        }
                        else if (string.Equals(c.ConditionType, "CounterCreator", StringComparison.OrdinalIgnoreCase))
                        {
                            if (c.MinDistance > 0)
                            {
                                res.MinEngagementDistance = Math.Max(res.MinEngagementDistance, c.MinDistance);
                                if (c.MinDistance >= 60) res.PreferLongRange = true;
                            }
                            if (c.MaxDistance > 0 && c.MaxDistance <= 35) res.PreferCloseQuarters = true;

                            if (c.WeaponIds.Count > 0)
                            {
                                qcs.RequiredWeaponSets.Add(new HashSet<string>(c.WeaponIds, StringComparer.OrdinalIgnoreCase));
                                string chosen = PickBestFromList(c.WeaponIds, store, priceCtx);
                                List<string> alts = DescribeAlternatives(data, c.WeaponIds, chosen);
                                AddMergedItem(merged, data, store, priceCtx, chosen, ChecklistCategory.WeaponsAmmo,
                                    ReqPriority.Mandatory, ReqKind.RequiredWeapon, 1, true, true, false, false, false,
                                    "Требуемое оружие для цели" + (c.MinDistance > 0 ? " (дист. ≥ " + c.MinDistance + " м)" : ""), alts, src);
                            }
                            for (int mi = 0; mi < c.WeaponModsInclusive.Count; mi++)
                            {
                                List<string> grp = c.WeaponModsInclusive[mi];
                                if (grp.Count == 0) continue;
                                // If group has multiple items (e.g. Hybrid 46 + PM II scope), all are required in that option
                                for (int k = 0; k < grp.Count; k++)
                                {
                                    AddMergedItem(merged, data, store, priceCtx, grp[k], ChecklistCategory.WeaponsAmmo,
                                        ReqPriority.Mandatory, ReqKind.RequiredMod, 1, true, true, false, false, false,
                                        "Требуемый модуль на оружие", null, src);
                                }
                            }
                            if (c.EquipmentInclusive.Count > 0)
                            {
                                List<string> bestOption = PickBestGroup(c.EquipmentInclusive, store, priceCtx);
                                qcs.RequiredEquipmentGroups.Add(c.EquipmentInclusive);
                                List<string> altNames = new List<string>();
                                if (c.EquipmentInclusive.Count > 1)
                                {
                                    for (int opt = 0; opt < c.EquipmentInclusive.Count && altNames.Count < 4; opt++)
                                    {
                                        if (c.EquipmentInclusive[opt] == bestOption) continue;
                                        altNames.Add(JoinItemNames(data, c.EquipmentInclusive[opt]));
                                    }
                                }
                                for (int k = 0; k < bestOption.Count; k++)
                                {
                                    AddMergedItem(merged, data, store, priceCtx, bestOption[k], ChecklistCategory.ArmorGear,
                                        ReqPriority.Mandatory, ReqKind.RequiredEquipment, 1, true, true, false, false, false,
                                        "Обязательное снаряжение по квесту", altNames, src);
                                }
                            }
                            for (int exi = 0; exi < c.EquipmentExclusive.Count; exi++)
                            {
                                List<string> grp = c.EquipmentExclusive[exi];
                                for (int k = 0; k < grp.Count; k++)
                                    qcs.ForbiddenEquipmentIds.Add(grp[k]);
                            }
                            if (c.HasLaunchFlare)
                            {
                                string flareId = DetectFlareFromText(c.Text);
                                if (!string.IsNullOrEmpty(flareId))
                                {
                                    AddMergedItem(merged, data, store, priceCtx, flareId, ChecklistCategory.QuestItems,
                                        ReqPriority.Mandatory, ReqKind.PlaceOrStash, 1, false, true, false, false, false,
                                        "Запуск ракетницы по заданию", null, src);
                                }
                                else
                                {
                                    AddConditionOnlyItem(merged, "flare:" + q.Id + ":" + c.ObjectiveId,
                                        "Сигнальный патрон (уточните цвет)", ChecklistCategory.QuestItems,
                                        ReqPriority.Mandatory, ReqKind.PlaceOrStash, "Взять сигнальную ракетницу по условию цели", src);
                                }
                            }
                            if (!string.IsNullOrEmpty(c.ExitName))
                            {
                                qcs.RequiredExitName = c.ExitName;
                            }
                        }
                    }
                }
                else
                {
                    // Fallback from quests.tsv
                    for (int ki = 0; ki < q.Items.Count; ki++)
                    {
                        QuestItem qItem = q.Items[ki];
                        AddMergedItem(merged, data, store, priceCtx, qItem.ItemId, ChecklistCategory.QuestItems,
                            ReqPriority.Mandatory, ReqKind.HandoverStash, qItem.Count, false, false, false, true, false,
                            "Требуется по заданию", null, new RequirementSource { QuestId = q.Id, QuestName = q.Name });
                    }
                }

                // Keys for this quest (per active objective, or quest-level fallback)
                AddKeysForQuest(data, state, store, priceCtx, q, activeObjIds, res.MapKey, merged);

                questConstraints.Add(qcs);
            }

            // Extraction requirements
            MapPoint selectedExtract = null;
            if (!string.IsNullOrEmpty(res.ExtractName))
            {
                for (int i = 0; i < data.Maps.Extracts.Count; i++)
                {
                    MapPoint mp = data.Maps.Extracts[i];
                    if (string.Equals(mp.MapKey, res.MapKey, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(mp.Name, res.ExtractName, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedExtract = mp;
                        break;
                    }
                }
            }
            if (selectedExtract != null)
            {
                res.ExtractRequirement = selectedExtract.Requirement ?? "";
                AddExtractRequirements(data, store, priceCtx, selectedExtract, merged);
            }

            // Apply preset & contextual loadout recommendations (meds, food, armor, rig, backpack, weapon/ammo)
            List<RaidRequirementItem> recommended = RaidPresets.GenerateRecommendations(
                data, store, priceCtx, res, questConstraints, merged);
            for (int i = 0; i < recommended.Count; i++)
            {
                RaidRequirementItem rec = recommended[i];
                if (!merged.ContainsKey(rec.Key))
                    merged[rec.Key] = rec;
            }

            // Detect conflicts
            DetectConflicts(data, store, res, questConstraints, selectedExtract, merged);

            // Finalize list, inventory ownership, costs, capacity, readiness
            foreach (RaidRequirementItem item in merged.Values)
            {
                if (!string.IsNullOrEmpty(item.ItemId))
                {
                    item.OwnedCount = store.GetOwned(item.ItemId);
                    item.ToBuyCount = Math.Max(0, item.Quantity - item.OwnedCount);
                    ItemProps ip;
                    if (data.ItemProps.TryGetValue(item.ItemId, out ip))
                    {
                        item.CellsPerUnit = Math.Max(1, ip.Width * ip.Height);
                        item.MaxUses = ip.MaxUsage;
                        item.RemainingUses = ip.MaxUsage > 0 ? store.GetKeyUses(item.ItemId, ip.MaxUsage) : 0;
                    }
                }
                else
                {
                    item.ToBuyCount = item.Quantity;
                }
                res.Items.Add(item);
            }

            res.Items.Sort(delegate(RaidRequirementItem a, RaidRequirementItem b)
            {
                int c = ((int)a.Category).CompareTo((int)b.Category);
                if (c != 0) return c;
                c = ((int)a.Priority).CompareTo((int)b.Priority);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            ComputeCostsAndReadiness(data, store, res);
            return res;
        }

        static void AddKeysForQuest(
            DataStore data, State state, RaidPrepStore store, PriceContext priceCtx,
            Quest q, HashSet<string> activeObjIds, string mapKey,
            Dictionary<string, RaidRequirementItem> merged)
        {
            if (!data.HasKeyData) return;

            // Collect objective-level keys first
            Dictionary<string, Dictionary<int, List<QuestKeyEntry>>> byObj =
                new Dictionary<string, Dictionary<int, List<QuestKeyEntry>>>(StringComparer.OrdinalIgnoreCase);
            bool hasObjLevel = false;

            for (int i = 0; i < data.QuestKeys.Count; i++)
            {
                QuestKeyEntry k = data.QuestKeys[i];
                if (!string.Equals(k.QuestId, q.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(mapKey) && !string.IsNullOrEmpty(k.MapKey) &&
                    !string.Equals(k.MapKey, mapKey, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrEmpty(k.ObjectiveId))
                {
                    if (q.Objectives.Count > 0 && !activeObjIds.Contains(k.ObjectiveId)) continue;
                    hasObjLevel = true;
                }
                else if (hasObjLevel) continue;

                string objBucket = string.IsNullOrEmpty(k.ObjectiveId) ? "_quest_" : k.ObjectiveId;
                Dictionary<int, List<QuestKeyEntry>> alts;
                if (!byObj.TryGetValue(objBucket, out alts))
                {
                    alts = new Dictionary<int, List<QuestKeyEntry>>();
                    byObj[objBucket] = alts;
                }
                List<QuestKeyEntry> grp;
                if (!alts.TryGetValue(k.AltGroup, out grp))
                {
                    grp = new List<QuestKeyEntry>();
                    alts[k.AltGroup] = grp;
                }
                grp.Add(k);
            }

            foreach (KeyValuePair<string, Dictionary<int, List<QuestKeyEntry>>> kv in byObj)
            {
                if (kv.Key == "_quest_" && hasObjLevel) continue;
                // Choose best altGroup (prefer all owned, else cheapest total)
                List<QuestKeyEntry> chosenGroup = null;
                bool chosenOwned = false;
                long chosenPrice = long.MaxValue;
                foreach (List<QuestKeyEntry> grp in kv.Value.Values)
                {
                    bool allOwned = true;
                    long sum = 0;
                    for (int i = 0; i < grp.Count; i++)
                    {
                        if (store.GetOwned(grp[i].KeyItemId) <= 0) allOwned = false;
                        long p; string s;
                        if (priceCtx.TryGetPrice(grp[i].KeyItemId, out p, out s)) sum += p;
                    }
                    if (chosenGroup == null || (allOwned && !chosenOwned) || (allOwned == chosenOwned && sum < chosenPrice))
                    {
                        chosenGroup = grp;
                        chosenOwned = allOwned;
                        chosenPrice = sum;
                    }
                }
                if (chosenGroup == null) continue;

                List<string> altNames = new List<string>();
                if (kv.Value.Count > 1)
                {
                    foreach (List<QuestKeyEntry> grp in kv.Value.Values)
                    {
                        if (grp == chosenGroup) continue;
                        List<string> names = new List<string>();
                        for (int i = 0; i < grp.Count; i++)
                        {
                            Item ki = data.FindItem(grp[i].KeyItemId);
                            names.Add(ki != null ? ki.Name : grp[i].KeyItemId);
                        }
                        altNames.Add(string.Join(" + ", names.ToArray()));
                    }
                }

                string objText = "";
                for (int oi = 0; oi < q.Objectives.Count; oi++)
                    if (string.Equals(q.Objectives[oi].Id, kv.Key, StringComparison.OrdinalIgnoreCase))
                    { objText = q.Objectives[oi].Text; break; }

                RequirementSource src = new RequirementSource
                {
                    QuestId = q.Id,
                    QuestName = q.Name,
                    ObjectiveId = kv.Key == "_quest_" ? "" : kv.Key,
                    ObjectiveText = objText
                };

                for (int i = 0; i < chosenGroup.Count; i++)
                {
                    AddMergedItem(merged, data, store, priceCtx, chosenGroup[i].KeyItemId, ChecklistCategory.Keys,
                        ReqPriority.Mandatory, ReqKind.Key, 1, true, true, false, false, false,
                        "Ключ для доступа к цели", altNames, src);
                }
            }
        }

        static void AddExtractRequirements(
            DataStore data, RaidPrepStore store, PriceContext priceCtx,
            MapPoint extract, Dictionary<string, RaidRequirementItem> merged)
        {
            RequirementSource src = new RequirementSource
            {
                QuestId = "extract",
                QuestName = "Выход: " + extract.Name,
                ObjectiveText = extract.Requirement
            };
            string req = extract.Requirement ?? "";
            string nameLower = (extract.Name ?? "").ToLowerInvariant();

            // Money (e.g. "Нужно 20 000 ₽")
            Match m = Regex.Match(req, @"(\d[\d\s]*)\s*\u20BD");
            if (m.Success)
            {
                string digits = Regex.Replace(m.Groups[1].Value, @"\s+", "");
                int amount;
                if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out amount) && amount > 0)
                {
                    AddMergedItem(merged, data, store, priceCtx, IdRoubles, ChecklistCategory.Extraction,
                        ReqPriority.Mandatory, ReqKind.ExtractionItem, amount, false, true, false, false, false,
                        "Оплата платного выхода «" + extract.Name + "»", null, src);
                }
            }
            if (nameLower.IndexOf("фальшфейер", StringComparison.Ordinal) >= 0)
            {
                AddMergedItem(merged, data, store, priceCtx, IdGreenFlare, ChecklistCategory.Extraction,
                    ReqPriority.Mandatory, ReqKind.ExtractionItem, 1, false, true, false, false, false,
                    "Зелёный сигнальный патрон для выхода «" + extract.Name + "»", null, src);
            }
            if (nameLower.IndexOf("скалолаз", StringComparison.Ordinal) >= 0)
            {
                AddMergedItem(merged, data, store, priceCtx, IdRedRebel, ChecklistCategory.Extraction,
                    ReqPriority.Mandatory, ReqKind.ExtractionItem, 1, true, true, false, false, false,
                    "Ледоруб для выхода «" + extract.Name + "»", null, src);
                AddMergedItem(merged, data, store, priceCtx, IdParacord, ChecklistCategory.Extraction,
                    ReqPriority.Mandatory, ReqKind.ExtractionItem, 1, true, true, false, false, false,
                    "Паракорд (многоразовый) для выхода «" + extract.Name + "»", null, src);
            }
            if (req.Length > 0 && !m.Success)
            {
                AddConditionOnlyItem(merged, "extract:" + extract.Name, req, ChecklistCategory.Extraction,
                    ReqPriority.Mandatory, ReqKind.ExtractionItem, "Условие выхода «" + extract.Name + "»", src);
            }
        }

        static void DetectConflicts(
            DataStore data, RaidPrepStore store, RaidAnalysisResult res,
            List<QuestConstraintSummary> constraints, MapPoint extract,
            Dictionary<string, RaidRequirementItem> merged)
        {
            // 1. Conflicting required weapon sets across quests
            for (int i = 0; i < constraints.Count; i++)
            {
                for (int j = i + 1; j < constraints.Count; j++)
                {
                    QuestConstraintSummary a = constraints[i];
                    QuestConstraintSummary b = constraints[j];
                    for (int wa = 0; wa < a.RequiredWeaponSets.Count; wa++)
                    {
                        for (int wb = 0; wb < b.RequiredWeaponSets.Count; wb++)
                        {
                            HashSet<string> setA = a.RequiredWeaponSets[wa];
                            HashSet<string> setB = b.RequiredWeaponSets[wb];
                            if (!Overlaps(setA, setB))
                            {
                                RaidConflict c = new RaidConflict();
                                c.Title = "Разное требуемое оружие";
                                c.Explanation = "«" + a.Quest.Name + "» и «" + b.Quest.Name + "» требуют разные виды оружия. " +
                                    "Можно взять два ствола на спину и грудь (увеличенный вес) либо разделить на 2 рейда.";
                                c.IsHard = false;
                                c.CanResolveInRaid = true;
                                c.QuestIds.Add(a.Quest.Id);
                                c.QuestIds.Add(b.Quest.Id);
                                c.SuggestedAction = "Разделить по рейдам или взять оба вида оружия";
                                res.Conflicts.Add(c);
                            }
                        }
                    }
                }
            }

            // 2. Equipment inclusive vs exclusive (e.g. "requires armor/helmet" vs "no armor allowed")
            for (int i = 0; i < constraints.Count; i++)
            {
                QuestConstraintSummary a = constraints[i];
                if (a.RequiredEquipmentGroups.Count == 0) continue;
                for (int j = 0; j < constraints.Count; j++)
                {
                    if (i == j) continue;
                    QuestConstraintSummary b = constraints[j];
                    if (b.ForbiddenEquipmentIds.Count == 0) continue;

                    // Check if every alternative group in a.RequiredEquipmentGroups contains an item forbidden by b
                    for (int g = 0; g < a.RequiredEquipmentGroups.Count; g++)
                    {
                        List<List<string>> options = a.RequiredEquipmentGroups[g];
                        bool allOptionsForbidden = options.Count > 0;
                        for (int opt = 0; opt < options.Count; opt++)
                        {
                            bool optHasForbidden = false;
                            for (int k = 0; k < options[opt].Count; k++)
                                if (b.ForbiddenEquipmentIds.Contains(options[opt][k])) { optHasForbidden = true; break; }
                            if (!optHasForbidden) { allOptionsForbidden = false; break; }
                        }
                        if (allOptionsForbidden)
                        {
                            RaidConflict c = new RaidConflict();
                            c.Title = "Конфликт экипировки между квестами";
                            c.Explanation = "«" + a.Quest.Name + "» требует экипировку, которую запрещает «" + b.Quest.Name + "». " +
                                "Можно снять снаряжение в рейде перед выполнением второй цели, но безопаснее разделить на отдельные рейды.";
                            c.IsHard = false;
                            c.CanResolveInRaid = true;
                            c.QuestIds.Add(a.Quest.Id);
                            c.QuestIds.Add(b.Quest.Id);
                            c.SuggestedAction = "Снять запрещённую броню в рейде или разделить квесты";
                            res.Conflicts.Add(c);
                        }
                    }
                }
            }

            // 2b. Recommended/equipped armor vs ForbiddenEquipmentIds
            HashSet<string> allForbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Quest> forbidQuests = new List<Quest>();
            for (int i = 0; i < constraints.Count; i++)
            {
                if (constraints[i].ForbiddenEquipmentIds.Count > 0)
                {
                    foreach (string fid in constraints[i].ForbiddenEquipmentIds) allForbidden.Add(fid);
                    forbidQuests.Add(constraints[i].Quest);
                }
            }
            if (allForbidden.Count > 0)
            {
                foreach (RaidRequirementItem item in merged.Values)
                {
                    if (!string.IsNullOrEmpty(item.ItemId) && allForbidden.Contains(item.ItemId))
                    {
                        if (item.Kind == ReqKind.RecommendedLoadout)
                        {
                            item.Priority = ReqPriority.Incompatible;
                            item.Note = "Запрещено заданием «" + forbidQuests[0].Name + "» — не надевайте или снимите в рейде";
                        }
                        RaidConflict c = new RaidConflict();
                        c.Title = "Экипировка запрещена заданием";
                        c.Explanation = "«" + item.Name + "» конфликтует с условием задания «" + forbidQuests[0].Name + "» (требуется отсутствие данного типа брони/шлема).";
                        c.IsHard = item.Priority == ReqPriority.Mandatory;
                        c.CanResolveInRaid = true;
                        c.QuestIds.Add(forbidQuests[0].Id);
                        c.SuggestedAction = "Убрать предмет из сборки или снять перед целью";
                        res.Conflicts.Add(c);
                    }
                }
            }

            // 3. Extraction vs backpack / gear compatibility
            if (extract != null)
            {
                string exName = (extract.Name ?? "").ToLowerInvariant();
                if (exName.IndexOf("колодец канализации", StringComparison.Ordinal) >= 0)
                {
                    bool hasBackpack = false;
                    foreach (RaidRequirementItem item in merged.Values)
                    {
                        if (!string.IsNullOrEmpty(item.ItemId) && data.IsInCategory(item.ItemId, CatBackpack) &&
                            item.Priority != ReqPriority.Incompatible)
                        {
                            hasBackpack = true;
                            break;
                        }
                    }
                    if (hasBackpack)
                    {
                        RaidConflict c = new RaidConflict();
                        c.Title = "Выход несовместим с рюкзаком";
                        c.Explanation = "Выход «" + extract.Name + "» недоступен с рюкзаком. Выберите другой выход или сбросьте рюкзак перед выходом.";
                        c.IsHard = false;
                        c.CanResolveInRaid = true;
                        c.SuggestedAction = "Выйти без рюкзака или сменить выход";
                        res.Conflicts.Add(c);
                    }
                }
            }

            // 4. Inventory capacity check (cells of non-worn bring-in-raid items vs backpack+rig cells)
            int needCells = 0;
            int capCells = 4; // PMC pockets = 4 slots (always available)
            foreach (RaidRequirementItem item in merged.Values)
            {
                if (item.Priority == ReqPriority.Incompatible) continue;
                if (!string.IsNullOrEmpty(item.ItemId))
                {
                    ItemProps ip;
                    if (data.ItemProps.TryGetValue(item.ItemId, out ip))
                    {
                        if (data.IsInCategory(item.ItemId, CatBackpack) || data.IsInCategory(item.ItemId, CatVest))
                            capCells += ip.GridCells;
                        else if (item.IsBringInRaid &&
                            !data.IsInCategory(item.ItemId, CatWeapon) &&
                            !data.IsInCategory(item.ItemId, CatArmor) &&
                            !data.IsInCategory(item.ItemId, CatHeadwear) &&
                            !data.IsInCategory(item.ItemId, CatHeadphones) &&
                            item.Kind != ReqKind.RequiredMod &&
                            item.ItemId != IdRoubles)
                        {
                            int cells = Math.Max(1, ip.Width * ip.Height);
                            int units = item.Quantity;
                            if (data.IsInCategory(item.ItemId, CatAmmo)) units = Math.Max(1, (item.Quantity + 59) / 60);
                            needCells += cells * units;
                        }
                    }
                }
            }
            res.RequiredBringCells = needCells;
            res.AvailableCargoCells = capCells;
            if (needCells > capCells)
            {
                RaidConflict c = new RaidConflict();
                c.Title = "Недостаточно места в рюкзаке и разгрузке";
                c.Explanation = "Обязательные и рекомендованные предметы занимают примерно " + needCells +
                    " ячеек, а доступно только " + capCells + " (карманы + выбранные разгрузка и рюкзак).";
                c.IsHard = true;
                c.CanResolveInRaid = false;
                c.SuggestedAction = "Выберите более вместительный рюкзак или исключите часть целей";
                res.Conflicts.Add(c);
            }
        }

        static void ComputeCostsAndReadiness(DataStore data, RaidPrepStore store, RaidAnalysisResult res)
        {
            for (int i = 0; i < res.Items.Count; i++)
            {
                RaidRequirementItem it = res.Items[i];
                if (it.Priority == ReqPriority.Incompatible) continue;

                // Costs
                if (!string.IsNullOrEmpty(it.ItemId))
                {
                    if (!it.HasPrice)
                    {
                        res.Costs.MissingPriceCount++;
                        if (res.Costs.MissingPriceNames.Count < 8) res.Costs.MissingPriceNames.Add(it.Name);
                    }
                    else
                    {
                        long totalLine = it.UnitPrice * it.Quantity;
                        long ownedVal = it.UnitPrice * Math.Min(it.Quantity, it.OwnedCount);
                        long buyVal = it.UnitPrice * it.ToBuyCount;
                        res.Costs.TotalLoadoutValue += totalLine;
                        res.Costs.OwnedValue += ownedVal;
                        res.Costs.ToBuyCost += buyVal;
                        if (it.IsReusable) res.Costs.ReusableCost += totalLine;
                        else res.Costs.ConsumableCost += totalLine;

                        if (it.Category == ChecklistCategory.Keys) res.Costs.KeysCost += totalLine;
                        else if (it.Category == ChecklistCategory.Medical) res.Costs.MedicalCost += totalLine;
                        else if (it.Category == ChecklistCategory.FoodWater) res.Costs.FoodCost += totalLine;
                        else if (it.Category == ChecklistCategory.QuestItems) res.Costs.QuestConsumablesCost += totalLine;
                        else if (it.Category == ChecklistCategory.Extraction) res.Costs.ExtractionCost += totalLine;
                        else if (it.Category == ChecklistCategory.WeaponsAmmo && data.IsInCategory(it.ItemId, CatAmmo))
                            res.Costs.AmmoCost += totalLine;
                        else res.Costs.EquipmentCost += totalLine;

                        // Keys usually go into secure container; replacement cost after death excludes keys and stash-only handover items
                        if (it.Category != ChecklistCategory.Keys && it.IsBringInRaid)
                            res.Costs.ReplacementAfterDeathCost += totalLine;
                    }
                }

                // Readiness
                bool prepared = store.PreparedKeys.Contains(it.PreparedKey);
                if (it.Priority == ReqPriority.Mandatory)
                {
                    res.MandatoryTotal++;
                    if (prepared) res.MandatoryPrepared++;
                    else res.UnresolvedReasons.Add("Не подготовлено: " + it.Name + " ×" + it.Quantity);
                }
                else
                {
                    res.OptionalTotal++;
                    if (prepared) res.OptionalPrepared++;
                }
            }

            bool hasHardConflict = false;
            for (int i = 0; i < res.Conflicts.Count; i++)
                if (res.Conflicts[i].IsHard) { hasHardConflict = true; res.UnresolvedReasons.Add("Конфликт: " + res.Conflicts[i].Title); }

            if (store.MaxBudget > 0 && res.Costs.ToBuyCost > store.MaxBudget)
                res.UnresolvedReasons.Add("Превышен бюджет: покупка " + Ui.Money(res.Costs.ToBuyCost) + " > лимита " + Ui.Money(store.MaxBudget));

            res.IsReadyForRaid = res.IncludedQuests.Count > 0 && !hasHardConflict && res.MandatoryPrepared == res.MandatoryTotal;
            if (res.IncludedQuests.Count == 0 && res.MandatoryTotal == 0)
                res.UnresolvedReasons.Add("Выберите локацию и хотя бы одно задание для подготовки");
        }

        public static void AddMergedItem(
            Dictionary<string, RaidRequirementItem> merged,
            DataStore data, RaidPrepStore store, PriceContext priceCtx,
            string itemId, ChecklistCategory cat, ReqPriority prio, ReqKind kind,
            int qty, bool reusable, bool bring, bool findInRaid, bool handover, bool onlyFir,
            string note, List<string> alternatives, RequirementSource src)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            Item info = data.FindItem(itemId);
            string mergeKey = itemId + ":" + (int)cat + ":" + (reusable ? "R" : "C");

            RaidRequirementItem existing;
            if (merged.TryGetValue(mergeKey, out existing))
            {
                if (reusable) existing.Quantity = Math.Max(existing.Quantity, Math.Max(1, qty));
                else existing.Quantity += Math.Max(1, qty);
                if ((int)prio < (int)existing.Priority) existing.Priority = prio;
                if (bring) existing.IsBringInRaid = true;
                if (findInRaid) existing.IsFindInRaid = true;
                if (handover) existing.IsHandover = true;
                if (onlyFir) existing.OnlyFir = true;
                if (src != null && !HasSource(existing.Sources, src)) existing.Sources.Add(src);
                return;
            }

            RaidRequirementItem item = new RaidRequirementItem();
            item.Key = mergeKey;
            item.ItemId = itemId;
            item.Name = info != null ? info.Name : itemId;
            item.ShortName = info != null ? info.Short : "";
            item.Category = cat;
            item.Priority = prio;
            item.Kind = kind;
            item.Quantity = Math.Max(1, qty);
            item.IsReusable = reusable;
            item.IsBringInRaid = bring;
            item.IsFindInRaid = findInRaid;
            item.IsHandover = handover;
            item.OnlyFir = onlyFir;
            item.Note = note ?? "";
            if (alternatives != null) item.Alternatives.AddRange(alternatives);
            if (src != null) item.Sources.Add(src);

            long price; string pSrc;
            if (priceCtx.TryGetPrice(itemId, out price, out pSrc))
            {
                item.HasPrice = true;
                item.UnitPrice = price;
                item.PriceSource = pSrc;
            }
            merged[mergeKey] = item;
        }

        static void AddConditionOnlyItem(
            Dictionary<string, RaidRequirementItem> merged, string key, string name,
            ChecklistCategory cat, ReqPriority prio, ReqKind kind, string note, RequirementSource src)
        {
            RaidRequirementItem existing;
            if (merged.TryGetValue(key, out existing))
            {
                if (src != null && !HasSource(existing.Sources, src)) existing.Sources.Add(src);
                return;
            }
            RaidRequirementItem item = new RaidRequirementItem();
            item.Key = key;
            item.Name = name;
            item.Category = cat;
            item.Priority = prio;
            item.Kind = kind;
            item.Quantity = 1;
            item.IsBringInRaid = true;
            item.Note = note;
            if (src != null) item.Sources.Add(src);
            merged[key] = item;
        }

        static bool HasSource(List<RequirementSource> list, RequirementSource src)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].QuestId, src.QuestId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(list[i].ObjectiveId, src.ObjectiveId, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static PriceContext BuildPriceContext(DataStore data, RaidPrepStore store, FleaPrices flea)
        {
            PriceContext ctx = new PriceContext();
            ctx.Data = data;
            ctx.RawPrices = _rawPrices;
            ctx.Flea = flea;
            if (flea != null && flea.Items.Count > 0 && store.Mode != "spt")
            {
                ctx.SourceName = store.Mode == "pve" ? "Барахолка PvE (tarkov.dev)" : "Барахолка PvP (tarkov.dev)";
                ctx.Freshness = flea.FetchedUtc != DateTime.MinValue ? flea.FetchedUtc.ToLocalTime().ToString("dd.MM HH:mm") : "кеш";
            }
            else
            {
                ctx.SourceName = "Базовая цена SPT";
                string built;
                ctx.Freshness = data.Meta.TryGetValue("built", out built) ? built : "локальная база";
            }
            return ctx;
        }

        static int EstimateDurationMinutes(string mapKey, double routeLengthMeters)
        {
            int baseMin = 25;
            if (string.Equals(mapKey, "factory", StringComparison.OrdinalIgnoreCase)) baseMin = 12;
            else if (string.Equals(mapKey, "ground-zero", StringComparison.OrdinalIgnoreCase)) baseMin = 20;
            else if (string.Equals(mapKey, "shoreline", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(mapKey, "woods", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(mapKey, "streets-of-tarkov", StringComparison.OrdinalIgnoreCase)) baseMin = 35;
            if (routeLengthMeters > 100) baseMin = Math.Max(baseMin, Math.Min(45, (int)Math.Round(12 + routeLengthMeters / 55.0)));
            return baseMin;
        }

        static string PickBestFromList(List<string> ids, RaidPrepStore store, PriceContext ctx)
        {
            string best = ids[0];
            bool bestOwned = store.GetOwned(best) > 0;
            long bestPrice = long.MaxValue;
            long p0; string s0;
            if (ctx.TryGetPrice(best, out p0, out s0)) bestPrice = p0;
            for (int i = 1; i < ids.Count; i++)
            {
                string cand = ids[i];
                bool owned = store.GetOwned(cand) > 0;
                long p = long.MaxValue; string s;
                if (ctx.TryGetPrice(cand, out p, out s)) { }
                if ((owned && !bestOwned) || (owned == bestOwned && p < bestPrice))
                {
                    best = cand; bestOwned = owned; bestPrice = p;
                }
            }
            return best;
        }

        static List<string> PickBestGroup(List<List<string>> groups, RaidPrepStore store, PriceContext ctx)
        {
            List<string> best = groups[0];
            bool bestOwned = true;
            long bestCost = 0;
            for (int k = 0; k < best.Count; k++)
            {
                if (store.GetOwned(best[k]) <= 0) bestOwned = false;
                long p; string s;
                if (ctx.TryGetPrice(best[k], out p, out s)) bestCost += p;
            }
            for (int i = 1; i < groups.Count; i++)
            {
                List<string> g = groups[i];
                bool owned = true;
                long cost = 0;
                for (int k = 0; k < g.Count; k++)
                {
                    if (store.GetOwned(g[k]) <= 0) owned = false;
                    long p; string s;
                    if (ctx.TryGetPrice(g[k], out p, out s)) cost += p;
                }
                if ((owned && !bestOwned) || (owned == bestOwned && cost < bestCost))
                {
                    best = g; bestOwned = owned; bestCost = cost;
                }
            }
            return best;
        }

        static List<string> DescribeAlternatives(DataStore data, List<string> ids, string chosen)
        {
            List<string> alts = new List<string>();
            for (int i = 0; i < ids.Count && alts.Count < 4; i++)
            {
                if (string.Equals(ids[i], chosen, StringComparison.OrdinalIgnoreCase)) continue;
                Item it = data.FindItem(ids[i]);
                alts.Add(it != null ? it.Name : ids[i]);
            }
            return alts;
        }

        static string JoinItemNames(DataStore data, List<string> ids)
        {
            List<string> names = new List<string>();
            for (int i = 0; i < ids.Count; i++)
            {
                Item it = data.FindItem(ids[i]);
                names.Add(it != null ? it.Name : ids[i]);
            }
            return string.Join(" + ", names.ToArray());
        }

        static string DetectFlareFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = text.ToLowerInvariant();
            if (t.IndexOf("жёлт", StringComparison.Ordinal) >= 0 || t.IndexOf("желт", StringComparison.Ordinal) >= 0)
                return IdYellowFlare;
            if (t.IndexOf("зелён", StringComparison.Ordinal) >= 0 || t.IndexOf("зелен", StringComparison.Ordinal) >= 0)
                return IdGreenFlare;
            return "";
        }

        static bool Overlaps(HashSet<string> a, HashSet<string> b)
        {
            foreach (string x in a) if (b.Contains(x)) return true;
            return false;
        }

        public static string CategoryTitle(ChecklistCategory c)
        {
            switch (c)
            {
                case ChecklistCategory.QuestItems: return "Квестовые предметы";
                case ChecklistCategory.Keys: return "Ключи и ключ-карты";
                case ChecklistCategory.WeaponsAmmo: return "Оружие и боеприпасы";
                case ChecklistCategory.ArmorGear: return "Броня и снаряжение";
                case ChecklistCategory.Medical: return "Медицина";
                case ChecklistCategory.FoodWater: return "Еда и вода";
                case ChecklistCategory.Extraction: return "Условия выхода";
                default: return "Доп. снаряжение";
            }
        }

        public static string CategoryGlyph(ChecklistCategory c)
        {
            switch (c)
            {
                case ChecklistCategory.QuestItems: return "★";
                case ChecklistCategory.Keys: return "⚷";
                case ChecklistCategory.WeaponsAmmo: return "⌖";
                case ChecklistCategory.ArmorGear: return "⛨";
                case ChecklistCategory.Medical: return "✚";
                case ChecklistCategory.FoodWater: return "◈";
                case ChecklistCategory.Extraction: return "⇥";
                default: return "•";
            }
        }

        // JSON helpers
        static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
        }
        static IList<object> GetList(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v as IList<object> : null;
        }
        static string GetStr(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        }
        static int GetInt(Dictionary<string, object> d, string k, int fb)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return fb;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fb; }
        }
        static bool GetBool(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return false;
            try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); }
            catch { return false; }
        }
        static void ReadStringList(Dictionary<string, object> d, string k, List<string> target)
        {
            IList<object> list = GetList(d, k);
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                string s = list[i] as string;
                if (!string.IsNullOrEmpty(s)) target.Add(s);
            }
        }
        static void ReadNestedStringList(Dictionary<string, object> d, string k, List<List<string>> target)
        {
            IList<object> outer = GetList(d, k);
            if (outer == null) return;
            for (int i = 0; i < outer.Count; i++)
            {
                IList<object> inner = outer[i] as IList<object>;
                if (inner == null) continue;
                List<string> grp = new List<string>();
                for (int j = 0; j < inner.Count; j++)
                {
                    string s = inner[j] as string;
                    if (!string.IsNullOrEmpty(s)) grp.Add(s);
                }
                if (grp.Count > 0) target.Add(grp);
            }
        }
    }

    sealed class QuestConstraintSummary
    {
        public Quest Quest;
        public List<HashSet<string>> RequiredWeaponSets = new List<HashSet<string>>();
        public List<List<List<string>>> RequiredEquipmentGroups = new List<List<List<string>>>();
        public HashSet<string> ForbiddenEquipmentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string RequiredExitName = "";
    }

    sealed class PriceContext
    {
        public DataStore Data;
        public FleaPrices Flea;
        public Dictionary<string, long> RawPrices;
        public string SourceName = "Базовая цена SPT";
        public string Freshness = "";

        public bool TryGetPrice(string itemId, out long price, out string source)
        {
            price = 0;
            source = "";
            if (string.IsNullOrEmpty(itemId)) return false;
            if (string.Equals(itemId, RaidRequirements.IdRoubles, StringComparison.OrdinalIgnoreCase))
            {
                price = 1;
                source = "валюта";
                return true;
            }
            if (Flea != null)
            {
                FleaPrice fp;
                if (Flea.Items.TryGetValue(itemId, out fp))
                {
                    long p = fp.Last > 0 ? fp.Last : fp.Average;
                    if (p > 0)
                    {
                        price = p;
                        source = SourceName;
                        return true;
                    }
                }
            }
            Item it = Data.FindItem(itemId);
            if (it != null && it.Price > 0)
            {
                price = it.Price;
                source = "Базовая SPT";
                return true;
            }
            long rp;
            if (RawPrices != null && RawPrices.TryGetValue(itemId, out rp) && rp > 0)
            {
                price = rp;
                source = "Базовая SPT";
                return true;
            }
            return false;
        }
    }
}
