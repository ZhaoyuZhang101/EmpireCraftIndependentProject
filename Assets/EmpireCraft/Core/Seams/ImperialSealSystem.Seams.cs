using System;

namespace EmpireCraft.Core
{
    // Hand-written half of ImperialSealSystem: the heirloom seal as an entry in the books.
    //
    // In the mod the seal is also an amulet a monarch wears, and where the amulet is decides who holds the seal; a
    // monarch without a body on the map only has the entry in the culture's record. There are no items here, so the entry
    // is all there is: the seal stays with the court that holds it, and when that court is gone it goes to whoever holds
    // the city it was last kept in.
    public static partial class ImperialSealSystem
    {
        public static void Give(Empire empire, bool announce, string key = "imperial_seal_taken_history", string place = "")
        {
            CultureInstitutionState state = StateOf(empire, out _);
            PersonView monarch = empire == null ? default : empire.EmperorPerson;
            if (state == null || !monarch.Alive) return;
            state.imperial_seal_made = true;
            state.imperial_seal_empire_id = empire.data.id;
            state.imperial_seal_kingdom_id = -1L;
            state.imperial_seal_city_id = empire.CoreKingdom?.Capital?.Key ?? state.imperial_seal_city_id;
            state.imperial_seal_lost_since = -1d;
            empire.data.imperial_seal_lesser_held = false;
            if (announce) Announce(empire, string.Format(LM.Get(key), empire.GetEmpireFullName(), place));
        }

        private static bool GiveKingdom(CultureInstitutionState state, Realm kingdom, bool announce)
        {
            if (kingdom?.Record == null || kingdom.IsGone() || kingdom.IsWild || kingdom.IsEmpire() || kingdom.IsInEmpire() ||
                !Huaxia(CultureService.GetRealmCulture(kingdom)) || !kingdom.RulerPerson().Alive) return false;
            bool changed = state.imperial_seal_kingdom_id != kingdom.Key;
            state.imperial_seal_made = true;
            state.imperial_seal_empire_id = -1L;
            state.imperial_seal_kingdom_id = kingdom.Key;
            state.imperial_seal_city_id = kingdom.Capital?.Key ?? state.imperial_seal_city_id;
            state.imperial_seal_lost_since = -1d;
            if (announce && changed)
            {
                string content = string.Format(LM.Get("imperial_seal_taken_history"), kingdom.GetKingdomName());
                LogService.LogInfo("[EmpireCraft][传国玉玺] " + content);
                TranslateHelper.LogEventMessage(content, kingdom);
            }
            return true;
        }

        // The seal a court cuts for itself while the real one is long lost or in another court's hands. `due`: this is the
        // year's one settling (cutting one and the mandate it brings happen only then).
        private static void WearLesser(Empire empire, CultureInstitutionState state, PersonView monarch, bool due)
        {
            if (!empire.data.imperial_seal_lesser_held)
            {
                bool lost = state.imperial_seal_lost_since >= 0d &&
                            GameClock.YearsSince(state.imperial_seal_lost_since) >= LesserAfterYears;
                bool rival = state.imperial_seal_empire_id > 0 && state.imperial_seal_empire_id != empire.data.id;
                if (!due || !lost && !rival || EcRandom.value >= LesserChance ||
                    !TreasurySystem.TrySpend(empire.CoreKingdom, LesserCost, TreasuryCategory.Rites)) return;
                empire.data.imperial_seal_lesser_held = true;
                Announce(empire, string.Format(LM.Get("imperial_seal_lesser_history"), empire.GetEmpireFullName(),
                    string.Format(LM.Get("imperial_seal_lesser_name"), empire.GetEmpireName())));
            }
            if (due) empire.AddMandate(LesserMandate);
        }

        // Once a year for each seal: whoever holds it keeps it, a holder that is gone loses it to the city it was kept in.
        private static void Reconcile(CultureInstitutionState state)
        {
            if (!ReferenceEquals(_world, EmpireWorld.Current))
            {
                _world = EmpireWorld.Current;
                Reconciled.Clear();
            }
            if (!state.imperial_seal_made && state.imperial_seal_empire_id <= 0 && state.imperial_seal_kingdom_id < 0 &&
                state.imperial_seal_lost_since < 0d) return;
            double now = GameClock.Now;
            string key = "data:" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(state);
            if (Reconciled.TryGetValue(key, out double at) && now >= at && GameClock.YearsSince(at) < 1) return;
            Reconciled[key] = now;
            Empire holder = state.imperial_seal_empire_id > 0 ? ModClass.EMPIRE_MANAGER?.Get(state.imperial_seal_empire_id) : null;
            Realm keeper = state.imperial_seal_empire_id <= 0 && state.imperial_seal_kingdom_id >= 0
                ? EmpireWorld.Current.RealmByKey(state.imperial_seal_kingdom_id) : null;
            City place;
            Empire realm;
            if (Alive(holder))
            {
                place = holder.CoreKingdom?.Capital;
                realm = holder;
            }
            else if (keeper?.Record != null && !keeper.IsGone())
            {
                place = keeper.Capital;
                realm = RealmOf(keeper);
            }
            else
            {
                place = EmpireWorld.Current.CityByKey(state.imperial_seal_city_id);
                realm = RealmOf(place?.Realm);
            }
            if (Alive(realm) && Huaxia(CultureService.GetEmpireDefaultCulture(realm)) && realm.EmperorPerson.Alive)
                Give(realm, announce: realm != holder);
            else if (!GiveKingdom(state, place?.Realm, announce: true))
                Lose(state, place, holder);
        }
    }
}
