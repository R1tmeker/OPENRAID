using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using OpenRaid;
class GalleryCheck {
 [STAThread] static void Main() {
  Theme.Current = Theme.Get("olive");
  string url = QuestGallery.FindWiki("data", "657315df034d76585f032e01");
  if (url == null || !url.EndsWith("Shooting_Cans")) throw new Exception("quest link");
  var form = new QuestGallery("Test", url); form.Show();
  var photos = (FlowLayoutPanel)typeof(QuestGallery).GetField("_photos", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
  var status = (Label)typeof(QuestGallery).GetField("_status", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
  var until=DateTime.UtcNow.AddSeconds(25);
  while (DateTime.UtcNow < until && photos.Controls.Count == 0 && !status.Text.StartsWith("Не удалось")) { Application.DoEvents(); Thread.Sleep(100); }
  Console.WriteLine("Controls: " + photos.Controls.Count + " Status: " + status.Text);
  if (photos.Controls.Count < 2) throw new Exception("Gallery empty");
  var caption = (Label)photos.Controls[0].Controls[1];
  Console.WriteLine("Caption: " + caption.Text);
  if (!caption.Text.Contains("Местоположение")) throw new Exception("Russian caption not applied");
  var source=(string)typeof(QuestGallery).GetField("_sourceWiki",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);
  if (!source.StartsWith("https://escapefromtarkov.fandom.com/ru/wiki/")) throw new Exception("Russian attribution link");
  var picture = (PictureBox)photos.Controls[0].Controls[0];
  until=DateTime.UtcNow.AddSeconds(20);
  while (DateTime.UtcNow < until && picture.Image == null) { Application.DoEvents(); Thread.Sleep(100); }
  Console.WriteLine("Image loaded: " + (picture.Image != null));
  if (picture.Image == null) throw new Exception("Image did not load");
  form.Dispose();
 }
}

