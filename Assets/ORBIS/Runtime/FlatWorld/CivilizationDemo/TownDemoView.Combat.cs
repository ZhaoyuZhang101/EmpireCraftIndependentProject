using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        sealed class Contact
        {
            internal HanTownVillager Guard, Enemy;
            internal TownHanDuel Duel;
            internal int[] Events;
        }
        Contact[] contacts;
        int occupied;
        float priorCombatClock;
        TownHanImpactView impacts;
        internal int HanContacts { get; private set; }
        internal int HanSwings { get; private set; }
        internal int HanDeflections { get; private set; }
        internal int HanVisibleCues => impacts?.Plays ?? 0;

        void DrawCombatPair(TownSettlement.Resident guard, HanTownVillager enemy, int slot, Vector2 enemyPosition, Vector2 enemyFacing)
        {
            contacts ??= new Contact[TownWallWalk.SlotsPerSide];
            var contact = contacts[slot];
            var actor = Actors[guard.Index];
            float clock = Town.WallContactSeconds;
            if (contact == null || contact.Enemy != enemy || contact.Guard != actor || clock < priorCombatClock)
            {
                int seed = unchecked(Site.Key * 397 ^ guard.Index * 971 ^ slot ^ Town.WallContactSide);
                contacts[slot] = contact = new Contact { Guard = actor, Enemy = enemy, Duel = new TownHanDuel(seed, clock) };
            }

            // Project the ORBIS headings onto the pair's horizontal HanRT reference frame.
            // Both sides use settlement metres so contact is independent of zoom or globe projection.
            Vector2 delta = enemyPosition - guard.Position;
            float bearing = Mathf.Atan2(delta.x, delta.y);
            float guardYaw = bearing - Mathf.Atan2(guard.Facing.x, guard.Facing.y);
            float enemyYaw = bearing - Mathf.Atan2(enemyFacing.x, enemyFacing.y);
            contact.Events = contact.Duel.Advance(clock, delta.magnitude, guardYaw, enemyYaw);
            var frame = contact.Duel.Current;
            actor.SetHanCombatPose(frame?.Guard.Name ?? "idleCombat", frame?.Guard.Seconds ?? 0);
            enemy.SetHanCombatPose(frame?.Enemy.Name ?? "idleCombat", frame?.Enemy.Seconds ?? 0);
            occupied |= 1 << slot;
        }

        void FinishCombatFrame(Camera camera)
        {
            float clock = Town.WallContactSeconds;
            float dt = Mathf.Clamp(clock - priorCombatClock, 0, .18f);
            priorCombatClock = clock;
            if (contacts == null) return;
            if (occupied == 0) { ReleaseCombat(); return; }
            impacts?.Tick(camera, dt);
            for (int i = 0; i < contacts.Length; i++)
            {
                if ((occupied & (1 << i)) == 0) { contacts[i] = null; continue; }
                var pair = contacts[i];
                if (pair.Events == null) continue;
                foreach (int item in pair.Events)
                {
                    var kind = (TownHanImpactKind)(item >> 1);
                    if (kind == TownHanImpactKind.Swing) HanSwings++;
                    else
                    {
                        HanContacts++;
                        if (kind == TownHanImpactKind.Block || kind == TownHanImpactKind.Parry) HanDeflections++;
                    }
                    var anchor = (item & 1) == 0 ? pair.Guard : pair.Enemy;
                    var other = anchor == pair.Guard ? pair.Enemy : pair.Guard;
                    Vector3 direction = other.transform.position - anchor.transform.position;
                    if (kind != TownHanImpactKind.Swing) direction = -direction;
                    impacts ??= new TownHanImpactView(Root);
                    impacts.Play(kind, anchor.transform, direction, camera);
                }
                pair.Events = null;
            }
            occupied = 0;
        }

        void ReleaseCombat()
        {
            contacts = null;
            occupied = 0;
            impacts?.Dispose();
            impacts = null;
        }
    }
}
