using System;

namespace Orbis.Flat
{
    // The existing province seat and subordinate village ids remain unchanged.
    // This describes the inhabited place on that seat, not political authority.
    public enum PioneerStage : byte
    {
        Camp, Settlement, Hamlet, Village, MarketTown, SmallCity, LargeCity, Metropolis
    }

    // A read-only view over completed work and the current census. A survey,
    // a paid foundation and an occupied lot are three different things.
    public readonly struct PioneerProgress
    {
        // Population and plot targets are game balance values. Unlike the
        // population, no unbuilt land outside a headland can be demanded.
        readonly struct Step
        {
            public readonly string Name;
            public readonly int Core, Population, Lots;
            public Step(string name,int core,int population=0,int lots=0)
            { Name=name; Core=core; Population=population; Lots=lots; }
        }

        static readonly Step[] Steps = {
            new Step("新营地",0), new Step("聚落",1), new Step("小村",3),
            new Step("村庄",4), new Step("集镇",6),
            new Step("小城",8,550,3), new Step("大城",8,1600,12), new Step("都市",8,5000,28)
        };

        public readonly PioneerStage Stage;
        public readonly int CoreBuilt, Population, FinishedLots, AvailableLots;
        public static int Count => Steps.Length;
        public static string Label(PioneerStage stage) => Steps[(int)stage].Name;
        public string Name => Label(Stage);
        public bool Complete => Stage==PioneerStage.Metropolis;
        public string NextName => Complete ? null : Steps[(int)Stage+1].Name;
        public int NextCore => Complete ? 0 : Steps[(int)Stage+1].Core;
        public int NextPopulation => Complete ? 0 : Steps[(int)Stage+1].Population;
        public int NextPlots => Complete ? 0 : Math.Min(AvailableLots,Steps[(int)Stage+1].Lots);
        public static int MarketCore => Steps[(int)PioneerStage.MarketTown].Core;
        public static int CityPopulation => Steps[(int)PioneerStage.SmallCity].Population;
        public static int OuterPopulation => Steps[(int)PioneerStage.LargeCity].Population;

        public PioneerProgress(int builtCore, int population, int finishedLots, int availableLots)
        {
            CoreBuilt=Math.Max(0,builtCore);
            Population=Math.Max(0,population);
            FinishedLots=Math.Max(0,finishedLots);
            AvailableLots=Math.Max(availableLots,FinishedLots);
            int i=0;
            while (i+1<Steps.Length)
            {
                var next=Steps[i+1];
                if (CoreBuilt<next.Core || Population<next.Population ||
                    FinishedLots<Math.Min(AvailableLots,next.Lots)) break;
                i++;
            }
            Stage=(PioneerStage)i;
        }

        // A small town can finish its original bill, but cannot spend its
        // whole timber reserve on several rings of vacant housing.
        public static int GrowthLimit(int population)
        {
            if (population<CityPopulation) return 0;
            if (population<OuterPopulation) return Steps[(int)PioneerStage.LargeCity].Lots-1;
            if (population<Steps[(int)PioneerStage.Metropolis].Population)
                return Steps[(int)PioneerStage.Metropolis].Lots-1;
            return int.MaxValue;
        }
    }
}
