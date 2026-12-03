using System;
using System.Diagnostics;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ParchmentStatus()
    {
        var terrain = FlatGenerator.Generate(128, 64, "Parchment status", TerrainPreset.Continents, default);
        var world = new EmpireWorld(terrain, 24);
        world.Activate();
        var sites = Enumerable.Range(0, terrain.Count).Where(world.Settleable)
            .GroupBy(tile => terrain.NaturalProvinces.ProvinceAt(tile)).Take(8).Select(unit => unit.First()).ToArray();
        int next = 0;
        Realm Found(string name)
        {
            var ruler = WorldOps.Birth(world, name, Sex.Male, WorldOps.NewClan(world, name), null, ageYears: 32);
            return WorldOps.FoundRealmAt(world, name, 0x768953, sites[next++], name + "城", ruler);
        }
        var lord = Found("周"); var vassal = Found("鲁"); var ally = Found("齐");
        var enemy = Found("楚"); var neutral = Found("郑");
        var healthyCity = WorldOps.FoundCity(world, sites[next++], enemy, "楚南");
        var states = new ParchmentBorderStates();
        ParchmentBorderState Ink(ParchmentPoliticalMap.Region region) =>
            region == null || region.Ink >= states.Entries.Length ? 0 : (ParchmentBorderState)states.Entries[region.Ink];
        void Is(bool ok, string why) => Check(ok, "parchment status: " + why);

        var realms = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
        states.Refresh(realms, realms.ForRealm(lord));
        Is(states.Present == 0 && Ink(realms.ForRealm(neutral)) == 0, "peaceful map has no special outlines");
        var war = WorldOps.StartWar(world, enemy, lord, WarKinds.Normal);
        var pact = world.NewAlliance(lord, ally);
        vassal.GetOrCreate().feudal_overlord_kingdom_id = lord.Key;
        var record = enemy.Capital.GetOrCreate();
        record.disaster_level = DisasterSystem.Moderate;
        record.disaster_kind = "drought";
        record.disaster_until = world.Month + 1;
        enemy.Ruler.AddTrait("plague");
        states.Refresh(realms, realms.ForRealm(lord));
        Is(Ink(realms.ForRealm(enemy)) == (ParchmentBorderState.Enemy | ParchmentBorderState.Disaster | ParchmentBorderState.Plague),
            "actual war opponent, active crop disaster and resident plague can coincide");
        Is(Ink(realms.ForRealm(ally)) == ParchmentBorderState.Ally && Ink(realms.ForRealm(vassal)) == ParchmentBorderState.Fealty &&
            Ink(realms.ForRealm(lord)) == 0 && Ink(realms.ForRealm(neutral)) == 0, "only actual allies and direct fealty attach to the selection");
        Is(!states.Refresh(realms, realms.ForRealm(lord)), "unchanged diplomacy and hazards need no upload");
        states.Refresh(realms, realms.ForRealm(vassal));
        Is(Ink(realms.ForRealm(lord)) == ParchmentBorderState.Fealty && Ink(realms.ForRealm(ally)) == 0,
            "switching the selected realm changes the perspective immediately");

        var cities = new ParchmentPoliticalMap(world, ParchmentLevel.Cities);
        states.Refresh(cities, cities.ForCity(lord.Capital.Id));
        Is(Ink(cities.ForCity(enemy.Capital.Id)).HasFlag(ParchmentBorderState.Plague) &&
            Ink(cities.ForCity(healthyCity.Id)) == ParchmentBorderState.Enemy, "only the afflicted city receives hazard ink");
        enemy.Ruler.RemoveTrait("plague");
        record.disaster_kind = "pestilence";
        states.Refresh(cities, cities.ForCity(lord.Capital.Id));
        Is(Ink(cities.ForCity(enemy.Capital.Id)) == (ParchmentBorderState.Enemy | ParchmentBorderState.Plague),
            "the saved pestilence category is active without a sick character");
        world.Month++;
        world.DissolveAlliance(pact);
        states.Refresh(cities, cities.ForCity(lord.Capital.Id));
        Is(war.Alive && !pact.Alive && Ink(cities.ForCity(enemy.Capital.Id)) == ParchmentBorderState.Enemy &&
            Ink(cities.ForCity(ally.Capital.Id)) == 0, "expiry and dissolution clear their strokes while the war is still active");
        NegotiatePeace(war);
        states.Refresh(cities, cities.ForCity(lord.Capital.Id));
        Is(Ink(cities.ForCity(enemy.Capital.Id)) == 0 && Ink(cities.ForCity(ally.Capital.Id)) == 0,
            "peace, ending an alliance and reaching the disaster expiry remove the corresponding strokes");
        var privateWar = WorldOps.StartWar(world, enemy, vassal, WarKinds.Normal);
        var domains = new ParchmentPoliticalMap(world, ParchmentLevel.Domains);
        states.Refresh(domains, domains.ForRealm(lord));
        Is(Ink(domains.ForRealm(enemy)) == ParchmentBorderState.Enemy && Ink(domains.ForRealm(lord)) == 0,
            "a collapsed domain includes its vassal's real participation without marking itself as foreign");
        var titles = new ParchmentPoliticalMap(world, ParchmentLevel.KingdomTitles);
        states.Refresh(titles, domains.ForRealm(lord));
        Is(states.Present == 0, "legal titles do not show current diplomacy");
        states.Refresh(domains, domains.ForRealm(lord));
        Is(states.Refresh(domains, null) && states.Present == 0 && Ink(domains.ForRealm(enemy)) == 0,
            "clearing a selection or clicking unclaimed land clears all inks");
        NegotiatePeace(privateWar);
        ParchmentStatusDuringNavigation(world, realms, lord, neutral);
        Console.WriteLine("PASS parchment border states: war, alliance, fealty, resident plague, saved disasters, level changes and expiry.");

        void NegotiatePeace(War conflict)
        {
            world.Month = Math.Max(world.Month, conflict.StartedMonth + 12 * WarPeaceRules.MinWarYears);
            WorldOps.EndWar(world, conflict, WarOutcome.Peace);
            Is(!conflict.Alive && conflict.Outcome == WarOutcome.Peace && !world.LiveWars.Contains(conflict),
                "the negotiated peace has taken effect in the world records");
        }
    }

    static void ParchmentStatusDuringNavigation(EmpireWorld world, ParchmentPoliticalMap map, Realm lord, Realm neutral)
    {
        const int residents = 50000, frames = 600;
        Person last = null;
        for (int i = 0; i < residents; i++)
            last = WorldOps.Birth(world, "居民", Sex.Female, lord.RulingClan, neutral.Capital);
        var states = new ParchmentBorderStates();
        var chosen = map.ForRealm(lord);
        var timer = Stopwatch.StartNew();
        Check(states.Poll(map, chosen, 0, false, out _), "status first selection");
        double first = timer.Elapsed.TotalMilliseconds;
        last.AddTrait("plague");
        timer.Restart();
        int surveys = 0;
        for (int i = 1; i <= frames; i++)
            if (states.Poll(map, chosen, i / 60f, true, out _)) surveys++;
        double rolling = timer.Elapsed.TotalMilliseconds;
        Check(surveys == 0 && (states.Present & ParchmentBorderState.Plague) == 0, "wheel cannot resurvey even after a deadline");
        var rebuilt = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
        Check(!states.Poll(rebuilt, rebuilt.ForRealm(lord), 11, true, out _) && states.Source == map,
            "a territory revision with the same selection waits and cannot reuse its old ink associations");
        timer.Restart();
        Check(states.Poll(rebuilt, rebuilt.ForRealm(lord), 11, false, out bool changed) && changed &&
            (states.Present & ParchmentBorderState.Plague) != 0, "the first still frame reads a changed resident at the end of the list");
        double still = timer.Elapsed.TotalMilliseconds;
        Check(states.Poll(rebuilt, rebuilt.ForRealm(neutral), 11.01f, true, out _) &&
            states.Poll(null, null, 11.02f, true, out _) && states.Present == 0,
            "choosing another realm and clearing still take effect during movement");
        Console.WriteLine($"PASS parchment scheduling: {residents:N0} additional residents; " +
            $"first selection {first:F2} ms; {frames} wheel frames, {surveys} surveys in {rolling:F2} ms; first still-frame survey {still:F2} ms.");
    }
}
