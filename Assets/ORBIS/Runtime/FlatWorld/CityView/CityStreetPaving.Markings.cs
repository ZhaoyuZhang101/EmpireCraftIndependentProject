using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // x = real vehicle half-width. y,z = zebra centres in metres from A/B.
        // w = painted median: 0 unmarked, 1 neighbourhood street, 2 primary.
        // CityStreetPaving.cginc reads this stream only on paved modern roads.
        List<Vector4> markings;
        internal readonly List<(CityPoint a, CityPoint b)> Crossings = new();

        void FillMarkings()
        {
            if (markings == null) return;
            while (markings.Count < vertices.Count) markings.Add(default);
        }

        void SurveyMarkings(CityStreetGraph graph, Road r, List<Road> nearby, int sidewalkStart, int vertexStart)
        {
            var edge = graph.Edges[r.Id];
            if (edge.Class == StreetClass.Lane || r.Length < 4 || r.Finish < Surface.Asphalt) return;
            double half = r.Half - r.Walk;
            // A degree-two seam is an uninterrupted line, not an intersection.
            float Seam(int id)
            {
                if (graph.Degree(id)!=2) return 0;
                foreach (var i in graph.Nodes[id].Edges)
                {
                    var other=graph.Edges[i];
                    if (!other.Alive || i==r.Id || other.Class!=edge.Class) continue;
                    var dir=(graph.P(other.A==id ? other.B : other.A)-graph.P(id)).Normalized;
                    if (CityPoint.Dot(dir,id==edge.A ? r.U : r.U * -1)<-.96) return -1;
                }
                return 0;
            }
            float a = Seam(edge.A), b = Seam(edge.B);
            if (!r.Bridge && !r.Motorway && r.Length >= 10)
            {
                if (graph.Degree(edge.A) >= 3) a = Crossing(r, nearby, sidewalkStart, false, 0);
                if (graph.Degree(edge.B) >= 3) b = Crossing(r, nearby, sidewalkStart, true, a);
            }
            markings ??= new List<Vector4>(vertices.Capacity);
            var paint = new Vector4((float)half, a, b, edge.Class == StreetClass.Street ? 1 : 2);
            while (markings.Count < vertexStart) markings.Add(default);
            for (int i=vertexStart; i<vertices.Count; i++)
                markings.Add(data[i].x == (int)r.Finish || data[i].x == (int)Surface.Plain ? paint : default);
        }

        // Search out from the junction until the entire stripe is beyond the
        // turning radius of every other arm. Use the final, trimmed sidewalks
        // so A* never gets a crossing between two kerbs that no longer exist.
        float Crossing(Road r, List<Road> nearby, int first, bool fromB, double other)
        {
            CityPoint origin = fromB ? r.B : r.A;
            CityPoint forward = fromB ? r.U * -1 : r.U;
            double limit = Math.Min(23, r.Length - (other > 0 ? other+15 : 4));
            var offset = r.L * (r.Half - .49*r.Walk);
            for (double d=4.5; d<=limit; d+=.5)
            {
                var centre = origin + forward*d;
                var left = centre + offset;
                var right = centre - offset;
                bool clear = true;
                foreach (var road in nearby)
                {
                    double gap = road.Half + 1.85;
                    if (CityGeometry.SegmentDistance(left,road.A,road.B,out _) < gap ||
                        CityGeometry.SegmentDistance(right,road.A,road.B,out _) < gap ||
                        CityGeometry.SegmentDistance(road.A,left,right,out _) < gap ||
                        CityGeometry.SegmentDistance(road.B,left,right,out _) < gap ||
                        CityGeometry.Intersect(left,right,road.A,road.B,out _,out _))
                    { clear = false; break; }
                }
                if (!clear) continue;
                int i = TrackAt(left, first), j = TrackAt(right, first);
                if (i < 0 || j < 0 || i == j) continue;
                Cut(i,left); Cut(j,right);
                Crossings.Add((left,right));
                return (float)d;
            }
            return 0;
        }

        int TrackAt(CityPoint p, int first)
        {
            for (int i=first; i<Footways.Count; i++)
            {
                var (a,b,_) = Footways[i];
                if (CityGeometry.SegmentDistance(p,a,b,out _) < .00001) return i;
            }
            return -1;
        }

        void Cut(int i, CityPoint p)
        {
            var (a,b,room) = Footways[i];
            if (CityPoint.Distance(a,p)<.00001 || CityPoint.Distance(b,p)<.00001) return;
            Footways[i]=(a,p,room);
            Footways.Add((p,b,room));
        }
    }
}
