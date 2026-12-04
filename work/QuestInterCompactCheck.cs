using System;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class QuestInterCompactCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host=new MainForm();host.Size=new Size(1080,700);host.Opacity=0;host.Show();host.ShowPage("quests");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);
  var page=(QuestsPage)pages["quests"];page.SelectQuest("5936d90786f7742b1420ba5b");
  for(int i=0;i<8;i++){Application.DoEvents();System.Threading.Thread.Sleep(60);}
  var root=(TableLayoutPanel)page.Controls[0]; var filters=root.GetControlFromPosition(0,3);
  Console.WriteLine("Root="+root.Size+" filter="+filters.Size+" row="+root.RowStyles[3].Height);
  Console.WriteLine("Styles="+string.Join(",",Array.ConvertAll(new[]{root.RowStyles[0],root.RowStyles[1],root.RowStyles[2],root.RowStyles[3],root.RowStyles[4]},x=>x.SizeType.ToString()+":"+x.Height)));
  Console.WriteLine("Actual rows="+string.Join(",",Array.ConvertAll(root.GetRowHeights(),x=>x.ToString())));
  foreach(Control c in filters.Controls)Console.WriteLine(c.GetType().Name+" "+c.Text+" "+c.Size+" pos="+c.Location);
  string path=PageKit.QuestThumb(host.Data.FindQuest("5936d90786f7742b1420ba5b"),host.Data);
  if(Images.Get(path)==null)throw new Exception("quest image unavailable: "+path);
  using(var image=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(image,new Rectangle(Point.Empty,host.Size));image.Save("work/quests-inter-compact.png");}
  Console.WriteLine("Quest thumbnail loaded: "+path);host.Dispose();
 }
}
