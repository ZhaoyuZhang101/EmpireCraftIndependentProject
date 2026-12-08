using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Lots, navigation obstacles and the shader all use the same local east/north metres.
        internal Rect Courtyard(int lotIndex)
        {
            var lot = Lots[lotIndex];
            Rect building = TownAstarNavigation.Footprint(lot);
            float side, fore, rear;
            switch (lot.Kind)
            {
                case TownBuildingKind.Hall: side = 1.65f; fore = 3.05f; rear = 1.18f; break;
                case TownBuildingKind.Market: side = 1.72f; fore = 2.65f; rear = 1.18f; break;
                case TownBuildingKind.Cottage: side = 1.08f; fore = 1.95f; rear = 1.15f; break;
                default: side = 1.30f; fore = 2.08f; rear = 1.18f; break;
            }
            return Rect.MinMaxRect(building.xMin - side, building.yMin - fore,
                building.xMax + side, building.yMax + rear);
        }

        internal bool TryGetStrollArea(int lotIndex, out Rect area)
        {
            area = default;
            if ((uint)lotIndex >= Completed || Lots[lotIndex].Kind == TownBuildingKind.Watchtower) return false;
            var lot = Lots[lotIndex];
            var building = TownAstarNavigation.Footprint(lot);
            var yard = Courtyard(lotIndex);
            var south = FortificationLayout.Sections[TownFortifications.GateSection(0)].Center.y;
            // The last row in old cities has only a narrow passage between its porch and the wall.
            area = Rect.MinMaxRect(building.xMin + .30f, Mathf.Max(yard.yMin + .28f, south + .60f),
                building.xMax - .30f, building.yMin - .12f);
            if (area.height < .6f)
                area = Rect.MinMaxRect(building.xMax + .15f, building.center.y - .86f,
                    yard.xMax - .14f, building.center.y + .86f);
            return true;
        }
    }

    // One mask for the focused settlement. RGB stores amounts of stone, brick and
    // gravel. Alpha includes those materials and packed earth. The terrain shader
    // resolves their metre-scale texture, illumination and snow on the native mesh.
    internal sealed class TownGroundPaving : IDisposable
    {
        const int Size = 256;
        static readonly Color32 Earth = new Color32(0, 0, 0, 255);
        static readonly Color32 Flagstone = new Color32(244, 0, 6, 255);
        static readonly Color32 Brick = new Color32(0, 240, 8, 255);
        static readonly Color32 Gravel = new Color32(0, 0, 232, 255);
        TownSettlement.Lot[] lastLots;
        int developed;
        int lastUrbanRevision = -1;
        int lastCompleted;
        bool lastModern;
        Texture2D texture;
        Color32[] pixels;
        Vector2 extent, step;
        internal int Revisions { get; private set; }

        internal Texture2D For(TownSettlement town)
        {
            int count = town.PioneerFounded ? town.MaterializedLotCount : town.Completed + (town.Current?.Done > 0 ? 1 : 0);
            int urbanRev = town.UrbanLayoutRevision * 31 + town.ModernWallClearanceRevision;
            bool modern = town.IsModernMetropolis;
            if (lastLots == town.Lots && count == developed && lastCompleted == town.Completed &&
                lastUrbanRevision == urbanRev && lastModern == modern) return texture;
            if (!texture)
            {
                pixels = new Color32[Size * Size];
                texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true)
                {
                    name = "Town courtyards", filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
                };
            }
            var layout = TownDemoView.GroundLayout(town);
            extent = new Vector2(layout.x, layout.y);
            step = 2f / Size * extent;
            Array.Clear(pixels, 0, pixels.Length);
            if (!modern)
            {
                foreach (var street in town.ActiveCrowdStreets())
                {
                    if (street.Use == TownDistrict.CropSoil || !town.PioneerStreetVisible(street)) continue;
                    for (int i = 1; i < street.Points.Length; i++)
                        WearStreet(street.Points[i - 1], street.Points[i], street.HalfWidth);
                }
                if (town.ShowsPioneerFarmAndStore)
                {
                    var field = town.Beds[1].Position;
                    Yard(new Rect(field - new Vector2(2.20f, 1.58f), new Vector2(4.40f, 3.05f)), Earth, .42f, .60f);
                }
            }
            else if (!town.Village)
            {
                // Continuous impervious urban concrete/stone ground plane inside the ancient walls (like Google Earth Xi'an),
                // leaving a narrow green ring-park strip right along the outer ramparts.
                var urbanBox = Rect.MinMaxRect(-extent.x + 2.2f, -extent.y + 2.2f, extent.x - 2.2f, extent.y - 2.2f);
                Yard(urbanBox, new Color32(110, 0, 140, 255), 2.5f, 1.4f);
            }
            bool receiving = false;
            for (int i = 0; i < count; i++)
            {
                var lot = town.Lots[i];
                receiving |= lot.Kind == TownBuildingKind.Granary;
                var yard = town.Courtyard(i);
                if (!modern)
                {
                    // Worn soil reaches beyond the hard paving and blends into the local grass.
                    Yard(yard, Earth, 1.05f, 1.75f);
                }
                var finish = modern
                    ? lot.Kind switch
                    {
                        TownBuildingKind.Hall => Flagstone,
                        TownBuildingKind.Workshop => Flagstone,
                        TownBuildingKind.Market => Brick,
                        _ => Gravel
                    }
                    : lot.Kind switch
                    {
                        TownBuildingKind.Hall => Flagstone,
                        TownBuildingKind.Market => town.Village ? new Color32(0, 128, 35, 255) : Brick,
                        TownBuildingKind.Cottage => Earth,
                        _ => Gravel
                    };
                Yard(yard, finish, modern ? .32f : .58f, modern ? .18f : .26f);
                // A narrow run of broad stepping stones connects the domestic threshold to its lane.
                if (!modern && lot.Kind == TownBuildingKind.Cottage)
                {
                    var door = TownSettlement.Door(lot, 2);
                    var walk = Rect.MinMaxRect(door.x - .44f, yard.yMin + .15f, door.x + .44f, door.y + .60f);
                    Yard(walk, new Color32(162, 0, 5, 255), .17f, .13f);
                }
            }
            // The receiving rack and hand-off point sit outside the model. Keep the approach
            // surfaced even when a neighbouring market's longer grass verge overlaps this yard.
            if (receiving && town.ShowsPioneerFarmAndStore)
            {
                var lo = Vector2.Min(town.WarehouseDoor(2), town.WarehouseRack);
                var hi = Vector2.Max(town.WarehouseDoor(2), town.WarehouseRack);
                Yard(Rect.MinMaxRect(lo.x - .57f, lo.y - .53f, hi.x + .57f, hi.y + .56f), Gravel, .29f, .18f);
            }
            // Paint Cities: Skylines-style expansion ring boulevards & zoned district courtyards
            if (!town.Village && town.UrbanExpansionTier > 0)
            {
                var expLots = town.ExpansionLots;
                for (int i = 0; i < expLots.Length; i++)
                {
                    var lot = expLots[i];
                    if (!lot.Dry || lot.Ring > town.UrbanExpansionTier || lot.Done <= 0f
                        || (modern && town.IsExpansionLotClearedByModern(lot))) continue;
                    var yard = town.ExpansionCourtyard(lot);
                    if (!modern) Yard(yard, Earth, 0.90f, 1.35f);
                    var finish = modern
                        ? lot.Kind switch
                        {
                            TownBuildingKind.Hall => Flagstone,
                            TownBuildingKind.Workshop => Flagstone,
                            TownBuildingKind.Market => Brick,
                            _ => Gravel
                        }
                        : lot.Kind switch
                        {
                            TownBuildingKind.Hall => Flagstone,
                            TownBuildingKind.Market => Brick,
                            TownBuildingKind.Cottage => Earth,
                            _ => Gravel
                        };
                    Yard(yard, finish, modern ? .28f : .50f, modern ? .16f : .24f);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            lastLots = town.Lots;
            lastCompleted = town.Completed;
            developed = count;
            lastUrbanRevision = urbanRev;
            lastModern = modern;
            Revisions++;
            return texture;
        }

        // Visit only texels in the brush bounds. The clear outer texel also protects sampling
        // at the clamp/repeat seam of the map's shared bilinear sampler.
        int Index(float value, float half, float scale) =>
            Mathf.Clamp(Mathf.FloorToInt((value + half) / scale), 1, Size - 2);

        void Yard(Rect bounds, Color32 finish, float corner, float feather)
        {
            Vector2 centre = bounds.center, half = bounds.size * .5f;
            corner = Mathf.Min(corner, Mathf.Min(half.x, half.y));
            int x0 = Index(bounds.xMin - feather, extent.x, step.x), x1 = Index(bounds.xMax + feather, extent.x, step.x);
            int y0 = Index(bounds.yMin - feather, extent.y, step.y), y1 = Index(bounds.yMax + feather, extent.y, step.y);
            for (int y = y0; y <= y1; y++)
            {
                float dy = Mathf.Abs((y + .5f) * step.y - extent.y - centre.y) - half.y + corner;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = Mathf.Abs((x + .5f) * step.x - extent.x - centre.x) - half.x + corner;
                    float ax = Mathf.Max(dx, 0), ay = Mathf.Max(dy, 0);
                    float distance = Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(dx, dy), 0) - corner;
                    float weight = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.15f, feather, distance));
                    int index = x + Size * y;
                    pixels[index] = Color32.Lerp(pixels[index], finish, weight);
                }
            }
        }

        void WearStreet(Vector2 a, Vector2 b, float width)
        {
            float reach = width + .90f;
            var lo = Vector2.Min(a, b) - Vector2.one * reach;
            var hi = Vector2.Max(a, b) + Vector2.one * reach;
            var direction = b - a;
            float inverseLengthSq = 1 / Mathf.Max(1e-6f, direction.sqrMagnitude);
            int x0 = Index(lo.x, extent.x, step.x), x1 = Index(hi.x, extent.x, step.x);
            int y0 = Index(lo.y, extent.y, step.y), y1 = Index(hi.y, extent.y, step.y);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var delta = new Vector2((x + .5f) * step.x - extent.x, (y + .5f) * step.y - extent.y) - a;
                float t = Mathf.Clamp01(Vector2.Dot(delta, direction) * inverseLengthSq);
                float falloff = Mathf.InverseLerp(reach, width * .70f, (delta - t * direction).magnitude);
                int index = x + Size * y;
                pixels[index].a = (byte)Mathf.Max(pixels[index].a, Mathf.RoundToInt(215 * falloff * falloff));
            }
        }

        public void Dispose()
        {
            if (texture)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
                else UnityEngine.Object.DestroyImmediate(texture);
            }
            texture = null;
            pixels = null;
            lastLots = null;
        }
    }
}
