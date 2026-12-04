using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using OpenRaid;
class ScreenshotWatcherCheck {
 [STAThread] static void Main() {
  var folder=Path.Combine(Environment.CurrentDirectory,"work","watcher-check"); Directory.CreateDirectory(folder);
  using(var owner=new Form()) {
   owner.Show(); PointF? found=null, direction=null;
   using(var watcher=new ScreenshotTracker(owner,delegate(PointF p,PointF? d,string f){found=p; direction=d;})) {
    watcher.Start(folder);
    string path=Path.Combine(folder,"2026-12-03[18-14]_15.5, 1, -32_0, 0.7071068, 0, 0.7071068_"+Guid.NewGuid().ToString("N")+".png");
    File.WriteAllBytes(path,new byte[]{1});
    DateTime deadline=DateTime.UtcNow.AddSeconds(5);
    while(!found.HasValue && DateTime.UtcNow<deadline){Application.DoEvents();Thread.Sleep(30);}
    if(!found.HasValue || Math.Abs(found.Value.X-15.5)>0.001 || !direction.HasValue || Math.Abs(direction.Value.X-1)>0.001) throw new Exception("watcher event");
    Console.WriteLine("File event, position and heading: OK");
   }
  }
 }
}
