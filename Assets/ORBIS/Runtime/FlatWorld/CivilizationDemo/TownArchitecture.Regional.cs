using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal const int RegionalTilePixels = 64, RegionalColumns = 16, RegionalBankRows = 16;
        internal const float RegionalTileMetres = 9, RegionalHeightMetres = 5;
        static readonly Mesh[] regionalRoofs = new Mesh[Prototypes];
        static readonly int roofRadial = Shader.PropertyToID("_RoofRadial");
        static readonly int modelFraction = Shader.PropertyToID("_RegionalModelFraction");
        static Material roofMaterial;

        // The 64-pixel tiles depict a nine-metre square centred on the compact mesh pivot.
        // The lower atlas half contains colour and coverage, the upper half normals and coverage-weighted mesh heights.
        internal static int RegionalTileIndex(TownBuildingKind kind, string family, int houseVariant = 0)
            => PrototypeIndex(StyleOf(family), kind, houseVariant);

        internal static GameObject RegionalRoof(Transform parent, TownBuildingKind kind, PlanetLocation location)
            => RegionalRoof(parent, kind, location, "Huaxia");

        public static GameObject RegionalRoof(Transform parent, TownBuildingKind kind, PlanetLocation location, string family)
            => RegionalRoof(parent, kind, location, family, 0);

        public static GameObject RegionalRoof(Transform parent, TownBuildingKind kind, PlanetLocation location, string family, int houseVariant)
        {
            if (!roofMaterial)
            {
                var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/RegionalRoof");
                var atlas = Resources.Load<Texture2D>("ORBIS/CivilizationDemo/RegionalRoofs");
                if (!shader || !shader.isSupported || !atlas) return null;
                roofMaterial = new Material(shader) { name = "Regional roof tiles", enableInstancing = true,
                    hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
                roofMaterial.SetTexture("_RoofAtlas", atlas);
                ApplyMapLighting(roofMaterial);
            }
            int index = RegionalTileIndex(kind, family, houseVariant);
            // Conservative ceilings for the baked compact models, in local metres.
            float maxHeight = kind == TownBuildingKind.Hall || kind == TownBuildingKind.Watchtower ? RegionalHeightMetres : 3.75f;
            if (!regionalRoofs[index])
            {
                Vector2 span = new Vector2(1f / RegionalColumns, .5f / RegionalBankRows);
                Vector2 tile = new Vector2(index % RegionalColumns * span.x, index / RegionalColumns * span.y);
                const float half = RegionalTileMetres * .5f, height = .06f;
                string form = kind == TownBuildingKind.Cottage && houseVariant > 0 ? " " + (char)('A' + houseVariant) : "";
                var mesh = new Mesh { name = StyleOf(family) + " " + kind + form + " regional plan", hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
                mesh.vertices = new[] { new Vector3(-half, height, -half), new Vector3(-half, height, half),
                    new Vector3(half, height, half), new Vector3(half, height, -half) };
                mesh.uv = new[] { tile, tile + new Vector2(0, span.y), tile + span, tile + new Vector2(span.x, 0) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                // The vertex shader extends the quad towards the ground shadow. Include every
                // azimuth in Unity's CPU bounds so an offscreen roof can still shade a visible road.
                float radius = half + maxHeight / .27f;
                mesh.bounds = new Bounds(new Vector3(0, height, 0), new Vector3(2 * radius, .12f, 2 * radius));
                regionalRoofs[index] = mesh;
            }

            var instance = TownDemoView.Child(parent, kind + " regional roof").gameObject;
            instance.AddComponent<MeshFilter>().sharedMesh = regionalRoofs[index];
            var renderer = instance.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = roofMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var radial = PlanetCoordinateSystem.SurfaceNormal(location);
            if (progressBlock == null) progressBlock = new MaterialPropertyBlock();
            progressBlock.Clear();
            progressBlock.SetVector(roofRadial, new Vector4((float)radial.X, (float)radial.Y, (float)radial.Z, maxHeight));
            progressBlock.SetFloat(modelFraction, 0);
            renderer.SetPropertyBlock(progressBlock);
            return instance;
        }

        internal static void SetRegionBlend(GameObject item, float fraction)
        {
            if (!item || !item.TryGetComponent<MeshRenderer>(out var renderer)) return;
            if (progressBlock == null) progressBlock = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(progressBlock);
            progressBlock.SetFloat(modelFraction, fraction);
            renderer.SetPropertyBlock(progressBlock);
        }
    }
}
