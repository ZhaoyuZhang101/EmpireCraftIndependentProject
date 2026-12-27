using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed class CityCommon
    {
        public CityPoint Centre { get; internal set; }
        public CityPoint[] Bound { get; internal set; }
        public CityPoint Kerb { get; internal set; }
        public CityPoint[] Walk { get; internal set; }
        public CityPoint[] Circuit { get; internal set; }=Array.Empty<CityPoint>();
        // The principal walk continues to the benches. Every other street
        // entrance ends on an exact vertex of the same pedestrian circuit.
        public CityPoint[][] Entrances { get; internal set; }=Array.Empty<CityPoint[]>();
        public double Radius { get; internal set; }
        public CityPoint[] LawnInset { get; internal set; }
        public CityPoint? Pavilion { get; internal set; }
        public CityPoint Axis=>(Centre-Kerb).Normalized;
        public CityPoint Seat(int side)=>Centre+Axis.Perp*(side*2.78);
    }

    public sealed partial class CityLayout
    {
        List<CityCommon> commons;
        public IReadOnlyList<CityCommon> Commons=>commons??(IReadOnlyList<CityCommon>)Array.Empty<CityCommon>();
        HashSet<CityPoint[]> residentialWalks;
        public bool IsResidentialWalk(CityPoint[] path)=>residentialWalks?.Contains(path)==true;
        public bool IsCommonWalk(CityPoint[] path)=>CommonFor(path)!=null;
        public CityCommon CommonFor(CityPoint[] path)
        {
            if(commons!=null)foreach(var garden in commons)
                foreach(var entrance in garden.Entrances)if(entrance==path)return garden;
            return null;
        }

        internal void ReserveEntry(CityBuilding b)
        {
            heritageIndex??=new CityParcelIndex();
            heritageIndex.Add(b.EntryStrip());
        }

        internal void AddResidentialWalk(CityPoint start,CityPoint end,CityPoint door,CityPoint axis,uint seed)
        {
            var path=new[]{start,end};
            greenways.Add(path);
            (residentialWalks??=new HashSet<CityPoint[]>()).Add(path);
            gardenParts??=new List<CityGardenPart>();
            heritageIndex??=new CityParcelIndex();
            heritageIndex.Strip(start,end,3.8,double.PositiveInfinity);
            // Stagger the two verges and leave the doors at 16 + 14n clear.
            double distance=(end-door).Length;
            for(double x=8.5;x<distance-1;x+=14)
            for(int side=-1;side<=1;side+=2)
            {
                uint id=unchecked(seed*2246822519u+(uint)(int)(10*x+side));
                var point=door+axis*(x+side*.68)+axis.Perp*(2.67*side);
                gardenParts.Add(new CityGardenPart(point,axis,CityGardenKind.Avenue,1.92,id));
            }
        }
    }

    public static partial class CityAmenities
    {
        public static bool Is(CityBuildingKind kind) =>
            kind>=CityBuildingKind.PocketPark && kind<=CityBuildingKind.Eatery;

        // Both representations use the same plan-space address, independent of
        // the camera, draw order, weather, building progress and population.
        public static int Variant(CityBuilding b) =>
            Facade(b.Centre)%(b.Kind==CityBuildingKind.Recreation?3:2);

        public static int Facade(CityPoint centre)
        {
            uint hash=unchecked((uint)(int)(centre.X*10)*2654435761u ^ (uint)(int)(centre.Y*10)*2246822519u);
            return (int)((hash^(hash>>13))%6);
        }

        // This is a final, read-only pass over the approved network. Run it
        // after frontage trimming and before valuation. Never redraw a street
        // or evict an earlier tenant to meet a target.
        public static void Place(CityGrowth city,CityLayout sheet,CitySizes sizes=null)
        {
            if(city.Contracts!=null || city.Site.UnwalledVillage || sheet.Lots.Count==0 ||
                sheet.Courtyards.Count!=0)return;
            var plan=new Survey(city,sheet,sizes??CitySizes.Default);
            if(city.Era>=2 && city.Population>=600)plan.Fill();
            plan.PlantCourtyards();
        }

        readonly struct Front
        {
            public readonly CityPoint Door,Along;
            public readonly double Distance;
            public readonly StreetClass Road;
            public readonly uint Rank;
            public readonly bool Court;
            public Front(CityPoint door,CityPoint along,double distance,StreetClass road,uint rank,bool court=false)
            { Door=door;Along=along;Distance=distance;Road=road;Rank=rank;Court=court; }
        }

        sealed partial class Survey
        {
            readonly CityGrowth city;
            readonly CityLayout sheet;
            readonly CitySizes sizes;
            readonly CityParcelIndex occupied=new(),green=new();
            readonly List<Front> fronts=new();
            readonly Dictionary<(int x,int y),List<CityBuilding>> nearby=new();
            readonly int people;
            bool exists;
            const double Cell=96;
            static int Bin(double n)=>(int)Math.Floor(n/Cell);

            public Survey(CityGrowth city,CityLayout sheet,CitySizes sizes)
            {
                this.city=city;this.sheet=sheet;this.sizes=sizes;
                people=city.Population;
                foreach(var lot in sheet.Lots)
                {
                    if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Palace || lot.Zone==CityZone.Tribe && city.Era>=2)
                        occupied.Add(lot.Outline?.ToArray());
                    if(lot.Zone==CityZone.Park)green.Add(lot.Outline?.ToArray());
                    foreach(var b in lot.Buildings)
                    {
                        if(b.Infill){exists=true;return;}
                        occupied.Add(b.Footprint);
                        // Protect the original front door, including that of a
                        // building standing back from the current pavement.
                        if(b.Width<1 || b.Depth<1 || b.Footprint==null)continue;
                        var p=b.Centre-b.Axis.Perp*(b.Depth*.5);
                        bool hall=b.Kind is CityBuildingKind.Hall or CityBuildingKind.Palace
                            or CityBuildingKind.Academy or CityBuildingKind.TownCentre;
                        double walk=hall?10:3.2;
                        occupied.Add(CityGeometry.Quad(p-b.Axis.Perp*(walk*.5),b.Axis,hall?5:1.25,walk*.5));
                    }
                }
                if(city.Palace!=null)occupied.Add(city.Palace.ToArray());
                if(sheet.CountryPost is CountryLookout post)
                {
                    occupied.Add(post.Footprint);
                    occupied.Strip(post.Centre,post.Road,2,double.PositiveInfinity);
                }
                foreach(var path in sheet.Greenways)
                    for(int i=1;i<path.Length;i++)occupied.Strip(path[i-1],path[i],4,double.PositiveInfinity);
                foreach(var gate in sheet.PreservedGates)occupied.Add(gate.Shape);
                foreach(var feature in sheet.GardenParts)
                    Reserve(feature.Position,feature.Radius+1);
                foreach(var wall in city.Walls)
                {
                    if(wall.Demolished || wall.Outline==null)continue;
                    foreach(var gate in wall.Gates)Reserve(gate,12);
                    var line=wall.Outline;
                    for(int j=0;j<line.Count;j++)
                        occupied.Strip(line[j],line[(j+1)%line.Count],CityLayout.WallClearance(wall)+1,double.PositiveInfinity);
                }
                foreach(var bridge in sheet.Bridges)
                    occupied.Strip(bridge.Start,bridge.End,bridge.Half+3.5,double.PositiveInfinity);
                foreach(var facility in sheet.Facilities)occupied.Add(facility.Footprint);
                if(city.PassengerTerminal is CityRailTerminal station)
                {
                    occupied.Add(station.Plot);
                    occupied.Add(station.Walk);
                }
                else if(city.Station is CityPoint stop)Reserve(stop,24);
                if(city.Site.Style!=MetropolitanStyle.Auto)
                {
                    foreach(var stopAt in city.Chronicle.Stops)Reserve(stopAt,8);
                    if(city.Chronicle.Port is CityPoint quay)Reserve(quay,16);
                }
            }

            void Reserve(CityPoint p,double radius)=>occupied.Add(CityGeometry.Quad(p,new CityPoint(1,0),radius,radius));

            void SurveyStreets()
            {
                var graph=city.Graph;
                var field=city.Field;
                double reach=Math.Min(city.Site.HalfExtent,Math.Max(136,Math.Sqrt(people)*2.65));
                foreach(var e in graph.Edges)
                {
                    if(!e.Alive || e.Class>StreetClass.Trunk || e.Bridge)continue;
                    var a=graph.PA(e);var b=graph.PB(e);
                    double length=(b-a).Length;
                    if(length<10 || CityGeometry.SegmentDistance(city.Site.Centre,a,b,out _)>reach)continue;
                    var axis=(b-a)*(1/length);
                    double pad=graph.PavedHalfWidth(e.Class);
                    int count=Math.Max(1,(int)Math.Floor(length/13.2));
                    double step=length/count;
                    for(int n=0;n<count;n++)
                    {
                        var p=a+axis*((n+.5)*step);
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            var u=axis*sign; var door=p+u.Perp*pad;
                            var centre=door+u.Perp*6;
                            double distance=(centre-city.Site.Centre).Length;
                            if(distance>reach || field.IsBlocked(centre) ||
                                !field.Has(centre,CityField.Urban|CityField.Core|CityField.Outer|CityField.Grid|CityField.Super) ||
                                field.Has(centre,CityField.Industry) && !field.Has(centre,CityField.Core|CityField.Outer))continue;
                            if(occupied.Blocked(centre,centre,2.8) || graph.InPaving(centre,2.9))continue;
                            ulong h=CityRng.Hash(city.Site.Seed,(long)Math.Round(door.X*10),(long)Math.Round(door.Y*10));
                            uint rank=(uint)(h>>32);
                            fronts.Add(new Front(door,u,distance,e.Class,rank));
                        }
                    }
                }
                // Prefer empty space in the inhabited centre. A spread in
                // priority prevents a sharp circle at the last funded street.
                fronts.Sort((a,b)=>
                {
                    double ka=a.Distance*(.67+.78*(a.Rank%521)/521)+a.Rank%71;
                    double kb=b.Distance*(.67+.78*(b.Rank%521)/521)+b.Rank%71;
                    int k=ka.CompareTo(kb);
                    if(k==0)k=a.Door.X.CompareTo(b.Door.X);
                    if(k==0)k=a.Door.Y.CompareTo(b.Door.Y);
                    if(k==0)k=a.Along.X.CompareTo(b.Along.X);
                    return k!=0?k:a.Along.Y.CompareTo(b.Along.Y);
                });
            }

            bool Served(CityBuildingKind kind,CityPoint p,double reach)
            {
                int x0=Bin(p.X-reach),x1=Bin(p.X+reach);
                int y0=Bin(p.Y-reach),y1=Bin(p.Y+reach);
                for(int i=x0;i<=x1;i++)
                for(int j=y0;j<=y1;j++)
                    if(nearby.TryGetValue((i,j),out var group))
                        foreach(var other in group)
                        {
                            double r=other.Kind==kind?reach:
                                (kind==CityBuildingKind.PublicToilet && other.Kind==CityBuildingKind.Eatery ||
                                 kind==CityBuildingKind.Eatery && other.Kind==CityBuildingKind.PublicToilet)?28:16;
                            if((other.Centre-p).Length<r)return true;
                        }
                return false;
            }

            bool TryPlace(in Front f,CityBuildingKind kind,double w,double d,int floors,double spacing=0,bool preview=false)
            {
                bool civic=Is(kind);
                bool garden=kind==CityBuildingKind.PocketPark;
                var u=f.Along;var n=u.Perp;
                double setback=(civic?1.2:1.7)+.23*(f.Rank%6);
                var middle=f.Door+n*(setback+d*.5);
                if(civic && Served(kind,middle,spacing))return false;
                var zone=CityLayout.ZoneAt(city,middle,.5);
                if(zone==CityZone.Palace || zone==CityZone.Industry || !garden && zone==CityZone.Park ||
                    city.IsHistoric(middle) || city.Field.IsBlocked(middle))return false;
                // The first metre behind the kerb is pedestrian space. Include
                // the entire approach, not only the rectangle under the eaves.
                var centre=middle-n*((setback-1)*.5);
                var test=CityGeometry.Quad(centre,u,w*.5+.81,d*.5+(setback-1)*.5+.56);
                if(occupied.Occupies(test) || !garden && green.Occupies(test) ||
                    CityLayout.OnRoad(city.Graph,test) || city.Site.Interferes(test) ||
                    city.StandingMasonry?.Occupies(test)==true ||
                    !CityLayout.OnLand(city,centre,test) || !CityLayout.GroundOnBank(city,test))return false;
                // An inland sliver of water may be wholly inside a park.
                var terrain=city.Graph.Survey??city.Site.Terrain;
                if(terrain!=null)
                    for(double x=-w*.5+1;x<w*.5;x+=3)
                    for(double y=-d*.5+1;y<d*.5;y+=3)
                    {
                        var p=middle+u*x+n*y;
                        if(terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y))return false;
                    }
                var building=new CityBuilding{Kind=kind,Centre=middle,Axis=u,Width=w,Depth=d,Storeys=floors,
                    Footprint=CityGeometry.Quad(middle,u,w*.5,d*.5),Infill=true,
                    EntryRun=setback+(f.Court?3.88-1.29:0)};
                if(!Connect(building,f.Court))return false;
                if(preview)return true;
                var lot=new CityLot{Outline=new List<CityPoint>(test),Frontage=true,Zone=garden?CityZone.Park:zone};
                lot.Buildings.Add(building);
                sheet.Lots.Add(lot);
                occupied.Add(test);
                sheet.ReserveEntry(building);
                if(civic)
                {
                    var bin=(Bin(middle.X),Bin(middle.Y));
                    if(!nearby.TryGetValue(bin,out var list))nearby[bin]=list=new List<CityBuilding>(4);
                    list.Add(building);
                }
                return true;
            }

            // The edge of a neighbouring slip road can intrude on one
            // corner of the step. Slide only its outer end along the same
            // sidewalk. Reject the plot if even a short skew cannot fit.
            bool Connect(CityBuilding b,bool court)
            {
                for(int i=0;i<=(court?0:8);i++)
                {
                    b.EntryShift=((i+1)/2)*.45*(i%2==0?-1:1);
                    if(Math.Abs(b.EntryShift)>Math.Min(b.EntryRun*.8,b.Width*.5-b.EntryHalfWidth-.2))break;
                    var strip=b.EntryStrip(.035);
                    if(occupied.Occupies(strip) || city.Site.Interferes(strip) ||
                        CityLayout.OnRoad(city.Graph,strip,.01) || city.StandingMasonry?.Occupies(strip)==true ||
                        !CityLayout.GroundOnBank(city,strip) || !CityLayout.OnLand(city,b.FrontStep,strip))continue;
                    if(i>0 && !city.Graph.InPaving(b.EntryKerb,.01))continue;
                    return true;
                }
                return false;
            }

            void Service(CityBuildingKind kind,int count,double radius)
            {
                if(count==0)return;
                bool toilet=kind==CityBuildingKind.PublicToilet,food=kind==CityBuildingKind.Eatery;
                foreach(var f in fronts)
                {
                    if(food && f.Road==StreetClass.Lane && f.Rank%5!=0)continue;
                    if(toilet && f.Road==StreetClass.Trunk)continue;
                    double w=sizes.Width[(int)kind],d=sizes.Depth[(int)kind];
                    double space=radius*(f.Distance<260?.82:1.18);
                    if(kind==CityBuildingKind.PocketPark && f.Rank%4!=0 &&
                        TryPlace(f,kind,w*1.38,d*1.38,1,space) || TryPlace(f,kind,w,d,1,space))
                        if(--count==0)return;
                }
            }

            // A neighbourhood walk can reach the middle of a deep block
            // without adding a vehicle junction or paving over a prior door.
            readonly List<(Front front,CityBuildingKind kind,double width,double depth,int floors)> row=new();
            int Courts(int homes)
            {
                if(city.Era<3 || homes<4)return homes;
                int examined=0,limit=Math.Min(96,1+homes/15);
                var graph=city.Graph;
                foreach(var f in fronts)
                {
                    if(limit==0 || homes<4 || examined>1100)break;
                    if(f.Road==StreetClass.Trunk || f.Distance>Math.Min(730,Math.Sqrt(people)*2.2))continue;
                    var n=f.Along.Perp;
                    var origin=f.Door-n*graph.PavedHalfWidth(f.Road);
                    var a=f.Door+n*.46;
                    if(!ClearMouth(f) || occupied.Blocked(a,a+n*31,4.15) || graph.InPaving(a+n*27,4.5))continue;
                    examined++;
                    double end=0;
                    for(double length=30;length<=86;length+=14)
                    {
                        var p=f.Door+n*length;
                        if(!city.Field.Has(p,CityField.Core|CityField.Outer|CityField.Grid|CityField.Urban|CityField.Super))break;
                        var rectangle=CityGeometry.Quad((a+p)*.5,n,(p-a).Length*.5,3.86);
                        if(occupied.Blocked(a,p,3.96) || green.Blocked(a,p,3.96) ||
                            CityLayout.OnRoad(graph,rectangle) || city.Site.Interferes(rectangle) ||
                            city.StandingMasonry?.Occupies(rectangle)==true ||
                            !CityLayout.OnLand(city,(a+p)*.5,rectangle) || !CityLayout.GroundOnBank(city,rectangle))break;
                        end=length;
                    }
                    if(end<30)continue;

                    row.Clear();
                    double last=0;
                    for(int i=0;16+14*i<=end && row.Count<homes;i++)
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var p=f.Door+n*(16+14*i);
                        uint rank=unchecked((uint)CityRng.Hash(city.Site.Seed,(long)(p.X*10)+sign,(long)(p.Y*10)));
                        var pad=new Front(p+n.Perp*(sign*3.88),n*sign,f.Distance,StreetClass.Lane,rank,true);
                        bool terrace=city.Era>=4 && rank%4!=0;
                        var kind=terrace?CityBuildingKind.Rowhouse:CityBuildingKind.House;
                        double w=terrace?10.9:sizes.Width[(int)kind], d=terrace?10.2:sizes.Depth[(int)kind];
                        int floors=terrace && city.Era>=5?3:terrace?2:1;
                        if(w>12.2 || !TryPlace(pad,kind,w,d,floors,preview:true))continue;
                        row.Add((pad,kind,w,d,floors));
                        last=16+i*14;
                        if(row.Count==homes)break;
                    }
                    if(row.Count<3 || last<30)continue;
                    foreach(var unit in row)
                        if(TryPlace(unit.front,unit.kind,unit.width,unit.depth,unit.floors))homes--;
                    var finish=f.Door+n*Math.Min(end,last+3.6);
                    occupied.Strip(a,finish,3.88,double.PositiveInfinity);
                    sheet.AddResidentialWalk(origin,finish,f.Door,n,f.Rank);
                    limit--;
                }
                return homes;

                bool ClearMouth(in Front f)
                {
                    // Bends, crossings, transit stops and the flared end of a
                    // cul-de-sac need the whole pavement width.
                    var p=f.Door-f.Along.Perp*graph.PavedHalfWidth(f.Road);
                    return graph.FindNode(p,Math.Max(9,graph.PavedHalfWidth(f.Road)+5))<0;
                }
            }

            public void Fill()
            {
                if(exists || sheet.Commons.Count!=0)return;
                SurveyStreets();
                if(fronts.Count==0)return;
                // Large uses need the widest gaps. Reserve a small, dispersed
                // share first, leaving narrow and medium plots for dwellings.
                int homes=Courts(HousingPlots(city.Era,people));
                int wards=Math.Clamp((int)Math.Round(Math.Sqrt(people)/6.7),1,190);
                Service(CityBuildingKind.PocketPark,wards,126);
                Service(CityBuildingKind.Recreation,Math.Max(1,wards*2/3),137);
                Service(CityBuildingKind.Eatery,wards*3/2,87);
                Service(CityBuildingKind.PublicToilet,Math.Max(1,wards/3),194);

                foreach(var f in fronts)
                {
                    if(homes<=0)break;
                    // Keep a few open gardens. Apartments line the wider
                    // streets, with lower terraces and courts on the lanes.
                    if(f.Rank%11==0)continue;
                    bool modern=city.Era>=4;
                    bool avenue=f.Road>=StreetClass.Arterial;
                    bool flat=modern && (avenue?f.Rank%5!=0:f.Rank%5==0);
                    bool terrace=modern && f.Rank%3!=0;
                    if(flat && TryPlace(f,CityBuildingKind.Midrise,13.6+f.Rank%4,12.4,
                            city.Era==5?4+(int)(f.Rank%4):3) ||
                       terrace && TryPlace(f,CityBuildingKind.Rowhouse,10.4,11.2,city.Era==5?3:2) ||
                       TryPlace(f,CityBuildingKind.House,sizes.Width[0],sizes.Depth[0],1))homes--;
                }
                Gardens();
            }

        }

        // The ground-floor programme is shared by the interior and the
        // census. Designated shops never contribute beds to the floors above.
        public static bool GroundShop(CityBuilding b) => b.Infill && b.Storeys>1 &&
            b.Kind is CityBuildingKind.Rowhouse or CityBuildingKind.Midrise && Facade(b.Centre)%3==0;

        public static int Residents(CityBuilding b)
        {
            if(b==null || !b.Infill || b.Facility!=null || b.ContractIndex>=0 || b.UpgradeJob!=0 ||
                b.Construction!=0 || b.Demolishing || b.Renovation!=null || b.Landmark!=CityLandmarkKind.None ||
                b.VillageWork!=CountryTrade.None || b.Storeys<1 || b.Width<=0 || b.Depth<=0)return 0;
            // A courtyard hosts one extended household. In flats, allow for
            // stairs, amenities and external walls in the gross floor area.
            int floors=b.Storeys-(GroundShop(b)?1:0);
            return b.Kind switch
            {
                CityBuildingKind.House or CityBuildingKind.Villa=>4,
                CityBuildingKind.Rowhouse=>3*floors,
                CityBuildingKind.Midrise or CityBuildingKind.Slab=>
                    3*floors*Math.Clamp((int)(b.Width*b.Depth/80),1,12),
                _=>0
            };
        }

        public static (int addresses,int residents) Housing(CityGrowth city,CityLayout sheet,CityDamageSurvey damage=null)
        {
            if(city.Contracts!=null || city.Site.UnwalledVillage)return default;
            var lost=damage?.Losses(city,sheet,CityStreetWallPlan.Build(city,false),out _);
            int addresses=0,residents=0;
            foreach(var lot in sheet.Lots)
            foreach(var b in lot.Buildings)
            {
                int beds=Residents(b);
                if(beds<=0 || lost?.ContainsKey(b)==true)continue;
                addresses++;
                residents+=beds;
            }
            return (addresses,residents);
        }

        public static int HousingPlots(int era,int people) =>
            era<2 || people<600 ? 0 : Math.Min(2400,(int)(Math.Sqrt(people)*Math.Min(2.8,people/9000.0)));
    }
}
