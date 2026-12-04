using System;
using System.Collections.Generic;
using System.Drawing;
using OpenRaid;
class RouteCheck {
 static double Brute(PointF start,List<QuestRouteStop> stops,PointF? end) {
  if(stops.Count==0)return end.HasValue?QuestRoutePlanner.Distance(start,end.Value):0;
  double best=double.PositiveInfinity;
  for(int i=0;i<stops.Count;i++) {var copy=new List<QuestRouteStop>(stops); var s=copy[i]; copy.RemoveAt(i); best=Math.Min(best,QuestRoutePlanner.Distance(start,s.Point)+Brute(s.Point,copy,end));} return best;
 }
 static void Main() {
  var random=new Random(42);
  for(int n=1;n<=8;n++) for(int trial=0;trial<5;trial++) {
   var points=new List<QuestRouteStop>(); for(int i=0;i<n;i++) points.Add(new QuestRouteStop {Point=new PointF(random.Next(50),random.Next(50))});
   PointF start=new PointF(10,11); PointF? end=trial%2==0?new PointF(45,40):(PointF?)null;
   var order=QuestRoutePlanner.Order(start,points,end); double actual=QuestRoutePlanner.Length(start,order,end); double expected=Brute(start,points,end);
   if(Math.Abs(actual-expected)>0.001) throw new Exception("Nonoptimal result: "+n);
  }
  var q=new Quest {Name="Test",Id="1"}; var q2=new Quest{Name="Other",Id="2"};
  var z1=new QuestZone{Name="Test"};z1.Points.Add(new PointF(10,20));
  var z2=new QuestZone{Name="Test"};z2.Points.Add(new PointF(10,20));
  var z3=new QuestZone{Name="Other"};z3.Points.Add(new PointF(11,20));
  var stops=QuestRoutePlanner.Stops(new List<Quest>{q,q2},new List<QuestZone>{z1,z2,z3});
  if(stops.Count!=1 || stops[0].Quests.Count!=2) throw new Exception("duplicate/nearby zones");
  Console.WriteLine("Exact routes vs brute force (1–8 points), optional exits, duplicate zones: OK");
 }
}
