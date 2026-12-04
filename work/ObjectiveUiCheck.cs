using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class ObjectiveUiCheck {
 static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(target);}
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host=new MainForm(); host.St=State.LoadFrom(System.IO.Path.Combine(Environment.CurrentDirectory,"work","ui-state-"+Guid.NewGuid().ToString("N")));
  var pages=Field<Dictionary<string,PageBase>>(host,"_pages"); var page=(QuestsPage)pages["quests"]; var quest=host.Data.FindQuest("5936d90786f7742b1420ba5b");
  if(quest==null || quest.Objectives.Count==0) throw new Exception("quest data");
  var goal=quest.Objectives[0]; host.St.SetObjective(quest.Id,goal.Id,Math.Max(1,goal.Count)); page.SelectQuest(quest.Id);
  var list=Field<DarkList>(page,"_objList");var rows=Field<List<Row>>(list,"_rows");
  if(rows.Count==0 || rows[0].Badge!="Готово") throw new Exception("Completed objective absent");
  var cap=Field<Label>(page,"_objCap"); if(!cap.Text.Contains("1/"))throw new Exception("Counter missing");
  Console.WriteLine("Quest objective list and completion count: OK"); host.Dispose();
 }
}
