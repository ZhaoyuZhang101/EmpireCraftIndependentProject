#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        internal void ShowDistrictPage(TownSite seat)
        {
            ShowParchmentTheme(ParchmentTheme.NaturalProvinces);
            PickParchment(seat.Tile,World.Water[seat.Tile],new Vector2(800,450),seat.Location);
            SyncParchmentVisibility();
        }
        internal bool DistrictPageReady => parchmentVisible && provinceSurface?.Colors &&
            themeLegend?.Q<VisualElement>("ecSyncProvinceNames")?.worldBound.width>0;
        internal string DistrictControlState =>
            $"visible={parchmentVisible} layer={map.Layer} theme={parchmentTheme} texture={provinceSurface?.Colors!=null} " +
            $"button={themeLegend?.Q<VisualElement>("ecSyncProvinceNames")?.worldBound} selected={districtSelection?.Id} " +
            $"tile={parchmentTile} id={districtPickedId} ppt={navigation.PixelsPerTile:f2} flat={navigation.IsFlat} " +
            $"detail={map.InSettlementDetail} labels={aw3MapLabelsEnabled} screenshot={screenshotMode}";
        internal bool DistrictCardVisible => parchmentNote.worldBound.height>0 &&
            parchmentNote.resolvedStyle.display!=DisplayStyle.None && parchmentNote.worldBound.yMax<=parchmentCard.worldBound.yMax+1 &&
            parchmentNote.text.Contains("直属");
        internal string DistrictLegend => parchmentName.text+" / "+parchmentNote.text;
        internal int DistrictInk(int id) => provinceSurface.Ink(id);
        internal int MarkedSeats => districtMarks?.Count??0;
        internal int PickedSeat => districtMarks?.Selected??int.MinValue;
        internal void SwitchDistrictNames() => ChangeTitleMode();
        internal void EditDistrict(int id,string title) => ApplyProvinceRename(id,title,string.IsNullOrEmpty(title));
        internal void VerifyDistrictInks(EmpireWorld w,Action<bool,string> check)
        {
            var colors=provinceSurface.Colors.GetPixelData<Color>(0);
            var slots=provinceSurface.Districts.GetPixelData<Color32>(0);
            foreach(var city in w.Cities.Where(c=>c.Alive))
            {
                foreach(int tile in city.Tiles)
                {
                    var pix=slots[tile];
                    int raw=pix.r|(pix.g<<8)|(pix.b<<16)|(pix.a<<24);
                    int pid=w.Map.NaturalProvinces.ProvinceAt(tile);
                    int ink=provinceSurface.Ink(pid);
                    check(ink>0 && raw>0 && provinceSurface.ProvinceIdOfSlot(raw)==pid,"geographical picking was overwritten");
                    check(colors[raw].a==ink && colors[raw]==colors[ink],"the GPU border category differs from the highlighted district");
                    check((!w.SyncProvinceNames && raw==ink) || (w.SyncProvinceNames && ink==
                        provinceSurface.Ink(w.Map.NaturalProvinces.ProvinceAt(city.Tile))),"wrong grouping");
                }
            }
            check(!provinceSurface.Publish(w),"the idle atlas republished its palette");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckDistrictAtlas()
        {
            app.SetFieldSaveTestPause(true);
            var w=site.City.World;
            var owner=w.Cities.Where(c=>c.Alive).OrderByDescending(c=>ProvinceSettlementSystem.SlotsUsed(c))
                .ThenByDescending(CityExpansionPatch.ProvinceCount).First();
            site=demo.FindSiteForCity(owner.Id);
            var ids=ProvinceSettlementSystem.OwnedNaturalProvinces(w,owner);
            Check(site!=null && ids.Count>=2,"need a real multi-province seat");
            var panel=app.GetComponentInChildren<UIDocument>().panelSettings;
            var previous=panel.targetTexture;
            bool clear=panel.clearColor;var colour=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            const string pref="orbis.atlas.syncWorldTitles";
            bool hadPref=PlayerPrefs.HasKey(pref);
            int before=PlayerPrefs.GetInt(pref,1);
            void Save(string name)=>FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
            try
            {
                panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                await CentreOn(site.Location,46f);
                app.ShowDistrictPage(site);
                await Frames(30);
                Report("District control " + app.DistrictControlState);
                if (!app.DistrictPageReady) Save("district-diagnostic");
                await Wait(()=>app.DistrictPageReady,"district card and switch",12);
                if (!w.SyncProvinceNames)app.SwitchDistrictNames();
                await Frames(40);
                app.VerifyDistrictInks(w,Check);
                Report($"DISTRICT {ProvinceSettlementSystem.DistrictSummary(owner)} visible={app.DistrictLegend} provinces={ids.Count} cities={w.Cities.Count} villages={RuralSettlementSystem.Save().Count} tiles={w.Cities.Sum(c=>c.Tiles.Count)}");
                Save("districts");
                Report($"SEATS visible={app.MarkedSeats} selected={app.PickedSeat}");
                Check(app.PickedSeat==site.Key && app.MarkedSeats==1+ProvinceSettlementSystem.SlotsUsed(owner)-
                    ProvinceSettlementSystem.ReservedSlots(owner),"selected administrative seats do not match the real market district");
                Check(app.DistrictCardVisible,"district quota hidden under the tile card");
                var original=owner.Name;
                app.SwitchDistrictNames();
                await Frames(30);
                Check(!w.SyncProvinceNames && ids.Select(app.DistrictInk).Distinct().Count()==ids.Count,"independent province inks");
                app.VerifyDistrictInks(w,Check);
                Save("provinces");
                var village=demo.ChartSites.First(s=>s.City==owner && s.Village && s.Rural?.fort!=true);
                app.ShowDistrictPage(village);
                await Frames(15);
                string geographic=ParchmentProvinceLabels.ProvinceName(w,w.Map.NaturalProvinces.ProvinceAt(village.Tile));
                Report("Natural district card "+app.DistrictLegend);
                Check(!string.IsNullOrEmpty(geographic) && app.DistrictLegend.StartsWith(geographic,StringComparison.Ordinal) &&
                    app.DistrictLegend.Contains(RuralSettlementSystem.Label(village.Rural)),"independent province title hidden by settlement");
                Save("county-natural");
                app.SwitchDistrictNames();
                app.ShowDistrictPage(village);
                await Frames(25);
                Save("county");
                Check(app.PickedSeat==village.Key && app.MarkedSeats>=2,"selected village lost its capital on the atlas");
                Report("County card "+app.DistrictLegend);
                Check(app.DistrictCardVisible && app.DistrictLegend.Contains(RuralSettlementSystem.Label(village.Rural)),
                    "missing settlement, stage or capital");
                int child=w.Map.NaturalProvinces.ProvinceAt(village.Tile);
                app.ShowDistrictPage(site);
                await Frames(12);
                app.EditDistrict(child,"清河");
                await Frames(36);
                Check(owner.Name=="清河" && ids.All(id=>ParchmentProvinceLabels.ProvinceName(w,id)==owner.Name),
                    "editing a dependent parcel failed to rename its capital");
                app.VerifyDistrictInks(w,Check);
                Save("renamed");
                app.EditDistrict(child,"");
                await Frames(20);
                Check(owner.Name==original,"district reset lost the original title");
                Report($"Independent {ids.Count} slots / synced {ids.Select(app.DistrictInk).Distinct().Count()} / reset {original}");
            }
            finally
            {
                if(hadPref)PlayerPrefs.SetInt(pref,before);else PlayerPrefs.DeleteKey(pref);
                PlayerPrefs.Save();
                panel.targetTexture=previous;panel.clearColor=clear;panel.colorClearValue=colour;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }
    }
}
#endif
