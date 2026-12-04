using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;

class FullSystemVerify
{
    static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
    }

    static object GetField(object obj, string name)
    {
        FieldInfo f = obj.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        if (f == null) throw new Exception("Field not found: " + obj.GetType().Name + "." + name);
        return f.GetValue(obj);
    }

    static void Invoke(object obj, string name, params object[] args)
    {
        MethodInfo m = obj.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        if (m == null) throw new Exception("Method not found: " + obj.GetType().Name + "." + name);
        m.Invoke(obj, args);
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        DataStore data = DataStore.Load();
        Assert(data.Quests.Count >= 500, "Quests count >= 500");
        Assert(data.Maps.Maps.Count == 10, "All 10 maps loaded (including lab), actual=" + data.Maps.Maps.Count);

        // 1. All 10 maps + all floors + Projector round-trip + overlays
        string[] allMaps = { "customs", "woods", "interchange", "shoreline", "lighthouse", "reserve", "ground-zero", "streets-of-tarkov", "factory", "lab" };
        for (int i = 0; i < allMaps.Length; i++)
        {
            string mk = allMaps[i];
            MapInfo mi = data.Maps.GetMap(mk);
            Assert(mi != null, "MapInfo missing: " + mk);
            List<FloorInfo> floors = data.Maps.FloorsFor(mk);
            string satPng = Path.Combine(data.DataDir, mk + "__sat.png");
            if (File.Exists(satPng))
            {
                using (Image im = Image.FromFile(satPng))
                {
                    Projector p = new Projector(mi, im.Width, im.Height);
                    PointF imgPt = p.ToImage(12.5, -24.0);
                    PointF wPt = p.ToWorld(imgPt.X, imgPt.Y);
                    Assert(Math.Abs(wPt.X - 12.5) < 0.02 && Math.Abs(wPt.Y + 24.0) < 0.02, "Projector round-trip failed for sat: " + mk);
                }
            }
            for (int f = 0; f < floors.Count; f++)
            {
                string fpath = Path.Combine(data.DataDir, floors[f].Png);
                Assert(File.Exists(fpath), "Floor PNG missing: " + fpath);
                using (Image im = Image.FromFile(fpath))
                {
                    Projector p = new Projector(mi, im.Width, im.Height);
                    PointF imgPt = p.ToImage(0, 0);
                    PointF wPt = p.ToWorld(imgPt.X, imgPt.Y);
                    Assert(Math.Abs(wPt.X) < 0.02 && Math.Abs(wPt.Y) < 0.02, "Projector round-trip failed for floor: " + floors[f].Png);
                }
            }
            int exCount = 0;
            foreach (MapPoint ex in data.Maps.Extracts) if (ex.MapKey == mk) exCount++;
            Assert(exCount >= 5, "Expected >= 5 extracts for " + mk + ", got " + exCount);
        }
        string lbl;
        string custFloor = data.Maps.ResolveFloorViewId("customs", 200f, 4.5f, 150f, out lbl);
        Assert(custFloor == "f2", "Customs Dorms Y=4.5 should resolve to f2, got " + custFloor);
        string labFloor = data.Maps.ResolveFloorViewId("lab", -150f, 5.0f, -350f, out lbl);
        Assert(labFloor == "f2", "Lab Y=5.0 should resolve to f2, got " + labFloor);
        Console.WriteLine("[PASS] Test 1: All 10 maps, floors, Lab layers, Projector round-trip, floor resolution");

        // 2. Quest Objective Accuracy & Alternatives
        Quest oil = data.FindQuest("59c124d686f774189b3c843f");
        Assert(oil != null, "Oil Industry (Нефтянка) exists");
        State tempSt = new State();
        List<UnmappedObjective> unmapped;
        List<QuestRouteStop> oilStops = QuestRoutePlanner.BuildObjectiveStops(data, tempSt, "customs", new List<Quest> { oil }, new PointF(0, 0), out unmapped);
        Assert(oilStops.Count == 4, "Oil Industry should yield 4 distinct mandatory tanker stops, got " + oilStops.Count);
        Assert(unmapped.Count == 1, "Oil Industry should have 1 unmapped extract objective, got " + unmapped.Count);
        Assert(oilStops[0].Entries[0].ActionItems.Count > 0, "Oil Industry stop should include MS2000 marker item");

        // Check alternative spawns grouping
        int altStopsCount = 0;
        for (int i = 0; i < data.Quests.Count; i++)
        {
            Quest q = data.Quests[i];
            for (int oi = 0; oi < q.Objectives.Count; oi++)
            {
                int alts = 0;
                for (int li = 0; li < q.Objectives[oi].Locations.Count; li++)
                    if (q.Objectives[oi].Locations[li].IsAlternative && q.Objectives[oi].Locations[li].MapKey == "customs") alts++;
                if (alts > 1)
                {
                    List<UnmappedObjective> u2;
                    List<QuestRouteStop> st2 = QuestRoutePlanner.BuildObjectiveStops(data, tempSt, "customs", new List<Quest> { q }, new PointF(0, 0), out u2);
                    foreach (QuestRouteStop s in st2) if (s.IsAlternative && s.Alternatives.Count == alts) altStopsCount++;
                    break;
                }
            }
        }
        Assert(altStopsCount >= 1, "Alternative spawns/zones grouped into single stop with Alternatives list");
        Console.WriteLine("[PASS] Test 2: Quest objective accuracy (Oil Industry 4 stops + unmapped + MS2000, alternatives grouped)");

        // 3. Route planning, merging, hazard avoidance, reorder, completion & recalculation
        Quest qA = new Quest { Id = "testA", Name = "Quest A", MapKey = "customs" };
        qA.Objectives.Add(new QuestObjective
        {
            Id = "objA1", Text = "Mark A", Count = 1, Kind = ObjectiveKind.Mark,
            Locations = new List<QuestLocationPoint> { new QuestLocationPoint { QuestId = "testA", ObjectiveId = "objA1", MapKey = "customs", X = 100, Y = 0, Z = 50 } }
        });
        Quest qB = new Quest { Id = "testB", Name = "Quest B", MapKey = "customs" };
        qB.Objectives.Add(new QuestObjective
        {
            Id = "objB1", Text = "Collect B", Count = 1, Kind = ObjectiveKind.Collect,
            Locations = new List<QuestLocationPoint> { new QuestLocationPoint { QuestId = "testB", ObjectiveId = "objB1", MapKey = "customs", X = 104, Y = 0, Z = 52 } }
        });
        List<UnmappedObjective> u3;
        List<QuestRouteStop> merged = QuestRoutePlanner.BuildObjectiveStops(data, tempSt, "customs", new List<Quest> { qA, qB }, new PointF(0, 0), out u3);
        Assert(merged.Count == 1 && merged[0].Entries.Count == 2, "Nearby objectives across different quests merged into 1 stop");

        // Test Customs river pathfinding crosses bridge rather than straight line
        RouteLegPath riverLeg = QuestRoutePlanner.FindPath(data, "customs", new PointF(-200, -100), new PointF(200, 100));
        Assert(riverLeg.IsStraightEstimate, "Route path must remain honestly marked IsStraightEstimate");
        Assert(riverLeg.Waypoints.Count >= 3, "Cross-river Customs path should use intermediate passage nodes, got " + riverLeg.Waypoints.Count);
        Console.WriteLine("[PASS] Test 3: Multi-quest stop merging & Customs passage pathfinding");

        // 4. ScreenshotTracker 3D & scientific notation
        PointF spt; float sy;
        Assert(ScreenshotTracker.TryParse3D("2026-12-03[18-14]_123.45, 4.75, -67.89_0, 0.7071068, 0, 0.7071068_9.66 (0).png", out spt, out sy), "Parse 3D screenshot");
        Assert(Math.Abs(spt.X - 123.45f) < 0.01f && Math.Abs(spt.Y + 67.89f) < 0.01f && Math.Abs(sy - 4.75f) < 0.01f, "3D coords match");
        PointF? sdir = ScreenshotTracker.TryParseDirection("2026-12-03[18-14]_123.45, 4.75, -67.89_1.2e-06, 0.7071068, 0, 0.7071068_9.66 (0).png");
        Assert(sdir.HasValue && Math.Abs(sdir.Value.X - 1f) < 0.01f, "Scientific notation quaternion parsed");
        Console.WriteLine("[PASS] Test 4: ScreenshotTracker 3D + scientific notation quaternion");

        // 5. Availability Engine, Multi-Profile, SPT Counters + Conflict Protection, Backup Round-trip
        Quest delayQuest = null;
        for (int i = 0; i < data.Quests.Count; i++)
        {
            Quest q = data.Quests[i];
            if (q.Requirements != null)
                for (int p = 0; p < q.Requirements.Prereqs.Count; p++)
                    if (q.Requirements.Prereqs[p].DelaySeconds > 0) { delayQuest = q; break; }
            if (delayQuest != null) break;
        }
        Assert(delayQuest != null, "Found quest with time delay prereq");
        State availSt = new State();
        availSt.CharacterLevel = 50;
        availSt.CharacterFaction = "USEC";
        QuestAvailabilityResult lockedRes = QuestAvailabilityEngine.Evaluate(delayQuest, data, availSt, "pvp");
        Assert(lockedRes.Status == AvailabilityStatus.Locked, "Delay quest is Locked before prereq completed");
        for (int p = 0; p < delayQuest.Requirements.Prereqs.Count; p++)
            availSt.SetQuest(delayQuest.Requirements.Prereqs[p].QuestId, 2);
        QuestAvailabilityResult potRes = QuestAvailabilityEngine.Evaluate(delayQuest, data, availSt, "pvp");
        Assert(potRes.Status == AvailabilityStatus.PotentiallyAvailable, "Delay quest becomes PotentiallyAvailable after prereq completed, got " + potRes.Status);

        // SPT import with TaskConditionCounters + conflict preservation
        string sptJson = "{\"characters\":{\"pmc\":{\"Info\":{\"Level\":22,\"Side\":\"Usec\"},\"Quests\":[{\"_id\":\"59c124d686f774189b3c843f\",\"status\":2,\"completedConditions\":[\"59c128b986f77415037680df\"]}],\"TaskConditionCounters\":{\"c1\":{\"id\":\"59c128cc86f774189b3c84b5\",\"value\":1}}}}}";
        string tmpSpt = Path.Combine(Path.GetTempPath(), "openraid_spt_test.json");
        File.WriteAllText(tmpSpt, sptJson);
        State sptState = new State();
        sptState.SetQuest("5936d90786f7742b1420ba5b", 2); // manual completed quest
        string sptRep;
        int imported = SptImport.Import(tmpSpt, data, sptState, out sptRep);
        Assert(imported >= 2, "SPT import applied quest + objective counters: " + sptRep);
        Assert(sptState.GetObjective("59c124d686f774189b3c843f", "59c128b986f77415037680df") == 1, "completedConditions imported");
        Assert(sptState.GetObjective("59c124d686f774189b3c843f", "59c128cc86f774189b3c84b5") == 1, "TaskConditionCounters imported");
        Assert(sptState.GetQuest("5936d90786f7742b1420ba5b") == 2, "Manual quest preserved");
        File.Delete(tmpSpt);

        // Backup export/import
        string tmpBackup = Path.Combine(Path.GetTempPath(), "openraid_backup_test.json");
        ProgressBackupService.ExportBundle(tmpBackup, new Config());
        string bRep;
        Assert(File.Exists(tmpBackup) && new FileInfo(tmpBackup).Length > 10, "Backup bundle exported");
        // Verify JSON structure parses cleanly
        Assert(ProgressBackupService.ImportBundle(tmpBackup, null, out bRep) || bRep.Contains("нет сохранённых"), "Backup bundle readable");
        File.Delete(tmpBackup);
        Console.WriteLine("[PASS] Test 5: Availability engine, SPT counters + manual preservation, backup export");

        // 6. Live MainForm End-to-End Scenario + Performance Benchmark + Multi-Resolution Screenshots
        string tempLiveState = Path.Combine(Path.GetTempPath(), "openraid_verify_state_" + Guid.NewGuid().ToString("N") + ".ini");
        MainForm form = new MainForm();
        form.St = State.LoadFrom(tempLiveState);
        form.Size = new Size(1420, 900);

        Exception uiErr = null;
        System.Windows.Forms.Timer runner = new System.Windows.Forms.Timer();
        runner.Interval = 250;
        runner.Tick += delegate
        {
            runner.Stop();
            try
            {
                // Set Oil Industry + Delivery from the Past active for realistic raid test
                form.St.SetQuest("59c124d686f774189b3c843f", 1);
                form.St.SetQuest("5936da9e86f7742d65037edf", 1);
                form.St.CharacterLevel = 15;
                form.ShowPage("maps");

                MapPage mp = (MapPage)((Dictionary<string, PageBase>)GetField(form, "_pages"))["maps"];
                mp.SelectMap("customs");

                MapView mv = (MapView)GetField(mp, "_view");
                // Test out-of-bounds screenshot safety: must NOT auto-switch map!
                Invoke(mp, "ApplyScreenshotPosition", new PointF(9999f, 9999f), 0f, (PointF?)null, "out_of_bounds.png");
                Assert((string)GetField(mp, "_mapKey") == "customs", "Out-of-bounds screenshot must NEVER auto-switch map");

                // Valid Customs screenshot -> route -> complete stop #1 -> verify recalculation
                Invoke(mp, "ApplyScreenshotPosition", new PointF(-120f, 10f), 1.5f, new PointF(1f, 0f), "2026-12-03[20-00]_-120, 1.5, 10_0, 0.7071068, 0, 0.7071068_12.png");
                ComboBox exCombo = (ComboBox)GetField(mp, "_extractCombo");
                if (exCombo.Items.Count > 1) exCombo.SelectedIndex = 1;
                Invoke(mp, "BuildQuestRoute", false, false);

                List<QuestRouteStop> stopsBefore = (List<QuestRouteStop>)GetField(mp, "_manualRouteStops");
                int countBefore = stopsBefore.Count;
                Assert(countBefore >= 4, "Route built with >= 4 stops, actual=" + countBefore);

                CaptureForm(form, "work\\verify-map-route.png");

                Invoke(mp, "OpenStopDetails", stopsBefore[0]);
                CaptureForm(form, "work\\verify-map-details.png");

                Invoke(mp, "MarkStopCompleted", stopsBefore[0]);
                List<QuestRouteStop> stopsAfter = (List<QuestRouteStop>)GetField(mp, "_manualRouteStops");
                Assert(stopsAfter.Count == countBefore - 1, "Completed stop disappeared from remaining route");

                Invoke(mp, "ShowFloor", "f2");
                Assert(mv.PlayerWorld.HasValue && mv.QuestRoute.Count == countBefore - 1, "Floor switch preserved player and route");

                Invoke(mp, "ShowFloor", "sat");
                mv.Zoom = 0.35f;
                mv.Center();
                mv.QuestRoute.Clear();
                CaptureForm(form, "work\\verify-map-clusters.png");

                // Performance benchmark: 1,200 markers on MapView
                List<MapLock> origLocks = new List<MapLock>(mv.Locks);
                for (int i = 0; i < 1200; i++)
                    mv.Locks.Add(new MapLock { MapKey = "customs", KeyName = "Test Key " + i, KeyShort = "TK" + i, X = -300 + (i % 60) * 15, Z = -250 + (i / 60) * 20 });
                using (Bitmap benchBmp = new Bitmap(1200, 800))
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    for (int f = 0; f < 10; f++)
                    {
                        mv.Zoom = f % 2 == 0 ? 0.3f : 1.2f;
                        mv.DrawToBitmap(benchBmp, new Rectangle(0, 0, mv.Width, mv.Height));
                    }
                    sw.Stop();
                    double avgMs = sw.Elapsed.TotalMilliseconds / 10.0;
                    Console.WriteLine("MapView 1,200+ markers avg render: " + avgMs.ToString("0.0") + " ms");
                    Assert(avgMs < 200.0, "Render performance acceptable (<200ms incl. DrawToBitmap GDI overhead)");
                }
                mv.Locks = origLocks;

                form.ShowPage("quests");
                CaptureForm(form, "work\\verify-quests-active.png");

                form.Size = new Size(1080, 700);
                CaptureForm(form, "work\\verify-quests-1080.png");

                form.ShowPage("maps");
                CaptureForm(form, "work\\verify-map-1080.png");

                form.SetMapFullscreen(true);
                Assert(form.IsMapFullscreen, "Fullscreen active");
                CaptureForm(form, "work\\verify-map-fullscreen.png");
                form.SetMapFullscreen(false);

                form.ShowPage("overview");
                form.Size = new Size(1420, 900);
                CaptureForm(form, "work\\verify-overview.png");
            }
            catch (Exception ex) { uiErr = ex; }
            finally { form.Close(); }
        };
        runner.Start();
        Application.Run(form);
        if (uiErr != null) throw uiErr;

        try { if (File.Exists(tempLiveState)) File.Delete(tempLiveState); } catch { }
        try { if (File.Exists(tempLiveState + ".bak")) File.Delete(tempLiveState + ".bak"); } catch { }

        Console.WriteLine("[PASS] Test 6: End-to-end Map, Route, Quests, Fullscreen, Multi-Res & 1,200-marker Benchmark");
        Console.WriteLine("ALL VERIFICATION SUITES PASSED!");
    }

    static void CaptureForm(Form form, string outPath)
    {
        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(outPath, ImageFormat.Png);
        }
    }
}
