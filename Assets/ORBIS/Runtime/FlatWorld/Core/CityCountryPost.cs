using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CitySite
    {
        public CountryPostClaim CountryClaim;
    }

    // A detached survey can test the founder's own land, without reading the
    // live empire, room occupancy or player controls on a generation thread.
    public sealed class CountryPostClaim
    {
        public readonly int Province,Realm,Residents,Era;
        public readonly uint Colour;
        public readonly Func<CityPoint,int> OwnedTile;
        public readonly Func<CityPoint,double,bool> OwnedDisc;
        public CountryPostClaim(int province,int realm,uint colour,int residents,int era,Func<CityPoint,int> ownedTile)
            :this(province,realm,colour,residents,era,ownedTile,null){}
        public CountryPostClaim(int province,int realm,uint colour,int residents,int era,Func<CityPoint,int> ownedTile,
            Func<CityPoint,double,bool> ownedDisc)
        {
            Province=province; Realm=realm; Colour=colour; Residents=residents; Era=era; OwnedTile=ownedTile;
            OwnedDisc=ownedDisc;
        }
    }

    public sealed class CountryLookout
    {
        public readonly int Province,Realm,Tile,Era;
        public readonly uint Colour;
        public readonly CityPoint Centre,Road,Axis;
        public readonly CityPoint[] Footprint;
        // Local +Z points away from the path. The stairs descend on -Z.
        internal CountryLookout(CountryPostClaim claim,int tile,int era,CityPoint point,CityPoint road,CityPoint axis)
        {
            Province=claim.Province; Realm=claim.Realm; Colour=claim.Colour;
            Tile=tile; Era=era; Centre=point; Road=road; Axis=axis;
            Footprint=CityGeometry.Quad(point,axis,3.22,3.22);
        }

        public static int Shift(double hour) => ((int)Math.Floor((hour+18)/6)%4+4)%4;
        public static int Style(int era) => era<2?0:era<4?1:2;
        public static double Deck(int era) => Style(era) switch{0=>4.35,1=>5.75,_=>5.10};
    }

    public sealed partial class CityLayout
    {
        public CountryLookout CountryPost {get;private set;}

        // Sample actual, accessible roads after buildings and crops have been
        // allocated. A post is optional. Never carve out a field to place one.
        public void SurveyCountryPost(CityGrowth city,CountryPostClaim claim)
        {
            CountryPost=null;
            if(claim?.OwnedTile==null || claim.Province<1 || claim.Realm<0 || claim.Residents<2 ||
                city==null || city.Era<0 || city.Site.Terrain==null || city.Contracts!=null)return;
            var graph=city.Graph;
            var site=city.Site;var origin=site.Centre;
            if(graph.Nodes.Count<2 || claim.OwnedTile(origin)<0)return;
            double limit=Math.Min(CityMapRaster.Extent(city)-11,site.UnwalledVillage?177:385);
            double minimum=site.UnwalledVillage?26:Math.Max(67,city.StockadeRadius+8);
            if(limit<=minimum)return;
            int era=Math.Max(city.Era,claim.Era);
            var terrain=site.Terrain;
            bool Dry(CityPoint p)=>!terrain.IsWater(p.X,p.Y) && !terrain.IsSteep(p.X,p.Y);
            int root=graph.FindNode(origin,14);
            if(root<0)return;
            // Walk only the local component of the market. A disconnected
            // lane remnant on the dry side of a channel is not an approach.
            var reached=new HashSet<int>{root};
            var pending=new Queue<int>();
            pending.Enqueue(root);
            while(pending.Count!=0 && reached.Count<1400)
            {
                int node=pending.Dequeue();
                foreach(int id in graph.Nodes[node].Edges)
                {
                    var edge=graph.Edges[id];
                    if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Expressway)continue;
                    int next=edge.A==node?edge.B:edge.A;
                    if((graph.P(next)-origin).Length>limit+44 || !reached.Add(next))continue;
                    pending.Enqueue(next);
                }
            }
            var obstacles=new CityParcelIndex();
            foreach(var lot in Lots)
            {
                if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park)obstacles.Add(lot.Outline?.ToArray());
                foreach(var b in lot.Buildings)obstacles.Add(b.Footprint);
            }
            foreach(var gate in PreservedGates)obstacles.Add(gate.Shape);
            foreach(var b in Facilities)obstacles.Add(b.Footprint);
            foreach(var w in city.Walls)
            {
                if(w.Demolished || w.Outline==null)continue;
                for(int j=0;j<w.Outline.Count;j++)
                    obstacles.Strip(w.Outline[j],w.Outline[(j+1)%w.Outline.Count],WallClearance(w)+2,limit+16);
            }
            if(city.PassengerTerminal!=null)
            {
                obstacles.Add(city.PassengerTerminal.Plot);
                obstacles.Add(city.PassengerTerminal.Walk);
            }
            double best=double.NegativeInfinity;
            int examined=0;
            foreach(int id in graph.EdgesNear(origin,origin,limit))
            {
                var edge=graph.Edges[id];
                if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Expressway ||
                    !reached.Contains(edge.A) && !reached.Contains(edge.B))continue;
                var a=graph.PA(edge);var b=graph.PB(edge);var d=b-a;double span=d.Length;
                if(span<12 || CityGeometry.SegmentDistance(origin,a,b,out _)>limit+10)continue;
                var u=d*(1/span);
                double verge=graph.PavedHalfWidth(edge.Class);
                bool reserved=OutletSegment(id,a,b,out _,out var start,out var end);
                int steps=Math.Max(1,(int)Math.Floor(span/9));
                for(int k=0;k<steps;k++)
                {
                    var point=a+u*((k+.5)*span/steps);
                    // The watch must reach the entrance on a built portion
                    // of the local road even after a regional link closes.
                    if(reserved && CityGeometry.SegmentDistance(point,start,end,out _)<3)continue;
                    double dist=(point-origin).Length;
                    if(dist<minimum || dist>limit)continue;
                    if(++examined>768)return;
                    for(int s=-1;s<=1;s+=2)
                    {
                        var axis=u*s;
                        var away=axis.Perp;
                        var mouth=point+away*(verge-.2);
                        var at=mouth+away*9.8;
                        if((at-origin).Length>limit || graph.InPaving(at,4.9) || !Dry(at))continue;
                        int tile=claim.OwnedTile(at);
                        if(tile<0 || claim.OwnedTile(mouth)<0)continue;
                        if(obstacles.Blocked(at,at,4.98) || obstacles.Blocked(mouth,at,1.55))continue;
                        bool clear=true;
                        foreach(var w in city.Walls)
                            if(!w.Demolished && w.Outline!=null && CityGeometry.Contains(w.Outline,at))
                                {clear=false;break;}
                        if(!clear)continue;
                        // A provincial edge receives priority, but every pier,
                        // landing and path sample still lies on owned dry land.
                        int border=0;
                        for(int i=-1;i<=1 && clear;i++)
                        for(int j=-1;j<=1;j++)
                        {
                            var v=axis*i+away*j;
                            var corner=at+v*3.45;
                            if(!Dry(corner) || claim.OwnedTile(corner)<0){clear=false;break;}
                            if(claim.OwnedTile(at+v*24)<0)border++;
                        }
                        for(int i=0;i<=10 && clear;i++)
                        {
                            var p=CityPoint.Lerp(mouth,at,i*.1);
                            if(i>=2 && graph.InPaving(p,.88))clear=false;
                            if(!Dry(p) || !Dry(p-axis) || !Dry(p+axis) || claim.OwnedTile(p)<0)clear=false;
                        }
                        if(!clear || !CitySite.HoldsRectangle(null,at,axis*3.45,away*3.45,claim.OwnedDisc) ||
                           !CitySite.HoldsRectangle(null,(mouth+at)*.5,away*4.9,axis*1.55,claim.OwnedDisc) ||
                           site.Interferes(CityGeometry.Quad(at,axis,3.45,3.45)) ||
                           site.Interferes(CityGeometry.Quad((mouth+at)*.5,away,4.9,1.55)))continue;
                        double score=border*5+Math.Min(1,dist/limit)*9+(edge.Class==StreetClass.Trunk?4:0);
                        if(score<=best)continue;
                        best=score;
                        CountryPost=new CountryLookout(claim,tile,era,at,mouth,axis);
                    }
                }
            }
        }
    }
}
