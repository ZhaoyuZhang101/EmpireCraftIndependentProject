using System.Collections.Generic;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // 城郭全景: opens the real-scale city view (CityViewStage) for a town on the map.
    public sealed partial class FlatWorldApp
    {
        const string StreetViewPreference = "Orbis.LivingStreets";
        internal bool StreetViewEnabled { get; private set; } = true;

        void SetStreetView(bool enabled)
        {
            StreetViewEnabled = enabled;
            UnityEngine.PlayerPrefs.SetInt(StreetViewPreference, enabled ? 1 : 0);
            if (!enabled && navigation) navigation.SetStreetScale(0);
            SetStatus(enabled ? "立体街区已开启，向聚落继续放大即可走近街巷。" : "已切回平面街区，原有城镇与发展记录保留。");
        }

        CityPanoramaWindow cityPanorama;
        internal CityPanoramaWindow CityPanorama => cityPanorama;

        internal void OpenCityPanorama(TownSite site, TownSettlement town, IReadOnlyList<TownSite> all)
        {
            if (site == null) { SetStatus("这里还没有聚落。"); return; }
            DisposeCityPanorama();
            bool pioneer = town?.UsesPioneerCamp == true;
            bool founded = town?.PioneerFounded == true;
            int era = CityViewBuilder.StreetEra(site, town), population = CityViewBuilder.PopulationOf(site);
            var history=pioneer?null:CityViewBuilder.History(site,era);
            var region=townDemo?.FindSiteForCity(site.Key);
            if(region!=null && region.City==site.City && TownDemoView.SameGround(region,site))
                all=townDemo.ChartSites??all;
            // A cold panorama may predate the map cache. Replay the same
            // signed survey as CityMapLayer, including inherited bearings.
            UrbanSurvey? published=town?.UpgradeSchedule is CityUpgradeSchedule order?
                CityUpgradeDrawing.PublicStreets(order):null;
            var citySite = pioneer ? null : townDemo?.CityMaps?.ChartInput(site,town,era,history)
                ?? CityViewBuilder.MakeSite(site, town, all,survey:published);
            cityPanorama = new CityPanoramaWindow(citySite, site.Name, site.ArchitectureFamily ?? site.Family, era, population,
                history, () => { DisposeCityPanorama(); CloseHudWindow(); },
                () => town?.UsesPioneerCamp == true ? null : CityFacilitySnapshot.Capture(site, town, true), founded ? town : null,
                pioneer ? () => CityViewBuilder.MakeSite(site, town, all) : null, town, townDemo,site,StreetViewEnabled);
            OpenHudWindow("city_panorama", cityPanorama, 0);
            SetStatus(pioneer ? $"已展开 {site.Name} 的施工现场。" :
                $"已展开 {site.Name} 的城郭全景（{CityViewBuilder.EraNames[era]}）：街巷按真实尺度铺开，可切换看它各个时期的样子。");
        }

        // A window opened on the old negative key would otherwise keep
        // polling a retired household ledger and its former parent city.
        internal void TransferPanorama(TownSettlement previous,TownSettlement next,IReadOnlyList<TownSite> all)
        {
            if(cityPanorama?.Presents(previous)!=true || !ReferenceEquals(hudWindow,cityPanorama))return;
            bool collapsed=cityPanorama.IsCollapsed;
            OpenCityPanorama(next.Site,next,all);
            if(collapsed)cityPanorama.SetCollapsed(true);
        }

        void TickCityPanorama(float dt)
        {
            if (cityPanorama == null) return;
            if (!ReferenceEquals(hudWindow, cityPanorama)) { cityPanorama.Dispose(); cityPanorama = null; }
            else cityPanorama.Tick(dt);
        }

        void DisposeCityPanorama()
        {
            if (cityPanorama == null) return;
            cityPanorama.Dispose(); cityPanorama = null;
        }
    }
}
