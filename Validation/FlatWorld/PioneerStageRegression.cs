using System;
using System.Linq;
using Orbis.Flat;

internal static class PioneerStageRegression
{
    sealed class Plain:ICityTerrain
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    sealed class Headland:ICityTerrain
    {
        public bool IsWater(double x,double y)=>y< -60+.18*x || x>155;
        public bool IsSteep(double x,double y)=>x< -137 && y>80;
    }

    sealed class Promontory:ICityTerrain
    {
        public bool IsWater(double x,double y)=>y< -45 || x>65 && y>85 || x< -95 && y>80 || x< -135 || x>160;
        public bool IsSteep(double x,double y)=>false;
    }

    // Use the same signed works as a live pioneer town. Dry lots in an
    // earlier ring can be paid much later than the farm or the first tower.
    static void CheckCircuits(Action<bool,string> check)
    {
        int plans=0,homes=0,streets=0;
        foreach(var form in new[]{CityForm.Grid,CityForm.Radial,CityForm.Organic})
        foreach(var terrain in new ICityTerrain[]{new Plain(),new Headland(),new Promontory()})
        {
            var site=new CitySite{Form=form,Seed=(ulong)(terrain is Promontory?11532+(int)form:2274+(int)form),
                Terrain=terrain,HalfExtent=760};
            var first=new[]{CityBuildingKind.House,CityBuildingKind.Granary,CityBuildingKind.House,
                CityBuildingKind.Workshop,CityBuildingKind.Hall,CityBuildingKind.Market,CityBuildingKind.House,
                CityBuildingKind.Watchtower};
            var original=new CityWall[3];
            var previous=Array.Empty<CityBuilding>();
            var middle=new CityFortificationOrder(2,0,4,.35f,901,true);
            var outer=new CityFortificationOrder(3,0,12,.15f,902,true);
            var remove=new CityFortificationOrder(1,1,11,.5f,903,true,true);
            var done=new[]{new CityFortificationOrder(1,1,-1,1,0,true),new CityFortificationOrder(2,2,-1,1,0,true),
                new CityFortificationOrder(3,3,-1,1,0,true)};
            CityContract Order(int i,int count)
            {
                var ledger=i<8?CityContractLedger.Core:i<72?CityContractLedger.Expansion:
                    i<100?CityContractLedger.Reclaimed:i<120?CityContractLedger.Farmstead:CityContractLedger.Modern;
                var kind=i<8?first[i]:i>=120?CityBuildingKind.Highrise:i%7==0 && i<100?
                    CityBuildingKind.Market:CityBuildingKind.House;
                bool reserve=i>=8 && i%4==1 && count<145;
                return new CityContract(kind,i==count-1?1:0,reserve,new CityContractSource(ledger,492,i));
            }
            foreach(int length in new[]{1,5,8,9,21,32,52,72,81,100,120,121,145})
            {
                var core=length<8 || length>81 ? default : length==81 ? remove : done[0];
                var walls=new CityExpansionWalls(length<21?default:length==21?middle:done[1],
                    length<52?default:length==52?outer:done[2]);
                var book=new CityConstructionBook(Enumerable.Range(0,length).Select(i=>Order(i,length)).ToArray(),
                    6300,core.PreviousTier,core,walls);
                var view=CityGrowth.FromContracts(site,book,length<8?1:length<32?2:length<=81?3:5);
                var rings=CityStreetWallPlan.Build(view);
                var layout=CityLayout.Build(view);
                string id=$"pioneer {form}/{terrain.GetType().Name} parcels={length}";
                int count=(core.TargetTier>0?1:0)+(walls.Middle.TargetTier>0?1:0)+(walls.Outer.TargetTier>0?1:0);
                check(rings.Count==count && view.Frontages.Count==book.Count,id+" wall or paid roof count");
                var measured=new CityParcelIndex();
                foreach(var ring in rings)
                {
                    var wall=ring.Wall;
                    int index=wall.PioneerRing;
                    var receipt=book.WallOrder(index);
                    var before=original[index]??=wall;
                    check(wall.Outline.SequenceEqual(before.Outline) && wall.Gates.SequenceEqual(before.Gates),
                        id+" moved an earlier wall");
                    check(ring.Portals.Count>0,id+" no opening");
                    check(layout.WallWorks.Values.Count(w=>w.Circuit==index && w.Order!=null)==(receipt.Active?1:0),
                        id+" duplicate or missing foreman");
                    foreach(var larger in rings.Where(r=>r.Wall.PioneerRing>index))
                        check(wall.Outline.All(p=>CityGeometry.Contains(larger.Wall.Outline,p)),id+" overlapping circuits");
                    foreach(var span in ring.Spans.Where(s=>s.Gate<0))
                    {
                        check(!terrain.IsWater(span.Centre.X,span.Centre.Y) && !terrain.IsSteep(span.Centre.X,span.Centre.Y),
                            id+" wet curtain");
                        double half=index==2?2.28:1.88;
                        for(int t=0;t<3;t++)measured.Add(new[]{span.Trace(t/3d,-half),span.Trace(t/3d,half),
                            span.Trace((t+1)/3d,half),span.Trace((t+1)/3d,-half)});
                    }
                    foreach(var gate in ring.Portals)
                    {
                        double half=gate.Compact?.63:2.46;
                        for(int sign=-1;sign<=1;sign+=2)
                            measured.Add(CityGeometry.Quad(gate.Centre+gate.Along*(sign*(gate.Width*.5+half)),
                                gate.Along,half,gate.Compact?1.75:index==2?3.575:3.175));
                    }
                    foreach(var e in view.Graph.Edges.Where(e=>e.Alive))
                    {
                        var a=view.Graph.PA(e);var b=view.Graph.PB(e);
                        var verge=(b-a).Normalized.Perp*(view.Graph.PavedHalfWidth(e.Class)*.98);
                        check(!ring.Blocks(a,b,0,null) && !ring.Blocks(a+verge,b+verge,0,null) &&
                            !ring.Blocks(a-verge,b-verge,0,null),id+" obstructed street "+e.Id);
                        streets++;
                    }
                }
                foreach(var b in view.Frontages)
                    check(!measured.Occupies(b.Footprint) && !CityLayout.OnWall(view,b.Footprint) &&
                        !CityLayout.OnRoad(view.Graph,b.Footprint),id+" roof on pier, wall or road "+b.FrontageSlot);
                foreach(var b in previous)
                {
                    check(view.Frontages.Any(n=>n.ContractSource.Job==b.ContractSource.Job &&
                        n.FrontageSlot==b.FrontageSlot && n.Axis.Equals(b.Axis) &&
                        n.Footprint.SequenceEqual(b.Footprint)),id+" displaced prior contract "+b.FrontageSlot);
                    homes++;
                }
                previous=view.Frontages.ToArray();
                plans++;
            }
        }
        Console.WriteLine($"Pioneer circuits: {plans} plans, {homes} retained addresses, {streets} open streets and shoulders");
    }

    internal static void Run()
    {
        int n=0;
        void Check(bool ok,string message)
        {
            n++;
            if (!ok) throw new InvalidOperationException(message);
        }

        CheckCircuits(Check);
        var expected=new[]{"新营地","聚落","聚落","小村","村庄","村庄","集镇","集镇","集镇"};
        for(int buildings=0;buildings<=8;buildings++)
        {
            var step=new PioneerProgress(buildings,180,0,64);
            Check(step.Name==expected[buildings],"Wrong first eight paid plots: "+buildings);
            Check(step.NextName!=null && step.NextName!=step.Name,"missing next stage");
            if(buildings<8) Check(new PioneerProgress(buildings,50000,0,64).Name==step.Name,"a census placed buildings");
        }
        for(int rank=5;rank<=7;rank++)
        {
            int pop=new[]{550,1600,5000}[rank-5];
            int plots=new[]{3,12,28}[rank-5];
            Check((int)new PioneerProgress(8,pop,plots,64).Stage==rank,"late stage not reached");
            Check((int)new PioneerProgress(8,pop-1,plots,64).Stage==rank-1,"one resident short");
            Check((int)new PioneerProgress(8,pop,plots-1,64).Stage==rank-1,"unbuilt district promoted");
            Check((int)new PioneerProgress(8,pop,1,1).Stage==rank,"a narrow shore required an impossible parcel");
            Check((int)new PioneerProgress(8,pop,0,0).Stage==rank,"mobile or landlocked plan was blocked");
        }
        Check(new PioneerProgress(8,5000,28,64).NextName==null,"invented a tier past metropolis");
        Check(new PioneerProgress(0,-12,-1,-1).Stage==PioneerStage.Camp,"negative source values");
        Check(PioneerProgress.GrowthLimit(90)==0,"a new settlement built city rings");
        Check(PioneerProgress.GrowthLimit(550)>=3 && PioneerProgress.GrowthLimit(550)<12,"small city demand");
        Check(PioneerProgress.GrowthLimit(1600)>=12 && PioneerProgress.GrowthLimit(1600)<28,"large city demand");
        for(int pop=0;pop<=6000;pop+=25)
        {
            int previous=-1;
            for(int count=0;count<=65;count++)
            {
                var p=new PioneerProgress(Math.Min(count,8),pop,Math.Max(0,count-8),64);
                Check(previous<=(int)p.Stage && (int)p.Stage<=previous+1,"non-monotonic construction");
                previous=(int)p.Stage;
            }
        }
        var city=new CitySite{Seed=731,HalfExtent=540,Terrain=new Plain()};
        var tower=new CityContractSource(CityContractLedger.Modern,491,0);
        var ring=new CityContractSource(CityContractLedger.Expansion,491,4);
        var infill=new CityContractSource(CityContractLedger.Reclaimed,491,4);
        var home=new CityContractSource(CityContractLedger.Core,491,0);
        CityConstructionBook Book(bool reserve,CityContractSource last,int phase=1)=>new(new[]{
            new CityContract(CityBuildingKind.House,0,false,home),
            new CityContract(CityBuildingKind.Workshop,2,reserve,ring),
            new CityContract(CityBuildingKind.House,3,reserve,infill),
            new CityContract(CityBuildingKind.Highrise,phase,false,last)
        },5100,1);
        var first=Book(true,tower);
        var next=Book(false,tower);
        Check(first.Count==2 && first.Finished==1 && next.Count==4 && next.Active==3,"reserved lot was charged");
        Check(first.Signature!=Book(true,new CityContractSource(CityContractLedger.Modern,491,5)).Signature &&
            first.Signature!=Book(true,new CityContractSource(CityContractLedger.Modern,392,0)).Signature,
            "new tenant inherited a stale plan");
        Check(first[1].Source.Job==next[3].Source.Job && tower.Job!=home.Job && ring.Job!=infill.Job,
            "receipt collided or depended on the compacted address");
        var old=CityGrowth.FromContracts(city,first,5).Frontages[1];
        for(int phase=0;phase<=3;phase++)
        {
            var now=CityGrowth.FromContracts(city,Book(false,tower,phase),5).Frontages;
            Check(now.Count==4 && now[1].ContractSource.Job==ring.Job && now[2].ContractSource.Job==infill.Job,
                "independent ledgers collapsed into one building");
            var site=now[3];
            Check(site.Construction==phase && site.ContractIndex==3 && old.ContractIndex==1 &&
                site.ContractSource.Job==old.ContractSource.Job && old.ContractSource.Job==tower.Job &&
                site.FrontageSlot==old.FrontageSlot && site.Centre.Equals(old.Centre) && site.Axis.Equals(old.Axis),
                "paying earlier gaps displaced a working tower");
        }
        Check(default(CityContractSource).Job==0,"an unsigned parcel issued a work order");
        var farm=new CityContractSource(CityContractLedger.Farmstead,491,0);
        Check(farm.Job!=home.Job && farm.Job!=tower.Job && farm.Job!=ring.Job,"farm job collision");
        foreach(bool oldPlan in new[]{false,true})
        {
            CityGrowth Plan(int house,int high)
            {
                var barn=new CityContract(CityBuildingKind.House,house,house<0,farm);
                var tall=new CityContract(CityBuildingKind.Highrise,high,high<0,tower);
                var slots=new CityContract[22];
                slots[0]=new CityContract(CityBuildingKind.Hall,0,false,home);
                for(int i=1;i<slots.Length;i++)slots[i]=new CityContract(CityBuildingKind.House,0,true);
                slots[oldPlan?2:1]=barn;
                slots[oldPlan?1:21]=tall;
                return CityGrowth.FromContracts(city,new CityConstructionBook(slots,6000,0),5);
            }
            var barn=Plan(1,-1).Frontages[1];
            var tall=Plan(-1,1).Frontages[1];
            Check(barn.ContractSource.Job==farm.Job && tall.ContractSource.Job==tower.Job,
                "a reserved parcel was published");
            for(int h=0;h<4;h++)for(int t=0;t<4;t++)
            {
                var built=Plan(h,t);
                Check(built.Frontages.Count==3 && built.Contracts.Active==(h>0?1:0)+(t>0?1:0),
                    "farm or tower counted twice");
                var a=built.Frontages[oldPlan?2:1];
                var b=built.Frontages[oldPlan?1:2];
                Check(a.Centre.Equals(barn.Centre) && a.Axis.Equals(barn.Axis) && a.FrontageSlot==barn.FrontageSlot &&
                    a.ContractSource.Job==farm.Job && a.Construction==h,"farm moved after tower funding");
                Check(b.Centre.Equals(tall.Centre) && b.Axis.Equals(tall.Axis) && b.FrontageSlot==tall.FrontageSlot &&
                    b.ContractSource.Job==tower.Job && b.Construction==t,"tower moved after farm funding");
            }
        }
        var founding=new[]{CityBuildingKind.House,CityBuildingKind.Granary,CityBuildingKind.Hall,
            CityBuildingKind.Market,CityBuildingKind.Watchtower,CityBuildingKind.Workshop,
            CityBuildingKind.House,CityBuildingKind.House}.Select(kind=>new CityContract(kind)).ToArray();
        CityGrowth Rampart(CityFortificationOrder ticket)=>CityGrowth.FromContracts(city,
            new CityConstructionBook(founding,620,ticket.PreviousTier,ticket),2);
        var foundation=new CityFortificationOrder(1,0,0,.1f,21,true);
        var bare=Rampart(default);
        var line=Rampart(foundation);
        Check(bare.Walls.Count==0 && line.Walls.Count==1 && foundation.Active && foundation.NewCircuit &&
            foundation.Signature==new CityFortificationOrder(1,0,0,.7f,21,true).Signature,
            "payment did not survey a perimeter or the atlas was invalidated at every hammer stroke");
        byte[] alignment=line.Graph.Encode();
        for(int tier=1;tier<=3;tier++)
        {
            for(int part=0;part<CityFortificationOrder.SectionCount;part++)
            {
                var order=new CityFortificationOrder(tier,tier-1,part,.5f,20*tier+part+1,true);
                var growth=Rampart(order);
                var bd=CityLayout.Build(growth);
                Check(bd.Fortification.Job==order.Job && bd.WallWorks.Count(x=>x.Value.Order!=null)==1 &&
                    bd.WallWorks.Values.All(w=>w.Fortifying) && alignment.SequenceEqual(growth.Graph.Encode()),
                    $"missing, detached or duplicated wall foreman at {tier}/{part}");
                if(tier==1 && part==0)
                    Check(bd.WallWorks.Values.All(w=>w.Height<1),"groundwork already surrounds every street at full height");
                bd.BindFortification(growth,foundation);
                Check(bd.Fortification.Job==order.Job,"an obsolete survey replaced a published order");
            }
            var done=Rampart(new CityFortificationOrder(tier,tier,-1,1,0,true));
            var final=CityLayout.Build(done);
            Check(!final.Fortification.Active && final.Fortification.PreviousTier==tier &&
                final.WallWorks.Values.All(w=>w.Order==null && !w.Unfinished) &&
                alignment.SequenceEqual(done.Graph.Encode()),"completed wall retained temporary posts or changed gate access");
        }
        var standing=new CityLayout();
        standing.BindFortification(line,new CityFortificationOrder(1,0,2,.3f,271,false));
        Check(!standing.Fortification.NewCircuit && standing.WallWorks.Values.All(w=>w.Tier>=2 && w.Height>=1),
            "a historical stone curtain regressed to a timber fence");
        int positions=0;
        foreach(CityForm form in Enum.GetValues(typeof(CityForm)))
        foreach(var style in new[]{MetropolitanStyle.Auto,MetropolitanStyle.Manhattan})
        foreach(var ground in new ICityTerrain[]{new Plain(),new Headland()})
        {
            var site=new CitySite{Seed=731+(ulong)form,Form=form,HalfExtent=670,Style=style,Terrain=ground};
            var paid=founding.Concat(Enumerable.Range(0,36).Select(i=>new CityContract(
                i%6==0?CityBuildingKind.Workshop:CityBuildingKind.House,0,i%4==0,
                new CityContractSource(CityContractLedger.Expansion,491,i)))).ToArray();
            var early=CityGrowth.FromContracts(site,new CityConstructionBook(paid,625,1),1);
            var late=paid.Concat(new[]{new CityContract(CityBuildingKind.House,2,false,farm),
                new CityContract(CityBuildingKind.Highrise,1,false,tower)}).ToArray();
            Check(early.Frontages.Count==early.Contracts.Count,"incomplete pioneer starting street");
            foreach(int era in new[]{2,3,4,5})
            {
                var nextEra=CityGrowth.FromContracts(site,new CityConstructionBook(late,6000,1),era);
                Check(nextEra.Frontages.Count==nextEra.Contracts.Count,"modern survey lost founder lots");
                foreach(var previous in early.Frontages)
                {
                    var now=nextEra.Frontages.Single(p=>p.FrontageSlot==previous.FrontageSlot);
                    Check(now.Centre.Equals(previous.Centre) && now.Axis.Equals(previous.Axis) &&
                        now.Footprint.SequenceEqual(previous.Footprint) && !CityLayout.OnRoad(nextEra.Graph,now.Footprint),
                        $"paid address moved or invaded tarmac {form}/{style}/{ground.GetType().Name} era={era} slot={now.FrontageSlot} distance={CityPoint.Distance(now.Centre,previous.Centre):F3}");
                    positions++;
                }
            }
        }
        Console.WriteLine($"Pioneer stages: {n:N0} checks passed · 新营地 → 聚落 → 小村 → 村庄 → 集镇 → 小城 → 大城 → 都市 · 5 ledgers, farm/tower infill, 3×20 paid wall sections, {positions} fixed frontage comparisons");
    }
}
