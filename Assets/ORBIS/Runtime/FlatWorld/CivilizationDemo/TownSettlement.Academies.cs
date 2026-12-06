using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal readonly struct TownAcademyParcel
    {
        internal readonly Vector2 Center, Facing, Door, Street;
        internal readonly Rect Footprint;
        internal TownAcademyParcel(Vector2 center, Vector2 facing, Vector2 street)
        {
            Center = center; Facing = facing; Street = street;
            var size = facing.x == 0 ? new Vector2(4.55f,3.55f) : new Vector2(3.55f,4.55f);
            Footprint = new Rect(center-size*.5f, size);
            Door = center + facing * 2.02f;
        }
        internal float Yaw => Mathf.Atan2(-Facing.x, -Facing.y) * Mathf.Rad2Deg;
    }

    internal sealed partial class TownSettlement
    {
        static readonly Dictionary<(byte,bool),TownAcademyParcel[]> educationPlans = new();
        internal TownAcademyParcel[] AcademyParcels
        {
            get
            {
                if (Village) return Array.Empty<TownAcademyParcel>();
                var key = (LayoutPlan, LayoutPlan == 0 && establishedLayout);
                if (!educationPlans.TryGetValue(key, out var parcels)) educationPlans[key] = parcels = PlanEducation();
                return parcels;
            }
        }

        internal int AcademyParcelIndex(long academyId)
        {
            var world = Site?.City?.World;
            if (Village || world?.AW3?.Schools == null || academyId <= 0) return -1;
            int preceding = 0;
            bool exists = false;
            foreach (var academy in world.AW3.Schools.Academies)
            {
                if (academy == null || academy.CityId != Site.Key || academy.FoundedMonth > world.Month) continue;
                if (academy.AcademyId < academyId) preceding++;
                if (academy.AcademyId == academyId) exists = true;
            }
            return exists && preceding < AcademyParcels.Length ? preceding : -1;
        }

        internal int ArrivalGate(Vector2 toward)
        {
            int best = 0;
            float bestScore = float.NegativeInfinity;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                var gate = FortificationLayout.Sections[TownFortifications.GateSection(side)];
                float score = Vector2.Dot(toward, -gate.Inward) / Vector2.Dot(gate.Center, -gate.Inward);
                if (score > bestScore) { best = side; bestScore = score; }
            }
            return best;
        }

        static readonly Dictionary<(byte,bool,int,int),Vector2[]> academyApproaches = new();

        internal Vector2[] AcademyApproach(int side, int parcelIndex)
        {
            var key = (LayoutPlan, LayoutPlan == 0 && establishedLayout, side, parcelIndex);
            if (academyApproaches.TryGetValue(key, out var found)) return found;
            var gate = FortificationLayout.Sections[TownFortifications.GateSection(side)].Center;
            if (parcelIndex < 0) return academyApproaches[key] = new[] { gate };
            var parcel = AcademyParcels[parcelIndex];
            var nodes = new List<Vector2>();
            var paths = new List<List<int>>();
            var edges = new List<(Vector2 a,Vector2 b)>();
            int Node(Vector2 p)
            {
                for (int i = 0; i < nodes.Count; i++) if ((nodes[i] - p).sqrMagnitude < .00001f) return i;
                nodes.Add(p); paths.Add(new List<int>());
                return nodes.Count - 1;
            }
            int start = Node(gate), finish = Node(parcel.Street);
            foreach (var street in Streets)
            {
                if (street.Use == TownDistrict.CropSoil) continue;
                for (int i = 1; i < street.Points.Length; i++)
                {
                    Vector2 a = street.Points[i - 1], b = street.Points[i];
                    if ((b - a).sqrMagnitude < .00001f) continue;
                    Node(a); Node(b);
                    edges.Add((a,b));
                }
            }
            // Split the real street polylines at crossings, including T-junctions that land inside an edge.
            float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;
            for (int i = 0; i < edges.Count; i++)
            for (int j = 0; j < i; j++)
            {
                var e = edges[i]; var f = edges[j];
                var d = e.b - e.a; var h = f.b - f.a;
                float divisor = Cross(d,h);
                if (Mathf.Abs(divisor) < .0001f) continue;
                float t = Cross(f.a-e.a,h)/divisor, u = Cross(f.a-e.a,d)/divisor;
                if (t >= 0 && t <= 1 && u >= 0 && u <= 1) Node(e.a+t*d);
            }
            foreach (var edge in edges)
            {
                var delta = edge.b-edge.a;
                var ordered = new List<(float t,int node)>();
                for (int i = 0; i < nodes.Count; i++)
                {
                    float t = Mathf.Clamp01(Vector2.Dot(nodes[i]-edge.a,delta)/delta.sqrMagnitude);
                    if ((nodes[i]-edge.a-delta*t).sqrMagnitude < .00001f) ordered.Add((t,i));
                }
                ordered.Sort((x,y)=>x.t.CompareTo(y.t));
                for (int i = 1; i < ordered.Count; i++)
                {
                    int a = ordered[i-1].node, b = ordered[i].node;
                    paths[a].Add(b); paths[b].Add(a);
                }
            }
            var open = new MinHeap<int>();
            var distance = new float[nodes.Count]; var previous = new int[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) distance[i] = float.PositiveInfinity;
            distance[start] = 0; previous[start] = -1; open.Push(0,start);
            while (open.Count > 0)
            {
                var next = open.Pop();
                int at = next.item;
                if (at == finish) break;
                if (next.key > distance[at]) continue;
                foreach (int to in paths[at])
                {
                    float length = distance[at] + Vector2.Distance(nodes[at],nodes[to]);
                    if (length >= distance[to]) continue;
                    distance[to] = length; previous[to] = at; open.Push(length,to);
                }
            }
            if (float.IsPositiveInfinity(distance[finish])) return academyApproaches[key] = Array.Empty<Vector2>();
            var route = new List<Vector2> { parcel.Door };
            for (int at = finish; at >= 0; at = previous[at]) route.Add(nodes[at]);
            route.Reverse();
            return academyApproaches[key] = route.ToArray();
        }

        // Zone the public frontage from the surveyed street layout, including legacy cities.
        // A parcel has an unobstructed entrance, buildable depth, and a permanent setback.
        TownAcademyParcel[] PlanEducation()
        {
            var occupied = new List<Rect>();
            foreach (var lot in Lots) occupied.Add(TownAstarNavigation.Footprint(lot));
            foreach (var bed in Beds) occupied.Add(new Rect(bed.Position-new Vector2(.64f,1.13f),new Vector2(1.28f,2.26f)));
            occupied.Add(new Rect(GranaryRack-new Vector2(.90f,.72f),new Vector2(1.80f,1.44f)));
            var candidates = new List<(float score,TownAcademyParcel parcel)>();
            var extent = EmpireCraft.Core.SettlementGround.PlotHalfExtents(false);
            bool Cuts(Rect rect, Vector2 a, Vector2 b) =>
                TownFortifications.Intersects(rect,a,b-a,Vector2.Min(a,b),Vector2.Max(a,b));
            foreach (var street in Streets)
            {
                if (street.Use != TownDistrict.MainStreet && street.Use != TownDistrict.Civic && street.Use != TownDistrict.Trade) continue;
                for (int edge=1; edge<street.Points.Length; edge++)
                {
                    Vector2 a=street.Points[edge-1], delta=street.Points[edge]-a;
                    int steps=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/.65f));
                    Vector2 normal=Mathf.Abs(delta.x)>=Mathf.Abs(delta.y) ? Vector2.up : Vector2.right;
                    for (int i=0;i<=steps;i++)
                    for (int hand=-1;hand<=1;hand+=2)
                    for (int depth=0;depth<4;depth++)
                    {
                        Vector2 frontage=a+delta*(i/(float)steps), facing=normal*hand;
                        var parcel=new TownAcademyParcel(frontage-facing*(2.18f+street.HalfWidth+depth*.70f),facing,frontage);
                        var box=parcel.Footprint;
                        if (box.xMin < -extent.East+1.25 || box.xMax > extent.East-1.25 ||
                            box.yMin < -extent.North+1.25 || box.yMax > extent.North-1.25) continue;
                        if (occupied.Exists(r=>r.Overlaps(box) || Cuts(r,parcel.Door,frontage))) continue;
                        bool clear=true;
                        foreach (var other in Streets)
                        {
                            var roadClearance=box;
                            var width=Vector2.one*other.HalfWidth;
                            roadClearance.min-=width; roadClearance.max+=width;
                            for (int j=1;j<other.Points.Length;j++)
                                if (Cuts(roadClearance,other.Points[j-1],other.Points[j])) { clear=false; break; }
                            if (!clear) break;
                        }
                        if (!clear) continue;
                        float score=(parcel.Center-Lots[HallLotIndex].Position).magnitude + depth*1.8f +
                            (street.Use==TownDistrict.Civic ? -3 : street.Use==TownDistrict.Trade ? 2 : 0);
                        candidates.Add((score,parcel));
                    }
                }
            }
            candidates.Sort((x,y)=>x.score.CompareTo(y.score));
            var selected=new List<TownAcademyParcel>(AW3SchoolRules.MaxAcademiesPerCity);
            foreach (var candidate in candidates)
            {
                var parcel=candidate.parcel;
                var setback=parcel.Footprint; setback.min-=Vector2.one*.42f; setback.max+=Vector2.one*.42f;
                if (selected.Exists(p=>setback.Overlaps(p.Footprint) || Cuts(setback,p.Door,p.Street) || Cuts(p.Footprint,parcel.Door,parcel.Street))) continue;
                selected.Add(parcel);
                if (selected.Count==AW3SchoolRules.MaxAcademiesPerCity) break;
            }
            return selected.ToArray();
        }
    }
}
