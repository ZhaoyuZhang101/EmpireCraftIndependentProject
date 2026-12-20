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
        public readonly CityFortificationOrder Fortification;
        static readonly FreightService survey=new();
        CityFacilitySnapshot(List<CityFacility> plots, CityConstructionBook contracts, CityDistrictPlan districts,
            CityFortificationOrder fortification,CountryMarket market=default)
        {
            Plots = plots.ToArray();
            Contracts = contracts;
            Districts=districts;
            Market=market;
            Fortification=fortification;
            long hash = 19;
            if(contracts==null && fortification.TargetTier>0)Mix(fortification.Signature);
            if(market.Measured)Mix(1+market.Steps+64*market.TilledQuarters);
            if(districts?.HasOrders==true)Mix(districts.Signature);
            if (contracts != null) Mix(contracts.Signature);
            foreach (var p in Plots)
            {
                Mix((int)p.Kind); Mix(p.Tier); Mix(p.Construction); Mix(p.Workers);
                if(p.WorkId!=0)Mix(p.WorkId);
                if(p.LocalLot>=0)Mix(p.LocalLot+1);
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

        internal static CityViewResult Publish(CityViewResult result,CityFacilitySnapshot snapshot)
        {
            if(snapshot!=null && result?.Layout!=null && result.Error==null)
                result.Layout.BindFortification(result.City,snapshot.Fortification);
            return result;
        }

        internal static CityFacilitySnapshot Capture(TownSite site, TownSettlement town, bool boat)
        {
            var plots = new List<CityFacility>();
            var districts=town?.PublishedDistricts;
            var city = site?.City;
            var contracts = town?.CapturePaidStreets();
            var fortification=contracts?.Fortification??town?.CaptureFortification()??default;
            // The paid ledger already contains the granary, hall, workshop and market.
            if (contracts == null && town?.Lots != null)
            {
                for(int index=0;index<town.Lots.Length;index++)
                {
                    var lot=town.Lots[index];
                    bool local=town.HasLocalContracts && index>=town.FirstUnbuiltLot;
                    if(lot==null || lot.Progress<=0 && !(local && index==town.Completed && town.LocalLotStarted))continue;
                    if(!local && (lot.Kind==TownBuildingKind.Cottage || lot.Kind==TownBuildingKind.Watchtower))continue;
                    var kind = lot.Kind switch
                    {
                        TownBuildingKind.Hall => CityBuildingKind.TownCentre, TownBuildingKind.Granary => CityBuildingKind.FarmGranary,
                        TownBuildingKind.Market => CityBuildingKind.TradeMarket, TownBuildingKind.Workshop => CityBuildingKind.TimberYard,
                        TownBuildingKind.Watchtower => CityBuildingKind.Watchtower,
                        _ => CityBuildingKind.House
                    };
                    if(kind!=CityBuildingKind.House && plots.Exists(p=>p.Kind==kind))continue;
                    int phase=lot.Progress<1?Mathf.Clamp(Mathf.CeilToInt(lot.Progress*3),1,3):0;
                    plots.Add(new CityFacility(kind,construction:phase,localLot:local?index:-1,
                        workId:local && phase>0?town.LocalJob(index):0));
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
                return new CityFacilitySnapshot(plots,contracts,districts,fortification,new CountryMarket(steps,area>0?tilled/area:0));
            }
            if (site == null || site.Village || city?.Alive != true || city.World == null) return new CityFacilitySnapshot(plots, contracts, districts,fortification);
            var profile=city.GetOrCreate(true)?.ee_facilities;
            var works=town?.FacilityWorks;
            CityGatheringSites.TryGetSurvey(city,out var fish,out var stone,out var gold,out var iron);
            CityPoint shore = default, along = default;
            if (fish.HasValue)
            {
                var fishing=fish.Value;
                shore = Position(fishing.Longitude, fishing.Latitude);
                var berth = Position(fishing.BerthLongitude, fishing.BerthLatitude);
                along = (berth - shore).Normalized.Perp;
                if (along.Length < .1) along = new CityPoint(1, 0);
                if (CityGatheringSites.HasDock(city))
                    AddPublic(CityBuildingKind.FishingDock,TownSettlement.DockIdentity(fishing.Tile,fishing.WaterTile),
                        point:shore,axis:along);
                if (boat && CityGatheringSites.TryGetFishingBoat(city, out var vessel))
                    plots.Add(new CityFacility(CityBuildingKind.FishingBoat, name: vessel.Cargo > 0 ? $"渔船 · 船上渔获 {vessel.Cargo}" : "渔船",
                        survey: Position(vessel.Longitude, vessel.Latitude), axis: (berth - shore).Normalized));
            }
            if(profile!=null)foreach (var slot in profile.Slots)
            {
                if (slot.Level <= 0 && slot.BuildTarget <= 0) continue;
                var kind = (CityBuildingKind)((int)CityBuildingKind.Barracks + (int)slot.Kind);
                if (kind == CityBuildingKind.NavalDockyard && !fish.HasValue) continue;
                int tier = slot.BuildTarget > 0 ? slot.BuildTarget : slot.Level;
                int progress = slot.BuildTarget > 0 ? Math.Clamp((int)Math.Ceiling(slot.BuildProgress * 3), 1, 3) : 0;
                plots.Add(new CityFacility(kind, tier, progress, survey: kind == CityBuildingKind.NavalDockyard ? shore + along * 42 : (CityPoint?)null,
                    axis: along, workers: slot.Workers));
            }
            var academy=TownSettlement.StreetAcademy(city);
            if(academy!=null)
                AddPublic(CityBuildingKind.Academy,academy.AcademyId,Math.Clamp(academy.Level,1,3),academy.Name);
            AddMine(stone,CityBuildingKind.Quarry);
            AddMine(gold,CityBuildingKind.GoldMine);
            AddMine(iron,CityBuildingKind.IronMine);
            return new CityFacilitySnapshot(plots, contracts, districts,fortification);

            void AddMine(GatheringSite? source,CityBuildingKind kind)
            {
                if(source.HasValue)AddPublic(kind,TownSettlement.MineIdentity(source.Value),
                    point:Position(source.Value.Longitude,source.Value.Latitude));
            }
            void AddPublic(CityBuildingKind kind,long identity,int tier=1,string name=null,
                CityPoint? point=null,CityPoint axis=default)
            {
                int stage=0;
                long job=0;
                if(works!=null)
                {
                    if(works.TryGet(kind,out var order) && order.Identity==identity)
                    {
                        if(order.VisibleTier==0)return;
                        if(tier!=order.VisibleTier)name=null;
                        tier=order.VisibleTier;
                        stage=order.Phase;
                        if(stage>0)job=order.Job;
                    }
                    // The fishing shift can pay between two calendar ticks.
                    // Show its surveyed foundation but lend no hands yet.
                    else if(kind==CityBuildingKind.FishingDock)stage=1;
                    else if(kind==CityBuildingKind.Academy || !works.InheritMinerals)return;
                }
                plots.Add(new CityFacility(kind,tier,stage,name,point,axis,workId:job));
            }
            CityPoint Position(double longitude, double latitude)
            {
                Vector2 pos = site.LocalMetres(new PlanetLocation(longitude, latitude)) / CityViewTerrain.TownMetresPerCityMetre;
                return new CityPoint(pos.x, pos.y);
            }
        }
    }
}
