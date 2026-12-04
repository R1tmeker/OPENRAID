using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using OpenRaid;
class WikiRepairLocalCheck {
 [STAThread] static void Main(){
  int port=49153;var listener=new HttpListener(); listener.Prefixes.Add("http://127.0.0.1:"+port+"/");listener.Start();
  string url="http://127.0.0.1:"+port+"/"+Guid.NewGuid().ToString("N");
  var worker=new Thread(delegate(){var ctx=listener.GetContext();byte[] image=File.ReadAllBytes("data/img/quest/5936d90786f7742b1420ba5b.jpg");ctx.Response.ContentType="image/jpeg";ctx.Response.OutputStream.Write(image,0,image.Length);ctx.Response.Close();});worker.IsBackground=true;worker.Start();
  string cache=(string)typeof(WikiPhotoService).GetMethod("ImageCachePath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{url}); File.WriteAllText(cache,"invalid image");
  using(var owner=new Form()){owner.Show();bool done=false;Image result=null;WikiPhotoService.LoadImageAsync(url,owner,delegate(Image img){result=img;done=true;});
   DateTime deadline=DateTime.UtcNow.AddSeconds(10);while(!done && DateTime.UtcNow<deadline){Application.DoEvents();Thread.Sleep(30);}
   if(!done||result==null)throw new Exception("Repair failed");using(Image check=Image.FromFile(cache))Console.WriteLine("Corrupt cache replaced: "+check.Width+"x"+check.Height);
  } listener.Stop();
 }
}
