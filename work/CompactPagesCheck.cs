using System;
using System.Drawing;
using System.Windows.Forms;
using OpenRaid;
class CompactPagesCheck {
 [STAThread] static void Main(){Application.EnableVisualStyles();var host=new MainForm();host.Size=new Size(1080,700);host.Opacity=0;host.Show();
  foreach(string page in new[]{"maps","prep"}){host.ShowPage(page);for(int i=0;i<6;i++){Application.DoEvents();System.Threading.Thread.Sleep(60);}using(var bmp=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(bmp,new Rectangle(Point.Empty,host.Size));bmp.Save("work/compact-"+page+".png");}Console.WriteLine("Captured "+page);}
  host.Dispose();
 }
}
