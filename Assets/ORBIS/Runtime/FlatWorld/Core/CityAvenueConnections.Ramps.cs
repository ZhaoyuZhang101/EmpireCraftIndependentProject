using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        // A surveyed flyover is the single exception to planar insertion.
        // The lower road keeps its original node, with no turn onto the deck.
        internal void AddFlyover(int a,int b)=>AddEdge(a,b,StreetClass.Expressway,5,true);

        public bool IsSlipArm(StreetEdge edge,int node)=>CityAvenueConnections.SlipArm(this,edge,node);

        // Follow the actual Street chain from its first, outward-oriented
        // chord. Exactly one owner survives V1 load, cropping and rebakes.
        public bool TrySlipIsland(StreetEdge first,out CityPoint[] triangle)
        {
            triangle=null;
            if(!IsSlipArm(first,first.A))return false;
            var path=new List<CityPoint>(9){PA(first)};
            int origin=first.A,at=first.B;
            var incoming=first;
            path.Add(P(at));
            while(Degree(at)==2 && path.Count<16)
            {
                StreetEdge next=null;
                foreach(int id in Nodes[at].Edges)
                    if(id!=incoming.Id && Edges[id].Alive){next=Edges[id];break;}
                if(next==null || next.Bridge || next.Era<4 || next.Class!=StreetClass.Street)return false;
                at=next.A==at?next.B:next.A;
                path.Add(P(at));incoming=next;
            }
            if(path.Count<6 || !IsSlipArm(incoming,at))return false;
            foreach(int a in Nodes[origin].Edges)
            foreach(int b in Nodes[at].Edges)
            {
                var left=Edges[a];var right=Edges[b];
                if(!left.Alive || !right.Alive || left.Class<StreetClass.Arterial ||
                   right.Class<StreetClass.Arterial || left.Class>StreetClass.Trunk || right.Class>StreetClass.Trunk)
                    continue;
                int hub=left.A==origin?left.B:left.A;
                if((right.A==at?right.B:right.A)!=hub)continue;
                double width=Math.Max(PavedHalfWidth(left.Class),PavedHalfWidth(right.Class));
                if(CityAvenueConnections.Island(P(hub),path,width,PavedHalfWidth(first.Class),out triangle))
                    return true;
            }
            return false;
        }
    }

    internal static partial class CityAvenueConnections
    {
        static int Other(StreetEdge e,int n)=>e.A==n?e.B:e.A;
        static bool Primary(StreetClass c)=>c==StreetClass.Arterial || c==StreetClass.Trunk;
        internal static bool SlipArm(CityStreetGraph g,StreetEdge arm,int node)
        {
            if(!arm.Alive || arm.Era<4 || arm.Class!=StreetClass.Street || arm.Bridge ||
               g.Degree(node)!=3)return false;
            var u=(g.P(Other(arm,node))-g.P(node)).Normalized;
            foreach(int id in g.Nodes[node].Edges)
            {
                var e=g.Edges[id];
                if(!e.Alive || e.Class<StreetClass.Arterial || e.Class==StreetClass.Rail)continue;
                if(CityPoint.Dot(u,(g.P(Other(e,node))-g.P(node)).Normalized)>.925)return true;
            }
            return false;
        }

        // Resolve real conflicts first. A motorway must never be one of
        // the surface arms left at a signalised crossing. The second pass
        // can also add a channelised turn to a downgraded junction.
        internal static int Interchanges(CityStreetGraph g,int era,bool mainlinesOnly=false)
        {
            if(era<4)return 0;
            int initial=g.Nodes.Count,changed=0;
            var arms=new List<StreetEdge>(4);
            if(era>=5)
            for(int n=0;n<initial;n++)
            {
                arms.Clear();
                bool fast=false,ramp=false;
                foreach(int id in g.Nodes[n].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail)continue;
                    arms.Add(e);
                    if(e.Class==StreetClass.Expressway)fast=true;
                    if(SlipArm(g,e,n))ramp=true;
                }
                if(!fast || arms.Count<3 || ramp && arms.Count==3)continue;
                if(arms.Count==4 && Flyover(g,n,arms)){changed++;continue;}
                foreach(var e in arms)
                {
                    if(e.Class!=StreetClass.Expressway || CityBridgeSurvey.IsFlyover(g,e))continue;
                    var p=g.P(n);var v=g.P(Other(e,n))-p;
                    // Keep the rural part of a long trunk at its original
                    // width. Only the conflict zone becomes an avenue.
                    if(v.Length>94 && !e.Bridge)
                    {
                        int join=g.Split(e.Id,p+v.Normalized*72);
                        foreach(int id in g.Nodes[join].Edges)
                        {
                            var part=g.Edges[id];
                            if(part.Alive && Other(part,join)==n)part.Class=StreetClass.Arterial;
                        }
                    }
                    else e.Class=StreetClass.Arterial;
                    changed++;
                }
            }
            if(mainlinesOnly)return changed;
            for(int n=0;n<initial;n++)
            {
                int count=g.Degree(n);
                if(count<3 || count>4)continue;
                arms.Clear();
                foreach(int id in g.Nodes[n].Edges)
                {
                    var e=g.Edges[id];
                    if(e.Alive && Primary(e.Class))arms.Add(e);
                }
                if(arms.Count<3)continue;
                bool hasSlip=false;
                foreach(var arm in arms)
                {
                    int next=Other(arm,n);
                    foreach(int branch in g.Nodes[next].Edges)
                        if(SlipArm(g,g.Edges[branch],next)){hasSlip=true;break;}
                }
                if(hasSlip)continue;
                bool made=false;
                for(int a=0;a<arms.Count && !made;a++)
                for(int b=a+1;b<arms.Count && !made;b++)
                    if(Slip(g,n,arms[a],arms[b],(byte)era)){made=true;changed++;}
            }
            return changed;
        }

        // Test the complete paved corridor, including shoulders. Mainline
        // and exit may share a gore but cannot intersect unrelated streets.
        static bool ClearRamp(CityStreetGraph g,int hub,CityPoint[] path,HashSet<int> corridor=null,
            Run replaced=null)
        {
            double half=g.PavedHalfWidth(StreetClass.Street);
            for(int i=1;i<path.Length;i++)
            {
                var p=path[i-1];var q=path[i];
                if((p-q).Length<1 || i+1<path.Length && g.FindNode(q,CityStreetGraph.NodeEps)>=0 ||
                   !DryShoulders(g,p,q,StreetClass.Street) || g.Reserves?.Blocked(p,q,half+.18)==true)
                    return false;
                foreach(int id in g.EdgesNear(p,q,half+17))
                {
                    var e=g.Edges[id];
                    var a=g.PA(e);var b=g.PB(e);
                    if(CityGeometry.Intersect(p,q,a,b,out double t,out _) &&
                       !(i==1 && t<1e-6 || i==path.Length-1 && t>1-1e-6) &&
                       !(i==1 && replaced?.BelowDeck(g,e,CityPoint.Lerp(p,q,t))==true))return false;
                    if(e.A==hub || e.B==hub || corridor?.Contains(id)==true)continue;
                    double radius=half+g.PavedHalfWidth(e.Class)+.3;
                    if(CityGeometry.SegmentDistance(a,p,q,out _)<radius ||
                       CityGeometry.SegmentDistance(b,p,q,out _)<radius ||
                       CityGeometry.SegmentDistance(p,a,b,out _)<radius ||
                       CityGeometry.SegmentDistance(q,a,b,out _)<radius)return false;
                }
            }
            return true;
        }

        // One continuous circular arc between two straight departure tapers.
        // Start with the specified tangent setback. Broad carriageways need
        // a longer taper until a real, buildable triangle clears all kerbs.
        static bool Slip(CityStreetGraph g,int hub,StreetEdge a,StreetEdge b,byte era)
        {
            var centre=g.P(hub);
            var x=g.P(Other(a,hub))-centre;var y=g.P(Other(b,hub))-centre;
            var u=x.Normalized;var v=y.Normalized;
            double turn=CityGeometry.AngleBetween(u*(-1),v,true);
            if(turn<67*Math.PI/180 || turn>113*Math.PI/180)return false;
            double sign=Math.Sign(CityPoint.Cross(u*(-1),v));
            double taper=20*Math.PI/180,arc=turn-2*taper;
            double width=Math.Max(g.PavedHalfWidth(a.Class),g.PavedHalfWidth(b.Class));
            double minimum=Math.Max(28,width*2.4);
            var incoming=(u*(-1)).Rotate(sign*taper);var outgoing=v.Rotate(-sign*taper);
            const double radius=30;
            double trim=radius*Math.Tan(arc*.5);
            for(double t=minimum;t<=minimum+48 && t+8<Math.Min(x.Length,y.Length);t+=4)
            {
                var start=centre+u*t;var end=centre+v*t;
                double run=CityPoint.Cross(end-start,outgoing)/CityPoint.Cross(incoming,outgoing)-trim;
                if(run<2)continue;
                var first=start+incoming*run;var pivot=first+incoming.Perp*(radius*sign);
                var path=new CityPoint[9];
                path[0]=start;path[8]=end;
                for(int j=0;j<=6;j++)path[j+1]=pivot+(first-pivot).Rotate(sign*arc*j/6);
                if(!Island(centre,path,width,g.PavedHalfWidth(StreetClass.Street),out var triangle))continue;
                if(!ClearRamp(g,hub,path))continue;
                // Check the interior, including a channel or reserve wholly
                // contained by the triangle rather than touching its border.
                var ground=CityBridgeAlignment.Ground(g);
                bool open=true;
                for(double d=0;d<=t && open;d+=1.5)
                {
                    var l=centre+u*d;var r=centre+v*d;
                    if(g.Reserves?.Blocked(l,r,1.1)==true){open=false;break;}
                    int steps=Math.Max(1,(int)Math.Ceiling((l-r).Length/1.5));
                    for(int k=0;k<=steps;k++)
                    {
                        var p=CityPoint.Lerp(l,r,(double)k/steps);
                        if(ground.IsWater(p.X,p.Y) || ground.StopRoad(p.X,p.Y) || ground.IsSteep(p.X,p.Y))
                        {open=false;break;}
                    }
                }
                if(!open)return false;
                if(!g.JoinAvenues(path,StreetClass.Street,era))continue;
                (g.Reserves??=new CityParcelIndex()).Add(triangle);
                return true;
            }
            return false;
        }

        // Reconstruct the green island directly from its enclosing streets
        // after a V1 round-trip. The whole triangle fits inside the nearest
        // ramp clearance circle and beyond the two through pavements.
        internal static bool Island(CityPoint hub,IReadOnlyList<CityPoint> path,double width,double half,
            out CityPoint[] triangle)
        {
            triangle=null;
            var u=(path[0]-hub).Normalized;var v=(path[path.Count-1]-hub).Normalized;
            var axis=(u+v).Normalized;
            double sine=Math.Abs(CityPoint.Cross(axis,u));
            if(sine<.1)return false;
            var corner=hub+axis*((width+.4)/sine);
            double room=double.PositiveInfinity;
            for(int i=1;i<path.Count;i++)
                room=Math.Min(room,CityGeometry.SegmentDistance(corner,path[i-1],path[i],out _)-half-.4);
            if(room<2.6)return false;
            triangle=new[]{corner,corner+u*room,corner+v*room};
            return true;
        }

        // A trunk is sampled along its whole route. The first graph
        // edge past a hub can be only a few metres long. Follow the same
        // unbranched road, preserving every radial vertex and its age.
        sealed class Run
        {
            readonly List<(StreetEdge edge,int node,double at)> links=new();
            internal double Length;
            internal CityPoint Direction;
            internal Run(CityStreetGraph g,int hub,StreetEdge first,double extent,HashSet<int> corridor)
            {
                Direction=(g.P(Other(first,hub))-g.P(hub)).Normalized;
                int at=hub;
                StreetEdge e=first;
                while(e!=null && !e.Bridge && e.Class>=StreetClass.Arterial && e.Class<=StreetClass.Expressway)
                {
                    int next=Other(e,at);
                    var d=g.P(next)-g.P(at);
                    if(CityPoint.Dot(d.Normalized,Direction)<.97 || !corridor.Add(e.Id))break;
                    links.Add((e,at,Length));
                    Length+=d.Length;
                    if(Length>=extent || g.Degree(next)!=2)break;
                    at=next;
                    var previous=e;e=null;
                    foreach(int id in g.Nodes[at].Edges)
                        if(id!=previous.Id && g.Edges[id].Alive){e=g.Edges[id];break;}
                }
            }

            // The first taper chord can cross a curved old mainline just
            // inside the future abutment. Cut removes exactly this part.
            // Do not exempt a radial, a neighbouring lot or the retained
            // part of a chord beyond the abutment.
            internal bool BelowDeck(CityStreetGraph g,StreetEdge e,CityPoint p)
            {
                foreach(var part in links)
                    if(part.edge==e && !e.Bridge && e.Class==StreetClass.Expressway)
                        return part.at+(p-g.P(part.node)).Length<62;
                return false;
            }

            internal CityPoint At(CityStreetGraph g,double distance,out CityPoint along)
            {
                var leg=links[0];
                foreach(var next in links)
                    if(next.at<=distance)leg=next;
                var point=g.P(leg.node);
                along=(g.P(Other(leg.edge,leg.node))-point).Normalized;
                return point+along*(distance-leg.at);
            }

            internal void Radial(CityStreetGraph g)
            {
                foreach(var link in links)
                    if(link.edge.Class==StreetClass.Expressway)link.edge.Class=StreetClass.Arterial;
            }

            internal bool Seat(CityStreetGraph g,CityPoint anchor,out CityPoint join)
            {
                join=default;
                if(Length<67)return false;
                var target=At(g,62,out _);
                if((target-anchor).Length<.0001){join=anchor;return true;}
                if(Length<78)return false;
                join=At(g,Math.Min(85,Length),out _);
                return CityPoint.Dot((join-anchor).Normalized,Direction)>.979 &&
                    DryShoulders(g,anchor,join,StreetClass.Expressway) &&
                    g.Reserves?.Blocked(anchor,join,g.PavedHalfWidth(StreetClass.Expressway))!=true;
            }

            internal int Cut(CityStreetGraph g,CityPoint anchor,CityPoint join)
            {
                foreach(var link in links)
                {
                    var e=link.edge;
                    if(CityGeometry.SegmentDistance(join,g.PA(e),g.PB(e),out _)>.001)
                    {e.Alive=false;continue;}
                    int at=g.Split(e.Id,join);
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && Other(g.Edges[id],at)==link.node)g.Edges[id].Alive=false;
                    break;
                }
                if(!join.Equals(anchor))g.InsertSurveyed(join,anchor,StreetClass.Expressway,5);
                return g.NodeAt(anchor);
            }
        }

        static bool Flyover(CityStreetGraph g,int node,List<StreetEdge> arms)
        {
            var p=g.P(node);
            // Prefer the new belt over an older, outward-bound trunk which
            // may also have been promoted to motorway outside the ring.
            StreetEdge left=null,right=null;
            double score=-1;
            foreach(var a in arms)
            foreach(var b in arms)
            {
                if(a.Id>=b.Id || a.Class!=StreetClass.Expressway || b.Class!=a.Class ||
                   a.Bridge || b.Bridge)continue;
                double dot=-CityPoint.Dot((g.P(Other(a,node))-p).Normalized,(g.P(Other(b,node))-p).Normalized);
                if(dot<.999999)continue;
                double rank=dot+(a.Era==5?1:0)+(b.Era==5?1:0);
                if(rank>score){score=rank;left=a;right=b;}
            }
            if(left==null || g.Degree(node)!=4)return false;
            StreetEdge north=null,south=null;
            foreach(var e in arms)
            {
                if(e==left || e==right)continue;
                if(e.Class<StreetClass.Arterial || e.Bridge)return false;
                if(north==null)north=e;else south=e;
            }
            var corridor=new HashSet<int>();
            var x=new Run(g,node,left,86,corridor);var y=new Run(g,node,right,86,corridor);
            var u=new Run(g,node,north,44,corridor);var v=new Run(g,node,south,44,corridor);
            if(Math.Min(u.Length,v.Length)<37 || CityPoint.Dot(u.Direction,v.Direction)>-.94)return false;
            var axis=(y.Direction-x.Direction).Normalized;
            var a1=p-axis*62;var b1=p+axis*62;
            if(!x.Seat(g,a1,out var joinA) || !y.Seat(g,b1,out var joinB) ||
               Math.Abs(CityPoint.Dot(axis,u.Direction))>.30 ||
               Math.Abs(CityPoint.Dot(axis,v.Direction))>.30)return false;
            var ground=CityBridgeAlignment.Ground(g);
            for(int i=-65;i<=65;i+=5)
            {
                double half=Math.Sqrt(65*65-i*i);
                var mid=p+axis*i;
                if(g.Reserves?.Blocked(mid-axis.Perp*half,mid+axis.Perp*half,2.55)==true)return false;
                for(double j=-half;j<=half;j+=4)
                {
                    var q=mid+axis.Perp*j;
                    if(ground.StopRoad(q.X,q.Y) || ground.IsWater(q.X,q.Y) || ground.IsSteep(q.X,q.Y))return false;
                }
            }
            if(!DryShoulders(g,a1,b1,StreetClass.Expressway))return false;
            foreach(int id in g.EdgesNear(a1,b1,18))
            {
                if(corridor.Contains(id))continue;
                var e=g.Edges[id];
                if(CityGeometry.Intersect(a1,b1,g.PA(e),g.PB(e),out _,out _) ||
                    CityGeometry.SegmentDistance(g.PA(e),a1,b1,out _)<18 ||
                    CityGeometry.SegmentDistance(g.PB(e),a1,b1,out _)<18)return false;
            }
            if(CityPoint.Cross(axis,u.Direction)<0)(u,v)=(v,u);
            var first=Diamond(g,node,a1,axis,u,corridor,x);
            var second=Diamond(g,node,b1,axis*(-1),v,corridor,y);
            if(first==null || second==null)return false;
            u.Radial(g);v.Radial(g);
            int start=x.Cut(g,a1,joinA),end=y.Cut(g,b1,joinB);
            // Both paths have already passed terrain, intersection, reserve
            // and width tests. Add them before publishing the upper level.
            foreach(var path in new[]{first,second})
                for(int j=1;j<path.Length;j++)g.InsertSurveyed(path[j-1],path[j],StreetClass.Street,5);
            g.AddFlyover(start,end);
            (g.Reserves??=new CityParcelIndex()).Add(CityGeometry.Quad(p,axis,65,41));
            return true;
        }

        static CityPoint[] Diamond(CityStreetGraph g,int hub,CityPoint from,CityPoint axis,Run arm,
            HashSet<int> corridor,Run replaced)
        {
            var heading=axis.Rotate(Math.Sign(CityPoint.Cross(axis,arm.Direction))*15*Math.PI/180);
            for(double side=33;side>=25;side-=2)
            {
                var to=arm.At(g,side,out var lower);
                var final=CityPoint.Dot(lower.Perp,axis)>0?lower.Perp:lower.Perp*(-1);
                var c=from+heading*24;var d=to-final*29;
                var path=new CityPoint[13];
                path[0]=from;
                double length=0,radius=double.PositiveInfinity;
                for(int i=1;i<=12;i++)
                {
                    double t=i/12d,s=1-t;
                    path[i]=from*(s*s*s)+c*(3*s*s*t)+d*(3*s*t*t)+to*(t*t*t);
                    length+=(path[i]-path[i-1]).Length;
                    if(i>=2)radius=Math.Min(radius,CityBridgeAlignment.Radius(path[i-2],path[i-1],path[i]));
                }
                double cut=CityGeometry.AngleBetween(path[1]-path[0],axis,true)*180/Math.PI;
                if(cut<15 || cut>20 || length<45 || length>75 || radius<26 ||
                   Math.Abs(CityPoint.Dot((to-path[11]).Normalized,lower))>.2588190451 ||
                   !ClearRamp(g,hub,path,corridor,replaced))continue;
                return path;
            }
            return null;
        }
    }
}
