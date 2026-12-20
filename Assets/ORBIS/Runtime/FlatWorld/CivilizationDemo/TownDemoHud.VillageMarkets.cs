using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        // All open rows use this same, short-lived index of *active* trips.
        // The two cargo legs have different payloads and opposite directions.
        readonly Dictionary<int,(int Teams,long In,long Out,long Moving)> villageTrips = new();
        readonly List<VillageRow> villageRows = new();
        readonly List<TownSite> villagePins = new();
        readonly VillageText hoverVillage = new();
        VillageRow villageOverview;
        VisualElement villageOverviewSection;
        Label villageEmpty, villageTip, villageCounts;
        int hoveredVillage = -1, villageTab = -1, villageRevision;
        TownSite villageWindow;
        double nextVillageRefresh, nextVillageTip;

        TownSite statsSite;
        int statsRevision, statsTerritory, statsCount, statsDepartures;
        double nextStats;

        void VillageStats(TownSite site, out int count, out int departures)
        {
            var world=site.City?.World;
            double now=Time.realtimeSinceStartupAsDouble;
            if (statsSite!=site || statsRevision!=RuralSettlementSystem.Revision ||
                statsTerritory!=(world?.TerritoryRevision ?? -1) || now>=nextStats)
            {
                statsSite=site;
                statsRevision=RuralSettlementSystem.Revision;
                statsTerritory=world?.TerritoryRevision ?? -1;
                statsCount=statsDepartures=0;
                nextStats=now+.4;
                if (site.Village)
                {
                    wbStatSuburbKey.text="主业";
                    wbStatMigrationKey.text="迁入落户";
                    string role=ProvincialEconomy.Describe(world,site.Rural).Label;
                    wbStatSuburbs.text=string.IsNullOrEmpty(role) ? "—" : role;
                    wbStatOutMig.text=OverlandEconomyDirector.GetSuburbanMigrantsOf(world,site.Rural?.id ?? 0).ToString("N0");
                }
                else
                {
                    if (site.City!=null && ReferenceEquals(world,EmpireWorld.Current))
                    {
                        foreach (var rural in RuralSettlementSystem.InCityShared(site.City))
                            if (rural!=null && !rural.fort && !rural.cleared && rural.ruined_at<0) statsCount++;
                        statsDepartures=OverlandEconomyDirector.GetCitySuburbanOutMigrants(world,site.City.Id);
                    }
                    wbStatSuburbKey.text="下辖村镇";
                    wbStatMigrationKey.text="郊区外迁";
                    wbStatSuburbs.text=world?.Map?.NaturalProvinces!=null
                        ? $"{ProvinceSettlementSystem.SlotsUsed(site.City)}/{ProvinceSettlementSystem.DependencyLimit}"
                        : statsCount.ToString("N0");
                    wbStatOutMig.text=statsDepartures.ToString("N0");
                }
            }
            count=statsCount;
            departures=statsDepartures;
        }

        void IndexVillageTrips(EmpireWorld world)
        {
            villageTrips.Clear();
            foreach (var trip in world.OverlandDispatches)
            {
                if (trip == null || trip.IsFinished) continue;
                int from = trip.Returning ? trip.ToSiteKey : trip.FromSiteKey;
                int to = trip.Returning ? trip.FromSiteKey : trip.ToSiteKey;
                if (from >= 0 && to >= 0) continue;
                if (from < 0) Add(-from,false);
                if (to < 0 && to != from) Add(-to,true);

                void Add(int id, bool inbound)
                {
                    villageTrips.TryGetValue(id,out var volume);
                    if (trip.IsFreight)
                    {
                        volume.Teams++;
                        if (inbound) volume.In += trip.Payload.TotalUnits;
                        else volume.Out += trip.Payload.TotalUnits;
                    }
                    else if (inbound) volume.Moving += Math.Max(0,trip.MigrantsCount);
                    villageTrips[id] = volume;
                }
            }
        }

        sealed class VillageText
        {
            public string Title, Goods, People, Flow;
            public bool Busy;
            RuralSettlement current;
            (int Province,int Territory,int Renamed,int Chart,string Name,string Owner,string Stage) identity;
            (CountryTrade Role,bool Market,bool Transit) trade;
            (int Residents,int Arrivals,string Occupant,int Month,int Notices) people;
            (int Teams,long In,long Out,long Moving) traffic;

            public bool Read(TownDemoHud hud, City owner, RuralSettlement rural)
            {
                var world = owner.World;
                var profile = ProvincialEconomy.Describe(world,rural);
                bool changed = current != rural;
                current = rural;
                bool refresh = changed;
                var stage = ProvinceSettlementSystem.StageName(rural);
                var title = (profile.Province,world.TerritoryRevision,world.ProvinceNameRevision,
                    world.Map.NaturalProvinces?.Revision ?? 0,rural.name,owner.Name,stage);
                if (changed || !identity.Equals(title))
                {
                    identity = title;
                    // Use the same localized, player-renamable map label. No
                    // invented topographic name for a legacy, uncharted seat.
                    string region = profile.Province > 0 ? ParchmentProvinceLabels.ProvinceName(world,profile.Province) : "";
                    if (string.IsNullOrWhiteSpace(region) || region.StartsWith("省 #",StringComparison.Ordinal)) region = "";
                    string name = hud.wbOwner.FindSiteForRural(rural.id)?.Name ?? rural.name;
                    Title = (string.IsNullOrWhiteSpace(name) ? stage : $"{name} · {stage}") +
                        (region.Length == 0 ? "" : "　" + region);
                    refresh = true;
                }
                var service = (profile.Primary,profile.Market,profile.Transit);
                if (changed || !trade.Equals(service))
                {
                    trade = service;
                    Goods = profile.Primary == CountryTrade.None ? "尚无主业" :
                        $"{profile.Label}　{profile.SupplyLabel}";
                    if (profile.Market) Goods += "　· 集市";
                    if (profile.Transit) Goods += "　· 道路中转";
                    refresh = true;
                }
                string occupant = null;
                if (owner.HasOccupiedZones())
                {
                    var zone = world.CellAt(rural.x,rural.y)?.Zone;
                    if (zone != null) occupant = owner.GetTileZoneOccupier(zone)?.Name;
                }
                var residents = (OverlandEconomyDirector.GetSuburbanPopulation(world,rural,owner),
                    OverlandEconomyDirector.GetSuburbanMigrantsOf(world,rural.id),occupant,world.Month,RuralSettlementSystem.Revision);
                if (changed || !people.Equals(residents))
                {
                    people = residents;
                    People = $"常住 {people.Residents:N0} 人　迁入落户 {people.Arrivals:N0} 人";
                    if (!string.IsNullOrEmpty(occupant)) People += "　占领方 " + occupant;
                    else if (world.Map.NaturalProvinces!=null) People += "　· " + ProvinceSettlementSystem.DistrictProgress(owner,rural);
                    refresh = true;
                }
                hud.villageTrips.TryGetValue(rural.id,out var volume);
                if (changed || !traffic.Equals(volume))
                {
                    traffic = volume;
                    Busy = volume.Teams > 0 || volume.Moving > 0;
                    Flow = volume.Teams == 0 ? "暂无在途货物" :
                        $"在途 {volume.Teams} 队　运出 {volume.Out:N0}　运入 {volume.In:N0}";
                    if (volume.Moving > 0) Flow += $"　迁入途中 {volume.Moving:N0} 人";
                    refresh = true;
                }
                return refresh;
            }
        }

        sealed class VillageRow
        {
            internal readonly VisualElement Root;
            readonly VillageText text = new();
            readonly Label title, goods, people, flow;
            readonly Button inspect, focus;
            readonly TownDemoHud hud;
            readonly bool overview;
            bool local;
            City city;
            RuralSettlement village;

            internal VillageRow(TownDemoHud hud, VisualElement parent, bool overview = false)
            {
                this.hud = hud;
                this.overview = overview;
                Root = Box(parent,"wb-sub-row");
                var body = new VisualElement { pickingMode=PickingMode.Ignore };
                body.style.flexGrow = 1;
                body.style.flexShrink = 1;
                body.style.minWidth = 0;
                Root.Add(body);
                title = Text(body,"wb-sec-title");
                title.style.whiteSpace = WhiteSpace.Normal;
                goods = Text(body,"town-summary");
                goods.style.whiteSpace = WhiteSpace.Normal;
                people = Text(body,"town-secondary");
                flow = Text(body,"town-secondary");
                var buttons = new VisualElement { pickingMode=PickingMode.Ignore };
                buttons.style.flexShrink = 0;
                Root.Add(buttons);
                inspect = Action(buttons,"详情",Open);
                focus = Action(buttons,"聚焦",Locate);
            }

            TownSite CurrentSite() => hud.wbOwner.FindSiteForRural(village.id);
            void Open()
            {
                if (local) hud.wbOwner.OpenCityWindow(hud.wbOwner.FindSiteForCity(city.Id),3);
                else hud.wbOwner.OpenCityWindow(CurrentSite());
            }

            void Locate()
            {
                var target = CurrentSite();
                if (local) hud.wbOwner.OpenCityWindow(target,2);
                else hud.wbOwner.FocusSite(target);
            }

            internal void Bind(City owner, RuralSettlement rural, bool own)
            {
                var target = hud.wbOwner.FindSiteForRural(rural.id);
                if (village != rural || local != own || city != owner)
                {
                    city = owner; village = rural; local = own;
                    string suffix = overview ? "" : "_" + rural.id;
                    title.name = "townVillageName" + suffix;
                    goods.name = "townVillageInfo" + suffix;
                    flow.name = "townVillageFlow" + suffix;
                    inspect.name = (own ? "townVillageHome" : "townVillageInspect") + suffix;
                    inspect.text = own ? "首府" : "详情";
                    focus.text = own ? "货单" : "聚焦";
                }
                inspect.SetEnabled(own ? hud.wbOwner.FindSiteForCity(owner.Id) != null : target != null);
                focus.SetEnabled(target != null);
                Visible(Root,true);
                if (!text.Read(hud,owner,rural)) return;
                title.text = text.Title; goods.text = text.Goods; people.text = text.People; flow.text = text.Flow;
                flow.style.color = (Color)(text.Busy ? new Color32(155,222,182,255) : new Color32(180,188,168,255));
            }
        }

        void BuildVillageOverview(VisualElement page)
        {
            villageOverviewSection = MakeSection(page,"村镇生计与货运",out _);
            villageOverview = new VillageRow(this,villageOverviewSection,true);
            Visible(villageOverviewSection,false);
        }

        void RefreshVillageMarkets(TownSite site)
        {
            bool overview = site.Village && wbActiveTab==0;
            bool listing = wbActiveTab==3;
            bool live = site.City?.Alive==true && ReferenceEquals(site.City.World,EmpireWorld.Current);
            Visible(villageOverviewSection,overview && live && site.Rural!=null);
            if (!live || !overview && !listing) { villageWindow=null; return; }
            double now = Time.realtimeSinceStartupAsDouble;
            if (villageWindow==site && villageTab==wbActiveTab && villageRevision==RuralSettlementSystem.Revision &&
                nextVillageRefresh>now) return;
            villageWindow=site; villageTab=wbActiveTab; villageRevision=RuralSettlementSystem.Revision;
            nextVillageRefresh=now+.4;
            IndexVillageTrips(site.City.World);
            if (overview)
            {
                if (site.Rural!=null) villageOverview.Bind(site.City,site.Rural,true);
                return;
            }
            int used=0;
            void Include(RuralSettlement village)
            {
                if (village==null || village.fort || village.cleared || village.ruined_at>=0 ||
                    RuralSettlementSystem.CityOf(village)!=site.City) return;
                if (used==villageRows.Count) villageRows.Add(new VillageRow(this,wbSuburbsList));
                villageRows[used++].Bind(site.City,village,site.Village);
            }
            if (site.Village) Include(site.Rural);
            else foreach (var rural in RuralSettlementSystem.InCityShared(site.City)) Include(rural);
            for(int i=used;i<villageRows.Count;i++) Visible(villageRows[i].Root,false);
            Visible(villageEmpty,used==0);
            if (villageCounts.userData is not int last || last!=used)
            {
                villageCounts.userData=used;
                villageCounts.text=used>0 ? $"{used} 处" : "";
            }
        }

        // Pins are pooled. Resolve the current binding when the pointer
        // enters instead of keeping a callback to last frame's village.
        void BindVillagePin(Label pin, int index)
        {
            villagePins.Add(null);
            pin.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (villagePins[index]==null) return;
                hoveredVillage=index; nextVillageTip=0;
                RefreshVillageTip();
            });
            pin.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (hoveredVillage==index) HideVillageTip();
            });
        }

        void HideVillageTip()
        {
            hoveredVillage=-1;
            if (villageTip!=null) Visible(villageTip,false);
        }

        void RefreshVillageTip()
        {
            if (hoveredVillage<0) return;
            var site = hoveredVillage<cityCount ? villagePins[hoveredVillage] : null;
            if (site?.Rural==null || site.City?.Alive!=true || wbOwner.IsCityWindowOpen ||
                !ReferenceEquals(site.City.World,EmpireWorld.Current) || RuralSettlementSystem.ById(site.Rural.id)!=site.Rural)
            { HideVillageTip(); return; }
            if (villageTip==null)
            {
                villageTip=Text(Root,"town-work-tip");
                villageTip.name="townVillageTip";
                villageTip.style.maxWidth=304; villageTip.style.width=246;
            }
            double now=Time.realtimeSinceStartupAsDouble;
            if (now>=nextVillageTip)
            {
                nextVillageTip=now+.5;
                IndexVillageTrips(site.City.World);
                if (hoverVillage.Read(this,site.City,site.Rural))
                    villageTip.text=hoverVillage.Title+"\n"+hoverVillage.Goods+"\n"+hoverVillage.People+"\n"+hoverVillage.Flow;
                villageTip.BringToFront();
                Visible(villageTip,true);
            }
            var pin=cities[hoveredVillage];
            float px=pin.style.left.value.value,py=pin.style.top.value.value;
            float height=villageTip.layout.height;
            if (!FMath.Finite(height) || height<20) height=88;
            villageTip.style.left=Mathf.Clamp(px-123,6,Mathf.Max(6,Root.layout.width-252));
            villageTip.style.top=Mathf.Clamp(py-height-31>=6 ? py-height-31 : py+6,6,Mathf.Max(6,Root.layout.height-height-6));
        }
    }
}
