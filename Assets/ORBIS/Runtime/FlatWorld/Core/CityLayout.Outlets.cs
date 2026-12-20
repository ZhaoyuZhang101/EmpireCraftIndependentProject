using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A founding trunk can extend well beyond the metropolitan ring.
        // Only its centreline was reserved. Preserve that line and make the
        // endpoint usable for a paid approach, but do not give a dead-end
        // survey the width or the cartographic priority of a motorway.
        Dictionary<int,CityPoint> outlets;
        Dictionary<int,(CityPoint cut,CityPoint direction)> frontage;
        Dictionary<int,(CityPoint tip,CityPoint cut,CityPoint direction)> farmBranches;
        public bool SurveyedOutlet(int edge,out CityPoint tip)
        {
            tip=default;
            return outlets!=null && outlets.TryGetValue(edge,out tip);
        }

        // Return the reserved part in the supplied drawing order. The
        // road graph itself retains its original endpoints for freight,
        // street joins, replay and the existing property register.
        public bool OutletSegment(int edge,CityPoint a,CityPoint b,out CityPoint tip,
            out CityPoint start,out CityPoint end)
        {
            start=a;end=b;
            if(!SurveyedOutlet(edge,out tip))return false;
            if(frontage==null || !frontage.TryGetValue(edge,out var split))return true;
            double x=CityPoint.Dot(a-split.cut,split.direction);
            double y=CityPoint.Dot(b-split.cut,split.direction);
            if(x<=0 && y<=0)return false;
            if(x<0)start=CityPoint.Lerp(a,b,x/(x-y));
            if(y<0)end=CityPoint.Lerp(a,b,x/(x-y));
            return true;
        }

        void ReserveOutlet(int id,CityPoint tip,CityPoint cut,CityPoint direction)
        {
            (outlets??=new Dictionary<int,CityPoint>())[id]=tip;
            if(direction.Length>.5)
                (frontage??=new Dictionary<int,(CityPoint,CityPoint)>())[id]=(cut,direction);
        }

        // One saved edge may have three uses. Lay them out in order from
        // the market towards the boundary, even on a clipped or curved map.
        public readonly struct OutletRun
        {
            public readonly CityPoint Tip,Start,Door,Field,End;
            internal OutletRun(CityPoint tip,CityPoint start,CityPoint door,CityPoint field,CityPoint end)
            {Tip=tip;Start=start;Door=door;Field=field;End=end;}
        }

        public bool PrintedOutlet(int id,CityPoint a,CityPoint b,out OutletRun run)
        {
            run=default;
            bool reserved=OutletSegment(id,a,b,out var tip,out var first,out var last);
            if(farmBranches!=null && farmBranches.TryGetValue(id,out var branch))
            {
                bool reverse=CityPoint.Dot(b-a,branch.direction)<0;
                if(reverse)(a,b)=(b,a);
                var field=reserved?(reverse?last:first):b;
                double near=CityPoint.Dot(a-branch.cut,branch.direction);
                double far=CityPoint.Dot(field-branch.cut,branch.direction);
                var door=far<=0?field:near>=0?a:CityPoint.Lerp(a,field,near/(near-far));
                if(!reserved && door.Equals(b))return false;
                run=new OutletRun(branch.tip,a,door,field,b);
                return true;
            }
            if(!reserved)return false;
            bool fromTip=!last.Equals(b) || first.Equals(a) && (a-tip).Length<(b-tip).Length;
            run=fromTip?new OutletRun(tip,b,last,last,a):new OutletRun(tip,a,first,first,b);
            return true;
        }

        public bool FarmApproach(int edge,out CityPoint tip)
        {
            if(farmBranches!=null && farmBranches.TryGetValue(edge,out var branch))
            {tip=branch.tip;return true;}
            tip=default;return false;
        }

        // A long unsplit approach may serve only the first few doors.
        // Preserve enough pavement for the final doorway and turning room.
        void ReserveFarmOutlets(CityGrowth city,FarmUse[] access)
        {
            var g=city.Graph;
            foreach(var n in g.Nodes)
            {
                if(g.StreetDegree(n.Id)!=1 || (n.P-city.Site.Centre).Length<18)continue;
                bool protectedEnd=false;
                foreach(var join in city.Site.Twins)
                    if((join.Centre-n.P).Length<24){protectedEnd=true;break;}
                if(protectedEnd)continue;
                int at=n.Id,previous=-1;
                bool reachedField=false;
                while(true)
                {
                    StreetEdge edge=null;
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        var e=g.Edges[id];
                        if(id==previous || !e.Alive || e.Class==StreetClass.Rail)continue;
                        if(edge!=null){edge=null;break;}
                        edge=e;
                    }
                    if(edge==null || edge.Bridge || edge.Class!=StreetClass.Trunk ||
                       edge.Era!=0 || edge.Id>=access.Length)break;
                    int next=edge.A==at?edge.B:edge.A;
                    var a=g.P(at);var b=g.P(next);
                    double length=(b-a).Length;
                    if((b-city.Site.Centre).Length>(a-city.Site.Centre).Length+.1)break;
                    var use=access[edge.Id];
                    double cut=reachedField?0:use.used?(at==edge.A?use.fromA:use.fromB):length;
                    double door=use.occupied?(at==edge.A?use.doorA:use.doorB):length;
                    // Leave the market square, crossing shoulders and the
                    // stop at the last occupied cross street fully served.
                    bool end=g.StreetDegree(next)!=2 || (b-city.Site.Centre).Length<.1;
                    if(end)
                    {
                        cut=Math.Min(cut,length-10);
                        door=Math.Min(door,length-10);
                    }
                    if(cut<6 && cut<length)cut=0;
                    if(cut>0)
                    {
                        if(cut<length)ReserveOutlet(edge.Id,n.P,CityPoint.Lerp(a,b,cut/length),(a-b).Normalized);
                        else ReserveOutlet(edge.Id,n.P,default,default);
                    }
                    if(door>=6 && door>cut+.01)
                        (farmBranches??=new Dictionary<int,(CityPoint,CityPoint,CityPoint)>())[edge.Id]=
                            (n.P,CityPoint.Lerp(a,b,door/length),(a-b).Normalized);
                    if(end || door<length)break;
                    if(cut<length)reachedField=true;
                    previous=edge.Id;at=next;
                }
            }
        }

        internal int FinishOutlets(CityGrowth city,CityParcelIndex property,bool unjoined=false)
        {
            var g=city.Graph;
            if(city.Site.UnwalledVillage || city.Contracts!=null)return 0;
            if(city.Era<5)return FinishFloodedFords(city,property);
            int changed=0;
            bool redrawnDeck=false;
            var chain=new List<int>();
            // Ring zoning works by chord midpoint. A curved founding
            // road may be marked motorway for just a bridge or a stretch
            // of its landing. Match the uninterrupted public avenue on
            // either bank, up to the transition distance in Interchanges.
            StreetClass? Landing(StreetEdge deck,int at)
            {
                var previous=deck;
                double length=0;
                while(g.Degree(at)==2)
                {
                    StreetEdge arm=null;
                    foreach(int id in g.Nodes[at].Edges)
                        if(id!=previous.Id && g.Edges[id].Alive){arm=g.Edges[id];break;}
                    if(arm==null || arm.Era!=0 || arm.Bridge)return null;
                    int next=arm.A==at?arm.B:arm.A;
                    var entering=g.P(at)-g.P(previous.A==at?previous.B:previous.A);
                    var leaving=g.P(next)-g.P(at);
                    if(CityPoint.Dot(entering.Normalized,leaving.Normalized)<.8)return null;
                    if(arm.Class==StreetClass.Arterial || arm.Class==StreetClass.Trunk)return arm.Class;
                    length+=leaving.Length;
                    if(arm.Class!=StreetClass.Expressway || length>94)return null;
                    chain.Add(arm.Id);
                    previous=arm;at=next;
                }
                return null;
            }
            void ContinueAvenue(StreetClass kind)
            {
                foreach(int id in chain)g.Edges[id].Class=kind;
                changed+=chain.Count;
            }
            foreach(var span in Bridges)
            {
                var deck=g.Edges[span.Edge];
                if(span.Flyover || !deck.Alive || !deck.Bridge || deck.Era!=0)continue;
                chain.Clear();
                if(deck.Class==StreetClass.Expressway)
                {
                    if(Landing(deck,deck.A) is StreetClass kind && Landing(deck,deck.B)==kind)
                    {
                        chain.Add(deck.Id);
                        ContinueAvenue(kind);
                        redrawnDeck=true;
                    }
                }
                else if(deck.Class==StreetClass.Arterial || deck.Class==StreetClass.Trunk)
                {
                    if(Landing(deck,deck.A)==deck.Class)ContinueAvenue(deck.Class);
                    chain.Clear();
                    if(Landing(deck,deck.B)==deck.Class)ContinueAvenue(deck.Class);
                }
            }
            List<(int start,int stop)> waiting=null;
            foreach(var n in g.Nodes)
            {
                if(g.StreetDegree(n.Id)!=1)continue;
                chain.Clear();
                var tip=n.P;
                int node=n.Id,last=-1;
                double length=0;
                int pending=0,cut=n.Id;
                double empty=0;
                while(true)
                {
                    StreetEdge arm=null;
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var e=g.Edges[id];
                        if(id==last || !e.Alive || e.Class==StreetClass.Rail)continue;
                        if(arm!=null){arm=null;break;}
                        arm=e;
                    }
                    if(arm==null || arm.Era!=0 || arm.Class!=StreetClass.Expressway)break;
                    // A historic river crossing can be the only access to a
                    // detached ward. Treat both banks as one founding axis.
                    // A rail bridge, ramp or modern flyover never qualifies.
                    if(arm.Bridge && (!unjoined || !Bridges.Exists(s=>s.Edge==arm.Id && !s.Flyover)))break;
                    int next=arm.A==node?arm.B:arm.A;
                    var a=g.P(node);var b=g.P(next);
                    length+=(b-a).Length;
                    // Exclude houses fronting the parent avenue at the
                    // junction. A service farther down the branch counts.
                    var end=g.StreetDegree(next)==2?b:CityPoint.Lerp(b,a,Math.Min(.45,12/(b-a).Length));
                    // A front door near the ring does not put the next
                    // three hundred metres of country road into service.
                    // Keep the entire segment carrying the outermost door.
                    if(!arm.Bridge && pending==chain.Count && property.LastAddress(end,a,g.PavedHalfWidth(arm.Class)+11)<=0 &&
                       (!city.Station.HasValue || CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)>=50) &&
                       g.Reserves?.Blocked(a,b,20)!=true)
                    {
                        pending++;cut=next;
                        empty=length;
                    }
                    chain.Add(arm.Id);
                    last=arm.Id;node=next;
                    if(g.StreetDegree(node)!=2)break;
                }
                if(chain.Count==0 || g.StreetDegree(node)<2)continue;
                foreach(var twin in city.Site.Twins)
                    if((twin.Centre-tip).Length<24){pending=0;empty=0;}
                bool protectedApproach=false;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(e.Alive && (e.Bridge && e.Id!=last || g.IsSlipArm(e,node)))protectedApproach=true;
                }
                if(protectedApproach)continue;
                for(int i=0;i<chain.Count;i++)
                {
                    int id=chain[i];
                    var part=g.Edges[id];
                    redrawnDeck|=part.Bridge;
                    part.Class=(i<pending?length:length-empty)<75?StreetClass.Street:StreetClass.Trunk;
                    if(i<pending && !unjoined)(outlets??=new Dictionary<int,CityPoint>())[id]=tip;
                    changed++;
                }
                if(pending!=0 && unjoined)(waiting??=new List<(int,int)>()).Add((n.Id,cut));
            }
            // An occupied block cannot join a motorway. Give it access
            // as soon as a founding axis becomes an ordinary through road.
            // A new tee may split the survey: reserve only the live outer
            // tail, never the piece that now carries the last front door.
            if(changed!=0 && unjoined)changed+=RetireDetachedStreets(city,property,out _);
            if(waiting!=null)foreach(var (start,stop) in waiting)
            {
                chain.Clear();
                int at=start,previous=-1;
                double length=0;
                while(at!=stop && g.StreetDegree(at)==(previous<0?1:2))
                {
                    StreetEdge road=null;
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        var e=g.Edges[id];
                        if(e.Alive && id!=previous && e.Class!=StreetClass.Rail){road=e;break;}
                    }
                    if(road==null || road.Era!=0 || road.Bridge || road.Class!=StreetClass.Trunk &&
                       road.Class!=StreetClass.Street)break;
                    chain.Add(road.Id);
                    length+=(g.PA(road)-g.PB(road)).Length;
                    previous=road.Id;at=road.A==at?road.B:road.A;
                }
                foreach(int id in chain)
                {
                    if(at!=stop && length<75)g.Edges[id].Class=StreetClass.Street;
                    (outlets??=new Dictionary<int,CityPoint>())[id]=g.P(start);
                }
            }
            changed+=RoundFoundingCorners(city,property);
            var publicLinks=CityStreetInk.FoundingLinks(g);
            if(publicLinks!=null)
                foreach(int id in publicLinks)
                {
                    var link=g.Edges[id];
                    redrawnDeck|=link.Bridge;
                    link.Class=StreetClass.Trunk;
                    changed++;
                }
            if(redrawnDeck)Bridges=CityBridgeSurvey.Build(g,city.Era);
            // Establish the final public approaches first. Their width can
            // determine which old survey legs still need a new abutment.
            return changed+FinishFloodedFords(city,property);
        }
    }
}
