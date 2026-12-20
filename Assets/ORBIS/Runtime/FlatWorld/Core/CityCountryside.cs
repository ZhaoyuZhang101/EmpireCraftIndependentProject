using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // Same stable values as LivelihoodSystem. Do not make the terrain
    // assembly depend on the economy or call into it on a survey thread.
    public enum CountryTrade : sbyte { None=-1, Grain, Forest, Mine, Pasture, Fish }

    public sealed partial class CitySite
    {
        public long RuralYears;
        public int RuralTechnology=-1;
        // Saved number of 150 m survey steps preceding the return lane.
        // Zero supplies a fixed reference for new or independent plans.
        public int MarketSteps;
        // Remember the plan already on the ground when first surveyed.
        // The two counts stop population growth from reassigning old slots.
        public int FirstVillageStage=-1,HamletSites,VillageSites;
        internal int VillageOrigin => FirstVillageStage>=0 && FirstVillageStage<=RuralStage ? FirstVillageStage : RuralStage;
    }

    // SettleVillage admits at most 21 numbered building sites. Three bits
    // per slot leave bit 63 clear, and zero is the legacy "unrecorded" value.
    // Only newly admitted slots receive the current period. A population dip
    // or a change of owner must not replace a previously recorded period.
    public static class VillageHistory
    {
        public const int MaxSites=21;
        public static int Founding(int stage)=>5+3*stage;
        public static int Budget(int stage,int population)=>stage<0 || stage>2?0:
            Math.Min(9+6*stage,Founding(stage)+Math.Max(0,population)/130);

        public static int Read(long years,int slot,int fallback)
        {
            if((uint)slot>=MaxSites)return fallback;
            int age=(int)(years>>(slot*3)&7)-1;
            return (uint)age<=5?age:fallback;
        }

        public static int Admitted(long years,int stage)
        {
            int limit=Budget(stage,int.MaxValue);
            while(limit>0 && Read(years,limit-1,-1)<0)limit--;
            return Math.Max(limit,Founding(stage));
        }

        public static long Register(long years,int stage,int population,int age)
        {
            int count=Budget(stage,population);
            if(count==0 || (uint)age>5)return years;
            long digit=age+1;
            for(int i=count-1;i>=0 && Read(years,i,-1)<0;i--)
                years=(years & ~(7L<<(i*3))) | digit<<(i*3);
            return years;
        }
    }

    public sealed partial class CityGrowth
    {
        internal CityPoint RuralAxis;
        // A village survey can be longer than the owner's land. Stop at
        // the last held dry cross-section, allowing for both future kerbs.
        void ClipMarketLane(List<CityPoint> line)
        {
            const double shoulder=4.8;
            for(int i=1;i<line.Count;i++)
            {
                var a=line[i-1];var b=line[i];
                if(Site.HoldsLane(a,b,shoulder))continue;
                var at=a;
                int steps=(int)Math.Ceiling((a-b).Length);
                for(int j=1;j<=steps;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/steps);
                    if(!Site.HoldsLane(a,p,shoulder))break;
                    if(!Field.IsWater(p) && Dry(p))at=p;
                }
                line.RemoveRange(i,line.Count-i);
                if((at-a).Length>=3)line.Add(at);
                return;
            }
        }

        void GrowVillage(int era)
        {
            // The market road is still the same narrow village road in
            // the pre-industrial periods. When the adjoining town paves it,
            // reserve a two-lane collector and its walks before field grants.
            Graph.PlanEra=era<4?Math.Min(1,era):era;
            Graph.LimitedFrontage=era>=4;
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
            int origin=Site.VillageOrigin;
            int sides=3+origin;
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
                int steps=2+origin;
                for(int j=0;j<steps;j++)
                {
                    double span=rng.Range(32,56);
                    var end=start+CityPoint.FromAngle(theta,span);
                    while(span>=10 && (!DryLine(start,end,2) ||
                       !Site.HoldsLane(start,end,Graph.PavedHalfWidth(StreetClass.Lane))))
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
            if(Site.Trade==CountryTrade.Grain)ExtendFarmAccess(era);
            foreach(var e in Graph.Edges)
                if(e.Alive && e.Class==StreetClass.Lane)
                    Field.StampSegment(CityField.Urban,Graph.PA(e),Graph.PB(e),12);
        }

        // A coastal village sometimes has only short streets ending at the
        // water. Survey a dry inland track before awarding house frontages.
        void ExtendFarmAccess(int era)
        {
            double frontage=0;
            var starts=new List<CityPoint>{C};
            foreach(var e in Graph.Edges)
            {
                if(!e.Alive || e.Bridge)continue;
                var a=Graph.PA(e);var b=Graph.PB(e);
                if(CityPoint.Distance(a,C)>100 && CityPoint.Distance(b,C)>100)continue;
                frontage+=Math.Min(90,CityPoint.Distance(a,b));
                if((a-C).Length>4 && (a-C).Length<55 && !starts.Contains(a))starts.Add(a);
                if((b-C).Length>4 && (b-C).Length<55 && !starts.Contains(b))starts.Add(b);
            }
            if(frontage>=182)return;
            CityPoint chosen=default,end=default;
            double best=0;
            foreach(var start in starts)
            for(int j=0;j<24;j++)
            {
                var axis=CityPoint.FromAngle(RuralAxis.Angle+Math.PI*j/12);
                bool parallel=false;
                foreach(var e in Graph.Edges)
                {
                    if(!e.Alive)continue;
                    var a=Graph.PA(e);var b=Graph.PB(e);
                    if((a-start).Length<1 && CityPoint.Dot((b-a).Normalized,axis)>.63 ||
                       (b-start).Length<1 && CityPoint.Dot((a-b).Normalized,axis)>.63)
                    {parallel=true;break;}
                }
                if(parallel)continue;
                double score=0;
                for(int d=4;d<=112;d+=4)
                {
                    var p=start+axis*d;
                    if((p-C).Length>143 || !Clear(p,2.1) || !Site.HoldsLane(start,p,2.1))break;
                    if(d>=9 && Graph.InPaving(p,2))break;
                    if(d<16)continue;
                    for(int side=-1;side<=1;side+=2)
                    {
                        if(!Clear(p+axis.Perp*(side*10),6))continue;
                        score+=Clear(p+axis.Perp*(side*23),7)?2:1;
                    }
                    if(score<=best || d<32)continue;
                    chosen=start;end=p;best=score;
                }
            }
            if(best>=5 && DryLine(chosen,end,1.65))Graph.Insert(chosen,end,StreetClass.Lane,(byte)era);
        }
    }

    public sealed partial class CityLayout
    {
        public static double VillageHouseReach(int stage)=>56+stage*17;
        public const double FarmLaneReach=190;

        // Rectangles in local land-survey coordinates. A common long axis
        // follows each farm road, so neighbouring owners share a headland.
        void SettleVillage(CityGrowth city)
        {
            var g=city.Graph;
            var site=city.Site;
            var rng=new CityRng(site.Seed^0x24d62c04u);
            var occupied=new List<CityPoint[]>();
            bool ClearPlot(CityPoint at,CityPoint[] shape,bool field=true)
            {
                if(!city.Field.Inside(at) || !OnLand(city,at,shape))return false;
                if(field ? !FieldAccess(city,shape) : site.Interferes(shape) || OnRoad(g,shape))return false;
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
            int stage=site.VillageOrigin;
            bool grain=site.Trade==CountryTrade.Grain;
            // Preserve the dimensions of the first survey even when a
            // later culture builds with different materials. Plot identity
            // is also the key into the working farm and the save file.
            int survey=VillageHistory.Read(site.RuralYears,0,city.Era);
            var roles=new List<CityBuildingKind>();
            roles.Add(site.Trade switch
            {
                CountryTrade.Grain => survey==0 ? CityBuildingKind.Store : CityBuildingKind.Granary,
                CountryTrade.Pasture => CityBuildingKind.Pen,
                CountryTrade.Forest or CountryTrade.Mine => CityBuildingKind.Workshop,
                _=>CityBuildingKind.Store
            });
            var dwelling=survey==0 ? CityBuildingKind.Hut : CityBuildingKind.House;
            roles.Add(dwelling);roles.Add(dwelling);
            if(stage>=1)roles.Add(CityBuildingKind.Store);
            if(stage>=2)roles.Add(CityBuildingKind.Market);
            // Survey the founding households first. Later arrivals take infill
            // sites between registered fields. A population tick cannot spend
            // a different number of random draws before the field boundaries.
            int founding=VillageHistory.Founding(stage);
            int Admitted()
            {
                if(stage==site.RuralStage)
                    return Math.Max(VillageHistory.Budget(stage,city.Population),VillageHistory.Admitted(site.RuralYears,stage));
                int old=stage==0?site.HamletSites:site.VillageSites;
                return Math.Clamp(old,VillageHistory.Founding(stage),VillageHistory.Budget(stage,int.MaxValue));
            }
            int homes=Admitted();
            int built=0,service=-1;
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
                        var kind=built==service ? (stage==1?CityBuildingKind.Store:CityBuildingKind.Market) :
                            built<roles.Count ? roles[built] : dwelling;
                        if(pass==1 && built==0)kind=CityBuildingKind.Store;
                        double front=W(kind)*.5+1, depth=D(kind)*.5+1.15;
                        var p=a+axis*d+axis.Perp*(side*(g.PavedHalfWidth(e.Class)+depth+rng.Range(.45,3.3)));
                        if((p-site.Centre).Length>VillageHouseReach(stage))continue;
                        var yard=CityGeometry.Quad(p,axis,front,depth);
                        if(!ClearPlot(p,yard,false))continue;
                        // Model fronts face local -Z. The depth axis points
                        // from the lane into the plot on either bank.
                        var home=Make(kind,p,axis*side,front*2-2,depth*2-2.3,1);
                        if(built==0)
                        {
                            home.VillageWork=site.Trade;
                            home.RuralEra=site.RuralTechnology;
                        }
                        else
                        {
                            home.RuralEra=VillageHistory.Read(site.RuralYears,built,site.RuralTechnology);
                            if(kind==dwelling && home.RuralEra>0)home.Kind=CityBuildingKind.House;
                        }
                        var lot=new CityLot { Zone=CityZone.Tribe,Frontage=true,Outline=new List<CityPoint>(yard) };
                        lot.Buildings.Add(home);
                        Lots.Add(lot);occupied.Add(yard);built++;
                    }
                }
            }
            // Keep enough of a short, confined frontage for food. A hamlet
            // with only one alley can add homes once its beds are reserved.
            double lanes=0;
            foreach(var street in streets)
                lanes+=Math.Min(155,(g.PB(street)-g.PA(street)).Length);
            Houses(grain ? lanes<148?Math.Min(4,founding):founding : homes);
            int fields=0;
            int budget=10+6*stage;
            bool grows=grain || site.Trade==CountryTrade.Pasture;
            if(!grows){Expand();return;}
            AssignFields();
            void AssignFields()
            {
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
                        if((shoulder-site.Centre).Length>FarmLaneReach)continue;
                        double depth=pass switch {0=>rng.Range(52,108),1=>rng.Range(32,54),2=>rng.Range(19,32),_=>rng.Range(11,19)};
                        var p=shoulder+axis.Perp*(side*(g.PavedHalfWidth(e.Class)+depth*.5+1.7));
                        double longSide=Math.Max(10,Math.Min(spacing-1.6,width*1.3));
                        var rows=CityGeometry.Quad(p,axis,longSide*.5,depth*.5);
                        if(!ClearPlot(p,rows))continue;
                        Lots.Add(new CityLot { Zone=grain ? CityZone.Field : CityZone.Park, Outline=new List<CityPoint>(rows) });
                        occupied.Add(rows);fields++;
                    }
                }
            }
            if(grain && fields<4)
            {
                // Fit small terraces between houses instead of stretching a
                // rectangle over a cliff. Each has one side by a public path.
                foreach(var e in streets)
                {
                    if(fields>=10)break;
                    var a=g.PA(e);var b=g.PB(e);
                    var axis=(b-a).Normalized;
                    for(int side=-1;side<=1 && fields<10;side+=2)
                    for(double along=3;along<(b-a).Length && fields<10;along+=3.5)
                    {
                        var at=a+axis*along;
                        if((at-site.Centre).Length>155)continue;
                        foreach(double depth in new[]{28d,18d,11d,7.5d})
                        {
                            var p=at+axis.Perp*(side*(g.PavedHalfWidth(e.Class)+depth*.5+1.1));
                            var rows=CityGeometry.Quad(p,axis,depth>18?6:3.65,depth*.5);
                            if(!ClearPlot(p,rows))continue;
                            Lots.Add(new CityLot{Zone=CityZone.Field,Outline=new List<CityPoint>(rows)});
                            occupied.Add(rows);fields++;break;
                        }
                    }
                }
            }
            if(grain && fields>0 && fields<budget)
            {
                double cultivated=0;
                foreach(var lot in Lots)
                    if(lot.Zone==CityZone.Field) cultivated+=Math.Abs(CityGeometry.SignedArea(lot.Outline));
                // On a narrow shore most frontage goes to homes. Reserve
                // a second tier reached from the headland of an existing
                // parcel, leaving a 1.5 m path between tiers. Do not open
                // another road through the terraced land.
                int parents=Lots.Count;
                for(int i=0;i<parents && cultivated<1350 && fields<budget;i++)
                {
                    if(Lots[i].Zone!=CityZone.Field)continue;
                    var edge=Lots[i].Outline;
                    var centre=(edge[0]+edge[2])*.5;
                    for(int k=0;k<4 && fields<budget && cultivated<1350;k++)
                    {
                        var a=edge[k];var b=edge[(k+1)%4];
                        var axis=(b-a).Normalized;
                        var mid=(a+b)*.5;
                        var away=(mid-centre).Normalized;
                        double half=Math.Min(14,(b-a).Length*.5);
                        foreach(double depth in new[]{36d,24d,16d,9d})
                        {
                            var p=mid+away*(depth*.5+1.5);
                            if((p-site.Centre).Length>191 || !city.Field.Inside(p))continue;
                            var rows=CityGeometry.Quad(p,axis,half,depth*.5);
                            if(!ClearPlot(p,rows))continue;
                            var path=mid+away*.75;
                            if(!ClearPlot(path,CityGeometry.Quad(path,axis,Math.Min(half,.65),.74)))continue;
                            Lots.Add(new CityLot{Zone=CityZone.Field,Outline=new List<CityPoint>(rows)});
                            occupied.Add(rows);fields++;cultivated+=half*2*depth;
                            break;
                        }
                    }
                }
            }
            if(grain && fields<budget)
            {
                double cultivated=0;
                foreach(var lot in Lots)
                    if(lot.Zone==CityZone.Field) cultivated+=Math.Abs(CityGeometry.SignedArea(lot.Outline));
                if(cultivated<900)
                {
                    // A short lane may end against the front of a long
                    // hillside. Continue walking out of its end on a
                    // surveyed footpath. Keep both the path and the field
                    // dry, inside the settlement boundary and off roads.
                    foreach(var e in streets)
                    {
                        foreach(int end in new[]{e.A,e.B})
                        {
                            if(g.Degree(end)>2 || fields>=budget || cultivated>=1250)continue;
                            var at=g.P(end);
                            var line=(at-g.P(end==e.A?e.B:e.A)).Normalized;
                            if((at-site.Centre).Length>130)continue;
                            CityPoint[] winner=null,trail=null;
                            double best=0;
                            for(int i=0;i<25;i++)
                            {
                                var step=CityPoint.FromAngle(line.Angle+(i%2==0?1:-1)*((i+1)/2)*Math.PI/15);
                                double start=g.PavedHalfWidth(e.Class)+1.25;
                                for(double path=2;path<=24;path+=5)
                                {
                                    var mid=at+step*(start+path*.5);
                                    var reach=CityGeometry.Quad(mid,step,path*.5,.69);
                                    if(!ClearPlot(mid,reach))break;
                                    if(!site.HoldsLane(at,mid,.58) ||
                                       !OnLand(city,mid,CityGeometry.Quad((at+mid)*.5,step,(mid-at).Length*.5,.58)))continue;
                                    foreach(double width in new[]{32d,20d,12d,7d})
                                    foreach(double depth in new[]{41d,28d,18d,10d})
                                    {
                                        var p=at+step*(start+path+1+depth*.5);
                                        double score=width*depth-path*2-i;
                                        if(score<=best || (p-site.Centre).Length>185)continue;
                                        var rows=CityGeometry.Quad(p,step.Perp,width*.5,depth*.5);
                                        if(!ClearPlot(p,rows))continue;
                                        best=score;winner=rows;trail=reach;
                                    }
                                }
                            }
                            if(winner==null)continue;
                            Lots.Add(new CityLot{Zone=CityZone.Field,Outline=new List<CityPoint>(winner)});
                            occupied.Add(winner);occupied.Add(trail);fields++;
                            cultivated+=Math.Abs(CityGeometry.SignedArea(winner));
                        }
                    }
                }
            }
            if(grain && built<homes)
            {
                rng=new CityRng(site.Seed^0x5072bd31u);
                Houses(homes);
            }
            Expand();

            // Survey the next grants after all existing farms and homes.
            // A promotion adds a depot at village scale and a market at town
            // scale. Its new frontage must fit between occupied plot lines.
            void Expand()
            {
                while(stage<site.RuralStage)
                {
                    stage++;
                    homes=Admitted();
                    service=built;
                    rng=new CityRng(site.Seed^((ulong)stage*0x71247a39u));
                    Houses(Math.Min(homes,built+1));
                    if(grows)
                    {
                        budget=10+6*stage;
                        rng=new CityRng(site.Seed^((ulong)stage*0x4e862d91u));
                        AssignFields();
                    }
                    rng=new CityRng(site.Seed^((ulong)stage*0xbe3d1785u));
                    Houses(homes);
                }
            }
        }
    }
}
