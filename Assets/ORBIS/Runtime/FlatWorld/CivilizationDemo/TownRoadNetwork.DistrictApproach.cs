using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        // A stockade can survive at the centre of a much larger suburb.
        // Link to the existing outer street on the same side of the wall
        // instead of laying a second ribbon from the historic gate through
        // the new blocks. Test the verge and both gate posts, not just a tip.
        internal bool DistrictFrontage(TownSite site,PlanetLocation toward,double half,CityPoint nearest,out Entry entry)
        {
            entry=default;
            if(site.District==null || Pioneer || roads.Count==0)return false;
            var q=site.LocalMetres(toward);
            var target=new CityPoint(q.x,q.y);
            if(target.Length<1)return false;
            double best=double.PositiveInfinity;
            var result=default(Entry);
            double radius=Math.Max(half+.28,1.35);
            bool Clear(CityPoint at)
            {
                return !BlocksApproach(at,target,radius) && Curtains?.BlocksApproach(at,target,radius)!=true;
            }
            // Every candidate ends at the same point. A roof, field or
            // wall covering that point intersects the entire set of routes.
            if(!Clear(target))return false;
            // A gate remains preferable while it is a true outer portal.
            foreach(var gate in gates)
            {
                var dir=target-gate.Point;
                double cosine=CityPoint.Dot(dir.Normalized,gate.Out);
                if(cosine<.32)continue;
                double cost=dir.Length+(1-cosine)*32;
                if(cost>=best)continue;
                var outside=gate.Point+gate.Out*Math.Min(11,dir.Length*.34);
                if(Curtains?.Blocked(gate.Point,outside,radius)==true ||
                    RoadObstacle(gate.Point,outside,radius)!=null || !Clear(outside))continue;
                result=gate;best=cost;
            }
            // Only connect to a surveyed road, never to an arbitrary point on
            // a parcel. Prefer a real street end and avoid a mid-block kink.
            // Join already found a nearby street. Try scores within its
            // distance plus the largest non-gate penalty (8 + 2 + 18).
            // A blocked neighbourhood falls back to every remaining
            // score. Keep gates first and equal scores in survey order.
            double band=gates.Count==0 && roads.Count>=256
                ? CityPoint.Distance(target,nearest)+28 : double.PositiveInfinity;
            Search(double.NegativeInfinity,band);
            if(best>band)Search(band,double.PositiveInfinity);
            void Search(double floor,double ceiling)
            {
                foreach(var e in roads)
                {
                    if(e.Kind>=StreetClass.Expressway)continue;
                    double d=CityGeometry.SegmentDistance(target,e.A,e.B,out var t);
                    // The largest possible discount on a tip is 6 m.
                    if(d>best+12 || d>ceiling+12)continue;
                    var axis=(e.B-e.A).Normalized;
                    Try(e.A,axis*(-1),e.TipA);
                    Try(e.B,axis,e.TipB);
                    if(t>.03 && t<.97)
                    {
                        var mid=CityPoint.Lerp(e.A,e.B,t);
                        Try(mid,(target-mid).Normalized,false);
                    }
                    void Try(CityPoint at,CityPoint tangent,bool tip)
                    {
                        if(at.Length<1 || CityPoint.Dot(at,target)<0)return;
                        var dir=target-at;
                        if(dir.Length<2)return;
                        double face=CityPoint.Dot(dir.Normalized,tangent);
                        double cost=dir.Length+(e.Kind==StreetClass.Lane?8:e.Kind==StreetClass.Street?2:0)
                            +(tip && face>.68?-6:2)+(tip && face<.15?18:0)+(gates.Count>0?18:0);
                        if(cost>=best || cost>ceiling || cost<=floor)return;
                        if(gates.Count>0)
                        {
                            // No shortcut to an unrelated road on the far side of
                            // the old town. A suburb must be beyond a real portal.
                            bool outside=false;
                            foreach(var gate in gates)
                            {
                                var delta=at-gate.Point;
                                if(CityPoint.Dot(delta,gate.Out)>.28*delta.Length &&
                                    CityPoint.Dot(gate.Point,at)>0){outside=true;break;}
                            }
                            if(!outside)return;
                        }
                        if(!Clear(at))return;
                        result=new Entry(at,tip && face>.3?tangent:dir.Normalized,e.Kind);
                        best=cost;
                    }
                }
            }
            entry=result;
            return !double.IsInfinity(best);
        }
    }
    internal sealed partial class TownRoadNetwork
    {
        // Most surveyed approaches need no repair. For a clipped gate, try
        // a longer straight throat before the first turn. For a third village
        // on the itinerary, skirt its occupied blocks between the two previous
        // clear waypoints. The final ribbon must still fit the original A*
        // corridor's ground and existing bridge permits.
        bool DistrictDetour(Link link,CityStreetAccess a,CityStreetAccess b,
            List<PlanetLocation> path,float width,float head,float tail)
        {
            var trial=new List<PlanetLocation>(path.Count+8);
            foreach(double lead in new[]{0d,18d,32d,52d,78d})
            {
                trial.Clear();
                trial.AddRange(path);
                if(lead>0)
                {
                    bool first=Extend(link.A,a,true,lead),last=Extend(link.B,b,false,lead);
                    if(!first && !last)break;
                }
                if(!Survey(false))
                {
                    // Equal length detours can straddle a river. If the first
                    // one fails, retry on the side of the original dry bend.
                    if(lead>0 || link.Plan!=null || link.A.Village==link.B.Village || trial.Count==path.Count)continue;
                    trial.Clear();trial.AddRange(path);
                    if(!Survey(true))continue;
                }
                path.Clear();path.AddRange(trial);
                return true;
            }
            return false;

            bool Survey(bool keepBend)
            {
                foreach(var (town,survey) in corridor)
                {
                    if(town.Key==link.A.Key || town.Key==link.B.Key || town.Scale<=0)continue;
                    if(!AvoidThroughBlock(trial,town,survey,width*angle/town.Scale,keepBend))return false;
                }
                return link.Road.FitsRoute(trial,width,head,tail,corridor);
            }

            bool Extend(TownSite site,CityStreetAccess survey,bool first,double lead)
            {
                int index=first?0:trial.Count-1;
                if(survey?.MeasuredGates!=true || !survey.MeasuredDoor(site,trial[index],out var gate))return false;
                int step=first?1:-1;
                int last=index;
                while(last+step>0 && last+step<trial.Count-1)
                {
                    var v=site.LocalMetres(trial[last+step]);
                    if(CityPoint.Distance(gate.Point,new CityPoint(v.x,v.y))>12)break;
                    last+=step;
                }
                var end=site.LocalMetres(trial[last+step]);
                double maxLead=Math.Min(lead,CityPoint.Distance(gate.Point,new CityPoint(end.x,end.y))*.5);
                if(maxLead<12)return false;
                if(last!=index)trial.RemoveRange(first?1:last,Math.Abs(last-index));
                for(int i=1;i<=4;i++)trial.Insert(first?i:trial.Count-i,gate.World(site,maxLead*i/4));
                return true;
            }
        }

        bool AvoidThroughBlock(List<PlanetLocation> path,TownSite town,CityStreetAccess access,double width,
            bool keepBend)
        {
            CityPoint Local(PlanetLocation p)
            {
                var q=town.LocalMetres(p);
                return new CityPoint(q.x,q.y);
            }
            double margin=width+.35;
            bool Clear(CityPoint u,CityPoint v) => access.Curtains?.BlocksApproach(u,v,margin)!=true &&
                !access.BlocksApproach(u,v,margin);
            int lo=path.Count,hi=-1;
            var start=Local(path[0]);
            for(int i=1;i<path.Count;i++)
            {
                var end=Local(path[i]);
                if(!Clear(start,end))
                {
                    lo=Math.Min(lo,i-1);
                    hi=i;
                }
                start=end;
            }
            if(hi<0)return true;
            var from=Local(path[lo]);
            var to=Local(path[hi]);
            double span=(to-from).Length;
            if(span<12 || !Clear(from,from) || !Clear(to,to))return false;
            var axis=(to-from).Normalized;
            var at=CityPoint.Lerp(from,to,Math.Clamp(-CityPoint.Dot(from,axis)/span,.1,.9));
            int side=0,originalTile=-1;
            if(keepBend)
            {
                if(hi!=lo+2)return false;
                var bend=path[lo+1];
                originalTile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(bend)*map.Width,
                    PlanetCoordinateSystem.MapV(bend)*map.Height,map.Width,map.Height);
                if(originalTile<0 || map.Water[originalTile]!=WaterKind.Land || map.Buildings[originalTile]==Structure.Bridge)return false;
                side=Math.Sign(CityPoint.Dot(Local(bend)-at,axis.Perp));
                if(side==0)return false;
            }
            double wing=Math.Min(.28*span,Math.Max(28,Math.Min(300,access.Reach*.65)));
            var best=double.PositiveInfinity;
            CityPoint first=default,last=default;
            for(double reach=12;reach<=Math.Min(span,Math.Max(160,access.ObstacleRadius*2+100));reach*=1.46)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    if(side!=0 && sign!=side)continue;
                    var offset=at+axis.Perp*(sign*reach);
                    if(keepBend)
                    {
                        var via=town.Offset(new Vector2((float)offset.X,(float)offset.Y));
                        if(FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(via)*map.Width,
                            PlanetCoordinateSystem.MapV(via)*map.Height,map.Width,map.Height)!=originalTile)continue;
                    }
                    var left=offset-axis*Math.Min(wing,(at-from).Length*.42);
                    var right=offset+axis*Math.Min(wing,(at-to).Length*.42);
                    double distance=(from-left).Length+(left-right).Length+(right-to).Length;
                    if(distance>=best || distance>span*1.6 || !Clear(from,left) ||
                        !Clear(left,right) || !Clear(right,to))continue;
                    first=left;last=right;best=distance;
                }
                if(!double.IsInfinity(best))break;
            }
            if(double.IsInfinity(best))return false;
            path.RemoveRange(lo+1,hi-lo-1);
            path.Insert(lo+1,town.Offset(new Vector2((float)first.X,(float)first.Y)));
            path.Insert(lo+2,town.Offset(new Vector2((float)last.X,(float)last.Y)));
            return true;
        }
    }
}
