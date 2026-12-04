using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace OpenRaid
{
    class QuestGallery : Form
    {
        readonly FlowLayoutPanel _photos = new FlowLayoutPanel();
        readonly Label _status = new Label();
        readonly string _questId;
        readonly string _wiki;
        readonly string _name;
        readonly string _objectiveHint;
        string _sourceWiki;

        public static string FindWiki(string dataDir, string questId)
        {
            string path = Path.Combine(dataDir, "quest_wiki.tsv");
            if (!File.Exists(path)) return null;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] parts = line.Split('\t');
                if (parts.Length >= 2 && parts[0] == questId && parts[1].StartsWith("https://escapefromtarkov.fandom.com/wiki/", StringComparison.Ordinal))
                    return parts[1];
            }
            return null;
        }

        public QuestGallery(string name, string wiki) : this("", name, wiki, "") { }

        public QuestGallery(string questId, string name, string wiki, string objectiveHint)
        {
            _questId = string.IsNullOrEmpty(questId) ? wiki : questId;
            _name = name ?? "";
            _wiki = wiki;
            _sourceWiki = wiki;
            _objectiveHint = objectiveHint ?? "";

            Text = "Места задания — " + _name;
            Size = new Size(940, 690);
            MinimumSize = new Size(520, 380);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Current.Bg;
            ForeColor = Theme.Current.Text;

            _status.Dock = DockStyle.Top;
            _status.Height = 60;
            _status.Padding = new Padding(14, 8, 14, 4);
            _status.Text = "Загружаем галерею Wiki…\nИзображения: Escape from Tarkov Wiki, CC BY-SA · кешируются локально для офлайн-доступа.";

            Controls.Add(_photos);
            Controls.Add(_status);
            _photos.Dock = DockStyle.Fill;
            _photos.AutoScroll = true;
            _photos.Padding = new Padding(10);
            Ui.ApplyDarkScrollbars(_photos);
            Ui.ApplyDarkWindow(this);

            Shown += delegate
            {
                WikiPhotoService.LoadGalleryAsync(_questId, _wiki, this, ShowResult);
            };
        }

        static void OpenSource(string url)
        {
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception) { MessageBox.Show("Не удалось открыть браузер."); }
        }

        void ShowResult(WikiGalleryResult res)
        {
            if (res == null || res.Photos.Count == 0)
            {
                _status.Text = (res != null && res.Error.Length > 0)
                    ? res.Error
                    : "В галерее этой страницы нет доступных фотографий. Откройте страницу Wiki.";
                AddLinks();
                return;
            }

            _sourceWiki = !string.IsNullOrEmpty(res.RuWikiUrl) ? res.RuWikiUrl : res.EnWikiUrl;
            List<WikiPhoto> ordered = string.IsNullOrEmpty(_objectiveHint)
                ? res.Photos
                : WikiPhotoService.RankPhotosForObjective(res.Photos, _objectiveHint, "", "");

            int ruCount = 0;
            for (int i = 0; i < ordered.Count; i++) if (ordered[i].IsRussian) ruCount++;

            _status.Text = (ruCount > 0
                ? "Нажмите на фото для увеличения и навигации · подписи RU/EN указаны на карточках"
                : "Нажмите на фото для увеличения · подписи Wiki на английском языке") +
                (res.FromCache ? " · загружено из офлайн-кеша" : "") +
                "\nEscape from Tarkov Wiki, CC BY-SA · скриншоты Escape from Tarkov";

            for (int i = 0; i < ordered.Count; i++)
            {
                WikiPhoto p = ordered[i];
                int photoIndex = i;
                Panel card = new Panel();
                card.Width = 400;
                card.Height = 276;
                card.Margin = new Padding(6);
                card.BackColor = Theme.Current.Panel;

                PictureBox image = new PictureBox();
                image.Dock = DockStyle.Fill;
                image.SizeMode = PictureBoxSizeMode.Zoom;
                image.BackColor = Color.Black;
                image.Cursor = Cursors.Hand;

                Label caption = new Label();
                caption.Dock = DockStyle.Bottom;
                caption.Height = 50;
                caption.Padding = new Padding(8, 5, 8, 4);
                caption.Text = (p.IsRussian ? "[RU] " : "[EN] ") + p.Caption;
                caption.ForeColor = Theme.Current.Text;
                caption.AutoEllipsis = true;

                card.Controls.Add(image);
                card.Controls.Add(caption);
                _photos.Controls.Add(card);

                image.Click += delegate
                {
                    using (PhotoLightboxForm lb = new PhotoLightboxForm(_name, ordered, photoIndex, _sourceWiki))
                        lb.ShowDialog(this);
                };

                Image cached = WikiPhotoService.GetCachedImage(p.Url);
                if (cached != null) image.Image = cached;
                else
                {
                    PictureBox target = image;
                    WikiPhotoService.LoadImageAsync(p.Url, this, delegate(Image got)
                    {
                        if (!target.IsDisposed && got != null) target.Image = got;
                    });
                }
            }
            AddLinks();
        }

        void AddLinks()
        {
            LinkLabel link = new LinkLabel();
            link.Text = "Открыть страницу задания в Wiki ↗";
            link.Width = 300;
            link.Height = 35;
            link.Margin = new Padding(8, 12, 8, 8);
            link.LinkColor = Theme.Current.Accent;
            link.Click += delegate { OpenSource(_sourceWiki); };
            _photos.Controls.Add(link);

            if (!string.IsNullOrEmpty(_wiki) && _sourceWiki != _wiki)
            {
                LinkLabel original = new LinkLabel();
                original.Text = "Английская страница Wiki ↗";
                original.Width = 270;
                original.Height = 35;
                original.Margin = new Padding(8, 12, 8, 8);
                original.LinkColor = Theme.Current.Accent;
                original.Click += delegate { OpenSource(_wiki); };
                _photos.Controls.Add(original);
            }
        }
    }
}
