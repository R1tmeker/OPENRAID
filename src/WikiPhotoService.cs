using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace OpenRaid
{
    class WikiPhoto
    {
        public string File = "";
        public string Caption = "";
        public string Section = "";
        public string Url = "";
        public bool IsRussian;
    }

    class WikiGalleryResult
    {
        public string QuestId = "";
        public string EnWikiUrl = "";
        public string RuWikiUrl = "";
        public bool FromCache;
        public string Error = "";
        public List<WikiPhoto> Photos = new List<WikiPhoto>();
    }

    static class WikiPhotoService
    {
        static readonly Dictionary<string, Image> MemImages = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        static readonly Queue<string> MemOrder = new Queue<string>();
        static readonly Dictionary<string, WikiGalleryResult> MemGalleries = new Dictionary<string, WikiGalleryResult>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();
        const int MaxMemImages = 64;

        static string CacheDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRaid", "wiki_cache");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static string GalleryCachePath(string questId)
        {
            return Path.Combine(CacheDir, "quest_" + SanitizeId(questId) + ".json");
        }

        static string ImageCachePath(string url)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(url ?? ""));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return Path.Combine(CacheDir, "img_" + sb.ToString() + ".jpg");
            }
        }

        static string SanitizeId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "unknown";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "unknown";
        }

        public static string FindWiki(DataStore data, string questId)
        {
            Quest q = data != null ? data.FindQuest(questId) : null;
            if (q != null && q.Requirements != null && !string.IsNullOrEmpty(q.Requirements.WikiUrl))
                return q.Requirements.WikiUrl;
            if (data != null)
                return QuestGallery.FindWiki(data.DataDir, questId);
            return null;
        }

        public static void LoadGalleryAsync(string questId, string wikiUrl, Control owner, Action<WikiGalleryResult> done)
        {
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(wikiUrl))
            {
                if (done != null) done(new WikiGalleryResult { QuestId = questId ?? "", Error = "Ссылка на Wiki не найдена." });
                return;
            }
            lock (Sync)
            {
                WikiGalleryResult mem;
                if (MemGalleries.TryGetValue(questId, out mem))
                {
                    if (done != null) done(mem);
                    return;
                }
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                WikiGalleryResult res = LoadGallerySync(questId, wikiUrl);
                if (owner != null && !owner.IsDisposed && owner.IsHandleCreated)
                {
                    try
                    {
                        owner.BeginInvoke((MethodInvoker)delegate
                        {
                            if (!owner.IsDisposed && done != null) done(res);
                        });
                    }
                    catch { }
                }
            });
        }

        public static WikiGalleryResult LoadGallerySync(string questId, string wikiUrl)
        {
            WikiGalleryResult cached = ReadGalleryCache(questId);
            if (cached != null && cached.Photos.Count > 0)
            {
                lock (Sync) MemGalleries[questId] = cached;
                return cached;
            }

            WikiGalleryResult res = new WikiGalleryResult();
            res.QuestId = questId;
            res.EnWikiUrl = wikiUrl;
            res.RuWikiUrl = "";

            try
            {
                JavaScriptSerializer json = new JavaScriptSerializer();
                json.MaxJsonLength = 10000000;
                string title = Uri.UnescapeDataString(wikiUrl.Substring(wikiUrl.LastIndexOf('/') + 1)).Replace('_', ' ');
                string api = "https://escapefromtarkov.fandom.com/api.php?";
                List<WikiPhoto> photos = ParseWikitextPhotos(PageText(json, api, title));

                try
                {
                    string ruTitle = RussianTitle(json, api, title);
                    if (!string.IsNullOrEmpty(ruTitle))
                    {
                        string ruApi = "https://escapefromtarkov.fandom.com/ru/api.php?";
                        List<WikiPhoto> russian = ParseWikitextPhotos(PageText(json, ruApi, ruTitle));
                        Dictionary<string, WikiPhoto> byFile = new Dictionary<string, WikiPhoto>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < russian.Count; i++)
                        {
                            string k = FileKey(russian[i].File);
                            if (!byFile.ContainsKey(k)) byFile[k] = russian[i];
                        }
                        if (photos.Count == 0 && russian.Count > 0)
                        {
                            photos = russian;
                            api = ruApi;
                            for (int i = 0; i < photos.Count; i++) photos[i].IsRussian = true;
                        }
                        else
                        {
                            for (int i = 0; i < photos.Count; i++)
                            {
                                WikiPhoto ruMatch;
                                if (byFile.TryGetValue(FileKey(photos[i].File), out ruMatch) && !string.IsNullOrEmpty(ruMatch.Caption))
                                {
                                    photos[i].Caption = ruMatch.Caption;
                                    if (!string.IsNullOrEmpty(ruMatch.Section)) photos[i].Section = ruMatch.Section;
                                    photos[i].IsRussian = true;
                                }
                                else
                                {
                                    photos[i].IsRussian = ContainsCyrillic(photos[i].Caption);
                                }
                            }
                        }
                        if (russian.Count > 0)
                            res.RuWikiUrl = "https://escapefromtarkov.fandom.com/ru/wiki/" + Uri.EscapeDataString(ruTitle.Replace(' ', '_'));
                    }
                }
                catch { }

                if (photos.Count > 0)
                {
                    List<string> names = new List<string>();
                    for (int i = 0; i < photos.Count; i++) names.Add(photos[i].File);
                    string url = api + "action=query&prop=imageinfo&iiprop=url&iiurlwidth=960&format=json&titles=" + Uri.EscapeDataString(string.Join("|", names.ToArray()));
                    var data = (Dictionary<string, object>)json.DeserializeObject(Download(url));
                    var pages = (Dictionary<string, object>)((Dictionary<string, object>)data["query"])["pages"];
                    foreach (object value in pages.Values)
                    {
                        var page = (Dictionary<string, object>)value;
                        object infos;
                        if (!page.TryGetValue("imageinfo", out infos)) continue;
                        var info = (Dictionary<string, object>)((object[])infos)[0];
                        string address = info.ContainsKey("thumburl") ? (string)info["thumburl"] : (string)info["url"];
                        Uri uri;
                        if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.Host.EndsWith(".wikia.nocookie.net", StringComparison.OrdinalIgnoreCase)) continue;
                        string pageTitle = (string)page["title"];
                        for (int i = 0; i < photos.Count; i++)
                            if (string.Equals(FileKey(photos[i].File), FileKey(pageTitle), StringComparison.OrdinalIgnoreCase))
                                photos[i].Url = address;
                    }
                }

                for (int i = 0; i < photos.Count; i++)
                {
                    if (!string.IsNullOrEmpty(photos[i].Url))
                    {
                        if (!photos[i].IsRussian) photos[i].IsRussian = ContainsCyrillic(photos[i].Caption);
                        res.Photos.Add(photos[i]);
                    }
                }
                if (res.Photos.Count > 0)
                {
                    WriteGalleryCache(res);
                    lock (Sync) MemGalleries[questId] = res;
                }
            }
            catch (Exception)
            {
                if (cached != null) return cached;
                res.Error = "Не удалось загрузить фотографии Wiki (нет сети или страница недоступна).";
            }
            return res;
        }

        public static Image GetCachedImage(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (Sync)
            {
                Image img;
                if (MemImages.TryGetValue(url, out img)) return img;
            }
            string path = ImageCachePath(url);
            if (!File.Exists(path)) return null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    Image copy = new Bitmap(src);
                    StoreMemImage(url, copy);
                    return copy;
                }
            }
            catch { return null; }
        }

        public static void LoadImageAsync(string url, Control owner, Action<Image> done)
        {
            if (string.IsNullOrEmpty(url)) { if (done != null) done(null); return; }
            Image cached = GetCachedImage(url);
            if (cached != null)
            {
                if (done != null) done(cached);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                Image img = null;
                try
                {
                    // A missing or unreadable cache entry must be downloaded again.
                    // Validate bytes before replacing it, so an HTML error cannot poison the cache.
                    string path = ImageCachePath(url);
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    byte[] bytes;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "OpenRaid/1.0";
                        bytes = wc.DownloadData(url);
                    }
                    using (MemoryStream stream = new MemoryStream(bytes))
                    using (Image src = Image.FromStream(stream)) img = new Bitmap(src);
                    StoreMemImage(url, img);
                    try
                    {
                        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".part";
                        File.WriteAllBytes(tmp, bytes);
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                    }
                    catch (IOException) { /* Another request may have populated the cache. */ }
                    catch (UnauthorizedAccessException) { /* Still display the downloaded image. */ }
                }
                catch { }
                if (owner != null && !owner.IsDisposed && owner.IsHandleCreated)
                {
                    try
                    {
                        owner.BeginInvoke((MethodInvoker)delegate
                        {
                            if (!owner.IsDisposed && done != null) done(img);
                        });
                    }
                    catch { }
                }
            });
        }

        static void StoreMemImage(string url, Image copy)
        {
            lock (Sync)
            {
                if (MemImages.ContainsKey(url)) return;
                MemImages[url] = copy;
                MemOrder.Enqueue(url);
                while (MemOrder.Count > MaxMemImages)
                {
                    string old = MemOrder.Dequeue();
                    Image gone;
                    if (old != url && MemImages.TryGetValue(old, out gone))
                    {
                        MemImages.Remove(old);
                        try { gone.Dispose(); } catch { }
                    }
                }
            }
        }

        public static List<WikiPhoto> RankPhotosForObjective(List<WikiPhoto> photos, string objectiveText, string zoneId, string landmark)
        {
            List<WikiPhoto> list = new List<WikiPhoto>();
            if (photos == null || photos.Count == 0) return list;
            list.AddRange(photos);
            string query = ((objectiveText ?? "") + " " + (zoneId ?? "") + " " + (landmark ?? "")).ToLowerInvariant();
            if (query.Trim().Length == 0) return list;

            List<string> tokens = new List<string>();
            foreach (Match m in Regex.Matches(query, @"[a-zа-яё0-9]{3,}", RegexOptions.IgnoreCase))
                tokens.Add(m.Value);

            // Ordinal / fuel hints
            bool want1 = query.Contains("перв") || query.Contains("fuel1") || query.Contains(" 1 ");
            bool want2 = query.Contains("втор") || query.Contains("fuel2") || query.Contains(" 2 ");
            bool want3 = query.Contains("трет") || query.Contains("fuel3") || query.Contains(" 3 ");
            bool want4 = query.Contains("четв") || query.Contains("fuel4") || query.Contains(" 4 ");

            Dictionary<WikiPhoto, int> scores = new Dictionary<WikiPhoto, int>();
            for (int i = 0; i < list.Count; i++)
            {
                WikiPhoto p = list[i];
                string hay = ((p.Caption ?? "") + " " + (p.Section ?? "") + " " + FileKey(p.File)).ToLowerInvariant();
                int sc = 0;
                for (int t = 0; t < tokens.Count; t++)
                {
                    string tok = tokens[t];
                    if (tok.Length >= 4 && hay.Contains(tok)) sc += 3;
                    else if (tok.Length == 3 && Regex.IsMatch(tok, @"^\d+$") && hay.Contains(tok)) sc += 8; // room numbers like 206, 306, 114
                }
                if (want1 && (hay.Contains("1") || hay.Contains("перв") || hay.Contains("first"))) sc += 5;
                if (want2 && (hay.Contains("2") || hay.Contains("втор") || hay.Contains("second"))) sc += 5;
                if (want3 && (hay.Contains("3") || hay.Contains("трет") || hay.Contains("third"))) sc += 5;
                if (want4 && (hay.Contains("4") || hay.Contains("четв") || hay.Contains("fourth"))) sc += 5;
                scores[p] = sc;
            }
            list.Sort(delegate(WikiPhoto a, WikiPhoto b) { return scores[b].CompareTo(scores[a]); });
            return list;
        }

        static bool ContainsCyrillic(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] >= '\u0400' && s[i] <= '\u04FF') return true;
            return false;
        }

        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (WebClient c = new WebClient())
            {
                c.Encoding = Encoding.UTF8;
                c.Headers[HttpRequestHeader.UserAgent] = "OpenRaid/1.0 (quest guide viewer)";
                return c.DownloadString(url);
            }
        }

        public static string FileKey(string file)
        {
            if (string.IsNullOrEmpty(file)) return "";
            int colon = file.IndexOf(':');
            return (colon >= 0 ? file.Substring(colon + 1) : file).Trim().Replace('_', ' ');
        }

        static List<WikiPhoto> ParseWikitextPhotos(string source)
        {
            List<WikiPhoto> photos = new List<WikiPhoto>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(source)) return photos;

            // Parse galleries with nearest preceding heading
            foreach (Match gallery in Regex.Matches(source, @"<gallery\b[^>]*>([\s\S]*?)</gallery>", RegexOptions.IgnoreCase))
            {
                string sec = NearestHeading(source, gallery.Index);
                foreach (string raw in gallery.Groups[1].Value.Split('\n'))
                {
                    string line = raw.Trim();
                    if (!line.StartsWith("File:", StringComparison.OrdinalIgnoreCase) &&
                        !line.StartsWith("Файл:", StringComparison.OrdinalIgnoreCase) &&
                        !line.StartsWith("Image:", StringComparison.OrdinalIgnoreCase)) continue;
                    string[] part = line.Split('|');
                    string file = line.Substring(0, line.IndexOf('|') >= 0 ? line.IndexOf('|') : line.Length).Trim();
                    string key = FileKey(file);
                    if (!seen.Add(key)) continue;
                    string caption = part.Length > 1 ? Regex.Replace(part[part.Length - 1], "<[^>]+>|\\[\\[|\\]\\]", "") : key;
                    photos.Add(new WikiPhoto { File = "File:" + key, Caption = WebUtility.HtmlDecode(caption.Trim()), Section = sec });
                    if (photos.Count >= 32) return photos;
                }
            }
            return photos;
        }

        static string NearestHeading(string source, int index)
        {
            string head = "";
            foreach (Match m in Regex.Matches(source.Substring(0, Math.Min(source.Length, index)), @"==+\s*([^=\n]+?)\s*==+"))
                head = m.Groups[1].Value.Trim();
            return head;
        }

        static string PageText(JavaScriptSerializer json, string api, string title)
        {
            var parsed = (Dictionary<string, object>)json.DeserializeObject(Download(api + "action=parse&prop=wikitext&format=json&page=" + Uri.EscapeDataString(title)));
            return (string)((Dictionary<string, object>)((Dictionary<string, object>)parsed["parse"])["wikitext"])["*"];
        }

        static string RussianTitle(JavaScriptSerializer json, string api, string title)
        {
            var response = (Dictionary<string, object>)json.DeserializeObject(Download(api + "action=query&prop=langlinks&lllang=ru&format=json&titles=" + Uri.EscapeDataString(title)));
            var pages = (Dictionary<string, object>)((Dictionary<string, object>)response["query"])["pages"];
            foreach (object value in pages.Values)
            {
                var page = (Dictionary<string, object>)value; object links;
                if (!page.TryGetValue("langlinks", out links)) continue;
                foreach (object link in (object[])links)
                {
                    var entry = (Dictionary<string, object>)link;
                    if ((string)entry["lang"] == "ru") return (string)entry["*"];
                }
            }
            return null;
        }

        static WikiGalleryResult ReadGalleryCache(string questId)
        {
            try
            {
                string path = GalleryCachePath(questId);
                if (!File.Exists(path)) return null;
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                if (root == null) return null;
                WikiGalleryResult res = new WikiGalleryResult();
                res.QuestId = questId;
                res.FromCache = true;
                res.EnWikiUrl = root.ContainsKey("en") ? (root["en"] as string ?? "") : "";
                res.RuWikiUrl = root.ContainsKey("ru") ? (root["ru"] as string ?? "") : "";
                object[] items = root.ContainsKey("photos") ? root["photos"] as object[] : null;
                if (items != null)
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        Dictionary<string, object> p = items[i] as Dictionary<string, object>;
                        if (p == null) continue;
                        WikiPhoto wp = new WikiPhoto();
                        wp.File = p.ContainsKey("f") ? (p["f"] as string ?? "") : "";
                        wp.Caption = p.ContainsKey("c") ? (p["c"] as string ?? "") : "";
                        wp.Section = p.ContainsKey("s") ? (p["s"] as string ?? "") : "";
                        wp.Url = p.ContainsKey("u") ? (p["u"] as string ?? "") : "";
                        wp.IsRussian = p.ContainsKey("ru") && Convert.ToBoolean(p["ru"], CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(wp.Url)) res.Photos.Add(wp);
                    }
                }
                return res;
            }
            catch { return null; }
        }

        static void WriteGalleryCache(WikiGalleryResult res)
        {
            try
            {
                List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                for (int i = 0; i < res.Photos.Count; i++)
                {
                    WikiPhoto wp = res.Photos[i];
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["f"] = wp.File;
                    d["c"] = wp.Caption;
                    d["s"] = wp.Section;
                    d["u"] = wp.Url;
                    d["ru"] = wp.IsRussian;
                    list.Add(d);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["en"] = res.EnWikiUrl;
                root["ru"] = res.RuWikiUrl;
                root["photos"] = list;
                JavaScriptSerializer js = new JavaScriptSerializer();
                SafeFile.Write(GalleryCachePath(res.QuestId), js.Serialize(root), false);
            }
            catch { }
        }
    }

    class PhotoLightboxForm : Form
    {
        readonly List<WikiPhoto> _photos;
        readonly string _sourceUrl;
        int _index;
        Image _current;
        float _zoom = 1f;
        PointF _offset = PointF.Empty;
        bool _needFit = true;
        bool _drag;
        Point _dragStart;
        PointF _offsetStart;
        readonly Panel _canvas;
        readonly Label _caption;
        readonly Label _counter;

        public PhotoLightboxForm(string title, List<WikiPhoto> photos, int startIndex, string sourceUrl)
        {
            _photos = photos ?? new List<WikiPhoto>();
            _index = Math.Max(0, Math.Min(startIndex, Math.Max(0, _photos.Count - 1)));
            _sourceUrl = sourceUrl ?? "";

            Text = title + " — просмотр фото";
            Size = new Size(1060, 760);
            MinimumSize = new Size(540, 400);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(10, 12, 14);
            ForeColor = Theme.Current.Text;
            KeyPreview = true;

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.BackColor = Theme.Current.Panel;
            bar.Padding = new Padding(10, 6, 10, 6);
            Controls.Add(bar);

            Button prev = Ui.Button("◀ Пред.", 84); prev.Dock = DockStyle.Left; prev.Click += delegate { Step(-1); };
            Button next = Ui.Button("След. ▶", 84); next.Dock = DockStyle.Left; next.Click += delegate { Step(1); };
            _counter = Ui.Label("1 / 1", 9f, Theme.Current.Muted, true);
            _counter.Dock = DockStyle.Left; _counter.AutoSize = false; _counter.Width = 76; _counter.TextAlign = ContentAlignment.MiddleCenter;

            Button zout = Ui.Button("−", 34); zout.Dock = DockStyle.Right; zout.Click += delegate { ZoomBy(1f / 1.25f, new Point(_canvas.Width / 2, _canvas.Height / 2)); };
            Button z100 = Ui.Button("100%", 60); z100.Dock = DockStyle.Right; z100.Click += delegate { SetZoom100(); };
            Button zfit = Ui.Button("Вписать", 78); zfit.Dock = DockStyle.Right; zfit.Click += delegate { _needFit = true; Fit(); };
            Button zin = Ui.Button("+", 34); zin.Dock = DockStyle.Right; zin.Click += delegate { ZoomBy(1.25f, new Point(_canvas.Width / 2, _canvas.Height / 2)); };

            bar.Controls.Add(next);
            bar.Controls.Add(_counter);
            bar.Controls.Add(prev);
            bar.Controls.Add(zfit);
            bar.Controls.Add(z100);
            bar.Controls.Add(zin);
            bar.Controls.Add(zout);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 56;
            footer.BackColor = Theme.Current.Panel;
            footer.Padding = new Padding(12, 6, 12, 6);
            Controls.Add(footer);

            if (!string.IsNullOrEmpty(_sourceUrl))
            {
                LinkLabel wikiLink = new LinkLabel();
                wikiLink.Text = "Открыть источник в Wiki ↗";
                wikiLink.Dock = DockStyle.Right;
                wikiLink.Width = 210;
                wikiLink.TextAlign = ContentAlignment.MiddleRight;
                wikiLink.LinkColor = Theme.Current.Accent;
                wikiLink.Click += delegate { try { System.Diagnostics.Process.Start(_sourceUrl); } catch { } };
                footer.Controls.Add(wikiLink);
            }

            _caption = new Label();
            _caption.Dock = DockStyle.Fill;
            _caption.ForeColor = Theme.Current.Text;
            _caption.Font = UiFonts.Regular(9.5f);
            _caption.TextAlign = ContentAlignment.MiddleLeft;
            _caption.AutoEllipsis = true;
            footer.Controls.Add(_caption);

            _canvas = new Panel();
            _canvas.Dock = DockStyle.Fill;
            _canvas.BackColor = Color.FromArgb(10, 12, 14);
            Ui.SetDoubleBuffered(_canvas);
            Controls.Add(_canvas);
            _canvas.BringToFront();

            _canvas.Paint += PaintCanvas;
            _canvas.Resize += delegate { if (_needFit) Fit(); else _canvas.Invalidate(); };
            _canvas.MouseWheel += delegate(object s, MouseEventArgs e) { ZoomBy(e.Delta > 0 ? 1.2f : 1f / 1.2f, e.Location); };
            _canvas.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { _drag = true; _dragStart = e.Location; _offsetStart = _offset; _canvas.Cursor = Cursors.SizeAll; }
            };
            _canvas.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_drag) { _offset = new PointF(_offsetStart.X + (e.X - _dragStart.X), _offsetStart.Y + (e.Y - _dragStart.Y)); _needFit = false; _canvas.Invalidate(); }
            };
            _canvas.MouseUp += delegate { _drag = false; _canvas.Cursor = Cursors.Default; };
            _canvas.MouseDoubleClick += delegate { _needFit = true; Fit(); };

            LoadCurrent();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Left) { Step(-1); return true; }
            if (keyData == Keys.Right) { Step(1); return true; }
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.Oemplus || keyData == Keys.Add) { ZoomBy(1.25f, new Point(_canvas.Width / 2, _canvas.Height / 2)); return true; }
            if (keyData == Keys.OemMinus || keyData == Keys.Subtract) { ZoomBy(1f / 1.25f, new Point(_canvas.Width / 2, _canvas.Height / 2)); return true; }
            if (keyData == Keys.D0 || keyData == Keys.NumPad0) { _needFit = true; Fit(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Step(int delta)
        {
            if (_photos.Count <= 1) return;
            _index = (_index + delta + _photos.Count) % _photos.Count;
            LoadCurrent();
        }

        void LoadCurrent()
        {
            if (_photos.Count == 0) return;
            WikiPhoto wp = _photos[_index];
            _counter.Text = (_index + 1) + " / " + _photos.Count;
            string langTag = wp.IsRussian ? "[RU]" : "[EN — оригинал]";
            _caption.Text = langTag + "  " + wp.Caption;
            _current = WikiPhotoService.GetCachedImage(wp.Url);
            _needFit = true;
            Fit();
            if (_current == null)
            {
                int captured = _index;
                WikiPhotoService.LoadImageAsync(wp.Url, this, delegate(Image img)
                {
                    if (_index == captured && img != null) { _current = img; _needFit = true; Fit(); }
                });
            }
        }

        void Fit()
        {
            if (_current == null || _canvas.Width < 10 || _canvas.Height < 10) { _canvas.Invalidate(); return; }
            _zoom = Math.Min((float)_canvas.Width / _current.Width, (float)_canvas.Height / _current.Height) * 0.96f;
            _offset = new PointF((_canvas.Width - _current.Width * _zoom) / 2f, (_canvas.Height - _current.Height * _zoom) / 2f);
            _canvas.Invalidate();
        }

        void SetZoom100()
        {
            if (_current == null) return;
            _needFit = false;
            _zoom = 1f;
            _offset = new PointF((_canvas.Width - _current.Width) / 2f, (_canvas.Height - _current.Height) / 2f);
            _canvas.Invalidate();
        }

        void ZoomBy(float factor, Point anchor)
        {
            if (_current == null) return;
            _needFit = false;
            float old = _zoom;
            float nz = Math.Max(0.25f, Math.Min(8f, old * factor));
            float ix = (anchor.X - _offset.X) / old;
            float iy = (anchor.Y - _offset.Y) / old;
            _zoom = nz;
            _offset = new PointF(anchor.X - ix * nz, anchor.Y - iy * nz);
            _canvas.Invalidate();
        }

        void PaintCanvas(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(10, 12, 14));
            if (_current == null)
            {
                TextRenderer.DrawText(g, "Загрузка изображения…", UiFonts.Regular(10f), _canvas.ClientRectangle, Theme.Current.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            g.InterpolationMode = _zoom < 2f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.DrawImage(_current, new RectangleF(_offset.X, _offset.Y, _current.Width * _zoom, _current.Height * _zoom));
        }
    }

    class PointPhotoPanel : Panel
    {
        List<WikiPhoto> _photos = new List<WikiPhoto>();
        int _index;
        Image _img;
        string _title = "";
        string _sourceUrl = "";
        string _enUrl = "";
        bool _loading;
        string _emptyMessage = "Фотографии для этой точки отсутствуют.";

        readonly PictureBox _pic;
        readonly Label _caption, _langBadge, _counter;
        readonly Button _prev, _next;
        readonly LinkLabel _wikiLink, _enLink;

        public PointPhotoPanel()
        {
            BackColor = Theme.Current.PanelAlt;
            Height = 276;
            Padding = new Padding(8);

            _pic = new PictureBox();
            _pic.Dock = DockStyle.Top;
            _pic.Height = 166;
            _pic.SizeMode = PictureBoxSizeMode.Zoom;
            _pic.BackColor = Color.FromArgb(12, 14, 16);
            _pic.Cursor = Cursors.Hand;
            _pic.Paint += PaintEmptyOverlay;
            _pic.Click += delegate { OpenLightbox(); };

            Panel nav = new Panel();
            nav.Dock = DockStyle.Top;
            nav.Height = 28;
            nav.Padding = new Padding(0, 4, 0, 0);

            _prev = Ui.Button("◀", 30); _prev.Height = 22; _prev.Dock = DockStyle.Left; _prev.Click += delegate { Step(-1); };
            _next = Ui.Button("▶", 30); _next.Height = 22; _next.Dock = DockStyle.Left; _next.Click += delegate { Step(1); };
            _counter = Ui.Label("", 8f, Theme.Current.Muted, true);
            _counter.Dock = DockStyle.Left; _counter.AutoSize = false; _counter.Width = 54; _counter.TextAlign = ContentAlignment.MiddleCenter;

            _langBadge = Ui.Label("", 7.8f, Theme.Current.Accent, true);
            _langBadge.Dock = DockStyle.Right; _langBadge.AutoSize = false; _langBadge.Width = 115; _langBadge.TextAlign = ContentAlignment.MiddleRight;

            nav.Controls.Add(_next);
            nav.Controls.Add(_counter);
            nav.Controls.Add(_prev);
            nav.Controls.Add(_langBadge);

            _caption = new Label();
            _caption.Dock = DockStyle.Top;
            _caption.Height = 36;
            _caption.ForeColor = Theme.Current.Text;
            _caption.Font = UiFonts.Regular(8.3f);
            _caption.AutoEllipsis = true;
            _caption.Padding = new Padding(0, 3, 0, 0);

            Panel links = new Panel();
            links.Dock = DockStyle.Top;
            links.Height = 22;

            _wikiLink = new LinkLabel();
            _wikiLink.Text = "Wiki ↗";
            _wikiLink.Dock = DockStyle.Left;
            _wikiLink.Width = 135;
            _wikiLink.LinkColor = Theme.Current.Accent;
            _wikiLink.Font = UiFonts.Regular(8.2f);
            _wikiLink.Click += delegate { OpenUrl(_sourceUrl); };

            _enLink = new LinkLabel();
            _enLink.Text = "EN оригинал ↗";
            _enLink.Dock = DockStyle.Right;
            _enLink.Width = 110;
            _enLink.TextAlign = ContentAlignment.MiddleRight;
            _enLink.LinkColor = Theme.Current.Muted;
            _enLink.Font = UiFonts.Regular(8.2f);
            _enLink.Click += delegate { OpenUrl(_enUrl); };

            links.Controls.Add(_wikiLink);
            links.Controls.Add(_enLink);

            Controls.Add(links);
            Controls.Add(_caption);
            Controls.Add(nav);
            Controls.Add(_pic);
            UpdateView();
        }

        public void ShowEmpty(string message)
        {
            _loading = false;
            _photos.Clear();
            _img = null;
            _pic.Image = null;
            _sourceUrl = "";
            _enUrl = "";
            _emptyMessage = message ?? "Фотографии недоступны.";
            UpdateView();
        }

        public void LoadForQuestObjective(DataStore data, string questId, string title, string objectiveText, string zoneId, string landmark)
        {
            _title = title ?? "";
            string wiki = WikiPhotoService.FindWiki(data, questId);
            if (string.IsNullOrEmpty(wiki))
            {
                ShowEmpty("Для этого задания нет ссылки на Wiki-гайд.");
                return;
            }
            _loading = true;
            _photos.Clear();
            _img = null;
            _pic.Image = null;
            _sourceUrl = wiki;
            _enUrl = "";
            _emptyMessage = "Загрузка фото из Wiki…";
            UpdateView();

            string expectedQuest = questId;
            WikiPhotoService.LoadGalleryAsync(questId, wiki, this, delegate(WikiGalleryResult res)
            {
                if (_title != (title ?? "")) return;
                _loading = false;
                if (res == null || res.Photos.Count == 0)
                {
                    _sourceUrl = wiki;
                    _emptyMessage = res != null && res.Error.Length > 0 ? res.Error : "В галерее Wiki нет фотографий для этой точки.";
                    UpdateView();
                    return;
                }
                _photos = WikiPhotoService.RankPhotosForObjective(res.Photos, objectiveText, zoneId, landmark);
                _index = 0;
                _sourceUrl = !string.IsNullOrEmpty(res.RuWikiUrl) ? res.RuWikiUrl : res.EnWikiUrl;
                _enUrl = (!string.IsNullOrEmpty(res.RuWikiUrl) && res.RuWikiUrl != res.EnWikiUrl) ? res.EnWikiUrl : "";
                LoadCurrentPhoto();
            });
        }

        void Step(int d)
        {
            if (_photos.Count <= 1) return;
            _index = (_index + d + _photos.Count) % _photos.Count;
            LoadCurrentPhoto();
        }

        void LoadCurrentPhoto()
        {
            if (_photos.Count == 0) { UpdateView(); return; }
            WikiPhoto wp = _photos[_index];
            _img = WikiPhotoService.GetCachedImage(wp.Url);
            _pic.Image = _img;
            UpdateView();
            if (_img == null)
            {
                int captured = _index;
                string url = wp.Url;
                WikiPhotoService.LoadImageAsync(url, this, delegate(Image img)
                {
                    if (_index == captured && _photos.Count > captured && _photos[captured].Url == url)
                    {
                        _img = img;
                        _pic.Image = img;
                        if (img == null)
                            _caption.Text = "Не удалось загрузить фото. Источник может быть недоступен — откройте страницу Wiki по ссылке ниже.";
                        _pic.Invalidate();
                    }
                });
            }
        }

        void UpdateView()
        {
            bool has = _photos.Count > 0;
            _prev.Enabled = _photos.Count > 1;
            _next.Enabled = _photos.Count > 1;
            _counter.Text = has ? (_index + 1) + " / " + _photos.Count : "0 / 0";
            if (has)
            {
                WikiPhoto wp = _photos[_index];
                _caption.Text = wp.Caption;
                _langBadge.Text = wp.IsRussian ? "Подпись: RU" : "Подпись: EN (ориг.)";
                _langBadge.ForeColor = wp.IsRussian ? Theme.Current.Good : Theme.Current.Warn;
            }
            else
            {
                _caption.Text = _loading ? "Загружаем фотографии…" : _emptyMessage;
                _langBadge.Text = "";
            }
            _wikiLink.Visible = !string.IsNullOrEmpty(_sourceUrl);
            _enLink.Visible = !string.IsNullOrEmpty(_enUrl);
            _pic.Invalidate();
        }

        void PaintEmptyOverlay(object sender, PaintEventArgs e)
        {
            if (_pic.Image != null) return;
            TextRenderer.DrawText(e.Graphics, _loading ? "Загрузка фото…" : _emptyMessage, UiFonts.Regular(8.5f),
                _pic.ClientRectangle, Theme.Current.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }

        void OpenLightbox()
        {
            if (_photos.Count == 0) return;
            using (PhotoLightboxForm lb = new PhotoLightboxForm(_title, _photos, _index, _sourceUrl))
                lb.ShowDialog(FindForm());
        }

        static void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { System.Diagnostics.Process.Start(url); } catch { }
        }
    }
}
