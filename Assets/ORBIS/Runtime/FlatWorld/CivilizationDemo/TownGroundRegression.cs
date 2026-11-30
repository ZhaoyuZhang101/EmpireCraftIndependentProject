#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownGroundRegression
    {
        [UnityEditor.MenuItem("Tools/ORBIS/Civilization/Validate courtyard paving")]
        public static void Run()
        {
            using var paving = new TownGroundPaving();
            foreach (bool village in new[] { false, true })
            for (byte plan = 0; plan <= 2; plan++)
            {
                var town = new TownSettlement("街坊地面", Vector2.zero, true, village);
                town.RestoreLayout(true, plan);
                town.RestartFromHall();
                var mask = paving.For(town);
                var extents = TownDemoView.GroundLayout(village, plan);
                Color At(Vector2 p) => mask.GetPixelBilinear(.5f + .5f * p.x / extents.x, .5f + .5f * p.y / extents.y);
                int market = Array.FindIndex(town.Lots, lot => lot.Kind == TownBuildingKind.Market);
                var marketCentre = town.Lots[market].Position;
                TownDevelopmentRegression.Check(At(marketCentre).g < .05f, "Unbuilt market already owns a brick square");
                town.AdvanceDevelopment(500, 500);
                TownDevelopmentRegression.Check(town.Completed == town.Lots.Length, "Ground check needs a developed town");
                TownDevelopmentRegression.Check(paving.For(town) == mask, "Construction allocated a second ground texture");
                for (int i = 0; i < town.Completed; i++)
                {
                    if (town.Lots[i].Kind == TownBuildingKind.Watchtower) continue;
                    TownDevelopmentRegression.Check(town.TryGetStrollArea(i, out var court) && court.width > .5f && court.height > .25f,
                        $"No usable forecourt for {town.Lots[i].Name}, plan {plan}");
                    TownDevelopmentRegression.Check(At(court.center).a > .75f, $"Street destination lies off the paving of {town.Lots[i].Name}");
                }
                TownDevelopmentRegression.Check(At(marketCentre).g > .20f, "Market has no material of its own");
                TownDevelopmentRegression.Check(At(town.WarehouseDoor(0)).b > .3f && At(town.WarehouseRack).b > .3f,
                    $"Gravel receiving yard misses loading door or storage rack, village={village}, plan={plan}");
                TownDevelopmentRegression.Check(At(new Vector2(-extents.x, -extents.y)).a == 0, "Paving spills across the surveyed boundary");
                int revisions = paving.Revisions;
                for (int i = 0; i < 20; i++) paving.For(town);
                TownDevelopmentRegression.Check(paving.Revisions == revisions, "Steady camera frames rebuilt the urban ground");
                town.RestartFromHall();
                paving.For(town);
                TownDevelopmentRegression.Check(At(marketCentre).g < .05f, "Rebuilding a town kept its former market square");
            }
            Debug.Log("Courtyard paving PASS | land cover, entrance aprons, construction/reset and cache reuse across six layouts");
        }
    }
}
#endif
