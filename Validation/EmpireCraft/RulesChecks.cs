using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

// Port phase 1: the rule sets brought over from the mod, their data files, the
// host layer they run on, and the ledger that runs them on a world.
public static partial class RulesChecks
{
    static int checks;
    static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
    static bool Near(double a, double b, double tolerance = 1e-6) => Math.Abs(a - b) <= tolerance;

    public static string DataFolder()
    {
        string folder = Path.Combine(Directory.GetCurrentDirectory(), "Assets", "EmpireCraft", "Data");
        if (!Directory.Exists(folder)) throw new Exception("Run from the repository root: " + folder + " not found");
        return folder;
    }

    public static void Rules()
    {
        checks = 0;
        // City stability.
        float calm = CityStabilityRules.Natural(30, 70, 0.05f, 0f, 0f, false, 0f);
        float hungry = CityStabilityRules.Natural(30, 70, 0.05f, 0f, 0f, true, 0f);
        float rotten = CityStabilityRules.Natural(30, 70, 0.9f, 0f, 0f, false, 0f);
        Check(calm > hungry && calm > rotten && calm <= 100f && hungry >= 0f, "famine and corruption must lower natural stability");
        Check(CityStabilityRules.RequiredGarrison(10000, 30f, 1f) > CityStabilityRules.RequiredGarrison(10000, 80f, 1f), "restless cities need more guards");
        Check(CityStabilityRules.RequiredGarrison(10000, 30f, 0f) == 0, "no garrison policy, no guards");
        double carry = 0d; int billed = 0;
        for (int month = 0; month < 120; month++) billed += CityStabilityRules.Invoice(7.3d, ref carry);
        Check(billed == 73 && carry < 1d, "ten years of a 7.3 annual bill must invoice 73, got " + billed);
        Check(Near(CityStabilityRules.Advance(50f, 90f, 0f), 52f) && Near(CityStabilityRules.Advance(50f, 10f, 0f), 48f), "stability walks at most two points a month");
        Check(Near(CityStabilityRules.Suppression(100, 100, 1f), 20f) && CityStabilityRules.Suppression(0, 100, 1f) == 0f, "a full paid garrison holds 20 points");
        var inputs = new[]
        {
            new CityStabilityInput(8000, 1600, 20, 60, 0.2f, 0f, 0f, 10f, false, true, -1, -1),
            new CityStabilityInput(300, 60, -10, 30, 0.6f, 0f, 0.4f, 40f, true, true, -1, -1)
        };
        var batch = CityStabilityMath.Compute(inputs);
        for (int i = 0; i < inputs.Length; i++)
        {
            var single = CityStabilityMath.Compute(inputs[i]);
            Check(single.Natural == batch[i].Natural && single.Guards == batch[i].Guards && single.GovernanceAnnual == batch[i].GovernanceAnnual, "batch and single stability budgets must agree");
        }
        Check(batch[1].Natural < batch[0].Natural && batch[1].Governance > 1f, "a troubled city is governed harder");

        // Treasury books.
        var books = new TreasuryData(); double now = 0d; Func<double, int> since = stamp => (int)Math.Floor(now - stamp);
        long balance = 0;
        for (int month = 0; month < 30; month++)
        {
            now = month;
            TreasuryRules.Record(books, now, since, TreasuryRules.ChangeBalance(ref balance, 100), TreasuryCategory.ResidentTax);
            TreasuryRules.Record(books, now, since, TreasuryRules.ChangeBalance(ref balance, -40), TreasuryCategory.Garrison);
        }
        var report = TreasuryRules.Report(books, now, since);
        Check(balance == 1800 && books.periods.Count == 12, "books keep twelve monthly periods, got " + books.periods.Count);
        Check(report.income == 1200 && report.expense == 480 && report.cash_balance == 720, "twelve-month report " + report.income + "/" + report.expense);
        Check(TreasuryRules.EssentialExpense(books, now, since) == 480, "garrison pay is an essential expense");
        int cityCarry = 0, centralCarry = 0; long toCity = 0, toLocal = 0, toCentral = 0;
        for (int month = 0; month < 100; month++)
        {
            var (city, local, central) = TreasuryRules.SplitTax(37, 30, 45, ref cityCarry, ref centralCarry);
            Check(city + local + central == 37 && city >= 0 && local >= 0 && central >= 0, "a tax split must conserve the tax");
            toCity += city; toLocal += local; toCentral += central;
        }
        Check(toCity == 1110 && toCentral == 1665 && toLocal == 925, "split carries must reach the exact shares over time: " + toCity + "/" + toLocal + "/" + toCentral);
        int[] shares = TreasuryRules.Allocate(100, new[] { 30, 500, 20 });
        Check(shares.Sum() == 100 && shares[0] <= 30 && shares[2] <= 20, "an allocated bill is paid once and within each budget");

        // Corruption and the dynastic cycle.
        Check(Near(CorruptionRules.Leak(1d), 0.5d) && CorruptionRules.Leak(0d) == 0d, "full corruption leaks half the tax");
        Check(CorruptionRules.AnnualOfficeChange(0.8d, true) > 0d && CorruptionRules.AnnualOfficeChange(0d, true, 1d) < CorruptionRules.AnnualOfficeChange(0d, true, 0d), "honest offices clean up, faster with integrity");
        float early = DynasticCycleRules.AnnualGrowth(20, 10f, false, false, 0.1d, false, false, false, 0f);
        float late = DynasticCycleRules.AnnualGrowth(320, 10f, false, false, 0.1d, false, false, false, 0f);
        float crisis = DynasticCycleRules.AnnualGrowth(320, 70f, true, true, 0.7d, true, false, false, 0f);
        Check(early >= DynasticCycleRules.MinGrowth && late > early && crisis > late, "strain grows faster with age and misrule: " + early + "/" + late + "/" + crisis);
        Check(DynasticCycleRules.Carry(90f, DynasticCycleSystem.Transition.Clear) <= 20f && DynasticCycleRules.Carry(90f, DynasticCycleSystem.Transition.Keep) == 90f, "a true change of dynasty sheds most strain");
        Check(DynasticCycleRules.LegitimacyPenalty(100f) == -40 && DynasticCycleRules.LegitimacyPenalty(0f) == 0, "strain costs up to 40 legitimacy");
        Check(MaladySystem.PaceAt(10) < MaladySystem.PaceAt(100) && MaladySystem.PaceAt(100) < MaladySystem.PaceAt(200), "founding decades fester slowly");
        Check(DynasticCycleRules.CollapseUprisingChance(25) == 0f && DynasticCycleRules.CollapseUprisingChance(0) > DynasticCycleRules.CollapseUprisingChance(15), "uprisings follow a legitimacy collapse");

        // Institutions, court, parties, peerage.
        Check(InstitutionRules.CalculateAnnualProgress(10f, 80f, 10f) > InstitutionRules.CalculateAnnualProgress(10f, 20f, 70f), "support speeds a reform");
        Check(InstitutionRules.ResolveStage(0f) != InstitutionRules.ResolveStage(100f), "a finished reform is in another stage");
        Check(InstitutionRules.IsTierAbsorbable(4, 3, 1) && !InstitutionRules.IsTierAbsorbable(9, 2, 1) && !InstitutionRules.IsTierAbsorbable(3, 3, 1), "only institutions a step ahead can be absorbed");
        Check(CourtCrisisRules.GrievanceChange(10, true, 0f) > CourtCrisisRules.GrievanceChange(90, false, 50f), "a weak throne and a boycott breed grievance");
        var crowd = new Dictionary<PartyIdeology, int> { [PartyIdeology.Conservatism] = 400, [PartyIdeology.SocialDemocracy] = 900, [PartyIdeology.Confucianism] = 5000 };
        var pressure = PartyOpeningRules.Measure(crowd, PartyIdeology.Conservatism);
        Check(pressure.HasChallenge && pressure.Challenger == PartyIdeology.SocialDemocracy, "ancient schools do not count as a party challenge");
        Check(IdeologyFamilies.IsAncient(PartyIdeology.Legalism) && !IdeologyFamilies.IsAncient(PartyIdeology.Communism) && IdeologyFamilies.IsLeft(PartyIdeology.Communism), "ideology families");
        var tree = new Dictionary<string, string[]> { ["father"] = new[] { "elder", "younger" }, ["elder"] = new[] { "grandson" }, ["younger"] = new string[0], ["grandson"] = new string[0] };
        var ids = new Dictionary<string, long> { ["father"] = 1, ["elder"] = 2, ["younger"] = 3, ["grandson"] = 4 };
        string heir = PeerageSuccessionRules.FindDescendant("father", p => tree[p], p => true, p => p != "elder", p => ids[p]);
        Check(heir == "grandson", "a dead eldest son's line comes before his brother, got " + heir);
        Check(OfficialRankRules.Ratchet(5, 3) == 3 && OfficialRankRules.Ratchet(2, 6) == 2 && OfficialRankRules.Clamp(-4) == 0, "a rank only ratchets upward");
        Check(Enum.IsDefined(typeof(RegimeType), RegimeType.LvLing) && Enum.GetValues(typeof(TemporaryFactionType)).Length > 50, "regime and claim catalogues are present");

        // Host layer.
        Check(EcColorUtility.TryParseHtmlString("#FF8000", out EcColor orange) && orange.Rgb == 0xFF8000u && !EcColorUtility.TryParseHtmlString("nope", out _), "html colours");
        Check(EcColor.HSVToRGB(0f, 1f, 1f).Rgb == 0xFF0000u && EcColor.HSVToRGB(1f / 3f, 1f, 1f).Rgb == 0x00FF00u && EcColor.HSVToRGB(0.5f, 0f, 0.5f).Rgb == 0x808080u, "hsv colours");
        Check(EcMath.Clamp01(1.5f) == 1f && EcMath.RoundToInt(2.6f) == 3 && EcMath.Lerp(0f, 10f, 0.25f) == 2.5f, "math helpers");
        LM.Clear(); LM.LoadJson("{\"class_peasant\":\"农民\",\"n\":3}");
        Check(SocialClass.Peasant.ToTranslate() == "农民" && LM.Get("missing_key") == "missing_key" && LM.Count == 1, "text table");
        { string csv = Path.Combine(Path.GetTempPath(), "ec_locales_check.csv"); File.WriteAllText(csv, "\uFEFFkey,cz,en,ch\nk1,国,Realm,國\nk2,\"甲,乙\",\"A, B\",甲乙\n\n");
          string was = LM.Language; LM.Language = "ch"; int read = LM.LoadLocales(csv); bool ch = LM.Get("k1") == "國"; LM.Language = "en"; LM.LoadLocales(csv); bool en = LM.Get("k2") == "A, B"; LM.Language = was;
          Check(read == 2 && ch && en && LM.LoadLocales(csv + ".missing") == 0, "CSV texts: the column of the loaded language, quoted fields"); File.Delete(csv); }
        Console.WriteLine("PASS ported rules (" + checks + " checks)");
    }

    // A sample of the second batch (everything the closure run found portable).
    public static void MoreRules()
    {
        checks = 0;
        var heap = new MinHeap<int>(); var order = new List<float>();
        for (int i = 0; i < 200; i++) heap.Push((i * 7919) % 211, i);
        while (heap.Count > 0) order.Add(heap.Pop().key);
        Check(order.Count == 200 && order.SequenceEqual(order.OrderBy(k => k)), "the heap pops in key order");
        var buckets = new HashSet<int>();
        for (int a = 0; a < 64; a++) for (int b = 0; b < 64; b++) buckets.Add(PackedKeyComparer.Instance.GetHashCode(((long)a << 32) | (uint)b) & 0xFFFF);
        Check(buckets.Count > 3900, "packed pair keys spread over the hash space, " + buckets.Count + " of 4096 distinct");

        Check(StateDebtRules.AnnualRate(true, 100, false) < StateDebtRules.AnnualRate(false, 20, true) && StateDebtRules.AnnualRate(false, 0, true) <= 0.12f, "weak, unbanked states borrow dearer, capped at 12%");
        double carry = 0d; long interest = 0;
        for (int month = 0; month < 12; month++) interest += StateDebtRules.MonthlyInterest(1000, 0.07f, ref carry);
        Check(interest == 70 && carry < 1e-6, "a year of monthly interest adds up to the annual rate, got " + interest);
        Check(StateDebtRules.Annualize(new long[] { 1200, 0 }, 2) == 0 && StateDebtRules.Annualize(Enumerable.Repeat(10L, 12).ToList(), 12) == 120, "one windfall month is not a yearly income");

        double taxCarry = 0d; long taxed = 0;
        for (int month = 0; month < 40; month++) taxed += SectorTaxRules.Assess(33.3d, 0.1d, TreasuryCategory.LandTax, ref taxCarry);
        Check(Math.Abs(taxed + taxCarry - 133.2d) < 1e-6, "sector tax keeps its fractions, " + taxed + " + " + taxCarry);
        Check(SectorTaxRules.Rate(0.1d, TreasuryCategory.CommercialTax) > SectorTaxRules.Rate(0.1d, TreasuryCategory.LandTax) && SectorTaxRules.Rate(0d, TreasuryCategory.CommercialTax) == 0d, "trade is taxed above land; a zero rate stays zero");

        // Five electors, three candidates: a clear majority wins outright, a split goes to a run-off.
        var clear = ImperialElectionRules.Tally(new float[,] { { 9, 1, 1 }, { 8, 2, 1 }, { 7, 1, 3 }, { 1, 9, 1 }, { 1, 1, 9 } });
        Check(clear.winner == 0 && !clear.runoff && clear.winnerVotes == 3, "three of five votes elect outright");
        var split = ImperialElectionRules.Tally(new float[,] { { 9, 1, 2 }, { 8, 2, 1 }, { 1, 9, 2 }, { 1, 8, 2 }, { 1, 5, 9 } });
        Check(split.runoff && split.winner == 1 && split.winnerVotes == 3, "a split college goes to a run-off, winner " + split.winner);

        var touched = new int[1000];
        ParallelWork.For(touched.Length, i => System.Threading.Interlocked.Increment(ref touched[i]));
        Check(touched.All(n => n == 1), "parallel work covers every index exactly once");
        Console.WriteLine("PASS second batch sample (" + checks + " checks)");
    }

    // The mod code brought over member by member: the state it hangs on entities works on ours.
    public static void Generated()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-GENERATED", TerrainPreset.Continents, default);
        var w = Start(map); EmpireWorld.Current = w;
        Realm realm = w.LiveRealms[0], other = w.LiveRealms[1]; City city = realm.Capital;
        var state = realm.GetOrCreate();
        Check(state != null && ReferenceEquals(state, realm.GetOrCreate()) && !ReferenceEquals(state, other.GetOrCreate()), "a realm keeps one state record of its own");
        // An opening village can legitimately read and cache its capital's culture while receiving a name.
        int free = Enumerable.Range(0, map.Count).First(t => w.Settleable(t) && w.TileCity[t] < 0);
        var newTown = WorldOps.FoundCity(w, free, other, "New town");
        Check(newTown.GetOrCreate(true) == null && !ExtensionManager<City, CityExtension.CityExtraData>._table.TryGetValue(newTown, out _),
            "asking for saved state does not create it");
        city.GetOrCreate().Money = 1234;
        Check(city.GetTreasuryBalance() == 1234 && city.GetMoney() == 1234, "city treasury reads back through the ported accessors");
        Check(ReferenceEquals(city.GetOrCreate(true), city.GetOrCreate()), "created state is found again");
        // A second world shares nothing with the first.
        var w2 = Start(map);
        Check(w2.LiveRealms[0].Capital.GetTreasuryBalance() == 0 && !ReferenceEquals(w2.LiveRealms[0].GetOrCreate(), state), "state belongs to the entity, not to the id");
        Check(realm.Record == realm && realm.Key == realm.Id && !realm.IsGone() && realm.Ruler.IsRuler() && realm.Ruler.Realm == realm, "entity members the ported code asks for");
        var store = new RecordStore<KingdomTitle, KingdomTitleData>();
        var title = store.NewObject(); var second = store.NewObject();
        Check(title.Key == 1 && second.Key == 2 && store.Get(2) == second && title.Alive && store.Count == 2, "a record store hands out keys and finds by key");
        store.RemoveObject(title);
        Check(title.IsGone() && store.Get(1) == null && store.Count == 1 && store.NewObject().Key == 3, "a removed record is gone and its key is not reused");
        EcRandom.Seed(w.Seed, 7); float first = EcRandom.value; int pick = EcRandom.Range(0, 100);
        EcRandom.Seed(w.Seed, 7);
        Check(EcRandom.value == first && EcRandom.Range(0, 100) == pick && first >= 0f && first < 1f && pick >= 0 && pick < 100, "the random stream replays from its seed");
        // Unexplored plains use stable city and resource keys even in a newly launched process.
        var plains = Enumerable.Range(0, 24).Select(id => new City { Id = id }).ToArray();
        var copperSites = plains.Where(site => MineralResourceSystem.HasDeposit(site, "copper", 0.6f)).Select(site => site.Id);
        Check(copperSites.SequenceEqual(new[] { 2, 3, 4, 7, 17, 20, 22 }), "the same plains yield the same newly surveyed copper deposits across process launches");
        CityPopulationSystem.Get(plains[0]).deposits_fixed["copper"] = true;
        Check(MineralResourceSystem.HasDeposit(plains[0], "copper", 0.6f), "a survey already recorded in a save keeps its original outcome");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS generated code sample (" + checks + " checks)");
    }

    // Wars: sides, leaders, leaving, ending, a fallen realm, and the save.
    public static void Wars()
    {
        // This fixture exercises the base war ledger, including same-month peace.
        // Running a campaign first installs the ported minimum-war-duration policy.
        // Isolate the ledger just as Alliances does, and restore the caller's mode.
        bool enabled = PortedSystems.Enabled;
        try
        {
            PortedSystems.Enabled = false;
            CheckBaseWarLedger();
        }
        finally { PortedSystems.Enabled = enabled; }
    }

    static void CheckBaseWarLedger()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-WARS", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        Realm a = w.LiveRealms[0], b = w.LiveRealms[1], c = w.LiveRealms[2], d = w.LiveRealms[3];
        var war = w.StartWar(a, b, WarKinds.Normal);
        Check(a.IsAtWarWith(b) && b.IsEnemy(a) && a.HasEnemies() && !c.HasEnemies() && w.HasWars() && ReferenceEquals(w.StartWar(a, b), war), "a declared war is known to both sides and not declared twice");
        war.JoinAttackers(c); war.JoinDefenders(d); war.JoinDefenders(d);
        Check(c.IsAtWarWith(b) && c.IsAtWarWith(d) && a.IsOnSameSide(c) && !a.IsAtWarWith(c) && a.GetEnemies().Count == 2 && war.IsAttacker(c) && war.HasRealm(d) && war.Defenders.Count == 2, "allies join a side once");
        Consistent(w, "at war");
        var bytes = EmpireSave.Encode(w); var loaded = EmpireSave.Decode(bytes, w.Map);
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes) && loaded.LiveWars.Count == 1 && loaded.LiveRealms[0].IsAtWarWith(loaded.LiveRealms[1]) && loaded.LiveRealms[2].GetEnemies().Count == 2, "a running war survives the save");
        Check(EmpireSave.Decode(EmpireSave.Encode(w, 2), w.Map).Wars.Count == 0, "a version-2 section loads without wars");
        war.Leave(a);
        Check(war.MainAttacker == c && !a.HasEnemies() && war.Alive && war.PastAttackers.Contains(a), "the lead passes on when the leader leaves");
        war.Leave(c);
        Check(war.HasEnded() && war.Outcome == WarOutcome.Defenders && !b.HasEnemies() && !w.HasWars() && w.WarByKey(war.Key) == null, "a side left empty has lost");
        Consistent(w, "after the war");
        var second = w.StartWar(a, b, WarKinds.Rebellion);
        Check(second != war && second.IsTotalWar() && second.Id == 1, "old enemies can fight a new war");
        w.EndWar(second, WarOutcome.Peace);
        Check(!a.IsAtWarWith(b) && second.Outcome == WarOutcome.Peace && second.DurationMonths() == 0, "peace ends the war for everyone");
        var third = w.StartWar(d, c);
        foreach (var city in d.Cities.ToArray()) WorldOps.TransferCity(w, city, a);
        Check(!d.Alive && third.HasEnded() && third.Outcome == WarOutcome.Defenders && !c.HasEnemies(), "a fallen realm leaves its wars");
        Consistent(w, "after a realm fell");
        Run(w, 5, x => Consistent(x, "year " + x.Year));
        Check(w.Annals.Entries.Count(e => e.Kind == AnnalKind.WarStarted) == 3 && w.Annals.Entries.Count(e => e.Kind == AnnalKind.WarEnded) == 3, "the annals record every war");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS wars (" + checks + " checks)");
    }

    // What a person carries beyond the family record, and that it is saved.
    public static void People()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-PEOPLE", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        Person ruler = w.LiveRealms[0].Ruler, other = w.LiveRealms[1].Ruler;
        Check(ruler.Renown == 0 && ruler.TraitCount == 0 && !ruler.HasTrait("wise"), "people start without standing or traits");
        // Talents are drawn at birth: 1 to 19 each, fixed by the world and the person, and not all alike.
        var talents = w.People.SelectMany(p => new[] { p.Stewardship, p.Warfare, p.Intelligence, p.Diplomacy }).ToList();
        Check(talents.All(v => v >= 1 && v <= 19) && talents.Distinct().Count() > 10 && Math.Abs(talents.Average() - 10) < 1.5 && ruler.Stats["warfare"] == ruler.Warfare &&
              Start(map).People.Select(p => p.Warfare).SequenceEqual(w.People.Select(p => p.Warfare)), "talents are drawn at birth, the same for the same world");
        w.Activate();
        ruler.AddRenown(40); ruler.AddRenown(-100); ruler.AddRenown(25); ruler.AddMoney(300); ruler.AddMoney(-50);
        ruler.Stewardship = 7; ruler.Warfare = 3; ruler.Intelligence = 9; ruler.Diplomacy = 5;
        Check(ruler.Renown == 25 && ruler.Money == 250 && ruler.Stats["intelligence"] == 9f && ruler.Stats["nonsense"] == 0f, "renown does not go below zero; talents read by name");
        Check(ruler.AddTrait("wise") && !ruler.AddTrait("wise") && ruler.AddTrait("frugal") && ruler.HasTrait("wise") && ruler.RemoveTrait("frugal") && !ruler.HasTrait("frugal") && ruler.TraitCount == 1 && !other.HasTrait("wise"), "traits are a set of ids on the person");
        Check(ruler.IsMale() && !ruler.IsFemale() && ruler.IsFitToRule() && ruler.HasRealm() && !ruler.IsWarrior() && ruler.GetParents().Count() == 0 && ruler.GetChildren().All(c => c.GetParents().Contains(ruler)), "what the ported code asks about a person");
        var bytes = EmpireSave.Encode(w); var loaded = EmpireSave.Decode(bytes, w.Map);
        var again = loaded.People[ruler.Id];
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes) && again.Renown == 25 && again.Money == 250 && again.Intelligence == 9 && again.HasTrait("wise") && again.TraitCount == 1, "person attributes survive the save");
        Check(EmpireSave.Decode(EmpireSave.Encode(w, 3), w.Map).People[ruler.Id].Renown == 0, "a version-3 section loads people without attributes");
        var child = ruler.Children.FirstOrDefault();
        if (child != null) { child.JoinCity(other.City); Check(child.City == other.City && child.Realm == other.Realm, "a person who moves belongs to the new city's realm"); }
        var deadChild = WorldOps.Birth(w, "夭子", Sex.Male, ruler.Clan, ruler.City, father: ruler, ageYears: 1);
        WorldOps.Death(w, deadChild);
        Check(ruler.Children.Contains(deadChild) && !ruler.GetChildren().Contains(deadChild) && !ruler.GetChildren(false).Contains(deadChild), "GetChildren only yields living children");
        SpecificClanManager.CheckSpecificClan(ruler, false);
        Check(ruler.GetPersonalIdentity() != null, "CheckSpecificClan succeeds on a parent with deceased children");
        var branch = w.NewClan(ruler);
        Check(ruler.Clan == branch && ruler.Throne.RulingClan == branch && EmpireInvariants.Check(w).Count == 0 && EmpireSave.Decode(EmpireSave.Encode(w), w.Map).Realms[ruler.Throne.Id].RulingClan.Id == branch.Id, "changing a reigning ruler's clan keeps Throne.RulingClan and save invariants consistent");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS people (" + checks + " checks)");
    }

    // The population is a number; only persons on record are entities. Faiths and cultures are records held by realms, cities and persons.
    public static void Beliefs()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-BELIEFS", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        Run(w, 2);
        var realm = w.LiveRealms[0]; var other = w.LiveRealms[1]; var capital = realm.Capital; var ruler = realm.Ruler;
        Check(capital.People.Contains(ruler) && capital.People.All(p => p.Alive && p.City == capital) && capital.PopulationCount() > capital.People.Count, "a city's people on record are a handful; its population is a number");
        Check(realm.People.Contains(ruler) && realm.People.All(p => p.Realm == realm) && !realm.People.Intersect(other.People).Any() && realm.PopulationCount() == (int)realm.Cities.Sum(c => c.Population), "a realm's headcount is the sum of its cities");
        Check(realm.Warriors() == realm.Cities.Sum(c => w.Ledger.City(c.Id).Garrison) && w.LiveRealms.Sum(r => (long)r.Warriors()) > 0 && capital.Warriors() == w.Ledger.City(capital.Id).Garrison, "troops are the guards on the books");
        Check(ruler.Cell == capital.SeatCell() && new Person().Cell == null, "a person is at the seat of the home city");
        var heir = capital.People.FirstOrDefault(p => p != ruler);
        if (heir != null) { WorldOps.Death(w, heir); Check(!capital.People.Contains(heir) && !realm.People.Contains(heir), "the dead leave the record of the living"); }

        Check(w.Religions.Count == 0 && !realm.HasReligion() && !capital.HasReligion() && !ruler.HasReligion() && !realm.HasCulture(), "nobody holds a faith or a culture until a system gives one");
        var faith = w.Religions.NewReligion(ruler); faith.Name = "Sun";
        Check(faith.Key == 1 && faith.Alive && faith.data.creator_id == ruler.Key && faith.data.creator_kingdom_id == realm.Key && faith.Age() == 0 && !ruler.HasReligion() && w.Religions.Get(1) == faith, "a new faith is on record and followed by nobody");
        realm.SetReligion(faith); capital.SetReligion(faith); ruler.SetReligion(faith);
        Check(realm.HasReligion() && faith.Realms.SequenceEqual(new[] { realm }) && faith.Cities.SequenceEqual(new[] { capital }) && faith.Followers() == (long)capital.Population && !other.HasReligion(), "a faith's following is the headcount of the cities that hold it");
        var sect = w.Religions.NewReligion(other.Ruler); sect.Name = "Moon"; other.Capital.SetReligion(sect);
        w.Religions.RemoveObject(sect);
        Check(sect.Key == 2 && !sect.Alive && sect.IsGone() && !other.Capital.HasReligion() && w.Religions.Get(2) == null && w.Religions.Count == 1, "a faith struck from the record is held by nobody");
        var folk = w.Cultures.NewCulture(ruler); folk.Name = "River"; realm.SetCulture(folk); capital.SetCulture(folk);
        Check(folk.AddTrait("farming") && !folk.AddTrait("farming") && folk.AddTrait("bronze") && folk.HasTrait("farming") && folk.RemoveTrait("bronze") && folk.TraitCount == 1 && folk.Cities.Count == 1 && realm.HasCulture() && capital.Culture == folk, "a culture carries traits and is held like a faith");
        Run(w, 3);
        Check(faith.Age() == 3 && EmpireInvariants.Check(w).Count == 0, "a faith ages with the world");
        Check(GameClock.MonthOf(0) == 1 && GameClock.MonthOf(23.5) == 12 && GameClock.YearOf(24) == w.StartYear + 2 && GameClock.DateText(13) == (w.StartYear + 1) + "年2月" && GameClock.Now + GameClock.MonthLength == w.Month + 1, "a timestamp is a world month");

        var bytes = EmpireSave.Encode(w); var loaded = EmpireSave.Decode(bytes, w.Map);
        var again = loaded.Realms[realm.Id];
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes) && again.Religion != null && again.Religion.Name == "Sun" && again.Religion.Key == 1 && again.Capital.Religion == again.Religion && loaded.People[ruler.Id].Religion == again.Religion &&
              again.Culture.Name == "River" && again.Culture.HasTrait("farming") && again.Culture.TraitCount == 1 && again.World == loaded && again.Religion.World == loaded, "faiths, cultures and their holders survive the save");
        Check(loaded.Cities[other.Capital.Id].Religion == null && loaded.Religions.Count == 1 && loaded.Religions.NewReligion(null).Key == 3, "a struck faith is not saved and its key is not handed out again");
        var old = EmpireSave.Decode(EmpireSave.Encode(w, 4), w.Map);
        Check(old.Religions.Count == 0 && old.Cultures.Count == 0 && !old.Realms[realm.Id].HasReligion() && old.Realms[realm.Id].World == old, "a version-4 section loads without faiths");
        Cultures.SetFamily(folk, "Huaxia");
        var families = EmpireSave.Decode(EmpireSave.Encode(w), w.Map);
        Check(Cultures.FamilyOf(folk) == "Huaxia" && Cultures.FamilyOf(null) == "" && Cultures.FamilyOf(families.Realms[realm.Id].Culture) == "Huaxia" &&
              Cultures.FamilyOf(EmpireSave.Decode(EmpireSave.Encode(w, 5), w.Map).Realms[realm.Id].Culture) == "" && folk.GetOnomasticData(EntityKind.Realm) == null, "a culture's family of rules is saved from version 6");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS population and beliefs (" + checks + " checks)");
    }

    // Small things the entry points of the ported systems ask the host: world laws, the loading flag, chance.
    public static void HostSwitches()
    {
        checks = 0;
        WorldLaws.Reset();
        Check(WorldLaws.All.Count >= 30 && WorldLaws.Get("ban_empire") == WorldLaws.BanEmpire && WorldLaws.Get("nonsense") == null && WorldLaws.All.Select(l => l.Id).Distinct().Count() == WorldLaws.All.Count, "world laws are found by id, each once");
        Check(WorldLaws.Rebellions.IsEnabled() && WorldLaws.Diplomacy.IsEnabled() && WorldLaws.CivArmy.IsEnabled() && !WorldLaws.BanEmpire.IsEnabled() && !WorldLaws.BanAiWar.IsEnabled(), "the defaults: the world plays, nothing is banned");
        WorldLaws.BanEmpire.Toggle(true); bool on = WorldLaws.BanEmpire.IsEnabled(); WorldLaws.Reset();
        Check(on && !WorldLaws.BanEmpire.IsEnabled() && WorldLaws.All.All(l => l.Enabled == l.Default), "a law is switched and reset");
        Check(!GameClock.Loading, "no world is loading");
        EcRandom.Seed(42, 1); int hits = 0; for (int i = 0; i < 4000; i++) if (EcRandom.Chance(0.25f)) hits++;
        Check(hits > 850 && hits < 1150 && !EcRandom.Chance(0f) && EcRandom.Chance(1f), "chance follows its probability");
        Check(Near(EcMath.Sin(EcMath.PI / 2f), 1.0, 1e-5) && Near(EcMath.Cos(0f), 1.0) && Near(EcMath.Log10(1000f), 3.0, 1e-5) && Near(EcMath.Atan2(1f, 1f) * EcMath.Rad2Deg, 45.0, 1e-4), "the maths the ported code asks for");
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-HOST", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        var realm = w.LiveRealms[0]; var capital = realm.Capital;
        Check(realm.CountCities() == realm.Cities.Count && realm.HasCities() && realm.CountZones() == realm.Cities.Sum(c => c.Tiles.Count) && capital.CountZones() == capital.Tiles.Count && Land.ZoneSize == 1, "a realm counts its cities and cells");
        capital.SetLeader(realm.Ruler); bool led = capital.HasLeader() && realm.Ruler.IsCityLeader(); capital.RemoveLeader();
        Check(led && !capital.HasLeader() && !realm.Ruler.IsCityLeader(), "a city's leader is set and removed");
        Check(realm.KindOfEntity == EntityKind.Realm && capital.KindOfEntity == EntityKind.City && realm.Ruler.KindOfEntity == EntityKind.Person && realm.RulingClan.KindOfEntity == EntityKind.Clan &&
              realm.GetSpecies() == "human" && capital.GetSpecies() == "human" && capital.HasRealm() && realm.Ruler.Asset.Id == "human" && !realm.Ruler.Asset.IsBoat && realm.Ruler.Asset.Civ &&
              !realm.Ruler.HasArmy() && !realm.Ruler.IsArmyCaptain && realm.Ruler.Job == null && realm.GetRulingClan() == realm.RulingClan, "what kind of thing an entity is; one people; no armies of persons");
        var host = new Army { Id = 1, City = capital, Captain = realm.Ruler, Soldiers = 300 }; realm.Ruler.Army = host;
        var seatCell = capital.SeatCell();
        Check(host.Alive && host.GetRealm() == realm && host.People.Count == 1 && realm.Ruler.IsArmyCaptain && host.KindOfEntity == EntityKind.Army, "an army is a number of soldiers and a captain");
        realm.Ruler.Army = null;
        TraitKinds.Clear(); TraitKinds.Set("wise", TraitType.Positive); TraitKinds.Set("cruel", TraitType.Negative);
        Check("wise".TraitKindOf() == TraitType.Positive && "cruel".TraitKindOf() == TraitType.Negative && "tall".TraitKindOf() == TraitType.Other, "a trait counts for, against or neither way");
        TraitKinds.Clear();
        Check(w.Books.Count == 0 && w.Plots.Count == 0 && w.Books.GenerateNewBook(realm.Ruler) == null && !w.Plots.NewObject().IsActive() == false && w.Plots.Count == 1 &&
              seatCell.Building == null && new Building { Id = 7 }.Alive && new Building { Removed = true }.IsGone(), "books and plots are stores that start empty; nothing is built as an object");
        Check(capital.GetPopulationMaximum() > 150 && capital.GetPopulationMaximum() == (int)SkeletonRules.Capacity(w, capital) && new[] { 3, 5, 7 }.GetRandom() >= 3 && new List<int>().GetRandom() == 0 &&
              new Building().Books == null && !WarBoxCompatibility.Loaded, "a city's capacity; a pick from a list; no bookshelves; no other mod");
        Check(capital.Buildings.Count == 0 && !capital.HasBuildingType("type_docks") && capital.GetBuildingWithBookSlot() == null && BuildingKinds.Table.Get("house") == null &&
              GameOptions.All["language"].StringVal == LM.Language && GameOptions.Get("nonsense") == null, "no building objects, no table of kinds; the language option follows the loaded texts");
        var other = w.LiveRealms[1]; var subject = capital.People.FirstOrDefault(p => p != realm.Ruler);
        if (subject != null)
        {
            subject.SetRealm(other); realm.Ruler.SetRealm(other);
            Check(subject.Realm == other && subject.City == other.Capital && realm.Ruler.Realm == realm, "a subject goes over to another realm; a reigning ruler does not");
            int realms = w.LiveRealms.Count; var seat = other.Capital; int annals = w.Annals.Entries.Count;
            Check(seat.MakeOwnRealm(other.Ruler) == null && w.LiveRealms.Count == realms, "a reigning ruler founds no second realm");
            var risen = seat.MakeOwnRealm(subject, rebellion: true);
            Check(risen != null && risen.Ruler == subject && risen.Capital == seat && seat.Realm == risen && risen.Name == seat.Name && subject.Throne == risen && risen.World == w &&
                  w.Annals.Entries.Skip(annals).Any(e => e.Kind == AnnalKind.Secession) && EmpireInvariants.Check(w).Count == 0, "a city stands up as its own realm");
            subject.Die(true, DeathCause.Weapon, false, false); subject.Die();
            Check(!subject.Alive && risen.Ruler == null && risen.PreviousRuler == subject && subject.DeathMonth == w.Month, "a person dies by a system's hand, once");
            EmpireSimulation.Month(w);
            Check(EmpireInvariants.Check(w).Count == 0 && (risen.Ruler != null || !risen.Alive), "the vacant throne is settled within the month");
        }
        EmpireWorld.Current = null;
        Console.WriteLine("PASS host switches (" + checks + " checks)");
    }

    // Economic circles rank cities by wealth and move people to their center. City keys start again
    // in the next world, even when the player opens it within the same rendered frame.
    public static void WealthAcrossWorlds()
    {
        checks = 0;
        var map = FlatGenerator.Generate(128, 64, "EMPIRE-WEALTH-CACHE", TerrainPreset.Continents, default);
        var first = Start(map);
        PopulationBridge.Before(first);
        foreach (var city in first.Cities)
        {
            var data = CityPopulationSystem.Get(city);
            data.last_income = data.private_savings = 1e8f;
        }
        foreach (var city in first.Cities) WealthMap.Bucket(WealthMap.Score(city));
        var second = Start(map);
        var current = second.Cities.Select(CityConstructionSystem.Wealth).ToArray();
        var ranked = current.OrderBy(value => value).ToArray();
        Check(second.Cities.Select(WealthMap.Score).SequenceEqual(current), "cities sharing the previous world's keys have this world's wealth");
        Check(current.All(score => WealthMap.Bucket(score) == Math.Min(4, Array.BinarySearch(ranked, score) * 5 / ranked.Length)),
            "wealth percentiles use only the cities in the current world");
        Console.WriteLine("PASS wealth across worlds (" + checks + " checks)");
    }

    public static void FeudalPowerAcrossWorlds()
    {
        checks = 0;
        var map = FlatGenerator.Generate(128, 64, "EMPIRE-WAR-POWER", TerrainPreset.Continents, default);
        var first = Start(map);
        var original = first.LiveRealms[0];
        first.Ledger.City(original.Capital.Id).Garrison += 100000;
        original.RefreshNationalPower(true);
        double former = FeudalVassalService.GetWarPower(original, true);
        var second = Start(map);
        var current = second.RealmByKey(original.Key);
        double opening = current.GetNationalPower();
        Check(former != opening && FeudalVassalService.GetWarPower(current, true) == opening,
            "the defending realm's coalition strength comes from the active world when realm keys repeat");
        second.Month++;
        second.Ledger.City(current.Capital.Id).Garrison += 200000;
        current.RefreshNationalPower(true);
        double changed = current.GetNationalPower();
        Check(changed != opening && FeudalVassalService.GetWarPower(current, true) == changed,
            "a later simulation month refreshes coalition strength within the same rendered frame");
        Console.WriteLine("PASS feudal strength across worlds and months (" + checks + " checks)");
    }

    // The first yearly entry point of a ported system that compiles whole: a dissolute ruler's palace
    // spends part of the realm's yearly income. Run here by hand on the mod's own books; the
    // simulation does not call it yet (nothing forms empires or grades rulers).
    public static void FirstEntry()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-ENTRY", TerrainPreset.Continents, default);
        PortedSystems.Enabled = false;   // one entry point by hand: nothing else may touch the books
        var w = Start(map); w.Activate();
        var realm = w.LiveRealms[0]; var ruler = realm.Ruler;
        var empire = w.Empires.NewObject(); empire.CoreKingdom = realm;
        Check(empire.Emperor == ruler && w.Empires.Get(empire.Key) == empire, "an empire on record with its core realm and emperor");
        for (int month = 0; month < 12; month++) { EmpireSimulation.Month(w); realm.AddMoney(1000, TreasuryCategory.LandTax); }
        long income = StateDebtSystem.AnnualStableIncome(realm); int before = realm.GetMoney();
        // One treasury: what the ported systems add and spend is the balance on the world's ledger, beside the skeleton's own taxes.
        Check(before == (int)w.Ledger.Realm(realm.Id).Treasury && before >= 12000 && income >= 12000, "a year of land tax on the realm's one treasury");
        Check(RulerQualitySystem.Of(ruler) == RulerQualitySystem.Grade.Average, "an ungraded ruler is average");
        RulerQualitySystem.Yearly(empire);
        Check(realm.GetMoney() == before, "an average ruler's palace costs nothing extra");
        ruler.AddTrait("dissoluteRuler");
        Check(RulerQualitySystem.Of(ruler) == RulerQualitySystem.Grade.Dissolute && RulerQualitySystem.IsBad(ruler) && RulerQualitySystem.Indulgent(ruler), "a trait makes the grade");
        RulerQualitySystem.Yearly(empire);
        int cost = before - realm.GetMoney();
        Check(cost > 0 && cost == (int)Math.Min(before, (long)(income * 0.15f)), "a dissolute ruler's palace spends 15% of the yearly income");
        var report = TreasurySystem.Report(realm);
        Check(report != null && report.months > 0, "the spending is on the books");
        ReignRecordSystem.OnYear(empire);
        PortedSystems.Enabled = true;
        EmpireWorld.Current = null;
        Console.WriteLine("PASS first live entry (" + checks + " checks): income " + income + ", palace " + cost);
    }

    // World news: a kind's template filled with the message's texts, how loud it is, and the world's log.
    public static void NewsChecks()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        Check(NewsKinds.All.Count >= 90 && NewsKinds.Get(WorldNews.GenericKind) == NewsKinds.empirecraft_event_log && NewsKinds.Get("nonsense") == null &&
              NewsKinds.All.Select(k => k.Id).Distinct().Count() == NewsKinds.All.Count, "news kinds are found by id, each once");
        int withText = NewsKinds.All.Count(k => LM.Has(k.Id));
        Check(withText >= NewsKinds.All.Count * 9 / 10, "nearly every kind has a template in the language file (" + withText + "/" + NewsKinds.All.Count + ")");
        Check(NewsKinds.become_new_empire_log.Major && NewsKinds.restore_historcial_empire.Major && NewsKinds.empire_crashed == null && !NewsKinds.change_city_name_log.Major && !NewsKinds.empirecraft_event_log.Major, "the big kinds are marked");
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-NEWS", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        var realm = w.LiveRealms[0];
        var crowned = new News(NewsKinds.become_new_empire_log, "甲", "乙") { Realm = realm, Color1 = realm.GetColor().ColorText };
        string line = crowned.Text();
        Check(line.Contains("甲") && line.Contains("乙") && !line.Contains("$") && crowned.KindId == "become_new_empire_log" && crowned.GetKind().LocaleId() == "become_new_empire_log", "a template is filled with the message's texts: " + line);
        crowned.Add();
        var top = w.News.Items[w.News.Items.Count - 1];
        Check(w.News.Items.Count == 1 && top.Text == line && top.Level == NewsLevel.Major && top.Public && top.OnScreen && top.RealmId == realm.Id && top.Month == w.Month && top.Group == "emperors", "a major kind is heard everywhere");
        new News(NewsKinds.change_city_name_log, "甲", "旧", "新").Add();
        top = w.News.Items[w.News.Items.Count - 1];
        Check(top.Level == NewsLevel.History && !top.Public && !top.OnScreen && top.RealmId == -1, "an everyday kind goes on the log quietly");
        WorldNews.Pending = NewsLevel.Minor; WorldNews.PendingRealm = realm;
        new News(NewsKinds.empirecraft_event_log, "市面缺粮").Add();
        top = w.News.Items[w.News.Items.Count - 1];
        Check(top.Text == "市面缺粮" && top.Level == NewsLevel.Minor && !top.Public && !top.OnScreen && top.RealmId == realm.Id, "free text is as loud as the poster says");
        WorldNews.Pending = NewsLevel.History;
        bool small = WorldNews.OnScreen(new News(NewsKinds.empirecraft_event_log, "某事"));
        var keep = WorldNews.MajorRealm; WorldNews.MajorRealm = r => r == realm;
        bool big = WorldNews.OnScreen(new News(NewsKinds.empirecraft_event_log, "某事"));
        WorldNews.MajorRealm = keep;
        WorldNews.Pending = NewsLevel.Major; bool heard = WorldNews.IsPublic(new News(NewsKinds.empirecraft_event_log, "大事"));
        WorldNews.Pending = NewsLevel.None; WorldNews.PendingRealm = null;
        Check(!small && big && heard, "a realm's history flashes on screen only for a great realm; major free text is public");
        new News(NewsKinds.empirecraft_event_log, " ").Add(); new News(null, "x").Add();
        Check(w.News.Items.Count == 3, "empty lines are not posted");
        int heardBy = 0; Action<News, NewsItem> listener = (message, item) => heardBy++; WorldNews.Posted += listener;
        WorldNews.Pending = NewsLevel.Minor;
        for (int i = 0; i < 600; i++) new News(NewsKinds.empirecraft_event_log, "第" + i + "件").Add();
        WorldNews.Pending = NewsLevel.None; WorldNews.Posted -= listener;
        Check(w.News.Items.Count == NewsLog.Cap && w.News.Posted == 603 && heardBy == 600 && w.News.Items[NewsLog.Cap - 1].Text == "第599件" && w.News.Items[0].Text == "第88件", "the log keeps the last lines only");
        long posted = w.News.Posted;
        TranslateHelper.LogEventOnly("转运使到任", realm); TranslateHelper.LogEventOnly("转运使到任", realm); TranslateHelper.LogMajor("天下大定", realm);
        var last = w.News.Items[w.News.Items.Count - 1]; var prior = w.News.Items[w.News.Items.Count - 2];
        Check(w.News.Posted == posted + 2 && prior.Text == "转运使到任" && prior.Level == NewsLevel.Minor && prior.RealmId == realm.Id && !prior.OnScreen &&
              last.Text == "天下大定" && last.Level == NewsLevel.Major && last.Public && last.OnScreen && WorldNews.Pending == NewsLevel.None && WorldNews.PendingRealm == null,
              "the ported helpers post through the same door; a line repeated within three years is posted once");
        TranslateHelper.LogChangeCityName(realm.Ruler, realm.Capital, "旧名", "新名");
        last = w.News.Items[w.News.Items.Count - 1];
        Check(w.News.Posted == posted + 3 && last.KindId == "change_city_name_log" && last.Text.Contains("旧名") && last.Text.Contains("新名") && !last.Text.Contains("$") && last.Level == NewsLevel.History, "a ported announcement fills its own template: " + last.Text);
        var tint = realm.GetColor();
        Check(tint.Id == "#" + realm.Color.ToString("X6") && tint.Main.Rgb == realm.Color && realm.Capital.GetColor() == tint && realm.Ruler.GetColor() == tint && ReferenceEquals(realm.GetColor(), tint) &&
              Tint.FromHex("#8a8a80").Id == "#8A8A80" && Tint.FromHex("not a colour") == null, "a realm's colours come from its map colour");
        var replay = Start(map); replay.Activate();
        long replayPosted = replay.News.Posted;
        TranslateHelper.LogEventOnly("转运使到任", replay.LiveRealms[0]);
        Check(replay.News.Posted == replayPosted + 1,
            "the identical announcement must be logged independently when another world becomes current");
        EmpireSimulation.Month(replay);
        var host = replay.LiveRealms[0];
        MilitaryAccessSystem.Sign(host, replay.LiveRealms[1], false, false);
        var treaty = WorldChronicle.Entries.Last();
        Check(treaty.kind == WorldChronicle.Diplomacy && treaty.kingdom == host.Key && treaty.t == replay.Month,
            "a military access treaty must enter the chronicle as diplomacy; got " + treaty.kind);
        EmpireWorld.Current = null;
        Console.WriteLine("PASS world news (" + checks + " checks): " + NewsKinds.All.Count + " kinds, " + NewsKinds.All.Count(k => k.Major) + " major");
    }

    // Making a person: the population is a number, so "one particular person out of a population group"
    // is a person on record (the hand-written half of CityPopulationSystem), and what the ported code then does to them.
    public static void MakingPeople()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-MAKING", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        var realm = w.LiveRealms[0]; var city = realm.Capital;
        var folk = w.Cultures.NewCulture(realm.Ruler); Cultures.SetFamily(folk, "Huaxia");
        var faith = w.Religions.NewReligion(realm.Ruler); city.SetReligion(faith);
        var group = new PopGroup { culture = "Huaxia", species = "human", social_class = SocialClass.Peasant };
        double headcount = city.Population; int onRecord = w.People.Count, houses = w.Clans.Count;
        Check(CityPopulationSystem.SpawnFromGroup(city, group, soldier: true) == null && w.People.Count == onRecord, "a soldier is a number, not a person");
        var made = CityPopulationSystem.SpawnFromGroup(city, group, soldier: false);
        Check(made != null && made.Alive && made.City == city && made.Realm == realm && made.IsAdult() && made.Age() >= 25 && made.Age() <= 55 && made.HasClan() && made.Clan.Founder == made &&
              w.Clans.Count == houses + 1 && w.People.Count == onRecord + 1 && city.People.Contains(made) && city.Population == headcount &&
              made.Religion == faith && made.Culture == folk && made.Name.StartsWith(made.Clan.Surname) && EmpireInvariants.Check(w).Count == 0,
              "a person on record: adult, of a house of their own, of the city's faith and the group's culture");
        Check(CityPopulationSystem.SpawnFromGroup(null, group, false) == null && CityPopulationSystem.SpawnFromGroup(city, null, false) == null, "nobody without a city or a group");
        int age = made.Age(); made.AgeOvergrowth += 40 - made.Age();
        Check(made.Age() == 40 && made.AgeOvergrowth == 0 && made.BirthStamp == made.BirthMonth && age != 40 || age == 40, "years added to an age move the birth back");
        made.BirthStamp = w.Month - 30 * 12 + 0.5;
        Check(made.Age() == 30, "a birth stamp is written in months");
        string house = made.Clan.Surname; made.Name = house + "安"; string kept = made.Given; made.Name = "独"; made.Clan.Name = "新";
        Check(kept == "安" && made.Given == "独" && made.FullName() == "新独" && made.Clan.Surname == "新", "a full name keeps the house name; a house is renamed");
        var parent = realm.Ruler; made.ParentKey1 = parent.Key;
        Check(made.Father == parent && parent.Children.Contains(made) && parent.IsParentOf(made) && made.ParentKey1 == parent.Key && made.ParentKey2 == -1L, "a parent set by key is linked both ways");
        made.ParentKey1 = -1L;
        Check(made.Father == null && !parent.Children.Contains(made) && !parent.IsParentOf(made), "and unlinked");
        var own = w.NewClan(made); made.SetClan(parent.Clan); bool joined = made.Clan == parent.Clan; made.SetClan(own);
        Check(own != null && own.Founder == made && joined && made.Clan == own && !made.HasFamily() && made.Family == null && city.SeatCell().HasCity() && EmpireInvariants.Check(w).Count == 0, "a new house, a change of house, no household records");
        Check(made.GetHealth() == made.GetMaxHealth() && made.Loot == 0 && !made.IsFavorite() && made.Position.x == city.SeatCell().X && realm.Location.x == city.Center.x && realm.GetCities() == realm.Cities &&
              own.People.Contains(made) && own.SpeciesId == "human" && Near(EcMath.Log(8f, 2f), 3.0, 1e-5) && EcColorUtility.ToHtmlStringRGBA(new EcColor(1f, 0f, 0f, 1f)) == "FF0000FF", "a few more questions the ported code asks");
        // Through the ported code: its "a person of this people and culture" and "a civilian" both end in the hand-written half.
        int before = w.People.Count;
        var named = CityPopulationSystem.SpawnPerson(city, "human", "Huaxia"); var civilian = CityPopulationSystem.SpawnCivilian(city);
        VirtualGenealogySystem.SetAge(named, 44);
        Check(named != null && named.City == city && named.Culture == folk && named.Age() == 44 && w.People.Count >= before + 1 && (civilian == null || civilian.City == city) &&
              CityPopulationSystem.SpawnPerson(city, "", "Huaxia") == null && EmpireInvariants.Check(w).Count == 0, "the ported callers make persons on record through it" + (civilian == null ? " (no civilian made)" : ""));
        var bytes = EmpireSave.Encode(w); var loaded = EmpireSave.Decode(bytes, w.Map);
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes) && loaded.People[made.Id].FullName() == made.FullName() && loaded.People[made.Id].Culture.Family == "Huaxia", "a made person is saved like any other");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS making people (" + checks + " checks): " + made.FullName() + ", " + made.Age());
    }

    // Alliances and what realms have between them: who stands with whom, when two last made peace, good will.
    public static void Alliances()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-ALLIES", TerrainPreset.Continents, default);
        PortedSystems.Enabled = false;   // the skeleton's alliances and truces by hand: the ported wars would settle the war themselves
        var w = Start(map); w.Activate();
        Realm a = w.LiveRealms[0], b = w.LiveRealms[1], c = w.LiveRealms[2], d = w.LiveRealms[3];
        Check(!a.HasAlliance() && a.GetAlliance() == null && !w.AnyAlliances() && w.NewAlliance(a, a) == null, "nobody is allied at first");
        var league = w.NewAlliance(a, b);
        Check(league != null && league.Alive && league.Key == 0 && league.Founder == a && league.Members.SequenceEqual(new[] { a, b }) && a.GetAlliance() == league && b.HasAlliance() &&
              w.AnyAlliances() && w.AllianceByKey(0) == league && league.Name == a.Name + "与" + b.Name + "之盟" && league.KindOfEntity == EntityKind.Alliance, "two realms found an alliance");
        Check(w.NewAlliance(a, c) == null && w.StartWar(a, b) == null && !a.IsAtWarWith(b), "an allied realm founds no second alliance; allies do not go to war");
        Check(league.Join(c, true, true) && league.Join(c) && league.Members.Count == 3 && c.Alliance == league && league.MemberSet.Contains(c), "a third realm joins, once");
        var war = w.StartWar(d, a);
        Check(war != null && !league.Join(d) && !d.HasAlliance() && w.NewAlliance(d, a) == null, "a realm at war with a member cannot join");
        Check(w.Diplomacy.GetOpinion(a, d).Total == Diplomacy.WarOpinion && !a.IsOpinionGood(d) && w.Diplomacy.GetOpinion(a, b).Total == Diplomacy.AllyOpinion && a.IsOpinionGood(b) &&
              w.Diplomacy.GetOpinion(b, d).Total == 0 && b.IsOpinionGood(d) && w.Diplomacy.GetOpinion(a, a) == null && w.Diplomacy.GetOpinion(a, b).Results.Count == 1, "good will: allies yes, enemies no, strangers neutral");
        Check(w.Diplomacy.GetRelation(a, d).LastWarEnded < 0 && ReferenceEquals(w.Diplomacy.GetRelation(a, d), w.Diplomacy.GetRelation(d, a)) && w.Diplomacy.GetRelation(a, a) == null, "one relation for a pair of realms");
        Run(w, 1); w.EndWar(war);
        Check(w.Diplomacy.GetRelation(a, d).LastWarEnded == w.Month && w.Diplomacy.GetRelation(a, d).Record.LastWarEnded == war.EndedMonth && w.Diplomacy.GetRelation(b, d).LastWarEnded < 0, "peace is remembered by the two who made it");
        var bytes = EmpireSave.Encode(w); var loaded = EmpireSave.Decode(bytes, w.Map);
        var again = loaded.Alliances[0];
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes) && again.Alive && again.Members.Select(r => r.Id).SequenceEqual(league.Members.Select(r => r.Id)) && loaded.Realms[c.Id].Alliance == again &&
              loaded.LiveAlliances.Count == 1 && loaded.Diplomacy.GetRelation(loaded.Realms[a.Id], loaded.Realms[d.Id]).LastWarEnded == war.EndedMonth && again.Name == league.Name, "alliances and remembered peace survive the save");
        Check(EmpireSave.Decode(EmpireSave.Encode(w, 6), w.Map).Alliances.Count == 0, "a version-6 section loads without alliances");
        league.Leave(c); league.Leave(c);
        Check(league.Alive && league.Members.Count == 2 && !c.HasAlliance() && league.PastMembers.Contains(c) && EmpireInvariants.Check(w).Count == 0, "a member leaves");
        league.Leave(b);
        Check(!league.Alive && !a.HasAlliance() && !b.HasAlliance() && !w.AnyAlliances() && w.AllianceByKey(0) == null && league.Members.Count == 0 && league.EndedMonth == w.Month &&
              w.Annals.Entries.Count(e => e.Kind == AnnalKind.AllianceFormed) == 1 && w.Annals.Entries.Count(e => e.Kind == AnnalKind.AllianceEnded) == 1, "an alliance of one is none");
        w.DissolveAlliance(league);
        var second = w.NewAlliance(c, d); var seat = d.Capital;
        foreach (var city in d.Cities.ToArray()) WorldOps.TransferCity(w, city, a);
        Check(second != null && !d.Alive && !second.Alive && !c.HasAlliance() && EmpireInvariants.Check(w).Count == 0 && Annals.Format(w, w.Annals.Entries.Last(e => e.Kind == AnnalKind.AllianceFormed)).Contains("结盟"), "a realm that ends leaves its alliance");
        Realm keeper = w.LiveRealms[0]; uint was = keeper.Color; var next = Palette.Realms.GetNextColor(); keeper.UpdateColor(next); keeper.UpdateColor(null);
        Check(keeper.Color == next.Main.Rgb && keeper.GetColor().Id == next.Id && Palette.Titles.ColorFor(5).Id == Palette.Titles.ColorFor(5).Id && Palette.Titles.ColorFor(5).Id != Palette.Titles.ColorFor(6).Id &&
              Palette.Realms.GetNextColor().Id == next.Id, "a realm takes a new colour; the same key and the same state of the world give the same colour");
        var status = keeper.Capital.Status;
        Check(status.Population == keeper.Capital.PopulationCount() && status.PopulationAdults + status.PopulationChildren == status.Population && status.HousingTotal == keeper.Capital.GetPopulationMaximum() &&
              status.HousingFree + status.HousingOccupied == status.HousingTotal && status.WarriorsCurrent == keeper.Capital.Warriors() && ReferenceEquals(keeper.Capital.Status, status) &&
              keeper.Capital.Language == null && !keeper.Ruler.HasLanguage() && keeper.Ai.Task == null, "a city's headline numbers follow from its population, land and guards");
        keeper.Ai.SetTask("do_something"); var notes = new CustomDataContainer<bool>(); notes["flag"] = true;
        Check(keeper.Ai.Task == "do_something" && notes["flag"] && !notes["other"] && notes.Keys.Count == 1, "a realm's routine and named values");
        Realm e = w.LiveRealms[0], f = w.LiveRealms[1]; var quarrel = w.StartWar(e, f); var other = new War { MainAttacker = f, MainDefender = e };
        Check(quarrel != null && w.HasWars(e) && w.WarsOf(e).Contains(quarrel) && w.WarsOf(null).Count == 0 && quarrel.IsSameAs(other) && !quarrel.IsSameAs(quarrel) && e.RulingClanKey == e.RulingClan.Key &&
              e.RulingClanKey.HasValue() && !(-1L).HasValue(), "the wars of a realm; the same quarrel whichever side attacked");
        w.EndWar(quarrel);
        var ruler = e.Ruler; ruler.AddTrait("wise"); ruler.AddTrait("cruel"); TraitKinds.Clear(); TraitKinds.Set("wise", TraitType.Positive);
        var walked = ruler.TraitList;
        Check(walked.Count == 2 && walked[0].Id == "cruel" && walked[1].Kind == TraitType.Positive && walked[0].Kind == TraitType.Other && ruler.Subspecies == null && !ruler.IsProfessionCitizen &&
              ruler.GenerateName(EntityKind.Person, 3) != null && ruler.GenerateName(EntityKind.Clan, 3) != null && ruler.GenerateName(EntityKind.War, 3) == null && e.RulingClan.GetColor() != null, "a person's traits as objects; names by kind");
        TraitKinds.Clear();
        var pool = new ListPool<Person>(e.People); var numbers = new List<long> { 1, 2, 3 }; numbers.Swap(0, 2); numbers.Swap(0, 9);
        EcRandom.Seed(7, 7); int dice = PersonSorts.AttributeDice(ruler, 3);
        Check(pool.Count == e.People.Count && PersonSorts.SeniorOf(pool) == pool.OrderBy(p => p.BirthMonth).ThenBy(p => p.Id).First() && numbers[0] == 3 && numbers[2] == 1 && dice >= 0 && dice <= 10 + ruler.Intelligence + ruler.Stewardship &&
              PersonSorts.AttributeDice(null, 1) == 0 && ((EcVector2)(EcVector3)new EcVector2(3f, 4f)).y == 4f && EcVector3.Distance(new EcVector3(0f, 0f), new EcVector3(3f, 4f)) == 5f, "seniority, a roll that favours the able, a list for a while, vectors");
        pool.Dispose();
        EmpireWorld.Current = null;
        PortedSystems.Enabled = true;
        Console.WriteLine("PASS alliances (" + checks + " checks)");
    }

    // The ported systems in the running world: called from the month step, none of them failing, and the
    // first of them doing visible work (standing earned and fading year by year).
    public static void Running()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load();
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-RUNNING", TerrainPreset.Continents, default);
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var w = Start(map);
        Run(w, 40, world => { var broken = EmpireInvariants.Check(world, 1); Check(broken.Count == 0, "invariants hold with the ported systems running" + (broken.Count > 0 ? ": " + broken[0] : "")); });
        string faults = string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault));
        Check(PortedSystems.TotalFaults == 0, "no ported system fails: " + faults);
        Check(PortedSystems.Slots.Count >= 13 && PortedSystems.Slots.All(s => !s.Off && s.Runs > 0) && PortedSystems.Slots.Where(s => s.Name == "ambition" || s.Name == "hostages").All(s => s.Runs == 40) &&
              PortedSystems.Slots.First(s => s.Name == "renown").Runs == 480, "every system is called each month, the yearly ones each year");
        // Compare simulation results before opening income breakdowns. The ported
        // character APIs lazily create a personal record on first inspection.
        var bytes = EmpireSave.Encode(w);
        var rulers = w.LiveRealms.Where(r => r.Ruler != null).Select(r => r.Ruler).ToList();
        int withStanding = rulers.Count(p => p.Renown > 0); long total = w.Living.Sum(p => (long)p.Renown);
        Check(withStanding >= rulers.Count * 3 / 4 && total > 0, "rulers earn standing year by year (" + withStanding + "/" + rulers.Count + ")");
        var great = w.LiveRealms.OrderByDescending(r => r.Cities.Count).First().Ruler; var small = w.LiveRealms.OrderBy(r => r.Cities.Count).First().Ruler;
        int income = RenownSystem.Income(great);
        Check(income > 0 && income >= RenownSystem.Income(small) && great.Renown <= income * 12, "standing follows the size of the realm and levels off as it fades");
        // A subject without a throne can still be an heir, royal relative or official.
        // Compare against the whole unprivileged cohort, independent of roster order.
        static List<Person> Subjects(EmpireWorld world) => world.Living.Where(p => p.Throne == null &&
            p.IsAdult() && !p.IsCityLeader() && !p.IsWarMachine() && RenownSystem.Income(p) == 0).ToList();
        var commoners = Subjects(w);
        Check(commoners.Count > 0 && commoners.All(p => p.Renown <= great.Renown),
            $"ruler standing {great.Renown} vs {commoners.Count} ordinary subjects, peak {commoners.Select(p => p.Renown).DefaultIfEmpty().Max()}");
        string slow = string.Join(", ", PortedSystems.Slots.OrderByDescending(s => s.WorstMs).Take(4).Select(s => s.Name + " " + s.WorstMs.ToString("0.00") + " ms at month " + s.WorstMonth + " (" + (s.TotalMs / Math.Max(1, s.Runs)).ToString("0.000") + " avg)"));
        Console.WriteLine("   slowest calls: " + slow + "; all systems " + PortedSystems.Slots.Sum(s => s.TotalMs).ToString("0") + " ms over 480 months");
        // The same world again gives the same bytes: nothing the systems keep between calls leaks from one world into the next.
        var inspected = EmpireSave.Encode(w);
        PortedSystems.Reset();
        var again = Start(map); Run(again, 40);
        Check(EmpireSave.Encode(again).SequenceEqual(bytes), "the same seed gives the same world with the ported systems running");
        RenownSystem.Income(again.People[great.Id]);
        RenownSystem.Income(again.People[small.Id]);
        Check(Subjects(again).Count == commoners.Count && EmpireSave.Encode(again).SequenceEqual(inspected),
            "the same character inspections give identical records in both worlds");
        // Saved while still switched off: a world saves the ported systems' state only while they run (EmpireSave, version 8).
        PortedSystems.Enabled = false; var bare = Start(map); Run(bare, 40); var bareTwin = Start(map); Run(bareTwin, 40);
        var bareBytes = EmpireSave.Encode(bare); var twinBytes = EmpireSave.Encode(bareTwin); PortedSystems.Enabled = true;
        // Switched on, the ported systems now keep the population and wage the wars, so the skeleton's part changes with them.
        Check(bareBytes.SequenceEqual(twinBytes) && bare.Living.All(p => p.Renown == 0), "switched off, the world is the skeleton's alone, the same for the same seed (" +
              bareBytes.Length + "/" + twinBytes.Length + " bytes, version " + BitConverter.ToInt32(bareBytes, 4) + "/" + BitConverter.ToInt32(twinBytes, 4) + ", renown " + bare.Living.Sum(p => (long)p.Renown) + ")");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS ported systems running 40 years (" + checks + " checks): " + PortedSystems.Slots.Count + " systems, standing " + total + " in all, the greatest ruler " + great.Renown + " (earns " + income + " a year)");
    }

    // The full save (EmpireSave, version 8): a world of 60 years with the ported systems running is saved together with their
    // state (the mod's own save, DataManager, inside the section), loaded, and has the same state back once it is current.
    public static void FullSave()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-SAVE", TerrainPreset.Continents, default);
        var w = Start(map); Run(w, 60);
        // What the ported systems hold beside the skeleton, read the same way before saving and after loading.
        string State(EmpireWorld world) => string.Join("; ", new[]
        {
            "empires " + world.Empires.list.Count(e => e.Alive) + " [" + string.Join(",", world.Empires.list.Where(e => e.Alive).Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal)) + "]",
            "wilderness " + WildernessSystem.Regions.Count,
            "corps " + CorpsSystem.All().Count() + " men " + (long)CorpsSystem.All().Sum(c => c.corps.strength),
            "decisions " + DecisionSystem.Save().Count,
            "war aims " + string.Join(",", world.LiveWars.Select(x => WarGoalSystem.Get(x).ToString()).OrderBy(n => n, StringComparer.Ordinal)),
            "people in towns " + (long)world.Cities.Where(c => c.Alive).Sum(c => CityPopulationSystem.GetBackgroundTotal(c)),
            "regimes " + string.Join(",", world.LiveRealms.GroupBy(r => r.GetRegime()?.type.ToString() ?? "none").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + " " + g.Count())),
            "treasuries " + world.LiveRealms.Sum(r => r.GetTreasuryBalance()),
        });
        // Saving tidies a little first (the mod prunes empty offices as it saves): read the state after it.
        var bytes = EmpireSave.Encode(w);
        string before = State(w);
        // Loading the ported modules can mutate live references. Snapshot the actual
        // family links and event history before activation, not just the save length.
        static string[] Register(EmpireWorld world)
        {
            var result = new List<string>();
            foreach (var p in world.People)
            {
                var entry = world.Lives.For(p);
                if (entry == null) continue;
                result.Add(string.Join("|",p.Id,p.Name,p.Alive,p.BirthMonth,p.City?.Id,p.Father?.Id,p.Mother?.Id,
                    p.Spouse?.Id,string.Join(",",p.Children.Select(c=>c?.Id).OrderBy(id=>id)),
                    entry.PersonId,world.Lives.Appearance(p),entry.AppearanceOrigin,entry.Home,entry.City,
                    entry.Roles,entry.Remembered,entry.Moves,entry.Destination,entry.Departure,entry.Arrival,entry.Guide,
                    entry.Friend,entry.LastContact,entry.Rapport,entry.UnionMonth,entry.Expected,entry.Father,entry.LastBirth,
                    string.Join(";",entry.Events.Select(e=>$"{e.Month},{e.Kind},{e.Place},{e.Other}"))));
            }
            return result.ToArray();
        }
        var register = Register(w);
        Check(register.Length>0 && register.Length==w.Lives.Count,"living register entries resolve before saving");
        int officesBefore = OfficeManager.Offices.Count;
        Check(BitConverter.ToInt32(bytes, 4) >= 8, "the current world with the ported systems running saves as version 8+");
        var loaded = EmpireSave.Decode(bytes, map.Clone());
        Check(loaded.PendingPortedState != null && loaded.PendingPortedState.Length > 0, "the ported state comes back with the section");
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes), "a loaded world that is not current yet saves what it was loaded from");
        Check(loaded.NextRecordId == w.NextRecordId && loaded.Realms.Select(r => r.WarRenown).SequenceEqual(w.Realms.Select(r => r.WarRenown)), "the record keys and war renown are kept");
        loaded.Activate();
        // The mod takes back two things on the first frame after a load: the wilderness (checked against the land again)
        // and the decisions under way (their plots put back up).
        WildernessSystem.Tick(); DecisionSystem.Tick();
        var restored = Register(loaded);
        Check(register.SequenceEqual(restored) && restored.Length==loaded.Lives.Count,
            "activation changed a life, kinship or travel record: "+register.Except(restored).FirstOrDefault()+
            " -> "+restored.Except(register).FirstOrDefault());
        Console.WriteLine($"   {restored.Length} life records, appearances, family links and event histories unchanged after activation");
        string after = State(loaded);
        Console.WriteLine("   before: " + before);
        if (after != before) Console.WriteLine("   after:  " + after);
        Check(after == before, "loaded and made current, the world has the ported systems' state it was saved with");
        // The mod's load gives every realm and city without an office one (as its regime asks); in the running world most
        // have none yet (they get theirs when a regime is put in), so the load adds them: reported.
        Console.WriteLine("   offices: " + officesBefore + " saved, " + OfficeManager.Offices.Count + " after loading (the load gives realms and cities without one theirs)");
        var again = EmpireSave.Encode(loaded);
        Console.WriteLine("   saved again right after loading: " + (again.SequenceEqual(bytes) ? "the same bytes" : again.Length + " bytes against " + bytes.Length));
        // Compare the same lifecycle on both branches. Skipping the first
        // activation frame on one side used to change the start of its plots.
        Run(loaded, 5); var first = EmpireSave.Encode(loaded);
        var twin = EmpireSave.Decode(bytes, map.Clone());
        twin.Activate();
        WildernessSystem.Tick(); DecisionSystem.Tick();
        Check(Register(twin).SequenceEqual(restored) && State(twin)==after &&
            EmpireSave.Encode(twin).SequenceEqual(again), "both loads must restore identical people, offices and journeys");
        Run(twin, 5); var second = EmpireSave.Encode(twin);
        Check(first.SequenceEqual(second), $"two activated loads diverge after five years ({first.Length}/{second.Length})");
        Console.WriteLine($"   two loads of one save, five years on: identical ({first.Length} bytes)");
        // And against the world that was never saved: what the save does not carry shows here.
        PortedSystems.Reset(); var unbroken = Start(map); Run(unbroken, 65); var straight = EmpireSave.Encode(unbroken);
        Console.WriteLine("   against the world never saved, five years on: " + (straight.SequenceEqual(first) ? "the same bytes" : "differs (" + straight.Length + " against " + first.Length + " bytes)"));
        int faults = PortedSystems.TotalFaults;
        Check(faults == 0, "no ported system fails around the save: " + string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault)));
        EmpireWorld.Current = null;
        Console.WriteLine("PASS full save (" + checks + " checks): " + bytes.Length + " bytes, " + loaded.LiveRealms.Count + " realms");
    }

    // Variant regimes (RegimeVariants): a regime file may add a regime the code does not know, with "base" naming the known
    // regime it behaves as. It is read, behaves as its base, can be named by culture rules, shows its own wording and keeps
    // in a save; kinds of realm the code does not know are left out, army titles it does not know are kept.
    public static void RegimeVariantsCheck()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var source = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(DataFolder(), "Scripts", "Regimes", "Configs", "Feudalism", "SystemConfig.json")));
        var spec = (Newtonsoft.Json.Linq.JObject)source["Feudalism"].DeepClone();
        spec["base"] = "Feudalism";
        if (spec["bureau_config"] is not Newtonsoft.Json.Linq.JObject) spec["bureau_config"] = new Newtonsoft.Json.Linq.JObject();
        var bureau = (Newtonsoft.Json.Linq.JObject)spec["bureau_config"];
        if (bureau["kingdoms"] is not Newtonsoft.Json.Linq.JObject) bureau["kingdoms"] = new Newtonsoft.Json.Linq.JObject();
        ((Newtonsoft.Json.Linq.JObject)bureau["kingdoms"])["Bogus_kind"] = new Newtonsoft.Json.Linq.JObject();
        bureau["armies"] = new Newtonsoft.Json.Linq.JObject { ["test_marshal"] = new Newtonsoft.Json.Linq.JObject() };
        string folder = Path.Combine(Path.GetTempPath(), "EmpireCraftVariant-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "SystemConfig.json");
        File.WriteAllText(file, new Newtonsoft.Json.Linq.JObject { ["TestVariant"] = spec }.ToString());
        typeof(RegimeManager).GetMethod("LoadRegimeFile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { file });
        Directory.Delete(folder, true);
        Check(RegimeVariants.TryParse("TestVariant", out RegimeType variant) && variant != RegimeType.Feudalism && RegimeVariants.IsVariant(variant) &&
              RegimeVariants.BaseOf(variant) == RegimeType.Feudalism && RegimeManager.regimes.TryGetValue(variant, out Regime template) && template.type == RegimeType.Feudalism,
              "a regime file adds a variant that behaves as its base");
        Check(RegimeVariants.Register("TestVariant", RegimeType.Feudalism) == variant && (int)variant >= 100000, "a variant keeps its value (the same name, the same value)");
        Console.WriteLine("   variant kinds: " + string.Join(",", RegimeManager.regimes[variant].bureau_config.kingdoms.Keys) + "; armies: " + string.Join(",", RegimeManager.regimes[variant].bureau_config.armies.Keys.Select(k => ArmyTitles.NameOf(k))));
        Check(!RegimeManager.regimes[variant].bureau_config.kingdoms.Keys.Any(k => k.ToString() == "Bogus_kind") &&
              RegimeManager.regimes[variant].bureau_config.armies.Keys.Any(k => ArmyTitles.NameOf(k) == "test_marshal"),
              "kinds of realm the code does not know are left out; army titles it does not know are kept by name");
        var setting = Newtonsoft.Json.JsonConvert.DeserializeObject<Setting>("{\"regime\": \"TestVariant\"}");
        Check(setting != null && setting.regime == variant, "a culture rule may name a variant");
        var map = FlatGenerator.Generate(128, 64, "EMPIRE-VARIANT", TerrainPreset.Continents, default);
        var w = Start(map); Run(w, 2);
        var realm = w.LiveRealms[0];
        realm.SetRegimeType(variant); realm.LoadRegime();
        Check(realm.GetRegime()?.type == RegimeType.Feudalism && RegimeVariants.VariantOf(realm) == "TestVariant" && RegimeManager.IsMonarchy(realm.GetOrCreate().regimeType) == RegimeManager.IsMonarchy(RegimeType.Feudalism),
              "a realm of the variant decides as its base");
        LM.Set("TestVariant_duchy", "测试公国"); LM.Set("TestVariant_officiallevel_1", "测试官");
        Check(RegimeVariants.KingdomTypeKey(realm, KingdomType.Feudalism_duchy) == "TestVariant_duchy" && RegimeVariants.KingdomTypeKey(realm, KingdomType.Feudalism_county) != "TestVariant_county" &&
              RegimeVariants.RankKey(RegimeType.Feudalism, 1, realm) == "TestVariant_officiallevel_1", "a variant's own wording comes first, the base's where it has none");
        // Chosen by hand (the mod's load gives a realm without an office its culture's regime again otherwise).
        realm.GetOrCreate().regime_manually_selected = true;
        var loaded = EmpireSave.Decode(EmpireSave.Encode(w), map.Clone()); loaded.Activate();
        Check(loaded.Realms[realm.Id].GetOrCreate().regimeType == variant && RegimeVariants.VariantOf(loaded.Realms[realm.Id]) == "TestVariant", "a realm keeps its variant through a save");
        RegimeManager.regimes.Remove(variant);
        EmpireWorld.Current = null;
        Console.WriteLine("PASS regime variants (" + checks + " checks): TestVariant = " + (int)variant);
    }

    // The history entry (NationWiki): world messages go into the chronicle; a living realm's entry has a lead, an infobox
    // and its rulers (from the annals here); an empire's entry has its reigns, and once it is dissolved its entry as a
    // fallen empire says when it fell, its last capital and what was left of it.
    public static void NationWikiCheck()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        WorldChronicle.ResetWorldState(); FallenEmpireRecords.ResetWorldState();
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-WIKI", TerrainPreset.Continents, default);
        var w = Start(map); Run(w, 40);
        Console.WriteLine("   chronicle: " + WorldChronicle.Entries.Count + " entries (" + string.Join(", ", WorldChronicle.Entries
            .GroupBy(e => e.kind ?? "?").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + " " + g.Count())) + ")");
        Check(WorldChronicle.Entries.Count > 0, "world messages go into the chronicle");
        // A realm that has become the imperial core uses its empire's reign book.
        // Choose a kingdom entry to exercise the annals fallback after any opening.
        var realm = w.LiveRealms.Where(r => r.GetEmpire()?.CoreKingdom != r)
            .OrderByDescending(r => r.past_rulers.Count).ThenBy(r => r.Id).First();
        var article = NationWiki.For(realm);
        Check(article != null && article.Title.Length > 0 && article.Lead.Length > 0, "a living realm has an entry with a lead");
        Check(article.Facts.Any(f => f.label == LM.Get("nation_wiki_fact_founded")), "its infobox says when it was founded");
        var rulers = article.Sections.First(s => s.Key == NationWiki.Rulers);
        Check(rulers.Rows.Count > 0 && rulers.Rows.Count == realm.past_rulers.Count && rulers.Rows.Count(r => r.Current) == (realm.HasRuler() ? 1 : 0),
              "its rulers come from the annals, the one reigning marked");
        Show(article);
        var unifiedRealm = ChronicleCompiler.BuildArticle(w, w.Chronicle.PolityIdOfRealm(realm.Id), traditional: false);
        Check(unifiedRealm != null && unifiedRealm.Sections.Count == 13 &&
              unifiedRealm.Sections[4].TableRows.Any(r => r.Key == "地方官署") &&
              unifiedRealm.Sections[8].TableRows.Any(r => r.Key.Contains("商号") || r.Key.Contains("公司")),
              "unified ChronicleCompiler article bridges realm offices (d59c1b16) and company economy (eccc31be)");

        // CompanyMoneyRules & GentryRules pure arithmetic sanity (eccc31be)
        Check(CompanyMoneyRules.Tax(1000f, 5000f, false, 0.15f, 0.3f, 0.3f) == 150 &&
              CompanyMoneyRules.Tax(1000f, 5000f, true, 0.15f, 0.3f, 0.3f) == 0 &&
              CompanyMoneyRules.Dividend(2000f, 200f, 200f, 4f, 0.5f) == 600f &&
              CompanyMoneyRules.Lendable(1000f, 0.5f) == 500L &&
              GentryRules.GripLevel(0.75f) == 2 && GentryRules.WealthPoints(2500f, false) > 0f,
              "CompanyMoneyRules & GentryRules formulas match eccc31be");

        var (w2, realm2, empire, _, fault) = FoundOne(map);
        Check(empire != null, "an empire is founded: " + fault);
        Run(w2, 2);
        var proclaimed = NationWiki.For(empire);
        Check(proclaimed != null && proclaimed.Kind == LM.Get("nation_wiki_kind_empire") && proclaimed.Reigns.Count > 0 &&
              proclaimed.Sections.First(s => s.Key == NationWiki.Rulers).Rows.Count == proclaimed.Reigns.Count, "a living empire's entry lists its reigns");
        var coreEntry = NationWiki.For(realm2);
        Check(coreEntry?.Empire == empire && coreEntry.Reigns.SequenceEqual(proclaimed.Reigns),
            "the imperial core uses its empire's reign book");
        var unifiedEmpire = ChronicleCompiler.BuildArticle(w2, w2.Chronicle.PolityIdOfRealm(realm2.Id), traditional: false);
        Check(unifiedEmpire != null && unifiedEmpire.InfoboxFacts.Any(f => f.Key == "称帝") &&
              unifiedEmpire.Sections[4].TableRows.Any(r => r.Key == "中枢官署" || r.Key == "地方官署"),
              "unified ChronicleCompiler empire article surfaces imperial proclamation and central/local offices");
        long id = empire.data.id;
        w2.Empires.dissolveEmpire(empire);
        var record = FallenEmpireRecords.Records.LastOrDefault();
        Check(record != null && record.id == id && record.fallen_at >= 0d && record.capital.Length > 0 && record.remnant.Length > 0,
              "a dissolved empire is recorded with when it fell, its last capital and its remnant");
        var fallen = NationWiki.For(record);
        Check(fallen != null && fallen.Status == LM.Get("nation_wiki_status_fallen") && fallen.Sections.Any(s => s.Key == NationWiki.Fall && !s.Empty) &&
              fallen.Reigns.Count == proclaimed.Reigns.Count, "the fallen empire's entry tells of its fall and keeps its reigns");
        Show(fallen);
        int faults = PortedSystems.TotalFaults;
        Check(faults == 0, "no ported system fails: " + string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault)));
        EmpireWorld.Current = null;
        Console.WriteLine("PASS history entry (" + checks + " checks): " + article.Title + ", " + rulers.Rows.Count + " rulers; " + fallen.Title + " fallen");
    }

    // The god's powers (GodOps): a realm founded on free land comes with a family, hinterland, a people and its names;
    // a city grows by the expansion rules; refusals carry their reason.
    public static void GodPowersCheck()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        WorldChronicle.ResetWorldState(); FallenEmpireRecords.ResetWorldState();
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-GOD", TerrainPreset.Continents, default);
        var w = Start(map); Run(w, 5);
        int site = -1; float far = -1f;
        for (int t = 0; t < w.TileCity.Length; t++)
        {
            if (GodOps.CanFoundRealm(w, t) != null || WildernessSystem.IsWild(w.CellAt(t))) continue;
            float near = float.MaxValue; foreach (var c in w.Cities) if (c.Alive) near = Math.Min(near, w.Distance(c.Tile, t));
            float score = EmpireBootstrap.SiteScore(w, t);
            if (near >= 6 && score > far) { far = score; site = t; }
        }
        Check(site >= 0, "a free site for a realm is found");
        int cities = w.Cities.Count(c => c.Alive);
        var realm = GodOps.FoundRealmByGod(w, site, out string reason);
        Check(realm != null && reason == null, "the god founds a realm: " + reason);
        var city = realm.Capital;
        Check(city != null && city.Tile == site && w.Cities.Count(c => c.Alive) == cities + 1, "its capital stands on the chosen tile");
        Check(realm.Ruler != null && realm.Ruler.Alive && realm.RulingClan == realm.Ruler.Clan && realm.Ruler.Spouse != null, "a ruling family is seated");
        Check(city.Tiles.Count > 4, "the capital has hinterland");
        Check(realm.HasCulture() && city.HasCulture() && realm.Ruler.HasCulture(), "the realm, its capital and its ruler have a people");
        Check(w.Cities.Count(c => c.Alive && c.Name == city.Name) == 1, "the capital's name is its own");
        Check(city.Population >= 600, "the capital is peopled as at the opening");
        string full = realm.GetKingdomFullName();
        Console.WriteLine("   full names: " + full + "; " + string.Join("; ", w.LiveRealms.Take(4).Select(r => r.GetKingdomFullName())));
        Check(!w.LiveRealms.Any(r => r.Capital != null && r.GetKingdomFullName().StartsWith(r.Capital.Name + "国 ")), "no realm's name doubles 国 with its kind");
        Check(GodOps.FoundRealmByGod(w, site, out reason) == null && reason == "god_fail_owned", "a tile that is a city's is refused");
        int water = Enumerable.Range(0, w.TileCity.Length).First(t => w.Map.Water[t] != Orbis.Flat.WaterKind.Land);
        Check(GodOps.CanFoundRealm(w, water) == "god_fail_water", "water is refused");
        var open = GodOps.ClaimableTiles(w, city);
        Console.WriteLine("   founded " + realm.Name + " (" + realm.Culture?.Family + ") at " + city.Name + ", ruler " + Names.Full(realm.Ruler) +
                          ", " + city.Tiles.Count + " tiles, " + open.Count + " more claimable");
        if (open.Count > 0)
        {
            int tile = open[0];
            Check(GodOps.ClaimTileByGod(w, city, tile, out reason) && w.TileCity[tile] == city.Id, "the city takes a free neighbouring tile: " + reason);
        }
        int lone = Enumerable.Range(0, w.TileCity.Length).First(t => w.Claimable(t) && w.TileCity[t] < 0 && w.Distance(t, site) > 20);
        Check(GodOps.CanClaimTile(w, city, lone) == "god_fail_not_adjacent", "a tile away from the city is refused");
        var reasons = new Dictionary<string, int>();
        foreach (var c in w.Cities)
        {
            if (!c.Alive) continue;
            foreach (int t in c.Tiles.ToArray())
                for (int d = 0; d < 4; d++)
                {
                    int n = w.Map.Neighbor(t, d);
                    if (n < 0 || w.TileCity[n] >= 0 || !w.Claimable(n)) continue;
                    string why = GodOps.CanClaimTile(w, c, n) ?? "ok";
                    reasons.TryGetValue(why, out int k); reasons[why] = k + 1;
                }
        }
        Console.WriteLine("   frontier tiles: " + string.Join(", ", reasons.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " " + p.Value)));
        Run(w, 10);
        Check(realm.Alive || realm.EndedMonth >= 0, "the realm lives on in the world");
        int faults = PortedSystems.TotalFaults;
        Check(faults == 0, "no ported system fails: " + string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault)));
        EmpireWorld.Current = null;
        Console.WriteLine("PASS god powers (" + checks + " checks)");
    }

    static void Show(NationArticle article)
    {
        Console.WriteLine("   [" + article.Title + "] " + article.Span + " · " + article.Kind + " · " + article.Status);
        Console.WriteLine("     " + article.Lead);
        Console.WriteLine("     " + string.Join("; ", article.Facts.Select(f => f.label + " " + f.value)));
        foreach (var section in article.Sections.Where(s => !s.Empty))
            Console.WriteLine("     " + section.Title + ": " + section.Paragraphs.Count + " paragraphs, " + section.Rows.Count + " rows, " +
                              section.Events.Count + " events" + (section.More > 0 ? " (+" + section.More + ")" : "") +
                              (section.Events.Count > 0 ? " — " + section.Events[section.Events.Count - 1].date + " " + section.Events[section.Events.Count - 1].text : ""));
    }

    // An empire founded by the ported code on a realm of the running world.
    // The same steps for every world it is used on: nothing may ask a realm anything before founding,
    // since the answers are cached on the realm (its regime, its culture) and would change the path.
    static (EmpireWorld world, Realm realm, Empire empire, string foundedAs, string fault) FoundOne(WorldData map, int realmIndex = -1)
    {
        var w = Start(map); Run(w, 5);
        var realm = realmIndex >= 0 ? w.Realms[realmIndex] : w.LiveRealms.OrderByDescending(r => r.Cities.Count).ThenBy(r => r.Id).First();
        var folk = w.Cultures.NewCulture(realm.Ruler); Cultures.SetFamily(folk, "Huaxia"); Cultures.SyncName(folk);
        realm.SetCulture(folk); foreach (var c in realm.Cities) c.SetCulture(folk); realm.Ruler.SetCulture(folk);
        Empire empire = null; string fault = null;
        try { empire = w.Empires.NewEmpire(realm); } catch (Exception e) { fault = e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n').FirstOrDefault(); }
        return (w, realm, empire, empire?.Name, fault);
    }

    public static void Empires()
    {
        // Keep the founding realm available for all twenty annual updates and both replays.
        bool warWasBanned = WorldLaws.BanAiWar.IsEnabled();
        WorldLaws.BanAiWar.Toggle(true);
        try { CheckEmpireYears(); }
        finally { WorldLaws.BanAiWar.Toggle(warWasBanned); }
    }

    static void CheckEmpireYears()
    {
        checks = 0;
        // Rule data first, as at startup: the world must not run its first years without it.
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        Check(RegimeManager.regimes != null && RegimeManager.regimes.Count >= 12 && RegimeManager.regimes.ContainsKey(RegimeType.Feudalism), "regime templates load: " + (RegimeManager.regimes?.Count ?? 0));
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-EMPIRES", TerrainPreset.Continents, default);
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        Start(map).Activate(); var beforeFirst = WorldSwitch.Census();
        var (w, realm, empire, foundedAs, fault) = FoundOne(map);
        Console.WriteLine("   NewEmpire: " + (fault ?? (empire == null ? "returned nothing" : "empire " + empire.Key + " '" + foundedAs + "', core " + empire.CoreKingdom?.Name + ", emperor " + empire.Emperor?.FullName() +
                          "; the realm's culture '" + CultureService.GetRealmCulture(realm) + "', regime " + realm.GetRegime()?.type)));
        Check(fault == null && empire != null, "the ported code founds an empire on a realm" + (fault == null ? "" : ": " + fault));
        Check(empire.Alive && empire.CoreKingdom == realm && empire.Emperor == realm.Ruler && w.Empires.Get(empire.Key) == empire && realm.GetEmpire() == empire && realm.IsEmpire(), "the realm is the core of its empire and its ruler the emperor");
        var broken = EmpireInvariants.Check(w);
        Check(broken.Count == 0, "founding an empire keeps the world consistent" + (broken.Count > 0 ? ": " + broken[0] : ""));
        // yearly summaries, to place a difference between this world and its twin below
        string Sum(EmpireWorld x) => "people " + x.People.Count + "/" + x.Living.Count + ", renown " + x.Living.Sum(p => (long)p.Renown) + ", money " + x.Living.Sum(p => (long)p.Money) +
            ", clans " + x.Clans.Count + ", realms " + x.LiveRealms.Count + ", cities " + x.Cities.Count(c => c.Alive) + ", treasury " + x.LiveRealms.Sum(r => (long)r.GetMoney()) +
            ", annals " + x.Annals.Entries.Count + ", alliances " + x.Alliances.Count + ", wars " + x.Wars.Count + ", traits " + x.Living.Sum(p => p.TraitCount);
        var years = new List<string>();
        Run(w, 20, world => { years.Add(Sum(world)); var bad = EmpireInvariants.Check(world, 1); Check(bad.Count == 0, "the world stays consistent with an empire's year running" + (bad.Count > 0 ? ": " + bad[0] : "")); });
        var empireSlots = PortedSystems.Slots.Where(s => s.Name.StartsWith("empire: ")).ToList();
        string faults = string.Join("; ", empireSlots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault));
        Console.WriteLine("   an empire's year, 20 years: " + empireSlots.Count + " links, " + empireSlots.Count(s => s.Faults == 0 && s.Runs == 20) + " ran every year without fault" + (faults.Length > 0 ? "; faults: " + faults : ""));
        Check(empireSlots.Count >= 25 && empireSlots.All(s => s.Faults == 0 && s.Runs == 20), "every link of an empire's year runs each year without fault" + (faults.Length > 0 ? ": " + faults : ""));
        Check(empire.Alive && empire.CoreKingdom == realm, "the empire stands after twenty years");
        var bytes = EmpireSave.Encode(w);
        // The same steps on a fresh world: same key, same name, same world after twenty years.
        PortedSystems.Reset();
        Start(map).Activate(); var beforeSecond = WorldSwitch.Census();
        // Known: state carried between worlds. Caches inside the ported systems that no reset covers outlive a world,
        // so the first run after other worlds differs from later ones; two runs after the same history agree.
        int leftover = beforeFirst.Except(beforeSecond).Count() + beforeSecond.Except(beforeFirst).Count();
        var (twin, twinRealm, twinEmpire, twinName, twinFault) = FoundOne(map, realm.Id);
        var twinYears = new List<string>();
        Run(twin, 20, world => twinYears.Add(Sum(world)));
        int parted = Enumerable.Range(0, 20).FirstOrDefault(i => years[i] != twinYears[i]) + 1;
        var twinBytes = EmpireSave.Encode(twin);
        PortedSystems.Reset();
        var (third, thirdRealm, thirdEmpire, thirdName, thirdFault) = FoundOne(map, realm.Id);
        var thirdYears = new List<string>();
        Run(third, 20, world => thirdYears.Add(Sum(world)));
        // Saved while it is the current world (the ported systems' state goes with it, EmpireSave version 8), as twin was.
        var thirdBytes = EmpireSave.Encode(third); var thirdSkeleton = EmpireSave.Encode(third, 7);
        twin.Activate();
        var twinSkeleton = EmpireSave.Encode(twin, 7);
        int yearParted = Enumerable.Range(0, 20).FirstOrDefault(i => thirdYears[i] != twinYears[i]) + 1;
        Console.WriteLine("   two runs after the same history: years " + (thirdYears.SequenceEqual(twinYears) ? "the same" : "part at year " + yearParted + " (" + thirdYears[yearParted - 1] + " | " + twinYears[yearParted - 1] + ")") +
                          "; skeleton " + (thirdSkeleton.SequenceEqual(twinSkeleton) ? "the same" : "differs") + "; full save " + thirdBytes.Length + "/" + twinBytes.Length + " bytes");
        Check(WorldSwitch.Resets >= 80 && WorldSwitch.Switches > 0, "switching worlds resets the ported systems' state (" + WorldSwitch.Resets + " resets)");
        Check(twinFault == null && twinEmpire != null && twinEmpire.Key == empire.Key && twinName == foundedAs && empire.Key < 1000000,
              "the same world founds the same empire under the same key (" + empire.Key + " '" + foundedAs + "' vs " + (twinEmpire == null ? "none " + twinFault : twinEmpire.Key + " '" + twinName + "'") + ")");
        Check(thirdYears.SequenceEqual(twinYears) && thirdBytes.SequenceEqual(twinBytes), "two runs after the same history are the same twenty years on");
        Console.WriteLine("   known: state carried between worlds - " + leftover + " static values differ between the starts of the first and the second run" +
                          (years.SequenceEqual(twinYears) ? "; the runs agree all the same" : "; the first run parts from the later ones in year " + parted));
        EmpireWorld.Current = null;
        Console.WriteLine("PASS empires (" + checks + " checks)");
    }

    // Which people each realm belongs to, by where it lies.
    public static void CultureMap()
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var map = FlatGenerator.Generate(512, 256, "EMPIRE-CULTURES", TerrainPreset.Continents, default);
        var w = Start(map);
        var families = w.LiveRealms.Select(r => CultureService.GetRealmCulture(r)).ToList();
        int kinds = families.Distinct().Count();
        Console.WriteLine("   " + w.LiveRealms.Count + " realms, " + kinds + " peoples: " + string.Join(", ", families.GroupBy(f => f).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key + " " + g.Count())));
        Console.WriteLine("   regimes: " + string.Join(", ", w.LiveRealms.GroupBy(r => r.GetRegime()?.type.ToString() ?? "none").OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
        Check(w.LiveRealms.All(r => r.HasCulture() && CultureService.IsValidCulture(CultureService.GetRealmCulture(r)) && Cultures.FamilyOf(r.Culture) == CultureService.GetRealmCulture(r)), "every realm has a people");
        Check(w.LiveRealms.All(r => r.Cities.All(c => c.Culture == r.Culture)) && w.Living.Where(p => p.Realm != null).All(p => p.HasCulture()), "its cities and people share it");
        Check(families.All(f => CultureGeography.Families.Contains(f)), "only the historical peoples are placed");
        Check(kinds >= Math.Min(8, w.LiveRealms.Count / 3) && families.GroupBy(f => f).Max(g => g.Count()) <= Math.Max(4, w.LiveRealms.Count / 4), "peoples are many, not one everywhere");
        // History begins at the root of each people's institution line (the tribe for most; the Huaxia line has its own root).
        bool rooted = w.LiveRealms.All(r =>
        {
            string line = OnomasticsRule.ALL_CULTURE_RULE[CultureService.GetRealmCulture(r)].institution_line;
            return r.GetRegime() != null && InstitutionDefinitionRegistry.TryGetRootRegime(line, out RegimeType root) && r.GetRegime().type == root;
        });
        Check(rooted, "each realm starts at the root of its people's institution line");
        // A people's realms lie together: most realms have a realm of the same people among their nearest three.
        int together = w.LiveRealms.Count(r => w.LiveRealms.Where(o => o != r).OrderBy(o => w.Distance(o.Capital.Tile, r.Capital.Tile)).Take(3).Any(o => o.Culture == r.Culture));
        Check(together * 2 >= w.LiveRealms.Count, "a people's realms lie together (" + together + "/" + w.LiveRealms.Count + ")");
        // Hot desert goes to desert peoples, steppe to steppe peoples, where such land holds a realm.
        bool desertOk = true; bool steppeOk = true;
        foreach (var r in w.LiveRealms)
        {
            var cells = r.Cities.SelectMany(c => c.Tiles).ToList();
            double desert = cells.Count(t => map.Climates[t] == Koppen.BWh) / (double)cells.Count;
            double steppe = cells.Count(t => map.Climates[t] == Koppen.BSk || map.Climates[t] == Koppen.BWk) / (double)cells.Count;
            string f = CultureService.GetRealmCulture(r);
            if (desert > 0.8 && !(f == "Arab" || f == "Egypt" || f == "Persepolis" || f == "India")) desertOk = false;
            if (steppe > 0.8 && !(f == "Youmu" || f == "Persepolis" || f == "Xizang" || f == "Manzhou" || f == "Arab")) steppeOk = false;
        }
        Check(desertOk && steppeOk, "deep desert and steppe go to peoples of such land");
        // Same world, same peoples.
        // The opening names come from each people's own word lists (its rule file), not the placeholder lists: a city's name
        // is made of its people's city words, a ruler's given name is in its people's given-name or ancient lists.
        bool FromLists(string people, string name, params string[] groups) =>
            groups.Select(g => PartySystem.GetCultureWordPool(people, g)).Any(pool => pool.Any(word => word.Length > 0 && name.Contains(word)));
        var samples = w.LiveRealms.GroupBy(r => CultureService.GetRealmCulture(r)).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key + ": " + string.Join("/", g.Take(2).Select(r => r.Name + " " + (r.Ruler == null ? "-" : r.Ruler.FullName()))));
        Console.WriteLine("   opening names: " + string.Join("; ", samples));
        var zulu=PartySystem.GetCultureWordPool("Zulu","UnitNamesMale1");
        Check(zulu.Count>=200 && zulu.All(s=>!s.StartsWith("zulu_male_",StringComparison.Ordinal))
            && zulu.Contains("西波"),"Zulu men must have localized names, including the first row");
        var huaxia = w.LiveRealms.Where(r => CultureService.GetRealmCulture(r) == "Huaxia" && r.Ruler != null).ToList();
        Check(huaxia.Count == 0 || huaxia.All(r => FromLists("Huaxia", r.Ruler.Given, "UnitNamesMale1", "UnitNamesMale2", "AncientMaleNames") &&
                                                   FromLists("Huaxia", r.Capital.Name, "CityNames1", "CityNames2", "CityNames3")),
              "Huaxia realms open with names from Huaxia's word lists");
        var again = Start(map);
        Check(again.LiveRealms.Select(r => CultureService.GetRealmCulture(r)).SequenceEqual(families), "the same world gives the same peoples");
        Check(again.LiveRealms.Select(r => r.Name + (r.Ruler == null ? "" : r.Ruler.FullName())).SequenceEqual(w.LiveRealms.Select(r => r.Name + (r.Ruler == null ? "" : r.Ruler.FullName()))),
              "the same world gives the same names");
        // Twenty years on: nothing fails, and realms that came about since have a people too.
        Run(again, 20, world => { var bad = EmpireInvariants.Check(world, 1); Check(bad.Count == 0, "the world stays consistent" + (bad.Count > 0 ? ": " + bad[0] + " " + ForeignFaith(world) : "")); });
        string faults = string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault));
        Check(PortedSystems.TotalFaults == 0, "no ported system fails with peoples and regimes in the world: " + faults);
        var missing = again.LiveRealms.Where(realm => !realm.HasCulture());
        Check(!missing.Any(), "realms that came about since have a people: " + string.Join(", ", missing.Select(realm =>
            $"{realm.Name} #{realm.Id} founded at {realm.FoundedMonth}, seat {realm.Capital?.Id}/{realm.Capital?.Culture?.Family}, " +
            $"ruler {realm.Ruler?.Id}/{realm.Ruler?.Culture?.Family}, recorded people {realm.GetOrCreate(true)?.realm_culture}")));
        var recorded = again.LiveRealms.First(realm => realm.Capital != null && realm.Ruler != null && realm.HasCulture());
        var originalCulture = recorded.Culture;
        recorded.GetOrCreate().realm_culture = originalCulture.Family;
        recorded.SetCulture(null); recorded.Capital.SetCulture(null); recorded.Ruler.SetCulture(null);
        CultureGeography.Upkeep(again);
        Check(recorded.Culture == originalCulture && recorded.Capital.Culture == originalCulture && recorded.Ruler.Culture == originalCulture,
            "a new realm with its family already recorded recovers its culture for the state, its seat and its ruler");
        // Earth: realms take the people whose homeland holds their capital.
        EmpireWorld.Current = null;
        Console.WriteLine("PASS peoples by geography (" + checks + " checks)");
    }

    // Diagnostic: why cities do not take free land.
    public static void Expand()
    {
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-ARISE", TerrainPreset.Continents, default);
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var w = Start(map); Run(w, 1);
        Console.WriteLine("   zone limit " + CityExpansionPatch.ZoneLimit + ", borders locked " + CityTerritoryProtection.BordersLocked + ", wilderness on " + WildernessSystem.Enabled + " regions " + WildernessSystem.Regions.Count);
        foreach (var city in w.Cities.Where(c => c.Alive).Take(6))
        {
            var target = CityZoneGrowth.Instance.getZoneToClaim(city.Leader, city);
            Console.WriteLine("   " + city.Name + " cells " + city.Tiles.Count + " at limit " + CityExpansionPatch.AtLimit(city) + " can grow " + city.CanGrowZones() +
                " target " + (target == null ? "none" : target.ToString() + " claim " + CityExpansionPatch.CanClaimZone(city, target) + " settled " + CityExpansionPatch.Settled(city, target) +
                " add " + CityExpansionPatch.CanAddZone(city, target) + " reach " + CityExpansionPatch.Reachable(target, city) + " border " + CityExpansionPatch.Bordering(city, target) +
                " good " + (target.CanBeClaimedByCity(city) && target.Neighbours.Any(n => n?.City == city))));
        }
    }

    // Diagnostic: the same world three times; where do the runs part, and in what.
    public static void Twins()
    {
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-RUNNING", TerrainPreset.Continents, default);
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        List<string[]> RunOnce()
        {
            var w = Start(map); var rows = new List<string[]>();
            Run(w, 40, x => rows.Add(new[] {
                "people " + x.Cities.Where(c => c.Alive).Sum(c => (long)c.Population),
                "groups " + x.Cities.Where(c => c.Alive).Sum(c => (double)CityPopulationSystem.GetTotal(c)).ToString("0"),
                "treasury " + x.Ledger.Realms.Sum(r => r.Treasury),
                "wars " + x.Wars.Count, "persons " + x.People.Count, "realms " + x.LiveRealms.Count, "cities " + x.Cities.Count,
                "renown " + x.Living.Sum(p => (long)p.Renown), "plots " + DecisionSystem.Started, "corps " + CorpsSystem.All().Count() }));
            return rows;
        }
        var a = RunOnce(); var b = RunOnce(); var c = RunOnce();
        string Part(List<string[]> x, List<string[]> y)
        {
            for (int i = 0; i < x.Count; i++)
                for (int k = 0; k < x[i].Length; k++)
                    if (x[i][k] != y[i][k]) return "year " + (i + 1) + ": " + x[i][k] + " vs " + y[i][k];
            return "same";
        }
        Console.WriteLine("   first vs second: " + Part(a, b));
        Console.WriteLine("   second vs third: " + Part(b, c));
    }

    // Empires the world founds by itself: a realm's empire check starts the plot that prepares a proclamation,
    // the decision system carries it through, and the ported founding code makes the empire.
    // Who holds a faith or culture another world keeps, and where it came from (for the consistency message).
    static string ForeignFaith(EmpireWorld w)
    {
        bool Foreign(Religion x) => x != null && x.Alive && w.Religions.Get(x.Key) != x;
        bool Alien(Culture x) => x != null && x.Alive && w.Cultures.Get(x.Key) != x;
        foreach (var p in w.People)
        {
            if (!Foreign(p.Religion) && !Alien(p.Culture)) continue;
            return "[person " + p.Id + " " + p.Name + " born month " + p.BirthMonth + " alive " + p.Alive + ", city " + p.City?.Name + ", clan " + p.Clan?.Name +
                ", culture " + p.Culture?.Key + " " + p.Culture?.Name + (Alien(p.Culture) ? " (foreign; here: " + w.Cultures.Get(p.Culture.Key)?.Name + ")" : "") +
                ", religion " + p.Religion?.Key + " " + p.Religion?.Name + (Foreign(p.Religion) ? " (foreign; here: " + w.Religions.Get(p.Religion.Key)?.Name + ")" : "") +
                ", world month " + w.Month + "]";
        }
        return "";
    }

    static string lastNullAt;
    // Settleable land no city holds: how much, how much lies in wilderness, and how much borders a city.
    static string FreeLand(EmpireWorld w)
    {
        var wild = new HashSet<int>(WildernessSystem.Regions.SelectMany(r => r.Zones));
        int free = 0, inWild = 0, byCity = 0;
        for (int i = 0; i < w.TileCity.Length; i++)
        {
            if (w.TileCity[i] >= 0 || !w.Settleable(i)) continue;
            free++;
            if (wild.Contains(i)) inWild++;
            else if (w.Zones.ById(i)?.Neighbours.Any(n => w.TileCity[n.Index] >= 0) == true) byCity++;
        }
        return free + " (in wilderness " + inWild + ", next to a city " + byCity + ")";
    }

    public static void EmpiresArise(int width = 256, int years = 150)
    {
        checks = 0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder = DataFolder(); RuleData.Load();
        PortedSystems.Reset(); PortedSystems.Enabled = true;
        var map = FlatGenerator.Generate(width, width / 2, "EMPIRE-ARISE", TerrainPreset.Continents, default);
        // What the ported systems write to the log (several catch their own errors and only log them).
        var logged = new Dictionary<string, int>();
        // The institution system's yearly line per people (where its reforms stand and what holds them up): the last one kept.
        var progress = new Dictionary<string, string>();
        // Tribal wars ended by the loser conceding (tribute, and with a tribal union the loser joins the winner's confederation).
        int conceded = 0;
        LogService.Sink = (level, message) =>
        {
            if (level == LogLevel.Info)
            {
                if (message.Contains("[部落之战]") && !message.Contains("失败")) conceded++;
                int at = message.IndexOf("[制度进度]", StringComparison.Ordinal);
                if (at >= 0) { string rest = message.Substring(at + 6).Trim(); int cut = rest.IndexOfAny(new[] { ' ', '：', ':' }); progress[cut > 0 ? rest.Substring(0, cut) : rest] = rest; }
                return;
            }
            string key = level + ": " + (message.Length > 300 ? message.Substring(0, 300) : message).Replace('\n', ' ');
            if (!logged.ContainsKey(key) && message.Contains("Object reference not set") && lastNullAt != null)
                Console.WriteLine("   thrown at (first time): " + key + "\n" + lastNullAt);
            logged[key] = logged.TryGetValue(key, out int n) ? n + 1 : 1;
        };
        // Systems that catch their own errors log only the message: keep where the last null reference was thrown.
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => { if (e.Exception is NullReferenceException) lastNullAt = Environment.StackTrace; };
        var w = Start(map);
        int startedBefore = DecisionSystem.Started, finishedBefore = DecisionSystem.Finished;
        var founded = new List<string>();
        var seen = new HashSet<long>();
        Run(w, years, world =>
        {
            var bad = EmpireInvariants.Check(world, 1);
            Check(bad.Count == 0, "the world stays consistent while empires may arise" + (bad.Count > 0 ? ": " + bad[0] : ""));
            foreach (var e in world.Empires.list)
                if (seen.Add(e.Key)) founded.Add(world.Year + "年 " + e.Name + "(" + e.CoreKingdom?.Name + "，" + CultureService.GetRealmCulture(e.CoreKingdom) + ")");
            if (world.Year % 20 == 0)
                Console.WriteLine("   year " + world.Year + ": wilderness " + WildernessSystem.Regions.Count + " regions, " + WildernessSystem.Regions.Sum(r => r.Zones.Count) + " cells (" +
                    string.Join("/", WildernessSystem.Regions.GroupBy(r => r.Kind).Select(g => g.Key + " " + g.Count())) + "), city land " + world.Cities.Where(c => c.Alive).Sum(c => c.Tiles.Count) + " cells; realms " + world.LiveRealms.Count + ", wars " + world.Wars.Count + " (" + world.LiveWars.Count + " running), cities changed hands " +
                    world.Annals.Entries.Count(e => e.Kind == AnnalKind.CityTransferred) + ", tribes conceded " + conceded + "; cities " + world.Cities.Count(c => c.Alive) + " (" + world.Cities.Count + " in all), one-city realms " + world.LiveRealms.Count(r => r.Cities.Count == 1) + "; cities by people " + string.Join("/", new[] { 0, 25, 50, 75, 100 }.Select(q => { var pops = world.Cities.Where(c => c.Alive).Select(c => c.Population).OrderBy(x => x).ToList(); return pops.Count == 0 ? 0 : (long)pops[Math.Min(pops.Count - 1, q * pops.Count / 100)]; })) + "; " + string.Join("; ", world.LiveRealms.GroupBy(r => EmpireFormationService.Diagnose(r) ?? "ok")
                    .OrderByDescending(g => g.Count()).Take(5).Select(g => g.Key + " " + g.Count())) +
                    "; regimes " + string.Join(", ", world.LiveRealms.GroupBy(r => r.GetRegime()?.type.ToString() ?? "none").OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key + " " + g.Count())) +
                    "; peoples (era, institutions) " + string.Join(", ", world.LiveRealms.Select(r => CultureService.GetRealmCulture(r)).Distinct().OrderBy(c => c)
                        .Select(c => c + " " + TechnologySystem.GetEraTier(c) + "/" + (InstitutionSystem.GetOrCreateCultureState(c)?.enacted_node_ids?.Count ?? 0) +
                            " t" + TechnologySystem.GetState(c).researched_techs.Count + " p" + TechnologySystem.GetState(c).last_yearly_points.ToString("0") + (TechnologySystem.GetState(c).auto_research ? "" : " manual"))));
        });
        string faults = string.Join("; ", PortedSystems.Slots.Where(s => s.Faults > 0).Select(s => s.Name + " x" + s.Faults + " " + s.LastFault));
        LogService.Sink = null;
        foreach (var entry in logged.OrderByDescending(p => p.Value).Take(12)) Console.WriteLine("   log x" + entry.Value + " " + entry.Key);
        foreach (var entry in progress.OrderBy(p => p.Key)) Console.WriteLine("   institutions: " + entry.Value);
        // Where research stands for the people furthest ahead: what holds its next technologies.
        string ahead = w.LiveRealms.Select(r => CultureService.GetRealmCulture(r)).Distinct().OrderByDescending(c => TechnologySystem.GetState(c).researched_techs.Count).ThenBy(c => c).FirstOrDefault();
        if (ahead != null)
        {
            TechnologySystem.EnsureLoaded();
            var open = TechnologySystem.Config.techs.Where(t => !TechnologySystem.HasTech(ahead, t.id)).ToList();
            Console.WriteLine("   research of " + ahead + ": culture level " + TechnologySystem.GetCultureLevel(ahead) + ", max tier " + TechnologySystem.GetMaxTierForCulture(ahead) +
                ", era " + TechnologySystem.GetEraTier(ahead) + "; not yet: " + string.Join(", ", open.GroupBy(t => TechnologySystem.GetTechStatus(ahead, t)).Select(g => g.Key + " " + g.Count())) +
                "; lowest: " + string.Join(", ", open.OrderBy(t => t.tier).Take(8).Select(t => t.id + "(t" + t.tier + " " + TechnologySystem.GetTechStatus(ahead, t) + ")")));
        }
        Console.WriteLine("   slowest systems: " + string.Join(", ", PortedSystems.Slots.OrderByDescending(s => s.TotalMs).Take(8).Select(s => s.Name + " " + (s.TotalMs / Math.Max(1, s.Runs)).ToString("0.0") + " ms avg, worst " + s.WorstMs.ToString("0") + " ms")));
        Console.WriteLine("   " + DecisionSystem.Summary());
        var rulersNow = w.LiveRealms.Where(r => r.Ruler != null).Select(r => r.Ruler).ToList();
        Console.WriteLine("   decisions weighed: planned " + DecisionSystem.Planned + ", with options " + DecisionSystem.Weighed + "; rulers' talents (stewardship/warfare/intelligence/diplomacy, best) " +
            rulersNow.Max(p => p.Stewardship) + "/" + rulersNow.Max(p => p.Warfare) + "/" + rulersNow.Max(p => p.Intelligence) + "/" + rulersNow.Max(p => p.Diplomacy) +
            ", renown " + rulersNow.Min(p => p.Renown) + ".." + rulersNow.Max(p => p.Renown) + ", realm renown up to " + w.LiveRealms.Max(r => r.GetRenown()));
        Console.WriteLine("   empires founded: " + (founded.Count == 0 ? "none" : string.Join("; ", founded)));
        // Why realms do not go to war: the war plot's own conditions in their order, the first that fails (test-only, by reflection).
        var plots = typeof(EmpireCraftPlotsAddition);
        System.Reflection.MethodInfo Private(string name) => plots.GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
        var needed = Private("IsWarNeededForPlot"); var canStart = Private("CanStartModWar");
        string Gate(Realm r)
        {
            var king = r.Ruler; if (king == null) return "no ruler";
            if (r.GetRegime()?.IsAllowDiplomacy() == false) return "regime allows no diplomacy";
            if (DiplomacyLaws.WarBlocked) return "war blocked by law";
            if (CorpsSystem.CannotFundWar(r)) return "cannot fund a war";
            if (!(bool)needed.Invoke(null, new object[] { r })) return "no war needed (troops " + r.Warriors() + ", wars " + r.Wars.Count + ")";
            if (EmpireCraftPlotsAddition.GetWarTarget(r) == null) return "no target among " + w.NeutralRealms(r).Count + " neutral realms";
            return (bool)canStart.Invoke(null, new object[] { new SchemeContext { Asset = PlotKinds.Library.get("empirecraft_war"), Def = DecisionSystem.SchemeOf("empirecraft_war"), Person = PersonView.Of(king), Role = SchemeRole.King, Realm = r, City = r.Capital } }) ? "could start" : "other condition";
        }
        string Target(Realm a, Realm b)
        {
            if (NationalSentimentSystem.InSameUnitedFront(a, b)) return "united front";
            if (EmpirePartitionSystem.InAmity(a, b)) return "amity";
            if (TribalFissionService.Bound(a, b)) return "bound tribes";
            if (!b.HasCities() || b.GetAge() < WorldRules.m.minimum_kingdom_age_for_attack) return "too young";
            if (!a.Capital.ReachableFrom(b.Capital) && !StraitReach.Across(a, b)) return "not reachable";
            if (!SteppeOrderSystem.PeacetimeWarAllowed(a, b)) return "steppe peace";
            if (!WarReach.WarNear(a, b)) return a.Cities.Any(c => c.NeighbourRealms.Contains(b)) ? "not near (cities touch)" : "not near (" + (int)a.Cities.Min(x => b.Cities.Min(y => w.Distance(x.Tile, y.Tile))) + " cells apart, wilderness between " + a.Cities.Sum(c => WildernessNeighbours.Of(c).Count()) + ")";
            if (WarSituation.Power(a) <= WarSituation.Power(b)) return "not stronger";
            if (!WarGate.CanDeclare(a, b)) return "war gate";
            return "valid";
        }
        Console.WriteLine("   war targets (pairs): " + string.Join("; ", w.LiveRealms.SelectMany(a => w.NeutralRealms(a).Select(b => Target(a, b))).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
        // A war declared by hand between the two nearest realms of one landmass: do corps march, fight, take cities?
        var pair = w.LiveRealms.SelectMany(a => w.LiveRealms.Where(b => b.Id > a.Id && a.Capital.ReachableFrom(b.Capital)).Select(b => (a, b)))
            .OrderBy(x => w.Distance(x.a.Capital.Tile, x.b.Capital.Tile)).FirstOrDefault();
        if (pair.a != null)
        {
            var (strong, weak) = WarSituation.Power(pair.a) >= WarSituation.Power(pair.b) ? (pair.a, pair.b) : (pair.b, pair.a);
            int handsBefore = w.Annals.Entries.Count(e => e.Kind == AnnalKind.CityTransferred);
            int apart = (int)w.Distance(strong.Capital.Tile, weak.Capital.Tile);   // before the war: one side may be gone after it
            var trial = w.StartWar(strong, weak, WarKinds.Normal);
            int corpsSeen = 0;
            for (int m = 0; m < 120 && trial != null && trial.Alive; m++)
            {
                EmpireSimulation.Month(w); corpsSeen = Math.Max(corpsSeen, CorpsSystem.All().Count());
                if (m % 12 != 11 && trial.Alive) continue;
                // Where the trial war stands: each side's corps by task and men, how much of the weak capital the strong side holds.
                string Side(Realm r) => string.Join("/", CorpsSystem.All().Where(c => c.kingdom == r).Select(c => c.corps).GroupBy(c => c.task).Select(g => g.Key + " " + g.Count() + "x" + (int)g.Average(c => c.strength)));
                var cap = weak.Capital;
                Console.WriteLine("     month " + (m + 1) + ": " + strong.Name + " [" + Side(strong) + "] " + weak.Name + " [" + Side(weak) + "]; " +
                    (cap == null ? "weak capital gone" : cap.Name + " cells " + cap.Zones.Count + " valid " + cap.GetValidCityZoneCount() + " held by attacker " + cap.GetOccupiedTileZoneCount(strong) +
                    " need " + cap.GetRequiredFinishedCaptureRate(strong).ToString("0.00")));
            }
            Console.WriteLine("   trial war " + strong.Name + " (" + strong.Cities.Count + " cities, power " + WarSituation.Power(strong) + ") on " + weak.Name + " (" + weak.Cities.Count + ", " + WarSituation.Power(weak) + "), " +
                apart + " cells apart: " + (trial == null ? "not declared" : trial.Alive ? "still on after 10 years" : "ended " + trial.Outcome + " after " + trial.DurationMonths() + " months") +
                ", corps up to " + corpsSeen + ", cities changed hands " + (w.Annals.Entries.Count(e => e.Kind == AnnalKind.CityTransferred) - handsBefore));
            if (trial != null)
                Console.WriteLine("   trial war aim " + WarGoalSystem.Get(trial) + ", chronicle: " + string.Join(" | ", (trial.GetOrCreate().chronicle ?? new List<WarChronicleEntry>()).Select(e => e.kind + ":" + e.text)));
        }
        Console.WriteLine("   war gates: " + string.Join("; ", w.LiveRealms.GroupBy(Gate).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
        Check(PortedSystems.TotalFaults == 0, "no ported system fails while realms weigh empires: " + faults);
        // The path runs: research and reforms move every people on, and realms grow out of the tribe.
        var peoples = w.LiveRealms.Select(r => CultureService.GetRealmCulture(r)).Distinct().ToList();
        Check(peoples.All(c => TechnologySystem.GetState(c).researched_techs.Count > 0), "every people researches");
        Check(peoples.Count(c => (InstitutionSystem.GetOrCreateCultureState(c)?.enacted_node_ids?.Count ?? 0) > 1) * 2 >= peoples.Count, "most peoples carry out reforms");
        int settled = w.LiveRealms.Count(r => !TribalFissionService.IsTribal(r));
        // Realms growing out of the tribe within these years depends on how the world goes: reported, not required.
        // Realms go to war on their own and wars are won: cities change hands, a tribe (one city each in the mod) concedes
        // and pays when its city falls, or the winner dictates the peace. Whether cities change hands within these years
        // depends on how the world goes (all tribes, none do): reported, not required. Then the world founds an empire.
        var normalWars = w.Wars.Where(x => x.Kind == WarKinds.Normal).ToList();
        int won = normalWars.Count(x => x.Outcome == WarOutcome.Attackers || x.Outcome == WarOutcome.Defenders);
        Console.WriteLine("   war outcomes: " + string.Join(", ", normalWars.GroupBy(x => x.Alive ? "running" : x.Outcome.ToString()).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())) +
            "; cities changed hands " + w.Annals.Entries.Count(e => e.Kind == AnnalKind.CityTransferred) + ", tribes conceded " + conceded);
        // How the wars that were won were won: by aim, and the last line of each one's chronicle.
        Console.WriteLine("   won wars by aim: " + string.Join(", ", normalWars.Where(x => x.Outcome == WarOutcome.Attackers || x.Outcome == WarOutcome.Defenders)
            .GroupBy(x => x.Outcome + " " + WarGoalSystem.Get(x)).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
        foreach (var x in normalWars.Where(x => x.Outcome == WarOutcome.Attackers).Take(4))
            Console.WriteLine("     " + x.Name + ": " + string.Join(" | ", (x.GetOrCreate().chronicle ?? new List<WarChronicleEntry>()).Select(e => e.kind + ":" + e.text)));
        Check(normalWars.Count > 0 && won > 0, "realms go to war and wars are won");
        // Offices: the realm and city routines give every realm and city the office its regime sets (the mod's realm-type and
        // office checks), and the routine slots that ran or failed.
        var routineSlots = PortedSystems.Slots.Where(s => s.Name.StartsWith("routine: ")).ToList();
        Console.WriteLine("   offices: realms " + w.LiveRealms.Count(r => r.GetOfficeID() >= 0) + "/" + w.LiveRealms.Count + ", cities " + w.Cities.Count(c => c.Alive && c.GetOfficeID() >= 0) + "/" + w.Cities.Count(c => c.Alive) +
                          ", " + OfficeManager.Offices.Count + " in all; routines " + routineSlots.Count + " (" + string.Join(", ", routineSlots.Select(s => s.Name + (s.Faults > 0 ? " x" + s.Faults + " " + s.LastFault : "") + " " + (s.TotalMs / Math.Max(1, s.Runs)).ToString("0.0") + "ms")) + ")");
        // Where state settlement stands for each realm (why no new city is founded), and the land cities hold (the cap is per city).
        var cells = w.Cities.Where(c => c.Alive).Select(c => c.Zones.Count).OrderBy(x => x).ToList();
        Console.WriteLine("   settlement: " + string.Join(", ", w.LiveRealms.GroupBy(r => r.GetOrCreate().settlement?.status ?? "none").OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())) +
            "; city cells " + (cells.Count == 0 ? "none" : cells[0] + "/" + cells[cells.Count / 2] + "/" + cells[cells.Count - 1]) + " (cap " + ModClass.CITY_MAX_ZONES + ")" +
            "; free settleable cells " + FreeLand(w));
        // Cities short of the cap with free settleable land next to them: what growth picks and why it is not taken.
        foreach (var city in w.Cities.Where(c => c.Alive && !CityExpansionPatch.AtLimit(c) &&
                     c.Tiles.Any(i => w.Zones.ById(i).Neighbours.Any(n => w.TileCity[n.Index] < 0 && w.Settleable(n.Index)))).Take(6))
        {
            var target = CityZoneGrowth.Instance.getZoneToClaim(city.Leader, city);
            Console.WriteLine("   stuck " + city.Name + " (" + city.Realm?.Name + ") cells " + city.Tiles.Count + " people " + city.Population + " target " + (target == null ? "none" :
                target.ToString() + " claim " + CityExpansionPatch.CanClaimZone(city, target) + " settled " + CityExpansionPatch.Settled(city, target) +
                " add " + CityExpansionPatch.CanAddZone(city, target) + " reach " + CityExpansionPatch.Reachable(target, city) + " border " + CityExpansionPatch.Bordering(city, target)));
        }
        // An empire proclaimed (become_empire) or, while realms are tribes, a tribal confederation won in war (the mod's empire of the tribal age).
        Check(founded.Count > 0, "the world founds an empire or a tribal confederation by itself");
        foreach (var e in w.Empires.list) Check(e.CoreKingdom != null && (!e.Alive || e.CoreKingdom.IsEmpire()), "an empire stands on its core realm");
        Console.WriteLine("PASS empires arise (" + checks + " checks): " + settled + " realms out of the tribe, " + founded.Count + " empires in " + years + " years, " + (DecisionSystem.Finished - finishedBefore) + " plots done");
    }

    // The grid as the ported systems see it: cells, terrain, a city's territory and neighbours.
    public static void Grid()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-GRID", TerrainPreset.Continents, default);
        var w = Start(map); w.Activate();
        Check(w.Width == 256 && w.Height == 128 && w.Zones.Count == 256 * 128 && w.Zones.Get(3, 5).Index == 5 * 256 + 3 && w.Zones.ById(7).X == 7 && w.CellAt(-1) == null && w.CellAt(0, 128) == null, "cells by coordinate and index");
        var west = w.CellAt(0, 40); var east = w.CellAt(255, 40);
        Check(Land.SquaredDist(west, east) == 1 && Land.SquaredDist(w.CellAt(10, 10), w.CellAt(13, 14)) == 25 && Land.Dist(w.CellAt(10, 10), w.CellAt(13, 14)) == 5f &&
              Land.SquaredDist(w.CellAt(0, 0), w.CellAt(128, 0)) == 128 * 128 && Land.SquaredDist(west, null) == int.MaxValue, "cell distances go the short way round");
        Check(ReferenceEquals(w.CellAt(256, 40), west) && west.Left == east && east.Right == west && west.Neighbours.Length == 4 && west.NeighboursAll.Length == 8 && w.CellAt(10, 0).Neighbours.Length == 3 && w.CellAt(10, 0).OnEdge && !west.OnEdge, "the grid wraps east-west and ends at the polar rows");
        Check(ReferenceEquals(west.Zone, west) && ReferenceEquals(west.Center, west) && west.Tiles.Count == 1 && west.Pos.x == 0 && west.PosV.y == 40f, "a cell is its own zone, centre and tile");
        Check(w.Zones.All.Count == w.Zones.Count && ReferenceEquals(w.Zones.All[41], w.CellAt(41)) && w.AllCells.Length == w.Zones.Count && w.Zones.Lookup.TryGetValue(41, out Cell found) && found == w.CellAt(41) &&
              !w.Zones.Lookup.TryGetValue(-1, out found) && found == null, "all cells as a list, an array, and by number");
        Check(w.Zones.All.All(c => c.GroundCount + c.LiquidCount == Land.TilesPerZone && (c.IsWater ? c.GroundCount == 0 : c.GroundCount > 0)) &&
              w.Zones.All.Where(c => !c.Type.Liquid).All(c => c.Type.BiomeId.StartsWith("biome_") && c.Type.BiomeAsset != null && c.Type.BiomeAsset.TileHigh != c.Type.Id) &&
              w.Zones.All.Select(c => c.Type).Distinct().Select(t => t.Index).Distinct().Count() == w.Zones.All.Select(c => c.Type).Distinct().Count(), "ground and water are counted in the mod's small tiles; every kind of land has a biome id and a number of its own");
        int sea = Enumerable.Range(0, map.Count).First(i => map.Water[i] == WaterKind.DeepOcean);
        var city = w.LiveRealms[0].Capital; var seat = city.SeatCell();
        Check(w.CellAt(sea).Type.Liquid && w.CellAt(sea).Type.Ocean && !w.CellAt(sea).IsLand && w.CellAt(sea).City == null && !w.CellAt(sea).IsSameIsland(seat), "the sea is water, belongs to no city and to no landmass");
        Check(seat.Type.Ground && !seat.Type.Liquid && seat.IsLand && seat.City == city && seat.Realm == city.Realm && seat.IsSameIsland(seat) && !seat.CanSettle && seat.Type.HeightMin <= seat.Height, "a city's seat is its own land");
        Check(city.Zones.Count == city.Tiles.Count && city.Zones[0] == seat && city.Zones.All(c => c.City == city) && city.Center.x == seat.X, "a city's zones are the cells of its tiles");
        foreach (var other in w.Cities)
            foreach (var near in other.NeighbourCities)
                Check(near != other && near.NeighbourCities.Contains(other), "neighbouring is mutual");
        Check(w.Cities.All(c => c.NeighbourRealms.All(r => r != c.Realm && r.Alive)), "neighbouring realms are foreign and alive");
        var free = city.Zones.SelectMany(c => c.Neighbours).FirstOrDefault(c => c.City == null && c.IsLand &&
            WorldOps.ClaimEntryObstacle(w, city, c.Index) == null && WorldOps.ProvinceObstacle(w, c.Index, city) == null);
        if (free != null)
        {
            int before = city.Tiles.Count;
            city.AddZone(free); city.AddZone(free);
            var unit = w.Map.NaturalProvinces.TilesOf(w.Map.NaturalProvinces.ProvinceAt(free.Index));
            Check(city.Tiles.Count == before + unit.Count && unit.All(tile => w.CityAt(tile) == city) && city.Zones.Contains(free),
                "a city takes an adjacent natural province once");
            city.RemoveZone(free); city.RemoveZone(seat);
            Check(city.Tiles.Count == before && free.City == null && seat.City == city && !city.Zones.Contains(free), "a city gives a cell back but never its seat");
        }
        Consistent(w, "after territory changes");
        var loaded = EmpireSave.Decode(EmpireSave.Encode(w), w.Map);
        Check(loaded.Cities[city.Id].SeatCell().City == loaded.Cities[city.Id] && loaded.Cities[city.Id].Zones.Count == city.Tiles.Count, "a loaded city knows its world");
        EmpireWorld.Current = null;
        Console.WriteLine("PASS grid (" + checks + " checks)");
    }

    // The shared frame budget: jobs run once a frame while there is budget, are put
    // off when there is none, and are never starved.
    public static void Scheduling()
    {
        checks = 0;
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        int ran = 0;
        for (int frame = 0; frame < 60; frame++)
        {
            FrameClock.Advance(1f / 60f);
            Check(FrameJobs.Run("check.light", FrameJobs.Priority.Normal, () => ran++), "an affordable job runs every frame");
            Check(!FrameJobs.Run("check.light", FrameJobs.Priority.Normal, () => ran++), "a job runs once a frame");
        }
        Check(ran == 60 && SimulationFrameBudget.BudgetMilliseconds >= 1d && SimulationFrameBudget.BudgetMilliseconds <= 8d, "budget " + SimulationFrameBudget.BudgetMilliseconds);
        int low = 0, longestGap = 0, gap = 0;
        for (int frame = 0; frame < 300; frame++)
        {
            FrameClock.Advance(1f / 60f);
            // A greedy high-priority job spends the whole frame budget first.
            FrameJobs.Run("check.greedy", FrameJobs.Priority.High, () => { var clock = System.Diagnostics.Stopwatch.StartNew(); while (clock.Elapsed.TotalMilliseconds < SimulationFrameBudget.BudgetMilliseconds + 0.5d) { } });
            if (FrameJobs.Run("check.low", FrameJobs.Priority.Low, () => low++)) { longestGap = Math.Max(longestGap, gap); gap = 0; } else gap++;
        }
        Check(low >= 3 && low < 300 && longestGap <= 90, "a starved low job is forced through within 90 frames: ran " + low + ", longest wait " + longestGap);
        Check(FrameJobs.BuildReport() != null, "deferrals are reported");
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        Console.WriteLine("PASS frame budget (" + checks + " checks; low job ran " + low + "/300 frames under a greedy job, longest wait " + longestGap + " frames)");
    }

    public static void Data()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        var lines = new List<string>(); int warnings = LogService.Warnings, errors = LogService.Errors;
        LogService.Sink = (level, message) => { if (level != LogLevel.Info) lines.Add(level + ": " + message); };
        InstitutionDefinitionRegistry.Load();
        int nodes = InstitutionDefinitionRegistry.All.Count();
        var trees = InstitutionDefinitionRegistry.Lines;
        Check(LogService.Errors == errors, "institution data must load without errors: " + string.Join(" | ", lines.Take(3)));
        Check(trees.Count >= 7 && nodes > 300, "institution trees: " + trees.Count + " lines, " + nodes + " nodes");
        foreach (string line in trees)
        {
            Check(InstitutionDefinitionRegistry.GetRootNodes(line).Count > 0, line + " has no root node");
            Check(InstitutionDefinitionRegistry.TryGetRootRegime(line, out _), line + " root declares no regime");
            var ordered = InstitutionDefinitionRegistry.GetForTreeLayout(line);
            var index = ordered.Select((n, i) => (n.id, i)).ToDictionary(x => x.id, x => x.i, StringComparer.Ordinal);
            foreach (var node in ordered)
            {
                Check(InstitutionDefinitionRegistry.ArePrerequisitesMet(node, id => true), node.id + " has unreachable prerequisites");
                foreach (string req in InstitutionDefinitionRegistry.GetAllPrerequisites(node))
                    if (index.TryGetValue(req, out int reqIdx))
                        Check(reqIdx < index[node.id], line + ": prerequisite " + req + " must precede " + node.id + " in tree layout");
            }
        }
        Check(InstitutionDefinitionRegistry.GetNodesWithFeature(PartySystem.FeaturePartyPolitics).Any(), "some line opens party politics");
        int institutionWarnings = LogService.Warnings - warnings;
        Check(institutionWarnings == 0, "institution trees must load without warnings, got " + institutionWarnings + ": " + string.Join(" | ", lines.Take(3)));
        OnomasticsRule.ReadSetting();
        Check(OnomasticsRule.ALL_CULTURE_RULE.Count >= 27, "culture rules: " + OnomasticsRule.ALL_CULTURE_RULE.Count);
        Check(OnomasticsRule.ALL_CULTURE_RULE.ContainsKey("Huaxia") && "Youmu".IsNomadCulture() && !"Huaxia".IsNomadCulture(), "culture traits");
        Check("Huaxia".GetCultureColor() != "Roma".GetCultureColor(), "cultures have their own colours");
        LM.Clear(); int texts = LM.LoadFile(Path.Combine(GameData.Folder, "Locales", "ch.json")); LM.Language = "ch";
        Check(texts > 5000 && SocialClass.Peasant.ToTranslate() != "class_peasant", "text table: " + texts + " entries");
        Check(!string.IsNullOrEmpty("Huaxia".GetCultureTranslate()), "culture names translate");
        // What the regime editor changes in Data is what the game reads at start (RuleData, the mod's start order): the rank and
        // title tables, every people's word lists, era names, shared party names and book titles, and the laws.
        string FirstKey(string file) => File.ReadLines(file).Skip(1).Select(l => l.Split(',')[0].Trim()).First(k => k.Length > 0);
        string locales = Path.Combine(GameData.Folder, "Locales"), cultures = Path.Combine(locales, "Cultures");
        RuleData.Load();
        var tables = new[] { Path.Combine(locales, "OfficialRanks.csv"), Path.Combine(locales, "PeeragesLevelNames.csv"), Path.Combine(cultures, "YearName1.csv"),
            Directory.EnumerateFiles(Path.Combine(cultures, "Culture_Huaxia"), "*.csv").OrderBy(f => f, StringComparer.Ordinal).First(),
            Directory.EnumerateFiles(Path.Combine(cultures, "Culture_Roma"), "*.csv").OrderBy(f => f, StringComparer.Ordinal).First(),
            Directory.EnumerateFiles(Path.Combine(cultures, "PartyNames"), "*.csv").OrderBy(f => f, StringComparer.Ordinal).First(),
            Directory.EnumerateFiles(Path.Combine(cultures, "Books"), "*.csv").OrderBy(f => f, StringComparer.Ordinal).First() };
        foreach (string table in tables) Check(LM.Has(FirstKey(table)), "texts of " + Path.GetFileName(table) + " are read");
        LM.Clear();
        RuleData.Load();
        Check(LM.Get("Origin_city") == "部落", "reloading texts restores the city title of an already loaded regime");
        int wordLists = Directory.EnumerateFiles(cultures, "*.csv", SearchOption.AllDirectories).Count();
        Check(EmpireLawSystem.Laws.Count > 0, "the laws are read: " + EmpireLawSystem.Laws.Count);
        LogService.Sink = null;
        Console.WriteLine("PASS rule data (" + checks + " checks): " + trees.Count + " institution lines, " + nodes + " nodes, " +
                          OnomasticsRule.ALL_CULTURE_RULE.Count + " cultures, " + texts + " texts, " + wordLists + " word lists, " + EmpireLawSystem.Laws.Count + " laws; " + institutionWarnings + " institution warnings, " +
                          (LogService.Warnings - warnings - institutionWarnings) + " culture warnings (the mod's own data notes)");
    }

    static EmpireWorld Start(WorldData map) => EmpireRunner.Open(map.Clone(), FMath.Seed(map.Seed));
    static void Run(EmpireWorld w, int years, Action<EmpireWorld> yearly = null)
    {
        for (int m = 0; m < years * 12; m++) { EmpireSimulation.Month(w); if (w.Month % 12 == 0) yearly?.Invoke(w); }
    }
    static void Consistent(EmpireWorld w, string when)
    {
        var errors = EmpireInvariants.Check(w); checks++;
        if (errors.Count > 0) throw new Exception(when + ": " + string.Join("; ", errors));
        foreach (var realm in w.Realms)
        {
            if (!realm.Alive) continue;
            var account = w.Ledger.Realm(realm.Id);
            if (!(account.Pressure >= 0f && account.Pressure <= 100f) || account.Legitimacy < 0 || account.Legitimacy > 100 || account.Treasury < 0)
                throw new Exception(when + ": realm " + realm.Id + " books out of range (strain " + account.Pressure + ", legitimacy " + account.Legitimacy + ", treasury " + account.Treasury + ")");
            foreach (var city in realm.Cities)
            {
                int id = city.Id; var book = w.Ledger.City(id);
                if (!(book.Stability >= 0f && book.Stability <= 100f) || !(book.Corruption >= 0f && book.Corruption <= 1f))
                    throw new Exception(when + ": city " + id + " books out of range");
            }
        }
    }

    // The ledger on a small world: in range, deterministic, save-stable, and the
    // treasury moves by exactly what the books record.
    public static void Accounts()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-ACCOUNTS", TerrainPreset.Continents, default);
        // The skeleton's books, saved and loaded: the ported systems' own state is not in the save yet, so they stay off here.
        PortedSystems.Enabled = false;
        var a = Start(map); Consistent(a, "opening");
        var treasuryBefore = new Dictionary<int, long>();
        Run(a, 60, w =>
        {
            Consistent(w, "year " + w.Year);
            foreach (var realm in w.Realms)
            {
                if (!realm.Alive) continue;
                var account = w.Ledger.Realm(realm.Id);
                // Twelve months of books explain the year's change in the treasury (once a realm is a year old).
                if (treasuryBefore.TryGetValue(realm.Id, out long before) && w.Month - realm.FoundedMonth >= 24)
                    Check(RealmAccounts.Report(w, realm.Id).cash_balance == account.Treasury - before, "realm " + realm.Id + " treasury does not match its books in year " + w.Year);
                treasuryBefore[realm.Id] = account.Treasury;
            }
        });
        Check(a.Lives.Count == 0 && a.Lives.LastMonth == -1, "disabled social simulation touched the skeleton");
        var b = Start(map); Run(b, 60);
        Check(EmpireSave.Encode(a).SequenceEqual(EmpireSave.Encode(b)), "same seed must give the same 60 years of books");
        var bytes = EmpireSave.Encode(a); var loaded = EmpireSave.Decode(bytes, a.Map);
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes), "save round trip with books");
        Run(a, 15); Run(loaded, 15);
        Check(a.NextRecordId == loaded.NextRecordId, "flag history must not generate faction IDs after loading a bare world");
        Check(EmpireSave.Encode(a).SequenceEqual(EmpireSave.Encode(loaded)), "a loaded world keeps the same books");
        // A section written before the books existed still loads, and its world goes on with fresh books.
        var old = EmpireSave.Encode(a, 1); var fromOld = EmpireSave.Decode(old, a.Map);
        Check(old.Length < EmpireSave.Encode(a).Length && EmpireSave.Encode(fromOld, 1).SequenceEqual(old), "a version-1 section loads");
        Check(fromOld.Ledger.Realms.All(r => r.Treasury == 0 && r.Books.periods.Count == 0), "a version-1 world starts with empty books");
        Run(fromOld, 5); Consistent(fromOld, "after continuing a version-1 world");
        // The ledger only keeps books: the polity history must equal the skeleton's own.
        var plain = Start(map); var same = Start(map);
        for (int m = 0; m < 240; m++) { SkeletonRules.Month(plain); EmpireSimulation.Month(same); }
        Check(plain.Annals.Entries.Count == same.Annals.Entries.Count && plain.Cities.Count == same.Cities.Count && plain.People.Count == same.People.Count, "books must not change the course of the world yet");
        PortedSystems.Enabled = true;
        Console.WriteLine("PASS realm accounts 60+15 years (" + checks + " checks): " + Summary(a));
    }

    // The runner follows the ORBIS calendar through the frame budget.
    public static void Runner()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-RUNNER", TerrainPreset.Continents, default);
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var world = Start(map); double day = 1234.5d; var runner = new EmpireRunner(world, day);
        int worstBehind = 0, frames = 0;
        // 120 days a second at 60 frames a second, for 40 game years.
        while (world.Month < 480)
        {
            FrameClock.Advance(1f / 60f); day += 2d; frames++;
            runner.Frame(day);
            worstBehind = Math.Max(worstBehind, runner.MonthsBehind(day));
        }
        Check(worstBehind <= 1, "the runner keeps up with the calendar, fell " + worstBehind + " months behind");
        // A jump in the calendar (a loaded save, a paused host) is caught up over a few frames.
        day += 30d * 240; int catchUp = 0;
        while (runner.MonthsBehind(day) > 0 && catchUp < 2000) { FrameClock.Advance(1f / 60f); runner.Frame(day); catchUp++; }
        Check(runner.MonthsBehind(day) == 0 && world.Month == 720, "a 20-year jump is caught up, month " + world.Month);
        Consistent(world, "after the runner");
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        Console.WriteLine("PASS runner (" + checks + " checks): 40 years in " + frames + " frames, never more than " + worstBehind + " month behind; 20-year jump caught up in " + catchUp + " frames");
    }

    // Wikipedia-style Nation History Chronicle, RLE territory snapshots (Founding / Peak / Present / BeforeFall),
    // dynastic predecessor->successor splitting, Simplified/Traditional script conversion, and EmpireSave v9 round-trip.
    public static void Chronicle()
    {
        checks = 0;
        var map = FlatGenerator.Generate(256, 128, "EMPIRE-WIKI", TerrainPreset.Continents, default);
        var w = new EmpireWorld(map, 42);
        w.Activate();
        var sites = Enumerable.Range(0, map.Count).Where(w.Settleable).OrderByDescending(t => map.Fertility[t]).ToList();
        var clanA = WorldOps.NewClan(w, "姬");
        var clanB = WorldOps.NewClan(w, "姜");
        var clanC = WorldOps.NewClan(w, "萧");
        var founder = WorldOps.Birth(w, "文", Sex.Male, clanA, null, null, null, 32);
        var realmA = WorldOps.FoundRealmAt(w, "晋朝", 0x338844, sites[0], "鄠阳", founder);
        ChronicleTracker.InitializeOpening(w);

        var pOld = w.Chronicle.ActiveForRealm(realmA.Id);
        Check(pOld != null && pOld.FoundingSnapshot != null && pOld.FoundingSnapshot.HasTerritory, "founding territory snapshot recorded");
        // Expand realmA by 3 cities so Peak grows past Founding.
        int added = 0;
        foreach (int t in sites)
        {
            if (added >= 3) break;
            if (w.TileCity[t] >= 0 || w.Distance(t, sites[0]) < 12) continue;
            var c = WorldOps.FoundCity(w, t, realmA, "州城" + (added + 1));
            for (int d = 0; d < 4; d++)
            {
                int n = w.Map.Neighbor(t, d);
                if (n >= 0 && w.Claimable(n) && w.TileCity[n] < 0 &&
                    WorldOps.ClaimEntryObstacle(w, c, n) == null && WorldOps.ProvinceObstacle(w, n, c) == null)
                    WorldOps.ClaimTile(w, c, n);
            }
            added++;
        }
        w.Month = 36;
        ChronicleTracker.TickMonth(w);
        Check(pOld.PeakProvinces >= 4 && pOld.PeakSnapshot != null && pOld.PeakSnapshot.DirectProvinces >= 4, "peak territory snapshot tracks expansion");

        // Trigger dynastic transition (姬氏 -> 姜氏) and verify Predecessor -> Successor chain!
        w.Month = 60;
        var usurper = WorldOps.Birth(w, "显忠", Sex.Male, clanB, realmA.Capital, null, null, 38);
        WorldOps.SetRuler(w, realmA, usurper);
        ChronicleTracker.TickMonth(w);
        var pNew = w.Chronicle.ActiveForRealm(realmA.Id);
        Check(pNew != null && pNew.PolityId != pOld.PolityId && !pOld.Alive && pOld.SuccessorPolityId == pNew.PolityId && pNew.PredecessorPolityId == pOld.PolityId,
            "NewDynasty splits into linked Predecessor -> Successor polities");
        Check(pOld.BeforeFallSnapshot != null && pOld.BeforeFallSnapshot.HasTerritory, "fallen predecessor freezes non-empty BeforeFall snapshot");

        // Create conqueror realmB and extinguish realmA to verify PreFallBuffer prevents 0-city empty BeforeFall map!
        int farSite = sites.First(t => w.TileCity[t] < 0 && w.Distance(t, sites[0]) > 25);
        var foeKing = WorldOps.Birth(w, "炎权", Sex.Male, clanC, null, null, null, 30);
        var realmB = WorldOps.FoundRealmAt(w, "浪朝", 0xaa3333, farSite, "浪京", foeKing);
        var war = WorldOps.StartWar(w, realmB, realmA, WarKinds.Normal, "易江之战");
        w.Month = 72;
        ChronicleTracker.TickMonth(w);
        foreach (var city in realmA.Cities.ToArray()) WorldOps.TransferCity(w, city, realmB);
        Check(!realmA.Alive && !pNew.Alive && pNew.BeforeFallSnapshot != null && pNew.BeforeFallSnapshot.HasTerritory,
            "extinguished polity preserves non-empty BeforeFallSnapshot via PreFallBuffer");

        // Compile Wikipedia articles in both Simplified & Traditional Chinese!
        var artSimp = ChronicleCompiler.BuildArticle(w, pNew.PolityId, traditional: false);
        var artTrad = ChronicleCompiler.BuildArticle(w, pNew.PolityId, traditional: true);
        Check(artSimp != null && artSimp.Sections.Count == 13 && artSimp.Milestones.Count >= 1 && artSimp.Predecessor != null,
            "compiled fallen Wikipedia article has 13 chapters, predecessor link, and milestones");
        Check(artTrad.Title.Contains("晉") && artTrad.Sections[3].Title == "疆域與行政區劃" && artTrad.Sections[0].Title == "歷史",
            "Traditional Chinese conversion accurately converts historical & UI terminology");
        Check(artSimp.Sections[0].Eras.Any(e => e.HasMonarch && e.Lines.Any(l => l.YearLabel.Contains("时期 - 第 "))),
            "monarch-ruled polity records History in '君主时期 - 第 X 年' format");
        Check(artTrad.Sections[0].Eras.Any(e => e.HasMonarch && e.Lines.Any(l => l.YearLabel.Contains("時期 - 第 "))),
            "Traditional Chinese History uses '君主時期 - 第 X 年' format");
        // Verify monarchless polity records History strictly by pure Year ("第 X 年") without monarch prefix
        var pLive = w.Chronicle.Get(w.Chronicle.PolityIdOfRealm(realmB.Id));
        var savedRulers = pLive.Rulers.ToList();
        pLive.Rulers.Clear();
        var artNoMonarch = ChronicleCompiler.BuildArticle(w, pLive.PolityId, traditional: false);
        Check(artNoMonarch.Sections[0].Eras.Count > 0 && artNoMonarch.Sections[0].Eras.All(e => !e.HasMonarch && e.Lines.All(l => l.YearLabel.StartsWith("第 ") && !l.YearLabel.Contains("时期"))),
            "monarchless polity records History strictly by pure Year ('第 X 年')");
        pLive.Rulers.AddRange(savedRulers);

        var artLive = ChronicleCompiler.BuildArticle(w, w.Chronicle.PolityIdOfRealm(realmB.Id), traditional: false);
        Check(artLive != null && artLive.Alive && artLive.Milestones.Any(m => m.Key == "present"),
            "living polity exposes live Present territory milestone");

        // Verify EmpireSave v9 deterministic round-trip & legacy v7 backfill!
        var bytesV9 = EmpireSave.Encode(w);
        Check(BitConverter.ToInt32(bytesV9, 4) == 9, "chronicle world encodes as EmpireSave v9");
        var loadedV9 = EmpireSave.Decode(bytesV9, map.Clone());
        Check(EmpireSave.Encode(loadedV9).SequenceEqual(bytesV9), "EmpireSave v9 chronicle round-trip is byte-identical");
        Check(loadedV9.Chronicle.Polities.Count == w.Chronicle.Polities.Count &&
              loadedV9.Chronicle.Get(pNew.PolityId).BeforeFallSnapshot.DirectTiles == pNew.BeforeFallSnapshot.DirectTiles,
            "decoded v9 preserves polities and RLE territory snapshots");

        var bytesV7 = EmpireSave.Encode(w, 7);
        var loadedV7 = EmpireSave.Decode(bytesV7, map.Clone());
        ChronicleTracker.EnsureInitialized(loadedV7);
        Check(loadedV7.Chronicle.Polities.Count >= 2, "legacy v7 save backfills chronicle cleanly");
        EmpireWorld.Current = null;
        Console.WriteLine($"PASS chronicle wiki ({checks} checks): {w.Chronicle.Polities.Count} polities, v9={bytesV9.Length} bytes, Simp='{artSimp.Title}' / Trad='{artTrad.Title}'");
    }

    // AW3 Phase 0 foundation: per-world AW3State + EmpireSave v10, Huaxia default & opt-in feature gate,
    // cycle-safe hierarchical vassal index, and date-line-safe adaptive territory label geometry.
    public static void AW3Phase0()
    {
        checks = 0;
        // 1. Hierarchical vassal index: root folding, drill-down focus, and cycle safety
        var raw = new Dictionary<long, long>
        {
            [1] = -1, // Suzerain Empire
            [2] = 1,  // Direct vassal A
            [3] = 2,  // Sub-vassal of A
            [4] = 1,  // Direct vassal B
            [5] = -1, // Independent realm
            [6] = 7,  // Corrupt cycle 6 <-> 7 must never infinite-loop
            [7] = 6
        };
        var rootIdx = AW3VassalHierarchyIndex.Build(raw, -1L);
        Check(rootIdx.IsRoot && rootIdx.ResolveRepresentative(1) == 1 && rootIdx.ResolveRepresentative(2) == 1 && rootIdx.ResolveRepresentative(3) == 1,
            "root vassal mode folds multi-tier vassals into top suzerain");
        Check(rootIdx.ResolveRepresentative(5) == 5 && rootIdx.ResolveRepresentative(6) == 6 && rootIdx.ResolveRepresentative(7) == 7,
            "independent realms and corrupt cycles resolve safely without hanging");
        Check(rootIdx.CanDrill(1) && rootIdx.GetDirectChildren(1).Count == 2 && !rootIdx.CanDrill(5),
            "CanDrill reports true only for suzerains with direct vassals");
        var focusIdx = AW3VassalHierarchyIndex.Build(raw, 1L);
        Check(!focusIdx.IsRoot && focusIdx.ResolveRepresentative(1) == 1 && focusIdx.ResolveRepresentative(2) == 2 &&
              focusIdx.ResolveRepresentative(3) == 2 && focusIdx.ResolveRepresentative(4) == 4 && focusIdx.ResolveRepresentative(5) == -1L,
            "drill-down focus separates direct vassals while excluding unrelated realms");

        // 2. AW3 territory label geometry: PCA angle, envelope sizing, 2-char gap spacing, and spherical date-line unwrap
        var wideRect = new List<AW3TileCoord>();
        for (int y = 20; y < 30; y++)
            for (int x = 10; x < 42; x++)
                wideRect.Add(new AW3TileCoord(x, y));
        var rectPlace = AW3TerritoryLabelGeometry.CalculateLabelPlacement(wideRect, "晋朝", 256);
        Check(rectPlace.Area == 320 && Math.Abs(rectPlace.Centroid.X - 25.5f) < 3f && Math.Abs(rectPlace.Centroid.Y - 24.5f) < 2f,
            "rectangular territory places centroid cleanly inside heartland");
        // Mod placement: the largest box of the name's aspect that fits; a 32x10 land takes a level name about 9 tiles high.
        Check(Math.Abs(rectPlace.Angle) < 5f && rectPlace.Size >= 6f && rectPlace.Size <= 10f && rectPlace.Width <= 32f,
            "horizontal territory yields a level name that fills but stays inside the land (size=" + rectPlace.Size.ToString("0.0") + ")");
        Check(Math.Abs(rectPlace.Curvature) < 0.01f, "a straight territory keeps a straight name");

        var diagBand = new List<AW3TileCoord>();
        for (int i = 0; i < 24; i++)
            for (int wOff = -2; wOff <= 2; wOff++)
                diagBand.Add(new AW3TileCoord(40 + i, 40 + i + wOff));
        var diagPlace = AW3TerritoryLabelGeometry.CalculateLabelPlacement(diagBand, "大周帝国", 256);
        Check(diagPlace.Angle >= 30f && diagPlace.Angle <= 60f,
            "diagonal territory runs its name along the band (angle=" + diagPlace.Angle.ToString("0.0") + ")");

        // Date-line crossing empire (x = 250..255 and x = 0..7 on width 256)
        var dateline = new List<AW3TileCoord>();
        for (int y = 50; y < 60; y++)
        {
            for (int x = 250; x < 256; x++) dateline.Add(new AW3TileCoord(x, y));
            for (int x = 0; x < 8; x++) dateline.Add(new AW3TileCoord(x, y));
        }
        var dlPlace = AW3TerritoryLabelGeometry.CalculateLabelPlacement(dateline, "东瀛", 256);
        Check(dlPlace.Area == 140 && (dlPlace.Centroid.X >= 250f || dlPlace.Centroid.X <= 8f),
            "date-line crossing territory stays one connected component with centroid near seam (x=" + dlPlace.Centroid.X.ToString("0.0") + ")");

        // 3. AW3FeatureGate, AW3ChronicleBridge, AW3TerritoryLabelBuilder, and EmpireSave v10 deterministic round-trip
        var map = FlatGenerator.Generate(256, 128, "AW3-PHASE0", TerrainPreset.Continents, default);
        var w = new EmpireWorld(map, 108); w.Activate();
        var sites = Enumerable.Range(0, map.Count).Where(w.Settleable).OrderByDescending(t => map.Fertility[t]).ToList();
        var clan = WorldOps.NewClan(w, "姬");
        var king = WorldOps.Birth(w, "发", Sex.Male, clan, null, null, null, 32);
        var realm = WorldOps.FoundRealmAt(w, "周朝", 0x3A8A4E, sites[0], "镐京", king);
        for (int d = 0; d < 4; d++)
        {
            int n = map.Neighbor(sites[0], d);
            if (n >= 0 && w.Claimable(n) && w.TileCity[n] < 0) WorldOps.ClaimTile(w, realm.Capital, n);
        }

        // Feature gate: Huaxia enabled by default, others opt-in via override / CultureRule
        Check(AW3FeatureGate.IsEnabledForCulture(w, "Huaxia") && AW3FeatureGate.IsEnabledForCulture(w, "华夏"),
            "AW3 features default enabled for Huaxia culture line");
        Check(!AW3FeatureGate.IsEnabledForCulture(w, "UnknownNonHuaxia"),
            "AW3 features default off for non-Huaxia cultures without opt-in");
        w.AW3.CultureFeatureOverrides["UnknownNonHuaxia"] = true;
        Check(AW3FeatureGate.IsEnabledForCulture(w, "UnknownNonHuaxia"),
            "per-world culture override enables AW3 features cleanly");

        // Chronicle bridge + EmpireSave v10 round-trip
        AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Culture, "稷下学宫开坛论道，百家蜂起。");
        Check(w.AW3.HasData && w.Chronicle.ActiveForRealm(realm.Id).Events.Any(e => e.Text.Contains("稷下学宫")),
            "AW3ChronicleBridge writes fusion events into NationChronicle (万国史馆)");
        var plan = AW3TerritoryLabelBuilder.Build(w, AW3PoliticalMapMode.VassalHierarchical, -1L, realm);
        Check(plan.CountryLabels.Count == 1 && plan.CityLabels.Count == 1 && plan.CountryLabels[0].DisplayName == "周朝",
            "AW3TerritoryLabelBuilder builds country and city placements cleanly");

        var bytesV10 = EmpireSave.Encode(w);
        Check(BitConverter.ToInt32(bytesV10, 4) == 10, "world with AW3 fusion state encodes as EmpireSave v10");
        var loadedV10 = EmpireSave.Decode(bytesV10, map.Clone());
        Check(EmpireSave.Encode(loadedV10).SequenceEqual(bytesV10), "EmpireSave v10 AW3 round-trip is byte-identical");
        Check(loadedV10.AW3.CultureFeatureOverrides.TryGetValue("UnknownNonHuaxia", out bool ov) && ov &&
              loadedV10.AW3.BridgedEventCounts.Count == 1,
            "decoded EmpireSave v10 preserves AW3State overrides and bridged event counts");
        EmpireWorld.Current = null;
        Console.WriteLine($"PASS aw3 phase0 ({checks} checks): v10={bytesV10.Length} bytes, datelineX={dlPlace.Centroid.X:F1}, diagAngle={diagPlace.Angle:F1}");
    }

    // AW3 Phase 1A: 14 Hundred Schools, 84 historical masters, master lineage succession with
    // preserved deceased nodes, academies, elite/commoner enrollment, travelling guest ministers,
    // inter-school debates, NationChronicle Section 10 (Simp & Trad), 2-run determinism, and Save v10.
    public static void AW3Phase1ASchools()
    {
        checks = 0;
        // 1. Catalog integrity
        Check(AW3SchoolCatalog.HuaxiaSchools.Count == 14, "AW3SchoolCatalog registers all 14 Huaxia Hundred Schools");
        Check(AW3SchoolCatalog.Schools.Count == 37, "AW3SchoolCatalog registers all 37 multi-civilization schools across 7 circles");
        Check(AW3SchoolCatalog.Masters.Count == 176, "AW3SchoolCatalog registers all 176 canonical historical masters");
        foreach (var s in AW3SchoolCatalog.HuaxiaSchools)
            Check(AW3SchoolCatalog.GetMastersForSchool(s.Id).Count == 6, $"Huaxia school '{s.Id}' has 6 canonical masters");

        var baseMap = FlatGenerator.Generate(128, 64, "AW3-PHASE1A", TerrainPreset.Continents, default);

        // 2. Non-Huaxia isolation: zero AW3 state mutation when no realm is enabled
        {
            var nonHx = new EmpireWorld(baseMap.Clone(), 9100);
            nonHx.Activate();
            var sites = Enumerable.Range(0, baseMap.Count).Where(nonHx.Settleable).Take(20).ToList();
            var c = WorldOps.NewClan(nonHx, "亚历山大");
            var k = WorldOps.Birth(nonHx, "一世", Sex.Male, c, null, null, null, 30);
            var r = WorldOps.FoundRealmAt(nonHx, "海西国", 0x336699, sites[0], "海西城", k);
            var cult = nonHx.Cultures.NewCulture(k);
            cult.Name = "WesternTest"; cult.Family = "WesternTest";
            r.SetCulture(cult);
            for (int y = 0; y < 5; y++)
            {
                nonHx.Month += 12;
                AW3Systems.Month(nonHx);
                AW3Systems.Year(nonHx);
            }
            Check(!nonHx.AW3.HasData, "non-Huaxia world leaves AW3State empty (HasData == false)");
            // Opt-in override enables AW3 schools on non-Huaxia cleanly
            nonHx.AW3.CultureFeatureOverrides["WesternTest:schools"] = true;
            nonHx.Month += 12;
            AW3Systems.Year(nonHx);
            Check(nonHx.AW3.Schools.Schools.Count >= 1, "per-world culture feature opt-in activates AW3 schools cleanly");
        }

        // Helper to build an identical Spring & Autumn 4-realm Huaxia world for simulation + determinism checks
        EmpireWorld BuildSpringAutumnWorld(ulong seed)
        {
            var w = new EmpireWorld(baseMap.Clone(), seed);
            w.Activate();
            var sites = Enumerable.Range(0, baseMap.Count).Where(w.Settleable)
                .OrderByDescending(t => baseMap.Fertility[t]).ToList();
            var chosenSites = new List<int>();
            foreach (int s in sites)
            {
                if (chosenSites.All(p => w.Distance(p, s) > 10f)) chosenSites.Add(s);
                if (chosenSites.Count >= 4) break;
            }
            var hxCulture = w.Cultures.NewCulture(null);
            hxCulture.Name = "华夏"; hxCulture.Family = "Huaxia";
            var names = new[] { ("鲁国", "曲阜", "姬", 0x3A8A4Eu), ("齐国", "临淄", "姜", 0x2F6F9Fu), ("秦国", "咸阳", "嬴", 0x7A4C3Au), ("楚国", "郢都", "芈", 0xB44335u) };
            for (int i = 0; i < 4; i++)
            {
                var clan = WorldOps.NewClan(w, names[i].Item3);
                var ruler = WorldOps.Birth(w, "公" + (i + 1), Sex.Male, clan, null, null, null, 28 + i);
                ruler.Intelligence = 14; ruler.Diplomacy = 14;
                var realm = WorldOps.FoundRealmAt(w, names[i].Item1, names[i].Item4, chosenSites[i], names[i].Item2, ruler);
                realm.SetCulture(hxCulture);
                realm.Capital.Population = 1800 + i * 250;
                // Add a couple of noble clan adults per realm for elite enrollment
                for (int n = 0; n < 3; n++)
                {
                    var noble = WorldOps.Birth(w, "子" + (n + 1), Sex.Male, clan, realm.Capital, null, null, 20 + n * 2);
                    noble.Intelligence = 13 + n; noble.Diplomacy = 12 + n;
                }
            }
            ChronicleTracker.EnsureInitialized(w);
            return w;
        }

        // 3. Full 12-year simulation across 4 Huaxia polities
        var w1 = BuildSpringAutumnWorld(424242UL);
        for (int m = 1; m <= 12 * 12; m++)
        {
            w1.Month = m;
            AW3Systems.Month(w1);
            if (m % 12 == 0) AW3Systems.Year(w1);
        }

        var st = w1.AW3.Schools;
        Check(st.Schools.Count >= 8, $"12y Huaxia simulation founds >= 8 Hundred Schools (got {st.Schools.Count})");
        Check(st.Schools.ContainsKey(AW3SchoolId.Ru), "Confucianism (儒家) descended in Wave 1");
        Check(st.Schools[AW3SchoolId.Ru].OriginRealmName == "鲁国",
            $"Confucius (孔丘) preferred-state home matched 鲁国 (got {st.Schools[AW3SchoolId.Ru].OriginRealmName})");
        Check(st.Academies.Count >= 6, $"academies established across Huaxia cities (got {st.Academies.Count})");
        Check(st.Academies.All(a => a.StudentTally > 0), "academies track numerical StudentTally without actor explosion");
        Check(st.Memberships.Count >= 16, $"masters + elite/commoner scholars enrolled (got {st.Memberships.Count})");
        Check(st.GuestMinisters.Count >= 2, $"cross-state travelling guest ministers (游学客卿) appointed (got {st.GuestMinisters.Count})");
        Check(st.GuestMinisters.Any(g => g.OriginRealmId != g.HostRealmId), "guest ministers serve in foreign host courts");
        Check(st.Debates.Count >= 3, $"inter-school debates (学派大辩论) resolved (got {st.Debates.Count})");
        Check(st.RealmSnapshots.Count == 4, "all 4 living Huaxia realms have dominant-school AI policy snapshots");
        var luSnap = AW3SchoolAdapter.GetRealmSnapshot(w1, 0);
        Check(luSnap != null && !string.IsNullOrEmpty(luSnap.DominantSchoolId) &&
              Math.Abs(luSnap.SchoolShares.Values.Sum() - 1f) < 0.02f,
            "realm snapshot school shares are normalized to 1.0");

        // 4. Master death & lineage succession with preserved deceased master node!
        var ru = st.Schools[AW3SchoolId.Ru];
        int founderId = ru.CurrentMasterPersonId;
        var founderPerson = w1.People[founderId];
        Check(founderPerson.Alive && ru.MasterLineage.Count >= 1, "Ru founder is alive before death test");
        // Guarantee Ru has a living disciple to inherit cleanly
        var ruDiscipleClan = WorldOps.NewClan(w1, "颜");
        var ruDisciple = WorldOps.Birth(w1, "回", Sex.Male, ruDiscipleClan, w1.Realms[0].Capital, null, null, 26);
        ruDisciple.Intelligence = 19; ruDisciple.Diplomacy = 16;
        st.Memberships[ruDisciple.Id] = new AW3ScholarMembership
        {
            PersonId = ruDisciple.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = founderId,
            Standing = AW3SchoolStanding.Teacher, Source = AW3MembershipSource.DirectDiscipleship,
            Generation = 2, JoinedMonth = w1.Month - 24, Reputation = 78f,
            HomeRealmId = 0, ResidenceCityId = w1.Realms[0].Capital.Id, Active = true
        };
        WorldOps.Death(w1, founderPerson);
        w1.Month++;
        AW3Systems.Month(w1);
        var deceasedNode = ru.MasterLineage.FirstOrDefault(n => n.PersonId == founderId);
        var successorNode = ru.MasterLineage.FirstOrDefault(n => n.IsCurrentMaster);
        Check(deceasedNode != null && !deceasedNode.Alive && !deceasedNode.IsCurrentMaster && deceasedNode.EndedMonth >= 0,
            "deceased school master is preserved in MasterLineage with Alive=false & EndedMonth");
        Check(successorNode != null && successorNode.Alive && successorNode.PersonId == ruDisciple.Id &&
              successorNode.MentorPersonId == founderId && successorNode.Generation >= 2,
            "best living direct disciple inherits as sitting school master with mentor link");
        Check(w1.Chronicle.ActiveForRealm(0).Events.Any(e => e.Text.Contains("掌门传灯")),
            "master succession event bridged cleanly into NationChronicle");

        // 5. Guest minister term completion & Nation Wiki Section 10 (Simplified & Traditional)
        var activeGuest = st.GuestMinisters.FirstOrDefault(g => g.Active);
        Check(activeGuest != null, "at least one guest minister is actively serving");
        int origEnd = activeGuest.TermEndMonth;
        w1.Month = origEnd + 1;
        AW3Systems.Month(w1);
        Check(!activeGuest.Active || activeGuest.Renewals > 0,
            "guest minister reaching TermEndMonth cleanly renews or retires");

        int luPid = w1.Chronicle.PolityIdOfRealm(0);
        var artSimp = ChronicleCompiler.BuildArticle(w1, luPid, traditional: false);
        var artTrad = ChronicleCompiler.BuildArticle(w1, luPid, traditional: true);
        var sec10S = artSimp.Sections.FirstOrDefault(s => s.Id == "culture");
        var sec10T = artTrad.Sections.FirstOrDefault(s => s.Id == "culture");
        Check(sec10S != null && sec10S.TableRows.Any(r => r.Key == "主导学派") && sec10S.TableRows.Any(r => r.Key == "书院与学舍"),
            "NationWiki Section 10 compiles AW3 Hundred Schools rows in Simplified Chinese");
        Check(sec10T != null && sec10T.TableRows.Any(r => r.Key == "主導學派") && sec10T.TableRows.Any(r => r.Key == "書院與學舍"),
            "NationWiki Section 10 compiles AW3 Hundred Schools rows in Traditional Chinese");

        // 6. Save v10 round-trip & 2-run byte-identical determinism!
        var bytesV10 = EmpireSave.Encode(w1);
        Check(BitConverter.ToInt32(bytesV10, 4) == 10, "AW3 Phase 1A world encodes as EmpireSave v10");
        var loaded = EmpireSave.Decode(bytesV10, baseMap.Clone());
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytesV10), "EmpireSave v10 Phase 1A round-trip is byte-identical");
        Check(loaded.AW3.Schools.Schools[AW3SchoolId.Ru].MasterLineage.Any(n => !n.Alive && n.PersonId == founderId),
            "decoded Save v10 preserves deceased master lineage nodes");

        byte[] RunDeterminismPass()
        {
            var dw = BuildSpringAutumnWorld(777888UL);
            dw.Activate();
            for (int m = 1; m <= 10 * 12; m++)
            {
                dw.Month = m;
                AW3Systems.Month(dw);
                if (m % 12 == 0) AW3Systems.Year(dw);
            }
            return EmpireSave.Encode(dw);
        }
        var bA = RunDeterminismPass();
        var bB = RunDeterminismPass();
        Check(bA.SequenceEqual(bB), "2-run AW3 Phase 1A simulation produces byte-identical EmpireSave v10 output");

        EmpireWorld.Current = null;
        Console.WriteLine($"PASS aw3 phase1a schools ({checks} checks): schools={st.Schools.Count}, academies={st.Academies.Count}, guests={st.GuestMinisters.Count}, debates={st.Debates.Count}, v10={bytesV10.Length} bytes");
    }

    // AW3 Phase 1B: Nine-Rank official careers & permanent biography, Three-Stage Civil Exams
    // (乡试/会试/殿试 + 状元/榜眼/探花), Civil Prefecture (民州) vs Military Commandery (军府)
    // local bureaus, Imperial/Royal Harem (固定位份 + 嫡出/庶出), Wiki Section 5 (Simp & Trad),
    // Save v10 round-trip, and 2-run byte-identical determinism.
    public static void AW3Phase1BCourt()
    {
        checks = 0;
        // 1. Pure rules sanity
        Check(AW3CourtCatalog.CivilNamedRanks.Length == 18 && AW3CourtCatalog.MilitaryMeritTurns.Length == 12,
            "AW3CourtCatalog defines 18 civil scattered ranks & 12 military merit turns");
        Check(AW3CourtRules.ConsortCapacity(AW3RealmCourtTier.Empire) == 9 &&
              AW3CourtRules.ConsortCapacity(AW3RealmCourtTier.Kingdom) == 4 &&
              AW3CourtRules.ConsortCapacity(AW3RealmCourtTier.Lower) == 2,
            "Harem consort capacities match AW3 RulerHouseholdRules (Empire=9, Kingdom=4, Lower=2)");
        Check(AW3CourtRules.ConsortScore(92, 0, false) > AW3CourtRules.ConsortScore(61, 0, true),
            "Harem consort scoring prioritizes attributes over noble status (AW3 parity)");
        Check(!AW3CourtRules.IsHaremCandidateEligible(AW3HaremCandidateClass.Commoner, AW3HaremKind.PrincipalWife) &&
              AW3CourtRules.IsHaremCandidateEligible(AW3HaremCandidateClass.Commoner, AW3HaremKind.Consort),
            "Commoner eligible for Consort but not PrincipalWife by default");

        var baseMap = FlatGenerator.Generate(128, 64, "AW3-PHASE1B", TerrainPreset.Continents, default);

        // A city of mostly minors can have just one eligible candidate for the tribute exam.
        {
            var w = new EmpireWorld(baseMap.Clone(), 9181);
            w.Activate();
            var clan = WorldOps.NewClan(w, "梁");
            var king = WorldOps.Birth(w, "成", Sex.Male, clan, null, null, null, 35);
            int site = Enumerable.Range(0, baseMap.Count).First(w.Settleable);
            var realm = WorldOps.FoundRealmAt(w, "梁", 0x337755, site, "梁城", king);
            var culture = w.Cultures.NewCulture(king);
            culture.Family = "Huaxia";
            realm.SetCulture(culture);
            var adult = WorldOps.Birth(w, "安", Sex.Female, clan, realm.Capital, null, null, 25);
            for (int i = 0; i < 48; i++)
                WorldOps.Birth(w, "童" + i, Sex.Male, clan, realm.Capital, null, null, 5);
            AW3CourtAdapter.Year(w);
            var exam = w.AW3.Court.ExamSessions.Single();
            Check(exam.ApplicantCount == 1 && exam.FinalPassed == 1 && exam.TopLaureates[0].PersonId == adult.Id,
                "a tribute exam with one eligible adult admits only its actual finalist");
        }

        // 2. Non-Huaxia isolation & per-world opt-in
        {
            var nonHx = new EmpireWorld(baseMap.Clone(), 9200);
            nonHx.Activate();
            var sites = Enumerable.Range(0, baseMap.Count).Where(nonHx.Settleable).Take(10).ToList();
            var c = WorldOps.NewClan(nonHx, "凯撒");
            var k = WorldOps.Birth(nonHx, "一世", Sex.Male, c, null, null, null, 28);
            var r = WorldOps.FoundRealmAt(nonHx, "西海国", 0x445588, sites[0], "西海城", k);
            var cult = nonHx.Cultures.NewCulture(k); cult.Name = "WestCourt"; cult.Family = "WestCourt";
            r.SetCulture(cult);
            for (int y = 0; y < 4; y++) { nonHx.Month += 12; AW3Systems.Month(nonHx); AW3Systems.Year(nonHx); }
            Check(!nonHx.AW3.HasData, "non-Huaxia world leaves AW3 Court state empty (HasData == false)");
            nonHx.AW3.CultureFeatureOverrides["WestCourt:court"] = true;
            nonHx.Month += 12; AW3Systems.Year(nonHx);
            Check(nonHx.AW3.Court.HasData && nonHx.AW3.Court.Bureaus.Count >= 1,
                "per-world aw3_court opt-in activates official court & bureau cleanly");
        }

        EmpireWorld BuildCourtWorld(ulong seed)
        {
            var w = new EmpireWorld(baseMap.Clone(), seed);
            w.Activate();
            var hx = w.Cultures.NewCulture(null); hx.Name = "华夏"; hx.Family = "Huaxia";
            var sites = Enumerable.Range(0, baseMap.Count).Where(w.Settleable)
                .OrderByDescending(t => baseMap.Fertility[t]).ToList();

            // Build Empire-scale 秦国 (5 cities, some bordering rival 齐国 so both 民州 & 军府 appear!)
            var qinClan = WorldOps.NewClan(w, "嬴");
            var qinKing = WorldOps.Birth(w, "政", Sex.Male, qinClan, null, null, null, 26);
            qinKing.SetCulture(hx); qinKing.Intelligence = 17; qinKing.Diplomacy = 15; qinKing.Stewardship = 16;
            var qin = WorldOps.FoundRealmAt(w, "大秦", 0x7A4C3Au, sites[0], "咸阳", qinKing);
            qin.SetCulture(hx); qin.Capital.SetCulture(hx); qin.Capital.Population = 3200;

            var qinCityNames = new[] { "洛阳", "函谷", "巴蜀", "南郡" };
            var usedSeats = new List<int> { sites[0] };
            int placed = 0;
            foreach (int t in sites)
            {
                if (placed >= qinCityNames.Length) break;
                if (w.TileCity[t] >= 0) continue;
                float dCap = w.Distance(sites[0], t);
                if (dCap < 3f || dCap > 14f) continue;
                if (usedSeats.Any(u => w.Distance(u, t) < 3f)) continue;
                var extra = WorldOps.FoundCity(w, t, qin, qinCityNames[placed++]);
                extra.SetCulture(hx); extra.Population = 1600;
                usedSeats.Add(t);
            }

            // Place neighboring rival 齐国 directly adjacent to one of Qin's outer cities so NeighbourRealms > 0!
            int rivalSeat = -1;
            foreach (var c in qin.Cities.Skip(1))
            {
                for (int d = 0; d < 4 && rivalSeat < 0; d++)
                {
                    int nb = baseMap.Neighbor(c.Tile, d);
                    if (nb >= 0 && w.Settleable(nb) && w.TileCity[nb] < 0) rivalSeat = nb;
                }
                if (rivalSeat >= 0) break;
            }
            if (rivalSeat < 0) rivalSeat = sites.First(t => w.TileCity[t] < 0);
            var qiClan = WorldOps.NewClan(w, "姜");
            var qiKing = WorldOps.Birth(w, "小白", Sex.Male, qiClan, null, null, null, 29);
            qiKing.SetCulture(hx);
            var qi = WorldOps.FoundRealmAt(w, "齐国", 0x2F6F9Fu, rivalSeat, "临淄", qiKing);
            qi.SetCulture(hx); qi.Capital.SetCulture(hx); qi.Capital.Population = 2400;

            // Seed adult nobles & court ladies in Qin
            var gentrySurnames = new[] { "李", "王", "蒙", "白", "赵", "冯" };
            for (int i = 0; i < 12; i++)
            {
                var gc = WorldOps.NewClan(w, gentrySurnames[i % gentrySurnames.Length]);
                var city = qin.Cities[i % qin.Cities.Count];
                var person = WorldOps.Birth(w, "贤" + (i + 1), i < 9 ? Sex.Male : Sex.Female, gc, city, null, null, 22 + (i % 8));
                person.SetCulture(hx);
                person.Intelligence = 13 + (i % 6);
                person.Stewardship = 13 + ((i + 2) % 6);
                person.Warfare = 12 + ((i + 3) % 7);
                person.Diplomacy = 13 + ((i + 1) % 6);
            }
            ChronicleTracker.EnsureInitialized(w);
            return w;
        }

        // 3. Run 12 simulated years (Schools Phase 1A + Court Phase 1B together!)
        var w1 = BuildCourtWorld(515151UL);
        for (int m = 1; m <= 12 * 12; m++)
        {
            w1.Month = m;
            AW3Systems.Month(w1);
            if (m % 12 == 0) AW3Systems.Year(w1);
        }

        var ct = w1.AW3.Court;
        var qinSnap = AW3CourtAdapter.GetRealmSnapshot(w1, 0);
        var qinOfficials = AW3CourtAdapter.GetRealmOfficials(w1, 0, activeOnly: true);
        var qinBureaus = AW3CourtAdapter.GetRealmBureaus(w1, 0);
        var qinExams = AW3CourtAdapter.GetExamSessions(w1, 0);
        var qinHarem = AW3CourtAdapter.GetHaremSeats(w1, 0, activeOnly: true);

        Check(qinSnap != null && qinSnap.Tier == AW3RealmCourtTier.Empire && qinSnap.ExamMode == AW3ExamMode.Imperial,
            $"5-city 大秦 resolves to Empire tier & Imperial 3-stage exam mode");
        Check(qinSnap.CentralFilled >= 5, $"Central court seats staffed ({qinSnap.CentralFilled}/{qinSnap.CentralSlots})");
        Check(qinOfficials.Count >= 8 && qinOfficials.All(o => o.Rank >= 1 && o.Rank <= 18),
            $"Officials hold valid Nine-Rank career ranks 1..18 (count={qinOfficials.Count})");
        Check(qinExams.Count >= 3, $"Three-stage Imperial Civil Exams ran across 12y (sessions={qinExams.Count})");
        Check(qinExams.Any(e => e.TopLaureates.Count >= 3 && e.TopLaureates[0].HonorTitle == "状元" &&
                                e.TopLaureates[1].HonorTitle == "榜眼" && e.TopLaureates[2].HonorTitle == "探花"),
            "Imperial exam awards 状元 / 榜眼 / 探花 honors");
        Check(qinBureaus.Any(b => b.Kind == AW3BureauKind.CivilPrefecture) &&
              qinBureaus.Any(b => b.Kind == AW3BureauKind.MilitaryCommandery),
            $"Local bureaus distinguish Civil Prefecture (民州={qinSnap.CivilPrefectures}) & Military Commandery (军府={qinSnap.MilitaryCommanderies})");
        Check(qinBureaus.All(b => b.Slots.Count == 3 && b.Efficiency >= 50f),
            $"All local bureaus have 3 slots & healthy efficiency (avg={qinSnap.AvgBureauEfficiency:F1}%)");
        Check(qinHarem.Any(h => h.Kind == AW3HaremKind.PrincipalWife && h.Title == "皇后") &&
              qinHarem.Count(h => h.Kind == AW3HaremKind.Consort) >= 3,
            $"Imperial harem maintains Principal Wife (皇后) + fixed consorts (count={qinHarem.Count(h => h.Kind == AW3HaremKind.Consort)})");

        // 3b. Visual Political Structure Trees (Central Court, Local Bureaus, Harem, Vassal Hierarchy) — multi-tier & strict zero-overlap!
        bool OrgTreeNoOverlap(AW3OrgTreeModel tm)
        {
            for (int i = 0; i < tm.Nodes.Count; i++)
            {
                var a = tm.Nodes[i];
                for (int j = i + 1; j < tm.Nodes.Count; j++)
                {
                    var b = tm.Nodes[j];
                    if (a.X < b.X + b.Width - 0.5f && a.X + a.Width > b.X + 0.5f &&
                        a.Y < b.Y + b.Height - 0.5f && a.Y + a.Height > b.Y + 0.5f)
                        return false;
                }
            }
            return true;
        }
        var tCourt = AW3OrgTreeLayout.BuildCentralCourtTree(w1, w1.Realms[0]);
        var tBureau = AW3OrgTreeLayout.BuildLocalBureausTree(w1, w1.Realms[0], 0, qinBureaus[0].CityId);
        var tHarem = AW3OrgTreeLayout.BuildHaremTree(w1, w1.Realms[0]);
        var tVassal = AW3OrgTreeLayout.BuildVassalHierarchyTree(w1, w1.Realms[0]);
        Check(tCourt.MaxDepth >= 2 && tCourt.Nodes.Count >= 7 && tCourt.Edges.Count == tCourt.Nodes.Count - 1 && OrgTreeNoOverlap(tCourt),
            $"CentralCourt org tree renders 3 tiers ({tCourt.Nodes.Count} nodes) with zero overlap");
        Check(tBureau.MaxDepth >= 2 && tBureau.Nodes.Count >= 6 && tBureau.Edges.Count == tBureau.Nodes.Count - 1 && OrgTreeNoOverlap(tBureau),
            $"LocalBureaus org tree renders 3 tiers (Central -> Bureaus -> 3 Slots, {tBureau.Nodes.Count} nodes) with zero overlap");
        Check(tHarem.MaxDepth >= 1 && tHarem.Nodes.Count >= 4 && tHarem.Edges.Count == tHarem.Nodes.Count - 1 && OrgTreeNoOverlap(tHarem),
            $"ImperialHarem org tree renders Ruler -> Empress/Consorts -> Offspring ({tHarem.Nodes.Count} nodes) with zero overlap");
        Check(tVassal.MaxDepth >= 1 && tVassal.Nodes.Count >= 2 && tVassal.Edges.Count == tVassal.Nodes.Count - 1 && OrgTreeNoOverlap(tVassal),
            $"VassalHierarchy org tree renders polity/provincial tree ({tVassal.Nodes.Count} nodes) with zero overlap");

        // 4. Deceased official permanent career history preservation!
        var topOfficial = qinOfficials.First(o => !string.IsNullOrEmpty(o.CurrentOfficeId) && o.History.Count > 0);
        int deadOffId = topOfficial.PersonId;
        WorldOps.Death(w1, w1.People[deadOffId]);
        w1.Month++;
        AW3Systems.Month(w1);
        var archivedCareer = ct.Careers[deadOffId];
        Check(!archivedCareer.Active && archivedCareer.History.Count > 0 &&
              archivedCareer.History.Last().EndReason == "卒于任所",
            "deceased official career is archived with EndReason='卒于任所' while preserving permanent History");

        // 5. Nation Wiki Section 5 (政治体制) in Simplified & Traditional Chinese!
        int qinPid = w1.Chronicle.PolityIdOfRealm(0);
        var artS = ChronicleCompiler.BuildArticle(w1, qinPid, traditional: false);
        var artT = ChronicleCompiler.BuildArticle(w1, qinPid, traditional: true);
        var sec5S = artS.Sections.FirstOrDefault(s => s.Id == "polity");
        var sec5T = artT.Sections.FirstOrDefault(s => s.Id == "polity");
        Check(sec5S != null && sec5S.TableRows.Any(r => r.Key == "科举取士") && sec5S.TableRows.Any(r => r.Key == "后宫位份"),
            "NationWiki Section 5 compiles AW3 Court/Exam/Bureau/Harem rows in Simplified Chinese");
        Check(sec5T != null && sec5T.TableRows.Any(r => r.Key == "科舉取士") && sec5T.TableRows.Any(r => r.Key == "後宮位份"),
            "NationWiki Section 5 compiles AW3 Court/Exam/Bureau/Harem rows in Traditional Chinese");

        // 6. Save v10 round-trip & 2-run byte-identical determinism!
        var bytesV10 = EmpireSave.Encode(w1);
        Check(BitConverter.ToInt32(bytesV10, 4) == 10, "AW3 Phase 1B world encodes as EmpireSave v10");
        var loaded = EmpireSave.Decode(bytesV10, baseMap.Clone());
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytesV10), "EmpireSave v10 Phase 1B round-trip is byte-identical");
        Check(loaded.AW3.Court.Careers[deadOffId].History.Count == archivedCareer.History.Count &&
              loaded.AW3.Court.ExamSessions.Count == ct.ExamSessions.Count &&
              loaded.AW3.Court.HaremSeats.Count == ct.HaremSeats.Count,
            "decoded Save v10 preserves career biographies, exam rolls, bureaus, and harem seats");

        byte[] RunDet()
        {
            var dw = BuildCourtWorld(888999UL);
            dw.Activate();
            for (int m = 1; m <= 9 * 12; m++)
            {
                dw.Month = m; AW3Systems.Month(dw); if (m % 12 == 0) AW3Systems.Year(dw);
            }
            return EmpireSave.Encode(dw);
        }
        Check(RunDet().SequenceEqual(RunDet()), "2-run AW3 Phase 1A+1B simulation produces byte-identical EmpireSave v10 output");

        EmpireWorld.Current = null;
        Console.WriteLine($"PASS aw3 phase1b court ({checks} checks): officials={qinOfficials.Count}, exams={qinExams.Count}, bureaus={qinBureaus.Count} (mil={qinSnap.MilitaryCommanderies}), harem={qinHarem.Count}, v10={bytesV10.Length} bytes");
    }

    // Multi-Civilization Schools, Religion-as-School-Subsystem (strongest school = State Religion),
    // Cross-School Mutual Influence, Cross-Civilization Foreign School Adoption, Visual Lineage Tree Layout,
    // Save v10 Round-Trip & 2-Run Byte-Identical Determinism.
    public static void AW3MultiCivSchoolsAndTree()
    {
        checks = 0;

        // 1. All 7 civilization circles & all 27 built-in EmpireCraft culture families resolve cleanly;
        //    unknown synthetic test strings stay null so isolation holds!
        string[] all27 =
        {
            "Huaxia", "China", "Shanhai", "Aosong",
            "Roma", "Frankish", "Germanic", "Slavonic", "Viking", "Western", "Corporate", "ElfFancy", "Emperor",
            "Arab", "Persepolis", "Egypt", "Kosher",
            "India", "Xizang",
            "Japan", "Manzhou",
            "Youmu",
            "Aztec", "Ojibwe", "Bantu", "Zulu", "Swahili"
        };
        Check(all27.All(c => AW3SchoolCatalog.ResolveCivCircle(c).HasValue), "all 27 built-in EmpireCraft cultures resolve to a civilization circle");
        Check(!AW3SchoolCatalog.ResolveCivCircle("UnknownNonHuaxia").HasValue &&
              !AW3SchoolCatalog.ResolveCivCircle("WesternTest").HasValue,
            "synthetic unknown test culture names stay unmapped (null)");
        Check(AW3SchoolCatalog.AllCivCircles.Length == 7 &&
              AW3SchoolCatalog.AllCivCircles.All(c => AW3SchoolCatalog.GetSchoolsForCiv(c).Count >= 3),
            "every one of the 7 civilization circles defines >= 3 native historical schools");
        Check(AW3SchoolCatalog.Schools.All(s => !string.IsNullOrEmpty(s.ReligionTitle)),
            "every one of the 37 schools defines its derived State Religion title");

        var baseMap = FlatGenerator.Generate(128, 64, "AW3-MULTICIV", TerrainPreset.Continents, default);

        EmpireWorld BuildMultiCivWorld(ulong seed)
        {
            var w = new EmpireWorld(baseMap.Clone(), seed);
            w.Activate();
            var sites = Enumerable.Range(0, baseMap.Count).Where(w.Settleable)
                .OrderByDescending(t => baseMap.Fertility[t]).ToList();
            var chosen = new List<int>();
            foreach (int s in sites)
            {
                if (chosen.All(p => w.Distance(p, s) >= 6f && w.Distance(p, s) <= 26f)) chosen.Add(s);
                else if (chosen.Count == 0) chosen.Add(s);
                if (chosen.Count >= 5) break;
            }
            while (chosen.Count < 5)
            {
                int next = sites.First(t => !chosen.Contains(t) && chosen.All(p => w.Distance(p, t) >= 4f));
                chosen.Add(next);
            }

            var specs = new[]
            {
                ("鲁国", "曲阜", "Huaxia", "华夏", "姬", 0xC94B38u),
                ("罗马", "罗马城", "Roma", "罗马", "凯撒", 0x5B7DB8u),
                ("巴格达", "智慧城", "Arab", "阿拉伯", "阿拔斯", 0x2E8B63u),
                ("摩揭陀", "华氏城", "India", "印度", "孔雀", 0xC78A28u),
                ("草原汗国", "哈拉和林", "Youmu", "游牧", "孛儿只斤", 0x8E7F3Bu)
            };

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                var cult = w.Cultures.NewCulture(null);
                cult.Name = sp.Item4; cult.Family = sp.Item3;
                var clan = WorldOps.NewClan(w, sp.Item5);
                var ruler = WorldOps.Birth(w, "王" + (i + 1), Sex.Male, clan, null, null, null, 28 + i);
                ruler.SetCulture(cult); ruler.Intelligence = 15; ruler.Diplomacy = 15;
                var realm = WorldOps.FoundRealmAt(w, sp.Item1, sp.Item6, chosen[i], sp.Item2, ruler);
                realm.SetCulture(cult); realm.Capital.SetCulture(cult);
                realm.Capital.Population = 2200 + i * 200;
                for (int n = 0; n < 3; n++)
                {
                    var noble = WorldOps.Birth(w, "贤" + (n + 1), Sex.Male, clan, realm.Capital, null, null, 21 + n * 2);
                    noble.SetCulture(cult); noble.Intelligence = 14 + n; noble.Diplomacy = 13 + n;
                }
            }
            ChronicleTracker.EnsureInitialized(w);
            return w;
        }

        // 2. Simulate 10 years across 5 distinct civilizations
        var w1 = BuildMultiCivWorld(606060UL);
        for (int m = 1; m <= 10 * 12; m++)
        {
            w1.Month = m;
            AW3Systems.Month(w1);
            if (m % 12 == 0) AW3Systems.Year(w1);
        }

        var st = w1.AW3.Schools;
        var activeCivs = st.Schools.Keys.Select(AW3SchoolCatalog.SchoolCivCircle).Distinct().ToList();
        Check(activeCivs.Count == 5, $"all 5 civilizations founded their own native schools (got {activeCivs.Count} circles, {st.Schools.Count} schools)");
        Check(st.Schools.ContainsKey(AW3SchoolId.Ru) &&
              st.Schools.ContainsKey(AW3SchoolId.WestAcademy) &&
              st.Schools.ContainsKey(AW3SchoolId.IslHikma) &&
              st.Schools.ContainsKey(AW3SchoolId.IndBuddhism) &&
              st.Schools.ContainsKey(AW3SchoolId.StpTengri),
            "each civilization spawned its flagship native school (儒家 / 雅典学园 / 智慧宫 / 中观因明 / 长生天)");

        // 3. Religion as School Subsystem: every realm's strongest school automatically became its real Religion!
        Check(w1.LiveRealms.All(r => r.Religion != null && r.Religion.Alive && w1.Religions.Get(r.Religion.Key) == r.Religion),
            "every living realm automatically holds a valid world-registered Religion derived from its strongest school");
        var luSnap = AW3SchoolAdapter.GetRealmSnapshot(w1, 0);
        var romaSnap = AW3SchoolAdapter.GetRealmSnapshot(w1, 1);
        var steppeRealm = w1.Realms[4];
        var steppeBefore = AW3SchoolAdapter.GetRealmSnapshot(w1, 4);
        Check(luSnap != null && !string.IsNullOrEmpty(luSnap.StateReligionName) && w1.Realms[0].Religion.Name == luSnap.StateReligionName,
            $"Huaxia realm state religion synced to strongest school ('{luSnap?.StateReligionName}')");
        Check(romaSnap != null && !string.IsNullOrEmpty(romaSnap.StateReligionName) && w1.Realms[1].Religion.Name == romaSnap.StateReligionName,
            $"Western realm state religion synced to strongest school ('{romaSnap?.StateReligionName}')");
        Check(EmpireInvariants.Check(w1).Count == 0, "multi-civ school-backed religions satisfy 100% of EmpireInvariants");

        // 4. Real-Presence Academy Debates/Exchanges, Dedicated Scholar Transport Journeys, & Multi-Civ Tiered Academies!
        Check(st.Academies.Count >= 5 && st.Academies.Select(a => a.CivCircle).Distinct().Count() >= 4,
            $"multiple civilizations erected native academies ({st.Academies.Count} academies across {st.Academies.Select(a => a.CivCircle).Distinct().Count()} civs)");
        Check(st.Academies.All(a => a.Level >= 1 && a.Level <= 3 && !string.IsNullOrEmpty(a.TierTitle) && !string.IsNullOrEmpty(a.ArchitectureFamily)),
            "every academy carries valid Level (1..3), ArchitectureFamily, and civilization-authentic TierTitle");
        Check(st.Academies.Any(a => a.Level >= 2),
            $"academies organically upgrade to higher tiers (maxLevel={st.Academies.Max(a => a.Level)})");
        Check(st.Journeys.Count >= 2 && st.Journeys.All(j => j.DepartureMonth < j.ArrivalMonth && j.FromCityId != j.ToCityId),
            $"scholars travel via real multi-month dedicated transport journeys (total={st.Journeys.Count}, modes={st.Journeys.Select(j => j.TransportMode).Distinct().Count()})");
        Check(AW3SchoolRules.TravelMonths(5, AW3TravelTransportMode.Carriage) == 2 &&
              AW3SchoolRules.TravelMonths(90, AW3TravelTransportMode.Carriage) == 18 &&
              st.Journeys.Any(j => j.FromAcademyId > 0 && st.Academies.Any(a => a.AcademyId == j.FromAcademyId && a.CityId == j.FromCityId)),
            "A long-distance study tour crosses the year at its normal travel speed and departs its recorded academy");
        var channelMap = new WorldData(64,32,"SCHOLAR-SHIPPING",TerrainPreset.Continents);
        Array.Fill(channelMap.Water,WaterKind.DeepOcean);
        int portA = channelMap.Index(10,15), portB = channelMap.Index(17,15);
        channelMap.Water[portA] = channelMap.Water[portB] = WaterKind.Land;
        var channelWorld = new EmpireWorld(channelMap,997);
        var vessel = new AW3ScholarRoute(channelWorld,portA,portB,AW3TravelTransportMode.OceanShip);
        vessel.Step(1);
        Check(!vessel.Finished,"Scholar routing observes its per-frame search budget");
        while (!vessel.Finished) vessel.Step(24);
        var road = new AW3ScholarRoute(channelWorld,portA,portB,AW3TravelTransportMode.Carriage);
        while (!road.Finished) road.Step(24);
        Check(vessel.Tiles.First()==portA && vessel.Tiles.Last()==portB &&
              vessel.Tiles.Skip(1).Take(vessel.Tiles.Length-2).All(tile=>channelMap.Water[tile]==WaterKind.DeepOcean) &&
              road.Tiles.Length==0,"An ocean-going scholar crosses the channel and a carriage cannot drive across it");
        Check(st.Debates.Count >= 1 && st.Debates.All(d => d.AcademyId > 0 && d.BothPresentVerified && !string.IsNullOrEmpty(d.AcademyName) && d.AcademyLevel >= 1),
            $"every debate & exchange occurs strictly inside a real academy with both speakers verified physically present ({st.Debates.Count} sessions, exchanges={st.Debates.Count(d => d.IsGrandExchange)})");
        var sampleDebate = st.Debates.FirstOrDefault(d => !d.IsGrandExchange) ?? st.Debates[0];
        int actualMonth = w1.Month;
        var activeDebate = st.Debates.Last(d => d.AcademyId == sampleDebate.AcademyId);
        w1.Month = activeDebate.Month;
        Check(AW3SchoolAdapter.GetActiveAcademyDebate(w1, activeDebate.CityId, activeDebate.AcademyId) == activeDebate &&
              AW3SchoolAdapter.GetActiveAcademyDebate(w1, -1, activeDebate.AcademyId) == null,
            "A roof pin can open only its recorded academy and city during the debate month");
        w1.Month++;
        Check(AW3SchoolAdapter.GetActiveAcademyDebate(w1, activeDebate.CityId, activeDebate.AcademyId) == null &&
              AW3SchoolAdapter.GetAcademyLatestDebate(w1, activeDebate.AcademyId) == activeDebate,
            "An expired debate leaves the roof while its historical transcript remains available");
        w1.Month = actualMonth;
        var sampleScript = AW3DebateDialogue.BuildScript(w1, sampleDebate);
        bool SameFace(int id, ResidentLikeness? face)
        {
            var p = w1.PersonByKey(id);
            return p == null ? !face.HasValue :
                face?.PersonId == p.Id && face?.Roles == PersonRegister.Roles(w1,p) &&
                face?.Seed == w1.Lives.Appearance(p) && face?.Female == (p.Sex == Sex.Female) &&
                face?.Origin == w1.Lives.For(p)?.AppearanceOrigin;
        }
        Check(SameFace(sampleDebate.FirstSpeakerId, sampleScript.FirstLikeness) &&
              SameFace(sampleDebate.SecondSpeakerId, sampleScript.SecondLikeness) &&
              sampleScript.WardrobeEra >= 0 && sampleScript.WardrobeEra <= 5,
            "Academy preserves the recorded speakers and a valid local clothing era");
        Check(sampleScript != null && sampleScript.Lines.Count == 7 &&
              sampleScript.Lines.Any(l => l.SpeakerSlot == 0 && !string.IsNullOrEmpty(l.SpeechText)) &&
              sampleScript.Lines.Any(l => l.SpeakerSlot == 1 && !string.IsNullOrEmpty(l.SpeechText)) &&
              Math.Abs(sampleScript.Lines[sampleScript.Lines.Count - 1].FirstScoreAfter - sampleDebate.FirstScore) < 0.1f,
            $"AW3DebateDialogue builds 7-round interactive back-and-forth interior dialogue script for '{sampleScript?.AcademyName}'");

        // 4b. Cross-School / Cross-Civilization Mutual Influence Edges (strictly from real in-academy presence & travel!)
        var crossEdges = AW3SchoolAdapter.GetInfluenceEdges(w1, crossCivOnly: true);
        Check(crossEdges.Count >= 2, $"cross-civilization school influence edges developed via real scholar travel & academy sessions (count={crossEdges.Count})");

        // 5. Foreign Civilization School Adoption (both Steppe adopting 华夏·儒家 AND Huaxia adopting 天竺·中观因明!)
        var steppePreAd = AW3SchoolAdapter.GetActiveAdoptedSchool(w1, steppeRealm.Id);
        bool steppeAlreadyRu = steppePreAd != null && steppePreAd.SchoolId == AW3SchoolId.Ru;
        bool adoptedOk = steppeAlreadyRu || AW3SchoolAdapter.AdoptForeignSchool(w1, steppeRealm, AW3SchoolId.Ru, AW3AdoptionSource.RoyalDecree);
        var steppeAfter = AW3SchoolAdapter.GetRealmSnapshot(w1, 4);
        Check(adoptedOk && steppeAfter != null && steppeAfter.AdoptedSchoolId == AW3SchoolId.Ru,
            $"Steppe realm cleanly holds foreign Huaxia Confucianism (儒家) (natural={steppeAlreadyRu})");
        Check(steppeAfter.StateReligionSchoolId == AW3SchoolId.Ru && steppeAfter.StateReligionIsForeign &&
              steppeRealm.Religion != null && steppeRealm.Religion.Name == "儒教",
            $"adopting foreign Confucianism promotes 儒教 as Steppe's State Religion (got '{steppeRealm.Religion?.Name}')");
        Check(w1.Chronicle.ActiveForRealm(4).Events.Any(e => e.Text.Contains("采纳外邦学派")),
            "foreign school adoption bridged into NationChronicle");
        // Also verify Roma adopts Islamic Hikma cleanly via RoyalDecree!
        var romaRealm = w1.Realms[1];
        bool romaAdoptOk = AW3SchoolAdapter.AdoptForeignSchool(w1, romaRealm, AW3SchoolId.IslHikma, AW3AdoptionSource.RoyalDecree);
        var romaAfter = AW3SchoolAdapter.GetRealmSnapshot(w1, 1);
        Check(romaAdoptOk && romaAfter != null && romaAfter.AdoptedSchoolId == AW3SchoolId.IslHikma,
            "Western Roma realm cleanly adopts foreign Islamic Hikma (智慧宫格物派) via RoyalDecree");

        // 6. Nation Wiki Section 10 & Infobox (Simp & Trad) for foreign-adopting Steppe realm
        int stpPid = w1.Chronicle.PolityIdOfRealm(4);
        var artS = ChronicleCompiler.BuildArticle(w1, stpPid, traditional: false);
        var artT = ChronicleCompiler.BuildArticle(w1, stpPid, traditional: true);
        var sec10S = artS.Sections.FirstOrDefault(s => s.Id == "culture");
        var sec10T = artT.Sections.FirstOrDefault(s => s.Id == "culture");
        Check(artS.InfoboxFacts.Any(f => f.Key == "国教" && f.Value.Contains("儒教")),
            "NationWiki Infobox displays strongest-school-derived State Religion (儒教)");
        Check(sec10S != null && sec10S.TableRows.Any(r => r.Key == "采纳外邦学派" && r.Value.Contains("儒家")) &&
              sec10S.TableRows.Any(r => r.Key == "学派交融影响"),
            "NationWiki Section 10 compiles adopted foreign school & cross-civ influence in Simplified Chinese");
        Check(sec10T != null && sec10T.TableRows.Any(r => r.Key == "採納外邦學派") &&
              sec10T.TableRows.Any(r => r.Key == "學派交融影響"),
            "NationWiki Section 10 compiles adopted foreign school & cross-civ influence in Traditional Chinese");

        // 7. Visual Lineage Tree Layout Engine (multi-generation branching + deceased master + ZERO overlap!)
        var ru = st.Schools[AW3SchoolId.Ru];
        int ruFounderId = ru.CurrentMasterPersonId;
        var ruFounder = w1.People[ruFounderId];
        var hxCult = w1.Realms[0].Culture;
        var cYan = WorldOps.NewClan(w1, "颜");
        var yanHui = WorldOps.Birth(w1, "回", Sex.Male, cYan, w1.Realms[0].Capital, null, null, 28);
        yanHui.SetCulture(hxCult); yanHui.Intelligence = 20; yanHui.Diplomacy = 18;
        st.Memberships[yanHui.Id] = new AW3ScholarMembership
        {
            PersonId = yanHui.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = ruFounderId,
            Standing = AW3SchoolStanding.Teacher, Source = AW3MembershipSource.DirectDiscipleship,
            Generation = 2, JoinedMonth = w1.Month - 36, Reputation = 88f,
            HomeRealmId = 0, ResidenceCityId = w1.Realms[0].Capital.Id, Active = true
        };
        // Add 3rd generation disciples under Yan Hui so tree branches across >= 3 generations!
        for (int g3 = 0; g3 < 3; g3++)
        {
            var c3 = WorldOps.NewClan(w1, g3 == 0 ? "曾" : g3 == 1 ? "卜" : "端木");
            var d3 = WorldOps.Birth(w1, g3 == 0 ? "参" : g3 == 1 ? "商" : "赐", Sex.Male, c3, w1.Realms[0].Capital, null, null, 22 + g3);
            d3.SetCulture(hxCult); d3.Intelligence = 16;
            st.Memberships[d3.Id] = new AW3ScholarMembership
            {
                PersonId = d3.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = yanHui.Id,
                Standing = AW3SchoolStanding.Disciple, Source = AW3MembershipSource.DirectDiscipleship,
                Generation = 3, JoinedMonth = w1.Month - 12, Reputation = 54f - g3 * 5f,
                HomeRealmId = 0, ResidenceCityId = w1.Realms[0].Capital.Id, Active = true
            };
        }
        WorldOps.Death(w1, ruFounder);
        w1.Month++;
        AW3Systems.Month(w1);

        var tree = AW3SchoolAdapter.BuildLineageTree(w1, AW3SchoolId.Ru);
        bool noOverlap = true;
        for (int i = 0; i < tree.Nodes.Count && noOverlap; i++)
        {
            var a = tree.Nodes[i];
            for (int j = i + 1; j < tree.Nodes.Count; j++)
            {
                var b = tree.Nodes[j];
                bool overlapX = a.X < b.X + b.Width - 0.5f && a.X + a.Width > b.X + 0.5f;
                bool overlapY = a.Y < b.Y + b.Height - 0.5f && a.Y + a.Height > b.Y + 0.5f;
                if (overlapX && overlapY) { noOverlap = false; break; }
            }
        }
        Check(tree.MaxDepth >= 2 && tree.DeceasedMasterCount >= 1 &&
              tree.Nodes.Any(n => n.PersonId == ruFounderId && !n.Alive && n.IsSuccessionSpine) &&
              tree.Nodes.Any(n => n.PersonId == yanHui.Id && n.IsCurrentMaster && n.IsSuccessionSpine) &&
              tree.Edges.Count >= tree.Nodes.Count - 1,
            $"LineageTree spans {tree.MaxDepth + 1} generations ({tree.Nodes.Count} nodes, {tree.Edges.Count} edges) preserving deceased founder & sitting successor");
        Check(noOverlap && tree.CanvasWidth >= 400f && tree.CanvasHeight >= 250f,
            $"LineageTree layout guarantees strict zero-overlap geometry ({tree.CanvasWidth:0}x{tree.CanvasHeight:0})");

        // 8. Save v10 round-trip & 2-run byte-identical determinism!
        var bytesV10 = EmpireSave.Encode(w1);
        Check(BitConverter.ToInt32(bytesV10, 4) == 10, "multi-civ AW3 world encodes as EmpireSave v10");
        var loaded = EmpireSave.Decode(bytesV10, baseMap.Clone());
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytesV10), "EmpireSave v10 multi-civ round-trip is byte-identical");
        Check(loaded.AW3.Schools.InfluenceEdges.Count == st.InfluenceEdges.Count &&
              loaded.AW3.Schools.AdoptedSchoolsByRealm.Count == st.AdoptedSchoolsByRealm.Count &&
              loaded.AW3.Schools.Journeys.Count == st.Journeys.Count &&
              loaded.AW3.Schools.Debates.All(d => d.AcademyId > 0 && d.BothPresentVerified) &&
              loaded.AW3.Schools.RealmSnapshots[4].StateReligionName == "儒教",
            "decoded Save v10 preserves journeys, academy venues, cross-civ influence edges, foreign adoptions, and school-backed state religions");

        byte[] RunDet()
        {
            var dw = BuildMultiCivWorld(717171UL);
            dw.Activate();
            for (int m = 1; m <= 8 * 12; m++)
            {
                dw.Month = m; AW3Systems.Month(dw); if (m % 12 == 0) AW3Systems.Year(dw);
            }
            AW3SchoolAdapter.AdoptForeignSchool(dw, dw.Realms[4], AW3SchoolId.Ru, AW3AdoptionSource.RoyalDecree);
            return EmpireSave.Encode(dw);
        }
        Check(RunDet().SequenceEqual(RunDet()), "2-run multi-civ schools + religion + adoption produces byte-identical EmpireSave v10");

        EmpireWorld.Current = null;
        Console.WriteLine($"PASS aw3 multiciv+religion+tree ({checks} checks): civs={activeCivs.Count}, schools={st.Schools.Count}, crossEdges={crossEdges.Count}, treeNodes={tree.Nodes.Count}, v10={bytesV10.Length} bytes");
    }

    public static void RtsBattleAndSiege()
    {
        checks = 0;

        // 1. Persistent Siege Artillery Battery FSM: NEVER vanishes during reload across multiple salvos!
        var gun = RtsUnit.Create(1, 0, RtsArmType.Artillery, "红夷大炮连", "大齐", "Huaxia", 0xC94B38u, 48, 0f, -8f);
        var bat = new RtsArtilleryBatteryFsm(gun, initialReloadFraction: 0.25f);
        bool sawReload = false, sawAim = false, sawFire = false, alwaysVisible = true;
        for (int step = 0; step < 300; step++) // 15 seconds at 20 Hz
        {
            bat.Tick(0.05f, hasTarget: true, underMeleeAttack: false);
            if (!bat.CrewVisible) alwaysVisible = false;
            if (gun.Action == RtsUnitAction.Reloading) sawReload = true;
            if (gun.Action == RtsUnitAction.Aiming) sawAim = true;
            if (gun.Action == RtsUnitAction.Firing) sawFire = true;
        }
        Check(alwaysVisible && sawReload && sawAim && sawFire && bat.SalvosFired >= 3,
            $"Persistent artillery FSM stays visible across reload/aim/fire cycles (salvos={bat.SalvosFired}, ammo={gun.Ammo}/{gun.MaxAmmo})");

        // Interruption when garrison sortie hits battery: pauses reload, enters Disrupted, crew STILL visible!
        bat.Tick(0.10f, hasTarget: true, underMeleeAttack: true);
        Check(bat.CrewVisible && gun.Action == RtsUnitAction.Disrupted,
            "Sortie melee contact interrupts artillery reload into Disrupted state without vanishing");

        // 2. Active Garrison Sortie AI (autonomous sortie against besieging artillery + manual recall)
        var siege = new RtsSiegeTacticalSim(
            "罗马", "Roma", 0x9C3E38u,
            "大齐", "Huaxia", 0xC98D32u,
            gateX: 0f, gateZ: -5.5f, outDirX: 0f, outDirZ: -1f,
            batteryX: 1.4f, batteryZ: -11.2f, wallX: 1.4f, wallZ: -5.5f);
        bool sawSortieCharge = false, sawSortieEngage = false, sawBatteryDisrupted = false;
        float initBatHp = siege.SiegeBattery.Unit.Hp;
        for (int step = 0; step < 260; step++) // 13 seconds
        {
            siege.Tick(0.05f, enemyArtilleryActive: true);
            if (siege.SortieCavalry.Action == RtsUnitAction.SortieCharge || siege.SortieInfantry.Action == RtsUnitAction.SortieCharge)
                sawSortieCharge = true;
            if (siege.SortieCavalry.Action == RtsUnitAction.SortieEngage || siege.SortieInfantry.Action == RtsUnitAction.SortieEngage)
                sawSortieEngage = true;
            if (siege.SiegeBattery.Unit.Action == RtsUnitAction.Disrupted)
                sawBatteryDisrupted = true;
        }
        Check(siege.SortiesLaunched >= 1 && sawSortieCharge && sawSortieEngage,
            $"Garrison autonomously launches sortie and engages besiegers (sorties={siege.SortiesLaunched})");
        Check(sawBatteryDisrupted && siege.SiegeBattery.Unit.Hp < initBatHp,
            $"Sortie strike force disrupts besieging artillery and damages battery ({initBatHp:0} -> {siege.SiegeBattery.Unit.Hp:0})");
        siege.OrderRecall();
        Check(siege.SortieCavalry.Action == RtsUnitAction.SortieFallback || !siege.SortieCavalry.IsAlive,
            "Manual recall orders surviving sortie squad back to city gate");

        // 3. Total War Real-Time Multi-Regiment Field Battle Simulation
        var field = new RtsFieldBattleSim(
            "大齐", "Huaxia", 0xC94B38u, 1200, 101, 1,
            "大食", "Arab", 0x2F8A66u, 1100, 202, 2);
        Check(field.Units.Count == 10 && field.Batteries.Count == 2,
            $"Total War field battle deploys {field.Units.Count} RTS regiments with {field.Batteries.Count} persistent batteries");
        field.PlayerOrder = RtsTacticalOrder.Charge;
        for (int step = 0; step < 360; step++) field.Tick(0.05f); // 18 seconds
        field.Summary(out int aAlive, out int dAlive, out float aHp, out float dHp, out float aMor, out float dMor);
        Check(field.TotalArrowVolleys >= 2 && field.TotalCannonSalvos >= 2 && field.TotalMeleeHits >= 10,
            $"Real-time field battle resolves arrows={field.TotalArrowVolleys}, cannons={field.TotalCannonSalvos}, melee={field.TotalMeleeHits}");
        Check(aHp < 0.99f && dHp < 0.99f && aAlive < 1200 && dAlive < 1100,
            $"Both sides take authentic RTS HP/soldier/morale casualties (A={aAlive} {aHp:P0} mor={aMor:0}, D={dAlive} {dHp:P0} mor={dMor:0})");
        Check(field.Batteries.Values.All(b => !b.Unit.IsAlive || b.CrewVisible),
            "Field artillery crews never vanish while alive and reloading");

        // 4. Dynamic Troop-Scaled Condensed Phalanx Formations (军内人数不同 -> 略缩不同方阵状态)
        var fSkirmish = RtsFormationSpec.ForArmyStrength(90, RtsArmType.Infantry);
        var fCompany = RtsFormationSpec.ForArmyStrength(260, RtsArmType.Infantry);
        var fStandard = RtsFormationSpec.ForArmyStrength(560, RtsArmType.Infantry);
        var fMain = RtsFormationSpec.ForArmyStrength(1150, RtsArmType.Infantry);
        var fGrand = RtsFormationSpec.ForArmyStrength(2100, RtsArmType.Infantry);
        Check(fSkirmish.ModelCount == 2 && fCompany.ModelCount == 4 && fStandard.ModelCount == 6 && fMain.ModelCount == 12 && fGrand.ModelCount == 15,
            $"Army phalanx scales across 5 distinct tiers with troop headcount ({fSkirmish.ModelCount}->{fCompany.ModelCount}->{fStandard.ModelCount}->{fMain.ModelCount}->{fGrand.ModelCount})");
        var regFull = RtsFormationSpec.ForRegiment(180, RtsArmType.Infantry);
        var regDamaged = RtsFormationSpec.ForRegiment(80, RtsArmType.Infantry);
        var regRemnant = RtsFormationSpec.ForRegiment(18, RtsArmType.Infantry);
        Check(regFull.ModelCount > regDamaged.ModelCount && regDamaged.ModelCount > regRemnant.ModelCount && regRemnant.ModelCount == 2,
            $"Battlefield regiment phalanx dynamically contracts as casualties mount ({regFull.DisplayName} -> {regDamaged.DisplayName} -> {regRemnant.DisplayName})");

        Console.WriteLine($"PASS rts battle & siege ({checks} checks): salvos={bat.SalvosFired}, sorties={siege.SortiesLaunched}, arrows={field.TotalArrowVolleys}, cannons={field.TotalCannonSalvos}, melee={field.TotalMeleeHits}");
    }

    public static void RoadWorkersAndDemandTravel()
    {
        checks = 0;

        // 1. Terrain-Aware Road A*: flat detour MUST bypass mountain barrier; mountain pass ONLY used when no flat route exists!
        var flatMap = FlatGenerator.Generate(64, 32, "ROAD-TERRAIN-TEST", TerrainPreset.Continents, default);
        flatMap.Facts = null;
        flatMap.GeographicSurface = null;
        for (int i = 0; i < flatMap.Count; i++)
        {
            flatMap.Water[i] = WaterKind.Land;
            flatMap.Elevation[i] = 60; // Flat plain
            flatMap.Buildings[i] = Structure.None;
        }
        // Build a 3-tile tall mountain wall directly between A (20,16) and B (28,16) at X=24, Y=15..17 (leaving flat plains at Y=14 and Y=18!)
        for (int y = 15; y <= 17; y++) flatMap.Elevation[y * 64 + 24] = 1650;
        int startTile = 16 * 64 + 20, goalTile = 16 * 64 + 28;
        Check(OverlandRoadPlanner.TryFindPath(flatMap, startTile, goalTile, 20, out var bypassPath),
            "OverlandRoadPlanner finds path around mountain block");
        bool crossedMountain = bypassPath.Any(t => flatMap.Elevation[t] > 800);
        Check(!crossedMountain && bypassPath.Length > 9,
            $"Flat-preferring road cleanly curves around mountain barrier (tiles={bypassPath.Length}, maxElev={bypassPath.Max(t => flatMap.Elevation[t])}m)");

        // Now seal the eastern basin (X=25..31, Y=13..19) completely with DeepOcean on all 4 sides
        // (so even polar wraparound cannot bypass it), leaving ONLY a single steep mountain pass at (24,16) (1450m)!
        for (int y = 12; y <= 20; y++)
        {
            int westWall = y * 64 + 24;
            if (y == 16) { flatMap.Water[westWall] = WaterKind.Land; flatMap.Elevation[westWall] = 1450; }
            else { flatMap.Water[westWall] = WaterKind.DeepOcean; flatMap.Elevation[westWall] = -500; }
            flatMap.Water[y * 64 + 32] = WaterKind.DeepOcean; flatMap.Elevation[y * 64 + 32] = -500;
        }
        for (int x = 24; x <= 32; x++)
        {
            flatMap.Water[12 * 64 + x] = WaterKind.DeepOcean; flatMap.Elevation[12 * 64 + x] = -500;
            flatMap.Water[20 * 64 + x] = WaterKind.DeepOcean; flatMap.Elevation[20 * 64 + x] = -500;
        }
        flatMap.GeographicSurface = null;
        Check(OverlandRoadPlanner.TryFindPath(flatMap, startTile, goalTile, 20, out var forcedPassPath),
            "OverlandRoadPlanner still connects cities via mountain pass when NO flat bypass exists");
        Check(forcedPassPath.Contains(16 * 64 + 24),
            "Forced mountain pass road threads through the pass tile (1450m)");

        // 2. Worker Road Construction Progress: grows gradually behind workers & builds slower on mountains than plains!
        var flatProj = RoadConstructionProject.Create(1, flatMap, 1, 2, "平原甲", "平原乙", "大齐", "Huaxia", bypassPath, startAlreadyBuilt: false);
        var mtProj = RoadConstructionProject.Create(2, flatMap, 1, 2, "山前城", "山后城", "大齐", "Huaxia", forcedPassPath, startAlreadyBuilt: false);
        Check(!flatProj.Completed && flatProj.Progress < 0.2f && mtProj.UsesMountainPass,
            $"New road starts unbuilt (progress={flatProj.Progress:P0}) and flags mountain pass (mtSegs={mtProj.MountainSegmentCount})");
        float p0 = flatProj.Progress;
        for (int k = 0; k < 40; k++) flatProj.Tick(flatMap, 0.25f, stampWorldRoad: true);
        Check(flatProj.Progress > p0 + 0.2f, $"Workers progressively advance road construction ({p0:P0} -> {flatProj.Progress:P0})");
        for (int k = 0; k < 200 && !flatProj.Completed; k++) flatProj.Tick(flatMap, 0.25f, stampWorldRoad: true);
        Check(flatProj.Completed && flatProj.StampedTilesCount >= bypassPath.Length - 2,
            $"Road construction reaches 100% and stamps {flatProj.StampedTilesCount} genuine road tiles onto WorldData");

        // 3. Demand-Driven Caravans, Village Supply & Population Migration (STRICT ZERO-DEMAND = ZERO-FAKE-ANIMATION!)
        var map = FlatGenerator.Generate(256, 128, "DEMAND-TRADE-TEST", TerrainPreset.Continents, default);
        var w = new EmpireWorld(map, 42);
        var sites = Enumerable.Range(0, map.Count).Where(w.Settleable).OrderByDescending(t => map.Fertility[t]).ToList();
        var clan = WorldOps.NewClan(w, "赵");
        var king = WorldOps.Birth(w, "衡", Sex.Male, clan, null, null, null, 35);
        var realm = WorldOps.FoundRealmAt(w, "大齐", 0xC94B38u, sites[0], "临淄", king);
        int farTile = sites.First(t => w.Distance(t, sites[0]) >= 8);
        var cityB = WorldOps.FoundCity(w, farTile, realm, "即墨");
        var cityA = realm.Capital;
        cityA.Population = 180; cityB.Population = 180;
        var harvest = FlatHarvestResources.Of(w.Map);
        var stA = harvest.CityStock(cityA.Id);
        var stB = harvest.CityStock(cityB.Id);
        stA.Wood = 10; stA.Grain = 10; stB.Wood = 10; stB.Grain = 10;

        // Balanced zero-demand check: NO fake caravan or traveler may depart!
        var noNeed = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, cityA.Id, false, cityA.Name, cityA.Id, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 20f);
        Check(noNeed == null, "Strict anti-fake-animation rule: balanced settlements with zero surplus/deficit spawn ZERO dispatches");

        // Inter-city trade demand: City A has Wood surplus (34), City B has Grain surplus (34) -> Caravan departs & exchanges real stock!
        stA.Wood = 34; stA.Grain = 8;
        stB.Wood = 6; stB.Grain = 34;
        var caravan = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, cityA.Id, false, cityA.Name, cityA.Id, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 16f);
        Check(caravan != null && caravan.Kind == OverlandDispatchKind.InterCityCaravan && caravan.OutboundCargo.Wood > 0,
            $"Surplus/deficit triggers real InterCityCaravan ({caravan?.DemandReason})");
        int woodAfterDepart = stA.Wood;
        Check(woodAfterDepart < 34, $"Caravan deducts real wood from City A stockpile on departure (34 -> {woodAfterDepart})");
        for (int k = 0; k < 200 && !caravan.IsFinished; k++) OverlandEconomyDirector.TickDispatch(w, caravan, 0.25f, 1.0f);
        Check(caravan.IsFinished && stB.Wood > 6 && stA.Grain > 8,
            $"Caravan completes round-trip with genuine bilateral resource transfer (B.Wood 6->{stB.Wood}, A.Grain 8->{stA.Grain})");

        // Village -> City procurement & supply check!
        int vKey = -101;
        var stV = harvest.CityStock(OverlandEconomyDirector.StockIdForSite(vKey, true));
        stV.Pelts = 5; stV.Wood = 18; stV.Grain = 4;
        var vTrip = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, vKey, true, "古桑村", -1, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 14f);
        Check(vTrip != null && vTrip.Kind == OverlandDispatchKind.VillageToCitySupply && !vTrip.OutboundCargo.IsEmpty,
            $"Village surplus triggers real VillageToCitySupply ({vTrip?.DemandReason})");
        int cityBWoodBefore = stB.Wood;
        for (int k = 0; k < 200 && !vTrip.IsFinished; k++) OverlandEconomyDirector.TickDispatch(w, vTrip, 0.25f, 1.0f);
        Check(vTrip.IsFinished && stB.Wood > cityBWoodBefore && stV.Grain > 4,
            $"Village supply transfers wood to city ({cityBWoodBefore}->{stB.Wood}) and brings grain back to village (4->{stV.Grain})");

        // Population migration check: balanced stockpiles, but City A overcrowded (420) vs City B (120) -> real migrants transfer!
        stA.Wood = 10; stA.Grain = 10; stB.Wood = 10; stB.Grain = 10;
        cityA.Population = 420; cityB.Population = 120;
        var mig = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, cityA.Id, false, cityA.Name, cityA.Id, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 18f);
        Check(mig != null && mig.Kind == OverlandDispatchKind.PopulationMigration && mig.MigrantsCount >= 8 && cityA.Population == 420 - mig.MigrantsCount,
            $"Demographic pressure triggers real PopulationMigration ({mig?.MigrantsCount} people deducted from {cityA.Name})");
        for (int k = 0; k < 200 && !mig.IsFinished; k++) OverlandEconomyDirector.TickDispatch(w, mig, 0.25f, 1.0f);
        Check(mig.IsFinished && cityB.Population == 120 + mig.MigrantsCount,
            $"Migrants settle one-way in {cityB.Name} (Pop 120 -> {cityB.Population}, total conserved = {cityA.Population + cityB.Population})");

        // 7. Siege Blockade: when a city is under enemy attack, ALL external passages (caravans, buyers, migrants) are severed!
        w.Activate();
        int enemyTile = sites.First(t => w.Distance(t, sites[0]) >= 14 && w.Distance(t, farTile) >= 8);
        var enemyClan = WorldOps.NewClan(w, "秦");
        var enemyKing = WorldOps.Birth(w, "政", Sex.Male, enemyClan, null, null, null, 32);
        var enemyRealm = WorldOps.FoundRealmAt(w, "大秦", 0x3676CCu, enemyTile, "咸阳", enemyKing);
        if (!realm.IsAtWarWith(enemyRealm)) WorldOps.StartWar(w, realm, enemyRealm);
        stA.Wood = 45; stB.Wood = 2; stB.Grain = 45; stA.Grain = 2;
        var inFlight = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, cityA.Id, false, cityA.Name, cityA.Id, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 16f);
        Check(inFlight != null, "Caravan departs normally before siege begins");
        int woodBeforeAbort = stA.Wood;
        var siegeCorps = new CorpsData
        {
            id = 88991, serial = 1, kingdom_id = enemyRealm.Id, home_city_id = enemyRealm.Capital?.Id ?? 0,
            arm = (int)CorpsArmSystem.Arm.Infantry, strength = 600f, full = 600f, org = 95f,
            task = "attack", sector_city_id = cityA.Id, zone_id = cityA.Tile, target_zone_id = cityA.Tile
        };
        CorpsSystem.Of(enemyRealm).Add(siegeCorps);
        Check(OverlandEconomyDirector.IsCityUnderAttack(w, cityA),
            $"IsCityUnderAttack detects enemy army besieging {cityA.Name}");
        var blockedNew = OverlandEconomyDirector.TryCreateDemandDispatch(
            w, cityA.Id, false, cityA.Name, cityA.Id, realm.Name, "Huaxia",
            cityB.Id, false, cityB.Name, cityB.Id, realm.Name, "Huaxia", 16f);
        Check(blockedNew == null,
            $"Siege blockade strictly blocks ALL new caravans, buyers & migrants to/from besieged {cityA.Name}");
        OverlandEconomyDirector.AbortForSiegeBlockade(w, inFlight);
        Check(inFlight.IsFinished && stA.Wood > woodBeforeAbort,
            $"In-transit caravan aborted by siege blockade and cargo safely refunded (Wood {woodBeforeAbort}->{stA.Wood})");

        Console.WriteLine($"PASS road workers & demand travel ({checks} checks): bypass={bypassPath.Length}t, forcedPass={forcedPassPath.Length}t, caravan/village/migrants/siege-blockade verified");
    }

    public static void CityFamiliesInteriorsAndCourt()
    {
        checks = 0;
        var map = FlatGenerator.Generate(128, 64, "CITY-INTERIOR-COURT-TEST", TerrainPreset.Continents, default);
        var w = Start(map);
        w.Activate();
        var realm = w.LiveRealms.First(r => r.Alive && r.Capital != null && r.Ruler != null && r.Ruler.Alive);
        var cap = realm.Capital;
        var ruler = realm.Ruler;
        var clan = ruler.Clan ?? w.Clans[0];

        // 1. Ensure Monarch + Royal Family (Spouse + Prince + Princess) & Official Family exist in the capital!
        var spouse = ruler.Spouse;
        if (spouse == null || !spouse.Alive)
        {
            spouse = WorldOps.Birth(w, "清漪", ruler.Sex == Sex.Male ? Sex.Female : Sex.Male, clan, cap, ageYears: 28);
            WorldOps.Marry(w, ruler, spouse);
        }
        var prince = WorldOps.Birth(w, "弘景", Sex.Male, clan, cap, father: ruler.Sex == Sex.Male ? ruler : spouse, mother: ruler.Sex == Sex.Female ? ruler : spouse, ageYears: 11);
        var princess = WorldOps.Birth(w, "明月", Sex.Female, clan, cap, father: ruler.Sex == Sex.Male ? ruler : spouse, mother: ruler.Sex == Sex.Female ? ruler : spouse, ageYears: 8);

        var govClan = w.Clans.Count > 1 ? w.Clans[1] : clan;
        var gov = WorldOps.Birth(w, "谢安", Sex.Male, govClan, cap, ageYears: 36);
        var govWife = WorldOps.Birth(w, "刘婉", Sex.Female, govClan, cap, ageYears: 32);
        WorldOps.Marry(w, gov, govWife);
        var govSon = WorldOps.Birth(w, "谢琰", Sex.Male, govClan, cap, father: gov, mother: govWife, ageYears: 9);
        cap.SetLeader(gov);

        var families = CityNotableFamilyRegistry.Collect(w, cap, maxFamilies: 4, maxMembersPerFamily: 5);
        Check(families.Count >= 2, $"CityNotableFamilyRegistry returns Royal + Governor families (count={families.Count})");
        var royalGrp = families[0];
        Check(royalGrp.Standing == NotableStandingKind.Royal && royalGrp.Members.Count >= 4 && royalGrp.Members.Any(m => m.IsChild),
            $"Royal family includes Monarch, Spouse & minor children (members={royalGrp.Members.Count}, badge='{royalGrp.FamilyBadge}')");
        var govGrp = families.FirstOrDefault(g => g.Standing == NotableStandingKind.Governor);
        Check(govGrp != null && govGrp.Members.Count >= 3 && govGrp.Members.Any(m => m.PersonId == govWife.Id) && govGrp.Members.Any(m => m.PersonId == govSon.Id),
            $"Governor family includes Leader, Spouse & Son (members={govGrp?.Members.Count})");

        // 2. Building Interior Snapshots across all 6 building types (Cottage, Workshop, Market, Granary, Watchtower, Hall)
        var harvest = FlatHarvestResources.Of(w.Map);
        var stock = harvest.CityStock(cap.Id);
        stock.Grain = 34; stock.Wood = 26; stock.Meat = 14; stock.Fruit = 11; stock.Pelts = 5;
        var locals = new List<BuildingLocalCandidate>
        {
            new BuildingLocalCandidate { LocalId = 0, Name = "周木匠", Trade = "木匠", Kinship = "配偶 阿兰", Age = 33 },
            new BuildingLocalCandidate { LocalId = 1, Name = "陈铁锤", Trade = "铁匠", Kinship = "城中匠户", Age = 29 },
            new BuildingLocalCandidate { LocalId = 2, Name = "王掌柜", Trade = "商贩", Kinship = "里坊居民", Age = 41 }
        };

        int clothingEra = DistrictFootprint.CapitalEra(
            TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(cap)), cap.PopulationCount());
        foreach (BuildingInteriorKind kind in Enum.GetValues(typeof(BuildingInteriorKind)))
        {
            var snap = BuildingInteriorBuilder.Build(w, cap, lotIndex: (int)kind + 1, kind, kind.ToString(), "Huaxia", "Huaxia", families, locals, isNight: false);
            Check(snap.WardrobeEra == clothingEra && snap.Occupants.All(o =>
                o.RecordedPersonId < 0 ? !o.Likeness.HasValue :
                o.Likeness?.PersonId == o.RecordedPersonId &&
                o.Likeness?.Seed == w.Lives.Appearance(w.PersonByKey(o.RecordedPersonId)) &&
                o.Likeness?.Roles == PersonRegister.Roles(w,w.PersonByKey(o.RecordedPersonId))),
                $"BuildingInterior[{kind}] retains local era and recorded faces");
            bool staffed=kind==BuildingInteriorKind.Watchtower
                ? snap.Occupants.Count==Math.Min(4,TownWallDefense.PresentInfantry(cap,cap.Id,cap.Tile)) &&
                  snap.Occupants.All(o=>o.Soldier.HasValue && !o.IsChild)
                : snap.Occupants.Count>=3;
            Check(staffed && snap.Occupants.All(o => !string.IsNullOrEmpty(o.Name) && !string.IsNullOrEmpty(o.ActivityTitle) && !string.IsNullOrEmpty(o.SpeechLine)),
                $"BuildingInterior[{kind}] populated with {snap?.Occupants.Count} active named occupants");
        }
        var cottageSnap = BuildingInteriorBuilder.Build(w, cap, 1, BuildingInteriorKind.Cottage, "民居", "Huaxia", "Huaxia", families, locals, isNight: false);
        Check(cottageSnap.Occupants.Any(o => o.RecordedPersonId == gov.Id || o.RecordedPersonId == govWife.Id || o.RecordedPersonId == govSon.Id),
            $"Residence Cottage interior houses real VIP family members ({cottageSnap.BuildingName})");
        var granarySnap = BuildingInteriorBuilder.Build(w, cap, 2, BuildingInteriorKind.Granary, "粮仓", "Huaxia", "Huaxia", families, locals, isNight: false);
        Check(granarySnap.GrainStock == 34 && granarySnap.WoodStock == 26,
            $"Granary interior mirrors real HarvestStockpile (Grain={granarySnap.GrainStock}, Wood={granarySnap.WoodStock})");

        // 3. CK3-Style Royal Court Session, AI Lord Auto-Ruling, Real Ledger Mutation & Event Rotation!
        var ra = w.Ledger.Realm(realm.Id);
        var ca = w.Ledger.City(cap.Id);
        ra.Treasury = 120;
        ca.Stability = 62f;
        int renownBefore = ruler.Renown;

        var court = CK3CourtEventEngine.OpenSession(w, realm, "Huaxia", "Huaxia");
        Check(court != null && court.Grandeur >= 15 && court.Grandeur <= 100 && court.RoyalAttendants.Count >= 2 && court.Courtiers.Count >= 4,
            $"CK3 Royal Court opened cleanly (grandeur={court?.Grandeur}, royals={court?.RoyalAttendants.Count}, courtiers={court?.Courtiers.Count})");
        Check(court.WardrobeEra == clothingEra && court.RulerLikeness?.Seed == w.Lives.Appearance(ruler) &&
            court.RoyalAttendants.Concat(court.Courtiers).All(member =>
                member.PersonId < 0 ? !member.Likeness.HasValue :
                member.Likeness?.PersonId == member.PersonId &&
                member.Likeness?.Seed == w.Lives.Appearance(w.PersonByKey(member.PersonId)) &&
                member.Likeness?.Female == member.Female && member.Likeness?.Age == w.AgeOf(w.PersonByKey(member.PersonId))),
            "Court and residences share the same recorded faces and capital era");
        Check(court.ActiveEvent != null && court.ActiveEvent.Choices.Count == 3,
            $"First CK3 Court event ready ('{court.ActiveEvent?.Title}', choices={court.ActiveEvent?.Choices.Count})");

        int firstKind = (int)court.ActiveEvent.Kind;
        long treBefore = ra.Treasury;
        float stabBefore = ca.Stability;
        int autoIdx = CK3CourtEventEngine.PickLordAutoChoice(w, court);
        var rec1 = CK3CourtEventEngine.ResolveChoice(w, court, autoIdx, byAutoLord: true);
        Check(rec1 != null && rec1.AutoRuledByLord && court.EventsResolved == 1 && court.DecreeLog.Count == 1,
            $"Lord autonomously rules on first petition ('{rec1?.ChosenLabel}' -> '{rec1?.EffectSummary}')");
        Check(ra.Treasury != treBefore || Math.Abs(ca.Stability - stabBefore) > 0.01f || ruler.Renown != renownBefore,
            $"CK3 Royal Court decree mutates real EmpireWorld ledger/renown (Treasury {treBefore}->{ra.Treasury}, Stab {stabBefore:0}->{ca.Stability:0}, Renown {renownBefore}->{ruler.Renown})");

        var nextEv = CK3CourtEventEngine.AdvanceToNextEvent(w, court);
        Check(nextEv != null && nextEv.SequenceId == 2 && (int)nextEv.Kind != firstKind && nextEv.Choices.Count == 3,
            $"AdvanceToNextEvent cycles to distinct second petition ('{nextEv?.Title}')");
        var rec2 = CK3CourtEventEngine.ResolveChoice(w, court, 0, byAutoLord: false);
        Check(rec2 != null && !rec2.AutoRuledByLord && court.EventsResolved == 2 && court.DecreeLog.Count == 2,
            $"Player direct ruling succeeds and prepends to live DecreeLog (total={court.DecreeLog.Count})");

        Console.WriteLine($"PASS city families, building interiors & CK3 royal court ({checks} checks): families={families.Count}, courtGrandeur={court.Grandeur}, decrees={court.EventsResolved}");
    }

    public static string Summary(EmpireWorld w)
    {
        int realms = 0, cities = 0, restless = 0, arrears = 0; double stability = 0, corruption = 0, strain = 0, legitimacy = 0; long treasury = 0;
        foreach (var realm in w.Realms)
        {
            if (!realm.Alive) continue;
            var account = w.Ledger.Realm(realm.Id); realms++;
            strain += account.Pressure; legitimacy += account.Legitimacy; treasury += account.Treasury; if (account.InArrears) arrears++;
            foreach (var city in realm.Cities)
            {
                var book = w.Ledger.City(city.Id); cities++; stability += book.Stability; corruption += book.Corruption;
                if (book.Stability < CityStabilityRules.RebellionThreshold) restless++;
            }
        }
        return $"{realms} realms, {cities} cities; stability {stability / Math.Max(1, cities):F1} ({restless} cities under {CityStabilityRules.RebellionThreshold:F0}), " +
               $"corruption {corruption / Math.Max(1, cities):P0}, dynastic strain {strain / Math.Max(1, realms):F1}, legitimacy {legitimacy / Math.Max(1, realms):F0}, " +
               $"treasuries {treasury:N0} in all, {arrears} realms in arrears";
    }
}
