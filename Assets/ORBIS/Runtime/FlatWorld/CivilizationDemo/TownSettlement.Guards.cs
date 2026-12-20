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
            internal int WatchGate => WallSide >= 0 ? WallSide : (Index + PostAttempt / 4) % TownFortifications.Sides;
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

        internal static bool IsFieldTroop(TownGuardRole role) => role is TownGuardRole.Archer or TownGuardRole.Cavalry or TownGuardRole.Artillery;

        static CorpsArmSystem.Arm CorpsArm(TownGuardRole role) => role switch
        {
            TownGuardRole.Archer => CorpsArmSystem.Arm.Archer,
            TownGuardRole.Cavalry => CorpsArmSystem.Arm.Cavalry,
            TownGuardRole.Artillery => CorpsArmSystem.Arm.Artillery,
            _ => CorpsArmSystem.Arm.Infantry
        };

        City RecruitingCity => Village ? null : Site?.City;
        internal CorpsSystem.RecruitQuote RecruitmentQuote(TownGuardRole role) => CorpsSystem.QuoteRecruit(RecruitingCity,CorpsArm(role));
        internal bool Recruit(TownGuardRole role) => IsFieldTroop(role) && CorpsSystem.TryRecruit(RecruitingCity,CorpsArm(role));
        internal int Recruited(TownGuardRole role)
        {
            if (role == TownGuardRole.Infantry && Site?.City!=null)
                return TownWallDefense.PresentInfantry(Site.City,Site.Key,Site.Tile);
            var city = RecruitingCity;
            if (city == null || role == TownGuardRole.Civilian || role > TownGuardRole.Artillery) return 0;
            int count = CorpsSystem.HomeMuster(city,CorpsArm(role));
            return role == TownGuardRole.Artillery ? (int)System.Math.Min(int.MaxValue,
                (long)count + CorpsSystem.HomeMuster(city,CorpsArmSystem.Arm.HeavyArtillery)) : count;
        }

        internal int Represented(TownGuardRole role)
        {
            int count = 0;
            foreach (var member in roster) if (member.GuardRole == role) count++;
            return count;
        }
        // Detached wall-training layouts have no campaign. A bound town
        // always needs an existing slot, including the regular infantry.
        internal bool CanEquip(TownGuardRole role) => role==TownGuardRole.Civilian ||
            role==TownGuardRole.Infantry && Site?.City==null ||
            (role==TownGuardRole.Infantry || IsFieldTroop(role)) && Represented(role)<Recruited(role);

        // The paid garrison supplies the initial watch in a founded city. Manual
        // assignments move existing citizens between jobs, never adding army strength.
        TownGuardRole InitialGuardRole(int index)
        {
            if (Site?.City == null || index % 5 != 1 || index / 5 >= Recruited(TownGuardRole.Infantry)) return TownGuardRole.Civilian;
            return TownGuardRole.Infantry;
        }

        internal bool AssignGuard(int index, TownGuardRole role)
        {
            if (role != TownGuardRole.Civilian && role != TownGuardRole.Infantry) return false;
            return AssignRole(index,role);
        }

        internal bool AssignFieldTroop(int index, TownGuardRole role) => IsFieldTroop(role) && AssignRole(index,role);

        bool AssignRole(int index, TownGuardRole role)
        {
            if (role!=TownGuardRole.Civilian) RefreshMilitaryAssignments(true);
            if ((uint)index >= People.Length || People[index].GuardRole == role || !CanEquip(role)) return false;
            var person = People[index];
            SetRole(person,role);
            return true;
        }

        void SetRole(Resident person, TownGuardRole role)
        {
            if (IsNight && (role == TownGuardRole.Infantry || person.GuardRole == TownGuardRole.Infantry))
                nightWatchFilled = true;
            LeaveBreach(person);
            if (!person.OnWallWalk) ReleaseWallPost(person);
            person.OrderedWallSection = -1;
            person.WallOrderFeedback = null;
            person.WallFighting = false;
            person.NightShift = false;
            if (role == TownGuardRole.Infantry)
            {
                int day = 0, night = 0;
                foreach (var member in roster)
                    if (member!=null && member.GuardRole == TownGuardRole.Infantry) { if (member.NightShift) night++; else day++; }
                person.NightShift = day > night;
            }
            person.GuardRole = role;
            person.AtPost = false;
            person.PostAttempt = 0;
            person.WallSection = -1;
            person.AtWall = person.Walking = false;
            ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            person.Remaining = .5f;
            PublishWallWatch();
        }

        // The standing field army may march or take losses while the town is on screen or away.
        // Keep the oldest active representatives first; parked identities remain in the same roster.
        double nextMilitaryReview;
        void RefreshMilitaryAssignments(bool force = false)
        {
            var world=Site?.City?.World;
            if (navigation==null || world==null || !ReferenceEquals(world,EmpireWorld.Current) || world.PendingPortedState!=null) return;
            double now=Time.realtimeSinceStartupAsDouble;
            // Named infantry share their roll with the visible street and
            // indoor guards. Reconcile them on the same frame as a withdrawal.
            bool reviewField = force || now >= nextMilitaryReview;
            if (reviewField) nextMilitaryReview = now + .50;
            int infantry = -1, archers = -1, cavalry = -1, artillery = -1;
            foreach (var person in roster)
            {
                if (person.GuardRole==TownGuardRole.Civilian || !reviewField && person.GuardRole!=TownGuardRole.Infantry) continue;
                bool Available(ref int remaining)
                {
                    if (remaining < 0) remaining = Recruited(person.GuardRole);
                    if (remaining == 0) return false;
                    remaining--;
                    return true;
                }
                bool keep = person.GuardRole switch {
                    TownGuardRole.Infantry => Available(ref infantry),
                    TownGuardRole.Archer => Available(ref archers),
                    TownGuardRole.Cavalry => Available(ref cavalry), TownGuardRole.Artillery => Available(ref artillery), _ => false
                };
                if (!keep) SetRole(person,TownGuardRole.Civilian);
            }
        }

        internal bool ChangeWatchShift(int index)
        {
            if ((uint)index >= People.Length || People[index].GuardRole != TownGuardRole.Infantry) return false;
            var person = People[index];
            person.NightShift = !person.NightShift;
            person.AtPost = false;
            ChangeWork(person, person.Carrying.IsEmpty ? Activity.Collect : Activity.Unload);
            return true;
        }

        bool OnWatch(Resident person) => person.GuardRole == TownGuardRole.Infantry && (WallContactActive || IsNight == person.NightShift);

        static Rect MilitaryFootprint(TownGuardRole role) => role switch
        {
            TownGuardRole.Cavalry => Rect.MinMaxRect(-.405f,-1.005f,.405f,1.025f),
            TownGuardRole.Artillery => Rect.MinMaxRect(-.375f,-.415f,.855f,1.535f),
            _ => Rect.MinMaxRect(-.22f,-.19f,.22f,.21f)
        };

        void Muster(Resident person, float dt, bool firstNight)
        {
            person.AtPost=false;
            if (!person.Carrying.IsEmpty)
            {
                if (person.Task != Activity.Unload) ChangeWork(person,Activity.Unload);
                Unload(person,dt);
                return;
            }
            if (IsNight) { ReturnHome(person,dt,firstNight); return; }
            if (person.Task != Activity.Muster) ChangeWork(person,Activity.Muster);
            if (person.WorkingAtSource)
            {
                if ((person.Position-person.WorkPoint).sqrMagnitude<.0025f &&
                    TryGetStrollArea(person.Destination,out var standing) && standing.Contains(person.Position)) return;
                person.WorkingAtSource=false;
            }
            if (!person.HasGoal)
            {
                person.RouteRetry -= dt;
                if (person.RouteRetry>0 || navigation==null || !navigation.CanRequestResidentPath) return;
                var preferred = person.GuardRole switch {
                    TownGuardRole.Cavalry=>TownBuildingKind.Granary, TownGuardRole.Artillery=>TownBuildingKind.Workshop, _=>TownBuildingKind.Hall
                };
                int first=0;
                for (int i=0;i<Completed;i++) if (Lots[i].Kind==preferred) { first=i; break; }
                int slot=person.Index+person.PostAttempt;
                for (int i=0;i<Completed;i++)
                {
                    int lot=(first+person.PostAttempt/3+i)%Completed;
                    if (!TryGetStrollArea(lot,out var yard)) continue;
                    var point=new Vector2(Mathf.Lerp(yard.xMin,yard.xMax,.25f+.25f*(slot%3)),
                        Mathf.Lerp(yard.yMin,yard.yMax,.30f+.40f*((slot/3)%2)));
                    // Troops face the street with the yard behind them. Check the cart or entire
                    // horse at its final position, including static store racks and future gates.
                    var shape=MilitaryFootprint(person.GuardRole);
                    var standing=new Rect(point-shape.max,shape.size);
                    if (!navigation.CanFormUp(this,standing)) continue;
                    bool occupied=false;
                    foreach (var other in People)
                    {
                        if (other==person || other.Task!=Activity.Muster || !other.HasGoal && !other.WorkingAtSource) continue;
                        var otherShape=MilitaryFootprint(other.GuardRole);
                        if (standing.Overlaps(new Rect(other.WorkPoint-otherShape.max,otherShape.size))) { occupied=true; break; }
                    }
                    if (occupied) continue;
                    if (StartTrip(person,Activity.Muster,point,0)) person.Destination=lot;
                    break;
                }
                if (!person.HasGoal) { person.PostAttempt=(person.PostAttempt+1)%(TownFortifications.Sides*4); person.RouteRetry=.55f; return; }
            }
            if (!person.HasGoal || !Travel(person,person.WorkPoint,dt)) return;
            person.WorkingAtSource=true;
            person.Walking=false;
            person.Facing=Vector2.down;
        }

        // A guard stands beside the portal on the town side. Surveyed footprints can
        // obstruct a particular flank, so test alternatives with the resident A* budget.
        Vector2 PostCandidate(Resident person)
        {
            int attempt = person.PostAttempt;
            var gate = FortificationLayout.Sections[TownFortifications.GateSection(person.WatchGate)];
            float flank = ((person.Index / 4 + attempt) % 2 == 0 ? 1f : -1f) *
                (TownFortifications.PortalHalf + 1f + (person.Index >= 8 ? 1.45f : 0f));
            float depth = 1.45f + (attempt % 4 < 2 ? 0 : 1.35f);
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
                if (person.WallSide >= 0) ReleaseWallPost(person);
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
            if (person.BreachPost >= 0) { HoldBreach(person, dt); return; }
            if (TryWallWatch(person, dt)) return;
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
