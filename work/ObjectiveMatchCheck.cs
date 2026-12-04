using System;
using System.Collections.Generic;
using System.Drawing;
using OpenRaid;
class ObjectiveMatchCheck {
 static void Main() {
  var data=MapData.Load("data/tmap-data.txt");
  var q=new Quest {Id="59c124d686f774189b3c843f", Name="Нефтянка"};
  var zones=data.Zones.FindAll(z=>z.MapKey=="customs");
  var stops=QuestRoutePlanner.Stops(new List<Quest>{q},zones);
  QuestRoutePlanner.MatchObjectives(stops,data.ObjectivePoints,"customs");
  if(stops.Count!=4) throw new Exception("Unexpected number of Oil Depot zones: "+stops.Count);
  foreach(var stop in stops) {
   if(stop.Objectives.Count!=1 || stop.Objectives[0].QuestId!=q.Id || !stop.Objectives[0].Text.Contains("пометить")) throw new Exception("Incorrect objective at zone");
  }
  QuestRoutePlanner.MatchObjectives(stops,data.ObjectivePoints,"woods");
  foreach(var stop in stops) if(stop.Objectives.Count!=0) throw new Exception("Matched wrong map");
  Console.WriteLine("Loaded "+data.ObjectivePoints.Count+" points; Oil Depot 4 objectives and map isolation: OK");
 }
}
