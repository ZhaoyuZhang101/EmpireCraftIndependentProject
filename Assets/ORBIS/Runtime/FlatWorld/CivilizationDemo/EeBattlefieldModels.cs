using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Procedural 3D vertex-colored meshes for Empire Earth multi-epoch Land Vehicles, Tanks,
    /// Artillery, Naval Warships (Galleys, Tower Ships, Galleons, Ironclads, Battleships, Destroyers,
    /// Submarines, Aircraft Carriers), Aircraft (Biplanes, Jets, Bombers, Helicopters), Ocean/Shoreline
    /// Battle Arenas, and Multi-Era Projectiles.
    /// </summary>
    internal static class EeBattlefieldModels
    {
        static readonly Dictionary<(EeVisualArchetype, uint), Mesh> ArchetypeCache = new Dictionary<(EeVisualArchetype, uint), Mesh>();
        static Mesh _bulletMesh, _missileMesh, _torpedoMesh, _laserMesh, _waterSplashMesh;

        public static bool UsesVehicleOrShipMesh(EeUnitSpec spec)
        {
            if (spec == null) return false;
            if (spec.Domain == EeDomain.Sea || spec.Domain == EeDomain.Air) return true;
            return spec.Archetype is EeVisualArchetype.WarChariot
                or EeVisualArchetype.ArmoredCarApc
                or EeVisualArchetype.MainBattleTank
                or EeVisualArchetype.HoverWarMech
                or EeVisualArchetype.CyberMechInfantry
                or EeVisualArchetype.HowitzerGun
                or EeVisualArchetype.RocketArtillery;
        }

        public static Mesh GetArchetypeMesh(EeVisualArchetype archetype, uint teamRgb)
        {
            var key = (archetype, teamRgb);
            if (ArchetypeCache.TryGetValue(key, out var cached) && cached)
                return cached;

            Color32 team = ToColor(teamRgb);
            var b = new Builder();
            switch (archetype)
            {
                case EeVisualArchetype.WarChariot:
                    BuildChariot(b, team);
                    break;
                case EeVisualArchetype.ArmoredCarApc:
                    BuildArmoredCar(b, team);
                    break;
                case EeVisualArchetype.MainBattleTank:
                    BuildTank(b, team);
                    break;
                case EeVisualArchetype.HoverWarMech:
                case EeVisualArchetype.CyberMechInfantry:
                    BuildHoverMech(b, team, archetype == EeVisualArchetype.CyberMechInfantry ? 0.58f : 1.0f);
                    break;
                case EeVisualArchetype.HowitzerGun:
                    BuildHowitzer(b, team);
                    break;
                case EeVisualArchetype.RocketArtillery:
                    BuildRocketLauncher(b, team);
                    break;
                case EeVisualArchetype.OarGalley:
                    BuildOarGalley(b, team);
                    break;
                case EeVisualArchetype.TowerWarship:
                    BuildTowerWarship(b, team);
                    break;
                case EeVisualArchetype.SailFrigate:
                    BuildSailShip(b, team, grandGalleon: false);
                    break;
                case EeVisualArchetype.SailGalleon:
                    BuildSailShip(b, team, grandGalleon: true);
                    break;
                case EeVisualArchetype.SteamIronclad:
                    BuildDreadnought(b, team, fullBattleship: false);
                    break;
                case EeVisualArchetype.DreadnoughtBattleship:
                    BuildDreadnought(b, team, fullBattleship: true);
                    break;
                case EeVisualArchetype.ModernDestroyer:
                    BuildModernDestroyer(b, team);
                    break;
                case EeVisualArchetype.SubmarineBoat:
                    BuildSubmarine(b, team);
                    break;
                case EeVisualArchetype.AircraftCarrier:
                    BuildAircraftCarrier(b, team);
                    break;
                case EeVisualArchetype.BiplanePropFighter:
                    BuildPropFighter(b, team);
                    break;
                case EeVisualArchetype.JetStealthFighter:
                    BuildJetFighter(b, team);
                    break;
                case EeVisualArchetype.BomberAircraft:
                    BuildBomber(b, team);
                    break;
                case EeVisualArchetype.AttackHelicopter:
                    BuildHelicopter(b, team);
                    break;
                default:
                    BuildTank(b, team);
                    break;
            }
            var mesh = b.ToMesh($"EE_{archetype}_{teamRgb:X6}");
            ArchetypeCache[key] = mesh;
            return mesh;
        }

        public static Mesh BulletMesh => _bulletMesh ? _bulletMesh : (_bulletMesh = BuildSimpleProjectile(0.05f, 0.05f, 0.55f, new Color32(255, 232, 132, 255), "EE_BulletTracer"));
        public static Mesh MissileMesh => _missileMesh ? _missileMesh : (_missileMesh = BuildMissile());
        public static Mesh TorpedoMesh => _torpedoMesh ? _torpedoMesh : (_torpedoMesh = BuildTorpedo());
        public static Mesh LaserMesh => _laserMesh ? _laserMesh : (_laserMesh = BuildSimpleProjectile(0.07f, 0.07f, 1.35f, new Color32(96, 238, 255, 255), "EE_LaserBeam"));
        public static Mesh WaterSplashMesh => _waterSplashMesh ? _waterSplashMesh : (_waterSplashMesh = BuildWaterSplash());

        public static Mesh BuildOceanAndShoreMesh(EeBattleTheater theater, bool seaOnWest, float shorelineX)
        {
            var b = new Builder();
            Color32 deepSea = new Color32(24, 68, 112, 242);
            Color32 midSea = new Color32(36, 98, 142, 238);
            Color32 surfSea = new Color32(78, 152, 182, 232);
            Color32 foam = new Color32(236, 244, 248, 235);
            Color32 wetSand = new Color32(194, 172, 126, 235);

            if (theater == EeBattleTheater.Naval)
            {
                // Full 3D ocean surface with wave bands
                b.QuadXZ(-36f, -24f, 36f, 24f, -0.04f, deepSea);
                for (int i = -5; i <= 5; i++)
                {
                    float x0 = i * 6.2f - 1.4f;
                    b.QuadXZ(x0, -23f, x0 + 2.4f, 23f, -0.02f, midSea);
                    b.QuadXZ(x0 + 0.8f, -21f, x0 + 1.15f, 21f, -0.01f, new Color32(142, 198, 224, 155));
                }
            }
            else if (theater == EeBattleTheater.Littoral)
            {
                if (seaOnWest)
                {
                    b.QuadXZ(-36f, -24f, shorelineX - 4.0f, 24f, -0.04f, deepSea);
                    b.QuadXZ(shorelineX - 4.0f, -24f, shorelineX - 0.6f, 24f, -0.03f, surfSea);
                    b.QuadXZ(shorelineX - 0.6f, -24f, shorelineX + 0.35f, 24f, -0.01f, foam);
                    b.QuadXZ(shorelineX + 0.35f, -24f, shorelineX + 3.4f, 24f, -0.02f, wetSand);
                }
                else
                {
                    b.QuadXZ(shorelineX + 4.0f, -24f, 36f, 24f, -0.04f, deepSea);
                    b.QuadXZ(shorelineX + 0.6f, -24f, shorelineX + 4.0f, 24f, -0.03f, surfSea);
                    b.QuadXZ(shorelineX - 0.35f, -24f, shorelineX + 0.6f, 24f, -0.01f, foam);
                    b.QuadXZ(shorelineX - 3.4f, -24f, shorelineX - 0.35f, 24f, -0.02f, wetSand);
                }
            }
            return b.ToMesh($"EE_Arena_{theater}");
        }

        static Color32 ToColor(uint rgb) => new Color32(
            (byte)((rgb >> 16) & 0xFF),
            (byte)((rgb >> 8) & 0xFF),
            (byte)(rgb & 0xFF),
            255);

        static Color32 Tint(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));

        static void BuildChariot(Builder b, Color32 team)
        {
            Color32 bronze = new Color32(182, 138, 68, 255);
            Color32 wood = new Color32(112, 74, 42, 255);
            Color32 horse = new Color32(124, 84, 54, 255);
            // Two draft horses in front
            b.Box(-0.36f, 0.35f, 0.85f, 0.28f, 0.45f, 0.95f, horse);
            b.Box(0.36f, 0.35f, 0.85f, 0.28f, 0.45f, 0.95f, horse);
            // Chariot cab + wheels + bronze shield trim
            b.Box(0f, 0.42f, -0.35f, 0.86f, 0.52f, 0.78f, Tint(wood, team, 0.45f));
            b.Box(0f, 0.74f, -0.02f, 0.88f, 0.20f, 0.12f, bronze);
            b.Box(-0.50f, 0.34f, -0.35f, 0.08f, 0.68f, 0.68f, bronze);
            b.Box(0.50f, 0.34f, -0.35f, 0.08f, 0.68f, 0.68f, bronze);
        }

        static void BuildArmoredCar(Builder b, Color32 team)
        {
            Color32 olive = Tint(new Color32(88, 102, 78, 255), team, 0.25f);
            Color32 dark = new Color32(38, 40, 42, 255);
            b.Box(0f, 0.42f, 0f, 1.05f, 0.56f, 1.95f, olive);
            b.Box(0f, 0.82f, -0.10f, 0.62f, 0.32f, 0.68f, Tint(olive, team, 0.35f));
            b.Box(0f, 0.84f, 0.55f, 0.10f, 0.10f, 0.85f, dark);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Box(sx * 0.54f, 0.22f, sz * 0.62f, 0.16f, 0.44f, 0.44f, dark);
        }

        static void BuildTank(Builder b, Color32 team)
        {
            Color32 armor = Tint(new Color32(82, 94, 78, 255), team, 0.28f);
            Color32 tread = new Color32(42, 44, 46, 255);
            Color32 barrel = new Color32(58, 62, 66, 255);
            b.Box(-0.62f, 0.26f, 0f, 0.26f, 0.48f, 2.25f, tread);
            b.Box(0.62f, 0.26f, 0f, 0.26f, 0.48f, 2.25f, tread);
            b.Box(0f, 0.44f, 0f, 1.18f, 0.46f, 2.15f, armor);
            b.Box(0f, 0.82f, -0.12f, 0.88f, 0.36f, 1.05f, Tint(armor, team, 0.35f));
            b.Box(0f, 0.84f, 0.98f, 0.13f, 0.13f, 1.45f, barrel);
        }

        static void BuildHoverMech(Builder b, Color32 team, float s)
        {
            Color32 alloy = Tint(new Color32(158, 174, 192, 255), team, 0.38f);
            Color32 glow = new Color32(78, 226, 255, 255);
            b.Box(0f, 0.28f * s, 0f, 1.25f * s, 0.22f * s, 1.65f * s, glow);
            b.Box(0f, 0.72f * s, 0f, 1.05f * s, 0.65f * s, 1.15f * s, alloy);
            b.Box(-0.62f * s, 0.85f * s, 0.48f * s, 0.18f * s, 0.20f * s, 1.15f * s, glow);
            b.Box(0.62f * s, 0.85f * s, 0.48f * s, 0.18f * s, 0.20f * s, 1.15f * s, glow);
        }

        static void BuildHowitzer(Builder b, Color32 team)
        {
            Color32 gun = Tint(new Color32(76, 86, 72, 255), team, 0.25f);
            Color32 dark = new Color32(44, 46, 48, 255);
            b.Box(-0.52f, 0.32f, -0.1f, 0.12f, 0.64f, 0.64f, dark);
            b.Box(0.52f, 0.32f, -0.1f, 0.12f, 0.64f, 0.64f, dark);
            b.Box(0f, 0.56f, -0.05f, 0.96f, 0.68f, 0.12f, gun); // gun shield
            b.Box(0f, 0.68f, 0.72f, 0.16f, 0.16f, 1.65f, dark); // long howitzer barrel
            b.Box(0f, 0.22f, -0.78f, 0.45f, 0.16f, 1.15f, gun);  // split trail
        }

        static void BuildRocketLauncher(Builder b, Color32 team)
        {
            Color32 chassis = Tint(new Color32(78, 90, 74, 255), team, 0.25f);
            Color32 pod = Tint(new Color32(110, 118, 102, 255), team, 0.38f);
            Color32 dark = new Color32(40, 42, 44, 255);
            b.Box(0f, 0.38f, 0f, 1.08f, 0.48f, 2.25f, chassis);
            b.Box(0f, 0.74f, 0.72f, 1.02f, 0.48f, 0.68f, chassis); // cab
            b.Box(0f, 0.96f, -0.35f, 0.96f, 0.56f, 1.35f, pod);    // rocket pod
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Box(sx * 0.56f, 0.22f, sz * 0.72f, 0.16f, 0.44f, 0.44f, dark);
        }

        static void BuildOarGalley(Builder b, Color32 team)
        {
            Color32 hull = new Color32(116, 74, 42, 255);
            Color32 deck = new Color32(164, 122, 76, 255);
            Color32 sail = Tint(new Color32(238, 228, 206, 255), team, 0.42f);
            b.Box(0f, 0.28f, 0f, 1.05f, 0.48f, 3.20f, hull);
            b.Box(0f, 0.54f, 0f, 0.92f, 0.10f, 2.85f, deck);
            b.Box(0f, 0.22f, 1.82f, 0.24f, 0.22f, 0.65f, new Color32(186, 146, 74, 255)); // bronze ram!
            b.Box(0f, 1.35f, 0.10f, 0.10f, 1.65f, 0.10f, hull); // mast
            b.Box(0f, 1.48f, 0.18f, 1.45f, 0.95f, 0.08f, sail); // square sail
            // Oar banks
            b.Box(-0.78f, 0.24f, 0f, 0.56f, 0.05f, 1.95f, deck);
            b.Box(0.78f, 0.24f, 0f, 0.56f, 0.05f, 1.95f, deck);
        }

        static void BuildTowerWarship(Builder b, Color32 team)
        {
            Color32 hull = new Color32(102, 64, 38, 255);
            Color32 lacquer = Tint(new Color32(158, 52, 42, 255), team, 0.55f);
            Color32 roof = new Color32(62, 58, 54, 255);
            b.Box(0f, 0.36f, 0f, 1.38f, 0.64f, 3.65f, hull);
            b.Box(0f, 0.92f, -0.10f, 1.10f, 0.58f, 2.15f, lacquer); // Tier 1 pavilion
            b.Box(0f, 1.26f, -0.10f, 1.28f, 0.14f, 2.35f, roof);
            b.Box(0f, 1.56f, -0.15f, 0.78f, 0.48f, 1.35f, lacquer); // Tier 2 command tower
            b.Box(0f, 1.86f, -0.15f, 0.96f, 0.14f, 1.55f, roof);
        }

        static void BuildSailShip(Builder b, Color32 team, bool grandGalleon)
        {
            float s = grandGalleon ? 1.16f : 0.92f;
            Color32 hull = new Color32(94, 60, 36, 255);
            Color32 stripe = Tint(new Color32(216, 176, 86, 255), team, 0.55f);
            Color32 canvas = new Color32(244, 236, 218, 255);
            b.Box(0f, 0.40f * s, 0f, 1.28f * s, 0.72f * s, 3.60f * s, hull);
            b.Box(0f, 0.52f * s, 0f, 1.32f * s, 0.18f * s, 3.45f * s, stripe); // gun-deck stripe
            b.Box(0f, 0.92f * s, -1.25f * s, 1.16f * s, 0.46f * s, 1.05f * s, hull); // stern castle
            float[] masts = grandGalleon ? new[] { -0.95f, 0.10f, 1.10f } : new[] { -0.55f, 0.65f };
            for (int i = 0; i < masts.Length; i++)
            {
                float mz = masts[i] * s;
                b.Box(0f, 1.55f * s, mz, 0.10f * s, 1.95f * s, 0.10f * s, hull);
                b.Box(0f, 1.65f * s, mz + 0.08f, 1.48f * s, 1.05f * s, 0.08f, i == 1 ? Tint(canvas, team, 0.30f) : canvas);
            }
        }

        static void BuildDreadnought(Builder b, Color32 team, bool fullBattleship)
        {
            float s = fullBattleship ? 1.15f : 0.92f;
            Color32 steel = new Color32(112, 120, 128, 255);
            Color32 deck = new Color32(138, 118, 92, 255);
            Color32 dark = new Color32(48, 52, 58, 255);
            Color32 accent = Tint(steel, team, 0.45f);
            b.Box(0f, 0.36f * s, 0f, 1.26f * s, 0.62f * s, 3.95f * s, steel);
            b.Box(0f, 0.69f * s, 0f, 1.18f * s, 0.06f * s, 3.75f * s, deck);
            b.Box(0f, 1.05f * s, -0.10f * s, 0.68f * s, 0.68f * s, 1.35f * s, accent); // armored superstructure
            b.Box(0f, 1.58f * s, -0.05f * s, 0.24f * s, 0.62f * s, 0.24f * s, dark);   // smokestack 1
            if (fullBattleship)
                b.Box(0f, 1.54f * s, -0.48f * s, 0.24f * s, 0.56f * s, 0.24f * s, dark); // smokestack 2
            // Fore & Aft main gun turrets
            b.Box(0f, 0.84f * s, 1.15f * s, 0.56f * s, 0.26f * s, 0.58f * s, steel);
            b.Box(0f, 0.88f * s, 1.68f * s, 0.22f * s, 0.10f * s, 0.72f * s, dark);
            b.Box(0f, 0.84f * s, -1.20f * s, 0.56f * s, 0.26f * s, 0.58f * s, steel);
            b.Box(0f, 0.88f * s, -1.72f * s, 0.22f * s, 0.10f * s, 0.72f * s, dark);
        }

        static void BuildModernDestroyer(Builder b, Color32 team)
        {
            Color32 stealth = new Color32(136, 146, 156, 255);
            Color32 trim = Tint(stealth, team, 0.42f);
            Color32 dark = new Color32(54, 60, 66, 255);
            b.Box(0f, 0.34f, 0f, 1.08f, 0.56f, 3.85f, stealth);
            b.Box(0f, 0.88f, -0.05f, 0.76f, 0.58f, 1.48f, trim); // stealth mast/bridge
            b.Box(0f, 1.36f, 0.05f, 0.28f, 0.52f, 0.32f, dark);  // Aegis phased-array mast
            b.Box(0f, 0.72f, 1.28f, 0.38f, 0.24f, 0.42f, stealth);
            b.Box(0f, 0.76f, 1.68f, 0.10f, 0.10f, 0.58f, dark);
        }

        static void BuildSubmarine(Builder b, Color32 team)
        {
            Color32 hull = new Color32(46, 54, 64, 255);
            Color32 sail = Tint(hull, team, 0.35f);
            Color32 wake = new Color32(226, 240, 248, 210);
            b.Box(0f, 0.18f, 0f, 0.74f, 0.42f, 3.25f, hull);
            b.Box(0f, 0.58f, 0.22f, 0.28f, 0.48f, 0.72f, sail); // conning tower
            b.QuadXZ(-0.55f, -1.85f, 0.55f, 1.55f, 0.03f, wake);
        }

        static void BuildAircraftCarrier(Builder b, Color32 team)
        {
            Color32 hull = new Color32(118, 126, 136, 255);
            Color32 flightDeck = new Color32(64, 68, 74, 255);
            Color32 stripe = new Color32(240, 236, 212, 255);
            Color32 island = Tint(hull, team, 0.45f);
            b.Box(0f, 0.42f, 0f, 1.35f, 0.74f, 4.45f, hull);
            b.Box(-0.10f, 0.84f, 0f, 1.85f, 0.12f, 4.65f, flightDeck); // wide angled flight deck!
            b.Box(-0.12f, 0.91f, 0f, 0.10f, 0.02f, 4.35f, stripe);     // runway centerline
            b.Box(0.64f, 1.28f, -0.35f, 0.36f, 0.78f, 1.10f, island);  // starboard island tower
            // 2 parked carrier jets on deck
            b.Box(-0.42f, 0.98f, -1.15f, 0.48f, 0.12f, 0.58f, island);
            b.Box(-0.42f, 0.98f, 0.85f, 0.48f, 0.12f, 0.58f, island);
        }

        static void BuildPropFighter(Builder b, Color32 team)
        {
            Color32 body = Tint(new Color32(142, 152, 132, 255), team, 0.45f);
            Color32 wing = Tint(new Color32(168, 174, 152, 255), team, 0.35f);
            b.Box(0f, 0f, 0f, 0.34f, 0.34f, 1.85f, body);
            b.Box(0f, 0.08f, 0.22f, 2.25f, 0.08f, 0.46f, wing); // main wing
            b.Box(0f, 0.42f, 0.22f, 2.05f, 0.07f, 0.42f, wing); // upper biplane wing
            b.Box(0f, 0.22f, -0.82f, 0.72f, 0.07f, 0.28f, wing);
        }

        static void BuildJetFighter(Builder b, Color32 team)
        {
            Color32 body = Tint(new Color32(156, 168, 182, 255), team, 0.38f);
            Color32 afterburner = new Color32(255, 168, 64, 255);
            b.Box(0f, 0f, 0.15f, 0.36f, 0.26f, 2.35f, body);
            b.Box(0f, 0f, -0.15f, 2.15f, 0.07f, 0.88f, body); // swept delta wing
            b.Box(-0.24f, 0.24f, -0.82f, 0.06f, 0.38f, 0.42f, body);
            b.Box(0.24f, 0.24f, -0.82f, 0.06f, 0.38f, 0.42f, body);
            b.Box(0f, 0f, -1.12f, 0.22f, 0.18f, 0.32f, afterburner);
        }

        static void BuildBomber(Builder b, Color32 team)
        {
            Color32 body = Tint(new Color32(106, 118, 110, 255), team, 0.38f);
            b.Box(0f, 0f, 0f, 0.46f, 0.42f, 2.65f, body);
            b.Box(0f, 0.08f, 0.18f, 3.15f, 0.10f, 0.62f, body); // wide heavy wings
            b.Box(-0.82f, 0.02f, 0.48f, 0.22f, 0.22f, 0.56f, new Color32(58, 62, 66, 255));
            b.Box(0.82f, 0.02f, 0.48f, 0.22f, 0.22f, 0.56f, new Color32(58, 62, 66, 255));
        }

        static void BuildHelicopter(Builder b, Color32 team)
        {
            Color32 body = Tint(new Color32(78, 92, 76, 255), team, 0.35f);
            Color32 rotor = new Color32(42, 46, 50, 220);
            b.Box(0f, 0f, 0.15f, 0.42f, 0.46f, 1.85f, body);
            b.Box(0f, 0.06f, -1.05f, 0.18f, 0.20f, 1.15f, body); // tail boom
            b.Box(0f, -0.04f, 0.22f, 1.35f, 0.08f, 0.32f, body); // stub weapon wings
            b.Box(0f, 0.38f, 0.15f, 2.45f, 0.04f, 0.18f, rotor); // rotor blade X
            b.Box(0f, 0.38f, 0.15f, 0.18f, 0.04f, 2.45f, rotor); // rotor blade Z
        }

        static Mesh BuildSimpleProjectile(float w, float h, float len, Color32 c, string name)
        {
            var b = new Builder();
            b.Box(0f, 0f, 0f, w, h, len, c);
            return b.ToMesh(name);
        }

        static Mesh BuildMissile()
        {
            var b = new Builder();
            b.Box(0f, 0f, 0.12f, 0.12f, 0.12f, 0.72f, new Color32(238, 240, 244, 255));
            b.Box(0f, 0f, 0.52f, 0.10f, 0.10f, 0.20f, new Color32(216, 68, 52, 255));
            b.Box(0f, 0f, -0.36f, 0.18f, 0.18f, 0.38f, new Color32(255, 178, 64, 245));
            return b.ToMesh("EE_GuidedMissile");
        }

        static Mesh BuildTorpedo()
        {
            var b = new Builder();
            b.Box(0f, 0.04f, 0.15f, 0.16f, 0.10f, 0.85f, new Color32(62, 74, 86, 255));
            b.Box(0f, 0.02f, -0.55f, 0.42f, 0.06f, 1.25f, new Color32(236, 248, 255, 225)); // white foam wake!
            return b.ToMesh("EE_TorpedoWake");
        }

        static Mesh BuildWaterSplash()
        {
            var b = new Builder();
            Color32 spray = new Color32(232, 246, 255, 228);
            b.Box(0f, 0.85f, 0f, 0.65f, 1.70f, 0.65f, spray);
            b.Box(0f, 0.35f, 0f, 1.25f, 0.65f, 1.25f, new Color32(186, 224, 246, 210));
            return b.ToMesh("EE_WaterSplash");
        }

        sealed class Builder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Color32> cols = new List<Color32>();
            readonly List<int> tris = new List<int>();

            public void QuadXZ(float x0, float z0, float x1, float z1, float y, Color32 c)
            {
                int s = verts.Count;
                verts.Add(new Vector3(x0, y, z0));
                verts.Add(new Vector3(x0, y, z1));
                verts.Add(new Vector3(x1, y, z1));
                verts.Add(new Vector3(x1, y, z0));
                for (int i = 0; i < 4; i++) cols.Add(c);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }

            public void Box(float cx, float cy, float cz, float sx, float sy, float sz, Color32 c)
            {
                float hx = sx * 0.5f, hy = sy * 0.5f, hz = sz * 0.5f;
                Color32 top = Tint(c, new Color32(255, 255, 255, c.a), 0.14f);
                Color32 side = c;
                Color32 shade = Tint(c, new Color32(18, 20, 24, c.a), 0.24f);

                // Top (+Y)
                AddQuad(new Vector3(cx - hx, cy + hy, cz - hz), new Vector3(cx - hx, cy + hy, cz + hz),
                        new Vector3(cx + hx, cy + hy, cz + hz), new Vector3(cx + hx, cy + hy, cz - hz), top);
                // Front (+Z)
                AddQuad(new Vector3(cx + hx, cy - hy, cz + hz), new Vector3(cx + hx, cy + hy, cz + hz),
                        new Vector3(cx - hx, cy + hy, cz + hz), new Vector3(cx - hx, cy - hy, cz + hz), side);
                // Back (-Z)
                AddQuad(new Vector3(cx - hx, cy - hy, cz - hz), new Vector3(cx - hx, cy + hy, cz - hz),
                        new Vector3(cx + hx, cy + hy, cz - hz), new Vector3(cx + hx, cy - hy, cz - hz), shade);
                // Left (-X)
                AddQuad(new Vector3(cx - hx, cy - hy, cz + hz), new Vector3(cx - hx, cy + hy, cz + hz),
                        new Vector3(cx - hx, cy + hy, cz - hz), new Vector3(cx - hx, cy - hy, cz - hz), shade);
                // Right (+X)
                AddQuad(new Vector3(cx + hx, cy - hy, cz - hz), new Vector3(cx + hx, cy + hy, cz - hz),
                        new Vector3(cx + hx, cy + hy, cz + hz), new Vector3(cx + hx, cy - hy, cz + hz), side);
            }

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                m.SetVertices(verts);
                m.SetColors(cols);
                m.SetTriangles(tris, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
