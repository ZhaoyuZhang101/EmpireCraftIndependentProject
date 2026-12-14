using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        sealed class NotableMemberActor
        {
            public NotableFamilyGroup Group;
            public NotableFamilyMember Member;
            public HanTownVillager Actor;
            public TownBuildingShadows.Caster Shadow;
            public int MemberIndex;
            public Vector2 LocalPos;
            public bool LocalActive;
        }

        List<NotableFamilyGroup> notableFamilies = new List<NotableFamilyGroup>();
        readonly List<NotableMemberActor> notableActors = new List<NotableMemberActor>();
        int notableMonth = -1;
        int notableChange, notableLivesChange;
        readonly HashSet<int> displayedKin=new HashSet<int>();
        readonly Vector2[] notablePos=new Vector2[20]; // four families of five, never allocate on camera ticks
        readonly bool[] notableWalk=new bool[20], notableActive=new bool[20];
        readonly float[] notableYaw=new float[20];
        float notableClock;

        internal IReadOnlyList<NotableFamilyGroup> NotableFamilies => notableFamilies;
        internal int NotableActorCount => notableActors.Count;

        void RefreshNotableFamilies(FlatScrollNavigator nav, bool running, TownBuildingShadows shadows)
        {
            if (!InDetail || Site.Village || Site.City == null || !Site.City.Alive || Site.City.World == null || people == null)
            {
                if (notableActors.Count > 0) ReleaseNotableFamilies();
                return;
            }

            var world = Site.City.World;
            if (notableMonth != world.Month || notableChange != world.Residents.Revision(Site.City) || notableLivesChange != world.Lives.Revision)
                RebuildNotableFamilies(world);

            if (running) notableClock += Time.deltaTime;

            Array.Clear(notableActive,0,notableActors.Count);

            for (int i = 0; i < notableActors.Count; i++)
            {
                var item = notableActors[i];
                item.LocalActive = false;
                if (!item.Actor || item.Member == null) continue;

                // Royal monarch himself is already rendered by TownDemoView.Palace.cs (royalActor),
                // so skip duplicating the monarch while placing his Empress, Consorts & Princes right beside him!
                if (IsCapitalSeat && item.Group.Standing == NotableStandingKind.Royal && item.Member.IsHead && royalActor != null)
                {
                    if (item.Actor.gameObject.activeSelf) item.Actor.gameObject.SetActive(false);
                    continue;
                }

                int wantOutfit = builtModern ? HanTownVillager.ModernOutfitFor(
                    item.Member.IsChild ? TownProfession.Child : TownProfession.Scholar, item.MemberIndex + item.Group.GroupIndex * 3) : 0;
                if (item.Actor.ModernOutfit != wantOutfit) item.Actor.SetModernOutfit(wantOutfit);

                ComputeFamilyMemberPose(item.Group, item.MemberIndex, notableClock, out notablePos[i], out notableWalk[i], out notableYaw[i]);
                notableActive[i] = true;
            }

            // Deterministic personal-space separation across ALL notable family members & the monarch so nobody ever clips!
            const float minVipSep = 0.92f;
            const float minVipSepSq = minVipSep * minVipSep;
            for (int iter = 0; iter < 6; iter++)
            {
                for (int i = 0; i < notableActors.Count; i++)
                {
                    if (!notableActive[i]) continue;
                    if (royalLocalActive)
                    {
                        Vector2 d = notablePos[i] - royalLocalPos;
                        float dSq = d.sqrMagnitude;
                        if (dSq < minVipSepSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 n = dist > 1e-3f ? d / dist : new Vector2(-1f, -0.2f).normalized;
                            notablePos[i] += n * (minVipSep - dist);
                        }
                    }
                    for (int j = i + 1; j < notableActors.Count; j++)
                    {
                        if (!notableActive[j]) continue;
                        Vector2 d = notablePos[i] - notablePos[j];
                        float dSq = d.sqrMagnitude;
                        if (dSq >= minVipSepSq) continue;
                        float dist = Mathf.Sqrt(dSq);
                        Vector2 n = dist > 1e-3f ? d / dist : new Vector2(Mathf.Cos(i * 1.7f + j), Mathf.Sin(i * 1.7f + j));
                        float push = (minVipSep - dist) * 0.52f;
                        notablePos[i] += n * push;
                        notablePos[j] -= n * push;
                    }
                }
            }

            for (int i = 0; i < notableActors.Count; i++)
            {
                if (!notableActive[i]) continue;
                var item = notableActors[i];
                item.LocalPos = notablePos[i];
                var loc = Site.Offset(notablePos[i]);
                // Children keep the family's 1.08 footing scale: the rig itself reshapes them with child proportions.
                float memberScale = Site.Scale * 1.08f;
                if (!Place(item.Actor.transform, nav, loc, memberScale)) continue;
                item.LocalActive = true;

                var north = item.Actor.transform.forward;
                item.Actor.transform.rotation *= Quaternion.Euler(0f, notableYaw[i], 0f);
                // Little ones scamper (run) to keep up with the adults' stroll.
                item.Actor.SetMotion(running && notableWalk[i] ? (item.Member.IsChild ? 1.45f : 0.65f) : 0f, false);
                var radial = GeographicUp(loc);
                item.Actor.SetMapFooting(nav.IsAtlas ? radial : Vector3.zero, nav.IsAtlas ? north : Vector3.zero);
                shadows.DrawResident(ref item.Shadow, item.Actor, radial);
            }
        }

        void RebuildNotableFamilies(EmpireWorld world)
        {
            ReleaseNotableFamilies();
            notableMonth = world.Month;
            notableChange=world.Residents.Revision(Site.City);
            notableLivesChange=world.Lives.Revision;
            notableFamilies = CityNotableFamilyRegistry.Collect(world, Site.City, maxFamilies: 4, maxMembersPerFamily: 5);

            for (int gi = 0; gi < notableFamilies.Count; gi++)
            {
                var g = notableFamilies[gi];
                for (int mi = 0; mi < g.Members.Count; mi++)
                {
                    var m = g.Members[mi];
                    displayedKin.Add(m.PersonId);
                    var key=world.Lives.Appearance(world.PersonByKey(m.PersonId));
                    int look=unchecked((int)(key & 0x1fffffff) * 2 + (m.Female ? 1 : 0));
                    var actor = HanTownVillager.Create(people, look, Site.Family, unchecked((int)key));
                    actor.name = $"名望 · {g.HouseholdTitle} · {m.KinshipTitle} {m.Name}";
                    actor.SetGuardRole(TownGuardRole.Civilian);
                    // Life stage & dress: children get child proportions; heads of household dress as scholars/merchants.
                    var job = m.IsChild ? TownProfession.Child
                        : (mi == 0 ? ((gi & 1) == 0 ? TownProfession.Scholar : TownProfession.Merchant) : TownProfession.Commoner);
                    actor.SetLife(job, m.IsChild ? HanTownVillager.AgeClassFor(m.Age) : 0);
                    notableActors.Add(new NotableMemberActor
                    {
                        Group = g,
                        Member = m,
                        Actor = actor,
                        MemberIndex = mi
                    });
                }
            }
        }

        void ComputeFamilyMemberPose(NotableFamilyGroup group, int memberIdx, float clock,
            out Vector2 pos, out bool walking, out float yawDeg)
        {
            if (group.Standing == NotableStandingKind.Royal && IsCapitalSeat)
            {
                // Royal Family strolls right alongside the Monarch across the Palace Forecourt with clean >=1.0m personal spacing!
                float walkT = Mathf.Repeat(royalWalk, 14f);
                float turn = walkT < 7f ? Mathf.InverseLerp(3f, 6f, walkT) : 1f - Mathf.InverseLerp(10f, 13f, walkT);
                walking = (walkT > 3f && walkT < 6f) || (walkT > 10f && walkT < 13f);
                yawDeg = walking ? (walkT < 7f ? 90f : -90f) : 180f;
                Vector2 monarchBase = Town.Lots[Town.HallLotIndex].Position + new Vector2(Mathf.Lerp(2.74f, 3.86f, turn), builtModern ? -3.20f : -4.60f);
                Vector2 rel = memberIdx switch
                {
                    1 => new Vector2(-1.12f, -0.08f),
                    2 => new Vector2(-0.56f, -1.10f),
                    3 => new Vector2(0.62f, -1.08f),
                    _ => new Vector2(-1.78f, -1.06f)
                };
                pos = monarchBase + rel;
                return;
            }

            // Other VIP Families stroll cleanly around their OWN distinct home courtyard (never piling all 4 families onto Lots[0]!)
            int homeIdx = FindLotForFamily(group);
            Vector2 homeAnchor = homeIdx >= 0 && homeIdx < Town.Lots.Length
                ? TownSettlement.Door(Town.Lots[homeIdx], 2)
                : new Vector2((group.GroupIndex - 1.5f) * 4.5f, -3.5f);
            // Offset each non-royal family onto a distinct quiet courtyard stroll lane away from the Palace Gate
            Vector2 strollDelta = group.GroupIndex switch
            {
                0 => new Vector2(2.6f, 0.2f),
                1 => new Vector2(-2.6f, 0.2f),
                2 => new Vector2(2.2f, -0.3f),
                _ => new Vector2(-2.2f, -0.3f)
            };
            Vector2 strollTarget = homeAnchor + strollDelta;

            float period = 16f + group.GroupIndex * 3.5f;
            float phase = Mathf.Repeat(clock + group.GroupIndex * 4.2f, period);
            float leg = phase < period * 0.5f
                ? Mathf.InverseLerp(2.5f, period * 0.42f, phase)
                : 1f - Mathf.InverseLerp(period * 0.56f, period * 0.92f, phase);
            walking = (phase > 2.5f && phase < period * 0.42f) || (phase > period * 0.56f && phase < period * 0.92f);
            Vector2 headPos = Vector2.Lerp(homeAnchor, strollTarget, leg);
            Vector2 dir = (strollTarget - homeAnchor);
            if (phase >= period * 0.5f) dir = -dir;
            yawDeg = dir.sqrMagnitude > 1e-4f ? Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg : 180f;

            // Family walks in a clean, non-overlapping formation (>= 1.0m personal space between every member!)
            Vector2 forward = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.down;
            Vector2 right = new Vector2(forward.y, -forward.x);
            Vector2 offset = memberIdx switch
            {
                0 => Vector2.zero,
                1 => right * 1.05f - forward * 0.14f,
                2 => -right * 1.00f - forward * 0.98f,
                3 => right * 1.00f - forward * 1.08f,
                _ => -forward * 1.95f
            };
            pos = headPos + offset;
        }

        int FindLotForFamily(NotableFamilyGroup group)
        {
            if (group.Standing == NotableStandingKind.Royal) return 0;
            int completed = Math.Min(Town.Completed, Town.Lots.Length);
            if (completed <= 1) return 0;
            // Assign each non-royal VIP family a distinct completed building lot across the city so families never pile together!
            int slot = Math.Max(0, group.GroupIndex + Math.Max(0, group.PreferredLotIndex - 1));
            int cottageCount = 0;
            for (int i = 1; i < completed; i++)
                if (Town.Lots[i].Kind == TownBuildingKind.Cottage) cottageCount++;
            if (cottageCount > 0 && slot < cottageCount)
            {
                int seen = 0;
                for (int i = 1; i < completed; i++)
                {
                    if (Town.Lots[i].Kind == TownBuildingKind.Cottage)
                    {
                        if (seen == slot) return i;
                        seen++;
                    }
                }
            }
            return 1 + (slot % (completed - 1));
        }

        internal void PinNotableFamilies(Camera camera, TownDemoHud hud)
        {
            if (!InDetail || !camera || hud == null) return;

            // Pin each VIP family head with a clean household badge (Monarch already pinned by PinMonarch; enhance with family count!)
            for (int gi = 0; gi < notableFamilies.Count; gi++)
            {
                var g = notableFamilies[gi];
                Transform anchor = null;
                if (g.Standing == NotableStandingKind.Royal && IsCapitalSeat && royalActor && royalActor.gameObject.activeInHierarchy)
                {
                    // Show a crisp royal family companion tag beside the palace if family has >1 member
                    if (g.Members.Count > 1)
                    {
                        for (int i = 0; i < notableActors.Count; i++)
                            if (notableActors[i].Group == g && notableActors[i].MemberIndex == 1 &&
                                notableActors[i].Actor && notableActors[i].Actor.gameObject.activeInHierarchy)
                            { anchor = notableActors[i].Actor.transform; break; }
                    }
                    if (anchor != null)
                    {
                        Vector3 pt = camera.WorldToScreenPoint(anchor.position + Vector3.up * (Site.Scale * 2.1f));
                        if (pt.z > 0f && camera.pixelRect.Contains(pt))
                            hud.Pin(false, $"{g.HouseholdTitle} · {g.Members.Count}口同行\n点击宫殿入朝观政", pt, -26f);
                    }
                    continue;
                }

                for (int i = 0; i < notableActors.Count; i++)
                {
                    if (notableActors[i].Group == g && notableActors[i].MemberIndex == 0 &&
                        notableActors[i].Actor && notableActors[i].Actor.gameObject.activeInHierarchy)
                    {
                        anchor = notableActors[i].Actor.transform;
                        break;
                    }
                }
                if (!anchor) continue;
                Vector3 scr = camera.WorldToScreenPoint(anchor.position + Vector3.up * (Site.Scale * 2.1f));
                if (scr.z > 0f && camera.pixelRect.Contains(scr))
                    hud.Pin(false, g.FamilyBadge, scr, -22f);
            }
        }

        internal bool TryHitNotableFamilyMember(Camera camera, Vector2 screen, out TownPersonRef personRef, out NotableFamilyMember member, bool exactOnly = false)
        {
            personRef = default;
            member = null;
            if (!InDetail || !camera || notableActors.Count == 0) return false;

            float bestDist = exactOnly ? 0f : 28f;
            var ray = camera.ScreenPointToRay(screen);
            for (int i = 0; i < notableActors.Count; i++)
            {
                var item = notableActors[i];
                if (!item.Actor || !item.Actor.gameObject.activeInHierarchy || item.Member == null || item.Member.PersonId < 0) continue;
                var t = item.Actor.transform;
                var bounds = item.Actor.LocalModelBounds;
                var localRay = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformVector(ray.direction).normalized);
                if (bounds.IntersectRay(localRay))
                {
                    personRef = TownPersonRef.Recorded(item.Member.PersonId);
                    member = item.Member;
                    return true;
                }
                if (exactOnly) continue;
                Vector3 center = camera.WorldToScreenPoint(t.TransformPoint(bounds.center));
                if (center.z <= 0f) continue;
                float d = Vector2.Distance(screen, new Vector2(center.x, center.y));
                if (d < bestDist)
                {
                    bestDist = d;
                    personRef = TownPersonRef.Recorded(item.Member.PersonId);
                    member = item.Member;
                }
            }
            return personRef.IsValid;
        }

        internal bool TryFindNotableMember(int personId, out NotableFamilyGroup group, out NotableFamilyMember member)
        {
            for (int i = 0; i < notableFamilies.Count; i++)
            {
                var g = notableFamilies[i];
                for (int j = 0; j < g.Members.Count; j++)
                {
                    if (g.Members[j].PersonId == personId)
                    {
                        group = g;
                        member = g.Members[j];
                        return true;
                    }
                }
            }
            group = null;
            member = null;
            return false;
        }

        /// <summary>
        /// Raycasts every completed 3D building plot in the detailed town view so clicking ANY
        /// house, workshop, market, granary, watchtower, or hall opens its 3D cutaway interior!
        /// </summary>
        internal bool TryHitBuildingLot(Camera camera, Vector2 screen, out int lotIndex)
        {
            lotIndex = -1;
            if (!InDetail || !camera || plots == null) return false;
            var ray = camera.ScreenPointToRay(screen);
            float bestDepth = float.MaxValue;

            int count = Math.Min(Town.Completed, plots.Length);
            for (int i = 0; i < count; i++)
            {
                var plot = plots[i];
                if (plot == null || !plot.Placed || !plot.Detailed || !plot.Detailed.activeInHierarchy) continue;
                var renderers = plot.Detailed.GetComponentsInChildren<MeshRenderer>();
                for (int r = 0; r < renderers.Length; r++)
                {
                    var mr = renderers[r];
                    if (!mr || !mr.enabled) continue;
                    if (mr.bounds.IntersectRay(ray, out float dist) && dist >= 0f && dist < bestDepth)
                    {
                        bestDepth = dist;
                        lotIndex = i;
                    }
                }
            }
            return lotIndex >= 0;
        }

        internal BuildingInteriorSnapshot BuildBuildingInteriorSnapshot(int lotIndex)
        {
            if (lotIndex < 0 || lotIndex >= Town.Lots.Length) return null;
            var lot = Town.Lots[lotIndex];
            var kind = MapBuildingKind(lot.Kind);

            // Gather real local settlement workers & registered street households as authentic indoor candidates!
            var locals = new List<BuildingLocalCandidate>();
            if (Town.People != null)
            {
                for (int i = 0; i < Town.People.Length; i++)
                {
                    var r = Town.People[i];
                    if (r == null) continue;
                    var sp = Town.LocalRecord(r.SpouseIndex);
                    locals.Add(new BuildingLocalCandidate
                    {
                        LocalId = r.Index,
                        RecordedPersonId = -1,
                        Name = r.Name,
                        Trade = r.GuardRole == TownGuardRole.Civilian ? r.Trade : TownSettlement.RoleName(r.GuardRole),
                        Kinship = sp != null ? $"配偶 {sp.Name}" : "城中匠户",
                        Female = new TownResidentIdentity(Site.Key, r.Index).Female,
                        Age = r.Age,
                        Health = r.Health,
                        Satiety = r.Satiety,
                        CurrentTask = Town.Describe(r)
                    });
                }
            }
            for (int slot = 0; slot < 12; slot++)
            {
                var st = Town.StreetRecord(TownSettlement.MaxCrew + slot);
                if (st == null) continue;
                var sp = Town.StreetRecord(st.SpouseIndex);
                locals.Add(new BuildingLocalCandidate
                {
                    LocalId = st.Id,
                    RecordedPersonId = -1,
                    Name = st.Name,
                    Trade = st.Trade,
                    Kinship = sp != null ? $"配偶 {sp.Name}" : "里坊居民",
                    Female = st.Female,
                    Age = st.Age,
                    Health = st.Health,
                    Satiety = st.Satiety
                });
            }

            if (notableFamilies.Count == 0 && Site.City != null && Site.City.World != null)
                notableFamilies = CityNotableFamilyRegistry.Collect(Site.City.World, Site.City, maxFamilies: 4, maxMembersPerFamily: 5);

            return BuildingInteriorBuilder.Build(
                Site.City?.World, Site.City, lotIndex, kind, lot.Name,
                Site.ArchitectureFamily, Site.Family, notableFamilies, locals, Town.IsNight);
        }

        static BuildingInteriorKind MapBuildingKind(TownBuildingKind kind) => kind switch
        {
            TownBuildingKind.Cottage => BuildingInteriorKind.Cottage,
            TownBuildingKind.Workshop => BuildingInteriorKind.Workshop,
            TownBuildingKind.Market => BuildingInteriorKind.Market,
            TownBuildingKind.Granary => BuildingInteriorKind.Granary,
            TownBuildingKind.Watchtower => BuildingInteriorKind.Watchtower,
            _ => BuildingInteriorKind.Hall
        };

        void ReleaseNotableFamilies()
        {
            for (int i = 0; i < notableActors.Count; i++)
                if (notableActors[i].Actor)
                {
                    notableActors[i].Actor.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(notableActors[i].Actor.gameObject);
                }
            notableActors.Clear();
            notableFamilies.Clear();
            notableMonth = -1;
            displayedKin.Clear();
        }
    }
}
