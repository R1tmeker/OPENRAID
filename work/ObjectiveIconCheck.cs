using System;
using System.Drawing;
using System.Reflection;
using OpenRaid;
class ObjectiveIconCheck {
 [STAThread] static void Main() {
  Theme.Current=Theme.Get("olive"); var method=typeof(MapView).GetMethod("DrawObjectiveSymbol",BindingFlags.NonPublic|BindingFlags.Static);
  using(var small=new Bitmap(360,46)) {using(Graphics g=Graphics.FromImage(small)){g.Clear(Color.FromArgb(25,32,27));g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;for(int i=0;i<9;i++){g.DrawEllipse(Pens.Goldenrod,i*40+8,11,24,24);method.Invoke(null,new object[]{g,new PointF(i*40+20,23),(ObjectiveKind)i,Color.Goldenrod,1f});}}
   using(var large=new Bitmap(1440,184)){using(Graphics g=Graphics.FromImage(large)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;g.DrawImage(small,new Rectangle(0,0,1440,184));}large.Save("work/objective-icons-preview.png");}
  }Console.WriteLine("Nine objective symbols rendered");
 }
}
