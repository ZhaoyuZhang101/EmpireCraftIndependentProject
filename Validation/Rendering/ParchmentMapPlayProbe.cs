using System;
using System.Linq;
using System.Reflection;
using EmpireCraft.UI;
using Orbis.Flat;
using UnityEngine;
using UnityEngine.UIElements;

// Run with Unity Pipeline run_script in the Orbis2DWorld Play scene.
public static class ParchmentMapPlayProbe
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Title = "羊皮纸地图";

    public static string Run()
    {
        var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
        if (!app || app.Busy || app.World == null)
            throw new InvalidOperationException("Load a world before running the parchment map check.");
        var type = typeof(FlatWorldApp);
        var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
        var layers = root.Q<DropdownField>("layer");
        var map = app.GetComponentInChildren<FlatMapRenderer>();
        var nav = app.Navigation;
        var grade = Camera.main.GetComponent<GongbiGrade>();
        var preferences = (GongbiGrade.Enabled, GongbiGrade.Level, GongbiGrade.Ink);
        var detail = typeof(FlatMapRenderer).GetMethod("SetSettlementDetail", Private);
        bool previousDetail = (bool)typeof(FlatMapRenderer).GetProperty("InSettlementDetail", Private).GetValue(map);
        int previous = layers.index;
        var politicalReturn = type.GetField("aw3ReturnLayer", Private);
        var parchmentReturn = type.GetField("layerBeforeParchment", Private);
        var previousPoliticalReturn = politicalReturn.GetValue(app);
        var previousParchmentReturn = parchmentReturn.GetValue(app);
        int mode = (int)type.GetField("hudMode", Private).GetValue(app);
        var category = type.GetField("hudCategory", Private);
        int previousCategory = (int)category.GetValue(app);
        try
        {
            if (mode != 0) type.GetMethod("SelectHudMode", Private).Invoke(app, new object[] { 0 });
            var rail = root.Q("ecRailList");
            var labels = rail.Children().Select(b => b.Q<Label>(className: "ec-label").text);
            Require(labels.SequenceEqual(new[] { "自然", "气候", "水文", "人文", Title }),
                "Parchment should be the fifth top-level map button, below Human Geography");
            Require(layers.choices[(int)MapLayer.Ck3Atlas] == Title, "Wrong display name in the layer selector");
            var shortcut = rail[4];

            detail.Invoke(map, new object[] { false });
            Select(MapLayer.Natural);
            var terrain = map.DisplayTexture;
            if ((int)category.GetValue(app) != 3) Click(rail[3]);
            Require((int)category.GetValue(app) == 3, "The Human Geography group did not open");
            Switch(MapLayer.Ck3Atlas);
            Require((int)category.GetValue(app) == -1, "The standalone map left a category popout open");
            type.GetMethod("SyncAW3LegendControls", Private).Invoke(app, null);
            Require(root.Q("ecParchmentLevels") != null && !root.Q("ecParchmentLevels").ClassListContains("ec-hidden"),
                "The parchment map has no political level selector");
            Require(grade && !grade.enabled && terrain == map.DisplayTexture, "Expected one map style over the physical terrain");
            CheckFlags(1, 1);
            detail.Invoke(map, new object[] { true });
            CheckFlags(0, 0);
            detail.Invoke(map, new object[] { false });
            CheckFlags(1, 1);
            Switch(MapLayer.Natural);
            Require(grade.enabled && preferences.Equals((GongbiGrade.Enabled, GongbiGrade.Level, GongbiGrade.Ink)),
                "Closing the parchment map changed Gongbi preferences");
            Select(MapLayer.Nations);
            Switch(MapLayer.Ck3Atlas);
            Switch(MapLayer.Nations);
            CheckFlags(0, 1);
            Select(MapLayer.Ck3Atlas);
            Require(shortcut.ClassListContains("ec-sel"), "The shortcut did not follow the layer selector");
            Select(MapLayer.Temperature);
            Require(!shortcut.ClassListContains("ec-sel"), "The shortcut remained selected on the climate map");
            Switch(MapLayer.Ck3Atlas);
            Switch(MapLayer.Temperature);
            CheckFlags(0, 0);
            return "PASS fifth rail button, single clicks, popout dismissal, selection highlight, previous layers, Gongbi preferences and city detail";

            void Switch(MapLayer expected)
            {
                Click(shortcut);
                map.CompleteLayerWarmup();
                Require(layers.index == (int)expected && map.VisibleLayer == expected &&
                    shortcut.ClassListContains("ec-sel") == (expected == MapLayer.Ck3Atlas),
                    "Unexpected map or shortcut state after a single click: " + map.VisibleLayer);
            }
            void Select(MapLayer value)
            {
                layers.index = (int)value;
                map.CompleteLayerWarmup();
            }
            void CheckFlags(float chart, float political)
            {
                nav.SyncMaterials();
                foreach (var material in new[] {map.Material, nav.SurfaceMaterial})
                    Require(material.HasProperty("_Ck3Atlas") && material.GetFloat("_Ck3Atlas") == chart &&
                        material.GetFloat("_Political") == political, "Wrong political style on " + material.shader.name);
            }
        }
        finally
        {
            detail.Invoke(map, new object[] { previousDetail });
            layers.index = previous;
            politicalReturn.SetValue(app, previousPoliticalReturn);
            parchmentReturn.SetValue(app, previousParchmentReturn);
            map.CompleteLayerWarmup();
            nav.SyncMaterials();
            if (mode != 0) type.GetMethod("SelectHudMode", Private).Invoke(app, new object[] { mode });
            type.GetMethod("ShowHudCategory", Private).Invoke(app, new object[] { previousCategory });
        }
    }

    static void Click(VisualElement button)
    {
        var point = button.worldBound.center;
        using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 });
        down.target = button;
        button.SendEvent(down);
        using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 });
        up.target = button;
        button.SendEvent(up);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
