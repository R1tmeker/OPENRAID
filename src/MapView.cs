using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace OpenRaid
{
    enum MapPointCategory
    {
        Extract = 0,
        Objective = 1,
        RouteStop = 2,
        Lock = 3,
        Boss = 4,
        Transit = 5,
        Switch = 6
    }

    class MapObjectiveMarker
    {
        public Quest Quest;
        public QuestObjective Objective;
        public QuestLocationPoint Location;
        public string FloorLabel = "";
        public string Landmark = "";
        public readonly List<string> RequiredKeys = new List<string>();
        public readonly List<string> ActionItems = new List<string>();
    }

    class MapSelection
    {
        public MapPointCategory Category;
        public string Title = "";
        public string Subtitle = "";
        public string FloorLabel = "";
        public PointF WorldPoint;
        public float ElevationY;
        public MapPoint Extract;
        public MapObjectiveMarker ObjectiveMarker;
        public QuestRouteStop RouteStop;
        public MapLock Lock;
        public BossSpawn Boss;
        public MapTransit Transit;
        public MapSwitch Switch;
    }

    class MapView : Control
    {
        public Image Img;
        Image _imageLo;
        public Projector Proj;
        public string CurrentMapKey = "";
        public string CurrentFloorId = "";

        public List<MapPoint> Extracts = new List<MapPoint>();
        public List<MapPoint> Places = new List<MapPoint>();
        public List<BossSpawn> Bosses = new List<BossSpawn>();
        public List<QuestZone> Zones = new List<QuestZone>();
        public List<MapTransit> Transits = new List<MapTransit>();
        public List<MapLock> Locks = new List<MapLock>();
        public List<MapSwitch> Switches = new List<MapSwitch>();
        public List<MapHazard> Hazards = new List<MapHazard>();
        public List<MapObjectiveMarker> ObjectiveMarkers = new List<MapObjectiveMarker>();

        public bool ShowPmc = true, ShowScav = true, ShowShared = true, ShowPlaces = true;
        public bool ShowTransitions = true, ShowKeys = true, ShowHazards = true;
        public bool ShowBosses = true, ShowZones = true, ShowOnlyMyQuests = false;
        public HashSet<string> ActiveQuestNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> ActiveQuestImages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string FocusedQuestName = "";
        public string FocusedObjectiveId = "";

        public PointF? PlayerWorld { get; set; }
        public PointF? PlayerDirection { get; set; }
        public float PlayerElevationY;
        public MapPoint RouteTarget;
        public List<QuestRouteStop> QuestRoute = new List<QuestRouteStop>();
        public MapSelection SelectedPoint;

        public float Zoom = 1f;
        public PointF Offset = new PointF(0, 0);

        Point _dragStart;
        PointF _offsetStart;
        bool _dragging;
        bool _needFit = true;

        public event EventHandler Hover;
        public event EventHandler PlayerChanged;
        public event EventHandler QuestMarkerActivated;
        public event EventHandler PointSelected;
        public string ActivatedQuestName = "";
        public string HoverText = "";

        Image _icoBoss;

        class HitMarker
        {
            public RectangleF Rect;
            public PointF Center;
            public Color RingColor;
            public MapSelection Selection;
            public bool IsCluster;
            public int ClusterCount;
            public string TipTitle = "";
            public string TipSub = "";
            public string TipMeta = "";
        }

        readonly List<HitMarker> _hits = new List<HitMarker>();
        HitMarker _hoverHit;
        Point _hoverPos;

        static readonly Color ColPmc = Color.FromArgb(72, 224, 120);
        static readonly Color ColScav = Color.FromArgb(245, 198, 56);
        static readonly Color ColShared = Color.FromArgb(76, 196, 245);
        static readonly Color ColReq = Color.FromArgb(255, 158, 68);
        static readonly Color ColBoss = Color.FromArgb(242, 86, 98);
        static readonly Color ColZone = Color.FromArgb(108, 206, 240);

        public MapView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current != null ? Theme.Current.Bg : Color.FromArgb(15, 18, 13);
        }

        public void SetImage(Image img)
        {
            Img = img;
            if (_imageLo != null) { _imageLo.Dispose(); _imageLo = null; }
            _hoverHit = null;
            _needFit = true;
            Fit();
        }

        public void Fit()
        {
            if (Img == null || Width < 10 || Height < 10) return;
            float sx = (float)Width / Img.Width;
            float sy = (float)Height / Img.Height;
            Zoom = Math.Min(sx, sy) * 0.96f;
            _needFit = false;
            Center();
            Invalidate();
        }

        public void Center()
        {
            if (Img == null) return;
            Offset = new PointF(
                (Width - Img.Width * Zoom) / 2f,
                (Height - Img.Height * Zoom) / 2f);
        }

        public void CenterOnWorld(PointF world)
        {
            if (Img == null || Proj == null) return;
            PointF image = Proj.ToImage(world.X, world.Y);
            Offset = new PointF(Width / 2f - image.X * Zoom, Height / 2f - image.Y * Zoom);
            _needFit = false;
            Invalidate();
        }

        public void FocusWorldPoint(PointF world, float minZoom)
        {
            if (Img == null || Proj == null) return;
            if (Zoom < minZoom) Zoom = minZoom;
            CenterOnWorld(world);
        }

        public void ZoomBy(float factor, Point anchor)
        {
            if (Img == null) return;
            float old = Zoom;
            float z = Zoom * factor;
            if (z < 0.08f) z = 0.08f;
            if (z > 5.5f) z = 5.5f;
            if (Math.Abs(z - old) < 0.0001f) return;
            float ix = (anchor.X - Offset.X) / old;
            float iy = (anchor.Y - Offset.Y) / old;
            Zoom = z;
            Offset = new PointF(anchor.X - ix * z, anchor.Y - iy * z);
            _needFit = false;
            Invalidate();
        }

        PointF ToScreen(double x, double z)
        {
            PointF p = Proj.ToImage(x, z);
            return new PointF(Offset.X + p.X * Zoom, Offset.Y + p.Y * Zoom);
        }

        PointF ToScreenWorld(PointF w)
        {
            return ToScreen(w.X, w.Y);
        }

        bool Shown(MapPoint p)
        {
            if (p.Faction == "pmc") return ShowPmc;
            if (p.Faction == "scav") return ShowScav;
            return ShowShared;
        }

        static string NormalizeQuestName(string name)
        {
            return (name ?? "").Trim().Replace("\\\"", "\"").Replace('ё', 'е').Replace('Ё', 'Е');
        }

        public static bool QuestNamesMatch(string a, string b)
        {
            a = NormalizeQuestName(a);
            b = NormalizeQuestName(b);
            return a.Length > 0 && b.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        bool ZoneVisible(QuestZone z)
        {
            if (QuestRoute.Count > 0)
            {
                foreach (QuestRouteStop stop in QuestRoute)
                    foreach (Quest quest in stop.Quests)
                        if (QuestNamesMatch(z.Name, quest.Name)) return true;
                return false;
            }
            if (!ShowOnlyMyQuests) return true;
            foreach (string active in ActiveQuestNames)
                if (QuestNamesMatch(z.Name, active)) return true;
            return false;
        }

        public bool FocusQuestZone(string questName)
        {
            if (Img == null || Proj == null || Width < 10 || Height < 10) return false;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            bool found = false;

            for (int i = 0; i < ObjectiveMarkers.Count; i++)
            {
                MapObjectiveMarker m = ObjectiveMarkers[i];
                if (m.Quest != null && QuestNamesMatch(m.Quest.Name, questName))
                {
                    PointF image = Proj.ToImage(m.Location.X, m.Location.Z);
                    minX = Math.Min(minX, image.X); maxX = Math.Max(maxX, image.X);
                    minY = Math.Min(minY, image.Y); maxY = Math.Max(maxY, image.Y);
                    found = true;
                }
            }
            if (!found)
            {
                foreach (QuestZone zone in Zones)
                {
                    if (!QuestNamesMatch(zone.Name, questName)) continue;
                    foreach (PointF point in zone.Points)
                    {
                        PointF image = Proj.ToImage(point.X, point.Y);
                        minX = Math.Min(minX, image.X); maxX = Math.Max(maxX, image.X);
                        minY = Math.Min(minY, image.Y); maxY = Math.Max(maxY, image.Y);
                        found = true;
                    }
                }
            }
            FocusedQuestName = found ? questName : "";
            if (!found) { Invalidate(); return false; }
            float w = Math.Max(110f, maxX - minX), h = Math.Max(110f, maxY - minY);
            Zoom = Math.Max(0.15f, Math.Min(2.2f, Math.Min(Width * 0.6f / w, Height * 0.6f / h)));
            Offset = new PointF(Width / 2f - (minX + maxX) / 2f * Zoom,
                                Height / 2f - (minY + maxY) / 2f * Zoom);
            _needFit = false;
            Invalidate();
            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Img == null) return;
            if (_needFit && Width > 100 && Height > 100) { Fit(); return; }
            Invalidate();
        }

        class PendingMarker
        {
            public PointF Screen;
            public Color Color;
            public Action<Graphics, PointF> Draw;
            public HitMarker Hit;
            public string Label = "";
            public string SubLabel = "";
            public Color LabelColor = Color.White;
            public bool LabelBold;
            public bool PreventCluster;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.Clear(BackColor);
            _hits.Clear();

            if (Img == null || Proj == null)
            {
                TextRenderer.DrawText(g, "Нет изображения карты", UiFonts.Regular(11f), ClientRectangle,
                    Theme.Current.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            RectangleF dest = new RectangleF(Offset.X, Offset.Y, Img.Width * Zoom, Img.Height * Zoom);
            Image src = Img;
            if (Zoom < 0.45f && Img.Width > 1800)
            {
                if (_imageLo == null)
                {
                    int w = Math.Max(1, Img.Width / 2);
                    int h = Math.Max(1, Img.Height / 2);
                    Bitmap lo = new Bitmap(w, h);
                    using (Graphics lg = Graphics.FromImage(lo))
                    {
                        lg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        lg.DrawImage(Img, new Rectangle(0, 0, w, h));
                    }
                    _imageLo = lo;
                }
                src = _imageLo;
            }
            g.InterpolationMode = Zoom < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, dest);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (ShowHazards && Hazards.Count > 0) DrawHazards(g);
            if (ShowZones) DrawObjectiveOutlinesAndZones(g);

            bool routeVisible = QuestRoute.Count > 0;
            if (PlayerWorld.HasValue) DrawRouteLines(g);

            List<PendingMarker> pending = new List<PendingMarker>();
            CollectMarkers(pending, routeVisible);

            List<RectangleF> usedLabels = new List<RectangleF>();
            if (PlayerWorld.HasValue)
            {
                PointF pnt = ToScreenWorld(PlayerWorld.Value);
                usedLabels.Add(new RectangleF(pnt.X - 18, pnt.Y - 18, 36, 36));
            }

            // Cluster non-route markers when zoomed out
            bool useClustering = Zoom < 0.65f && !routeVisible;
            List<PendingMarker> drawnMarkers = new List<PendingMarker>();
            if (useClustering)
            {
                Dictionary<long, List<PendingMarker>> buckets = new Dictionary<long, List<PendingMarker>>();
                const float cell = 42f;
                for (int i = 0; i < pending.Count; i++)
                {
                    PendingMarker pm = pending[i];
                    if (pm.PreventCluster) { drawnMarkers.Add(pm); continue; }
                    int gx = (int)Math.Floor(pm.Screen.X / cell);
                    int gy = (int)Math.Floor(pm.Screen.Y / cell);
                    long key = ((long)gx << 32) ^ (uint)gy;
                    List<PendingMarker> b;
                    if (!buckets.TryGetValue(key, out b)) { b = new List<PendingMarker>(); buckets[key] = b; }
                    b.Add(pm);
                }
                foreach (List<PendingMarker> group in buckets.Values)
                {
                    if (group.Count == 1)
                    {
                        drawnMarkers.Add(group[0]);
                    }
                    else
                    {
                        float cx = 0, cy = 0;
                        for (int i = 0; i < group.Count; i++) { cx += group[i].Screen.X; cy += group[i].Screen.Y; }
                        cx /= group.Count; cy /= group.Count;
                        PointF cp = new PointF(cx, cy);
                        Color dom = group[0].Color;
                        int cnt = group.Count;
                        HitMarker ch = new HitMarker
                        {
                            Center = cp,
                            Rect = new RectangleF(cp.X - 15, cp.Y - 15, 30, 30),
                            IsCluster = true,
                            ClusterCount = cnt,
                            RingColor = dom,
                            TipTitle = "Группа меток (" + cnt + ")",
                            TipSub = (group[0].Hit != null ? group[0].Hit.TipTitle : "") + " и др.",
                            TipMeta = "Нажмите, чтобы приблизить"
                        };
                        _hits.Add(ch);
                        usedLabels.Add(ch.Rect);
                        DrawClusterBubble(g, cp, cnt, dom);
                    }
                }
            }
            else
            {
                drawnMarkers.AddRange(pending);
            }

            for (int i = 0; i < drawnMarkers.Count; i++)
            {
                PendingMarker pm = drawnMarkers[i];
                usedLabels.Add(new RectangleF(pm.Screen.X - 14, pm.Screen.Y - 14, 28, 28));
            }

            for (int i = 0; i < drawnMarkers.Count; i++)
            {
                PendingMarker pm = drawnMarkers[i];
                pm.Draw(g, pm.Screen);
                if (pm.Hit != null) _hits.Add(pm.Hit);

                // Selection halo
                if (IsSelected(pm.Hit))
                {
                    using (Pen halo = new Pen(Theme.Current.Accent, 2.5f))
                        g.DrawEllipse(halo, pm.Screen.X - 17, pm.Screen.Y - 17, 34, 34);
                }
            }

            // Draw labels progressively when zoomed in (or for route target/selected)
            if (Zoom >= 0.62f || routeVisible)
            {
                DrawMarkerLabels(g, drawnMarkers, usedLabels, routeVisible);
            }

            // Landmarks at medium-high zoom
            if (ShowPlaces && !routeVisible && Zoom >= 0.55f)
            {
                DrawLandmarks(g, usedLabels);
            }

            // Route stops on top so numbers are never obscured
            if (routeVisible) DrawQuestRouteStops(g);

            // Player marker on top of everything
            if (PlayerWorld.HasValue) DrawPlayerMarker(g);

            // Hover tooltip
            if (_hoverHit != null && !_dragging) DrawTooltip(g);
        }

        void CollectMarkers(List<PendingMarker> pending, bool routeVisible)
        {
            Font fGlyph = UiFonts.Bold(8.5f);

            // 1. Extracts
            foreach (MapPoint p in Extracts)
            {
                if (!Shown(p)) continue;
                PointF sp = ToScreen(p.X, p.Z);
                if (OutOfBounds(sp, 80)) continue;
                Color c = p.Faction == "scav" ? ColScav : (p.Faction == "shared" ? ColShared : ColPmc);
                bool hasReq = !string.IsNullOrEmpty(p.Requirement);
                bool isTarget = p == RouteTarget;

                MapPoint extract = p;
                MapSelection sel = new MapSelection
                {
                    Category = MapPointCategory.Extract,
                    Title = extract.Name,
                    Subtitle = FactionLabel(extract.Faction) + (hasReq ? " · " + extract.Requirement : ""),
                    WorldPoint = new PointF((float)extract.X, (float)extract.Z),
                    ElevationY = (float)extract.Y,
                    Extract = extract
                };
                HitMarker hm = new HitMarker
                {
                    Center = sp,
                    Rect = new RectangleF(sp.X - 14, sp.Y - 14, 28, 28),
                    RingColor = c,
                    Selection = sel,
                    TipTitle = extract.Name,
                    TipSub = FactionLabel(extract.Faction),
                    TipMeta = hasReq ? extract.Requirement : "Условия не требуются"
                };

                pending.Add(new PendingMarker
                {
                    Screen = sp,
                    Color = c,
                    Hit = hm,
                    PreventCluster = isTarget || (routeVisible && isTarget),
                    Label = (!routeVisible || isTarget) ? extract.Name : "",
                    SubLabel = (!routeVisible || isTarget) ? extract.Requirement : "",
                    LabelColor = Color.White,
                    LabelBold = true,
                    Draw = delegate(Graphics g, PointF pt)
                    {
                        DrawExitMarker(g, pt, c, extract.Faction, hasReq);
                        if (isTarget)
                        {
                            using (Pen tp = new Pen(Theme.Current.Accent, 2.4f))
                                g.DrawEllipse(tp, pt.X - 17, pt.Y - 17, 34, 34);
                        }
                    }
                });
            }

            // 2. Transitions
            if (ShowTransitions)
            {
                foreach (MapTransit tr in Transits)
                {
                    PointF sp = ToScreen(tr.X, tr.Z);
                    if (OutOfBounds(sp, 60)) continue;
                    MapTransit transit = tr;
                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.Transit,
                        Title = transit.Name,
                        Subtitle = string.IsNullOrEmpty(transit.Conditions) ? "Переход между локациями" : transit.Conditions,
                        WorldPoint = new PointF((float)transit.X, (float)transit.Z),
                        ElevationY = (float)transit.Y,
                        Transit = transit
                    };
                    HitMarker hm = new HitMarker
                    {
                        Center = sp,
                        Rect = new RectangleF(sp.X - 13, sp.Y - 13, 26, 26),
                        RingColor = Palette.TransitSky,
                        Selection = sel,
                        TipTitle = transit.Name,
                        TipSub = "Переход между локациями",
                        TipMeta = transit.Conditions
                    };
                    pending.Add(new PendingMarker
                    {
                        Screen = sp,
                        Color = Palette.TransitSky,
                        Hit = hm,
                        Label = !routeVisible && Zoom >= 0.8f ? transit.Name : "",
                        LabelColor = Palette.TransitSky,
                        Draw = delegate(Graphics g, PointF pt)
                        {
                            DrawTransitMarker(g, pt, Palette.TransitSky);
                        }
                    });
                }
            }

            // 3. Bosses
            if (ShowBosses)
            {
                foreach (BossSpawn b in Bosses)
                {
                    PointF sp = ToScreen(b.X, b.Z);
                    if (OutOfBounds(sp, 60)) continue;
                    BossSpawn boss = b;
                    string chance = boss.Chance > 0 ? boss.Chance + "%" : "";
                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.Boss,
                        Title = boss.Names,
                        Subtitle = chance.Length > 0 ? "Шанс спавна: " + chance : "Возможный спавн босса",
                        WorldPoint = new PointF((float)boss.X, (float)boss.Z),
                        Boss = boss
                    };
                    HitMarker hm = new HitMarker
                    {
                        Center = sp,
                        Rect = new RectangleF(sp.X - 14, sp.Y - 14, 28, 28),
                        RingColor = ColBoss,
                        Selection = sel,
                        TipTitle = boss.Names,
                        TipSub = "Босс / отряд",
                        TipMeta = chance.Length > 0 ? "Шанс по отметкам: " + chance : ""
                    };
                    pending.Add(new PendingMarker
                    {
                        Screen = sp,
                        Color = ColBoss,
                        Hit = hm,
                        Label = !routeVisible ? (boss.Names + (chance.Length > 0 ? " " + chance : "")) : "",
                        LabelColor = Color.FromArgb(255, 136, 144),
                        LabelBold = true,
                        Draw = delegate(Graphics g, PointF pt)
                        {
                            DrawSpriteMarker(g, Icon(ref _icoBoss, "08_boss"), pt, 26f, ColBoss, false);
                        }
                    });
                }
            }

            // 4. Keys / Locks
            if (ShowKeys && !routeVisible)
            {
                foreach (MapLock lk in Locks)
                {
                    PointF sp = ToScreen(lk.X, lk.Z);
                    if (OutOfBounds(sp, 60)) continue;
                    MapLock lck = lk;
                    string shortName = !string.IsNullOrEmpty(lck.KeyShort) ? lck.KeyShort : lck.KeyName;
                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.Lock,
                        Title = lck.KeyName,
                        Subtitle = (lck.NeedsPower ? "Требуется питание · " : "") + "Ключ: " + shortName,
                        WorldPoint = new PointF((float)lck.X, (float)lck.Z),
                        ElevationY = (float)lck.Y,
                        Lock = lck
                    };
                    HitMarker hm = new HitMarker
                    {
                        Center = sp,
                        Rect = new RectangleF(sp.X - 11, sp.Y - 11, 22, 22),
                        RingColor = Palette.KeyViolet,
                        Selection = sel,
                        TipTitle = shortName,
                        TipSub = lck.KeyName,
                        TipMeta = lck.NeedsPower ? "Нужен ключ + питание" : "Закрытая дверь / объект"
                    };
                    pending.Add(new PendingMarker
                    {
                        Screen = sp,
                        Color = Palette.KeyViolet,
                        Hit = hm,
                        Label = Zoom >= 0.95f ? shortName : "",
                        LabelColor = Palette.KeyViolet,
                        Draw = delegate(Graphics g, PointF pt)
                        {
                            DrawUtilityMarker(g, pt, Palette.KeyViolet, true, lck.NeedsPower);
                        }
                    });
                }
            }

            // 5. Switches
            if (ShowPlaces && !routeVisible)
            {
                foreach (MapSwitch sw in Switches)
                {
                    PointF sp = ToScreen(sw.X, sw.Z);
                    if (OutOfBounds(sp, 60)) continue;
                    MapSwitch swc = sw;
                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.Switch,
                        Title = swc.Name,
                        Subtitle = "Рубильник / переключатель питания",
                        WorldPoint = new PointF((float)swc.X, (float)swc.Z),
                        ElevationY = (float)swc.Y,
                        Switch = swc
                    };
                    HitMarker hm = new HitMarker
                    {
                        Center = sp,
                        Rect = new RectangleF(sp.X - 11, sp.Y - 11, 22, 22),
                        RingColor = Palette.SwitchElectric,
                        Selection = sel,
                        TipTitle = swc.Name,
                        TipSub = "Переключатель питания",
                        TipMeta = "Нажмите для подробностей"
                    };
                    pending.Add(new PendingMarker
                    {
                        Screen = sp,
                        Color = Palette.SwitchElectric,
                        Hit = hm,
                        Label = Zoom >= 0.9f ? swc.Name : "",
                        LabelColor = Palette.SwitchElectric,
                        Draw = delegate(Graphics g, PointF pt)
                        {
                            DrawUtilityMarker(g, pt, Palette.SwitchElectric, false, false);
                        }
                    });
                }
            }

            // 6. Objective markers (when not hidden by active route)
            if (ShowZones && !routeVisible)
            {
                for (int i = 0; i < ObjectiveMarkers.Count; i++)
                {
                    MapObjectiveMarker om = ObjectiveMarkers[i];
                    PointF sp = ToScreen(om.Location.X, om.Location.Z);
                    if (OutOfBounds(sp, 60)) continue;

                    Color c = ObjectiveKindHelper.ColorFor(om.Objective.Kind, om.Location.IsAlternative);
                    bool focused = (!string.IsNullOrEmpty(FocusedObjectiveId) && string.Equals(FocusedObjectiveId, om.Objective.Id, StringComparison.OrdinalIgnoreCase)) ||
                                   (string.IsNullOrEmpty(FocusedObjectiveId) && QuestNamesMatch(om.Quest.Name, FocusedQuestName));

                    MapObjectiveMarker captured = om;
                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.Objective,
                        Title = captured.Quest.Name,
                        Subtitle = captured.Objective.Text,
                        FloorLabel = captured.FloorLabel,
                        WorldPoint = new PointF(captured.Location.X, captured.Location.Z),
                        ElevationY = captured.Location.Y,
                        ObjectiveMarker = captured
                    };
                    string meta = ObjectiveKindHelper.Title(captured.Objective.Kind) +
                        (captured.Location.IsAlternative ? " · Альтернатива" : " · Обязательно") +
                        (!string.IsNullOrEmpty(captured.FloorLabel) ? " · " + captured.FloorLabel : "");
                    if (captured.RequiredKeys.Count > 0) meta += " · Ключ: " + string.Join(", ", captured.RequiredKeys.ToArray());

                    HitMarker hm = new HitMarker
                    {
                        Center = sp,
                        Rect = new RectangleF(sp.X - 14, sp.Y - 14, 28, 28),
                        RingColor = c,
                        Selection = sel,
                        TipTitle = captured.Quest.Name,
                        TipSub = captured.Objective.Text,
                        TipMeta = meta
                    };

                    pending.Add(new PendingMarker
                    {
                        Screen = sp,
                        Color = c,
                        Hit = hm,
                        PreventCluster = focused,
                        Label = captured.Quest.Name,
                        SubLabel = Zoom >= 1.1f ? (captured.Location.IsAlternative ? "Альт. · " : "") + ShortText(captured.Objective.Text, 34) : "",
                        LabelColor = c,
                        LabelBold = true,
                        Draw = delegate(Graphics g, PointF pt)
                        {
                            DrawObjectiveBadge(g, pt, captured, c, focused);
                        }
                    });
                }
            }
        }

        void DrawObjectiveBadge(Graphics g, PointF pt, MapObjectiveMarker om, Color c, bool focused)
        {
            float size = focused ? 28f : 23f;
            float half = size / 2f;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                g.FillEllipse(shadow, pt.X - half - 2f, pt.Y - half - 2f, size + 4f, size + 4f);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(235, 18, 22, 18)))
                g.FillEllipse(fill, pt.X - half, pt.Y - half, size, size);
            using (Pen ring = new Pen(c, focused ? 2.4f : 1.8f))
            {
                if (om.Location.IsAlternative) ring.DashStyle = DashStyle.Dash;
                g.DrawEllipse(ring, pt.X - half, pt.Y - half, size, size);
            }
            DrawObjectiveSymbol(g, pt, om.Objective.Kind, c, focused ? 1.12f : 1f);
            if (om.RequiredKeys.Count > 0)
            {
                using (SolidBrush kb = new SolidBrush(Palette.KeyViolet))
                    g.FillEllipse(kb, pt.X + half - 6f, pt.Y - half - 2f, 8f, 8f);
            }
        }

        static void DrawObjectiveSymbol(Graphics g, PointF pt, ObjectiveKind kind, Color color, float scale)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(pt.X, pt.Y); g.ScaleTransform(scale, scale);
            using (Pen p = new Pen(color, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case ObjectiveKind.Locate:
                        g.DrawEllipse(p, -5, -5, 7, 7); g.DrawLine(p, 1, 1, 5, 5); break;
                    case ObjectiveKind.Collect:
                        g.DrawRectangle(p, -5, -1, 10, 7); g.DrawLine(p, 0, -7, 0, 2);
                        g.DrawLines(p, new PointF[] {new PointF(-3,-1), new PointF(0,2), new PointF(3,-1)}); break;
                    case ObjectiveKind.Handover:
                        g.DrawRectangle(p, 0, -4, 6, 8); g.DrawLine(p, -6, 0, 2, 0);
                        g.DrawLines(p, new PointF[] {new PointF(-1,-3),new PointF(2,0),new PointF(-1,3)}); break;
                    case ObjectiveKind.Plant:
                        g.DrawLine(p, -6, 5, 6, 5); g.DrawLine(p, 0, -6, 0, 2);
                        g.DrawLines(p, new PointF[] {new PointF(-3,-1),new PointF(0,2),new PointF(3,-1)}); break;
                    case ObjectiveKind.Mark:
                        g.DrawLine(p, -4, -6, -4, 6);
                        g.DrawLines(p, new PointF[] {new PointF(-4,-6),new PointF(5,-6),new PointF(2,-3),new PointF(5,0),new PointF(-4,0)}); break;
                    case ObjectiveKind.Eliminate:
                        g.DrawEllipse(p, -4, -4, 8, 8); g.DrawLine(p,-7,0,-2,0); g.DrawLine(p,2,0,7,0);
                        g.DrawLine(p,0,-7,0,-2); g.DrawLine(p,0,2,0,7); break;
                    case ObjectiveKind.Extract:
                        g.DrawLines(p, new PointF[] {new PointF(-1,-6),new PointF(5,-6),new PointF(5,6),new PointF(-1,6)});
                        g.DrawLine(p,-6,0,2,0); g.DrawLines(p,new PointF[]{new PointF(-1,-3),new PointF(2,0),new PointF(-1,3)}); break;
                    case ObjectiveKind.Weapon:
                        g.DrawLine(p,-5,5,3,-3); g.DrawEllipse(p,1,-6,5,5); break;
                    default:
                        g.DrawPolygon(p,new PointF[]{new PointF(0,-6),new PointF(6,0),new PointF(0,6),new PointF(-6,0)}); break;
                }
            }
            g.Restore(state);
        }

        void DrawHazards(Graphics g)
        {
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(32, Palette.HazardRed)))
            using (Pen edge = new Pen(Color.FromArgb(145, Palette.HazardRed), 1.4f))
            {
                edge.DashStyle = DashStyle.Dash;
                for (int i = 0; i < Hazards.Count; i++)
                {
                    MapHazard hz = Hazards[i];
                    if (hz.Outline.Count >= 3)
                    {
                        PointF[] pts = new PointF[hz.Outline.Count];
                        for (int k = 0; k < hz.Outline.Count; k++)
                            pts[k] = ToScreen(hz.Outline[k].X, hz.Outline[k].Y);
                        g.FillPolygon(fill, pts);
                        g.DrawPolygon(edge, pts);
                    }
                    else
                    {
                        PointF sp = ToScreen(hz.X, hz.Z);
                        if (!OutOfBounds(sp, 30))
                        {
                            g.FillEllipse(fill, sp.X - 10, sp.Y - 10, 20, 20);
                            g.DrawEllipse(edge, sp.X - 10, sp.Y - 10, 20, 20);
                        }
                    }
                }
            }
        }

        void DrawObjectiveOutlinesAndZones(Graphics g)
        {
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(26, ColZone)))
            using (Pen edge = new Pen(Color.FromArgb(110, ColZone), 1.3f))
            using (Pen altEdge = new Pen(Color.FromArgb(110, Palette.QuestAltCyan), 1.3f))
            {
                altEdge.DashStyle = DashStyle.Dash;
                // Objective exact polygon outlines
                for (int i = 0; i < ObjectiveMarkers.Count; i++)
                {
                    MapObjectiveMarker om = ObjectiveMarkers[i];
                    if (om.Location.Outline.Count < 3) continue;
                    PointF[] pts = new PointF[om.Location.Outline.Count];
                    for (int k = 0; k < om.Location.Outline.Count; k++)
                        pts[k] = ToScreen(om.Location.Outline[k].X, om.Location.Outline[k].Y);
                    bool focused = QuestNamesMatch(om.Quest.Name, FocusedQuestName);
                    if (focused)
                    {
                        using (SolidBrush sf = new SolidBrush(Color.FromArgb(52, Theme.Current.Accent)))
                        using (Pen se = new Pen(Theme.Current.Accent, 2.2f))
                        {
                            g.FillPolygon(sf, pts);
                            g.DrawPolygon(se, pts);
                        }
                    }
                    else
                    {
                        g.FillPolygon(fill, pts);
                        g.DrawPolygon(om.Location.IsAlternative ? altEdge : edge, pts);
                    }
                }
                // Fallback legacy zones when no objective markers are loaded for that quest
                for (int k = 0; k < Zones.Count; k++)
                {
                    QuestZone z = Zones[k];
                    if (!ZoneVisible(z) || z.Points.Count < 3) continue;
                    bool hasDetailed = false;
                    for (int m = 0; m < ObjectiveMarkers.Count; m++)
                        if (QuestNamesMatch(ObjectiveMarkers[m].Quest.Name, z.Name)) { hasDetailed = true; break; }
                    if (hasDetailed) continue;
                    PointF[] pts = new PointF[z.Points.Count];
                    for (int i = 0; i < z.Points.Count; i++)
                        pts[i] = ToScreen(z.Points[i].X, z.Points[i].Y);
                    if (QuestNamesMatch(z.Name, FocusedQuestName))
                    {
                        using (SolidBrush sf = new SolidBrush(Color.FromArgb(56, Theme.Current.Accent)))
                        using (Pen se = new Pen(Theme.Current.Accent, 2.2f))
                        {
                            g.FillPolygon(sf, pts);
                            g.DrawPolygon(se, pts);
                        }
                    }
                    else
                    {
                        g.FillPolygon(fill, pts);
                        g.DrawPolygon(edge, pts);
                    }
                }
            }
        }

        void DrawRouteLines(Graphics g)
        {
            PointF playerPt = ToScreenWorld(PlayerWorld.Value);
            if (QuestRoute.Count > 0)
            {
                using (Pen shadow = new Pen(Color.FromArgb(200, 0, 0, 0), 5.2f))
                using (Pen line = new Pen(Theme.Current.Accent, 2.4f))
                {
                    line.DashStyle = DashStyle.Dash;
                    PointF prevWorld = PlayerWorld.Value;
                    for (int i = 0; i < QuestRoute.Count; i++)
                    {
                        QuestRouteStop stop = QuestRoute[i];
                        if (stop.IncomingPath != null && stop.IncomingPath.Waypoints.Count >= 2)
                        {
                            PointF[] pts = new PointF[stop.IncomingPath.Waypoints.Count];
                            for (int k = 0; k < pts.Length; k++)
                                pts[k] = ToScreenWorld(stop.IncomingPath.Waypoints[k]);
                            g.DrawLines(shadow, pts);
                            g.DrawLines(line, pts);
                        }
                        else
                        {
                            PointF a = ToScreenWorld(prevWorld);
                            PointF b = ToScreenWorld(stop.Point);
                            g.DrawLine(shadow, a, b);
                            g.DrawLine(line, a, b);
                        }
                        prevWorld = stop.Point;
                    }
                    if (RouteTarget != null)
                    {
                        PointF a = ToScreenWorld(prevWorld);
                        PointF b = ToScreen(RouteTarget.X, RouteTarget.Z);
                        using (Pen exLine = new Pen(ColPmc, 2.2f))
                        {
                            exLine.DashStyle = DashStyle.Dash;
                            g.DrawLine(shadow, a, b);
                            g.DrawLine(exLine, a, b);
                        }
                    }
                }
            }
            else if (RouteTarget != null)
            {
                PointF b = ToScreen(RouteTarget.X, RouteTarget.Z);
                using (Pen glow = new Pen(Color.FromArgb(90, Theme.Current.Accent), 5f))
                using (Pen line = new Pen(Theme.Current.Accent, 2f))
                {
                    line.DashStyle = DashStyle.Dash;
                    g.DrawLine(glow, playerPt, b);
                    g.DrawLine(line, playerPt, b);
                }
                double dx = RouteTarget.X - PlayerWorld.Value.X;
                double dz = RouteTarget.Z - PlayerWorld.Value.Y;
                double meters = Math.Sqrt(dx * dx + dz * dz);
                string text = "~" + Math.Round(meters).ToString(CultureInfo.InvariantCulture) + " м";
                Font f = UiFonts.Bold(9f);
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
                using (SolidBrush brush = new SolidBrush(Theme.Current.Accent))
                {
                    float mx = (playerPt.X + b.X) / 2f;
                    float my = (playerPt.Y + b.Y) / 2f;
                    SizeF sz = g.MeasureString(text, f);
                    g.DrawString(text, f, shadow, mx - sz.Width / 2f + 1f, my - sz.Height / 2f + 1f);
                    g.DrawString(text, f, brush, mx - sz.Width / 2f, my - sz.Height / 2f);
                }
            }
        }

        void DrawQuestRouteStops(Graphics g)
        {
            Font font = UiFonts.Bold(9.5f);
            Font nextFont = UiFonts.Bold(7.5f);
            using (SolidBrush fill = new SolidBrush(Theme.Current.Accent))
            using (SolidBrush nextFill = new SolidBrush(Palette.QuestGold))
            using (SolidBrush text = new SolidBrush(Theme.Current.OnAccent))
            using (Pen outline = new Pen(Color.FromArgb(230, 0, 0, 0), 2.2f))
            {
                for (int i = 0; i < QuestRoute.Count; i++)
                {
                    QuestRouteStop stop = QuestRoute[i];
                    PointF p = ToScreenWorld(stop.Point);
                    bool isNext = i == 0;
                    float rad = isNext ? 14f : 12f;
                    if (isNext)
                    {
                        using (Pen glow = new Pen(Color.FromArgb(140, Palette.QuestGold), 4f))
                            g.DrawEllipse(glow, p.X - rad - 3, p.Y - rad - 3, (rad + 3) * 2, (rad + 3) * 2);
                    }
                    RectangleF circle = new RectangleF(p.X - rad, p.Y - rad, rad * 2, rad * 2);
                    g.FillEllipse(isNext ? nextFill : fill, circle);
                    g.DrawEllipse(outline, circle);
                    string number = (i + 1).ToString(CultureInfo.InvariantCulture);
                    TextRenderer.DrawText(g, number, font, Rectangle.Round(circle), Theme.Current.OnAccent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    if (isNext)
                    {
                        Rectangle nextTag = new Rectangle((int)p.X - 24, (int)(p.Y + rad + 2), 48, 15);
                        Ui.FillRound(g, nextTag, 4, Color.FromArgb(220, 12, 14, 16));
                        TextRenderer.DrawText(g, "ДАЛЕЕ", nextFont, nextTag, Palette.QuestGold,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }

                    MapSelection sel = new MapSelection
                    {
                        Category = MapPointCategory.RouteStop,
                        Title = (i + 1) + ". " + stop.Title,
                        Subtitle = stop.PrimaryActionSummary,
                        FloorLabel = stop.FloorLabel,
                        WorldPoint = stop.Point,
                        ElevationY = stop.ElevationY,
                        RouteStop = stop
                    };
                    HitMarker hm = new HitMarker
                    {
                        Center = p,
                        Rect = new RectangleF(p.X - rad - 2, p.Y - rad - 2, (rad + 2) * 2, (rad + 2) * 2),
                        RingColor = isNext ? Palette.QuestGold : Theme.Current.Accent,
                        Selection = sel,
                        TipTitle = (i + 1) + ". " + stop.Title,
                        TipSub = stop.PrimaryActionSummary,
                        TipMeta = (!string.IsNullOrEmpty(stop.FloorLabel) ? stop.FloorLabel + " · " : "") +
                            (stop.IncomingPath != null ? "~" + Math.Round(stop.IncomingPath.DistanceMeters) + " м" : "")
                    };
                    _hits.Add(hm);
                    if (IsSelected(hm))
                    {
                        using (Pen sp = new Pen(Color.White, 2f))
                            g.DrawEllipse(sp, p.X - rad - 4, p.Y - rad - 4, (rad + 4) * 2, (rad + 4) * 2);
                    }
                }
            }
        }

        void DrawPlayerMarker(Graphics g)
        {
            PointF a = ToScreenWorld(PlayerWorld.Value);
            using (Pen dark = new Pen(Color.FromArgb(220, 0, 0, 0), 5f))
            using (Pen ring = new Pen(Theme.Current.Accent, 2.4f))
            {
                g.DrawEllipse(dark, a.X - 9f, a.Y - 9f, 18f, 18f);
                g.DrawEllipse(ring, a.X - 9f, a.Y - 9f, 18f, 18f);
            }
            using (SolidBrush dot = new SolidBrush(Theme.Current.Accent))
                g.FillEllipse(dot, a.X - 4f, a.Y - 4f, 8f, 8f);
            if (PlayerDirection.HasValue)
            {
                PointF direction = PlayerDirection.Value;
                PointF projected = ToScreen(PlayerWorld.Value.X + direction.X, PlayerWorld.Value.Y + direction.Y);
                float dx = projected.X - a.X, dy = projected.Y - a.Y;
                float length = (float)Math.Sqrt(dx * dx + dy * dy);
                if (length > 0.00001f)
                {
                    dx /= length; dy /= length;
                    PointF[] tri = new PointF[] {
                        new PointF(a.X + dx * 23f, a.Y + dy * 23f),
                        new PointF(a.X + dx * 10f - dy * 5f, a.Y + dy * 10f + dx * 5f),
                        new PointF(a.X + dx * 10f + dy * 5f, a.Y + dy * 10f - dx * 5f) };
                    using (SolidBrush tb = new SolidBrush(Theme.Current.Accent)) g.FillPolygon(tb, tri);
                }
            }
            Font f = UiFonts.Bold(8.5f);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.DrawString("Вы", f, shadow, a.X + 13f, a.Y - 8f + 1f);
                g.DrawString("Вы", f, brush, a.X + 13f, a.Y - 8f);
            }
        }

        void DrawMarkerLabels(Graphics g, List<PendingMarker> markers, List<RectangleF> used, bool routeVisible)
        {
            Font fBold = UiFonts.Bold(8.8f);
            Font fReg = UiFonts.Regular(8.4f);
            Font fSub = UiFonts.Regular(7.8f);
            using (SolidBrush bShadow = new SolidBrush(Color.FromArgb(215, 0, 0, 0)))
            using (SolidBrush bReq = new SolidBrush(ColReq))
            {
                for (int i = 0; i < markers.Count; i++)
                {
                    PendingMarker pm = markers[i];
                    if (string.IsNullOrEmpty(pm.Label)) continue;
                    Font f = pm.LabelBold ? fBold : fReg;
                    SizeF sz = g.MeasureString(pm.Label, f);
                    float lx, ly;
                    if (!PlaceLabel(used, pm.Screen, sz, out lx, out ly)) continue;
                    g.DrawString(pm.Label, f, bShadow, lx + 1.2f, ly + 1.2f);
                    using (SolidBrush fb = new SolidBrush(pm.LabelColor))
                        g.DrawString(pm.Label, f, fb, lx, ly);
                    if (!string.IsNullOrEmpty(pm.SubLabel))
                    {
                        SizeF ssz = g.MeasureString(pm.SubLabel, fSub);
                        RectangleF sr = new RectangleF(lx, ly + sz.Height - 2f, ssz.Width, ssz.Height);
                        sr.X = Math.Min(sr.X, Width - ssz.Width - 2f);
                        if (!Blocked(used, sr))
                        {
                            used.Add(sr);
                            g.DrawString(pm.SubLabel, fSub, bShadow, sr.X + 1f, sr.Y + 1f);
                            g.DrawString(pm.SubLabel, fSub, bReq, sr.X, sr.Y);
                        }
                    }
                }
            }
        }

        void DrawLandmarks(Graphics g, List<RectangleF> used)
        {
            Font fPlace = UiFonts.Regular(8.5f);
            using (SolidBrush bPlace = new SolidBrush(Color.FromArgb(185, 206, 216, 224)))
            using (SolidBrush bShadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
            using (SolidBrush bDot = new SolidBrush(Color.FromArgb(160, 190, 205, 215)))
            {
                foreach (MapPoint p in Places)
                {
                    PointF sp = ToScreen(p.X, p.Z);
                    if (OutOfBounds(sp, 50)) continue;
                    g.FillEllipse(bDot, sp.X - 2f, sp.Y - 2f, 4f, 4f);
                    SizeF sz = g.MeasureString(p.Name, fPlace);
                    RectangleF r = new RectangleF(sp.X + 5f, sp.Y - sz.Height / 2f, sz.Width, sz.Height);
                    if (r.Right > Width - 2) r.X = sp.X - 5f - sz.Width;
                    if (Blocked(used, r)) continue;
                    used.Add(r);
                    g.DrawString(p.Name, fPlace, bShadow, r.X + 1f, r.Y + 1f);
                    g.DrawString(p.Name, fPlace, bPlace, r.X, r.Y);
                }
            }
        }

        void DrawClusterBubble(Graphics g, PointF pt, int count, Color ringColor)
        {
            float size = 28f;
            float half = size / 2f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, 18, 22, 26)))
                g.FillEllipse(bg, pt.X - half, pt.Y - half, size, size);
            using (Pen pen = new Pen(ringColor, 2f))
                g.DrawEllipse(pen, pt.X - half, pt.Y - half, size, size);
            TextRenderer.DrawText(g, count.ToString(CultureInfo.InvariantCulture), UiFonts.Bold(8.8f),
                new Rectangle((int)(pt.X - half), (int)(pt.Y - half), (int)size, (int)size), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void DrawSpriteMarker(Graphics g, Image img, PointF sp, float size, Color ringColor, bool hasReq)
        {
            float half = size / 2f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                g.FillEllipse(bg, sp.X - half - 3f, sp.Y - half - 3f, size + 6f, size + 6f);
            if (img != null)
            {
                InterpolationMode old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, new RectangleF(sp.X - half, sp.Y - half, size, size));
                g.InterpolationMode = old;
            }
            else
            {
                using (SolidBrush b = new SolidBrush(ringColor))
                    g.FillEllipse(b, sp.X - half, sp.Y - half, size, size);
            }
            using (Pen p = new Pen(Color.FromArgb(215, hasReq ? ColReq : ringColor), 1.6f))
                g.DrawEllipse(p, sp.X - half - 1.5f, sp.Y - half - 1.5f, size + 3f, size + 3f);
            if (hasReq)
            {
                using (SolidBrush rb = new SolidBrush(ColReq))
                    g.FillEllipse(rb, sp.X + half - 4f, sp.Y - half - 3f, 7f, 7f);
            }
        }

        internal void DrawLegendMarker(Graphics g, PointF point, int kind)
        {
            if (kind == 0) DrawExitMarker(g, point, Palette.PmcGreen, "pmc", false);
            else if (kind == 1) DrawExitMarker(g, point, Palette.ScavAmber, "scav", false);
            else if (kind == 2) DrawExitMarker(g, point, Palette.SharedCyan, "shared", false);
            else if (kind == 3) DrawTransitMarker(g, point, Palette.TransitSky);
            else if (kind == 4) DrawUtilityMarker(g, point, Palette.KeyViolet, true, false);
            else if (kind == 5) DrawUtilityMarker(g, point, Palette.SwitchElectric, false, false);
            else if (kind == 6) DrawExitMarker(g, point, Palette.PmcGreen, "pmc", true);
            else
            {
                ObjectiveKind objective = kind == 7 ? ObjectiveKind.Locate : kind == 8 ? ObjectiveKind.Collect : kind == 9 ? ObjectiveKind.Plant : kind == 10 ? ObjectiveKind.Mark : ObjectiveKind.Eliminate;
                Color color = ObjectiveKindHelper.ColorFor(objective, false);
                RectangleF disc = new RectangleF(point.X - 11.5f, point.Y - 11.5f, 23, 23);
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(235, 18, 22, 18))) g.FillEllipse(fill, disc);
                using (Pen outline = new Pen(color, 1.8f)) g.DrawEllipse(outline, disc);
                DrawObjectiveSymbol(g, point, objective, color, 1f);
            }
        }

        void DrawExitMarker(Graphics g, PointF point, Color color, string faction, bool requirement)
        {
            RectangleF shadow = new RectangleF(point.X - 15, point.Y - 15, 30, 30);
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(180, 0, 0, 0))) g.FillEllipse(shade, shadow);
            RectangleF disc = new RectangleF(point.X - 12, point.Y - 12, 24, 24);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(245, 19, 25, 21))) g.FillEllipse(fill, disc);
            using (Pen outline = new Pen(color, 1.6f)) g.DrawEllipse(outline, disc);
            using (Pen line = new Pen(color, 1.7f))
            {
                line.StartCap = LineCap.Round; line.EndCap = LineCap.Round; line.LineJoin = LineJoin.Round;
                g.DrawLines(line, new PointF[] {new PointF(point.X-2, point.Y-6), new PointF(point.X+5, point.Y-6), new PointF(point.X+5, point.Y+6), new PointF(point.X-2, point.Y+6)});
                g.DrawLine(line, point.X-7, point.Y, point.X+1.5f, point.Y);
                g.DrawLines(line, new PointF[] {new PointF(point.X-1, point.Y-3),new PointF(point.X+2,point.Y),new PointF(point.X-1,point.Y+3)});
            }
            if (faction == "scav" || faction == "shared")
            {
                string tag = faction == "scav" ? "Д" : "+";
                Rectangle badge = new Rectangle((int)point.X + 3, (int)point.Y + 3, 10, 10);
                using (SolidBrush fill = new SolidBrush(color)) g.FillEllipse(fill, badge);
                TextRenderer.DrawText(g, tag, UiFonts.Bold(5.5f), badge, Color.FromArgb(20,25,20), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (requirement)
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(240, 16, 18, 15))) g.FillEllipse(bg, point.X + 7, point.Y - 14, 9, 9);
                using (SolidBrush dot = new SolidBrush(ColReq)) g.FillEllipse(dot, point.X + 9, point.Y - 12, 5, 5);
            }
        }
        void DrawTransitMarker(Graphics g, PointF point, Color color)
        {
            RectangleF shadow = new RectangleF(point.X-14, point.Y-14, 28, 28);
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(180,0,0,0))) g.FillEllipse(shade, shadow);
            RectangleF disc = new RectangleF(point.X-11.5f, point.Y-11.5f, 23, 23);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(245,19,24,27))) g.FillEllipse(fill, disc);
            using (Pen line = new Pen(color, 1.6f))
            {
                line.StartCap = LineCap.Round; line.EndCap = LineCap.Round; line.LineJoin = LineJoin.Round;
                g.DrawEllipse(line, disc);
                g.DrawLine(line, point.X-6, point.Y-3, point.X+6, point.Y-3);
                g.DrawLines(line, new PointF[]{new PointF(point.X+3,point.Y-6),new PointF(point.X+6,point.Y-3),new PointF(point.X+3,point.Y)});
                g.DrawLine(line, point.X+6, point.Y+3, point.X-6, point.Y+3);
                g.DrawLines(line, new PointF[]{new PointF(point.X-3,point.Y),new PointF(point.X-6,point.Y+3),new PointF(point.X-3,point.Y+6)});
            }
        }

        void DrawUtilityMarker(Graphics g, PointF point, Color color, bool key, bool needsPower)
        {
            RectangleF shadow = new RectangleF(point.X - 12, point.Y - 12, 24, 24);
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(185, 0, 0, 0))) g.FillEllipse(shade, shadow);
            RectangleF badge = new RectangleF(point.X - 10, point.Y - 10, 20, 20);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 20, 25, 22))) g.FillEllipse(bg, badge);
            using (Pen outline = new Pen(color, 1.4f)) g.DrawEllipse(outline, badge);
            using (Pen line = new Pen(color, 1.7f))
            {
                line.StartCap = LineCap.Round; line.EndCap = LineCap.Round; line.LineJoin = LineJoin.Round;
                if (key)
                {
                    g.DrawEllipse(line, point.X - 5.5f, point.Y - 5.5f, 6, 6);
                    g.DrawLine(line, point.X - 1, point.Y - 1, point.X + 5.5f, point.Y + 5.5f);
                    g.DrawLine(line, point.X + 2.5f, point.Y + 2.5f, point.X + 4.5f, point.Y + 0.5f);
                    g.DrawLine(line, point.X + 4.5f, point.Y + 4.5f, point.X + 6.5f, point.Y + 2.5f);
                }
                else
                {
                    PointF[] bolt = new PointF[] { new PointF(point.X + 1, point.Y - 7), new PointF(point.X - 4, point.Y + 1),
                        new PointF(point.X, point.Y + 1), new PointF(point.X - 1, point.Y + 7), new PointF(point.X + 5, point.Y - 2), new PointF(point.X + 1, point.Y - 2) };
                    g.DrawPolygon(line, bolt);
                }
            }
            if (needsPower)
            {
                using (SolidBrush background = new SolidBrush(Color.FromArgb(240, 16, 18, 15))) g.FillEllipse(background, point.X + 5, point.Y - 13, 9, 9);
                using (SolidBrush warning = new SolidBrush(ColReq)) g.FillEllipse(warning, point.X + 7, point.Y - 11, 5, 5);
            }
        }

        void DrawVectorBadge(Graphics g, PointF sp, float size, Color ringColor, Color bgColor, string glyph, Font glyphFont, bool warnDot)
        {
            float half = size / 2f;
            using (SolidBrush bg = new SolidBrush(bgColor))
                g.FillEllipse(bg, sp.X - half, sp.Y - half, size, size);
            using (Pen p = new Pen(ringColor, 1.8f))
                g.DrawEllipse(p, sp.X - half, sp.Y - half, size, size);
            TextRenderer.DrawText(g, glyph, glyphFont,
                new Rectangle((int)(sp.X - half), (int)(sp.Y - half), (int)size, (int)size), ringColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (warnDot)
            {
                using (SolidBrush wb = new SolidBrush(ColReq))
                    g.FillEllipse(wb, sp.X + half - 4f, sp.Y - half - 3f, 7f, 7f);
            }
        }

        void DrawTooltip(Graphics g)
        {
            HitMarker hm = _hoverHit;
            if (hm == null) return;
            string title = hm.TipTitle ?? "";
            string sub = hm.TipSub ?? "";
            string meta = hm.TipMeta ?? "";
            if (PlayerWorld.HasValue && hm.Selection != null)
            {
                double d = QuestRoutePlanner.Distance(PlayerWorld.Value, hm.Selection.WorldPoint);
                meta = (meta.Length > 0 ? meta + " · " : "") + "~" + Math.Round(d) + " м от вас";
            }

            int w = 276;
            int h = 42 + (sub.Length > 0 ? 18 : 0) + (meta.Length > 0 ? 18 : 0);
            int px = _hoverPos.X + 18;
            int py = _hoverPos.Y + 18;
            if (px + w + 8 > Width) px = _hoverPos.X - w - 18;
            if (py + h + 8 > Height) py = _hoverPos.Y - h - 18;
            px = Math.Max(8, Math.Min(px, Width - w - 8));
            py = Math.Max(8, Math.Min(py, Height - h - 8));

            Rectangle box = new Rectangle(px, py, w, h);
            Ui.FillRound(g, box, 8, Color.FromArgb(242, 14, 18, 22));
            Ui.DrawRound(g, box, 8, Ui.A(hm.RingColor, 180), 1.2f);

            int y = py + 8;
            TextRenderer.DrawText(g, title, UiFonts.Bold(9.2f), new Rectangle(px + 10, y, w - 20, 20), Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            y += 20;
            if (sub.Length > 0)
            {
                TextRenderer.DrawText(g, sub, UiFonts.Regular(8.4f), new Rectangle(px + 10, y, w - 20, 17), Theme.Current.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                y += 17;
            }
            if (meta.Length > 0)
            {
                TextRenderer.DrawText(g, meta, UiFonts.Regular(8f), new Rectangle(px + 10, y, w - 20, 17), hm.RingColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        bool IsSelected(HitMarker hm)
        {
            if (SelectedPoint == null || hm == null || hm.Selection == null) return false;
            return SelectedPoint.Category == hm.Selection.Category &&
                   Math.Abs(SelectedPoint.WorldPoint.X - hm.Selection.WorldPoint.X) < 0.5f &&
                   Math.Abs(SelectedPoint.WorldPoint.Y - hm.Selection.WorldPoint.Y) < 0.5f;
        }

        bool OutOfBounds(PointF sp, float margin)
        {
            return sp.X < -margin || sp.Y < -margin || sp.X > Width + margin || sp.Y > Height + margin;
        }

        Image Icon(ref Image cache, string name)
        {
            if (cache == null) cache = Images.Marker(name);
            return cache;
        }

        static string FactionLabel(string f)
        {
            if (f == "scav") return "Выход Диких";
            if (f == "shared") return "Совместный выход (ЧВК + Дикий)";
            return "Выход ЧВК";
        }

        static string ShortText(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max) return s ?? "";
            return s.Substring(0, max).TrimEnd() + "…";
        }

        bool PlaceLabel(List<RectangleF> used, PointF sp, SizeF sz, out float lx, out float ly)
        {
            float[] xs = new float[4];
            float[] ys = new float[4];
            xs[0] = sp.X + 16f; ys[0] = sp.Y - sz.Height / 2f;
            xs[1] = sp.X - 16f - sz.Width; ys[1] = sp.Y - sz.Height / 2f;
            xs[2] = sp.X - sz.Width / 2f; ys[2] = sp.Y - 16f - sz.Height;
            xs[3] = sp.X - sz.Width / 2f; ys[3] = sp.Y + 16f;

            for (int i = 0; i < 4; i++)
            {
                float x = Math.Max(2, Math.Min(xs[i], Width - 2 - sz.Width));
                float y = Math.Max(2, Math.Min(ys[i], Height - 2 - sz.Height));
                RectangleF r = new RectangleF(x, y, sz.Width, sz.Height);
                if (!Blocked(used, r)) { used.Add(r); lx = x; ly = y; return true; }
            }
            lx = 0; ly = 0;
            return false;
        }

        static bool Blocked(List<RectangleF> used, RectangleF r)
        {
            RectangleF q = r;
            q.Inflate(1, 1);
            for (int i = 0; i < used.Count; i++)
                if (used[i].IntersectsWith(q)) return true;
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && Proj != null && Img != null)
            {
                float ix = (e.X - Offset.X) / Zoom;
                float iy = (e.Y - Offset.Y) / Zoom;
                if (ix >= 0 && iy >= 0 && ix <= Img.Width && iy <= Img.Height)
                {
                    PlayerWorld = Proj.ToWorld(ix, iy);
                    PlayerDirection = null;
                    if (PlayerChanged != null) PlayerChanged(this, EventArgs.Empty);
                    Invalidate();
                }
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStart = e.Location;
                _offsetStart = Offset;
                Cursor = Cursors.SizeAll;
                _hoverHit = null;
                HoverText = "";
                if (Hover != null) Hover(this, EventArgs.Empty);
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool clicked = _dragging && e.Button == MouseButtons.Left &&
                Math.Abs(e.X - _dragStart.X) <= 4 && Math.Abs(e.Y - _dragStart.Y) <= 4;
            _dragging = false;
            Cursor = Cursors.Default;
            if (clicked && Img != null && Proj != null)
            {
                HitMarker hit = FindHit(e.Location);
                if (hit != null)
                {
                    if (hit.IsCluster)
                    {
                        ZoomBy(1.85f, new Point((int)hit.Center.X, (int)hit.Center.Y));
                        return;
                    }
                    if (hit.Selection != null)
                    {
                        SelectedPoint = hit.Selection;
                        if (PointSelected != null) PointSelected(this, EventArgs.Empty);
                        if (hit.Selection.Category == MapPointCategory.Objective && hit.Selection.ObjectiveMarker != null)
                        {
                            ActivatedQuestName = hit.Selection.ObjectiveMarker.Quest.Name;
                            if (QuestMarkerActivated != null) QuestMarkerActivated(this, EventArgs.Empty);
                        }
                        Invalidate();
                    }
                }
            }
            base.OnMouseUp(e);
        }

        HitMarker FindHit(Point loc)
        {
            HitMarker best = null;
            float bestDist = 18f;
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                HitMarker h = _hits[i];
                float dx = h.Center.X - loc.X;
                float dy = h.Center.Y - loc.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = h;
                }
            }
            return best;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                Offset = new PointF(_offsetStart.X + (e.X - _dragStart.X), _offsetStart.Y + (e.Y - _dragStart.Y));
                Invalidate();
            }
            else
            {
                HitMarker hit = FindHit(e.Location);
                string txt = hit != null ? (hit.TipTitle + (hit.TipSub.Length > 0 ? " — " + hit.TipSub : "")) : "";
                Cursor = hit != null ? Cursors.Hand : Cursors.Default;
                bool changed = !string.Equals(txt, HoverText) || hit != _hoverHit;
                _hoverHit = hit;
                _hoverPos = e.Location;
                HoverText = txt;
                if (changed)
                {
                    if (Hover != null) Hover(this, EventArgs.Empty);
                    Invalidate();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverHit != null || HoverText.Length > 0)
            {
                _hoverHit = null;
                HoverText = "";
                if (Hover != null) Hover(this, EventArgs.Empty);
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && FindHit(e.Location) == null) Fit();
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            float f = e.Delta > 0 ? 1.18f : 1f / 1.18f;
            ZoomBy(f, e.Location);
            base.OnMouseWheel(e);
        }
    }
}
