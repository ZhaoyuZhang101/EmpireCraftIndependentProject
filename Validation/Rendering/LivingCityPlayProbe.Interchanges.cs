// -cityMode Interchanges. Exercise actual lane nodes and the shipped A* plugin
// in both directions through a generated metropolitan interchange and slip.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetTransit
    {
        internal int ValidateInterchange(IReadOnlyList<StreetEdge> path)
        {
            if(pendingLanes==null)throw new InvalidOperationException("Missing junction lanes");
            InstallGraph(pendingLanes);pendingLanes=null;
            int covered=0;
            foreach(bool reverse in new[]{false,true})
            {
                var lanes=new List<Lane>();
                for(int i=0;i<path.Count;i++)
                {
                    var e=path[reverse?path.Count-1-i:i];
                    var start=reverse?e.B:e.A;
                    var lane=entries.SingleOrDefault(l=>l.Id==e.Id && l.A==start);
                    if(lane==null)throw new InvalidOperationException("Unsuitable wheel path on "+e.Id);
                    lanes.Add(lane);
                }
                var enter=lanes[0];var leave=lanes[lanes.Count-1];
                var inbound=entries.Where(l=>l.Id!=enter.Id && l.B==enter.A &&
                    turns.GetRange(l.FirstTurn,l.TurnCount).Contains(enter))
                    .OrderByDescending(l=>Vector2.Dot(l.Axis,enter.Axis)).FirstOrDefault();
                var outbound=turns.GetRange(leave.FirstTurn,leave.TurnCount).Where(l=>l.Id!=leave.Id)
                    .OrderByDescending(l=>Vector2.Dot(l.Axis,leave.Axis)).FirstOrDefault();
                if(inbound==null || outbound==null)
                    throw new InvalidOperationException("Missing motorway merge at "+enter.A+"/"+leave.B);
                // Query each transfer including the adjoining through lane.
                // Forcing the first and last ramp legs avoids A* legitimately
                // preferring the cheaper existing surface T on a short slip.
                void Route(Lane a,Lane b,int expected)
                {
                    var request=ABPath.Construct((Vector3)a.Node.position,(Vector3)b.Node.position,null);
                    request.Claim(this);
                    try
                    {
                        request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
                        request.traversalProvider=this;
                        request.heuristic=Heuristic.Euclidean;request.heuristicScale=.95f;
                        AstarPath.StartPath(request);request.BlockUntilCalculated();
                        if(request.error || request.path.Count!=expected || request.path[0]!=a.Node ||
                           request.path[expected-1]!=b.Node)
                            throw new InvalidOperationException($"Route {a.Id}->{b.Id} failed "+request.errorLog);
                        if(expected>2)
                            for(int i=0;i<expected;i++)
                                if(request.path[i]!=lanes[i].Node)throw new InvalidOperationException("Skipped ramp leg");
                        covered++;
                    }
                    finally{request.Release(this);}
                }
                Route(inbound,enter,2);
                if(enter!=leave)Route(enter,leave,lanes.Count);
                Route(leave,outbound,2);
                foreach(var lane in lanes)
                    for(float station=0;station<lane.Length;station+=.5f)
                    {
                        var p=P(lane.Source+lane.Axis*station);
                        if(!streets.InPaving(p,-1.01) || lots.Blocked(p,p,1.07))
                            throw new InvalidOperationException("Off pavement "+p);
                    }
            }
            return covered;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        sealed class InterchangeRiver:ICityCoastalGround
        {
            public bool IsWater(double x,double y)=>x>315 && x<365;
            public bool IsSteep(double x,double y)=>false;
            public bool StopRoad(double x,double y)=>false;
            public bool IsSea(double x,double y)=>false;
        }

        static async Task CheckInterchanges()
        {
            var survey=await Task.Run(()=>
            {
                var input=new CitySite{Seed=7,Form=CityForm.Grid,Style=MetropolitanStyle.Manhattan,
                    Terrain=new InterchangeRiver(),HalfExtent=3600};
                input.AddTrunks(-Math.PI/2,Math.PI/2,Math.PI,0,Math.PI*.75);
                return CityViewBuilder.Grow(input,"Interchange routing",new List<(int,int)>{
                    (0,400),(1,1500),(2,16000),(3,60000),(4,160000),(5,420000)});
            });
            if(survey.Error!=null)throw survey.Error;
            await Wait(()=>AstarPath.active!=null,"A* graph engine");
            var city=survey.City;var g=city.Graph;
            var access=new CityStreetAccess(city,survey.Layout,CityMapRaster.Extent(city));
            var deck=survey.Layout.Bridges.First(d=>d.Flyover);
            var top=g.Edges[deck.Edge];
            int total=0,ramps=0;
            void Exercise(StreetEdge first,string label)
            {
                var path=new List<StreetEdge>{first};
                if(first.Class==StreetClass.Street)
                {
                    int n=first.B;
                    while(g.Degree(n)==2 && path.Count<20)
                    {
                        var next=g.Nodes[n].Edges.Select(i=>g.Edges[i]).Single(e=>e.Alive && e.A==n);
                        path.Add(next);n=next.B;
                    }
                    Check(path.Count>=6 && path.Count<=14 && g.Degree(n)==3,"fragmented ramp "+label);
                    ramps++;
                }
                var focus=(g.PA(first)+g.PB(path[path.Count-1]))*.5;
                var pavement=CityStreetPaving.Bake(city,survey.Layout,focus,140,parcels:access.Parcels);
                if(label=="T1")Check(pavement.ChannelIslands>0,"missing green island");
                else Check(pavement.BuiltBridges>0,"missing raised deck");
                using var traffic=new CityStreetTransit(AstarPath.active,survey,access,
                    new Vector3((float)focus.X,0,(float)focus.Y),(a,b)=>false,pavement.Footways);
                int queries=traffic.ValidateInterchange(path);
                total+=queries;
                Report($"INTERCHANGE {label} focus={focus} segments={path.Count} A*={queries} islands={pavement.ChannelIslands} structures={pavement.BuiltBridges}");
            }
            Exercise(top,"T2 mainline");
            foreach(int node in new[]{top.A,top.B})
            {
                var ramp=g.Nodes[node].Edges.Select(i=>g.Edges[i]).Single(e=>g.IsSlipArm(e,node));
                Exercise(ramp,"T2 ramp");
            }
            Exercise(g.Edges.First(e=>g.TrySlipIsland(e,out _)),"T1");
            Check(total==22 && ramps==3 && survey.Layout.BridgeHeight((deck.Start+deck.End)*.5)==0 &&
                survey.Layout.BridgeHeight((deck.Start+deck.End)*.5,top.Id)>4.5,"missing two-level traversal");
            Report($"ROUTING PASS bidirectional paths={total}, ramps={ramps}, deck clearance={deck.Rise:F2}");
        }
    }
}
#endif
