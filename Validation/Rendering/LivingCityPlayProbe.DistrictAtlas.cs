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
        internal string WriteDistrictSlot() => WriteSlot("升府",false);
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
        internal int SelectedAdministration => districtSelection?.Id??-1;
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
        // Advance the real driver, including the royal-house and village
        // passes. No direct changes to dates of founding, levels, population
        // or ownership. Keep the same selected province through the transfer.
        static async Task CheckDistrictCampaign()
        {
            app.SetFieldSaveTestPause(true);
            var w=site.City.World;
            int opening=w.Cities.Count;
            double origin=app.CalendarDay-w.Month*EmpireRunner.DaysPerMonth;
            string root=Path.Combine(Folder,"district-slots");
            var originalDirectory=FlatWorldApp.ProbeSaveDirectory;
            FlatWorldApp.ProbeSaveDirectory=root;
            EmpireWorld Load(string mask)
            {
                string dir=Directory.GetDirectories(root,mask).Single();
                var restored=FlatSave.Read(Path.Combine(dir,"world.orbis"));
                var session=EmpireSave.Decode(File.ReadAllBytes(Path.Combine(dir,"core.ecs")),restored);
                Check(restored.Cyclones!=null && restored.Cyclones.StepIndex==FlatCycloneWeather.StepAt(restored.Day),
                    "saved cyclone clock disagrees with the map");
                Report($"READ {mask} month={session.Month} day={restored.Day:F2} cities={session.Cities.Count}");
                Check(Math.Abs((restored.Day-origin)-session.Month*EmpireRunner.DaysPerMonth)<.1,
                    "saved map day and political month disagree");
                return session;
            }
            async Task Advance(int month)
            {
                while(w.Month<month)
                {
                    int end=Math.Min(w.Month+12,month);
                    // Advance the real world clock and weather before the core catches
                    // up. The tenth-year autosave validates both on the same tick.
                    for(int m=w.Month;m<end;m++)app.Simulation.Step((float)EmpireRunner.DaysPerMonth);
                    await Wait(()=>w.Month>=end && !EmpireSimulation.InMonth(w),"capital campaign "+end,360);
                    Check(w.Month==end,"calendar overshot the transfer");
                    Check(w.Cities.Where(c=>c.Alive).All(c=>ProvinceSettlementSystem.SlotsUsed(c)<=5),
                        "a campaign opening passed the five-seat limit");
                    Report($"CAMPAIGN month={end} cities={w.Cities.Count} parties={w.Pioneers.Count} faults={PortedSystems.TotalFaults}");
                }
            }
            CityUpgradeDrawing Survey(TownSite place,TownSettlement town)
            {
                var census=CityViewBuilder.Census(place);
                var history=CityViewBuilder.History(place,census.Era);
                var sizes=CityViewStage.MeasureModels(place.ArchitectureFamily??place.Family);
                var plots=CityFacilitySnapshot.Capture(place,town,false);
                var drawing=CityUpgradeDrawing.Capture(place,town,demo.ChartSites,null,history,sizes,plots,0,false);
                Check(drawing!=null,"no survey for the district seat");
                return drawing;
            }
            var panel=app.GetComponentInChildren<UIDocument>().panelSettings;
            var previous=panel.targetTexture;
            bool clear=panel.clearColor;var colour=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            void Save(string name)=>FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
            try
            {
                panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                await Advance(168);
                await Frames(25);
                var source=demo.ChartSites.Where(s=>s.Village && s.Rural!=null && !s.Rural.fort &&
                    ProvinceSettlementSystem.StageOf(s.Rural)==SubordinateSettlementStage.LargeCity &&
                    ProvinceSettlementSystem.CanElevate(s.City,s.Rural))
                    .OrderBy(s=>s.City.Id).ThenBy(s=>s.Tile).FirstOrDefault();
                Check(source!=null,"no prefecture ready for a live promotion");
                var parent=source.City;var realm=parent.Realm;int tile=source.Tile;
                int district=w.Map.NaturalProvinces.ProvinceAt(tile);
                string rootName=source.Rural.named_by_hand ? source.Rural.name : source.Rural.name_stem;
                int used=ProvinceSettlementSystem.SlotsUsed(parent);
                await CentreOn(source.Location,42);
                app.ShowDistrictPage(source);
                await Wait(()=>app.DistrictPageReady && app.PickedSeat==source.Key,"before promotion",30);
                await Frames(12);
                Report($"BEFORE province={district} parent={parent.Id} realm={realm.Id} status={app.DistrictLegend}");
                Save("before-promotion");
                var former=demo.DevelopmentAt(source.Key);
                var old=Survey(source,former);
                int phase=former.UpgradeSchedule.Phase;
                var before=await Task.Run(()=>old.Paint(phase));
                if(before.Error!=null)throw before.Error;
                var deeds=before.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>
                    b.Kind==CityBuildingKind.Longhouse || b.Facility is {Construction:0} &&
                    b.Kind is CityBuildingKind.FarmGranary or CityBuildingKind.TradeMarket).ToArray();
                Check(deeds.Any(b=>b.Kind==CityBuildingKind.FarmGranary) &&
                    deeds.Any(b=>b.Kind==CityBuildingKind.TradeMarket),"campaign needs an established market and granary");
                await Advance(169);
                await Frames(65);
                var child=w.CityAt(tile);
                Report($"AFTER province={district} child={child?.Id} realm={child?.Realm?.Id} selected={app.SelectedAdministration} visible={app.DistrictLegend}");
                Save("after-promotion");
                Check(child!=null && child!=parent && child.Realm==realm && child.IsMotherCountrySettlement &&
                    ProvinceSettlementSystem.ProtectionMonths(child)==120 && ProvinceSettlementSystem.SlotsUsed(parent)==used-1 &&
                    ProvinceSettlementSystem.SlotsUsed(child)==0 && w.Map.NaturalProvinces.TilesOf(district).All(t=>w.CityAt(t)==child),
                    "the real promotion lost its province, realm or available slot");
                Check(!string.IsNullOrWhiteSpace(rootName) && child.Name.StartsWith(rootName,StringComparison.OrdinalIgnoreCase),
                    "culture initialization replaced the promoted town's name");
                Check(demo.FindSiteForRural(source.Rural.id)==null && demo.FindSiteForCity(child.Id)?.Tile==tile,
                    "a live promotion left a ghost settlement or moved the city");
                Check(app.SelectedAdministration==child.Id && app.PickedSeat==child.Id && app.DistrictLegend.Contains(child.Name),
                    "the selected province did not switch to its new capital");
                var automatic=Load("auto_*");
                Check(automatic.Month<169 && automatic.CityAt(tile)?.Id==parent.Id,"autosave did not retain the original jurisdiction");
                var error=app.WriteDistrictSlot();
                Check(error==null,"district slot write: "+error);
                var promoted=Load("save_*");
                Check(promoted.Month==169 && promoted.CityAt(tile)?.Id==child.Id &&
                    promoted.CityAt(tile).Realm.Id==realm.Id && promoted.CityAt(tile).Name==child.Name && ReferenceEquals(EmpireWorld.Current,w),
                    "saved jurisdiction did not follow the promotion");
                var place=demo.FindSiteForCity(child.Id);
                var seat=demo.DevelopmentAt(child.Id);
                Check(place.PromotedSeat && place.Scale==source.Scale &&
                    place.Location.Longitude==source.Location.Longitude && place.Location.Latitude==source.Location.Latitude,
                    "promotion changed the geographic origin");
                var copy=new TownSettlement(place.Name,Vector2.zero,false,false,place.Key,false);
                copy.BindWorksite(w.Map,place,realm.Id,child.Id);
                copy.RestoreWork(promoted.Map.TownWork[child.Id]);
                Check(copy.UpgradeSchedule!=null && copy.UpgradeSchedule.Built.SamePlan(seat.UpgradeSchedule.Built) &&
                    copy.UpgradeSchedule.Target.SamePlan(seat.UpgradeSchedule.Target) &&
                    copy.UpgradeSchedule.Work==seat.UpgradeSchedule.Work && copy.Completed==seat.Completed,
                    "reopened capital has different work in progress");
                copy.RegisterSurvey();
                var drawing=Survey(place,copy);
                int comparisons=0;
                for(int shift=0;shift<=CityUpgradeSchedule.Steps;shift++)
                {
                    var chart=await Task.Run(()=>drawing.Paint(shift));
                    if(chart.Error!=null)throw chart.Error;
                    var roofs=chart.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                    foreach(var deed in deeds)
                    {
                        var roof=roofs.SingleOrDefault(b=>b.Kind==deed.Kind);
                        Check(roof!=null && roof.Centre.Equals(deed.Centre) && roof.Axis.Equals(deed.Axis) &&
                            roof.Footprint.SequenceEqual(deed.Footprint) && roof.UpgradeJob==0 && !roof.Demolishing &&
                            !CityLayout.OnRoad(chart.City.Graph,roof.Footprint) && !CityLayout.OnWall(chart.City,roof.Footprint),
                            $"lost the original {deed.Kind} at {deed.Centre} on shift {shift}");
                        comparisons++;
                    }
                }
                Report($"SUCCESSION {source.Key}->{child.Id} deeds={deeds.Length} comparisons={comparisons} "+
                    $"old={before.City.Site.Seed} next={drawing.Next.Seed} first={seat.Current?.Kind}");
                await Advance(180);
                Check(PortedSystems.TotalFaults==0 && w.Cities.Count>opening,"incomplete campaign");
            }
            finally
            {
                FlatWorldApp.ProbeSaveDirectory=originalDirectory;
                panel.targetTexture=previous;panel.clearColor=clear;panel.colorClearValue=colour;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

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
