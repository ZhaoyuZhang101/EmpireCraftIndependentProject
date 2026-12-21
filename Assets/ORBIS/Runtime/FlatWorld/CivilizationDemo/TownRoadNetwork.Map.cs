using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal CityMapLayer StreetMaps;
        readonly List<CityStreetJoin> borderStreets=new();
        readonly List<CityStreetJoin> completedStreets=new();

        internal void StreetConnections(int key,List<CityStreetJoin> into)
        {
            into.Clear();
            if(StreetMaps==null)return;
            Append(completedStreets);
            Append(borderStreets);
            void Append(List<CityStreetJoin> joins)
            {
                foreach(var s in joins)
                {
                    if(s.A!=key && s.B!=key || StreetMaps.Access(s.A)!=s.Left || StreetMaps.Access(s.B)!=s.Right)continue;
                    if(StreetMaps.StreetPlan(s.Other(key))!=null)into.Add(s);
                }
            }
        }

        // Facing streets in a continuous built-up neighbourhood can share a
        // short apron. These are local intersections only, never trade links,
        // free bridges, border crossings or replacements for paid roadworks.
        sealed class Joint
        {
            internal CityStreetAccess Left, Right;
            internal TownMapRoad Paid, Walk;
            internal bool Market,Neighbour;
            internal int Territory,Terrain;
            internal CityStreetJoin Seam;
            internal bool Passable;
            internal int SurveyVersion;
            internal readonly List<TownMapRoad> Surfaces = new();
            internal void Dispose()
            {
                Walk?.Dispose();Walk=null;
                foreach (var road in Surfaces) road.Dispose();
                Surfaces.Clear();
            }
            internal int Seen;
        }
        readonly Dictionary<(int,int),Joint> junctions=new();
        readonly List<(int,int)> expired=new();
        internal int DistrictJoins { get; private set; }
        int stamp;

        internal void DrawDistrictJoins(FlatScrollNavigator nav,IReadOnlyList<TownSite> visible)
        {
            DistrictJoins=0;
            borderStreets.Clear();
            if(StreetMaps==null || nav.ParchmentSceneryWeight<=0)
            {
                ClearDistrictJoins();
                return;
            }
            stamp++;
            int budget=3;
            for(int i=0;i<visible.Count;i++)
            {
                var x=visible[i];
                var ax=StreetMaps.Access(x.Key);
                if(ax==null || ax.Pioneer || x.City?.Realm==null)continue;
                for(int j=i+1;j<visible.Count;j++)
                {
                    var y=visible[j];
                    if(x.City.Realm!=y.City?.Realm)continue;
                    var ay=StreetMaps.Access(y.Key);
                    if(ay==null || ay.Pioneer)continue;
                    bool historic=ax.Era<4 || ay.Era<4;
                    // A modern public ring can be a closed loop without a dead end.
                    // Its village still keeps the original cadastral period.
                    bool crossBlock=x.Village!=y.Village && x.City!=y.City && ax.RoadEra>=4 && ay.RoadEra>=4;
                    if(historic && !crossBlock && (ax.Ends.Count==0 || ay.Ends.Count==0))continue;
                    double reach=ax.Reach*x.Scale + ay.Reach*y.Scale + Math.Max(x.Scale,y.Scale)*(historic?42:92);
                    double distance=Separation(x.Location,y.Location);
                    if(distance>reach && (crossBlock || !historic || distance>angle*15))continue;
                    if(ax.TwinKeys.Contains(y.Key) || ay.TwinKeys.Contains(x.Key))continue;
                    var link=FindLink(x.Key,y.Key);
                    if(link?.Road?.FarmMouth!=null)continue;
                    bool neighbour=link==null && crossBlock;
                    if(neighbour && !(x.Village?NeighbourReady(x,y,ax,ay):NeighbourReady(y,x,ay,ax)))continue;
                    bool market=historic && link==null && MarketNeighbours(x,y,ax,ay);
                    if(distance>reach && !market)continue;
                    bool passable=link==null ? neighbour || !historic || market && ax.Era<=1 && ay.Era<=1 : link.Open && !link.Building &&
                        link.RejectedA==null && link.RejectedB==null && link.Road?.BuiltProgress>=.99999f;
                    if(!passable && !historic)continue;
                    bool stable=x.Key<y.Key;
                    var left=stable?ax:ay;var right=stable?ay:ax;
                    var a=stable?x:y;var b=stable?y:x;
                    var key=(a.Key,b.Key);
                    bool rebuild=!junctions.TryGetValue(key,out var joint) || joint.Left!=left || joint.Right!=right ||
                        joint.Paid!=link?.Road || joint.Passable!=passable || joint.Market!=market ||
                        joint.Neighbour!=neighbour || neighbour && (joint.Territory!=boundWorld.TerritoryRevision ||
                            joint.Terrain!=map.EffectiveTerrainRevision);
                    if(!rebuild && joint.SurveyVersion!=StreetMaps.StreetRevision)
                    {
                        // Publishing a distant town need not invalidate both
                        // paving meshes and their shared walking graph.
                        joint.SurveyVersion=StreetMaps.StreetRevision;
                        if(neighbour && joint.Surfaces.Count==0)rebuild=true;
                        if(joint.Seam!=null)rebuild=ThirdPartyObstruction(a,b,joint.Seam);
                        if(!rebuild && (joint.Walk!=null || joint.Surfaces.Count!=0))
                        {
                            corridor.Clear();
                            var middle=a.Offset(a.LocalMetres(b.Location)*.5f);
                            StreetMaps.Surroundings(middle,distance*.6+angle,corridor);
                            if(joint.Walk!=null && CutsBuilding(joint.Walk))rebuild=true;
                            foreach(var projected in joint.Surfaces)
                                if(CutsBuilding(projected)){rebuild=true;break;}
                        }
                    }
                    if(rebuild)
                    {
                        if(budget<=0)continue;
                        budget--;
                        joint?.Dispose();
                        joint=new Joint { Left=left,Right=right,Paid=link?.Road,Passable=passable,
                            SurveyVersion=StreetMaps.StreetRevision,Neighbour=neighbour,
                            Territory=neighbour?boundWorld.TerritoryRevision:0,Terrain=neighbour?map.EffectiveTerrainRevision:0 };
                        if(neighbour)JoinNeighbourLane(a,b,joint);
                        else if(historic)
                        {
                            joint.Market=market;
                            joint.Seam=MeetTrunks(a,b,left,right,link?.Road!=null,passable);
                            if(link==null && joint.Seam!=null)joint.Walk=PrintSeam(a,joint.Seam);
                            else if(market)joint.Walk=MarketPath(a,b,joint);
                        }
                        else
                        {
                            JoinCorners(a,b,joint);
                            ConnectBoulevards(a,b,joint);
                        }
                        junctions[key]=joint;
                    }
                    joint.Seen=stamp;
                    if(joint.Seam!=null){borderStreets.Add(joint.Seam);DistrictJoins++;}
                    if(joint.Walk!=null)
                    {
                        if(joint.Seam==null)DistrictJoins++;
                        joint.Walk.BindStreetEnds(StreetMaps,a,b,left,right);
                        joint.Walk.Refresh(StreetView?.CoversConnection(joint.Seam)==true ? null : nav);
                    }
                    DistrictJoins+=joint.Surfaces.Count;
                    foreach (var surface in joint.Surfaces)
                    {
                        surface.SurveyStreet(StreetMaps,a,b,left,right,true,corridor);
                        if(neighbour && (surface.StreetJoin?.Passable!=true || !surface.HasContinuousGround()))
                        {
                            // A new obstruction closes both the path and its ink together.
                            joint.Seen=stamp-1;
                            DistrictJoins--;
                            continue;
                        }
                        if(surface.StreetJoin!=null)borderStreets.Add(surface.StreetJoin);
                        surface.Refresh(nav);
                    }
                }
            }
            expired.Clear();
            foreach(var pair in junctions)
                if(pair.Value.Seen!=stamp)
                {
                    pair.Value.Dispose();
                    expired.Add(pair.Key);
                }
            foreach(var k in expired)junctions.Remove(k);
        }

        void ClearDistrictJoins()
        {
            foreach(var joint in junctions.Values)joint.Dispose();
            junctions.Clear();
            borderStreets.Clear();
            completedStreets.Clear();
            DistrictJoins=0;
        }

        // Adjacent surveys stop at opposite sides of their allocation line.
        // The narrow band between them is often smaller than a carriageway.
        // An existing road project can also own a short verge between two
        // caps that no longer overlap after replanning. The paving can meet
        // during works, but the walking graph waits until the road opens.
        CityStreetJoin MeetTrunks(TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right,
            bool funded,bool passable)
        {
            if(left.Pioneer || right.Pioneer || a.Scale<=0 || b.Scale<=0 ||
                a.City?.Realm==null || a.City.Realm!=b.City?.Realm)return null;
            var town=SettlementOf?.Invoke(a);
            if(town==null)return null;
            var kind=StreetClass.Trunk;
            double halfA=left.HalfWidth(kind),halfB=right.HalfWidth(kind)*b.Scale/a.Scale;
            double half=Math.Min(halfA,halfB);
            CityPoint Local(TownSite site,PlanetLocation location)
            {
                var p=site.LocalMetres(location);
                return new CityPoint(p.x,p.y);
            }
            bool Dry(CityPoint p)=>town.SurveyTerrain(new Vector2((float)p.X,(float)p.Y),true)==UrbanTerrainKind.DryFlat;
            double best=double.MaxValue;
            CityStreetJoin match=null;
            foreach(var p in left.Ends)
            foreach(var q in right.Ends)
            {
                if(p.Kind!=kind || q.Kind!=kind)continue;
                var tail=Local(a,q.World(b));
                var delta=tail-p.Point;
                double gap=delta.Length;
                if(gap>halfA+halfB+(funded?2*half:0)+.001)continue;
                var dir=(Local(a,q.World(b,1))-tail).Normalized;
                double facing=-CityPoint.Dot(p.Out,dir);
                if(facing<.72 || CityPoint.Dot(delta,p.Out)<-half || CityPoint.Dot(delta,dir)>half)continue;
                double cost=gap+8*(1-facing);
                if(cost>=best)continue;
                double u=left.TailLength(p),v=right.TailLength(q);
                var start=p.Point-p.Out*u;
                var end=Local(a,q.World(b,-v));
                double reach=CityPoint.Distance(start,end);
                if(reach<.5 || CityPoint.Dot(end-start,p.Out)<.5*reach ||
                    CityPoint.Dot(start-end,dir)<.5*reach)continue;
                var control=start+p.Out*(reach/3);
                var finish=end+dir*(reach/3);
                int steps=Math.Clamp((int)Math.Ceiling(reach/1.85),4,18);
                var path=new CityPoint[steps+1];
                path[0]=start;
                for(int i=1;i<=steps;i++)
                {
                    double t=i/(double)steps,s=1-t;
                    path[i]=start*(s*s*s)+control*(3*s*s*t)+finish*(3*s*t*t)+end*(t*t*t);
                }
                var entryB=Local(b,p.World(a,-u));
                var exitB=q.Point-q.Out*v;
                var join=new CityStreetJoin(a,b,left,right,kind,half*a.Scale,path,entryB,exitB,p.Point,q.Point,passable);
                bool clear=true;
                for(int i=1;i<path.Length && clear;i++)
                {
                    var x=path[i-1];var y=path[i];
                    var r=join.PathB[i-1];var s=join.PathB[i];
                    if(left.RoadObstacle(x,y,half+.10)!=null || left.Curtains?.Blocked(x,y,half+.08)==true ||
                        right.RoadObstacle(r,s,join.HalfB+.10)!=null || right.Curtains?.Blocked(r,s,join.HalfB+.08)==true)
                    {clear=false;break;}
                    var edge=(y-x).Normalized.Perp*half;
                    int count=Math.Max(1,(int)Math.Ceiling((y-x).Length));
                    for(int j=i==1?0:1;j<=count;j++)
                    {
                        var z=CityPoint.Lerp(x,y,(double)j/count);
                        if(!Dry(z) || !Dry(z+edge) || !Dry(z-edge)){clear=false;break;}
                    }
                }
                if(clear && !ThirdPartyObstruction(a,b,join)){match=join;best=cost;}
            }
            return match;
        }

        // A third town can grow onto a previously clear junction. A local
        // bend must not be allowed to substitute for a gate on that sheet.
        bool ThirdPartyObstruction(TownSite a,TownSite b,CityStreetJoin join)
        {
            if(StreetMaps==null)return false;
            var path=join.PathA;
            var centre=path[path.Length/2];
            double radius=0;
            foreach(var p in path)radius=Math.Max(radius,CityPoint.Distance(centre,p));
            PlanetLocation World(CityPoint p)=>a.Offset(new Vector2((float)p.X,(float)p.Y));
            var nearby=new List<(TownSite site,CityStreetAccess access)>();
            StreetMaps.Surroundings(World(centre),(radius+join.HalfA+.35)*a.Scale,nearby);
            foreach(var (site,access) in nearby)
            {
                if(site.Key==a.Key || site.Key==b.Key)continue;
                double width=(join.HalfA+.10)*a.Scale/site.Scale;
                CityPoint Local(CityPoint p)
                {
                    var v=site.LocalMetres(World(p));
                    return new CityPoint(v.x,v.y);
                }
                var from=Local(path[0]);
                for(int i=1;i<path.Length;i++)
                {
                    var to=Local(path[i]);
                    if(access.RoadObstacle(from,to,width)!=null || access.Curtains?.Blocked(from,to,width)==true)return true;
                    from=to;
                }
            }
            return false;
        }

        void JoinCorners(TownSite a,TownSite b,Joint joint)
        {
            var left=joint.Left; var right=joint.Right;
            var options=new List<(double score,CityStreetAccess.Entry l,CityStreetAccess.Entry r)>();
            void Try(TownSite from, TownSite into, CityStreetAccess here, CityStreetAccess there,bool reverse)
            {
                var centre=from.LocalMetres(into.Location);
                foreach(var p in here.Ends)
                {
                    var outward=centre-new Vector2((float)p.Point.X,(float)p.Point.Y);
                    if(outward.magnitude*from.Scale>there.Reach*into.Scale+42*from.Scale ||
                        outward.x*p.Out.X+outward.y*p.Out.Y<=0)continue;
                    var start=p.World(from);
                    if(!there.Join(into,start,out var q, 42*from.Scale/into.Scale))continue;
                    var end=q.World(into);
                    var dir=from.LocalMetres(end)-new Vector2((float)p.Point.X,(float)p.Point.Y);
                    float gap=dir.magnitude;
                    if(gap<.45 || gap>(p.Kind==StreetClass.Lane ? 16 : 42))continue;
                    double forward=(dir.x*p.Out.X+dir.y*p.Out.Y)/gap;
                    if(forward<.45)continue;
                    double score=gap+9*(1-forward);
                    if(!here.EmptyApron(from,p,end) || !there.EmptyApron(into,q,start) ||
                       ConflictsWithRail(from,p.Point,AtSite(from,end),2.93) ||
                       ConflictsWithRail(into,AtSite(into,start),q.Point,2.93))continue;
                    var town=SettlementOf?.Invoke(from);
                    bool blocked=town==null;
                    for(int step=0;!blocked && step<=gap;step+=2)
                    {
                        var at=new Vector2((float)p.Point.X,(float)p.Point.Y)+dir*(step/gap);
                        if(town.SampleUrbanTerrain(at)!=UrbanTerrainKind.DryFlat)blocked=true;
                    }
                    if(blocked)continue;
                    options.Add((score,reverse?q:p,reverse?p:q));
                }
            }
            Try(a,b,left,right,false);Try(b,a,right,left,true);
            // A long shared edge may have several approaches. Retain the
            // shortest non-crossing mouths first and avoid adjacent duplicates.
            options.Sort((x,y)=>x.score.CompareTo(y.score));
            var accepted=new List<(Vector2 start,Vector2 end)>();
            foreach (var (_,l,r) in options)
            {
                var p=a.LocalMetres(l.World(a)); var q=a.LocalMetres(r.World(b));
                bool duplicate=false;
                if (joint.Paid!=null)
                {
                    // A paid route may use one mouth. Do not overdraw it or
                    // block another connection along the same district border.
                    var x=a.LocalMetres(joint.Paid.At(0));
                    var y=a.LocalMetres(joint.Paid.At(1));
                    if (Mathf.Min((x-p).sqrMagnitude,(y-p).sqrMagnitude,(x-q).sqrMagnitude,(y-q).sqrMagnitude)<26*26)
                        continue;
                }
                foreach (var (start,end) in accepted)
                    if ((start-p).sqrMagnitude<26*26 || (end-q).sqrMagnitude<26*26 ||
                        CityGeometry.Intersect(new CityPoint(p.x,p.y),new CityPoint(q.x,q.y),
                            new CityPoint(start.x,start.y),new CityPoint(end.x,end.y),out _,out _))
                    { duplicate=true; break; }
                if (duplicate) continue;
                bool main=l.Kind>=StreetClass.Arterial && r.Kind>=StreetClass.Arterial;
                float width=(main ? 2.93f : 2.06f)*Mathf.Min(a.Scale,b.Scale)/angle;
                var pts=Fillet(a,l,b,r);
                // Only visual clearance. An apron owns no logical road or bridge tile.
                var road=new TownMapRoad(root,map,pts,angle,mapRenderer,Array.Empty<int>(),width);
                corridor.Clear();
                corridor.Add((a,left));corridor.Add((b,right));
                StreetMaps.Surroundings(road.At(.5f),road.TotalLength*.5+angle,corridor);
                if(!road.HasContinuousGround() || CutsBuilding(road))
                { road.Dispose();continue; }
                road.PrintAs(main?StreetClass.Trunk:StreetClass.Street);
                road.SetSurfaceStyle(Math.Min(left.Era,right.Era)>=5 ? TownMapRoad.SurfaceStyle.CityAsphalt :
                    TownMapRoad.SurfaceStyle.UrbanCollector);
                accepted.Add((p,q));
                joint.Surfaces.Add(road);
                if (joint.Surfaces.Count>=4) break;
            }
        }

        // Tangent handles are bounded by the gap. Keep short mouths straight,
        // and blend longer ones into both surveyed street directions.
        static PlanetLocation[] Fillet(TownSite a,CityStreetAccess.Entry l,TownSite b,CityStreetAccess.Entry r)
        {
            var left=l.World(a); var right=r.World(b);
            double d=Separation(left,right);
            if(d<6*Math.Max(a.Scale,b.Scale))return new[]{left,right};
            double handle=Math.Min(8,d*.28/Math.Max(a.Scale,b.Scale));
            var x=a.LocalMetres(left);
            var y=a.LocalMetres(l.World(a,handle));
            var z=a.LocalMetres(r.World(b,handle));
            var w=a.LocalMetres(right);
            var pts=new PlanetLocation[9];pts[0]=left;pts[8]=right;
            for(int i=1;i<8;i++)
            {
                float u=i/8f,v=1-u;
                pts[i]=a.Offset(x*(v*v*v)+y*(3*v*v*u)+z*(3*v*u*u)+w*(u*u*u));
            }
            return pts;
        }

        // The funded route, its construction ledger and its dispatches outlive
        // this presentation. Replace just the surveyed geometry at publication,
        // never at a wheel step or on a construction tick.
        partial void ProfilePublication(string stage,Link link);
        void JoinPublishedStreets()
        {
            ProfilePublication("scan",null);
            foreach(var link in links)
            {
                var kind=link.A.Village || link.B.Village ? StreetClass.Street : StreetClass.Trunk;
                link.Road.PrintAs(StreetMaps!=null ? kind : null);
                var a=StreetMaps?.Access(link.A.Key);
                var b=StreetMaps?.Access(link.B.Key);
                // A map can be evicted while a caravan is already en route.
                // Retain its compact frontage until the replacement is ready.
                if(StreetMaps!=null)
                {
                    a??=link.AccessA;
                    b??=link.AccessB;
                }
                int revision=StreetMaps?.StreetRevision ?? -1;
                bool same=a==link.AccessA && b==link.AccessB;
                bool revisit=link.RevisitFork;
                link.RevisitFork=false;
                if (!revisit && revision==link.StreetRevision && (same ||
                    (a!=null || b!=null) && a==link.RejectedA && b==link.RejectedB)) continue;
                ProfilePublication("corridor",link);
                link.StreetRevision=revision;
                corridor.Clear();
                if (a!=null) corridor.Add((link.A,a));
                if (b!=null) corridor.Add((link.B,b));
                StreetMaps?.Surroundings(link.Road.At(.5f),link.Road.TotalLength*.5+angle,corridor);
                // A new third town can settle on an existing route. Only revisit
                // roads in its footprint, and only when a map actually changes.
                if (same && !revisit && (corridor.Count==0 || !CutsBuilding(link.Road))) continue;
                ReplaceSurveyedRoad(link,kind,a,b);
            }
            ProfilePublication(null,null);
        }

        // Surveying the corridor is frequent. Rebuilding its geometry and
        // reattaching the freight stops is only necessary on a changed map.
        void ReplaceSurveyedRoad(Link link,StreetClass kind,CityStreetAccess a,CityStreetAccess b)
        {
            var tiles=link.Construction?.Tiles ?? link.Plan?.tiles.ToArray();
            if(tiles==null || tiles.Length<2)return;
            var printed=StreetMaps!=null;
            // If the stockade already encloses the farm, survey its
            // funded lane inside before trying the external gate route.
            ProfilePublication("farm",link);
            var replacement=printed ? TryFarmMouth(link,tiles,a,b,inside:true) : null;
            if(replacement==null)
            {
                ProfilePublication("approach",link);
                var (pts,startCount,endCount)=printed ? Approach(link,tiles,a,b) : (GateRoad(link.A,link.B,tiles),1,1);
                float width=RegionalHalfWidth(link.A,link.B,printed,a,b);
                float End(TownSite site,CityStreetAccess access) =>
                    site.Scale<=0 || printed && access?.Pioneer!=true ? width : Mathf.Min(width,.63f*site.Scale/angle);
                float firstWidth=End(link.A,a), lastWidth=End(link.B,b);
                ProfilePublication("fit",link);
                if(printed && corridor.Count>0 &&
                    !FitToParcels(link,a,b,ref pts,ref width,ref firstWidth,ref lastWidth) &&
                    link.Plan==null && tiles.Length>3 && link.A.Village!=link.B.Village &&
                    (link.A.Village?b:a)?.StoneGates==true)
                {
                    // A new curtain can enclose the old starting point. Only
                    // retry a rejected local route, at its original full width.
                    var retry=Approach(link,tiles,a,b,retryTurn:true);
                    if(link.Road.FitsRoute(new List<PlanetLocation>(retry.Path),width,firstWidth,lastWidth,corridor))
                        (pts,startCount,endCount)=retry;
                }
                if(printed && a?.Era>=4 && b?.Era>=4)
                {
                    pts=FitMarketFork(link,pts,width,firstWidth,lastWidth);
                    FitVillageArrival(link,a,b,ref pts,width,ref firstWidth,ref lastWidth);
                }
                ProfilePublication("river",link);
                if(printed && link.Plan!=null)
                    pts=link.Road.FitRiverSites(pts,width,firstWidth,lastWidth,corridor);
                ProfilePublication("build",link);
                replacement = new TownMapRoad(root,map,pts,angle,mapRenderer,tiles,width,firstWidth,lastWidth,
                    link.Plan!=null,startCount,endCount);
                if (printed && (a?.Pioneer==true || b?.Pioneer==true))
                    replacement.WorksiteScale=(a?.Pioneer==true?link.A:link.B).Scale/angle;
                if(!replacement.HasPath || !replacement.HasContinuousGround() || CutsBuilding(replacement))
                {
                    replacement.Dispose();
                    ProfilePublication("farm",link);
                    replacement=printed ? TryFarmMouth(link,tiles,a,b) : null;
                }
            }
            // A short-looking tile route may outgrow the normal walk
            // after a farm retires an unoccupied survey arm. Try the paid
            // project against both real doors before accepting a detour.
            double scale=Math.Min(link.A.Scale,link.B.Scale);
            bool overLimit=replacement!=null && replacement.TotalLength>TownMapRoad.ApronLimit*scale;
            bool oldLane=link.A.Village && a?.Era<=1 || link.B.Village && b?.Era<=1;
            if(printed && link.Plan==null && (replacement==null ||
                link.A.Village!=link.B.Village && (overLimit || oldLane) ||
                replacement.TotalLength>Separation(replacement.At(0),replacement.At(1))*1.65+scale*10))
            {
                ProfilePublication("collector",link);
                var local=PaidVillageCollector(link,tiles,a,b);
                if(local!=null && (replacement==null || local.TotalLength<replacement.TotalLength ||
                    oldLane && overLimit && local.TotalLength<=replacement.TotalLength*1.25))
                {
                    replacement?.Dispose();
                    replacement=local;
                }
                else local?.Dispose();
            }
            if(replacement==null)
            {
                // Do not accept or repeatedly rebuild a bad survey. Keep a paid
                // bridge intact and put the old approach underneath the map.
                link.RejectedA=a; link.RejectedB=b;
                link.Road.SetRenderQueueOffset(-2);
                return;
            }
            ProfilePublication("publish",link);
            link.RejectedA=link.RejectedB=null;
            link.AccessA=a;
            link.AccessB=b;
            link.BayA=link.BayB=null;
            link.SurveyA=a?.Bays.Count>0;
            link.SurveyB=b?.Bays.Count>0;
            link.DriveA=a?.Inward(link.A,replacement.At(0));
            link.DriveB=b?.Inward(link.B,replacement.At(1));
            replacement.PrintAs(printed ? kind : null);
            replacement.SetBuildProgress(link.Road.BuiltProgress);
            RemoveModern(link);
            link.Road.Dispose();
            link.Road=replacement;
            RefreshMarketBranches(link);
            if(link.Plan!=null)
            {
                ApplyEmpireSurface(link);
                ownershipChanged=true;
            }
        }

        FreightApproach approach;
        internal int FreightRoutes { get; private set; }

        void StepApproaches()
        {
            if(approach!=null)
            {
                if(!approach.Finished)return;
                if(approach.Accepted)FreightRoutes++;
                approach.Dispose();
                approach=null;
            }
            if(paths==null || !paths.Engine)return;
            foreach(var link in links)
            {
                if(!link.SurveyA && !link.SurveyB)continue;
                bool first=link.SurveyA;
                if(first)link.SurveyA=false; else link.SurveyB=false;
                ProfilePublication("freight",link);
                approach=new FreightApproach(paths.Engine,link,first);
                ProfilePublication(null,null);
                break;
            }
        }

        (PlanetLocation[] Path,int Start,int End) Approach(Link link,int[] tiles,CityStreetAccess a,CityStreetAccess b,
            bool retryTurn=false)
        {
            var A=link.A; var B=link.B;
            // A local road between a farm and its own market sometimes has
            // an obsolete waypoint behind the farm. Follow the shared dry
            // mouth into the measured gate instead of bisecting its fields.
            if(!retryTurn && link.Plan==null && tiles.Length<=5 && a!=null && b!=null)
            {
                ProfilePublication("trunks",link);
                var seam=MeetTrunks(A,B,a,b,funded:true,passable:false);
                ProfilePublication("approach",link);
                if(seam!=null)
                {
                    var path=new List<PlanetLocation>(seam.PathA.Length+2);
                    if(a.Era>=4 && b.Era>=4)
                    {
                        // The pavement owns all the way to each kerb. Do not
                        // extend the ribbon backwards under these two streets.
                        path.Add(A.Offset(new Vector2((float)seam.TipA.Value.X,(float)seam.TipA.Value.Y)));
                        path.Add(B.Offset(new Vector2((float)seam.TipB.Value.X,(float)seam.TipB.Value.Y)));
                    }
                    else
                    {
                        if(a.ThresholdBehind(seam.PathA[0],out var first))path.Add(first.World(A));
                        foreach(var p in seam.PathA)path.Add(A.Offset(new Vector2((float)p.X,(float)p.Y)));
                        if(b.ThresholdBehind(seam.PathB[seam.PathB.Length-1],out var last))path.Add(last.World(B));
                    }
                    float half=RegionalHalfWidth(A,B,true,a,b);
                    ProfilePublication("seam-fit",link);
                    bool fitsSeam=link.Road.FitsRoute(path,half,half,half,corridor);
                    ProfilePublication("approach",link);
                    if(fitsSeam)
                    {
                        // The two approaches replace every old tile centre
                        // on this short local survey. Keep the old symbols
                        // attached to their visible ends, including the bend
                        // no longer touched by a vertex of the new road.
                        int head=(tiles.Length+1)/2;
                        return(path.ToArray(),head,tiles.Length-head);
                    }
                }
            }
            CityStreetAccess.Entry left=default,right=default;
            bool leftSet=false,rightSet=false;
            PlanetLocation? turnExit=null;
            int start=1,end=1;
            var way=new List<PlanetLocation>(tiles.Length+4){ A.Location };
            for(int i=1;i+1<tiles.Length;i++)
                way.Add(PlanetCoordinateSystem.FromMapUV((tiles[i]%map.Width+.5)/map.Width,(tiles[i]/map.Width+.5)/map.Height));
            way.Add(B.Location);
            // Start from the first terrain waypoint outside each town, then
            // project back to a real junction. On two adjoining street sheets
            // solve for both endpoints together instead of passing through either
            // centre. Interior waypoints on the original A* route are retained.
            void Meet(TownSite site,CityStreetAccess survey,bool first)
            {
                if(survey==null || !survey.HasStreets || site.Scale<=0)return;
                int last=way.Count-1;
                int index=first?0:last;
                int step=first?1:-1;
                int toward=index+step;
                if(!survey.Join(site,way[toward],out var gate))return;
                while(toward>0 && toward<last)
                {
                    Vector2 q=site.LocalMetres(way[toward]);
                    int waypoint=first ? start+toward-1 : tiles.Length-end-1-(last-toward-1);
                    // A tile centre just outside a curved curtain may sit
                    // behind the gate's tangent. Leave room for an actual
                    // turning arc before retaining the next rural waypoint.
                    double apron=survey.MeasuredGates?Math.Min(132,survey.Reach*.26):8;
                    bool inside=site.District!=null && q.magnitude<survey.Reach+apron &&
                        // Preserve the purchased bridge and water waypoints.
                        map.Water[tiles[waypoint]]==WaterKind.Land &&
                        map.Buildings[tiles[waypoint]]!=Structure.Bridge;
                    if(!inside && (q.magnitude>gate.Point.Length+2 || q.magnitude>survey.Reach))break;
                    if(!survey.Join(site,way[toward+step],out var next))break;
                    toward+=step;
                    gate=next;
                }
                if(site.District!=null)
                {
                    ProfilePublication("frontage",link);
                    double half=RegionalHalfWidth(A,B,true,a,b)*angle/site.Scale;
                    if(survey.DistrictFrontage(site,way[toward],half,gate.Point,out var frontage))gate=frontage;
                    else if(retryTurn && !site.Village && survey.StoneGates)
                    {
                        // Restore a dry bend skipped by the gate apron, or
                        // move the turn towards the next leg within its own
                        // funded tile. Never move an abutment or water stop.
                        bool TryTurn(int k,bool trim)
                        {
                            if(k<=0 || k>=last || trim && (k+step<=0 || k+step>=last))return false;
                            int tile=tiles[first ? start+k-1 : tiles.Length-end-(last-k)];
                            if(map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge)return false;
                            var leg=trim ? new TownMapRoad.Leg(way[k],way[k+step],0) : default;
                            var p=trim ? leg.At(.45) : way[k];
                            if(FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(p)*map.Width,
                                PlanetCoordinateSystem.MapV(p)*map.Height,map.Width,map.Height)!=tile ||
                                !survey.Join(site,p,out var nearest) ||
                                !survey.DistrictFrontage(site,p,half,nearest.Point,out var arm))return false;
                            // Bound the rounding handle at the shared edge.
                            // Both trimmed ends of the turn then stay inside
                            // this tile, even when the following leg is long.
                            if(trim)turnExit=leg.At(.5);
                            toward=k;
                            way[k]=p;
                            gate=arm;
                            return true;
                        }
                        bool turned=tiles.Length>5 && (TryTurn(toward-step,false) || TryTurn(toward,true));
                        if(!turned && Math.Abs(toward-index)>1 && toward>0 && toward<last && survey.Curtains?.Radius>0)
                        {
                            // A radial trunk can already end outside every wall,
                            // in a land tile covered by the survey's apron. Use
                            // that existing street end, never a new wall opening.
                            int k=toward-step;
                            int tile=tiles[first ? start+k-1 : tiles.Length-end-(last-k)];
                            var q=site.LocalMetres(way[toward]);
                            var target=new CityPoint(q.x,q.y);
                            double best=double.PositiveInfinity;
                            foreach(var tip in survey.Ends)
                            {
                                if(tip.Kind!=StreetClass.Trunk || tip.Point.Length<=survey.Curtains.Radius)continue;
                                var dir=target-tip.Point;
                                if(dir.Length>=best || CityPoint.Dot(dir,tip.Out)<.5*dir.Length ||
                                    CityPoint.Dot(dir,tip.Point)<=0)continue;
                                var at=tip.World(site);
                                if(map.Water[tile]!=WaterKind.Land || map.Buildings[tile]==Structure.Bridge ||
                                    FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(at)*map.Width,
                                        PlanetCoordinateSystem.MapV(at)*map.Height,map.Width,map.Height)!=tile)continue;
                                gate=tip;best=dir.Length;
                            }
                        }
                    }
                    ProfilePublication("approach",link);
                }
                if(first){left=gate;leftSet=true;}else{right=gate;rightSet=true;}
                way[index]=gate.World(site);
                int n=Math.Abs(toward-index)-1;
                if(n>0)
                {
                    way.RemoveRange(first ? 1 : toward+1,n);
                    if(first)start+=n; else end+=n;
                }
            }
            Meet(A,a,true);
            Meet(B,b,false);
            if(turnExit.HasValue && way.Count>3)
                way.Insert(A.Village?way.Count-2:2,turnExit.Value);
            if(way.Count==2 && a!=null && b!=null)
            {
                Meet(A,a,true);
                Meet(B,b,false);
                if(leftSet && rightSet && Separation(way[0],way[1])<angle*1.9 &&
                    !a.MeasuredGates && !b.MeasuredGates)
                    return (Fillet(A,left,B,right),start,end);
            }
            // Keep a short, straight threshold on the outside of a measured
            // gate. The approach may turn sharply onto a retained A* waypoint.
            // Subdivide the apron so corner smoothing cannot shave the doorway.
            void Threshold(TownSite site,CityStreetAccess.Entry gate,bool first)
            {
                int at=first?0:way.Count-1;
                double gap=Separation(way[at],way[at+(first?1:-1)])/site.Scale;
                if(gap<8)return;
                double reach=Math.Min(site.District==null?6:11,gap*.31);
                for(int j=1;j<=3;j++)
                    way.Insert(first?j:way.Count-j,gate.World(site,reach*j/3));
            }
            if(leftSet && a.MeasuredGates && a.MeasuredDoor(A,way[0],out _))Threshold(A,left,true);
            if(rightSet && b.MeasuredGates && b.MeasuredDoor(B,way[way.Count-1],out _))Threshold(B,right,false);
            // The gateway has a short straight throat before the first bend.
            if (leftSet && a.Pioneer && Separation(way[0],way[1])>A.Scale*6)
                way.Insert(1,left.World(A,3));
            if (rightSet && b.Pioneer && Separation(way[way.Count-1],way[way.Count-2])>B.Scale*6)
                way.Insert(way.Count-1,right.World(B,3));
            return (way.ToArray(),start,end);
        }
    }
}
