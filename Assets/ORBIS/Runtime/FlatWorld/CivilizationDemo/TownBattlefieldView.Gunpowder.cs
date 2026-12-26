using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        Mesh flintlockMesh, matchlockForkMesh, matchlockPlainMesh, handgonneMesh, tercioPikeMesh, carbineMesh;
        Mesh fieldCannonMesh, hongyiCannonMesh, folangjiCannonMesh, mortarMesh;
        Mesh palisadeMesh, warWagonMesh, gabionMesh;
        Mesh musketTracerMesh, canisterPelletMesh, explosiveShellMesh, explosionRingMesh;
        Mesh craterMesh, gougeMesh;

        readonly List<GameObject> gpSmokePool = new List<GameObject>();
        readonly List<GameObject> groundMarkPool = new List<GameObject>();
        readonly MaterialPropertyBlock smokeMpb = new MaterialPropertyBlock();

        static readonly int TintProp = Shader.PropertyToID("_Tint");
        static readonly int WarmCoreProp = Shader.PropertyToID("_WarmCore");

        void InitGunpowderAssets()
        {
            flintlockMesh = TownArchitecture.FlintlockMusketMesh();
            matchlockForkMesh = TownArchitecture.MatchlockArquebusMesh(withForkRest: true);
            matchlockPlainMesh = TownArchitecture.MatchlockArquebusMesh(withForkRest: false);
            handgonneMesh = TownArchitecture.ThreeEyedHandgonneMesh();
            tercioPikeMesh = TownArchitecture.TercioPikeMesh();
            carbineMesh = TownArchitecture.CavalryCarbineMesh();

            fieldCannonMesh = TownArchitecture.FieldCannonMesh();
            hongyiCannonMesh = TownArchitecture.HongyiCannonMesh();
            folangjiCannonMesh = TownArchitecture.FolangjiCannonMesh();
            mortarMesh = TownArchitecture.HowitzerMortarMesh();

            palisadeMesh = TownArchitecture.BambooPalisadeMesh();
            warWagonMesh = TownArchitecture.WarWagonMesh();
            gabionMesh = TownArchitecture.BatteryGabionMesh();

            musketTracerMesh = TownArchitecture.MusketTracerMesh();
            canisterPelletMesh = TownArchitecture.CanisterPelletMesh();
            explosiveShellMesh = TownArchitecture.ExplosiveShellMesh();
            explosionRingMesh = TownArchitecture.ExplosionRingMesh();
            craterMesh = TownArchitecture.ShellCraterMesh();
            gougeMesh = TownArchitecture.RicochetGougeMesh();
        }

        void SetupGunpowderRegimentVisual(RegimentVisual rv)
        {
            var u = rv.Unit;
            if (!u.IsGunpowderUnit) return;

            int count = rv.Soldiers.Length;
            rv.WeaponAttachments = new GameObject[count];
            rv.WeaponFilters = new MeshFilter[count];
            rv.GunFlashes = new GameObject[count];

            for (int i = 0; i < count; i++)
            {
                Mesh wMesh = null;
                if (u.IsHeavyArtillery)
                {
                    if ((i & 1) == 0)
                    {
                        wMesh = u.Weapon switch
                        {
                            RtsWeaponClass.HongyiHeavyCannon => hongyiCannonMesh,
                            RtsWeaponClass.FolangjiBreechCannon => folangjiCannonMesh,
                            RtsWeaponClass.HowitzerMortar => mortarMesh,
                            _ => fieldCannonMesh
                        };
                    }
                }
                else if (u.Weapon == RtsWeaponClass.MatchlockTercio)
                {
                    int pikeCore = Mathf.Min(12, Mathf.Max(4, (int)(count * 0.60f)));
                    wMesh = i < pikeCore ? tercioPikeMesh : matchlockForkMesh;
                }
                else
                {
                    wMesh = u.Weapon switch
                    {
                        RtsWeaponClass.FlintlockLine or RtsWeaponClass.RifleSkirmisher => flintlockMesh,
                        RtsWeaponClass.OrientalMatchlock => matchlockPlainMesh,
                        RtsWeaponClass.OrientalHandgonne => handgonneMesh,
                        RtsWeaponClass.CaracolePistolier => carbineMesh,
                        RtsWeaponClass.DragoonCarbine => u.IsOriental ? handgonneMesh : carbineMesh,
                        _ => null
                    };
                }

                if (wMesh != null)
                {
                    var go = new GameObject($"{u.Name}_器械_{i + 1}") { layer = root.gameObject.layer };
                    go.transform.SetParent(root, false);
                    rv.WeaponFilters[i]=go.AddComponent<MeshFilter>();
                    rv.WeaponFilters[i].sharedMesh = wMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = groundMat; // Crisp matte lit shading for bronze/iron/walnut firearms & cannons!
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    rv.WeaponAttachments[i] = go;

                    bool canFlash = !u.IsHeavyArtillery || (i & 1) == 0;
                    if (canFlash)
                    {
                        var fGo = new GameObject($"{u.Name}_火光_{i + 1}") { layer = root.gameObject.layer };
                        fGo.transform.SetParent(root, false);
                        fGo.AddComponent<MeshFilter>().sharedMesh = flashMesh;
                        var fr = fGo.AddComponent<MeshRenderer>();
                        fr.sharedMaterial = glintMat;
                        fr.shadowCastingMode = ShadowCastingMode.Off;
                        fr.receiveShadows = false;
                        fGo.SetActive(false);
                        rv.GunFlashes[i] = fGo;
                    }
                }
            }

            // Field fortifications (Ming Bamboo Palisade / Cheying War-Wagon / Artillery Gabion Emplacement)
            Mesh defMesh = u.IsHeavyArtillery ? gabionMesh
                : (u.HasWarWagon ? warWagonMesh : (u.HasPalisade ? palisadeMesh : null));
            if (defMesh != null)
            {
                var dGo = new GameObject($"{u.Name}_野战工事") { layer = root.gameObject.layer };
                dGo.transform.SetParent(root, false);
                dGo.AddComponent<MeshFilter>().sharedMesh = defMesh;
                var dr = dGo.AddComponent<MeshRenderer>();
                dr.sharedMaterial = groundMat;
                dr.shadowCastingMode = ShadowCastingMode.Off;
                dr.receiveShadows = false;
                rv.FieldDefenseGo = dGo;
            }
        }

        static void HideGunpowderRegimentAttachments(RegimentVisual rv)
        {
            if (rv.WeaponAttachments != null)
                for (int i = 0; i < rv.WeaponAttachments.Length; i++)
                    if (rv.WeaponAttachments[i]) rv.WeaponAttachments[i].SetActive(false);
            if (rv.GunFlashes != null)
                for (int i = 0; i < rv.GunFlashes.Length; i++)
                    if (rv.GunFlashes[i]) rv.GunFlashes[i].SetActive(false);
            if (rv.FieldDefenseGo) rv.FieldDefenseGo.SetActive(false);
        }

        void UpdateGunpowderAttachment(
            RegimentVisual rv, RtsUnit u, int slot, int rank, int platoon, bool isPikeSlot,
            Transform soldierTransform, FlatScrollNavigator nav, PlanetLocation loc, float yawDeg, RtsArtilleryBatteryFsm bat)
        {
            var att = rv.WeaponAttachments != null && slot < rv.WeaponAttachments.Length ? rv.WeaponAttachments[slot] : null;
            var fl = rv.GunFlashes != null && slot < rv.GunFlashes.Length ? rv.GunFlashes[slot] : null;
            if (!att) return;

            if (u.IsHeavyArtillery && bat != null)
            {
                // Place detailed multi-gun cannon right at battery gun slot with smooth recoil kickback!
                if (!TownDemoView.Place(att.transform, nav, loc, scale)) return;
                att.transform.rotation *= Quaternion.Euler(0f, yawDeg, 0f);
                int gunIdx = slot / 2;
                float gunFlashAge = bat.FlashAge - gunIdx * 0.055f;
                float recoil = gunFlashAge >= 0f && gunFlashAge < 0.48f
                    ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(gunFlashAge / 0.44f)) * (u.Weapon == RtsWeaponClass.HongyiHeavyCannon ? 0.52f : 0.36f)
                    : 0f;
                att.transform.position -= att.transform.forward * (recoil * scale);
                att.SetActive(true);

                if (fl)
                {
                    bool showFlash = gunFlashAge >= 0f && gunFlashAge < 0.19f;
                    fl.SetActive(showFlash);
                    if (showFlash)
                    {
                        bool isMortar = u.Weapon == RtsWeaponClass.HowitzerMortar;
                        Vector3 localMuzzle = isMortar ? new Vector3(0f, 1.08f, 0.62f)
                            : u.Weapon == RtsWeaponClass.HongyiHeavyCannon ? new Vector3(0f, 0.90f, 1.92f)
                            : new Vector3(0f, 0.78f, 1.56f);
                        var muzzleW = att.transform.TransformPoint(localMuzzle);
                        var flashRot = att.transform.rotation * (isMortar ? Quaternion.Euler(-45f, 0f, 0f) : Quaternion.identity);
                        fl.transform.SetPositionAndRotation(muzzleW, flashRot);
                        float fScale = u.Weapon == RtsWeaponClass.HongyiHeavyCannon ? 1.55f : 1.25f;
                        fl.transform.localScale = Vector3.one * (scale * fScale);
                    }
                }
                return;
            }

            // A reduced formation has fewer pike files. Resolve from the
            // current slot as casualties and formation changes move men.
            if(u.Weapon==RtsWeaponClass.MatchlockTercio)
            {
                var filter=rv.WeaponFilters[slot];
                var selected=isPikeSlot?tercioPikeMesh:matchlockForkMesh;
                if(filter.sharedMesh!=selected)filter.sharedMesh=selected;
            }
            att.SetActive(true);
            bool isCav = u.Arm == RtsArmType.Cavalry;
            bool loading=u.Action is RtsUnitAction.Reloading or RtsUnitAction.CaracoleWheelBack;
            bool aim=u.Action is RtsUnitAction.Aiming or RtsUnitAction.VolleyFire or RtsUnitAction.Bracing;
            Vector3 handOffset = isCav ? new Vector3(.156f,1.598f,.172f)
                : isPikeSlot ? new Vector3(.16f,1.08f,.14f)
                : aim ? new Vector3(.135f,1.316f,.25f) : new Vector3(.17f,1.08f,.19f);

            float pitchDeg = 0f;
            bool isFiringThisSlot = false;

            if (isPikeSlot)
            {
                // Bristling Tercio Pike Forest: pitched forward at 14° when bracing/melee, angled sharply skyward (-66°) on the march!
                bool leveled = u.Action is RtsUnitAction.Bracing or RtsUnitAction.Melee or RtsUnitAction.Charging || rank == 0;
                pitchDeg = leveled ? (rank == 0 ? 10f : -16f) : (-64f + (rank * 8f));
            }
            else
            {
                // Firearm posture choreography: Level Aim / Fire-by-Rank Reload Tilt / Bayonet Charge Thrust!
                bool rankActive = u.ActiveFiringRank < 0 || u.ActiveFiringRank == rank;
                bool platActive = u.ActivePlatoon < 0 || u.ActivePlatoon == platoon;
                float slotFlashAge = u.VolleyFlashAge - ((slot % 5) * 0.015f);

                if (u.Action is RtsUnitAction.BayonetAssault or RtsUnitAction.Melee)
                {
                    // Lowered bayonet thrust / handgonne war-club swing!
                    float thrust = Mathf.Sin(Sim.Elapsed * 7.5f + slot * 1.1f) * 14f;
                    pitchDeg = 14f + thrust;
                }
                else if (u.Action == RtsUnitAction.VolleyFire || (slotFlashAge >= 0f && slotFlashAge < 0.22f))
                {
                    if (rankActive && platActive)
                    {
                        isFiringThisSlot = slotFlashAge >= 0f && slotFlashAge < 0.16f;
                        pitchDeg = isFiringThisSlot ? -8f : 0f; // Crisp recoil kick upward on discharge!
                    }
                    else
                    {
                        // Non-firing ranks either hold ready or tilt musket upward to ram powder!
                        pitchDeg = rank == 2 ? -54f : -18f;
                    }
                }
                else if (u.Action == RtsUnitAction.Reloading || u.Action == RtsUnitAction.CaracoleWheelBack)
                {
                    // Tilt musket barrel upward while ramming charge & priming pan!
                    pitchDeg = -52f + Mathf.Sin(Sim.Elapsed * 4.2f + slot) * 7f;
                }
                else if (u.Action == RtsUnitAction.Marching || u.Action == RtsUnitAction.CaracoleAdvance)
                {
                    // "Shoulder Arms!" crisp marching carry angle
                    pitchDeg = -38f;
                }
                else
                {
                    // Aiming / Bracing: horizontal leveled barrel!
                    pitchDeg = 0f;
                }
            }

            if(isFiringThisSlot)handOffset.z-=.063f;
            var localRotation=Quaternion.Euler(pitchDeg,0,0);
            if(!isCav)
            {
                var actor=rv.Soldiers[slot];
                var support=localRotation*new Vector3(0,.016f,loading?.285f:.218f);
                actor.GripFieldWeapon(handOffset,handOffset+support);
                handOffset.y-=actor.FiringDrop;
            }
            Vector3 worldHand = soldierTransform.TransformPoint(handOffset);
            Quaternion weaponRot = soldierTransform.rotation * localRotation;
            att.transform.SetPositionAndRotation(worldHand, weaponRot);
            att.transform.localScale = Vector3.one * (scale * 1.05f);

            if (fl)
            {
                fl.SetActive(isFiringThisSlot);
                if (isFiringThisSlot)
                {
                    float muzzleZ = u.Weapon switch
                    {
                        RtsWeaponClass.CaracolePistolier => .84f,
                        RtsWeaponClass.FlintlockLine or RtsWeaponClass.RifleSkirmisher => 1.08f,
                        RtsWeaponClass.OrientalHandgonne => .68f,
                        _=>1.18f
                    };
                    Vector3 muzzlePos = att.transform.TransformPoint(new Vector3(0f, 0.055f, muzzleZ));
                    fl.transform.SetPositionAndRotation(muzzlePos, weaponRot);
                    fl.transform.localScale = Vector3.one * (scale * (u.Weapon == RtsWeaponClass.OrientalHandgonne ? 0.78f : 0.56f));
                }
            }
        }

        void UpdateFieldDefenseVisual(RegimentVisual rv, RtsUnit u, FlatScrollNavigator nav, Vector2 fwd, float yaw)
        {
            if (!rv.FieldDefenseGo) return;
            bool show = u.IsAlive && u.Action != RtsUnitAction.Routing
                && (u.IsHeavyArtillery || u.HasWarWagon || (u.HasPalisade && u.Action != RtsUnitAction.Marching));
            rv.FieldDefenseGo.SetActive(show);
            if (!show) return;

            float frontDist = u.IsHeavyArtillery ? 1.55f : (u.HasWarWagon ? 2.25f : 2.05f);
            var dLoc = OffsetMetres(u.X + fwd.x * frontDist, u.Z + fwd.y * frontDist);
            if (!TownDemoView.Place(rv.FieldDefenseGo.transform, nav, dLoc, scale)) return;
            rv.FieldDefenseGo.transform.rotation *= Quaternion.Euler(0f, yaw, 0f);
            if (u.IsHeavyArtillery && u.GunCount >= 3)
                rv.FieldDefenseGo.transform.localScale = new Vector3(2.10f, 0.92f, 0.92f) * scale;
            else if (u.HasWarWagon)
                rv.FieldDefenseGo.transform.localScale = new Vector3(1.12f, 0.88f, 0.88f) * scale;
            else if (u.HasPalisade)
                rv.FieldDefenseGo.transform.localScale = new Vector3(0.95f, 0.82f, 0.82f) * scale;
        }

        void DrawGunpowderSmokeBanks(FlatScrollNavigator nav)
        {
            int used = 0;
            for (int i = 0; i < Sim.SmokeClouds.Count; i++)
            {
                var c = Sim.SmokeClouds[i];
                if (c.Age >= c.Lifetime) continue;
                var loc = OffsetMetres(c.X, c.Z);
                if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;

                var go = TakePooled(gpSmokePool, used++, smokeMesh, "硝烟云团", gunpowderSmokeMat);
                go.transform.position = ground + rot * Vector3.up * (c.Y * scale);
                go.transform.rotation = rot * Quaternion.Euler(0f, c.Id * 53f + c.Age * 14f, 0f);
                go.transform.localScale = new Vector3(c.Radius * 1.15f, c.Radius * 0.78f, c.Radius * 1.15f) * scale;

                float u = Mathf.Clamp01(c.Age / Mathf.Max(0.05f, c.Lifetime));
                float fadeIn = Mathf.Clamp01(u / 0.14f);
                float fadeOut = 1f - Mathf.SmoothStep(0.32f, 1f, u);
                float alpha = fadeIn * fadeOut * (c.IsDarkBlast ? 0.72f : 0.56f);

                Color tint = c.IsDarkBlast
                    ? new Color(0.36f, 0.34f, 0.32f, alpha)
                    : new Color(0.93f, 0.93f, 0.90f, alpha);
                var mr = go.GetComponent<MeshRenderer>();
                smokeMpb.Clear();
                smokeMpb.SetColor(TintProp, tint);
                smokeMpb.SetFloat(WarmCoreProp, c.WarmGlow);
                mr.SetPropertyBlock(smokeMpb);
                go.SetActive(true);
            }
            for (int i = used; i < gpSmokePool.Count; i++) gpSmokePool[i].SetActive(false);
        }

        void DrawGroundMarks(FlatScrollNavigator nav)
        {
            int used = 0;
            for (int i = 0; i < Sim.GroundMarks.Count; i++)
            {
                var m = Sim.GroundMarks[i];
                // The simulation tracks casualty density independently. The
                // existing occupied files own the visible bodies and gear.
                if(m.Kind==RtsGroundMarkKind.FallenCasualty)continue;
                var loc = OffsetMetres(m.X, m.Z);
                if (!nav.TryTownSurface(loc, out var ground, out var rot)) continue;
                Mesh mesh=m.Kind==RtsGroundMarkKind.Crater?craterMesh:gougeMesh;
                var go = TakePooled(groundMarkPool, used++, mesh, "战地痕迹", groundMat);
                go.transform.position = ground + rot * Vector3.up * (0.015f * scale);
                go.transform.rotation = rot * Quaternion.Euler(0f, m.YawDeg, 0f);
                go.transform.localScale = Vector3.one * (scale * m.Scale);
                go.SetActive(true);
            }
            for (int i = used; i < groundMarkPool.Count; i++) groundMarkPool[i].SetActive(false);
        }

        void DisposeGunpowderAssets()
        {
            void Kill(ref Mesh m) { if (m) { UnityEngine.Object.Destroy(m); m = null; } }
            Kill(ref flintlockMesh); Kill(ref matchlockForkMesh); Kill(ref matchlockPlainMesh);
            Kill(ref handgonneMesh); Kill(ref tercioPikeMesh); Kill(ref carbineMesh);
            Kill(ref fieldCannonMesh); Kill(ref hongyiCannonMesh); Kill(ref folangjiCannonMesh); Kill(ref mortarMesh);
            Kill(ref palisadeMesh); Kill(ref warWagonMesh); Kill(ref gabionMesh);
            Kill(ref musketTracerMesh); Kill(ref canisterPelletMesh); Kill(ref explosiveShellMesh);
            Kill(ref explosionRingMesh); Kill(ref craterMesh); Kill(ref gougeMesh);
        }
    }
}
