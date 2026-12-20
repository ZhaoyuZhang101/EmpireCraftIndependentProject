using System;

namespace Orbis.Flat
{
    // Immutable core-wall receipt for street maps and in-flight city surveys.
    // Sections run S, E, N, W in groups of five. The middle of each side
    // belongs to its gate. Fractional progress does not invalidate the atlas.
    public readonly struct CityFortificationOrder
    {
        public const int SectionCount=20;
        public readonly int TargetTier,PreviousTier,Section;
        public readonly float Progress;
        public readonly long Job;
        public readonly bool Pioneer,Removing;
        public bool Active=>(TargetTier>PreviousTier || Removing) && (uint)Section<SectionCount && Job!=0;
        public bool NewCircuit=>Pioneer && Active && PreviousTier==0 && !Removing;
        public long Signature=>TargetTier<=0?0:unchecked((long)CityRng.Hash(
            Pioneer?0x50414C49u:0x57414C4Cu,Job,((TargetTier*4L+PreviousTier)*32)+Section+1));

        public CityFortificationOrder(int targetTier,int previousTier,int section,float progress,long job,bool pioneer,
            bool removing=false)
        {
            TargetTier=Math.Clamp(targetTier,0,3);
            PreviousTier=Math.Clamp(previousTier,0,TargetTier);
            Removing=removing && TargetTier>0;
            Section=(PreviousTier<TargetTier || Removing) && (uint)section<SectionCount ? section : -1;
            Progress=Section<0 ? 1 : Math.Clamp(progress,0f,1f);
            Job=Section<0 ? 0 : job;
            Pioneer=pioneer;
        }
    }

    // A live pioneer plan reserves the same dry rights of way before any
    // wall is commissioned and after its stone is reclaimed. The extra
    // circuits have their own receipts and never inherit an inner upgrade.
    public readonly struct CityExpansionWalls
    {
        public readonly bool Planned;
        public readonly CityFortificationOrder Middle,Outer;
        public CityExpansionWalls(CityFortificationOrder middle,CityFortificationOrder outer)
        { Planned=true; Middle=middle; Outer=outer; }
    }

    public sealed partial class CityWall
    {
        // Sorting by area for siege purposes does not change the ledger.
        public int PioneerRing { get; internal set; } = -1;
    }

    public sealed partial class CityLayout
    {
        public CityFortificationOrder Fortification { get; private set; }
        bool wallSurveyBound;

        // A map slot may reuse an immutable opening sheet. Survey the line
        // once, before handing this layout to the painter or a walking crew.
        public void BindFortification(CityGrowth city,CityFortificationOrder order)
        {
            if(city==null || wallSurveyBound || order.TargetTier<=0 &&
                city.Contracts?.ExpansionWalls.Planned!=true)return;
            wallSurveyBound=true;
            Fortification=order;
            SurveyFortification(city);
        }
    }
}
