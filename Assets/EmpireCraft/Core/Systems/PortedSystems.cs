using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Runs the ported systems as the world steps forward. In the mod these hung off the
    // game's frame loop, each person's birthday and each empire's update; here the month
    // step calls them, in one fixed order.
    //
    // Written by hand, and it names ported entry points directly: if a regeneration ever
    // suspends one of them the core stops compiling here, which is the place to notice.
    //
    // A system that throws is counted, reported once, and switched off after a few faults,
    // so one broken system cannot stop the world. Tests ask for zero faults.
    public static class PortedSystems
    {
        public sealed class Slot
        {
            public readonly string Name;
            public long Runs;
            public int Faults;
            public string LastFault;
            public bool Off;
            public double TotalMs, WorstMs;     // time spent in it, and its slowest single call
            public int WorstMonth = -1;         // the world month of that call
            internal Slot(string name) { Name = name; }
        }

        public const int FaultLimit = 5;
        public static bool Enabled = true;
        static readonly List<Slot> Order = new List<Slot>();
        static readonly Dictionary<string, Slot> ByName = new Dictionary<string, Slot>(StringComparer.Ordinal);
        public static IReadOnlyList<Slot> Slots => Order;
        public static int TotalFaults { get { int total = 0; foreach (var slot in Order) total += slot.Faults; return total; } }
        public static void Reset() { Order.Clear(); ByName.Clear(); }

        // Systems left out by name (to find which one a change in the world comes from); empty in play.
        public static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.Ordinal);

        // True when the system ran through. `more` goes on with the slot just run, in the same frame of its own.
        static bool Run(string name, Action body, bool more = false)
        {
            if (!ByName.TryGetValue(name, out Slot slot)) { slot = new Slot(name); ByName[name] = slot; Order.Add(slot); }
            if (slot.Off || Skip.Contains(name)) return false;
            if (!more) FrameClock.Step();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            bool through = false;
            // Inside a system there is no frame to keep smooth: the mod's own headless-core mode, where the background gets
            // as much time as the step needs. Each system finishes its month here, so the world does not depend on how fast
            // the machine is (the same seed gives the same world). The frame is kept smooth between systems (see Month).
            double? budget = SimulationFrameBudget.ServerMilliseconds;
            bool frozen = SimWatch.Frozen;
            SimulationFrameBudget.ServerMilliseconds = HeadlessStepMilliseconds;
            SimWatch.Frozen = true;
            try
            {
                using (FrameProfiler.Measure("ported." + name)) body();
                if (!more) slot.Runs++;
                through = true;
            }
            catch (Exception fault)
            {
                slot.Faults++;
                slot.LastFault = fault.GetType().Name + ": " + fault.Message;
                if (slot.Faults == 1) LogService.LogWarning("[EmpireCraft] ported system '" + name + "' failed: " + slot.LastFault);
                if (slot.Faults >= FaultLimit) slot.Off = true;
            }
            finally { SimWatch.Frozen = frozen; SimulationFrameBudget.ServerMilliseconds = budget; }
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            slot.TotalMs += ms;
            if (ms > slot.WorstMs) { slot.WorstMs = ms; slot.WorstMonth = EmpireWorld.Current == null ? -1 : EmpireWorld.Current.Month; }
            return through;
        }

        static void RoadMonth() => RoadBuildingSystem.Tick();

        // How often a realm looks at its standing as an empire (proclaiming one, its yearly upkeep): every
        // RealmCheckMonths months, realms spread over them by id.
        public const int RealmCheckMonths = 3;
        // The decision system works in slices with a time budget (in the mod it ran a little every frame);
        // a month gives it this many slices.
        const int DecisionSlices = 4;
        // Time a month step may take in the systems' own budgets: in effect, all it needs.
        const double HeadlessStepMilliseconds = 1e12;
        // At most this many calls to settle a month of corps (each works through a slice of the realms).
        const int CorpsMonthSlices = 256;
        const int PopulationMonthSlices = 1024;
        const int SettlementMonthSlices = 1024;

        // The war manager the mod's war end is handed (it tells the windows that wars changed).
        static readonly WarManager Wars = new WarManager();

        // The mod's routines for each realm, city and empire (its AI folder: GameAIKingdomBase, GameAICityBase,
        // GameAIEmpireBase), found as the mod found them (every one of those kinds in the code), in name order. The mod ran
        // them in the base game's realm and city AI cycle, several times a month; here once a month each. A routine whose
        // entry is still suspended does nothing until it is ported. The realm's empire check keeps its own slot above.
        static Type[] RealmRoutines, CityRoutines, EmpireRoutines;
        static Type[] Routines(Type kind) => typeof(PortedSystems).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && kind.IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) != null &&
                           type != typeof(EmpireCraftKingdomBehCheckEmpire))
            .OrderBy(type => type.Name, StringComparer.Ordinal).ToArray();
        static readonly Dictionary<Type, object> RoutineOf = new Dictionary<Type, object>();
        static T Routine<T>(Type type) where T : class
        {
            if (!RoutineOf.TryGetValue(type, out object routine)) RoutineOf[type] = routine = Activator.CreateInstance(type);
            return routine as T;
        }
        static string Short(Type type) => type.Name.Replace("EmpireCraft", "").Replace("Beh", " ");
        static void Each(Type type, string subject, Func<BehResult> body)
        {
            try { body(); }
            catch (Exception e)
            {
                string at = (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() ?? "";
                LogService.LogWarning($"[EmpireCraft] routine {Short(type)} failed for {subject}: {e.GetType().Name}: {e.Message} {at}");
            }
        }

        // The kinds of plot, and the decision system told of every plot started. Code, not data: done once.
        static void Prepare()
        {
            if (PlotKinds.Library.get("become_empire") == null)
            {
                EmpireCraftPlotsAddition.init();
                // Those the mod registers on their own, in its order: members calling for aid, aiding each other and the
                // centre; a ruler's own (war, calling a stalled war off, leaving an alliance).
                MemberWarAid.Register();
                DiplomacySchemes.Register();
            }
            PlotStore.Started = DecisionSystem.OnPlotCreated;
            // A city taken in war and a city changing hands go through the mod's city rules (CityPatch).
            WorldActions.CaptureHandler = CityPatch.FinishedCapture;
            WorldActions.JoinHandler = CityPatch.joinAnotherKingdom;
            WorldActions.BeforeSetKingdom = CityPatch.setKingdom;
            WorldActions.AfterSetKingdom = CityPatch.setKingdom_Postfix;
            // A new city: its culture set up, then whether it stays in the founder's realm (CityPatch).
            WorldActions.NewCityHandler = CityPatch.newCity;
            WorldActions.CityBuiltHandler = CityPatch.CityBuilt;
            // A war ends through the mod's war end (WarPatch.end_war): the peace settled by the war's aim, the occupation the
            // two sides left in each other's cities cleared, the endings of rebellions and claims (see WorldOps.EndWar).
            WorldOps.EndWarHandler = (war, outcome) => WarPatch.end_war(Wars, war, outcome);
            // Every world message goes into the chronicle as it is posted (the mod's ScreenFeedPatch did this for its
            // world log); the history entry reads it (NationWiki).
            if (!chronicleHooked)
            {
                chronicleHooked = true;
                WorldNews.Posted += (message, item) => { if (Enabled) WorldChronicle.Note(message); };
            }
        }
        static bool chronicleHooked;

        // Called by EmpireSimulation after the skeleton and the books, with the world current and the random stream seeded.
        // The month in pieces, one system at a time: the caller may stop after any of them and go on in a later frame.
        public static IEnumerable<bool> Month(EmpireWorld w)
        {
            if (!Enabled) yield break;
            Prepare();

            // The skeleton's changes to head counts go into the population groups first (see PopulationBridge).
            Run("population in", () => PopulationBridge.Before(w)); yield return true;
            // Wilderness: barren land (mountains, deserts, tundra, rainforest, marsh) gathered into regions that belong to the
            // nearest city's title; it keeps cities from spreading into it and lets realms meet across it.
            foreach (bool step in WildernessSystem.Prepare()) yield return step;
            Run("wilderness", WildernessSystem.Tick); WildernessSystem.Release(); yield return true;

            // Each realm's own routine: is it an empire, should it proclaim one (which starts the plot that prepares it).
            Run("realm empire check", () =>
            {
                var check = new EmpireCraftKingdomBehCheckEmpire();
                foreach (var realm in w.LiveRealms.ToArray())
                    if (realm.Alive && (realm.Id + w.Month) % RealmCheckMonths == 0) check.Execute(realm);
            }); yield return true;
            // Each empire still stands (the mod's monthly liveness pass, EmpireManager.CheckLiveness): what can be repaired is,
            // an empire whose core realm holds no land is dissolved once the round is through.
            Run("empire liveness", () => w.Empires.CheckLiveness()); yield return true;
            // The mod's routines for each realm, empire and city, one slot each (see RealmRoutines).
            RealmRoutines ??= Routines(typeof(GameAIKingdomBase));
            EmpireRoutines ??= Routines(typeof(GameAIEmpireBase));
            CityRoutines ??= Routines(typeof(GameAICityBase));
            // One realm's or city's failure is logged and the routine goes on with the rest (in the mod each ran in its own
            // AI cycle, so one did not stop the others).
            foreach (Type type in RealmRoutines) {
                Run("routine: " + Short(type), () => { var routine = Routine<RealmTask>(type); foreach (var realm in w.LiveRealms.ToArray()) if (realm.Alive) Each(type, realm.Name, () => routine.Execute(realm)); }); yield return true; }
            foreach (Type type in EmpireRoutines) {
                Run("routine: " + Short(type), () => { var routine = Routine<RealmTask>(type); foreach (var realm in w.LiveRealms.ToArray()) if (realm.Alive) Each(type, realm.Name, () => routine.Execute(realm)); }); yield return true; }
            // A court's cliques settle their year in steps queued by the empire's mandate check above (founding, merging, who
            // goes over to whom, officials not yet in any): all of them at once here.
            Run("court cliques", CliqueSystem.TickYears); yield return true;
            foreach (Type type in CityRoutines) {
                Run("routine: " + Short(type), () => { var routine = Routine<CityTask>(type); foreach (var city in w.Cities.ToArray()) if (city.Alive && city.Realm != null) Each(type, city.Name, () => routine.Execute(city)); }); yield return true; }
            // Plots under way move on, those due are weighed and started, finished ones take effect.
            for (int i = 0; i < DecisionSlices && Run("decisions", DecisionSystem.Tick, i > 0); i++) yield return true;
            Run("plots sweep", () => w.Plots.Sweep()); yield return true;
            // Corps and fronts: levies, mustering, marching, the fronts' push and the fighting, a month's worth. The mod
            // settled the month a few realms a frame; here the month is settled before the world steps on.
            bool going = Run("corps and fronts", CorpsSystem.Update); yield return true;
            for (int slice = 0; going && slice < CorpsMonthSlices && CorpsSystem.MonthPending; slice++)
            { going = Run("corps and fronts", CorpsSystem.Update, true); yield return true; }
            // The cities' month: levies, marching off, migration, plague, reading, growth (see the CityPopulationSystem seam).
            going = Run("population", CityPopulationSystem.Tick); yield return true;
            for (int slice = 0; going && slice < PopulationMonthSlices && CityPopulationSystem.MonthPending; slice++)
            { going = Run("population", CityPopulationSystem.Tick, true); yield return true; }
            Run("land pioneers", () => PioneerSettlementSystem.Month(w)); yield return true;
            Run("province county settlements", () => ProvinceSettlementSystem.MonthTick(w)); yield return true;
            // State settlement: a realm whose cities have taken all the land they may sends settlers to found a new city
            // on free land it can reach (paid from its treasury, people moved from its cities), and people flee famine or
            // crowding to found one of their own. The mod checked each realm once a month and searched a realm a frame.
            going = Run("state settlement", () =>
            {
                foreach (var realm in w.LiveRealms.ToArray()) StateSettlementSystem.Check(realm);
                StateSettlementSystem.Tick();
            }); yield return true;
            for (int slice = 0; going && slice < SettlementMonthSlices && StateSettlementSystem.SearchesPending; slice++)
            { going = Run("state settlement", StateSettlementSystem.Tick, true); yield return true; }
            Run("emperor's tours", EmperorTourSystem.Tick); yield return true;
            Run("famine unrest", FamineUnrestSystem.Tick); yield return true;
            // All under heaven: who holds how much of each world a people calls its own, who makes a bid to unite it, the wars
            // of unification, the mandate. A year's settling first, then the month's: one call each.
            going = Run("unification", UnificationSystem.Tick); yield return true;
            if (going) { Run("unification", UnificationSystem.Tick, true); yield return true; }
            Run("native defence", NativeDefenseSystem.Tick); yield return true;
            Run("puppets and exiles", () => { PuppetStateSystem.Tick(); ExileGovernmentSystem.Tick(); OccupationPuppetSystem.Tick(); }); yield return true;
            Run("foreign lands", ForeignLandSystem.Tick); yield return true;
            Run("nomad appanages", NomadAppanageSystem.Tick); yield return true;
            Run("schism", SchismSystem.Tick); yield return true;
            Run("small states submit", SmallStateSubmissionSystem.Tick); yield return true;
            Run("national unification", NationalUnificationSystem.Tick); yield return true;

            // A person's year turns on the month of their birth: standing fades a little and is earned again.
            Run("renown", () =>
            {
                int month = w.Month % 12;
                var living = w.Living.ToArray();
                foreach (var person in living)
                    if (person.Alive && ((person.BirthMonth % 12) + 12) % 12 == month && w.Month > person.BirthMonth)
                        RenownSystem.Yearly(person);
            }); yield return true;

            // Monthly passes over the whole world. Each looks at the calendar itself.
            Run("privy purse", PrivyPurse.Tick); yield return true;
            Run("treasury hoard", TreasuryHoardSystem.Tick); yield return true;
            Run("offices", OfficeManager.Tick); yield return true;
            // Peace settlements hand over what was won (and check each war's objective).
            Run("war goals", WarGoalSystem.Tick); yield return true;
            // Each running war's own month (the mod's War.update patch, WarPatch.update): a war missing its main attacker or
            // defender ends (DropBrokenWar); then the war's aim is set when it starts and reviewed yearly, the two sides talk
            // peace once a year, taking the aimed-at city (a rebel's, the capital) wins it, claims and wars over an emperor's
            // title end when won, and a war past the longest a war runs is brought to a stop.
            Run("wars", () => { foreach (War war in new System.Collections.Generic.List<War>(w.LiveWars)) if (war.Alive && WarPatch.DropBrokenWar(war) && war.Alive) WarPatch.update(war); }); yield return true;
            Run("roads", RoadMonth); yield return true;
            while (RoadBuildingSystem.Working && Run("roads", RoadMonth, more: true)) yield return true;
            // The mod's monthly royal-house pass (RoyalHouseSystem.Tick); its links that compile, in its order. City-states
            // and tribes keep one city each; a tribe also follows its people's regime out of the tribal stage, holds its
            // council and abdications, and members leave, are let go or are enfeoffed (TribalFissionService).
            Run("city-states one city", CityStateService.EnforceOneCity); yield return true;
            Run("tribes", TribalFissionService.EnforceOneCity); yield return true;
            Run("tribal assembly", TribalAssemblySystem.Monthly); yield return true;
            Run("royal marriage", RoyalMarriageSystem.Monthly); yield return true;
            Run("palace army", () => { foreach (var realm in w.LiveRealms.ToArray()) PalaceArmySystem.Monthly(realm); }); yield return true;

            // The world's yearly scans, in the mod's order (it ran one of them a frame; each keeps its own calendar and
            // returns at once until it is due). Those not listed still wait on parts not brought over.
            Run("scan: clan branches", ClanBranchSystem.TryYearlyScan); yield return true;
            Run("scan: shared titles", DeJureShareSystem.TryYearlyScan); yield return true;
            Run("scan: ideology spread", IdeologySpreadSystem.TryYearlyScan); yield return true;
            Run("scan: technology", TechnologySystem.TryYearlyScan); yield return true;
            Run("scan: institution drift", InstitutionSystem.TryYearlyCultureDrift); yield return true;
            Run("scan: harsh rule", HarshRuleSystem.TryYearlyKingdomScan); yield return true;
            Run("scan: modernising cultures", CultureModernizationSystem.TryYearlyRealmTransitionScan); yield return true;
            Run("scan: capital loss naming", CapitalLossNamingSystem.TryYearlyScan); yield return true;
            Run("scan: wartime custody", WartimeCustodySystem.TryMonthlyScan); yield return true;
            Run("scan: jimi frontier", JimiSystem.TryMonthlyScan); yield return true;
            Run("scan: internal boundaries", InternalBoundarySystem.TryYearlyScan); yield return true;
            // Where two titles border, and how close that makes them: the month the yearly count falls due it is made whole.
            Run("scan: title affinity", () => { TitleAffinitySystem.TryYearlyScan(); TitleAffinitySystem.Tick(); }); yield return true;
            Run("scan: state debt", StateDebtSystem.TryMonthlyScan); yield return true;
            Run("scan: companies", () => { CompanySystem.TickKingdoms(); for (int slice = 0; slice < 64; slice++) CompanySystem.TickKingdoms(); }); yield return true;
            Run("scan: old capital restored", CoreCapitalRestorationSystem.TryMonthlyScan); yield return true;
            Run("scan: war reparations", WarReparationsSystem.TryMonthlyScan); yield return true;
            Run("scan: sea trade routes", TradeRouteSystem.TryMonthlyScan); yield return true;
            Run("scan: feudal tribute", FeudalVassalService.TryYearlyTribute); yield return true;
            Run("scan: famous talents", FamousTalentSystem.TryYearlyScan); yield return true;
            Run("scan: frontier relations", FrontierRelations.TryYearlyScan); yield return true;
            Run("scan: joint titles", CoTitleSystem.TryYearlyScan); yield return true;
            Run("scan: great powers", GreatPowerDiplomacy.TryYearlyScan); yield return true;
            Run("scan: world order", WorldOrderSystem.TryYearlyScan); yield return true;
            Run("scan: modern diplomacy", ModernDiplomacySystem.TryMonthlyScan); yield return true;
            Run("scan: institution contact", InstitutionSystem.TryYearlyWorldPass); yield return true;
            Run("scan: institution realms", InstitutionSystem.TryYearlyKingdomScan); yield return true;
            Run("scan: papacy", PapacySystem.TryYearlyDiagnose); yield return true;
            Run("scan: legacy institutions", LegacyInstitutionSystem.TryYearlyScan); yield return true;
            // Raids under way, the steppe's own order (SteppeOrderSystem.Monthly), and in midwinter its yearly round.
            Run("scan: nomad raids", NomadRaidSystem.TryMonthlyScan); yield return true;
            Run("scan: far wars", WarReach.TryMonthlyScan); yield return true;
            Run("scan: cities over the years", NationAnnals.YearlyMarks); yield return true;
            Run("scan: life events", LifeEvents.TryYearlyScan); yield return true;
            // Scans that go on in pieces after the call that finds them due are finished here.
            Run("scan: the rest", YearlySlices.PumpAll); yield return true;
            Run("aw3: monthly", () => AW3Systems.Month(w)); yield return true;
            Run("residences and families", w.Lives.Month); yield return true;
            Run("ee: military", () => EeCityMilitarySystem.Month(w)); yield return true;

            if (w.Month % 12 != 0) { Run("population out", () => PopulationBridge.After(w)); yield break; }
            // Realms, cities and people that came about during the year take the culture of where they are.
            Run("culture upkeep", () => CultureGeography.Upkeep(w)); yield return true;
            Run("ambition", AmbitionSystem.Yearly); yield return true;
            Run("hostages", HostageSystem.Yearly); yield return true;
            // RoadBuildingSystem settles road treaties once with annual road upkeep.
            foreach (var empire in w.Empires.list.ToArray())
                if (empire.Alive && empire.CoreKingdom != null && empire.CoreKingdom.Alive)
                    foreach (bool step in EmpireYear(empire)) yield return step;
            Run("aw3: yearly", () => AW3Systems.Year(w)); yield return true;
            Run("population out", () => PopulationBridge.After(w)); yield return true;
        }

        // An empire's year. In the mod one chain ran it (the empire's update, then its constitutional and economic
        // year); that chain still waits on parts not brought over, so its links that compile are called here in
        // the mod's order. Links still missing are simply not there yet; nothing stands in for them.
        static IEnumerable<bool> EmpireYear(Empire empire)
        {
            var state = empire.data.constitutional_economy ??= new ConstitutionalEconomyState();
            state.recent_trade ??= new List<CompletedTradeVoyage>();
            state.stable_culture ??= "";
            // Reforms the empire's court pushes along its people's institution line (in the tribal stage only a
            // confederation pushes them), then the technology drive beside them.
            Run("empire: institutions", () => InstitutionSystem.Update(empire)); yield return true;
            Run("empire: tech drive", () => TechDriveSystem.Update(empire)); yield return true;
            Run("empire: constitution", () => ConstitutionSystem.Update(empire, state)); yield return true;
            Run("empire: parliament", () => ParliamentSystem.Update(empire)); yield return true;
            Run("empire: provincial politics", () => ProvincialPoliticsSystem.Update(empire)); yield return true;
            Run("empire: name contest", () => RealmNamingSystem.Monthly(empire)); yield return true;
            Run("empire: economic cycle", () => EconomicCycleSystem.Update(empire, state)); yield return true;
            Run("empire: labour", () => LabourSystem.Update(empire, state)); yield return true;
            Run("empire: corruption", () => CorruptionSystem.Update(empire)); yield return true;
            Run("empire: ideology dynamics", () => IdeologyDynamicsSystem.Update(empire, state)); yield return true;
            Run("empire: ideology education", () => IdeologyEducationSystem.Update(empire)); yield return true;
            Run("empire: military coup", () => MilitaryCoupSystem.Yearly(empire)); yield return true;
            Run("empire: keju", () => KejuSystem.Yearly(empire)); yield return true;
            Run("empire: court maladies", () => MaladySystem.Yearly(empire)); yield return true;
            Run("empire: ruler quality", () => RulerQualitySystem.Yearly(empire)); yield return true;
            Run("empire: consort kin", () => ConsortKinSystem.Yearly(empire)); yield return true;
            Run("empire: palace army", () => PalaceArmySystem.Yearly(empire)); yield return true;
            Run("empire: title centralisation", () => ModernTitleCentralization.Update(empire)); yield return true;
            Run("empire: companies", () => CompanySystem.Update(empire, state)); yield return true;
            Run("empire: conglomerates", () => ConglomerateSystem.Update(empire, state)); yield return true;
            Run("empire: ancient schools", () => AncientSchoolsSystem.Yearly(empire)); yield return true;
            Run("empire: ethnic rank", () => EthnicRankSystem.Yearly(empire)); yield return true;
            Run("empire: guoye", () => GuoyeSystem.Yearly(empire)); yield return true;
            Run("empire: late imperial", () => LateImperialSystem.Yearly(empire)); yield return true;
            Run("empire: party finance", () => PartyFinanceSystem.Yearly(empire)); yield return true;
            Run("empire: party inner", () => PartyInnerSystem.Yearly(empire)); yield return true;
            Run("empire: party relations", () => PartyRelations.Yearly(empire)); yield return true;
            Run("empire: rites", () => RitesSystem.Yearly(empire)); yield return true;
            Run("empire: reign record", () => ReignRecordSystem.OnYear(empire)); yield return true;
        }
    }
}
