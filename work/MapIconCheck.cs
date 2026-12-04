using System;
using System.Drawing;
using System.Reflection;
using OpenRaid;
class MapIconCheck {
 [STAThread] static void Main() {
  Theme.Current=Theme.Get("olive"); var v=new MapView();
  var method=typeof(MapView).GetMethod("DrawUtilityMarker",BindingFlags.NonPublic|BindingFlags.Instance);
  using(var small=new Bitmap(100,50)) {using(Graphics g=Graphics.FromImage(small)) {g.Clear(Color.FromArgb(40,48,38));g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;method.Invoke(v,new object[]{g,new PointF(25,25),Palette.KeyViolet,true,true});method.Invoke(v,new object[]{g,new PointF(75,25),Palette.SwitchElectric,false,false});}
   using(var large=new Bitmap(800,400)) {using(Graphics g=Graphics.FromImage(large)) {g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;g.DrawImage(small,new Rectangle(0,0,800,400));}large.Save("work/marker-preview.png");}
  }v.Dispose();Console.WriteLine("Key, power requirement and switch icons rendered");
 }
}
