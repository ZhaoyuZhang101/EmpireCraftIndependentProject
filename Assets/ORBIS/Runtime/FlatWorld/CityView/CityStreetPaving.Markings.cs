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
            else
            {
                road.RailA=RailStop(g,road,false);road.RailB=RailStop(g,road,true);
                SurveyMarkings(g,road,nearby,first,start);
                MarkRailBuffer(road,false,road.RailA);
                MarkRailBuffer(road,true,road.RailB);
            }
        }

        void LaneMouth(CityStreetGraph graph,Road r,List<Road> nearby,int first,int start)
        {
            if(r.Length<10 || r.Half-r.Walk<1)return;
            var edge=graph.Edges[r.Id];
            bool MeetsStreet(int node)
            {
                if(graph.Degree(node)<3)return false;
                bool found=false;
                StreetEdge other=null,spur=null;
                var along=(graph.P(node==edge.A?edge.B:edge.A)-graph.P(node)).Normalized;
                foreach(int id in graph.Nodes[node].Edges)
                {
                    var e=graph.Edges[id];
                    if(!e.Alive || e.Id==r.Id)continue;
                    if(e.Class>=StreetClass.Expressway || e.Bridge)return false;
                    if(e.Class>StreetClass.Lane)found=true;
                    var v=graph.P(e.A==node?e.B:e.A)-graph.P(node);
                    if(CityPoint.Dot(along,v.Normalized)<-.9)other=e;else spur=e;
                }
                if(found)return true;
                // A side approach from an avenue needs one threshold on
                // the longer through arm. Break equal lengths by edge id.
                if(other==null || spur==null || graph.Degree(node)!=3)return false;
                double length=(graph.PB(other)-graph.PA(other)).Length;
                bool longer=r.Length>length || r.Length==length && r.Id<other.Id;
                if(AvenueMouth(spur,false))return longer;

                // When the approach itself runs straight through this T,
                // the side lane cuts off the opposite kerb beyond the turn.
                // Cross on the continuation, clear of the avenue entrance.
                // Use the same tie-break if both ends open onto avenues.
                return AvenueMouth(other,true) && (longer || !AvenueMouth(edge,true));

                bool AvenueMouth(StreetEdge link,bool through)
                {
                    int mouth=link.A==node?link.B:link.A;
                    if((graph.P(node)-graph.P(mouth)).Length>120 || through && graph.Degree(mouth)!=3)return false;
                    int arms=0;
                    foreach(int id in graph.Nodes[mouth].Edges)
                    {
                        var avenue=graph.Edges[id];
                        if(!avenue.Alive || avenue.Bridge || avenue.Class<StreetClass.Arterial ||
                           avenue.Class>=StreetClass.Expressway)continue;
                        if(!through || ++arms==2)return true;
                    }
                    return false;
                }
            }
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
                    var item=ink[i];
                    if(item.Data.x!=(int)r.Finish && item.Data.x!=(int)Surface.Plain)continue;
                    item.UV.x-=offset;
                    item.Data.y=(float)(r.Length*.5);
                    ink[i]=item;
                }
            }
            Paint(r,start,a,b);
        }

        sealed class CrossingPlan
        {
            internal Road Road;
            internal Road[] Nearby;
            internal int First,Last,FootwayEnd,RankA,RankB;
            internal float A,B;
        }

        readonly struct Zebra
        {
            internal readonly CrossingPlan Plan;
            internal readonly CityPoint Left,Right;
            internal readonly int I,J;
            internal readonly bool FromB;
            internal readonly float Distance;
            internal Zebra(CrossingPlan plan,CityPoint left,CityPoint right,int i,int j,bool fromB,double distance)
            {
                Plan=plan;Left=left;Right=right;I=i;J=j;FromB=fromB;Distance=(float)distance;
            }
        }

        List<CrossingPlan> pending;
        List<Zebra> stripes;

        const double TrackTolerance=.00001;
        struct FootwayBlock
        {
            double minX,minY,maxX,maxY;
            internal FootwayBlock(CityPoint point)
            {
                minX=maxX=point.X;minY=maxY=point.Y;
            }
            internal void Include(CityPoint p)
            {
                if(p.X<minX)minX=p.X;
                if(p.X>maxX)maxX=p.X;
                if(p.Y<minY)minY=p.Y;
                if(p.Y>maxY)maxY=p.Y;
            }
            internal bool Contains(CityPoint p)=>
                p.X>=minX-2*TrackTolerance && p.X<=maxX+2*TrackTolerance &&
                p.Y>=minY-2*TrackTolerance && p.Y<=maxY+2*TrackTolerance;
        }

        sealed class CityWalkComponents
        {
            readonly int[] parent;
            internal CityWalkComponents(List<(CityPoint a,CityPoint b,float room)> walks,
                List<(CityPoint a,CityPoint b)> crossings)
            {
                parent=new int[walks.Count];
                var nodes=new Dictionary<Pathfinding.Int3,int>(walks.Count);
                for(int i=0;i<walks.Count;i++)
                {
                    parent[i]=i;
                    var (a,b,_)=walks[i];
                    // Adjacent pieces of one kerb share the exact endpoint
                    // we just welded. Reuse its component without hashing it.
                    if(i>0 && a.Equals(walks[i-1].b))Join(i,i-1);
                    else Weld(a,i);
                    Weld(b,i);
                }
                foreach(var (a,b) in crossings)
                    if(nodes.TryGetValue(Key(a),out int first) && nodes.TryGetValue(Key(b),out int last))
                        Join(first,last);
                static Pathfinding.Int3 Key(CityPoint p)=>(Pathfinding.Int3)V(p,0);
                void Weld(CityPoint p,int i)
                {
                    var key=Key(p);
                    if(nodes.TryGetValue(key,out int other))Join(i,other);
                    else nodes.Add(key,i);
                }
            }
            int Root(int i)
            {
                while(parent[i]!=i)i=parent[i]=parent[parent[i]];
                return i;
            }
            internal void Join(int i,int j)=>parent[Root(i)]=Root(j);
            internal bool Joined(int i,int j)=>Root(i)==Root(j);
        }

        void SurveyMarkings(CityStreetGraph graph, Road r, List<Road> nearby, int sidewalkStart, int vertexStart)
        {
            var edge = graph.Edges[r.Id];
            bool start=r.Start.Through && !r.StartMouth;
            bool end=r.End.Through && !r.EndMouth;
            if (edge.Class == StreetClass.Lane || r.Finish < Surface.Asphalt ||
                r.Length<4 && !start && !end) return;
            int degreeA=graph.Degree(edge.A),degreeB=graph.Degree(edge.B);
            float a=start && degreeA==2?-1:0,b=end && degreeB==2?-1:0;
            if(start || end)AssignPitch(graph,edge,r);
            bool mouthA=r.StartMouth || degreeA>=3;
            bool mouthB=r.EndMouth || degreeB>=3;
            bool Opening(int node)
            {
                var branch=Branch(graph,edge,node);
                return branch!=null && (branch.Class==StreetClass.Lane || graph.IsSlipArm(branch,node));
            }
            bool laneA=!r.StartMouth && mouthA && Opening(edge.A);
            bool laneB=!r.EndMouth && mouthB && Opening(edge.B);
            if(laneA)a=SideOpening(graph,r,edge.A,false);
            if(laneB)b=SideOpening(graph,r,edge.B,true);
            if(r.RailA>0)a=-1;
            if(r.RailB>0)b=-1;
            bool surveyA=mouthA && !laneA && r.RailA==0,surveyB=mouthB && !laneB && r.RailB==0;
            if (!r.Bridge && !r.Motorway && (surveyA || surveyB))
            {
                var plan=new CrossingPlan{Road=r,First=vertexStart,Last=vertices.Count,Nearby=nearby.ToArray(),
                    A=a,B=b,FootwayEnd=Footways.Count,
                    RankA=degreeA*8+(int)edge.Class,RankB=degreeB*8+(int)edge.Class};
                (pending??=new()).Add(plan);
                Paint(r,vertexStart,a,b);
                if(r.Length<10)return;
                bool throughA=!r.OpenStart && degreeA==2;
                bool throughB=!r.OpenEnd && degreeB==2;
                if(surveyA)a=Crossing(r,nearby,sidewalkStart,false,0,r.StartMouth && throughB,plan:plan);
                if(surveyB)b=Crossing(r,nearby,sidewalkStart,true,0,r.EndMouth && throughA,plan:plan);
                // A primary street often has a short link between the last
                // curve sample and the side road. Retain existing crossings
                // first, then retry with the two buried end caps discounted.
                if(a<=0 && b<=0 && !r.OpenStart && !r.OpenEnd &&
                    r.Kind is StreetClass.Arterial or StreetClass.Trunk)
                {
                    if(a==0 && !r.StartMouth && surveyA)
                        Crossing(r,nearby,sidewalkStart,false,0,false,true,plan);
                    if(b==0 && !r.EndMouth && surveyB)
                        Crossing(r,nearby,sidewalkStart,true,0,false,true,plan);
                }
                return;
            }
            if(a==0 && start)a=SideOpening(graph,r,edge.A,false);
            if(b==0 && end)b=SideOpening(graph,r,edge.B,true);
            Paint(r,vertexStart,a,b);
        }

        // Build the same endpoint welds as the A* point graph. Reserve
        // scarce stations for kerbs which do not yet have a walking route
        // to each other. Never create an invisible or unmarked walk link.
        void ResolveCrossings(CityStreetGraph g,CityLayout layout,CityParcelIndex parcels)
        {
            if(pending==null)return;
            if(stripes!=null)
            {
                var links=new CityWalkComponents(Footways,Crossings);
                const int blockSize=16;
                FootwayBlock[] blocks=null;
                int indexed=0;
                var survey=new CityCrossingSurvey(g,layout,parcels);
                var spacing=new CityCrossingSpacing(g);
                static int Rank(Zebra z)=>z.FromB?z.Plan.RankB:z.Plan.RankA;
                stripes.Sort((x,y)=>
                {
                    int c=Rank(y).CompareTo(Rank(x));
                    if(c==0)c=x.Plan.Road.Id.CompareTo(y.Plan.Road.Id);
                    if(c==0)c=x.Plan.First.CompareTo(y.Plan.First);
                    return c!=0?c:x.FromB.CompareTo(y.FromB);
                });
                foreach(var z in stripes)
                    if(!links.Joined(z.I,z.J))Place(z);
                // A compact grid can leave just one legal exit from a
                // courtyard. Slide that crossing along the *same* surveyed
                // footways, respecting the same destination and gap checks.
                foreach(var z in stripes)
                {
                    if(links.Joined(z.I,z.J))continue;
                    var p=z.Plan;var road=p.Road;
                    if((z.FromB?p.B:p.A)!=0)continue;
                    double other=z.FromB?p.A:p.B;
                    double limit=Math.Min(road.Kind==StreetClass.Street?28:44,road.Length-(other>0?other+15:4));
                    var dir=road.U*(z.FromB?-1:1);
                    for(double d=z.Distance+2;d<=limit;d+=2)
                    {
                        var left=z.Left+dir*(d-z.Distance);var right=z.Right+dir*(d-z.Distance);
                        if(!OnTrack(z.I,left) || !OnTrack(z.J,right))break;
                        bool blocked=false;
                        foreach(var otherRoad in p.Nearby)
                            if(BlocksStripe(otherRoad,left,right)){blocked=true;break;}
                        if(!blocked && Place(new Zebra(p,left,right,z.I,z.J,z.FromB,d)))break;
                    }
                }
                foreach(var z in stripes)Place(z);
                stripes=null;

                bool OnTrack(int i,CityPoint point)
                {
                    var (a,b,_)=Footways[i];
                    return CityGeometry.SegmentDistance(point,a,b,out _)<TrackTolerance;
                }
                // Cuts may move a candidate onto a later piece of the same
                // walk. Reject distant groups but preserve TrackAt's order
                // across overlapping walks and pieces appended by earlier cuts.
                int FindWalk(int original,CityPoint point,int first)
                {
                    if(OnTrack(original,point))return original;
                    // Each accepted stripe adds at most two pieces.
                    blocks??=new FootwayBlock[(Footways.Count+2*stripes.Count+blockSize-1)/blockSize];
                    for(;indexed<Footways.Count;indexed++)
                    {
                        var (a,b,_)=Footways[indexed];
                        ref var box=ref blocks[indexed/blockSize];
                        if(indexed%blockSize==0)box=new FootwayBlock(a);
                        else box.Include(a);
                        box.Include(b);
                    }
                    for(int n=first/blockSize;n*blockSize<indexed;n++)
                    {
                        if(!blocks[n].Contains(point))continue;
                        int last=Math.Min(indexed,(n+1)*blockSize);
                        for(int i=Math.Max(first,n*blockSize);i<last;i++)
                            if(OnTrack(i,point))return i;
                    }
                    return -1;
                }
                bool Place(Zebra z)
                {
                    var p=z.Plan;var road=p.Road;
                    if((z.FromB?p.B:p.A)!=0 || !OutsideRailBuffer(road,z.Distance,z.FromB))return false;
                    var e=g.Edges[road.Id];
                    var centre=(z.Left+z.Right)*.5;
                    if(e.Class is StreetClass.Arterial or StreetClass.Trunk &&
                       (!survey.HasCrossingDestination(e,centre,road.L) ||
                        !survey.HasCrossingDestination(e,centre,road.L*-1)))return false;
                    int i=FindWalk(z.I,z.Left,p.FootwayEnd);
                    int j=FindWalk(z.J,z.Right,p.FootwayEnd);
                    if(i<0 || j<0 || i==j)return false;
                    var pitch=(measure??=new()).Get(g,e);
                    if(!spacing.TryAdd(e,centre,pitch.From,pitch.To))return false;
                    links.Join(z.I,z.J);
                    Cut(i,z.Left);Cut(j,z.Right);Crossings.Add((z.Left,z.Right));
                    // The new endpoint can be just off the original line.
                    if(i<indexed)blocks[i/blockSize].Include(z.Left);
                    if(j<indexed)blocks[j/blockSize].Include(z.Right);
                    if(z.FromB)p.B=z.Distance;else p.A=z.Distance;
                    return true;
                }
            }
            foreach(var p in pending)
            {
                var r=p.Road;var edge=g.Edges[r.Id];
                SignalMouth(g,edge,r,p.Nearby,p.A,Math.Max(p.B,RailBuffer(r.RailB)),false,p.First,p.Last);
                SignalMouth(g,edge,r,p.Nearby,p.B,Math.Max(p.A,RailBuffer(r.RailA)),true,p.First,p.Last);
                if(p.A==0 && r.Start.Through && !r.StartMouth)p.A=SideOpening(g,r,edge.A,false);
                if(p.B==0 && r.End.Through && !r.EndMouth)p.B=SideOpening(g,r,edge.B,true);
                for(int i=p.First;i<p.Last;i++)
                {
                    var m=markings[i];
                    if(m.w<=0)continue;
                    m.y=p.A;m.z=p.B;markings[i]=m;
                }
            }
            pending=null;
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
                float finish=ink[i].Data.x;
                bool marked=finish==(int)r.Finish || finish==(int)Surface.Plain;
                var stripe=marked?paint:finish==(int)Surface.Concrete?guide:default;
                if(marked && r.Pitch.Scale>0)stripe.w+=StripePitch(r,i);
                markings.Add(stripe);
            }
        }

        // Search out from the junction until the entire stripe is beyond the
        // turning radius of every other arm. Use the final, trimmed sidewalks
        // so A* never gets a crossing between two kerbs that no longer exist.
        float Crossing(Road r, List<Road> nearby, int first, bool fromB, double other, bool through,
            bool compact=false,CrossingPlan plan=null)
        {
            CityPoint origin = fromB ? r.B : r.A;
            CityPoint forward = fromB ? r.U * -1 : r.U;
            double limit = Math.Min(23, r.Length - (other > 0 ? other+15 : 4));
            var offset = r.L * (r.Half - .49*r.Walk);
            for (double d=4.5; d<=limit; d+=.5)
            {
                if(!OutsideRailBuffer(r,d,fromB))continue;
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
                if(plan!=null)(stripes??=new()).Add(new Zebra(plan,left,right,i,j,fromB,d));
                else
                {
                    Cut(i,left); Cut(j,right);
                    Crossings.Add((left,right));
                }
                return (float)d;
            }
            return 0;
        }

        int TrackAt(CityPoint p, int first)
        {
            for (int i=first; i<Footways.Count; i++)
            {
                var (a,b,_) = Footways[i];
                if (CityGeometry.SegmentDistance(p,a,b,out _) < TrackTolerance) return i;
            }
            return -1;
        }

        void Cut(int i, CityPoint p)
        {
            var (a,b,room) = Footways[i];
            if (CityPoint.Distance(a,p)<TrackTolerance || CityPoint.Distance(b,p)<TrackTolerance) return;
            Footways[i]=(a,p,room);
            Footways.Add((p,b,room));
        }
    }
}
