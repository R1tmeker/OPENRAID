using System;
using OpenRaid;
class WikiCheck {
 static void Main() {
  var data=DataStore.LoadFrom("data"); string id="657315df034d76585f032e01";
  string wiki=WikiPhotoService.FindWiki(data,id); Console.WriteLine("Wiki: "+wiki);
  var result=WikiPhotoService.LoadGallerySync(id,wiki);
  Console.WriteLine("Photos: "+result.Photos.Count+" Error: "+result.Error);
  if(result.Photos.Count==0) throw new Exception("Quest gallery is empty");
  Console.WriteLine("First photo: "+result.Photos[0].Caption);
 }
}
