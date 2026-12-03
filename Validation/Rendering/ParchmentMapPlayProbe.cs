using System;
using System.Collections.Generic;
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
        var window = (IHudWindow)type.GetField("hudWindow", Private).GetValue(app);
        var windowKey = (string)type.GetField("hudWindowKey", Private).GetValue(app);
        int page = window is ScrollWindow ? (int)typeof(ScrollWindow).GetField("current", Private).GetValue(window) : 0;
        try
        {
            if (windowKey == "world") window.Show(0);
            else type.GetMethod("OpenHudWorld", Private).Invoke(app, new object[] { 0 });
            var toggle = root.Q<Toggle>("parchmentMapToggle");
            Require(toggle != null, "Missing parchment map control in Settings / Interface and layout");
            var card = toggle.parent;
            int slot = card.parent.IndexOf(card);
            Require(card.Q<Label>(className: "ec-ch-title").text == Title && slot > 0 &&
                card.parent[slot-1].Q<Label>(className: "ec-ch-title").text == "画面风格 · 工笔设色",
                "Parchment map should sit immediately below Gongbi");
            var modes = (List<HudMode>)type.GetField("hudModeList", Private).GetValue(app);
            Require(!modes.SelectMany(m => m.Categories).SelectMany(c => c.Tools).Any(t => t.Name == Title),
                "The observation toolbar still contains a duplicate parchment map control");
            Require(layers.choices[(int)MapLayer.Ck3Atlas] == Title, "Wrong display name in the layer selector");

            detail.Invoke(map, new object[] { false });
            Select(MapLayer.Natural);
            var terrain = map.DisplayTexture;
            Switch(true, MapLayer.Ck3Atlas);
            Require(grade && !grade.enabled && terrain == map.DisplayTexture, "Expected one map style over the physical terrain");
            CheckFlags(1, 1);
            detail.Invoke(map, new object[] { true });
            CheckFlags(0, 0);
            detail.Invoke(map, new object[] { false });
            CheckFlags(1, 1);
            Switch(false, MapLayer.Natural);
            Require(grade.enabled && preferences.Equals((GongbiGrade.Enabled, GongbiGrade.Level, GongbiGrade.Ink)),
                "Closing the parchment map changed Gongbi preferences");
            Select(MapLayer.Nations);
            Switch(true, MapLayer.Ck3Atlas);
            Switch(false, MapLayer.Nations);
            CheckFlags(0, 1);
            Select(MapLayer.Ck3Atlas);
            Require(toggle.value, "The settings control did not follow the layer selector");
            Select(MapLayer.Temperature);
            Require(!toggle.value, "The settings control remained on after selecting the climate map");
            Switch(true, MapLayer.Ck3Atlas);
            Switch(false, MapLayer.Temperature);
            CheckFlags(0, 0);
            return "PASS parchment settings placement, name, two-way toggle, previous layers, Gongbi preferences and city detail";

            void Switch(bool on, MapLayer expected)
            {
                toggle.value = on;
                map.CompleteLayerWarmup();
                Require(layers.index == (int)expected && map.VisibleLayer == expected && toggle.value == on,
                    "Unexpected layer after toggling the parchment map: " + map.VisibleLayer);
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
            if (window == null) type.GetMethod("CloseHudWindow", Private).Invoke(app, null);
            else if (windowKey == "world") window.Show(page);
            else type.GetMethod("OpenHudWindow", Private).Invoke(app, new object[] { windowKey, window, page });
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
