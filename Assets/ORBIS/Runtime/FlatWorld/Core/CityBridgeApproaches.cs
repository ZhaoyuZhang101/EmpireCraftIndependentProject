using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A coarse founding ford can end inside the later river survey.
        // Follow that road to dry land, without taking a junction or a
        // neighbour's plot. A single new chord is published only after both
        // shoulders and the full length of the crossing have been approved.
        int FinishFloodedFords(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            if(city.Era<4 || g.Survey==null || city.Site.Twins.Length!=0 ||
               city.Site.UnwalledVillage || city.Contracts!=null || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            var chain=new List<int>();
            int changed=0,original=g.Edges.Count;
            CityParcelIndex parcels=null;
            for(int index=0;index<original;index++)
            {
                var ford=g.Edges[index];
                if(!ford.Alive || !ford.Bridge || ford.Era!=0 || ford.Class<StreetClass.Street ||
                   ford.Class>=StreetClass.Expressway || Wet(ford.A)==Wet(ford.B) ||
                   Bridges.Exists(deck=>deck.Edge==index))continue;
                int start=Wet(ford.A)?ford.B:ford.A;
                var a=g.P(start);
                int at=start,bank=-1;
                chain.Clear();
                var road=ford;
                while(road!=null && chain.Count<10)
                {
                    int next=road.A==at?road.B:road.A;
                    var p=g.P(at);var q=g.P(next);
                    if(next==start || road.Era!=0 || road.Class<StreetClass.Street ||
                       road.Class>=StreetClass.Expressway || g.GateApproaches?.Contains(road.Id)==true ||
                       Bridges.Exists(deck=>deck.Edge==road.Id) || Protected(p,q,g.PavedHalfWidth(road.Class)))break;
                    chain.Add(road.Id);
                    at=next;
                    if(!Wet(at))
                    {
                        if(bank<0)bank=at;
                        if((q-g.P(bank)).Length>50)break;
                        var kind=ford.Class==StreetClass.Street?StreetClass.Street:StreetClass.Trunk;
                        if(Span(at,kind))
                        {
                            foreach(int id in chain)g.Edges[id].Alive=false;
                            g.InsertSurveyed(a,q,kind,0);
                            changed++;
                            break;
                        }
                    }
                    else if(bank>=0)break;
                    if(g.Degree(at)!=2)break;
                    int previous=road.Id;
                    road=null;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && id!=previous){road=g.Edges[id];break;}
                }

                bool Span(int end,StreetClass kind)
                {
                    var b=g.P(end);
                    if((b-a).Length>420 || Protected(a,b,g.PavedHalfWidth(kind)) ||
                       !CityBridgeSurvey.CanCross(g,a,b,kind,city.Era,chain))return false;
                    var axis=(b-a).Normalized;
                    foreach(int id in chain)
                    {
                        var e=g.Edges[id];
                        if(Math.Abs(CityPoint.Dot(axis,(g.PB(e)-g.PA(e)).Normalized))<.86 ||
                           CityGeometry.SegmentDistance(g.PA(e),a,b,out _)>g.PavedHalfWidth(kind) ||
                           CityGeometry.SegmentDistance(g.PB(e),a,b,out _)>g.PavedHalfWidth(kind))return false;
                    }
                    foreach(int id in g.EdgesNear(a,b,1))
                    {
                        if(chain.Contains(id))continue;
                        var e=g.Edges[id];
                        if(e.A==start || e.B==start || e.A==end || e.B==end)
                        {
                            if(e.Bridge || e.Class==StreetClass.Rail)return false;
                            continue;
                        }
                        var p=g.PA(e);var q=g.PB(e);
                        if(CityGeometry.Intersect(a,b,p,q,out _,out _) ||
                           CityGeometry.SegmentDistance(p,a,b,out _)<CityStreetGraph.NodeEps ||
                           CityGeometry.SegmentDistance(q,a,b,out _)<CityStreetGraph.NodeEps)return false;
                    }
                    return true;
                }
            }
            if(changed>0)Bridges=CityBridgeSurvey.Build(g,city.Era);
            return changed+RetireSubmergedSurveys(city,property);

            bool Wet(int node)=>g.Survey.IsWater(g.P(node).X,g.P(node).Y);
            bool Protected(CityPoint a,CityPoint b,double half)
            {
                parcels??=AvenueParcels();
                return city.RimReserved(a,b,half+.65,property,heritageIndex,this) ||
                    parcels.Blocked(a,b,half+.65) ||
                    city.Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,half+.65));
            }
        }

        // The old lattice may have placed a junction *in* a river. Freight
        // already rejects these bridge flags without decks. Retire the whole
        // unoccupied water survey from the walking and paving graph only if
        // all its landward junctions are still linked by real public roads.
        int RetireSubmergedSurveys(CityGrowth city,CityParcelIndex property)
        {
            if(city.Site.FoundingSizes==null)return 0;
            var g=city.Graph;
            var considered=new HashSet<int>();
            var roads=new HashSet<int>();
            var anchors=new HashSet<int>();
            var queue=new List<int>();
            int count=0;
            foreach(var start in g.Edges)
            {
                if(!start.Alive || !start.Bridge || start.Era!=0 || start.Class==StreetClass.Rail ||
                   considered.Contains(start.Id) || !Wet(start.A) && !Wet(start.B) || Published(start))continue;
                roads.Clear();anchors.Clear();queue.Clear();
                Add(start);
                bool clear=true;
                for(int i=0;clear && i<queue.Count;i++)
                {
                    var e=g.Edges[queue[i]];
                    if(e.Era!=0 || e.Class<StreetClass.Street || e.Class==StreetClass.Rail ||
                       g.GateApproaches?.Contains(e.Id)==true || SurveyedOutlet(e.Id,out _) || Published(e))
                    {clear=false;break;}
                    clear=Visit(e,e.A) && Visit(e,e.B);
                }
                if(!clear || anchors.Count==0 || !Vacant() || !Connected())continue;
                foreach(int id in roads)g.Edges[id].Alive=false;
                count+=roads.Count;
            }
            return count;

            bool Wet(int n)=>g.Survey.IsWater(g.P(n).X,g.P(n).Y);
            bool Published(StreetEdge e)=>Bridges.Exists(d=>d.Edge==e.Id);
            void Add(StreetEdge e)
            {
                if(!roads.Add(e.Id))return;
                considered.Add(e.Id);
                queue.Add(e.Id);
            }
            bool Visit(StreetEdge previous,int node)
            {
                bool submerged=Wet(node);
                if(!submerged && g.Degree(node)>2)
                {
                    anchors.Add(node);
                    return true;
                }
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(e==previous || !e.Alive || roads.Contains(id))continue;
                    // Stop before an inhabited block or a long dry street,
                    // including its original right of way to a future pier.
                    if(!submerged && !e.Bridge && (g.PA(e)-g.PB(e)).Length>55)return false;
                    Add(e);
                }
                return true;
            }
            bool Vacant()
            {
                // Each approach must still have two real arms. Never
                // expose a cul-de-sac at a neighbouring junction.
                foreach(int anchor in anchors)
                {
                    int live=0;
                    foreach(int id in g.Nodes[anchor].Edges)
                    {
                        var e=g.Edges[id];
                        if(e.Alive && e.Class!=StreetClass.Rail && !roads.Contains(id) &&
                           (!e.Bridge || Published(e)))live++;
                    }
                    if(live<2)return false;
                }
                double dry=0;
                foreach(int id in roads)
                {
                    var e=g.Edges[id];
                    var a=g.PA(e);var b=g.PB(e);
                    double half=g.PavedHalfWidth(e.Class);
                    if(!e.Bridge && !Wet(e.A) && !Wet(e.B))dry+=(a-b).Length;
                    if(dry>55 || CityGeometry.SegmentDistance(city.Site.Centre,a,b,out _)<90 ||
                       city.RimReserved(a,b,half+.65,property,heritageIndex,this) ||
                       city.Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,half+.65)))
                        return false;
                    // A house behind the junction keeps its separate street.
                    if(anchors.Contains(e.B))(a,b)=(b,a);
                    if(anchors.Contains(e.A) || anchors.Contains(e.B))
                    {
                        if(property.LastAddress(a,b,half+11)>=0)return false;
                    }
                    else if(property.Blocked(a,b,half+11))return false;
                }
                return true;
            }
            bool Connected()
            {
                var seen=new HashSet<int>();
                queue.Clear();
                foreach(int n in anchors){queue.Add(n);seen.Add(n);break;}
                int remaining=anchors.Count;
                for(int i=0;i<queue.Count;i++)
                {
                    int n=queue[i];
                    if(anchors.Contains(n) && --remaining==0)return true;
                    foreach(int id in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || roads.Contains(id) || e.Class==StreetClass.Rail || e.Bridge && !Published(e))continue;
                        int next=e.A==n?e.B:e.A;
                        if(!seen.Contains(next) && !Wet(next) && !property.Blocked(g.P(n),g.P(next),.92))
                        {seen.Add(next);queue.Add(next);}
                    }
                }
                return false;
            }
        }

        // A founding survey can end at a coastal limit immediately after
        // fording a small stream. Do not build a second bridge to a few
        // metres of empty bank when a neighbouring crossing already exists.
        // Resolve on the final parcels, before registering roads with the
        // map, walking graph, intercity joins or vehicle routing.
        int FinishBridgeApproaches(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            if(Bridges.Count==0 || city.Site.Twins.Length!=0)return 0;
            if(Bridges.Count==1)return MatchBridgeStreets(city);
            int changes=0;
            var arm=new List<int>();
            foreach(var deck in Bridges)
            {
                var edge=g.Edges[deck.Edge];
                if(!edge.Alive || !edge.Bridge || edge.Class!=StreetClass.Arterial || deck.Marine ||
                   deck.WaterLength>36 || deck.Length>50)continue;
                if(RetireEmpty(edge.A,edge.B) || RetireEmpty(edge.B,edge.A))
                {
                    foreach(int id in arm)g.Edges[id].Alive=false;
                    changes+=arm.Count;
                }
                else if(edge.Era>=4 && (ShareCrossing(city,property,deck,edge.A,edge.B) ||
                        ShareCrossing(city,property,deck,edge.B,edge.A)))changes++;

                bool RetireEmpty(int far,int near)
                {
                    var point=g.P(far);
                    // Never drop one half of a split span. A dry reach on
                    // both banks is required even for a narrow tributary.
                    if(g.Survey.IsWater(point.X,point.Y) || g.Survey.IsWater(g.P(near).X,g.P(near).Y) ||
                       !Reach(far,16,1) || !Reach(near,26,3))return false;
                    double radius=g.PavedHalfWidth(edge.Class)+13;
                    if(property.Blocked(point,point,radius) || !Parallel(deck,near))return false;
                    foreach(var wall in city.Walls)
                        if(!wall.Demolished)foreach(var gate in wall.Gates)
                            if(CityGeometry.SegmentDistance(gate,point,g.P(near),out _)<32)return false;
                    if(g.Reserves!=null && g.Reserves.Blocked(point,g.P(near),radius))return false;
                    arm.Add(edge.Id);
                    return true;
                }

                bool Reach(int at,double remaining,int endDegree)
                {
                    if(endDegree==1)arm.Clear();
                    int prev=edge.Id;
                    while(g.Degree(at)==2)
                    {
                        StreetEdge approach=null;
                        foreach(int id in g.Nodes[at].Edges)
                            if(id!=prev && g.Edges[id].Alive){approach=g.Edges[id];break;}
                        if(approach==null || approach.Class!=edge.Class || approach.Bridge ||
                           approach.Era!=edge.Era)return false;
                        int next=approach.A==at?approach.B:approach.A;
                        var a=g.P(at);var b=g.P(next);
                        remaining-=(b-a).Length;
                        if(remaining<0 || g.Reserves!=null && g.Reserves.Blocked(a,b,deck.Half+1))return false;
                        if(endDegree==1 && property.Blocked(a,b,deck.Half+13))return false;
                        // A house on the near bank can face the parent road.
                        // Keep any frontage that actually needs this arm.
                        if(endDegree==3 && property.LastAddress(b,a,deck.Half+4)>deck.Half+1)return false;
                        arm.Add(approach.Id);
                        at=next;prev=approach.Id;
                    }
                    if(endDegree==1)return g.Degree(at)==1;
                    int ways=0;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && g.Edges[id].Class<StreetClass.Expressway)ways++;
                    return ways>=3;
                }
            }
            if(changes>0)Bridges=CityBridgeSurvey.Build(g,city.Era);
            return changes+MatchBridgeStreets(city);

            bool Parallel(CityBridge deck,int near)
            {
                var mid=(deck.Start+deck.End)*.5;
                foreach(var other in Bridges)
                {
                    if(other.Edge==deck.Edge || !g.Edges[other.Edge].Alive || other.Marine ||
                       other.Class==StreetClass.Rail || Math.Abs(CityPoint.Dot(deck.Axis,other.Axis))<.78)continue;
                    var offset=(other.Start+other.End)*.5-mid;
                    if(offset.Length>64 || Math.Abs(CityPoint.Dot(offset,deck.Axis))>=17)continue;
                    var road=g.Edges[other.Edge];
                    var side=g.P(near)-mid;
                    int land=CityPoint.Dot(g.PA(road)-g.PB(road),side)>0?road.A:road.B;
                    if(SameApproach(g,near,land,102))return true;
                }
                return false;
            }
        }

        // A river sight line reserves up to 90 metres beyond the water.
        // When an older quay already carries through traffic, a continuation
        // serving only alleys needs one lane each way. Follow all its splits
        // before changing any width. The deck, detours and delivery nodes stay.
        int MatchBridgeStreets(CityGrowth city)
        {
            var g=city.Graph;
            var run=new List<int>(6);
            int changed=0;
            bool resized=false;
            foreach(var deck in Bridges)
            {
                var crossing=g.Edges[deck.Edge];
                if(deck.Marine || crossing.Class!=StreetClass.Arterial ||
                    !crossing.Alive || !crossing.Bridge)continue;
                if(crossing.Era<4)
                {
                    // A founding ford may be the short cross street between
                    // two local quays, bypassed by a through bridge further
                    // downriver. Match the whole T-to-T reach in one pass.
                    if(crossing.Era!=0 || deck.Length>50 || deck.WaterLength>36 ||
                       city.Era<5 || city.Walls.Count==0)continue;
                    run.Clear();
                    run.Add(crossing.Id);
                    double length=(g.PA(crossing)-g.PB(crossing)).Length;
                    if(!Quay(crossing,crossing.A,ref length,out var at) ||
                       !Quay(crossing,crossing.B,ref length,out var to) ||
                       length>=60 || !city.FormerRing(at,to))continue;
                    foreach(int id in run)g.Edges[id].Class=StreetClass.Street;
                    resized=true;
                    changed+=run.Count;
                    continue;
                }
                changed+=Local(crossing,crossing.A,crossing.B);
                changed+=Local(crossing,crossing.B,crossing.A);
            }
            if(resized)Bridges=CityBridgeSurvey.Build(g,city.Era);
            return changed;

            bool Quay(StreetEdge deck,int bank,ref double length,out CityPoint end)
            {
                int node=bank;
                end=g.P(node);
                var axis=(end-g.P(deck.A==node?deck.B:deck.A)).Normalized;
                var previous=deck;
                for(;;)
                {
                    if(g.Survey.IsWater(end.X,end.Y) || city.Station.HasValue &&
                       (end-city.Station.Value).Length<48 || g.Reserves?.Blocked(end,end,8)==true ||
                       heritageIndex?.Blocked(end,end,8)==true)return false;
                    int banks=0;
                    StreetEdge next=null;
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e==previous)continue;
                        if(e.Bridge)return false;
                        var arm=g.P(e.A==node?e.B:e.A)-end;
                        if(e.Class==StreetClass.Street && e.Era is 2 or 3)
                            banks|=CityPoint.Cross(axis,arm)>0?1:2;
                        else if(e.Class==StreetClass.Arterial && e.Era==deck.Era &&
                            next==null && CityPoint.Dot(axis,arm.Normalized)>.80)next=e;
                        else return false;
                    }
                    if(next==null)return banks==3 && g.Degree(node)==3;
                    if(banks!=0)return false;
                    node=next.A==node?next.B:next.A;
                    length+=(g.P(node)-end).Length;
                    end=g.P(node);
                    if(length>=60 || (end-g.P(bank)).Length>22)return false;
                    run.Add(next.Id);previous=next;
                }
            }

            int Local(StreetEdge crossing,int bank,int opposite)
            {
                if(g.Degree(bank)!=4)return 0;
                var start=g.P(bank);
                var axis=(start-g.P(opposite)).Normalized;
                double half=g.PavedHalfWidth(StreetClass.Street);
                int at=bank,previous=crossing.Id;
                run.Clear();
                for(;;)
                {
                    int lanes=0,quays=0;
                    StreetEdge next=null;
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        var edge=g.Edges[id];
                        if(id==previous || !edge.Alive)continue;
                        if(edge.Bridge)return 0;
                        if(at==bank && edge.Class==StreetClass.Arterial && edge.Era<crossing.Era)
                        {
                            var side=g.P(edge.A==at?edge.B:edge.A)-start;
                            quays|=CityPoint.Cross(axis,side)>0?1:2;
                        }
                        else if(at!=bank && edge.Class==StreetClass.Lane)lanes++;
                        else if(edge.Class==StreetClass.Arterial && edge.Era==crossing.Era && next==null)
                            next=edge;
                        else return 0;
                    }
                    if(at==bank && quays!=3)return 0;
                    if(next==null)
                    {
                        // A through street or a station access is not an
                        // alley junction, even when its first block looks short.
                        if(lanes<2)return 0;
                        foreach(int id in run)g.Edges[id].Class=StreetClass.Street;
                        return run.Count;
                    }
                    var a=g.P(at);
                    at=next.A==at?next.B:next.A;
                    var b=g.P(at);
                    // The last snap to an older lane can be oblique, but
                    // remains inside the new carriageway. Require progress.
                    if(CityPoint.Dot(b-a,axis)<=0 || Math.Abs(CityPoint.Cross(b-start,axis))>half ||
                       (b-start).Length>90+half || g.Survey.IsWater(b.X,b.Y) ||
                       g.Reserves?.Blocked(a,b,half+3)==true || heritageIndex?.Blocked(a,b,half+3)==true ||
                       city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<48)return 0;
                    foreach(var wall in city.Walls)
                        if(!wall.Demolished)foreach(var gate in wall.Gates)
                            if(CityGeometry.SegmentDistance(gate,a,b,out _)<24)return 0;
                    previous=next.Id;
                    run.Add(previous);
                }
            }
        }

        // An industrial cul-de-sac on the opposite bank should turn onto
        // the established road before the abutment, instead of acquiring
        // another full width deck. Do this only for a single new terminal
        // street. Never move the last loading entrance or either through axis.
        bool ShareCrossing(CityGrowth city,CityParcelIndex plots,CityBridge deck,int far,int near)
        {
            var g=city.Graph;
            if(g.Degree(near)<3 || g.Degree(far)!=2)return false;
            StreetEdge branch=null;
            foreach(int i in g.Nodes[far].Edges)
                if(i!=deck.Edge && g.Edges[i].Alive)branch=g.Edges[i];
            if(branch==null || branch.Era!=g.Edges[deck.Edge].Era || branch.Bridge ||
                branch.Class!=StreetClass.Arterial)return false;
            int leaf=branch.A==far?branch.B:branch.A;
            if(g.Degree(leaf)!=1)return false;
            var a=g.P(leaf);var b=g.P(far);var dir=(b-a).Normalized;
            var outward=(g.P(near)-b).Normalized;
            double length=(b-a).Length;
            if(length<36 || length>160 || CityPoint.Dot(dir,outward)<.86)return false;
            const StreetClass kind=StreetClass.Street;
            double half=g.PavedHalfWidth(kind);
            foreach(var older in Bridges)
            {
                var parent=g.Edges[older.Edge];
                if(!parent.Alive || parent.Era>=branch.Era || older.Marine ||
                    parent.Class>StreetClass.Trunk || parent.Class<StreetClass.Street ||
                    Math.Abs(CityPoint.Dot(older.Axis,outward))<.85)continue;
                int start=CityPoint.Dot(g.PA(parent)-g.PB(parent),outward)<0?parent.A:parent.B;
                int gate=parent.A==start?parent.B:parent.A;
                double separation=(g.P(start)-b).Length;
                if(separation>Math.Max(22,(deck.Half+older.Half)*1.95) ||
                    (g.P(gate)-g.P(near)).Length>32 ||
                    !SameApproach(g,near,gate,44))continue;
                // Walk the far bank. A curve sample where two dry shoulders
                // meet gives a true T, with a setback from the bridge apex.
                int node=start,prev=older.Edge;
                double along=0;
                while(along<52 && g.Degree(node)==2)
                {
                    StreetEdge next=null;
                    foreach(int i in g.Nodes[node].Edges)
                        if(i!=prev && g.Edges[i].Alive)next=g.Edges[i];
                    if(next==null || next.Bridge || next.Class>StreetClass.Trunk)break;
                    int to=next.A==node?next.B:next.A;
                    var q=g.P(node);
                    var v=(g.P(to)-q).Normalized;
                    if(along>older.Half+half+3)
                    {
                        var u=(q-g.P(g.Edges[prev].A==node?g.Edges[prev].B:g.Edges[prev].A)).Normalized;
                        var normal=(v+u).Normalized.Perp;
                        if(CityPoint.Dot(normal,dir)<0)normal=normal*(-1);
                        double sine=CityPoint.Cross(dir,normal);
                        if(Math.Abs(sine)>.14 && CityPoint.Dot(normal,dir)>.28 &&
                           Math.Abs(CityPoint.Dot(u,normal))<.5)
                        {
                            double turn=CityPoint.Cross(q-a,normal)/sine;
                            var corner=a+dir*turn;
                            var stem=q-corner;
                            double offset=stem.Length;
                            if(turn>Math.Max(16,length*.34) && turn<length-10 && offset>12 &&
                               offset<51 && CityPoint.Dot(stem,normal)>0 &&
                               offset+turn<length+deck.Length*.65 &&
                               plots.LastAddress(a,b,deck.Half+8)<turn+half &&
                               Connect(node,corner,q,normal,Math.Min(turn,offset)))return true;
                        }
                    }
                    along+=(g.P(to)-q).Length;
                    prev=next.Id;node=to;
                }
            }
            return false;

            bool Connect(int node,CityPoint corner,CityPoint end,CityPoint normal,double room)
            {
                double trim=Math.Min(room*.36,10);
                var p=corner-dir*trim;
                var q=corner+normal*trim;
                var walk=new CityPoint[7];
                walk[0]=a;walk[6]=end;
                for(int i=0;i<=4;i++)
                {
                    double t=i*.25;
                    walk[i+1]=CityPoint.Lerp(CityPoint.Lerp(p,corner,t),CityPoint.Lerp(corner,q,t),t);
                }
                for(int i=1;i<walk.Length;i++)
                {
                    var x=walk[i-1];var z=walk[i];
                    if((x-z).Length<.4 || plots.Blocked(x,z,half+.6) ||
                        g.Reserves!=null && g.Reserves.Blocked(x,z,half+.6) ||
                        !CityAvenueConnections.DryShoulders(g,x,z,kind))return false;
                    foreach(int j in g.EdgesNear(x,z,half+17))
                    {
                        if(j==branch.Id || j==deck.Edge)continue;
                        var other=g.Edges[j];var v=g.PA(other);var w=g.PB(other);
                        if(CityGeometry.Intersect(x,z,v,w,out double fraction,out _) &&
                           (i!=walk.Length-1 || fraction<.9999))return false;
                        var scope=half+g.PavedHalfWidth(other.Class)+.6;
                        if(CityGeometry.SegmentDistance(x,v,w,out _)<scope ||
                           i<walk.Length-1 && CityGeometry.SegmentDistance(z,v,w,out _)<scope)return false;
                        if(other.A!=node && other.B!=node && (TooClose(other.A,v) || TooClose(other.B,w)))
                            return false;

                        bool TooClose(int k,CityPoint vertex)
                        {
                            if(CityGeometry.SegmentDistance(vertex,x,z,out _)>=scope)return false;
                            // The old lane may turn on several closely spaced
                            // samples. Accept its own shoulder inside the T,
                            // never a geometrically close but separate lane.
                            return i!=walk.Length-1 || (vertex-end).Length>scope ||
                                !SameApproach(g,k,node,scope*1.12);
                        }
                    }
                }
                // Every segment is dry, free of lots and has no crossings.
                // Commit in one pass after all checks, keeping the two nodes.
                branch.Alive=false;
                g.Edges[deck.Edge].Alive=false;
                for(int i=1;i<walk.Length;i++)g.InsertSurveyed(walk[i-1],walk[i],kind,branch.Era);
                return true;
            }
        }

        // Spatial proximity alone cannot prove that the two entrances
        // share a road. A cliff or a divided junction may separate them.
        static bool SameApproach(CityStreetGraph g,int a,int b,double budget)
        {
            if(a==b)return true;
            var cost=new Dictionary<int,double>{{a,0}};
            var pending=new Queue<int>();pending.Enqueue(a);
            while(pending.Count>0)
            {
                int node=pending.Dequeue();
                foreach(int i in g.Nodes[node].Edges)
                {
                    var e=g.Edges[i];
                    if(!e.Alive || e.Bridge || e.Class>StreetClass.Trunk)continue;
                    int next=e.A==node?e.B:e.A;
                    double metres=cost[node]+(g.P(node)-g.P(next)).Length;
                    if(metres>budget || cost.TryGetValue(next,out double old) && old<=metres)continue;
                    if(next==b)return true;
                    cost[next]=metres;pending.Enqueue(next);
                }
            }
            return false;
        }
    }
}
