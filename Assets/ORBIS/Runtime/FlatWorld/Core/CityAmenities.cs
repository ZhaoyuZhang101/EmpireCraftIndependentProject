using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public static class CityAmenities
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
            if(city.Contracts!=null || city.Site.UnwalledVillage || city.Era<2 || city.Population<600 ||
                sheet.Lots.Count==0)return;
            var plan=new Survey(city,sheet,sizes??CitySizes.Default);
            plan.Fill();
        }

        readonly struct Front
        {
            public readonly CityPoint Door,Along;
            public readonly double Distance;
            public readonly StreetClass Road;
            public readonly uint Rank;
            public Front(CityPoint door,CityPoint along,double distance,StreetClass road,uint rank)
            { Door=door;Along=along;Distance=distance;Road=road;Rank=rank; }
        }

        sealed class Survey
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
                    if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Palace || lot.Zone==CityZone.Tribe)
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

            bool TryPlace(in Front f,CityBuildingKind kind,double w,double d,int floors,double spacing=0)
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
                    Footprint=CityGeometry.Quad(middle,u,w*.5,d*.5),Infill=true};
                var lot=new CityLot{Outline=new List<CityPoint>(test),Frontage=true,Zone=garden?CityZone.Park:zone};
                lot.Buildings.Add(building);
                sheet.Lots.Add(lot);
                occupied.Add(test);
                if(civic)
                {
                    var bin=(Bin(middle.X),Bin(middle.Y));
                    if(!nearby.TryGetValue(bin,out var list))nearby[bin]=list=new List<CityBuilding>(4);
                    list.Add(building);
                }
                return true;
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

            public void Fill()
            {
                if(exists)return;
                SurveyStreets();
                if(fronts.Count==0)return;
                // Large uses need the widest gaps. Reserve a small, dispersed
                // share first, leaving narrow and medium plots for dwellings.
                int wards=Math.Clamp((int)Math.Round(Math.Sqrt(people)/4.2),1,240);
                Service(CityBuildingKind.PocketPark,wards,85);
                Service(CityBuildingKind.Recreation,Math.Max(1,wards*2/3),109);
                Service(CityBuildingKind.Eatery,wards*3/2,66);
                Service(CityBuildingKind.PublicToilet,Math.Max(1,wards/3),152);

                int homes=HousingPlots(city.Era,people);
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
            }
        }

        public static int HousingPlots(int era,int people) =>
            era<2 || people<600 ? 0 : Math.Min(2400,(int)(Math.Sqrt(people)*Math.Min(2.8,people/9000.0)));
    }
}
