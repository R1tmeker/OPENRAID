using System;
using System.Drawing;
using System.IO;
using OpenRaid;
class ObjectiveProgressCheck {
 static void Main() {
  string path=Path.Combine(Environment.CurrentDirectory,"work","state-test-"+Guid.NewGuid().ToString("N")+".ini");
  var state=State.LoadFrom(path); state.SetQuest("quest",1); state.Kappa.Add("item"); state.Player["customs"]=new PointF(10,20);
  state.SetObjective("quest","first",2); state.SetObjective("quest","second",1); state.Save();
  var reloaded=State.LoadFrom(path);
  if(reloaded.GetQuest("quest")!=1 || reloaded.GetObjective("quest","first")!=2 || reloaded.GetObjective("quest","second")!=1 || !reloaded.Kappa.Contains("item") || reloaded.Player["customs"].X!=10) throw new Exception("round-trip");
  reloaded.SetObjective("quest","first",0); reloaded.Save(); var again=State.LoadFrom(path);
  if(again.GetObjective("quest","first")!=0 || again.GetObjective("quest","second")!=1)throw new Exception("reset affected another objective");
  var data=DataStore.LoadFrom("data"); int objectives=0,withId=0;
  foreach(Quest q in data.Quests) foreach(QuestObjective o in q.Objectives) {objectives++;if(!string.IsNullOrEmpty(o.Id)) withId++;}
  if(objectives<1000 || withId!=objectives) throw new Exception("missing objective IDs");
  Console.WriteLine("Progress round-trip, isolated reset, existing state and "+withId+" objective IDs: OK");
 }
}
