using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Bounded, incremental map path search. No scene, campaign troop, or monthly simulation state is owned by this view.
    public sealed class AW3ScholarRoute
    {
        readonly EmpireWorld world;
        readonly int goal;
        readonly AW3TravelTransportMode transport;
        readonly MinHeap<int> open=new();
        readonly Dictionary<int,(int previous,float cost)> seen=new();
        readonly HashSet<int> closed=new();
        public int[] Tiles { get; private set; }
        public bool Finished => Tiles!=null;

        public AW3ScholarRoute(EmpireWorld world,int start,int goal,AW3TravelTransportMode transport)
        {
            this.world=world ?? throw new ArgumentNullException(nameof(world)); this.goal=goal; this.transport=transport;
            if ((uint)start>=world.Map.Count || (uint)goal>=world.Map.Count) { Tiles=Array.Empty<int>(); return; }
            seen[start]=(-1,0); open.Push(0,start);
        }

        public static bool WaterLeg(AW3TravelTransportMode mode,WaterKind kind) =>
            mode==AW3TravelTransportMode.OceanShip ? kind!=WaterKind.Land :
            mode==AW3TravelTransportMode.RiverBoat && (kind==WaterKind.River || kind==WaterKind.Lake || kind==WaterKind.ShallowOcean);

        public void Step(int visits)
        {
            if (Finished) return;
            var map=world.Map;
            bool voyage=transport==AW3TravelTransportMode.RiverBoat || transport==AW3TravelTransportMode.OceanShip;
            while (visits-->0 && open.Count>0)
            {
                int at=open.Pop().item;
                if (!closed.Add(at)) continue;
                if (at==goal)
                {
                    var route=new List<int>();
                    for(int tile=goal;tile>=0;tile=seen[tile].previous) route.Add(tile);
                    route.Reverse(); Tiles=route.ToArray(); break;
                }
                bool afloat=WaterLeg(transport,map.Water[at]);
                for (int side=0;side<4;side++)
                {
                    int next=map.SphereNeighbor(at,side);
                    if (closed.Contains(next)) continue;
                    bool water=WaterLeg(transport,map.Water[next]);
                    if (!water && (map.Water[next]!=WaterKind.Land &&
                        (map.Water[next]!=WaterKind.River || map.Buildings[next]!=Structure.Bridge))) continue;
                    if (!water && !afloat && !SettlementGround.RoadEdge(map,at,next)) continue;
                    float terrain=water ? 1 : voyage ? 6 : (map.Buildings[next]==Structure.Road || map.Buildings[next]==Structure.Bridge) ? 1 : 1.35f;
                    float cost=seen[at].cost+terrain+(water!=afloat ? 1.5f:0);
                    if (seen.TryGetValue(next,out var known) && known.cost<=cost) continue;
                    // A weighted geographic heuristic limits exploration on long tours. Every step still has to pass the terrain checks.
                    seen[next]=(at,cost); open.Push(cost+2.2f*world.Distance(next,goal),next);
                }
            }
            if (open.Count==0 && Tiles==null) Tiles=Array.Empty<int>();
            if (Finished) { open.Clear(); seen.Clear(); closed.Clear(); }
        }
    }
}
