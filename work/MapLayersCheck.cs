using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class MapLayersCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host = new MainForm();
  var pages = (Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);
  var page=(MapPage)pages["maps"];
  var field=typeof(MapPage).GetField("_view",BindingFlags.NonPublic|BindingFlags.Instance);
  string[] maps={"ground-zero","woods","shoreline","reserve","interchange","factory","customs"};
  foreach(string key in maps) {
   page.SelectMap(key); var view=(MapView)field.GetValue(page);
   string floor=(string)typeof(MapPage).GetField("_floorId",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(page);
   if(floor!="sat" || view.Img==null || view.Proj==null) throw new Exception(key+" layer not selected: "+floor);
   PointF p=view.Proj.ToImage(5,10); PointF q=view.Proj.ToWorld(p.X,p.Y);
   if(Math.Abs(q.X-5)>0.01 || Math.Abs(q.Y-10)>0.01) throw new Exception(key+" projection");
   Console.WriteLine(key+": "+view.Img.Width+"x"+view.Img.Height+" OK");
  }
  host.Dispose();
 }
}
