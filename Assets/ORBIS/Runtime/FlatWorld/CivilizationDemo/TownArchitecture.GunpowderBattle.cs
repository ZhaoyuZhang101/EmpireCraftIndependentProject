using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // =========================================================================
        //  GUNPOWDER ERA HANDHELD WEAPONS & PIKES (Attached cleanly at soldier shoulder/hand!)
        // =========================================================================

        /// <summary>18th-19th C. Flintlock Line Musket with walnut stock, brass bands & gleaming socket bayonet.</summary>
        internal static Mesh FlintlockMusketMesh()
        {
            var a = new Form(false);
            uint walnut = 0x6a4428u, steel = 0xbec6d0u, ironDark = 0x454a52u, brass = 0xd8b24cu;
            // Wooden buttstock & forestock running +Z (muzzle forward!)
            a.Beam(P(0f, 0f, -0.32f), P(0f, 0.03f, 0.52f), 0.068f, 0.082f, walnut);
            // Long steel smoothbore barrel + brass barrel bands
            a.Beam(P(0f, 0.055f, -0.02f), P(0f, 0.055f, 1.08f), 0.038f, 0.038f, ironDark);
            a.Beam(P(0f, 0.052f, 0.20f), P(0f, 0.052f, 0.25f), 0.048f, 0.054f, brass);
            a.Beam(P(0f, 0.052f, 0.52f), P(0f, 0.052f, 0.56f), 0.046f, 0.050f, brass);
            // Flintlock cock & pan
            a.Box(0.03f, 0.03f, 0.02f, 0.04f, 0.06f, 0.11f, brass);
            // Gleaming triangular Socket Bayonet extending beyond muzzle!
            a.Beam(P(0.032f, 0.055f, 0.96f), P(0.032f, 0.055f, 1.46f), 0.032f, 0.018f, steel);
            a.Beam(P(0.032f, 0.055f, 1.46f), P(0.032f, 0.055f, 1.56f), 0.018f, 0.008f, 0xe8eff6u);
            return a.Finish("Flintlock musket");
        }

        /// <summary>16th-17th C. Matchlock Arquebus / Ming Bird-Musket with monopod fork rest & glowing slow-match!</summary>
        internal static Mesh MatchlockArquebusMesh(bool withForkRest)
        {
            var a = new Form(false);
            uint wood = 0x5c3a22u, barrel = 0x3b3f46u, brass = 0xcfa442u, ember = 0xff6220u;
            a.Beam(P(0f, -0.02f, -0.34f), P(0f, 0.03f, 0.58f), 0.072f, 0.088f, wood);
            a.Beam(P(0f, 0.055f, -0.04f), P(0f, 0.055f, 1.18f), 0.044f, 0.044f, barrel);
            a.Beam(P(0f, 0.055f, 1.12f), P(0f, 0.055f, 1.20f), 0.056f, 0.056f, brass); // Flared bird-musket muzzle ring
            // Serpentine matchlock & glowing burning slow-match ember!
            a.Box(0.035f, 0.04f, 0.04f, 0.04f, 0.07f, 0.10f, brass);
            a.Round(0.04f, 0.10f, 0.07f, 0.045f, 0.045f, 0.045f, 0.8f, ember, 6);
            if (withForkRest)
            {
                // Monopod forked rest pole planted toward the ground under heavy Spanish matchlock!
                a.Beam(P(0f, 0.02f, 0.62f), P(0f, -0.92f, 0.68f), 0.034f, 0.034f, 0x765232u);
                a.Beam(P(-0.05f, 0.06f, 0.62f), P(0.05f, 0.06f, 0.62f), 0.024f, 0.030f, 0x7d848eu);
            }
            return a.Finish("Matchlock arquebus");
        }

        /// <summary>Ming Dynasty Three-Eyed Hand Cannon (三眼铳): three welded iron barrels on hardwood tiller.</summary>
        internal static Mesh ThreeEyedHandgonneMesh()
        {
            var a = new Form(false);
            uint pole = 0x7a4424u, iron = 0x353942u, hoop = 0xd6a63eu, crimson = 0xb82e28u;
            // Heavy oak tiller shaft (doubles as war-mace handle in melee!)
            a.Beam(P(0f, 0f, -0.45f), P(0f, 0.02f, 0.34f), 0.065f, 0.065f, pole);
            // Red silk tassel behind breech
            a.Box(0f, -0.05f, 0.24f, 0.07f, 0.12f, 0.06f, crimson);
            // Three welded dark-iron barrels in triangular cluster (品字形三管!)
            a.Beam(P(-0.046f, 0.03f, 0.30f), P(-0.046f, 0.03f, 0.96f), 0.046f, 0.046f, iron);
            a.Beam(P(0.046f, 0.03f, 0.30f), P(0.046f, 0.03f, 0.96f), 0.046f, 0.046f, iron);
            a.Beam(P(0f, 0.095f, 0.30f), P(0f, 0.095f, 0.96f), 0.046f, 0.046f, iron);
            // Two brass reinforcing hoops binding the three tubes
            a.Box(0f, 0.05f, 0.48f, 0.14f, 0.14f, 0.05f, hoop);
            a.Box(0f, 0.05f, 0.84f, 0.14f, 0.14f, 0.05f, hoop);
            return a.Finish("Three-eyed handgonne");
        }

        /// <summary>4.4m Renaissance Spanish Tercio / Ming Pike creating an unmistakable bristling forest of pikes!</summary>
        internal static Mesh TercioPikeMesh()
        {
            var a = new Form(false);
            uint ash = 0x86623eu, steel = 0xd2dae4u, tassel = 0xc6322au;
            a.Beam(P(0f, 0f, -0.65f), P(0f, 0f, 3.65f), 0.042f, 0.042f, ash);
            a.Box(0f, -0.04f, 3.55f, 0.09f, 0.11f, 0.09f, tassel);
            a.Beam(P(0f, 0f, 3.65f), P(0f, 0f, 4.18f), 0.055f, 0.018f, steel);
            return a.Finish("Tercio pike");
        }

        /// <summary>Wheel-lock Pistol / Cavalry Carbine for Caracole Pistoliers & Dragoons.</summary>
        internal static Mesh CavalryCarbineMesh()
        {
            var a = new Form(false);
            uint stock = 0x623c22u, barrel = 0x3f454eu, brass = 0xddb64cu;
            a.Beam(P(0f, 0f, -0.18f), P(0f, 0.03f, 0.36f), 0.062f, 0.072f, stock);
            a.Beam(P(0f, 0.05f, 0.02f), P(0f, 0.05f, 0.78f), 0.042f, 0.042f, barrel);
            a.Box(0.028f, 0.03f, 0.08f, 0.04f, 0.055f, 0.09f, brass);
            return a.Finish("Cavalry carbine");
        }

        // =========================================================================
        //  UPGRADED MULTI-CLASS 3D ARTILLERY PIECES (Spoked Wheels, Carriages & Barrels!)
        // =========================================================================

        /// <summary>12-pdr Napoleonic / Age-of-Discovery Bronze Field Cannon on spoked wheeled trail carriage.</summary>
        internal static Mesh FieldCannonMesh()
        {
            var a = new Form(false);
            uint bronze = 0xb88e42u, bronzeHi = 0xd8b058u, carriage = 0x6c4226u, iron = 0x3b3e44u, spoke = 0x7e5232u;
            // Twin spoked wheels at left/right
            AddSpokedWheel(a, -0.58f, 0.50f, 0.22f, 0.48f, spoke, iron);
            AddSpokedWheel(a, 0.58f, 0.50f, 0.22f, 0.48f, spoke, iron);
            // Axle & wooden split trail curving back to spade
            a.Box(0f, 0.46f, 0.22f, 1.30f, 0.14f, 0.16f, carriage);
            a.Beam(P(-0.18f, 0.52f, 0.42f), P(-0.12f, 0.08f, -1.25f), 0.13f, 0.22f, carriage);
            a.Beam(P(0.18f, 0.52f, 0.42f), P(0.12f, 0.08f, -1.25f), 0.13f, 0.22f, carriage);
            a.Box(0f, 0.04f, -1.25f, 0.42f, 0.12f, 0.24f, iron); // Recoil spade
            // Tapered polished bronze barrel with trunnions, cascabel & muzzle astragal!
            a.Beam(P(0f, 0.72f, -0.58f), P(0f, 0.75f, 0.28f), 0.24f, 0.24f, bronze);
            a.Beam(P(0f, 0.75f, 0.28f), P(0f, 0.78f, 1.48f), 0.17f, 0.17f, bronzeHi);
            a.Beam(P(0f, 0.78f, 1.38f), P(0f, 0.78f, 1.54f), 0.22f, 0.22f, bronze); // Muzzle swell
            a.Round(0f, 0.71f, -0.66f, 0.10f, 0.10f, 0.10f, 0.8f, bronzeHi, 6); // Cascabel knob
            a.Box(0f, 0.68f, 0.22f, 0.64f, 0.09f, 0.09f, iron); // Trunnion bar
            return a.Finish("Field cannon");
        }

        /// <summary>Ming-Qing Hongyi Great Gun (红衣大炮): massive banded heavy iron-bronze barrel on crimson carriage.</summary>
        internal static Mesh HongyiCannonMesh()
        {
            var a = new Form(false);
            uint barrel = 0x3c3e44u, band = 0xc89a3eu, crimson = 0x8e2822u, iron = 0x2c2e34u;
            AddSpokedWheel(a, -0.68f, 0.54f, 0.30f, 0.52f, crimson, iron);
            AddSpokedWheel(a, 0.68f, 0.54f, 0.30f, 0.52f, crimson, iron);
            a.Box(0f, 0.48f, 0.30f, 1.52f, 0.18f, 0.22f, crimson);
            a.Beam(P(-0.24f, 0.58f, 0.52f), P(-0.16f, 0.10f, -1.45f), 0.18f, 0.28f, crimson);
            a.Beam(P(0.24f, 0.58f, 0.52f), P(0.16f, 0.10f, -1.45f), 0.18f, 0.28f, crimson);
            // Massive thick-walled Hongyi barrel with 4 brass reinforcing hoops!
            a.Beam(P(0f, 0.82f, -0.78f), P(0f, 0.86f, 0.45f), 0.32f, 0.32f, barrel);
            a.Beam(P(0f, 0.86f, 0.45f), P(0f, 0.90f, 1.85f), 0.24f, 0.24f, barrel);
            for (int i = 0; i < 4; i++)
            {
                float z = -0.45f + i * 0.66f;
                float r = 0.34f - i * 0.025f;
                a.Beam(P(0f, 0.84f + i * 0.015f, z), P(0f, 0.84f + i * 0.015f, z + 0.09f), r, r, band);
            }
            a.Round(0f, 0.81f, -0.88f, 0.13f, 0.13f, 0.13f, 0.8f, band, 6);
            return a.Finish("Hongyi great cannon");
        }

        /// <summary>Ming Portuguese Folangji Breech-Loader (佛朗机子母炮): swivel bronze gun with interchangeable breech chamber.</summary>
        internal static Mesh FolangjiCannonMesh()
        {
            var a = new Form(false);
            uint bronze = 0xbe9548u, chamber = 0xe2ba58u, wood = 0x6e4728u, iron = 0x3b3f46u;
            AddSpokedWheel(a, -0.48f, 0.42f, 0.18f, 0.40f, wood, iron);
            AddSpokedWheel(a, 0.48f, 0.42f, 0.18f, 0.40f, wood, iron);
            a.Box(0f, 0.38f, 0.18f, 1.08f, 0.12f, 0.14f, wood);
            a.Beam(P(0f, 0.44f, 0.25f), P(0f, 0.08f, -1.05f), 0.16f, 0.18f, wood);
            // Swivel yoke + slender barrel + open breech chamber slot with gleaming removable 子铳!
            a.Box(0f, 0.56f, 0.18f, 0.24f, 0.24f, 0.16f, iron);
            a.Beam(P(0f, 0.74f, 0.05f), P(0f, 0.76f, 1.38f), 0.14f, 0.14f, bronze);
            a.Beam(P(0f, 0.74f, -0.52f), P(0f, 0.74f, 0.06f), 0.16f, 0.16f, chamber); // Removable breech chamber (子铳)
            a.Beam(P(0f, 0.74f, -0.52f), P(0f, 0.72f, -0.96f), 0.06f, 0.06f, iron);   // Swivel tiller aiming bar
            // Spare pre-loaded 子铳 standing beside the carriage!
            a.Round(0.42f, 0.02f, -0.52f, 0.09f, 0.09f, 0.34f, 0.9f, chamber, 6);
            a.Round(0.58f, 0.02f, -0.46f, 0.09f, 0.09f, 0.34f, 0.9f, chamber, 6);
            return a.Finish("Folangji breech cannon");
        }

        /// <summary>High-Angle Siege Howitzer Mortar / Ming Crouching Tiger (臼炮 / 虎蹲炮) angled 45° skyward!</summary>
        internal static Mesh HowitzerMortarMesh()
        {
            var a = new Form(false);
            uint bronze = 0x9b7a3eu, rim = 0xd2aa4eu, bed = 0x563820u, iron = 0x353942u;
            // Heavy flat timber mortar bed + iron ground claws (虎蹲铁爪!)
            a.Box(0f, 0.04f, 0f, 0.96f, 0.24f, 1.28f, bed);
            a.Box(-0.46f, 0.02f, 0.56f, 0.16f, 0.14f, 0.26f, iron);
            a.Box(0.46f, 0.02f, 0.56f, 0.16f, 0.14f, 0.26f, iron);
            a.Box(-0.46f, 0.02f, -0.56f, 0.16f, 0.14f, 0.26f, iron);
            a.Box(0.46f, 0.02f, -0.56f, 0.16f, 0.14f, 0.26f, iron);
            // Stubby wide-bore barrel elevated at ~45° upward!
            a.Beam(P(0f, 0.26f, -0.22f), P(0f, 1.02f, 0.54f), 0.36f, 0.36f, bronze);
            a.Beam(P(0f, 0.94f, 0.46f), P(0f, 1.08f, 0.60f), 0.42f, 0.42f, rim);
            // Stacked spherical iron mortar bombs beside the bed
            a.Round(-0.62f, 0.14f, -0.15f, 0.14f, 0.14f, 0.14f, 0.8f, iron, 6);
            a.Round(-0.62f, 0.14f, 0.15f, 0.14f, 0.14f, 0.14f, 0.8f, iron, 6);
            a.Round(-0.62f, 0.34f, 0f, 0.14f, 0.14f, 0.14f, 0.8f, iron, 6);
            return a.Finish("Howitzer mortar");
        }

        static void AddSpokedWheel(Form a, float x, float y, float z, float r, uint wood, uint tire)
        {
            const int segs = 10;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * Mathf.PI * 2f / segs, a1 = (i + 1) * Mathf.PI * 2f / segs;
                var p0 = P(x, y + Mathf.Sin(a0) * r, z + Mathf.Cos(a0) * r);
                var p1 = P(x, y + Mathf.Sin(a1) * r, z + Mathf.Cos(a1) * r);
                a.Beam(p0, p1, 0.08f, 0.08f, tire);
                if ((i & 1) == 0) a.Beam(P(x, y, z), p0, 0.045f, 0.045f, wood);
            }
            a.Box(x, y - 0.08f, z, 0.16f, 0.16f, 0.16f, tire);
        }

        // =========================================================================
        //  FIELD FORTIFICATIONS (Bamboo Palisades, Ming Cheying War-Wagons, Gabions!)
        // =========================================================================

        /// <summary>Ming / Sengoku Bamboo Anti-Cavalry Palisade (竹束木栅拒马) protecting bird-musket firing lines.</summary>
        internal static Mesh BambooPalisadeMesh()
        {
            var a = new Form(false);
            uint bamboo = 0xa89458u, dark = 0x6f5b30u, rope = 0x523b24u;
            a.Beam(P(-2.2f, 0.42f, 0f), P(2.2f, 0.42f, 0f), 0.10f, 0.10f, dark);
            for (int i = 0; i < 9; i++)
            {
                float x = -2.0f + i * 0.50f;
                a.Beam(P(x, 0f, -0.32f), P(x, 1.18f, 0.42f), 0.068f, 0.068f, (i & 1) == 0 ? bamboo : Shade(bamboo, -10));
                a.Beam(P(x, 0f, 0.25f), P(x, 0.85f, -0.25f), 0.055f, 0.055f, dark);
                a.Box(x, 0.40f, 0.02f, 0.12f, 0.10f, 0.14f, rope);
            }
            return a.Finish("Bamboo palisade");
        }

        /// <summary>Ming Qi Jiguang Cheying Armored War-Wagon (戚继光车营楯车) mobile wooden firing bulwark!</summary>
        internal static Mesh WarWagonMesh()
        {
            var a = new Form(false);
            uint plank = 0x764c2cu, shield = 0x9c2e26u, trim = 0xd4a444u, iron = 0x3b3e44u;
            AddSpokedWheel(a, -1.05f, 0.45f, -0.15f, 0.44f, plank, iron);
            AddSpokedWheel(a, 1.05f, 0.45f, -0.15f, 0.44f, plank, iron);
            // Sloped armored front mantelet with firing loopholes & crimson dragon-trim panels
            a.Box(0f, 0.28f, -0.15f, 2.0f, 0.18f, 1.15f, plank);
            a.Box(0f, 0.42f, 0.36f, 2.24f, 1.12f, 0.14f, shield);
            a.Box(0f, 1.46f, 0.36f, 2.30f, 0.12f, 0.18f, trim);
            // Two small iron firing embrasures
            a.Box(-0.55f, 1.05f, 0.42f, 0.24f, 0.18f, 0.12f, iron);
            a.Box(0.55f, 1.05f, 0.42f, 0.24f, 0.18f, 0.12f, iron);
            return a.Finish("Ming Cheying war wagon");
        }

        /// <summary>Artillery Earthwork Gabion Basket Emplacement & Wooden Powder Crate.</summary>
        internal static Mesh BatteryGabionMesh()
        {
            var a = new Form(false);
            uint wicker = 0x9b7e4cu, earth = 0x624e36u, crate = 0x7a5632u;
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue; // Embrasure opening for gun barrel!
                float x = i * 0.56f;
                a.Round(x, 0f, 0f, 0.27f, 0.27f, 0.88f, 0.96f, wicker, 8);
                a.Round(x, 0.84f, 0f, 0.23f, 0.23f, 0.12f, 0.7f, earth, 8);
            }
            // Powder barrel behind emplacement
            a.Round(-1.35f, 0f, -0.85f, 0.22f, 0.22f, 0.52f, 0.92f, crate, 8);
            return a.Finish("Artillery gabion");
        }

        // =========================================================================
        //  GUNPOWDER PROJECTILES, BLAST RINGS, CRATERS & FALLEN CASUALTIES
        // =========================================================================

        /// <summary>High-velocity musket/pistol lead ball with glowing white-gold supersonic streak.</summary>
        internal static Mesh MusketTracerMesh()
        {
            var a = new Form(false);
            a.Beam(P(0f, 0f, -0.85f), P(0f, 0f, 0.18f), 0.032f, 0.032f, 0xffe49au);
            a.Beam(P(0f, 0f, 0.05f), P(0f, 0f, 0.34f), 0.048f, 0.048f, 0xfff8e2u);
            return a.Finish("Musket tracer");
        }

        /// <summary>Blazing Canister / Grapeshot pellet hailstorm wedge.</summary>
        internal static Mesh CanisterPelletMesh()
        {
            var a = new Form(false);
            a.Beam(P(0f, 0f, -0.65f), P(0f, 0f, 0.22f), 0.052f, 0.052f, 0xff8c2eu);
            a.Beam(P(0f, 0f, 0.10f), P(0f, 0f, 0.32f), 0.068f, 0.068f, 0xffe8a0u);
            return a.Finish("Canister pellet");
        }

        /// <summary>Heavy iron mortar Explosive Shell with bright burning fuse spark tail!</summary>
        internal static Mesh ExplosiveShellMesh()
        {
            var a = new Form(false);
            a.Round(0f, -0.14f, 0f, 0.18f, 0.18f, 0.28f, 0.85f, 0x2a2c32u, 8);
            // Bright burning fuse tail trailing behind/above the bomb
            a.Beam(P(0f, 0.06f, -0.16f), P(0f, 0.24f, -0.58f), 0.07f, 0.07f, 0xff7820u);
            a.Round(0f, 0.24f, -0.58f, 0.11f, 0.11f, 0.11f, 0.7f, 0xfff0a4u, 6);
            return a.Finish("Explosive mortar shell");
        }

        /// <summary>Fiery detonation blast ring for exploding mortar shells.</summary>
        internal static Mesh ExplosionRingMesh()
        {
            var a = new Form(false);
            const int segs = 14;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * Mathf.PI * 2f / segs, a1 = (i + 1) * Mathf.PI * 2f / segs;
                var p0 = P(Mathf.Cos(a0) * 1.0f, 0.14f, Mathf.Sin(a0) * 1.0f);
                var p1 = P(Mathf.Cos(a1) * 1.0f, 0.14f, Mathf.Sin(a1) * 1.0f);
                var p2 = P(Mathf.Cos(a0) * 0.45f, 0.45f, Mathf.Sin(a0) * 0.45f);
                a.Tri(p0, p1, p2, Vector3.up, (i & 1) == 0 ? 0xff922au : 0xffe27au);
                a.Tri(p1, p0, p2, Vector3.up, 0xff6a1au);
            }
            a.Round(0f, 0.15f, 0f, 0.55f, 0.55f, 0.65f, 0.6f, 0xffcf58u, 8);
            return a.Finish("Explosion ring");
        }

        /// <summary>Compact natural scorched shell crater with subtle earthen rim left permanently on the field.</summary>
        internal static Mesh ShellCraterMesh()
        {
            var a = new Form(false);
            const int segs = 12;
            uint outerDirt = 0x5c5036u, rimDirt = 0x4b3f2au, scorch = 0x26221eu;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * Mathf.PI * 2f / segs, a1 = (i + 1) * Mathf.PI * 2f / segs;
                float j0 = 0.88f + ((i * 37) % 5) * 0.05f, j1 = 0.88f + (((i + 1) * 37) % 5) * 0.05f;
                var o0 = P(Mathf.Cos(a0) * 0.92f * j0, 0.014f, Mathf.Sin(a0) * 0.92f * j0);
                var o1 = P(Mathf.Cos(a1) * 0.92f * j1, 0.014f, Mathf.Sin(a1) * 0.92f * j1);
                var r0 = P(Mathf.Cos(a0) * 0.56f * j0, 0.052f, Mathf.Sin(a0) * 0.56f * j0);
                var r1 = P(Mathf.Cos(a1) * 0.56f * j1, 0.052f, Mathf.Sin(a1) * 0.56f * j1);
                var c = P(0f, 0.020f, 0f);
                a.Quad(o0, o1, r1, r0, Vector3.up, outerDirt);
                a.Tri(c, r0, r1, Vector3.up, scorch);
                a.Beam(r0, r1, 0.07f, 0.045f, rimDirt);
            }
            return a.Finish("Shell crater");
        }

        /// <summary>Subtle tapered earthen skid furrow where a grazing cannonball bounced across the turf.</summary>
        internal static Mesh RicochetGougeMesh()
        {
            var a = new Form(false);
            uint dirt = 0x5c4f34u, core = 0x3b3122u;
            var front = P(0f, 0.018f, 0.58f);
            var back = P(0f, 0.018f, -0.58f);
            var l = P(-0.16f, 0.018f, 0f);
            var r = P(0.16f, 0.018f, 0f);
            a.Tri(front, r, l, Vector3.up, dirt);
            a.Tri(back, l, r, Vector3.up, dirt);
            var cf = P(0f, 0.024f, 0.36f);
            var cb = P(0f, 0.024f, -0.36f);
            var cl = P(-0.08f, 0.024f, 0f);
            var cr = P(0.08f, 0.024f, 0f);
            a.Tri(cf, cr, cl, Vector3.up, core);
            a.Tri(cb, cl, cr, Vector3.up, core);
            return a.Finish("Ricochet gouge");
        }

        /// <summary>Compact stylized fallen soldier + dropped musket left behind as casualties mount.</summary>
        internal static Mesh FallenCasualtyMesh()
        {
            var a = new Form(false);
            a.Box(0f, 0.03f, 0.04f, 0.24f, 0.09f, 0.40f, 0x5c544au);
            a.Box(-0.06f, 0.02f, -0.28f, 0.09f, 0.08f, 0.30f, 0x3a3632u);
            a.Box(0.06f, 0.02f, -0.26f, 0.09f, 0.08f, 0.30f, 0x3a3632u);
            a.Round(0f, 0.035f, 0.32f, 0.09f, 0.09f, 0.09f, 0.8f, 0xc29e7eu, 6);
            a.Beam(P(0.20f, 0.035f, -0.24f), P(0.30f, 0.035f, 0.52f), 0.032f, 0.032f, 0x5c3c24u);
            return a.Finish("Fallen casualty");
        }
    }
}
