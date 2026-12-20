using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        HanTownVillager[] breachMen;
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

        int DrawBreachOpponents(FlatScrollNavigator nav, bool running, TownBuildingShadows shadows)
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
                    if (breachMen != null && breachMen[slot]) { breachMen[slot].ClearWallPose(); Show(breachMen[slot].gameObject, false); }
                    continue;
                }
                if (breachMen == null)
                {
                    WarmCombat();
                    viewedBreach = panel; breachFamily = family;
                    breachRoot = Child(Root, "缺口突入步兵");
                    breachMen = new HanTownVillager[TownBreachApproach.Slots];
                    breachShadows = new TownBuildingShadows.Caster[breachMen.Length];
                }
                var soldier = breachMen[slot];
                if (!soldier)
                {
                    soldier = breachMen[slot] = HanTownVillager.Create(breachRoot, slot, family, Site.Key ^ 16567);
                    soldier.SetGuardRole(TownGuardRole.Infantry);
                    soldier.name = "缺口步兵 · " + soldier.CultureFamily;
                }
                var loc = Site.Offset(position);
                if (!Place(soldier.transform, nav, loc, Site.Scale)) continue;
                var north = soldier.transform.forward;
                bool fighting = false;
                if (arrived)
                    foreach (var guard in Town.People)
                        if (guard.BreachPost == slot && guard.BreachFighting && guard.DisplayGuardRole == TownGuardRole.Infantry &&
                            (guard.Position-position).sqrMagnitude <= 1.32f * 1.32f)
                        {
                            facing = guard.Position - position;
                            DrawCombatPair(guard, soldier, slot, position, facing);
                            fighting = true;
                            break;
                        }
                if (facing.sqrMagnitude > .001f)
                    soldier.transform.rotation *= Quaternion.Euler(0, Mathf.Atan2(facing.x, facing.y)*Mathf.Rad2Deg, 0);
                if (fighting) close |= 1 << slot;
                else soldier.SetMotion(!arrived && !Town.BreachAssault.OnInnerStreet(slot) && running ? 1 : 0, false);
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
            breachMen = null; breachShadows = null; breachRoot = null; viewedBreach = -1; breachFamily = null;
        }
    }
}
