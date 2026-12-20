using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        internal readonly struct Bay
        {
            internal readonly CityPoint Centre, Kerb;
            internal readonly Edge Street;
            internal readonly double Preference;
            internal readonly CityBuildingKind Kind;
            internal Bay(CityBuilding building, CityPoint kerb, Edge street, double preference)
            {
                Centre=building.Centre; Kerb=kerb; Street=street; Preference=preference; Kind=building.Kind;
            }
        }

        internal readonly List<Bay> Bays=new();
        internal readonly List<Edge> Crossings=new();
        internal IReadOnlyList<Edge> PublicRoads => roads;
        const int DepotLimit=12;
        // One slot per public road, then one per bridge. A negative value
        // excludes the edge; the remaining bits identify its loading bays.
        short[] freightStops;
        short SurveyStops(Edge edge)
        {
            if(edge.Kind==StreetClass.Rail || Parcels.Blocked(edge.A,edge.B,.92))return -1;
            int stops=0;
            for(int i=0;i<Bays.Count;i++)
                if(Bays[i].Street.A.Equals(edge.A) && Bays[i].Street.B.Equals(edge.B))stops|=1<<i;
            return (short)stops;
        }

        internal int FreightStops(int index,Edge edge)=>
            freightStops!=null?freightStops[index]:SurveyStops(edge);

        // Executed once while publishing a district. A loading bay is on the
        // carriageway alongside a finished depot, never at the building pivot.
        void SurveyDepots(CityLayout layout)
        {
            var candidates=new List<(double score,CityBuilding building)>();
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(b.Construction!=0) continue;
                double rank=b.Kind switch
                {
                    CityBuildingKind.Warehouse or CityBuildingKind.FarmGranary or CityBuildingKind.Granary => 0,
                    CityBuildingKind.Store or CityBuildingKind.TimberYard or CityBuildingKind.TradeMarket => 1,
                    CityBuildingKind.Market => 2,
                    _ => -1
                };
                if(rank>=0) candidates.Add((rank*12+b.Centre.Length*.04,b));
            }
            candidates.Sort((a,b)=>a.score.CompareTo(b.score));
            foreach(var candidate in candidates)
            {
                var b=candidate.building;
                Edge kerb=default;
                CityPoint point=default;
                double best=Math.Max(22,Math.Max(b.Width,b.Depth)*.5+14);
                foreach(var road in roads)
                {
                    if (road.Kind==StreetClass.Expressway) continue;
                    if(b.Centre.X<Math.Min(road.A.X,road.B.X)-best || b.Centre.X>Math.Max(road.A.X,road.B.X)+best ||
                       b.Centre.Y<Math.Min(road.A.Y,road.B.Y)-best || b.Centre.Y>Math.Max(road.A.Y,road.B.Y)+best) continue;
                    double d=CityGeometry.SegmentDistance(b.Centre,road.A,road.B,out double t);
                    if(d>=best) continue;
                    double inset=Math.Min(.45,3.2/Math.Max(.001,CityPoint.Distance(road.A,road.B)));
                    var at=CityPoint.Lerp(road.A,road.B,Math.Max(inset,Math.Min(1-inset,t)));
                    d=CityPoint.Distance(at,b.Centre);
                    if(d>=best || Parcels.Blocked(at,at,.95)) continue;
                    best=d; point=at; kerb=road;
                }
                if(CityPoint.Distance(kerb.A,kerb.B)>.01)
                    Bays.Add(new Bay(b,point,kerb,candidate.score+best));
                if(Bays.Count>=DepotLimit) break;
            }
            // The immutable town survey is published by the sheet worker.
            // All approaches to this town share its clearance and kerbs.
            // Leave the plugin graph, live road mouth and request on the
            // game thread; a town without a depot normally needs none.
            if(Bays.Count==0)return;
            freightStops=new short[roads.Count+Crossings.Count];
            int slot=0;
            foreach(var road in roads)freightStops[slot++]=SurveyStops(road);
            foreach(var bridge in Crossings)freightStops[slot++]=SurveyStops(bridge);
        }
    }

    // At most one temporary plugin graph per network, shared by all subsequent
    // trips on the street. A changed map invalidates the request before publication.
    internal sealed class FreightApproach : IDisposable
    {
        readonly AstarPath engine;
        readonly PointGraph graph;
        readonly TownSite city;
        readonly PlanetLocation mouth;
        readonly CityStreetAccess access;
        readonly TownRoadNetwork.Link link;
        readonly bool first;
        bool disposed;
        internal bool Finished {get;private set;}
        internal bool Accepted {get;private set;}
        static Int3 Position(CityPoint p) => (Int3)new Vector3((float)p.X,0,(float)p.Y);

        // Build the public street graph independently of the depot choice.
        // An interior point connects to both ends of its street. Only
        // published bridge decks and streets clear of buildings can carry it.
        internal static PointGraph BuildRoadGraph(AstarPath engine,CityStreetAccess access,
            CityPoint start,PointNode[] targets,out PointNode origin)
        {
            PointNode source=null;
            // Two ends per surveyed segment, both sets of crossings included,
            // one loading point per bay and the road mouth. Populate the same
            // ordered graph inside the work item. A single point-to-point
            // query needs only two exact lookups, not a separate kd-tree.
            int capacity=Math.Max(128,2*(access.PublicRoads.Count+access.Crossings.Count)+targets.Length+1);
            var graph=CityStreetPaths.BuildGraph(engine,capacity,g=>
            {
                g.name="ORBIS · market approaches";
                var byPoint=new Dictionary<Int3,PointNode>(capacity);
                PointNode Node(CityPoint p)
                {
                    var q=Position(p);
                    if(!byPoint.TryGetValue(q,out var n)) byPoint.Add(q,n=g.AddNode(q));
                    return n;
                }
                void Connect(CityPoint a,CityPoint b)
                {
                    var x=Node(a); var y=Node(b);
                    if(x!=y) GraphNode.Connect(x,y,(uint)Math.Max(1,Math.Ceiling(CityPoint.Distance(a,b)*1000)));
                }
                int slot=0;
                void Street(CityStreetAccess.Edge edge)
                {
                    int stops=access.FreightStops(slot++,edge);
                    if(stops<0)return;
                    Connect(edge.A,edge.B);
                    bool mouth=CityGeometry.SegmentDistance(start,edge.A,edge.B,out _)<=.01;
                    if(mouth)
                    {
                        source=Node(start);
                        Connect(start,edge.A); Connect(start,edge.B);
                    }
                    for(int i=0;stops!=0 && i<targets.Length;i++,stops>>=1)
                    {
                        if((stops&1)==0)continue;
                        var bay=access.Bays[i];
                        targets[i]=Node(bay.Kerb);
                        Connect(bay.Kerb,edge.A); Connect(bay.Kerb,edge.B);
                        if(mouth)Connect(start,bay.Kerb);
                    }
                }
                foreach(var edge in access.PublicRoads) Street(edge);
                foreach(var edge in access.Crossings) Street(edge);
            },sparse:false);
            origin=source;
            return graph;
        }

        internal FreightApproach(AstarPath engine,TownRoadNetwork.Link link,bool first)
        {
            this.engine=engine;
            this.link=link;
            this.first=first;
            city=first?link.A:link.B;
            mouth=link.Road.At(first?0:1);
            access=first?link.AccessA:link.AccessB;
            Finished=true;
            if(!engine || engine!=AstarPath.active || access==null || access.Bays.Count==0 || city.Scale<=0f) return;
            var offset=city.LocalMetres(mouth);
            var start=new CityPoint(offset.x,offset.y);
            var targets=new PointNode[access.Bays.Count];
            graph=BuildRoadGraph(engine,access,start,targets,out var source);
            if(source==null)return;
            double best=double.PositiveInfinity;
            int winner=-1;
            for(int i=0;i<targets.Length;i++)
            {
                if(targets[i]==null || targets[i]==source || targets[i].Area!=source.Area)continue;
                var bay=access.Bays[i];
                var score=bay.Preference+CityPoint.Distance(start,bay.Kerb)*.16;
                if(score>=best)continue;
                winner=i; best=score;
            }
            if(winner<0)return;
            var goal=targets[winner];
            var query=ABPath.Construct((Vector3)source.position,(Vector3)goal.position,p=>
            {
                Finished=true;
                if(disposed || p.error || p.path.Count<2 || p.path[0]!=source || p.path[p.path.Count-1]!=goal ||
                    (first?link.AccessA:link.AccessB)!=access ||
                    TownRoadNetwork.Separation(mouth,link.Road.At(first?0:1))>city.Scale*.01) return;
                var path=new TownMapRoad.Leg[p.path.Count-1];
                var a=mouth;
                double length=0;
                for(int i=1;i<p.path.Count;i++)
                {
                    var q=(Vector3)p.path[i].position;
                    var b=city.Offset(new Vector2(q.x,q.z));
                    var step=new TownMapRoad.Leg(a,b,length);
                    if(step.Angle<1e-11)return;
                    path[i-1]=step; length=step.End; a=b;
                }
                if(first){link.DriveA=path; link.BayA=access.Bays[winner];}
                else {link.DriveB=path; link.BayB=access.Bays[winner];}
                Accepted=true;
            });
            Finished=false;
            query.nnConstraint.graphMask=GraphMask.FromGraph(graph);
            query.heuristic=Heuristic.Euclidean;
            query.heuristicScale=.95f;
            AstarPath.StartPath(query);
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
        }
    }
}
