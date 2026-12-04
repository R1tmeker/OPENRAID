using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace OpenRaid
{
    class MapView : Control
    {
        public Image Img;
        Image _imageLo;
        public Projector Proj;
        public List<MapPoint> Extracts = new List<MapPoint>();
        public List<MapPoint> Places = new List<MapPoint>();
        public List<BossSpawn> Bosses = new List<BossSpawn>();
        public List<QuestZone> Zones = new List<QuestZone>();

        public bool ShowPmc = true, ShowScav = true, ShowShared = true, ShowPlaces = true;
        public bool ShowBosses = true, ShowZones = true, ShowOnlyMyQuests = false;
        public HashSet<string> ActiveQuestNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> ActiveQuestImages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string FocusedQuestName = "";
        public PointF? PlayerWorld;
        public PointF? PlayerDirection;
        public MapPoint RouteTarget;
        public List<QuestRouteStop> QuestRoute = new List<QuestRouteStop>();

        public float Zoom = 1f;
        public PointF Offset = new PointF(0, 0);

        Point _dragStart;
        PointF _offsetStart;
        bool _dragging;
        bool _needFit = true;

        public event EventHandler Hover;
        public event EventHandler PlayerChanged;
        public event EventHandler QuestMarkerActivated;
        public string ActivatedQuestName = "";
        readonly List<KeyValuePair<Rectangle, string>> _questMarkerHits = new List<KeyValuePair<Rectangle, string>>();
        public string HoverText = "";

        MapPoint _hoverPt;
        Point _hoverPos;

        Image _icoPmc, _icoScav, _icoCoop, _icoTransition, _icoBoss;

        static readonly Color ColPmc = Color.FromArgb(70, 255, 110);
        static readonly Color ColScav = Color.FromArgb(255, 215, 45);
        static readonly Color ColShared = Color.FromArgb(70, 200, 255);
        static readonly Color ColReq = Color.FromArgb(255, 150, 60);
        static readonly Color ColBoss = Color.FromArgb(255, 84, 96);
        static readonly Color ColZone = Color.FromArgb(120, 205, 255);

        public MapView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Current.Bg;
        }

        public void SetImage(Image img)
        {
            Img = img;
            if (_imageLo != null) { _imageLo.Dispose(); _imageLo = null; }
            _hoverPt = null;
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
            Invalidate();
        }

        public void ZoomBy(float factor, Point anchor)
        {
            if (Img == null) return;
            float old = Zoom;
            float z = Zoom * factor;
            if (z < 0.08f) z = 0.08f;
            if (z > 5f) z = 5f;
            if (Math.Abs(z - old) < 0.0001f) return;
            float ix = (anchor.X - Offset.X) / old;
            float iy = (anchor.Y - Offset.Y) / old;
            Zoom = z;
            Offset = new PointF(anchor.X - ix * z, anchor.Y - iy * z);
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
            FocusedQuestName = found ? questName : "";
            if (!found) { Invalidate(); return false; }
            float w = Math.Max(100f, maxX - minX), h = Math.Max(100f, maxY - minY);
            Zoom = Math.Max(0.08f, Math.Min(2f, Math.Min(Width * 0.65f / w, Height * 0.65f / h)));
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

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.Clear(BackColor);
            if (Img == null)
            {
                using (Font f = new Font("Segoe UI", 11f))
                using (SolidBrush b = new SolidBrush(Theme.Current.Muted))
                {
                    g.DrawString("Нет данных карты", f, b, 20, 20);
                }
                return;
            }

            RectangleF dest = new RectangleF(Offset.X, Offset.Y, Img.Width * Zoom, Img.Height * Zoom);
            Image src = Img;
            if (Zoom < 0.45f && Img.Width > 1800)
            {
                if (_imageLo == null)
                {
                    int w = Img.Width / 2;
                    int h = Img.Height / 2;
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

            if (ShowZones && Zones.Count > 0) DrawZones(g);

            List<RectangleF> used = new List<RectangleF>();
            // Reserve marker footprints before placing text, so labels cannot cover icons.
            foreach (MapPoint p in Extracts)
            {
                if (!Shown(p)) continue;
                PointF pnt = ToScreen(p.X, p.Z);
                used.Add(new RectangleF(pnt.X - 14, pnt.Y - 14, 28, 28));
            }
            if (ShowBosses)
                foreach (BossSpawn boss in Bosses)
                {
                    PointF pnt = ToScreen(boss.X, boss.Z);
                    used.Add(new RectangleF(pnt.X - 15, pnt.Y - 15, 30, 30));
                }
            if (PlayerWorld.HasValue)
            {
                PointF pnt = ToScreenWorld(PlayerWorld.Value);
                used.Add(new RectangleF(pnt.X - 15, pnt.Y - 15, 30, 30));
            }
            foreach (QuestRouteStop stop in QuestRoute)
            {
                PointF pnt = ToScreenWorld(stop.Point);
                used.Add(new RectangleF(pnt.X - 15, pnt.Y - 15, 30, 30));
            }
            bool routeVisible = QuestRoute.Count > 0;

            using (Font fPlace = new Font("Segoe UI", 9f))
            using (Font fName = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (Font fReq = new Font("Segoe UI", 8.5f))
            using (Font fBoss = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (Font fZone = new Font("Segoe UI", 8f))
            using (SolidBrush bPlace = new SolidBrush(Color.FromArgb(190, 210, 220, 230)))
            using (SolidBrush bShadow = new SolidBrush(Color.FromArgb(210, 0, 0, 0)))
            using (SolidBrush bSmall = new SolidBrush(Color.FromArgb(170, 190, 205, 215)))
            using (SolidBrush bWhite = new SolidBrush(Color.White))
            using (SolidBrush bReq = new SolidBrush(ColReq))
            using (SolidBrush bBoss = new SolidBrush(Color.FromArgb(255, 120, 130)))
            using (SolidBrush bZone = new SolidBrush(Color.FromArgb(185, ColZone)))
            using (Pen ring = new Pen(Color.FromArgb(230, 8, 12, 16), 2f))
            {
                foreach (MapPoint p in Extracts)
                {
                    if (!Shown(p)) continue;
                    PointF sp = ToScreen(p.X, p.Z);
                    if (sp.X < -80 || sp.Y < -80 || sp.X > Width + 80 || sp.Y > Height + 80) continue;

                    Color c = p.Faction == "scav" ? ColScav : (p.Faction == "shared" ? ColShared : ColPmc);
                    Image ico = p.Faction == "scav"
                        ? Icon(ref _icoScav, "04_transition")
                        : (p.Faction == "shared" ? Icon(ref _icoCoop, "03_coop_extraction") : Icon(ref _icoPmc, "01_pmc_extraction"));
                    DrawMarker(g, ico, sp, 26f, c);
                    if (routeVisible && p != _hoverPt && p != RouteTarget) continue;

                    SizeF szN = g.MeasureString(p.Name, fName);
                    float lx, ly;
                    if (!PlaceLabel(used, sp, szN, out lx, out ly)) continue;
                    g.DrawString(p.Name, fName, bShadow, lx + 1.2f, ly + 1.2f);
                    g.DrawString(p.Name, fName, bWhite, lx, ly);

                    if (p.Requirement.Length > 0)
                    {
                        SizeF szR = g.MeasureString(p.Requirement, fReq);
                        RectangleF rr = new RectangleF(lx, ly + szN.Height - 2f, szR.Width, szR.Height);
                        rr.X = Math.Min(rr.X, Width - szR.Width - 2f);
                        if (Blocked(used, rr)) continue;
                        used.Add(rr);
                        g.DrawString(p.Requirement, fReq, bShadow, rr.X + 1f, rr.Y + 1f);
                        g.DrawString(p.Requirement, fReq, bReq, rr.X, rr.Y);
                    }
                }

                if (ShowBosses)
                {
                    foreach (BossSpawn b in Bosses)
                    {
                        PointF sp = ToScreen(b.X, b.Z);
                        if (sp.X < -60 || sp.Y < -60 || sp.X > Width + 60 || sp.Y > Height + 60) continue;

                        DrawMarker(g, Icon(ref _icoBoss, "08_boss"), sp, 28f, ColBoss);
                        if (routeVisible) continue;

                        string t = b.Names;
                        if (b.Chance > 0) t += "  " + b.Chance.ToString(CultureInfo.InvariantCulture) + "%";
                        SizeF sz = g.MeasureString(t, fBoss);
                        float lx, ly;
                        if (!PlaceLabel(used, sp, sz, out lx, out ly)) continue;
                        g.DrawString(t, fBoss, bShadow, lx + 1.2f, ly + 1.2f);
                        g.DrawString(t, fBoss, bBoss, lx, ly);
                    }
                }

                if (ShowZones && !routeVisible && Zoom > 0.5f)
                {
                    foreach (QuestZone z in Zones)
                    {
                        if (!ZoneVisible(z)) continue;
                        float cx = 0f, cy = 0f;
                        bool ok = true;
                        for (int i = 0; i < z.Points.Count; i++)
                        {
                            PointF sp = ToScreen(z.Points[i].X, z.Points[i].Y);
                            if (sp.X < -40 || sp.Y < -40 || sp.X > Width + 40 || sp.Y > Height + 40) ok = false;
                            cx += sp.X;
                            cy += sp.Y;
                        }
                        if (!ok) continue;
                        cx /= z.Points.Count;
                        cy /= z.Points.Count;
                        SizeF sz = g.MeasureString(z.Name, fZone);
                        RectangleF r = new RectangleF(cx - sz.Width / 2f, cy - sz.Height / 2f, sz.Width, sz.Height);
                        if (Blocked(used, r)) continue;
                        used.Add(r);
                        g.DrawString(z.Name, fZone, bShadow, r.X + 1f, r.Y + 1f);
                        g.DrawString(z.Name, fZone, bZone, r.X, r.Y);
                    }
                }

                if (ShowPlaces && !routeVisible)
                {
                    foreach (MapPoint p in Places)
                    {
                        PointF sp = ToScreen(p.X, p.Z);
                        if (sp.X < -50 || sp.Y < -50 || sp.X > Width + 50 || sp.Y > Height + 50) continue;
                        g.FillEllipse(bSmall, sp.X - 2.5f, sp.Y - 2.5f, 5f, 5f);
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

            if (ShowZones) DrawActiveQuestIcons(g);
            if (PlayerWorld.HasValue) DrawRoute(g);
            if (_hoverPt != null && !_dragging) DrawPreview(g);
        }

        Image Icon(ref Image cache, string name)
        {
            if (cache == null) cache = Images.Marker(name);
            return cache;
        }

        void DrawMarker(Graphics g, Image img, PointF sp, float size, Color ringColor)
        {
            float half = size / 2f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
                g.FillEllipse(bg, sp.X - half - 3f, sp.Y - half - 3f, size + 6f, size + 6f);
            if (img != null)
            {
                InterpolationMode old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, new RectangleF(sp.X - half, sp.Y - half, size, size));
                g.InterpolationMode = old;
            }
            else
            {
                using (SolidBrush b = new SolidBrush(ringColor))
                    g.FillEllipse(b, sp.X - half, sp.Y - half, size, size);
            }
            using (Pen p = new Pen(Color.FromArgb(200, ringColor), 1.4f))
                g.DrawEllipse(p, sp.X - half - 1.5f, sp.Y - half - 1.5f, size + 3f, size + 3f);
        }

        void DrawRoute(Graphics g)
        {
            PointF a = ToScreenWorld(PlayerWorld.Value);
            if (QuestRoute.Count > 0) DrawQuestRoute(g, a);
            else if (RouteTarget != null)
            {
                PointF b = ToScreen(RouteTarget.X, RouteTarget.Z);
                using (Pen glow = new Pen(Color.FromArgb(90, Theme.Current.Accent), 5f))
                using (Pen line = new Pen(Theme.Current.Accent, 2f))
                {
                    line.DashStyle = DashStyle.Dash;
                    g.DrawLine(glow, a, b);
                    g.DrawLine(line, a, b);
                }
                double dx = RouteTarget.X - PlayerWorld.Value.X;
                double dz = RouteTarget.Z - PlayerWorld.Value.Y;
                double meters = Math.Sqrt(dx * dx + dz * dz);
                string text = Math.Round(meters).ToString(CultureInfo.InvariantCulture) + " м";
                using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
                using (SolidBrush brush = new SolidBrush(Theme.Current.Accent))
                {
                    float mx = (a.X + b.X) / 2f;
                    float my = (a.Y + b.Y) / 2f;
                    SizeF sz = g.MeasureString(text, f);
                    g.DrawString(text, f, shadow, mx - sz.Width / 2f + 1f, my - sz.Height / 2f + 1f);
                    g.DrawString(text, f, brush, mx - sz.Width / 2f, my - sz.Height / 2f);
                }
            }

            using (Pen dark = new Pen(Color.FromArgb(220, 0, 0, 0), 5f))
            using (Pen ring = new Pen(Theme.Current.Accent, 2.2f))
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

            using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.DrawString("Вы", f, shadow, a.X + 13f, a.Y - 8f + 1f);
                g.DrawString("Вы", f, brush, a.X + 13f, a.Y - 8f);
            }
        }

        void DrawQuestRoute(Graphics g, PointF start)
        {
            PointF previous = start;
            using (Pen shadow = new Pen(Color.FromArgb(210, 0, 0, 0), 5f))
            using (Pen line = new Pen(Theme.Current.Accent, 2.4f))
            {
                line.DashStyle = DashStyle.Dash;
                foreach (QuestRouteStop stop in QuestRoute)
                {
                    PointF next = ToScreenWorld(stop.Point);
                    g.DrawLine(shadow, previous, next); g.DrawLine(line, previous, next); previous = next;
                }
                if (RouteTarget != null)
                {
                    PointF exit = ToScreen(RouteTarget.X, RouteTarget.Z);
                    g.DrawLine(shadow, previous, exit); g.DrawLine(line, previous, exit);
                }
            }
            using (Font font = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (SolidBrush fill = new SolidBrush(Theme.Current.Accent))
            using (SolidBrush text = new SolidBrush(Theme.Current.OnAccent))
            using (Pen outline = new Pen(Color.FromArgb(230, 0, 0, 0), 2f))
            for (int i = 0; i < QuestRoute.Count; i++)
            {
                PointF p = ToScreenWorld(QuestRoute[i].Point);
                RectangleF circle = new RectangleF(p.X - 12, p.Y - 12, 24, 24);
                g.FillEllipse(fill, circle); g.DrawEllipse(outline, circle);
                string number = (i + 1).ToString(CultureInfo.InvariantCulture);
                SizeF size = g.MeasureString(number, font);
                g.DrawString(number, font, text, p.X - size.Width / 2, p.Y - size.Height / 2);
            }
        }

        void DrawZones(Graphics g)
        {
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(28, 90, 200, 255)))
            using (Pen edge = new Pen(Color.FromArgb(100, ColZone), 1.2f))
            {
                for (int k = 0; k < Zones.Count; k++)
                {
                    QuestZone z = Zones[k];
                    if (!ZoneVisible(z)) continue;
                    if (z.Points.Count < 3) continue;
                    PointF[] pts = new PointF[z.Points.Count];
                    float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                    for (int i = 0; i < z.Points.Count; i++)
                    {
                        PointF sp = ToScreen(z.Points[i].X, z.Points[i].Y);
                        pts[i] = sp;
                        if (sp.X < minX) minX = sp.X;
                        if (sp.Y < minY) minY = sp.Y;
                        if (sp.X > maxX) maxX = sp.X;
                        if (sp.Y > maxY) maxY = sp.Y;
                    }
                    if (maxX < -20 || maxY < -20 || minX > Width + 20 || minY > Height + 20) continue;
                    if (maxX - minX < 3f && maxY - minY < 3f) continue;
                    if (QuestNamesMatch(z.Name, FocusedQuestName))
                    {
                        using (SolidBrush selectedFill = new SolidBrush(Color.FromArgb(65, Theme.Current.Accent)))
                        using (Pen selectedEdge = new Pen(Theme.Current.Accent, 2.5f))
                        {
                            g.FillPolygon(selectedFill, pts);
                            g.DrawPolygon(selectedEdge, pts);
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

        void DrawActiveQuestIcons(Graphics g)
        {
            _questMarkerHits.Clear();
            List<PointF> drawn = new List<PointF>();
            foreach (QuestZone zone in Zones)
            {
                if (zone.Points.Count == 0) continue;
                string imagePath = null;
                foreach (KeyValuePair<string, string> entry in ActiveQuestImages)
                    if (QuestNamesMatch(zone.Name, entry.Key)) { imagePath = entry.Value; break; }
                if (string.IsNullOrEmpty(imagePath)) continue;
                Image image = Images.Get(imagePath);
                if (image == null) continue;
                float x = 0, y = 0;
                foreach (PointF point in zone.Points) { PointF screen = ToScreen(point.X, point.Y); x += screen.X; y += screen.Y; }
                x /= zone.Points.Count; y /= zone.Points.Count;
                if (x < -20 || y < -20 || x > Width + 20 || y > Height + 20) continue;
                bool near = false;
                foreach (PointF prior in drawn)
                    if ((prior.X - x) * (prior.X - x) + (prior.Y - y) * (prior.Y - y) < 24 * 24) { near = true; break; }
                if (near) continue;
                drawn.Add(new PointF(x, y));
                Rectangle icon = new Rectangle((int)x - 14, (int)y - 14, 28, 28);
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(210, 0, 0, 0)))
                    g.FillEllipse(shadow, icon.X - 3, icon.Y - 3, icon.Width + 6, icon.Height + 6);
                Ui.DrawCover(g, image, icon, 5);
                Ui.DrawRound(g, icon, 5, Theme.Current.Accent, 2f);
                _questMarkerHits.Add(new KeyValuePair<Rectangle, string>(icon, zone.Name));
            }
        }

        void DrawPreview(Graphics g)
        {
            if (_hoverPt == null || Img == null) return;

            PointF ip = Proj.ToImage(_hoverPt.X, _hoverPt.Z);
            int pw = 340, ph = 252;
            float scale = Zoom * 2.2f;
            if (scale < 1.1f) scale = 1.1f;
            if (scale > 6f) scale = 6f;
            float sw = pw / scale;
            float sh = ph / scale;
            if (sw > Img.Width) { sw = Img.Width; scale = pw / sw; sh = ph / scale; }
            if (sh > Img.Height) { sh = Img.Height; scale = ph / sh; sw = pw / scale; }

            float sx = ip.X - sw / 2f;
            float sy = ip.Y - sh / 2f;
            if (sx < 0f) sx = 0f;
            if (sy < 0f) sy = 0f;
            if (sx > Img.Width - sw) sx = Img.Width - sw;
            if (sy > Img.Height - sh) sy = Img.Height - sh;

            int px = _hoverPos.X + 20;
            int py = _hoverPos.Y + 20;
            if (px + pw + 8 > Width) px = _hoverPos.X - pw - 20;
            if (py + ph + 8 > Height) py = _hoverPos.Y - ph - 20;
            if (px < 8) px = 8;
            if (py < 8) py = 8;
            if (px + pw > Width - 8) px = Width - pw - 8;
            if (py + ph > Height - 8) py = Height - ph - 8;

            Rectangle box = new Rectangle(px, py, pw, ph);

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(250, 8, 12, 16)))
                g.FillRectangle(bg, box);

            InterpolationMode old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(Img, new Rectangle(px + 1, py + 1, pw - 2, ph - 2),
                new RectangleF(sx, sy, sw, sh), GraphicsUnit.Pixel);
            g.InterpolationMode = old;

            float cx = px + 1 + (ip.X - sx) * (pw - 2) / sw;
            float cy = py + 1 + (ip.Y - sy) * (ph - 2) / sh;
            Color dot = _hoverPt.Faction == "scav" ? ColScav : (_hoverPt.Faction == "shared" ? ColShared : ColPmc);
            using (Pen dark = new Pen(Color.FromArgb(220, 0, 0, 0), 4.5f))
                g.DrawEllipse(dark, cx - 10f, cy - 10f, 20f, 20f);
            using (Pen pr = new Pen(dot, 2.2f))
                g.DrawEllipse(pr, cx - 10f, cy - 10f, 20f, 20f);

            int capH = 52;
            using (SolidBrush cap = new SolidBrush(Color.FromArgb(234, 9, 14, 19)))
                g.FillRectangle(cap, px + 1, py + ph - capH - 1, pw - 2, capH);

            using (Font fN = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (Font fR = new Font("Segoe UI", 8.5f))
            using (SolidBrush wb = new SolidBrush(Color.White))
            using (SolidBrush ob = new SolidBrush(ColReq))
            using (SolidBrush gb = new SolidBrush(Color.FromArgb(150, 166, 178)))
            {
                float tx = px + 10;
                float ty = py + ph - capH - 1 + 5;
                g.DrawString(Fit(g, _hoverPt.Name, fN, pw - 20), fN, wb, tx, ty);
                if (_hoverPt.Requirement.Length > 0)
                {
                    string[] parts = _hoverPt.Requirement.Split('/');
                    float ry = ty + 22;
                    for (int i = 0; i < parts.Length && i < 2; i++)
                    {
                        g.DrawString(Fit(g, parts[i].Trim(), fR, pw - 20), fR, ob, tx, ry);
                        ry += 16;
                    }
                }
                else
                {
                    g.DrawString("Условий нет", fR, gb, tx, ty + 22);
                }
            }

            using (Pen pb = new Pen(Color.FromArgb(130, 120, 200, 230), 1f))
                g.DrawRectangle(pb, box.X, box.Y, box.Width - 1, box.Height - 1);
        }

        static string Fit(Graphics g, string s, Font f, float maxW)
        {
            if (s == null) return "";
            if (g.MeasureString(s, f).Width <= maxW) return s;
            for (int n = s.Length - 1; n > 0; n--)
            {
                string t = s.Substring(0, n).TrimEnd() + "…";
                if (g.MeasureString(t, f).Width <= maxW) return t;
            }
            return "…";
        }

        bool PlaceLabel(List<RectangleF> used, PointF sp, SizeF sz, out float lx, out float ly)
        {
            float[] xs = new float[4];
            float[] ys = new float[4];
            xs[0] = sp.X + 16f;
            ys[0] = sp.Y - sz.Height / 2f;
            xs[1] = sp.X - 16f - sz.Width;
            ys[1] = sp.Y - sz.Height / 2f;
            xs[2] = sp.X - sz.Width / 2f;
            ys[2] = sp.Y - 16f - sz.Height;
            xs[3] = sp.X - sz.Width / 2f;
            ys[3] = sp.Y + 16f;

            for (int i = 0; i < 4; i++)
            {
                float x = xs[i];
                float y = ys[i];
                if (x < 2) x = 2;
                if (x + sz.Width > Width - 2) x = Width - 2 - sz.Width;
                if (y < 2) y = 2;
                if (y + sz.Height > Height - 2) y = Height - 2 - sz.Height;
                RectangleF r = new RectangleF(x, y, sz.Width, sz.Height);
                if (!Blocked(used, r))
                {
                    used.Add(r);
                    lx = x;
                    ly = y;
                    return true;
                }
            }
            lx = 0;
            ly = 0;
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
                _hoverPt = null;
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
            if (clicked && ShowZones && Img != null && Proj != null)
            {
                foreach (KeyValuePair<Rectangle, string> marker in _questMarkerHits)
                    if (marker.Key.Contains(e.Location))
                    {
                        ActivatedQuestName = marker.Value;
                        if (QuestMarkerActivated != null) QuestMarkerActivated(this, EventArgs.Empty);
                        break;
                    }
            }
            base.OnMouseUp(e);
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
                string txt = "";
                MapPoint hit = null;
                float best = 16f;
                if (Extracts != null)
                {
                    foreach (MapPoint p in Extracts)
                    {
                        if (!Shown(p)) continue;
                        PointF sp = ToScreen(p.X, p.Z);
                        float d = (float)Math.Sqrt((sp.X - e.X) * (sp.X - e.X) + (sp.Y - e.Y) * (sp.Y - e.Y));
                        if (d < best)
                        {
                            best = d;
                            txt = p.Name;
                            if (p.Requirement.Length > 0) txt += "  —  " + p.Requirement;
                            hit = p;
                        }
                    }
                }
                if (ShowBosses && Bosses != null)
                {
                    foreach (BossSpawn b in Bosses)
                    {
                        PointF sp = ToScreen(b.X, b.Z);
                        float d = (float)Math.Sqrt((sp.X - e.X) * (sp.X - e.X) + (sp.Y - e.Y) * (sp.Y - e.Y));
                        if (d < best)
                        {
                            best = d;
                            txt = b.Names;
                            if (b.Chance > 0) txt += "  ·  " + b.Chance.ToString(CultureInfo.InvariantCulture) + "%";
                            hit = null;
                        }
                    }
                }
                bool overQuest = false;
                if (ShowZones)
                    foreach (KeyValuePair<Rectangle, string> marker in _questMarkerHits)
                        if (marker.Key.Contains(e.Location))
                        {
                            txt = marker.Value + " · нажмите, чтобы открыть фото задания";
                            hit = null;
                            overQuest = true;
                            break;
                        }
                Cursor = overQuest ? Cursors.Hand : Cursors.Default;
                bool changed = !string.Equals(txt, HoverText) || hit != _hoverPt;
                if (hit != null && hit != _hoverPt) _hoverPos = e.Location;
                HoverText = txt;
                _hoverPt = hit;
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
            if (_hoverPt != null || HoverText.Length > 0)
            {
                _hoverPt = null;
                HoverText = "";
                if (Hover != null) Hover(this, EventArgs.Empty);
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            bool onMarker = false;
            if (ShowZones)
                foreach (KeyValuePair<Rectangle, string> marker in _questMarkerHits)
                    if (marker.Key.Contains(e.Location)) { onMarker = true; break; }
            if (e.Button == MouseButtons.Left && !onMarker) Fit();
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
