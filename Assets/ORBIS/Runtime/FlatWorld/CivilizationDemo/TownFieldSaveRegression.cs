#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Orbis.Flat
{
    internal static class TownFieldSaveRegression
    {
        static readonly TownGuardRole[] Roles = { TownGuardRole.Cavalry, TownGuardRole.Artillery };

        internal static IEnumerator Run(FlatWorldApp app, TownCivilizationDemo layer, int siteKey)
        {
            Require(Application.isBatchMode && !app.Busy, "test requires a dedicated, ready Play world");
            var original = layer.Empire;
            var town = layer.DevelopmentAt(siteKey);
            var site = town.Site;
            var before = app.SetFieldSaveTestPause(true);
            string directory = Path.Combine(Path.GetTempPath(), "ORBIS-field-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                app.Navigation.BeginTownView(site.Location, 1750, app.CalendarDay);
                while (layer.DetailView?.Site.Key != siteKey || layer.DetailView.Actors == null) yield return null;
                var people = new (int Index, string Name, string Trade, int Appearance)[Roles.Length];
                for (int i = 0; i < Roles.Length; i++)
                {
                    var role = Roles[i];
                    Require(town.Recruited(role) > 0, "earlier funded recruitment missing for " + role);
                    var person = town.People.FirstOrDefault(p => p.GuardRole == role);
                    if (person == null)
                    {
                        // The previous gate test may have put the entire crew on watch.
                        person = town.People.FirstOrDefault(p => p.GuardRole == TownGuardRole.Infantry)
                            ?? town.People.FirstOrDefault(p => p.GuardRole == TownGuardRole.Civilian);
                        Require(person != null, "no resident available to represent " + role);
                        if (person.GuardRole == TownGuardRole.Infantry)
                            Require(town.AssignGuard(person.Index, TownGuardRole.Civilian), "could not relieve the infantry sentry");
                        Require(town.AssignFieldTroop(person.Index, role), "could not assign a paid " + role);
                    }
                    people[i] = (person.Index, person.Name, person.Trade, layer.DetailView.Actors[person.Index].AppearanceIndex);
                }
                var indices = people.Select(p => p.Index).ToArray();
                var uniforms = ShowOnStreet(app, layer, indices);
                while (uniforms.MoveNext()) yield return null;
                var expected = Snapshot(town);
                Directory.CreateDirectory(directory);
                app.RoundTripFieldTestSlot(directory);
                Require(app.Busy, "slot loader failed to queue the saved map");
                while (app.Busy) yield return null;
                Require(!ReferenceEquals(app.World, original.Map) && app.World.TownWork.ContainsKey(siteKey),
                    "slot loader failed to install the saved map and its town record");
                var driver = EmpireCoreDriver.Instance;
                while (driver.World == null || !ReferenceEquals(driver.World.Map, app.World)) yield return null;
                Require(driver.Restored && !ReferenceEquals(driver.World, original) && ReferenceEquals(EmpireWorld.Current, driver.World),
                    "slot fell back to a new empire or failed to activate the saved ported records");
                TownCivilizationDemo restoredLayer;
                do
                {
                    yield return null;
                    restoredLayer = app.GetComponentsInChildren<TownCivilizationDemo>().FirstOrDefault(l => ReferenceEquals(l.Empire, driver.World));
                } while (!restoredLayer);
                var restored = restoredLayer.DevelopmentAt(siteKey);
                Require(restored.Site.City.Key == site.City.Key && !ReferenceEquals(restored.Site.City, site.City), "city was not reconstructed");
                app.Navigation.BeginTownView(restored.Site.Location, 1750, app.CalendarDay);
                while (restoredLayer.DetailView?.Site.Key != siteKey || restoredLayer.DetailView.Actors == null) yield return null;
                var actual = Snapshot(restored);
                foreach (var field in expected.Properties())
                    Require(JToken.DeepEquals(field.Value, actual[field.Name]), field.Name + " changed across the slot reload");
                for (int i = 0; i < people.Length; i++)
                {
                    var saved = people[i];
                    var person = restored.People[saved.Index];
                    var actor = restoredLayer.DetailView.Actors[saved.Index];
                    Require(person.Name == saved.Name && person.Trade == saved.Trade && person.GuardRole == Roles[i] &&
                        !person.NightShift && actor.AppearanceIndex == saved.Appearance, "street role or resident identity changed for " + Roles[i]);
                }
                uniforms = ShowOnStreet(app, restoredLayer, indices);
                while (uniforms.MoveNext()) yield return null;
                Debug.Log("Town field slot PASS | failed overwrite preserved both files; reloaded treasury, three stock ledgers, population, paid company origins and both uniformed representatives");
            }
            finally
            {
                app.SetFieldSaveTestPause(before);
                if (Directory.Exists(directory))
                {
                    foreach (var slot in new DirectoryInfo(directory).EnumerateDirectories())
                    {
                        foreach (var file in slot.EnumerateFiles()) file.Delete();
                        slot.Delete();
                    }
                    Directory.Delete(directory);
                }
            }
        }

        static IEnumerator ShowOnStreet(FlatWorldApp app, TownCivilizationDemo layer, int[] indices)
        {
            var town = layer.DetailView.Town;
            // Sleeping actors intentionally have no visible duty mesh. Sample a daylight
            // town step through its usual work logic, with the campaign clock still paused.
            if (indices.Any(i => town.People[i].HiddenInside))
            {
                layer.ResidentNavigation.BeginResidentFrame(2);
                town.Tick(.02f, app.CalendarDay, 1);
            }
            for (int frame = 0; frame < 240; frame++)
            {
                // A former sentry assigned cavalry or artillery carries that equipment
                // only after walking back down to the courtyard.
                if (indices.Any(i => town.People[i].OnWallWalk))
                {
                    layer.ResidentNavigation.BeginResidentFrame(2);
                    town.Tick(.1f, app.CalendarDay, 1);
                }
                yield return null;
                var actors = layer.DetailView?.Actors;
                if (actors != null && indices.Select((index, slot) => actors[index].isActiveAndEnabled &&
                    actors[index].GuardRole == Roles[slot]).All(ready => ready)) yield break;
            }
            throw new InvalidOperationException("Town field save | real street renderers did not display both duty uniforms");
        }

        static JObject Snapshot(TownSettlement town)
        {
            var city = town.Site.City;
            var realm = city.Realm;
            Require(FlatHarvestResources.TryGetExisting(city.World.Map, out var stocks) && stocks.Cities.ContainsKey(city.Id) &&
                stocks.Realms.ContainsKey(realm.Id), "city warehouse or mirrored resource ledger missing");
            var companies = CorpsSystem.Of(realm).Where(c => c != null && c.manual && c.home_city_id == city.Key &&
                (c.arm == (int)CorpsArmSystem.Arm.Cavalry || c.arm == (int)CorpsArmSystem.Arm.Artillery))
                .OrderBy(c => c.id).ToArray();
            foreach (var arm in new[] { CorpsArmSystem.Arm.Cavalry, CorpsArmSystem.Arm.Artillery })
                Require(companies.Any(c => c.arm == (int)arm && c.strength >= 1 &&
                    c.population?.Any(p => p != null && p.city_id == city.Key && p.size >= 1) == true),
                    "paid company lost its home population contribution for " + arm);
            return JObject.FromObject(new {
                treasury = realm.GetTreasuryBalance(), treasuryPeriods = city.World.Ledger.Realm(realm.Id).Books.periods,
                background = CityPopulationSystem.GetBackgroundTotal(city),
                warehouse = stocks.Cities[city.Id], realmStock = stocks.Realms[realm.Id], campStock = stocks.Camp,
                field = companies.Select(c => new { c.id, c.serial, c.kingdom_id, c.home_city_id, c.arm, c.strength, c.full, c.population }),
                paid = Roles.Select(town.Recruited), represented = Roles.Select(town.Represented)
            });
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Town field save | " + message);
        }
    }

    public sealed partial class FlatWorldApp
    {
        internal bool SetFieldSaveTestPause(bool value)
        {
            bool previous = paused;
            paused = value;
            if (value) solarClock.Flush(simulationStep);
            return previous;
        }

        internal void RoundTripFieldTestSlot(string directory)
        {
            string path = NewSlotPath(directory, false);
            string failed = WriteSlot("征募回归", false, path);
            if (failed != null) throw new InvalidOperationException("Town field slot write | " + failed);
            var slot = new Slot { dir = path, meta = JsonUtility.FromJson<SlotMeta>(File.ReadAllText(Path.Combine(path, "meta.json"))) };
            if (!slot.meta.core) throw new InvalidDataException("Funded slot omitted its empire core");

            byte[] Hash(string file)
            {
                using var digest = SHA256.Create();
                using var stream = File.OpenRead(Path.Combine(path, file));
                return digest.ComputeHash(stream);
            }
            var worldHash = Hash("world.orbis");
            var coreHash = Hash("core.ecs");
            var encode = EmpireCoreDriver.EncodeCore;
            try
            {
                EmpireCoreDriver.EncodeCore = _ => throw new InvalidOperationException("simulated core write failure");
                failed = OverwriteSlot(slot);
            }
            finally { EmpireCoreDriver.EncodeCore = encode; }
            if (string.IsNullOrEmpty(failed) || Directory.GetDirectories(directory).Length != 1 ||
                !worldHash.SequenceEqual(Hash("world.orbis")) || !coreHash.SequenceEqual(Hash("core.ecs")))
                throw new InvalidDataException("A failed overwrite changed the previous funded slot or published an incomplete slot");
            LoadSlot(slot);
        }
    }
}
#endif
