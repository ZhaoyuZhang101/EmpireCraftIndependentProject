using System;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        const int RoadPaintTool = 11, RoadEraseTool = 12, RoadConnectTool = 13;
        const string RoadPaintName = "绘制道路", RoadEraseName = "擦除道路", RoadConnectName = "连路";
        const float RoadCityPickSeconds = 60f;

        City roadFirstCity;
        float roadCityPickedAt;
        bool paintingRoad;
        int lastRoadTile = -1, roadCellsChanged;
        string roadPowerFeedback;

        static bool IsEmpireRoadBrush(int tool) => tool == RoadPaintTool || tool == RoadEraseTool;
        bool EmpireRoadToolActive => CoreEnabled && toolField != null &&
            (IsEmpireRoadBrush(toolField.index) || toolField.index == RoadConnectTool);

        EmpireWorld RoadWorld()
        {
            var world = CoreHere();
            return ReferenceEquals(world, EmpireWorld.Current) ? world : null;
        }

        void RoadPowerStatus(string message)
        {
            roadPowerFeedback = message;
            SetStatus(message);
            TickEmpireHud();
        }

        void ClearRoadGesture()
        {
            if (!dragging) return;
            paintingRoad = paintingTerrain = dragging = false;
            lastRoadTile = lastBrushTile = -1;
            pendingDragDelta = Vector2.zero;
            if (navigation) navigation.IsPointerDragging = false;
            int captured = pointer;
            pointer = -1;
            if (captured >= 0 && viewport.HasPointerCapture(captured)) viewport.ReleasePointer(captured);
        }

        void RoadToolChanged(string previous)
        {
            if (!EmpireRoadToolActive && previous != RoadConnectName && previous != RoadPaintName && previous != RoadEraseName) return;
            ClearRoadGesture();
            roadFirstCity = null;
            roadPowerFeedback = null;
            editPickValid = false;
            if (EmpireRoadToolActive && corePower != CorePower.None) ChooseCorePower(CorePower.None);
        }

        void DeselectEmpireRoadTool()
        {
            if (EmpireRoadToolActive) toolField.index = 0;
        }

        void ExpireRoadCityPick()
        {
            if (roadFirstCity == null) return;
            if (roadFirstCity.World == RoadWorld() && !roadFirstCity.IsGone() &&
                Time.unscaledTime - roadCityPickedAt <= RoadCityPickSeconds) return;
            roadFirstCity = null;
            roadPowerFeedback = null;
        }

        void PickRoadCity(int tile)
        {
            var world = RoadWorld();
            if (world == null) { RoadPowerStatus("道路系统正在载入，请稍后再试。"); return; }
            City city = world.CellAt(tile)?.City;
            if (city?.Record == null || city.IsGone()) { RoadPowerStatus(LM.Get("road_connect_no_city")); return; }

            ExpireRoadCityPick();
            var first = roadFirstCity;
            if (first == null)
            {
                roadFirstCity = city;
                roadCityPickedAt = Time.unscaledTime;
                RoadPowerStatus(string.Format(LM.Get("road_connect_first"), city.Name));
                return;
            }
            roadFirstCity = null;
            if (first == city) { RoadPowerStatus(LM.Get("road_connect_cancel")); return; }

            int segments = RoadBuildingSystem.ConnectByPower(first, city, out int built);
            string key = segments < 0 ? (RoadNetwork.PlansComplete ? "road_connect_none" : "road_connect_planning")
                : built == 0 ? "road_connect_already" : "road_connect_done";
            RoadPowerStatus(string.Format(LM.Get(key), first.Name, city.Name, built, segments));
        }

        void SampleRoadStroke(Vector2 panelPosition)
        {
            var world = RoadWorld();
            if (world == null || root.panel.Pick(panelPosition) != viewport) { lastRoadTile = -1; return; }
            int tile = navigation.Pick(ScreenPoint(panelPosition));
            if (tile == lastRoadTile) return;
            if (tile >= 0) DrawRoadLine(world, lastRoadTile, tile);
            // Missing the globe or crossing HUD breaks the stroke before the next map hit.
            lastRoadTile = tile;
        }

        void DrawRoadLine(EmpireWorld world, int from, int to)
        {
            int width = world.Width;
            if (from < 0) { StampRoad(world, to); return; }
            int x = from % width, y = from / width;
            int dx = FlatTerrainAnalysis.WrappedDX(to % width, x, width), dy = to / width - y;
            int nx = Math.Abs(dx), ny = Math.Abs(dy);
            int ix = 0, iy = 0;
            // Visit adjacent cells at each grid crossing. The corner tie reverses with the
            // direction so erasing the same diagonal backwards covers exactly the same cells.
            while (ix < nx || iy < ny)
            {
                long across = (2L * ix + 1) * ny, up = (2L * iy + 1) * nx;
                if (iy == ny || ix < nx && (across < up || across == up && dx > 0)) { x += Math.Sign(dx); ix++; }
                else { y += Math.Sign(dy); iy++; }
                StampRoad(world, world.Map.Index(x, y));
            }
        }

        void StampRoad(EmpireWorld world, int tile)
        {
            int tool = toolField.index;
            var area = EditFootprint(world.Map, tile, tool, brushField.index);
            for (int y = area.yMin; y < area.yMax; y++)
                for (int x = area.xMin; x < area.xMax; x++)
                {
                    Cell cell = world.CellAt(x, y);
                    if (tool == RoadEraseTool ? RoadPaintSystem.Erase(cell) : RoadPaintSystem.Paint(cell)) roadCellsChanged++;
                }
        }

        void FinishRoadStroke()
        {
            bool erase = toolField.index == RoadEraseTool;
            if (RoadWorld() == null) RoadPowerStatus("道路系统正在载入，请稍后再试。");
            else if (roadCellsChanged > 0) RoadPowerStatus(erase ? $"已擦除 {roadCellsChanged} 格道路。" : $"已铺设或升级 {roadCellsChanged} 格道路。");
            else RoadPowerStatus(erase ? "这里没有可擦除的绘制道路。" : "此处无法铺路，或已有同级及以上的道路。");
        }
    }
}
