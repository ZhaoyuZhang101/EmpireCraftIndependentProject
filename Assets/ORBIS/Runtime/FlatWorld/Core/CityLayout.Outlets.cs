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
        public bool SurveyedOutlet(int edge,out CityPoint tip)
        {
            tip=default;
            return outlets!=null && outlets.TryGetValue(edge,out tip);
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
