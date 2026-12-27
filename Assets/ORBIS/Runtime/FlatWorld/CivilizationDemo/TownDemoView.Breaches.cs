using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        HanTownVillager[] breachMen;
        GuardStep[] breachSteps;
        TownBuildingShadows.Caster[] breachShadows;
        Transform breachRoot;
        string breachFamily;
        int viewedBreach = -1;

        internal HanTownVillager BreachOpponent(int slot)
        {
            if (breachMen == null || (uint)slot >= breachMen.Length) return null;
            var actor = breachMen[slot];
            return actor && actor.gameObject.activeInHierarchy ? actor : null;
        }

        int DrawBreachOpponents(FlatScrollNavigator nav, float dt, float remainder, TownBuildingShadows shadows)
        {
            int panel = Town.ActiveBreachSection;
            if (!Town.WallHasAssaultInfantry || Town.WallDrillActive || (uint)panel >= TownFortifications.SectionCount ||
                (Town.WallBreachMask & 1u << panel) == 0) { ReleaseBreachOpponents(); return 0; }
            string family = Town.WallEnemyFamily ?? "Neutral";
            if (viewedBreach != panel || family != breachFamily) ReleaseBreachOpponents();
            int close = 0, available = Town.AvailableWallOpponents;
            for (int slot = 0; slot < TownBreachApproach.Slots; slot++)
            {
                if (slot>=available || !Town.BreachAssault.TryPose(slot, out var position, out var facing, out bool arrived) ||
                    volley != null && volley.OpensBreach && volley.Section == panel && volley.Age < TownVolleyCue.Impact &&
                    Vector2.Dot(position - Town.FortificationLayout.BreachPoint(panel,0), Town.FortificationLayout.Sections[panel].Inward) >= 0)
                {
                    if (breachSteps != null) breachSteps[slot] = default;
                    if (breachMen != null && breachMen[slot]) { breachMen[slot].ClearWallPose(); Show(breachMen[slot].gameObject, false); }
                    continue;
                }
                if (breachMen == null)
                {
                    WarmCombat();
                    viewedBreach = panel; breachFamily = family;
                    breachRoot = Child(Root, "缺口突入步兵");
                    breachMen = new HanTownVillager[TownBreachApproach.Slots];
                    breachSteps = new GuardStep[breachMen.Length];
                    breachShadows = new TownBuildingShadows.Caster[breachMen.Length];
                }
                var soldier = breachMen[slot];
                if (!soldier)
                {
                    soldier = breachMen[slot] = HanTownVillager.Create(breachRoot, slot, family, Site.Key ^ 16567);
                    soldier.SetGuardRole(TownGuardRole.Infantry);
                    soldier.name = "缺口步兵 · " + soldier.CultureFamily;
                }
                TownSettlement.Resident defender = null;
                if (arrived)
                    foreach (var guard in Town.People)
                        if (guard.BreachPost == slot && guard.BreachFighting && guard.DisplayGuardRole == TownGuardRole.Infantry &&
                            (guard.Position-position).sqrMagnitude <= 1.32f * 1.32f)
                        {
                            facing = guard.Position - position;
                            defender = guard;
                            break;
                        }
                ref var step = ref breachSteps[slot];
                step.Sample(new Vector3(position.x, 0, position.y), facing, dt, remainder);
                var loc = Site.Offset(step.Chart);
                if (!Place(soldier.transform, nav, loc, Site.Scale)) continue;
                var north = soldier.transform.forward;
                soldier.transform.rotation *= Quaternion.Euler(0, step.Yaw, 0);
                if (defender != null)
                {
                    DrawCombatPair(defender, soldier, slot, step.Chart, step.Yaw);
                    close |= 1 << slot;
                }
                else soldier.SetMarch(step.InTransit || !arrived && !Town.BreachAssault.OnInnerStreet(slot) ? 1 : 0, combatClock);
                var radial = GeographicUp(loc);
                soldier.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
                shadows.DrawResident(ref breachShadows[slot], soldier, radial);
            }
            return close;
        }

        void ReleaseBreachOpponents()
        {
            if (breachMen == null) return;
            foreach (var soldier in breachMen) if (soldier) soldier.ClearWallPose();
            Show(breachRoot.gameObject, false);
            Object.Destroy(breachRoot.gameObject);
            breachMen = null; breachSteps = null; breachShadows = null; breachRoot = null; viewedBreach = -1; breachFamily = null;
        }
    }
}
