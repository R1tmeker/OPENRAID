using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class MapClickCheck {
 static void Call(MapView v, string name, MouseEventArgs e) { typeof(MapView).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(v, new object[]{e}); }
 [STAThread] static void Main() {
  Theme.Current = Theme.Get("olive");
  var data = MapData.Load("data/tmap-data.txt"); var info = data.Maps[0];
  var v = new MapView(); v.Size = new Size(800,600); v.Img = new Bitmap(1000,1000); v.Proj = new Projector(info,1000,1000);
  var hits=(List<KeyValuePair<Rectangle,string>>)typeof(MapView).GetField("_questMarkerHits",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(v);
  hits.Add(new KeyValuePair<Rectangle,string>(new Rectangle(100,100,28,28),"Тест"));
  int count=0; v.QuestMarkerActivated += delegate { count++; };
  Call(v,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,110,110,0)); Call(v,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,110,110,0));
  if(count!=1 || v.ActivatedQuestName!="Тест") throw new Exception("marker click failed");
  Call(v,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,110,110,0)); Call(v,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,150,150,0)); Call(v,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,150,150,0));
  if(count!=1 || v.Offset.X==0) throw new Exception("drag failed");
  v.ShowZones=false; Call(v,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,110,110,0)); Call(v,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,110,110,0));
  if(count!=1) throw new Exception("hidden marker activated");
  Console.WriteLine("Marker click, drag, hidden marker: OK"); v.Dispose();
 }
}
