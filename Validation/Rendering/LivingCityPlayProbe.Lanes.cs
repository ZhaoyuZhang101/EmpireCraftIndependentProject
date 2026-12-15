// -cityMode Lanes. Two consecutive historic side streets used to isolate
// a whole block from the centre of this modern city.
#if UNITY_EDITOR
using System;
using System.Linq;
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
        static async Task CheckLaneLinks()
        {
            CityMapLayer.PreviewEra=5;
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            var a=new CityPoint(10.9635,-52.8753);
            var b=new CityPoint(21.9271,-105.7507);
            await CentreOn(site.Location,ppt*6f);
            await Wait(()=>demo.InStreets && demo.Streets.Plan.Era==5 && demo.Streets.ResidentCount>100,
                "complete side-street survey",55);
            await Frames(120);
            int mixed=0;
            foreach(var at in new[]{a,b})
            {
                await CentreOn(site.Offset(new Vector2((float)at.X,(float)at.Y)),ppt*30f);
                await Frames(35);
                var view=demo.Streets;
                var result=view.ValidationLaneLinks(at);
                var id=at.X<15?"market":"departure";
                Shot("lane-"+id);
                Report($"LANE {id} A* bidirectional={result.connected}/{result.count} at {at}");
                Check(result.count==2 && view.Site.Key==5,"expected historic lanes on both sides of the through street");
                mixed+=result.connected;
            }
            Check(mixed==4,"a side-street mouth still severs the main sidewalk");
        }
    }
}
#endif
