using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        // A local builder can own the last stretch from a farm lane to
        // its own market. Publish that connection only when its crew is done.
        internal CityStreetJoin FarmMouth;

        // Both walkable shoulders must be dry, including the portions of
        // strategic river cells that belong to the bank. No bridge rights.
        internal bool DryMarket(List<(TownSite site,CityStreetAccess access)> neighbours)=>
            HasPath && HasContinuousGround() && DryStreet(rows,neighbours);

        internal CityStreetJoin SurveyMarket(TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right,
            CityStreetAccess.Entry from,CityStreetAccess.Entry into,double half,StreetClass kind=StreetClass.Lane)
        {
            if(left.Era>1 || right.Era>1 || length<.25*a.Scale || length>520*Math.Min(a.Scale,b.Scale))return null;
            // A gate on a continuous segment is not a free end. Do not
            // shorten a wall approach to make a fake terminal node.
            if(!left.PublicEnd(from) || !right.PublicEnd(into))return null;
            var path=SimplifiedArc(a,rows);
            if(path.Length<2 || (path[0]-path[path.Length-1]).Length<.25)return null;
            path[0]=from.Point;
            return new CityStreetJoin(a,b,left,right,kind,half,path,Local(b,first),
                into.Point,from.Point,into.Point);
        }
    }

    internal sealed partial class CityStreetAccess
    {
        // An old walled town may contain a separate village. Its last
        // radial road can stop exactly on a ring lane. The graph node has
        // degree three, but only one trunk touches it, so no turn or
        // through route needs to move to join the two survey sheets.
        internal bool PublicEnd(Entry end)
        {
            if(Ends.Contains(end))return true;
            if(TwinPerimeter.Length==0 || end.Kind!=StreetClass.Trunk ||
                !CityGeometry.Contains(TwinPerimeter,end.Point))return false;
            bool lane=false;
            int trunks=0;
            foreach(var e in roads)
            {
                if(!e.A.Equals(end.Point) && !e.B.Equals(end.Point))continue;
                if(e.Kind==StreetClass.Lane)lane=true;
                else if(e.Kind==StreetClass.Trunk)trunks++;
                else return false;
            }
            return lane && trunks==1;
        }

        internal List<Entry> InsideArms(CityPoint village)
        {
            if(TwinPerimeter.Length==0 || !CityGeometry.Contains(TwinPerimeter,village))return null;
            var starts=new List<Entry>();
            void Add(CityPoint p,CityPoint q)
            {
                var u=(p-q).Normalized;
                if(CityPoint.Dot(village-p,u)<=0 || (village-p).Length>118)return;
                var arm=new Entry(p,u,StreetClass.Trunk);
                if(CityGeometry.Contains(TwinPerimeter,p) && PublicEnd(arm))starts.Add(arm);
            }
            foreach(var edge in roads)
            {
                if(edge.Kind!=StreetClass.Trunk || edge.ClippedA || edge.ClippedB)continue;
                Add(edge.A,edge.B);
                Add(edge.B,edge.A);
            }
            return starts.Count>0?starts:null;
        }

        // Include the end of a real gate apron first. A field/hamlet turning
        // can be closer than that gate, but must not become a new wall opening.
        internal void MarketExits(List<Entry> into)
        {
            foreach(var end in Ends)
            {
                if(end.Kind!=StreetClass.Trunk || end.Point.Length<10)continue;
                if(Curtains!=null && Curtains.Blocked(end.Point,end.Point,1))continue;
                into.Add(end);
            }
            foreach(var gate in gates)
            {
                bool used=false;
                foreach(var e in into)
                    if((e.Point-gate.Point).Length<15 && CityPoint.Dot(e.Out,gate.Out)>.5)
                    {used=true;break;}
                if(!used)into.Add(gate);
            }
        }

    }

    internal sealed partial class TownRoadNetwork
    {
        // A local walk to an adjacent settlement below the level of a funded
        // road. Never add a trade link, tile stamp, free bridge, tax route or
        // diplomatic passage. Only connect already inhabited dry home land.
        bool MarketNeighbours(TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right)
        {
            if(a.Village || b.Village || a.City==null || b.City==null || boundWorld==null ||
                a.City.Realm==null || a.City.Realm!=b.City.Realm || a.City==b.City ||
                left.TwinKeys.Contains(b.Key) || right.TwinKeys.Contains(a.Key) ||
                CityStyleSystem.Roadless(a.City) || CityStyleSystem.Roadless(b.City))return false;
            if(Separation(a.Location,b.Location)>angle*15)return false;
            var key=(Math.Min(a.Key,b.Key),Math.Max(a.Key,b.Key));
            if(RoadBuildingSystem.Get(key) is RoadLink r && (r.building>0 || r.grade>0))return false;
            // Use the core's relative-neighbour graph. It suppresses a
            // diagonal when the two towns share a closer market in between.
            var plan=RoadNetwork.PlanOf(key);
            return plan?.tiles?.Count>=2 && a.City.NeighbourCities.Contains(b.City);
        }

        static CityPoint AtSite(TownSite town, PlanetLocation loc)
        {
            var p=town.LocalMetres(loc);
            return new CityPoint(p.x,p.y);
        }
        static PlanetLocation WorldAt(TownSite town,CityPoint p)=>
            town.Offset(new Vector2((float)p.X,(float)p.Y));

        // Keep the short original street connection exactly in register
        // with the regional sheet, including when street meshes are culled.
        TownMapRoad PrintSeam(TownSite a,CityStreetJoin seam)
        {
            if(seam==null)return null;
            var pts=new PlanetLocation[seam.PathA.Length];
            for(int i=0;i<pts.Length;i++)pts[i]=WorldAt(a,seam.PathA[i]);
            float half=(float)(Math.Min(seam.HalfA*.64,3.62)*a.Scale/angle);
            var road=new TownMapRoad(root,map,pts,angle,null,null,half);
            if(!road.HasContinuousGround()){road.Dispose();return null;}
            road.PrintAs(seam.Kind);
            return road;
        }

        // Match both tangents even if a fishing village has to go round
        // the landward side of a wall. Put more samples near the
        // ends so that even a long approach runs square to its gate.
        static PlanetLocation[] FarmApproach(TownSite a,TownSite b,CityStreetAccess.Entry p,
            CityStreetAccess.Entry q,double turn)
        {
            var x=p.Point;var y=AtSite(a,q.World(b));
            double gap=(y-x).Length;
            int steps=Math.Clamp((int)Math.Ceiling(gap*.45),12,56);
            double h=Math.Min(41,gap*turn);
            var z=x+p.Out*h;
            var w=AtSite(a,q.World(b,h*a.Scale/b.Scale));
            var path=new PlanetLocation[steps+1];
            path[0]=p.World(a);path[steps]=q.World(b);
            for(int i=1;i<steps;i++)
            {
                double u=(double)i/steps;
                double t=u*(.4+.6*u*(3-2*u)),s=1-t;
                path[i]=WorldAt(a,x*(s*s*s)+z*(3*s*s*t)+w*(3*s*t*t)+y*(t*t*t));
            }
            return path;
        }

        // A coarse A* cell can lie behind a newly surveyed field. If the
        // old road would cut through a parcel, join the two facing dead ends
        // on this one block. Leave the project, tile stamps and builder intact.
        TownMapRoad TryFarmMouth(Link link,int[] tiles,CityStreetAccess left,CityStreetAccess right,bool inside=false)
        {
            var a=link.A;var b=link.B;
            if(link.Plan!=null || link.Construction==null || link.Construction.UsesMountainPass ||
                tiles.Length>12 || boundWorld==null || a.Village==b.Village ||
                a.City?.Realm==null || a.City!=b.City || left==null || right==null ||
                left.Pioneer || right.Pioneer || left.Era>1 || right.Era>1 || a.Scale<=0 || b.Scale<=0)
                return null;
            foreach(int t in tiles)
                if(map.Buildings[t]==Structure.Bridge || map.Water[t] is not (WaterKind.Land or WaterKind.River))return null;

            var starts=left.Ends;var ends=right.Ends;
            if(inside)
            {
                if(a.Village)ends=right.InsideArms(AtSite(b,a.Location));
                else starts=left.InsideArms(AtSite(a,b.Location));
                if(starts==null || ends==null)return null;
            }
            var options=new List<(double score,CityStreetAccess.Entry p,CityStreetAccess.Entry q)>();
            foreach(var p in starts)
            foreach(var q in ends)
            {
                if(p.Kind!=StreetClass.Trunk || q.Kind!=StreetClass.Trunk)continue;
                var end=AtSite(a,q.World(b));
                var delta=end-p.Point;
                double gap=delta.Length;
                if(gap<.5 || gap>(inside?54:175) || gap*a.Scale>Separation(a.Location,b.Location))continue;
                var dir=delta.Normalized;
                double x=CityPoint.Dot(dir,p.Out);
                double y=CityPoint.Dot(dir,(end-AtSite(a,q.World(b,1))).Normalized);
                double farm=a.Village?x:y,city=a.Village?y:x;
                if(farm<.22 || city<(inside?.25:-.48))continue;
                // Only an existing, outward gate apron can turn back along
                // the exterior of a wall. Never project through an interior
                // junction to reach the shorter side of a narrow headland.
                if((gap>82 || city<.25) &&
                    !(a.Village ? right.ThresholdBehind(q.Point,out _) : left.ThresholdBehind(p.Point,out _)))continue;
                options.Add((gap+16*(2-x-y),p,q));
            }
            options.Sort((u,v)=>u.score.CompareTo(v.score));
            bool OnHomeLand(PlanetLocation point)
            {
                int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(point)*map.Width,
                    PlanetCoordinateSystem.MapV(point)*map.Height,map.Width,map.Height);
                if(tile<0 || map.Buildings[tile]==Structure.Bridge)return false;
                if(inside && !CityGeometry.Contains(a.Village?right.TwinPerimeter:left.TwinPerimeter,
                    AtSite(a.Village?b:a,point)))return false;
                var owner=boundWorld.RealmAt(tile);
                return (owner==null || owner==a.City.Realm) &&
                    TownSettlement.SurveyTerrain(a,map,a.LocalMetres(point),true)==UrbanTerrainKind.DryFlat;
            }
            int head=(tiles.Length+1)/2;
            float full=(float)(Math.Min(left.HalfWidth(StreetClass.Trunk)*a.Scale,
                right.HalfWidth(StreetClass.Trunk)*b.Scale)/angle);
            float verge=Mathf.Min(.034f,2.15f*Mathf.Min(a.Scale,b.Scale)/angle);
            int attempts=0;
            foreach(var (_,p,q) in options)
            {
                if(++attempts>4)break;
                for(int trial=0;trial<3;trial++)
                {
                    var path=trial==2 ? Fillet(a,p,b,q) : FarmApproach(a,b,p,q,trial==0?.38:.23);
                    if(Array.Exists(path,point=>!OnHomeLand(point)))continue;
                    var stops=new List<PlanetLocation>(path);
                    for(int tier=0;tier<2;tier++)
                    {
                        float width=tier==0?full:verge;
                        if(!link.Road.FitsRoute(stops,width,width,width,corridor))continue;
                        var road=new TownMapRoad(root,map,path,angle,mapRenderer,tiles,width,width,width,false,head,tiles.Length-head);
                        if(road.DryMarket(corridor))
                        {
                            var join=road.SurveyMarket(a,b,left,right,p,q,width*angle,StreetClass.Trunk);
                            if(join!=null && !ThirdPartyObstruction(a,b,join))
                            {
                                road.FarmMouth=join;
                                return road;
                            }
                        }
                        road.Dispose();
                    }
                }
            }
            return null;
        }

        TownMapRoad MarketPath(TownSite a,TownSite b,Joint joint)
        {
            var left=joint.Left;var right=joint.Right;
            var first=new List<CityStreetAccess.Entry>();
            var last=new List<CityStreetAccess.Entry>();
            left.MarketExits(first);right.MarketExits(last);
            if(first.Count==0 || last.Count==0)return null;
            var options=new List<(double score,CityStreetAccess.Entry p,CityStreetAccess.Entry q)>();
            foreach(var p in first)
            foreach(var q in last)
            {
                var end=AtSite(a,q.World(b));
                var delta=end-p.Point;
                double len=delta.Length;
                if(len<.25 || len>740)continue;
                var dir=delta.Normalized;
                var outB=(AtSite(a,q.World(b,1))-end).Normalized;
                double x=CityPoint.Dot(dir,p.Out),y=-CityPoint.Dot(dir,outB);
                if(x<-.08 || y<-.08)continue;
                options.Add((len+(2-x-y)*31,p,q));
            }
            options.Sort((u,v)=>u.score.CompareTo(v.score));
            if(options.Count==0)return null;
            corridor.Clear();corridor.Add((a,left));corridor.Add((b,right));
            var centre=a.Offset(a.LocalMetres(b.Location)*.5f);
            StreetMaps.Surroundings(centre,Separation(a.Location,b.Location)*.6+angle,corridor);
            float width=1.45f*Mathf.Min(a.Scale,b.Scale)/angle;
            var stops=new List<PlanetLocation>(18);
            bool Local()
            {
                for(int i=1;i<stops.Count;i++)
                {
                    var u=stops[i-1];var v=stops[i];
                    int count=Math.Max(1,(int)Math.Ceiling(Separation(u,v)/(angle*.17)));
                    var start=a.LocalMetres(u);var end=a.LocalMetres(v);
                    for(int j=i==1?0:1;j<=count;j++)
                    {
                        var p=a.Offset(Vector2.Lerp(start,end,j/(float)count));
                        int t=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(p)*map.Width,
                            PlanetCoordinateSystem.MapV(p)*map.Height,map.Width,map.Height);
                        if(t<0 || boundWorld.RealmAt(t)!=a.City.Realm)return false;
                        // RoadTile tests a strategic tile's centre. An entire
                        // river tile can contain tens of metres of dry bank.
                        // Keep its ownership check, then survey the actual
                        // feet and both verges on the curved geographic bank.
                        if(map.Water[t] is not (WaterKind.River or WaterKind.Land))return false;
                        if(map.Facts?.RiverCurves?.SegmentCount is not >0 && !SettlementGround.RoadTile(map,t))return false;
                        if(TownSettlement.SurveyTerrain(a,map,a.LocalMetres(p),true)!=UrbanTerrainKind.DryFlat)return false;
                    }
                }
                return true;
            }
            TownMapRoad Build(CityStreetAccess.Entry origin,CityStreetAccess.Entry target)
            {
                foreach(var (s,access) in corridor)
                {
                    double margin=width*angle/s.Scale+.12;
                    var x=AtSite(s,stops[0]);
                    for(int i=1;i<stops.Count;i++)
                    {
                        var y=AtSite(s,stops[i]);
                        if(access.RoadObstacle(x,y,margin)!=null ||
                           access.Curtains?.Blocked(x,y,margin)==true)return null;
                        x=y;
                    }
                }
                if(!Local())return null;
                var road=new TownMapRoad(root,map,stops.ToArray(),angle,null,null,width);
                if(!road.DryMarket(corridor)){road.Dispose();return null;}
                joint.Seam=road.SurveyMarket(a,b,left,right,origin,target,width*angle);
                road.PrintAs(StreetClass.Lane);
                return road;
            }
            // Try the smooth home-to-home route, then follow the same core
            // survey around rivers and ridges. Keep at most one local link.
            var route=RoadNetwork.PlanOf((a.Key,b.Key))?.tiles;
            for(int pass=0;pass<2;pass++)
            {
                int tried=0;
                foreach(var (_,p,q) in options)
                {
                    if(tried++>=7)break;
                    stops.Clear();
                    var x=p.World(a);var y=q.World(b);
                    double d=Separation(x,y)/Math.Min(a.Scale,b.Scale);
                    double throat=Math.Min(9,d*.2);
                    stops.Add(x);
                    if(throat>2)stops.Add(p.World(a,throat));
                    if(pass==1)
                    {
                        if(route==null || route.Count<=2)break;
                        for(int n=1;n+1<route.Count;n++)
                        {
                            int k=route[n];
                            var point=PlanetCoordinateSystem.FromMapUV((k%map.Width+.5)/map.Width,(k/map.Width+.5)/map.Height);
                            if(Separation(a.Location,point)<(p.Point.Length+10)*a.Scale ||
                                Separation(b.Location,point)<(q.Point.Length+10)*b.Scale)continue;
                            stops.Add(point);
                        }
                    }
                    if(throat>2)stops.Add(q.World(b,throat));
                    stops.Add(y);
                    var choice=Build(p,q);
                    if(choice!=null)return choice;
                    if(RoundBuildings(stops,width))
                    {
                        choice=Build(p,q);
                        if(choice!=null)return choice;
                    }
                }
            }
            return null;
        }
    }
}
