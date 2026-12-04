using System;
using System.Collections.Generic;
using System.Drawing;

namespace OpenRaid
{
    sealed class QuestRouteStop
    {
        public PointF Point;
        public readonly List<Quest> Quests = new List<Quest>();
        public readonly List<QuestObjectivePoint> Objectives = new List<QuestObjectivePoint>();
        public string Title
        {
            get { List<string> names = new List<string>(); foreach (Quest q in Quests) names.Add(q.Name); return string.Join(" · ", names.ToArray()); }
        }
    }
    static class QuestRoutePlanner
    {
        public static double Distance(PointF a, PointF b)
        {
            double dx = a.X-b.X, dz = a.Y-b.Y;
            return Math.Sqrt(dx*dx+dz*dz);
        }
        public static List<QuestRouteStop> Stops(List<Quest> quests, List<QuestZone> zones)
        {
            List<QuestRouteStop> result = new List<QuestRouteStop>();
            foreach (QuestZone zone in zones)
            {
                if (zone.Points.Count == 0) continue;
                List<Quest> matches = new List<Quest>();
                foreach (Quest quest in quests) if (MapView.QuestNamesMatch(quest.Name, zone.Name)) matches.Add(quest);
                if (matches.Count == 0) continue;
                double x = 0, z = 0;
                foreach (PointF point in zone.Points) { x += point.X; z += point.Y; }
                PointF center = new PointF((float)(x / zone.Points.Count), (float)(z / zone.Points.Count));
                QuestRouteStop stop = null;
                foreach (QuestRouteStop existing in result) if (Distance(existing.Point, center) <= 3) { stop = existing; break; }
                if (stop == null) { stop = new QuestRouteStop(); stop.Point = center; result.Add(stop); }
                foreach (Quest match in matches) if (!stop.Quests.Contains(match)) stop.Quests.Add(match);
            }
            return result;
        }
        public static void MatchObjectives(List<QuestRouteStop> stops, List<QuestObjectivePoint> points, string mapKey)
        {
            foreach (QuestRouteStop stop in stops)
            {
                stop.Objectives.Clear();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (QuestObjectivePoint point in points)
                {
                    if (!string.Equals(point.MapKey, mapKey, StringComparison.OrdinalIgnoreCase) ||
                        Distance(stop.Point, point.Point) > 8) continue;
                    bool sameQuest = false;
                    foreach (Quest quest in stop.Quests)
                        if (string.Equals(quest.Id, point.QuestId, StringComparison.OrdinalIgnoreCase)) { sameQuest = true; break; }
                    if (!sameQuest || !seen.Add(point.QuestId + ":" + point.ObjectiveId)) continue;
                    stop.Objectives.Add(point);
                }
            }
        }
        public static double Length(PointF start, List<QuestRouteStop> stops, PointF? end)
        {
            double total=0; PointF last=start;
            foreach (QuestRouteStop stop in stops) { total += Distance(last,stop.Point); last=stop.Point; }
            if (end.HasValue) total += Distance(last,end.Value);
            return total;
        }
        public static List<QuestRouteStop> Order(PointF start, List<QuestRouteStop> input, PointF? end)
        {
            int n=input.Count;
            if(n<=1) return new List<QuestRouteStop>(input);
            if(n<=12)
            {
                int count=1<<n;
                double[,] dp=new double[count,n]; int[,] prev=new int[count,n];
                for(int mask=0;mask<count;mask++) for(int j=0;j<n;j++) {dp[mask,j]=double.PositiveInfinity; prev[mask,j]=-1;}
                for(int j=0;j<n;j++) dp[1<<j,j]=Distance(start,input[j].Point);
                for(int mask=1;mask<count;mask++) for(int j=0;j<n;j++)
                {
                    if((mask&(1<<j))==0 || double.IsPositiveInfinity(dp[mask,j])) continue;
                    for(int k=0;k<n;k++) if((mask&(1<<k))==0)
                    {
                        int next=mask|(1<<k); double cost=dp[mask,j]+Distance(input[j].Point,input[k].Point);
                        if(cost<dp[next,k]) {dp[next,k]=cost;prev[next,k]=j;}
                    }
                }
                int full=count-1, last=0; double best=double.PositiveInfinity;
                for(int j=0;j<n;j++) {double cost=dp[full,j]+(end.HasValue?Distance(input[j].Point,end.Value):0);if(cost<best){best=cost;last=j;}}
                List<QuestRouteStop> exact=new List<QuestRouteStop>();
                while(last>=0) {exact.Add(input[last]);int next=prev[full,last];full^=1<<last;last=next;}
                exact.Reverse(); return exact;
            }
            List<QuestRouteStop> remaining=new List<QuestRouteStop>(input), ordered=new List<QuestRouteStop>(); PointF current=start;
            while(remaining.Count>0)
            {
                int nearest=0; double best=double.PositiveInfinity;
                for(int i=0;i<remaining.Count;i++) {double cost=Distance(current,remaining[i].Point);if(cost<best){best=cost;nearest=i;}}
                QuestRouteStop stop=remaining[nearest]; remaining.RemoveAt(nearest); ordered.Add(stop); current=stop.Point;
            }
            for(int pass=0;pass<4;pass++)
            {
                bool improved=false;
                for(int i=0;i<n-1;i++) for(int j=i+1;j<n;j++)
                {
                    PointF before=i==0?start:ordered[i-1].Point;
                    double old=Distance(before,ordered[i].Point), alternative=Distance(before,ordered[j].Point);
                    if(j+1<n) {old+=Distance(ordered[j].Point,ordered[j+1].Point);alternative+=Distance(ordered[i].Point,ordered[j+1].Point);}
                    else if(end.HasValue) {old+=Distance(ordered[j].Point,end.Value);alternative+=Distance(ordered[i].Point,end.Value);}
                    if(alternative+0.001<old){ordered.Reverse(i,j-i+1);improved=true;}
                }
                if(!improved) break;
            }
            return ordered;
        }
    }
}
