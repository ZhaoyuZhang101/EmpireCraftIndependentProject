// Exercise a raw camera jump as well as the established VisitScale route.
// Read the first pose synchronously, before the settlement tick can replace it.
#if UNITY_EDITOR
using System;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void CheckFirstRuler(int key,float unit,float desired,float first,float pixels,Vector3 forward)
        {
            float error=(cam.transform.forward-forward).magnitude;
            Report($"ENTRY RULER #{key} first={first:F6} expected={unit:F6} settled={nav.CityMetresPerTile:F6} "+
                $"px/m={pixels/unit:F4} forwardDelta={error:F7}");
            Check(Mathf.Abs(first/unit-1)<.00001f && Mathf.Abs(nav.CityMetresPerTile/unit-1)<.00001f &&
                Mathf.Abs(pixels/unit-desired)<.001f && error<.0001f,
                "first camera used a different metre or pitch from the settled street at "+key);
        }

        static void CheckFirstRulerCancellation(TownSite target)
        {
            var world=app.World;
            float unit=(Mathf.PI*2/world.Width)/(target.Scale*CityViewTerrain.TownMetresPerCityMetre);
            int ocean=Array.FindIndex(world.Water,w=>FlatTerrainAnalysis.AreaWater(w));
            Check(ocean>=0,"no water for cancellation test");
            var sea=PlanetCoordinateSystem.FromMapUV((ocean%world.Width+.5)/world.Width,(ocean/world.Width+.5)/world.Height);
            bool maps=TownCivilizationDemo.FlatCityMaps;
            void Start()=>nav.BeginTownView(target.Location,unit*2.35f,app.CalendarDay);
            try
            {
                nav.SetStreetScale(0);
                Start();
                Check(Mathf.Abs(nav.CityMetresPerTile/unit-1)<.00001f,"immediate district jump had no ruler");
                nav.BeginTownView(sea,unit*2.35f,app.CalendarDay);
                Check(nav.CityMetresPerTile==0,"cancelled district leaked into open water");
                Start();
                nav.EndTownView();
                Check(nav.CityMetresPerTile==0,"cancelled view retained a provisional ruler");
                nav.BeginTownView(target.Location,unit*.72f,app.CalendarDay);
                Check(nav.CityMetresPerTile==0,"regional camera took the street ruler");
                TownCivilizationDemo.FlatCityMaps=false;
                Start();
                Check(nav.CityMetresPerTile==0,"disabled streets supplied a camera ruler");
                TownCivilizationDemo.FlatCityMaps=maps;
                nav.SetStreetScale(1.5f/unit);
                Start();
                Check(Mathf.Abs(nav.CityMetresPerTile*1.5f/unit-1)<.00001f,"overrode an explicit visit scale");
                Report("ENTRY RULER cancel, open water, regional, disabled streets and explicit chart PASS");
            }
            finally
            {
                TownCivilizationDemo.FlatCityMaps=maps;
                nav.SetStreetScale(1/unit);
                nav.BeginTownView(target.Location,unit*.34f,app.CalendarDay);
            }
        }
    }
}
#endif
