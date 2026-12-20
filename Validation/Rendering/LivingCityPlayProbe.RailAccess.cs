// -cityMode RailAtlas. Walk from a station to the public street, then use
// the production road graph in both directions, including a paid rural link.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Pathfinding;
using Orbis.Planet;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void StationAccess(int key,CityViewResult plan,CityStreetAccess access,List<string> findings,
            CityPoint? mouth=null)
        {
            var stop=access.Railway;
            var g=plan.City.Graph;
            var ground=(plan.City.Site.Terrain as ICityRoadSurvey)?.StreetGround??plan.City.Site.Terrain;
            int rails=0;
            foreach(var edge in g.Edges)
            {
                if(!edge.Alive || edge.Class!=StreetClass.Rail)continue;
                rails++;
                if(access.Parcels.Blocked(g.PA(edge),g.PB(edge),CityStreetGraph.RailHalfWidth))
                    findings.Add($"track envelope through property #{key} edge={edge.Id}");
            }
            if(!stop.Covered && rails==0)findings.Add($"no surface platform rails #{key}");

            // Underground stops reserve the stair head at the kerb. A surface
            // stop reserves a longer walk beside the tracks from the crossing.
            var landing=stop.Stop-stop.Outward*(stop.Covered?1.70:3.09);
            double walk=CityPoint.Distance(landing,stop.Entrance);
            int steps=Math.Max(2,(int)Math.Ceiling(walk/.5));
            if(access.Parcels.Blocked(stop.Entrance,landing,1.46))findings.Add($"blocked platform walk #{key}");
            for(int i=0;i<=steps;i++)
            {
                var p=CityPoint.Lerp(stop.Entrance,landing,(double)i/steps);
                if(ground.IsWater(p.X,p.Y) || i>0 && i<steps && !CityGeometry.Contains(stop.Walk,p))
                {findings.Add($"outside reserved platform walk #{key} at {p}");break;}
            }

            CityStreetAccess.Edge Nearest(CityPoint at,out CityPoint centre,out double gap)
            {
                CityStreetAccess.Edge result=default;
                centre=at;gap=double.PositiveInfinity;
                foreach(var e in access.PublicRoads)
                {
                    if(e.Kind>=StreetClass.Expressway)continue;
                    double d=CityGeometry.SegmentDistance(at,e.A,e.B,out double u);
                    if(d>=gap)continue;
                    result=e;gap=d;centre=CityPoint.Lerp(e.A,e.B,u);
                }
                return result;
            }
            var street=Nearest(stop.Entrance,out var start,out double inset);
            if(inset>(stop.Covered?g.PavedHalfWidth(street.Kind)+.01:.01) ||
                access.Parcels.Blocked(stop.Entrance,start,.90))
            {findings.Add($"entrance detached from road #{key} by {inset:F3} m");return;}

            // Choose by geometry before asking the plugin for reachability.
            // The final test uses the actual geographic end of the funded road.
            CityPoint destination;
            if(mouth.HasValue)
            {
                var e=Nearest(mouth.Value,out var snap,out double distance);
                if(distance>.01){findings.Add($"road misses city #{key} by {distance:F3} m");return;}
                destination=(snap-e.A).Length<(snap-e.B).Length?e.A:e.B;
            }
            else
            {
                if(access.Ends.Count==0){findings.Add($"no outward streets #{key}");return;}
                destination=access.Ends.OrderByDescending(t=>(t.Point-start).Length).First().Point;
            }
            var engine=AstarPath.active;
            Check(engine!=null,"no A* service at station");
            var graph=FreightApproach.BuildRoadGraph(engine,access,start,new PointNode[access.Bays.Count],out var origin);
            try
            {
                var nodes=new Dictionary<Int3,PointNode>();
                graph.GetNodes(n=>{nodes.Add(n.position,(PointNode)n);});
                PointNode Node(CityPoint p)=>nodes.TryGetValue((Int3)new Vector3((float)p.X,0,(float)p.Y),
                    out var node)?node:null;
                var end=Node(destination);
                if(origin==null || end==null || end==origin)
                {findings.Add($"A* endpoint absent #{key} {start} to {destination}");return;}
                var lost=access.Ends.Where(t=>Node(t.Point)?.Area!=origin.Area).ToArray();
                if(lost.Length>0)
                    findings.Add($"unreachable ends #{key} {lost.Length}/{access.Ends.Count}: "+
                        string.Join(" ",lost.Take(6).Select(t=>t.Point)));
                // A detached residential ring can have no street ends.
                // Include both banks and every published cul-de-sac, tee,
                // ordinary cross street and motorway join in the area test.
                int remote=0;
                foreach(var e in access.PublicRoads.Concat(access.Crossings))
                {
                    if(Node(e.A)?.Area==origin.Area && Node(e.B)?.Area==origin.Area)continue;
                    if(++remote<=3)findings.Add($"unserved public road #{key} {e.Kind} {e.A} to {e.B}");
                }
                int samples=0,segments=0,crossings=0;
                CityBridge? expectedDeck=null;
                int deckHits=0;
                string fault=null;
                double Inspect(CityPoint a,CityPoint b)
                {
                    double length=(a-b).Length;
                    if(length<.0001)return 0;
                    segments++;
                    if(access.Parcels.Blocked(a,b,.90))fault??=$"vehicle through parcel {a}-{b}";
                    int count=Math.Max(1,(int)Math.Ceiling(length/1.5));
                    for(int j=0;j<=count;j++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/count);
                        samples++;
                        bool onRoad=false;
                        foreach(int id in g.EdgesNear(p,p,.01))
                        {
                            var e=g.Edges[id];
                            if(!e.Alive || e.Class==StreetClass.Rail ||
                               CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)>.01)continue;
                            onRoad=true;break;
                        }
                        if(!onRoad)fault??=$"vehicle off street at {p}";
                        if(!ground.IsWater(p.X,p.Y))continue;
                        if(expectedDeck.HasValue && expectedDeck.Value.Height(p)>0)deckHits++;
                        crossings++;
                        if(plan.Layout.BridgeHeight(p)<=0)fault??=$"vehicle in water at {p}";
                    }
                    return length;
                }
                double Route(PointNode a,PointNode b)
                {
                    var request=ABPath.Construct((Vector3)a.position,(Vector3)b.position,null);
                    request.Claim(graph);
                    try
                    {
                        request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
                        request.heuristic=Heuristic.Euclidean;
                        request.heuristicScale=.95f;
                        AstarPath.StartPath(request);
                        request.BlockUntilCalculated();
                        if(request.error || request.path.Count<2 || request.path[0]!=a || request.path[^1]!=b)
                        {fault??="path endpoints or plugin failure "+request.errorLog;return 0;}
                        CityPoint At(int i)
                        {
                            var v=(Vector3)request.path[i].position;
                            return new CityPoint(v.x,v.z);
                        }
                        // If the rural road joined inside an existing edge, use
                        // the shorter same-street stub. Never snap across a lot.
                        double total=0;
                        if(mouth.HasValue && a==end)total+=Inspect(mouth.Value,At(0));
                        for(int i=1;i<request.path.Count;i++)total+=Inspect(At(i-1),At(i));
                        if(mouth.HasValue && b==end)total+=Inspect(At(request.path.Count-1),mouth.Value);
                        return total;
                    }
                    finally{request.Release(graph);}
                }
                double inbound=Route(end,origin),outbound=Route(origin,end);
                // The graph rounds each bidirectional edge up to millimetres.
                // Different paths can therefore tie for the same total cost.
                if(Math.Abs(inbound-outbound)>.01+.002*segments)fault??="asymmetric trip";
                // A route to the farthest street can entirely miss a river.
                // Drive the published bridge edge itself, then take the
                // regular shortest path from the far bank to the station.
                if(!mouth.HasValue)
                foreach(var deck in plan.Layout.Bridges)
                {
                    if(deck.Flyover || deck.Class==StreetClass.Rail)continue;
                    var edge=g.Edges[deck.Edge];
                    var a=g.PA(edge);var b=g.PB(edge);
                    var left=Node(a);var right=Node(b);
                    if(!edge.Alive || !edge.Bridge || left==null || right==null || left==right)
                    {findings.Add($"unpublished station bridge #{key} edge={deck.Edge}");continue;}
                    expectedDeck=deck;
                    deckHits=0;
                    double across=Route(left,right);
                    int there=deckHits;
                    double back=Route(right,left);
                    int here=deckHits-there;
                    if(there==0 || here==0 || Math.Abs(across-(b-a).Length)>.01 ||
                       Math.Abs(back-(b-a).Length)>.01)fault??=$"missing two-way deck {deck.Edge}";
                    var far=(a-start).Length>(b-start).Length?left:right;
                    deckHits=0;
                    double arrive=Route(far,origin),leave=Route(origin,far);
                    Report($"STATION BRIDGE #{key} edge={deck.Edge} wet={deck.WaterLength:F2}m "+
                        $"A*={across:F2}/{back:F2}m on-deck={there}/{here} "+
                        $"bank-station={arrive:F2}/{leave:F2}m on-deck={deckHits}");
                    expectedDeck=null;
                    CheckBridgeDrive(key,plan,access,edge,far==left?edge.A:edge.B);
                }
                if(fault!=null)findings.Add($"A* station #{key} {fault}");
                Report($"STATION ACCESS #{key} paid={mouth.HasValue} rails={rails} walk={walk:F2}m "+
                    $"kerb={inset:F3}m lost={lost.Length}/{access.Ends.Count} A*={inbound:F2}/{outbound:F2}m "+
                    $"remote={remote}/{access.PublicRoads.Count+access.Crossings.Count} "+
                    $"edges={segments} checks={samples} on-deck={crossings} mouth={mouth??destination}");
            }
            finally{FlatPlanetPathfinder.ReleasePointGraph(engine,graph);}
        }

        // Locate the first modern avenue in the ward beyond a highway
        // crossing. Follow the public centre lines, *including* alleys, to
        // select the approach before testing the actual right-hand lanes.
        // Otherwise a foot-only link could make the whole test disappear.
        static void CheckBridgeDrive(int key,CityViewResult plan,CityStreetAccess access,StreetEdge deck,int bank)
        {
            if(deck.Class!=StreetClass.Expressway || plan.City.Walls.Any(w=>!w.Demolished))return;
            var g=plan.City.Graph;
            int near=deck.A==bank?deck.B:deck.A;
            var previous=new Dictionary<int,StreetEdge>{{bank,deck}};
            var queue=new Queue<(int node,double distance)>();
            queue.Enqueue((bank,0));
            while(queue.Count>0)
            {
                var (node,distance)=queue.Dequeue();
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail)continue;
                    if(e.Era>=4 && e.Class==StreetClass.Arterial && g.Degree(node)>=3)
                    {
                        var path=new List<StreetEdge>();
                        for(int n=node;n!=near;)
                        {
                            var step=previous[n];
                            int from=step.A==n?step.B:step.A;
                            path.Add(new StreetEdge{Id=step.Id,A=from,B=n});
                            n=from;
                        }
                        path.Reverse();
                        var focus=g.P(bank);
                        using var traffic=new CityStreetTransit(AstarPath.active,plan,access,
                            new Vector3((float)focus.X,0,(float)focus.Y),(a,b)=>false,new());
                        Report($"DRIVEWAY #{key} bridge={deck.Id} approach={distance:F2}m "+
                            $"edges={string.Join(",",path.Select(s=>s.Id))}");
                        int queries=traffic.ValidateInterchange(path);
                        Report($"STATION DRIVE #{key} bridge={deck.Id} legs={path.Count} bidirectional A*={queries}");
                        Check(queries==(path.Count>1?6:4),"missing motor access across the river");
                        return;
                    }
                    int next=e.A==node?e.B:e.A;
                    double d=distance+(g.P(next)-g.P(node)).Length;
                    // Stay within the local traffic survey and leave room
                    // for an adjoining through lane beyond the final turn.
                    if(next==near || previous.ContainsKey(next) || d>250)continue;
                    previous[next]=e;
                    queue.Enqueue((next,d));
                }
            }
        }

        static async Task PaidStationAccess(EC.IntercityRailNetwork network,List<string> findings)
        {
            // Assign a hub from the original settlement roster, independently
            // of street publication, road alignment, or the outcome of A*.
            var sites=demo.ChartSites.Where(s=>s.Scale>0 && s.City!=null && s.Rural?.fort!=true).ToArray();
            var district=sites.Where(s=>!s.Village && !EC.CityStyleSystem.Roadless(s.City) &&
                    network.TryStation(s.Key,out _))
                .Select(h=>new {Hub=h,Villages=sites.Where(s=>s.Village && s.Rural!=null && s.City==h.City)
                    .OrderBy(s=>h.LocalMetres(s.Location).sqrMagnitude).ThenBy(s=>s.Key).ToArray()})
                .Where(d=>d.Villages.Length>0).OrderByDescending(d=>d.Villages.Length)
                .ThenByDescending(d=>d.Hub.Population).ThenBy(d=>d.Hub.Key).First();
            var hub=district.Hub;
            var satellite=district.Villages[0];
            var plans=new Dictionary<int,CityViewResult>();
            var link=(await PublishMarket(new[]{hub,satellite},5,plans)).Single();
            bool first=link.A.Key==hub.Key;
            var access=first?link.AccessA:link.AccessB;
            var mouth=hub.LocalMetres(link.Road.At(first?0:1));
            Check(access?.Railway!=null && link.Open,"funded link lost station frontage");
            Report($"STATION ROAD {satellite.Key} to #{hub.Key} paid={link.WorkFraction:F2}");
            StationAccess(hub.Key,plans[hub.Key],access,findings,new CityPoint(mouth.x,mouth.y));
            SurveyAtlasEaves(hub.Key,plans[hub.Key],findings);
            site=hub;
            await CentreOn(link.Road.At(first?0:1),154);
            Shot("rail-atlas-road");
            var p=access.Railway.Entrance;
            await CentreOn(hub.Offset(new Vector2((float)p.X,(float)p.Y)),492);
            Shot("rail-atlas-entrance");
        }
    }
}
#endif
