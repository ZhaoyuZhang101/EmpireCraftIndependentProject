using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Modern metropolis presentation for a close-up settlement: switches every non-heritage parcel to modern
    /// architecture, repaves streets as asphalt boulevards, dresses residents & pedestrians in contemporary clothing,
    /// and runs the urban transit layer (ring expressway, light-rail trams, cars & buses).
    /// </summary>
    internal sealed partial class TownDemoView
    {
        bool builtModern;
        HanTownVillager[] modernDressedActors;
        TownModernTransitView transit;
        TownHistoricMetropolisView historicCity;

        internal bool IsModernPresentation => builtModern;
        internal int ModernSprawlCount => transit?.SprawlBuildingCount ?? 0;
        internal int HistoricBlockCount => historicCity?.BlockCount ?? 0;
        internal int HistoricWallSegmentCount => historicCity?.WallSegmentCount ?? 0;
        internal int HistoricCanalSegmentCount => historicCity?.CanalSegmentCount ?? 0;
        internal int CountHistoricCityOverlaps() => historicCity?.CountOverlaps() ?? 0;
        internal int CountHistoricBlocksOfKind(HistoricBlockKind kind) => historicCity?.CountBlocksOfKind(kind) ?? 0;
        internal int ModernParcelCount => (expansion?.ModernBodiesDrawn ?? 0) + modernCoreParcels + ModernSprawlCount;
        int modernCoreParcels;
        internal int ModernVehicleCount => transit?.ActiveVehicleCount ?? 0;
        internal int ModernTramCount => transit?.ActiveTramCount ?? 0;
        internal bool HasRingExpressway => transit?.HasExpressway ?? false;
        internal int CountModernBlocksClippingExternalCorridor() => transit?.CountBlocksClippingExternalCorridor() ?? 0;

        /// <summary>
        /// Programmatic old-town layout & clipping audit: counts any visible building inside the historic walls
        /// (Core Lots[0..7], ExpansionLots, or ReclaimedLots) whose footprint overlaps ANY active modern inner road!
        /// </summary>
        internal int CountInnerOldTownRoadOverlaps()
        {
            if (!builtModern || Town.Village) return 0;
            int hits = 0;
            for (int i = 0; i < Town.Lots.Length && i < Town.Completed; i++)
            {
                var lot = Town.Lots[i];
                float rad = lot.Kind == TownBuildingKind.Hall ? 1.85f : lot.Kind == TownBuildingKind.Watchtower ? 1.15f : 1.05f;
                if (Town.PointClipsModernInnerRoad(lot.Position, rad, margin: 0.05f)) hits++;
            }
            if (expansion != null) hits += expansion.CountVisibleInnerRoadOverlaps();
            return hits;
        }
        internal int ModernDressedResidentCount
        {
            get
            {
                if (Actors == null) return 0;
                int n = 0;
                foreach (var a in Actors) if (a && a.ModernOutfit > 0) n++;
                return n;
            }
        }

        void SyncModernAge()
        {
            bool modern = Town.IsModernMetropolis;
            if (modern != builtModern)
            {
                builtModern = modern;
                // Rebuild every core parcel so heritage landmarks stay historic while the rest modernises.
                foreach (var plot in plots)
                {
                    DestroyModel(ref plot.Regional);
                    DestroyModel(ref plot.Compact);
                    DestroyModel(ref plot.Detailed);
                    DestroyModel(ref plot.Scaffold);
                    DestroyModel(ref plot.Glow);
                    plot.LastBlend = plot.LastScale = plot.LastProgress = -1;
                }
                var plan = Town.CoreStreetsForPresentation();
                float angle = Mathf.PI * 2f / venueWorld.Width;
                if (streets != null)
                    for (int i = 0; i < streets.Length; i++) streets[i]?.Dispose();
                streets = new TownMapRoad[plan.Length];
                for (int i = 0; i < plan.Length; i++)
                {
                    var st = plan[i];
                    float hw = Town.StreetVisualHalfWidth(st, i);
                    streets[i] = new TownMapRoad(Root, venueWorld, System.Array.ConvertAll(st.Points, Site.Offset),
                        angle, hw * tilesPerMetre);
                    streets[i].SetDistrict(st.Use);
                    var roadStyle = !modern
                        ? TownMapRoad.SurfaceStyle.Historic
                        : (st.Use == TownDistrict.MainStreet || st.Use == TownDistrict.Civic || st.Use == TownDistrict.Trade
                            ? TownMapRoad.SurfaceStyle.CityAsphalt
                            : TownMapRoad.SurfaceStyle.UrbanCollector);
                    streets[i].SetSurfaceStyle(roadStyle);
                }
                modernDressedActors = null;
                if (!modern) { transit?.Dispose(); transit = null; Town.ModernSprawlAreaSqM = 0f; Town.ModernSprawlBuildingCount = 0; }
            }

            // Residents adopt contemporary clothing (re-applied whenever the actor roster is rebuilt).
            if (Actors != null && modernDressedActors != Actors)
            {
                for (int i = 0; i < Actors.Length; i++)
                {
                    var actor = Actors[i];
                    if (!actor) continue;
                    var person = Town.People[i];
                    actor.SetModernOutfit(builtModern
                        ? HanTownVillager.ModernOutfitFor(HanTownVillager.ProfessionOf(person.Trade, person.Index), person.Index)
                        : 0);
                }
                modernDressedActors = Actors;
            }
            if (streetArt != null) streetArt.Modern = builtModern;
        }

        void RefreshModernTransit(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows, float dt)
        {
            if (builtModern)
            {
                if (historicCity != null) { historicCity.Dispose(); historicCity = null; }
                transit ??= new TownModernTransitView(Root, Town, Site, venueWorld);
                transit.Refresh(nav, detailed, running, shadows, dt);
                return;
            }
            if (transit != null) { transit.Dispose(); transit = null; }

            if (Town.HasHistoricGreatCityFabric)
            {
                historicCity ??= new TownHistoricMetropolisView(Root, Town, Site, venueWorld);
                historicCity.Refresh(nav, detailed, shadows);
            }
            else if (historicCity != null)
            {
                historicCity.Dispose();
                historicCity = null;
            }
        }

        void RebindHistoricCity(TownSite next)
        {
            historicCity?.Rebind(next);
        }

        static void DestroyModel(ref GameObject model)
        {
            if (!model) { model = null; return; }
            model.SetActive(false);
            Object.Destroy(model);
            model = null;
        }

        void DisposeModernTransit()
        {
            transit?.Dispose();
            transit = null;
            historicCity?.Dispose();
            historicCity = null;
        }
    }
}
