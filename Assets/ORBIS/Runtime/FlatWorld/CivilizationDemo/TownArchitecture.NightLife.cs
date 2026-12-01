using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// Procedural 3D Nightlife Architecture (街灯路灯、夜市食肆灯棚、柔和地面光晕):
    ///   - Cultural street lamps evolving from ancient Palace Lanterns / Stone Toro / Bronze Braziers / Iron Oil Lamps
    ///     into ornate Industrial/Modern double-globe Electric Street Lamps.
    ///   - 3 distinct 3D Night Market stalls (宵夜食肆面摊、茶酒灯肆、锦缎杂货摊) with overhead red/gold paper-lantern strings
    ///     and glowing charcoal braziers.
    ///   - Additive warm radial ground light pools rendered via ORBIS/CivilizationDemo/TownNightGlow.
    /// </summary>
    public static partial class TownArchitecture
    {
        enum LampArchetype : byte { EastAsianPalace, JapanToro, ClassicalBrazier, EuroIron, ElectricDouble }

        static readonly Dictionary<(LampArchetype, bool), Mesh> streetLampPosts = new();
        static readonly Dictionary<LampArchetype, Mesh> streetLampGlows = new();
        static readonly Dictionary<(CultureStyle, int, bool), Mesh> nightStallBodies = new();
        static readonly Dictionary<(int, bool), Mesh> nightStallGlows = new();
        static readonly Dictionary<uint, Mesh> glowDiscMeshes = new();
        static Material nightGlowMaterial;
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

        internal static Material NightGlowMaterial()
        {
            if (nightGlowMaterial) return nightGlowMaterial;
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("ORBIS/CivilizationDemo/TownNightGlow");
            if (!shader) shader = Shader.Find("Sprites/Default");
            nightGlowMaterial = new Material(shader) { name = "TownNightGlow", hideFlags = HideFlags.DontSave };
            return nightGlowMaterial;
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

        internal static GameObject NightGlowPoolObject(Transform parent, string name, float radius, Color32 color)
        {
            var go = new GameObject(name) { layer = parent ? parent.gameObject.layer : 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = NightGlowPoolMesh(color);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = NightGlowMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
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
                new Vector3(-1f, 0.055f, -1f),
                new Vector3(1f, 0.055f, -1f),
                new Vector3(1f, 0.055f, 1f),
                new Vector3(-1f, 0.055f, 1f)
            };
            m.uv = new[]
            {
                new Vector2(-1f, -1f),
                new Vector2(1f, -1f),
                new Vector2(1f, 1f),
                new Vector2(-1f, 1f)
            };
            m.colors32 = new[] { color, color, color, color };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return glowDiscMeshes[key] = m;
        }

        /// <summary>Shaded structural street lamp post (visible day & night).</summary>
        internal static Mesh StreetLampPostMesh(string family, TownNightStage stage)
        {
            var arch = LampStyleOf(family, stage);
            var key = (arch, stage >= TownNightStage.ElectricNight);
            if (streetLampPosts.TryGetValue(key, out var cached) && cached) return cached;

            var a = new Form(false);
            const uint iron = 0x2d3238, bronze = 0x866942, darkWood = 0x4e3222, vermilion = 0xa83c2c, granite = 0x8a877f;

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
                    // Tall ornate cast-iron Victorian/Modern double-globe electric street lamp (铸铁双头电灯路灯)
                    a.Round(0, 0, 0, 0.24f, 0.24f, 0.38f, 0.72f, iron, 8);
                    a.Round(0, 0.38f, 0, 0.095f, 0.095f, 2.52f, 0.76f, iron, 8);
                    a.Box(0, 2.74f, 0, 0.96f, 0.09f, 0.09f, iron);
                    a.Beam(P(-0.34f, 2.42f, 0), P(-0.44f, 2.74f, 0), 0.055f, 0.055f, iron);
                    a.Beam(P(0.34f, 2.42f, 0), P(0.44f, 2.74f, 0), 0.055f, 0.055f, iron);
                    a.Round(0, 2.86f, 0, 0.09f, 0.09f, 0.24f, 0.10f, iron, 6);
                    for (int s = -1; s <= 1; s += 2)
                        a.Round(s * 0.44f, 2.82f, 0, 0.15f, 0.15f, 0.07f, 1.0f, iron, 8);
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
                    // Vivid glowing crimson-amber palace lantern jewel
                    a.Round(0, 1.88f, 0.54f, 0.24f, 0.24f, 0.48f, 0.94f, 0xff9830, 6);
                    a.Round(0, 1.96f, 0.54f, 0.17f, 0.17f, 0.34f, 0.96f, 0xffe8a6, 6);
                    break;

                case LampArchetype.JapanToro:
                    a.Round(0, 1.62f, 0, 0.21f, 0.21f, 0.42f, 0.96f, 0xffb84d, 6);
                    break;

                case LampArchetype.ClassicalBrazier:
                    a.Round(0, 2.38f, 0, 0.25f, 0.25f, 0.38f, 0.18f, 0xff9d2e, 7);
                    a.Round(0, 2.40f, 0, 0.16f, 0.16f, 0.26f, 0.16f, 0xffe696, 7);
                    break;

                case LampArchetype.ElectricDouble:
                    // Crisp luminous warm-white milk-glass double electric globes
                    for (int s = -1; s <= 1; s += 2)
                    {
                        a.Round(s * 0.44f, 2.86f, 0, 0.25f, 0.25f, 0.40f, 0.86f, 0xfff4d0, 8);
                        a.Round(s * 0.44f, 3.18f, 0, 0.21f, 0.21f, 0.14f, 0.35f, 0xffffff, 8);
                    }
                    break;

                default:
                    a.Round(0, 1.90f, 0.48f, 0.20f, 0.20f, 0.42f, 0.96f, 0xffc158, 6);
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
                    ? 0xfff0b8u
                    : ((i + v) & 1) == 0 ? 0xff4c2eu : 0xffb63cu;
                a.Round(x, h - 0.42f - sag, -hd * 1.12f, 0.14f, 0.14f, 0.24f, 0.92f, col, 6);
                a.Round(x, h - 0.37f - sag, -hd * 1.12f, 0.08f, 0.08f, 0.14f, 0.92f, 0xffe89e, 6);
            }
            // Side hanging corner lanterns
            for (int sx = -1; sx <= 1; sx += 2)
                a.Round(sx * (hw + 0.08f), h - 0.46f, 0.18f, 0.15f, 0.15f, 0.26f, 0.92f, 0xff9a34, 6);

            // Glowing charcoal cooking fire / warm tabletop candle lantern
            if (v == 0)
                a.Round(-0.56f, 0.58f, -0.05f, 0.22f, 0.22f, 0.16f, 0.92f, 0xff7020, 6);
            else
                a.Round(0.0f, 0.88f, -hd * 0.68f, 0.10f, 0.10f, 0.18f, 0.95f, 0xffd274, 6);

            return nightStallGlows[key] = a.Finish($"NightMarketStallGlow_{v}_{(electric ? 1 : 0)}");
        }
    }
}
