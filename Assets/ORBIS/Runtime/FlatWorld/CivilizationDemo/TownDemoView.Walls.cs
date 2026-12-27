using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        sealed class Opponent
        {
            internal HanTownVillager Actor;
            internal GameObject Ladder;
            internal TownBuildingShadows.Caster Shadow;
        }

        Opponent[] opponents;
        Transform encounterRoot;
        Mesh ladderMesh;
        string opponentFamily;
        float lastContactSeconds;
        int opponentSide = -1;
        bool training;

        internal bool TryHitWall(Camera camera, Vector2 screen, out int section)
        {
            section = -1;
            return InDetail && fortifications.HitWall(camera, screen, out section);
        }

        internal HanTownVillager WallOpponent(int slot)
        {
            if (opponents == null || (uint)slot >= opponents.Length) return null;
            var actor = opponents[slot]?.Actor;
            return actor && actor.gameObject.activeInHierarchy ? actor : null;
        }

        static Vector3 GeographicUp(PlanetLocation location)
        {
            var n = PlanetCoordinateSystem.SurfaceNormal(location);
            return new Vector3((float)n.X, (float)n.Y, (float)n.Z);
        }

        void SetFooting(Transform actor, Vector3 position, Quaternion frame)
        {
            Show(actor.gameObject, true);
            actor.SetPositionAndRotation(position, frame);
            actor.localScale = Vector3.one * Site.Scale;
        }

        int DrawWallOpponents(FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (!Town.WallContactActive || !Town.WallHasAssaultInfantry || Town.ActiveBreachSection >= 0)
            { ReleaseWallOpponents(); return 0; }
            int side = Town.WallContactSide;
            string family = (Town.WallDrillActive ? Site.Family : Town.WallEnemyFamily) ?? "Neutral";
            float seconds = Town.WallContactSeconds;
            if (opponents != null && (side != opponentSide || family != opponentFamily || training != Town.WallDrillActive ||
                seconds < lastContactSeconds)) ReleaseWallOpponents();
            int used = 0, ready = 0, left = Town.AvailableWallOpponents;
            foreach (var person in Town.People)
            {
                int slot = person.WallSlot;
                if (person.GuardRole != TownGuardRole.Infantry || person.WallSide != side || (uint)slot >= TownWallWalk.SlotsPerSide) continue;
                if ((Town.WallBreachMask & 1u << TownWallWalk.PostSection(side, slot)) != 0) continue;
                int bit = 1 << slot;
                if ((used & bit) != 0) continue;
                if(left--<=0)break;
                used |= bit;
                if (DrawOpponent(nav, shadows, person, family)) ready |= bit;
            }
            if (used == 0) { ReleaseWallOpponents(); return 0; }
            lastContactSeconds = seconds;
            if (opponents != null)
                for (int i = 0; i < opponents.Length; i++)
                    if ((used & 1 << i) == 0 && opponents[i] != null) RemoveOpponent(i);
            return ready;
        }

        bool DrawOpponent(FlatScrollNavigator nav, TownBuildingShadows shadows, TownSettlement.Resident defender,
            string family)
        {
            int side = defender.WallSide, slot = defender.WallSlot, index = TownWallWalk.PostSection(side, slot);
            int tier = Town.FortificationSectionTier(index);
            var section = Town.FortificationLayout.Sections[index];
            var edge = TownWallWalk.Lip(Town.Village, side, slot);
            var lip = new Vector2(edge.x, edge.z);
            var basePoint = lip - section.Inward * 1.0f;
            var baseLocation = Site.Offset(basePoint);
            if (tier < 1 || !fortifications.TryWallPoint(index, lip, edge.y + .10f, out var top, out var sectionFrame) ||
                !nav.TryTownSurface(baseLocation, out var baseGround, out var baseFrame))
            {
                if (opponents?[slot] != null)
                {
                    Show(opponents[slot].Actor.gameObject, false);
                    Show(opponents[slot].Ladder, false);
                }
                return false;
            }
            if (opponents == null)
            {
                opponents = new Opponent[TownWallWalk.SlotsPerSide];
                training = Town.WallDrillActive; opponentSide = side; opponentFamily = family;
                encounterRoot = Child(Root, training ? "城墙操练" : "城墙接敌");
                ladderMesh = TownArchitecture.WallEncounterLadder();
            }
            var pair = opponents[slot];
            if (pair == null)
            {
                var soldier = HanTownVillager.Create(encounterRoot, slot, family, Site.Key ^ 16567);
                soldier.SetGuardRole(TownGuardRole.Infantry);
                soldier.name = (training ? "操练伙伴 · " : "攻城步兵 · ") + soldier.CultureFamily;
                var ladder = TownArchitecture.FortModel(encounterRoot, "攀城梯", ladderMesh);
                TownArchitecture.SetBuildProgress(ladder, 1, GeographicUp(baseLocation));
                pair = opponents[slot] = new Opponent { Actor = soldier, Ladder = ladder };
            }
            float encounterSeconds = combatClock - defender.WallArrivalOffset;
            float age = TownWallEncounter.LocalSeconds(encounterSeconds, slot);
            Show(pair.Actor.gameObject, age >= 0);
            Show(pair.Ladder, age >= 0);
            if (age < 0) return false;
            WarmCombat();

            var baseWorld = baseGround + baseFrame * Vector3.up * (.025f * Site.Scale);
            var rail = top - baseWorld;
            var tangent = sectionFrame * new Vector3(section.Tangent.x, 0, section.Tangent.y);
            var railAxis = (rail / Site.Scale).normalized;
            var ladderFrame = Quaternion.LookRotation(Vector3.Cross(tangent, railAxis), railAxis);
            pair.Ladder.transform.SetPositionAndRotation(baseWorld, ladderFrame);
            pair.Ladder.transform.localScale = new Vector3(Site.Scale, rail.magnitude / TownArchitecture.LadderLength, Site.Scale);
            float climb = Mathf.Clamp01((age - TownWallEncounter.ApproachSeconds) / TownWallEncounter.ClimbSeconds);
            // Hold the last rung until the district confirms the exchange.
            // The fractional clock can reach the lip one frame before it does.
            bool atLip = TownWallEncounter.AtParapet(Town.WallEncounterSeconds(defender), slot);
            var facing = Quaternion.Euler(0, Bearing(section.Inward), 0);
            var actor = pair.Actor;
            // The rear boot stays on the last rung throughout the exchange.
            const float lastRung = 8.5f / 9f, bootOffset = .14f, climbingDepth = .225f;
            var stand = -section.Inward * bootOffset;
            Vector2 chart;
            Quaternion actorFrame;
            if (age < TownWallEncounter.ApproachSeconds)
            {
                float approach = Mathf.Clamp01(age / TownWallEncounter.ApproachSeconds);
                chart = basePoint + stand - section.Inward * (1.75f * (1 - approach));
                if (!Place(actor.transform, nav, Site.Offset(chart), Site.Scale)) return false;
                actorFrame = actor.transform.rotation;
                actor.transform.rotation *= facing;
                // Blend the last ground stride into the same tilted, scaled
                // first rung used by the climb. The ladder can be on a slope.
                float mount = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.84f, 1, approach));
                if (mount > 0)
                {
                    float scale = rail.magnitude / TownArchitecture.LadderLength;
                    var start = baseWorld - ladderFrame * Vector3.forward * (climbingDepth * scale);
                    var t = actor.transform;
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, start, mount), Quaternion.Slerp(t.rotation, ladderFrame, mount));
                    t.localScale = Vector3.one * Mathf.Lerp(Site.Scale, scale, mount);
                }
                actor.SetMarch(1, combatClock);
            }
            else
            {
                float along = climb * lastRung;
                chart = Vector2.Lerp(basePoint, lip, along) + stand;
                actorFrame = Quaternion.Slerp(baseFrame, sectionFrame, climb);
                float crest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.77f, 1, climb));
                // Hands and toe pads use the ladder's axes while they bear weight.
                // Once both hands clear the top rung the figure stands upright on the lip.
                var orientation = Quaternion.Slerp(ladderFrame, actorFrame * facing, crest);
                float rungScale = Mathf.Lerp(rail.magnitude / TownArchitecture.LadderLength, Site.Scale, crest);
                var approachOffset = -(ladderFrame * Vector3.forward) * (climbingDepth * rungScale);
                var standingOffset = actorFrame * new Vector3(stand.x, 0, stand.y) * Site.Scale;
                SetFooting(actor.transform, baseWorld + rail * along + Vector3.Lerp(approachOffset, standingOffset, crest), orientation);
                actor.transform.localScale = Vector3.one * rungScale;
                if (!atLip) actor.SetWallPose(true, climb);
                else if (defender.WallFighting) DrawCombatPair(defender, actor, slot, chart, Bearing(section.Inward));
                else actor.SetMarch(0, combatClock);
            }
            var footing = Site.Offset(chart);
            var radial = GeographicUp(footing);
            actor.SetMapFooting(radial, nav.IsAtlas ? actorFrame * Vector3.forward : Vector3.zero);
            if (age < TownWallEncounter.ApproachSeconds) shadows.DrawResident(ref pair.Shadow, actor, radial);
            else if (nav.TryTownSurface(footing, out var ground, out var rotation))
                shadows.DrawResident(ref pair.Shadow, actor, radial, TownBuildingShadows.TerrainPlane(actor.transform, ground, rotation * Vector3.up, actor.transform.lossyScale.y));
            return atLip;
        }

        void RemoveOpponent(int slot)
        {
            var pair = opponents[slot];
            pair.Actor.ClearWallPose();
            Show(pair.Actor.gameObject, false); Show(pair.Ladder, false);
            Object.Destroy(pair.Actor.gameObject);
            Object.Destroy(pair.Ladder);
            opponents[slot] = null;
        }

        void ReleaseWallOpponents()
        {
            if (opponents == null) return;
            foreach (var pair in opponents) pair?.Actor.ClearWallPose();
            Show(encounterRoot.gameObject, false);
            Object.Destroy(encounterRoot.gameObject);
            Object.Destroy(ladderMesh);
            opponents = null; encounterRoot = null; ladderMesh = null; opponentFamily = null; opponentSide = -1;
        }
    }
}
