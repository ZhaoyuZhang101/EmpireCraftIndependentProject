using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // The first vertex is the parent street centre. The sidewalk bake
        // cuts the walk at its surveyed kerb and connects it to the A* graph.
        readonly List<CityPoint[]> greenways=new List<CityPoint[]>();
        public IReadOnlyList<CityPoint[]> Greenways=>greenways;

        // The metropolitan grid may stop on a headland with just two
        // shops. Retain their access as a local street. Never touch a
        // through road, historic alignment, station, gate or bridge throat.
        int FinishShoreStreets(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            int count=0;
            int nodes=g.Nodes.Count;
            double half=g.PavedHalfWidth(StreetClass.Street);
            for(int leaf=0;leaf<nodes;leaf++)
            {
                if(g.Degree(leaf)!=1)continue;
                StreetEdge edge=null;
                foreach(int i in g.Nodes[leaf].Edges)if(g.Edges[i].Alive){edge=g.Edges[i];break;}
                if(edge==null || edge.Era<4 || edge.Bridge || edge.Class!=StreetClass.Arterial)continue;
                int parent=edge.A==leaf?edge.B:edge.A;
                if(g.Degree(parent)<2)continue;
                var a=g.P(parent);var b=g.P(leaf);
                double len=(b-a).Length;
                if(len<23 || len>128)continue;
                if(city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<48 ||
                   g.Reserves!=null && g.Reserves.Blocked(a,b,half+3))continue;
                bool shore=false;
                for(int k=0;k<16;k++)
                {
                    var test=b+CityPoint.FromAngle(k*Math.PI/8,30);
                    if(g.Survey.IsWater(test.X,test.Y)){shore=true;break;}
                }
                if(!shore)continue;
                bool reserve=false;
                foreach(var wall in city.Walls)
                {
                    if(!wall.Demolished)
                        foreach(var gate in wall.Gates)
                            if(CityGeometry.SegmentDistance(gate,a,b,out _)<24)reserve=true;
                }
                foreach(var other in city.Site.Twins)
                    if(CityGeometry.SegmentDistance(other.Centre,a,b,out _)<25)reserve=true;
                foreach(int id in g.Nodes[parent].Edges)
                    if(g.Edges[id].Alive && (g.Edges[id].Bridge || g.Edges[id].Class>=StreetClass.Trunk))reserve=true;
                if(reserve)continue;
                // Shops added after the first print tie their doorsteps to
                // the existing kerb. A later print must not strand them.
                if(heritageIndex?.Blocked(a,b,g.PavedHalfWidth(edge.Class)+.12)==true)continue;
                double last=property.LastAddress(a,b,g.RoadHalfWidth(edge.Class)+11);
                if(last<13)continue;
                double kept=last+Math.Max(3.5,.82*half);
                if(kept<len-5.5)
                {
                    var tip=a+(b-a).Normalized*kept;
                    bool clear=!property.Blocked(tip,tip,half+.42);
                    for(int k=0;k<16 && clear;k++)
                    {
                        var point=tip+CityPoint.FromAngle(k*Math.PI/8,half+.42);
                        if(g.Survey.StopRoad(point.X,point.Y) || g.Survey.IsWater(point.X,point.Y))clear=false;
                    }
                    // Split in place. Never snap the shortening to another
                    // path and introduce an unsurveyed cross-junction.
                    if(clear && g.FindNode(tip,.2)<0)
                    {
                        int split=g.Split(edge.Id,tip);
                        if(split==parent || split==leaf)continue;
                        foreach(int id in g.Nodes[split].Edges)
                        {
                            var piece=g.Edges[id];
                            if(!piece.Alive)continue;
                            if(piece.A==leaf || piece.B==leaf)piece.Alive=false;
                            else piece.Class=StreetClass.Street;
                        }
                    }
                }
                if(edge.Alive)edge.Class=StreetClass.Street;
                // Carry the local finish around a short curved mouth.
                if(g.Degree(parent)==2)
                    foreach(int id in g.Nodes[parent].Edges)
                    {
                        var neck=g.Edges[id];
                        if(neck.Alive && neck.Era>=4 && !neck.Bridge && neck.Class==StreetClass.Arterial &&
                           (g.PB(neck)-g.PA(neck)).Length<13)neck.Class=StreetClass.Street;
                    }
                count++;
            }
            return count;
        }

        // A short loop left by a former approach sometimes survives
        // underneath a widened ring street. Its two ends reach exactly the
        // same junctions as the ring, with no intermediate turn or frontage.
        // Walk it as a chain: testing individual edges left a yellow hook
        // when the return was made up of several pre-wall lane fragments.
        static int FoldAprons(CityGrowth city,CityParcelIndex plots)
        {
            if(city.Site.Twins.Length!=0)return 0;
            var g=city.Graph;
            int changed=0;
            var tail=new List<int>(8);
            foreach(var axis in g.Edges)
            {
                if(!axis.Alive || axis.Class!=StreetClass.Arterial || axis.Era<2 || axis.Bridge ||
                   g.Degree(axis.A)<3 || g.Degree(axis.B)<3)continue;
                var start=g.PA(axis);var end=g.PB(axis);
                double chord=(end-start).Length;
                if(chord<2 || chord>33)continue;
                foreach(int first in g.Nodes[axis.A].Edges)
                {
                    if(first==axis.Id || !g.Edges[first].Alive)continue;
                    tail.Clear();
                    int at=axis.A,next=first;
                    double area=0,along=0;
                    bool lane=false;
                    while(tail.Count<8)
                    {
                        var edge=g.Edges[next];
                        if(edge.Era>=axis.Era || edge.Era>1 || edge.Bridge ||
                           edge.Class>StreetClass.Arterial)break;
                        int to=edge.A==at?edge.B:edge.A;
                        var a=g.P(at);var b=g.P(to);
                        double verge=g.PavedHalfWidth(edge.Class)+1.45;
                        along+=(b-a).Length;
                        area+=Math.Abs(CityPoint.Cross(a-start,b-start))*.5;
                        if(along>44 || area>126 ||
                           CityGeometry.SegmentDistance(b,start,end,out _)>11 ||
                           plots.Blocked(a,b,verge) || g.Reserves!=null && g.Reserves.Blocked(a,b,verge))break;
                        if(edge.Class==StreetClass.Lane)lane=true;
                        tail.Add(next);
                        if(to==axis.B)
                        {
                            if(!lane || tail.Count<2)break;
                            foreach(int i in tail)g.Edges[i].Alive=false;
                            changed+=tail.Count;
                            break;
                        }
                        if(to==axis.A || g.Degree(to)!=2)break;
                        at=to;
                        foreach(int i in g.Nodes[at].Edges)
                            if(i!=next && g.Edges[i].Alive){next=i;break;}
                    }
                }
            }
            return changed;
        }

        // The earliest spoke occasionally ends in a promenade on the
        // seaward side of a former wall. Keep both T junctions for walkers
        // and match the two lanes instead of paving a full avenue to the sea.
        int MatchWaterfrontWalks(CityGrowth city,CityParcelIndex plots)
        {
            var g=city.Graph;
            if(!(g.Survey is ICityCoastalGround shore) || city.Site.Twins.Length!=0 ||
               PreservedGates.Count!=0 || city.Walls.Count==0)return 0;
            foreach(var w in city.Walls)if(!w.Demolished)return 0;
            int changed=0;
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Era!=0 || e.Bridge || e.Class!=StreetClass.Arterial ||
                   (g.PA(e)-g.PB(e)).Length>2*g.PavedHalfWidth(e.Class))continue;
                int da=g.Degree(e.A),db=g.Degree(e.B);
                if(da==3 && db==2 || db==3 && da==2)
                {
                    if(CoveredReturn(e,da==3?e.A:e.B,da==2?e.A:e.B))changed+=2;
                    continue;
                }
                if(da!=3 || db!=3)continue;
                if(!Matches(e,e.A,e.B) && !Matches(e,e.B,e.A))continue;
                e.Class=StreetClass.Lane;
                changed++;
            }
            return changed;

            // A later village lane may run back *under* the developed
            // boulevard. Require a blind end and follow the actual paving
            // around its bends, not just the nearest piece of road.
            bool CoveredReturn(StreetEdge stem,int root,int bend)
            {
                StreetEdge lane=null;
                foreach(int id in g.Nodes[bend].Edges)
                    if(id!=stem.Id && g.Edges[id].Alive)lane=g.Edges[id];
                if(lane==null || lane.Class!=StreetClass.Lane || lane.Era!=1 || lane.Bridge)return false;
                int leaf=lane.A==bend?lane.B:lane.A;
                if(g.Degree(leaf)!=1)return false;
                var a=g.P(root);var b=g.P(bend);var c=g.P(leaf);
                var axis=(b-a).Normalized;
                double half=g.PavedHalfWidth(stem.Class),buffer=half+3;
                if((c-b).Length>3*half || Math.Abs(CityPoint.Dot(axis,(c-b).Normalized))>.35 ||
                   Reserved(a,b) || Reserved(b,c))return false;
                foreach(var path in city.Site.Trunks)
                    if(path.Length!=0 && CityGeometry.SegmentDistance(path[path.Length-1],b,c,out _)<26)return false;
                for(int i=0;i<3;i++)
                {
                    var p=b+axis*(26+i*5);
                    if(!shore.IsSea(p.X,p.Y))return false;
                }
                CityWall former=null;
                foreach(var w in city.Walls)
                {
                    foreach(var p in w.Gates)
                    {
                        if((p-a).Length<CityStreetGraph.NodeEps && w.RingStreet!=null)former=w;
                        else if(CityGeometry.SegmentDistance(p,b,c,out _)<buffer)return false;
                    }
                    foreach(var path in w.VillageRoads)
                        if(CityGeometry.SegmentDistance(b,path.A,path.B,out _)<18+path.HalfWidth ||
                           CityGeometry.SegmentDistance(c,path.A,path.B,out _)<18+path.HalfWidth)return false;
                }
                var ring=former?.RingStreet;
                if(ring==null)return false;
                // Both sides of the old gate must still be on this ring.
                for(int i=0;i<ring.Count;i++)
                {
                    int j=(i+1)%ring.Count;
                    if(CityGeometry.SegmentDistance(a,ring[i],ring[j],out _)>CityStreetGraph.NodeEps)continue;
                    int l=Neighbour(root,ring[i]),r=Neighbour(root,ring[j]);
                    if(l<0 || r<0)continue;
                    bool forward=CityPoint.Dot(c-b,ring[j]-ring[i])>0;
                    int index=forward?j:i,node=forward?r:l;
                    var p=a;
                    int sample=0,steps=(int)Math.Ceiling((c-b).Length);
                    double budget=5*half;
                    for(int k=0;k<ring.Count && budget>0;k++)
                    {
                        var q=g.P(node);
                        while(sample<=steps && CityGeometry.SegmentDistance(
                            CityPoint.Lerp(b,c,(double)sample/steps),p,q,out _)<=half+CityStreetGraph.NodeEps)sample++;
                        if(sample>steps && CityGeometry.SegmentDistance(c,p,q,out _)<half*.5)
                        {
                            stem.Alive=lane.Alive=false;
                            return true;
                        }
                        if(g.Degree(node)!=2)break;
                        budget-=(q-p).Length;
                        index=(index+(forward?1:-1)+ring.Count)%ring.Count;
                        node=Neighbour(node,ring[index]);
                        if(node<0)break;
                        p=q;
                    }
                }
                return false;

                int Neighbour(int at,CityPoint target)
                {
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        var edge=g.Edges[id];
                        if(!edge.Alive || edge.Bridge || edge.Class!=StreetClass.Arterial || edge.Era<2)continue;
                        int other=edge.A==at?edge.B:edge.A;
                        if((g.P(other)-target).Length<CityStreetGraph.NodeEps)return other;
                    }
                    return -1;
                }

                bool Reserved(CityPoint x,CityPoint y)=>plots.Blocked(x,y,buffer) ||
                    g.Reserves?.Blocked(x,y,buffer)==true || heritageIndex?.Blocked(x,y,buffer)==true ||
                    city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,x,y,out _)<48;
            }

            bool Matches(StreetEdge stem,int root,int end)
            {
                var a=g.P(root);var b=g.P(end);var axis=(b-a).Normalized;
                if(!Pair(root,StreetClass.Arterial) || !Pair(end,StreetClass.Lane))return false;
                bool former=false;
                foreach(var wall in city.Walls)
                {
                    if(wall.RingStreet!=null)
                        foreach(var p in wall.Gates)if((p-a).Length<CityStreetGraph.NodeEps)former=true;
                    foreach(var path in wall.VillageRoads)
                        if(CityGeometry.SegmentDistance(b,path.A,path.B,out _)<18+path.HalfWidth)return false;
                }
                if(!former || plots.Blocked(a,b,9) || g.Reserves?.Blocked(a,b,9)==true ||
                   heritageIndex?.Blocked(a,b,9)==true || city.Station.HasValue &&
                   (city.Station.Value-b).Length<48)return false;
                foreach(var path in city.Site.Trunks)
                    if(path.Length!=0 && (path[path.Length-1]-b).Length<26)return false;
                // A nominal early trunk bearing may continue through open
                // sea. A river or narrow inlet may still host a crossing.
                for(int i=0;i<3;i++)
                {
                    var p=b+axis*(26+i*5);
                    if(!shore.IsSea(p.X,p.Y))return false;
                }
                return true;

                bool Pair(int node,StreetClass type)
                {
                    CityPoint first=default;
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var side=g.Edges[id];
                        if(side==stem || !side.Alive)continue;
                        if(side.Bridge || side.Class!=type ||
                           (type==StreetClass.Lane?side.Era!=0:side.Era<2))return false;
                        var arm=(g.P(side.A==node?side.B:side.A)-g.P(node)).Normalized;
                        if(Math.Abs(CityPoint.Dot(arm,axis))>.5)return false;
                        if(first.Length>0)return CityPoint.Dot(first,arm)<-.95;
                        first=arm;
                    }
                    return false;
                }
            }
        }

        // A raster-clipped industrial avenue sometimes ends *inside* the
        // cross street. Only remove that redundant fourth arm. Keep the
        // exact junction, the long approach and both sides of the collector.
        int RetireGridCaps(CityGrowth city,CityParcelIndex plots)
        {
            if(city.Site.Twins.Length!=0 || PreservedGates.Count!=0)return 0;
            var g=city.Graph;
            double half=g.PavedHalfWidth(StreetClass.Arterial);
            double limit=g.PavedHalfWidth(StreetClass.Street);
            int removed=0;
            CityParcelIndex service=null;
            foreach(var cap in g.Edges)
            {
                if(!cap.Alive || cap.Era!=4 || cap.Class!=StreetClass.Arterial || cap.Bridge ||
                   (g.PA(cap)-g.PB(cap)).Length>limit)continue;
                int hub=g.Degree(cap.A)==1?cap.B:cap.A;
                int leaf=cap.A==hub?cap.B:cap.A;
                if(g.Degree(hub)!=4 || g.Degree(leaf)!=1)continue;
                var a=g.P(hub);var b=g.P(leaf);
                var axis=(b-a).Normalized;
                bool left=false,right=false,back=false;
                foreach(int id in g.Nodes[hub].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e==cap || e.Era!=4 || e.Bridge)continue;
                    var arm=g.P(e.A==hub?e.B:e.A)-a;
                    if(arm.Length<2*half)continue;
                    double dot=CityPoint.Dot(axis,arm.Normalized);
                    if(e.Class==StreetClass.Arterial && dot<-.9999)back=true;
                    if(e.Class!=StreetClass.Street || Math.Abs(dot)>.01)continue;
                    if(CityPoint.Cross(axis,arm)>0)left=true;else right=true;
                }
                if(!left || !right || !back || Reserved(a,b))continue;
                cap.Alive=false;
                removed++;
            }
            return removed;

            bool Reserved(CityPoint a,CityPoint b)
            {
                if(plots.Blocked(a,b,half+4.5) || g.Reserves?.Blocked(a,b,half+4.5)==true ||
                   heritageIndex?.Blocked(a,b,half+4.5)==true || city.Station.HasValue &&
                   (b-city.Station.Value).Length<48)return true;
                foreach(var wall in city.Walls)
                {
                    if(!wall.Demolished)return true;
                    foreach(var gate in wall.Gates)if((b-gate).Length<26)return true;
                    foreach(var path in wall.VillageRoads)
                        if(CityGeometry.SegmentDistance(b,path.A,path.B,out _)<20+path.HalfWidth)return true;
                }
                foreach(var path in city.Site.Trunks)
                    for(int i=1;i<path.Length;i++)
                        if(CityGeometry.SegmentDistance(b,path[i-1],path[i],out _)<24)return true;
                if(city.Site.PassengerCorridors!=null)
                    foreach(var p in city.Site.PassengerCorridors)if((p-b).Length<24)return true;
                foreach(var id in g.EdgesNear(b,b,24))
                {
                    var e=g.Edges[id];
                    if((e.Bridge || e.Class>=StreetClass.Trunk) &&
                       CityGeometry.SegmentDistance(b,g.PA(e),g.PB(e),out _)<24)return true;
                }
                // Keep the loading court clear even if the eaves of the
                // warehouse or a contracted building are set well back.
                if(service==null)
                {
                    service=new CityParcelIndex();
                    foreach(var lot in Lots)
                    {
                        if(lot.Zone==CityZone.Industry)service.Add(lot.Outline?.ToArray());
                        foreach(var h in lot.Buildings)
                            if(h.Kind is CityBuildingKind.Warehouse or CityBuildingKind.Factory ||
                               h.DistrictWorks || h.ContractIndex>=0 || h.Facility!=null)service.Add(h.Footprint);
                    }
                    foreach(var building in Facilities)service.Add(building.Footprint);
                }
                return service.Blocked(a,b,22);
            }
        }

        // When a later ring cuts across an early radial, the last few
        // metres can stick out beyond the kerb. Follow the entire old tail
        // to its junction. Never shorten a trunk, occupied frontage, gate,
        // station throat or an approach to a bridge.
        int RetireOverruns(CityGrowth city,CityParcelIndex plots,HashSet<CityPoint[]> homes)
        {
            if(city.Site.Twins.Length!=0)return 0;
            var g=city.Graph;
            double half=g.PavedHalfWidth(StreetClass.Arterial);
            double limit=Math.Min(8.5,half*1.4);
            var tail=new List<int>(4);
            CityBuilding market=null;
            foreach(var plot in Facilities)
                if(plot.Kind==CityBuildingKind.TradeMarket && plot.Facility?.Kind==plot.Kind &&
                    !plot.Facility.Survey.HasValue && plot.Footprint?.Length==4 && plot.ContractIndex<0 &&
                    !plot.DistrictWorks && plot.Landmark==CityLandmarkKind.None)market=plot;
            int count=0;
            for(int tip=0;tip<g.Nodes.Count;tip++)
            {
                if(g.Degree(tip)!=1)continue;
                tail.Clear();
                double length=0;
                int node=tip,previous=-1;
                CityPoint[] opposite=null;
                // A remnant of the founding lane can turn back along the
                // kerb. Check the lane AND its radial as one blind return.
                int elbow=-1;
                while(tail.Count<8)
                {
                    StreetEdge arm=null;
                    foreach(int id in g.Nodes[node].Edges)
                        if(id!=previous && g.Edges[id].Alive){arm=g.Edges[id];break;}
                    if(arm==null || arm.Era>1 || arm.Bridge)break;
                    bool lane=arm.Class==StreetClass.Lane && arm.Era==0 && tail.Count==0;
                    if(!lane && arm.Class!=StreetClass.Arterial)break;
                    int to=arm.A==node?arm.B:arm.A;
                    var a=g.P(node);var b=g.P(to);
                    if(lane)
                    {
                        if((b-a).Length>half || g.Degree(to)!=2 || PreservedGates.Count!=0)break;
                        elbow=to;
                    }
                    else length+=(b-a).Length;
                    if(elbow>=0 && (arm.Era!=0 || !lane && g.Degree(to)!=3 ||
                       heritageIndex?.Blocked(a,b,half+2.5)==true))break;
                    if(length>limit || g.Reserves!=null && g.Reserves.Blocked(a,b,half+2.5) ||
                       city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<30)break;
                    if(plots.FirstHit(a,b,half+2.5) is CityPoint[] roof)
                    {
                        if(elbow>=0)break;
                        bool house=homes?.Contains(roof)==true &&
                            length<CityStreetInk.Radius(arm.Class,g.RoadHalfWidth(arm.Class));
                        if(tail.Count!=0 || arm.Era!=0 || g.Degree(to)!=3 ||
                           (!house && roof!=market?.Footprint) || heritageIndex?.Blocked(a,b,half+2.5)==true ||
                           plots.FirstHitExcept(a,b,half+2.5,roof)!=null)break;
                        opposite=roof;
                    }
                    tail.Add(arm.Id);
                    previous=arm.Id;node=to;
                    if(g.Degree(node)!=2)break;
                }
                if(tail.Count==0 || g.Degree(node)!=3)continue;
                CityPoint left=default,right=default;
                int arms=0;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || id==previous || e.Class!=StreetClass.Arterial || e.Era<2 || e.Bridge)continue;
                    var ray=g.P(e.A==node?e.B:e.A)-g.P(node);
                    if(arms++==0)left=ray;else right=ray;
                }
                if(arms!=2 || CityPoint.Dot(left.Normalized,right.Normalized)>-.94)continue;
                CityWall formerGate=null;
                if(elbow>=0)
                {
                    var root=g.P(node);
                    var start=root+left;var finish=root+right;
                    var middle=g.P(elbow);var end=g.P(tip);
                    // Both centres must be completely covered by this same
                    // straight piece of a demolished wall boulevard. Its
                    // junction may be very close to the next arc sample.
                    var ring=FormerRing(start,root,finish,false);
                    if(ring==null || !ring.Gates.Exists(p=>(p-root).Length<CityStreetGraph.NodeEps) ||
                       !Covered(middle) || !Covered(end) ||
                       Math.Abs(CityPoint.Dot((middle-root).Normalized,(end-middle).Normalized))>.35)continue;
                    bool Covered(CityPoint p)=>CityGeometry.SegmentDistance(p,start,finish,out double t)<=half &&
                        t>0 && t<1;
                }
                if(opposite!=null)
                {
                    var root=g.P(node);var end=g.P(tip);
                    var start=root+left;var finish=root+right;
                    var ring=FormerRing(start,root,finish);
                    if(ring==null)continue;
                    if(opposite==market?.Footprint)
                    {
                        if(!MarketInside(start,root,finish,end))continue;
                        formerGate=ring;
                    }
                    else if(!FacesFormerRing(start,root,finish,end,opposite))continue;
                }
                bool gate=false;
                foreach(var wall in city.Walls)
                    if(!wall.Demolished || opposite!=null)
                        foreach(var mark in wall.Gates)
                        {
                            // The demolished gate on the retained ring node
                            // stays connected on both sides of that node.
                            if(wall==formerGate && (mark-g.P(node)).Length<CityStreetGraph.NodeEps)continue;
                            if((mark-g.P(tip)).Length<length+half+5)gate=true;
                        }
                if(gate)continue;
                foreach(int id in tail)g.Edges[id].Alive=false;
                count+=tail.Count;
            }
            return count;

            // A widened ring can cover a founding radial completely while
            // the round cap still protrudes on the map. Only disregard a
            // house facing the opposite kerb of that exact former wall.
            CityWall FormerRing(CityPoint start,CityPoint root,CityPoint finish,bool requireFrontage=true)
            {
                var u=start-root;var v=finish-root;
                if(CityPoint.Dot(u.Normalized,v.Normalized)>-.999999 ||
                   requireFrontage && Math.Min(u.Length,v.Length)<half)return null;
                foreach(var wall in city.Walls)
                {
                    var ring=wall.RingStreet;
                    if(!wall.Demolished || ring==null)continue;
                    for(int i=0;i<ring.Count;i++)
                    {
                        var x=ring[i];var y=ring[(i+1)%ring.Count];
                        if((start-x).Length<.05 && (finish-y).Length<.05 ||
                            (start-y).Length<.05 && (finish-x).Length<.05)return wall;
                    }
                }
                return null;
            }

            // A municipal market reserves its entire court as soon as work
            // begins. Its far corner can enter the survey radius across the
            // ring. Check a walk from the stall entrance to the inside kerb.
            bool MarketInside(CityPoint start,CityPoint root,CityPoint finish,CityPoint end)
            {
                if(PreservedGates.Count!=0)return false;
                foreach(var wall in city.Walls)if(!wall.Demolished)return false;
                var inward=(finish-start).Normalized.Perp;
                if(CityPoint.Dot(end-root,inward)>0)inward=inward*(-1);
                if(CityPoint.Dot(root-end,inward)>half+.18)return false;
                foreach(var p in market.Footprint)
                    if(CityPoint.Dot(p-root,inward)<half+.35)return false;

                var outwards=market.Axis.Perp*(-1);
                if(CityPoint.Dot(outwards,inward)>0)return false;
                var door=market.Centre+outwards*(market.Depth*.5);
                var landing=door+outwards*1.8;
                double toRing=CityGeometry.SegmentDistance(landing,start,finish,out double t);
                if(t<=0 || t>=1 || toRing>market.Depth ||
                   toRing+1.8>=CityGeometry.SegmentDistance(door,root,end,out _))return false;
                var kerb=CityPoint.Lerp(start,finish,t)+inward*half;
                return Clear(door,landing,market.Footprint) && Clear(landing,kerb,null);

                bool Clear(CityPoint a,CityPoint b,CityPoint[] skip)
                {
                    const double radius=.75;
                    if(plots.FirstHitExcept(a,b,radius,skip)!=null ||
                       g.Reserves?.Blocked(a,b,radius)==true || heritageIndex?.Blocked(a,b,radius)==true)return false;
                    int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length/.5));
                    var side=(b-a).Normalized.Perp*radius;
                    for(int i=0;i<=steps;i++)
                    for(int j=-1;j<=1;j++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)i/steps)+side*j;
                        if(g.Survey.StopRoad(p.X,p.Y) || g.Survey.IsWater(p.X,p.Y) || g.Survey.IsSteep(p.X,p.Y))return false;
                    }
                    return true;
                }
            }

            bool FacesFormerRing(CityPoint start,CityPoint root,CityPoint finish,CityPoint end,CityPoint[] roof)
            {
                var front=roof[1]-roof[0];var inward=front.Normalized.Perp;
                if(front.Length<1 || Math.Abs(CityPoint.Dot(inward,(finish-start).Normalized))>.001 ||
                    CityPoint.Dot(end-root,inward)>=0)return false;
                foreach(var p in roof)
                {
                    if(CityPoint.Dot(p-root,inward)<half+.35)return false;
                    CityGeometry.SegmentDistance(p,start,finish,out double t);
                    if(t<=0 || t>=1)return false;
                }
                // Keep every possible door bay on a clear strip of dry land.
                double gap=CityPoint.Dot(roof[0]-root,inward)-half;
                if(gap>1.5 || plots.FirstHitExcept(roof[0],roof[1],gap+.1,roof)!=null ||
                    g.Reserves?.Blocked(roof[0],roof[1],gap+.1)==true ||
                    heritageIndex?.Blocked(roof[0],roof[1],gap+.1)==true)return false;
                int steps=(int)Math.Ceiling(front.Length/.5);
                for(int i=0;i<=steps;i++)
                for(int j=0;j<=3;j++)
                {
                    var p=CityPoint.Lerp(roof[0],roof[1],(double)i/steps)-inward*(gap*j/3);
                    if(g.Survey.StopRoad(p.X,p.Y) || g.Survey.IsWater(p.X,p.Y) || g.Survey.IsSteep(p.X,p.Y))return false;
                }
                return true;
            }
        }

        int OpenGreenways(CityGrowth city)
        {
            var g=city.Graph;
            if(g.Survey==null || city.Site.UnwalledVillage)return 0;
            var property=new CityParcelIndex();
            HashSet<CityPoint[]> homes=null;
            foreach(var lot in Lots)
            {
                if(lot.Zone==CityZone.Field)property.Add(lot.Outline?.ToArray());
                foreach(var b in lot.Buildings)
                {
                    property.Add(b.Footprint);
                    if(lot.Zone==CityZone.Old && b.Kind==CityBuildingKind.Rowhouse &&
                        b.Footprint?.Length==4 && b.Facility==null && b.ContractIndex<0 &&
                        !b.DistrictWorks && b.Landmark==CityLandmarkKind.None && b.Construction==0)
                        (homes??=new HashSet<CityPoint[]>()).Add(b.Footprint);
                }
            }
            foreach(var b in Facilities)property.Add(b.Footprint);
            if(city.PassengerTerminal is CityRailTerminal stop)
            {
                property.Add(stop.Plot);
                property.Add(stop.Walk);
            }
            int removed=FinishBridgeApproaches(city,property);
            removed+=FinishShoreStreets(city,property);
            removed+=FoldAprons(city,property);
            removed+=RetireOverruns(city,property,homes);
            removed+=RetireGridCaps(city,property);
            removed+=MatchWaterfrontWalks(city,property);
            // A secondary fork which immediately rejoins the same avenue
            // must enclose a usable block. Otherwise it only consumes the
            // refuge and the waiting area at a bridge landing.
            foreach(var e in g.Edges)
            {
                if(!MinorFrontage(e))continue;
                var a=g.PA(e);var b=g.PB(e);
                if((b-a).Length>34 || property.Blocked(a,b,g.PavedHalfWidth(e.Class)+1.8))continue;
                foreach(int i in g.Nodes[e.A].Edges)
                {
                    var s=g.Edges[i];
                    if(!s.Alive || s==e || s.Bridge || s.Class>=StreetClass.Expressway)continue;
                    int via=s.A==e.A?s.B:s.A;
                    if(via==e.B || g.Degree(via)<3)continue;
                    var q=g.P(via);
                    var x=q-a;var y=b-q;
                    if(Math.Abs(CityPoint.Dot(x.Normalized,y.Normalized))>.40 ||
                        Math.Abs(CityPoint.Cross(x,y))>510)continue;
                    foreach(int j in g.Nodes[via].Edges)
                    {
                        var t=g.Edges[j];
                        if(!t.Alive || t.Bridge || t.Class>=StreetClass.Expressway ||
                           (t.A==via?t.B:t.A)!=e.B || Math.Max((int)s.Class,(int)t.Class)<(int)StreetClass.Arterial)continue;
                        e.Alive=false;removed++;break;
                    }
                    if(!e.Alive)break;
                }
            }

            // First discard the cut-off grid, before a walk and its
            // landscaping can count as the street's own destination.
            removed+=CompleteAvenueBends(city,property);
            removed+=JoinDetachedGrids(city,property,out bool unjoined);
            removed+=FitCroppedCrossStreets(city,property);
            removed+=city.PruneEmptyRimLoops(g,city.Field,property,heritageIndex,this);
            removed+=city.RetireShoreTips(this,property,heritageIndex);

            // A promenade laid out on the previous print still needs
            // its entrance. Recreate its reservation in this local survey.
            foreach(var path in greenways)
                for(int i=1;i<path.Length;i++)
                    property.Strip(path[i-1],path[i],1.51,city.Site.HalfExtent);
            foreach(var lot in Lots)
                if(lot.Zone==CityZone.Park)property.Add(lot.Outline?.ToArray());
            if(CountryPost is CountryLookout tower)
            {
                property.Add(tower.Footprint);
                property.Strip(tower.Centre,tower.Road,1.2,city.Site.HalfExtent);
            }
            // Trace a whole blind spur back to the first junction. Inspect
            // the eaves, not just its endpoint: a frontage midway along a
            // block, a station forecourt or an older lane keeps its access.
            var spur=new List<int>();
            var chain=new List<CityPoint>();
            // Retiring one frontage can expose another blind avenue.
            // Its replacement Street must go through the same parcel and
            // promenade survey before this plan is handed to pathfinding.
            // With extensions disabled each pass only removes or narrows
            // edges, so even a nested series of short spurs terminates.
            int narrowed,retired;
            do
            {
                retired=InspectSpurs(city,property,spur,chain);
                // A branch used to be the only third arm on the outer
                // side of a small ring loop. Revisit its face immediately
                // so a second print cannot remove another piece of road.
                if(retired!=0)retired+=city.PruneEmptyRimLoops(g,city.Field,property,heritageIndex,this);
                removed+=retired;
                narrowed=removed==0?0:city.PruneConnectedStubs(property,extend:false);
                removed+=narrowed;
            }while(narrowed!=0 || retired!=0);
            removed+=FinishOutlets(city,property,unjoined);
            removed+=ConnectFrontageGaps(city,property);
            return removed;
        }

        static bool MinorFrontage(StreetEdge e)=>e.Alive && e.Era>=4 && !e.Bridge && e.Class<=StreetClass.Street;

        // Retain the through route at a T. Also allow a short overrun
        // beyond a real corner: both surviving roads must lead somewhere.
        // Never strip a bridgehead, driveway or turning yard of its arms.
        static bool KeepsJunction(CityStreetGraph g,int hub,int branch,double length)
        {
            int degree=g.Degree(hub);
            if(degree!=3 && degree!=4)return false;
            int connected=0;
            var first=default(CityPoint);
            double alignment=0;
            foreach(int id in g.Nodes[hub].Edges)
            {
                var e=g.Edges[id];
                if(!e.Alive || id==branch)continue;
                if(e.Bridge || e.Class>=StreetClass.Expressway || g.IsSlipArm(e,hub))return false;
                int next=e.A==hub?e.B:e.A;
                if(g.StreetDegree(next)>1)connected++;
                var u=(g.P(next)-g.P(hub)).Normalized;
                if(first.Length==0)first=u;
                else alignment=CityPoint.Dot(first,u);
            }
            if(degree==3 && alignment<-.82)return true;
            if(length>45.001 || connected!=degree-1 || degree==3 && Math.Abs(alignment)>.4)return false;
            var arm=g.Edges[branch];
            var opposite=g.AlongStreet(arm,hub);
            if(opposite==null)return false;
            var a=g.P(arm.A==hub?arm.B:arm.A);
            var b=g.P(opposite.A==hub?opposite.B:opposite.A);
            return CityPoint.Dot((a-g.P(hub)).Normalized,(b-g.P(hub)).Normalized)<-.96;
        }

        int InspectSpurs(CityGrowth city,CityParcelIndex property,List<int> spur,List<CityPoint> chain)
        {
            var g=city.Graph;
            int removed=0;
            for(int leaf=0;leaf<g.Nodes.Count;leaf++)
            {
                if(g.Degree(leaf)!=1)continue;
                spur.Clear();chain.Clear();
                int node=leaf,previous=-1;
                chain.Add(g.P(leaf));
                double length=0;
                while(spur.Count<10)
                {
                    StreetEdge edge=null;
                    foreach(int id in g.Nodes[node].Edges)
                        if(id!=previous && g.Edges[id].Alive){edge=g.Edges[id];break;}
                    if(edge==null || !MinorFrontage(edge))break;
                    int next=edge.A==node?edge.B:edge.A;
                    var a=g.P(node);var b=g.P(next);
                    double width=g.PavedHalfWidth(edge.Class);
                    length+=(b-a).Length;
                    // Use the full garden setback at the tip but do not
                    // mistake houses facing the parent road for clients.
                    var testEnd=CityPoint.Lerp(b,a,Math.Min(.45,8/Math.Max(.1,(b-a).Length)));
                    if(length>165 || property.Blocked(a,testEnd,width+10.5) ||
                       city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<57 ||
                       city.RimReserved(a,b,width+2,null,heritageIndex,this))break;
                    spur.Add(edge.Id); chain.Add(b);
                    node=next;previous=edge.Id;
                    if(g.Degree(node)!=2)break;
                }
                if(spur.Count==0 || g.Degree(node)<3)continue;
                var tip=g.P(leaf);
                if(city.Site.PlannedExit(tip,12))continue;
                bool riverside=false;
                foreach(var p in chain)
                {
                    for(int i=0;i<12;i++)
                    {
                        var q=p+CityPoint.FromAngle(i*Math.PI/6,19);
                        if(g.Survey.IsWater(q.X,q.Y)){riverside=true;break;}
                    }
                    if(riverside)break;
                }
                if(!riverside && length>20 &&
                    ((g.P(node)-city.Site.Centre).Length<30 || (tip-city.Site.Centre).Length<30 ||
                     !KeepsJunction(g,node,previous,length)))continue;
                foreach(int id in spur){g.Edges[id].Alive=false;removed++;}
                if(length<24 || !riverside)continue;
                chain.Reverse();
                // Leave rounding room on land. If a corner cannot be
                // filleted without entering the channel keep the survey.
                var walk=new List<CityPoint>{chain[0]};
                for(int k=1;k<chain.Count-1;k++)
                {
                    var a=chain[k-1];var p=chain[k];var b=chain[k+1];
                    var v=p-a;var w=b-p;
                    double setback=Math.Min(9,Math.Min(v.Length,w.Length)*.33);
                    var u=p-v.Normalized*setback;var z=p+w.Normalized*setback;
                    var mid=(u+z+p*2)*.25;
                    if(setback<1 || g.Survey.IsWater(mid.X,mid.Y) || g.InPaving(mid,1.5))
                        {walk.Add(p);continue;}
                    for(int j=0;j<=5;j++)
                    {
                        double t=j*.2;
                        walk.Add(CityPoint.Lerp(CityPoint.Lerp(u,p,t),CityPoint.Lerp(p,z,t),t));
                    }
                }
                walk.Add(tip);
                bool clear=true;
                for(int k=1;k<walk.Count && clear;k++)
                {
                    var a=walk[k-1];var b=walk[k];var u=(b-a).Normalized;
                    double len=(b-a).Length;
                    int n=Math.Max(1,(int)Math.Ceiling(len/1.4));
                    for(int j=0;j<=n;j++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/n);
                        for(int side=-1;side<=1;side++)
                        {
                            var q=p+u.Perp*(1.4*side);
                            if(g.Survey.StopRoad(q.X,q.Y) || g.Survey.IsWater(q.X,q.Y))clear=false;
                        }
                    }
                    if(property.Blocked(a,b,1.8))clear=false;
                }
                if(!clear)continue;
                greenways.Add(walk.ToArray());
                heritageIndex??=new CityParcelIndex();
                gardenParts??=new List<CityGardenPart>();
                for(int k=1;k<walk.Count;k++)
                {
                    var a=walk[k-1];var b=walk[k];var u=(b-a).Normalized;
                    heritageIndex.Strip(a,b,1.51,city.Site.HalfExtent);
                    property.Strip(a,b,1.51,city.Site.HalfExtent);
                    double len=(b-a).Length;
                    for(double x=5;x<len-2;x+=10.8)
                    for(int side=-1;side<=1;side+=2)
                    {
                        var p=a+u*x+u.Perp*(5.15*side);
                        if(!city.Field.Inside(p) || g.InPaving(p,3) || property.Blocked(p,p,3.12))continue;
                        var crown=CityGeometry.Quad(p,u,2.36,2.36);
                        if(!OnLand(city,p,crown))continue;
                        uint h=(uint)CityRng.Hash(city.Site.Seed,(long)(p.X*10),(long)(p.Y*10));
                        gardenParts.Add(new CityGardenPart(p,u,CityGardenKind.Avenue,2.36,h));
                        property.Add(crown);heritageIndex.Add(crown);
                    }
                }
            }
            return removed;
        }
    }
}
