using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetWallPlan
    {
        // Keep the regional road survey light after the city view is evicted.
        // A separate index is essential: a wall can be breached, whereas a
        // building must still obstruct a local footpath after a siege.
        public static IReadOnlyList<Portal> RoadFrontage(CityGrowth city,CityParcelIndex curtains) =>
            RoadFrontage(city,curtains,null);

        internal static IReadOnlyList<Portal> RoadFrontage(CityGrowth city,CityParcelIndex curtains,
            List<Portal> inner)
        {
            IReadOnlyList<Portal> entries=Array.Empty<Portal>();
            foreach(var ring in Build(city,true))
            {
                if(ring.Rank==0)entries=ring.Portals;
                else if(ring.Rank>0)inner?.AddRange(ring.Portals);
                double radius=ring.Timber?.32:ring.Wall.Era>=3?2.28:1.88;
                foreach(var s in ring.Spans)
                {
                    if(s.Gate>=0)continue;
                    curtains.Add(new[]{s.Trace(0,-radius),s.Trace(0,radius),s.Trace(1,radius),s.Trace(1,-radius)});
                }
                foreach(var gate in ring.Portals)
                {
                    double post=ring.Timber?.49*gate.Width/5.5:gate.Compact?.63:2.46;
                    double depth=ring.Timber?.94:gate.Compact?1.8:3.8;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var at=gate.Centre+gate.Along*(sign*(gate.Width*.5+post));
                        curtains.Add(CityGeometry.Quad(at,gate.Along,post,depth));
                    }
                }
            }
            return entries;
        }

        // The road axis, not the wall normal, is the path a traveller
        // follows. A wet sample must actually lie on a surveyed bridge.
        internal static bool LandExit(CityStreetGraph g,ICityTerrain terrain,CityPoint at,
            CityPoint axis,CityPoint outside,ref List<CityBridge> spans) =>
            LandExit(g,terrain,at,axis,outside,ref spans,out _);

        static bool LandExit(CityStreetGraph g,ICityTerrain terrain,CityPoint at,
            CityPoint axis,CityPoint outside,ref List<CityBridge> spans,out bool needsDeck)
        {
            needsDeck=false;
            var ground=(terrain as ICityRoadSurvey)?.StreetGround??terrain;
            if(ground==null)return true;
            if(CityPoint.Dot(axis,outside)<0)axis*=-1;
            for(int d=0;d<=18;d+=2)
            {
                var p=at+axis*d;
                if(!ground.IsWater(p.X,p.Y))
                {
                    if(ground.IsSteep(p.X,p.Y))return false;
                    continue;
                }
                spans??=CityBridgeSurvey.Build(g,g.PlanEra);
                bool onBridge=false;
                foreach(var span in spans)
                    if(span.Class<StreetClass.Expressway && Math.Abs(CityPoint.Dot(axis,span.Axis))>.96 &&
                       CityGeometry.SegmentDistance(p,span.Start,span.End,out _)<.45)
                    {onBridge=true;break;}
                if(!onBridge)return false;
                needsDeck=true;
            }
            return true;
        }

        // The civic survey fixes the masonry before the last empty trunk
        // arms are trimmed. Keep only the crossings that depended on a deck,
        // so retiring one cannot leave a ceremonial exit into open water.
        List<(double station,CityPoint at,CityPoint axis,CityPoint outside)> bridgeExits;

        internal void CheckBridgeExits(CityStreetGraph streets,ICityTerrain terrain,List<CityBridge> decks)
        {
            if(bridgeExits==null || Wall.PublishedAt!=streets.Generation)return;
            foreach(var exit in bridgeExits)
            {
                if(LandExit(streets,terrain,exit.at,exit.axis,exit.outside,ref decks))continue;
                // Stations still refer to the original perimeter, before
                // the finished courses replaced arcs with straight chords.
                for(int i=0;i<Portals.Count;i++)
                {
                    var p=Portals[i];
                    double d=Math.Abs(p.Station-exit.station);
                    if(p.WaterGate || Math.Min(d,vertex[vertex.Length-1]-d)>p.HalfArc+.001)continue;
                    Portals[i]=new Portal(p.Centre,p.Along,p.Outside,p.Station,p.Section,p.Width,p.HalfArc,true,true);
                }
            }
        }

        readonly struct Cut
        {
            public readonly double Station, Radius, Paving;
            public readonly CityPoint At, Axis, A, B;
            public readonly int Edge;
            public readonly bool WaterGate;
            public Cut(double station,double radius,CityPoint at=default,CityPoint axis=default,double paving=0,
                int edge=-1,CityPoint a=default,CityPoint b=default,bool waterGate=false)
            { Station=station; Radius=radius; At=at; Axis=axis; Paving=paving; Edge=edge; A=a; B=b; WaterGate=waterGate; }
        }

        // The road graph can grow long after the surveyor marked the gates.
        // Work in metres around the actual wall, including both shores of a
        // bridge and secondary enclosures. Never mutate the historical graph.
        List<Cut> SurveyPortals(CityStreetGraph streets,ICityTerrain terrain)
        {
            var outline=Wall.Outline;
            List<CityBridge> decks=null;
            bool DryExit(double station,CityPoint at,CityPoint axis,CityPoint outside)
            {
                if(!LandExit(streets,terrain,at,axis,outside,ref decks,out bool needsDeck))return false;
                if(needsDeck)(bridgeExits??=new()).Add((station,at,axis,outside));
                return true;
            }
            var requests=new List<Cut>(Wall.Gates.Count+4);
            for(int i=0;i<outline.Count;i++)
            {
                var p=outline[i];
                var q=outline[(i+1)%outline.Count];
                double length=vertex[i+1]-vertex[i];
                if(length<1e-6)continue;
                var along=(q-p)*(1/length);
                foreach(int id in streets.EdgesNear(p,q,CityStreetGraph.NodeEps))
                {
                    var road=streets.Edges[id];
                    if(road.Class>=StreetClass.Expressway)continue;
                    var a=streets.PA(road);
                    var b=streets.PB(road);
                    var line=b-a;
                    double metres=line.Length;
                    if(metres<1e-6)continue;
                    var axis=line*(1/metres);
                    double skew=Math.Abs(CityPoint.Cross(axis,along));
                    if(skew<1e-7)continue;
                    // The street graph snaps intersections to an existing node.
                    // Use a small tolerance for roundoff at the resulting end.
                    double den=CityPoint.Cross(line,q-p);
                    double t=CityPoint.Cross(p-a,q-p)/den;
                    double u=CityPoint.Cross(p-a,line)/den;
                    if(t< -1e-8 || t>1+1e-8 || u< -1e-8 || u>1+1e-8)continue;
                    var at=CityPoint.Lerp(a,b,t);
                    bool onVertex=Math.Min(u,1-u)*length<.001;
                    if(Math.Min(t,1-t)*metres<.001)
                    {
                        int node=t<.5?road.A:road.B;
                        if(!Enters(streets,node,p,q,at,onVertex))continue;
                    }
                    else if(onVertex && CityGeometry.Contains(outline,at-axis*.01)==
                        CityGeometry.Contains(outline,at+axis*.01))continue;

                    Require(a,b,id,streets.PavedHalfWidth(road.Class),u);
                }
                for(int k=0;k<Wall.VillageRoads.Length;k++)
                {
                    var r=Wall.VillageRoads[k];
                    if(CityGeometry.Intersect(r.A,r.B,p,q,out _,out var u))
                        Require(r.A,r.B,-2-k,r.HalfWidth,u);
                }

                void Require(CityPoint a,CityPoint b,int id,double half,double u)
                {
                    var at=CityPoint.Lerp(p,q,u);
                    var axis=(b-a).Normalized;
                    double skew=Math.Abs(CityPoint.Cross(axis,along));
                    // Cover the paved shoulders at the actual crossing angle.
                    // Allow for open door leaves and the depth of the jamb.
                    // Limit widening for a grazing road nearly on the rampart.
                    // Preserve an actual through street with a shallow
                    // wicket, never a ceremonial gate facing a sea cliff.
                    double station=Wrap(vertex[i]+u*length);
                    bool waterGate=!DryExit(station,at,axis,along.Perp*winding);
                    double depth=Timber?.94:waterGate?1.8:3.8;
                    double clearance=(half+.44+depth*Math.Abs(CityPoint.Dot(along,axis)))/Math.Max(.35,skew);
                    double radius=Math.Min(Timber?5.8:8.5,Math.Max(waterGate?half+.52:HalfGate,clearance));
                    // At a corner, metres measured on the old wall can
                    // overestimate the clear width of the straight chord.
                    // Test both shoulders against the finite approach.
                    double limit=Math.Min(Length*.19,Timber?7.3:9.25);
                    while(radius<limit)
                    {
                        if(CityGeometry.SegmentDistance(At(station-radius),a,b,out _)>=half+.24 &&
                            CityGeometry.SegmentDistance(At(station+radius),a,b,out _)>=half+.24)break;
                        radius=Math.Min(radius+.35,limit);
                    }
                    requests.Add(new Cut(station,radius,at,axis,half,id,a,b,waterGate));
                }
            }

            // An entrance may be laid out before a regional trade road reaches
            // it. Preserve such marks, but never let one suppress a real crossing.
            foreach(var mark in Wall.Gates)
            {
                double best=double.MaxValue, station=0;
                for(int k=0;k<outline.Count;k++)
                {
                    double d=CityGeometry.SegmentDistance(mark,outline[k],outline[(k+1)%outline.Count],out var u);
                    if(d>=best)continue;
                    best=d;
                    station=Wrap(vertex[k]+u*(vertex[k+1]-vertex[k]));
                }
                bool claimed=false;
                foreach(var cut in requests)
                {
                    double d=Math.Abs(cut.Station-station);
                    if(Math.Min(d,Length-d)<(Timber?10:24)){claimed=true;break;}
                }
                if(!claimed)
                {
                    var outside=(At(station+.1)-At(station-.1)).Normalized.Perp*winding;
                    if(DryExit(station,At(station),outside,outside))
                        requests.Add(new Cut(station,HalfGate));
                }
            }
            if(requests.Count==0)return requests;

            // Put the seam inside the longest uninterrupted stretch. Several
            // half-edges can describe the same crossing, even at vertex zero.
            requests.Sort((a,b)=>a.Station.CompareTo(b.Station));
            int first=0;
            double gap=double.MinValue;
            for(int i=0;i<requests.Count;i++)
            {
                var a=requests[(i+requests.Count-1)%requests.Count];
                var b=requests[i];
                double free=b.Station-a.Station+(i==0?Length:0)-a.Radius-b.Radius;
                if(free>gap){gap=free;first=i;}
            }
            // If a channel lies behind a projecting corner the return may
            // not be bevelled into a straight dry line. In that case retain
            // the two real crossings as compact, road-normal wickets. Never
            // span the entire hairpin with a single gate parallel to the road.
            var paired=TwinWickets(requests,streets);
            var cuts=new List<Cut>(requests.Count);
            double start=0,end=0;
            for(int n=0;n<requests.Count;n++)
            {
                int i=(first+n)%requests.Count;
                var cut=requests[i];
                double s=cut.Station+(i<first?Length:0);
                double lo=s-cut.Radius, hi=s+cut.Radius;
                // Merge only doorways which would overlap. A compact jamb can
                // separate neighbouring streets too close for two great towers.
                if(n==0 || lo>end+(Timber?.65:1.1))
                {
                    if(n>0)cuts.Add(new Cut(Wrap((start+end)*.5),(end-start)*.5));
                    start=lo; end=hi;
                }
                else { start=Math.Min(start,lo);end=Math.Max(end,hi); }
            }
            cuts.Add(new Cut(Wrap((start+end)*.5),(end-start)*.5));
            for(int i=0;i<cuts.Count;i++)
            {
                var cut=cuts[i];
                if(paired!=null && AddWicket(paired,cut))continue;
                double radius=Math.Min(cut.Radius,Length*.20);
                var left=At(cut.Station-radius);
                var right=At(cut.Station+radius);
                var along=(right-left).Normalized;
                if(along.Length<.9)continue;
                var centre=(left+right)*.5;
                double width=(right-left).Length;
                bool waterGate=false;
                foreach(var request in requests)
                {
                    double d=Math.Abs(request.Station-cut.Station);
                    if(request.WaterGate && Math.Min(d,Length-d)<=radius+.001){waterGate=true;break;}
                }
                bool compact=waterGate || width>(Timber?9:13);
                // A single grazing street can cross the same dry headland
                // twice. A merged opening would span the water in between.
                if(!DryThreshold(left,right,terrain) &&
                    BankWickets(streets,terrain,requests,cuts,i,waterGate))continue;
                for(int j=0;j<cuts.Count && !compact;j++)
                {
                    if(j==i)continue;
                    double d=Math.Abs(cut.Station-cuts[j].Station);
                    compact=Math.Min(d,Length-d)<radius+cuts[j].Radius+(Timber?3:15);
                }
                if(SquareThreshold(streets,terrain,requests,cuts,i,compact,waterGate,ref decks,out var straight))
                {
                    Portals.Add(straight);
                    continue;
                }
                // At a fork, two entries can share a throat while one jamb
                // has no room to turn. Borrow up to a pier and a return from
                // each side. Reserve half of every free gap for the opposite
                // gate, including across the ring seam. Never spend that
                // allowance unless the replacement clears both approaches.
                if(!FitThreshold(streets,requests,cut.Station,radius,terrain,ref centre,ref along,ref width,ref compact)
                    && Timber && width>2*HalfGate)
                {
                    double room=Math.Min(Length*.20,radius+2.1);
                    for(int j=0;j<cuts.Count;j++)
                    {
                        if(i==j)continue;
                        double d=Math.Abs(cut.Station-cuts[j].Station);
                        double free=Math.Min(d,Length-d)-cuts[j].Radius-radius;
                        room=Math.Min(room,radius+(free-.8)*.5);
                    }
                    if(room>radius+.3)
                    {
                        var l=At(cut.Station-room);var r=At(cut.Station+room);
                        var t=(r-l).Normalized;var c=(r+l)*.5;var w=(r-l).Length;
                        if(w>1 && FitThreshold(streets,requests,cut.Station,room,terrain,ref c,ref t,ref w,ref compact))
                        {radius=room;centre=c;along=t;width=w;}
                    }
                }
                Portals.Add(new Portal(centre,along,along.Perp*winding,cut.Station,
                    SectionAt(centre),width,radius,compact,waterGate));
            }
            Portals.Sort((a,b)=>a.Station.CompareTo(b.Station));
            return requests;
        }

        // Where a skew road needs a projecting gateway, give the wall a
        // short shoulder. Its two bends share the turn instead of leaving a
        // sharp corner (or a gap in the parapet) against the straight jamb.
        static CityPoint Shoulder(CityPoint foot,CityPoint tie,CityPoint tangent)
        {
            var v=tie-foot;
            double length=v.Length;
            if(length<4.2 || CityPoint.Dot(v,tangent)>.66*length)return foot;
            return foot+(v.Normalized+tangent).Normalized*Math.Min(3.6,.30*length);
        }

        // An isolated road or bridge has a fixed bearing. Seat the portal at
        // its real crossing and ease the adjacent curtain back to the historic
        // outline. A wide enough oblique opening alone is not a square entry.
        bool SquareThreshold(CityStreetGraph g,ICityTerrain terrain,List<Cut> roads,List<Cut> openings,
            int index,bool compact,bool water,ref List<CityBridge> decks,out Portal door)
        {
            door=default;
            var slot=openings[index];
            if(Wall.PioneerRing>=0 || Wall.Twins.Length!=0)return false;
            Cut road=default;
            foreach(var r in roads)
            {
                if(r.Paving<=0)continue;
                double d=Math.Abs(slot.Station-r.Station);
                if(Math.Min(d,Length-d)>slot.Radius+.001)continue;
                if(road.Paving>0 && ((road.At-r.At).Length>.02 ||
                    Math.Abs(CityPoint.Cross(road.Axis,r.Axis))>.01))return false;
                if(r.Paving>road.Paving)road=r;
            }
            if(road.Paving<=0 || road.Edge<0)return false;

            var original=(At(slot.Station+slot.Radius)-At(slot.Station-slot.Radius)).Normalized;
            var along=road.Axis.Perp;
            if(CityPoint.Dot(along,original)<0)along*= -1;
            double sine=Math.Abs(CityPoint.Cross(along,original));
            if(sine<1e-6 || sine>.978)return false;
            var axis=along.Perp*winding;
            var lane=g.Edges[road.Edge];
            // At a short quay, the shore and masonry stay straight. The
            // expendable last tee can be squared when the lots are known.
            if(water && sine>.16 && lane.Class<StreetClass.Arterial && !lane.Bridge &&
                Math.Max(g.Degree(lane.A),g.Degree(lane.B))>=2 &&
                (End(lane.A) || End(lane.B)))return false;
            bool End(int node)=>g.Degree(node)==1 && (g.P(node)-road.At).Length<8 &&
                CityPoint.Dot(g.P(node)-road.At,axis)>=-.01;

            double depth=Timber?1.30:Wall.Era>=3?2.28:1.88;
            double half=Math.Max(HalfGate,road.Paving+.44+depth*Math.Min(1,sine+.24));
            double room=Math.Min(Length*.14,half+6+18*sine+15*sine*sine);
            foreach(var other in openings)
            {
                double d=Math.Abs(other.Station-slot.Station);
                if(d<.001)continue;
                double gap=Math.Min(d,Length-d)-slot.Radius-other.Radius;
                room=Math.Min(room,slot.Radius+(gap-1.1)*.48);
            }
            // The ring street often lies just behind the curtain. When
            // turning a jamb inward would put it on the ring street, test
            // a short projecting gatehouse along the same through road.
            // An abutment, a junction or a tidal end must stay put.
            double run=Math.Max(CityPoint.Dot(road.A-road.At,axis),CityPoint.Dot(road.B-road.At,axis));
            // A small cliff wicket needs a dry sill but no cart forecourt.
            // Leave the last two metres of the road beyond its portcullis.
            bool wicket=water && !lane.Bridge && (End(lane.A) || End(lane.B));
            double pitch=wicket?.5:2.4;
            int tries=lane.Bridge || (water && !wicket)?1:
                Math.Min(wicket?10:sine>.68?8:5,1+(int)(Math.Max(0,run-(wicket?2:3.8))/pitch));
            // A public street can also run along the outside face. If
            // the outer bays are blocked, recess the opening on the same
            // segment, short of its inner junction. Leave decks in place.
            double inside=Math.Max(CityPoint.Dot(road.At-road.A,axis),CityPoint.Dot(road.At-road.B,axis));
            int recess=lane.Bridge ? 0 : Math.Min(wicket?6:4,(int)(Math.Max(0,inside-3.8)/pitch));
            double wide=half;
            for(int pass=0;pass<(wicket?2:1);pass++)
            for(int trial=0;trial<tries+recess;trial++)
            {
                half=pass==0 ? wide:Math.Max(HalfGate,road.Paving+.72);
                if(pass!=0 && half>=wide)break;
                int bay=trial<tries?trial:tries-trial-1;
                var c=road.At+axis*(bay*pitch);
                var a=c-along*half;
                var b=c+along*half;
                if(!ClearSill(a,-1) || !ClearSill(b,1) || !DryThreshold(a,b,terrain) ||
                    g.Reserves?.Blocked(a,b,depth+.18)==true)continue;
                // The exit was surveyed from the original wall. A projection
                // can bring a cliff or bridge mouth into its 18 m forecourt.
                // The deck and its gate must remain at the original station.
                if(bay!=0)
                {
                    if(water)
                    {
                        var ground=(terrain as ICityRoadSurvey)?.StreetGround??terrain;
                        if(!DryThreshold(a+axis*depth,b+axis*depth,ground) ||
                           !DryThreshold(a-axis*depth,b-axis*depth,ground))continue;
                    }
                    else if(!LandExit(g,terrain,c,axis,axis,ref decks,out bool onDeck) || onDeck)continue;
                }
                for(int attempt=0;attempt<3;attempt++)
                {
                    double arc=slot.Radius+(room-slot.Radius)*(1-attempt*.5);
                    if(arc<half+1.2 || arc>Length*.20)continue;
                    var left=At(slot.Station-arc);var right=At(slot.Station+arc);
                    var before=Shoulder(a,left,along*(-1));
                    var after=Shoulder(b,right,along);
                    if(!Return(left,before) || !Return(after,right) ||
                        !before.Equals(a) && !Return(before,a) || !after.Equals(b) && !Return(b,after))continue;
                    door=new Portal(c,along,axis,slot.Station,SectionAt(c),half*2,arc,compact,water,shoulders:true);
                    return true;
                }
            }
            return false;

            // At a jamb the inner walk ends on the plane of the door, not
            // perpendicular to the returning wall. Check that common cap too.
            bool ClearSill(CityPoint foot,int sign)
            {
                foreach(int id in g.Nearby(foot,foot,10))
                {
                    var e=g.Edges[id];
                    if(e.Class>=StreetClass.Expressway)continue;
                    var laneArea=new Pavement(g.PA(e),g.PB(e),g.PavedHalfWidth(e.Class)+.12);
                    if(laneArea.Clearance(foot,foot+along*(sign*1.35),depth+.16,depth+.16).Length>.001)
                        return false;
                }
                return true;
            }
            bool Return(CityPoint from,CityPoint to)
            {
                var v=to-from;
                if(v.Length<1.2 || CityPoint.Dot(v.Normalized,along)<-.19 ||
                    CityPoint.Dot(v.Normalized,original)<.28)return false;
                if(g.Reserves?.Blocked(from,to,depth+.18)==true)return false;
                foreach(int id in g.Nearby(from,to,depth+7))
                {
                    var e=g.Edges[id];
                    if(e.Class>=StreetClass.Expressway)continue;
                    var x=g.PA(e);var y=g.PB(e);
                    if(CityGeometry.Intersect(from,to,x,y,out _,out _))return false;
                    var paving=new Pavement(x,y,g.PavedHalfWidth(e.Class)+.125);
                    if(paving.Clearance(from,to,depth+.18,depth+.18).Length>.001)return false;
                }
                foreach(var vlg in Wall.VillageRoads)
                    if(CityGeometry.Intersect(from,to,vlg.A,vlg.B,out _,out _))return false;
                return DryThreshold(from,to,terrain);
            }
        }

        // A grazing approach would otherwise require a gate tens of metres
        // wide. Turn the jambs towards the road and tie them back to the
        // original wall, without moving either a bridge or a street vertex.
        bool FitThreshold(CityStreetGraph streets,List<Cut> roads,double station,double radius,ICityTerrain terrain,
            ref CityPoint centre,ref CityPoint along,ref double width,ref bool compact)
        {
            bool InOpening(Cut road)
            {
                if(road.Paving<=0)return false;
                double d=Math.Abs(road.Station-station);
                return Math.Min(d,Length-d)<radius+.0001;
            }
            var oldCentre=centre;var oldAlong=along;
            var left=centre-along*(width*.5);var right=centre+along*(width*.5);
            Cut principal=default;
            foreach(var road in roads)
                if(road.Paving>principal.Paving && InOpening(road))principal=road;
            if(principal.Paving<=0)return true;

            // Project both verges at both faces of the pier, not just the
            // road centre at the door. Several streets may share a mouth.
            bool Aperture(CityPoint origin,CityPoint tangent,double depth,out double lo,out double hi)
            {
                lo=double.MaxValue;hi=double.MinValue;
                var face=tangent.Perp;
                foreach(var road in roads)
                {
                    if(!InOpening(road))continue;
                    double d=CityPoint.Dot(face,road.Axis);
                    if(Math.Abs(d)<.05)return false;
                    double slope=CityPoint.Dot(tangent,road.Axis);
                    var crossing=road.At-origin;
                    double x=CityPoint.Dot(crossing,tangent)-slope*CityPoint.Dot(crossing,face)/d;
                    double pad=(road.Paving+.26+depth*Math.Abs(slope))/Math.Abs(d);
                    lo=Math.Min(lo,x-pad);hi=Math.Max(hi,x+pad);
                }
                return true;
            }
            // At a bend a chord can clear both verges of an infinite line
            // but miss the physical street: its next node is already past
            // the gate. Keep every genuine crossing on its original edge.
            bool AcrossStreet(CityPoint a,CityPoint b)
            {
                foreach(var road in roads)
                {
                    if(!InOpening(road))continue;
                    // Preserve a merged gate over a fork: its branch may
                    // enter the mouth on the far side of the junction.
                    foreach(var next in roads)
                        if(next.Edge!=road.Edge && InOpening(next))return true;
                    var p=road.A;var q=road.B;
                    if((p-road.At).Length<.02 || (q-road.At).Length<.02)continue;
                    if(!CityGeometry.Intersect(a,b,p,q,out _,out _))return false;
                }
                return true;
            }
            bool Fits(double depth,double half)=>DryThreshold(left,right,terrain) &&
                Aperture(oldCentre,oldAlong,depth,out var lo,out var hi) &&
                lo>=-half && hi<=half && AcrossStreet(left,right);
            double pier=Timber?.94:1.8;
            if(!compact && !Timber && Fits(3.8,width*.5))return true;
            if(Fits(pier,width*.5)){compact=true;return true;}
            compact=true;
            bool Dry(CityPoint a,CityPoint b)
            {
                if(terrain==null)return true;
                int steps=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/.8));
                for(int j=0;j<=steps;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/steps);
                    if(terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y))return false;
                }
                return true;
            }
            // A sidestreet may end by the pier without ever having crossed
            // the old survey. A new return cannot cut that street in two.
            bool Crosses(CityPoint x,CityPoint y)
            {
                foreach(int id in streets.EdgesNear(x,y,.01))
                {
                    var edge=streets.Edges[id];
                    if(edge.Class<StreetClass.Expressway &&
                        CityGeometry.Intersect(x,y,streets.PA(edge),streets.PB(edge),out _,out _))return true;
                }
                return false;
            }
            var target=principal.Axis.Perp;
            if(CityPoint.Dot(target,oldAlong)<0)target*= -1;
            double best=double.MaxValue;
            var fitCentre=centre;var fitAlong=along;double fitWidth=width;
            for(int step=1;step<=6;step++)
                TryChord(principal.At,CityPoint.Lerp(oldAlong,target,step/6.0).Normalized,false);

            // A lane can meet a major route at the same doorway. When the
            // major route is already square to the wall, aiming at it alone
            // never changes the chord. If that failed, pivot about the middle
            // of the shared opening, trying both directions in 5° increments.
            if(best==double.MaxValue)
                for(int degrees=5;degrees<=45;degrees+=5)
                {
                    double turn=degrees*Math.PI/180;
                    var t=oldAlong*Math.Cos(turn);
                    var delta=oldAlong.Perp*Math.Sin(turn);
                    TryChord(oldCentre,t-delta,true);
                    TryChord(oldCentre,t+delta,true);
                }
            centre=fitCentre;along=fitAlong;width=fitWidth;
            return best<double.MaxValue;

            void TryChord(CityPoint pivot,CityPoint tangent,bool turning)
            {
                if(!Aperture(pivot,tangent,pier,out double lo,out double hi))return;
                double half=Math.Max(HalfGate,(hi-lo)*.5);
                var middle=pivot+tangent*((lo+hi)*.5);
                var a=middle-tangent*half;var b=middle+tangent*half;
                if(CityPoint.Dot(a-left,oldAlong)<-.001 || CityPoint.Dot(right-b,oldAlong)<-.001)return;
                if(turning)
                {
                    var incoming=(left-At(station-radius-.25)).Normalized;
                    var outgoing=(At(station+radius+.25)-right).Normalized;
                    if(CityPoint.Dot(incoming,(a-left).Normalized)<.04 ||
                        CityPoint.Dot(outgoing,(right-b).Normalized)<.04 ||
                        CityPoint.Dot(tangent,(a-left).Normalized)<.04 ||
                        CityPoint.Dot(tangent,(right-b).Normalized)<.04)return;
                }
                double score=CityPoint.Distance(a,left)+CityPoint.Distance(b,right)+half*.6;
                if(score>=best || !AcrossStreet(a,b) || !Dry(left,a) || !Dry(a,b) || !Dry(b,right))return;
                bool clipped=false;
                foreach(var road in roads)
                {
                    if(!InOpening(road))continue;
                    var u=road.At-road.Axis*radius;var v=road.At+road.Axis*radius;
                    if(CityGeometry.Intersect(u,v,left,a,out _,out _) ||
                       CityGeometry.Intersect(u,v,right,b,out _,out _)){clipped=true;break;}
                }
                if(clipped || Crosses(left,a) || Crosses(b,right))return;
                best=score;fitCentre=middle;fitAlong=tangent;fitWidth=2*half;
            }
        }

        // At a T junction the inside street can end on the ring road. It
        // needs no opening unless an outside approach or an actual street tip
        // meets it. In particular a coincident ring road must not eat its wall.
        bool Enters(CityStreetGraph graph,int node,CityPoint p,CityPoint q,CityPoint at,bool onVertex)
        {
            var tangent=(q-p).Normalized;
            var normal=tangent.Perp*winding;
            int live=0;
            bool outside=false,inside=false;
            foreach(int id in graph.Nodes[node].Edges)
            {
                var e=graph.Edges[id];
                if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                live++;
                var axis=(graph.P(e.A==node?e.B:e.A)-at).Normalized;
                var probe=at+axis*.04;
                if(CityGeometry.SegmentDistance(probe,p,q,out _)<1e-5)continue;
                if(onVertex)
                {
                    bool follows=false;
                    for(int j=0;j<Wall.Outline.Count;j++)
                        if(CityGeometry.SegmentDistance(probe,Wall.Outline[j],
                            Wall.Outline[(j+1)%Wall.Outline.Count],out _)<1e-5){follows=true;break;}
                    if(follows)continue;
                }
                if(onVertex ? !CityGeometry.Contains(Wall.Outline,probe) : CityPoint.Dot(axis,normal)>0)
                    outside=true;
                else inside=true;
            }
            return outside || inside && live==1;
        }

        // A road approaching almost along a curtain can still touch the
        // return behind an otherwise clear threshold. Move only these short
        // returns, preserving each jamb and the order of all survey points.
        void ClearReturns(ICityTerrain terrain,List<Cut> crossings,bool civic)
        {
            int n=Spans.Count;
            if(n<3 || crossings.Count==0)return;
            var points=new CityPoint[n];
            bool moved=false;
            for(int i=0;i<n;i++)
            {
                var here=Spans[i];var before=Spans[(i+n-1)%n];
                var p=here.A;
                points[i]=p;
                if(here.Gate>=0 || before.Gate>=0 || Wall.AtTwin(p)!=null)continue;
                CityPoint delta=default;
                double worst=0;
                foreach(var road in crossings)
                {
                    if(road.Paving<=0 || CityPoint.Distance(p,road.At)>(civic?16:22))continue;
                    // Without a parcel survey allow for the stone road cap
                    // past the last graph split. In built-up districts the
                    // joint fit below measures finite pavements and all
                    // neighbouring roofs, so keep this first pass local.
                    var cap=Timber || civic ? default : road.Axis*(road.Paving+2.35);
                    var a=road.A-cap;var b=road.B+cap;
                    double gap=CityGeometry.SegmentDistance(p,a,b,out var t);
                    double need=road.Paving+(Timber?.4:1.4)-gap;
                    if(gap<.02 || need<=worst)continue;
                    delta=(p-CityPoint.Lerp(a,b,t))*((civic?Math.Min(3,need):need)/gap);
                    worst=need;
                }
                if(worst<.025)continue;
                // Adjacent pieces can move together. Limit the relative
                // displacement below after both endpoints have been fitted.
                var q=p+delta;
                if(terrain!=null && (terrain.IsWater(q.X,q.Y) || terrain.IsSteep(q.X,q.Y)))
                {
                    double lo=0,hi=1;
                    for(int k=0;k<9;k++)
                    {
                        double t=(lo+hi)*.5;
                        var sample=p+delta*t;
                        if(terrain.IsWater(sample.X,sample.Y) || terrain.IsSteep(sample.X,sample.Y))hi=t;
                        else lo=t;
                    }
                    if(lo==0)continue;
                    q=p+delta*lo;
                }
                points[i]=q;
                moved=true;
            }
            if(!moved)return;
            // Adjacent centimetre-long survey pieces can share a translation,
            // but not a sudden inversion of their cross sections.
            for(int pass=0;pass<4;pass++)
            {
                bool changed=false;
                for(int i=0;i<n;i++)
                {
                    var s=Spans[i];
                    int j=(i+1)%n;
                    var da=points[i]-s.A;var db=points[j]-s.B;
                    double d=(da-db).Length;
                    if(d<=.75*s.Length+.00001)continue;
                    double factor=.75*s.Length/d;
                    var mean=da.Length<.001 || db.Length<.001 ? default : (da+db)*.5;
                    points[i]=s.A+mean+(da-mean)*factor;
                    points[j]=s.B+mean+(db-mean)*factor;
                    changed=true;
                }
                if(!changed)break;
            }
            for(int i=0;i<n;i++)
            {
                var s=Spans[i];
                if(s.Gate>=0)continue;
                var a=points[i];var b=points[(i+1)%n];
                Spans[i]=new Span(a,b,(b-a).Normalized.Perp*winding,-1,s.Section);
            }
        }

        // Average a fixed length of the centreline, not a fixed number of
        // vertices. This is the exact sliding integral of a polyline. A
        // corner contributes a quadratic arc on either side of its station,
        // so a very short survey edge cannot pull a sharp notch into a bend.
        // Stop at gate jambs and reserve space for the river and ring street.
        void RoundReturns(CityStreetGraph graph,ICityTerrain terrain)
        {
            int n=Spans.Count;
            if(n<3)return;
            double radius=Timber?3.6:7.2;
            var turns=new CityPoint[n];
            for(int i=0;i<n;i++)
            {
                var a=Spans[(i+n-1)%n];var b=Spans[i];
                if(a.Gate<0 && b.Gate<0)turns[i]=(b.B-b.A).Normalized-(a.B-a.A).Normalized;
            }
            CityPoint Point(int index,double offset)
            {
                var piece=Spans[index];
                var p=CityPoint.Lerp(piece.A,piece.B,offset/piece.Length);
                if(piece.Gate>=0 || Wall.AtTwin(p)!=null)return p;
                CityPoint delta=default;
                double room=radius;
                for(int side=-1;side<=1;side+=2)
                {
                    int i=index;
                    double at=side<0?offset:piece.Length-offset;
                    for(int k=0;k<n-1 && at<radius;k++)
                    {
                        int next=(i+n+side)%n;
                        var other=Spans[next];
                        if(other.Gate>=0 || Wall.AtTwin(other.Centre)!=null){room=Math.Min(room,at);break;}
                        double reach=radius-at;
                        delta+=turns[side<0?i:next]*(reach*reach);
                        i=next;
                        at+=other.Length;
                    }
                }
                double fade=Math.Min(1,room*2/radius);
                // A surveyed turn at a shared wall must not be smoothed a
                // second time, especially across the occupied district mask.
                if(Wall.JunctionArcs!=null)
                foreach(var arc in Wall.JunctionArcs)
                {
                    double gap=(p-arc.At).Length-arc.Radius;
                    if(gap<=.001)return p;
                    fade=Math.Min(fade,gap/radius);
                }
                delta*=fade*fade*(3-2*fade)/(4*radius);
                double shift=delta.Length;
                if(shift<.008)return p;
                if(shift>radius*.4)delta*=radius*.4/shift;
                double factor=1;
                // A fit may use existing clear ground but must never shave a
                // new road or widen an existing encroachment at a return.
                foreach(int id in graph.EdgesNear(p,p,10))
                {
                    var edge=graph.Edges[id];
                    if(edge.Class>=StreetClass.Expressway)continue;
                    var a=graph.PA(edge);var b=graph.PB(edge);
                    double gap=CityGeometry.SegmentDistance(p,a,b,out var t);
                    // At a blind street end the outward normal rotates in a
                    // fraction of a metre. A rounded neighbour must not move
                    // the connecting segment across that endpoint.
                    if(gap<1 && (t<.001 || t>.999))return p;
                    var away=p-CityPoint.Lerp(a,b,t);
                    double approach=-CityPoint.Dot(delta,away);
                    if(approach<1e-8)continue;
                    double margin=graph.PavedHalfWidth(edge.Class)+(Timber?.50:Wall.Era>=3?2.35:1.95);
                    factor=Math.Min(factor,Math.Max(0,(gap-margin)*gap/approach));
                    if(factor<.005)return p;
                }
                while(factor>.01)
                {
                    var q=p+delta*factor;
                    if(terrain==null || !terrain.IsWater(q.X,q.Y) && !terrain.IsSteep(q.X,q.Y))return q;
                    factor*=.5;
                }
                return p;
            }
            var knots=new CityPoint[n];
            for(int i=0;i<n;i++)knots[i]=Point(i,0);
            var nextSpans=new List<Span>(n*2);
            void AddArc(int index,double lo,double hi,CityPoint a,CityPoint b,int depth)
            {
                var s=Spans[index];
                double mid=(lo+hi)*.5;
                if(depth<4 && hi-lo>(Timber?.75:1.35))
                {
                    var m=Point(index,mid);
                    if(CityPoint.Distance(m,(a+b)*.5)>(Timber?.04:.072))
                    {
                        AddArc(index,lo,mid,a,m,depth+1);
                        AddArc(index,mid,hi,m,b,depth+1);
                        return;
                    }
                }
                var delta=b-a;
                if(delta.Length>1e-6)nextSpans.Add(new Span(a,b,delta.Normalized.Perp*winding,-1,s.Section));
            }
            for(int i=0;i<n;i++)
            {
                var s=Spans[i];
                if(s.Gate>=0){nextSpans.Add(s);continue;}
                AddArc(i,0,s.Length,knots[i],knots[(i+1)%n],0);
            }
            // A clipped corner can leave a microscopic return or even a
            // short hook just before a jamb. Collapse only redundant solid
            // knots. Never shorten a door or move a shared wall joint.
            if(Wall.Twins.Length==0)
            for(int i=nextSpans.Count-1;i>=0 && nextSpans.Count>3;i--)
            {
                if(i>=nextSpans.Count)continue;
                var a=nextSpans[i];
                if(a.Gate>=0 || a.Length>.6)continue;
                int j=(i+1)%nextSpans.Count;
                var b=nextSpans[j];
                if(b.Gate<0 && (a.Length<.01 || b.Length<.6 &&
                    CityPoint.Dot(a.Outside,b.Outside)<.5))Merge(i,j);
                else if(b.Gate>=0)
                {
                    int k=(i+nextSpans.Count-1)%nextSpans.Count;
                    var before=nextSpans[k];
                    if(before.Gate<0 && (a.Length<.01 ||
                        CityPoint.Dot(a.Outside,before.Outside)<.4 ||
                        CityPoint.Dot(a.Outside,b.Outside)<0))Merge(k,i);
                }
            }
            void Merge(int i,int j)
            {
                var a=nextSpans[i];var b=nextSpans[j];
                var edge=b.B-a.A;
                if(edge.Length<.001 || !DryThreshold(a.A,b.B,terrain))return;
                foreach(int id in graph.Nearby(a.A,b.B,.05))
                {
                    var e=graph.Edges[id];
                    if(e.Class<StreetClass.Expressway &&
                        CityGeometry.Intersect(a.A,b.B,graph.PA(e),graph.PB(e),out _,out _))return;
                }
                nextSpans[i]=new Span(a.A,b.B,edge.Normalized.Perp*winding,-1,
                    a.Length>b.Length?a.Section:b.Section);
                nextSpans.RemoveAt(j);
            }
            Spans.Clear();
            Spans.AddRange(nextSpans);
        }

        // Solve shared cross sections along the entire run, including vertex
        // zero. Smooth turns use an ordinary mitre. A return shorter than the
        // wall thickness needs a further constraint: even the innermost edge
        // of the footing must continue forward, never fold back over itself.
        void JoinSpans()
        {
            int n=Spans.Count;
            if(n<2)return;
            var offsets=new CityPoint[n];
            // At a T, the two towns meet end to end on the outer course.
            // The divider butts into that course from the inside. Mitring
            // these three sections as two unrelated corners leaves a tooth.
            var ends=Wall.Twins.Length==0?null:new CityPoint[n];
            for(int i=0;i<n;i++)
            {
                var a=Spans[(i+n-1)%n];var b=Spans[i];
                foreach(var twin in Wall.Twins)
                {
                    if((b.A-twin.Start).Length<.001)ends[i]=twin.Across.Perp*(-1);
                    else if((b.A-twin.End).Length<.001)ends[i]=twin.Across.Perp;
                }
                if(a.Gate>=0 || b.Gate>=0)
                {
                    var jamb=Portals[a.Gate>=0?a.Gate:b.Gate].Outside;
                    var face=a.Gate>=0?b.Outside:a.Outside;
                    offsets[i]=CityPoint.Dot(jamb,face)>.45 ? jamb : face;
                    continue;
                }
                double dot=CityPoint.Dot(a.Outside,b.Outside);
                if(dot>.9999999){offsets[i]=b.Outside;continue;}
                var bisector=(a.Outside+b.Outside).Normalized;
                offsets[i]=bisector.Length>.9 ?
                    bisector*(1/Math.Max(.71,CityPoint.Dot(a.Outside,bisector))) : b.Outside;
            }
            bool Joint(int knot)=>ends!=null && ends[knot].Length>.9;
            CityPoint Offset(int index,int knot)
            {
                if(!Joint(knot))return offsets[knot];
                var face=Spans[index].Outside;
                return Wall.AtTwin(Spans[index].Centre)==null?ends[knot]:face;
            }
            double maxReach=Timber?1.35:2.36;
            // Resolve the longitudinal mitres first. On a hairpin a
            // short return can still have an inverted cross-section.
            // Correct only a reversed end, then propagate the adjustment
            // through neighbouring courses without widening sound corners.
            bool faceCheck=false;
            for(int pass=0;pass<24;pass++)
            {
                bool changed=false;
                for(int i=0;i<n;i++)
                {
                    var s=Spans[i];
                    if(s.Gate>=0)continue;
                    int j=(i+1)%n;
                    if(faceCheck)
                    {
                        if(!Joint(i))changed|=FaceOut(i,s.Outside);
                        if(!Joint(j))changed|=FaceOut(j,s.Outside);
                    }
                    var tangent=(s.B-s.A)*(1/s.Length);
                    double shift=CityPoint.Dot(Offset(i,j)-Offset(i,i),tangent);
                    double limit=s.Length*.87/maxReach;
                    if(Math.Abs(shift)<=limit+1e-7)continue;
                    var adjust=tangent*(.5*(shift-Math.Sign(shift)*limit));
                    if(!Joint(i))offsets[i]+=adjust*(Joint(j)?2:1);
                    if(!Joint(j))offsets[j]-=adjust*(Joint(i)?2:1);
                    changed=true;
                }
                if(!faceCheck && (!changed || pass==11)){faceCheck=true;continue;}
                if(!changed)break;
            }
            bool FaceOut(int index,CityPoint normal)
            {
                double along=CityPoint.Dot(offsets[index],normal);
                if(along>.00001)return false;
                offsets[index]+=normal*(.1-along);
                return true;
            }
            double Turn(int index)
            {
                var s=Spans[index];
                return CityPoint.Dot(Offset(index,(index+1)%n)-Offset(index,index),(s.B-s.A).Normalized);
            }
            // Index the uninterrupted rows from a threshold, including rows
            // that straddle vertex zero. Closed rings work without a door.
            int first=0;
            for(int i=0;i<n;i++)if(Spans[i].Gate>=0 || Joint(i)){first=i;break;}
            for(int k=0;k<n;)
            {
                if(Spans[(first+k)%n].Gate>=0){k++;continue;}
                int begin=k;
                double distance=0,angle=0;
                while(k<n && Spans[(first+k)%n].Gate<0 && (k==begin || !Joint((first+k)%n)))
                {
                    int i=(first+k++)%n;
                    distance+=Spans[i].Length;
                    angle+=Turn(i);
                }
                double d=0,a=0;
                for(int j=begin;j<k;j++)
                {
                    int i=(first+j)%n;
                    var s=Spans[i];
                    Spans[i]=new Span(s.A,s.B,s.Outside,s.Gate,s.Section,Offset(i,i),Offset(i,(i+1)%n),d,distance,a,angle);
                    d+=s.Length;
                    a+=Turn(i);
                }
            }
        }
    }
}
