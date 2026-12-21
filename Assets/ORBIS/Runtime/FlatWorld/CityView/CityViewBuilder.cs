using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // One city metre is the same length as one metre of an outdoor worker.
    // The site fixes the local chart, including longitude contraction. Neighbours
    // and the dry shoreline change which streets fit, never the actor scale.
    internal sealed partial class CityViewTerrain : ICityCoastalGround, ICityDryGround
    {
        public const float TownMetresPerCityMetre = 1;
        public const double Cell = 40;
        public const double MapHalfExtent = 3600;
        const byte Dry=0, Sea=1, Slope=2, River=3, Occupied=4;
        readonly Band[] bands;
        readonly DistrictFootprint district;
        double outerSquared=double.PositiveInfinity;

        // Share immutable survey bands, never a mutable active era. Historical
        // replay can be building several stages concurrently in the map cache.
        CityViewTerrain(CityViewTerrain origin, double radius)
        {
            bands=origin.bands; rows=origin.rows; borders=origin.borders;
            district=origin.district;
            outerSquared=radius*radius;
            if(origin.streetGround is ChannelSurvey survey) streetGround=survey.Bind(this);
        }

        internal CityViewTerrain ForDistrict(int era,bool rural) => district==null ? this :
            new CityViewTerrain(this, rural ? Math.Max(270,district.RadiusAt(1)) : district.RadiusAt(era));
        readonly int rows;
        readonly List<(Vector2 axis,float edge)> borders=new();

        sealed class Band
        {
            public readonly double Half, Pitch;
            public readonly int N;
            public readonly byte[] Kind;
            public Band(double half,double pitch)
            {
                Half=half; Pitch=pitch;
                N=(int)Math.Ceiling(half*2/pitch);
                Kind=new byte[N*N];
            }

            // Bilinear voting between the nearest terrain samples. Keep the water
            // kind distinct: a fordable channel and an arm of the sea differ.
            public byte Sample(double x,double y)
            {
                double fx=(x+Half)/Pitch-.5,fy=(y+Half)/Pitch-.5;
                // Interior cells bypass clamping when the four neighbours
                // already agree. Retain the original vote at every boundary.
                if(fx>=0 && fy>=0 && fx<N-1 && fy<N-1)
                {
                    int k=(int)fy*N+(int)fx;
                    byte kind=Kind[k];
                    if(kind==Kind[k+1] && kind==Kind[k+N] && kind==Kind[k+N+1])return kind;
                }
                int a=(int)Math.Floor(fx),b=(int)Math.Floor(fy);
                double tx=fx-a,ty=fy-b;
                int i0=Math.Clamp(a,0,N-1), i1=Math.Clamp(a+1,0,N-1);
                int j0=Math.Clamp(b,0,N-1)*N,j1=Math.Clamp(b+1,0,N-1)*N;
                byte sw=Kind[j0+i0],se=Kind[j0+i1],nw=Kind[j1+i0],ne=Kind[j1+i1];
                if(sw==se && nw==ne && sw==nw) return sw;
                double dry=(sw==Dry?(1-tx)*(1-ty):0)+(se==Dry?tx*(1-ty):0)
                    +(nw==Dry?(1-tx)*ty:0)+(ne==Dry?tx*ty:0);
                if(dry>.5) return Dry;
                byte hit=ty<.5 ? (tx<.5?sw:se) : (tx<.5?nw:ne);
                return hit!=Dry?hit:sw!=Dry?sw:se!=Dry?se:nw!=Dry?nw:ne;
            }
        }

        CityViewTerrain(double halfExtent,TownSite site,IReadOnlyList<TownSite> all)
        {
            // A six-metre street can pass through a single old survey cell.
            // Spend the extra samples around the historic centre, not over 52 km².
            bands=halfExtent>=MapHalfExtent
                ? new[]{new Band(halfExtent,Cell),new Band(720,12),new Band(240,4)}
                : new[]{new Band(halfExtent,Cell)};
            foreach(var band in bands) rows+=band.N;
            district=site?.District;
            if (site==null || all==null || site.Scale<=0) return;
            foreach(var other in all)
            {
                if (other==null || site.Key==other.Key || other.Scale<=0) continue;
                var d=site.LocalMetres(other.Location);
                double distance=d.magnitude;
                if(!(distance>.1 && distance<halfExtent*4)) continue;
                float share=other.Village==site.Village?.5f:site.Village?.38f:.62f;
                double limit=distance*share;
                if(limit>1.42*halfExtent) continue;
                borders.Add((d.normalized,(float)limit-1));
            }
            borders.Sort((a,b)=>a.edge.CompareTo(b.edge));
        }

        public CityViewTerrain(TownSettlement town,double halfExtent,IReadOnlyList<TownSite> all=null)
            : this(halfExtent,town?.Site,all)
        {
            CaptureChannels(town);
            int row=0;
            Sample(town,ref row,long.MaxValue);
        }

        byte Read(TownSettlement town,Vector2 p,double pitch,bool checkDistrict)
        {
            // A dry interpolated sample can borrow a corner from the next
            // band. Keep the entire cell plus the widest verge on held land.
            if (checkDistrict && !district.ContainsDisc(p.x,p.y,pitch*1.42+12))return Occupied;
            foreach(var border in borders)
            {
                if (border.edge>Math.Abs(p.x)+Math.Abs(p.y)) break;
                if (Vector2.Dot(border.axis,p)>border.edge) return Occupied;
            }
            return town.SurveyTerrain(p,true) switch {
                UrbanTerrainKind.River=>River, UrbanTerrainKind.SeaWater=>Sea,
                UrbanTerrainKind.SteepSlope=>Slope,_=>Dry };
        }

        bool Sample(TownSettlement town,ref int row,long deadline)
        {
            if(row>=rows || town==null) {row=rows;return true;}
            do
            {
                int j=row++;
                foreach(var band in bands)
                {
                    if(j>=band.N) {j-=band.N;continue;}
                    float y=(float)((j+.5)*band.Pitch-band.Half);
                    // Only coalesce ownership checks within this row. Preserve the
                    // same sample points, terrain queries and per-row deadline.
                    int stride=district==null?band.N:8;
                    for(int i=0;i<band.N;)
                    {
                        int end=Math.Min(i+stride,band.N);
                        bool held=true;
                        bool uniform=district==null || district.TryClassifyDiscRow(
                            (float)((i+.5)*band.Pitch-band.Half),(float)((end-.5)*band.Pitch-band.Half),
                            y,band.Pitch*1.42+12,out held);
                        for(;i<end;i++)
                        {
                            float x=(float)((i+.5)*band.Pitch-band.Half);
                            band.Kind[j*band.N+i]=uniform && !held ? Occupied :
                                Read(town,new Vector2(x,y),band.Pitch,!uniform);
                        }
                    }
                    break;
                }
            } while (row<rows && System.Diagnostics.Stopwatch.GetTimestamp()<deadline);
            return row==rows;
        }

        // Geometry caches share the same invalidation boundary, including
        // a changed shoreline, a local terrain edit and new neighbours.
        internal readonly struct GroundRevision
        {
            readonly TownSettlement town;
            readonly TownSite site;
            readonly WorldData world;
            readonly int revision, neighbourRevision;
            readonly FlatTerrainFacts facts;
            readonly FlatGeographicSurface shore;
            readonly FlatRiverCurves rivers;
            readonly Func<Vector2, UrbanTerrainKind> probe;

            internal GroundRevision(TownSettlement town)
            {
                this.town = town;
                site = town.Site; world = town.WorkWorld;
                revision = world?.EffectiveTerrainRevision ?? 0;
                neighbourRevision = town.NeighborRevision;
                facts = world?.Facts; shore = world?.GeographicSurface; rivers = facts?.RiverCurves;
                probe = town.TerrainProbeOverride;
            }

            internal bool Matches(TownSettlement current) =>
                current == town && current.WorkWorld == world && (world?.EffectiveTerrainRevision ?? 0) == revision &&
                world?.Facts == facts && world?.GeographicSurface == shore && facts?.RiverCurves == rivers &&
                current.TerrainProbeOverride == probe && current.NeighborRevision == neighbourRevision &&
                (site?.District==null || site.District.Matches(current.Site?.City)) &&
                (current.Site == site || current.Site != null && site != null && TownDemoView.SameGround(site, current.Site));

        }

        internal sealed class Survey
        {
            readonly TownSettlement town;
            readonly GroundRevision revision;
            readonly CityViewTerrain terrain;
            int row;
            internal Survey(TownSettlement town, double halfExtent, IReadOnlyList<TownSite> all = null)
            {
                this.town=town;
                revision=new GroundRevision(town);
                terrain=new CityViewTerrain(halfExtent,town.Site,all);
                terrain.CaptureChannels(town);
            }

            internal bool Matches(TownSettlement current) => revision.Matches(current);
            internal bool Advance(long deadline) => terrain.Sample(town, ref row, deadline);
            internal CityViewTerrain Terrain => row == terrain.rows ? terrain : throw new InvalidOperationException("City terrain survey is incomplete");
        }

        byte Ground(double x,double y)
        {
            if(x*x+y*y>outerSquared)return Occupied;
            double r=Math.Max(Math.Abs(x),Math.Abs(y));
            for(int k=bands.Length-1;k>=1;k--)
                if(r<bands[k].Half-bands[k].Pitch*.5) return bands[k].Sample(x,y);
            return bands[0].Sample(x,y);
        }
        public bool IsDry(double x,double y) => Ground(x,y)==Dry;
        public bool IsWater(double x,double y) => Ground(x,y) is Sea or River;
        public bool IsSea(double x,double y) => Ground(x,y)==Sea;
        public bool IsSteep(double x,double y) => Ground(x,y) is Slope or Occupied;
        public bool StopRoad(double x,double y) => Ground(x,y) is Sea or Slope or Occupied;
    }

    internal sealed class CityViewResult
    {
        public ZoningAndLandValueEngine Assessment;
        public CityGrowth City; public CityLayout Layout; public int Era, Population; public string Name; public Exception Error;
    }

    internal static class CityViewBuilder
    {
        public static readonly string[] EraNames = { "部落", "聚落", "古城", "扩城", "近代", "都市" };
        // Population at which each earlier stage is taken to have ended when a city's history is replayed.
        static readonly int[] StagePopulation = { 900, 1500, DistrictFootprint.ExpansionPopulation, 60000, 160000, int.MaxValue };
        // Cultures at or below this technology era (stone, copper) are still tribes; see TechResearchConfig.prehistoric_max_tier.
        const int TribalTier = 2;

        // Village, walled town, grown town by size; the modern stages by the realm's technology era
        // (tier 6 gunpowder, 7 industrial, 8 electrical, 9 modern).
        public static int EraOf(TownSite site)
        {
            if (site == null) return 1;
            if (site.Village || site.City == null)
            {
                // a hamlet goes by the city whose land it stands on, when it has one
                return site.City != null && TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(site.City)) <= TribalTier ? 0 : 1;
            }
            int tier = TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(site.City));
            return DistrictFootprint.CapitalEra(tier,site.Population);
        }

        // One completed home is a settlement even in a stone-age culture. Technology continues to
        // control its architecture. Replaying the tribe era would create a second stockade.
        public static int StreetEra(TownSite site, TownSettlement town) =>
            town?.PioneerFounded == true ? Math.Max(1, EraOf(site)) : EraOf(site);

        public static int PopulationOf(TownSite site) => site==null ? 600 :
            site.Village ? Math.Max(1,site.Population) :
            site.City?.PioneerMotherRealmId >= 0 ? site.Population : Math.Max(800, site.Population);

        // Main thread: reads the planet round the site and the directions of neighbouring cities.
        // Bare soil under the town, by the land it stands on.
        static (byte, byte, byte) SoilOf(TownSite site, TownSettlement town)
        {
            var world = town?.WorkWorld;
            if (world?.Biomes == null || site == null) return (166, 141, 98);
            double gx = PlanetCoordinateSystem.MapU(site.Location) * world.Width, gy = PlanetCoordinateSystem.MapV(site.Location) * world.Height;
            gx -= Math.Floor(gx / world.Width) * world.Width;
            int ix = Math.Max(0, Math.Min(world.Width - 1, (int)Math.Floor(gx))), iy = Math.Max(0, Math.Min(world.Height - 1, (int)Math.Floor(gy)));
            switch (world.Biomes[world.Index(ix, iy)])
            {
                case Biome.Desert: return (204, 178, 128);       // sand
                case Biome.Beach: return (198, 178, 136);
                case Biome.Steppe: return (178, 152, 104);       // dry loess
                case Biome.Rainforest: return (158, 106, 76);    // red earth
                case Biome.Woodland: return (138, 114, 82);      // dark forest loam
                case Biome.Taiga: return (126, 110, 90);
                case Biome.Tundra: return (138, 130, 114);
                case Biome.Alpine: return (142, 136, 124);       // scree
                case Biome.Snow: return (160, 158, 152);         // frozen ground
                case Biome.Wetland: return (114, 102, 82);       // peat
                default: return (166, 141, 98);                  // grassland loam
            }
        }

        static ulong SurveySeed(TownSite site)
        {
            // stable across runs and machines (string.GetHashCode is not)
            ulong seed = (ulong)(uint)site.Key * 0x9E3779B97F4A7C15UL;
            foreach (char ch in site.City?.StreetSurveyName ?? site.Name ?? "") seed = (seed ^ ch) * 0x100000001B3UL;
            // A village has a permanent survey identity even if the player
            // renames it or its parent is annexed.
            if(site.Rural!=null)seed=CityRng.Hash(0xc81a359UL,site.Key,site.Rural.seed);
            return seed;
        }

        static CityForm FormOf(TownSite site) => TownArchitecture.UrbanFormOf(site.ArchitectureFamily ?? site.Family) switch
            { 0 => CityForm.Grid, 2 => CityForm.Radial, _ => CityForm.Organic };

        internal static UrbanSurvey Census(TownSite site)
        {
            int era=EraOf(site), population=PopulationOf(site), step=StepOf(population);
            int stage=site.RuralStage;
            if(site.Village)step=Math.Min(step,Math.Max(0,stage)*4);
            else if(site.City?.GetGrowthSteps() is { Length:7 } record)step=Math.Max(step,record[6]);
            int period=stage>=0 && stage<=2?ProvinceSettlementSystem.RuralPeriod(site.City):-1;
            long periods=period<0?0:ProvinceSettlementSystem.Periods(site.Rural,population,period);
            var trade=site.Rural==null?CountryTrade.None:(CountryTrade)LivelihoodSystem.Of(site.Rural);
            return new UrbanSurvey(SurveySeed(site),era,step,stage,population,period,periods,trade,
                FormOf(site),!site.Village && site.City?.IsCapital()==true,roads:SurveyStreets(site,stage));
        }

        internal static void RecordSurvey(TownSite site,in UrbanSurvey demand)
        {
            if(site.City==null || site.Village)return;
            int[] saved=site.City.GetGrowthSteps();
            if(saved!=null && saved.Length==7 && saved[6]>=demand.Step &&
                (demand.Era==0 || saved[demand.Era]>0))return;
            History(site,demand.Era);
        }

        public static CitySite MakeSite(TownSite site, TownSettlement town, IReadOnlyList<TownSite> all, CityViewTerrain terrain = null,
            int planEra=-1,UrbanSurvey? survey=null)
        {
            ulong seed=survey?.Seed??SurveySeed(site);
            int era=planEra>=0?planEra:survey?.Era??StreetEra(site,town);
            bool village=survey.HasValue ? survey.Value.RuralStage>=0 : site.Village;
            bool capital=survey?.Capital??(!site.Village && site.City!=null && site.City.IsCapital());
            bool capitalPlot=!village && (site.City?.HasCapitalFoundations() ?? capital);
            var ground=(terrain ?? new CityViewTerrain(town,CityViewTerrain.MapHalfExtent,all)).ForDistrict(era,village);
            double half=site.District==null ? CityViewTerrain.MapHalfExtent :
                Math.Min(CityViewTerrain.MapHalfExtent,Math.Max(720,Math.Ceiling((site.District.RadiusAt(village?1:era)+180)/40)*40));
            var citySite = new CitySite
            {
                Centre = new CityPoint(0, 0), Seed = seed, HalfExtent = half, District=site.District,
                RuralStage=survey?.RuralStage??site.RuralStage,
                Trade=survey?.Trade??(site.Rural!=null ? (CountryTrade)LivelihoodSystem.Of(site.Rural) : CountryTrade.None),
                IsCapital = capital,
                CapitalPlot = capitalPlot,
                FoundingScale = capitalPlot ? 2.5 : 1,
                // the town art numbers its forms 0 planned grid, 1 organic burg, 2 round/radial city
                Form = survey?.Form??FormOf(site),
                Terrain = ground,
                Soil = SoilOf(site, town)
            };
            if(citySite.UnwalledVillage && survey.HasValue)
            {
                citySite.RuralTechnology=survey.Value.Period;
                citySite.RuralYears=survey.Value.Periods;
            }
            else if(citySite.UnwalledVillage && site.Rural!=null)
            {
                citySite.RuralTechnology=ProvinceSettlementSystem.RuralPeriod(site.City);
                citySite.RuralYears=ProvinceSettlementSystem.Periods(site.Rural,site.Population,citySite.RuralTechnology);
            }
            CountryPostSurvey.Bind(citySite,site);
            CityTwinSurvey.Bind(citySite,site,town,all);
            CityFarmSurvey.Bind(citySite,site,town,all);
            if(survey?.Roads!=null)survey.Value.Roads.Apply(citySite);
            else if(citySite.UnwalledVillage)AddMarketRoad(citySite,site,all);
            else citySite.AddTrunks(Avenues(site,all));
            return citySite;
        }

        static SurveyRoads SurveyStreets(TownSite site,int stage)
        {
            if(site.Markets==null)return null;
            if(stage<0 || stage>2)return site.Avenues??=new SurveyRoads(Avenues(site,site.Markets));
            var record=site.Rural?.market_road;
            if(record==null || !record.Matches(site.Rural.seed))
            {
                record=FirstSurvey(site,site.Markets);
                if(LivelihoodSystem.Of(site.Rural)==LivelihoodSystem.Farm)record.steps=-1;
            }
            return new SurveyRoads(new[]{record.first,record.second},record.origin,record.hamlet_sites,
                record.village_sites,record.steps);
        }

        static double[] Avenues(TownSite site,IReadOnlyList<TownSite> all)
        {
            var near=NearbyMarkets(site,all);
            var bearings = new List<double>();
            void Add(double b)
            {
                foreach (double have in bearings) if (Math.Abs(Math.IEEERemainder(have - b, 2 * Math.PI)) < .7) return;
                bearings.Add(b);
            }
            foreach (var entry in near) { if (bearings.Count >= 5) break; Add(entry.bearing); }
            if(site.District==null)
                for (int k = 0; k < 4 && bearings.Count < 4; k++) Add(k * Math.PI / 2 + .12);
            return bearings.ToArray();
        }

        static List<(float distance,double bearing)> NearbyMarkets(TownSite site,IReadOnlyList<TownSite> all)
        {
            var near = new List<(float distance, double bearing)>();
            if (all != null)
                foreach (var other in all)
                {
                    // A catalogue refresh may replace every TownSite. Even two
                    // surveys of the same address can round-trip through the
                    // globe a few millimetres apart. It is never a new market.
                    if (other == null || other.Key == site.Key || other.Scale <= 0 ||
                        other.Village && (site.District==null || site.City!=other.City)) continue;
                    var v = site.LocalMetres(other.Location);
                    if (v.sqrMagnitude > 1e-6f && !float.IsNaN(v.x)) near.Add((v.magnitude, Math.Atan2(v.y, v.x)));
                }
            near.Sort((a,b)=>
            {
                int d=a.distance.CompareTo(b.distance);
                return d!=0 ? d : a.bearing.CompareTo(b.bearing);
            });
            return near;
        }

        // The simulation records the destination directions, even if nobody
        // visits this village. A new neighbour can still join the existing road.
        static RuralSettlement.MarketRoad FirstSurvey(TownSite site,IReadOnlyList<TownSite> all)
        {
            var near=NearbyMarkets(site,all);
            long seed=site.Rural?.seed??0;
            double first=near.Count>0 ? near[0].bearing : (CityRng.Hash(0xc81a359UL,site.Key,seed)%360)*Math.PI/180;
            double reverse=first+Math.PI+.12;
            foreach(var n in near)
                if(Math.Abs(Math.IEEERemainder(n.bearing-reverse,2*Math.PI))<.51)
                    {reverse=n.bearing;break;}
            return new RuralSettlement.MarketRoad{seed=seed,first=first,second=reverse,origin=site.RuralStage};
        }

        internal static void RegisterMarket(TownSite site,IReadOnlyList<TownSite> all)
        {
            var rural=site?.Rural;
            if(rural==null || site.RuralStage>2 || rural.market_road?.Matches(rural.seed)==true)return;
            var record=FirstSurvey(site,all);
            // Existing farms were generated with both routes on one RNG
            // stream. Replay that count during the first full ground survey.
            if(LivelihoodSystem.Of(rural)==LivelihoodSystem.Farm)record.steps=-1;
            rural.market_road=record;
        }

        internal static void AddMarketRoad(CitySite target,TownSite site,IReadOnlyList<TownSite> all)
        {
            var record=site.Rural?.market_road;
            if(record==null || !record.Matches(site.Rural.seed))record=FirstSurvey(site,all);
            target.FirstVillageStage=record.origin;
            target.HamletSites=record.hamlet_sites;
            target.VillageSites=record.village_sites;
            target.MarketSteps=record.steps;
            target.AddTrunks(record.first,record.second);
        }

        // A city only ever grows at fixed population steps (each a fifth larger than the last), so the plan at
        // a higher population is the plan at a lower one plus more calls: old streets never change, and the
        // same history always replays to the same city.
        public const int StepCount = 40;
        public static int PopulationAt(int step) => (int)Math.Round(600 * Math.Pow(1.2, Mathf.Clamp(step, 0, StepCount)));
        public static int StepOf(int population) => Mathf.Clamp((int)Math.Floor(Math.Log(Math.Max(600, population) / 600.0) / Math.Log(1.2) + 1e-9), 0, StepCount);

        // The city's recorded history: [1..5] the step at which it entered each stage, [6] the highest step
        // reached. Stages it has reached are written down the first time they are seen (and saved with the
        // city); stages still ahead of it are filled in with the usual sizes, for looking ahead only.
        public static int[] History(TownSite site, int era, bool record=true)
        {
            int peak = StepOf(PopulationOf(site));
            // Reading or previewing a village must never read/write the
            // capital's peak population. Rural stages are already persisted.
            if(site.Village)
            {
                var local=new int[7];
                local[6]=Math.Min(peak,Math.Max(0,site.RuralStage)*4);
                for(int e=1;e<=5;e++)local[e]=Math.Min(local[6],StepOf(StagePopulation[e-1]));
                return local;
            }
            int[] saved = site.City?.GetGrowthSteps();
            var steps = new int[7];
            if (saved != null && saved.Length == 7) Array.Copy(saved, steps, 7);
            bool changed = saved == null || saved.Length != 7;
            if (steps[6] < peak) { steps[6] = peak; changed = true; }
            for (int e = 1; e <= era; e++)
                if (steps[e] == 0)
                {
                    // entered unseen: assume the usual size for that stage, no later than now
                    steps[e] = Math.Max(steps[e - 1], Math.Min(steps[6], StepOf(StagePopulation[e - 1])));
                    changed = true;
                }
            if (record && changed && site.City != null) site.City.SetGrowthSteps((int[])steps.Clone());
            for (int e = era + 1; e <= 5; e++) steps[e] = Math.Max(Math.Max(steps[e - 1], steps[6]), StepOf(StagePopulation[e - 1]));
            return steps;
        }

        // The Grow calls that replay the city up to a stage: as it stood when it left that stage, as it is
        // now for its present stage, or at the usual full size for a stage still ahead.
        public static List<(int era, int population)> Plan(int[] history, int liveEra, int era)
        {
            var plan = new List<(int, int)>();
            for (int e = 0; e <= era; e++)
            {
                int from = e == 0 ? 0 : history[e];
                int to = e < era ? history[e + 1] : era == liveEra ? history[6] : era < liveEra ? history[era + 1]
                    : Math.Max(history[era], StepOf(era >= 5 ? 420000 : StagePopulation[era]));
                for (int k = from; k <= Math.Max(from, to); k++) plan.Add((e, PopulationAt(k)));
            }
            return plan;
        }

        // Any thread: replays the plan.
        public static CityViewResult Grow(CitySite citySite, string name, List<(int era, int population)> plan, CitySizes modelSizes = null, CityFacility[] facilities = null, CityGrowth existing = null, CityConstructionBook contracts = null, CityDistrictPlan planning = null, CountryMarket market = default)
        {
            var last = plan[plan.Count - 1];
            var result = new CityViewResult { Era = last.era, Population = last.population, Name = name };
            try
            {
                // Reuse only an untrimmed input graph. Otherwise the next
                // permit could change the parcel grid beneath existing shops
                // and lose the promenade cut from a retired waterfront spur.
                if(existing?.ReshapedFrontage==true)existing=null;
                if(existing==null && contracts==null && !citySite.UnwalledVillage && citySite.Style==MetropolitanStyle.Auto)
                    citySite.FoundingSizes=modelSizes??CitySizes.Default;
                var city = contracts != null ? CityGrowth.FromContracts(citySite, contracts, last.era, modelSizes) :
                    existing ?? new CityGrowth(citySite);
                if (contracts != null) result.Population = contracts.Population;
                else if (existing == null) foreach (var (e, population) in plan) city.Grow(e, population);
                if(citySite.UnwalledVillage)result.Population=city.Population;
                result.City = city; result.Layout = CityLayout.Build(city, modelSizes, facilities);
                if (existing==null) result.Layout.FinishApproaches(city);
                result.Layout.SurveyCountryPost(city,citySite.CountryClaim);
                CityAmenities.Place(city,result.Layout,modelSizes);
                if(planning!=null)
                    result.Assessment=ZoningAndLandValueEngine.Survey(city,result.Layout,planning,true,market);
            }
            catch (Exception ex) { result.Error = ex; }
            return result;
        }
    }
}
