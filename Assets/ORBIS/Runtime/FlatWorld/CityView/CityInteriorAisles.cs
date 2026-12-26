using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    // Only the inspected storey owns this survey. Its annual supplies, jobs
    // and citizens never depend on whether the camera visits the building.
    internal sealed class CityInteriorAisles : IDisposable
    {
        const int Density=5, Width=10*Density+1, Depth=8*Density+1;
        readonly bool[] blocked=new bool[Width*Depth];
        readonly AstarPath engine;
        readonly Vector3 scale;
        PointGraph graph;
        bool disposed;

        internal sealed class Trip
        {
            internal Vector3[] Steps;
            internal int Next;
        }

        // Bake the projected furniture already in the room mesh. Include
        // tabletops (the avatar cannot pass under them), ignore carpets,
        // decorative ceiling work, and the doorstep. No Physics colliders.
        internal CityInteriorAisles(AstarPath engine,Vector3 scale,int sides,
            List<Vector3> points,List<int> faces,int start)
        {
            this.engine=engine;
            this.scale=scale;
            float dx=Mathf.Min(.35f,.185f/scale.x),dz=Mathf.Min(.35f,.185f/scale.z);
            for(int z=0;z<Depth;z++)
            for(int x=0;x<Width;x++)
            {
                var p=Position(x,z);
                blocked[z*Width+x]=Mathf.Abs(p.x)>4.77f-dx || Mathf.Abs(p.z)>3.77f-dz ||
                    sides>0 && p.x*p.x/25+p.z*p.z/16>.785f;
            }
            for(int i=start;i<faces.Count;i+=3)
            {
                var a=points[faces[i]];
                var b=points[faces[i+1]];
                var c=points[faces[i+2]];
                var lo=Vector3.Min(a,Vector3.Min(b,c));
                var hi=Vector3.Max(a,Vector3.Max(b,c));
                if(hi.y<.105f || lo.y>1.65f)continue;
                int left=Math.Max(0,Mathf.CeilToInt((lo.x-dx+5)*Density));
                int right=Math.Min(Width-1,Mathf.FloorToInt((hi.x+dx+5)*Density));
                int front=Math.Max(0,Mathf.CeilToInt((lo.z-dz+4)*Density));
                int back=Math.Min(Depth-1,Mathf.FloorToInt((hi.z+dz+4)*Density));
                for(int z=front;z<=back;z++)
                    for(int x=left;x<=right;x++)blocked[z*Width+x]=true;
            }
        }

        static Vector3 Position(int x,int z)=>new(x/(float)Density-5,.012f,z/(float)Density-4);
        bool Clear(Vector3 a,Vector3 b)
        {
            int n=1+Mathf.CeilToInt((a-b).magnitude*Density*3);
            for(int i=0;i<=n;i++)
            {
                var p=Vector3.LerpUnclamped(a,b,i/(float)n);
                int x=Mathf.RoundToInt((p.x+5)*Density),z=Mathf.RoundToInt((p.z+4)*Density);
                if((uint)x>=Width || (uint)z>=Depth || blocked[z*Width+x])return false;
            }
            return true;
        }

        void Build(PointGraph room)
        {
            room.name="ORBIS · furnished room";
            var cells=new PointNode[blocked.Length];
            for(int z=1;z<Depth-1;z++)
            for(int x=1;x<Width-1;x++)
            {
                int i=z*Width+x;
                if(blocked[i])continue;
                var node=cells[i]=room.AddNode((Int3)Vector3.Scale(Position(x,z),scale));
                void Join(int j)
                {
                    var near=cells[j];
                    if(near!=null)GraphNode.Connect(node,near,(uint)Mathf.CeilToInt(
                        Vector3.Distance((Vector3)near.position,(Vector3)node.position)*1000));
                }
                Join(i-1);Join(i-Width);
                // A diagonal cannot slip through a table leg on either side.
                if(!blocked[i-Width] && !blocked[i-1])Join(i-Width-1);
                if(!blocked[i-Width] && !blocked[i+1])Join(i-Width+1);
            }
        }

        internal Trip Start(Vector3 from,Vector3 to)
        {
            if(disposed || !engine || engine!=AstarPath.active || Clear(from,to))return null;
            graph??=CityStreetPaths.BuildGraph(engine,blocked.Length,Build,false);
            PointNode Nearest(Vector3 p,uint area)
            {
                var target=Vector3.Scale(p,scale);
                PointNode result=null;
                float distance=float.PositiveInfinity;
                for(int n=0;n<graph.nodeCount;n++)
                {
                    var node=graph.nodes[n];
                    if(area!=0 && node.Area!=area)continue;
                    float d=((Vector3)node.position-target).sqrMagnitude;
                    if(d<distance){distance=d;result=node;}
                }
                return result;
            }
            var first=Nearest(from,0);
            if(first==null)return null;
            var last=Nearest(to,first.Area);
            if(last==null || last==first)return null;
            var trip=new Trip();
            var query=ABPath.Construct((Vector3)first.position,(Vector3)last.position,p=>
            {
                if(disposed)return;
                trip.Steps=Array.Empty<Vector3>();
                if(p.error || p.path.Count<2 || p.path[0]!=first || p.path[p.path.Count-1]!=last)return;
                Vector3 Local(int i)
                {
                    var at=(Vector3)p.path[i].position;
                    return new Vector3(at.x/scale.x,.012f,at.z/scale.z);
                }
                var nodes=new List<Vector3>(8);
                int end=p.path.Count-1;
                int current=0;
                while(current<end)
                {
                    var at=Local(current);
                    nodes.Add(at);
                    int seek=end;
                    while(seek>current+1 && !Clear(at,Local(seek)))seek--;
                    current=seek;
                }
                nodes.Add(Local(end));
                trip.Steps=nodes.ToArray();
            });
            query.nnConstraint.graphMask=GraphMask.FromGraph(graph);
            query.heuristic=Heuristic.Euclidean;
            query.heuristicScale=.95f;
            AstarPath.StartPath(query);
            return trip;
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
        }
    }
}
