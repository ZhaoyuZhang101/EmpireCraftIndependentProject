#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal MeshRenderer RailInkRenderer=>renderer;

        internal IEnumerable<Vector2> RailCentreSamples(Camera view)
        {
            Vector2 Screen(int row) => view.WorldToScreenPoint(root.transform.TransformPoint(vertices[3*row+1]));
            for(int i=1;i<rows.Length;i++)
            {
                if(stripMask[i]==0)continue;
                var a=Screen(i-1);
                var b=Screen(i);
                int n=Mathf.CeilToInt((b-a).magnitude);
                for(int j=0;j<n;j++)yield return Vector2.Lerp(a,b,(j+.5f)/n);
            }
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal IEnumerable<TownMapRoad> ActiveTunnelInk() => passengerPrint
            .SelectMany(p=>p.path.Tunnels).Where(t=>t.RailInkRenderer.enabled);

        internal float StationSymbolClearance()
        {
            float min=float.PositiveInfinity;
            for(int i=0;i<passengerPins.Count;i++)
                for(int j=0;j<i;j++)
                {
                    var a=passengerPins[i];
                    var b=passengerPins[j];
                    min=Math.Min(min,Vector2.Distance(a.screen,b.screen)-a.radius-b.radius);
                }
            return min;
        }

        internal int VisibleCoaches(IntercityRailRun run) => trainHits.Count(t=>t.Stop<0 &&
            t.Run.From==run.From && t.Run.To==run.To && t.Run.DepartureDay==run.DepartureDay);

        internal int StationInk(Color32[] pixels,int width,int height)
        {
            // A pickable but effectively invisible pin is still a failed
            // hand-off. Measure blue ink inside each hit circle after the
            // street camera has been composited, not in the source atlas.
            int min=int.MaxValue;
            foreach(var pin in passengerPins)
            {
                int blue=0;
                for(int y=(int)(pin.screen.y-pin.radius);y<pin.screen.y+pin.radius;y++)
                for(int x=(int)(pin.screen.x-pin.radius);x<pin.screen.x+pin.radius;x++)
                {
                    if((uint)x>=(uint)width || (uint)y>=(uint)height ||
                        (new Vector2(x+.5f,y+.5f)-pin.screen).sqrMagnitude>pin.radius*pin.radius)continue;
                    var px=pixels[y*width+x];
                    if(px.b-px.r>35)blue++;
                }
                min=Math.Min(min,blue);
            }
            return passengerPins.Count==0?0:min;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void VerifyTunnelInk(TownRoadNetwork roads)
        {
            // Same frozen camera and frame, toggle just the buried ribbons.
            // A full-width translucent rail would paint every centre sample.
            var guides=roads.ActiveTunnelInk().ToArray();
            Check(guides.Length==1 && roads.RailPortals==2,"two services need one guide with two portals");
            var guide=guides[0];
            var with=Shot(null,true);
            Color32[] bare;
            try
            {
                guide.RailInkRenderer.enabled=false;
                bare=Shot(null,true);
            }
            finally { guide.RailInkRenderer.enabled=true; }
            int count=0,visible=0;
            foreach(var p in guide.RailCentreSamples(cam))
            {
                if(!cam.pixelRect.Contains(p))continue;
                int at=(int)p.y*cam.pixelWidth+(int)p.x;
                var a=with[at];
                var b=bare[at];
                count++;
                if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>34)visible++;
            }
            float clearance=roads.StationSymbolClearance();
            int blue=roads.StationInk(with,cam.pixelWidth,cam.pixelHeight);
            Report($"TUNNEL ppt={nav.PixelsPerTile:F0} marked={visible}/{count} station-gap={clearance:F1}px pin-ink={blue}px");
            Check(clearance>=1 && !float.IsInfinity(clearance),"station pins overlap or disappeared");
            Check(blue>35,"station pin washed out during street transition");
            Check(count>100 && visible>count*.065 && visible<count*.6,"tunnel vanished or drew continuous surface ink");
        }

        static async Task VerifyEasternTrains(TownRoadNetwork roads,Action<string> capture)
        {
            var network=roads.PassengerNetwork;
            var board=new List<IntercityRailRun>();
            double start=app.CalendarDay;
            foreach(int origin in new[]{5,28})
            {
                network.Departures(origin,start,board,24);
                var run=board.First(r=>r.To==53);
                bool visible=false,hidden=false,emerged=false;
                Vector2 last=default;
                float moved=0;
                int maxCars=0;
                for(int k=0;k<=32;k++)
                {
                    double now=run.DepartureDay+(.005+.99*k/32)*(run.ArrivalDay-run.DepartureDay);
                    app.World.Day+=now-app.CalendarDay;
                    await Frames(4);
                    Check(Math.Abs(nav.PassengerDay-now)<.00001 && roads.RegionalRailways==3,"regional calendar or geometry lost");
                    int cars=roads.VisibleCoaches(run);
                    maxCars=Math.Max(cars,maxCars);
                    if(visible && cars==0)hidden=true;
                    if(!roads.PassengerCameraHit(cam,origin,53,out _,out var at,out _,run))continue;
                    if(!visible)capture($"rail-delta-{origin}-outbound");
                    else if(hidden && !emerged)
                    {
                        capture($"rail-delta-{origin}-arriving");
                        emerged=true;
                    }
                    else if(!hidden)moved+=Vector2.Distance(last,at);
                    visible=true;
                    last=at;
                }
                Report($"EASTBOUND {origin}-53 coaches={maxCars} approach={moved:F1}px hidden={hidden} emerged={emerged}");
                Check(maxCars>=2 && moved>16 && hidden && emerged,"shared tunnel lost a moving train or exposed it through a roof");
            }
            app.World.Day+=start-app.CalendarDay;
            await Frames(6);
        }
    }
}
#endif
