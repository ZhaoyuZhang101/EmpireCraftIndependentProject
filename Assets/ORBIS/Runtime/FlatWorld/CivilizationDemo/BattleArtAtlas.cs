using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Procedural high-DPI anti-aliased heraldic UI art textures for CK3 army tokens,
    /// Total War battle/siege medallions, hover health tooltips, and the bottom-center RTS console.
    /// Zero external asset dependencies; cached once and cleanly disposed with the HUD.
    /// </summary>
    internal static class BattleArtAtlas
    {
        static Texture2D infantryIcon, archerIcon, cavalryIcon, artilleryIcon;
        static Texture2D fieldBattleIcon, siegeBattleIcon;
        static Texture2D shieldPlate, lacquerPanelBg, gaugeGloss;

        public static Texture2D ArmIcon(RtsArmType arm)
        {
            EnsureBuilt();
            return arm switch
            {
                RtsArmType.Archer => archerIcon,
                RtsArmType.Cavalry => cavalryIcon,
                RtsArmType.Artillery => artilleryIcon,
                _ => infantryIcon
            };
        }

        public static Texture2D FieldBattleIcon { get { EnsureBuilt(); return fieldBattleIcon; } }
        public static Texture2D SiegeBattleIcon { get { EnsureBuilt(); return siegeBattleIcon; } }
        public static Texture2D ShieldPlate { get { EnsureBuilt(); return shieldPlate; } }
        public static Texture2D LacquerPanelBg { get { EnsureBuilt(); return lacquerPanelBg; } }
        public static Texture2D GaugeGloss { get { EnsureBuilt(); return gaugeGloss; } }

        static void EnsureBuilt()
        {
            if (infantryIcon) return;
            infantryIcon = BuildInfantryIcon(64);
            archerIcon = BuildArcherIcon(64);
            cavalryIcon = BuildCavalryIcon(64);
            artilleryIcon = BuildArtilleryIcon(64);
            fieldBattleIcon = BuildFieldBattleIcon(64);
            siegeBattleIcon = BuildSiegeBattleIcon(64);
            shieldPlate = BuildShieldPlate(48, 56);
            lacquerPanelBg = BuildLacquerPanelBg(4, 64);
            gaugeGloss = BuildGaugeGloss(4, 32);
        }

        public static void Dispose()
        {
            DestroyTex(ref infantryIcon);
            DestroyTex(ref archerIcon);
            DestroyTex(ref cavalryIcon);
            DestroyTex(ref artilleryIcon);
            DestroyTex(ref fieldBattleIcon);
            DestroyTex(ref siegeBattleIcon);
            DestroyTex(ref shieldPlate);
            DestroyTex(ref lacquerPanelBg);
            DestroyTex(ref gaugeGloss);
        }

        static void DestroyTex(ref Texture2D tex)
        {
            if (tex) { UnityEngine.Object.Destroy(tex); tex = null; }
        }

        // ---------- SDF Primitives & Compositing Helpers ----------

        static float SdSeg(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        static float SdCircle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

        static float SdBox(Vector2 p, Vector2 c, Vector2 b)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - b;
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        static float SdHeaterShield(Vector2 p, float w, float h)
        {
            // Normalized shield centered at (0,0), top flat at +h*0.85, pointed tip at -h
            float dx = Mathf.Abs(p.x);
            float top = p.y - h * 0.78f;
            float taper = p.y >= 0f ? w : w * Mathf.Pow(Mathf.Clamp01((p.y + h) / h), 0.68f);
            float side = dx - taper;
            float bot = -h - p.y;
            return Mathf.Max(top, Mathf.Max(side, bot));
        }

        static Color BlendOver(Color dst, Color src)
        {
            float a = src.a;
            if (a <= 0.001f) return dst;
            float outA = a + dst.a * (1f - a);
            if (outA <= 0.001f) return Color.clear;
            return new Color(
                (src.r * a + dst.r * dst.a * (1f - a)) / outA,
                (src.g * a + dst.g * dst.a * (1f - a)) / outA,
                (src.b * a + dst.b * dst.a * (1f - a)) / outA,
                outA);
        }

        static float Cov(float sd, float aa) => Mathf.Clamp01(0.5f - sd / aa);

        static Texture2D MakeTex(string name, int w, int h, Func<float, float, Color> eval)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = ((y + 0.5f) / h) * 2f - 1f; // -1 bottom to +1 top
                for (int x = 0; x < w; x++)
                {
                    float nx = ((x + 0.5f) / w) * 2f - 1f;
                    px[y * w + x] = eval(nx, ny);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        static Color GoldMetal(float ny, float highlight = 0f)
        {
            Color lo = new Color(0.68f, 0.49f, 0.20f, 1f);
            Color hi = new Color(0.99f, 0.89f, 0.54f, 1f);
            Color c = Color.Lerp(lo, hi, Mathf.Clamp01(ny * 0.5f + 0.55f + highlight));
            return c;
        }

        static Color SteelMetal(float ny)
        {
            Color lo = new Color(0.56f, 0.60f, 0.66f, 1f);
            Color hi = new Color(0.95f, 0.97f, 1.00f, 1f);
            return Color.Lerp(lo, hi, Mathf.Clamp01(ny * 0.5f + 0.55f));
        }

        // ---------- 1. Infantry: Heater Shield + Crossed Broadswords ----------

        static Texture2D BuildInfantryIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_Infantry", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                // Crossed swords behind shield
                float blade1 = SdSeg(p, new Vector2(-0.66f, -0.64f), new Vector2(0.66f, 0.68f)) - 0.068f;
                float blade2 = SdSeg(p, new Vector2(0.66f, -0.64f), new Vector2(-0.66f, 0.68f)) - 0.068f;
                float guard1 = SdSeg(p, new Vector2(-0.56f, -0.32f), new Vector2(-0.26f, -0.62f)) - 0.048f;
                float guard2 = SdSeg(p, new Vector2(0.56f, -0.32f), new Vector2(0.26f, -0.62f)) - 0.048f;
                float blades = Mathf.Min(blade1, blade2);
                float guards = Mathf.Min(guard1, guard2);

                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(Mathf.Min(blades, guards) - 0.04f, aa) * 0.72f));
                Color st = SteelMetal(y); st.a = Cov(blades, aa);
                col = BlendOver(col, st);
                Color gd = GoldMetal(y); gd.a = Cov(guards, aa);
                col = BlendOver(col, gd);

                // Central heater shield with dark bronze core & bright gold rim + boss
                float shOuter = SdHeaterShield(p + new Vector2(0f, 0.04f), 0.44f, 0.56f);
                float shInner = SdHeaterShield(p + new Vector2(0f, 0.04f), 0.34f, 0.45f);
                float boss = SdCircle(p, new Vector2(0f, 0.05f), 0.12f);

                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(shOuter - 0.045f, aa) * 0.85f));
                Color rim = GoldMetal(y, 0.1f); rim.a = Cov(shOuter, aa);
                col = BlendOver(col, rim);
                Color core = Color.Lerp(new Color(0.24f, 0.16f, 0.12f, 1f), new Color(0.42f, 0.29f, 0.21f, 1f), y * 0.5f + 0.5f);
                core.a = Cov(shInner, aa);
                col = BlendOver(col, core);
                Color bCol = GoldMetal(y, 0.25f); bCol.a = Cov(boss, aa);
                col = BlendOver(col, bCol);
                return col;
            });
        }

        // ---------- 2. Archer: Recurve Warbow & Drawn Broadhead Arrow ----------

        static Texture2D BuildArcherIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_Archer", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                // Bow arc (curved crescent facing top-right)
                float arcDist = Mathf.Abs((p - new Vector2(-0.18f, -0.18f)).magnitude - 0.66f) - 0.065f;
                float clipArc = Mathf.Max(arcDist, -(p.x + p.y - 0.05f));
                float bowString = SdSeg(p, new Vector2(-0.46f, 0.48f), new Vector2(0.48f, -0.46f)) - 0.022f;
                // Diagonal drawn arrow
                float shaft = SdSeg(p, new Vector2(-0.52f, -0.52f), new Vector2(0.56f, 0.56f)) - 0.042f;
                float tipA = SdSeg(p, new Vector2(0.66f, 0.66f), new Vector2(0.36f, 0.58f)) - 0.038f;
                float tipB = SdSeg(p, new Vector2(0.66f, 0.66f), new Vector2(0.58f, 0.36f)) - 0.038f;
                float fletchA = SdSeg(p, new Vector2(-0.56f, -0.56f), new Vector2(-0.34f, -0.58f)) - 0.038f;
                float fletchB = SdSeg(p, new Vector2(-0.56f, -0.56f), new Vector2(-0.58f, -0.34f)) - 0.038f;

                float all = Mathf.Min(Mathf.Min(clipArc, bowString), Mathf.Min(shaft, Mathf.Min(Mathf.Min(tipA, tipB), Mathf.Min(fletchA, fletchB))));
                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(all - 0.045f, aa) * 0.78f));

                Color strCol = new Color(0.88f, 0.84f, 0.74f, Cov(bowString, aa));
                col = BlendOver(col, strCol);
                Color bowCol = GoldMetal(y, 0.1f); bowCol.a = Cov(clipArc, aa);
                col = BlendOver(col, bowCol);
                Color shCol = Color.Lerp(new Color(0.84f, 0.68f, 0.38f, 1f), new Color(0.98f, 0.88f, 0.62f, 1f), y * 0.5f + 0.5f);
                shCol.a = Cov(shaft, aa);
                col = BlendOver(col, shCol);
                Color flCol = new Color(0.96f, 0.92f, 0.82f, Cov(Mathf.Min(fletchA, fletchB), aa));
                col = BlendOver(col, flCol);
                Color tpCol = SteelMetal(y); tpCol.a = Cov(Mathf.Min(tipA, tipB), aa);
                col = BlendOver(col, tpCol);
                return col;
            });
        }

        // ---------- 3. Cavalry: Heraldic Warhorse Crest & Pennanted Lance ----------

        static Texture2D BuildCavalryIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_Cavalry", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                // Diagonal charging knight lance + fluttering pennant
                float lance = SdSeg(p, new Vector2(-0.68f, -0.62f), new Vector2(0.68f, 0.68f)) - 0.046f;
                float pennTop = SdSeg(p, new Vector2(0.40f, 0.40f), new Vector2(-0.08f, 0.56f)) - 0.055f;
                float pennMid = SdSeg(p, new Vector2(0.24f, 0.24f), new Vector2(-0.18f, 0.42f)) - 0.052f;
                float pennant = Mathf.Min(pennTop, pennMid);

                // Bold heraldic horse-head / stirrup-crest silhouette
                float neck = SdSeg(p, new Vector2(-0.18f, -0.58f), new Vector2(-0.04f, 0.18f)) - 0.21f;
                float head = SdSeg(p, new Vector2(-0.02f, 0.20f), new Vector2(0.40f, 0.06f)) - 0.14f;
                float ear = SdSeg(p, new Vector2(-0.06f, 0.28f), new Vector2(0.06f, 0.52f)) - 0.06f;
                float mane = SdSeg(p, new Vector2(-0.34f, -0.34f), new Vector2(-0.24f, 0.26f)) - 0.08f;
                float horse = Mathf.Min(Mathf.Min(neck, head), Mathf.Min(ear, mane));

                float silhouette = Mathf.Min(lance, Mathf.Min(pennant, horse));
                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(silhouette - 0.048f, aa) * 0.80f));

                Color pCol = new Color(0.84f, 0.26f, 0.20f, Cov(pennant, aa));
                col = BlendOver(col, pCol);
                Color lCol = SteelMetal(y); lCol.a = Cov(lance, aa);
                col = BlendOver(col, lCol);
                Color hCol = GoldMetal(y, 0.12f); hCol.a = Cov(horse, aa);
                col = BlendOver(col, hCol);
                // Crisp dark horse eye accent
                float eye = SdCircle(p, new Vector2(0.14f, 0.19f), 0.045f);
                col = BlendOver(col, new Color(0.12f, 0.08f, 0.06f, Cov(eye, aa)));
                return col;
            });
        }

        // ---------- 4. Artillery: Wheeled Bronze Siege Cannon + Muzzle Burst ----------

        static Texture2D BuildArtilleryIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_Artillery", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                // Sloped bronze cannon barrel (thicker breech at bottom-left, flared muzzle top-right)
                float tBarrel = Mathf.Clamp01(Vector2.Dot(p - new Vector2(-0.46f, -0.10f), new Vector2(0.86f, 0.34f)) / 0.86f);
                float barrelR = Mathf.Lerp(0.17f, 0.11f, tBarrel);
                float barrel = SdSeg(p, new Vector2(-0.46f, -0.10f), new Vector2(0.40f, 0.24f)) - barrelR;
                float muzzleRing = SdSeg(p, new Vector2(0.35f, 0.36f), new Vector2(0.45f, 0.12f)) - 0.045f;
                float breechKnob = SdCircle(p, new Vector2(-0.58f, -0.15f), 0.085f);
                float carriage = SdSeg(p, new Vector2(-0.62f, -0.52f), new Vector2(0.08f, -0.22f)) - 0.075f;
                // Spoked artillery wheel
                Vector2 wc = new Vector2(-0.08f, -0.34f);
                float wheelRim = Mathf.Abs((p - wc).magnitude - 0.27f) - 0.055f;
                float wheelHub = SdCircle(p, wc, 0.075f);
                float sp1 = SdSeg(p, wc + new Vector2(-0.24f, 0f), wc + new Vector2(0.24f, 0f)) - 0.026f;
                float sp2 = SdSeg(p, wc + new Vector2(0f, -0.24f), wc + new Vector2(0f, 0.24f)) - 0.026f;
                float wheel = Mathf.Min(Mathf.Min(wheelRim, wheelHub), Mathf.Min(sp1, sp2));

                // Muzzle fire burst star at top-right!
                Vector2 fc = new Vector2(0.62f, 0.34f);
                float b1 = SdSeg(p, fc, fc + new Vector2(0.22f, 0.16f)) - 0.045f;
                float b2 = SdSeg(p, fc, fc + new Vector2(0.24f, -0.04f)) - 0.042f;
                float b3 = SdSeg(p, fc, fc + new Vector2(0.08f, 0.25f)) - 0.040f;
                float burst = Mathf.Min(SdCircle(p, fc, 0.09f), Mathf.Min(b1, Mathf.Min(b2, b3)));

                float gun = Mathf.Min(Mathf.Min(barrel, muzzleRing), Mathf.Min(breechKnob, carriage));
                float all = Mathf.Min(Mathf.Min(gun, wheel), burst);

                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(all - 0.045f, aa) * 0.82f));
                Color flame = new Color(1.00f, 0.72f, 0.24f, Cov(burst, aa));
                col = BlendOver(col, flame);
                Color bCol = GoldMetal(y, 0.08f); bCol.a = Cov(gun, aa);
                col = BlendOver(col, bCol);
                Color wCol = Color.Lerp(new Color(0.58f, 0.40f, 0.22f, 1f), new Color(0.86f, 0.68f, 0.38f, 1f), y * 0.5f + 0.5f);
                wCol.a = Cov(wheel, aa);
                col = BlendOver(col, wCol);
                return col;
            });
        }

        // ---------- 5. Field Battle Medallion: Crossed Golden Warblades over Crimson Shield ----------

        static Texture2D BuildFieldBattleIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_FieldBattle", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                float disc = SdCircle(p, Vector2.zero, 0.82f);
                float inner = SdCircle(p, Vector2.zero, 0.68f);
                col = BlendOver(col, new Color(0.07f, 0.04f, 0.03f, Cov(disc - 0.05f, aa) * 0.85f));
                Color rim = GoldMetal(y, 0.14f); rim.a = Cov(disc, aa);
                col = BlendOver(col, rim);
                Color crim = Color.Lerp(new Color(0.46f, 0.10f, 0.09f, 1f), new Color(0.78f, 0.20f, 0.16f, 1f), y * 0.5f + 0.55f);
                crim.a = Cov(inner, aa);
                col = BlendOver(col, crim);

                // Dramatic crossed warblades
                float b1 = SdSeg(p, new Vector2(-0.56f, -0.56f), new Vector2(0.56f, 0.56f)) - 0.078f;
                float b2 = SdSeg(p, new Vector2(0.56f, -0.56f), new Vector2(-0.56f, 0.56f)) - 0.078f;
                float g1 = SdSeg(p, new Vector2(-0.48f, -0.22f), new Vector2(-0.22f, -0.48f)) - 0.052f;
                float g2 = SdSeg(p, new Vector2(0.48f, -0.22f), new Vector2(0.22f, -0.48f)) - 0.052f;
                float sw = Mathf.Min(b1, b2);
                float gd = Mathf.Min(g1, g2);

                col = BlendOver(col, new Color(0.10f, 0.05f, 0.04f, Cov(Mathf.Min(sw, gd) - 0.035f, aa) * 0.72f));
                Color steel = SteelMetal(y); steel.a = Cov(sw, aa);
                col = BlendOver(col, steel);
                Color hilt = GoldMetal(y, 0.22f); hilt.a = Cov(gd, aa);
                col = BlendOver(col, hilt);
                return col;
            });
        }

        // ---------- 6. Siege Battle Medallion: Crenellated Fortress Tower & Golden Flames ----------

        static Texture2D BuildSiegeBattleIcon(int size)
        {
            float aa = 2.6f / size;
            return MakeTex("Icon_SiegeBattle", size, size, (x, y) =>
            {
                var p = new Vector2(x, y);
                Color col = Color.clear;

                float disc = SdCircle(p, Vector2.zero, 0.82f);
                float inner = SdCircle(p, Vector2.zero, 0.68f);
                col = BlendOver(col, new Color(0.07f, 0.04f, 0.03f, Cov(disc - 0.05f, aa) * 0.85f));
                Color rim = GoldMetal(y, 0.14f); rim.a = Cov(disc, aa);
                col = BlendOver(col, rim);
                Color bg = Color.Lerp(new Color(0.42f, 0.16f, 0.07f, 1f), new Color(0.76f, 0.34f, 0.12f, 1f), y * 0.5f + 0.55f);
                bg.a = Cov(inner, aa);
                col = BlendOver(col, bg);

                // Warm siege fire glow rising behind castle battlements
                float fl1 = SdSeg(p, new Vector2(0f, -0.10f), new Vector2(0f, 0.56f)) - Mathf.Lerp(0.32f, 0.06f, Mathf.Clamp01((y + 0.10f) / 0.66f));
                float fl2 = SdSeg(p, new Vector2(-0.24f, -0.05f), new Vector2(-0.28f, 0.44f)) - 0.12f;
                float fl3 = SdSeg(p, new Vector2(0.24f, -0.05f), new Vector2(0.28f, 0.44f)) - 0.12f;
                float flames = Mathf.Min(fl1, Mathf.Min(fl2, fl3));
                Color flCol = Color.Lerp(new Color(1.00f, 0.52f, 0.14f, 1f), new Color(1.00f, 0.90f, 0.42f, 1f), Mathf.Clamp01(y + 0.35f));
                flCol.a = Cov(flames, aa);
                col = BlendOver(col, flCol);

                // Crenellated fortress tower in foreground
                float body = SdBox(p, new Vector2(0f, -0.22f), new Vector2(0.34f, 0.30f));
                float topBar = SdBox(p, new Vector2(0f, 0.12f), new Vector2(0.42f, 0.09f));
                float mer1 = SdBox(p, new Vector2(-0.32f, 0.25f), new Vector2(0.09f, 0.09f));
                float mer2 = SdBox(p, new Vector2(0.00f, 0.25f), new Vector2(0.09f, 0.09f));
                float mer3 = SdBox(p, new Vector2(0.32f, 0.25f), new Vector2(0.09f, 0.09f));
                float gate = SdBox(p, new Vector2(0f, -0.38f), new Vector2(0.11f, 0.16f));
                float tower = Mathf.Max(Mathf.Min(Mathf.Min(body, topBar), Mathf.Min(mer1, Mathf.Min(mer2, mer3))), -gate);

                col = BlendOver(col, new Color(0.08f, 0.05f, 0.04f, Cov(tower - 0.035f, aa) * 0.85f));
                Color stCol = Color.Lerp(new Color(0.68f, 0.62f, 0.54f, 1f), new Color(0.95f, 0.90f, 0.80f, 1f), y * 0.5f + 0.5f);
                stCol.a = Cov(tower, aa);
                col = BlendOver(col, stCol);
                return col;
            });
        }

        // ---------- 7. CK3 Heraldic Heater Shield Plate (Tintable White-Silver Core + Gold Rim) ----------

        static Texture2D BuildShieldPlate(int w, int h)
        {
            float aa = 2.6f / w;
            return MakeTex("CK3_ShieldPlate", w, h, (x, y) =>
            {
                var p = new Vector2(x, y);
                float outer = SdHeaterShield(p, 0.84f, 0.90f);
                float inner = SdHeaterShield(p, 0.68f, 0.74f);
                Color col = Color.clear;
                // Dark drop shadow
                col = BlendOver(col, new Color(0.05f, 0.03f, 0.02f, Cov(outer - 0.05f, aa) * 0.85f));
                // White-gold tintable outer bevel (stays rich even when tinted by faction color!)
                float sheen = Mathf.Clamp01(0.78f + y * 0.22f - Mathf.Abs(x) * 0.12f);
                Color rim = new Color(sheen, sheen * 0.96f, sheen * 0.84f, Cov(outer, aa));
                col = BlendOver(col, rim);
                // Slightly deeper glossy center so gold arm emblem pops cleanly
                float coreLum = Mathf.Clamp01(0.64f + y * 0.20f - x * 0.08f);
                Color core = new Color(coreLum, coreLum, coreLum, Cov(inner, aa));
                col = BlendOver(col, core);
                return col;
            });
        }

        // ---------- 8. Smooth Mahogany-Obsidian Lacquer Panel Background ----------

        static Texture2D BuildLacquerPanelBg(int w, int h)
        {
            return MakeTex("HUD_LacquerPanelBg", w, h, (x, y) =>
            {
                float t = y * 0.5f + 0.5f; // 0 bottom .. 1 top
                // Rich dark mahogany-obsidian gradient with subtle warm top brass highlight strip
                Color bot = new Color(0.075f, 0.052f, 0.044f, 0.96f);
                Color mid = new Color(0.118f, 0.084f, 0.068f, 0.96f);
                Color top = new Color(0.188f, 0.132f, 0.098f, 0.97f);
                Color c = t < 0.65f ? Color.Lerp(bot, mid, t / 0.65f) : Color.Lerp(mid, top, (t - 0.65f) / 0.35f);
                // Crisp 1-pixel inner warm highlight line near top
                if (t > 0.93f) c = Color.Lerp(c, new Color(0.48f, 0.36f, 0.20f, 0.98f), (t - 0.93f) / 0.07f * 0.65f);
                return c;
            });
        }

        // ---------- 9. Glossy Beveled Metallic Gauge Overlay (Tintable for HP / Morale / Reload) ----------

        static Texture2D BuildGaugeGloss(int w, int h)
        {
            return MakeTex("HUD_GaugeGloss", w, h, (x, y) =>
            {
                float t = y * 0.5f + 0.5f; // 0 bottom .. 1 top
                // Bright glossy upper reflection + rich midtone + dark bottom bevel
                float lum = t > 0.62f ? Mathf.Lerp(0.96f, 1.00f, (t - 0.62f) / 0.38f)
                    : t > 0.22f ? Mathf.Lerp(0.74f, 0.94f, (t - 0.22f) / 0.40f)
                    : Mathf.Lerp(0.52f, 0.74f, t / 0.22f);
                return new Color(lum, lum, lum, 1f);
            });
        }
    }
}
