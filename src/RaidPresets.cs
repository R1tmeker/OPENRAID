using System;
using System.Collections.Generic;

namespace OpenRaid
{
    sealed class PresetOption
    {
        public string Id = "";
        public string Name = "";
        public string Description = "";
        public bool IsCustom;
    }

    static class RaidPresets
    {
        public static readonly PresetOption[] BuiltIns = new PresetOption[]
        {
            new PresetOption { Id = "budget", Name = "Бюджетный", Description = "Минимальная стоимость снаряжения" },
            new PresetOption { Id = "balanced", Name = "Сбалансированный", Description = "Баланс цены, защиты и эффективности" },
            new PresetOption { Id = "high_protection", Name = "Высокая защита", Description = "Приоритет выживаемости (броня 5–6 кл.)" },
            new PresetOption { Id = "quest_run", Name = "Квестовый забег", Description = "Приоритет мобильности и выполнения задач" },
            new PresetOption { Id = "loot_run", Name = "Фарм / Лут", Description = "Максимум свободных слотов инвентаря" },
            new PresetOption { Id = "long_range", Name = "Дальняя дистанция", Description = "Для открытых карт и дальнего боя" },
            new PresetOption { Id = "close_quarters", Name = "Ближний бой", Description = "Для помещений, Завода и Лаборатории" }
        };

        // Verified medical/food template IDs from SPT database (checked if present in DataStore)
        static readonly string[] MedKitPref = { "590c678286f77426c9660122", "544fb45d4bdc2dee738b4568", "60098ad7c2240c0fe85c570a", "590c661e86f7741e566b646a", "5755356824597772cb798962" }; // IFAK, Salewa, AFAK, Car, AI-2
        static readonly string[] HeavyBleedPref = { "5e8488fa988a8701445df1e4", "60098af40accd37ef2175f27", "5e831507ea0a7c419c2f9bd9" }; // Calok-B, CAT, Esmarch
        static readonly string[] SplintPref = { "5af0454c86f7746bf20992e8", "544fb3364bdc2d34748b456a" }; // Alu splint, Immobilizing splint
        static readonly string[] SurgeryPref = { "5d02778e86f774203e7dedbe", "5d02797c86f774203f38e30a" }; // CMS, Surv12
        static readonly string[] PainkillerPref = { "5af0548586f7743a532b7e99", "5751a25924597722c463c472", "544fb37f4bdc2dee738b4567" }; // Ibuprofen, GoldenStar, Analgin

        const string CatSniper = "5447b6254bdc2dc2278b4568";
        const string CatMarksman = "5447b6194bdc2d67278b4567";
        const string CatAssaultRifle = "5447b5f14bdc2d61278b4567";
        const string CatAssaultCarbine = "5447b5fc4bdc2d87278b4567";
        const string CatSmg = "5447b5e04bdc2d62278b4567";
        const string CatShotgun = "5447b6094bdc2dc3278b4567";

        public static List<PresetOption> AllOptions(RaidPrepStore store)
        {
            List<PresetOption> list = new List<PresetOption>(BuiltIns);
            foreach (KeyValuePair<string, CustomLoadoutPreset> kv in store.CustomPresets)
            {
                list.Add(new PresetOption
                {
                    Id = "custom:" + kv.Value.Id,
                    Name = "Свой: " + kv.Value.Name,
                    Description = "Пользовательская сборка снаряжения",
                    IsCustom = true
                });
            }
            return list;
        }

        public static string PresetName(RaidPrepStore store, string id)
        {
            List<PresetOption> all = AllOptions(store);
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Id, id, StringComparison.OrdinalIgnoreCase)) return all[i].Name;
            return "Сбалансированный";
        }

        public static List<RaidRequirementItem> GenerateRecommendations(
            DataStore data,
            RaidPrepStore store,
            PriceContext priceCtx,
            RaidAnalysisResult analysis,
            List<QuestConstraintSummary> constraints,
            Dictionary<string, RaidRequirementItem> existing)
        {
            List<RaidRequirementItem> result = new List<RaidRequirementItem>();
            string presetId = string.IsNullOrEmpty(store.ActivePreset) ? "balanced" : store.ActivePreset;

            // Gather forbidden item IDs & existing mandatory slots
            HashSet<string> forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < constraints.Count; i++)
                foreach (string fid in constraints[i].ForbiddenEquipmentIds) forbidden.Add(fid);

            bool hasWeapon = false, hasArmor = false, hasHelmet = false, hasRig = false, hasBackpack = false, hasHeadset = false;
            string existingWeaponId = "";
            long existingMandatoryCost = 0;
            foreach (RaidRequirementItem it in existing.Values)
            {
                if (it.HasPrice) existingMandatoryCost += it.UnitPrice * it.Quantity;
                if (string.IsNullOrEmpty(it.ItemId)) continue;
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatWeapon)) { hasWeapon = true; existingWeaponId = it.ItemId; }
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatArmor)) hasArmor = true;
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatHeadwear)) hasHelmet = true;
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatVest)) hasRig = true;
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatBackpack)) hasBackpack = true;
                if (data.IsInCategory(it.ItemId, RaidRequirements.CatHeadphones)) hasHeadset = true;
            }

            bool noBackpackExtract = analysis.ExtractName.ToLowerInvariant().IndexOf("колодец канализации", StringComparison.Ordinal) >= 0;

            // Custom preset handling
            if (presetId.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
            {
                string cid = presetId.Substring(7);
                CustomLoadoutPreset cp;
                if (store.CustomPresets.TryGetValue(cid, out cp))
                {
                    if (!hasWeapon && !string.IsNullOrEmpty(cp.WeaponId))
                        AddRec(result, data, priceCtx, cp.WeaponId, ChecklistCategory.WeaponsAmmo, ReqPriority.Recommended, 1, true, "Из пользовательского пресета «" + cp.Name + "»");
                    if (!string.IsNullOrEmpty(cp.AmmoId))
                        AddRec(result, data, priceCtx, cp.AmmoId, ChecklistCategory.WeaponsAmmo, ReqPriority.Recommended, 90, false, "Патроны из пресета");
                    if (!hasArmor && !string.IsNullOrEmpty(cp.ArmorId))
                        AddRec(result, data, priceCtx, cp.ArmorId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true, "Броня из пресета");
                    if (!hasHelmet && !string.IsNullOrEmpty(cp.HelmetId))
                        AddRec(result, data, priceCtx, cp.HelmetId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true, "Шлем из пресета");
                    if (!hasHeadset && !string.IsNullOrEmpty(cp.HeadsetId))
                        AddRec(result, data, priceCtx, cp.HeadsetId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true, "Наушники из пресета");
                    if (!hasRig && !string.IsNullOrEmpty(cp.RigId))
                        AddRec(result, data, priceCtx, cp.RigId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true, "Разгрузка из пресета");
                    if (!hasBackpack && !noBackpackExtract && !string.IsNullOrEmpty(cp.BackpackId))
                        AddRec(result, data, priceCtx, cp.BackpackId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true, "Рюкзак из пресета");
                    for (int i = 0; i < cp.ExtraItemIds.Count; i++)
                        AddRec(result, data, priceCtx, cp.ExtraItemIds[i], GuessCategory(data, cp.ExtraItemIds[i]), ReqPriority.Optional, 1, false, "Доп. предмет из пресета");
                    AddMedicalAndFood(result, data, priceCtx, analysis, "balanced", 0);
                    return result;
                }
            }

            // Contextual engagement adjustments
            string effPreset = presetId;
            if (effPreset == "balanced")
            {
                if (analysis.PreferLongRange) effPreset = "long_range";
                else if (analysis.PreferCloseQuarters ||
                    string.Equals(analysis.MapKey, "factory", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(analysis.MapKey, "lab", StringComparison.OrdinalIgnoreCase))
                    effPreset = "close_quarters";
            }

            long remainingBudget = store.MaxBudget > 0 ? Math.Max(0, store.MaxBudget - existingMandatoryCost) : long.MaxValue;
            if (store.MaxBudget > 0 && remainingBudget < 120000) effPreset = "budget";

            // 1. Weapon + Ammo
            string recWeaponId = existingWeaponId;
            if (!hasWeapon)
            {
                recWeaponId = PickWeapon(data, store, priceCtx, effPreset, analysis.MapKey, remainingBudget);
                if (!string.IsNullOrEmpty(recWeaponId))
                {
                    long wp; string ws;
                    if (priceCtx.TryGetPrice(recWeaponId, out wp, out ws) && remainingBudget < long.MaxValue)
                        remainingBudget = Math.Max(0, remainingBudget - wp);
                    AddRec(result, data, priceCtx, recWeaponId, ChecklistCategory.WeaponsAmmo, ReqPriority.Recommended, 1, true,
                        "Рекомендация оружия (" + PresetName(store, presetId) + ")");
                }
            }
            if (!string.IsNullOrEmpty(recWeaponId))
            {
                string ammoId = PickAmmoForWeapon(data, store, priceCtx, recWeaponId, effPreset);
                if (!string.IsNullOrEmpty(ammoId))
                {
                    int ammoQty = effPreset == "long_range" ? 60 : (effPreset == "high_protection" ? 120 : 90);
                    AddRec(result, data, priceCtx, ammoId, ChecklistCategory.WeaponsAmmo, ReqPriority.Recommended, ammoQty, false,
                        "Боекомплект под калибр оружия");
                }
            }

            // 2. Armor (skip if forbidden by quest)
            if (!hasArmor)
            {
                int minAc = effPreset == "high_protection" ? 5 : (effPreset == "balanced" || effPreset == "close_quarters" ? 4 : (effPreset == "quest_run" || effPreset == "long_range" ? 3 : 2));
                int maxAc = effPreset == "budget" ? 3 : (effPreset == "high_protection" ? 6 : 5);
                string armorId = PickEquipment(data, store, priceCtx, RaidRequirements.CatArmor, minAc, maxAc, 0, forbidden, effPreset == "budget" || store.MaxBudget > 0, false);
                if (!string.IsNullOrEmpty(armorId))
                    AddRec(result, data, priceCtx, armorId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true,
                        "Броня (класс защиты " + GetArmorClass(data, armorId) + ")");
                else if (forbidden.Count > 0)
                {
                    RaidRequirementItem note = new RaidRequirementItem();
                    note.Key = "cond:no_armor_allowed";
                    note.Name = "Бронежилет не используется (ограничение квеста)";
                    note.Category = ChecklistCategory.ArmorGear;
                    note.Priority = ReqPriority.Optional;
                    note.Kind = ReqKind.RecommendedLoadout;
                    note.Note = "По условию задания требуется выйти без брони или снять её";
                    result.Add(note);
                }
            }

            // 3. Helmet
            if (!hasHelmet && effPreset != "quest_run")
            {
                int minAc = effPreset == "high_protection" ? 4 : 3;
                string helmetId = PickEquipment(data, store, priceCtx, RaidRequirements.CatHeadwear, minAc, 6, 0, forbidden, true, false);
                if (!string.IsNullOrEmpty(helmetId))
                    AddRec(result, data, priceCtx, helmetId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true,
                        "Шлем (класс " + GetArmorClass(data, helmetId) + ")");
            }

            // 4. Headset
            if (!hasHeadset)
            {
                string headsetId = PickHeadset(data, store, priceCtx, effPreset, forbidden);
                if (!string.IsNullOrEmpty(headsetId))
                    AddRec(result, data, priceCtx, headsetId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true,
                        "Активные наушники");
            }

            // 5. Rig (unarmored so it doesn't clash with body armor)
            if (!hasRig)
            {
                int minCells = effPreset == "budget" ? 8 : (effPreset == "loot_run" ? 16 : 12);
                string rigId = PickEquipment(data, store, priceCtx, RaidRequirements.CatVest, 0, 0, minCells, forbidden, effPreset == "budget" || effPreset == "quest_run", true);
                if (!string.IsNullOrEmpty(rigId))
                    AddRec(result, data, priceCtx, rigId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true,
                        "Разгрузка (" + GetGridCells(data, rigId) + " яч.)");
            }

            // 6. Backpack (unless extract forbids backpack)
            if (!hasBackpack && !noBackpackExtract)
            {
                int minCells = effPreset == "loot_run" ? 30 : (effPreset == "budget" || effPreset == "quest_run" ? 12 : 20);
                bool pickMax = effPreset == "loot_run";
                string bpId = PickBackpack(data, store, priceCtx, minCells, pickMax, forbidden);
                if (!string.IsNullOrEmpty(bpId))
                    AddRec(result, data, priceCtx, bpId, ChecklistCategory.ArmorGear, ReqPriority.Recommended, 1, true,
                        "Рюкзак (" + GetGridCells(data, bpId) + " яч.)");
            }

            // 7. Medical & Food/Water scaled by route/duration
            AddMedicalAndFood(result, data, priceCtx, analysis, effPreset, store.MaxBudget);
            return result;
        }

        static void AddMedicalAndFood(
            List<RaidRequirementItem> result, DataStore data, PriceContext priceCtx,
            RaidAnalysisResult analysis, string preset, long maxBudget)
        {
            // Medkit
            string medId = PickFirstAvailable(data, MedKitPref, preset == "budget");
            if (!string.IsNullOrEmpty(medId))
                AddRec(result, data, priceCtx, medId, ChecklistCategory.Medical, ReqPriority.Recommended,
                    analysis.EstimatedMinutes >= 30 && preset == "high_protection" ? 2 : 1, false,
                    "Базовая аптечка для восстановления ОЗ");

            // Heavy bleed tourniquet
            string bleedId = PickFirstAvailable(data, HeavyBleedPref, preset == "budget");
            if (!string.IsNullOrEmpty(bleedId))
                AddRec(result, data, priceCtx, bleedId, ChecklistCategory.Medical, ReqPriority.Recommended, 1, false,
                    "Остановка тяжёлого кровотечения");

            // Splint
            string splintId = PickFirstAvailable(data, SplintPref, preset == "budget");
            if (!string.IsNullOrEmpty(splintId))
                AddRec(result, data, priceCtx, splintId, ChecklistCategory.Medical, ReqPriority.Recommended, 1, false,
                    "Лечение переломов");

            // Painkiller
            string pkId = PickFirstAvailable(data, PainkillerPref, preset == "budget");
            if (!string.IsNullOrEmpty(pkId))
                AddRec(result, data, priceCtx, pkId, ChecklistCategory.Medical, ReqPriority.Recommended, 1, false,
                    "Обезболивающее");

            // Surgery kit for raids >= 20 min (or non-budget)
            if (analysis.EstimatedMinutes >= 20 && preset != "budget")
            {
                string surgId = PickFirstAvailable(data, SurgeryPref, true);
                if (!string.IsNullOrEmpty(surgId))
                    AddRec(result, data, priceCtx, surgId, ChecklistCategory.Medical, ReqPriority.Optional, 1, false,
                        "Полевая хирургия для длительного маршрута (~" + analysis.EstimatedMinutes + " мин)");
            }

            // Food & Hydration based on expected raid duration
            bool longRaid = analysis.EstimatedMinutes >= 25 || analysis.RouteLengthMeters > 800;
            ReqPriority foodPrio = longRaid ? ReqPriority.Recommended : ReqPriority.Optional;
            string drinkId = PickConsumableByStat(data, priceCtx, RaidRequirements.CatDrink, true);
            if (!string.IsNullOrEmpty(drinkId))
                AddRec(result, data, priceCtx, drinkId, ChecklistCategory.FoodWater, foodPrio, 1, false,
                    "Вода на рейд (~" + analysis.EstimatedMinutes + " мин)");
            if (longRaid)
            {
                string foodId = PickConsumableByStat(data, priceCtx, RaidRequirements.CatFood, false);
                if (!string.IsNullOrEmpty(foodId))
                    AddRec(result, data, priceCtx, foodId, ChecklistCategory.FoodWater, foodPrio, 1, false,
                        "Еда для длительного маршрута");
            }
        }

        static string PickWeapon(DataStore data, RaidPrepStore store, PriceContext ctx, string preset, string mapKey, long budget)
        {
            string targetCat = CatAssaultRifle;
            if (preset == "long_range" || string.Equals(mapKey, "woods", StringComparison.OrdinalIgnoreCase))
                targetCat = CatMarksman;
            else if (preset == "close_quarters" || string.Equals(mapKey, "factory", StringComparison.OrdinalIgnoreCase))
                targetCat = CatSmg;
            else if (preset == "budget" || preset == "quest_run")
                targetCat = CatAssaultCarbine;

            string best = "";
            long bestScore = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (!data.IsInCategory(it.Id, targetCat)) continue;
                ItemProps ip;
                if (!data.ItemProps.TryGetValue(it.Id, out ip) || string.IsNullOrEmpty(ip.Caliber)) continue;
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;
                if (budget < long.MaxValue && price > budget) continue;
                bool owned = store.GetOwned(it.Id) > 0;
                long score = owned ? 0 : price;
                if (preset == "high_protection" && !owned) score = Math.Abs(price - 85000);
                if (score < bestScore) { bestScore = score; best = it.Id; }
            }
            if (best.Length == 0 && targetCat != CatAssaultRifle)
                return PickWeapon(data, store, ctx, "balanced", "", budget);
            return best;
        }

        static string PickAmmoForWeapon(DataStore data, RaidPrepStore store, PriceContext ctx, string weaponId, string preset)
        {
            ItemProps wp;
            if (!data.ItemProps.TryGetValue(weaponId, out wp) || string.IsNullOrEmpty(wp.Caliber)) return "";
            string best = "";
            int bestMetric = -1;
            long bestPrice = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (!data.IsInCategory(it.Id, RaidRequirements.CatAmmo)) continue;
                ItemProps ap;
                if (!data.ItemProps.TryGetValue(it.Id, out ap)) continue;
                if (!string.Equals(ap.Caliber, wp.Caliber, StringComparison.OrdinalIgnoreCase)) continue;
                if (ap.Damage <= 0) continue; // exclude blank/tracerless dummy rounds if any
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;

                if (preset == "budget")
                {
                    if (price < bestPrice) { bestPrice = price; best = it.Id; }
                }
                else if (preset == "high_protection")
                {
                    if (ap.Penetration > bestMetric) { bestMetric = ap.Penetration; best = it.Id; }
                }
                else
                {
                    // Balanced: good penetration (>= 30 preferred) at reasonable price
                    int score = ap.Penetration * 100 - (int)Math.Min(4000, price);
                    if (score > bestMetric) { bestMetric = score; best = it.Id; }
                }
            }
            return best;
        }

        static string PickEquipment(
            DataStore data, RaidPrepStore store, PriceContext ctx, string cat,
            int minAc, int maxAc, int minCells, HashSet<string> forbidden,
            bool cheapest, bool requireZeroArmor)
        {
            string best = "";
            bool bestOwned = false;
            long bestPrice = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (forbidden.Contains(it.Id)) continue;
                if (!data.IsInCategory(it.Id, cat)) continue;
                ItemProps ip;
                if (!data.ItemProps.TryGetValue(it.Id, out ip)) continue;
                if (requireZeroArmor && ip.ArmorClass > 0) continue;
                if (minAc > 0 && ip.ArmorClass < minAc) continue;
                if (maxAc > 0 && ip.ArmorClass > maxAc) continue;
                if (minCells > 0 && ip.GridCells < minCells) continue;
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;
                bool owned = store.GetOwned(it.Id) > 0;
                if (best.Length == 0 || (owned && !bestOwned) ||
                    (owned == bestOwned && (cheapest ? price < bestPrice : (minAc > 0 ? ip.ArmorClass > GetArmorClass(data, best) || (ip.ArmorClass == GetArmorClass(data, best) && price < bestPrice) : price < bestPrice))))
                {
                    best = it.Id; bestOwned = owned; bestPrice = price;
                }
            }
            return best;
        }

        static string PickHeadset(DataStore data, RaidPrepStore store, PriceContext ctx, string preset, HashSet<string> forbidden)
        {
            string best = "";
            bool bestOwned = false;
            long bestPrice = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (forbidden.Contains(it.Id)) continue;
                if (!data.IsInCategory(it.Id, RaidRequirements.CatHeadphones)) continue;
                if (it.Name.IndexOf("для шлема", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;
                bool owned = store.GetOwned(it.Id) > 0;
                if (best.Length == 0 || (owned && !bestOwned) || (owned == bestOwned && price < bestPrice))
                {
                    best = it.Id; bestOwned = owned; bestPrice = price;
                }
            }
            return best;
        }

        static string PickBackpack(DataStore data, RaidPrepStore store, PriceContext ctx, int minCells, bool pickLargest, HashSet<string> forbidden)
        {
            string best = "";
            bool bestOwned = false;
            int bestCells = 0;
            long bestPrice = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (forbidden.Contains(it.Id)) continue;
                if (!data.IsInCategory(it.Id, RaidRequirements.CatBackpack)) continue;
                ItemProps ip;
                if (!data.ItemProps.TryGetValue(it.Id, out ip) || ip.GridCells < minCells) continue;
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;
                bool owned = store.GetOwned(it.Id) > 0;
                if (pickLargest)
                {
                    if (best.Length == 0 || ip.GridCells > bestCells || (ip.GridCells == bestCells && price < bestPrice))
                    { best = it.Id; bestCells = ip.GridCells; bestPrice = price; }
                }
                else
                {
                    if (best.Length == 0 || (owned && !bestOwned) || (owned == bestOwned && price < bestPrice))
                    { best = it.Id; bestOwned = owned; bestPrice = price; }
                }
            }
            return best;
        }

        static string PickFirstAvailable(DataStore data, string[] prefIds, bool fromEnd)
        {
            if (fromEnd)
            {
                for (int i = prefIds.Length - 1; i >= 0; i--)
                    if (data.FindItem(prefIds[i]) != null) return prefIds[i];
            }
            else
            {
                for (int i = 0; i < prefIds.Length; i++)
                    if (data.FindItem(prefIds[i]) != null) return prefIds[i];
            }
            return "";
        }

        static string PickConsumableByStat(DataStore data, PriceContext ctx, string cat, bool hydration)
        {
            string best = "";
            long bestPrice = long.MaxValue;
            for (int i = 0; i < data.Items.Count; i++)
            {
                Item it = data.Items[i];
                if (!data.IsInCategory(it.Id, cat)) continue;
                ItemProps ip;
                if (!data.ItemProps.TryGetValue(it.Id, out ip)) continue;
                if (hydration && ip.Hydration < 35) continue;
                if (!hydration && ip.Energy < 30) continue;
                long price; string src;
                if (!ctx.TryGetPrice(it.Id, out price, out src) || price <= 0) continue;
                if (price < bestPrice) { bestPrice = price; best = it.Id; }
            }
            return best;
        }

        static int GetArmorClass(DataStore data, string id)
        {
            ItemProps ip;
            return data.ItemProps.TryGetValue(id, out ip) ? ip.ArmorClass : 0;
        }

        static int GetGridCells(DataStore data, string id)
        {
            ItemProps ip;
            return data.ItemProps.TryGetValue(id, out ip) ? ip.GridCells : 0;
        }

        static ChecklistCategory GuessCategory(DataStore data, string id)
        {
            if (data.IsInCategory(id, RaidRequirements.CatKey)) return ChecklistCategory.Keys;
            if (data.IsInCategory(id, RaidRequirements.CatWeapon) || data.IsInCategory(id, RaidRequirements.CatAmmo) || data.IsInCategory(id, RaidRequirements.CatMod))
                return ChecklistCategory.WeaponsAmmo;
            if (data.IsInCategory(id, RaidRequirements.CatMeds)) return ChecklistCategory.Medical;
            if (data.IsInCategory(id, RaidRequirements.CatFoodDrink)) return ChecklistCategory.FoodWater;
            return ChecklistCategory.ArmorGear;
        }

        static void AddRec(
            List<RaidRequirementItem> list, DataStore data, PriceContext ctx,
            string itemId, ChecklistCategory cat, ReqPriority prio, int qty, bool reusable, string note)
        {
            Item info = data.FindItem(itemId);
            if (info == null) return;
            RaidRequirementItem it = new RaidRequirementItem();
            it.Key = itemId + ":" + (int)cat + ":" + (reusable ? "R" : "C");
            it.ItemId = itemId;
            it.Name = info.Name;
            it.ShortName = info.Short;
            it.Category = cat;
            it.Priority = prio;
            it.Kind = ReqKind.RecommendedLoadout;
            it.Quantity = Math.Max(1, qty);
            it.IsReusable = reusable;
            it.IsBringInRaid = true;
            it.Note = note;
            long price; string src;
            if (ctx.TryGetPrice(itemId, out price, out src))
            {
                it.HasPrice = true;
                it.UnitPrice = price;
                it.PriceSource = src;
            }
            list.Add(it);
        }
    }
}
