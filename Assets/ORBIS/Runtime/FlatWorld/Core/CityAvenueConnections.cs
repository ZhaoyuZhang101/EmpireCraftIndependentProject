using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Preserve the founding survey and the existing parcel layout when a city
    // industrialises. Only the streets, decks and new lots need sub-cell banks.
    public interface ICityRoadSurvey
    {
        ICityGroundLimits StreetGround { get; }
    }

    internal static partial class CityAvenueConnections
    {
        internal static bool Landing(CityStreetGraph g,CityPoint p,CityPoint axis,StreetClass kind)
        {
            var road=g.Survey;
            var edge=axis.Perp*g.PavedHalfWidth(kind);
            bool Dry(CityPoint v)=>!road.IsWater(v.X,v.Y) && !road.StopRoad(v.X,v.Y);
            return Dry(p) && Dry(p-edge) && Dry(p+edge);
        }

        internal static bool DryShoulders(CityStreetGraph g,CityPoint a,CityPoint b,StreetClass kind)
        {
            // The same 10 m planning cell can host both a dry centre and
            // a submerged footway. Test the final snapped alignment. Keep
            // a small verge along the outer edge of an unbridged street.
            // A lane may be built centuries before the main road survey
            // switches to metre precision. Inspect the same shoreline here
            // in every era, without changing trunk permits or ford placement.
            var ground=(g.Survey as ICityRoadSurvey)?.StreetGround??CityBridgeAlignment.Ground(g);
            var u=(b-a).Normalized;
            double reach=g.PavedHalfWidth(kind)+.68;
            var offset=u.Perp*reach;
            int n=Math.Max(1,(int)Math.Ceiling((b-a).Length/1.25));
            for(int i=0;i<=n;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/n);
                if(ground.IsWater(p.X,p.Y) || ground.StopRoad(p.X,p.Y))return false;
                if((i&1)!=0 && i<n)continue;
                var l=p-offset;var r=p+offset;
                if(ground.IsWater(l.X,l.Y) || ground.IsWater(r.X,r.Y) ||
                   ground.IsSteep(l.X,l.Y) || ground.IsSteep(r.X,r.Y))return false;
            }
            return true;
        }

        // A cul-de-sac needs room to turn. Without this final half-disc
        // two later driveways can snap to the same unbuildable river tip,
        // leaving triangles of tarmac where the bridge head should be.
        internal static bool DryHead(CityStreetGraph g,CityPoint a,CityPoint b,StreetClass kind)
        {
            var ground=(g.Survey as ICityRoadSurvey)?.StreetGround??CityBridgeAlignment.Ground(g);
            double radius=g.PavedHalfWidth(kind)+2.25;
            var u=(b-a).Normalized;
            var v=u.Perp;
            for(int i=-3;i<=3;i++)
            {
                double angle=i*Math.PI/6;
                var p=b+(u*Math.Cos(angle)+v*Math.Sin(angle))*radius;
                if(ground.IsWater(p.X,p.Y) || ground.StopRoad(p.X,p.Y))return false;
            }
            return true;
        }

        // The railway may leave a waterside industrial district with an
        // open face. Complete one street along that face when two parallel
        // cross streets have arrived at the same bank. The abutment will
        // be a real T on this street, even before the factory lots fill.
        static void CloseQuays(CityStreetGraph g)
        {
            int count=g.Nodes.Count;
            var tips=new List<int>();
            bool Quay(int i, bool corner)
            {
                int n=g.Degree(i);
                if(n!=1 && (!corner || n!=2))return false;
                foreach(int id in g.Nodes[i].Edges)
                {
                    var e=g.Edges[id];
                    if(e.Alive && (e.Bridge || e.Era!=4 || e.Born!=g.Generation || e.Class!=StreetClass.Street))return false;
                }
                return true;
            }
            bool Free(int i,CityPoint direction)
            {
                foreach(int id in g.Nodes[i].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive)continue;
                    var axis=g.P(e.A==i?e.B:e.A)-g.P(i);
                    if(CityPoint.Dot(axis.Normalized,direction)>.5)return false;
                }
                return true;
            }
            for(int i=0;i<count;i++)if(Quay(i,true))tips.Add(i);
            foreach(int i in tips)
            {
                if(!Quay(i,false))continue;
                var a=g.P(i);
                int next=-1;double best=186;
                foreach(int k in tips)
                {
                    if(i==k || !Quay(k,true) || g.Connected(i,k))continue;
                    var b=g.P(k);var v=b-a;double len=v.Length;
                    if(len<44 || len>=best)continue;
                    var u=v.Normalized;
                    if(!Free(i,u) || !Free(k,u*(-1)))continue;
                    // At least two of three stations must see the same bank.
                    int left=0,right=0;
                    for(int m=1;m<=3;m++)
                    {
                        var p=CityPoint.Lerp(a,b,m*.25);
                        for(int side=-1;side<=1;side+=2)
                        for(int d=9;d<=53;d+=4)
                        {
                            var q=p+u.Perp*(side*d);
                            if(!g.Survey.IsWater(q.X,q.Y))continue;
                            if(side<0)left++;else right++;
                            break;
                        }
                    }
                    if(Math.Max(left,right)<2 || Math.Min(left,right)>1)continue;
                    bool valid=true;
                    foreach(int id in g.EdgesNear(a,b,13))
                    {
                        var e=g.Edges[id];
                        if(e.A==i || e.A==k || e.B==i || e.B==k)continue;
                        if(CityGeometry.Intersect(a,b,g.PA(e),g.PB(e),out _,out _) ||
                           CityGeometry.SegmentDistance(g.PA(e),a,b,out _)<13 ||
                           CityGeometry.SegmentDistance(g.PB(e),a,b,out _)<13)
                        {valid=false;break;}
                    }
                    if(!valid)continue;
                    for(double t=0;t<=len;t+=1.4)
                        if(!Landing(g,a+u*t,u,StreetClass.Street)){valid=false;break;}
                    if(valid){next=k;best=len;}
                }
                if(next>=0)g.Insert(a,g.P(next),StreetClass.Street,4);
            }
        }

        // A clipped ring is a set of proposals. A motorway must have two
        // different public road junctions. A split at a railway, a curve
        // vertex or the end of a clipped arc is not an interchange. Peeling
        // from BOTH ends also handles spans split repeatedly by a crossed
        // line. Only touch this survey's new belt, never a promoted trunk.
        internal static void FinishBelt(CityStreetGraph g)
        {
            bool Proposal(StreetEdge e)=>e.Alive && !e.Bridge && e.Class==StreetClass.Expressway &&
                e.Era==5 && e.Born==g.Generation;
            HashSet<int> visited=null;
            List<int> nodes=null;
            List<int> leaves=null;
            foreach(var start in g.Edges)
            {
                if(!Proposal(start) || visited!=null && visited.Contains(start.A))continue;
                visited??=new HashSet<int>();
                nodes??=new List<int>();
                leaves??=new List<int>();
                nodes.Clear();leaves.Clear();
                int entrances=0;
                visited.Add(start.A);nodes.Add(start.A);
                for(int j=0;j<nodes.Count;j++)
                {
                    int n=nodes[j],degree=0;
                    bool exit=false;
                    foreach(int i in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[i];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        degree++;
                        if(!Proposal(e)){exit=true;continue;}
                        int next=e.A==n?e.B:e.A;
                        if(visited.Add(next))nodes.Add(next);
                    }
                    if(exit)entrances++;
                    else if(degree==1)leaves.Add(n);
                }
                if(entrances<2)
                {
                    foreach(int n in nodes)
                        foreach(int i in g.Nodes[n].Edges)
                            if(Proposal(g.Edges[i]))g.Edges[i].Alive=false;
                    continue;
                }
                foreach(int tip in leaves)
                {
                    int n=tip;
                    while(true)
                    {
                        StreetEdge road=null;
                        foreach(int i in g.Nodes[n].Edges)
                        {
                            var e=g.Edges[i];
                            if(!e.Alive || e.Class==StreetClass.Rail)continue;
                            if(road!=null || !Proposal(e)){road=null;break;}
                            road=e;
                        }
                        if(road==null)break;
                        road.Alive=false;
                        n=road.A==n?road.B:road.A;
                    }
                }
                // A strip with two local ends and at most one main-road
                // junction cannot carry through traffic between districts.
                // Keep all its frontage and cross streets, but size the
                // entire strip for local use before fitting interchanges.
                // Count junctions, not arms, at a crossed old radial.
                int ends=0,primary=0;
                bool local=true;
                foreach(int n in nodes)
                {
                    int along=0;
                    bool major=false;
                    foreach(int i in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[i];
                        if(!e.Alive)continue;
                        if(Proposal(e))
                        {
                            along++;
                            if(e.A==n && g.PassengerTerminal is CityRailTerminal terminal &&
                               CityGeometry.SegmentDistance(terminal.Entrance,g.PA(e),g.PB(e),out _)<=g.PavedHalfWidth(e.Class))
                                local=false;
                        }
                        else if(e.Bridge || e.Class==StreetClass.Rail || g.IsSlipArm(e,n))local=false;
                        else if(e.Class>=StreetClass.Arterial)major=true;
                    }
                    if(along==0)continue;
                    if(along==1)ends++;
                    if(major)primary++;
                    if(along>2 || major && along==1 || primary>1)local=false;
                    if(!local)break;
                }
                if(!local || ends!=2)continue;
                foreach(int n in nodes)
                    foreach(int i in g.Nodes[n].Edges)
                        if(Proposal(g.Edges[i]))g.Edges[i].Class=StreetClass.Street;
            }
        }

        // Resolve the end of a planned grid line against the next real
        // street before secondary frontages and side streets are assigned.
        // Never construct anything across a municipal boundary or the sea.
        internal static int Weave(CityStreetGraph g,int era)
        {
            if(g.Survey==null || era<4)return 0;
            if(era==4)CloseQuays(g);
            int initial=g.Edges.Count,made=0;
            var choices=new List<(double score,int id,CityPoint join)>();
            for(int i=0;i<initial;i++)
            {
                var e=g.Edges[i];
                if(!e.Alive || e.Born!=g.Generation || e.Era!=era || e.Class!=StreetClass.Arterial || e.Bridge)continue;
                Join(e,e.A,e.B);
                Join(e,e.B,e.A);
            }
            return made;

            void Join(StreetEdge road,int from,int end)
            {
                if(!road.Alive || g.Degree(end)!=1)return;
                var p=g.P(end);
                var dir=(p-g.P(from)).Normalized;
                double half=g.PavedHalfWidth(road.Class);
                double reach=142;
                var finish=p+dir*reach;
                choices.Clear();
                foreach(int id in g.EdgesNear(p,finish,42))
                {
                    if(id==road.Id)continue;
                    var other=g.Edges[id];
                    if(other.Class<StreetClass.Street || other.Class>StreetClass.Trunk ||
                       other.A==from || other.B==from || other.Bridge)continue;
                    var a=g.PA(other);var b=g.PB(other);
                    var axis=(b-a).Normalized;
                    void Offer(CityPoint point,int node)
                    {
                        var v=point-p;double length=v.Length;
                        if(length<.5 || length>reach)return;
                        double dot=CityPoint.Dot(v.Normalized,dir);
                        if(dot<.76)return;
                        bool opposing=node>=0 && g.Degree(node)==1 &&
                            CityPoint.Dot(((node==other.A?b:a)-point).Normalized,v.Normalized)>.88;
                        double tangent=Math.Abs(CityPoint.Dot(axis,v.Normalized));
                        if(node<0 && (point-a).Length<CityStreetGraph.NodeEps)node=other.A;
                        if(node<0 && (point-b).Length<CityStreetGraph.NodeEps)node=other.B;
                        if(!CityBridgeLandings.Accepts(g,node,axis,v.Normalized*(-1),false))return;
                        if(!opposing && length>94)return;
                        if(!opposing && other.Class==StreetClass.Street && length>48 &&
                           (other.Era<4 || tangent>.5 || node>=0 &&
                             !CityBridgeLandings.Accepts(g,node,axis,v.Normalized*(-1),true)))return;
                        double cost=length+100*(1-dot)+(opposing?-22:18*tangent)
                            +(other.Class==StreetClass.Street?20:0);
                        choices.Add((cost,id,point));
                    }
                    Offer(a,other.A);Offer(b,other.B);
                    // A junction can split the quay just before the
                    // perpendicular projection. A bridge may still land
                    // on the following bay. Project onto its supporting
                    // line first, then admit only short lateral shifts
                    // to an actual dry cross street.
                    double da=CityPoint.Cross(dir,axis);
                    if(Math.Abs(da)<.55)continue;
                    double run=CityPoint.Cross(a-p,axis)/da;
                    if(run<.5 || run>reach)continue;
                    var meet=p+dir*run;
                    double along=CityPoint.Dot(meet-a,axis);
                    bool adjacent=along<0 || along>(b-a).Length;
                    if(adjacent && (run<36 || other.Era<4 ||
                       other.Class!=StreetClass.Street || g.Survey.IsWater(meet.X,meet.Y)))continue;
                    double near=Math.Max(7,half*1.4);
                    // Shift a skewed T slightly along the quay rather than
                    // losing a whole connection to a driveway on one side.
                    double span=(b-a).Length;
                    double lo=g.Degree(other.A)==2?0:near;
                    double hi=span-(g.Degree(other.B)==2?0:near);
                    if(lo>hi)continue;
                    double station=Math.Clamp(along,lo,hi);
                    if(Math.Abs(station-along)>Math.Min(26,run*.45))continue;
                    Offer(a+axis*station,-1);
                    if(!adjacent && run>32 && other.Class==StreetClass.Street)
                    {
                        // If the centre of this face is obstructed, try
                        // another safe landing further along the quay.
                        double step=Math.Min(9,half*.83);
                        if(station+step<hi)Offer(a+axis*(station+step),-1);
                        if(station-step>lo)Offer(a+axis*(station-step),-1);
                    }
                }
                choices.Sort((a,b)=>a.score!=b.score?a.score.CompareTo(b.score):a.id.CompareTo(b.id));
                foreach(var (_,id,q) in choices)
                {
                    if(Link(g,road,g.Edges[id],p,q,half,(byte)era)){made++;break;}
                }
            }
        }

        // A pair of clipped grid stubs can protrude from neighbouring
        // crossings on a single paved street. Only skip the diagonal
        // when the same two crossings already have a short, dry route
        // entirely within the proposed paving. Keep real gaps open to
        // survey, including planned motorways that might still be cut.
        static bool SharedFrontage(CityStreetGraph g,StreetEdge road,StreetEdge host,CityPoint a,CityPoint b,double half)
        {
            if(host.Born!=g.Generation || host.Era!=road.Era || host.Class!=road.Class)return false;
            int from=g.Degree(road.A)>1?road.A:road.B;
            int to=g.Degree(host.A)>1?host.A:host.B;
            int tip=host.A==to?host.B:host.A;
            var p=g.P(from);var q=g.P(to);
            double run=(a-p).Length+(b-a).Length+(q-b).Length;
            if(run>=75 || (a-p).Length>2*half || (q-b).Length>2*half ||
               g.Degree(from)<3 || g.Degree(to)<3 || g.Degree(tip)!=1 ||
               (g.P(tip)-b).Length>=CityStreetGraph.NodeEps)return false;
            return Served(from,-1,3,run+half);

            bool Served(int at,int prev,int links,double remaining)
            {
                foreach(int id in g.Nodes[at].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail ||
                       e.Class==StreetClass.Lane && e.Era>=road.Era ||
                       e.Class==StreetClass.Expressway && e.Era>=4)continue;
                    int next=e.A==at?e.B:e.A;
                    var r=g.P(next);
                    double length=(r-g.P(at)).Length,rest=remaining-length;
                    if(next==prev || rest<0)continue;
                    // Every point is at most half a sample from a probe.
                    int count=Math.Max(1,(int)Math.Ceiling(length/2));
                    double reach=half-.5*length/count;
                    bool inside=true;
                    for(int k=0;k<=count;k++)
                    {
                        var x=CityPoint.Lerp(g.P(at),r,(double)k/count);
                        if(CityGeometry.SegmentDistance(x,a,b,out _)>reach &&
                           CityGeometry.SegmentDistance(x,p,a,out _)>reach &&
                           CityGeometry.SegmentDistance(x,b,q,out _)>reach)
                        {inside=false;break;}
                    }
                    if(!inside)continue;
                    if(next==to || links>1 && Served(next,at,links-1,rest))return true;
                }
                return false;
            }
        }

        static bool Link(CityStreetGraph g,StreetEdge road,StreetEdge host,CityPoint a,CityPoint b,double half,byte era)
        {
            if(g.Reserves!=null && g.Reserves.Blocked(a,b,half+.18))return false;
            // An existing road between these two points must become the
            // first junction. Do not drill through it to reach another one.
            foreach(int id in g.EdgesNear(a,b,1))
            {
                var edge=g.Edges[id];
                if(edge==road)continue;
                if(CityGeometry.Intersect(a,b,g.PA(edge),g.PB(edge),out double t,out _) &&
                   t>.001 && t<.999)return false;
            }
            bool wet=false;
            double length=(b-a).Length;
            int steps=(int)Math.Ceiling(length);
            var u=(b-a).Normalized;
            for(int j=0;j<=steps;j++)
            {
                var p=CityPoint.Lerp(a,b,(double)j/steps);
                if(g.Survey.StopRoad(p.X,p.Y))return false;
                if(g.Survey.IsWater(p.X,p.Y))wet=true;
            }
            if(!wet)
            {
                if(length>50 || SharedFrontage(g,road,host,a,b,half))return false;
                for(int j=0;j<=steps;j+=2)
                    if(!Landing(g,CityPoint.Lerp(a,b,(double)j/steps),u,road.Class))return false;
                return g.Insert(a,b,road.Class,era).Count>0;
            }
            int end=g.FindNode(b,CityStreetGraph.NodeEps);
            var direction=(g.PB(host)-g.PA(host)).Normalized;
            var incoming=(a-((g.PA(road)-a).Length<.01?g.PB(road):g.PA(road))).Normalized;
            if(!CityBridgeLandings.Accepts(g,end,direction,u*(-1),true) ||
                CityPoint.Dot(incoming,u)<=.978147600733806)return false;
            double spacing=CityBridgeLandings.Spacing(g);
            foreach(int id in g.EdgesNear(a,b,spacing))
            {
                var other=g.Edges[id];
                if(!other.Bridge || other.Class==StreetClass.Rail)continue;
                if(CityGeometry.SegmentDistance(a,g.PA(other),g.PB(other),out _)<spacing ||
                   CityGeometry.SegmentDistance(b,g.PA(other),g.PB(other),out _)<spacing)return false;
            }
            // At a strict three-arm continuation, finish the deck on dry
            // land before the four-way junction. The level block beyond
            // the abutment carries its own crossings and traffic signals.
            if(end>=0 && g.Degree(end)==3)
            {
                double block=Math.Max(8,half);
                var seat=b-u*block;
                if(!DryShoulders(g,seat,b,road.Class) ||
                   g.InsertBridge(a,seat,road.Class,era).Count==0)return false;
                g.InsertSurveyed(seat,b,road.Class,era);
                return true;
            }
            return g.InsertBridge(a,b,road.Class,era).Count>0;
        }
    }
}
