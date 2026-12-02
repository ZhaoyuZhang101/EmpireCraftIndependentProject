using System.Collections.Generic;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // 城郭全景: opens the real-scale city view (CityViewStage) for a town on the map.
    public sealed partial class FlatWorldApp
    {
        CityPanoramaWindow cityPanorama;
        internal CityPanoramaWindow CityPanorama => cityPanorama;

        internal void OpenCityPanorama(TownSite site, TownSettlement town, IReadOnlyList<TownSite> all)
        {
            if (site == null) { SetStatus("这里还没有聚落。"); return; }
            DisposeCityPanorama();
            var citySite = CityViewBuilder.MakeSite(site, town, all);
            int era = CityViewBuilder.EraOf(site), population = CityViewBuilder.PopulationOf(site);
            cityPanorama = new CityPanoramaWindow(citySite, site.Name, site.ArchitectureFamily ?? site.Family, era, population, CityViewBuilder.History(site, era), () => { DisposeCityPanorama(); CloseHudWindow(); },
                () => CityFacilitySnapshot.Capture(site, town, true));
            OpenHudWindow("city_panorama", cityPanorama, 0);
            SetStatus($"已展开 {site.Name} 的城郭全景（{CityViewBuilder.EraNames[era]}）：街巷按真实尺度铺开，可切换看它各个时期的样子。");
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
