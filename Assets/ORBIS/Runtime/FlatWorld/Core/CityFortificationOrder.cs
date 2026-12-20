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
        public readonly bool Pioneer;
        public bool Active=>TargetTier>PreviousTier && (uint)Section<SectionCount && Job!=0;
        public bool NewCircuit=>Pioneer && Active && PreviousTier==0;
        public long Signature=>TargetTier<=0?0:unchecked((long)CityRng.Hash(
            Pioneer?0x50414C49u:0x57414C4Cu,Job,((TargetTier*4L+PreviousTier)*32)+Section+1));

        public CityFortificationOrder(int targetTier,int previousTier,int section,float progress,long job,bool pioneer)
        {
            TargetTier=Math.Clamp(targetTier,0,3);
            PreviousTier=Math.Clamp(previousTier,0,TargetTier);
            Section=PreviousTier<TargetTier && (uint)section<SectionCount ? section : -1;
            Progress=Section<0 ? 1 : Math.Clamp(progress,0f,1f);
            Job=Section<0 ? 0 : job;
            Pioneer=pioneer;
        }
    }

    public sealed partial class CityLayout
    {
        public CityFortificationOrder Fortification { get; private set; }

        // A map slot may reuse an immutable opening sheet. Survey the line
        // once, before handing this layout to the painter or a walking crew.
        public void BindFortification(CityGrowth city,CityFortificationOrder order)
        {
            if(city==null || order.TargetTier<=0 || Fortification.TargetTier>0)return;
            Fortification=order;
            SurveyFortification(city);
        }
    }
}
