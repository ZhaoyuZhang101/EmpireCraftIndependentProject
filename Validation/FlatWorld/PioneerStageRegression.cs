using System;
using Orbis.Flat;

internal static class PioneerStageRegression
{
    sealed class Plain:ICityTerrain
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    internal static void Run()
    {
        int n=0;
        void Check(bool ok,string message)
        {
            n++;
            if (!ok) throw new InvalidOperationException(message);
        }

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
        Console.WriteLine($"Pioneer stages: {n:N0} checks passed · 新营地 → 聚落 → 小村 → 村庄 → 集镇 → 小城 → 大城 → 都市 · 4 ledgers, paid index 1→3");
    }
}
