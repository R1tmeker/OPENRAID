using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using OpenRaid;
class WikiRepairCheck {
 [STAThread] static void Main(){
  var data=DataStore.LoadFrom("data"); string id="657315df034d76585f032e01";
  var gallery=WikiPhotoService.LoadGallerySync(id,WikiPhotoService.FindWiki(data,id));
  string url=gallery.Photos[0].Url+"&openraidcheck="+Guid.NewGuid().ToString("N");
  string cache=(string)typeof(WikiPhotoService).GetMethod("ImageCachePath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{url});
  File.WriteAllText(cache,"invalid image");
  using(var owner=new Form()) {owner.Show();bool done=false;Image result=null;
   WikiPhotoService.LoadImageAsync(url,owner,delegate(Image img){result=img;done=true;});
   var deadline=DateTime.UtcNow.AddSeconds(25);while(!done && DateTime.UtcNow<deadline){Application.DoEvents();Thread.Sleep(30);}
   if(!done || result==null)throw new Exception("Repair failed");
   using(Image check=Image.FromFile(cache)) Console.WriteLine("Corrupt cache replaced: "+check.Width+"x"+check.Height);
  }
 }
}
