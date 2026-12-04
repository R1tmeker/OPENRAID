using System;
using System.Collections.Generic;
using System.IO;
using OpenRaid;

class PrepCheck
{
    static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("Assertion failed: " + msg);
    }

    static RaidRequirementItem FindReq(RaidAnalysisResult r, string itemId)
    {
        for (int i = 0; i < r.Items.Count; i++)
            if (string.Equals(r.Items[i].ItemId, itemId, StringComparison.OrdinalIgnoreCase))
                return r.Items[i];
        return null;
    }

    static void Main()
    {
        Theme.Current = Theme.Get("olive");
        string dataDir = Path.GetFullPath("data");
        DataStore data = DataStore.LoadFrom(dataDir);
        Assert(data.Quests.Count > 100, "DataStore loaded quests");
        Assert(data.HasKeyData, "DataStore loaded quest_keys.tsv");

        string tmpDir = Path.Combine(Path.GetTempPath(), "OpenRaidPrepCheck_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            string stPath = Path.Combine(tmpDir, "state.ini");
            string prPath = Path.Combine(tmpDir, "raidprep.ini");

            // 1. Handover quest 5936d90786f7742b1420ba5b -> MP-133 x2
            State st = State.LoadFrom(stPath);
            RaidPrepStore ps = RaidPrepStore.LoadFrom(prPath);
            Quest mp133Quest = data.FindQuest("5936d90786f7742b1420ba5b");
            Assert(mp133Quest != null, "MP-133 quest exists");
            st.SetQuest(mp133Quest.Id, 1);

            RaidAnalysisResult res1 = RaidRequirements.Analyze(
                data, st, ps, null, "customs", "", new List<Quest> { mp133Quest }, 0);
            RaidRequirementItem mp133 = FindReq(res1, "54491c4f4bdc2db1078b4568");
            Assert(mp133 != null && mp133.Category == ChecklistCategory.QuestItems && mp133.Quantity == 2,
                "MP-133 quest yields QuestItems quantity 2");

            // 2. Marking objective 596737cb86f77463a8115efd complete removes the requirement
            st.SetObjective(mp133Quest.Id, "596737cb86f77463a8115efd", 2);
            RaidAnalysisResult res2 = RaidRequirements.Analyze(
                data, st, ps, null, "customs", "", new List<Quest> { mp133Quest }, 0);
            Assert(FindReq(res2, "54491c4f4bdc2db1078b4568") == null,
                "Completed objective removes MP-133 requirement");

            // 3. PlaceBeacon quest 597a0f5686f774273b74f676 yields PlaceOrStash
            Quest beaconQ = data.FindQuest("597a0f5686f774273b74f676");
            Assert(beaconQ != null, "PlaceBeacon quest exists");
            RaidAnalysisResult res3 = RaidRequirements.Analyze(
                data, st, ps, null, beaconQ.MapKey, "", new List<Quest> { beaconQ }, 0);
            bool hasPlace = false;
            for (int i = 0; i < res3.Items.Count; i++)
                if (res3.Items[i].Kind == ReqKind.PlaceOrStash) { hasPlace = true; break; }
            Assert(hasPlace, "PlaceBeacon quest yields PlaceOrStash item");

            // 4. Merging consumables sums, reusables max
            Dictionary<string, RaidRequirementItem> merged = new Dictionary<string, RaidRequirementItem>(StringComparer.OrdinalIgnoreCase);
            PriceContext pctx = RaidRequirements.BuildPriceContext(data, ps, null);
            RaidRequirements.AddMergedItem(merged, data, ps, pctx, "5991b51486f77447b112d44f", ChecklistCategory.QuestItems,
                ReqPriority.Mandatory, ReqKind.PlaceOrStash, 2, false, true, false, false, false, "m1", null,
                new RequirementSource { QuestId = "q1", QuestName = "Q1", ObjectiveId = "o1" });
            RaidRequirements.AddMergedItem(merged, data, ps, pctx, "5991b51486f77447b112d44f", ChecklistCategory.QuestItems,
                ReqPriority.Mandatory, ReqKind.PlaceOrStash, 3, false, true, false, false, false, "m2", null,
                new RequirementSource { QuestId = "q2", QuestName = "Q2", ObjectiveId = "o2" });
            RaidRequirements.AddMergedItem(merged, data, ps, pctx, "5a13f46386f7741dd7384b04", ChecklistCategory.Keys,
                ReqPriority.Mandatory, ReqKind.Key, 1, true, true, false, false, false, "k1", null,
                new RequirementSource { QuestId = "q1", QuestName = "Q1", ObjectiveId = "o1" });
            RaidRequirements.AddMergedItem(merged, data, ps, pctx, "5a13f46386f7741dd7384b04", ChecklistCategory.Keys,
                ReqPriority.Mandatory, ReqKind.Key, 1, true, true, false, false, false, "k2", null,
                new RequirementSource { QuestId = "q2", QuestName = "Q2", ObjectiveId = "o2" });
            // Fake item with missing price
            RaidRequirements.AddMergedItem(merged, data, ps, pctx, "ffffffffffffffffffffffff", ChecklistCategory.Optional,
                ReqPriority.Optional, ReqKind.RecommendedLoadout, 1, false, true, false, false, false, "missing price", null, null);

            RaidRequirementItem mBeacon = null, mKey = null, mFake = null;
            foreach (RaidRequirementItem it in merged.Values)
            {
                if (it.ItemId == "5991b51486f77447b112d44f") mBeacon = it;
                if (it.ItemId == "5a13f46386f7741dd7384b04") mKey = it;
                if (it.ItemId == "ffffffffffffffffffffffff") mFake = it;
            }
            Assert(mBeacon != null && mBeacon.Quantity == 5, "Merging consumables sums 2 + 3 = 5");
            Assert(mKey != null && mKey.Quantity == 1, "Merging reusables takes max = 1");
            Assert(mFake != null && !mFake.HasPrice && mFake.UnitPrice == 0, "Missing price is flagged HasPrice=false");

            // 5. Conflict detection: no-armor quest 5d25aed386f77442734d25d2 + armor-requiring quest 5c0d4c12d09282029f539173
            Quest noArmorQ = data.FindQuest("5d25aed386f77442734d25d2");
            Quest armorQ = data.FindQuest("5c0d4c12d09282029f539173");
            Assert(noArmorQ != null && armorQ != null, "Conflict pair quests exist");
            RaidAnalysisResult res5 = RaidRequirements.Analyze(
                data, st, ps, null, noArmorQ.MapKey, "", new List<Quest> { noArmorQ, armorQ }, 0);
            Assert(res5.Conflicts.Count > 0, "No-armor + armor-requiring quest pair yields conflict");

            // 6. Key quest 5a68663e86f774501078f78a yields Keys item 5a13f46386f7741dd7384b04
            Quest keyQ = data.FindQuest("5a68663e86f774501078f78a");
            Assert(keyQ != null, "Key quest exists");
            RaidAnalysisResult res6 = RaidRequirements.Analyze(
                data, st, ps, null, keyQ.MapKey, "", new List<Quest> { keyQ }, 0);
            RaidRequirementItem reqKey = FindReq(res6, "5a13f46386f7741dd7384b04");
            Assert(reqKey != null && reqKey.Category == ChecklistCategory.Keys, "Key quest yields expected Keys item");

            // 7. Missing price count verification in Analyze on a manual fake item via custom preset
            CustomLoadoutPreset fp = new CustomLoadoutPreset();
            fp.Id = "testfake"; fp.Name = "FakeTest"; fp.ExtraItemIds.Add("ffffffffffffffffffffffff");
            data.Items.Add(new Item { Id = "ffffffffffffffffffffffff", Name = "Тест без цены", Price = 0 });
            data.ItemById["ffffffffffffffffffffffff"] = data.Items[data.Items.Count - 1];
            ps.CustomPresets[fp.Id] = fp;
            ps.ActivePreset = "custom:testfake";
            RaidAnalysisResult res7 = RaidRequirements.Analyze(
                data, st, ps, null, keyQ.MapKey, "", new List<Quest> { keyQ }, 0);
            RaidRequirementItem fakeReq = FindReq(res7, "ffffffffffffffffffffffff");
            Assert(fakeReq != null && !fakeReq.HasPrice && res7.Costs.MissingPriceCount > 0,
                "Missing price is tracked in MissingPriceCount");

            // 8. Store round-trip persistence (prepared marks, custom preset, pvp vs pve inventory, planned raid)
            ps.PreparedKeys.Add("item:5a13f46386f7741dd7384b04:1");
            ps.Mode = "pvp";
            ps.SetOwned("5a13f46386f7741dd7384b04", 1);
            ps.Mode = "pve";
            ps.SetOwned("54491c4f4bdc2db1078b4568", 3);
            ps.PlannedRaids.Add(new PlannedRaid { Id = "r1", Name = "Берег 1", MapKey = "shoreline", ExtractName = "Туннель", QuestIds = new List<string> { keyQ.Id } });
            ps.Save();

            RaidPrepStore loaded = RaidPrepStore.LoadFrom(prPath);
            Assert(loaded.PreparedKeys.Contains("item:5a13f46386f7741dd7384b04:1"), "Prepared mark persisted");
            Assert(loaded.CustomPresets.ContainsKey("testfake"), "Custom preset persisted");
            loaded.Mode = "pvp";
            Assert(loaded.GetOwned("5a13f46386f7741dd7384b04") == 1 && loaded.GetOwned("54491c4f4bdc2db1078b4568") == 0, "PvP inventory isolated");
            loaded.Mode = "pve";
            Assert(loaded.GetOwned("54491c4f4bdc2db1078b4568") == 3 && loaded.GetOwned("5a13f46386f7741dd7384b04") == 0, "PvE inventory isolated");
            Assert(loaded.PlannedRaids.Count == 1 && loaded.PlannedRaids[0].MapKey == "shoreline", "Planned raid persisted");

            Console.WriteLine("PrepCheck: ALL ASSERTIONS OK");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }
}
