using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal int ChannelIslands {get;private set;}

        void PaveIslands(CityStreetGraph graph,List<Road> visible)
        {
            foreach(var road in visible)
            {
                if(road.Join || road.Kind!=StreetClass.Street ||
                   !graph.TrySlipIsland(graph.Edges[road.Id],out var island))continue;
                var curb=C(193,189,174);var top=C(216,212,192);
                int start=vertices.Count;
                foreach(var p in island)
                    Vertex(V(p,RoadY+.13f),Vector3.up,C(100,138,79),V2(p),Surface.Grass,0);
                Fan(start);
                for(int j=0;j<island.Length;j++)
                {
                    var a=island[j];var b=island[(j+1)%island.Length];
                    Beam(a,(b-a).Normalized,(b-a).Length,.18,RoadY-.03f,RoadY+.16f,curb,top);
                }
                ChannelIslands++;
            }
            static Vector2 V2(CityPoint p)=>new Vector2((float)p.X,(float)p.Y);
        }
    }
}
