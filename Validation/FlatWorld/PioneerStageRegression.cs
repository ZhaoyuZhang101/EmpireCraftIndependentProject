using System;
using Orbis.Flat;

internal static class PioneerStageRegression
{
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
        Console.WriteLine($"Pioneer stages: {n:N0} checks passed · 新营地 → 聚落 → 小村 → 村庄 → 集镇 → 小城 → 大城 → 都市");
    }
}
