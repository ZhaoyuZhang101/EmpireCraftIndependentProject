using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // The first vertex is the parent street centre. The sidewalk bake
        // cuts the walk at its surveyed kerb and connects it to the A* graph.
        readonly List<CityPoint[]> greenways=new List<CityPoint[]>();
        public IReadOnlyList<CityPoint[]> Greenways=>greenways;

        int OpenGreenways(CityGrowth city)
        {
            var g=city.Graph;
            if(g.Survey==null || city.Site.UnwalledVillage)return 0;
            var property=new CityParcelIndex();
            foreach(var lot in Lots)
            {
                if(lot.Zone==CityZone.Field)property.Add(lot.Outline?.ToArray());
                foreach(var b in lot.Buildings)property.Add(b.Footprint);
            }
            foreach(var b in Facilities)property.Add(b.Footprint);
            if(city.PassengerTerminal is CityRailTerminal stop)
            {
                property.Add(stop.Plot);
                property.Add(stop.Walk);
            }
            int removed=0;
            bool Minor(StreetEdge e)=>e.Alive && e.Era>=4 && !e.Bridge && e.Class<=StreetClass.Street;
            // A secondary fork which immediately rejoins the same avenue
            // must enclose a usable block. Otherwise it only consumes the
            // refuge and the waiting area at a bridge landing.
            foreach(var e in g.Edges)
            {
                if(!Minor(e))continue;
                var a=g.PA(e);var b=g.PB(e);
                if((b-a).Length>34 || property.Blocked(a,b,g.PavedHalfWidth(e.Class)+1.8))continue;
                foreach(int i in g.Nodes[e.A].Edges)
                {
                    var s=g.Edges[i];
                    if(!s.Alive || s==e || s.Bridge || s.Class>=StreetClass.Expressway)continue;
                    int via=s.A==e.A?s.B:s.A;
                    if(via==e.B || g.Degree(via)<3)continue;
                    var q=g.P(via);
                    var x=q-a;var y=b-q;
                    if(Math.Abs(CityPoint.Dot(x.Normalized,y.Normalized))>.40 ||
                        Math.Abs(CityPoint.Cross(x,y))>510)continue;
                    foreach(int j in g.Nodes[via].Edges)
                    {
                        var t=g.Edges[j];
                        if(!t.Alive || t.Bridge || t.Class>=StreetClass.Expressway ||
                           (t.A==via?t.B:t.A)!=e.B || Math.Max((int)s.Class,(int)t.Class)<(int)StreetClass.Arterial)continue;
                        e.Alive=false;removed++;break;
                    }
                    if(!e.Alive)break;
                }
            }

            // Trace a whole blind spur back to the first junction. Inspect
            // the eaves, not just its endpoint: a frontage midway along a
            // block, a station forecourt or an older lane keeps its access.
            var spur=new List<int>();
            var chain=new List<CityPoint>();
            for(int leaf=0;leaf<g.Nodes.Count;leaf++)
            {
                if(g.Degree(leaf)!=1)continue;
                spur.Clear();chain.Clear();
                int node=leaf,previous=-1;
                chain.Add(g.P(leaf));
                double length=0;
                while(spur.Count<10)
                {
                    StreetEdge edge=null;
                    foreach(int id in g.Nodes[node].Edges)
                        if(id!=previous && g.Edges[id].Alive){edge=g.Edges[id];break;}
                    if(edge==null || !Minor(edge))break;
                    int next=edge.A==node?edge.B:edge.A;
                    var a=g.P(node);var b=g.P(next);
                    double width=g.PavedHalfWidth(edge.Class);
                    length+=(b-a).Length;
                    // Use the full garden setback at the tip but do not
                    // mistake houses facing the parent road for clients.
                    var testEnd=CityPoint.Lerp(b,a,Math.Min(.45,8/Math.Max(.1,(b-a).Length)));
                    if(length>165 || property.Blocked(a,testEnd,width+10.5) ||
                       city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<57 ||
                       g.Reserves!=null && g.Reserves.Blocked(a,b,width+2))break;
                    spur.Add(edge.Id); chain.Add(b);
                    node=next;previous=edge.Id;
                    if(g.Degree(node)!=2)break;
                }
                if(spur.Count==0 || g.Degree(node)<3)continue;
                var tip=g.P(leaf);
                bool riverside=false;
                foreach(var p in chain)
                {
                    for(int i=0;i<12;i++)
                    {
                        var q=p+CityPoint.FromAngle(i*Math.PI/6,19);
                        if(g.Survey.IsWater(q.X,q.Y)){riverside=true;break;}
                    }
                    if(riverside)break;
                }
                if(!riverside && length>20)continue;
                foreach(int id in spur){g.Edges[id].Alive=false;removed++;}
                if(length<24 || !riverside)continue;
                chain.Reverse();
                // Leave rounding room on land. If a corner cannot be
                // filleted without entering the channel keep the survey.
                var walk=new List<CityPoint>{chain[0]};
                for(int k=1;k<chain.Count-1;k++)
                {
                    var a=chain[k-1];var p=chain[k];var b=chain[k+1];
                    var v=p-a;var w=b-p;
                    double setback=Math.Min(9,Math.Min(v.Length,w.Length)*.33);
                    var u=p-v.Normalized*setback;var z=p+w.Normalized*setback;
                    var mid=(u+z+p*2)*.25;
                    if(setback<1 || g.Survey.IsWater(mid.X,mid.Y) || g.InPaving(mid,1.5))
                        {walk.Add(p);continue;}
                    for(int j=0;j<=5;j++)
                    {
                        double t=j*.2;
                        walk.Add(CityPoint.Lerp(CityPoint.Lerp(u,p,t),CityPoint.Lerp(p,z,t),t));
                    }
                }
                walk.Add(tip);
                bool clear=true;
                for(int k=1;k<walk.Count && clear;k++)
                {
                    var a=walk[k-1];var b=walk[k];var u=(b-a).Normalized;
                    double len=(b-a).Length;
                    int n=Math.Max(1,(int)Math.Ceiling(len/1.4));
                    for(int j=0;j<=n;j++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/n);
                        for(int side=-1;side<=1;side++)
                        {
                            var q=p+u.Perp*(1.4*side);
                            if(g.Survey.StopRoad(q.X,q.Y) || g.Survey.IsWater(q.X,q.Y))clear=false;
                        }
                    }
                    if(property.Blocked(a,b,1.8))clear=false;
                }
                if(!clear)continue;
                greenways.Add(walk.ToArray());
                heritageIndex??=new CityParcelIndex();
                gardenParts??=new List<CityGardenPart>();
                for(int k=1;k<walk.Count;k++)
                {
                    var a=walk[k-1];var b=walk[k];var u=(b-a).Normalized;
                    heritageIndex.Strip(a,b,1.51,city.Site.HalfExtent);
                    property.Strip(a,b,1.51,city.Site.HalfExtent);
                    double len=(b-a).Length;
                    for(double x=5;x<len-2;x+=10.8)
                    for(int side=-1;side<=1;side+=2)
                    {
                        var p=a+u*x+u.Perp*(5.15*side);
                        if(!city.Field.Inside(p) || g.InPaving(p,3) || property.Blocked(p,p,3.12))continue;
                        var crown=CityGeometry.Quad(p,u,2.36,2.36);
                        if(!OnLand(city,p,crown))continue;
                        uint h=(uint)CityRng.Hash(city.Site.Seed,(long)(p.X*10),(long)(p.Y*10));
                        gardenParts.Add(new CityGardenPart(p,u,CityGardenKind.Avenue,2.36,h));
                        property.Add(crown);heritageIndex.Add(crown);
                    }
                }
            }
            return removed;
        }
    }
}
