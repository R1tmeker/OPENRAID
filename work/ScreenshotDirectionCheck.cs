using System;
using System.Drawing;
using OpenRaid;
class ScreenshotDirectionCheck {
 static void Check(string rotation, float dx, float dz) {
  string filename="2026-12-03[18-14]_-45.54, 0.98, -37.47_"+rotation+"_9.66 (0).png";
  PointF pos; if (!ScreenshotTracker.TryParse(filename,out pos)) throw new Exception("position parse");
  PointF? d=ScreenshotTracker.TryParseDirection(filename);
  if (!d.HasValue || Math.Abs(d.Value.X-dx)>0.001 || Math.Abs(d.Value.Y-dz)>0.001) throw new Exception("direction: "+rotation+" "+d);
 }
 [STAThread] static void Main() {
  Check("0, 0, 0, 1",0,1); Check("0, 0.7071068, 0, 0.7071068",1,0); Check("0, 1, 0, 0",0,-1);
  if(ScreenshotTracker.TryParseDirection("2026-12-03[18-14]_1, 2, 3_0, 0, 0, 0_4.png").HasValue) throw new Exception("zero quaternion");
  if(ScreenshotTracker.TryParseDirection("2026-12-03[18-14]_1, 2, 3_0.7071068, 0, 0, 0.7071068_4.png").HasValue) throw new Exception("vertical direction");
  if(ScreenshotTracker.TryParseDirection("2026-12-03[18-14]_1, 2, 3_4.png").HasValue) throw new Exception("missing direction");
  Console.WriteLine("Quaternion directions and invalid inputs: OK");
 }
}
