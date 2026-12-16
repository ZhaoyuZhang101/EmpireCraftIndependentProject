using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        // A former city wall often becomes an unbroken ring avenue. Once
        // the gates disappear that avenue has *no* outward terminal nodes.
        // Reuse side-street junctions and long dry frontages as T mouths.
        internal List<Entry> FacingStreets(CityPoint toward,double reach)
        {
            var list=new List<(double cost,Entry item)>();
            if(Era<4 || Pioneer || gates.Count>0)return new List<Entry>();
            double square=reach*reach;
            void Add(CityPoint p,CityPoint axis,StreetClass kind,bool terminal)
            {
                var delta=toward-p;
                if(CityPoint.Dot(delta,delta)>square)return;
                if(!terminal && CityPoint.Dot(delta,axis)<-.1)return;
                double angle=CityPoint.Dot(delta.Normalized,axis);
                list.Add((delta.Length+Math.Max(0,1-angle)*11+
                    (kind==StreetClass.Street?5:0)-(terminal?12:0),new Entry(p,axis,kind)));
            }
            foreach(var e in roads)
            {
                if(e.Kind<StreetClass.Street || e.Kind>StreetClass.Trunk)continue;
                var axis=e.B-e.A;
                double span=axis.Length;
                if(span<.3)continue;
                axis=axis.Normalized;
                if(e.TipA && !e.ClippedA)Add(e.A,axis*(-1),e.Kind,true);
                if(e.TipB && !e.ClippedB)Add(e.B,axis,e.Kind,true);
                var side=axis.Perp;
                if(CityPoint.Dot(toward-e.A,side)<0)side*= -1;
                // At a vertex use the actual node. Do not split the public
                // pavement again within a kerb radius of that vertex.
                if(!e.ClippedA && !e.TipA)Add(e.A,side,e.Kind,false);
                if(!e.ClippedB && !e.TipB)Add(e.B,side,e.Kind,false);
                double radius=HalfWidth(e.Kind)+5;
                if(span<=2*radius)continue;
                double cut=Math.Clamp(CityPoint.Dot(toward-e.A,axis),radius,span-radius);
                Add(e.A+axis*cut,side,e.Kind,false);
                if(span>3*radius)Add((e.A+e.B)*.5,side,e.Kind,false);
            }
            list.Sort((x,y)=>
            {
                int c=x.cost.CompareTo(y.cost);
                if(c==0)c=x.item.Point.X.CompareTo(y.item.Point.X);
                return c==0?x.item.Point.Y.CompareTo(y.item.Point.Y):c;
            });
            var candidates=new List<Entry>();
            foreach(var (_,item) in list)
            {
                bool close=false;
                foreach(var old in candidates)
                    if((old.Point-item.Point).Length<2.5 && CityPoint.Dot(old.Out,item.Out)>.85)
                    {close=true;break;}
                if(close)continue;
                candidates.Add(item);
                if(candidates.Count>=32)break;
            }
            return candidates;
        }

        // Exclude a narrow fork with an existing leg. In particular, a
        // curving belt has two tangents at each survey post, not just one.
        internal bool FreeMouth(CityPoint point,CityPoint outwards)
        {
            foreach(var e in roads)
            {
                if(Math.Min(e.A.X,e.B.X)>point.X+.1 || Math.Min(e.A.Y,e.B.Y)>point.Y+.1 ||
                   Math.Max(e.A.X,e.B.X)<point.X-.1 || Math.Max(e.A.Y,e.B.Y)<point.Y-.1)continue;
                if(CityGeometry.SegmentDistance(point,e.A,e.B,out _)>.08)continue;
                var u=e.A-point;var v=e.B-point;
                if(u.Length>.1 && CityPoint.Dot(u.Normalized,outwards)>.69 ||
                   v.Length>.1 && CityPoint.Dot(v.Normalized,outwards)>.69)return false;
            }
            return true;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        // Coarse A* cells may run past a newly built farm or double back
        // along a headland after each end has snapped to its local street.
        // Keep the funded project, its tile stamps and both actual mouths.
        // No intercity, pass or water crossing is eligible for this shortcut.
        TownMapRoad PaidVillageCollector(Link link,int[] tiles,CityStreetAccess left,CityStreetAccess right)
        {
            var a=link.A;var b=link.B;
            if(link.Construction==null || link.Construction.UsesMountainPass || tiles.Length>10 ||
                boundWorld==null || a.Village==b.Village || a.City?.Realm==null || a.City!=b.City ||
                left==null || right==null || left.Pioneer || right.Pioneer || left.RoadEra<4 || right.RoadEra<4 ||
                a.Scale<=0 || b.Scale<=0)return null;
            foreach(var t in tiles)
                if(map.Buildings[t]==Structure.Bridge || map.Water[t] is not (WaterKind.Land or WaterKind.River))return null;

            var town=a.Village?b:a;var farm=a.Village?a:b;
            var city=a.Village?right:left;var rural=a.Village?left:right;
            float unit=Math.Min(a.Scale,b.Scale);
            double range=(TownMapRoad.CollectorLimit-4)*unit;
            var choices=new List<(double score,CityStreetAccess.Entry l,CityStreetAccess.Entry r)>();
            void Add(CityStreetAccess.Entry x,CityStreetAccess.Entry y)
            {
                if(x.Kind>=StreetClass.Expressway || y.Kind>=StreetClass.Expressway)return;
                var u=AtSite(town,y.World(farm))-x.Point;
                if(u.Length<3 || u.Length*town.Scale>range)return;
                var v=AtSite(farm,x.World(town))-y.Point;
                double align=CityPoint.Dot(u.Normalized,x.Out)+CityPoint.Dot(v.Normalized,y.Out);
                double score=u.Length+(2-align)*16+(x.Kind==StreetClass.Lane?5:0);
                foreach(var other in choices)
                    if((other.l.Point-x.Point).Length<.3 && (other.r.Point-y.Point).Length<.3)return;
                choices.Add((score,x,y));
            }
            var arms=city.FacingStreets(AtSite(town,farm.Location),(rural.Reach*farm.Scale+range)/town.Scale);
            foreach(var tip in rural.Ends)
            {
                var end=tip.World(farm);
                if(!Dry(end))continue;
                if(city.Join(town,end,out var nearest,range/town.Scale))
                {
                    Add(nearest,tip);
                    if(!arms.Contains(nearest))arms.Add(nearest);
                }
            }
            foreach(var arm in arms)
            {
                var start=arm.World(town);
                if(!Dry(start))continue;
                if(rural.Join(farm,start,out var nearest,range/farm.Scale))Add(arm,nearest);
                // On a peninsula the closest arm may face the wrong bay.
                // Also consider a slightly more distant arm of the ring road.
                foreach(var tip in rural.Ends)Add(arm,tip);
            }
            choices.Sort((u,v)=>u.score.CompareTo(v.score));

            int attempts=0;
            int head=(tiles.Length+1)/2;
            foreach(var (_,x,y) in choices)
            {
                var from=x.World(town);var to=y.World(farm);
                var u=AtSite(town,to);var v=AtSite(farm,from);
                if(!Dry(from) || !Dry(to) || !city.FreeMouth(x.Point,(u-x.Point).Normalized) ||
                    !rural.FreeMouth(y.Point,(v-y.Point).Normalized) || !city.EmptyApron(town,x,to) ||
                    !rural.EmptyApron(farm,y,from) ||
                    ConflictsWithRail(town,x.Point,u,2.1) || ConflictsWithRail(farm,v,y.Point,2.1))continue;
                if(++attempts>14)break;
                for(int k=0;k<2;k++)
                {
                    var line=k==0?Fillet(town,x,farm,y):new[]{from,to};
                    if(a.Village)Array.Reverse(line);
                    float width=Mathf.Min(.034f,(k==0?2.1f:1.71f)*unit/angle);
                    if(rural.Era<=1)width=Mathf.Min(width,(float)(rural.HalfWidth(y.Kind)*farm.Scale/angle));
                    if(!link.Road.FitsRoute(new List<PlanetLocation>(line),width,width,width,corridor))continue;
                    var road=new TownMapRoad(root,map,line,angle,mapRenderer,tiles,width,width,width,false,head,tiles.Length-head);
                    if(road.TotalLength<=TownMapRoad.CollectorLimit*unit && road.DryMarket(corridor) && OnLand(road))
                    {
                        road.PaidVillageStreet=true;
                        return road;
                    }
                    road.Dispose();
                }
            }
            return null;

            bool Dry(PlanetLocation p)
            {
                int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(p)*map.Width,
                    PlanetCoordinateSystem.MapV(p)*map.Height,map.Width,map.Height);
                if(tile<0 || map.Buildings[tile]==Structure.Bridge)return false;
                var owner=boundWorld.RealmAt(tile);
                return (owner==null || owner==town.City.Realm) &&
                    TownSettlement.SurveyTerrain(town,map,town.LocalMetres(p),true)==UrbanTerrainKind.DryFlat;
            }
            bool OnLand(TownMapRoad road)
            {
                int steps=(int)Math.Ceiling(road.TotalLength/(unit*2));
                for(int i=1;i<steps;i++)if(!Dry(road.At((float)i/steps)))return false;
                return true;
            }
        }

        // Attach a missing collector across the short gap between facing
        // urban blocks, including places where neither ring has a stub.
        // Longer freight routes still require a real construction project.
        void ConnectBoulevards(TownSite a,TownSite b,Joint joint)
        {
            var left=joint.Left;var right=joint.Right;
            if(joint.Paid!=null || left.Era<4 || right.Era<4 || joint.Surfaces.Count!=0 ||
               left.Pioneer || right.Pioneer || a.Scale<=0 || b.Scale<=0)return;
            double range=92*Math.Min(a.Scale,b.Scale);
            var choices=new List<(double cost,CityStreetAccess.Entry first,CityStreetAccess.Entry last)>();
            void Survey(TownSite from,TownSite to,CityStreetAccess own,CityStreetAccess far,bool reverse)
            {
                var toward=AtSite(from,to.Location);
                double reach=(far.Reach*to.Scale+range)/from.Scale;
                foreach(var start in own.FacingStreets(toward,reach))
                {
                    var origin=start.World(from);
                    if(!far.Join(to,origin,out var finish,range/to.Scale) ||
                       finish.Kind<StreetClass.Street || finish.Kind>=StreetClass.Expressway)continue;
                    var goal=finish.World(to);
                    var endFrom=AtSite(from,goal);
                    var vec=endFrom-start.Point;
                    double length=vec.Length;
                    if(length<.9 || length*from.Scale>range)continue;
                    var dir=vec.Normalized;
                    var startTo=AtSite(to,origin);
                    var back=(startTo-finish.Point).Normalized;
                    double x=CityPoint.Dot(start.Out,dir),y=CityPoint.Dot(finish.Out,back);
                    if(x<.53 || y<.38)continue;
                    double cost=length+28*(2-x-y)+(start.Kind==StreetClass.Street?5:0)+
                        (finish.Kind==StreetClass.Street?5:0);
                    double half=Math.Min(3.25,Math.Min(own.HalfWidth(start.Kind),far.HalfWidth(finish.Kind)));
                    cost+=Math.Max(own.Railway?.RoadApproachCost(start.Point,endFrom,half)??0,
                        far.Railway?.RoadApproachCost(startTo,finish.Point,half)??0);
                    choices.Add((cost,reverse?finish:start,reverse?start:finish));
                }
            }
            Survey(a,b,left,right,false);
            Survey(b,a,right,left,true);
            if(choices.Count==0)return;
            choices.Sort((x,y)=>x.cost.CompareTo(y.cost));
            int budget=6;
            foreach(var (_,l,r) in choices)
            {
                var first=l.World(a);var last=r.World(b);
                var u=AtSite(a,last);var v=AtSite(b,first);
                if(!left.FreeMouth(l.Point,(u-l.Point).Normalized) ||
                   !right.FreeMouth(r.Point,(v-r.Point).Normalized) ||
                   !left.EmptyApron(a,l,last) || !right.EmptyApron(b,r,first))continue;
                double half=Math.Min(3.25,Math.Min(left.HalfWidth(l.Kind),right.HalfWidth(r.Kind)));
                if(ConflictsWithRail(a,l.Point,u,half) || ConflictsWithRail(b,v,r.Point,half))continue;
                var line=Fillet(a,l,b,r);
                bool dry=true;
                for(int k=1;k<line.Length && dry;k++)
                {
                    var x=AtSite(a,line[k-1]);var y=AtSite(a,line[k]);
                    int count=Math.Max(1,(int)Math.Ceiling((y-x).Length/2.1));
                    for(int j=0;j<=count;j++)
                    {
                        var pos=CityPoint.Lerp(x,y,(double)j/count);
                        if(TownSettlement.SurveyTerrain(a,map,new Vector2((float)pos.X,(float)pos.Y),true)!=UrbanTerrainKind.DryFlat)
                        {dry=false;break;}
                    }
                }
                if(!dry)continue;
                if(--budget<0)break;
                float width=(float)(half*Math.Min(a.Scale,b.Scale)/angle);
                var road=new TownMapRoad(root,map,line,angle,null,null,width);
                corridor.Clear();corridor.Add((a,left));corridor.Add((b,right));
                StreetMaps.Surroundings(road.At(.5f),road.TotalLength*.5+angle,corridor);
                if(!road.HasContinuousGround() || CutsBuilding(road))
                {road.Dispose();continue;}
                road.PrintAs(l.Kind>=StreetClass.Arterial && r.Kind>=StreetClass.Arterial?StreetClass.Trunk:StreetClass.Street);
                road.SetSurfaceStyle(Math.Min(left.Era,right.Era)>=5 ? TownMapRoad.SurfaceStyle.CityAsphalt :
                    TownMapRoad.SurfaceStyle.UrbanCollector);
                road.SurveyStreet(StreetMaps,a,b,left,right,true,corridor);
                if(road.StreetJoin==null){road.Dispose();continue;}
                joint.Surfaces.Add(road);
                break;
            }
        }
    }
}
