using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // x = real vehicle half-width. y,z = zebra centres in metres from A/B.
        // w = 0 unmarked, 1 neighbourhood street, 2 primary, 3 lane threshold.
        // +.25 on bridge decks. 0 < w < .5 is the pavement strip below.
        // Negative W stays exclusively reserved for the wire thickness pass.
        List<Vector4> markings;
        internal readonly List<(CityPoint a, CityPoint b)> Crossings = new();

        void FillMarkings()
        {
            if (markings == null) return;
            while (markings.Count < vertices.Count) markings.Add(default);
        }

        // A funded approach can meet any point along a block. Split its
        // *painted* arms at that station without changing the saved road
        // graph or adding a round cap, median or raised kerb through the T.
        void PaveStreet(CityStreetGraph g,Road r,List<Road> touching,List<Road> nearby,int era,Color32 soil)
        {
            if(r.Join)JoinedSpans++;
            // A modern sidewalk also has to cross inherited stone alleys.
            // Survey the real clipped kerbs before admitting a walk link.
            if(era>=5 && r.Kind==StreetClass.Lane && !r.Join && !r.Bridge)
            {
                int first=Footways.Count,start=vertices.Count;
                Street(r,touching,era,nearby);
                LaneMouth(g,r,nearby,first,start);
                return;
            }
            if(era<5 || r.Finish<Surface.Asphalt || r.Kind==StreetClass.Lane)
            {
                Street(r,touching,era,nearby);
                return;
            }
            List<double> cuts=null;
            if(!r.Join && !r.Motorway && !r.Bridge)
            {
                foreach(var arm in touching)
                {
                    if(!arm.Join)continue;
                    if(arm.StartMouth)Meet(arm.A,arm.U);
                    if(arm.EndMouth)Meet(arm.B,arm.U);
                }
            }
            if(cuts==null)
            {
                Arm(g,r,touching,nearby,era);
                return;
            }
            cuts.Sort();
            double previous=0;
            for(int i=0;i<=cuts.Count;i++)
            {
                double end=i<cuts.Count?cuts[i]:r.Length;
                if(end-previous<.025)continue;
                var piece=new Road(r.Id,r.A+r.U*previous,r.A+r.U*end,r.Kind,r.Half,false,
                    g.Edges[r.Id].Era,era,soil,false,g)
                {
                    OpenStart=previous>0,OpenEnd=i<cuts.Count,
                    StartMouth=previous>0 || r.StartMouth,EndMouth=i<cuts.Count || r.EndMouth
                };
                Arm(g,piece,touching,nearby,era);
                previous=end;
            }

            void Meet(CityPoint p,CityPoint axis)
            {
                if(Math.Abs(CityPoint.Dot(r.U,axis))>.96 ||
                    CityGeometry.SegmentDistance(p,r.A,r.B,out double t)>.04)return;
                double at=t*r.Length;
                if(at<=.04)r.StartMouth=true;
                else if(at>=r.Length-.04)r.EndMouth=true;
                else (cuts??=new()).Add(at);
            }
        }

        void Arm(CityStreetGraph g,Road road,List<Road> touching,List<Road> nearby,int era)
        {
            int first=Footways.Count,start=vertices.Count;
            Street(road,touching,era,nearby);
            if(road.Join)
            {
                if(road.ChainLength>8 && road.Curve!=null)
                    SurveyCurve(road,nearby,first,start);
            }
            else SurveyMarkings(g,road,nearby,first,start);
        }

        void LaneMouth(CityStreetGraph graph,Road r,List<Road> nearby,int first,int start)
        {
            if(r.Length<10 || r.Half-r.Walk<1)return;
            bool MeetsStreet(int node)
            {
                if(graph.Degree(node)<3)return false;
                bool found=false;
                foreach(int id in graph.Nodes[node].Edges)
                {
                    var e=graph.Edges[id];
                    if(!e.Alive || e.Id==r.Id)continue;
                    if(e.Class>=StreetClass.Expressway || e.Bridge)return false;
                    if(e.Class>StreetClass.Lane)found=true;
                }
                return found;
            }
            var edge=graph.Edges[r.Id];
            float a=MeetsStreet(edge.A)?Crossing(r,nearby,first,false,0,false):0;
            float b=MeetsStreet(edge.B)?Crossing(r,nearby,first,true,a,false):0;
            if(a==0 && b==0)return;
            if(r.Finish<Surface.Asphalt)
            {
                // Convert the longitudinal station of just this marked arm.
                // Unmarked historic lanes keep their world-aligned paving.
                float offset=(float)CityPoint.Dot(r.Mid,r.U);
                for(int i=start;i<vertices.Count;i++)
                {
                    if(data[i].x!=(int)r.Finish && data[i].x!=(int)Surface.Plain)continue;
                    uv[i]=new Vector2(uv[i].x-offset,uv[i].y);
                    data[i]=new Vector2(data[i].x,(float)(r.Length*.5));
                }
            }
            Paint(r,start,a,b);
        }

        void SurveyMarkings(CityStreetGraph graph, Road r, List<Road> nearby, int sidewalkStart, int vertexStart)
        {
            var edge = graph.Edges[r.Id];
            bool start=r.Start.Through && !r.StartMouth;
            bool end=r.End.Through && !r.EndMouth;
            if (edge.Class == StreetClass.Lane || r.Finish < Surface.Asphalt ||
                r.Length<4 && !start && !end) return;
            float a=start && graph.Degree(edge.A)==2?-1:0,b=end && graph.Degree(edge.B)==2?-1:0;
            if(start || end)AssignPitch(graph,edge,r);
            if (!r.Bridge && !r.Motorway && r.Length >= 10)
            {
                bool throughA=!r.OpenStart && graph.Degree(edge.A)==2;
                bool throughB=!r.OpenEnd && graph.Degree(edge.B)==2;
                if (r.StartMouth || graph.Degree(edge.A) >= 3)
                    a = Crossing(r, nearby, sidewalkStart, false, 0, r.StartMouth && throughB);
                if (r.EndMouth || graph.Degree(edge.B) >= 3)
                    b = Crossing(r, nearby, sidewalkStart, true, a, r.EndMouth && throughA);
                // A primary street often has a short link between the last
                // curve sample and the side road. Retain existing crossings
                // first, then retry with the two buried end caps discounted.
                if(a<=0 && b<=0 && !r.OpenStart && !r.OpenEnd &&
                    r.Kind is StreetClass.Arterial or StreetClass.Trunk)
                {
                    if(a==0 && !r.StartMouth && graph.Degree(edge.A)>=3)
                        a=Crossing(r,nearby,sidewalkStart,false,0,false,true);
                    if(b==0 && !r.EndMouth && graph.Degree(edge.B)>=3)
                        b=Crossing(r,nearby,sidewalkStart,true,a,false,true);
                }
            }
            SignalMouth(graph,edge,r,nearby,a,b,false,vertexStart);
            SignalMouth(graph,edge,r,nearby,b,a,true,vertexStart);
            if(a==0 && start)a=SideOpening(graph,r,edge.A,false);
            if(b==0 && end)b=SideOpening(graph,r,edge.B,true);
            Paint(r,vertexStart,a,b);
        }

        // At a crossing, the yellow blister tiles touch the same footway that
        // A* uses. W holds the surveyed sidewalk width in 10 m units, X the
        // longitudinal origin of the road. No extra mesh or texture stream.
        static Vector4 WalkGuide(Road r,float a,float b) => r.Guide ?
            new Vector4((float)(r.ChainLength*.5),a,b,(float)Math.Min(.49,r.Walk*.1)) : default;

        void Paint(Road r,int vertexStart,float a,float b)
        {
            markings ??= PaintStream();
            var paint = new Vector4((float)(r.Half-r.Walk), a, b, r.Kind==StreetClass.Lane ? 3 : r.Kind == StreetClass.Street ? 1 : 2);
            var guide = WalkGuide(r,a,b);
            while (markings.Count < vertexStart) markings.Add(default);
            for(int i=vertexStart;i<vertices.Count;i++)
            {
                bool marked=data[i].x==(int)r.Finish || data[i].x==(int)Surface.Plain;
                var ink=marked?paint:data[i].x==(int)Surface.Concrete?guide:default;
                if(marked && r.Pitch.Scale>0)ink.w+=StripePitch(r,i);
                markings.Add(ink);
            }
        }

        // Search out from the junction until the entire stripe is beyond the
        // turning radius of every other arm. Use the final, trimmed sidewalks
        // so A* never gets a crossing between two kerbs that no longer exist.
        float Crossing(Road r, List<Road> nearby, int first, bool fromB, double other, bool through,bool compact=false)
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
                    if(compact && !road.Bridge && !road.Join && road.Kind==r.Kind)
                    {
                        double dot=CityPoint.Dot(r.U,road.U);
                        if(dot>.96 && (r.A.Equals(road.B) || r.B.Equals(road.A)) ||
                           dot<-.96 && (r.A.Equals(road.A) || r.B.Equals(road.B)))continue;
                    }
                    // The next segment of the same through street is not
                    // another incoming lane. Require the true pair of clipped
                    // sidewalks below even across a very gentle bend.
                    if(through && !road.Join && !road.Bridge && road.Kind==r.Kind &&
                        Math.Abs(CityPoint.Dot(road.U,r.U))>.91)
                    {
                        var end=fromB?r.A:r.B;
                        if(CityPoint.Distance(end,road.A)<.001 || CityPoint.Distance(end,road.B)<.001)continue;
                    }
                    if (BlocksStripe(road,left,right)) { clear = false; break; }
                }
                if (!clear) continue;
                int i = TrackAt(left, first), j = TrackAt(right, first);
                if (i < 0 || j < 0 || i == j) continue;
                if(compact)
                {
                    var wing=forward*1.55;
                    if(TrackAt(left-wing,first)<0 || TrackAt(left+wing,first)<0 ||
                       TrackAt(right-wing,first)<0 || TrackAt(right+wing,first)<0)continue;
                }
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
