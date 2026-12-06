using System;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        void CreateVehicleOrShipVisual(RtsUnit u)
        {
            var spec = u.EeSpec;
            int maxModels = Mathf.Clamp(u.RawVehicleCount, 1, u.Domain == EeDomain.Sea ? 5 : u.Domain == EeDomain.Air ? 4 : 6);

            var vehicles = new GameObject[maxModels];
            var filters = new MeshFilter[maxModels];
            var vMesh = unitModels.Get(spec, u.TeamRgb, true);
            for (int i = 0; i < maxModels; i++)
            {
                vehicles[i] = TownArchitecture.FortModel(root, $"{u.Name}_{i + 1}", vMesh);
                filters[i] = vehicles[i].GetComponent<MeshFilter>();
            }

            var bMesh = BuildRegimentBannerMesh(u.TeamRgb, u.Side == 0);
            var bGo = new GameObject($"{u.Name}_军旗") { layer = root.gameObject.layer };
            bGo.transform.SetParent(root, false);
            var bFilter = bGo.AddComponent<MeshFilter>();
            bFilter.sharedMesh = bMesh;
            var br = bGo.AddComponent<MeshRenderer>();
            br.sharedMaterial = glintMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;

            var flashGo = new GameObject($"{u.Name}_火光") { layer = root.gameObject.layer };
            flashGo.transform.SetParent(root, false);
            flashGo.AddComponent<MeshFilter>().sharedMesh = flashMesh;
            var fr = flashGo.AddComponent<MeshRenderer>();
            fr.sharedMaterial = glintMat;
            fr.shadowCastingMode = ShadowCastingMode.Off;
            fr.receiveShadows = false;
            flashGo.SetActive(false);

            var muzzleSmokeGo = new GameObject($"{u.Name}_硝烟") { layer = root.gameObject.layer };
            muzzleSmokeGo.transform.SetParent(root, false);
            muzzleSmokeGo.AddComponent<MeshFilter>().sharedMesh = smokeMesh;
            var sr = muzzleSmokeGo.AddComponent<MeshRenderer>();
            sr.sharedMaterial = smokeMat;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.receiveShadows = false;
            muzzleSmokeGo.SetActive(false);

            regiments[u.UnitId] = new RegimentVisual
            {
                Unit = u,
                UsesVehicles = true,
                Soldiers = Array.Empty<HanTownVillager>(),
                Vehicles = vehicles,
                VehicleFilters = filters,
                CompactVehicles = true,
                Shadows = new TownBuildingShadows.Caster[maxModels],
                BannerGo = bGo,
                BannerFilter = bFilter,
                BannerMesh = bMesh,
                FlashGo = flashGo,
                MuzzleSmokeGo = muzzleSmokeGo
            };
        }

        void DrawVehicleOrShipRegiment(RtsUnit u, RegimentVisual rv, FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (!u.IsAlive)
            {
                for (int i = 0; i < rv.Vehicles.Length; i++) rv.Vehicles[i].SetActive(false);
                rv.BannerGo.SetActive(false);
                if (rv.FlashGo) rv.FlashGo.SetActive(false);
                if (rv.MuzzleSmokeGo) rv.MuzzleSmokeGo.SetActive(false);
                return;
            }

            Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
            if (fwd.sqrMagnitude < 1e-4f) fwd = u.Side == 0 ? Vector2.right : Vector2.left;
            fwd.Normalize();
            Vector2 right = new Vector2(-fwd.y, fwd.x);
            float yaw = FieldBearing(fwd.x, fwd.y, u.Z);

            int aliveVis = Mathf.Clamp(Mathf.CeilToInt(rv.Vehicles.Length * Mathf.Max(0.15f, u.HpRatio)), 1, rv.Vehicles.Length);
            u.VisualModels = aliveVis;

            float spacingLat = u.Domain == EeDomain.Sea ? 2.15f : u.Domain == EeDomain.Air ? 2.35f : 1.75f;
            float spacingDep = u.Domain == EeDomain.Sea ? 2.45f : u.Domain == EeDomain.Air ? 1.85f : 1.85f;
            float modelScale = u.Domain == EeDomain.Sea ? 1.05f : u.Domain == EeDomain.Air ? 0.92f : 0.96f;
            float pixelsPerMetre = nav.PixelsPerTile * scale * modelScale * Encounter.AttackerRealm.World.Width / (2f * Mathf.PI);
            bool compact = pixelsPerMetre < (rv.CompactVehicles ? 11f : 8f);
            if (compact != rv.CompactVehicles)
            {
                var mesh = unitModels.Get(u.EeSpec, u.TeamRgb, compact);
                for (int i = 0; i < rv.VehicleFilters.Length; i++)
                {
                    rv.VehicleFilters[i].sharedMesh = mesh;
                    rv.Shadows[i].Source = null;
                }
                rv.CompactVehicles = compact;
            }

            for (int i = 0; i < rv.Vehicles.Length; i++)
            {
                var vGo = rv.Vehicles[i];
                if (i >= aliveVis) { vGo.SetActive(false); continue; }

                float lat, dep;
                if (i == 0) { lat = 0f; dep = aliveVis > 2 ? 0.85f : 0f; }
                else
                {
                    int pair = (i - 1) / 2 + 1;
                    float side = (i & 1) == 1 ? -1f : 1f;
                    lat = side * pair * spacingLat * 0.72f;
                    dep = -pair * spacingDep * 0.65f;
                }

                Vector2 pos = new Vector2(u.X, u.Z) + right * lat + fwd * dep;
                var loc = FormationLocation(u, pos.x, pos.y);
                if (!nav.TryTownSurface(loc, out var surfPos, out var surfRot)) { vGo.SetActive(false); continue; }
                if (!vGo.activeSelf) vGo.SetActive(true);

                Vector3 upW = surfRot * Vector3.up;
                float altY = u.Domain == EeDomain.Air ? u.Altitude + (i % 2) * 0.35f : 0.04f;
                float roll = u.Domain == EeDomain.Sea
                    ? Mathf.Sin(Sim.Elapsed * 2.1f + u.UnitId + i * 1.3f) * 3.8f
                    : u.Domain == EeDomain.Air
                        ? Mathf.Sin(Sim.Elapsed * 1.4f + u.UnitId) * 18f
                        : 0f;
                float recoil = u.MuzzleFlashTimer > 0.08f ? Mathf.Sin((u.MuzzleFlashTimer / 0.30f) * Mathf.PI) * 0.16f : 0f;

                Quaternion worldRot = surfRot * Quaternion.Euler(0f, yaw, roll);
                Vector3 fwdW = worldRot * Vector3.forward;
                vGo.transform.SetPositionAndRotation(surfPos + upW * (altY * scale) - fwdW * (recoil * scale), worldRot);
                vGo.transform.localScale = Vector3.one * (scale * modelScale);
                var n = PlanetCoordinateSystem.SurfaceNormal(loc);
                var radial = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
                TownArchitecture.SetBuildProgress(vGo, 1f, radial);
                if (u.Domain == EeDomain.Land) shadows?.Draw(ref rv.Shadows[i], vGo, radial, 1f, 1f);
            }

            // Place standard / flagship pennant (above deck or at formation center)
            var flagLoc = FormationLocation(u, u.X - fwd.x * 0.8f, u.Z - fwd.y * 0.8f);
            if (nav.TryTownSurface(flagLoc, out var fSurf, out var fRot))
            {
                rv.BannerGo.SetActive(true);
                if (rv.BannerFilter)
                {
                    var want = u.Action == RtsUnitAction.Routing ? routBannerMesh : rv.BannerMesh;
                    if (rv.BannerFilter.sharedMesh != want) rv.BannerFilter.sharedMesh = want;
                }
                Vector3 fUp = fRot * Vector3.up;
                float flagAlt = u.Domain == EeDomain.Air ? u.Altitude + 0.35f : (u.Domain == EeDomain.Sea ? 0.65f : 0.15f);
                rv.BannerGo.transform.SetPositionAndRotation(fSurf + fUp * (flagAlt * scale), fRot * Quaternion.Euler(0f, yaw, 0f));
                rv.BannerGo.transform.localScale = Vector3.one * (scale * (u.Domain == EeDomain.Air ? 0.68f : 0.92f));
            }
            else rv.BannerGo.SetActive(false);

            UpdateRegimentMuzzleVfx(u, rv);
        }

        void UpdateRegimentMuzzleVfx(RtsUnit u, RegimentVisual rv)
        {
            if (!rv.FlashGo) return;
            Transform anchor = rv.UsesVehicles && rv.Vehicles != null && rv.Vehicles.Length > 0 && rv.Vehicles[0] && rv.Vehicles[0].activeInHierarchy
                ? rv.Vehicles[0].transform
                : (rv.Soldiers != null && rv.Soldiers.Length > 0 && rv.Soldiers[0] && rv.Soldiers[0].gameObject.activeInHierarchy
                    ? rv.Soldiers[0].transform : null);
            if (!anchor)
            {
                rv.FlashGo.SetActive(false);
                if (rv.MuzzleSmokeGo) rv.MuzzleSmokeGo.SetActive(false);
                return;
            }

            bool showFlash = u.MuzzleFlashTimer > 0.08f;
            rv.FlashGo.SetActive(showFlash);
            Vector3 muzzle = anchor.position + anchor.up * (0.85f * scale) + anchor.forward * (1.25f * scale);
            if (showFlash)
            {
                rv.FlashGo.transform.SetPositionAndRotation(muzzle, anchor.rotation);
                rv.FlashGo.transform.localScale = Vector3.one * (scale * (u.Domain == EeDomain.Sea ? 1.35f : 0.95f));
            }

            if (rv.MuzzleSmokeGo)
            {
                bool showSmoke = u.MuzzleFlashTimer > 0.005f;
                rv.MuzzleSmokeGo.SetActive(showSmoke);
                if (showSmoke)
                {
                    float su = 1f - Mathf.Clamp01(u.MuzzleFlashTimer / 0.30f);
                    rv.MuzzleSmokeGo.transform.SetPositionAndRotation(
                        muzzle + (anchor.forward * (0.4f + su * 0.9f) + anchor.up * (0.15f + su * 0.65f)) * scale,
                        anchor.rotation * Quaternion.Euler(0f, su * 42f, 0f));
                    rv.MuzzleSmokeGo.transform.localScale = Vector3.one * (scale * (0.55f + su * 0.55f));
                }
            }
        }

        bool IsOverWater(float x)
        {
            if (Sim.Theater == EeBattleTheater.Naval) return true;
            if (Sim.Theater == EeBattleTheater.Littoral)
                return Sim.SeaOnWestSide ? x < Sim.ShorelineX : x > Sim.ShorelineX;
            return false;
        }

        void DrawEeProjectilesAndDust(FlatScrollNavigator nav)
        {
            int projUsed = 0, smokeUsed = 0, dustUsed = 0;
            for (int i = 0; i < Sim.Projectiles.Count; i++)
            {
                var p = Sim.Projectiles[i];
                if (!p.Impacted)
                {
                    float t = Mathf.Clamp01(p.Progress);
                    float px = Mathf.Lerp(p.StartX, p.TargetX, t);
                    float pz = Mathf.Lerp(p.StartZ, p.TargetZ, t);
                    float baseY = Mathf.Lerp(p.StartY > 0.01f ? p.StartY : 0.9f, p.TargetY > 0.01f ? p.TargetY : 0.65f, t);
                    var loc = OffsetMetres(px, pz);
                    if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;

                    Mesh pMesh = p.Kind switch
                    {
                        RtsProjectileKind.Arrow => arrowMesh,
                        RtsProjectileKind.BulletVolley => EeBattlefieldModels.BulletMesh,
                        RtsProjectileKind.Torpedo => EeBattlefieldModels.TorpedoMesh,
                        RtsProjectileKind.GuidedMissile => EeBattlefieldModels.MissileMesh,
                        RtsProjectileKind.LaserPulse => EeBattlefieldModels.LaserMesh,
                        _ => cannonballMesh
                    };
                    int spread = p.Kind == RtsProjectileKind.Arrow ? 5
                        : p.Kind == RtsProjectileKind.BulletVolley ? 4
                        : 1;
                    float scaleMul = p.Kind switch
                    {
                        RtsProjectileKind.Cannonball or RtsProjectileKind.ArtilleryShell or RtsProjectileKind.AirBomb => 1.45f,
                        RtsProjectileKind.Torpedo or RtsProjectileKind.GuidedMissile => 1.30f,
                        RtsProjectileKind.LaserPulse => 1.35f,
                        _ => 1.12f
                    };

                    Vector2 dir2 = new Vector2(p.TargetX - p.StartX, p.TargetZ - p.StartZ);
                    float yaw = FieldBearing(dir2.x, dir2.y, pz);
                    Vector3 up = rot * Vector3.up;
                    Vector3 side = rot * Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
                    Vector3 back = rot * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

                    for (int k = 0; k < spread; k++)
                    {
                        var go = TakePooled(projectilePool, projUsed++, pMesh, "弹道弹丸", glintMat);
                        float lat = (k - (spread - 1) * 0.5f) * 0.45f;
                        float lag = spread > 1 ? ((k * 37) % 5) * 0.012f : 0f;
                        float tk = Mathf.Clamp01(t - lag);
                        float arcK = p.Kind == RtsProjectileKind.Torpedo
                            ? 0.06f
                            : baseY + 4f * tk * (1f - tk) * p.ArcHeight;
                        float pitch = p.ArcHeight > 0.5f ? Mathf.Lerp(-24f, 24f, tk) : 0f;
                        go.transform.position = ground + up * (arcK * scale) + side * (lat * scale) - back * (lag * 16f * scale);
                        go.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                        go.transform.localScale = Vector3.one * (scale * scaleMul);
                        go.SetActive(true);
                    }
                    if (p.Kind == RtsProjectileKind.Torpedo && ocean != null)
                    {
                        var wake = TakePooled(dustPool,dustUsed++,EeBattlefieldModels.WakeMesh,"鱼雷尾流",ocean.Foam);
                        wake.transform.SetPositionAndRotation(ground + up*(.065f*scale),rot*Quaternion.Euler(0,yaw,0));
                        wake.transform.localScale = Vector3.one*(scale*.42f);
                        wake.SetActive(true);
                    }
                }
                else if (p.ImpactAge < 1.05f && p.Kind != RtsProjectileKind.Arrow && p.Kind != RtsProjectileKind.BulletVolley)
                {
                    var loc = OffsetMetres(p.TargetX, p.TargetZ);
                    if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;
                    float u = Mathf.Clamp01(p.ImpactAge / 1.05f);

                    if (IsOverWater(p.TargetX))
                    {
                        var plume = TakePooled(projectilePool, projUsed++, EeBattlefieldModels.WaterSplashMesh, "海面水柱", ocean.Foam);
                        ocean.SetFoamAge(plume,u);
                        float h = Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.15f)) * 1.45f;
                        plume.transform.position = ground + rot * Vector3.up * (0.05f * scale);
                        plume.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 41f, 0f);
                        plume.transform.localScale = new Vector3(0.95f, Mathf.Max(0.15f, h), 0.95f) * scale;
                        plume.SetActive(true);
                    }
                    else
                    {
                        var puff = TakePooled(smokePool, smokeUsed++, smokeMesh, "炮击烟尘", smokeMat);
                        puff.transform.position = ground + rot * Vector3.up * ((0.35f + 1.65f * u) * scale);
                        puff.transform.rotation = rot * Quaternion.Euler(0f, p.Id * 37f + u * 40f, 0f);
                        float sz = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.15f)), 0.7f) * 1.25f;
                        puff.transform.localScale = new Vector3(1f, 0.9f + u * 0.3f, 1f) * (scale * Mathf.Max(0.12f, sz));
                        puff.SetActive(true);
                    }
                }
            }

            // Wake foam behind moving ships or dust behind charging land cavalry/tanks
            float clock = Sim.Elapsed;
            for (int i = 0; i < Sim.Units.Count; i++)
            {
                var u = Sim.Units[i];
                if (!u.IsAlive || u.Domain == EeDomain.Air) continue;
                bool movingFast = (u.Arm == RtsArmType.Cavalry || u.Domain == EeDomain.Sea)
                    && u.Action is RtsUnitAction.Charging or RtsUnitAction.Flanking or RtsUnitAction.Marching or RtsUnitAction.Pursuing;
                if (!movingFast) continue;

                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) continue;
                fwd.Normalize();
                float phase = Mathf.Repeat(clock * 1.2f + u.UnitId * 0.21f, 1f);
                Vector2 at = new Vector2(u.X, u.Z) - fwd * (1.5f + phase * 2.4f);
                if (u.Domain == EeDomain.Sea)
                {
                    // Anchor the wake to the stern while the texture flows back along the hull's bearing.
                    at = new Vector2(u.X,u.Z)-fwd*1.4f;
                    if (!nav.TryTownSurface(FormationLocation(u,at.x,at.y),out var wakeGround,out var wakeRot)) continue;
                    var wake = TakePooled(dustPool,dustUsed++,EeBattlefieldModels.WakeMesh,"舰尾浪",ocean.Foam);
                    wake.transform.SetPositionAndRotation(wakeGround+wakeRot*Vector3.up*(.055f*scale),
                        wakeRot*Quaternion.Euler(0,FieldBearing(fwd.x,fwd.y,at.y),0));
                    wake.transform.localScale = Vector3.one*scale;
                    wake.SetActive(true);
                    continue;
                }
                if (!nav.TryTownSurface(OffsetMetres(at.x, at.y), out var ground, out var rot)) continue;
                var d = TakePooled(dustPool, dustUsed++, dustMesh, "尾迹烟波", smokeMat);
                d.transform.position = ground + rot * Vector3.up * ((0.12f + phase * 0.35f) * scale);
                d.transform.rotation = rot * Quaternion.Euler(0f, u.UnitId * 53f, 0f);
                d.transform.localScale = Vector3.one * (scale * Mathf.Max(0.1f, Mathf.Sin(Mathf.PI * phase) * 0.85f));
                d.SetActive(true);
            }

            for (int i = projUsed; i < projectilePool.Count; i++) projectilePool[i].SetActive(false);
            for (int i = smokeUsed; i < smokePool.Count; i++) smokePool[i].SetActive(false);
            for (int i = dustUsed; i < dustPool.Count; i++) dustPool[i].SetActive(false);
        }

        void HandleRtsPointerOrders(Camera camera, FlatScrollNavigator nav)
        {
            if (!camera || SelectedUnitId < 0 || !Input.GetMouseButtonDown(1)) return;
            RtsUnit sel = null;
            for (int i = 0; i < Sim.Units.Count; i++)
                if (Sim.Units[i].UnitId == SelectedUnitId && Sim.Units[i].IsAlive) { sel = Sim.Units[i]; break; }
            if (sel == null || sel.Side != 0) return;

            Vector2 mouse = Input.mousePosition;
            int targetId = FindRegimentAtScreen(camera, mouse, 58f);
            if (targetId >= 0 && regiments.TryGetValue(targetId, out var trv) && trv.Unit.Side != sel.Side)
            {
                Sim.IssueTargetOrder(sel.UnitId, targetId);
                return;
            }

            if (nav.TryGetPlanetLocation(mouse, out var location))
            {
                var local = FieldCoordinates(location);
                Sim.IssueMoveOrder(sel.UnitId, local.x, local.y);
            }
        }
    }
}
