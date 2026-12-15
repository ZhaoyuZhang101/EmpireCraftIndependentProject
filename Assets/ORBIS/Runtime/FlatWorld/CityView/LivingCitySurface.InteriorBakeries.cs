using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly List<CityBuilding> mills=new(), ovens=new();
        readonly Dictionary<CityBuilding,(int source,int order,int distance)> flourRoutes=new();
        readonly Dictionary<int,int> flourStops=new();
        bool assignedOvens;
        internal CityFlourReceipt InteriorFlour {get;private set;}
        internal int InteriorFlourStops=>flourRoutes.Count;

        void ClearFlourRoutes()
        {
            mills.Clear();ovens.Clear();
            ResetFlourSurvey();
        }

        void ResetFlourSurvey()
        {
            flourRoutes.Clear();flourStops.Clear();
            assignedOvens=provisionSurvey=false;
            provisionMill=provisionOven=null;
            InteriorFlour=default;
        }

        // Called on the old and new damage sets at survey boundaries.
        // Leave shop ranks and the paid invoice alone. Only a closed or
        // reopened mill/bakery needs a fresh catchment, lazily on demand.
        void CheckFlourClosures()
        {
            if(!assignedOvens || ruins.Count==0)return;
            foreach(var b in ruins.Keys)
            {
                if(!supplyIndex.TryGetValue((b,1),out var slot) || slot.material!=CityInteriorInput.Grain ||
                    !mills.Contains(b) && !ovens.Contains(b))continue;
                ResetFlourSurvey();
                return;
            }
        }

        void SurveyBakeries()
        {
            if(assignedOvens)return;
            assignedOvens=true;
            MeasureSupplyLinks(mills,ovens,(bakery,mill,metres)=>
            {
                if(!CounterAvailable(bakery))return;
                flourStops.TryGetValue(mill,out int stop);
                flourRoutes[bakery]=(mill,stop,metres);
                flourStops[mill]=stop+1;
            });
        }

        // A catchment survey, not an actor path. One bounded multi-source
        // street traversal per new trade network. Rail and motorways do not
        // confer pedestrian access. Real bridges are valid links.
        void MeasureSupplyLinks(IReadOnlyList<CityBuilding> sources,IReadOnlyList<CityBuilding> destinations,
            Action<CityBuilding,int,int> link)
        {
            if(sources.Count==0 || destinations.Count==0)return;
            var graph=plan.City.Graph;
            var reaches=new Dictionary<int,(int cost,int place)>();
            var frontier=new SortedSet<(int cost,int place,int node)>();
            const int limit=9000; // 900 m door-to-door, measured in decimetres
            int Door(CityBuilding b,out int walk)
            {
                walk=0;
                int node=graph.FindNode(b.Centre,37);
                if(node<0)return -1;
                var offset=graph.P(node)-b.Centre;
                int steps=Math.Max(1,(int)Math.Ceiling(offset.Length*.5));
                for(int i=0;i<steps;i++)
                {
                    var point=b.Centre+offset*(i/(double)steps);
                    if(graph.Water(point.X,point.Y))return -1;
                }
                walk=(int)Math.Ceiling(10*offset.Length);
                return node;
            }
            void Reach(int node,int cost,int source)
            {
                if(cost>limit)return;
                if(reaches.TryGetValue(node,out var previous) &&
                    (previous.cost<cost || previous.cost==cost && previous.place<=source))return;
                reaches[node]=(cost,source);
                frontier.Add((cost,source,node));
            }
            for(int i=0;i<sources.Count;i++)
            {
                if(!CounterAvailable(sources[i]))continue;
                int node=Door(sources[i],out int cost);
                if(node>=0)Reach(node,cost,i);
            }
            while(frontier.Count!=0)
            {
                var next=frontier.Min;
                frontier.Remove(next);
                var here=reaches[next.node];
                if(here.cost!=next.cost || here.place!=next.place)continue;
                foreach(int e in graph.Nodes[next.node].Edges)
                {
                    var edge=graph.Edges[e];
                    if(!edge.Alive || edge.Class is StreetClass.Rail or StreetClass.Expressway)continue;
                    int to=edge.A==next.node?edge.B:edge.A;
                    int length=(int)Math.Ceiling(10*(graph.P(next.node)-graph.P(to)).Length);
                    Reach(to,next.cost+length,next.place);
                }
            }
            foreach(var destination in destinations)
            {
                int node=Door(destination,out int tail);
                if(node<0 || !reaches.TryGetValue(node,out var route) || route.cost+tail>limit)continue;
                link(destination,route.place,(route.cost+tail+9)/10);
            }
        }

        bool ReceiveFlour(TownCargo stock,int people,out CityInteriorShift shift)
        {
            shift=default;
            InteriorFlour=default;
            if(interiorUse!=CityInteriorUse.Bakery || OpenRoom==null || Town?.UnderSiegeBlockade==true)return false;
            SurveyBakeries();
            if(!flourRoutes.TryGetValue(OpenRoom,out var route))return false;
            var mill=mills[route.source];
            if(!CounterAvailable(mill) || !supplyIndex.TryGetValue((mill,1),out var source) ||
                source.material!=CityInteriorInput.Grain || ProgramOf(mill,1)!=CityInteriorUse.Mill)return false;
            int count=businessCounts[(int)source.material];
            var bag=ShopStock(CityInteriorUse.Mill,source.rank,count,people,out _);
            int grain=CityInteriorProgram.Share(bag.Grain,source.rank,count);
            if(grain<=0)return false;
            int own=CityInteriorProgram.Share(stock.Grain,supplyRank,supplyCount);
            shift=CityInteriorDeliveries.Bakery(InteriorMinute,interiorKey,people,own,RoomKey(mill),grain,
                route.distance,route.order,flourStops[route.source],out var receipt);
            InteriorFlour=receipt;
            return true;
        }
    }
}
