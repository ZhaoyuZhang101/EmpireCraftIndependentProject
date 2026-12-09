using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using System.Runtime.CompilerServices;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        EmpireRoadOverlay empireRoadOverlay;
        bool politicalRoads = true, naturalRoads;

        // Generation and terrain installation can span several frames and be cancelled.
        // Only the exact generated map may consume its selected scenario at first open.
        readonly ConditionalWeakTable<WorldData, WorldMapEra> roadScenarios = new ConditionalWeakTable<WorldData, WorldMapEra>();

        public void GenerateEarthForScenario(string builtInScenarioId)
        {
            if (string.IsNullOrEmpty(builtInScenarioId)) return;
            EmpireCoreDriver.PrepareHost();
            GenerateEarthForScenario(new WorldMapEra { id = builtInScenarioId, silk = SilkRoadSystem.ReadBuiltInRoutes(builtInScenarioId) });
        }

        // An imported scenario with its own route list (including an empty one).
        public void GenerateEarthForScenario(WorldMapEra scenario) => GenerateWorld(TerrainPreset.Earth, scenario);

        internal WorldMapEra TakeRoadScenario(WorldData world)
        {
            if (!roadScenarios.TryGetValue(world, out var selected)) return null;
            roadScenarios.Remove(world);
            return selected;
        }

        bool RoadMapSelected(MapLayer layer) => FlatPalette.IsPolitical(layer) ? politicalRoads :
            FlatPalette.SurfaceLayer(layer) == MapLayer.Natural && naturalRoads;

        HudTool HudEmpireRoadMap() => new HudTool
        {
            Name = "路网", Icon = "road_connect", StayOpen = true,
            Hint = "叠加道路、在建路段、荒野小径、航线和丝路。可在自然地表或列国版图上查看。",
            IsOn = () => CoreHere() != null && RoadMapSelected((MapLayer)layerField.index),
            Run = () => SetEmpireRoadMapVisible(!RoadMapSelected((MapLayer)layerField.index))
        };

        public void SetEmpireRoadMapVisible(bool visible)
        {
            if (CoreHere() == null) { SetStatus("文明世界就绪后可以查看路网。"); return; }
            var layer = (MapLayer)layerField.index;
            if (FlatPalette.IsPolitical(layer)) politicalRoads = visible;
            else
            {
                naturalRoads = visible;
                if (visible && FlatPalette.SurfaceLayer(layer) != MapLayer.Natural) ChooseLayer(MapLayer.Natural);
            }
            UpdateEmpireRoadMap();
            UpdateHUD(); TickEmpireHud();
        }

        bool RoadMapShown(MapLayer layer) =>
            map && (EmpireRoadToolActive || (!map.InSettlementDetail && RoadMapSelected(layer)));

        void UpdateEmpireRoadMap()
        {
            var w = CoreHere();
            if (w == null || Busy || !map || !navigation || !viewCamera || !RoadMapShown(map.VisibleLayer))
            {
                empireRoadOverlay?.Hide();
                return;
            }
            if (empireRoadOverlay == null) empireRoadOverlay = new EmpireRoadOverlay(viewCamera);
            bool all = EmpireRoadToolActive || !FlatPalette.IsPolitical(map.VisibleLayer) ||
                aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts;
            empireRoadOverlay.Show(w,map,navigation,all,EmpireRoadToolActive);
        }

        // Keep the underlying layer's own legend accessible below the road key.
        string EmpireRoadLegend(string underlying)
        {
            if (CoreHere() == null || !RoadMapShown(map.Layer)) return underlying;
            return "<b>路网</b>\n<color=#EEE8DC>━</color> 土路　<color=#FFFFFF>━</color> 驿道\n" +
                "<color=#FFF0AA>━</color> 官道　<color=#FFD86E>━</color> 公路\n" +
                "<color=#FFB046>━</color> 柏油公路　<color=#803ABA>━</color> 丝路(紫边白芯)\n" +
                "<color=#AAAAAA>━</color> 在建路段\n<color=#E2CC9E>┄</color> 荒野小径　<color=#E8F4FF>┄</color> 海上航线\n\n" + underlying;
        }
    }
}
