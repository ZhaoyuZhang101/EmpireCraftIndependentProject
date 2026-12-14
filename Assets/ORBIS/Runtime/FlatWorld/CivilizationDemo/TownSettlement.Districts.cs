using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum TownDistrict { MainStreet, Civic, Housing, Trade, Production, Farming, Defence, CropSoil, Outside, Education }

    internal readonly struct TownStreet
    {
        internal readonly TownDistrict Use;
        internal readonly float HalfWidth;
        internal readonly Vector2[] Points;
        internal TownStreet(TownDistrict use, float width, params Vector2[] points)
        { Use = use; HalfWidth = width; Points = points; }
    }

    internal sealed partial class TownSettlement
    {
        internal byte LayoutPlan { get; private set; }
        internal static bool ValidLayoutPlan(byte plan) => plan <= 2;
        static byte ChoosePlan(int settlementKey) => EmpireCraft.Core.CityGatheringSites.OpeningLayoutPlan(settlementKey);

        TownStreet[] streets;
        TownSite namedSite;
        string namedLanguage;
        string[] districtNames;
        internal TownStreet[] Streets => streets ??= MakeStreets();

        internal void RestoreLayout(bool established, byte plan)
        {
            if (!ValidLayoutPlan(plan)) throw new ArgumentOutOfRangeException(nameof(plan));
            establishedLayout = established;
            LayoutPlan = plan;
            streets = null; districtNames = null;
            Lots = MakeLots(established, plan, pioneerLayout, out var field);
            Beds = new[] { new CropBed(field + Vector2.left * 1.30f), new CropBed(field), new CropBed(field + Vector2.right * 1.30f) };
            granaryIndex = Array.FindIndex(Lots, lot => lot.Kind == TownBuildingKind.Granary);
            HallLotIndex = Array.FindIndex(Lots, lot => lot.Kind == TownBuildingKind.Hall);
            for (int i = 0; i < Completed && i < Lots.Length; i++) Lots[i].Done = Lots[i].Work;
            InitExpansionLayout();
        }

        Lot[] MakeLots(bool established, byte plan, bool frontier, out Vector2 field)
        {
            Lot[] layout;
            if (plan == 0)
            {
                layout = RectangularLots(established);
                field = Village ? new Vector2(-5.75f, 3.65f) : new Vector2(-4.7f, 9.9f);
            }
            else if (Village)
            {
                bool eastStore = plan == 1;
                layout = new[] {
                    new Lot(TownBuildingKind.Cottage, "村舍", -4.35f, -3.30f, 1),
                    new Lot(TownBuildingKind.Cottage, "农家院", 4.65f, -3.76f, 12),
                    new Lot(TownBuildingKind.Granary, "村仓", eastStore ? 5.72f : -5.63f, 4.14f, 15),
                    new Lot(TownBuildingKind.Market, "村口集棚", eastStore ? -5.35f : 5.72f, eastStore ? 2.45f : 2.90f, 12)
                };
                field = new Vector2(eastStore ? -2.35f : -.65f, 5.90f);
            }
            else
            {
                float hand = plan == 1 ? 1 : -1;
                Lot At(TownBuildingKind kind, string name, float x, float z, float work) =>
                    new Lot(kind, name, hand * x, z, work);
                layout = new[] {
                    At(TownBuildingKind.Hall, "议事厅", -5.90f, 4.65f, 1),
                    At(TownBuildingKind.Cottage, "民居", -4.85f, -3.26f, 13),
                    At(TownBuildingKind.Granary, "粮仓", 5.80f, 5.75f, 17),
                    At(TownBuildingKind.Workshop, "木工作坊", 11.75f, 5.70f, 21),
                    At(TownBuildingKind.Market, "集市", 6.40f, -3.55f, 18),
                    At(TownBuildingKind.Watchtower, "望楼", -13.62f, 4.52f, 20),
                    At(TownBuildingKind.Cottage, "里巷民居", -11.35f, -3.26f, 15),
                    At(TownBuildingKind.Cottage, "南里民居", -8.25f, -8.45f, 15)
                };
                field = new Vector2(hand * -9.25f, 9.76f);
            }
            if (!frontier) return layout;
            // Preserve each parcel's surveyed doorway and street. The founding
            // households build shelter and a store before pooling labor for a hall.
            Lot Build(int index, float labor)
            {
                var site = layout[index];
                return new Lot(site.Kind, site.Name, site.Position.x, site.Position.y, labor);
            }
            return new[] { Build(1, 14), Build(2, 45), Build(6, 65), Build(3, 92),
                Build(0, 155), Build(4, 185), Build(7, 215), Build(5, 270) };
        }

        internal bool PioneerStreetVisible(TownStreet street)
        {
            if (!HasPioneerMilestones) return true;
            if (Completed == 0) return false;
            return street.Use switch
            {
                TownDistrict.Housing => true,
                TownDistrict.Farming or TownDistrict.CropSoil => Completed>granaryIndex,
                TownDistrict.Production => Completed>=3,
                TownDistrict.Trade => Completed>=6,
                TownDistrict.Defence => FortificationsStarted || Completed>=8,
                TownDistrict.Civic => HasCompletedTownHall,
                _ => Completed>=4
            };
        }

        internal static TownDistrict DistrictOf(TownBuildingKind kind)
        {
            switch (kind)
            {
                case TownBuildingKind.Hall: return TownDistrict.Civic;
                case TownBuildingKind.Cottage: return TownDistrict.Housing;
                case TownBuildingKind.Market: return TownDistrict.Trade;
                case TownBuildingKind.Watchtower: return TownDistrict.Defence;
                default: return TownDistrict.Production;
            }
        }

        internal TownDistrict DistrictAt(Vector2 point)
        {
            var extents = SettlementGround.PlotHalfExtents(Village);
            if (Mathf.Abs(point.x) > (float)extents.East + .75f || Mathf.Abs(point.y) > (float)extents.North + .75f)
            {
                if (!Village && UrbanExpansionTier > 0 && ExpansionRings.Length >= UrbanExpansionTier)
                {
                    var outerLayout = ExpansionRings[UrbanExpansionTier - 1].Layout;
                    if (outerLayout.OutlineContains(point, -.85f))
                    {
                        if (!outerLayout.OutlineContains(point, 1.0f))
                            return TownDistrict.Defence;
                        TownDistrict nearestExp = TownDistrict.Housing;
                        float bestD = float.PositiveInfinity;
                        for (int i = 0; i < ExpansionLots.Length; i++)
                        {
                            var lot = ExpansionLots[i];
                            if (lot.Ring > UrbanExpansionTier || !lot.Dry) continue;
                            float d = (point - lot.Position).sqrMagnitude;
                            if (d < bestD) { bestD = d; nearestExp = lot.District; }
                        }
                        return nearestExp;
                    }
                }
                return TownDistrict.Outside;
            }
            if (Mathf.Abs(point.x) >= (float)extents.East - 1.0f || Mathf.Abs(point.y) >= (float)extents.North - .9f)
                return TownDistrict.Defence;

            foreach (var parcel in AcademyParcels)
                if (parcel.Footprint.Contains(point)) return TownDistrict.Education;

            TownDistrict nearest = TownDistrict.Farming;
            Vector2 field = Beds[1].Position;
            float distance = RectangleDistance(point, field + Vector2.down * .20f, 2.01f, 1.37f);
            // Include the places at which workers stand when they unload and collect their tools.
            float receiving = RectangleDistance(point, (WarehouseDoor(0) + WarehouseRack) * .5f, 1.45f, .63f);
            if (receiving < distance) { nearest = TownDistrict.Production; distance = receiving; }
            foreach (var lot in Lots)
            {
                var box = TownAstarNavigation.Footprint(lot);
                // Include the walkable side of each entrance in its own parcel.
                box.yMin -= .58f;
                float d = RectangleDistance(point, box.center, box.width * .5f, box.height * .5f);
                if (d < distance) { nearest = DistrictOf(lot.Kind); distance = d; }
            }
            return nearest;
        }

        static float RectangleDistance(Vector2 p, Vector2 center, float halfX, float halfY)
        {
            float x = Mathf.Max(0, Mathf.Abs(p.x - center.x) - halfX);
            float y = Mathf.Max(0, Mathf.Abs(p.y - center.y) - halfY);
            return x*x + y*y;
        }

        internal string DistrictLabelAt(Vector2 point)
        {
            string language = LM.Language;
            if (districtNames == null || namedSite != Site || namedLanguage != language)
            {
                districtNames = new[] { "主街", "市政区", "居民区", Village ? "村口集市" : "集市商贸区",
                    Village ? "村仓区" : "仓储工坊区", "农业区", Village ? "寨防区" : "城防区", "田畦",
                    Village ? "村外郊野" : "城外郊野", "文化教育区" };
                namedLanguage = language; namedSite = Site;
                if (!Village && Site?.City != null && !string.IsNullOrEmpty(GameData.Folder))
                {
                    var names = UrbanLabelNaming.For(Site.City);
                    long seed = Site.Key;
                    void Add(TownDistrict district, string name)
                    {
                        if (!string.IsNullOrWhiteSpace(name) && name != Site.Name)
                            districtNames[(int)district] += " · " + name;
                    }
                    Add(TownDistrict.Civic, names.Building("civic", false, seed));
                    Add(TownDistrict.Housing, names.Residence(false, seed));
                    Add(TownDistrict.Trade, names.Building("market", false, seed));
                    Add(TownDistrict.Production, names.Building("industry", false, seed));
                }
            }
            return districtNames[(int)DistrictAt(point)];
        }

        TownStreet[] MakeStreets()
        {
            Vector2 Gate(int side) => FortificationLayout.Sections[TownFortifications.GateSection(side)].Center;
            TownStreet Road(TownDistrict use, float width, params Vector2[] points) => new TownStreet(use, width, points);
            if (LayoutPlan == 0)
            {
                float arm = Village ? 8f : 12f, laneX = Village ? 2.83f : 4.95f, north = Village ? 6.85f : 8.7f;
                var junction = new Vector2(0, -1.5f);
                return new[] {
                    Road(TownDistrict.MainStreet,.63f, Gate(3),new Vector2(-arm,-1),junction,new Vector2(arm,-1),Gate(1)),
                    Road(TownDistrict.MainStreet,.63f, Gate(0),junction,new Vector2(0,1.8f)),
                    Road(TownDistrict.MainStreet,.63f, new Vector2(laneX,-1.5f+.5f*laneX/arm),new Vector2(laneX,north),new Vector2(Gate(2).x,north),Gate(2))
                };
            }
            var field = Beds[1].Position;
            var soil = Road(TownDistrict.CropSoil, 1.05f, field + Vector2.left*2.43f, field + Vector2.right*2.43f);
            if (Village)
            {
                var cross = new Vector2(0,-.77f);
                float cargoX = WarehouseDoor(0).x, marketX = Lots[3].Position.x;
                float MarketStreet(float x) => x < 0 ? -.64f : -1.35f;
                return new[] {
                    Road(TownDistrict.MainStreet,.57f, Gate(3),new Vector2(-7.3f,0),new Vector2(-5.4f,-.64f),cross,
                        new Vector2(3,-1.35f),Gate(1)),
                    Road(TownDistrict.MainStreet,.52f, Gate(0),cross,new Vector2(0,2.80f),new Vector2(3,2.80f),Gate(2)),
                    Road(TownDistrict.Housing,.40f, new Vector2(-6.10f,-5.85f),new Vector2(0,-5.85f),new Vector2(5.85f,-6.14f)),
                    Road(TownDistrict.Trade,.64f, new Vector2(marketX*.50f,MarketStreet(marketX)),new Vector2(marketX,Lots[3].Position.y-2.59f),
                        new Vector2(marketX+Mathf.Sign(marketX)*1.24f,Lots[3].Position.y-2.59f)),
                    Road(TownDistrict.Production,.47f, new Vector2(cargoX,MarketStreet(cargoX)),WarehouseDoor(0)),
                    Road(TownDistrict.Farming,.37f, new Vector2(3,4.55f),new Vector2(field.x-1.62f,4.55f)),
                    soil
                };
            }
            float hand = LayoutPlan == 1 ? 1f : -1f;
            Vector2 P(float x,float z) => new Vector2(x*hand,z);
            float shopDoorX = Door(Lots[3],2).x;
            var receiving = GranaryDoor(0);
            return new[] {
                Road(TownDistrict.MainStreet,.72f,Gate(3),Vector2.zero,Gate(1)),
                Road(TownDistrict.MainStreet,.67f,Gate(0),Vector2.zero,Gate(2)),
                Road(TownDistrict.Civic,.68f,P(0,.87f),P(-5.9f,.87f),P(-10.35f,.87f)),
                Road(TownDistrict.Defence,.41f,P(-10.35f,.87f),P(-11.25f,1.43f),P(-14.60f,1.43f),P(-14.60f,0)),
                Road(TownDistrict.Housing,.43f,P(0,-5.85f),P(-14.1f,-5.85f),P(-14.1f,-10.89f),P(-6.10f,-10.89f)),
                Road(TownDistrict.Trade,.75f,P(0,-6.16f),P(6.4f,-6.16f),P(9.8f,-6.16f),P(9.8f,0)),
                Road(TownDistrict.Production,.48f,P(2.4f,0),P(2.4f,1.12f),new Vector2(shopDoorX,1.12f),
                    new Vector2(shopDoorX,2.96f),P(13.3f,2.96f)),
                Road(TownDistrict.Production,.45f,new Vector2(receiving.x,1.12f),receiving),
                Road(TownDistrict.Farming,.41f,P(0,8.40f),P(-11.0f,8.40f)),
                soil
            };
        }

        internal float StreetDistance(Vector2 point)
        {
            float best = float.PositiveInfinity;
            var allStreets = ActiveCrowdStreets();
            foreach (var street in allStreets)
            {
                if (street.Use == TownDistrict.CropSoil) continue;
                for (int i = 1; i < street.Points.Length; i++)
                {
                    Vector2 a = street.Points[i-1], direction = street.Points[i] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(point-a,direction)/Mathf.Max(.00001f,direction.sqrMagnitude));
                    best = Mathf.Min(best,(point-a-t*direction).sqrMagnitude);
                }
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>
        /// Returns distance / VisualHalfWidth to the nearest widened modern roadway (0 = asphalt centerline,
        /// &lt;0.72 = asphalt carriageway, [0.72, 1.05] = paved concrete sidewalk). Used by A* to keep modern residents on sidewalks.
        /// </summary>
        internal float NearestModernStreetRatio(Vector2 point)
        {
            float bestRatio = float.PositiveInfinity;
            var allStreets = ActiveCrowdStreets();
            for (int s = 0; s < allStreets.Length; s++)
            {
                var street = allStreets[s];
                if (street.Use == TownDistrict.CropSoil || street.Use == TownDistrict.Defence) continue;
                float visualHw = StreetVisualHalfWidth(street, s);
                if (visualHw < .1f) continue;
                float bestSq = float.PositiveInfinity;
                for (int i = 1; i < street.Points.Length; i++)
                {
                    Vector2 a = street.Points[i - 1], dir = street.Points[i] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, dir) / Mathf.Max(1e-5f, dir.sqrMagnitude));
                    bestSq = Mathf.Min(bestSq, (point - a - t * dir).sqrMagnitude);
                }
                float ratio = Mathf.Sqrt(bestSq) / visualHw;
                if (ratio < bestRatio) bestRatio = ratio;
            }
            return bestRatio;
        }
    }
}
