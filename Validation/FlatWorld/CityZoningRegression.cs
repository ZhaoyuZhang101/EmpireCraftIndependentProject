using System;
using System.Linq;
using System.IO;
using Orbis.Flat;

internal static class CityZoningRegression
{
    sealed class Delta:ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>Math.Abs(y-400-46*Math.Sin(x/190))<42;
        public bool IsSteep(double x,double y)=>x<-925 && y>70;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }
    static int checkedCount;
    static void Test(bool ok,string why)
    {
        checkedCount++;
        if(!ok)throw new InvalidOperationException(why);
    }

    static CityGrowth Make(int stage)
    {
        var s=new CitySite {Terrain=new Delta(),HalfExtent=3600,Seed=8521};
        s.AddTrunks(-.37,.88,2.6,-1.55);
        var city=new CityGrowth(CityChronicle.Preview(s,MetropolitanStyle.Manhattan));
        foreach(var (era,pop) in CityChronicle.Plan(stage))city.Grow(era,pop);
        return city;
    }

    static CityDistrictPlan Reload(CityDistrictPlan plan)
    {
        using var bytes=new MemoryStream();
        using var writer=new BinaryWriter(bytes);
        plan.Write(writer);
        bytes.Position=0;
        using var reader=new BinaryReader(bytes);
        var back=CityDistrictPlan.Read(reader);
        Test(bytes.Position==bytes.Length && back.Signature==plan.Signature,"district save");
        return back;
    }
    public static void Run()
    {
        var city=Make(8);
        var before=CityLayout.Build(city);
        var a=ZoningAndLandValueEngine.Survey(city,before);
        Test(a.Parcels.Length==before.Lots.Count && a.Parcels.Length>100,"parcel linkage");
        Test(a.Parcels.Any(p=>p.Value>=65)&&a.Parcels.Any(p=>p.Value<45),"value range");
        Test(a.Parcels.Any(p=>p.Use==CivicUse.Heritage)&&a.Parcels.Any(p=>p.Use==CivicUse.Office),"zoning mix");
        var home=a.Parcels.Where(p=>p.CanRebuild && p.Use is CivicUse.Homes or CivicUse.Flats)
            .OrderByDescending(p=>p.Value).First();
        var seal=CityDistrictPlan.Empty.Assign(home.Centre,260,DistrictPolicy.Historic);
        var plan=CityDistrictPlan.Empty.Assign(home.Centre,260,DistrictPolicy.Finance);
        var restoring=Reload(plan.Advance(11.75));
        var split=restoring.Advance(2.25).Advance(27.5);
        Test(split.Signature==plan.Advance(41.5).Signature,"offscreen work varied by frame");
        Test(restoring.Signature!=split.Signature && plan.Count==1 && CityDistrictPlan.Empty.Count==0,"snapshot mutation");
        Test(plan.Assign(home.Centre,260,DistrictPolicy.Inherit).Count==0,"failed to lift restriction");
        var finish=Reload(plan.Advance(800));
        var forest=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),
            CityDistrictPlan.Empty.Assign(home.Centre,320,DistrictPolicy.Eco).Advance(800));
        var high=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),finish,true);
        var conserved=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),seal.Advance(800),true);
        var mid=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),split,true);
        int greener=0,quieter=0,permits=0,highrises=0,protectedCount=0,relocated=0;
        for(int i=0;i<a.Parcels.Length;i++)
        {
            var p=a.Parcels[i];var q=high.Parcels[i];var green=forest.Parcels[i];
            Test(p.Value>=0 && p.Value<=100 && p.Noise>=0 && p.Noise<=100 && p.Pollution>=0 && p.Pollution<=100,"invalid score");
            if((home.Centre-p.Centre).Length<=250 && p.CanRebuild)
            {
                if(green.Green>p.Green && green.Value>p.Value)greener++;
                if(green.Noise<p.Noise)quieter++;
                var preserve=conserved.Parcels[i];
                Test(preserve.Use==CivicUse.Heritage,"historic use");
                if(preserve.Lot.Buildings.Count!=0)protectedCount++;
                foreach(var b in preserve.Lot.Buildings)
                    if(b.Landmark==0 && b.Facility==null && b.ContractIndex<0)Test(b.Storeys<=4,"historic limit");
                if(mid.Parcels[i].Lot.Buildings.Any(b=>b.Construction>0))permits++;
                if(q.Lot.Buildings.Any(b=>b.Storeys>=8))highrises++;
            }
            if(p.Lot.Buildings.Any(b=>b.Landmark!=0))
                Test(q.Lot.Buildings.Any(b=>b.Landmark!=0),"removed landmark");
        }
        var industry=a.Parcels.Where(p=>p.CanRebuild && p.Lot.Buildings.Any(b=>b.Kind==CityBuildingKind.Factory))
            .OrderByDescending(p=>p.Value).First();
        var freight=ZoningAndLandValueEngine.Survey(city,CityLayout.Build(city),
            CityDistrictPlan.Empty.Assign(industry.Centre,465,DistrictPolicy.Relocate).Advance(800),true);
        relocated=freight.Relocated;
        int Factories(ZoningAndLandValueEngine roll)=>roll.Parcels.Sum(p=>p.Lot.Buildings.Count(b=>b.Kind==CityBuildingKind.Factory));
        Test(Factories(freight)==Factories(a),"industry vanished without replacement");
        Console.WriteLine($"Zoning parcels={a.Parcels.Length} improved={greener} quieter={quieter} protected={protectedCount} works={permits} towers={highrises} moved={relocated}");
        Test(greener>0 && quieter>0 && permits>0 && highrises>0 && relocated>0 && protectedCount>0,"policy has no physical effect");
        var early=Make(2);
        var rural=ZoningAndLandValueEngine.Survey(early,CityLayout.Build(early),finish,true);
        Test(!rural.Parcels.Any(p=>p.Lot.Buildings.Any(b=>b.Kind==CityBuildingKind.Highrise)),"modern model in antiquity");
        Console.WriteLine($"Zoning passed checks={checkedCount}");
    }
}
