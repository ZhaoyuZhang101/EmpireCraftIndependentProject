using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        // A short exterior wicket lane is part of the gate symbol as well
        // as the ordinary street graph. Keep it visible on the town sheet.
        internal HashSet<int> GateApproaches;
        internal Dictionary<int,double> GateTurnLimits;

        // Keep the map fillet behind the actual doorway. A quay can have
        // a bend less than one carriageway width from the threshold.
        internal void KeepGateStraight(CityStreetWallPlan.Portal gate)
        {
            var half=gate.Along*(gate.Width*.5);
            var a=gate.Centre-half;var b=gate.Centre+half;
            foreach(int id in Nearby(a,b,.1))
            {
                var e=Edges[id];
                if(e.Bridge || e.Class>=StreetClass.Expressway ||
                    !CityGeometry.Intersect(PA(e),PB(e),a,b,out double t,out _))continue;
                if(Math.Abs(CityPoint.Dot((PB(e)-PA(e)).Normalized,gate.Along))>1e-6)continue;
                double length=(PB(e)-PA(e)).Length;
                Limit(e.A,t*length);Limit(e.B,(1-t)*length);
            }

            void Limit(int node,double room)
            {
                if(room>11 || Degree(node)!=2)return;
                room=Math.Max(0,room-(gate.Compact?1.8:3.4));
                var limits=GateTurnLimits??=new Dictionary<int,double>();
                if(!limits.TryGetValue(node,out double prior) || room<prior)limits[node]=room;
            }
        }

        // The terminal and bend have already been cleared on all sides.
        // A retired point inside NodeEps must not pull them off the axis.
        int GatePoint(CityPoint point)
        {
            int node=NodeAt(point);
            if((P(node)-point).Length<1e-7)return node;
            NodeAtExact(point);
            return Nodes.Count-1;
        }

        internal StreetEdge RefitGateFork(int fork,StreetEdge stem,CityPoint join,CityPoint end)
        {
            int a=GatePoint(join);
            int b=GatePoint(end);
            StreetEdge exit=null;
            bool visible=false;
            // The new junction is distinct, so no adjacency list being
            // traversed changes. Keep each incident street's direction and age.
            foreach(int k in Nodes[fork].Edges)
            {
                var e=Edges[k];
                if(!e.Alive)continue;
                e.Alive=false;
                if(e!=stem && e.Class>=StreetClass.Arterial)visible=true;
                int to=e==stem ? b : e.A==fork?e.B:e.A;
                if(e!=stem && GateForkElbow(P(fork),P(to)) is CityPoint foot)
                {
                    int mid=GatePoint(foot);
                    int kept=e.A==fork?AddEdge(mid,to,e.Class,e.Era):AddEdge(to,mid,e.Class,e.Era);
                    Edges[kept].Born=e.Born;
                    to=mid;
                }
                int id=e.A==fork?AddEdge(a,to,e.Class,e.Era):AddEdge(to,a,e.Class,e.Era);
                Edges[id].Born=e.Born;
                if(e==stem)exit=Edges[id];
            }
            if(visible)(GateApproaches??=new HashSet<int>()).Add(exit.Id);
            return exit;
        }

        // Refit only the end of a long fork. A shift of the shared node
        // must not drag the whole block across a parallel road or its lots.
        internal static CityPoint? GateForkElbow(CityPoint at,CityPoint far)=>
            (far-at).Length>16 ? at+(far-at).Normalized*8 : (CityPoint?)null;

        internal StreetEdge MergeGateLanes(StreetEdge stem,int tip,int source,StreetEdge other,int side,
            CityPoint fork,CityPoint end,CityPoint centre)
        {
            var exit=SquareGateTee(stem,tip,null,null,fork,end,centre,source);
            int join=tip==stem.B?exit.A:exit.B;
            other.Alive=false;
            int id=other.A==side ? AddEdge(side,join,other.Class,other.Era) : AddEdge(join,side,other.Class,other.Era);
            Edges[id].Born=other.Born;
            if(other.Class>=StreetClass.Arterial)
            {
                var visible=GateApproaches??=new HashSet<int>();
                visible.Add(id);visible.Add(exit.Id);
            }
            return exit;
        }

        // No growth turn is consumed by the survey. The split on the
        // ring street also preserves its older class and construction date.
        internal StreetEdge SquareGateTee(StreetEdge stem,int tip,List<StreetEdge> pieces,StreetEdge ring,
            CityPoint join,CityPoint end,CityPoint centre,int fork=-1,CityPoint? retained=null)
        {
            int a=ring!=null?Split(ring.Id,join):GatePoint(join);
            int b=GatePoint(end);
            stem.Alive=false;
            if(pieces!=null)foreach(var e in pieces)e.Alive=false;
            bool visible=ring!=null && ring.Class>=StreetClass.Arterial;
            if(fork>=0)
            {
                foreach(int k in Nodes[fork].Edges)
                    if(Edges[k].Alive && Edges[k].Class>=StreetClass.Arterial && Edges[k].Class<StreetClass.Expressway)
                    {visible=true;break;}
                if(retained.HasValue)
                {
                    int approach=NodeAt(retained.Value);
                    Place(fork,approach);
                    fork=approach;
                }
                Place(fork,a);
            }
            // A ring split may reuse a real junction less than 5 cm
            // away. Absorb that tiny residual in the *inner* half, and
            // leave the entire threshold straight on the printed axis.
            if(ring!=null && Math.Abs(CityPoint.Cross(P(a)-join,(end-join).Normalized))>1e-7)
            {
                int inner=GatePoint(CityPoint.Lerp(join,centre,.5));
                Place(a,inner);
                a=inner;
            }
            return Place(a,b);

            StreetEdge Place(int from,int to)
            {
                int id=tip==stem.B?AddEdge(from,to,stem.Class,stem.Era):AddEdge(to,from,stem.Class,stem.Era);
                Edges[id].Born=stem.Born;
                // Do not leave an isolated stroke when the map drops side streets.
                if(visible)(GateApproaches??=new HashSet<int>()).Add(id);
                return Edges[id];
            }
        }
    }

    public sealed partial class CityLayout
    {
        // A terminal near the middle of the opening is a single approach.
        // A broad arch may instead serve two independent lanes. Only assign
        // a lane to each side if the entire cross section is unambiguous.
        static (StreetEdge stem,int tip,StreetEdge second,int mate) GateStreets(
            CityStreetGraph g,CityStreetWallPlan.Portal gate)
        {
            int tip=-1;
            StreetEdge stem=null;
            foreach(int id in g.EdgesNear(gate.Centre,gate.Centre,2))
            {
                var e=g.Edges[id];
                if(e.Bridge || e.Class>=StreetClass.Expressway ||
                    CityGeometry.SegmentDistance(gate.Centre,g.PA(e),g.PB(e),out _)>1.4)continue;
                int n=g.Degree(e.A)==1?e.A:-1;
                if(g.Degree(e.B)==1 && (n<0 || (g.PB(e)-gate.Centre).Length<(g.PA(e)-gate.Centre).Length))n=e.B;
                if(n<0 || (g.P(n)-gate.Centre).Length>12 ||
                    CityPoint.Dot(g.P(n)-gate.Centre,gate.Outside)<-.1)continue;
                tip=n; stem=e;break;
            }
            int mate=-1;
            StreetEdge second=null;
            if(tip<0 && gate.Width>=12)
            {
                var a=gate.Centre-gate.Along*(gate.Width*.5);
                var b=gate.Centre+gate.Along*(gate.Width*.5);
                foreach(int id in g.EdgesNear(a,b,.1))
                {
                    var e=g.Edges[id];
                    if(!CityGeometry.Intersect(a,b,g.PA(e),g.PB(e),out double t,out _))continue;
                    int n=g.Degree(e.A)==1?e.A:g.Degree(e.B)==1?e.B:-1;
                    if(n<0 || e.Bridge || e.Class>=StreetClass.Expressway ||
                        g.PavedHalfWidth(e.Class)+.3>=gate.Width*.25 ||
                        (g.P(n)-gate.Centre).Length>16 || Math.Abs(t-.5)<.1 ||
                        CityPoint.Dot(g.P(n)-gate.Centre,gate.Outside)<-.1 ||
                        (t<.5?tip:mate)>=0){tip=mate=-1;break;}
                    if(t<.5){tip=n;stem=e;}
                    else{mate=n;second=e;}
                }
                if(tip<0 || mate<0)return default;
            }
            return (stem,tip,second,mate);
        }

        CityParcelIndex GateProperties()
        {
            var parcels=new CityParcelIndex();
            foreach(var lot in Lots)
            {
                if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park || lot.Zone==CityZone.Palace)
                    parcels.Add(lot.Outline?.ToArray());
                foreach(var b in lot.Buildings)parcels.Add(b.Footprint);
            }
            foreach(var b in Facilities)parcels.Add(b.Footprint);
            return parcels;
        }

        static bool GateGround(CityGrowth city,ICityGroundLimits physical,CityPoint p)
        {
            var ground=city.Site.Terrain;
            return city.Field.Inside(p) &&
                (ground==null || !ground.IsWater(p.X,p.Y) && !ground.IsSteep(p.X,p.Y)) &&
                city.Graph.Survey?.StopRoad(p.X,p.Y)!=true &&
                (physical==null || !physical.IsWater(p.X,p.Y) && !physical.IsSteep(p.X,p.Y) &&
                    !physical.StopRoad(p.X,p.Y));
        }

        // Seat the road in the surveyed opening. Only the outer wall can
        // also request an exterior junction with an existing public street.
        int ConnectGateAprons(CityGrowth city)
        {
            var g=city.Graph;
            if(city.Era<2 || city.Era>3 || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            var curtains=new CityParcelIndex();
            var portals=new List<CityStreetWallPlan.Portal>();
            var outer=CityStreetWallPlan.RoadFrontage(city,curtains,portals);
            int innerCount=portals.Count;
            portals.AddRange(outer);
            CityParcelIndex parcels=null;
            int changes=0;
            var ground=city.Site.Terrain;
            var physical=(ground as ICityRoadSurvey)?.StreetGround;
            double half=g.PavedHalfWidth(StreetClass.Lane);
            for(int index=0;index<portals.Count;index++)
            {
                var gate=portals[index];
                if(GateCourt.TrySeat(this,city,physical,curtains,ref parcels,gate,portals))
                {
                    changes++;
                    continue;
                }
                var (stem,tip,second,mate)=GateStreets(g,gate);
                if(stem==null)continue;
                parcels??=GateProperties();
                if(mate>=0)
                {
                    var offset=gate.Along*(gate.Width*.25);
                    if(SquareEnd(gate,stem,tip,out _,gate.Centre-offset))changes++;
                    if(SquareEnd(gate,second,mate,out _,gate.Centre+offset))changes++;
                    continue;
                }
                // A short waterside dead end usually starts on the street
                // just behind the wall. Move its tee along that same street,
                // preserving the gate, the road to town and the far shore.
                if(SquareEnd(gate,stem,tip,out _))changes++;
            }
            // A neighbouring door's completed approach may now be the
            // receiving street. Connect only after all throats have settled.
            for(int index=innerCount;index<portals.Count;index++)
            {
                var gate=portals[index];
                if(gate.WaterGate)continue;
                var (stem,tip,_,mate)=GateStreets(g,gate);
                if(stem==null || mate>=0 || (g.P(tip)-gate.Centre).Length>8)continue;
                parcels??=GateProperties();
                var start=g.P(tip);
                var entering=(start-g.P(stem.A==tip?stem.B:stem.A)).Normalized;
                double best=68;
                CityPoint[] route=null;
                foreach(int id in g.EdgesNear(start,start,best))
                {
                    var road=g.Edges[id];
                    if(road==stem || road.Bridge || road.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(road);var b=g.PB(road);
                    if(CityGeometry.SegmentDistance(start,a,b,out var foot)>best ||
                        Math.Max(CityPoint.Dot(a-gate.Centre,gate.Outside),
                            CityPoint.Dot(b-gate.Centre,gate.Outside))<2)continue;
                    Offer(road,CityPoint.Lerp(a,b,foot));
                    Offer(road,a);Offer(road,b);
                    // Squeeze between the curtain and the land boundary if
                    // the perpendicular route runs through the gate pier.
                    var delta=(b-a).Normalized;
                    Follow(road,delta);
                    var axis=Math.Abs(delta.X)>Math.Abs(delta.Y)?new CityPoint(1,0):new CityPoint(0,1);
                    if(Math.Abs(CityPoint.Dot(delta,axis))<.999999)Follow(road,axis);
                }
                if(route==null || !g.JoinAvenues(route,StreetClass.Lane,(byte)city.Era))continue;
                var ink=g.GateApproaches??=new HashSet<int>();
                ink.Add(stem.Id);
                for(int i=1;i<route.Length;i++)
                {
                    int at=g.FindNode(route[i],CityStreetGraph.NodeEps);
                    if(at<0)continue;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && g.Edges[id].Class<StreetClass.Expressway)ink.Add(id);
                }
                changes++;

                void Follow(StreetEdge road,CityPoint outward)
                {
                    if(CityPoint.Dot(outward,gate.Outside)<0)outward*= -1;
                    if(CityPoint.Dot(outward,gate.Outside)<.5)return;
                    var a=g.PA(road);var b=g.PB(road);
                    double d=CityPoint.Dot(b-a,outward);
                    if(Math.Abs(d)<2)return;
                    double startAt=CityPoint.Dot(a-start,outward);
                    double low=Math.Max(1.5,Math.Min(startAt,startAt+d));
                    double high=Math.Min(14,Math.Max(startAt,startAt+d));
                    if(high<low)return;
                    var side=outward.Perp;
                    if(CityPoint.Dot(a+b-start*2,side)<0)side*= -1;
                    double span=CityPoint.Dot(a+b-start*2,side)*.5;
                    if(span<8 || span>=best+1 || CityPoint.Dot(side,entering)<-.55)return;
                    CityPoint End(double offset)=>CityPoint.Lerp(a,b,(offset-startAt)/d);
                    // A land boundary can cut the receiving road obliquely.
                    // Find the last dry lane centre, including its full kerb.
                    if(!Dry(End(high)+outward*half))
                    {
                        double limit=high;
                        high=low;
                        for(int i=0;i<16;i++)
                        {
                            double test=(limit+high)*.5;
                            if(Dry(End(test)+outward*half))high=test;
                            else limit=test;
                        }
                    }
                    for(double distance=high;distance>=low;distance-=1.5)
                    {
                        var elbow=start+side*Math.Min(span*.33,Math.Max(2.5,distance))+outward*distance;
                        Offer(road,End(distance),elbow);
                        Offer(road,End(distance),start+outward*distance);
                    }
                }

                void Offer(StreetEdge road,CityPoint end,CityPoint? via=null)
                {
                    var bend=via??end;
                    double length=(bend-start).Length+(end-bend).Length;
                    if(length>=best || length<3 || (bend-start).Length<1.5 || via.HasValue && (end-bend).Length<2 ||
                        CityPoint.Dot((bend-start).Normalized,entering)<-.25 ||
                        CityPoint.Dot((bend-start).Normalized,gate.Outside)<.04 ||
                        CityPoint.Dot(end-gate.Centre,gate.Outside)<1.75 ||
                        Math.Abs(CityPoint.Dot((end-(via??start)).Normalized,(g.PB(road)-g.PA(road)).Normalized))>.64)
                        return;
                    if(!Clear(start,bend,stem,road) || via.HasValue && !Clear(bend,end,stem,road))return;
                    best=length;
                    route=via.HasValue?new[]{start,bend,end}:new[]{start,end};
                }
            }
            foreach(var gate in portals)g.KeepGateStraight(gate);
            return changes;

            bool SquareEnd(CityStreetWallPlan.Portal gate,StreetEdge stem,int tip,
                out StreetEdge replacement,CityPoint? lane=null) =>
                new GateEndSurvey(this,city,curtains,parcels,physical,gate,stem,tip,lane).TryFit(out replacement);

            bool Dry(CityPoint p) => GateGround(city,physical,p);

            bool Clear(CityPoint a,CityPoint b,StreetEdge source,StreetEdge recipient)
            {
                if(curtains.Blocked(a,b,half) || parcels.Blocked(a,b,half+.2) ||
                    g.Reserves?.Blocked(a,b,half+.2)==true)return false;
                foreach(int id in g.EdgesNear(a,b,half+7))
                {
                    var e=g.Edges[id];
                    if(e==source || e==recipient)continue;
                    var p=g.PA(e);var q=g.PB(e);
                    double width=half+g.PavedHalfWidth(e.Class);
                    if(CityGeometry.Intersect(a,b,p,q,out _,out _) ||
                        CityGeometry.SegmentDistance(a,p,q,out _)<width ||
                        CityGeometry.SegmentDistance(b,p,q,out _)<width ||
                        CityGeometry.SegmentDistance(p,a,b,out _)<width ||
                        CityGeometry.SegmentDistance(q,a,b,out _)<width)return false;
                }
                var normal=(b-a).Normalized.Perp*half;
                int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length*2));
                for(int i=0;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/steps);
                    if(!Dry(p) || !Dry(p+normal) || !Dry(p-normal))return false;
                }
                return true;
            }
        }

        bool FixedGateStreet(StreetEdge edge,CityStreetGraph g)
        {
            if(edge.Bridge || edge.Class>=StreetClass.Expressway ||
               g.GateApproaches?.Contains(edge.Id)==true || SurveyedOutlet(edge.Id,out _) ||
               FarmApproach(edge.Id,out _))return true;
            foreach(var span in Bridges)if(span.Edge==edge.Id)return true;
            return false;
        }

        static bool ClearGateGround(CityGrowth city,ICityGroundLimits physical,CityParcelIndex curtains,
            CityParcelIndex parcels,CityPoint join,CityPoint end,double half)
        {
            if(curtains.Blocked(join,end,half) || parcels.Blocked(join,end,half+.12) ||
                city.Graph.Reserves?.Blocked(join,end,half+.12)==true)return false;
            var side=(end-join).Normalized.Perp*half;
            int steps=Math.Max(1,(int)Math.Ceiling((end-join).Length*2));
            for(int i=0;i<=steps;i++)
            {
                var p=CityPoint.Lerp(join,end,(double)i/steps);
                if(!GateGround(city,physical,p) || !GateGround(city,physical,p+side) || !GateGround(city,physical,p-side))return false;
            }
            return true;
        }

        // Each local survey checks a complete route before changing the
        // street graph. The temporary state belongs to one mouth only.
        // Original directions, classes and construction dates are restored
        // by the three graph operations above.
        struct GateEndSurvey
        {
            readonly CityLayout layout;
            readonly CityGrowth city;
            readonly CityStreetGraph g;
            readonly CityParcelIndex curtains,parcels;
            readonly ICityGroundLimits physical;
            readonly CityStreetWallPlan.Portal gate;
            readonly StreetEdge stem;
            readonly int tip;
            readonly CityPoint c,axis,at,outward;
            readonly double width;
            readonly bool longTail;
            CityPoint old;
            StreetEdge arm;
            int source;
            List<StreetEdge> pieces;

            public GateEndSurvey(CityLayout layout,CityGrowth city,CityParcelIndex curtains,
                CityParcelIndex parcels,ICityGroundLimits physical,CityStreetWallPlan.Portal gate,
                StreetEdge stem,int tip,CityPoint? lane)
            {
                this.layout=layout;
                this.city=city;
                this.curtains=curtains;
                this.parcels=parcels;
                this.physical=physical;
                this.gate=gate;
                this.stem=stem;
                this.tip=tip;
                g=city.Graph;
                c=lane??gate.Centre;
                axis=gate.Outside;
                source=stem.A==tip?stem.B:stem.A;
                old=g.P(source);
                at=g.P(tip);
                outward=(at-old).Normalized;
                width=g.PavedHalfWidth(stem.Class);
                longTail=(old-c).Length>26;
                arm=stem;
                pieces=null;
            }

            bool Protected(StreetEdge edge)=>layout.FixedGateStreet(edge,g);

            bool TraceEntrance()
            {
                // A survey split a metre inside the portal is not a new
                // intersection. Trace back to the original tee, but never
                // remove another road, an abutment or an older approach.
                // Keep the occupied stretch of a long street. Its last
                // 24 metres are enough to turn before the arch, and the
                // cut is made only after both new arms have passed survey.
                if(longTail)
                {
                    old=at-outward*(24+CityPoint.Dot(at-c,outward));
                    if((old-g.P(source)).Length<1 || g.FindNode(old,CityStreetGraph.NodeEps)>=0)return false;
                }
                while(!longTail && g.Degree(source)==2)
                {
                    StreetEdge prior=null;
                    foreach(int id in g.Nodes[source].Edges)
                        if(id!=arm.Id && g.Edges[id].Alive){prior=g.Edges[id];break;}
                    if(prior==null || Protected(prior) || prior.Class!=stem.Class ||
                        prior.Era!=stem.Era || prior.Born!=stem.Born || (pieces?.Count??0)>=6)return false;
                    int from=prior.A==source?prior.B:prior.A;
                    var p=g.P(from);
                    if((p-c).Length>26 || CityPoint.Dot((old-p).Normalized,outward)<.94)return false;
                    (pieces??=new List<StreetEdge>(2)).Add(prior);
                    source=from;old=p;arm=prior;
                }
                return (longTail || g.Degree(source)>=3) && CityPoint.Dot(old-c,axis)<=-.08;
            }

            public bool TryFit(out StreetEdge replacement)
            {
                replacement=null;
                if(gate.Width<2*width+.12 || Protected(stem) ||
                   Math.Abs(CityPoint.Dot(outward,gate.Along))<1e-6 &&
                   Math.Abs(CityPoint.Dot(at-c,gate.Along))<.01)return false;
                if(!TraceEntrance())return false;
                double reach=CityPoint.Dot(at-c,axis);
                // An intersecting highway, bridge or a road across the block
                // is not a substitute for the original connected ring.
                double least=gate.WaterGate?.18:Math.Clamp(reach,.12,2.65);
                double landing=gate.WaterGate?Math.Clamp(reach,2.65,6):Math.Max(2.65,reach);
                var ring=Frontage(out var join,out var common);
                if(ring!=null)
                {
                    // Leave a stone sill beyond the outer face where the dry
                    // bank permits. Never extend a street into the water.
                    double apron=landing;
                    for(;;)
                    {
                        var end=c+axis*apron;
                        if(Fits(join,end,ring))
                        {
                            replacement=g.SquareGateTee(stem,tip,pieces,ring,join,end,c);
                            if(common!=null)
                            {
                                var ink=g.GateApproaches??=new HashSet<int>();
                                ink.UnionWith(common);
                                int tee=g.FindNode(join,CityStreetGraph.NodeEps);
                                foreach(int id in g.Nodes[tee].Edges)
                                    if(g.Edges[id].Alive && g.Edges[id].Class<StreetClass.Expressway)ink.Add(id);
                            }
                            return true;
                        }
                        if(apron<=least)break;
                        apron=Math.Max(least,apron-.5);
                    }
                    if(!longTail && pieces==null && (ring.A==source || ring.B==source) &&
                        JoinLanes(ring,join,c+axis*landing,out replacement))return true;
                }
                // Some gates face a fork with no continuous ring street.
                // Retain that junction and put the turn inside the city.
                // Check the full paved width through the bend and the sill.
                double distance=CityPoint.Dot(c-old,axis);
                // A Y right under the arch has no length left to turn.
                // Fit both arms together behind the inner face, allowing
                // for a curved public street which crowds the deeper fork.
                if(!longTail && pieces==null && distance<5.5 && g.Degree(source)==3)
                for(double depth=Math.Max(1.85,distance);;depth=Math.Max(1.85,depth-.5))
                {
                    var fork=c-axis*depth;
                    if((fork-old).Length<=width+1.1 && g.FindNode(fork,CityStreetGraph.NodeEps)<0 &&
                        ClearFork(fork))
                    {
                        for(double d=landing;;d=Math.Max(least,d-.5))
                        {
                            var end=c+axis*d;
                            if(ClearArm(fork,end,stem.Class))
                            {
                                replacement=g.RefitGateFork(source,stem,fork,end);
                                return true;
                            }
                            if(d<=least)break;
                        }
                    }
                    if(depth<=1.85)break;
                }
                double setback=Math.Min(distance*.52,Math.Max(3.2,width*1.1));
                if(setback<1.78)return false;
                // A very short approach can turn just inside the jamb.
                // Longer ones keep a full forecourt clear of the bend.
                if(distance<5)setback=Math.Min(setback,1.8);
                var bend=c-axis*setback;
                var dir=(bend-old).Normalized;
                if((bend-old).Length<width*.55 || CityPoint.Dot(dir,axis)<.46 ||
                    CityPoint.Dot(dir,outward)<.8 || !FitsTurn(old,bend,dir))return false;
                for(double d=landing;;d=Math.Max(least,d-.5))
                {
                    var end=c+axis*d;
                    if(FitsTurn(bend,end,dir))
                    {
                        replacement=g.SquareGateTee(stem,tip,pieces,null,bend,end,c,source,longTail?old:(CityPoint?)null);
                        return true;
                    }
                    if(d<=least)return false;
                }
            }

            // Two parallel stubs from the same junction can already share
            // the entire pavement. Merge them on the inside of the wall.
            // Both incoming lanes keep their origins, widths and ages.
            bool JoinLanes(StreetEdge ring,CityPoint join,CityPoint end,out StreetEdge exit)
            {
                exit=null;
                int side=ring.A==source?ring.B:ring.A;
                var start=g.P(side);
                if((start-old).Length>width+.2 || (start-old).Length<1 || !FitsGround(join,end))return false;
                var fork=CityPoint.Lerp(join,c,gate.Compact?.45:.27);
                if((fork-c).Length<3.2 || g.FindNode(fork,CityStreetGraph.NodeEps)>=0 ||
                    !FitsGround(old,fork))return false;
                foreach(int k in g.Nodes[side].Edges)
                {
                    var road=g.Edges[k];
                    if(!road.Alive || road==ring || Protected(road))continue;
                    int node=road.A==side?road.B:road.A;
                    double half=g.PavedHalfWidth(road.Class);
                    if(g.Degree(node)!=1 || (start-old).Length>half+.2)continue;
                    var p=g.P(node);
                    if(CityPoint.Dot(p-c,axis)>=0 || (p-start).Length>12 ||
                        CityGeometry.SegmentDistance(p,old,at,out _)>width ||
                        CityPoint.Dot((p-start).Normalized,outward)<.94 || !FitsGround(start,fork,half))continue;
                    bool clear=true;
                    foreach(int j in g.EdgesNear(join,end,14))
                    {
                        var e=g.Edges[j];
                        if(e==stem || e==ring || e==road)continue;
                        var a=g.PA(e);var b=g.PB(e);
                        if(CityGeometry.Intersect(start,fork,a,b,out double s,out _) && s>1e-6 ||
                           CityGeometry.Intersect(old,fork,a,b,out double t,out _) && t>1e-6 ||
                           CityGeometry.Intersect(fork,end,a,b,out _,out _)){clear=false;break;}
                        if(!e.Bridge && e.Class<StreetClass.Expressway &&
                           (e.A==side || e.B==side || e.A==source || e.B==source || CornerLink(e)) &&
                           Math.Max(CityPoint.Dot(a-join,axis),CityPoint.Dot(b-join,axis))<width)continue;
                        double kerb=g.PavedHalfWidth(e.Class);
                        if(TooClose(start,fork,a,b,half+kerb) || TooClose(old,fork,a,b,width+kerb) ||
                           TooClose(fork,end,a,b,width+kerb)){clear=false;break;}
                    }
                    if(!clear)continue;
                    exit=g.MergeGateLanes(stem,tip,source,road,side,fork,end,c);
                    return true;
                }
                return false;
            }

            bool ClearFork(CityPoint fork)
            {
                CityPoint first=default;
                foreach(int k in g.Nodes[source].Edges)
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e==stem)continue;
                    if(Protected(e))return false;
                    int node=e.A==source?e.B:e.A;
                    var far=g.P(node);
                    var foot=CityStreetGraph.GateForkElbow(old,far);
                    if(foot.HasValue)
                    {
                        far=foot.Value;
                        if(g.FindNode(far,CityStreetGraph.NodeEps)>=0)return false;
                    }
                    var dir=(far-fork).Normalized;
                    if((far-fork).Length<1.5 || CityPoint.Dot(dir,axis)>.1 ||
                        CityPoint.Dot(dir,first)>.68 || CityPoint.Dot(dir,(far-old).Normalized)<.8 ||
                        !ClearArm(far,fork,e.Class,node))return false;
                    first=dir;
                }
                return true;
            }

            bool ClearArm(CityPoint from,CityPoint to,StreetClass kind,int node=-1)
            {
                double half=g.PavedHalfWidth(kind);
                if(!FitsGround(from,to,half))return false;
                foreach(int id in g.EdgesNear(from,to,half+7))
                {
                    var e=g.Edges[id];
                    if(e.A==source || e.B==source)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(CityGeometry.Intersect(from,to,a,b,out double t,out _) && t>1e-6)return false;
                    if(e.A==node || e.B==node)
                    {
                        var other=(g.P(e.A==node?e.B:e.A)-from).Normalized;
                        if(e.Bridge || e.Class>=StreetClass.Expressway ||
                            CityPoint.Dot((to-from).Normalized,other)>Math.Max(.92,CityPoint.Dot((old-from).Normalized,other)))return false;
                        continue;
                    }
                    double gap=half+g.PavedHalfWidth(e.Class);
                    double after=Spacing(from,to);
                    if(after>=gap)continue;
                    if(e.Bridge || e.Class>=StreetClass.Expressway)return false;
                    // The arms can meet the same paved junction in
                    // different fragments. Do not enlarge its overlap.
                    // A sampling point on the same street can be just
                    // beyond the junction. Its cap already shares the
                    // first lane width; the altered arm must leave it.
                    if(node>=0 && after<gap && CityGeometry.SegmentDistance(to,a,b,out _)>=
                        Math.Max(half,g.PavedHalfWidth(e.Class))+.12 && SharesCorner(node,e,from,to))continue;
                    if(after+.001<Spacing(old,node<0?at:from))
                    {
                        // A road already feeding this very fork can
                        // share its flared paving, never its centreline.
                        bool feeds=false;
                        foreach(int k in g.Nodes[source].Edges)
                        {
                            var arm=g.Edges[k];
                            if(!arm.Alive || arm==stem)continue;
                            int other=arm.A==source?arm.B:arm.A;
                            if(other==e.A || other==e.B || SharesCorner(other,e,g.P(other),to)){feeds=true;break;}
                        }
                        // The two kerbs can merge at the same paved mouth. Their
                        // centre lines must still clear the running lanes.
                        if(!feeds || after<Math.Max(g.RoadHalfWidth(kind),g.RoadHalfWidth(e.Class))+.05)return false;
                    }

                    double Spacing(CityPoint p,CityPoint q)=>Math.Min(
                        Math.Min(CityGeometry.SegmentDistance(p,a,b,out _),CityGeometry.SegmentDistance(q,a,b,out _)),
                        Math.Min(CityGeometry.SegmentDistance(a,p,q,out _),CityGeometry.SegmentDistance(b,p,q,out _)));
                }
                return true;
            }

            bool SharesCorner(int fromNode,StreetEdge street,CityPoint from,CityPoint to)
            {
                foreach(int id in g.Nodes[fromNode].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class!=street.Class)continue;
                    int other=e.A==fromNode?e.B:e.A;
                    if(other!=street.A && other!=street.B)continue;
                    var mid=g.P(other);
                    var far=g.P(street.A==other?street.B:street.A);
                    if((mid-from).Length<=g.PavedHalfWidth(street.Class)*1.5 &&
                       CityPoint.Dot((far-mid).Normalized,(mid-from).Normalized)>.88 &&
                       CityPoint.Dot((far-mid).Normalized,(to-from).Normalized)<.72)return true;
                }
                return false;
            }

            bool CornerLink(StreetEdge street)
            {
                foreach(int k in g.Nodes[source].Edges)
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e.Bridge || e==arm || e.Class>=StreetClass.Expressway)continue;
                    int other=e.A==source?e.B:e.A;
                    if(other==street.A || other==street.B)return true;
                }
                return false;
            }

            bool FitsTurn(CityPoint from,CityPoint to,CityPoint dir)
            {
                if(!FitsGround(from,to))return false;
                foreach(int k in g.EdgesNear(from,to,width+7))
                {
                    var e=g.Edges[k];
                    if(e==stem || pieces?.Contains(e)==true)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(CityGeometry.Intersect(from,to,a,b,out double t,out _) && t>1e-6)return false;
                    if(!longTail && (e.A==source || e.B==source) && e.Class<StreetClass.Expressway && !e.Bridge &&
                        CityPoint.Dot((g.P(e.A==source?e.B:e.A)-old).Normalized,dir)<.50)continue;
                    double gap=width+g.PavedHalfWidth(e.Class);
                    // A short block can begin within an existing junction's
                    // paved overlap. Only allow a step out of that overlap
                    // if its entire length increases the separation.
                    if(!e.Bridge && e.Class<StreetClass.Expressway &&
                        CityGeometry.SegmentDistance(old,a,b,out _)<gap &&
                        CityGeometry.SegmentDistance(from,a,b,out double at)<gap &&
                        CityPoint.Dot(from-CityPoint.Lerp(a,b,at),to-from)>.01)continue;
                    if(!longTail && !e.Bridge && e.Class<StreetClass.Expressway &&
                        CityGeometry.SegmentDistance(old,a,b,out var before)<gap &&
                        CityGeometry.SegmentDistance(to,a,b,out _)>(old-CityPoint.Lerp(a,b,before)).Length &&
                        CornerLink(e) && Math.Min(CityGeometry.SegmentDistance(a,from,to,out _),
                            CityGeometry.SegmentDistance(b,from,to,out _))>Math.Min(width,g.PavedHalfWidth(e.Class)))continue;
                    if(!e.Bridge && e.Class<StreetClass.Expressway)gap=g.RoadHalfWidth(e.Class)+g.RoadHalfWidth(stem.Class)+.05;
                    if(TooClose(from,to,a,b,gap))return false;
                }
                return true;
            }

            // Trace the actual connected frontage. A side alley, a
            // stagger or a curve sampling point can split a junction
            // several times. Do not jump a parallel street, bridge,
            // reserved approach or the next block in search of a tee.
            StreetEdge Frontage(out CityPoint join,out List<int> common)
            {
                common=null;
                var behind=c-axis*26;
                join=default;
                StreetEdge best=null;
                double closest=26;
                // A later belt can share the paving of an older
                // boulevard for a block. In that case use it all the
                // way from the old junction, never cut across a plot.
                if(longTail && g.Degree(source)<3)return null;
                var start=g.P(source);
                double limit=26+(longTail?(old-start).Length:0);
                var search=new List<(int Node,double Walk,int Parent,int Via)>(8){(source,0,-1,-1)};
                int chosen=-1;
                for(int n=0;n<search.Count && n<24;n++)
                {
                    var (node,walk,_,_)=search[n];
                    foreach(int k in g.Nodes[node].Edges)
                    {
                        var e=g.Edges[k];
                        if(!e.Alive || e==arm || Protected(e))continue;
                        int next=e.A==node?e.B:e.A;
                        var a=g.P(node);var b=g.P(next);
                        var delta=b-a;
                        if(CityGeometry.Intersect(c,behind,a,b,out double t,out double u))
                        {
                            double depth=26*t;
                            bool stagger=depth+CityPoint.Dot(old-c,axis)<=width;
                            if(depth<width+1.1 || depth>=closest || walk+delta.Length*u>limit ||
                                Math.Abs(CityPoint.Dot(delta.Normalized,axis))>(stagger?.81:.55))continue;
                            var hit=CityPoint.Lerp(c,behind,t);
                            if((hit-old).Length>(longTail?26:24))continue;
                            if(longTail && (a-c).Length>28)continue;
                            best=e;join=hit;closest=depth;chosen=n;
                            continue;
                        }
                        double distance=walk+delta.Length;
                        if(distance>limit || CityPoint.Dot(b-c,axis)>-.08)continue;
                        if(longTail && (e.Class<StreetClass.Street ||
                            CityGeometry.SegmentDistance(b,start,at,out _)>width+
                                g.PavedHalfWidth(e.Class)+.5))continue;
                        if(!longTail && (b-old).Length>24)continue;
                        int i=0;
                        while(i<search.Count && search[i].Node!=next)i++;
                        if(i==search.Count)search.Add((next,distance,n,k));
                        else if(i>n && distance<search[i].Walk)search[i]=(next,distance,n,k);
                    }
                }
                if(best!=null && stem.Class>=StreetClass.Arterial)
                {
                    common=new List<int>();
                    for(int n=chosen;n>0;n=search[n].Parent)common.Add(search[n].Via);
                }
                return best;
            }

            bool Fits(CityPoint join,CityPoint end,StreetEdge ring)
            {
                if(!FitsGround(join,end))return false;
                foreach(int i in g.EdgesNear(join,end,width+7))
                {
                    var e=g.Edges[i];
                    if(e==stem || e==ring || pieces?.Contains(e)==true)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(CityGeometry.Intersect(join,end,a,b,out double t,out _) && t>1e-6)return false;
                    // The intersecting street already occupies the junction.
                    // Reject any other pavement entering the new throat.
                    double gap=width+g.PavedHalfWidth(e.Class);
                    // At a shared junction the next fragment is
                    // part of the same carriageway through the tee.
                    // Its centre must remain behind the outer kerb.
                    int shared=e.A==ring.A || e.A==ring.B ? e.A :
                        e.B==ring.A || e.B==ring.B ? e.B : -1;
                    if(shared>=0 && e.Class<StreetClass.Expressway && !e.Bridge &&
                        ((g.P(shared)-join).Length<=width || g.Degree(shared)==2 && e.Class==ring.Class) &&
                        Math.Abs(CityPoint.Dot((b-a).Normalized,axis))<.55 &&
                        Math.Max(CityPoint.Dot(a-join,axis),CityPoint.Dot(b-join,axis))<
                            Math.Min(width,g.PavedHalfWidth(e.Class))*.50)continue;
                    if((e.A==source || e.B==source) && e.Class<StreetClass.Expressway &&
                        !e.Bridge && CityPoint.Dot((g.P(e.A==source?e.B:e.A)-old).Normalized,axis)<-.65)continue;
                    // Give a curved corner room for its flare. Where the
                    // paving already overlaps at the receiving junction
                    // the new arm must diverge and clear the other kerb.
                    double throat=g.PavedHalfWidth(ring.Class)+width+.05;
                    if(!e.Bridge && e.Class<StreetClass.Expressway &&
                        CityGeometry.SegmentDistance(join,a,b,out var along)<gap &&
                        CityPoint.Dot(join-CityPoint.Lerp(a,b,along),axis)>-width*.5 &&
                        (Math.Abs(CityPoint.Dot((b-a).Normalized,axis))<.68 || (b-a).Length<g.PavedHalfWidth(e.Class)))
                        throat+=width*.75;
                    var start=join+axis*Math.Min((end-join).Length,throat);
                    if(TooClose(start,end,a,b,gap))return false;
                }
                return true;
            }

            // The segment intersection has already been excluded. Check all
            // four projections so a long parallel road cannot slip through.
            static bool TooClose(CityPoint a,CityPoint b,CityPoint p,CityPoint q,double gap) =>
                CityGeometry.SegmentDistance(a,p,q,out _)<gap ||
                CityGeometry.SegmentDistance(b,p,q,out _)<gap ||
                CityGeometry.SegmentDistance(p,a,b,out _)<gap ||
                CityGeometry.SegmentDistance(q,a,b,out _)<gap;

            bool FitsGround(CityPoint join,CityPoint end,double half=0) =>
                ClearGateGround(city,physical,curtains,parcels,join,end,half>0?half:width);
        }
    }
}
