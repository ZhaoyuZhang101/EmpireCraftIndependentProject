using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public enum TownBuildingKind { Hall, Cottage, Granary, Workshop, Market, Watchtower }

    /// <summary>Ground-centred buildings face -Z. Road parties travel toward +Z.</summary>
    public static partial class TownArchitecture
    {
        const uint Stone = 0x95866d, StoneCap = 0xc1ad87, Earth = 0xb89465, Plaster = 0xe0cda3;
        const uint Timber = 0x785137, LightWood = 0xac7e50, DarkWood = 0x553d31, Ink = 0x383634;
        const uint Lacquer = 0xa74d37, RedCloth = 0xb65d44, Gold = 0xd9ad65, Jade = 0x45796e;
        const uint Slate = 0x526065, Ridge = 0x73817f, Thatch = 0xbb995e, Reed = 0xd1b379;
        const uint Clay = 0xb36f4e, Pot = 0x786655, Linen = 0xe5d4ab, Indigo = 0x536e79;
        const uint Skin = 0xd0a078, Hair = 0x453a34;

        const int Kinds = (int)TownBuildingKind.Watchtower + 1;
        internal const int HouseForms = 3;
        const int Prototypes = CultureCount * (Kinds + HouseForms - 1);
        static readonly Mesh[] buildings = new Mesh[Prototypes * 2];
        static readonly Mesh[] scaffolds = new Mesh[3];
        static readonly Mesh[] parties = new Mesh[2];
        static readonly int progressProperty = Shader.PropertyToID("_BuildProgress");
        static readonly int localNorthId = Shader.PropertyToID("_LocalNorth");
        static readonly int reliefId = Shader.PropertyToID("_ScrollRelief");
        static Material lightingSource;
        static FlatSkyRenderer.ModelFrame lightFrame;
        static Material material;
        static MaterialPropertyBlock progressBlock;

        internal static Vector3 BindMapLighting(FlatScrollNavigator navigation, PlanetLocation center, bool showResidents)
        {
            Material surface = lightingSource = navigation.SurfaceMaterial;
            if (!surface) return Vector3.zero;
            var frame = PlanetCoordinateSystem.LocalFrame(center, default, 1);
            var up = frame.Up;
            // Markley lots supply their own projected east/up/north orientation.
            lightFrame = new FlatSkyRenderer.ModelFrame(navigation.IsAtlas ? up : navigation.LocalFrame.Up,
                navigation.IsAtlas ? -1 : navigation.Morph, navigation.DisplaySpin);
            ApplyMapLighting(material);
            ApplyMapLighting(roofMaterial);
            if (showResidents) ApplyMapLighting(HanTownVillager.SharedMaterial);

            // Unity supplies the shadow map. Match its central ray to FlatTerrainLight;
            // each material evaluates sky and reflected light at its own footing.
            Vector3 key;
            if (surface.GetFloat("_FlatDayNight") < .5f)
            {
                var ray = frame.East * -.45 + frame.North * .60 + up * .75;
                key = new Vector3((float)ray.X, (float)ray.Y, (float)ray.Z);
            }
            else
            {
                var normal = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
                Vector3 sun = surface.GetVector("_FlatSun");
                Vector4 moon = surface.GetVector("_OrbisMoon");
                float daylight = Mathf.SmoothStep(0, 1, Vector3.Dot(sun, normal) / .16f);
                float moonlight = (1 - daylight) * Mathf.SmoothStep(0, 1, Vector3.Dot((Vector3)moon, normal) / .20f)
                    * Mathf.Clamp01(moon.w * surface.GetVector("_OrbisNightParams").x / .12f) * .48f;
                key = sun * daylight + (Vector3)moon * moonlight;
            }
            if (navigation.IsAtlas)
            {
                if (key.sqrMagnitude < 1e-8f || !navigation.TryTownSurface(center, out _, out var orientation))
                    return Vector3.zero;
                var planetKey = new PlanetVector(key.x, key.y, key.z);
                var localKey = new Vector3((float)PlanetVector.Dot(planetKey, frame.East),
                    (float)PlanetVector.Dot(planetKey, up), (float)PlanetVector.Dot(planetKey, frame.North));
                return orientation * localKey;
            }
            return lightFrame.WorldToPlanet.transpose.MultiplyVector(key);
        }

        internal static void ApplyMapLighting(Material target, Material source = null)
        {
            if (!source) source = lightingSource;
            if (!target || !source) return;
            FlatSkyRenderer.CopySurfaceLighting(source,target);
            if (!lightFrame.IsAtlas)
            {
                target.SetVector(localNorthId,source.GetVector(localNorthId));
                target.SetVector(reliefId,source.GetVector(reliefId));
            }
            lightFrame.Apply(target);
        }

        public static GameObject Building(Transform parent, TownBuildingKind kind, bool simplified)
            => Building(parent, kind, simplified, "Huaxia");

        public static GameObject Building(Transform parent, TownBuildingKind kind, bool simplified, string family)
            => Building(parent, kind, simplified, family, 0);

        public static GameObject Building(Transform parent, TownBuildingKind kind, bool simplified, string family, int houseVariant)
        {
            var style = StyleOf(family);
            return Instance(parent, kind.ToString(), BuildingMesh(style, kind, simplified, houseVariant));
        }

        // Streets instance the mesh directly. Avoid spawning (and immediately
        // destroying) a GameObject on every first encounter with a new facade.
        internal static Mesh StreetMesh(string family,TownBuildingKind kind,int variant,bool simplified)
            => BuildingMesh(StyleOf(family),kind,simplified,variant);

        // The first bank retains the six original addresses for every culture. Extra
        // cottage plans occupy one bank per form, after all the original addresses.
        static int PrototypeIndex(CultureStyle style, TownBuildingKind kind, int houseVariant)
        {
            int k = KindIndex(kind);
            if (kind != TownBuildingKind.Cottage || houseVariant == 0) return (int)style * Kinds + k;
            if ((uint)houseVariant >= HouseForms) throw new ArgumentOutOfRangeException(nameof(houseVariant));
            return CultureCount * (Kinds + houseVariant - 1) + (int)style;
        }

        static Mesh BuildingMesh(CultureStyle style, TownBuildingKind kind, bool simplified, int houseVariant)
        {
            int index = PrototypeIndex(style, kind, houseVariant) * 2 + (simplified ? 1 : 0);
            if (buildings[index]) return buildings[index];
            var art = new Form(simplified);
            bool alternateHouse = kind == TownBuildingKind.Cottage && houseVariant != 0;
            if (alternateHouse) AlternateHouse(art, style, houseVariant);
            else if (style == CultureStyle.Huaxia)
            {
                switch (kind)
                {
                    case TownBuildingKind.Hall: Hall(art); break;
                    case TownBuildingKind.Cottage: Cottage(art); break;
                    case TownBuildingKind.Granary: Granary(art); break;
                    case TownBuildingKind.Workshop: Workshop(art); break;
                    case TownBuildingKind.Market: Market(art); break;
                    case TownBuildingKind.Watchtower: Watchtower(art); break;
                }
            }
            else CultureBuilding(art, style, kind);
            string form = alternateHouse ? " " + (char)('A' + houseVariant) : "";
            return buildings[index] = art.FinishBuilding(style + " " + kind + form + (simplified ? " · atlas" : " · local"));
        }

        public static GameObject Scaffold(Transform parent, TownBuildingKind kind)
        {
            KindIndex(kind);
            int index = kind == TownBuildingKind.Hall ? 0 : (kind == TownBuildingKind.Watchtower ? 2 : 1);
            if (!scaffolds[index])
            {
                var art = new Form(false);
                ScaffoldFrame(art, kind);
                scaffolds[index] = art.Finish(index == 1 ? "Street building scaffold" : kind + " scaffold");
            }
            return Instance(parent, kind + " scaffold", scaffolds[index]);
        }

        public static GameObject Party(Transform parent, bool cart)
        {
            int index = cart ? 1 : 0;
            string name = cart ? "Freight handcart" : "Travelling merchants";
            if (!parties[index])
            {
                var art = new Form(false);
                if (cart) Handcart(art);
                else Travellers(art);
                parties[index] = art.Finish(name);
            }
            return Instance(parent, name, parties[index]);
        }

        public static void SetBuildProgress(GameObject building, float progress)
            => SetBuildProgress(building, progress, Vector3.zero);

        internal static void SetBuildProgress(GameObject building, float progress, Vector3 lotRadial)
        {
            if (!building || !building.TryGetComponent<MeshRenderer>(out var renderer)) return;
            if (progressBlock == null) progressBlock = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(progressBlock);
            progressBlock.SetFloat(progressProperty, Mathf.Clamp01(progress));
            if (lotRadial.sqrMagnitude > .5f) progressBlock.SetVector(roofRadial, lotRadial);
            renderer.SetPropertyBlock(progressBlock);
        }

        static int KindIndex(TownBuildingKind kind)
        {
            if ((uint)kind >= Kinds) throw new ArgumentOutOfRangeException(nameof(kind));
            return (int)kind;
        }

        static GameObject Instance(Transform parent, string name, Mesh mesh)
        {
            var instance = new GameObject(name);
            instance.transform.SetParent(parent, false);
            if (parent) instance.layer = parent.gameObject.layer;
            AttachModel(instance,mesh);
            return instance;
        }

        internal static void AttachModel(GameObject instance,Mesh mesh)
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownArchitecture");
                material = new Material(shader) { name = "Town timber, tile and cloth", enableInstancing = true,
                    hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
                material.SetFloat(progressProperty, 1);
                material.SetFloat(modelFraction, 1);
                ApplyMapLighting(material);
            }
            instance.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = instance.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        static uint Shade(uint color, int delta)
        {
            int r = Mathf.Clamp((int)((color >> 16) & 255) + delta, 0, 255);
            int g = Mathf.Clamp((int)((color >> 8) & 255) + delta, 0, 255);
            int b = Mathf.Clamp((int)(color & 255) + delta, 0, 255);
            return (uint)((r << 16) | (g << 8) | b);
        }

        static void Hall(Form a)
        {
            a.Box(0, 0, .18f, 7.10f, .34f, 3.96f, Stone);
            a.Box(0, .30f, .18f, 7.32f, .17f, 4.12f, StoneCap);
            Steps(a, 0, -1.85f, .47f, 2.14f, 1.11f, a.simple ? 3 : 5);
            Room(a, 0, .47f, .43f, 5.52f, 1.92f, 2.40f, Plaster, Lacquer);
            Door(a, P(0, .47f, -.77f), 1.16f, 1.53f, Lacquer);
            for (int side = -1; side <= 1; side += 2)
            {
                Window(a, P(side * 1.76f, 1.04f, -.77f), 1.20f, .82f);
                Window(a, P(side * 2.76f, 1.02f, .46f), 1.20f, .84f, side);
                Pillar(a, side * 1.22f, .47f, -1.48f, .115f, 2.34f, Lacquer);
                Pillar(a, side * 3.10f, .47f, -1.48f, .13f, 2.34f, Lacquer);
                Pillar(a, side * 3.10f, .47f, 1.79f, .13f, 2.34f, Lacquer);
                float standard = side * 1.60f, flag = standard + side * .21f;
                a.Box(standard, 0, -2.14f, .24f, .18f, .24f, Stone);
                a.Box(standard, .16f, -2.14f, .085f, 1.63f, .085f, Lacquer);
                a.Box(flag, 1.66f, -2.14f, .59f, .055f, .065f, Timber);
                a.Round(standard, 1.77f, -2.14f, .067f, .067f, .12f, .15f, Gold, 6);
                Banner(a, flag, 1.63f, -2.15f, .39f, .73f, RedCloth);
                if (!a.simple)
                {
                    for (int j = 0; j < 3; j++)
                        a.Box(side * (1.49f + .91f * j), .47f, -1.76f, .12f, .38f, .12f, StoneCap);
                    a.Box(side * 2.39f, .76f, -1.76f, 1.94f, .096f, .13f, StoneCap);
                    a.Box(side * 3.10f, 2.22f, .15f, .19f, .17f, 3.54f, DarkWood);
                }
            }
            a.Box(0, 2.19f, -1.48f, 6.65f, .19f, .21f, Lacquer);
            a.Box(0, 1.99f, -1.57f, .98f, .32f, .13f, DarkWood);
            a.Box(0, 2.025f, -1.644f, .85f, .24f, .027f, Jade);
            if (!a.simple)
            {
                a.Box(0, 2.12f, -1.67f, .44f, .038f, .025f, Gold);
                for (int i = -1; i <= 1; i++) a.Box(i * .145f, 2.06f, -1.671f, .032f, .13f, .027f, Gold);
            }
            Roof(a, new RoofShape(0, .22f, 3.91f, 2.41f, 2.44f, .87f, .62f, .22f), Slate, Ridge);
            Room(a, 0, 2.86f, .24f, 4.62f, .52f, 2.10f, Earth, Lacquer);
            if (!a.simple)
            {
                for (int i = -2; i <= 2; i++)
                {
                    Window(a, P(i * .83f, 3.00f, -.81f), .61f, .28f);
                    a.Box(i * .83f, 2.94f, 1.31f, .09f, .41f, .07f, Lacquer);
                }
            }
            Roof(a, new RoofShape(0, .24f, 2.95f, 1.56f, 3.38f, 1.04f, .59f, .21f), Shade(Slate, 3), Ridge);
        }

        static void LeanTo(Form a, float x, float zFront, float zBack, float width, float frontY, float backY, uint color)
        {
            Vector3 l = P(x - width / 2, frontY, zFront), r = P(x + width / 2, frontY, zFront);
            Vector3 rearL = P(l.x, backY, zBack), rearR = P(r.x, backY, zBack);
            Vector3 down = Vector3.down * .075f;
            a.Quad(l, r, rearR, rearL, Vector3.up, color);
            a.Quad(l + down, r + down, rearR + down, rearL + down, Vector3.down, DarkWood);
            a.Quad(l, r, r + down, l + down, Vector3.back, Timber);
            a.Quad(l, rearL, rearL + down, l + down, Vector3.left, Timber);
            a.Quad(r, rearR, rearR + down, r + down, Vector3.right, Timber);
            if (a.simple) return;
            for (int i = 1; i < 6; i++)
                a.Beam(Vector3.Lerp(l, r, i / 6f), Vector3.Lerp(rearL, rearR, i / 6f), .043f, .045f, Shade(color, 10));
        }

        static void Cottage(Form a)
        {
            a.Box(-.12f, 0, .35f, 2.96f, .17f, 2.22f, Earth);
            Room(a, -.12f, .16f, .39f, 2.67f, 1.49f, 1.97f, Plaster, Timber);
            Door(a, P(.48f, .16f, -.595f), .62f, 1.23f, Timber);
            Window(a, P(-.90f, .68f, -.595f), .64f, .63f);
            Window(a, P(1.216f, .71f, .49f), .75f, .56f, 1);
            Roof(a, new RoofShape(-.12f, .39f, 1.81f, 1.40f, 1.72f, .84f, .71f, .10f), 0x988360, 0xaa9978);
            a.Box(.51f, 0, -1.08f, 1.47f, .12f, .78f, StoneCap);
            for (int side = -1; side <= 1; side += 2)
                a.Box(.51f + side * .62f, .09f, -1.41f, .095f, 1.18f, .10f, Timber);
            LeanTo(a, .51f, -1.60f, -.53f, 1.65f, 1.38f, 1.65f, 0xbba179);
            Vessel(a, -1.28f, 0, -1.03f, .23f, .51f, Pot);
            if (!a.simple)
            {
                Vessel(a, -.87f, 0, -1.21f, .16f, .36f, Clay);
                a.Box(.51f, 0, -1.59f, .73f, .075f, .28f, Stone);
                for (int i = 0; i < 4; i++)
                    a.Beam(P(-1.56f, .08f, .02f + i * .18f), P(-1.56f, .10f, .65f + i * .18f), .11f, .13f, LightWood);
            }
        }

        static void Granary(Form a)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                {
                    float x = side * 1.30f, z = .14f + end * .83f;
                    a.Box(x, 0, z, .32f, .15f, .33f, Stone);
                    a.Box(x, .12f, z, .22f, .52f, .22f, Timber);
                    a.Box(x, .47f, z, .38f, .085f, .36f, StoneCap);
                }
            }
            a.Box(0, .57f, .05f, 3.48f, .17f, 2.47f, DarkWood);
            a.Box(0, .72f, .05f, 3.57f, .095f, 2.58f, LightWood);
            Steps(a, 0, -1.22f, .805f, .82f, .78f, a.simple ? 3 : 5);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * .86f;
                const float z = .28f;
                int facets = a.simple ? 8 : 12;
                a.Round(x, .80f, z, .66f, .78f, .16f, 1.07f, Timber, facets);
                a.Round(x, .94f, z, .71f, .84f, 1.18f, .99f, Thatch, facets);
                for (int j = 0; j < (a.simple ? 2 : 4); j++)
                {
                    float bandY = .99f + (a.simple ? .89f : .30f) * j;
                    a.Round(x, bandY, z, .722f, .855f, .047f, 1, Timber, facets);
                }
                if (!a.simple)
                {
                    for (int j = 0; j < 8; j++)
                    {
                        float t = j * Mathf.PI / 4f;
                        float px = x + .707f * Mathf.Cos(t), pz = z + .837f * Mathf.Sin(t);
                        a.Box(px, .94f, pz, .046f, 1.18f, .046f, LightWood);
                    }
                }
                Door(a, P(x, 1.10f, -.552f), .42f, .52f, Timber);
                a.Round(x, 2.09f, z, .92f, 1.05f, .13f, .98f, Shade(Thatch, -18), facets);
                a.Round(x, 2.21f, z, .902f, 1.03f, .26f, .54f, Reed, facets);
                a.Round(x, 2.47f, z, .487f, .557f, .35f, .13f, Thatch, facets);
                a.Round(x, 2.78f, z, .08f, .08f, .17f, .62f, DarkWood, 6);
                if (!a.simple)
                {
                    for (int j = 0; j < facets; j++)
                    {
                        float angle = 2 * Mathf.PI * j / facets, dx = Mathf.Cos(angle), dz = Mathf.Sin(angle);
                        Vector3 eave = P(x + dx * .902f, 2.222f, z + dz * 1.03f);
                        Vector3 elbow = P(x + dx * .487f, 2.482f, z + dz * .557f);
                        Vector3 crown = P(x + dx * .068f, 2.81f, z + dz * .078f);
                        a.Beam(eave, elbow, .023f, .024f, Shade(Reed, -13));
                        a.Beam(elbow, crown, .023f, .024f, Shade(Thatch, -10));
                    }
                }
            }
            if (!a.simple) Vessel(a, 1.37f, .815f, -.88f, .15f, .31f, Clay);
        }

        static void KilnMouth(Form a, float x, float bottom, float z, float radius, uint color)
        {
            Vector3 center = P(x, bottom + .17f, z);
            a.Quad(P(x - radius, bottom, z), P(x + radius, bottom, z), center + Vector3.right * radius,
                   center - Vector3.right * radius, Vector3.back, color);
            for (int i = 0; i < 8; i++)
            {
                float t = Mathf.PI * i / 8, v = Mathf.PI * (i + 1) / 8;
                a.Tri(center, center + P(Mathf.Cos(t), Mathf.Sin(t), 0) * radius,
                      center + P(Mathf.Cos(v), Mathf.Sin(v), 0) * radius, Vector3.back, color);
            }
        }

        static void Workshop(Form a)
        {
            a.Box(-.65f, 0, .36f, 2.04f, .15f, 2.22f, Stone);
            Room(a, -.65f, .145f, .34f, 1.84f, 1.49f, 1.99f, Earth, Timber);
            Door(a, P(-.91f, .145f, -.655f), .64f, 1.24f, Timber);
            Window(a, P(-.21f, .78f, -.655f), .42f, .54f);
            Roof(a, new RoofShape(-.65f, .34f, 1.29f, 1.39f, 1.74f, .79f, .71f, .08f), 0x667174, Ridge);
            a.Round(1.05f, 0, .15f, .76f, .75f, .66f, 1, Clay, 10);
            a.Round(1.05f, .66f, .15f, .76f, .75f, .46f, .60f, Shade(Clay, 8), 10);
            a.Round(1.05f, 1.12f, .15f, .456f, .45f, .22f, .48f, Shade(Clay, -6), 10);
            a.Box(1.18f, .56f, .51f, .44f, 1.94f, .45f, 0xa56d50);
            a.Box(1.18f, 2.43f, .51f, .54f, .13f, .54f, Shade(Clay, -13));
            a.Box(1.18f, 2.553f, .51f, .31f, .012f, .31f, Ink);
            KilnMouth(a, 1.05f, .04f, -.599f, .36f, Shade(Clay, -20));
            KilnMouth(a, 1.05f, .05f, -.611f, .269f, Ink);
            a.Box(-.91f, 0, -1.05f, .81f, .075f, .50f, StoneCap);
            Vessel(a, .08f, 0, -1.30f, .22f, .51f, Clay);
            if (!a.simple)
            {
                for (int j = 0; j < 3; j++) a.Box(1.18f, 1.51f + j * .32f, .51f, .451f, .027f, .46f, Shade(Clay, -21));
                a.Box(.83f, 0, -1.29f, .71f, .17f, .44f, LightWood);
                Vessel(a, .71f, .17f, -1.33f, .13f, .29f, Pot);
                Vessel(a, .97f, .17f, -1.26f, .105f, .25f, Clay);
                Vessel(a, 1.56f, 0, -.82f, .17f, .36f, Clay);
            }
        }

        static Vector3 CanopyPoint(float x, float z, int side)
        {
            // The central rope is taut; the two cloth slopes sag between it and the lower rails.
            float y = 2.52f - .65f * z - .13f * Mathf.Sin(z * Mathf.PI) + .07f * x * x / (1.81f * 1.81f);
            return P(x, y, .12f + side * 1.37f * z);
        }

        static void Market(Form a)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                {
                    float x = side * 1.53f, z = .12f + end * 1.14f;
                    a.Box(x, 0, z, .22f, .15f, .22f, Stone);
                    a.Box(x, .12f, z, .12f, 1.75f, .12f, Timber);
                }
                a.Box(side * 1.53f, 1.82f, .12f, .12f, .09f, 2.52f, LightWood);
                a.Box(side * 1.53f, 1.88f, .12f, .12f, .60f, .12f, LightWood);
            }
            a.Box(0, 2.345f, .12f, 3.77f, .105f, .12f, DarkWood);
            const int stripes = 7;
            for (int j = 0; j < stripes; j++)
            {
                float x0 = -1.84f + 3.68f * j / stripes, x1 = -1.84f + 3.68f * (j + 1) / stripes;
                uint color = (j & 1) == 0 ? Jade : Linen;
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float t = k / 3f, u = (k + 1) / 3f;
                        Vector3 p = CanopyPoint(x0, t, side), q = CanopyPoint(x1, t, side);
                        Vector3 r = CanopyPoint(x1, u, side), s = CanopyPoint(x0, u, side);
                        a.Quad(p, q, r, s, Vector3.up, color);
                        if (!a.simple) a.Quad(s, r, q, p, Vector3.down, Shade(color, -8));
                    }
                    Vector3 l = CanopyPoint(x0, 1, side), rEdge = CanopyPoint(x1, 1, side);
                    Vector3 drop = P(0, -.16f, side * .025f);
                    a.Quad(l, rEdge, rEdge + drop, l + drop, Vector3.forward * side, Shade(color, -5));
                    a.Tri(l + drop, (l + rEdge) * .5f + drop * 1.65f, rEdge + drop, Vector3.forward * side, Shade(color, -5));
                }
            }
            a.Box(0, .12f, -.81f, 2.67f, .52f, .53f, Timber);
            a.Box(0, .63f, -.81f, 2.82f, .12f, .67f, LightWood);
            for (int i = 0; i < 3; i++)
            {
                float x = -.88f + .88f * i;
                uint goods = i == 0 ? 0xc18c49u : (i == 1 ? 0x8f9b66u : 0xc27a55u);
                a.Box(x, .75f, -.81f, .68f, .11f, .46f, Shade(LightWood, 14));
                if (a.simple) a.Round(x, .85f, -.81f, .24f, .16f, .16f, .46f, goods, 6);
                else
                {
                    for (int k = 0; k < 5; k++)
                        a.Round(x + (k % 3 - 1) * .156f + (k / 3) * .07f, .855f, -.91f + (k / 3) * .16f,
                                .097f, .101f, .135f, .63f, Shade(goods, k * 2 - 4), 7);
                }
            }
            Vessel(a, -1.47f, 0, -.66f, .23f, .50f, Pot);
            if (!a.simple)
            {
                a.Box(.85f, 0, .53f, .81f, .41f, .62f, LightWood);
                Vessel(a, .82f, .41f, .53f, .24f, .51f, Clay);
                Vessel(a, 1.43f, 0, .47f, .17f, .32f, Pot);
                a.Beam(P(1.53f, 1.83f, -.99f), P(1.73f, 1.83f, -1.46f), .07f, .07f, Timber);
                a.Box(1.73f, 1.82f, -1.46f, .36f, .045f, .055f, Timber);
                Banner(a, 1.73f, 1.81f, -1.46f, .30f, .65f, RedCloth);
            }
        }

        static void Ladder(Form a, float x, float y, float zLow, float top, float zHigh, float width, int rungs)
        {
            Vector3 lo = P(x, y + .045f, zLow), hi = P(x, top, zHigh);
            Vector3 across = Vector3.right * width * .5f;
            a.Box(x - width * .5f, y, zLow, .103f, .074f, .14f, Timber);
            a.Box(x + width * .5f, y, zLow, .103f, .074f, .14f, Timber);
            a.Beam(lo - across, hi - across, .085f, .085f, LightWood);
            a.Beam(lo + across, hi + across, .085f, .085f, LightWood);
            for (int j = 1; j <= rungs; j++)
            {
                Vector3 p = Vector3.Lerp(lo, hi, j / (float)(rungs + 1));
                a.Beam(p - across, p + across, .064f, .07f, Shade(LightWood, 8));
            }
        }

        static void Watchtower(Form a)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                {
                    float x = side * .94f, z = end * .87f;
                    a.Box(x, 0, z, .40f, .21f, .40f, Stone);
                    a.Beam(P(x, .18f, z), P(x * .88f, 2.20f, z * .88f), .19f, .19f, Timber);
                    a.Box(side * .91f, 2.22f, end * .85f, .15f, 1.54f, .15f, Lacquer);
                }
                a.Beam(P(-.88f, .43f, side * .82f), P(.84f, 2.04f, side * .78f), .105f, .10f, LightWood);
                a.Beam(P(side * .89f, .43f, -.84f), P(side * .82f, 2.04f, .78f), .105f, .10f, LightWood);
                if (!a.simple)
                {
                    a.Beam(P(.88f, .43f, side * .82f), P(-.84f, 2.04f, side * .78f), .095f, .09f, Timber);
                    a.Beam(P(side * .89f, .43f, .84f), P(side * .82f, 2.04f, -.78f), .095f, .09f, Timber);
                }
            }
            a.Box(0, 2.03f, 0, 2.63f, .23f, 2.47f, DarkWood);
            a.Box(0, 2.24f, 0, 2.73f, .11f, 2.56f, LightWood);
            for (int side = -1; side <= 1; side += 2)
            {
                a.Box(side * 1.20f, 2.34f, .02f, .11f, .39f, 2.28f, Lacquer);
                a.Box(side * 1.20f, 2.72f, .02f, .155f, .075f, 2.34f, LightWood);
                a.Box(side * .85f, 2.34f, -1.08f, .70f, .39f, .10f, Lacquer);
                a.Box(side * .85f, 2.72f, -1.08f, .74f, .075f, .15f, LightWood);
            }
            a.Box(0, 2.34f, 1.12f, 2.35f, .39f, .12f, Lacquer);
            a.Box(0, 2.72f, 1.12f, 2.40f, .075f, .16f, LightWood);
            a.Box(0, 3.63f, 0, 2.19f, .15f, 2.04f, DarkWood);
            Ladder(a, 0, 0, -1.76f, 2.36f, -1.04f, .53f, a.simple ? 5 : 8);
            Banner(a, -.82f, 3.61f, -.91f, .36f, .69f, RedCloth);
            Roof(a, new RoofShape(0, 0, 1.63f, 1.54f, 3.80f, .88f, .36f, .20f), Slate, Ridge);
        }

        static void ScaffoldFrame(Form a, TownBuildingKind kind)
        {
            bool hall = kind == TownBuildingKind.Hall, tower = kind == TownBuildingKind.Watchtower;
            float x = hall ? 3.53f : (tower ? 1.40f : 1.65f);
            float z = hall ? 2.0f : 1.25f;
            float upper = hall ? 3.22f : (tower ? 3.84f : 2.07f);
            int bays = hall ? 4 : 2;
            for (int end = -1; end <= 1; end += 2)
            {
                float dz = end * z;
                for (int i = 0; i <= bays; i++)
                {
                    float px = -x + 2f * x * i / bays;
                    a.Box(px, 0, dz, .21f, .12f, .21f, Stone);
                    a.Beam(P(px, .09f, dz), P(px, upper + .32f + (i % 2) * .1f, dz), .103f, .103f, Reed);
                    if (i < bays)
                        a.Beam(P(px, .28f, dz), P(px + 2 * x / bays, upper * .78f, dz), .081f, .082f, LightWood);
                    for (int k = 1; k <= 2; k++)
                        a.Box(px, upper * k * .40f - .03f, dz, .133f, .075f, .132f, DarkWood);
                }
                for (int k = 1; k <= 2; k++)
                    a.Beam(P(-x - .11f, upper * k * .4f, dz), P(x + .11f, upper * k * .4f, dz), .09f, .09f, 0xbfa374);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                a.Beam(P(side * x, .25f, -z), P(side * x, upper * .8f, z), .085f, .085f, LightWood);
                a.Beam(P(side * x, upper * .8f, -z), P(side * x, upper * .8f, z), .09f, .09f, Reed);
                a.Box(side * (x - .11f), upper * .8f + .03f, 0, .34f, .09f, 2 * z + .18f, LightWood);
            }
            a.Box(0, upper * .4f + .025f, -z + .08f, 2 * x + .15f, .09f, .37f, Timber);
            Ladder(a, -x * .65f, 0, -z - .56f, upper * .4f + .14f, -z + .11f, .42f, hall || tower ? 5 : 3);
            for (int k = 0; k < 3; k++)
                a.Box(x * .40f, .02f + k * .09f, -.25f + k * .035f, x * .95f, .09f, .29f, Shade(LightWood, k * 4));
        }

        static void Traveller(Form a, float x, float z, float scale, uint coat, bool strawHat, int stride, bool pack)
        {
            Vector3 At(float dx, float y, float dz) => P(x + scale * dx, scale * y, z + scale * dz);
            void Turn(float dx, float y, float dz, float rx, float rz, float h, float top, uint color, int n = 8)
                => a.Round(x + scale * dx, scale * y, z + scale * dz, scale * rx, scale * rz, scale * h, top, color, n);
            for (int side = -1; side <= 1; side += 2)
            {
                float swing = side * stride * .087f;
                Vector3 foot = At(side * .089f, .07f, swing);
                a.Beam(At(side * .084f, .38f, -.006f), foot, .095f * scale, .098f * scale, DarkWood);
                a.Box(foot.x, 0, foot.z + scale * .033f, .102f * scale, .085f * scale, .188f * scale, Hair);
                Vector3 elbow = At(side * .19f, .64f, -swing * .76f);
                Vector3 wrist = At(side * .193f, .55f, .055f - swing);
                a.Beam(At(side * .128f, .804f, .01f), elbow, .113f * scale, .113f * scale, coat);
                a.Beam(elbow, wrist, .093f * scale, .093f * scale, coat);
                a.Round(wrist.x, wrist.y - scale * .045f, wrist.z, .044f * scale, .045f * scale, .067f * scale, .87f, Skin, 6);
            }
            Turn(0, .237f, -.014f, .194f, .142f, .343f, .65f, coat);
            Turn(0, .567f, .002f, .132f, .099f, .253f, 1.18f, coat);
            Turn(0, .529f, -.002f, .144f, .108f, .071f, .97f, DarkWood);
            a.Beam(At(-.102f, .80f, .081f), At(.068f, .63f, .113f), .028f * scale, .027f * scale, Linen);
            a.Beam(At(.102f, .801f, .081f), At(-.02f, .70f, .114f), .028f * scale, .026f * scale, Linen);
            Turn(0, .805f, .007f, .064f, .064f, .103f, 1, Skin);
            Turn(0, .865f, .018f, .104f, .10f, .154f, 1.02f, Skin);
            Turn(0, 1.006f, .011f, .113f, .106f, .065f, .76f, Hair);
            if (strawHat)
            {
                Turn(0, 1.04f, .004f, .241f, .235f, .026f, 1, Shade(Thatch, -15), 10);
                Turn(0, 1.065f, .004f, .241f, .235f, .138f, .18f, Reed, 10);
            }
            else
            {
                Turn(0, .994f, .013f, .118f, .111f, .054f, 1.01f, Indigo);
                Turn(0, 1.048f, -.013f, .068f, .065f, .088f, .69f, Hair);
            }
            if (pack)
            {
                Turn(0, .43f, -.145f, .119f, .094f, .25f, 1.04f, Thatch);
                Turn(0, .661f, -.145f, .128f, .102f, .034f, 1, Timber);
            }
        }

        static void Travellers(Form a)
        {
            Traveller(a, .08f, .66f, 1.00f, Indigo, true, 1, true);
            Traveller(a, -.40f, -.12f, .94f, RedCloth, false, -1, false);
            Traveller(a, .40f, -.56f, .97f, Jade, true, 1, false);
            // The rear porter balances two covered panniers on a shoulder yoke.
            const float z = -.56f;
            a.Beam(P(-.08f, .82f, z), P(.91f, .83f, z), .045f, .046f, LightWood);
            for (int end = 0; end < 2; end++)
            {
                float x = end == 0 ? -.044f : .866f;
                a.Beam(P(x, .81f, z), P(x, .54f, z), .026f, .027f, Timber);
                a.Round(x, .31f, z, .136f, .132f, .20f, 1.18f, Thatch, 8);
                a.Round(x, .505f, z, .16f, .157f, .055f, .72f, Linen, 8);
            }
        }

        static void Wheel(Form a, float x, float z)
        {
            const float radius = .46f, inner = .369f, halfWidth = .045f;
            Vector3 center = P(x, radius, z), across = Vector3.right * halfWidth;
            for (int j = 0; j < 16; j++)
            {
                float t = 2 * Mathf.PI * j / 16, u = 2 * Mathf.PI * ((j + 1) % 16) / 16;
                Vector3 p = P(0, Mathf.Cos(t), Mathf.Sin(t)), q = P(0, Mathf.Cos(u), Mathf.Sin(u));
                Vector3 outerA = center + p * radius, outerB = center + q * radius;
                Vector3 innerA = center + p * inner, innerB = center + q * inner;
                a.Quad(outerA - across, outerB - across, outerB + across, outerA + across, p + q, DarkWood);
                a.Quad(innerA - across, innerB - across, innerB + across, innerA + across, -p - q, Timber);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 offset = across * side;
                    a.Quad(innerA + offset, innerB + offset, outerB + offset, outerA + offset, offset, LightWood);
                }
                if ((j & 1) == 0) a.Beam(center + p * .064f, innerA + p * .02f, .047f, .053f, LightWood);
            }
            a.Beam(center - Vector3.right * .095f, center + Vector3.right * .095f, .139f, .142f, Timber);
        }

        static void Handcart(Form a)
        {
            Wheel(a, -.56f, -.20f);
            Wheel(a, .56f, -.20f);
            a.Beam(P(-.60f, .46f, -.20f), P(.60f, .46f, -.20f), .10f, .10f, DarkWood);
            a.Box(0, .49f, -.23f, .97f, .12f, 1.60f, LightWood);
            for (int side = -1; side <= 1; side += 2)
            {
                a.Beam(P(side * .42f, .48f, -1.04f), P(side * .21f, .57f, 1.30f), .064f, .083f, Timber);
                for (int k = 0; k < 3; k++)
                    a.Box(side * .46f, .60f, -.91f + .64f * k, .057f, .30f, .067f, Timber);
                a.Box(side * .46f, .81f, -.26f, .067f, .083f, 1.42f, Timber);
            }
            a.Box(0, .81f, -.94f, .94f, .087f, .062f, Timber);
            a.Box(-.13f, .61f, -.60f, .55f, .35f, .60f, Thatch);
            for (int side = -1; side <= 1; side += 2)
                a.Box(-.13f + side * .155f, .61f, -.60f, .055f, .365f, .611f, DarkWood);
            Vessel(a, .226f, .61f, .109f, .175f, .443f, Pot);
            a.Box(-.178f, .61f, .075f, .36f, .29f, .43f, Jade);
            a.Box(-.178f, .61f, .075f, .07f, .30f, .44f, Reed);
            Traveller(a, 0, 1.23f, .99f, RedCloth, true, -1, false);
        }

        readonly struct RoofShape
        {
            internal readonly float x, z, w, d, ridge, eave, rise, upturn;
            internal RoofShape(float x, float z, float w, float d, float eave, float rise, float ridgeRatio, float upturn)
            {
                this.x = x; this.z = z; this.w = w; this.d = d; this.eave = eave;
                this.rise = rise; ridge = w * ridgeRatio; this.upturn = upturn;
            }

            internal float Span(int face, float t) => face < 2 ? Mathf.Lerp(w, ridge, t) : d * (1 - t);

            // t travels from the eave to the ridge. Both adjoining slopes agree along each hip.
            internal Vector3 Point(int face, float u, float t)
            {
                float side = (face & 1) == 0 ? -1 : 1;
                float width = Mathf.Lerp(w, ridge, t);
                float depth = d * (1 - t);
                float curl = u * u * (1 - t);
                float y = eave + rise * t * (.64f + .36f * t) + upturn * curl * curl;
                return face < 2 ? P(x + u * width, y, z + side * depth) : P(x + side * width, y, z + u * depth);
            }
        }

        static void Roof(Form a, RoofShape roof, uint tile, uint cap)
        {
            int courses = a.simple ? 2 : 4;
            float lip = Mathf.Clamp(roof.d * .082f, .08f, .16f);
            for (int face = 0; face < 4; face++)
            {
                int divisions = a.simple ? 4 : (face < 2 ? 12 : 8);
                Vector3 outwards = face < 2 ? Vector3.forward : Vector3.right;
                if ((face & 1) == 0) outwards = -outwards;
                for (int j = 0; j < divisions; j++)
                {
                    float u = -1 + 2f * j / divisions, v = -1 + 2f * (j + 1) / divisions;
                    Vector3 start = roof.Point(face, u, 0), end = roof.Point(face, v, 0);
                    a.Quad(start, end, end - Vector3.up * lip, start - Vector3.up * lip, outwards, Shade(tile, -20));
                    a.Tri(P(roof.x, roof.eave - lip, roof.z), start - Vector3.up * lip, end - Vector3.up * lip,
                          Vector3.down, DarkWood);
                    for (int k = 0; k < courses; k++)
                    {
                        float t = (float)k / courses, next = (float)(k + 1) / courses;
                        int variation = a.simple ? 0 : (j * 5 + k * 3 + face) % 7 - 3;
                        a.Quad(roof.Point(face, u, t), roof.Point(face, v, t), roof.Point(face, v, next),
                               roof.Point(face, u, next), Vector3.up, Shade(tile, variation));
                    }
                }
                if (!a.simple) TileRolls(a, roof, face, tile);
            }
            float crestY = roof.eave + roof.rise;
            float thick = Mathf.Clamp(roof.d * .08f, .08f, .145f);
            a.Box(roof.x, crestY - .025f, roof.z, 2 * roof.ridge + .14f, thick, thick * 1.35f, cap);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 tip = P(roof.x + sign * (roof.ridge + .12f), crestY + thick * .9f, roof.z);
                a.Beam(tip - P(sign * .19f, .035f, 0), tip + P(sign * .075f, roof.upturn * .55f, 0), thick, thick, cap);
                if (a.simple) continue;
                for (int face = 0; face <= 1; face++)
                {
                    for (int k = 0; k < courses; k++)
                    {
                        Vector3 p = roof.Point(face, sign, (float)k / courses);
                        Vector3 q = roof.Point(face, sign, (float)(k + 1) / courses);
                        a.Beam(p + Vector3.up * .018f, q + Vector3.up * .018f, thick * .62f, thick * .60f, cap);
                    }
                }
            }
        }

        static void TileRolls(Form a, RoofShape roof, int face, uint tile)
        {
            float half = roof.Span(face, 0);
            int gaps = Mathf.Max(3, Mathf.RoundToInt(2 * half / .29f));
            float loss = face < 2 ? roof.w - roof.ridge : roof.d;
            Vector3 edge = (face < 2 ? Vector3.right : Vector3.forward) * .035f;
            Vector3 lift = Vector3.up * .038f;
            for (int j = 1; j < gaps; j++)
            {
                float lateral = half * (-1 + 2f * j / gaps);
                float last = Mathf.Min(.995f, (half - Mathf.Abs(lateral)) / loss);
                Vector3 p = roof.Point(face, lateral / half, 0) + Vector3.up * .008f;
                for (int k = 1; k <= 3; k++)
                {
                    float t = last * k / 3;
                    Vector3 q = roof.Point(face, lateral / roof.Span(face, t), t) + Vector3.up * .008f;
                    a.Quad(p - edge, q - edge, q + lift, p + lift, Vector3.up, Shade(tile, 7));
                    a.Quad(p + lift, q + lift, q + edge, p + edge, Vector3.up, Shade(tile, 1));
                    p = q;
                }
            }
            int rows = Mathf.Clamp(Mathf.RoundToInt((face < 2 ? roof.d : loss) / .38f), 3, 7);
            for (int j = 0; j < gaps; j++)
            {
                float left = half * (-1 + 2 * (j + .15f) / gaps), right = half * (-1 + 2 * (j + .85f) / gaps);
                for (int k = 1; k < rows; k++)
                {
                    float t = (k + (j % 2) * .28f) / rows, end = t + .013f;
                    float span = roof.Span(face, t), next = roof.Span(face, end);
                    if (left < -next || right > next) continue;
                    Vector3 lip = Vector3.up * .019f;
                    a.Quad(roof.Point(face, left / span, t) + lip, roof.Point(face, right / span, t) + lip,
                           roof.Point(face, right / next, end) + lip, roof.Point(face, left / next, end) + lip,
                           Vector3.up, Shade(tile, -11));
                }
            }
        }

        static void Steps(Form a, float x, float frontZ, float level, float width, float run, int count)
        {
            float step = run / count;
            for (int i = 0; i < count; i++)
                a.Box(x, 0, frontZ - run + step * (i + .5f), width, level * (i + 1) / count, step + .005f,
                      (i & 1) == 0 ? StoneCap : Shade(StoneCap, -8));
        }

        static void Room(Form a, float x, float floor, float z, float width, float height, float depth, uint wall, uint post)
        {
            a.Box(x, floor, z, width, height, depth, wall);
            a.Box(x, floor, z, width + .07f, .13f, depth + .07f, post);
            a.Box(x, floor + height - .12f, z, width + .09f, .15f, depth + .09f, post);
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                    a.Box(x + ix * width * .5f, floor, z + iz * depth * .5f, .12f, height, .12f, post);
        }

        // A bay's local u runs across its facade. side=0 faces the street (-Z).
        static void BayPiece(Form a, Vector3 origin, int side, float u, float y, float outwards,
                             float width, float height, float thickness, uint color)
        {
            if (side == 0)
                a.Box(origin.x + u, origin.y + y, origin.z - outwards, width, height, thickness, color);
            else
                a.Box(origin.x + side * outwards, origin.y + y, origin.z + u, thickness, height, width, color);
        }

        static void Window(Form a, Vector3 origin, float w, float h, int side = 0)
        {
            BayPiece(a, origin, side, 0, 0, .027f, w, h, .065f, DarkWood);
            BayPiece(a, origin, side, 0, .055f, .065f, w - .12f, h - .11f, .035f, Ink);
            BayPiece(a, origin, side, 0, -.035f, .07f, w + .09f, .09f, .12f, LightWood);
            if (a.simple) return;
            int slats = Mathf.Max(2, Mathf.RoundToInt(w / .20f));
            for (int i = 1; i < slats; i++)
                BayPiece(a, origin, side, -w * .5f + w * i / slats, .055f, .092f, .038f, h - .11f, .045f, LightWood);
            BayPiece(a, origin, side, 0, h * .52f, .091f, w - .08f, .045f, .045f, LightWood);
        }

        static void Door(Form a, Vector3 origin, float width, float height, uint panels)
        {
            BayPiece(a, origin, 0, 0, 0, .025f, width + .16f, height + .09f, .08f, DarkWood);
            BayPiece(a, origin, 0, 0, 0, .074f, width, height, .06f, panels);
            BayPiece(a, origin, 0, 0, 0, .109f, .036f, height, .036f, DarkWood);
            if (a.simple) return;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float u = sign * width * .25f;
                BayPiece(a, origin, 0, u, height * .50f, .114f, width * .38f, height * .38f, .034f, Shade(panels, -14));
                BayPiece(a, origin, 0, u, height * .15f, .114f, width * .38f, height * .22f, .034f, Shade(panels, -12));
                BayPiece(a, origin, 0, sign * .07f, height * .43f, .144f, .047f, .058f, .03f, Gold);
            }
        }

        static void Pillar(Form a, float x, float bottom, float z, float radius, float top, uint wood)
        {
            a.Round(x, bottom, z, radius * 1.46f, radius * 1.46f, .14f, .88f, StoneCap, a.simple ? 4 : 8);
            a.Round(x, bottom + .12f, z, radius, radius, top - bottom - .12f, .94f, wood, a.simple ? 4 : 8);
            a.Box(x, top - .14f, z, radius * 2.75f, .16f, radius * 2.75f, Shade(wood, -11));
            if (!a.simple)
            {
                a.Box(x, top - .045f, z, radius * 4.6f, .12f, radius * 1.75f, wood);
                a.Box(x, top + .04f, z, radius * 2.2f, .1f, radius * 4.2f, LightWood);
            }
        }

        static void Vessel(Form a, float x, float y, float z, float radius, float height, uint body)
        {
            int n = a.simple ? 6 : 10;
            a.Round(x, y, z, radius * .63f, radius * .63f, .48f * height, 1.58f, body, n);
            a.Round(x, y + .48f * height, z, radius, radius, .36f * height, .57f, body, n);
            a.Round(x, y + .84f * height, z, radius * .60f, radius * .60f, .16f * height, 1.10f, Shade(body, 12), n);
            a.Round(x, y + height - .001f, z, radius * .46f, radius * .46f, .003f, 1, Ink, n);
        }

        static void Banner(Form a, float x, float y, float z, float w, float h, uint cloth)
        {
            Vector3 p = P(x - w / 2, y, z), q = P(x + w / 2, y, z);
            Vector3 l = p + P(.035f, -h * .91f, -.075f), r = q + P(-.01f, -h, -.04f);
            Vector3 m = P(x + .03f, y - h * .84f, z - .055f);
            Vector3 mid = (p + q) * .5f, rear = Vector3.forward * .012f;
            a.Quad(p, mid, m, l, Vector3.back, cloth);
            a.Quad(mid, q, r, m, Vector3.back, cloth);
            a.Quad(l + rear, m + rear, mid + rear, p + rear, Vector3.forward, Shade(cloth, -5));
            a.Quad(m + rear, r + rear, q + rear, mid + rear, Vector3.forward, Shade(cloth, -5));
            if (a.simple) return;
            a.Box(x, y - h * .28f, z - .034f, w * .69f, .035f, .036f, Gold);
            a.Box(x, y - h * .55f, z - .064f, .035f, h * .22f, .04f, Gold);
        }

        // Every piece of a prototype enters the same vertex-coloured submesh. Hard edges
        // deliberately get separate normals, including each of the bent roof panels.
        sealed class Form
        {
            internal readonly bool simple;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<int> indices = new List<int>();
            internal Form(bool simple) { this.simple = simple; }

            void Vertex(Vector3 point, Vector3 normal, uint color)
            {
                vertices.Add(point);
                normals.Add(normal);
                colors.Add(new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255));
            }

            internal void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, uint color)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, outward) < 0) { var swap = b; b = c; c = swap; n = -n; }
                n.Normalize();
                int i = vertices.Count;
                Vertex(a, n, color); Vertex(b, n, color); Vertex(c, n, color);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            }

            internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, uint color)
            {
                if ((d - c).sqrMagnitude < 1e-12f) { Tri(a, b, c, outward, color); return; }
                if ((b - a).sqrMagnitude < 1e-12f) { Tri(a, c, d, outward, color); return; }
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, outward) < 0) { var swap = b; b = d; d = swap; n = -n; }
                n.Normalize();
                int i = vertices.Count;
                Vertex(a, n, color); Vertex(b, n, color); Vertex(c, n, color); Vertex(d, n, color);
                indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
                indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
            }

            // Y denotes the bottom of a box or turned form.
            internal void Box(float x, float y, float z, float w, float h, float d, uint color)
            {
                var lo = P(x, y, z);
                Tube(lo, lo + Vector3.up * h, Vector3.right * (w * .5f), Vector3.forward * (d * .5f), color);
            }

            internal void Beam(Vector3 a, Vector3 b, float width, float depth, uint color)
            {
                Vector3 along = (b - a).normalized;
                Vector3 right = Vector3.Cross(along, Mathf.Abs(along.z) > .9f ? Vector3.up : Vector3.forward).normalized;
                Tube(a, b, right * (width * .5f), Vector3.Cross(right, along) * (depth * .5f), color);
            }

            void Tube(Vector3 a, Vector3 b, Vector3 right, Vector3 forward, uint color)
            {
                Vector3 p = a - right - forward, q = a - right + forward, r = a + right + forward, s = a + right - forward;
                Vector3 t = b - right - forward, u = b - right + forward, v = b + right + forward, w = b + right - forward;
                Quad(p, q, r, s, a - b, color); Quad(t, u, v, w, b - a, color);
                Quad(p, q, u, t, -right, color); Quad(q, r, v, u, forward, color);
                Quad(r, s, w, v, right, color); Quad(s, p, t, w, -forward, color);
            }

            internal void Round(float x, float y, float z, float rx, float rz, float h,
                                float topRatio, uint color, int sides = 8)
            {
                var lo = P(x, y, z);
                var hi = lo + Vector3.up * h;
                Vector3 previous = P(rx, 0, 0);
                for (int i = 1; i <= sides; i++)
                {
                    float angle = (i % sides) * (2 * Mathf.PI / sides);
                    Vector3 next = P(rx * Mathf.Cos(angle), 0, rz * Mathf.Sin(angle));
                    Quad(lo + previous, lo + next, hi + next * topRatio, hi + previous * topRatio, previous + next, color);
                    Tri(lo, lo + previous, lo + next, Vector3.down, color);
                    if (topRatio > 0) Tri(hi, hi + next * topRatio, hi + previous * topRatio, Vector3.up, color);
                    previous = next;
                }
            }

            internal Mesh Finish(string name) => Finish(name,0);

            // Opt in only static building prototypes. The same Form is used
            // to author people, rain gear, vehicles, livestock and furniture.
            internal Mesh FinishBuilding(string name) => Finish(name,CityModernModels.RoofSurface);

            internal Mesh Finish(string name,float surfaceTag)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
                if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0, true);
                var heights = new List<Vector2>(vertices.Count);
                Bounds bounds = mesh.bounds;
                float scale = .999f / Mathf.Max(.001f, bounds.size.y);
                for(int i=0;i<vertices.Count;i++)
                {
                    float tag=surfaceTag==CityModernModels.RoofSurface && normals[i].y<=.3f ? 0 : surfaceTag;
                    heights.Add(new Vector2(.0005f + (vertices[i].y - bounds.min.y) * scale, tag));
                }
                mesh.SetUVs(0, heights);
                return mesh;
            }
        }
    }
}
