using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    public enum CityZone : byte { Old, Palace, Grid, Mid, Industry, Slab, Cbd, Suburb, Park, Tribe, Field }

    // What stands on a lot. House, Hall, Market, Workshop and Granary are the game's culture models;
    // the rest came with the modern stages.
    public enum CityBuildingKind : byte { House, Hall, Market, Workshop, Granary, Palace, Rowhouse, Midrise, Slab, Highrise, Factory, Warehouse, Villa,
        Hut, Longhouse, Kiln, Pen, Store, Hearth, Totem,
        Barracks, ArcheryRange, StableFactory, SiegeFoundry, NavalDockyard, Airbase, TownCentre, FarmGranary, TradeMarket,
        TimberYard, Academy, Quarry, GoldMine, IronMine, FishingDock, FishingBoat, Watchtower,
        PocketPark, PublicToilet, Recreation, Eatery }

    public enum CityLandmarkKind : byte
    {
        None, DecoTower, HelixTower, SkyBridge, ForestTower, OperaHouse,
        Stadium, Observatory, CornerScreen, RailHall
    }

    public sealed class CityBuilding
    {
        public CityPoint[] Footprint; public int Storeys;
        public CityBuildingKind Kind;
        public CityLandmarkKind Landmark;
        public CityPoint Centre, Axis;      // Axis: unit vector along the width (the building's front runs along it)
        public double Width, Depth;
        // Only the founding rural workplace has a specialist role. Other
        // stores on the same street remain ordinary shops.
        public CountryTrade VillageWork=CountryTrade.None;
        public int RuralEra=-1;
        public CityFacility Facility;
        public bool DistrictWorks;
        public bool Infill { get; internal set; }
        public double EntryRun { get; internal set; }
        public bool FrontDoorReady => Infill && EntryRun>0 && Construction==0 && UpgradeJob==0 &&
            !Demolishing && Renovation==null;
        public CityPoint FrontStep => Centre-Axis.Perp*(Depth*.5);
        public double EntryShift { get; internal set; }
        public CityPoint EntryKerb => FrontStep-Axis.Perp*EntryRun+Axis*EntryShift;
        public double EntryHalfWidth => CityAmenities.Is(Kind) || Storeys>3 || CityAmenities.GroundShop(this)?1.22:.78;
        // Check the full edging, leaving only the contact seam at the
        // pavement. The same projection is used by the street mesh.
        public CityPoint[] EntryStrip(double seam=0)
        {
            if(!Infill || EntryRun<=seam || seam<0)return Array.Empty<CityPoint>();
            var edge=Axis*(EntryHalfWidth+.13);
            var a=FrontStep;
            var b=CityPoint.Lerp(EntryKerb,a,seam/EntryRun);
            return new[]{a+edge,a-edge,b-edge,b+edge};
        }

        public CityRenovation Renovation;
        // Paid parcel in the settlement ledger. Ordinary generated buildings have no contract.
        public int ContractIndex = -1, FrontageSlot = -1, Construction;
        public CityContractSource ContractSource { get; internal set; }
        // A non-zero job belongs to the current change of city plan. Its
        // phase advances 1..3 for both erection and demolition.
        public long UpgradeJob;
        public bool Demolishing;
        public int UpgradeEra=-1;

        // A small tender may spend several shifts on a single course.
        // The continuous site progress must not reset on those boundaries.
        int upgradeStart,upgradeSpan,upgradeSteps;
        public bool UpgradeActive(int phase)
        {
            int at=phase*upgradeSteps/CityUpgradeSchedule.Steps;
            return upgradeSpan>0 && at>=upgradeStart && at<upgradeStart+upgradeSpan;
        }
        public float UpgradeProgress(float fraction)=>upgradeSpan<=0?0:
            Math.Clamp((fraction*upgradeSteps-upgradeStart)/upgradeSpan,0f,1f);

        internal CityBuilding WithUpgrade(long job,int phase,bool removal,int start,int span,int steps,int era)
        {
            var site=(CityBuilding)MemberwiseClone();
            site.UpgradeJob=job;
            site.Construction=phase;
            site.Demolishing=removal;
            site.upgradeStart=start;
            site.upgradeSpan=span;
            site.upgradeSteps=steps;
            site.UpgradeEra=era;
            return site;
        }
    }

    // The ground each kind of building really covers, eaves and all (metres). The city view measures the
    // game's models for the city's culture and passes them in; the defaults stand for the tests.
    public sealed class CitySizes
    {
        public readonly double[] Width = new double[(int)CityBuildingKind.Eatery + 1], Depth = new double[(int)CityBuildingKind.Eatery + 1];
        public static readonly CitySizes Default = new CitySizes();
        public CitySizes()
        {
            Set(CityBuildingKind.Watchtower, 6.5, 6.5);
            Set(CityBuildingKind.PocketPark, 18, 16); Set(CityBuildingKind.PublicToilet, 8, 6);
            Set(CityBuildingKind.Recreation, 20, 16); Set(CityBuildingKind.Eatery, 12, 10);
            Set(CityBuildingKind.House, 9.4, 9.6); Set(CityBuildingKind.Hall, 22.4, 13.6); Set(CityBuildingKind.Market, 11.8, 8.2);
            Set(CityBuildingKind.Workshop, 10.9, 7.6); Set(CityBuildingKind.Granary, 11.2, 8.2); Set(CityBuildingKind.Hut, 8.6, 8.6);
            Set(CityBuildingKind.Longhouse, 18.4, 10.4); Set(CityBuildingKind.Kiln, 6.2, 4.4); Set(CityBuildingKind.Pen, 17.4, 13.4);
            Set(CityBuildingKind.Store, 4.4, 4.4); Set(CityBuildingKind.Hearth, 8.6, 5); Set(CityBuildingKind.Totem, 2.8, 2);
        }
        public void Set(CityBuildingKind kind, double width, double depth) { Width[(int)kind] = width; Depth[(int)kind] = depth; }
        // Kinds whose size is the model's own; the modern kinds are built to the size the layout asks for.
        public bool Fixed(CityBuildingKind kind) => Width[(int)kind] > 0;
    }

    public sealed class CityLot
    {
        public List<CityPoint> Outline; public CityZone Zone; public bool Frontage;
        // A temporary plot can outlive the public survey it came from.
        internal bool? UpgradeVillage;
        internal int? UpgradeEra;
        public readonly List<CityBuilding> Buildings = new List<CityBuilding>();
    }

    // Derived data: blocks are the faces of the street graph, lots are cut from blocks, houses depend on the zone and era.
    // Rebuilt from the graph at any time; the streets themselves never move, only what stands between them.
    public sealed partial class CityLayout
    {
        public readonly List<List<CityPoint>> Blocks = new List<List<CityPoint>>();
        // Every built-up face of the street network, street to street: the ground a map tints as "town",
        // whether or not the face could be cut into lots.
        public readonly List<List<CityPoint>> Ground = new List<List<CityPoint>>();
        public List<CityBridge> Bridges { get; private set; } = new List<CityBridge>();

        // A position on the lower road does not identify the upper lane.
        // Foot traffic and parcels use street level. Moving vehicles supply
        // their current routed edge to select the correct carriageway.
        public double BridgeHeight(CityPoint at)=>BridgeHeight(at,-1);
        public double BridgeHeight(CityPoint at,int edge)
        {
            double y=0;
            foreach(var b in Bridges)
                if(!b.Flyover || b.Edge==edge)y=Math.Max(y,b.Height(at));
            return y;
        }
        public readonly List<CityBuilding> Facilities = new List<CityBuilding>();
        public readonly List<CityLot> Lots = new List<CityLot>();
        const double MaxBlockArea = 250000;

        public static double TargetLotArea(CityZone z) => z switch
        {
            CityZone.Old => 2200, CityZone.Palace => 1e9, CityZone.Grid => 1700, CityZone.Mid => 1100, CityZone.Industry => 7000,
            CityZone.Slab => 16000, CityZone.Cbd => 2600, CityZone.Suburb => 800, _ => 1e9
        };

        [ThreadStatic] static CitySizes sizes;
        static double W(CityBuildingKind k) => sizes.Width[(int)k];
        static double D(CityBuildingKind k) => sizes.Depth[(int)k];

        public static CityLayout Build(CityGrowth city, CitySizes modelSizes = null, CityFacility[] facilities = null)
        {
            sizes = modelSizes ?? CitySizes.Default;
            city.SurveyStandingWalls();
            var g = city.Graph;
            var layout = new CityLayout { Bridges=CityBridgeSurvey.Build(g,city.Era) };
            if (city.Contracts != null)
            {
                // The same graph, insets and frontage surfaces as the regional street map.
                // Unoccupied ground has no speculative dwellings, even in a populous expedition.
                foreach (var (_, face) in Faces(g))
                {
                    if (face.Count < 3) continue;
                    var poly = new List<CityPoint>(face.Count);
                    foreach (var (node, _) in face) poly.Add(g.P(node));
                    if (CityGeometry.SignedArea(poly) < 90) continue;
                    var block = CityGeometry.Inset(poly, i => g.RoadHalfWidth(g.Edges[face[i].edge].Class) + .5);
                    if (block == null || !OnLand(city, CityGeometry.Centroid(block), block)) continue;
                    layout.Ground.Add(poly);
                    layout.Blocks.Add(block);
                }
                foreach (var building in city.Frontages)
                {
                    var plot = new CityLot { Zone = building.Kind == CityBuildingKind.Factory ? CityZone.Industry :
                        city.Era >= 4 ? CityZone.Mid : CityZone.Old, Frontage = true,
                        Outline = new List<CityPoint>(CityGeometry.Quad(building.Centre, building.Axis,
                            building.Width * .5 + 1.3, building.Depth * .5 + 1.7)) };
                    plot.Buildings.Add(building);
                    layout.Lots.Add(plot);
                }
                CityFacility.Place(city, layout, facilities);
                layout.Enclose(city);
                layout.BindFortification(city,city.Contracts.Fortification);
                return layout;
            }
            if(city.Site.UnwalledVillage)
            {
                layout.SettleVillage(city);
                layout.SurveyFarmyards(city);
                return layout;
            }
            var occupied = new Dictionary<long, List<CityPoint[]>>();
            if (city.Stockade != null) Tribe(city, layout);
            foreach (var (raw, face) in Faces(g))
            {
                var poly = new List<CityPoint>(face.Count);
                foreach (var (node, _) in face) poly.Add(g.P(node));
                double area = poly.Count >= 3 ? CityGeometry.SignedArea(poly) : 0;
                var centre = poly.Count >= 3 ? CityGeometry.Centroid(poly) : default;
                bool urban = area > 0 && city.Field.Has(centre, CityField.Urban | CityField.Core | CityField.Outer | CityField.Grid | CityField.Super);
                // inside the stockade the tribe's own plan stands (see Tribe)
                if (city.Stockade != null && area > 0 && area < MaxBlockArea && InsideTribe(city, centre)) continue;
                if (urban && area <= MaxBlockArea * 2.5) layout.Ground.Add(poly);
                if (area >= 150 && area <= MaxBlockArea && urban && CityGeometry.Contains(poly, centre))
                {
                    var block = CityGeometry.Inset(poly, i => g.RoadHalfWidth(g.Edges[face[i].edge].Class) + .5);
                    if (block == null) continue;
                    layout.Blocks.Add(block);
                    ulong h = CityRng.Hash(city.Site.Seed, (long)Math.Round(centre.X), (long)Math.Round(centre.Y));
                    var zone = ZoneAt(city, CityGeometry.Centroid(block), (h >> 11) * (1.0 / (1UL << 53)));
                    var rng = new CityRng(h ^ (ulong)city.Era);
                    if (zone == CityZone.Park || zone == CityZone.Palace)
                    {
                        var lot = new CityLot { Outline = block, Zone = zone };
                        layout.Lots.Add(lot); continue;
                    }
                    foreach (var piece in Split(block, TargetLotArea(zone), rng, 0))
                    {
                        var lot = new CityLot { Outline = piece, Zone = zone };
                        Houses(lot, rng); layout.Lots.Add(lot);
                    }
                }
                else Frontage(city, layout, raw, poly, area > 0, occupied);
            }
            PlaceCivicSeat(city,layout);
            // dead-end lanes reach into blocks without bounding them: keep their line clear of houses
            foreach (var lot in layout.Lots) lot.Buildings.RemoveAll(b => OnRoad(g, b.Footprint));
            Resolve(city, layout);
            FitStreetFronts(city,layout);
            layout.RetainCivicSites(city);
            if(city.Site.Style!=MetropolitanStyle.Auto && city.Era>=4)
                foreach(var lot in layout.Lots)
                    lot.Buildings.RemoveAll(b=>ObstructsMonument(city,b.Footprint));
            CityFacility.Place(city, layout, facilities);
            layout.Enclose(city);
            CityLandmarkPlanner.Place(city,layout);
            layout.SurveyHeritage(city);
            return layout;
        }

        static bool Special(CityBuildingKind k) => k == CityBuildingKind.Palace || k == CityBuildingKind.Longhouse || k == CityBuildingKind.Hall ||
            k == CityBuildingKind.Hearth || k == CityBuildingKind.Totem || k == CityBuildingKind.Highrise;

        // Clearance a building keeps from a wall line: the wall's own half thickness and room to walk behind it.
        public static double WallClearance(CityWall wall) => wall.Era == 0 ? 1.4 : 2.8;

        internal static bool OnLand(CityGrowth city,CityPoint centre,IReadOnlyList<CityPoint> corners)
        {
            var terrain=city.Graph.Survey ?? city.Site.Terrain;
            if(terrain==null) return true;
            bool Dry(CityPoint p)=>!terrain.IsWater(p.X,p.Y) && !terrain.IsSteep(p.X,p.Y);
            if(!Dry(centre)) return false;
            for(int i=0;i<corners.Count;i++)
            {
                var a=corners[i]; var b=corners[(i+1)%corners.Count];
                int n=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/4));
                for(int k=0;k<n;k++) if(!Dry(CityPoint.Lerp(a,b,(double)k/n))) return false;
            }
            return true;
        }

        // Some outer survey cells span a full 40 metres. The graph
        // knows the two actual banks, even if the coarse planning field
        // reports uninterrupted dry land. Never pave across the channel.
        public static bool GroundOnBank(CityGrowth city,IReadOnlyList<CityPoint> shape)
        {
            var survey=city.Graph.Survey;
            if(survey==null || shape.Count<3)return true;
            var p=CityGeometry.Centroid(shape);
            if(survey.IsWater(p.X,p.Y))return false;
            for(int k=0;k<shape.Count;k++)
            {
                var a=shape[k];var b=shape[(k+1)%shape.Count];
                int n=Math.Max(1,(int)Math.Ceiling((b-a).Length/2.0));
                for(int i=0;i<n;i++)
                {
                    var q=CityPoint.Lerp(a,b,(double)i/n);
                    if(survey.IsWater(q.X,q.Y))return false;
                }
            }
            return true;
        }

        // An empty reservation out on an open frontage remains meadow.
        // Do not cast a whole factory apron until a tenant occupies it.
        public static bool HasYard(CityLot lot) => !lot.Frontage || lot.Buildings.Count>0 ||
            lot.Zone==CityZone.Park || lot.Zone==CityZone.Field || lot.Zone==CityZone.Tribe;

        // Does a footprint touch a standing wall or stockade?
        public static bool OnWall(CityGrowth city, IReadOnlyList<CityPoint> fp)
        {
            if(city.StandingMasonry?.Occupies(fp)==true)return true;
            bool bounded=false;
            double left=double.MaxValue,right=double.MinValue,bottom=double.MaxValue,top=double.MinValue;
            foreach (var wall in city.Walls)
            {
                if (wall.Demolished || wall.Outline == null) continue;
                // A wall outside the footprint's padded bounds can neither
                // cross an edge nor approach any corner or wall endpoint.
                if(!bounded)
                {
                    for(int k=0;k<fp.Count;k++)
                    {
                        var p=fp[k];
                        left=Math.Min(left,p.X);right=Math.Max(right,p.X);
                        bottom=Math.Min(bottom,p.Y);top=Math.Max(top,p.Y);
                    }
                    bounded=true;
                }
                double clear = WallClearance(wall);
                double x0=left-clear,x1=right+clear,y0=bottom-clear,y1=top+clear;
                for (int i = 0; i < wall.Outline.Count; i++)
                {
                    CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                    if(a.X<x0 && b.X<x0 || a.X>x1 && b.X>x1 || a.Y<y0 && b.Y<y0 || a.Y>y1 && b.Y>y1)continue;
                    for(int k=0;k<fp.Count;k++) if (CityGeometry.SegmentDistance(fp[k], a, b, out _) < clear) return true;
                    for (int k = 0; k < fp.Count; k++)
                        if (CityGeometry.Intersect(a, b, fp[k], fp[(k + 1) % fp.Count], out _, out _)) return true;
                    for(int k=0;k<fp.Count;k++)
                        if (CityGeometry.SegmentDistance(a,fp[k],fp[(k+1)%fp.Count],out _) < clear) return true;
                }
            }
            return false;
        }

        // Nothing stands in a wall, and no two buildings of different lots stand in each other: the grander
        // building stays, the later one goes. Check within a lot without extra margin so terraces may touch.
        static void Resolve(CityGrowth city, CityLayout layout)
        {
            const double cell = 90;
            var placed = new Dictionary<long, List<(CityPoint[] quad, int lot, CityPoint[] footprint)>>();
            bool Clash(CityBuilding b, int lot, CityPoint[] quad)
            {
                int ci = (int)Math.Floor(b.Centre.X / cell), cj = (int)Math.Floor(b.Centre.Y / cell);
                for (int i = ci - 1; i <= ci + 1; i++)
                    for (int j = cj - 1; j <= cj + 1; j++)
                        if (placed.TryGetValue(((long)i << 32) ^ (uint)j, out var list))
                            foreach (var other in list)
                                if (other.lot == lot ? CityGeometry.ConvexOverlap(b.Footprint,other.footprint) : CityGeometry.ConvexOverlap(quad, other.quad)) return true;
                return false;
            }
            var remove = new HashSet<CityBuilding>();
            for (int pass = 0; pass < 2; pass++)
                for (int l = 0; l < layout.Lots.Count; l++)
                    foreach (var b in layout.Lots[l].Buildings)
                    {
                        if (Special(b.Kind) != (pass == 0)) continue;
                        // modern buildings carry eaves, balconies and canopies a little beyond the size asked for
                        double margin = sizes.Fixed(b.Kind) ? .15 : 1.0;
                        var quad = CityGeometry.Quad(b.Centre, b.Axis, b.Width / 2 + margin, b.Depth / 2 + margin);
                        if (!OnLand(city,b.Centre,quad) || OnWall(city, b.Footprint) || Clash(b, l, quad)) { remove.Add(b); continue; }
                        long key = ((long)(int)Math.Floor(b.Centre.X / cell) << 32) ^ (uint)(int)Math.Floor(b.Centre.Y / cell);
                        if (!placed.TryGetValue(key, out var mine)) placed[key] = mine = new List<(CityPoint[], int, CityPoint[])>();
                        mine.Add((quad, l, b.Footprint));
                    }
            if (remove.Count > 0)
            {
                Predicate<CityBuilding> discarded=remove.Contains;
                foreach (var lot in layout.Lots) lot.Buildings.RemoveAll(discarded);
            }
        }

        static bool InsideTribe(CityGrowth city, CityPoint p)
        {
            if (CityGeometry.Contains(city.Stockade, p)) return true;
            foreach (var h in city.Hamlets) if (CityPoint.Distance(h.Centre, p) < h.Radius + 2) return true;
            return false;
        }

        // The tribe inside its stockade: the great house on the open ground, huts in two rings with their doors
        // to the middle, stores on stilts, kilns by the fence, pens and plots outside.
        static void Tribe(CityGrowth city, CityLayout layout)
        {
            var c = city.Site.Centre; double r = city.StockadeRadius; var g = city.Graph;
            var lot = new CityLot { Outline = city.Stockade, Zone = CityZone.Tribe };
            layout.Lots.Add(lot);
            bool Free(CityPoint p, double clear)
            {
                if (city.Field.IsBlocked(p) || !CityGeometry.Contains(city.Stockade, p)) return false;
                foreach (int id in g.Nearby(p, p, clear + 12))
                {
                    var e = g.Edges[id];
                    if (e.Class == StreetClass.Trunk && CityGeometry.SegmentDistance(p, g.PA(e), g.PB(e), out _) < clear + g.RoadHalfWidth(e.Class)) return false;
                }
                return true;
            }
            // the great house stands at the edge of the open ground, in the widest gap between the tracks, facing the middle
            var bearings = new List<double>();
            foreach (var t in city.Site.Trunks) if (t.Length > 1) bearings.Add((t[1] - t[0]).Angle);
            bearings.Sort();
            double gapMid = -Math.PI / 2, widest = -1;
            for (int i = 0; i < bearings.Count; i++)
            {
                double next = i + 1 < bearings.Count ? bearings[i + 1] : bearings[0] + 2 * Math.PI;
                if (next - bearings[i] > widest) { widest = next - bearings[i]; gapMid = (next + bearings[i]) / 2; }
            }
            var great = c + CityPoint.FromAngle(gapMid, r * .41);
            lot.Buildings.Add(Make(CityBuildingKind.Longhouse, great, (c - great).Normalized.Perp, 17, 9, 1));
            // the fire the tribe gathers round, and its pole, on the open ground before the great house
            lot.Buildings.Add(Make(CityBuildingKind.Hearth, c + CityPoint.FromAngle(gapMid, r * .17), (c - great).Normalized.Perp, 4, 4, 1));
            lot.Buildings.Add(Make(CityBuildingKind.Totem, c + CityPoint.FromAngle(gapMid, r * .28), (c - great).Normalized.Perp, 2, 2, 1));
            int index = 0;
            foreach (var (share, spacing) in new[] { (.4, 10.5), (.64, 11.0), (.88, 11.5) })
            {
                double radius = r * share; int n = Math.Max(6, (int)(2 * Math.PI * radius / spacing));
                for (int i = 0; i < n; i++, index++)
                {
                    double a = 2 * Math.PI * (i + (share > .5 && share < .8 ? .5 : 0)) / n;
                    var p = c + CityPoint.FromAngle(a, radius);
                    if (!Free(p, W(CityBuildingKind.Hut) * .6) || CityPoint.Distance(p, great) < W(CityBuildingKind.Longhouse) * .5 + W(CityBuildingKind.Hut) * .7) continue;
                    // every ninth place in the outer ring is a store on stilts, two are kilns
                    var kind = share > .8 && index % 9 == 4 ? CityBuildingKind.Store : share > .8 && index % 17 == 8 ? CityBuildingKind.Kiln : CityBuildingKind.Hut;
                    var inward = (c - p).Normalized;
                    lot.Buildings.Add(Make(kind, p, inward.Perp, kind == CityBuildingKind.Hut ? 7 : 5, kind == CityBuildingKind.Hut ? 7 : 5, 1));
                }
            }
            // daughter hamlets: one ring of huts round a small open ground, a store or two
            foreach (var h in city.Hamlets)
            {
                var ground = new CityLot { Outline = h.Outline, Zone = CityZone.Tribe };
                layout.Lots.Add(ground);
                int n = Math.Max(6, (int)(2 * Math.PI * h.Radius * .74 / 10.5));
                for (int i = 0; i < n; i++, index++)
                {
                    var p = h.Centre + CityPoint.FromAngle(2 * Math.PI * i / n, h.Radius * .74);
                    if (city.Field.IsBlocked(p) || CityPoint.Distance(p, h.Gate) < 9) continue;
                    var inward = (h.Centre - p).Normalized;
                    var kind = index % 8 == 3 ? CityBuildingKind.Store : CityBuildingKind.Hut;
                    ground.Buildings.Add(Make(kind, p, inward.Perp, kind == CityBuildingKind.Hut ? 7 : 5, kind == CityBuildingKind.Hut ? 7 : 5, 1));
                }
                ground.Buildings.Add(Make(CityBuildingKind.Hearth, h.Centre + (h.Centre - h.Gate).Normalized * (h.Radius * .1), new CityPoint(1, 0), 4, 4, 1));
            }
            // outside the fence: pens by the gates and a patchwork of plots
            for (int k = 0; k < 14; k++)
            {
                double a = 2 * Math.PI * (k + .5) / 14;
                var dir = CityPoint.FromAngle(a); var p = c + dir * (r + (k % 3 == 0 ? 26 : 48));
                bool clear = !city.Field.IsBlocked(p) && !city.Field.IsBlocked(p + dir * 25) && !city.Field.IsBlocked(p - dir.Perp * 25) && !city.Field.IsBlocked(p + dir.Perp * 25);
                foreach (int id in g.Nearby(p, p, 45))
                    if (CityGeometry.SegmentDistance(p, g.PA(g.Edges[id]), g.PB(g.Edges[id]), out _) < 34) clear = false;
                foreach (var h in city.Hamlets) if (CityPoint.Distance(h.Centre, p) < h.Radius + 40) clear = false;
                if (!clear) continue;
                if (k % 3 == 0) { var pen = new CityLot { Outline = new List<CityPoint>(CityGeometry.Quad(p, dir.Perp, 9, 7)), Zone = CityZone.Tribe, Frontage = true }; pen.Buildings.Add(Make(CityBuildingKind.Pen, p, dir.Perp, 18, 14, 1)); layout.Lots.Add(pen); }
                else layout.Lots.Add(new CityLot { Outline = new List<CityPoint>(CityGeometry.Quad(p, dir.Perp, 26 + k % 2 * 8, 19)), Zone = CityZone.Field });
            }
        }

        public const double FieldVerge=.84;
        public static bool OnRoad(CityStreetGraph g, CityPoint[] fp,double verge=.12)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in fp) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
            if(g.PassengerTerminal?.Occupies(fp,minX,minY,maxX,maxY,verge)==true)return true;
            foreach (int id in g.Nearby(new CityPoint(minX, minY), new CityPoint(maxX, maxY), 20))
            {
                var e = g.Edges[id];
                var a=g.PA(e); var b=g.PB(e);
                double clearance=g.PavedHalfWidth(e.Class)+verge;
                if (Math.Min(a.X,b.X)>maxX+clearance || Math.Min(a.Y,b.Y)>maxY+clearance ||
                    Math.Max(a.X,b.X)<minX-clearance || Math.Max(a.Y,b.Y)<minY-clearance) continue;
                if (CityGeometry.TouchesParcel(a,b,clearance,fp)) return true;
            }
            return false;
        }

        // Faces of the planar graph with their boundary edges, counter-clockwise, stubs removed.
        public static List<(List<(int node, int edge)> raw, List<(int node, int edge)> clean)> Faces(CityStreetGraph g)
        {
            var outgoing = new Dictionary<int, List<(double angle, int edge, int to)>>();
            foreach (var e in g.Edges)
            {
                if (!e.Alive) continue;
                Add(e.A, e.B, e.Id); Add(e.B, e.A, e.Id);
            }
            void Add(int from, int to, int edge)
            {
                if (!outgoing.TryGetValue(from, out var list)) outgoing[from] = list = new List<(double, int, int)>();
                list.Add(((g.P(to) - g.P(from)).Angle, edge, to));
            }
            foreach (var list in outgoing.Values) list.Sort((a, b) => a.angle != b.angle ? a.angle.CompareTo(b.angle) : a.edge.CompareTo(b.edge));
            var visited = new HashSet<long>();
            var faces = new List<(List<(int node, int edge)>, List<(int node, int edge)>)>();
            var nodes = new List<int>(outgoing.Keys); nodes.Sort();
            foreach (int start in nodes)
                foreach (var first in outgoing[start])
                {
                    long key0 = (long)first.edge * 2 + (g.Edges[first.edge].A == start ? 0 : 1);
                    if (visited.Contains(key0)) continue;
                    var cycle = new List<(int node, int edge)>();
                    int u = start; var h = first; int guard = 0;
                    while (guard++ < 20000)
                    {
                        long key = (long)h.edge * 2 + (g.Edges[h.edge].A == u ? 0 : 1);
                        if (!visited.Add(key)) break;
                        cycle.Add((u, h.edge));
                        int v = h.to; var list = outgoing[v];
                        int back = list.FindIndex(x => x.edge == h.edge && x.to == u);
                        var next = list[(back - 1 + list.Count) % list.Count];
                        u = v; h = next;
                    }
                    // drop dead-end stubs (an edge walked out and straight back)
                    var stack = new List<(int node, int edge)>();
                    foreach (var step in cycle)
                    {
                        if (stack.Count > 0 && stack[stack.Count - 1].edge == step.edge) { stack.RemoveAt(stack.Count - 1); continue; }
                        stack.Add(step);
                    }
                    while (stack.Count > 1 && stack[0].edge == stack[stack.Count - 1].edge) { stack.RemoveAt(stack.Count - 1); stack.RemoveAt(0); }
                    if (stack.Count < 3) stack.Clear();
                    faces.Add((cycle, stack));
                }
            return faces;
        }

        public static CityZone ZoneAt(CityGrowth c, CityPoint p, double redevelop)
        {
            int era = c.Era; var f = c.Field;
            bool core = f.Has(p, CityField.Core), outer = f.Has(p, CityField.Outer);
            if (c.Palace != null && era >= 2 && CityGeometry.Contains(c.Palace, p)) return era >= 5 && c.Site.Style==MetropolitanStyle.Auto ? CityZone.Park : CityZone.Palace;
            if ((era>=5 || era>=4 && c.Site.Style!=MetropolitanStyle.Auto) && f.Has(p, CityField.Park)) return CityZone.Park;
            if (c.IsHistoric(p)) return CityZone.Old;
            if (c.IsBusinessCentre(p)) return CityZone.Cbd;
            if (era >= 4 && f.Has(p, CityField.Industry) && !core && !outer) return CityZone.Industry;
            if (era >= 5 && !core && CityPoint.Distance(p, c.CbdCentre) < c.CbdRadius) return CityZone.Cbd;
            if (era >= 4 && f.Has(p, CityField.Grid)) return era >= 5 && redevelop < .45 ? CityZone.Mid : CityZone.Grid;
            if (era >= 5 && f.Has(p, CityField.Super)) return CityZone.Slab;
            if (era >= 5 && !f.Has(p, CityField.Ring)) return CityZone.Suburb;
            if (era >= 5 && outer && !core && redevelop < .45) return CityZone.Mid;
            if (era >= 4 && !core && !outer) return CityZone.Mid;
            return CityZone.Old;
        }

        static IEnumerable<List<CityPoint>> Split(List<CityPoint> poly, double target, CityRng rng, int depth)
        {
            double area = Math.Abs(CityGeometry.SignedArea(poly));
            if (area < target * 1.7 || depth > 14) { yield return poly; yield break; }
            CityGeometry.OrientedBox(poly, out var origin, out var axis, out _, out double longSide, out _);
            var m = origin + axis * (longSide * rng.Range(.4, .6));
            foreach (var half in new[] { CityGeometry.ClipHalfPlane(poly, m, axis), CityGeometry.ClipHalfPlane(poly, m, axis * -1) })
                if (half.Count >= 3 && Math.Abs(CityGeometry.SignedArea(half)) > 30)
                    foreach (var piece in Split(half, target, rng, depth + 1)) yield return piece;
        }

        // Houses along the streets of open land and of big blocks. The face of a half-edge is on its left,
        // so this works for holes and for the open land outside the city as well (bounded == false).
        static void Frontage(CityGrowth city, CityLayout layout, List<(int node, int edge)> face, List<CityPoint> poly, bool bounded, Dictionary<long, List<CityPoint[]>> occupied)
        {
            var g = city.Graph;
            if (city.Era <= 0) return;   // a tribe builds nothing along the tracks
            for (int i = 0; i < face.Count; i++)
            {
                var e = g.Edges[face[i].edge];
                if (e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway) continue;
                CityPoint a = g.P(face[i].node), b = g.P(face[(i + 1) % face.Count].node);
                if (city.Stockade != null && InsideTribe(city, CityPoint.Lerp(a, b, .5))) continue;
                double len = CityPoint.Distance(a, b);
                if (len < 30 || !city.Field.Has(CityPoint.Lerp(a, b, .5), CityField.Urban)) continue;
                CityPoint t = (b - a).Normalized, n = t.Perp;
                var zone = ZoneAt(city, CityPoint.Lerp(a, b, .5) + n * 25, 1);
                if (zone == CityZone.Park || zone == CityZone.Palace) continue;
                double width = zone == CityZone.Industry ? 40 : zone == CityZone.Suburb ? 20 : zone == CityZone.Old ? 12 : 18;
                double depth = zone == CityZone.Industry ? 60 : zone == CityZone.Suburb ? 30 : 24;
                double hw = g.RoadHalfWidth(e.Class) + .5;
                var rng = new CityRng(CityRng.Hash(city.Site.Seed, face[i].edge, city.Era));
                for (double s = 8; s + width + 8 <= len; s += width + .6)
                {
                    var centre = a + t * (s + width / 2) + n * (hw + depth / 2);
                    if (city.Field.IsBlocked(centre)) continue;
                    var quad = CityGeometry.Quad(centre, t, width / 2, depth / 2);
                    if (poly.Count >= 3 && (bounded ? !CityGeometry.ContainsQuad(poly, quad) : Outside(poly, quad))) continue;
                    if (Crowded(occupied, quad) || OnWall(city, quad)) continue;
                    if (city.Stockade != null) { bool inTribe = false; foreach (var corner in quad) inTribe |= InsideTribe(city, corner); if (inTribe) continue; }
                    var lot = new CityLot { Outline = new List<CityPoint>(quad), Zone = zone, Frontage = true };
                    Houses(lot, rng); layout.Lots.Add(lot);
                }
            }
        }

        static bool Outside(List<CityPoint> poly, CityPoint[] quad)
        {
            foreach (var c in quad) if (CityGeometry.Contains(poly, c)) return true;
            for (int i = 0; i < poly.Count; i++)
                for (int k = 0; k < 4; k++)
                    if (CityGeometry.Intersect(poly[i], poly[(i + 1) % poly.Count], quad[k], quad[(k + 1) % 4], out _, out _)) return true;
            return false;
        }

        // Frontage lots from neighbouring streets must not overlap.
        static bool Crowded(Dictionary<long, List<CityPoint[]>> occupied, CityPoint[] quad)
        {
            var c = (quad[0] + quad[2]) * .5;
            int ci = (int)Math.Floor(c.X / 80), cj = (int)Math.Floor(c.Y / 80);
            for (int i = ci - 1; i <= ci + 1; i++)
                for (int j = cj - 1; j <= cj + 1; j++)
                    if (occupied.TryGetValue(((long)i << 32) ^ (uint)j, out var list))
                        foreach (var other in list) if (CityGeometry.ConvexOverlap(quad, other, .3)) return true;
            long key = ((long)ci << 32) ^ (uint)cj;
            if (!occupied.TryGetValue(key, out var mine)) occupied[key] = mine = new List<CityPoint[]>();
            mine.Add(quad);
            return false;
        }

        // Real sizes in metres of what stands on a lot. The old-town kinds are the game's own models
        // (drawn three times their "town metre" size in the city view); the modern kinds are sized here.
        public const double HouseWidth = 10.2, HouseDepth = 9.9, HallWidth = 23, HallDepth = 14;

        static CityBuilding Make(CityBuildingKind kind, CityPoint centre, CityPoint axis, double w, double d, int storeys)
        {
            // the models of the old town and the tribe have their own size; the footprint is what they really cover
            if (sizes.Fixed(kind)) { w = W(kind); d = D(kind); }
            return FitPlot(kind,centre,axis,w,d,storeys);
        }

        // An existing civic lot sets the usable envelope. Both street and
        // panorama models are fitted to this footprint, including the hall
        // installed in an old palace plot after a change of government.
        static CityBuilding FitPlot(CityBuildingKind kind, CityPoint centre, CityPoint axis, double w, double d, int storeys)
        {
            return new CityBuilding { Kind = kind, Centre = centre, Axis = axis, Width = w, Depth = d, Storeys = storeys, Footprint = CityGeometry.Quad(centre, axis, w / 2, d / 2) };
        }

        // Rows of the old town's houses across a lot, each building taking the room its own model needs.
        static int PackRows(CityLot lot, IReadOnlyList<CityPoint> inside, Func<CityBuildingKind> kind, double gapAlong, double gapAcross, CityBuilding keepClear)
        {
            if (inside == null || inside.Count < 3) return 0;
            CityGeometry.OrientedBox(inside, out var origin, out var axis, out var side, out double l, out double s);
            double row = Math.Max(Math.Max(D(CityBuildingKind.House), D(CityBuildingKind.Market)), Math.Max(D(CityBuildingKind.Workshop), D(CityBuildingKind.Granary)));
            int nv = (int)Math.Floor((s + gapAcross) / (row + gapAcross));
            if (nv < 1) return 0;
            double v0 = (s - (nv * row + (nv - 1) * gapAcross)) / 2;
            int made = 0;
            for (int j = 0; j < nv; j++)
            {
                double x = gapAlong;
                while (x < l)
                {
                    var k = kind(); double w = W(k), d = D(k);
                    if (x + w > l) { k = CityBuildingKind.House; w = W(k); d = D(k); if (x + w > l) break; }
                    var c = origin + axis * (x + w / 2) + side * (v0 + j * (row + gapAcross) + row / 2);
                    var b = Make(k, c, j % 2 == 0 ? axis : axis * -1, w, d, 1);
                    bool clear = CityGeometry.ContainsQuad(inside, b.Footprint);
                    if (clear && keepClear != null && Math.Abs(CityPoint.Dot(c - keepClear.Centre, keepClear.Axis)) < (keepClear.Width + w) / 2 + 2 &&
                        Math.Abs(CityPoint.Dot(c - keepClear.Centre, keepClear.Axis.Perp)) < (keepClear.Depth + d) / 2 + 2) clear = false;
                    if (!clear) { x += 2.5; continue; }
                    lot.Buildings.Add(b); made++;
                    x += w + gapAlong;
                }
            }
            return made;
        }

        // Rows of equal buildings across a lot, along its long side; alternate rows face opposite ways.
        static int Pack(CityLot lot, IReadOnlyList<CityPoint> inside, double w, double d, double gapAlong, double gapAcross, Func<CityBuildingKind> kind, Func<int> storeys, CityBuilding keepClear = null)
        {
            if (inside == null || inside.Count < 3) return 0;
            CityGeometry.OrientedBox(inside, out var origin, out var axis, out var side, out double l, out double s);
            int nu = (int)Math.Floor((l + gapAlong) / (w + gapAlong)), nv = (int)Math.Floor((s + gapAcross) / (d + gapAcross));
            if (nu < 1 || nv < 1) return 0;
            double u0 = (l - (nu * w + (nu - 1) * gapAlong)) / 2, v0 = (s - (nv * d + (nv - 1) * gapAcross)) / 2;
            int made = 0;
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    var c = origin + axis * (u0 + i * (w + gapAlong) + w / 2) + side * (v0 + j * (d + gapAcross) + d / 2);
                    var b = Make(kind(), c, j % 2 == 0 ? axis : axis * -1, w, d, storeys());
                    if (!CityGeometry.ContainsQuad(inside, b.Footprint)) continue;
                    if (keepClear != null && Math.Abs(CityPoint.Dot(c - keepClear.Centre, keepClear.Axis)) < (keepClear.Width + w) / 2 + 2 &&
                        Math.Abs(CityPoint.Dot(c - keepClear.Centre, keepClear.Axis.Perp)) < (keepClear.Depth + d) / 2 + 2) continue;
                    lot.Buildings.Add(b); made++;
                }
            return made;
        }

        static void Houses(CityLot lot, CityRng rng)
        {
            var o = lot.Outline;
            var c = CityGeometry.Centroid(o);
            CityGeometry.OrientedBox(o, out _, out var axis, out _, out double l, out double s);
            switch (lot.Zone)
            {
                case CityZone.Old:
                {
                    // a compound: rows of houses, now and then with a hall (ward office, temple, guild) in the middle
                    var inside = CityGeometry.Inset(o, _ => 1);
                    CityBuilding hall = null;
                    if (rng.NextDouble() < .14 && inside != null)
                    {
                        hall = Make(CityBuildingKind.Hall, c, axis, HallWidth, HallDepth, 1);
                        if (CityGeometry.ContainsQuad(inside, hall.Footprint)) lot.Buildings.Add(hall); else hall = null;
                    }
                    CityBuildingKind Trade()
                    {
                        double r = rng.NextDouble();
                        return r < .84 ? CityBuildingKind.House : r < .90 ? CityBuildingKind.Workshop : r < .95 ? CityBuildingKind.Market : CityBuildingKind.Granary;
                    }
                    if (PackRows(lot, inside, Trade, .9, 1.4, hall) == 0 && hall == null)
                    {
                        var one = Make(CityBuildingKind.House, c, axis, 0, 0, 1);
                        if (CityGeometry.ContainsQuad(o, one.Footprint)) lot.Buildings.Add(one);
                    }
                    break;
                }
                case CityZone.Grid:
                    // terraces: houses joined side by side, gardens between the rows
                    if (Pack(lot, CityGeometry.Inset(o, _ => 2), 8, 12, 0, 7, () => CityBuildingKind.Rowhouse, () => 3) == 0)
                        PackRows(lot, CityGeometry.Inset(o, _ => 1), () => CityBuildingKind.House, 1, 1.5, null);
                    break;
                case CityZone.Mid:
                {
                    var inside = CityGeometry.Inset(o, _ => 3);
                    double w = Math.Max(16, Math.Min(40, Math.Floor((l - 6) / 8) * 8));
                    if (Pack(lot, inside, w, 14, 6, 10, () => CityBuildingKind.Midrise, () => 5 + (int)(rng.NextDouble() * 3)) == 0 &&
                        Pack(lot, inside, 16, 12, 4, 6, () => CityBuildingKind.Midrise, () => 4 + (int)(rng.NextDouble() * 2)) == 0)
                        PackRows(lot, CityGeometry.Inset(o, _ => 1), () => CityBuildingKind.House, 1, 1.5, null);
                    break;
                }
                case CityZone.Industry:
                {
                    var inside = CityGeometry.Inset(o, _ => 6);
                    if (Pack(lot, inside, 60, 36, 14, 14, () => CityBuildingKind.Factory, () => 1 + (int)(rng.NextDouble() * 2)) == 0 &&
                        Pack(lot, inside, 36, 22, 10, 10, () => rng.NextDouble() < .5 ? CityBuildingKind.Warehouse : CityBuildingKind.Factory, () => 1) == 0)
                        Pack(lot, CityGeometry.Inset(o, _ => 2), 20, 12, 4, 4, () => CityBuildingKind.Warehouse, () => 1);
                    break;
                }
                case CityZone.Cbd:
                {
                    var inside = CityGeometry.Inset(o, _ => 5);
                    bool placed = false;
                    foreach (double side in new[] { 28 + 4 * Math.Floor(rng.NextDouble() * 6), 24.0, 20.0 })
                    {
                        var tower = Make(CityBuildingKind.Highrise, c, new CityPoint(1, 0), side, side, side >= 28 ? 25 + (int)(rng.NextDouble() * 35) : 14 + (int)(rng.NextDouble() * 10));
                        if (inside == null || !CityGeometry.ContainsQuad(inside, tower.Footprint)) continue;
                        lot.Buildings.Add(tower); placed = true; break;
                    }
                    if (!placed) Pack(lot, CityGeometry.Inset(o, _ => 3), 16, 12, 4, 6, () => CityBuildingKind.Midrise, () => 6 + (int)(rng.NextDouble() * 4));
                    break;
                }
                case CityZone.Suburb:
                {
                    var villa = Make(CityBuildingKind.Villa, c, axis, 11, 9, 2);
                    if (CityGeometry.ContainsQuad(o, villa.Footprint)) lot.Buildings.Add(villa);
                    break;
                }
                case CityZone.Slab: Slabs(lot, rng); break;
            }
        }

        // Residential compounds: parallel slab blocks facing (close to) south, point towers where slabs do not fit.
        static void Slabs(CityLot lot, CityRng rng)
        {
            var inner = CityGeometry.Inset(lot.Outline, _ => 5);
            if (inner == null) return;
            CityGeometry.OrientedBox(inner, out _, out var axis, out _, out _, out _);
            double angle = Math.IEEERemainder(axis.Angle, Math.PI);
            if (Math.Abs(angle) > Math.PI / 2) angle -= Math.Sign(angle) * Math.PI;
            if (Math.Abs(angle) > 35 * Math.PI / 180) angle = Math.Abs(angle) > Math.PI / 4 ? angle - Math.Sign(angle) * Math.PI / 2 : angle;
            if (Math.Abs(angle) > 35 * Math.PI / 180) angle = 0;
            CityPoint u = CityPoint.FromAngle(angle), v = u.Perp;
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var p in inner) { double a = CityPoint.Dot(p, u), b = CityPoint.Dot(p, v); minU = Math.Min(minU, a); maxU = Math.Max(maxU, a); minV = Math.Min(minV, b); maxV = Math.Max(maxV, b); }
            int storeys = 11 + (int)(rng.NextDouble() * 8);
            foreach (var (w, d, gu, gv) in new[] { (40.0, 12.0, 47.0, 29.0), (16.0, 16.0, 26.0, 26.0) })
            {
                int earlier = lot.Buildings.Count;   // what the pass before set out
                for (double b = minV + 4; b + d < maxV; b += gv)
                    for (double a = minU + 4; a + w < maxU; a += gu)
                    {
                        var slab = Make(CityBuildingKind.Slab, u * (a + w / 2) + v * (b + d / 2), u, w, d, storeys);
                        if (!CityGeometry.ContainsQuad(inner, slab.Footprint)) continue;
                        // point blocks only fill the gaps the slabs left
                        bool taken = false;
                        var around = CityGeometry.Quad(slab.Centre, slab.Axis, w / 2 + 5, d / 2 + 5);
                        for (int k = 0; k < earlier && !taken; k++) taken = CityGeometry.ConvexOverlap(around, lot.Buildings[k].Footprint);
                        if (!taken) lot.Buildings.Add(slab);
                    }
                if (lot.Buildings.Count >= 3) break;
            }
        }
    }

    public struct CityMetricsReport
    {
        public int Junctions, DeadEnds; public double DeadEndShare, MeanDegree, OrientationEntropy, StreetLength;
        public override string ToString() => $"junctions {Junctions}, dead ends {DeadEndShare:P0}, mean degree {MeanDegree:0.00}, orientation entropy {OrientationEntropy:0.00}, street km {StreetLength / 1000:0.0}";
    }

    // Street-network statistics used to check the growth against real cities (Boeing 2019 orientation entropy etc.).
    public static class CityMetrics
    {
        public static CityMetricsReport Measure(CityStreetGraph g, Func<CityPoint, bool> region = null)
        {
            var r = new CityMetricsReport();
            var bins = new double[36];
            var degree = new Dictionary<int, int>();
            foreach (var e in g.Edges)
            {
                if (!e.Alive || e.Class > StreetClass.Arterial) continue;
                CityPoint a = g.PA(e), b = g.PB(e);
                if (region != null && !region(CityPoint.Lerp(a, b, .5))) continue;
                double len = CityPoint.Distance(a, b); r.StreetLength += len;
                double ang = (b - a).Angle;
                foreach (double x in new[] { ang, ang + Math.PI })
                {
                    double deg = (x * 180 / Math.PI % 360 + 360) % 360;
                    bins[(int)(deg / 10) % 36] += len;
                }
                degree[e.A] = degree.TryGetValue(e.A, out int da) ? da + 1 : 1;
                degree[e.B] = degree.TryGetValue(e.B, out int db) ? db + 1 : 1;
            }
            double total = 0; foreach (double v in bins) total += v;
            foreach (double v in bins) if (v > 0) { double p = v / total; r.OrientationEntropy -= p * Math.Log(p); }
            int sum = 0;
            foreach (var kv in degree)
            {
                int d = g.Degree(kv.Key); if (d == 2) continue;
                r.Junctions++; sum += d; if (d == 1) r.DeadEnds++;
            }
            r.DeadEndShare = r.Junctions == 0 ? 0 : (double)r.DeadEnds / r.Junctions;
            r.MeanDegree = r.Junctions == 0 ? 0 : (double)sum / r.Junctions;
            return r;
        }
    }
}
