using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Connects Age of Empires-inspired wildlife hunting &amp; tree lumbering to the HUD, map clicks,
    /// tile inspector card, and autonomous monthly city gathering.
    /// </summary>
    public sealed partial class FlatWorldApp
    {
        public const string HuntToolName = "打猎采集";
        public const string LumberToolName = "采伐林木";
        public const int HuntToolIndex = 9;
        public const int LumberToolIndex = 10;
        const int PlayerChopAmount = 80;

        VisualElement hudInfoHuntBtn, hudInfoChopBtn;

        void ResolveHarvestOwner(int tile, out Realm realm, out City city, out int realmId, out int cityId, out string ownerLabel)
        {
            realm = null; city = null; realmId = -1; cityId = -1; ownerLabel = "营地储备";
            var core = CoreHere();
            if (core != null && tile >= 0 && tile < core.TileCity.Length)
            {
                city = core.CityAt(tile);
                if ((city == null || !city.Alive) && activeRealm != null && activeRealm.Alive && activeRealm.Capital != null)
                {
                    // Like Age of Empires hunters/lumberjacks trekking from the nearest frontier town:
                    // credit nearby unclaimed hunting/logging grounds (within 6 tiles) to the closest city!
                    City nearest = null;
                    float bestDist = 6.5f;
                    foreach (var c in core.Cities)
                    {
                        if (!c.Alive) continue;
                        float d = core.Distance(c.Tile, tile);
                        if (d < bestDist) { bestDist = d; nearest = c; }
                    }
                    city = nearest;
                }
                if (city != null && city.Alive)
                {
                    cityId = city.Id;
                    realm = city.Realm;
                    if (realm != null && realm.Alive)
                    {
                        realmId = realm.Id;
                        ownerLabel = realm.Name + " · " + city.Name;
                    }
                    else ownerLabel = city.Name;
                }
                return;
            }
            if (World != null && tile >= 0 && tile < World.Count)
            {
                int owner = World.Owner[tile];
                if (owner >= 0 && owner < World.Nations.Count)
                {
                    realmId = owner;
                    ownerLabel = World.Nations[owner].Name;
                }
            }
        }

        void CreditHarvestToSimulation(Realm realm, City city, int realmId, int meat, int wood)
        {
            if (CoreHere() != null)
            {
                if (city != null && city.Alive && meat > 0)
                {
                    // Wild game meat directly nourishes early/growing settlements (Age of Empires hunt boom).
                    city.Population += meat * 0.08;
                }
                if (realm != null && realm.Alive && (meat > 0 || wood > 0))
                {
                    // Surplus timber & game furs/venison contribute modest material value to the realm's coffers.
                    var acc = realm.World.Ledger.Realm(realm.Id);
                    acc.Treasury += Math.Max(1, wood / 40 + meat / 70);
                }
            }
            else if (World != null && realmId >= 0 && realmId < World.Nations.Count && meat > 0)
            {
                World.Nations[realmId].Food = Math.Min(1000000, World.Nations[realmId].Food + meat * 0.5);
            }
        }

        public bool TryHuntAtLocation(PlanetLocation location, int fallbackTile)
        {
            if (World == null || Busy) return false;
            double mapX = PlanetCoordinateSystem.MapU(location) * World.Width;
            double mapY = PlanetCoordinateSystem.MapV(location) * World.Height;
            var target = FlatHarvestResources.FindNearestHuntable(World, mapX, mapY, 1.85, out _);
            if (target == null && fallbackTile >= 0)
                target = FlatHarvestResources.FindNearestHuntable(World, fallbackTile % World.Width + 0.5, fallbackTile / World.Width + 0.5, 2.25, out _);

            if (target == null)
            {
                SetStatus("附近没有可狩猎的野鹿、野兔或野禽；请放大地表寻找林草间的猎物。");
                return false;
            }

            return TryHuntTarget(target, fallbackTile);
        }

        void HuntOrGather(Vector2 screen, PlanetLocation location, int tile)
        {
            bool preyHit = wildlife.TryPickPrey(screen, out var prey, out float preyDistance);
            if (trees != null && trees.TryPick(screen, out var tree, out float treeDistance)
                && (!preyHit || treeDistance < preyDistance))
                HarvestPickedTree(tree, true);
            else if (preyHit) TryHuntTarget(prey, tile);
            else if (trees==null || !trees.CanPickIndividuals)
                TryHuntAtLocation(location, tile);
            else SetStatus("点击可见的野鹿、兔、野禽或挂果的树。");
        }

        bool TryHuntTarget(WildlifeActor target, int fallbackTile)
        {
            int actorTile = FlatWildlifeSimulation.Tile(World, target);
            var species = target.Species;
            int actorId = target.Id;
            ResolveHarvestOwner(actorTile >= 0 ? actorTile : fallbackTile, out var realm, out var city, out int realmId, out int cityId, out string ownerLabel);
            if (!FlatHarvestResources.HuntActor(World, target, realmId, cityId, out int meat, out int pelts))
                return false;

            CreditHarvestToSimulation(realm, city, realmId, meat, 0);
            hudInfoSource = null;
            UpdateHUD();
            TickEmpireHud();
            string peltNote = pelts > 0 ? $"、{pelts} 张兽皮" : "";
            SetStatus($"猎获{FlatHarvestResources.SpeciesLabel(species)} #{actorId}：收获 +{meat} 肉食{peltNote}（归入 {ownerLabel}）。");
            return true;
        }

        public bool TryHuntAtTile(int tile)
        {
            if (World == null || tile < 0 || tile >= World.Count) return false;
            var loc = PlanetCoordinateSystem.FromMapUV((tile % World.Width + 0.5) / World.Width, (tile / World.Width + 0.5) / World.Height);
            return TryHuntAtLocation(loc, tile);
        }

        void HarvestPickedTree(FlatTreeInstance tree, bool fruit)
        {
            int amount;
            bool taken = fruit ? FlatPhysicalTrees.TryGatherFruit(World, tree.Tile, tree.Slot, out amount)
                : FlatPhysicalTrees.TryCut(World, tree.Tile, tree.Slot, out amount);
            if (!taken) { SetStatus(fruit ? "这棵树目前没有成熟的果实。" : "这棵树已经被采伐。"); return; }
            ResolveHarvestOwner(tree.Tile, out var realm, out var city, out int realmId, out int cityId, out var owner);
            var cargo = fruit ? new TownCargo { Fruit = amount } : new TownCargo { Wood = amount };
            FlatHarvestResources.StoreCargo(World, realmId, cityId, cargo);
            if (!fruit) CreditHarvestToSimulation(realm, city, realmId, 0, amount);
            map.Flush(); navigation.SyncMaterials(); hudInfoSource = null;
            UpdateHUD(); TickEmpireHud();
            SetStatus($"{(fruit ? "果实" : "木材")} +{amount}，已送到{owner}。");
        }

        public bool TryChopWoodAtTile(int tile, int requestedAmount = PlayerChopAmount)
        {
            if (World?.Facts == null || Busy || tile < 0 || tile >= World.Count) return false;
            ResolveHarvestOwner(tile, out var realm, out var city, out int realmId, out int cityId, out string ownerLabel);
            int harvested = FlatHarvestResources.HarvestWood(World, tile, requestedAmount, realmId, cityId, out int remaining, out int maxWood);
            if (harvested <= 0)
            {
                SetStatus(maxWood > 0
                    ? "该地块林木已被采伐殆尽，需待春夏雨季幼林自然恢复。"
                    : "该地块无成片林木可供采伐；请点击森林或疏林地块。");
                return false;
            }

            CreditHarvestToSimulation(realm, city, realmId, 0, harvested);
            map?.Flush();
            navigation?.SyncMaterials();
            hudInfoSource = null;
            UpdateHUD();
            TickEmpireHud();
            string treeName = FlatPalette.TreeNames[(int)World.Facts.Trees[tile]];
            SetStatus(remaining > 0
                ? $"采伐{treeName}：收获 +{harvested} 木材（剩余 {remaining}/{maxWood} 木材，归入 {ownerLabel}）。"
                : $"已将该处{treeName}全部采伐完毕：收获 +{harvested} 木材（林地已开辟为空地，归入 {ownerLabel}）。");
            return true;
        }

        // Autonomous monthly city lumberjacks & hunters (Age of Empires villager economy at realm scale).
        void StepCoreHarvestIfNeeded()
        {
            var w = CoreHere();
            if (w == null || World?.Facts == null) return;
            var state = FlatHarvestResources.Of(World);
            if (state.LastSettledCoreMonth == w.Month) return;
            if (state.LastSettledCoreMonth < 0)
            {
                state.LastSettledCoreMonth = w.Month;
                return;
            }
            state.LastSettledCoreMonth = w.Month;

            FlatHarvestResources.StepMonthlyEcology(World, w.Month, t => w.TileCity[t] >= 0 && w.Cities[w.TileCity[t]].Population > 2500);

            int cityCount = w.Cities.Count;
            if (cityCount == 0) return;
            // Stagger autonomous wildlife hunts across cities while every city gathers modest sustainable timber.
            for (int cid = 0; cid < cityCount; cid++)
            {
                var city = w.Cities[cid];
                if (!city.Alive || city.Tiles.Count == 0 || townDemo && townDemo.WorksFor(cid)) continue;
                int realmId = city.Realm != null && city.Realm.Alive ? city.Realm.Id : -1;

                // 1) Lumberjacks harvest 4..18 wood/month from the richest wooded tile in city territory.
                int bestWoodTile = -1;
                ushort bestStanding = 0;
                for (int k = 0; k < city.Tiles.Count; k++)
                {
                    int t = city.Tiles[k];
                    ushort sw = state.StandingWood[t];
                    if (sw > bestStanding) { bestStanding = sw; bestWoodTile = t; }
                }
                if (bestWoodTile >= 0 && bestStanding > 20)
                {
                    int demand = Math.Clamp((int)(city.Population / 450.0) + 3, 3, 16);
                    // Leave a 15% seed stand in autonomous logging unless population pressure is very high.
                    int floor = city.Population > 8000 ? 0 : state.MaxWood[bestWoodTile] * 15 / 100;
                    int allowed = Math.Max(0, bestStanding - floor);
                    if (allowed > 0)
                        FlatHarvestResources.HarvestWood(World, bestWoodTile, Math.Min(demand, allowed), realmId, cid, out _, out _);
                }

                // 2) Hunters occasionally bag wild Deer/Rabbit roaming inside or bordering city territory.
                if (((cid + w.Month) % 6) == 0 && World.Wildlife != null && World.Wildlife.Count > 12)
                {
                    var game = FlatHarvestResources.FindNearestHuntable(World, city.Tile % World.Width + 0.5, city.Tile / World.Width + 0.5, 2.2, out _);
                    if (game != null)
                        FlatHarvestResources.HuntActor(World, game, realmId, cid, out _, out _);
                }
            }
        }

        string FormatTileHarvestHud(int tile)
        {
            if (World?.Facts == null || tile < 0 || tile >= World.Count) return string.Empty;
            var state = FlatHarvestResources.Of(World);
            int maxW = state.MaxWood[tile], curW = state.StandingWood[tile];
            int gameCount = FlatHarvestResources.CountHuntableNearTile(World, tile, 1, out int totalMeat, out int deer, out int small);
            if (maxW <= 0 && gameCount <= 0) return string.Empty;

            string text = "";
            if (maxW > 0)
            {
                string treeName = FlatPalette.TreeNames[(int)World.Facts.Trees[tile]];
                text += curW > 0
                    ? $"\n林木资源：{curW} / {maxW} 木材（{treeName}）"
                    : $"\n林木资源：0 / {maxW} 木材（已采伐空地 · 待幼林恢复）";
            }
            if (gameCount > 0)
            {
                string detail = deer > 0 && small > 0 ? $"鹿×{deer} 兔禽×{small}" : deer > 0 ? $"野鹿×{deer}" : $"兔禽×{small}";
                text += $"\n猎物资源：{detail}（可猎获 {totalMeat} 肉食）";
            }
            return text;
        }
    }
}
