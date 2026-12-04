using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace OpenRaid
{
    // Loads the Wiki's own guide galleries on demand, without storing the images.
    class QuestGallery : Form
    {
        readonly FlowLayoutPanel _photos = new FlowLayoutPanel();
        readonly Label _status = new Label();
        readonly string _wiki;
        string _sourceWiki;
        class Photo { public string File, Caption, Url; }

        public static string FindWiki(string dataDir, string questId)
        {
            string path = Path.Combine(dataDir, "quest_wiki.tsv");
            if (!File.Exists(path)) return null;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] parts = line.Split('\t');
                if (parts.Length == 2 && parts[0] == questId && parts[1].StartsWith("https://escapefromtarkov.fandom.com/wiki/", StringComparison.Ordinal)) return parts[1];
            }
            return null;
        }
        public QuestGallery(string name, string wiki)
        {
            _wiki = wiki;
            _sourceWiki = wiki;
            Text = "Места задания — " + name;
            Size = new Size(920, 680); MinimumSize = new Size(520, 380);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Current.Bg; ForeColor = Theme.Current.Text;
            _status.Dock = DockStyle.Top; _status.Height = 66; _status.Padding = new Padding(14, 8, 14, 4);
            _status.Text = "Загружаем галерею Wiki…\nИзображения: Escape from Tarkov Wiki, CC BY-SA; скриншоты Escape from Tarkov.";
            Controls.Add(_photos); Controls.Add(_status);
            _photos.Dock = DockStyle.Fill; _photos.AutoScroll = true; _photos.Padding = new Padding(10);
            Shown += delegate { ThreadPool.QueueUserWorkItem(delegate { LoadGallery(); }); };
        }
        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            using (WebClient c = new WebClient())
            {
                c.Encoding = Encoding.UTF8;
                c.Headers[HttpRequestHeader.UserAgent] = "OpenRaid/1.0 (quest guide viewer)";
                return c.DownloadString(url);
            }
        }
        static string FileKey(string file)
        {
            int colon = file.IndexOf(':');
            return (colon >= 0 ? file.Substring(colon + 1) : file).Trim().Replace('_', ' ');
        }
        static List<Photo> ParseGallery(string source)
        {
            List<Photo> photos = new List<Photo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match gallery in Regex.Matches(source, @"<gallery\b[^>]*>([\s\S]*?)</gallery>", RegexOptions.IgnoreCase))
            {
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
                    string caption = part.Length > 1 ? Regex.Replace(part[1], "<[^>]+>|\\[\\[|\\]\\]", "") : key;
                    photos.Add(new Photo { File = "File:" + key, Caption = WebUtility.HtmlDecode(caption.Trim()) });
                    if (photos.Count >= 30) return photos;
                }
            }
            return photos;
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
        void LoadGallery()
        {
            try
            {
                JavaScriptSerializer json = new JavaScriptSerializer(); json.MaxJsonLength = 10000000;
                string title = Uri.UnescapeDataString(_wiki.Substring(_wiki.LastIndexOf('/') + 1)).Replace('_', ' ');
                string api = "https://escapefromtarkov.fandom.com/api.php?";
                List<Photo> photos = ParseGallery(PageText(json, api, title));
                bool translated = false;
                try
                {
                    string ruTitle = RussianTitle(json, api, title);
                    if (!string.IsNullOrEmpty(ruTitle))
                    {
                        string ruApi = "https://escapefromtarkov.fandom.com/ru/api.php?";
                        List<Photo> russian = ParseGallery(PageText(json, ruApi, ruTitle));
                        Dictionary<string, string> captions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (Photo photo in russian) if (!captions.ContainsKey(FileKey(photo.File))) captions.Add(FileKey(photo.File), photo.Caption);
                        if (photos.Count == 0 && russian.Count > 0) { photos = russian; api = ruApi; }
                        else foreach (Photo photo in photos)
                        {
                            string caption;
                            if (captions.TryGetValue(FileKey(photo.File), out caption) && caption.Length > 0)
                            { photo.Caption = caption; translated = true; }
                        }
                        if (russian.Count > 0)
                        {
                            _sourceWiki = "https://escapefromtarkov.fandom.com/ru/wiki/" + Uri.EscapeDataString(ruTitle.Replace(' ', '_'));
                            if (photos == russian) translated = true;
                        }
                    }
                }
                catch (Exception) { /* The English guide remains usable if the Russian wiki is unavailable. */ }
                if (photos.Count > 0)
                {
                    List<string> names = new List<string>(); foreach (Photo p in photos) names.Add(p.File);
                    string url = api + "action=query&prop=imageinfo&iiprop=url&iiurlwidth=640&format=json&titles=" + Uri.EscapeDataString(string.Join("|", names.ToArray()));
                    var data = (Dictionary<string, object>)json.DeserializeObject(Download(url));
                    var pages = (Dictionary<string, object>)((Dictionary<string, object>)data["query"])["pages"];
                    foreach (object value in pages.Values)
                    {
                        var page = (Dictionary<string, object>)value; object infos;
                        if (!page.TryGetValue("imageinfo", out infos)) continue;
                        var info = (Dictionary<string, object>)((object[])infos)[0];
                        string address = info.ContainsKey("thumburl") ? (string)info["thumburl"] : (string)info["url"];
                        Uri uri; if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.Host.EndsWith(".wikia.nocookie.net", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (Photo p in photos) if (string.Equals(FileKey(p.File), FileKey((string)page["title"]), StringComparison.OrdinalIgnoreCase)) p.Url = address;
                    }
                }
                if (IsDisposed || !IsHandleCreated) return;
                bool hasRussian = translated;
                BeginInvoke((MethodInvoker)delegate { ShowPhotos(photos, hasRussian); });
            }
            catch (Exception)
            {
                if (!IsDisposed && IsHandleCreated) try { BeginInvoke((MethodInvoker)delegate { ShowPhotos(new List<Photo>(), false); _status.Text = "Не удалось загрузить фотографии. Проверьте интернет или откройте страницу Wiki в браузере."; }); } catch (InvalidOperationException) { }
            }
        }
        static void OpenSource(string url)
        {
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception) { MessageBox.Show("Не удалось открыть браузер."); }
        }
        void ShowPhotos(List<Photo> photos, bool hasRussian)
        {
            _status.Text = (hasRussian ? "Нажмите на фото, чтобы увеличить · часть подписей может быть на английском" : "Нажмите на фото, чтобы увеличить · подписи Wiki на английском") +
                "\nEscape from Tarkov Wiki, CC BY-SA · скриншоты Escape from Tarkov";
            int count = 0;
            foreach (Photo p in photos)
            {
                if (p.Url == null) continue;
                Panel card = new Panel(); card.Width = 380; card.Height = 255; card.Margin = new Padding(6); card.BackColor = Theme.Current.Panel;
                PictureBox image = new PictureBox(); image.Dock = DockStyle.Fill; image.SizeMode = PictureBoxSizeMode.Zoom; image.BackColor = Color.Black;
                Label caption = new Label(); caption.Dock = DockStyle.Bottom; caption.Height = 42; caption.Padding = new Padding(8, 5, 8, 0); caption.Text = p.Caption; caption.ForeColor = Theme.Current.Text;
                card.Controls.Add(image); card.Controls.Add(caption); _photos.Controls.Add(card);
                image.Cursor = Cursors.Hand;
                string photoCaption = p.Caption;
                image.Click += delegate
                {
                    if (image.Image == null) return;
                    using (Form viewer = new Form())
                    using (Bitmap copy = new Bitmap(image.Image))
                    {
                        viewer.Text = photoCaption;
                        viewer.StartPosition = FormStartPosition.CenterParent;
                        viewer.Size = new Size(1000, 740);
                        viewer.MinimumSize = new Size(480, 360);
                        viewer.BackColor = Color.Black;
                        PictureBox large = new PictureBox();
                        large.Dock = DockStyle.Fill;
                        large.SizeMode = PictureBoxSizeMode.Zoom;
                        large.Image = copy;
                        viewer.Controls.Add(large);
                        viewer.ShowDialog(this);
                        large.Image = null;
                    }
                };
                image.LoadAsync(p.Url); count++;
            }
            if (count == 0) _status.Text = "В галерее этой страницы нет доступных фотографий. Откройте страницу Wiki для подробного описания.";
            LinkLabel link = new LinkLabel(); link.Text = "Открыть страницу задания в Wiki ↗"; link.Width = 300; link.Height = 35; link.LinkColor = Theme.Current.Accent;
            link.Click += delegate { OpenSource(_sourceWiki); };
            _photos.Controls.Add(link);
            if (_sourceWiki != _wiki)
            {
                LinkLabel original = new LinkLabel();
                original.Text = "Английская страница Wiki ↗"; original.Width = 270; original.Height = 35; original.LinkColor = Theme.Current.Accent;
                original.Click += delegate { OpenSource(_wiki); };
                _photos.Controls.Add(original);
            }
        }
    }
}
