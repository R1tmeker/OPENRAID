using System;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class QuestRenderCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host=new MainForm();host.Size=new Size(1500,900);host.Opacity=0;host.Show();host.ShowPage("quests");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);
  var page=(QuestsPage)pages["quests"];page.SelectQuest("5936d90786f7742b1420ba5b");
  for(int i=0;i<8;i++){Application.DoEvents();System.Threading.Thread.Sleep(60);}
  string path=PageKit.QuestThumb(host.Data.FindQuest("5936d90786f7742b1420ba5b"),host.Data);
  if(Images.Get(path)==null)throw new Exception("quest image unavailable: "+path);
  using(var image=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(image,new Rectangle(Point.Empty,host.Size));image.Save("work/quests-current.png");}
  Console.WriteLine("Quest thumbnail loaded: "+path);host.Dispose();
 }
}
