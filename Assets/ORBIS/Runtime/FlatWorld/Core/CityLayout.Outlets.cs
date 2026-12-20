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

        // A long unsplit approach may serve only the first few doors.
        // Preserve enough pavement for the final doorway and turning room.
        void ReserveFarmOutlets(CityGrowth city,(double fromA,double fromB,bool used)[] access)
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
                    double cut=use.used?(at==edge.A?use.fromA:use.fromB):length;
                    // Leave the market square, crossing shoulders and the
                    // stop at the last occupied cross street fully served.
                    bool end=g.StreetDegree(next)!=2 || (b-city.Site.Centre).Length<.1;
                    if(end)cut=Math.Min(cut,length-10);
                    if(cut<6)break;
                    if(cut<length)
                    {
                        ReserveOutlet(edge.Id,n.P,CityPoint.Lerp(a,b,cut/length),(a-b).Normalized);
                        break;
                    }
                    ReserveOutlet(edge.Id,n.P,default,default);
                    if(end)break;
                    previous=edge.Id;at=next;
                }
            }
        }

        internal int FinishOutlets(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            if(city.Era<5 || city.Site.UnwalledVillage || city.Contracts!=null)return 0;
            int changed=0;
            var chain=new List<int>();
            foreach(var n in g.Nodes)
            {
                if(g.StreetDegree(n.Id)!=1)continue;
                chain.Clear();
                var tip=n.P;
                int node=n.Id,last=-1;
                double length=0;
                int pending=0;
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
                    if(arm==null || arm.Era!=0 || arm.Class!=StreetClass.Expressway || arm.Bridge)break;
                    int next=arm.A==node?arm.B:arm.A;
                    var a=g.P(node);var b=g.P(next);
                    length+=(b-a).Length;
                    // Exclude houses fronting the parent avenue at the
                    // junction. A service farther down the branch counts.
                    var end=g.StreetDegree(next)==2?b:CityPoint.Lerp(b,a,Math.Min(.45,12/(b-a).Length));
                    // A front door near the ring does not put the next
                    // three hundred metres of country road into service.
                    // Keep the entire segment carrying the outermost door.
                    if(pending==chain.Count && property.LastAddress(end,a,g.PavedHalfWidth(arm.Class)+11)<=0 &&
                       (!city.Station.HasValue || CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)>=50) &&
                       g.Reserves?.Blocked(a,b,20)!=true)
                    {
                        pending++;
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
                    if(e.Alive && (e.Bridge || g.IsSlipArm(e,node)))protectedApproach=true;
                }
                if(protectedApproach)continue;
                for(int i=0;i<chain.Count;i++)
                {
                    int id=chain[i];
                    g.Edges[id].Class=(i<pending?length:length-empty)<75?StreetClass.Street:StreetClass.Trunk;
                    if(i<pending)(outlets??=new Dictionary<int,CityPoint>())[id]=tip;
                    changed++;
                }
            }
            return changed;
        }
    }
}
