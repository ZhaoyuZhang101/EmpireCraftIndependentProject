using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        // Keep the exact, small input of the published street graph, including
        // its original bearings and platform approaches. Do not keep the full
        // city in memory beyond the existing near-cache budget or share mutable
        // graph queries between a drawing worker and the live pedestrian sim.
        internal CitySite ChartInput(TownSite site,TownSettlement town,int era,int[] history)
        {
            if(!entries.TryGetValue(site.Key,out var e) || e.PioneerMode ||
               e.ShownEra!=era || e.LiveEra!=era || e.KeptStep!=e.Step ||
               e.SurveyedSite==null || e.Survey==null || !e.Survey.Matches(town) ||
               e.Site.City!=site.City || e.Site.Rural!=site.Rural || !TownDemoView.SameGround(site,e.Site) ||
               e.SurveyedSite.IsCapital!=(!site.Village && site.City?.IsCapital()==true) ||
               e.SurveyedSite.RuralStage!=site.RuralStage || e.History?.Length!=history.Length)return null;
            for(int i=0;i<history.Length;i++)if(e.History[i]!=history[i])return null;
            return e.SurveyedSite;
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal IReadOnlyList<TownSite> ChartSites=>catalog?.Sites;
    }
}
