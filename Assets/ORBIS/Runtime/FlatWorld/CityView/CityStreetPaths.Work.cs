using System;
using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaths
    {
        // A local display of one paid work trip. The physical resource, cargo,
        // start date and delivery date continue to belong to the campaign.
        internal sealed class WorkRoute
        {
            internal Vector2[] Points;
            internal float[] Ends;
            internal Vector2 Resource, Stance, Dock;
            internal float Length => Ends==null ? 0 : Ends[Ends.Length-1];
            internal bool Complete;
            internal Vector2 Sample(float t,out Vector2 facing)
            {
                float distance=Mathf.Clamp01(t)*Length;
                int i=Array.BinarySearch(Ends,distance);
                i=Mathf.Clamp(i<0?~i:i,1,Ends.Length-1);
                facing=Points[i]-Points[i-1];
                return Vector2.LerpUnclamped(Points[i-1],Points[i],
                    (distance-Ends[i-1])/Mathf.Max(.0001f,Ends[i]-Ends[i-1]));
            }
            internal void Finish(List<Vector2> path)
            {
                Points=path.ToArray();
                Ends=new float[Points.Length];
                for(int i=1;i<Points.Length;i++)
                    Ends[i]=Ends[i-1]+Vector2.Distance(Points[i],Points[i-1]);
                Complete=true;
            }
        }

        static CityPoint Local(Vector2 p)=>new CityPoint(p.x,p.y);
        // Reuse the current navigation window. No temporary graph per worker,
        // no blocking A* call and no edge cutting through a frontage.
        internal bool WorkTo(CityStreetAccess map, WorkRoute leg,Vector2 home,int lane,
            Func<CityPoint,CityPoint,bool> closed,bool field=false)
        {
            if(disposed || !engine || engine!=AstarPath.active || graph==null || points.Count<2)return false;
            bool Open(Vector2 a,Vector2 b)
            {
                var x=Local(a); var y=Local(b);
                return !map.Parcels.Blocked(x,y,.26) && !closed(x,y);
            }
            PointNode Near(Vector2 end,PointNode area,float radius)
            {
                PointNode best=null;
                float ds=radius*radius;
                foreach(var node in points)
                {
                    var at=Point(node);
                    var d=(at-end).sqrMagnitude;
                    if(d>=ds || !node.Walkable || area!=null && area.Area!=node.Area || !Open(at,end))continue;
                    best=node; ds=d;
                }
                return best;
            }
            // Connect the work face to an actual graph node, then to the closest
            // usable loading bay on this connected component of the street graph.
            var goal=Near(leg.Stance,null,field?145:era>=4?14:34);
            if(goal==null)return false;
            PointNode start=null;
            double best=double.PositiveInfinity;
            if(field)
            {
                start=Near(home,goal,40);
                if(start!=null){leg.Dock=home;best=-1;}
            }
            if(start==null)foreach(var bay in map.Bays)
            {
                var door=XZ(bay.Kerb);
                double score=bay.Preference+.2*Vector2.Distance(door,home)+.07*Vector2.Distance(door,leg.Stance);
                if(score>=best)continue;
                var entry=Near(door,goal,era>=4?14:25);
                if(entry==null)continue;
                // Modern carriers remain on the pavement at the depot.
                var dock=era>=4?Point(entry):door;
                if(era<4)
                {
                    var direction=XZ(bay.Street.B-bay.Street.A).normalized;
                    var apron=dock+direction*((lane%4-1.5f)*.82f)+
                        new Vector2(direction.y,-direction.x)*((lane/4==0?-1f:1f)*.63f);
                    if(Open(apron,Point(entry)))dock=apron;
                }
                best=score; leg.Dock=dock; start=entry;
            }
            if(start==null)
            {
                start=Near(home,goal,40);
                if(start==null)
                {
                    float ds=60*60;
                    foreach(var candidate in points)
                    {
                        var at=Point(candidate);
                        float d=(at-home).sqrMagnitude;
                        if(d>=ds || candidate.Area!=goal.Area || !Open(at,at))continue;
                        ds=d; start=candidate;
                    }
                }
                if(start==null)return false;
                leg.Dock=Point(start);
            }

            void Resolve(List<GraphNode> nodes)
            {
                if(disposed)return;
                var ordered=new List<Vector2>(nodes.Count+2){leg.Dock};
                foreach(var node in nodes)
                {
                    var last=ordered[ordered.Count-1];
                    var next=Point(node);
                    if((last-next).sqrMagnitude<.0001f)continue;
                    if(!Open(last,next)) {leg.Complete=true;return;}
                    ordered.Add(next);
                }
                if((ordered[ordered.Count-1]-leg.Stance).sqrMagnitude>.0001f)ordered.Add(leg.Stance);
                leg.Finish(ordered);
            }
            if(start==goal)
            {
                Resolve(new List<GraphNode>{start});
                return leg.Length>0;
            }
            var request=ABPath.Construct((Vector3)start.position,(Vector3)goal.position,p=>
            {
                if(disposed)return;
                if(p.error || p.path.Count<2 || p.path[0]!=start || p.path[p.path.Count-1]!=goal)
                { leg.Complete=true;return; }
                Resolve(p.path);
            });
            request.nnConstraint.graphMask=GraphMask.FromGraph(graph);
            request.heuristic=Heuristic.Euclidean;
            request.heuristicScale=.95f;
            AstarPath.StartPath(request);
            return true;
        }
    }
}
