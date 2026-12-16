// -cityMode Lanes. Two consecutive historic side streets used to isolate
// a whole block from the centre of a modern city.
#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaths
    {
        internal bool HasWalkLink(CityPoint a,CityPoint b)
        {
            var start=(Int3)new Vector3((float)a.X,0,(float)a.Y);
            var end=(Int3)new Vector3((float)b.X,0,(float)b.Y);
            foreach(var node in points)
            {
                if(!node.Walkable || node.position!=start || node.connections==null)continue;
                foreach(var e in node.connections)
                    if(e.isOutgoing && e.node.Walkable && e.node.position==end)return true;
            }
            return false;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal (int count,int connected) ValidationLaneLinks(CityPoint at)
        {
            int count=0,connected=0;
            var graph=plan.City.Graph;
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Class!=StreetClass.Lane)continue;
                var a=graph.PA(e);var b=graph.PB(e);
                if(Math.Min(CityPoint.Distance(a,at),CityPoint.Distance(b,at))>.1)continue;
                count++;
                foreach(var stripe in crossings)
                {
                    var midpoint=(stripe.a+stripe.b)*.5;
                    if(CityPoint.Distance(midpoint,at)>18 ||
                        CityGeometry.SegmentDistance(midpoint,a,b,out _)>.015)continue;
                    if(routes.HasWalkLink(stripe.a,stripe.b) && routes.HasWalkLink(stripe.b,stripe.a))
                    {connected++;break;}
                }
            }
            return (count,connected);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // A changed capital or peninsula can move the old market off the
        // original sample coordinates. Select by the street graph only,
        // before looking at a painted stripe or a single A* connection.
        static bool LanePair(CityStreetGraph g,out CityPoint first,out CityPoint second)
        {
            first=second=default;
            bool Mouth(int node,CityPoint axis)
            {
                int left=0,right=0,through=0;
                foreach(var id in g.Nodes[node].Edges)
                {
                    var edge=g.Edges[id];
                    if(!edge.Alive)continue;
                    if(edge.Bridge || edge.Class>=StreetClass.Expressway)return false;
                    var d=g.P(edge.A==node ? edge.B : edge.A)-g.P(node);
                    if(edge.Class==StreetClass.Lane)
                    {
                        if(edge.Era>3 || d.Length<23 || Math.Abs(CityPoint.Dot(d.Normalized,axis))>.4)return false;
                        if(CityPoint.Cross(axis,d)>0)left++;else right++;
                    }
                    else if(d.Length>=22 && Math.Abs(CityPoint.Dot(d.Normalized,axis))>.96)through++;
                    else return false;
                }
                return left==1 && right==1 && through==2;
            }
            double best=double.PositiveInfinity;
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Class==StreetClass.Lane || e.Class>=StreetClass.Expressway || e.Bridge)continue;
                var a=g.PA(e);var b=g.PB(e);
                var axis=(b-a).Normalized;
                if((a-b).Length<22 || (a-b).Length>110 || Math.Max(a.Length,b.Length)>170 ||
                    !Mouth(e.A,axis) || !Mouth(e.B,axis))continue;
                double score=a.Length+b.Length;
                if(score>=best)continue;
                first=a;second=b;best=score;
            }
            return !double.IsInfinity(best);
        }

        static async Task CheckLaneLinks()
        {
            CityMapLayer.PreviewEra=5;
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            // Test a short inherited block and another independent city.
            foreach(int key in new[]{5,48})
            {
                var target=catalogue.Sites.Find(x=>x.Key==key);
                Check(target!=null && target.Scale>0,"missing historic city "+key);
                site=target;
                double midday=.5-target.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=midday-Math.Floor(midday);
                float ppt=Mathf.PI*2/app.World.Width/target.Scale;
                await CentreOn(target.Location,ppt*6f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.ResidentCount>100,"complete side-street survey "+key,55);
                await Frames(120);
                var g=demo.Streets.Plan.City.Graph;
                var a=new CityPoint(10.9635,-52.8753);
                var b=new CityPoint(21.9271,-105.7507);
                if(key!=5 || g.FindNode(a,.1)<0 || g.FindNode(b,.1)<0)
                    Check(LanePair(g,out a,out b),"no consecutive historic lane mouths in "+key);
                int mixed=0;
                foreach(var at in new[]{a,b})
                {
                    await CentreOn(target.Offset(new Vector2((float)at.X,(float)at.Y)),ppt*30f);
                    await Frames(35);
                    var view=demo.Streets;
                    var result=view.ValidationLaneLinks(at);
                    var id=at.Equals(a)?"market":"departure";
                    Shot($"lane-{key}-{id}");
                    Report($"LANE {key} {id} A* bidirectional={result.connected}/{result.count} at {at}");
                    Check(result.count==2 && view.Site.Key==key,
                        "expected historic lanes on both sides of the through street");
                    mixed+=result.connected;
                }
                Check(mixed==4,"a side-street mouth still severs the main sidewalk in "+key);
            }
        }
    }
}
#endif
