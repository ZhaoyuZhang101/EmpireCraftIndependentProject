using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed class CityFacilitySnapshot
    {
        public readonly CityFacility[] Plots;
        public readonly long Signature;
        public readonly CityConstructionBook Contracts;
        public readonly CityDistrictPlan Districts;
        public readonly CountryMarket Market;
        static readonly FreightService survey=new();
        CityFacilitySnapshot(List<CityFacility> plots, CityConstructionBook contracts, CityDistrictPlan districts,CountryMarket market=default)
        {
            Plots = plots.ToArray();
            Contracts = contracts;
            Districts=districts;
            Market=market;
            long hash = 19;
            if(market.Measured)Mix(1+market.Steps+64*market.TilledQuarters);
            if(districts?.HasOrders==true)Mix(districts.Signature);
            if (contracts != null) Mix(contracts.Signature);
            foreach (var p in Plots)
            {
                Mix((int)p.Kind); Mix(p.Tier); Mix(p.Construction); Mix(p.Workers);
                if (p.Survey.HasValue)
                {
                    Mix((long)Math.Round(p.Survey.Value.X)); Mix((long)Math.Round(p.Survey.Value.Y));
                    Mix((long)Math.Round(p.Axis.Angle * 100));
                }
                foreach (char c in p.Name) Mix(c);
            }
            Signature = hash;
            void Mix(long value) => hash = unchecked(hash * 397 + value);
        }

        internal static CityFacilitySnapshot Capture(TownSite site, TownSettlement town, bool boat)
        {
            var plots = new List<CityFacility>();
            var districts=town?.PublishedDistricts;
            var city = site?.City;
            var contracts = town?.CapturePaidStreets();
            // The paid ledger already contains the granary, hall, workshop and market.
            if (contracts == null && town?.Lots != null)
            {
                foreach (var lot in town.Lots)
                {
                    if (lot == null || lot.Progress <= 0 || lot.Kind == TownBuildingKind.Cottage) continue;
                    var kind = lot.Kind switch
                    {
                        TownBuildingKind.Hall => CityBuildingKind.TownCentre, TownBuildingKind.Granary => CityBuildingKind.FarmGranary,
                        TownBuildingKind.Market => CityBuildingKind.TradeMarket, TownBuildingKind.Workshop => CityBuildingKind.TimberYard,
                        _ => CityBuildingKind.House
                    };
                    if (kind != CityBuildingKind.House && !plots.Exists(p => p.Kind == kind))
                        plots.Add(new CityFacility(kind, construction: lot.Progress < 1 ? Mathf.Clamp(Mathf.CeilToInt(lot.Progress * 3), 1, 3) : 0));
                }
            }
            if(site?.Rural!=null && site.RuralStage<=2 && city?.Alive==true &&
                city.World!=null && city.World==EmpireWorld.Current)
            {
                int steps=CityStyleSystem.Roadless(city)?0:survey.RouteLength(city.World,site.Rural,city);
                double area=0,tilled=0;
                if(town?.Cropland!=null)
                    foreach(var plot in town.Cropland.Plots)
                    {
                        area+=plot.Area;
                        if(plot.Tilled)tilled+=plot.Area;
                    }
                return new CityFacilitySnapshot(plots,contracts,districts,new CountryMarket(steps,area>0?tilled/area:0));
            }
            if (site == null || site.Village || city?.Alive != true || city.World == null) return new CityFacilitySnapshot(plots, contracts, districts);
            var profile = EeCityMilitarySystem.GetOrSyncCityProfile(city.World, city);
            bool dock = CityGatheringSites.HasDock(city);
            bool coast = CityGatheringSites.TryFind(city, GatheringKind.Fish, out var fishing);
            CityPoint shore = default, along = default;
            if (coast)
            {
                shore = Position(fishing.Longitude, fishing.Latitude);
                var berth = Position(fishing.BerthLongitude, fishing.BerthLatitude);
                along = (berth - shore).Normalized.Perp;
                if (along.Length < .1) along = new CityPoint(1, 0);
                if (dock) plots.Add(new CityFacility(CityBuildingKind.FishingDock, survey: shore, axis: along));
                if (boat && CityGatheringSites.TryGetFishingBoat(city, out var vessel))
                    plots.Add(new CityFacility(CityBuildingKind.FishingBoat, name: vessel.Cargo > 0 ? $"渔船 · 船上渔获 {vessel.Cargo}" : "渔船",
                        survey: Position(vessel.Longitude, vessel.Latitude), axis: (berth - shore).Normalized));
            }
            foreach (var slot in profile.Slots)
            {
                if (slot.Level <= 0 && slot.BuildTarget <= 0) continue;
                var kind = (CityBuildingKind)((int)CityBuildingKind.Barracks + (int)slot.Kind);
                if (kind == CityBuildingKind.NavalDockyard && !coast) continue;
                int tier = slot.BuildTarget > 0 ? slot.BuildTarget : slot.Level;
                int progress = slot.BuildTarget > 0 ? Math.Clamp((int)Math.Ceiling(slot.BuildProgress * 3), 1, 3) : 0;
                plots.Add(new CityFacility(kind, tier, progress, survey: kind == CityBuildingKind.NavalDockyard ? shore + along * 42 : (CityPoint?)null,
                    axis: along, workers: slot.Workers));
            }
            if (AW3Systems.Enabled && city.World.AW3?.Schools?.Academies != null)
                foreach (var academy in city.World.AW3.Schools.Academies)
                    if (academy != null && academy.CityId == city.Id && academy.FoundedMonth <= city.World.Month)
                    { plots.Add(new CityFacility(CityBuildingKind.Academy, academy.Level, name: academy.Name)); break; }
            AddMine(GatheringKind.Stone, CityBuildingKind.Quarry);
            AddMine(GatheringKind.Gold, CityBuildingKind.GoldMine);
            AddMine(GatheringKind.Iron, CityBuildingKind.IronMine);
            return new CityFacilitySnapshot(plots, contracts, districts);

            void AddMine(GatheringKind resource, CityBuildingKind kind)
            {
                if (CityGatheringSites.TryFind(city, resource, out var source))
                    plots.Add(new CityFacility(kind, survey: Position(source.Longitude, source.Latitude)));
            }
            CityPoint Position(double longitude, double latitude)
            {
                Vector2 pos = site.LocalMetres(new PlanetLocation(longitude, latitude)) / CityViewTerrain.TownMetresPerCityMetre;
                return new CityPoint(pos.x, pos.y);
            }
        }
    }
}
