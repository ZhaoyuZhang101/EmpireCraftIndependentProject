using System;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Historically grounded Ancient & Medieval Great City urban archetypes learned from primary/scholarly urban plans:
    ///   - TangChanganFangShi:   Tang Chang'an checkerboard walled wards (108坊), grand Zhuque Avenue, East/West Markets, Pagoda & Garden Lake
    ///   - SongLinanCanalMarket: Song Lin'an / Bianjing open street-front Imperial Street (御街), urban canals & Rainbow Arch Bridges, Wazi markets
    ///   - ConstantinopleMese:   Byzantine Constantinople Mese colonnaded spine, Circular Fora + Porphyry Column, Domed Basilica, Hippodrome & Harbor Quays
    ///   - BaghdadRoundCity:     Abbasid Round City of Baghdad concentric circular rings, 4 cardinal vaulted bazaar axes, Great Mosque & Courtyard Quarters
    ///   - MedievalEuroBurg:     Medieval European radio-concentric walled town with Gothic Cathedral, Market Square, Stone Keep & Half-Timbered Quarters
    /// </summary>
    internal enum HistoricCityArchetype : byte
    {
        TangChanganFangShi = 0,
        SongLinanCanalMarket = 1,
        ConstantinopleMese = 2,
        BaghdadRoundCity = 3,
        MedievalEuroBurg = 4,
        ParadisTripleWall = 5
    }

    internal enum HistoricBlockKind : byte
    {
        // Tang Chang'an (唐代长安)
        TangWalledWard = 0,
        TangGrandMarket = 1,
        TangBuddhistPagodaWard = 2,
        TangImperialGardenPond = 3,

        // Song Lin'an / Bianjing (宋代临安 / 汴京)
        SongImperialShophouses = 4,
        SongWaziTheaterQuarter = 5,
        SongCanalWatersideWard = 6,
        SongRainbowArchBridge = 7,

        // Byzantine Constantinople (拜占庭君士坦丁堡)
        ByzantineDomedBasilica = 8,
        ByzantineHippodrome = 9,
        ByzantineImperialForum = 10,
        ByzantineColonnadedQuarter = 11,

        // Abbasid Round City of Baghdad (阿拔斯巴格达圆城)
        AbbasidGreatMosque = 12,
        AbbasidVaultedBazaar = 13,
        AbbasidCourtyardQuarter = 14,

        // Medieval European Walled City (中世纪欧陆城邦)
        EuroGothicCathedral = 15,
        EuroMarketSquare = 16,
        EuroTimberTownQuarter = 17,
        EuroStoneKeepCitadel = 18,

        // Universal terrain-adaptive urban structures
        HistoricHarborQuay = 19,
        HistoricSuburbanHamlet = 20,

        // Attack on Titan: Paradis Triple-Wall City (进击的巨人 · 帕拉迪城)
        ParadisMitrasPalacePlaza = 21,
        ParadisBavarianTownQuarter = 22,
        ParadisGarrisonBarracks = 23,
        ParadisWindmillPasture = 24,
        ParadisCanalDistrict = 25
    }

    internal sealed partial class TownSettlement
    {
        /// <summary>Optional test/showcase override (-1 = automatic terrain + culture + seed AI decision).</summary>
        internal int HistoricArchetypeOverride = -1;

        internal HistoricCityArchetype HistoricArchetype { get; private set; }
        internal string HistoricCityStyleLabel { get; private set; } = "";
        internal float HistoricPrimaryAxisRad { get; private set; }
        internal float HistoricWaterAxisRad { get; private set; }
        internal bool HistoricHasUrbanCanal { get; private set; }
        internal bool HistoricHasHarborFront { get; private set; }
        internal float HistoricSeaCoverage { get; private set; }
        internal float HistoricRiverCoverage { get; private set; }
        internal float HistoricSlopeCoverage { get; private set; }

        // Live telemetry populated by TownHistoricMetropolisView
        internal int HistoricWardCount;
        internal int HistoricLandmarkCount;
        internal int HistoricCanalBridgeCount;
        internal int HistoricHarborQuayCount;
        internal int HistoricOuterWallCount;
        internal float HistoricOuterCityAreaSqM;
        internal float[] HistoricOuterWallRadii;
        internal int HistoricFarmShiftRevision;

        internal float HistoricOuterRadiusAt(float thetaRad)
        {
            var radii = HistoricOuterWallRadii;
            if (radii == null || radii.Length == 0) return 0f;
            float u = Mathf.Repeat(thetaRad, Mathf.PI * 2f) / (Mathf.PI * 2f) * radii.Length;
            int i0 = Mathf.FloorToInt(u) % radii.Length;
            int i1 = (i0 + 1) % radii.Length;
            return Mathf.Lerp(radii[i0], radii[i1], u - Mathf.Floor(u));
        }

        internal void ClearHistoricTelemetry()
        {
            HistoricWardCount = 0;
            HistoricLandmarkCount = 0;
            HistoricCanalBridgeCount = 0;
            HistoricHarborQuayCount = 0;
            HistoricOuterWallCount = 0;
            HistoricOuterCityAreaSqM = 0f;
            HistoricOuterWallRadii = null;
        }

        int historicPlanKey = -1;

        internal bool HasHistoricGreatCityFabric => !Village && !IsModernMetropolis && UrbanExpansionTier >= 1;

        internal static string HistoricArchetypeName(HistoricCityArchetype arch) => arch switch
        {
            HistoricCityArchetype.TangChanganFangShi => "唐式里坊大城",
            HistoricCityArchetype.SongLinanCanalMarket => "宋式水巷御街",
            HistoricCityArchetype.ConstantinopleMese => "拜占庭梅塞港都",
            HistoricCityArchetype.BaghdadRoundCity => "阿拔斯同心圆城",
            HistoricCityArchetype.ParadisTripleWall => "帕拉迪三重巨墙",
            _ => "欧陆城堡集市"
        };

        /// <summary>
        /// AI Terrain-Adaptive Historic Great City Planner (因地制宜古代/中世纪城市形态规划器):
        /// Surveys 360° real geographic terrain around the city (open plains, sea/harbor sectors, rivers/canals, mountain ridges)
        /// combined with civilization cultural heritage and city seed to select & orient an authentic, non-repetitive urban plan.
        /// </summary>
        internal void EnsureHistoricCityPlan(bool force = false)
        {
            if (Village) return;
            EnsureExpansionSurvey();
            string fam = Site?.ArchitectureFamily ?? LayoutFamilyOverride ?? "Huaxia";
            int key = (int)TerrainArchetype * 131 + fam.GetHashCode() * 17 + HistoricArchetypeOverride * 7 + ExpansionLayoutGeneration * 3 + (Site?.Key ?? 0);
            if (!force && historicPlanKey == key && !string.IsNullOrEmpty(HistoricCityStyleLabel)) return;
            historicPlanKey = key;

            // 1) Analyze 360° surrounding geography from real world terrain (radius 35m..145m)
            const int rays = 32;
            Vector2 seaVec = Vector2.zero, riverVec = Vector2.zero, slopeVec = Vector2.zero, openVec = Vector2.zero;
            int seaHits = 0, riverHits = 0, slopeHits = 0;
            bool hasSurvey = TerrainProbeOverride != null || (Site != null && WorkWorld != null && Site.Scale > 0f);
            if (hasSurvey)
            {
                for (int i = 0; i < rays; i++)
                {
                    float th = i * Mathf.PI * 2f / rays;
                    Vector2 dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                    float dryReach = 34f;
                    UrbanTerrainKind barrier = UrbanTerrainKind.DryFlat;
                    for (float r = 38f; r <= 145f; r += 8f)
                    {
                        var k = SampleUrbanTerrain(dir * r);
                        if (k != UrbanTerrainKind.DryFlat) { barrier = k; break; }
                        dryReach = r;
                    }
                    if (barrier == UrbanTerrainKind.SeaWater) { seaHits++; seaVec += dir; }
                    else if (barrier == UrbanTerrainKind.River) { riverHits++; riverVec += dir; }
                    else if (barrier == UrbanTerrainKind.SteepSlope) { slopeHits++; slopeVec += dir; }
                    openVec += dir * (dryReach / 145f);
                }
            }

            HistoricSeaCoverage = seaHits / (float)rays;
            HistoricRiverCoverage = riverHits / (float)rays;
            HistoricSlopeCoverage = slopeHits / (float)rays;
            HistoricHasHarborFront = seaHits >= 2 || TerrainArchetype == TownTerrainArchetype.Coastal || TerrainArchetype == TownTerrainArchetype.Island;

            // Dominant open-land axis & water axis
            float openAngle = openVec.sqrMagnitude > 0.04f ? Mathf.Atan2(openVec.y, openVec.x) : -Mathf.PI * 0.5f;
            float waterAngle = seaVec.sqrMagnitude > 0.04f ? Mathf.Atan2(seaVec.y, seaVec.x)
                : (riverVec.sqrMagnitude > 0.04f ? Mathf.Atan2(riverVec.y, riverVec.x) : 0f);
            HistoricPrimaryAxisRad = openAngle;
            HistoricWaterAxisRad = waterAngle;

            // 2) Select historical urban grammar adaptively from (CultureFamily x TerrainArchetype x Seed)
            HistoricCityArchetype chosen;
            string cityNameLower = (Site?.Name ?? Site?.City?.Name ?? "").Trim().ToLowerInvariant();
            bool isParadisNamed = cityNameLower.Contains("帕拉迪") || cityNameLower.Contains("paradis")
                || cityNameLower.Contains("希干希纳") || cityNameLower.Contains("shiganshina")
                || cityNameLower.Contains("米特拉斯") || cityNameLower.Contains("mitras");
            if (HistoricArchetypeOverride >= 0 && HistoricArchetypeOverride <= (int)HistoricCityArchetype.ParadisTripleWall)
            {
                chosen = (HistoricCityArchetype)HistoricArchetypeOverride;
            }
            else if (isParadisNamed)
            {
                chosen = HistoricCityArchetype.ParadisTripleWall;
            }
            else
            {
                uint seed = unchecked((uint)((Site?.Key ?? 17) * 747796405 + 2891336453));
                int cultureGroup = ClassifyHistoricCultureGroup(fam);
                switch (cultureGroup)
                {
                    case 0: // East Asian (Huaxia / Japan / Manzhou / Shanhai / China)
                        if (TerrainArchetype == TownTerrainArchetype.Riverfront ||
                            TerrainArchetype == TownTerrainArchetype.Coastal ||
                            TerrainArchetype == TownTerrainArchetype.Island ||
                            HistoricRiverCoverage >= 0.09f ||
                            (TerrainArchetype == TownTerrainArchetype.Plains && (seed % 5u) == 0u))
                            chosen = HistoricCityArchetype.SongLinanCanalMarket;
                        else
                            chosen = HistoricCityArchetype.TangChanganFangShi;
                        break;

                    case 1: // Classical Roman / Byzantine / Mediterranean
                        chosen = HistoricCityArchetype.ConstantinopleMese;
                        break;

                    case 2: // Islamic / Persian / Near Eastern / Indian / Egyptian
                        chosen = HistoricCityArchetype.BaghdadRoundCity;
                        break;

                    default: // Medieval European / Nordic / Slavic / Woodland / Other
                        if (HistoricSeaCoverage >= 0.34f && (seed & 3u) == 0u)
                            chosen = HistoricCityArchetype.ConstantinopleMese;
                        else
                            chosen = HistoricCityArchetype.MedievalEuroBurg;
                        break;
                }
            }

            HistoricArchetype = chosen;
            HistoricHasUrbanCanal = chosen == HistoricCityArchetype.SongLinanCanalMarket
                || (chosen == HistoricCityArchetype.TangChanganFangShi && (HistoricRiverCoverage > 0.05f || (OrganicSeed() & 1) == 0))
                || (chosen == HistoricCityArchetype.BaghdadRoundCity && HistoricRiverCoverage > 0.06f);

            string terrainTag = TerrainArchetype switch
            {
                TownTerrainArchetype.Coastal => HistoricSeaCoverage >= 0.32f ? "半岛海湾" : "临海港都",
                TownTerrainArchetype.Riverfront => "滨河水城",
                TownTerrainArchetype.Mountain => "依山扼险",
                TownTerrainArchetype.Island => "海岛重镇",
                _ => "平原中轴"
            };
            HistoricCityStyleLabel = chosen == HistoricCityArchetype.ParadisTripleWall
                ? "帕拉迪三重巨墙 · 玛利亚/罗塞/希娜"
                : $"{HistoricArchetypeName(chosen)} · {terrainTag}";
        }

        static int ClassifyHistoricCultureGroup(string family)
        {
            string f = (family ?? "").Trim().ToLowerInvariant();
            if (f.StartsWith("culture_")) f = f.Substring(8);
            if (f.Contains("huaxia") || f.Contains("华夏") || f.Contains("華夏") ||
                f.Contains("japan") || f.Contains("日本") ||
                f.Contains("manzhou") || f.Contains("nvzhen") || f.Contains("女真") ||
                f.Contains("shanhai") || f.Contains("china") || f.Contains("中国"))
                return 0; // East Asian (Tang / Song)
            if (f.Contains("roma") || f.Contains("罗马") || f.Contains("羅馬") ||
                f.Contains("byzant") || f.Contains("greek") || f.Contains("emperor") || f.Contains("帝皇") ||
                f.Contains("aosong"))
                return 1; // Byzantine / Roman
            if (f.Contains("arab") || f.Contains("阿拉伯") || f.Contains("pers") || f.Contains("波斯") ||
                f.Contains("egypt") || f.Contains("埃及") || f.Contains("india") || f.Contains("印度") ||
                f.Contains("kosher") || f.Contains("swahili") || f.Contains("aztec"))
                return 2; // Abbasid / Near Eastern Round City
            return 3; // Medieval European Burg
        }
    }
}
