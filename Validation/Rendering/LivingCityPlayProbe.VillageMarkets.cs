// Run with -cityMode VillageMarkets in the disposable Play Mode project.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        internal (long bytes,double ms) VillageCacheProbe(TownSite source) => hud.VillageCacheProbe(source);
    }

    internal sealed partial class TownDemoHud
    {
        // Time the extra work of the village panel on an unchanged HUD tick.
        // The active-trip sample itself runs separately, at most 2.5 Hz.
        internal (long bytes,double ms) VillageCacheProbe(TownSite source)
        {
            nextStats = nextVillageRefresh = 0;
            void Update() { VillageStats(source,out _,out _); RefreshVillageMarkets(source); }
            for (int i=0;i<12;i++) Update();
            long tick=System.Diagnostics.Stopwatch.GetTimestamp();
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<1024;i++) Update();
            return (GC.GetAllocatedBytesForCurrentThread()-bytes,
                (System.Diagnostics.Stopwatch.GetTimestamp()-tick)*1000d/System.Diagnostics.Stopwatch.Frequency);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckVillageMarkets()
        {
            app.SetFieldSaveTestPause(true);
            TownDevelopmentRegression.CheckBackgroundFields();
            Report("VILLAGE STORES PASS local=24 parent=0 reload=24 nextHarvest=48");
            var world = demo.Empire;
            var village = RuralSettlementSystem.Save()
                .Select(r => demo.FindSiteForRural(r.id))
                .Where(v => v?.Village==true && v.Scale>0 && v.City?.Alive==true &&
                    demo.FindSiteForCity(v.City.Id)!=null && !world.OverlandDispatches.Any(d =>
                        !d.IsFinished && (d.FromSiteKey==v.Key || d.ToSiteKey==v.Key)))
                .OrderByDescending(v=>ProvincialEconomy.Describe(world,v.Rural).Primary==CountryTrade.Grain)
                .ThenBy(v=>v.Rural.id).FirstOrDefault();
            Check(village!=null,"No unreserved village in the active world");
            var home = demo.FindSiteForCity(village.City.Id);
            var role = ProvincialEconomy.Describe(world,village.Rural);
            var province = ParchmentProvinceLabels.ProvinceName(world,role.Province);
            var entry = village.Rural.id;
            var ui = app.GetComponentInChildren<UIDocument>();
            var root = ui.rootVisualElement;
            var panel = ui.panelSettings;
            var previous = panel.targetTexture;
            bool clear=panel.clearColor;
            Color clearValue=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            void Save(string name) => FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
            var local=demo.StockpileFor(village);
            var town=demo.StockpileFor(home);
            var old=(local.Grain,local.Meat,local.Fish,local.Fruit,local.Wood,town.Grain,town.Wood);
            OverlandDispatch trip=null;
            try
            {
                panel.targetTexture=target; panel.clearColor=true; panel.colorClearValue=Color.clear;
                await CentreOn(village.Location,73);
                await Frames(45);
                Label Pin() => root.Q<Label>("townCityPin_"+village.Key);
                await Wait(()=>Pin()!=null && Pin().resolvedStyle.display!=DisplayStyle.None,"rural nameplate",20);
                var pin=Pin();
                using(var enter=PointerEnterEvent.GetPooled()) { enter.target=pin; pin.SendEvent(enter); }
                await Frames(5);
                var tip=root.Q<Label>("townVillageTip");
                Check(tip!=null && tip.resolvedStyle.display!=DisplayStyle.None &&
                    tip.text.Contains(role.Label) && tip.text.Contains(role.SupplyLabel),"missing village pin details");
                Save("village-hover");
                using(var leave=PointerLeaveEvent.GetPooled()) { leave.target=pin; pin.SendEvent(leave); }
                await Frames(3);
                Check(tip.resolvedStyle.display==DisplayStyle.None,"village hover stuck");
                // Open a real freight order with controlled balances, settle it
                // using the normal director, and restore the temporary stocks.
                local.Grain=2; local.Meat=local.Fish=local.Fruit=0; local.Wood=40;
                town.Grain=40; town.Wood=3;
                trip=OverlandEconomyDirector.TryCreateDemandDispatch(world,village.Key,true,village.Name,
                    village.City.Id,village.Realm,village.Family,home.Key,false,home.Name,
                    home.City.Id,home.Realm,home.Family,24);
                Check(trip!=null && trip.Payload.Wood>0,"no real village supply booking");
                int outbound=trip.Payload.TotalUnits;
                demo.OpenCityWindow(home,3);
                await Wait(()=>root.Q<Label>("townVillageFlow_"+entry)?.text?.Contains("运出 "+outbound)==true,
                    "parent row outbound quantity",12);
                await Frames(12);
                var line=root.Q<Label>("townVillageInfo_"+entry);
                Check(line.text.Contains(role.Label) && line.text.Contains(role.SupplyLabel) &&
                    line.text.Contains("集市")==role.Market && line.text.Contains("中转")==role.Transit,
                    "village listing does not match the local economy");
                var title=root.Q<Label>("townVillageName_"+entry);
                if(!string.IsNullOrWhiteSpace(province) && !province.StartsWith("省 #"))
                    Check(title.text.Contains(province),"missing chart province name");
                var cold=demo.VillageCacheProbe(home);
                Report($"VILLAGE STABLE READS parent 1024 calls {cold.ms:F3} ms {cold.bytes} bytes");
                Check(cold.bytes==0,"parent market rows allocate every frame");
                Save("village-list");
                Press(root.Q<Button>("townVillageInspect_"+entry));
                await Wait(()=>demo.CityWindowSite?.Key==village.Key &&
                    root.Q<Label>("townVillageFlow")?.text?.Contains("运出 "+outbound)==true,"village card",12);
                await Frames(10);
                var flow=root.Q<Label>("townVillageFlow");
                Check(root.Q<Label>("townVillageInfo").text.Contains(role.SupplyLabel),"village goods are missing");
                var warm=demo.VillageCacheProbe(village);
                Report($"VILLAGE STABLE READS village 1024 calls {warm.ms:F3} ms {warm.bytes} bytes");
                Check(warm.bytes==0,"village overview allocates every frame");
                Save("village-outbound");
                void Step() => OverlandEconomyDirector.TickDispatch(world,trip,trip.TravelDurationSeconds,1);
                Step();
                int incoming=trip.Payload.TotalUnits;
                Check(trip.Returning && incoming>0 && town.Wood>3,"outbound cargo did not settle");
                await Wait(()=>flow.text.Contains("运入 "+incoming) && flow.text.Contains("运出 0"),"inbound accounting",12);
                await Frames(8);
                Save("village-return");
                Step();
                Check(trip.IsFinished && local.Grain==2+incoming,"return purchase not deposited");
                await Wait(()=>flow.text.Contains("暂无在途货物"),"completed order not retired",12);
                Check(root.Q<Label>("townVillageFlow")==flow,"a cargo update rebuilt the overview");
                Press(root.Q<Button>("townVillageHome"));
                await Wait(()=>demo.CityWindowSite?.Key==home.Key,"parent city action",12);
                Report($"VILLAGE MARKETS PASS id={entry} parent={home.Key} province={province} {role.Label} " +
                    $"market={role.Market} transit={role.Transit} outbound={outbound} returning={incoming} inFlight=0");
            }
            finally
            {
                demo.CloseCityWindow();
                if(trip!=null && !trip.IsFinished)OverlandEconomyDirector.AbortForSiegeBlockade(world,trip);
                (local.Grain,local.Meat,local.Fish,local.Fruit,local.Wood,town.Grain,town.Wood)=old;
                panel.targetTexture=previous; panel.clearColor=clear; panel.colorClearValue=clearValue;
                target.Release(); UnityEngine.Object.Destroy(target);
            }
        }
    }
}
#endif
