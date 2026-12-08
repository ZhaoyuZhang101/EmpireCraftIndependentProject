using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// Procedural 3D Nightlife Architecture (文化路灯、夜市灯棚、光学灯晕):
    ///   - Cultural street lamps evolving from East Asian Palace Lanterns / Stone Tōrō / Classical Braziers / Iron Oil Lamps
    ///     into ornate hooded Cast-Iron Double Electric Street Lamps with warm incandescent tungsten glass globes.
    ///   - 3 distinct 3D Night Market stalls with overhead red/gold paper-lantern festoons and charcoal braziers.
    ///   - Camera-facing optical aerial coronas right around each lit lantern/globe + subtle specular ground sheen
    ///     paired with 24 real physical multi-light shader point sources (TownWatchLighting).
    /// </summary>
    public static partial class TownArchitecture
    {
        enum LampArchetype : byte { EastAsianPalace, JapanToro, ClassicalBrazier, EuroIron, ElectricDouble }

        static readonly Dictionary<(LampArchetype, bool), Mesh> streetLampPosts = new();
        static readonly Dictionary<LampArchetype, Mesh> streetLampGlows = new();
        static readonly Dictionary<LampArchetype, Mesh> streetLampCoronas = new();
        static readonly Dictionary<(CultureStyle, int, bool), Mesh> nightStallBodies = new();
        static readonly Dictionary<(int, bool), Mesh> nightStallGlows = new();
        static readonly Dictionary<(int, bool), Mesh> nightStallCoronas = new();
        static readonly Dictionary<uint, Mesh> glowDiscMeshes = new();
        static Mesh torchCoronaMesh;
        static Material nightGlowMaterial;
        static Material nightCoronaMaterial;
        static Material nightCoronaSteadyMaterial;
        static Material nightEmissiveMaterial;

        static LampArchetype LampStyleOf(string family, TownNightStage stage)
        {
            if (stage >= TownNightStage.ElectricNight) return LampArchetype.ElectricDouble;
            return StyleOf(family) switch
            {
                CultureStyle.Japan => LampArchetype.JapanToro,
                CultureStyle.Huaxia or CultureStyle.Shanhai or CultureStyle.Manzhou or CultureStyle.Xizang => LampArchetype.EastAsianPalace,
                CultureStyle.Roma or CultureStyle.Egypt or CultureStyle.Arab or CultureStyle.Persepolis
                    or CultureStyle.India or CultureStyle.Kosher or CultureStyle.Swahili or CultureStyle.Aztec => LampArchetype.ClassicalBrazier,
                CultureStyle.China or CultureStyle.Corporate => LampArchetype.ElectricDouble,
                _ => LampArchetype.EuroIron
            };
        }

        internal static Vector3 StreetLampLightLocalOffset(string family, TownNightStage stage) =>
            LampStyleOf(family, stage) switch
            {
                LampArchetype.EastAsianPalace => new Vector3(0f, 2.08f, 0.54f),
                LampArchetype.JapanToro => new Vector3(0f, 1.82f, 0f),
                LampArchetype.ClassicalBrazier => new Vector3(0f, 2.50f, 0f),
                LampArchetype.ElectricDouble => new Vector3(0f, 2.94f, 0f),
                _ => new Vector3(0f, 2.08f, 0.48f)
            };

        internal static Material NightGlowMaterial()
        {
            if (nightGlowMaterial) return nightGlowMaterial;
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("Sprites/Default");
            nightGlowMaterial = new Material(shader) { name = "TownNightGlowGround", hideFlags = HideFlags.DontSave };
            nightGlowMaterial.SetFloat("_Billboard", 0f);
            nightGlowMaterial.SetFloat("_Flicker", 0.03f);
            nightGlowMaterial.SetFloat("_Boost", 1.95f);
            nightGlowMaterial.SetFloat("_Sheen", 0.045f);
            return nightGlowMaterial;
        }

        internal static Material NightCoronaMaterial(bool steady)
        {
            if (steady && nightCoronaSteadyMaterial) return nightCoronaSteadyMaterial;
            if (!steady && nightCoronaMaterial) return nightCoronaMaterial;
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader)
            {
                name = steady ? "TownNightCoronaSteady" : "TownNightCoronaFlicker",
                hideFlags = HideFlags.DontSave
            };
            mat.SetFloat("_Billboard", 1f);
            mat.SetFloat("_Flicker", steady ? 0f : 0.045f);
            if (steady) nightCoronaSteadyMaterial = mat;
            else nightCoronaMaterial = mat;
            return mat;
        }

        internal static Material NightEmissiveMaterial()
        {
            if (nightEmissiveMaterial) return nightEmissiveMaterial;
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint");
            if (!shader) shader = Shader.Find("ORBIS/CivilizationDemo/VolleyGlint");
            if (!shader) shader = Shader.Find("Sprites/Default");
            nightEmissiveMaterial = new Material(shader) { name = "TownNightEmissive", hideFlags = HideFlags.DontSave };
            return nightEmissiveMaterial;
        }

        internal static GameObject NightEmissiveObject(Transform parent, string name, Mesh mesh)
        {
            var go = new GameObject(name) { layer = parent ? parent.gameObject.layer : 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = NightEmissiveMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        internal static GameObject NightCoronaObject(Transform parent, string name, Mesh mesh, bool steady)
        {
            var go = new GameObject(name) { layer = parent ? parent.gameObject.layer : 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = NightCoronaMaterial(steady);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        internal static GameObject NightGlowPoolObject(Transform parent, string name, float radius, Color32 color, Vector3 localOffset = default)
        {
            var go = new GameObject(name) { layer = parent ? parent.gameObject.layer : 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = NightGlowPoolMesh(color);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = NightGlowMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localPosition = new Vector3(localOffset.x, 0f, localOffset.z);
            go.transform.localScale = new Vector3(radius, 1f, radius);
            return go;
        }

        static Mesh NightGlowPoolMesh(Color32 color)
        {
            uint key = ((uint)color.r << 24) | ((uint)color.g << 16) | ((uint)color.b << 8) | color.a;
            if (glowDiscMeshes.TryGetValue(key, out var cached) && cached) return cached;
            var m = new Mesh { name = "TownNightGlowPool", hideFlags = HideFlags.DontSave };
            m.vertices = new[]
            {
                new Vector3(-1f, 0.045f, -1f),
                new Vector3(1f, 0.045f, -1f),
                new Vector3(1f, 0.045f, 1f),
                new Vector3(-1f, 0.045f, 1f)
            };
            m.uv = new[]
            {
                new Vector2(-1f, -1f),
                new Vector2(1f, -1f),
                new Vector2(1f, 1f),
                new Vector2(-1f, 1f)
            };
            m.uv2 = new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
            m.colors32 = new[] { color, color, color, color };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return glowDiscMeshes[key] = m;
        }

        static Mesh BuildCoronaBillboardMesh(string name, params (Vector3 pos, float radius, Color32 col)[] sprites)
        {
            int n = sprites.Length;
            var verts = new Vector3[n * 4];
            var uv = new Vector2[n * 4];
            var uv2 = new Vector2[n * 4];
            var cols = new Color32[n * 4];
            var tris = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                var (p, r, c) = sprites[i];
                int v = i * 4;
                verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = p;
                uv[v] = new Vector2(-1f, -1f);
                uv[v + 1] = new Vector2(1f, -1f);
                uv[v + 2] = new Vector2(1f, 1f);
                uv[v + 3] = new Vector2(-1f, 1f);
                var rVec = new Vector2(r, 0f);
                uv2[v] = uv2[v + 1] = uv2[v + 2] = uv2[v + 3] = rVec;
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c;
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.vertices = verts;
            m.uv = uv;
            m.uv2 = uv2;
            m.colors32 = cols;
            m.triangles = tris;
            // Generous local bounds so camera-facing billboard coronas never frustum-cull prematurely
            m.bounds = new Bounds(new Vector3(0f, 2.2f, 0f), new Vector3(5f, 5f, 5f));
            return m;
        }

        /// <summary>Camera-facing delicate optical bloom halo right around the lit street lamp head.</summary>
        internal static Mesh StreetLampCoronaMesh(string family, TownNightStage stage)
        {
            var arch = LampStyleOf(family, stage);
            if (streetLampCoronas.TryGetValue(arch, out var cached) && cached) return cached;
            var warmAmber = new Color32(255, 184, 86, 152);
            var warmFlame = new Color32(255, 168, 72, 162);
            var warmTungsten = new Color32(255, 224, 158, 138);

            Mesh m = arch switch
            {
                LampArchetype.EastAsianPalace => BuildCoronaBillboardMesh($"LampCorona_{arch}",
                    (new Vector3(0f, 2.12f, 0.54f), 0.78f, warmAmber)),
                LampArchetype.JapanToro => BuildCoronaBillboardMesh($"LampCorona_{arch}",
                    (new Vector3(0f, 1.82f, 0f), 0.70f, warmAmber)),
                LampArchetype.ClassicalBrazier => BuildCoronaBillboardMesh($"LampCorona_{arch}",
                    (new Vector3(0f, 2.54f, 0f), 0.80f, warmFlame)),
                LampArchetype.ElectricDouble => BuildCoronaBillboardMesh($"LampCorona_{arch}",
                    (new Vector3(-0.42f, 2.94f, 0f), 0.68f, warmTungsten),
                    (new Vector3(0.42f, 2.94f, 0f), 0.68f, warmTungsten)),
                _ => BuildCoronaBillboardMesh($"LampCorona_{arch}",
                    (new Vector3(0f, 2.10f, 0.48f), 0.72f, warmAmber))
            };
            return streetLampCoronas[arch] = m;
        }

        /// <summary>Camera-facing warm optical bloom halos along a Night Market stall's hanging lanterns & stove.</summary>
        internal static Mesh NightMarketStallCoronaMesh(int variant, bool electric)
        {
            int v = ((variant % 3) + 3) % 3;
            var key = (v, electric);
            if (nightStallCoronas.TryGetValue(key, out var cached) && cached) return cached;

            const float hw = 1.02f, hd = 0.62f, h = 1.96f;
            var redGlow = new Color32(255, 122, 58, 128);
            var goldGlow = electric ? new Color32(255, 218, 146, 126) : new Color32(255, 182, 78, 132);
            var list = new List<(Vector3, float, Color32)>(8);
            for (int i = 0; i < 5; i++)
            {
                float x = Mathf.Lerp(-hw * 0.92f, hw * 0.92f, i / 4f);
                float sag = (1f - Mathf.Abs(i - 2) * 0.5f) * 0.14f;
                var c = ((i + v) & 1) == 0 ? redGlow : goldGlow;
                list.Add((new Vector3(x, h - 0.30f - sag, -hd * 1.12f), 0.44f, c));
            }
            if (v == 0) list.Add((new Vector3(-0.56f, 0.66f, -0.05f), 0.48f, new Color32(255, 136, 52, 135)));
            else list.Add((new Vector3(0f, 0.96f, -hd * 0.68f), 0.42f, goldGlow));
            return nightStallCoronas[key] = BuildCoronaBillboardMesh($"StallCorona_{v}_{(electric ? 1 : 0)}", list.ToArray());
        }

        internal static Mesh TorchCoronaMesh()
        {
            if (torchCoronaMesh) return torchCoronaMesh;
            return torchCoronaMesh = BuildCoronaBillboardMesh("TorchCorona",
                (new Vector3(0f, 1.48f, 0.18f), 0.56f, new Color32(255, 152, 58, 142)));
        }

        /// <summary>Shaded structural street lamp post (visible day & night).</summary>
        internal static Mesh StreetLampPostMesh(string family, TownNightStage stage)
        {
            var arch = LampStyleOf(family, stage);
            var key = (arch, stage >= TownNightStage.ElectricNight);
            if (streetLampPosts.TryGetValue(key, out var cached) && cached) return cached;

            var a = new Form(false);
            const uint iron = 0x353b42, bronze = 0x7e6544, darkWood = 0x4e3222, vermilion = 0xa83c2c, granite = 0x8a877f;

            switch (arch)
            {
                case LampArchetype.EastAsianPalace:
                    // Stone plinth + crimson-lacquered timber column + upturned bracket arm + wooden palace lantern cap
                    a.Box(0, 0, 0, 0.36f, 0.24f, 0.36f, Stone);
                    a.Box(0, 0.24f, 0, 0.14f, 2.38f, 0.14f, darkWood);
                    a.Box(0, 0.34f, 0, 0.18f, 0.30f, 0.18f, vermilion);
                    // Projecting arm overhanging street (+Z)
                    a.Box(0, 2.52f, 0.28f, 0.10f, 0.10f, 0.68f, vermilion);
                    a.Beam(P(0, 2.08f, 0.06f), P(0, 2.52f, 0.42f), 0.07f, 0.07f, darkWood);
                    // Lantern roof cap & bottom finial frame
                    a.Round(0, 2.34f, 0.54f, 0.26f, 0.26f, 0.14f, 0.18f, Slate, 6);
                    a.Box(0, 1.88f, 0.54f, 0.22f, 0.06f, 0.22f, vermilion);
                    a.Box(0, 1.72f, 0.54f, 0.05f, 0.18f, 0.05f, Gold); // golden tassel
                    break;

                case LampArchetype.JapanToro:
                    // Traditional carved granite stone Tōrō street lantern (石灯笼)
                    a.Round(0, 0, 0, 0.32f, 0.32f, 0.24f, 0.85f, granite, 6);
                    a.Round(0, 0.24f, 0, 0.14f, 0.14f, 1.28f, 0.92f, granite, 6);
                    a.Round(0, 1.50f, 0, 0.28f, 0.28f, 0.14f, 1.0f, granite, 6);
                    a.Round(0, 2.02f, 0, 0.44f, 0.44f, 0.26f, 0.12f, Shade(granite, -14), 6);
                    a.Round(0, 2.28f, 0, 0.08f, 0.08f, 0.14f, 0.10f, granite, 6);
                    break;

                case LampArchetype.ClassicalBrazier:
                    // Fluted classical stone pillar + bronze fire-bowl tripod (青铜油灯柱)
                    a.Box(0, 0, 0, 0.40f, 0.26f, 0.40f, StoneCap);
                    a.Round(0, 0.26f, 0, 0.15f, 0.15f, 1.88f, 0.88f, Plaster, 8);
                    a.Box(0, 2.12f, 0, 0.34f, 0.12f, 0.34f, StoneCap);
                    a.Round(0, 2.24f, 0, 0.28f, 0.28f, 0.18f, 1.22f, bronze, 8);
                    break;

                case LampArchetype.ElectricDouble:
                    // Refined Victorian / Bund cast-iron & bronze hooded double boulevard streetlamp (铸铁双灯罩路灯)
                    a.Round(0, 0, 0, 0.25f, 0.25f, 0.40f, 0.68f, iron, 8);
                    a.Round(0, 0.40f, 0, 0.11f, 0.11f, 0.22f, 0.88f, bronze, 8);
                    a.Round(0, 0.62f, 0, 0.085f, 0.085f, 2.26f, 0.78f, iron, 8);
                    // Graceful twin curved bracket crossbar & brass scroll struts
                    a.Box(0, 2.74f, 0, 0.88f, 0.075f, 0.075f, iron);
                    a.Beam(P(-0.30f, 2.46f, 0), P(-0.42f, 2.74f, 0), 0.048f, 0.048f, bronze);
                    a.Beam(P(0.30f, 2.46f, 0), P(0.42f, 2.74f, 0), 0.048f, 0.048f, bronze);
                    a.Round(0, 2.82f, 0, 0.08f, 0.08f, 0.24f, 0.14f, bronze, 6);
                    // Decorative bronze base sockets + hooded dark-iron lamp caps above each globe!
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float x = s * 0.42f;
                        a.Round(x, 2.77f, 0, 0.12f, 0.12f, 0.06f, 1.0f, bronze, 8);
                        a.Round(x, 3.09f, 0, 0.22f, 0.22f, 0.11f, 0.18f, iron, 8); // downward-directing hood cap!
                        a.Round(x, 3.20f, 0, 0.045f, 0.045f, 0.07f, 0.2f, bronze, 6);
                    }
                    break;

                default:
                    // Medieval wrought-iron curved lamppost with lantern cage (欧式铁艺挂灯)
                    a.Box(0, 0, 0, 0.30f, 0.24f, 0.30f, Stone);
                    a.Round(0, 0.24f, 0, 0.09f, 0.09f, 2.28f, 0.82f, iron, 6);
                    a.Box(0, 2.44f, 0.24f, 0.08f, 0.08f, 0.56f, iron);
                    a.Round(0, 2.28f, 0.48f, 0.22f, 0.22f, 0.14f, 0.12f, iron, 6);
                    a.Box(0, 1.88f, 0.48f, 0.18f, 0.05f, 0.18f, iron);
                    break;
            }
            return streetLampPosts[key] = a.Finish($"StreetLampPost_{arch}");
        }

        /// <summary>Unlit emissive glowing lantern/bulb core (turned on at night!).</summary>
        internal static Mesh StreetLampGlowMesh(string family, TownNightStage stage)
        {
            var arch = LampStyleOf(family, stage);
            if (streetLampGlows.TryGetValue(arch, out var cached) && cached) return cached;

            var a = new Form(false);
            switch (arch)
            {
                case LampArchetype.EastAsianPalace:
                    // Rich warm amber-vermilion palace paper lantern with luminous inner candle heart
                    a.Round(0, 1.90f, 0.54f, 0.21f, 0.21f, 0.44f, 0.94f, 0xff9a32, 6);
                    a.Round(0, 1.98f, 0.54f, 0.14f, 0.14f, 0.28f, 0.96f, 0xffe49a, 6);
                    break;

                case LampArchetype.JapanToro:
                    a.Round(0, 1.64f, 0, 0.19f, 0.19f, 0.38f, 0.96f, 0xffb84d, 6);
                    break;

                case LampArchetype.ClassicalBrazier:
                    a.Round(0, 2.38f, 0, 0.22f, 0.22f, 0.34f, 0.18f, 0xff9d2e, 7);
                    a.Round(0, 2.40f, 0, 0.14f, 0.14f, 0.22f, 0.16f, 0xffe48c, 7);
                    break;

                case LampArchetype.ElectricDouble:
                    // Petite warm tungsten-gold glass lanterns tucked cleanly beneath the iron hoods (zero ghostly white blobs!)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float x = s * 0.42f;
                        a.Round(x, 2.83f, 0, 0.165f, 0.165f, 0.26f, 0.92f, 0xffd584, 8);
                        a.Round(x, 2.88f, 0, 0.115f, 0.115f, 0.16f, 0.92f, 0xfff0c4, 8);
                    }
                    break;

                default:
                    a.Round(0, 1.92f, 0.48f, 0.18f, 0.18f, 0.38f, 0.96f, 0xffbd52, 6);
                    break;
            }
            return streetLampGlows[arch] = a.Finish($"StreetLampGlow_{arch}");
        }

        /// <summary>Shaded 3D Night Market Stall structure (夜市摊位主体，仅夜间出摊).</summary>
        internal static Mesh NightMarketStallBodyMesh(string family, int variant, bool electric)
        {
            var style = StyleOf(family);
            int v = ((variant % 3) + 3) % 3;
            var key = (style, v, electric);
            if (nightStallBodies.TryGetValue(key, out var cached) && cached) return cached;

            var p = style == CultureStyle.Huaxia ? new Pigments(Earth, Timber, Slate, Lacquer, Stone) : Palette(style);
            var a = new Form(false);
            uint cloth = v == 0 ? 0xb8382cu : (v == 1 ? 0x385878u : 0xc47e2cu);
            uint clothStripe = v == 0 ? 0xebcb86u : (v == 1 ? 0xe5d4abu : 0xa63a2au);
            if (electric && v == 1) cloth = 0x2b6e7d;

            // Four sturdy corner posts & warm timber stall counter
            const float hw = 1.02f, hd = 0.62f, h = 1.96f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                a.Box(sx * hw, 0, sz * hd, 0.10f, h, 0.10f, p.beam);

            // Sloped festive cloth awning canopy with decorative valance border
            Taper(a, 0, h - 0.04f, 0, hw * 2.24f, hd * 2.28f, 0.42f, hw * 1.92f, hd * 1.40f, cloth);
            a.Box(0, h - 0.14f, -hd * 1.08f, hw * 2.22f, 0.18f, 0.06f, clothStripe);
            a.Box(0, h - 0.14f, hd * 1.08f, hw * 2.22f, 0.18f, 0.06f, clothStripe);

            // Front serving counter & wares tailored to stall variant
            a.Box(0, 0, -hd * 0.68f, hw * 1.94f, 0.78f, 0.46f, LightWood);
            a.Box(0, 0.78f, -hd * 0.68f, hw * 2.02f, 0.08f, 0.54f, p.beam);

            if (v == 0)
            {
                // Noodle & Dumpling Night Food Stall (宵夜食肆面摊): clay stove + steaming bamboo baskets & bowls
                a.Round(-0.56f, 0, -0.05f, 0.30f, 0.30f, 0.76f, 0.92f, Clay, 8);
                a.Round(-0.56f, 0.76f, -0.05f, 0.24f, 0.24f, 0.28f, 0.96f, 0xc7a368, 8); // bamboo steamer
                for (int i = 0; i < 3; i++)
                    a.Round(-0.08f + i * 0.36f, 0.86f, -hd * 0.68f, 0.11f, 0.11f, 0.09f, 1.15f, 0xf2ece0, 6);
                // Wooden dining bench in front
                a.Box(0.18f, 0, -hd * 1.48f, 1.28f, 0.42f, 0.28f, Timber);
            }
            else if (v == 1)
            {
                // Tea & Wine Lantern Stall (夜市茶酒摊): ceramic wine jars + tall lantern banner mast (酒幡)
                for (int i = 0; i < 3; i++)
                    a.Round(-0.58f + i * 0.52f, 0.86f, -hd * 0.68f, 0.13f, 0.13f, 0.32f, 0.72f, i == 1 ? Jade : Pot, 7);
                a.Box(hw + 0.12f, 0, -hd * 0.55f, 0.08f, 2.75f, 0.08f, p.beam);
                a.Box(hw + 0.12f, 2.15f, -hd * 0.55f, 0.46f, 0.52f, 0.05f, clothStripe);
            }
            else
            {
                // Silk, Lantern & Curio Booth (绸缎百货摊): colorful silk rolls & lacquered chests
                a.Box(-0.56f, 0.86f, -hd * 0.68f, 0.44f, 0.20f, 0.34f, 0xb8382c);
                a.Box(0.02f, 0.86f, -hd * 0.68f, 0.44f, 0.24f, 0.34f, 0x3b7a68);
                a.Box(0.58f, 0.86f, -hd * 0.68f, 0.44f, 0.22f, 0.34f, 0xd8a23c);
                a.Box(-0.45f, 0, 0.22f, 0.68f, 0.48f, 0.42f, Lacquer);
            }

            return nightStallBodies[key] = a.Finish($"NightMarketStallBody_{style}_{v}");
        }

        /// <summary>Unlit emissive glowing red/gold paper lanterns & stove embers for a Night Market Stall!</summary>
        internal static Mesh NightMarketStallGlowMesh(int variant, bool electric)
        {
            int v = ((variant % 3) + 3) % 3;
            var key = (v, electric);
            if (nightStallGlows.TryGetValue(key, out var cached) && cached) return cached;

            var a = new Form(false);
            const float hw = 1.02f, hd = 0.62f, h = 1.96f;

            // Overhead festoon of 5 glowing crimson & amber paper lanterns spanning the front eave!
            for (int i = 0; i < 5; i++)
            {
                float x = Mathf.Lerp(-hw * 0.92f, hw * 0.92f, i / 4f);
                float sag = (1f - Mathf.Abs(i - 2) * 0.5f) * 0.14f;
                uint col = electric && (i & 1) == 1
                    ? 0xffe49cu
                    : ((i + v) & 1) == 0 ? 0xff4e2eu : 0xffb238u;
                a.Round(x, h - 0.42f - sag, -hd * 1.12f, 0.13f, 0.13f, 0.23f, 0.92f, col, 6);
                a.Round(x, h - 0.37f - sag, -hd * 1.12f, 0.075f, 0.075f, 0.13f, 0.92f, 0xffe492, 6);
            }
            // Side hanging corner lanterns
            for (int sx = -1; sx <= 1; sx += 2)
                a.Round(sx * (hw + 0.08f), h - 0.46f, 0.18f, 0.13f, 0.13f, 0.24f, 0.92f, 0xff9a34, 6);

            // Glowing charcoal cooking fire / warm tabletop candle lantern
            if (v == 0)
                a.Round(-0.56f, 0.58f, -0.05f, 0.20f, 0.20f, 0.15f, 0.92f, 0xff7020, 6);
            else
                a.Round(0.0f, 0.88f, -hd * 0.68f, 0.09f, 0.09f, 0.16f, 0.95f, 0xffd274, 6);

            return nightStallGlows[key] = a.Finish($"NightMarketStallGlow_{v}_{(electric ? 1 : 0)}");
        }
    }
}
