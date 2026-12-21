using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // One surveyed polyline is shared by everyone walking this street. Only these
    // fixed ground samples need reprojecting when the camera's terrain chart changes.
    internal sealed class TownCrowdRoute
    {
        struct Node
        {
            internal Vector2 Local;
            internal Vector2 Across, Heading;
            internal PlanetLocation Location;
            internal float Distance, Room, Limit;
            internal Vector3 Ground;
            internal Quaternion Frame;
            internal bool Placed, Interior, Marked;
        }

        internal const float FootwayTaper = .55f, LaneWidth = .275f;
        const float HeadingBlend = .88f;
        internal bool HasPassingRoom { get; }
        readonly Node[] nodes;
        internal readonly TownDistrict District;
        internal readonly float Width, VisualHalfWidth, Length;
        internal readonly bool ModernSidewalk;
        readonly List<(float start, float end)> crossings;

        // Measure errands by available pavement. Several evenly spaced stops
        // would otherwise collapse to the same kerb when they fall on a zebra.
        internal float PavementLength { get; }
        internal float PavementPosition(float distance)
        {
            if (crossings!=null)
                foreach (var c in crossings)
                {
                    if (distance<c.start) break;
                    distance+=c.end-c.start;
                }
            return distance;
        }

        // End a scheduled errand on the raised pavement. Move the two stops
        // away from each other, keeping even a short through-route walkable.
        internal float PavementStop(float distance, bool outbound)
        {
            if (crossings != null)
                foreach (var c in crossings)
                    if (distance>c.start && distance<c.end) return outbound ? c.end : c.start;
            return distance;
        }

        // Working or turning immediately off a zebra can occupy the same
        // taper as a red-light queue. Reserve a turn on the dry side without
        // snapping neighbouring destinations to the same point. Keep the
        // central half of a very short island usable in both directions.
        internal float Doorstep(float distance,float turn)
        {
            if(crossings==null)return distance;
            float left=0,right=Length;
            foreach(var stripe in crossings)
            {
                if(stripe.start>=distance){right=stripe.start;break;}
                left=stripe.end;
            }
            float room=Mathf.Min(turn,(right-left)*.25f);
            if(left>0 && distance-left<2*room)return left+room+(distance-left)*.5f;
            if(right<Length && right-distance<2*room)return right-room-(right-distance)*.5f;
            return distance;
        }

        // A scheduled pair must meet on the same pavement. Keep both
        // approaches within a shared clear span instead of synchronising two
        // people on opposite sides of a traffic light.
        internal float MeetingReach(float centre)
        {
            float reach=Mathf.Min(5.6f,Mathf.Min(centre,Length-centre)-.40f);
            if(crossings!=null)
                foreach(var c in crossings)
                    reach=Mathf.Min(reach,Mathf.Max(c.start-centre,centre-c.end)-.08f);
            return Mathf.Max(.56f,reach);
        }

        // Find enough level footway for two stationary people. Spread
        // rendezvous along the route, keeping both feet clear of a crossing.
        internal bool ConversationSpot(out float centre)
        {
            float best=float.MaxValue;
            centre=0;
            for (int i=1;i<nodes.Length;i++)
            {
                float lo=nodes[i-1].Distance, hi=nodes[i].Distance;
                if (hi-lo<2.25f) continue;
                float candidate=Mathf.Clamp(Length*.5f,lo+1.05f,hi-1.05f);
                if(candidate<1.85f || Length-candidate<1.85f) continue;
                float error=Mathf.Abs(candidate-Length*.5f);
                if(error>=best) continue;
                bool road=false;
                if(crossings!=null)
                    foreach(var band in crossings)
                        if(candidate>band.start-.95f && candidate<band.end+.95f){ road=true;break; }
                if(road) continue;
                centre=candidate;
                best=error;
            }
            return best<float.MaxValue;
        }

        // Clip a short look-ahead to the next marked crossing. A walker
        // about to turn across a road still faces along the pavement.
        internal bool CrossingAhead(float travel,float goal,float lane,out Vector2 entry,out Vector2 exit,
            bool toFarKerb=false)
        {
            if(crossings!=null)
                foreach(var c in crossings)
                {
                    float from=Mathf.Max(c.start,Mathf.Min(travel,goal));
                    float to=Mathf.Min(c.end,Mathf.Max(travel,goal));
                    if(to<=from)continue;
                    // Only the detection distance is short. A driver must
                    // keep the entire remaining crossing clear, even on a
                    // wide boulevard where the walker starts in the far lane.
                    if(toFarKerb)
                    {
                        if(goal<travel)from=c.start;
                        else to=c.end;
                    }
                    SampleLocal(from,lane,out entry,out _,out _);
                    SampleLocal(to,lane,out exit,out _,out _);
                    return true;
                }
            entry=exit=default;
            return false;
        }

        internal float SurfaceHeight(float distance)
        {
            if (!ModernSidewalk) return .061f;
            if (crossings != null)
                foreach (var c in crossings)
                {
                    float d=Mathf.Min(distance-c.start,c.end-distance);
                    if (d>0) return Mathf.Lerp(.104f,.059f,Mathf.InverseLerp(.18f,.47f,d));
                }
            return .104f;
        }

        internal TownCrowdRoute(TownStreet street, TownSite site, float visualWidthMul = 1f, bool modernSidewalk = false)
            : this(street.Points, street.Use, street.HalfWidth, street.HalfWidth * Mathf.Max(1f, visualWidthMul), site, modernSidewalk)
        {
        }

        internal TownCrowdRoute(Vector2[] points, TownDistrict district, float logicalHalfWidth, float visualHalfWidth,
            TownSite site, bool modernSidewalk, bool[] painted = null, (float room,float limit)[] passingRoom = null, bool[] interior = null)
        {
            HasPassingRoom = passingRoom!=null;
            District = district;
            Width = logicalHalfWidth;
            VisualHalfWidth = Mathf.Max(logicalHalfWidth, visualHalfWidth);
            ModernSidewalk = modernSidewalk;
            var result = new List<Node>();
            result.Add(new Node { Local = points[0], Location = site?.Offset(points[0]) ?? default });
            float distance = 0, roadLength = 0;
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1], b = points[i];
                float span = Vector2.Distance(a, b);
                if (span < .001f) continue;
                // The street renderer samples local metres directly. Only the terrain
                // renderer needs dense geographic samples to follow the ground.
                int pieces = site == null ? 1 : Mathf.CeilToInt(span / 2.6f);
                for (int j = 1; j <= pieces; j++)
                {
                    float t = j / (float)pieces;
                    var local = Vector2.LerpUnclamped(a, b, t);
                    result.Add(new Node { Local = local, Distance = distance + t * span,
                        Room = passingRoom?[i].room ?? 0f, Limit = passingRoom?[i].limit ?? 0f,
                        Interior = interior?[i] == true, Marked = painted?[i] == true,
                        Location = site?.Offset(local) ?? default });
                }
                if (painted != null && painted[i])
                {
                    crossings ??= new List<(float,float)>();
                    crossings.Add((distance,distance+span));
                    roadLength+=span;
                }
                distance += span;
            }
            Length = distance;
            PavementLength=distance-roadLength;
            nodes = result.ToArray();
            for (int i = 0; i < nodes.Length && nodes.Length > 1; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(nodes.Length - 1, i + 1);
                Vector2 approach = (nodes[i == 0 ? b : i].Local - nodes[a].Local).normalized;
                Vector2 leave = (nodes[b].Local - nodes[i == b ? a : i].Local).normalized;
                var heading = (approach + leave).normalized;
                if (heading.sqrMagnitude < .01f) heading = leave;
                nodes[i].Heading = heading;
                nodes[i].Across = new Vector2(heading.y, -heading.x) / Mathf.Max(.72f, Vector2.Dot(heading, approach));
            }
        }

        // Read only the local survey. A detached walk never owns graph nodes.
        internal int StopCount => nodes.Length;
        internal (Vector2 at,float room,float limit,bool marked,bool interior) Stop(int i)
        {
            ref var n=ref nodes[i];
            return (n.Local,n.Room,n.Limit,n.Marked,n.Interior);
        }

        internal bool SameWalk(TownCrowdRoute other)
        {
            // The A* point index (and its default errand district) can be
            // renumbered by a new alley elsewhere. A matching physical trip
            // keeps its existing trade and appointment.
            if (Length!=other.Length || nodes.Length!=other.nodes.Length ||
                Width!=other.Width || VisualHalfWidth!=other.VisualHalfWidth) return false;
            for(int i=0;i<nodes.Length;i++)
                if(!Stop(i).Equals(other.Stop(i)))return false;
            return true;
        }

        internal void Project(FlatScrollNavigator nav)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                ref var node = ref nodes[i];
                node.Placed = nav.TryTownSurface(node.Location, out node.Ground, out node.Frame);
            }
        }

        // Use the tangent of the actual offset lane. Interpolating the two
        // corner bisectors across a whole block can make a straight walk look
        // like a 45-degree sidestep. Only turn within one stride of a corner.
        static Vector2 LaneHeading(in Node a, in Node b, float distance, float lane, float t)
        {
            Vector2 edge=b.Local-a.Local;
            Vector2 leg=edge+(b.Across-a.Across)*lane;
            // A short inside mitre can shrink to zero. Never reverse the
            // travel direction for this visual correction.
            Vector2 axis=Vector2.Dot(edge,leg)>0 && leg.sqrMagnitude>1e-8f ? leg.normalized : edge.normalized;
            return CornerHeading(in a,in b,distance,t,axis);
        }

        static Vector2 CornerHeading(in Node a, in Node b, float distance, float t, Vector2 axis)
        {
            float near=Mathf.Min(distance-a.Distance,b.Distance-distance);
            float span=Mathf.Min(HeadingBlend,(b.Distance-a.Distance)*.5f);
            if(near>=span)return axis;
            return Vector2.LerpUnclamped(t<.5f ? a.Heading : b.Heading,axis,Mathf.Clamp01(near/span)).normalized;
        }

        internal void SampleLocal(float distance, float lane, out Vector2 position, out Vector2 forward, out Vector2 acrossDir)
        {
            int lo = 0, hi = nodes.Length - 1;
            while (hi > lo + 1)
            {
                int mid = (lo + hi) / 2;
                if (nodes[mid].Distance < distance) lo = mid;
                else hi = mid;
            }
            ref var a = ref nodes[lo];
            ref var b = ref nodes[hi];
            float t = Mathf.InverseLerp(a.Distance, b.Distance, distance);
            position = Vector2.LerpUnclamped(a.Local, b.Local, t);
            if (HasPassingRoom)
            {
                var axis = (b.Local-a.Local).normalized;
                // A* may split one long convex pavement into several legs.
                // Keep the lane at those interior samples, taper at the real edges.
                while (lo>0 && nodes[lo].Interior) lo--;
                while (hi+1<nodes.Length && nodes[hi].Interior) hi++;
                float depth=Mathf.Max(0,Mathf.Min(distance-nodes[lo].Distance,nodes[hi].Distance-distance));
                float room=Mathf.Min(b.Limit,b.Room*depth/FootwayTaper);
                position += new Vector2(axis.y,-axis.x)*(room*lane);
                forward=CornerHeading(in a,in b,distance,t,axis);
                acrossDir=new Vector2(forward.y,-forward.x);
            }
            else
            {
                forward=LaneHeading(in a,in b,distance,lane,t);
                acrossDir=Vector2.LerpUnclamped(a.Across,b.Across,t);
                position+=acrossDir*lane;
            }
        }

        internal bool Sample(float distance, float lane, float scale, out Vector2 position, out Vector2 forward,
            out Vector3 ground, out Quaternion frame)
        {
            int lo = 0, hi = nodes.Length - 1;
            while (hi > lo + 1)
            {
                int mid = (lo + hi) / 2;
                if (nodes[mid].Distance < distance) lo = mid;
                else hi = mid;
            }
            ref var a = ref nodes[lo];
            ref var b = ref nodes[hi];
            float t = Mathf.InverseLerp(a.Distance, b.Distance, distance);
            forward = LaneHeading(in a,in b,distance,lane,t);
            Vector2 across = Vector2.LerpUnclamped(a.Across, b.Across, t) * lane;
            position = Vector2.LerpUnclamped(a.Local, b.Local, t) + across;
            frame = Quaternion.LerpUnclamped(a.Frame, b.Frame, t);
            ground = Vector3.LerpUnclamped(a.Ground, b.Ground, t) + frame * (new Vector3(across.x, .025f, across.y) * scale);
            return a.Placed && b.Placed;
        }
    }
}
