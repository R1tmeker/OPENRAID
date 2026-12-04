using System;
using System.Drawing;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Forms;
using OpenRaid;
class ItemRenderCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host=new MainForm(); host.Size=new Size(1280,800); host.Opacity=0; host.Show(); host.ShowPage("items");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);
  var page=(ItemsPage)pages["items"]; page.SelectItem("59e35cbb86f7741778269d83");
  for(int i=0;i<10;i++){Application.DoEvents();System.Threading.Thread.Sleep(60);}
  var info=(Label)typeof(ItemsPage).GetField("_priceInfo",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(page);
  if(!info.Text.Contains("/яч.") || !info.Text.Contains("2×1")) throw new Exception("Missing value per cell: "+info.Text);
  Console.WriteLine(info.Text);
  using(var image=new Bitmap(host.Width,host.Height)) {host.DrawToBitmap(image,new Rectangle(Point.Empty,host.Size));image.Save("work/items-screen.png");}
  host.Dispose();
 }
}
