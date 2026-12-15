using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // Same stable values as LivelihoodSystem. Do not make the terrain
    // assembly depend on the economy or call into it on a survey thread.
    public enum CountryTrade : sbyte { None=-1, Grain, Forest, Mine, Pasture, Fish }

    public sealed partial class CityGrowth
    {
        internal CityPoint RuralAxis;
        void GrowVillage(int era)
        {
            Graph.PlanEra=Math.Min(1,era);
            if(Era>=0){Era=Math.Max(Era,era);return;}
            Era=era;
            double longest=0;
            RuralAxis=new CityPoint(1,0);
            foreach(var e in Graph.Edges)
            {
                if(!e.Alive || e.Class!=StreetClass.Trunk)continue;
                var a=Graph.PA(e);var b=Graph.PB(e);
                if(CityPoint.Distance(a,C)>.1 || CityPoint.Distance(a,b)<=longest)continue;
                longest=CityPoint.Distance(a,b);
                RuralAxis=(b-a).Normalized;
            }
            // Lanes bend once or twice around the cultivated strips. Start
            // each on the existing network and stop at the last dry shoulder.
            var rng=new CityRng(Site.Seed^0xed10328u);
            int sides=Site.RuralStage>=2 ? 5 : Site.RuralStage==1 ? 4 : 3;
            for(int i=0;i<sides;i++)
            {
                int side=(i&1)==0?1:-1;
                double along=i==0 ? 0 : i==1 ? -21 : i==2 ? 45 : i==3 ? 64 : -76;
                var guess=C+RuralAxis*along;
                CityPoint start=C;
                double best=double.MaxValue;
                foreach(var edge in Graph.Edges)
                {
                    if(!edge.Alive || edge.Class!=StreetClass.Trunk)continue;
                    var a=Graph.PA(edge);var b=Graph.PB(edge);
                    double gap=CityGeometry.SegmentDistance(guess,a,b,out var t);
                    if(gap>=best)continue;
                    var x=CityPoint.Lerp(a,b,t);
                    if(!Clear(x,2))continue;
                    best=gap;start=x;
                }
                if(i!=0 && best>13)continue;
                double theta=RuralAxis.Angle+side*(Math.PI*.5+rng.Range(-.24,.24));
                int steps=2+Site.RuralStage;
                for(int j=0;j<steps;j++)
                {
                    double span=rng.Range(32,56);
                    var end=start+CityPoint.FromAngle(theta,span);
                    while(span>=10 && !DryLine(start,end,2))
                    {
                        span-=5;
                        end=start+CityPoint.FromAngle(theta,span);
                    }
                    if(span<10 || Graph.Insert(start,end,StreetClass.Lane,(byte)era).Count==0)break;
                    start=end;
                    theta+=rng.Range(-.29,.29);
                    if(span<26)break;
                }
            }
            foreach(var e in Graph.Edges)
                if(e.Alive && e.Class==StreetClass.Lane)
                    Field.StampSegment(CityField.Urban,Graph.PA(e),Graph.PB(e),12);
        }
    }

    public sealed partial class CityLayout
    {
        public static double VillageHouseReach(int stage)=>56+stage*17;

        // Rectangles in local land-survey coordinates. A common long axis
        // follows each farm road, so neighbouring owners share a headland.
        void SettleVillage(CityGrowth city)
        {
            var g=city.Graph;
            var site=city.Site;
            var rng=new CityRng(site.Seed^0x24d62c04u);
            var occupied=new List<CityPoint[]>();
            bool ClearPlot(CityPoint at,CityPoint[] shape)
            {
                if(!city.Field.Inside(at) || !OnLand(city,at,shape) || OnRoad(g,shape))return false;
                foreach(var other in occupied)if(CityGeometry.ConvexOverlap(other,shape))return false;
                // The outline can enclose a pond. Also check the interior.
                if(site.Terrain!=null)
                {
                    var u=shape[1]-shape[0];var v=shape[3]-shape[0];
                    int nx=(int)Math.Ceiling(u.Length/4),ny=(int)Math.Ceiling(v.Length/4);
                    for(int i=1;i<nx;i++)for(int j=1;j<ny;j++)
                    {
                        var p=shape[0]+u*((double)i/nx)+v*((double)j/ny);
                        if(site.Terrain.IsWater(p.X,p.Y)||site.Terrain.IsSteep(p.X,p.Y))return false;
                    }
                }
                return true;
            }
            var streets=new List<StreetEdge>();
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail)continue;
                if(CityGeometry.SegmentDistance(site.Centre,g.PA(e),g.PB(e),out _)>220)continue;
                streets.Add(e);
            }
            double Proximity(StreetEdge e)=>CityGeometry.SegmentDistance(site.Centre,g.PA(e),g.PB(e),out _);
            streets.Sort((a,b)=>
            {
                int rank=Proximity(a).CompareTo(Proximity(b));
                return rank!=0?rank:a.Id.CompareTo(b.Id);
            });
            int stage=site.RuralStage;
            bool grain=site.Trade==CountryTrade.Grain;
            var roles=new List<CityBuildingKind>();
            roles.Add(site.Trade switch
            {
                CountryTrade.Grain => city.Era==0 ? CityBuildingKind.Store : CityBuildingKind.Granary,
                CountryTrade.Pasture => CityBuildingKind.Pen,
                CountryTrade.Forest or CountryTrade.Mine => CityBuildingKind.Workshop,
                _=>CityBuildingKind.Store
            });
            var dwelling=city.Era==0 ? CityBuildingKind.Hut : CityBuildingKind.House;
            roles.Add(dwelling);roles.Add(dwelling);
            if(stage>=1)roles.Add(CityBuildingKind.Store);
            if(stage>=2)roles.Add(CityBuildingKind.Market);
            // Survey the founding households first. Later arrivals take infill
            // sites between registered fields. A population tick cannot spend
            // a different number of random draws before the field boundaries.
            int founding=5+stage*3;
            int homes=Math.Min(9+stage*6,founding+city.Population/130);
            int built=0;
            void Houses(int target)
            {
                for(int pass=0;pass<2 && built<target;pass++)
                foreach(var e in streets)
                {
                    var a=g.PA(e);var b=g.PB(e);
                    if((a-site.Centre).Length>(b-site.Centre).Length)(a,b)=(b,a);
                    var axis=(b-a).Normalized;
                    double span=Math.Min(78,(b-a).Length);
                    for(double d=6+rng.Range(0,4);d<=span+1 && built<target;d+=rng.Range(14,21))
                    for(int side=1;side>=-1 && built<target;side-=2)
                    {
                        if(pass==0 && built>=3 && rng.Range(0,1)<.31)continue;
                        var kind=built<roles.Count ? roles[built] : dwelling;
                        if(pass==1 && built==0)kind=CityBuildingKind.Store;
                        double front=W(kind)*.5+1, depth=D(kind)*.5+1.15;
                        var p=a+axis*d+axis.Perp*(side*(g.PavedHalfWidth(e.Class)+depth+rng.Range(.45,3.3)));
                        if((p-site.Centre).Length>VillageHouseReach(stage))continue;
                        var yard=CityGeometry.Quad(p,axis,front,depth);
                        if(!ClearPlot(p,yard))continue;
                        var home=Make(kind,p,axis*(-side),front*2-2,depth*2-2.3,1);
                        var lot=new CityLot { Zone=CityZone.Tribe,Frontage=true,Outline=new List<CityPoint>(yard) };
                        lot.Buildings.Add(home);
                        Lots.Add(lot);occupied.Add(yard);built++;
                    }
                }
            }
            Houses(grain ? founding : homes);
            if(!grain && site.Trade!=CountryTrade.Pasture)return;
            int fields=0;
            int budget=stage==0 ? 10 : stage==1 ? 16 : 22;
            // Large fields in open country, compact kitchen gardens on
            // constrained banks. Each plot abuts a usable lane headland.
            for(int pass=0;pass<4 && fields<budget;pass++)
            foreach(var e in streets)
            {
                var a=g.PA(e);var b=g.PB(e);
                var axis=(b-a).Normalized;
                double span=(b-a).Length;
                double width=pass switch {0=>34,1=>23,2=>15,_=>11};
                if(span<width*.45)continue;
                int divisions=Math.Max(1,(int)Math.Floor(span/(width+1.4)));
                double spacing=span/divisions;
                for(int step=0;step<divisions && fields<budget;step++)
                for(int side=-1;side<=1 && fields<budget;side+=2)
                {
                    var shoulder=a+axis*((step+.5)*spacing);
                    if((shoulder-site.Centre).Length>190)continue;
                    double depth=pass switch {0=>rng.Range(52,108),1=>rng.Range(32,54),2=>rng.Range(19,32),_=>rng.Range(11,19)};
                    var p=shoulder+axis.Perp*(side*(g.PavedHalfWidth(e.Class)+depth*.5+1.7));
                    double longSide=Math.Max(10,Math.Min(spacing-1.6,width*1.3));
                    var rows=CityGeometry.Quad(p,axis,longSide*.5,depth*.5);
                    if(!ClearPlot(p,rows))continue;
                    Lots.Add(new CityLot { Zone=grain ? CityZone.Field : CityZone.Park, Outline=new List<CityPoint>(rows) });
                    occupied.Add(rows);fields++;
                }
            }
            if(grain && built<homes)
            {
                rng=new CityRng(site.Seed^0x5072bd31u);
                Houses(homes);
            }
        }
    }
}
