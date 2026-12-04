using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class RouteUiCheck {
 static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(target);}
 [STAThread] static void Main(){
  Application.EnableVisualStyles(); var host=new MainForm(); host.Size=new Size(1500,900); host.Opacity=0;host.Show();host.ShowPage("maps");
  var pages=Field<Dictionary<string,PageBase>>(host,"_pages"); var page=(MapPage)pages["maps"]; page.SelectMap("customs");
  Quest quest=host.Data.Quests.Find(q=>q.Name=="Нефтянка"); if(quest==null)throw new Exception("quest missing");
  host.St.SetQuest(quest.Id,1);
  var view=Field<MapView>(page,"_view"); view.PlayerWorld=new PointF(0,0);
  typeof(MapPage).GetField("_routeQuestId",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(page,quest.Id);
  typeof(MapPage).GetMethod("BuildQuestRoute",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(page,new object[]{false});
  if(view.QuestRoute.Count<2)throw new Exception("Too few points: "+view.QuestRoute.Count);
  foreach(var stop in view.QuestRoute) if(stop.Objectives.Count==0) throw new Exception("Objective not attached to route");
  var zoneVisible=typeof(MapView).GetMethod("ZoneVisible",BindingFlags.NonPublic|BindingFlags.Instance);
  var matching=view.Zones.Find(z=>MapView.QuestNamesMatch(z.Name,quest.Name));
  var unrelated=view.Zones.Find(z=>!MapView.QuestNamesMatch(z.Name,quest.Name));
  if(!(bool)zoneVisible.Invoke(view,new object[]{matching}) || (bool)zoneVisible.Invoke(view,new object[]{unrelated})) throw new Exception("route zone filter");
  bool onlyMine=view.ShowOnlyMyQuests;
  typeof(MapPage).GetMethod("ClearQuestRoute",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(page,null);
  if(view.ShowOnlyMyQuests!=onlyMine || view.QuestRoute.Count!=0 || (!onlyMine && !(bool)zoneVisible.Invoke(view,new object[]{unrelated}))) throw new Exception("filters not restored");
  typeof(MapPage).GetMethod("BuildQuestRoute",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(page,new object[]{false});
  var label=Field<Label>(page,"_routeInfo"); if(!label.Text.Contains("по прямой"))throw new Exception("misleading distance");
  for(int i=0;i<5;i++){Application.DoEvents();System.Threading.Thread.Sleep(60);}
  using(var image=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(image,new Rectangle(Point.Empty,host.Size));image.Save("work/route-screen.png");}
  Console.WriteLine("Quest route: "+view.QuestRoute.Count+" stops; "+label.Text);
  page.SelectMap("woods"); if(view.QuestRoute.Count!=0) throw new Exception("stale route on map switch");
  host.Dispose();
 }
}
