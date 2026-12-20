using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // All values are normalised indices, not currency. A cell is only a
    // neighbourhood index. Addresses, painted boundaries, jobs and buildings
    // belong to the original irregular street lots.
    public sealed partial class ZoningAndLandValueEngine
    {
        public struct Assessment
        {
            public CityLot Lot;
            public CityPoint Centre;
            public CityDistrict District;
            public CivicUse Use;
            public bool CanRebuild;
            public byte Access,Green,Services,Waterside,Heritage,Noise,Pollution,Safety,Value,Era,Freight;
        }
        struct Surroundings
        {
            public float Road,Transit,Freight,Green,Shops,Work,Civic,School,Patrol,Pollution,Heritage,Residents,Noise;
            public int First;
        }

        public readonly Assessment[] Parcels;
        public readonly CityDistrictPlan Districts;
        public int Relocated {get;private set;}
        public int Approved {get;private set;}
        public int Building {get;private set;}
        public int Enhanced {get;private set;}
        public int MeanValue {get;private set;}
        const double Cell=90;
        readonly CityGrowth city;
        readonly int n;
        readonly double west,south;
        readonly Surroundings[] cells;
        readonly float[] traffic;
        static int Clip(int i,int n)=>i<0?0:i>=n?n-1:i;
        int Index(CityPoint p)=>Clip((int)Math.Floor((p.Y-south)/Cell),n)*n+Clip((int)Math.Floor((p.X-west)/Cell),n);
        static float Sat(float f)=>Math.Clamp(f,0,1);
        static byte Score(float f)=>(byte)Math.Round(Sat(f)*100);
        public static ZoningAndLandValueEngine Survey(CityGrowth city,CityLayout lots,CityDistrictPlan districts=null,bool redevelop=false,CountryMarket market=default)
        {
            if(city==null || lots==null)throw new ArgumentNullException();
            var plan=districts??CityDistrictPlan.Empty;
            if(!redevelop || city.Era<2 || city.Site.UnwalledVillage || city.Contracts!=null || !plan.HasOrders)
                return new ZoningAndLandValueEngine(city,lots,plan,market);
            int signed=0,working=0,enhanced=0,moved=0;
            if(plan.SeparateWorks)
            {
                // A later brush supersedes policy but cannot rewrite the
                // built form. Evaluate work orders against their predecessors
                // and publish today's appraisal only after the final order.
                var municipal=plan.AutomaticWork>0?new Dictionary<CityBuilding,int>():null;
                foreach(var prior in plan.OrderedWorks())
                {
                    var fabric=new ZoningAndLandValueEngine(city,lots,prior,market);
                    fabric.Renew(plan,municipal);
                    signed+=fabric.Approved;working+=fabric.Building;
                    enhanced+=fabric.Enhanced;moved+=fabric.Relocated;
                }
            }
            var survey=new ZoningAndLandValueEngine(city,lots,plan,market)
                {Approved=signed,Building=working,Enhanced=enhanced,Relocated=moved};
            if(plan.SeparateWorks)
            {
                if(survey.Building>0)lots.HasRenovations=true;
                return survey;
            }
            survey.Renew();
            if(survey.Building>0)lots.HasRenovations=true;
            if(survey.Relocated==0 && survey.Enhanced==0)return survey;
            // Commuters, services and pollution must follow the completed
            // addresses. Use the original pre-works appraisal to select them
            // and survey the new fabric once; never run renewal recursively.
            return new ZoningAndLandValueEngine(city,lots,survey.Districts,market)
            {
                Approved=survey.Approved, Building=survey.Building,
                Enhanced=survey.Enhanced, Relocated=survey.Relocated
            };
        }

        static CivicUse Classify(CityGrowth c,CityLot lot,CityPoint at,out bool mutable)
        {
            mutable=false;
            if(lot.Buildings.Count==1 && CityAmenities.Is(lot.Buildings[0].Kind))
                return lot.Buildings[0].Kind switch
                {
                    CityBuildingKind.PocketPark=>CivicUse.Park,
                    CityBuildingKind.Eatery=>CivicUse.Shops,
                    _=>CivicUse.Civic
                };
            if(lot.Zone==CityZone.Field)return CivicUse.Farming;
            if(lot.Zone==CityZone.Park)return CivicUse.Park;
            if(lot.Zone==CityZone.Palace || c.IsHistoric(at))return CivicUse.Heritage;
            int levels=0;
            CivicUse kind=CivicUse.Homes;
            foreach(var b in lot.Buildings)
            {
                if(b.Kind is CityBuildingKind.Palace or CityBuildingKind.Hall or CityBuildingKind.TownCentre)
                    return CivicUse.Heritage;
                if(b.Landmark!=CityLandmarkKind.None)
                    return b.Landmark switch {
                        CityLandmarkKind.ForestTower=>CivicUse.Towers,
                        CityLandmarkKind.CornerScreen=>CivicUse.Commerce,
                        CityLandmarkKind.OperaHouse or CityLandmarkKind.Stadium or CityLandmarkKind.RailHall or CityLandmarkKind.Observatory=>CivicUse.Civic,
                        _=>CivicUse.Office};
                if(b.ContractIndex>=0 || b.Facility!=null || b.Construction>0 && !b.DistrictWorks)
                    return b.Kind==CityBuildingKind.TradeMarket?CivicUse.Commerce:CivicUse.Civic;
                if(b.Kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse or CityBuildingKind.Kiln or CityBuildingKind.Workshop)
                    kind=CivicUse.Industry;
                if(b.Kind is CityBuildingKind.Market or CityBuildingKind.Store)kind=CivicUse.Shops;
                levels=Math.Max(levels,b.Storeys);
            }
            if(lot.Zone==CityZone.Old && c.Era>=4)return CivicUse.Heritage;
            mutable=c.Era>=4 && c.Contracts==null && lot.Buildings.Count>0;
            if(kind!=CivicUse.Homes)return kind;
            if(lot.Zone==CityZone.Cbd)return CivicUse.Office;
            if(lot.Zone==CityZone.Industry && levels<3)return CivicUse.Industry;
            if(levels>8)return CivicUse.Towers;
            if(levels>=3)return CivicUse.Flats;
            return CivicUse.Homes;
        }

        ZoningAndLandValueEngine(CityGrowth c,CityLayout layout,CityDistrictPlan plan,CountryMarket market=default)
        {
            city=c;Districts=plan;
            if(c.Site.UnwalledVillage)
            {
                // A 90 m cell can contain the entire hamlet. Measure each
                // doorstep directly, without a metro-sized diffusion buffer.
                Parcels=new Assessment[layout.Lots.Count];
                traffic=new float[c.Graph.Edges.Count];
                SurveyCountry(layout,market);
                return;
            }
            n=Math.Clamp((int)Math.Ceiling(c.Site.HalfExtent*2/Cell),1,256);
            west=c.Site.Centre.X-c.Site.HalfExtent;south=c.Site.Centre.Y-c.Site.HalfExtent;
            cells=new Surroundings[n*n];
            for(int i=0;i<cells.Length;i++)cells[i].First=6;
            var graph=c.Graph;
            foreach(var edge in graph.Edges)
            {
                if(!edge.Alive)continue;
                var a=graph.PA(edge);var b=graph.PB(edge);
                int count=Math.Max(1,(int)Math.Ceiling((a-b).Length/55));
                float capacity=edge.Class switch {StreetClass.Lane=>.29f,StreetClass.Street=>.53f,
                    StreetClass.Expressway=>.86f,StreetClass.Rail=>.34f,_=>1};
                bool goods=edge.Class is StreetClass.Expressway or StreetClass.Rail;
                for(int k=0;k<=count;k++)
                {
                    ref var q=ref cells[Index(CityPoint.Lerp(a,b,(double)k/count))];
                    q.Road=Math.Max(q.Road,capacity);
                    if(goods)q.Freight=1;
                    q.Noise=Math.Max(q.Noise,goods?.85f:capacity*.49f);
                    q.First=Math.Min(q.First,edge.Era);
                }
            }
            foreach(var stop in c.Chronicle.Stops)cells[Index(stop)].Transit=1;
            if(c.Station is CityPoint station) {cells[Index(station)].Transit=1;cells[Index(station)].Freight=1;}
            if(c.Chronicle.Port is CityPoint port)cells[Index(port)].Freight=1;
            foreach(var gate in layout.PreservedGates)cells[Index(gate.Position)].Heritage=1;
            foreach(var g in layout.GardenParts)
                if(g.Kind is not (CityGardenKind.ParkSeat or CityGardenKind.Pavilion))
                    cells[Index(g.Position)].Green+=g.Kind==CityGardenKind.Grove?.11f:
                        g.Kind==CityGardenKind.FlowerBed?.017f:.046f;
            foreach(var ring in c.Walls)if(!ring.Demolished)foreach(var gate in ring.Gates)cells[Index(gate)].Patrol=1;
            Parcels=new Assessment[layout.Lots.Count];
            for(int i=0;i<Parcels.Length;i++)
            {
                ref var p=ref Parcels[i];
                var lot=p.Lot=layout.Lots[i];
                var at=p.Centre=CityGeometry.Centroid(lot.Outline);
                p.Use=Classify(c,lot,at,out p.CanRebuild);
                p.District=plan.At(at);
                ref var q=ref cells[Index(at)];
                int height=0;
                foreach(var b in lot.Buildings)
                {
                    height+=Math.Max(1,b.Storeys);
                    // Emissions follow actual buildings, including a plant
                    // still running until its replacement opens. Empty
                    // industrial plots have no stack. Warehouses contribute
                    // handling traffic but no manufacturing smoke.
                    float source=b.Kind switch
                    {
                        CityBuildingKind.Factory=>.7f,CityBuildingKind.Kiln=>.5f,
                        CityBuildingKind.Workshop=>.2f,CityBuildingKind.Warehouse=>.07f,
                        _=>0
                    };
                    if(source>0 && (b.Construction==0 || b.DistrictWorks))cells[Index(b.Centre)].Pollution+=source;
                    if(b.Kind==CityBuildingKind.Academy)q.School=1;
                    if(b.Kind is CityBuildingKind.TownCentre or CityBuildingKind.Hall or CityBuildingKind.Palace)
                    {q.Civic=1;q.Patrol=1;}
                    if(b.Kind is CityBuildingKind.Watchtower or CityBuildingKind.Barracks)q.Patrol=1;
                    if(b.Landmark==CityLandmarkKind.ForestTower)q.Green+=.38f;
                    if(b.Landmark==CityLandmarkKind.RailHall)q.Transit=1;
                    if(b.Landmark==CityLandmarkKind.Stadium)q.Noise=Math.Max(q.Noise,.68f);
                }
                if(lot.Buildings.Count==1 && CityAmenities.Is(lot.Buildings[0].Kind))
                {
                    var service=lot.Buildings[0];
                    // A hoarding provides no shade, food, sanitation or policing.
                    if(service.Construction!=0 || service.Demolishing)continue;
                    switch(service.Kind)
                    {
                        case CityBuildingKind.PocketPark: q.Green+=.67f;break;
                        case CityBuildingKind.Recreation: q.Green+=.22f;q.Civic+=.25f;break;
                        case CityBuildingKind.PublicToilet: q.Civic+=.32f;break;
                        case CityBuildingKind.Eatery: q.Shops+=.43f;q.Work+=.12f;break;
                    }
                    continue;
                }
                switch(p.Use)
                {
                    case CivicUse.Park:q.Green+=.86f;break;
                    case CivicUse.Farming:q.Green+=.29f;break;
                    case CivicUse.Heritage:q.Heritage+=.37f;q.Residents+=.1f;break;
                    case CivicUse.Civic:q.Civic+=.6f;q.Patrol+=.35f;break;
                    case CivicUse.Industry:q.Work+=.18f;break;
                    case CivicUse.Office:q.Work+=.19f+height*.023f;break;
                    case CivicUse.Commerce:case CivicUse.Shops:q.Shops+=.5f;q.Work+=.18f;break;
                    default:q.Residents+=height*.045f;break;
                }
            }
            var env=new Surroundings[cells.Length];
            for(int index=0;index<cells.Length;index++)
            {
                int x=index%n,y=index/n;
                ref var q=ref env[index];q.First=cells[index].First;
                for(int j=Math.Max(0,y-3);j<=Math.Min(n-1,y+3);j++)
                for(int i=Math.Max(0,x-3);i<=Math.Min(n-1,x+3);i++)
                {
                    ref var s=ref cells[j*n+i];
                    int dd=(i-x)*(i-x)+(j-y)*(j-y);
                    if(dd>10)continue;
                    float t=1f/(1+.52f*dd),wide=1f/(1+.22f*dd);
                    q.Road=Math.Max(q.Road,s.Road*t);
                    q.Transit=Math.Max(q.Transit,s.Transit*wide);
                    q.Freight=Math.Max(q.Freight,s.Freight*wide);
                    q.Green+=Math.Min(1,s.Green)*t*.61f;
                    q.Pollution+=Math.Min(1,s.Pollution)*wide*.48f;
                    q.Noise=Math.Max(q.Noise,s.Noise*t);
                    q.Heritage=Math.Max(q.Heritage,Sat(s.Heritage)*wide);
                    q.Civic=Math.Max(q.Civic,Sat(s.Civic)*wide);
                    q.Patrol=Math.Max(q.Patrol,Sat(s.Patrol)*wide);
                    q.School=Math.Max(q.School,s.School*wide);
                    q.Shops=Math.Max(q.Shops,Sat(s.Shops)*wide);
                    q.Residents+=Sat(s.Residents)*t*.32f;
                    q.Work+=Sat(s.Work)*t*.34f;
                }
            }
            cells=env;
            int total=0;
            for(int i=0;i<Parcels.Length;i++)
            {
                ref var p=ref Parcels[i];
                ref var q=ref cells[Index(p.Centre)];
                bool conservation=p.District.Policy==DistrictPolicy.Historic &&
                    (p.CanRebuild || c.Era<4 && p.Use is CivicUse.Homes or CivicUse.Flats or CivicUse.Shops);
                bool ecology=p.District.Policy==DistrictPolicy.Eco;
                bool finance=p.CanRebuild && p.District.Policy==DistrictPolicy.Finance;
                float effective=Math.Min(1,(int)p.District.Work/10*.1f);
                float shore=Sat(1-c.Field.WaterDistanceAt(p.Centre)/245);
                float park=Sat(.035f+.65f*q.Green+.12f*shore+(ecology?.46f*effective:0));
                float access=Sat(.72f*q.Road+.43f*q.Transit+.16f*q.Shops+.07f*Sat(q.Residents));
                float civic=Sat(.12f+.26f*q.Shops+.5f*q.Civic+.3f*q.School+.18f*Sat(q.Work+q.Residents));
                float heritage=Sat(q.Heritage+(conservation || p.Use==CivicUse.Heritage?.62f:0));
                float smoke=Sat(q.Pollution*(1-.48f*park)+.115f*q.Noise);
                float noise=Sat((q.Noise+.25f*Sat(q.Work)+.28f*smoke)*(1-.62f*park));
                float safety=Sat(.08f+.36f*civic+.39f*q.Patrol+.25f*access+(city.Era>=4?.1f:0)-.11f*smoke);
                float value=.275f+.36f*access+.28f*park+.21f*civic+.15f*shore+.115f*heritage+.11f*safety
                    -.24f*smoke-.14f*noise+(finance?.115f:0);
                p.Access=Score(access);p.Green=Score(park);p.Services=Score(civic);p.Waterside=Score(shore);
                p.Heritage=Score(heritage);p.Noise=Score(noise);p.Pollution=Score(smoke);p.Safety=Score(safety);
                p.Value=Score(value);p.Freight=Score(q.Freight);p.Era=(byte)Math.Min(q.First,c.Era);
                if(conservation)p.Use=CivicUse.Heritage;
                if(finance && p.Use!=CivicUse.Industry)p.Use=CivicUse.Office;
                if(p.Use==CivicUse.Shops && p.Value>=61)p.Use=CivicUse.Commerce;
                total+=p.Value;
            }
            MeanValue=total/Math.Max(1,Parcels.Length);
            traffic=new float[graph.Edges.Count];
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Class==StreetClass.Rail)continue;
                var s=cells[Index((graph.PA(e)+graph.PB(e))*.5)];
                traffic[e.Id]=Sat(.06f+.46f*Sat(s.Residents)+.26f*Sat(s.Work)+.15f*s.Shops+.14f*s.Freight+
                    .18f*s.Road-.16f*s.Transit);
            }
        }

        // Headway pressure, not a synthetic random colour. A measured queue
        // can supersede the timetable forecast at street level.
        public float Congestion(int edge,double localHour,float measured=0)
        {
            if((uint)edge>=(uint)traffic.Length)return 0;
            float hr=(float)((localHour%24+24)%24);
            float Peak(float x)=>Sat(1-Math.Abs(hr-x)/2.2f);
            float peak=Math.Max(Peak(8.25f),Peak(17.7f));
            float intensity=(hr<5.5f || hr>22?.23f:.72f)+.59f*peak;
            return Sat(Math.Max(traffic[edge]*intensity,measured));
        }

        void Renew(CityDistrictPlan ledger=null,Dictionary<CityBuilding,int> municipal=null)
        {
            bool citywide=Districts.Renewal && Districts.Count==0;
            bool MayStart(CityPoint centre,int lag)=>
                !citywide || ledger==null || ledger.LastMunicipalStart(centre)>lag;
            bool Reserved(CityBuilding building,CityDistrict order)=>
                !citywide && municipal!=null && municipal.TryGetValue(building,out int finish) && order.IssuedAt<finish;
            // Only the saved work ledger can advance a building. Repainting
            // a frozen census, zooming or changing a policy never grants time.
            bool Ready(CityBuilding b,CityDistrict order,CityBuildingKind target,int levels,int lag,int phase=30)
            {
                if(Districts.LastStart<=lag || b.Construction!=0 || Reserved(b,order))return false;
                int worked=(int)(order.Policy==DistrictPolicy.Inherit?Districts.AutomaticWork:order.Work)/10*10;
                Approved++;
                if(worked<=lag)return false;
                // A subsequent permit cannot take over a structure that
                // already had a municipal crew on its issue date.
                if(citywide && municipal!=null)municipal[b]=lag+phase*3+10;
                if(worked>=lag+phase*3+5)return true;
                b.Construction=Math.Min(3,(worked-lag-1)/phase+1);
                b.DistrictWorks=true;
                b.Renovation=new CityRenovation(b,order.Permit,worked,lag,phase*3+10,target,levels);
                b.Demolishing=levels<b.Storeys;
                Building++;
                return false;
            }
            double pressure=citywide?HousingPressure():0;
            if(city.Era<4)
            {
                if(pressure<=0)return;
                foreach(var parcel in Parcels)
                foreach(var b in parcel.Lot.Buildings)
                {
                    int floors=InfillStoreys(parcel,b,pressure);
                    int lag=(int)(CityRng.Hash(city.Site.Seed,(long)b.Centre.X,(long)b.Centre.Y)%13u)*10;
                    if(floors<=b.Storeys || !MayStart(parcel.Centre,lag) ||
                        !Ready(b,parcel.District,CityBuildingKind.Rowhouse,floors,lag,10))continue;
                    b.Kind=CityBuildingKind.Rowhouse;
                    b.Storeys=floors;
                    Enhanced++;
                }
                return;
            }
            // Pair worksites before processing either lot. A newly opened
            // factory cannot become a source in the same reconstruction.
            var reserved=new HashSet<CityBuilding>();
            var receivers=new List<(int index,int slot,CityBuilding shell,double radius,double score)>();
            for(int i=0;i<Parcels.Length;i++)
            {
                ref var p=ref Parcels[i];
                if(!p.CanRebuild || p.Use is CivicUse.Industry or CivicUse.Office or CivicUse.Heritage ||
                   p.Freight<33 || p.District.Policy!=DistrictPolicy.Inherit || !MayStart(p.Centre,20))continue;
                double distance=(p.Centre-city.Site.Centre).Length;
                if(distance<520)continue;
                for(int slot=0;slot<p.Lot.Buildings.Count;slot++)
                {
                    var b=p.Lot.Buildings[slot];
                    if(b.Construction==0 && b.Width>=12 && b.Depth>=9 && b.Kind is CityBuildingKind.Slab or CityBuildingKind.Midrise or CityBuildingKind.Rowhouse)
                        receivers.Add((i,slot,b,distance,distance*.056+p.Freight-.63*p.Value));
                }
            }
            receivers.Sort((x,y)=>x.score!=y.score ? y.score.CompareTo(x.score) :
                x.index!=y.index ? x.index.CompareTo(y.index) : x.slot.CompareTo(y.slot));
            int first=0;
            foreach(var p in Parcels)
            {
                if(first>=receivers.Count)break;
                if(!p.CanRebuild)continue;
                bool required=p.District.Policy==DistrictPolicy.Relocate;
                if(!MayStart(p.Centre,20) || !required && (p.District.Policy!=DistrictPolicy.Inherit || !citywide || p.Value<69))continue;
                foreach(var b in p.Lot.Buildings)
                {
                    if(first>=receivers.Count)break;
                    if(b.Kind!=CityBuildingKind.Factory || b.Construction!=0 || reserved.Contains(b) || Reserved(b,p.District))continue;
                    // A high scoring platform can be too close for this plant
                    // but usable for another. Keep it in the pool and continue
                    // looking for a site beyond the normal 100 m outer buffer.
                    double radius=(p.Centre-city.Site.Centre).Length;
                    int destination=-1,peripheral=-1;
                    for(int k=first;k<receivers.Count;k++)
                    {
                        var site=receivers[k];
                        if(site.radius<=radius || reserved.Contains(site.shell) || Reserved(site.shell,p.District))continue;
                        if(site.radius>radius+100){destination=k;break;}
                        // A port or peninsula can run out of buildable land on
                        // its outer rim. An explicit order can instead follow the
                        // rim to a better freight node outside the policy area.
                        if(!required || peripheral>=0)continue;
                        ref var node=ref Parcels[site.index];
                        if(node.Freight>=67 && node.Freight>p.Freight && (node.Centre-p.Centre).Length>100)
                            peripheral=k;
                    }
                    if(destination<0)destination=peripheral;
                    if(destination<0)break;
                    var target=receivers[destination];
                    reserved.Add(target.shell);reserved.Add(b);
                    while(first<receivers.Count && reserved.Contains(receivers[first].shell))first++;
                    bool built=Ready(target.shell,p.District,CityBuildingKind.Factory,2,20);
                    if(!Ready(b,p.District,CityBuildingKind.Midrise,city.Era>=5?6:3,20) || !built)continue;
                    target.shell.Kind=CityBuildingKind.Factory;target.shell.Storeys=2;
                    b.Kind=CityBuildingKind.Midrise;b.Storeys=city.Era>=5?6:3;
                    Relocated++;
                }
            }
            foreach(var p in Parcels)
            {
                if(!p.CanRebuild)continue;
                var rule=p.District.Policy;
                if(rule==DistrictPolicy.Inherit && !citywide)continue;
                foreach(var b in p.Lot.Buildings)
                {
                    if(reserved.Contains(b) || b.Construction!=0 || b.ContractIndex>=0 || b.Landmark!=0 || b.Facility!=null)continue;
                    if(rule==DistrictPolicy.Historic)
                    {
                        if(b.Storeys>4 && Ready(b,p.District,CityBuildingKind.Midrise,4,0))
                        {b.Storeys=4;b.Kind=CityBuildingKind.Midrise;Enhanced++;}
                        continue;
                    }
                    int infill=InfillStoreys(p,b,pressure);
                    if(rule==DistrictPolicy.Relocate || p.Use==CivicUse.Industry ||
                       infill==0 && b.Kind is not (CityBuildingKind.Villa or CityBuildingKind.Rowhouse or CityBuildingKind.Midrise or
                                      CityBuildingKind.Slab or CityBuildingKind.Highrise))continue;
                    bool business=rule==DistrictPolicy.Finance;
                    int targetFloors=city.Era==4 ? 4 : business ? 10+(p.Value-40)/6 :
                        p.Value>=80 ? 12 : p.Value>=69 ? 7 : p.Value>=59 ? 4 : 2;
                    if(rule==DistrictPolicy.Eco)targetFloors=Math.Min(5,targetFloors);
                    if(b.Width<11 || b.Depth<9)targetFloors=Math.Min(5,targetFloors);
                    if(!business && p.Value<59 || rule==DistrictPolicy.Inherit && (city.Era<5 || p.Value<74))targetFloors=0;
                    targetFloors=Math.Max(targetFloors,infill);
                    if(targetFloors<=b.Storeys)continue;
                    // Spread large municipal programmes across the whole
                    // construction season. Neighbouring addresses have stable
                    // starts; small painted orders retain the longer site cycle.
                    int lag=(int)(CityRng.Hash(city.Site.Seed,(long)b.Centre.X,(long)b.Centre.Y)%(citywide?13u:5u))*10;
                    var destination=targetFloors>=8?CityBuildingKind.Highrise:CityBuildingKind.Midrise;
                    if(!MayStart(p.Centre,lag) || !Ready(b,p.District,destination,targetFloors,lag,citywide?10:30))continue;
                    b.Storeys=targetFloors;
                    b.Kind=destination;
                    Enhanced++;
                }
            }
        }
    }
}
