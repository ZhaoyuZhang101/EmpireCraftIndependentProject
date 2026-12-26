using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        public bool startInTownDemo;
        TownCivilizationDemo townDemo;
        bool townRequested;

        // The field console takes the same screen space as the surface tools.
        // Keep the time controls, map and battle exit accessible while commanding.
        internal void ShowFieldDesk(bool field)
        {
            if (hudDesk == null) return;
            if (field && hudPopPanel != null) ShowHudCategory(-1);
            hudDesk.EnableInClassList("ec-hidden", field);
        }
        internal bool TryGetGatheringPointer(out Vector2 point)
        {
            point = ScreenPoint(editPointer);
            return pointerOnTerrain && !dragging && !screenshotMode;
        }
        internal float TownClockRate => speed;
        internal void SetTownStatus(string message) => SetStatus(message);
        internal const float CalendarSecondsPerDay = FlatSolarClock.SecondsPerDayAtNormalSpeed;

        void TickTownLayer(float dt, bool animate, bool natural, Vector3 sun)
        {
            var core = CoreHere();
            if (townDemo && !ReferenceEquals(core, townDemo.Empire)) DisposeTownLayer();
            if (core == null || Busy) { if (townDemo) townDemo.Suspend(); return; }
            if (!townDemo)
            {
                var holder = new GameObject("地图上的城镇与村落");
                holder.transform.SetParent(transform, false);
                townDemo = holder.AddComponent<TownCivilizationDemo>();
                townDemo.Initialize(this, core, map, viewCamera, viewport);
                navigation.EntryMetresPerTile=townDemo.EntryMetresPerTile;
                trees?.PrepareDistrictTrees();
                if (startInTownDemo && navigation.IsGlobe && townDemo.DemonstrationSite != null)
                    navigation.Recenter(townDemo.DemonstrationSite.Location, CalendarDay);
            }
            if (townRequested) OpenTownDemo();
            TickExerciseRequest(natural);
            townDemo.Tick(dt, animate, natural, !screenshotMode, sun);
            TickAcademyInterior(dt);
            TickCityInteriors(dt);
            TickCityPanorama(dt);
        }

        public void OpenTownDemo()
        {
            if (World == null || Busy || !townDemo) { townRequested = true; return; }
            townRequested = false;
            if (!townDemo.FocusRegion(selected)) { SetStatus("这个世界目前还没有聚落。"); return; }
            if (!FlatPalette.UsesNaturalScenery(map.Layer)) layerField.index = (int)MapLayer.Natural;
            viewport.Focus();
            SetStatus("已定位聚落。向前滚动可走近街坊，点击居民查看职业和当前工作。");
        }

        void DisposeTownLayer()
        {
            pendingExercise=null;
            DisposeAcademyInterior();
            DisposeCityInteriors();
            DisposeCityPanorama();
            if (!townDemo) return;
            if(navigation)navigation.EntryMetresPerTile=null;
            townDemo.Release();
            Destroy(townDemo.gameObject);
            townDemo = null;
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        // A direct jump may render before the very first town Tick. Only
        // infer a ruler inside the surveyed founding plot. Outer districts,
        // farm visits and expeditions have an explicit scale or need the
        // normal visibility/road survey to determine who owns the camera.
        internal float EntryMetresPerTile(PlanetLocation at,float pixels)
        {
            if(released || suspended || !MayVisitCity || detailed!=null || !ReferenceEquals(empire,EmpireWorld.Current) ||
                !FlatPalette.UsesNaturalScenery(map.VisibleLayer))return 0;
            var world=empire.Map;
            int tile=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(at)*world.Width,
                PlanetCoordinateSystem.MapV(at)*world.Height,world.Width,world.Height);
            if(tile<0 || world.Water[tile]!=WaterKind.Land)return 0;
            foreach(var site in catalog.Sites)
            {
                if(site.Tile!=tile || site.Scale<=0 || !states.TryGetValue(site.Key,out var town) ||
                    town.UsesPioneerCamp || site.City?.Alive==false)continue;
                float scale=site.Scale*CityViewTerrain.TownMetresPerCityMetre/tileAngle;
                if(pixels*scale<LivingCitySurface.StartPpm)continue;
                var local=site.LocalMetres(at);
                var plot=SettlementGround.PlotHalfExtents(site.Village || site.PromotedSeat);
                if(Mathf.Abs(local.x)<=plot.East && Mathf.Abs(local.y)<=plot.North)return 1f/scale;
            }
            return 0;
        }
    }
}
