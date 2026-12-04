using System;
using System.Drawing;
using System.Windows.Forms;
using OpenRaid;
class LegendCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles();Theme.Current=Theme.Get("olive");
  using(var map=new MapView())using(var legend=new MapLegendForm(map)){
   legend.Opacity=0;legend.Show();Application.DoEvents();
   using(var bmp=new Bitmap(legend.Width,legend.Height)){legend.DrawToBitmap(bmp,new Rectangle(Point.Empty,legend.Size));bmp.Save("work/legend-preview.png");}
   if(legend.CancelButton==null)throw new Exception("Missing keyboard close");
  }Console.WriteLine("Legend rendered; keyboard close available");
 }
}
