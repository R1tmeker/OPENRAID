using System;
using System.Drawing;
using System.Reflection;
using OpenRaid;
class ExitIconCheck {
 [STAThread] static void Main() {
  Theme.Current=Theme.Get("olive"); var v=new MapView();var flags=BindingFlags.NonPublic|BindingFlags.Instance;
  var exit=typeof(MapView).GetMethod("DrawExitMarker",flags);var transit=typeof(MapView).GetMethod("DrawTransitMarker",flags);
  using(var small=new Bitmap(200,50)) { using(Graphics g=Graphics.FromImage(small)) {g.Clear(Color.FromArgb(40,48,38));g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;exit.Invoke(v,new object[]{g,new PointF(25,25),Palette.PmcGreen,"pmc",false});exit.Invoke(v,new object[]{g,new PointF(75,25),Palette.ScavAmber,"scav",true});exit.Invoke(v,new object[]{g,new PointF(125,25),Palette.SharedCyan,"shared",false});transit.Invoke(v,new object[]{g,new PointF(175,25),Palette.TransitSky});}
   using(var large=new Bitmap(1200,300)) {using(Graphics g=Graphics.FromImage(large)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;g.DrawImage(small,new Rectangle(0,0,1200,300));}large.Save("work/exit-markers-preview.png");}
  }v.Dispose();Console.WriteLine("PMC, scav, shared and transit markers rendered");
 }
}
