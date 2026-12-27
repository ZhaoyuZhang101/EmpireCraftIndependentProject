using System;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    // One short, shared path through the actual gap. This graph is kept separate
    // from civilian journeys so pedestrians cannot use the assault as a shortcut.
    internal sealed class CityStreetBreach : IDisposable
    {
        readonly AstarPath engine;
        readonly PointGraph graph;
        readonly Vector3 outside, origin;
        bool disposed;
        internal Vector3[] Path { get; private set; }
        internal bool Pending { get; private set; }
        internal float Length { get; private set; }
        internal float Threshold { get; private set; }
        internal int Section { get; }

        internal CityStreetBreach(AstarPath engine,CityViewResult plan,CityStreetWallPlan.Span opening,
            Func<CityPoint,CityPoint,bool> blocked)
        {
            this.engine=engine;
            Section=opening.Section;
            if(!engine || engine!=AstarPath.active || opening.Length<1) return;
            outside=At(opening.Outside);
            origin=At(opening.Centre);
            var along=(opening.B-opening.A).Normalized;
            var centre=opening.Centre;
            bool Free(CityPoint p)
            {
                var t=plan.City.Site.Terrain;
                if (t!=null && (t.IsWater(p.X,p.Y) || t.IsSteep(p.X,p.Y))) return false;
                foreach(var b in obstacles)
                {
                    var q=p-b.Centre;
                    if(Math.Abs(CityPoint.Dot(q,b.Axis))<b.Width*.5+.43 &&
                       Math.Abs(CityPoint.Dot(q,b.Axis.Perp))<b.Depth*.5+.43) return false;
                }
                return true;
            }

            const int rows=19,cols=9;
            var nodes=new PointNode[rows,cols];
            foreach(var lot in plan.Layout.Lots)
                foreach(var b in lot.Buildings)
                    if(CityPoint.Distance(b.Centre,centre)<15+b.Width+b.Depth) obstacles.Add(b);
            graph=FlatPlanetPathfinder.ReplacePointGraph(engine,null,g=>
            {
                g.name="ORBIS · open rampart";
                g.optimizeForSparseGraph=true;
                g.nodes=new PointNode[256];
                for(int z=0;z<rows;z++)
                for(int x=0;x<cols;x++)
                {
                    double s=9.5-z;
                    if(Math.Abs(s)<2.3 && Math.Abs(x-4)>opening.Length*.5-.41) continue;
                    var p=centre+along*(x-4)+opening.Outside*s;
                    if(!Free(p)) continue;
                    var node=nodes[z,x]=g.AddNode((Int3)At(p));
                    for(int j=0;j<4;j++)
                    {
                        int a=x+(j==0?-1:j-2),b=z-(j==0?0:1);
                        if(a<0 || b<0 || a>=cols || nodes[b,a]==null) continue;
                        var q=centre+along*(a-4)+opening.Outside*(9.5-b);
                        if(blocked(p,q) || !Free((p+q)*.5)) continue;
                        GraphNode.Connect(node,nodes[b,a],(uint)(a!=x && b!=z?1414:1000));
                    }
                }
            });
            obstacles.Clear();

            PointNode End(int start,int sign)
            {
                for(int dz=0;dz<6;dz++)
                for(int k=0;k<cols;k++)
                {
                    int x=4+(k%2==0?k/2:-(k+1)/2);
                    var p=nodes[start+sign*dz,x];
                    if(p!=null) return p;
                }
                return null;
            }
            var from=End(0,1); var to=End(rows-1,-1);
            if(from==null || to==null || from.Area!=to.Area) return;
            var request=ABPath.Construct((Vector3)from.position,(Vector3)to.position,result=>
            {
                Pending=false;
                if(disposed || result.error || result.path.Count<2 || result.path[0]!=from ||
                    result.path[result.path.Count-1]!=to) return;
                Path=new Vector3[result.path.Count];
                for(int i=0;i<Path.Length;i++)
                {
                    Path[i]=(Vector3)result.path[i].position;
                    if(i==0)continue;
                    float segment=Vector3.Distance(Path[i-1],Path[i]);
                    float before=Vector3.Dot(Path[i-1]-origin,outside);
                    float after=Vector3.Dot(Path[i]-origin,outside);
                    if(before>=0 && after<0) Threshold=Length+segment*before/(before-after);
                    Length+=segment;
                }
            });
            request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
            request.heuristic=Heuristic.Euclidean;
            request.heuristicScale=.95f;
            Pending=true;
            AstarPath.StartPath(request);
        }
        readonly System.Collections.Generic.List<CityBuilding> obstacles=new();
        static Vector3 At(CityPoint p)=>new Vector3((float)p.X,0,(float)p.Y);

        // A climber is already at the wall when it gives way. Join the
        // surveyed approach at its first exterior crossing instead of sending
        // him back to the far end of the incoming column.
        internal float OutsideDistance(float clearance)
        {
            float distance=0;
            for(int i=1;i<Path.Length;i++)
            {
                float a=Vector3.Dot(Path[i-1]-origin,outside);
                float b=Vector3.Dot(Path[i]-origin,outside);
                float length=Vector3.Distance(Path[i-1],Path[i]);
                if(b<=clearance)return distance+length*Mathf.InverseLerp(a,b,clearance);
                distance+=length;
            }
            return 0;
        }

        public Vector3 Position(float metres,out Vector3 direction,out float side)
        {
            direction=-outside;
            Vector3 p=Path[0];
            for(int i=1;i<Path.Length;i++)
            {
                var d=Path[i]-p;
                float l=d.magnitude;
                direction=d.normalized;
                if(metres<=l) { p+=direction*Mathf.Max(metres,0);break; }
                metres-=l;
                p=Path[i];
            }
            side=Vector3.Dot(p-origin,outside);
            return p;
        }
        public void Dispose()
        {
            disposed=true;
            if(graph!=null) FlatPlanetPathfinder.ReleasePointGraph(engine,graph);
        }
    }
}
