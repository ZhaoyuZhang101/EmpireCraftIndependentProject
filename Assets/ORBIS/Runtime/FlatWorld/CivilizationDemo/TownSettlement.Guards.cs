using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    // Values are written in the town work payload.
    public enum TownGuardRole : byte { Civilian, Infantry, Archer, Cavalry, Artillery }

    internal sealed partial class TownSettlement
    {
        internal sealed partial class Resident
        {
            internal TownGuardRole GuardRole;
            internal bool AtPost;
            internal int PostAttempt;
            internal int WatchGate => (Index + PostAttempt / 4) % TownFortifications.Sides;
            internal Vector2 GuardPost;
            internal bool NightShift;
        }

        internal static string RoleName(TownGuardRole role) => role switch
        {
            TownGuardRole.Infantry => "步兵",
            TownGuardRole.Archer => "弓兵",
            TownGuardRole.Cavalry => "骑兵",
            TownGuardRole.Artillery => "火炮兵",
            _ => "市民"
        };

        internal bool CanEquip(TownGuardRole role)
        {
            if (role <= TownGuardRole.Archer) return true;
            if (role > TownGuardRole.Artillery || Site?.City?.Realm == null) return false;
            string culture = TechnologySystem.GetCultureOf(Site.City.Realm);
            if (string.IsNullOrEmpty(culture) || !TechnologySystem.IsActiveFor(culture)) return false;
            return role == TownGuardRole.Cavalry ? TechnologySystem.HasTech(culture, "ironworking") :
                TechnologySystem.HasTech(culture, "gunpowder") || TechnologySystem.HasTech(culture, CorpsArmSystem.HeavyCannonTech);
        }

        // The paid garrison supplies the initial watch in a founded city. Manual
        // assignments move existing citizens between jobs, never adding army strength.
        TownGuardRole InitialGuardRole(int index)
        {
            if (Village || Site?.City == null || index % 5 != 1 || index / 5 >= Site.City.Warriors()) return TownGuardRole.Civilian;
            if (index == 1) return TownGuardRole.Infantry;
            if (index == 6) return CanEquip(TownGuardRole.Cavalry) ? TownGuardRole.Cavalry : TownGuardRole.Archer;
            return CanEquip(TownGuardRole.Artillery) ? TownGuardRole.Artillery : TownGuardRole.Archer;
        }

        internal bool AssignGuard(int index, TownGuardRole role)
        {
            if ((uint)index >= People.Length || !CanEquip(role)) return false;
            var person = People[index];
            if (person.GuardRole == role) return false;
            if (person.GuardRole == TownGuardRole.Civilian && role != TownGuardRole.Civilian)
            {
                int day = 0, night = 0;
                foreach (var member in People)
                    if (member.GuardRole != TownGuardRole.Civilian) { if (member.NightShift) night++; else day++; }
                person.NightShift = day > night;
            }
            if (role == TownGuardRole.Civilian) person.NightShift = false;
            person.GuardRole = role;
            person.AtPost = false;
            person.PostAttempt = 0;
            person.WallSection = -1;
            person.AtWall = person.Walking = false;
            ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            person.Remaining = .5f;
            return true;
        }

        internal bool ChangeWatchShift(int index)
        {
            if ((uint)index >= People.Length || People[index].GuardRole == TownGuardRole.Civilian) return false;
            var person = People[index];
            person.NightShift = !person.NightShift;
            person.AtPost = false;
            ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            return true;
        }

        bool OnWatch(Resident person) => person.GuardRole != TownGuardRole.Civilian && IsNight == person.NightShift;

        // A guard stands beside the portal on the town side. Surveyed footprints can
        // obstruct a particular flank, so test alternatives with the resident A* budget.
        Vector2 PostCandidate(Resident person)
        {
            int attempt = person.PostAttempt;
            var gate = FortificationLayout.Sections[TownFortifications.GateSection(person.WatchGate)];
            float flank = ((person.Index / 4 + attempt) % 2 == 0 ? 1f : -1f) *
                (TownFortifications.PortalHalf + 1f + (person.Index >= 8 ? 1.45f : 0f));
            float clearance = person.GuardRole == TownGuardRole.Artillery ? 2.15f : person.GuardRole == TownGuardRole.Cavalry ? 1.75f : 1.45f;
            float depth = clearance + (attempt % 4 < 2 ? 0 : 1.35f);
            return gate.Center + gate.Inward * depth + gate.Tangent * flank;
        }

        void Watch(Resident person, float dt, bool firstNight)
        {
            if (!person.Carrying.IsEmpty)
            {
                if (person.Task != Activity.Unload) ChangeWork(person, Activity.Unload);
                Unload(person, dt);
                return;
            }
            if (!OnWatch(person))
            {
                person.AtPost = false;
                ReturnHome(person, dt, firstNight);
                return;
            }
            if (person.Task != Activity.Guard)
            {
                ChangeWork(person, Activity.Guard);
                person.AtPost = false;
                person.RouteRetry = 0;
            }
            if (person.AtPost && (person.Position - person.GuardPost).sqrMagnitude < .0025f) return;
            person.AtPost = false;
            if (!person.HasGoal)
            {
                person.RouteRetry -= dt;
                if (person.RouteRetry > 0 || navigation == null || !navigation.CanRequestResidentPath) return;
                Vector2 post = PostCandidate(person);
                bool occupied = false;
                foreach (var other in People)
                {
                    if (other == person || other.Task != Activity.Guard || (!other.AtPost && !other.HasGoal)) continue;
                    if ((post - other.GuardPost).sqrMagnitude < 1.25f * 1.25f) { occupied = true; break; }
                }
                if (occupied || !navigation.TryFindLocal(this, person.Position, post, out var path))
                {
                    person.PostAttempt = (person.PostAttempt + 1) % (TownFortifications.Sides * 4);
                    person.RouteRetry = .23f;
                    return;
                }
                person.GuardPost = person.RouteGoal = post;
                person.Route = path; person.Waypoint = 0; person.HasGoal = true;
            }
            if (Travel(person, person.GuardPost, dt))
            {
                person.Facing = -FortificationLayout.Sections[TownFortifications.GateSection(person.WatchGate)].Inward;
                person.Walking = false;
                person.AtPost = true;
            }
        }
    }
}
