using System;
using System.Collections.Generic;
using Pathfinding;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaths
    {
        // Pre-industrial streets have no sidewalk mesh. The path planner
        // still needs the same entrances as the paving and the printed map.
        sealed class SharedStreetParks
        {
            readonly Dictionary<int,List<CityPoint>> byStreet=new();
            readonly List<CityCommon> parks=new();
            internal readonly Dictionary<Int3,PointNode> Street=new();

            internal List<CityPoint> OnStreet(int id)=>byStreet.TryGetValue(id,out var list)?list:null;

            internal static SharedStreetParks Index(IReadOnlyList<CityCommon> commons,CityStreetGraph roads,
                CityPoint origin,ref int segments)
            {
                if(commons==null)return null;
                SharedStreetParks result=null;
                foreach(var park in commons)
                {
                    if(park.Entrances.Length<2 || (park.Centre-origin).Length+park.Radius>610)continue;
                    result??=new SharedStreetParks();
                    result.parks.Add(park);
                    segments+=park.Circuit.Length+park.Entrances.Length;
                    foreach(var path in park.Entrances)
                    {
                        var foot=path[0];
                        foreach(int id in roads.EdgesNear(foot,foot,1))
                        {
                            var edge=roads.Edges[id];
                            if(edge.Class>StreetClass.Trunk || edge.Bridge)continue;
                            var a=roads.PA(edge);var b=roads.PB(edge);
                            if(CityGeometry.SegmentDistance(foot,a,b,out _)>.0001)continue;
                            if(!result.byStreet.TryGetValue(id,out var stops))
                                result.byStreet[id]=stops=new List<CityPoint>();
                            stops.Add(foot);
                            if(stops.Count>1)stops.Sort((p,q)=>CityPoint.Dot(p-a,b-a).CompareTo(CityPoint.Dot(q-a,b-a)));
                            break;
                        }
                    }
                }
                return result;
            }

            internal void Connect(Func<int,CityPoint,float,bool,PointNode> add,Func<CityPoint,CityPoint,bool> closed)
            {
                foreach(var park in parks)
                {
                    var ring=park.Circuit;
                    PointNode[] nodes=null;
                    foreach(var path in park.Entrances)
                    {
                        if(!Street.TryGetValue(PavementKey(path[0]),out var gate) ||
                            closed?.Invoke(path[0],path[1])==true)continue;
                        if(nodes==null)
                        {
                            // A few destinations along the circuit suffice.
                            // Curve tessellation should not drive trip density.
                            nodes=new PointNode[ring.Length-1];
                            double distance=0;
                            for(int i=0;i<nodes.Length;i++)
                            {
                                nodes[i]=add(-1,ring[i],.83f,distance>=30);
                                if(distance>=30)distance=0;
                                distance+=(ring[i+1]-ring[i]).Length;
                            }
                            for(int i=0;i<nodes.Length;i++)
                                if(closed?.Invoke(ring[i],ring[i+1])!=true)
                                    GraphNode.Connect(nodes[i],nodes[(i+1)%nodes.Length],PavementCost(ring[i],ring[i+1]));
                            if(closed?.Invoke(ring[0],park.Centre)!=true)
                                GraphNode.Connect(nodes[0],add(-1,park.Centre,1.18f,true),PavementCost(ring[0],park.Centre));
                        }
                        int join=Array.IndexOf(ring,path[1]);
                        GraphNode.Connect(gate,nodes[join],PavementCost(path[0],path[1]));
                    }
                }
            }
        }
    }
}
