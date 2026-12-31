using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum BuildingInteriorKind : byte
    {
        Cottage = 0,
        Workshop = 1,
        Market = 2,
        Granary = 3,
        Watchtower = 4,
        Hall = 5
    }

    public enum InteriorStationKind : byte
    {
        DiningTable = 0,
        StudyDesk = 1,
        HearthStove = 2,
        BedResting = 3,
        LoomCraft = 4,
        ForgeAnvil = 5,
        CarpenterBench = 6,
        LumberInspect = 7,
        ShopCounter = 8,
        CustomerBarter = 9,
        TeaTable = 10,
        GrainLedger = 11,
        GrainSacks = 12,
        WeaponRack = 13,
        WatchMap = 14,
        MagistrateDesk = 15,
        ClerkDesk = 16,
        PetitionerMat = 17
    }

    public enum NotableStandingKind : byte
    {
        Royal = 0,
        Governor = 1,
        Official = 2,
        Noble = 3,
        Scholar = 4
    }

    public sealed class NotableFamilyMember
    {
        public int PersonId = -1;
        public string Name = "";
        public string KinshipTitle = "";
        public string RoleSummary = "";
        public string OutdoorActivity = "";
        public bool Female;
        public int Age = 28;
        public bool IsChild => Age < Person.AdultAge;
        public bool IsHead;
        public int Health = 100;
        public int Satiety = 100;
        public uint RobeRgb = 0x5A6A7Au;
        public uint AccentRgb = 0xD4B06Au;
        public Person Record;
    }

    public sealed class NotableFamilyGroup
    {
        public int GroupIndex;
        public string HouseholdTitle = ""; // e.g. "白山王室" / "谢氏城守府" / "王氏官邸"
        public string FamilyBadge = "";    // Compact overhead nameplate
        public NotableStandingKind Standing;
        public int PreferredLotIndex = -1; // 0 = Hall/Palace, 1+ = Residence cottage
        public uint BannerRgb = 0xB83228u;
        public readonly List<NotableFamilyMember> Members = new List<NotableFamilyMember>();

        public NotableFamilyMember Head => Members.Count > 0 ? Members[0] : null;
    }

    public sealed class BuildingLocalCandidate
    {
        public int LocalId = -1;
        public int RecordedPersonId = -1;
        public string Name = "";
        public string Trade = "居民";
        public string Kinship = "";
        public bool Female;
        public int Age = 28;
        public int Health = 100;
        public int Satiety = 100;
        public string CurrentTask = "";
    }

    // Transient presentation data. Take a copy of a recorded person's
    // identity so a second view never draws a new face from a name or slot.
    public readonly struct ResidentLikeness
    {
        public readonly int PersonId;
        public readonly LifeRole Roles;
        public readonly uint Seed;
        public readonly string Origin;
        public readonly bool Female;
        public readonly int Age;

        public ResidentLikeness(EmpireWorld world, Person person)
        {
            PersonId = person.Id;
            Roles = PersonRegister.Roles(world, person);
            Seed = world.Lives.Appearance(person);
            Origin = world.Lives.For(person)?.AppearanceOrigin;
            Female = person.Sex == Sex.Female;
            Age = world.AgeOf(person);
        }

        internal static ResidentLikeness? Find(EmpireWorld world, int id)
        {
            var person = world?.PersonByKey(id);
            return person == null ? null : new ResidentLikeness(world, person);
        }
    }

    public sealed class InteriorOccupant
    {
        public ResidentLikeness? Likeness;
        public int SlotIndex;
        public int RecordedPersonId = -1; // >= 0 means real EmpireWorld.People[id]
        public int LocalResidentId = -1;
        public string Name = "";
        public string RoleTitle = "";     // e.g. "家主 · 城守" / "夫人" / "长子" / "木匠师傅"
        public string KinshipNote = "";   // e.g. "配偶 柳氏 · 育有一子"
        public bool Female;
        public int Age = 28;
        public TownSoldier? Soldier;
        public bool IsChild => !Soldier.HasValue && Age < Person.AdultAge;
        public int Health = 100;
        public int Satiety = 100;
        public uint RobeRgb = 0x566A78u;
        public uint AccentRgb = 0xD2AD64u;
        public InteriorStationKind Station;
        public string ActivityTitle = ""; // e.g. "书案批阅公文" / "炉前煮茶烹灶"
        public string ActivityDetail = "";
        public string SpeechLine = "";    // Live ambient line shown in 3D bubble
    }

    public sealed class BuildingInteriorSnapshot
    {
        public int WardrobeEra = 2;
        public int? SettlementKey;
        public int CityId = -1;
        public string CityName = "";
        public string RealmName = "";
        public string ArchitectureFamily = "Huaxia";
        public string CultureFamily = "Huaxia";
        public int LotIndex;
        public BuildingInteriorKind Kind;
        public string BuildingName = "";      // e.g. "谢氏官邸" / "木工作坊" / "城西集市"
        public string Subtitle = "";          // e.g. "本溪 · 官宦宅邸（4人在内）"
        public string AtmosphereNote = "";    // Ambient architectural/seasonal description
        public bool IsCapitalSeat;
        public int GrainStock;
        public int WoodStock;
        public int MeatStock;
        public int FruitStock;
        public int PeltsStock;
        public int FishStock, StoneStock, GoldStock, IronStock;
        public readonly List<InteriorOccupant> Occupants = new List<InteriorOccupant>();
        internal City PostCity;
        internal int PostSite,PostTile;
        internal bool PostNight;
        internal List<TownSoldier> Watch;
    }

    /// <summary>
    /// Pure C# selector that gathers a city's real VIP figures (Monarch, City Governor, Bureau Officials,
    /// Nobles, Academy Masters) together with their entire immediate families (spouses, consorts, children,
    /// parents & resident kin) so they visibly appear together in the city scene and inside residences!
    /// </summary>
    public static class CityNotableFamilyRegistry
    {
        static readonly uint[] RoyalRobes = { 0xA82E26u, 0xC64E38u, 0x8F2B34u, 0xB86232u };
        static readonly uint[] OfficialRobes = { 0x2F4E70u, 0x3E5E7Cu, 0x4D6B5Cu, 0x5E4E72u };
        static readonly uint[] NobleRobes = { 0x6E3C5Eu, 0x543D6Eu, 0x7E4E3Au, 0x3C6462u };
        static readonly uint[] ScholarRobes = { 0x3A6658u, 0x4B7062u, 0x64624Au, 0x465C6Cu };

        public static List<NotableFamilyGroup> Collect(EmpireWorld world, City city, int maxFamilies = 4, int maxMembersPerFamily = 5)
        {
            var groups = new List<NotableFamilyGroup>();
            if (world == null || city == null || !city.Alive) return groups;

            var claimed = new HashSet<int>();
            var realm = city.Realm;
            bool isCapital = realm != null && realm.Alive && ReferenceEquals(realm.Capital, city);

            // 1. Royal Family at the Capital Seat (Monarch + Empress/Consorts + Princes/Princesses + Parents)
            if (isCapital && realm.Ruler != null && realm.Ruler.Alive)
            {
                var g = BuildGroup(world, city, realm.Ruler, NotableStandingKind.Royal, "君主",
                    groups.Count, 0, claimed, maxMembersPerFamily);
                if (g != null) groups.Add(g);
            }

            // 2. City Governor / Lord + Family
            if (groups.Count < maxFamilies && city.Leader != null && city.Leader.Alive && !claimed.Contains(city.Leader.Id))
            {
                var g = BuildGroup(world, city, city.Leader, NotableStandingKind.Governor, "城守",
                    groups.Count, 1, claimed, maxMembersPerFamily);
                if (g != null) groups.Add(g);
            }

            // 3. AW3 City Bureau Office Holders & High-Ranking Officials residing in this city
            var officialCandidates = new List<(Person p, int rank, string title, NotableStandingKind kind)>();
            if (world.AW3?.Court != null)
            {
                if (world.AW3.Court.Bureaus != null && world.AW3.Court.Bureaus.TryGetValue(city.Id, out var bureau) && bureau?.Slots != null)
                {
                    foreach (var slot in bureau.Slots)
                    {
                        if (slot == null || slot.HolderPersonId < 0 || slot.HolderPersonId >= world.People.Count) continue;
                        var p = world.People[slot.HolderPersonId];
                        if (p == null || !p.Alive || claimed.Contains(p.Id)) continue;
                        officialCandidates.Add((p, 20, string.IsNullOrEmpty(slot.OfficeTitle) ? "官署主官" : slot.OfficeTitle, NotableStandingKind.Official));
                    }
                }
                if (world.AW3.Court.Careers != null)
                {
                    foreach (var kv in world.AW3.Court.Careers)
                    {
                        var c = kv.Value;
                        if (c == null || !c.Active || c.PersonId < 0 || c.PersonId >= world.People.Count) continue;
                        var p = world.People[c.PersonId];
                        if (p == null || !p.Alive || p.City != city || claimed.Contains(p.Id)) continue;
                        string title = string.IsNullOrEmpty(c.CurrentOfficeTitle) ? "朝官" : c.CurrentOfficeTitle;
                        officialCandidates.Add((p, c.Rank + (c.NobleRank > 0 ? 5 : 0), title,
                            c.NobleRank > 0 ? NotableStandingKind.Noble : NotableStandingKind.Official));
                    }
                }
            }

            // 4. Resident Academy Masters, Nobles & Clan Elders living in this city
            var residents = world.Residents.In(city);
            for (int i = 0; i < residents.Count; i++)
            {
                var p = residents[i];
                if (p == null || !p.Alive || p.City != city || claimed.Contains(p.Id)) continue;
                if (!p.IsAdult()) continue;
                int score = p.Renown + (p.Spouse != null && p.Spouse.Alive ? 25 : 0) + p.Children.Count * 15;
                bool isScholar = world.AW3?.Schools?.Memberships != null &&
                    world.AW3.Schools.Memberships.TryGetValue(p.Id, out var m) && m != null && m.Active && !m.InTransit;
                if (isScholar)
                    officialCandidates.Add((p, 8 + score / 20, "学派名士", NotableStandingKind.Scholar));
                else if (EmpireCaftActorJudgeClass.IsNoble(p) || world.Lives.For(p)?.MayReadTree == true || p.Renown >= 25)
                    officialCandidates.Add((p, 4 + score / 20, p.Clan != null ? p.Clan.Name + "家主" : "乡绅名望", NotableStandingKind.Noble));
            }

            officialCandidates.Sort((a, b) =>
            {
                int cmp = b.rank.CompareTo(a.rank);
                if (cmp != 0) return cmp;
                return b.p.Renown.CompareTo(a.p.Renown);
            });

            int nextHomeLot = 1;
            foreach (var cand in officialCandidates)
            {
                if (groups.Count >= maxFamilies) break;
                if (claimed.Contains(cand.p.Id)) continue;
                int lotPref = cand.kind == NotableStandingKind.Royal ? 0 : nextHomeLot++;
                var g = BuildGroup(world, city, cand.p, cand.kind, cand.title,
                    groups.Count, lotPref, claimed, maxMembersPerFamily);
                if (g != null) groups.Add(g);
            }

            return groups;
        }

        static NotableFamilyGroup BuildGroup(EmpireWorld world, City city, Person head, NotableStandingKind standing,
            string headRole, int groupIndex, int lotPref, HashSet<int> claimed, int maxMembers)
        {
            if (!world.Lives.IsPresent(head, city) || !claimed.Add(head.Id)) return null;

            string surname = head.Clan != null && !string.IsNullOrWhiteSpace(head.Clan.Surname)
                ? head.Clan.Surname
                : (!string.IsNullOrEmpty(head.Name) ? head.Name.Substring(0, 1) : "名");
            string realmName = city.Realm?.Name ?? city.Name;

            string householdTitle = standing switch
            {
                NotableStandingKind.Royal => realmName + "王室",
                NotableStandingKind.Governor => surname + "氏城守府",
                NotableStandingKind.Official => surname + "氏官邸",
                NotableStandingKind.Scholar => surname + "氏书香门第",
                _ => surname + "氏世家"
            };

            uint bannerRgb = standing switch
            {
                NotableStandingKind.Royal => 0xC43628u,
                NotableStandingKind.Governor => 0x355C8Au,
                NotableStandingKind.Official => 0x3E6E58u,
                NotableStandingKind.Scholar => 0x4C7268u,
                _ => 0x7A4868u
            };

            var group = new NotableFamilyGroup
            {
                GroupIndex = groupIndex,
                HouseholdTitle = householdTitle,
                Standing = standing,
                PreferredLotIndex = lotPref,
                BannerRgb = bannerRgb
            };

            var palette = standing switch
            {
                NotableStandingKind.Royal => RoyalRobes,
                NotableStandingKind.Official => OfficialRobes,
                NotableStandingKind.Scholar => ScholarRobes,
                _ => NobleRobes
            };
            uint accent = standing == NotableStandingKind.Royal ? 0xE8C25Au : 0xD2B06Eu;

            void AddMember(Person p, string kinship, string roleText, bool isHead)
            {
                if (!world.Lives.IsPresent(p, city) || group.Members.Count >= maxMembers) return;
                if (!isHead && !claimed.Add(p.Id)) return;
                int age = world.AgeOf(p);
                int idx = group.Members.Count;
                group.Members.Add(new NotableFamilyMember
                {
                    PersonId = p.Id,
                    Name = p.Name,
                    KinshipTitle = kinship,
                    RoleSummary = roleText,
                    OutdoorActivity = PickOutdoorActivity(standing, kinship, age < Person.AdultAge, groupIndex + idx),
                    Female = p.Sex == Sex.Female,
                    Age = Math.Max(1, age),
                    IsHead = isHead,
                    Health = p.Health,
                    Satiety = p.Nutrition,
                    RobeRgb = palette[idx % palette.Length],
                    AccentRgb = accent,
                    Record = p
                });
            }

            string standingText = PersonHousehold.Standing(world, head, out _);
            AddMember(head, headRole, string.IsNullOrEmpty(standingText) ? headRole : standingText, isHead: true);

            // 1) Spouse
            if (world.Lives.IsPresent(head.Spouse, city))
            {
                string spKin = standing == NotableStandingKind.Royal
                    ? (head.Spouse.Sex == Sex.Female ? "王后" : "王夫")
                    : (head.Spouse.Sex == Sex.Female ? "夫人" : "夫君");
                AddMember(head.Spouse, spKin, householdTitle + " · " + spKin, isHead: false);
            }

            // 2) Royal Harem Consorts (if Royal!)
            if (standing == NotableStandingKind.Royal && world.AW3?.Court?.HaremSeats != null)
            {
                foreach (var seat in world.AW3.Court.HaremSeats)
                {
                    if (group.Members.Count >= maxMembers) break;
                    if (seat == null || !seat.Active || seat.RulerPersonId != head.Id) continue;
                    if (seat.ConsortPersonId < 0 || seat.ConsortPersonId >= world.People.Count) continue;
                    var consort = world.People[seat.ConsortPersonId];
                    if (consort != null && consort.Alive)
                        AddMember(consort, string.IsNullOrEmpty(seat.Title) ? "嫔妃" : seat.Title,
                            householdTitle + " · " + (string.IsNullOrEmpty(seat.Title) ? "嫔妃" : seat.Title), isHead: false);
                }
            }

            // 3) Children (including minors — princes, princesses, sons, daughters!)
            if (head.Children != null)
            {
                int sonCount = 0, daughterCount = 0;
                for (int i = 0; i < head.Children.Count && group.Members.Count < maxMembers; i++)
                {
                    var child = head.Children[i];
                    if (child == null || !child.Alive) continue;
                    bool fem = child.Sex == Sex.Female;
                    string cKin;
                    if (standing == NotableStandingKind.Royal)
                        cKin = fem ? "公主" : (sonCount == 0 ? "世子" : "王子");
                    else
                        cKin = fem ? (daughterCount == 0 ? "长女" : "幼女") : (sonCount == 0 ? "长子" : "次子");
                    if (fem) daughterCount++; else sonCount++;
                    AddMember(child, cKin, householdTitle + " · " + cKin, isHead: false);
                }
            }

            // 4) Living Parents if room remains
            if (group.Members.Count < maxMembers && world.Lives.IsPresent(head.Father, city))
                AddMember(head.Father, standing == NotableStandingKind.Royal ? "太上" : "老太爷", householdTitle + "长辈", false);
            if (group.Members.Count < maxMembers && world.Lives.IsPresent(head.Mother, city))
                AddMember(head.Mother, standing == NotableStandingKind.Royal ? "太后" : "老夫人", householdTitle + "长辈", false);

            // 5) Same-clan kin living in this city if family still small (< 3 members)
            if (group.Members.Count < Math.Min(3, maxMembers) && head.Clan != null)
            {
                var occupants = world.Residents.In(city);
                for (int i = 0; i < occupants.Count && group.Members.Count < Math.Min(3, maxMembers); i++)
                {
                    var kin = occupants[i];
                    if (kin == null || !kin.Alive || kin.Clan != head.Clan || claimed.Contains(kin.Id)) continue;
                    if (kin.Realm != city.Realm) continue;
                    AddMember(kin, standing == NotableStandingKind.Royal ? "宗室" : "宗亲", householdTitle + "宗亲", false);
                }
            }

            int n = group.Members.Count;
            string prefix = standing == NotableStandingKind.Royal ? "★ " : "◆ ";
            group.FamilyBadge = n > 1
                ? $"{prefix}{headRole} {head.Name} 一家（{n}人）"
                : $"{prefix}{headRole} {head.Name}";
            return group;
        }

        static string PickOutdoorActivity(NotableStandingKind standing, string kinship, bool isChild, int seed)
        {
            if (isChild)
            {
                string[] childActs = { "随父母在坊巷游玩", "跟在家主身侧习礼", "在庭院追逐嬉戏", "随家人前往集市观景" };
                return childActs[Math.Abs(seed) % childActs.Length];
            }
            if (standing == NotableStandingKind.Royal)
            {
                string[] royalActs = { "在王宫前庭携眷巡视", "与宗室在御道议事", "陪王后游赏宫苑", "接见城中名望与臣僚" };
                return royalActs[Math.Abs(seed) % royalActs.Length];
            }
            string[] civicActs = { "携家眷在街坊散步", "与夫人同游集市采买", "归宅途中与邻里寒暄", "陪家人巡看城中气象" };
            return civicActs[Math.Abs(seed) % civicActs.Length];
        }
    }

    /// <summary>
    /// Pure C# Building Interior Snapshot Builder: turns ANY clicked building in a town/city
    /// (Residence/Cottage, Workshop, Market, Granary, Watchtower, Hall) into a populated,
    /// authentic indoor scene showing WHO is inside and WHAT each person is actively doing.
    /// </summary>
    public static class BuildingInteriorBuilder
    {
        // Interior windows opened without a TownSettlement still follow
        // the same city technology and population thresholds as the street.
        internal static int WardrobeEra(City city) => city == null ? 2 :
            DistrictFootprint.CapitalEra(TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(city)),
                city.PopulationCount());

        static readonly uint[] CivilianRobes = { 0x5C6F5Au, 0x7A5E48u, 0x4E6478u, 0x84544Au, 0x6A5C72u, 0x6E6C48u };

        public static BuildingInteriorSnapshot Build(
            EmpireWorld world,
            City city,
            int lotIndex,
            BuildingInteriorKind kind,
            string lotName,
            string architectureFamily,
            string cultureFamily,
            IReadOnlyList<NotableFamilyGroup> notableFamilies,
            IReadOnlyList<BuildingLocalCandidate> localCandidates,
            bool isNight,int? siteKey=null,int? siteTile=null)
        {
            string cityName = city?.Name ?? "城镇";
            string realmName = city?.Realm?.Name ?? "自由领";
            bool isCapital = city != null && city.Realm != null && ReferenceEquals(city.Realm.Capital, city);

            var snap = new BuildingInteriorSnapshot
            {
                WardrobeEra = WardrobeEra(city),
                SettlementKey = siteKey,
                CityId = city?.Id ?? -1,
                CityName = cityName,
                RealmName = realmName,
                ArchitectureFamily = string.IsNullOrEmpty(architectureFamily) ? "Huaxia" : architectureFamily,
                CultureFamily = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily,
                LotIndex = lotIndex,
                Kind = kind,
                BuildingName = string.IsNullOrEmpty(lotName) ? DefaultBuildingName(kind) : lotName,
                IsCapitalSeat = isCapital
            };

            if (world?.Map != null && city != null)
            {
                var stock = FlatHarvestResources.Of(world.Map).CityStock(city.Id);
                if (stock != null)
                {
                    snap.GrainStock = stock.Grain;
                    snap.WoodStock = stock.Wood;
                    snap.MeatStock = stock.Meat;
                    snap.FruitStock = stock.Fruit;
                    snap.PeltsStock = stock.Pelts;
                    snap.FishStock = stock.Fish; snap.StoneStock = stock.Stone;
                    snap.GoldStock = stock.Gold; snap.IronStock = stock.Iron;
                }
            }

            if(kind==BuildingInteriorKind.Watchtower)
            {
                snap.PostCity=city;
                snap.PostSite=siteKey??city?.Id??-1;
                snap.PostTile=siteTile??city?.Tile??-1;
                snap.PostNight=isNight;
                RefreshWatch(snap);
                return snap;
            }

            // Pick real VIP family assigned to this lot (if Cottage or Hall)
            NotableFamilyGroup assignedFamily = null;
            if (notableFamilies != null && notableFamilies.Count > 0)
            {
                if (kind == BuildingInteriorKind.Hall)
                    assignedFamily = notableFamilies[0];
                else if (kind == BuildingInteriorKind.Cottage)
                {
                    // Map non-royal VIP families deterministically across cottage lots!
                    int startIdx = (notableFamilies[0].Standing == NotableStandingKind.Royal && notableFamilies.Count > 1) ? 1 : 0;
                    int span = notableFamilies.Count - startIdx;
                    if (span > 0)
                    {
                        int chosen = startIdx + Math.Abs(lotIndex) % span;
                        assignedFamily = notableFamilies[chosen];
                    }
                }
            }

            int seed = (city?.Id ?? 7) * 97 + lotIndex * 31 + (int)kind * 17;

            if (kind == BuildingInteriorKind.Cottage && assignedFamily != null && assignedFamily.Members.Count > 0)
            {
                snap.BuildingName = $"{assignedFamily.HouseholdTitle}（{lotName}）";
                PopulateFromNotableFamily(snap, assignedFamily, isNight, seed);
            }
            else if (kind == BuildingInteriorKind.Hall && assignedFamily != null && assignedFamily.Members.Count > 0)
            {
                snap.BuildingName = isCapital ? $"{realmName}官署政事堂" : $"{cityName}议事厅";
                PopulateHallWithOfficials(snap, assignedFamily, localCandidates, seed);
            }
            else
            {
                PopulateWorkplaceOrHouse(snap, kind, localCandidates, isNight, seed);
            }

            string kindLabel = kind switch
            {
                BuildingInteriorKind.Cottage => assignedFamily != null ? "官宦世家宅邸" : "百姓民居内构",
                BuildingInteriorKind.Workshop => "百工匠作工坊",
                BuildingInteriorKind.Market => "坊市商肆茶楼",
                BuildingInteriorKind.Granary => "官仓储粮库房",
                BuildingInteriorKind.Watchtower => "城防望楼哨所",
                _ => "地方议事官署"
            };
            snap.Subtitle = $"{cityName} · {kindLabel} · 室内 {snap.Occupants.Count} 人";
            foreach (var occupant in snap.Occupants)
                occupant.Likeness = ResidentLikeness.Find(world, occupant.RecordedPersonId);
            snap.AtmosphereNote = BuildAtmosphere(kind, snap, isNight);
            return snap;
        }

        public static bool RefreshWatch(BuildingInteriorSnapshot room,Predicate<TownSoldier> posted=null)
        {
            if(room==null || room.Kind!=BuildingInteriorKind.Watchtower)return false;
            bool changed=room.Watch==null;
            var ready=room.Watch??=new List<TownSoldier>(96);
            TownWallDefense.InteriorDuty(room.PostCity,room.PostSite,room.PostTile,ready,4,posted);
            changed|=ready.Count!=room.Occupants.Count;
            for(int i=0;!changed && i<ready.Count;i++)
            {
                var current=ready[i];
                changed=room.Occupants[i].Soldier is not TownSoldier prior || prior.Identity!=current.Identity ||
                    prior.Register!=current.Register || prior.Branch!=current.Branch ||
                    prior.Serial!=current.Serial || prior.Present!=current.Present;
            }
            if(!changed)return false;
            room.Occupants.Clear();
            for(int i=0;i<ready.Count;i++)
            {
                var soldier=ready[i];
                var station=i==0 ? InteriorStationKind.WatchMap : i==2 ? InteriorStationKind.HearthStove :
                    InteriorStationKind.WeaponRack;
                string name=$"{soldier.BranchName} {soldier.Slot+1} 号";
                var (title,detail,speech)=DescribeActivity(room.Kind,station,name,soldier.BranchName,false,
                    room,soldier.Uniform);
                room.Occupants.Add(new InteriorOccupant
                {
                    SlotIndex=i,Soldier=soldier,Name=name,RoleTitle=soldier.FormationName,
                    KinshipNote="望楼值勤",Age=0,Health=0,Satiety=0,
                    Station=station,ActivityTitle=title,ActivityDetail=detail,SpeechLine=speech,
                    RobeRgb=0x7A322Cu,AccentRgb=0xD4B26Au
                });
            }
            room.Subtitle=$"{room.CityName} · 城防望楼哨所 · 室内 {ready.Count} 人";
            room.AtmosphereNote=ready.Count==0 ? "当前没有可派到望楼的驻军。" :
                BuildAtmosphere(room.Kind,room,room.PostNight);
            return true;
        }

        static void PopulateFromNotableFamily(BuildingInteriorSnapshot snap, NotableFamilyGroup family, bool isNight, int seed)
        {
            InteriorStationKind[] stations = isNight
                ? new[] { InteriorStationKind.StudyDesk, InteriorStationKind.BedResting, InteriorStationKind.HearthStove, InteriorStationKind.DiningTable, InteriorStationKind.LoomCraft }
                : new[] { InteriorStationKind.StudyDesk, InteriorStationKind.DiningTable, InteriorStationKind.HearthStove, InteriorStationKind.LoomCraft, InteriorStationKind.BedResting };

            for (int i = 0; i < family.Members.Count && i < 5; i++)
            {
                var m = family.Members[i];
                var station = m.IsChild
                    ? (i % 2 == 0 ? InteriorStationKind.DiningTable : InteriorStationKind.StudyDesk)
                    : stations[i % stations.Length];

                var (actTitle, actDetail, speech) = DescribeActivity(BuildingInteriorKind.Cottage, station, m.Name, m.KinshipTitle, m.IsChild, snap, seed + i);
                snap.Occupants.Add(new InteriorOccupant
                {
                    SlotIndex = i,
                    RecordedPersonId = m.PersonId,
                    Name = m.Name,
                    RoleTitle = $"{m.KinshipTitle} · {m.RoleSummary}",
                    KinshipNote = family.HouseholdTitle,
                    Female = m.Female,
                    Age = m.Age,
                    Health = m.Health,
                    Satiety = m.Satiety,
                    RobeRgb = m.RobeRgb,
                    AccentRgb = m.AccentRgb,
                    Station = station,
                    ActivityTitle = actTitle,
                    ActivityDetail = actDetail,
                    SpeechLine = speech
                });
            }
        }

        static void PopulateHallWithOfficials(BuildingInteriorSnapshot snap, NotableFamilyGroup family,
            IReadOnlyList<BuildingLocalCandidate> locals, int seed)
        {
            InteriorStationKind[] stations =
            {
                InteriorStationKind.MagistrateDesk,
                InteriorStationKind.ClerkDesk,
                InteriorStationKind.PetitionerMat,
                InteriorStationKind.StudyDesk
            };
            int slot = 0;
            for (int i = 0; i < family.Members.Count && slot < 2; i++)
            {
                var m = family.Members[i];
                if (m.IsChild) continue;
                var st = stations[slot];
                var (actTitle, actDetail, speech) = DescribeActivity(BuildingInteriorKind.Hall, st, m.Name, m.KinshipTitle, false, snap, seed + slot);
                snap.Occupants.Add(new InteriorOccupant
                {
                    SlotIndex = slot,
                    RecordedPersonId = m.PersonId,
                    Name = m.Name,
                    RoleTitle = m.KinshipTitle,
                    KinshipNote = family.HouseholdTitle,
                    Female = m.Female,
                    Age = m.Age,
                    Health = m.Health,
                    Satiety = m.Satiety,
                    RobeRgb = m.RobeRgb,
                    AccentRgb = m.AccentRgb,
                    Station = st,
                    ActivityTitle = actTitle,
                    ActivityDetail = actDetail,
                    SpeechLine = speech
                });
                slot++;
            }
            AppendLocalCandidates(snap, BuildingInteriorKind.Hall, stations, locals, ref slot, 4, seed);
        }

        static void PopulateWorkplaceOrHouse(BuildingInteriorSnapshot snap, BuildingInteriorKind kind,
            IReadOnlyList<BuildingLocalCandidate> locals, bool isNight, int seed)
        {
            InteriorStationKind[] stations = kind switch
            {
                BuildingInteriorKind.Workshop => new[] { InteriorStationKind.CarpenterBench, InteriorStationKind.ForgeAnvil, InteriorStationKind.LumberInspect, InteriorStationKind.CarpenterBench },
                BuildingInteriorKind.Market => new[] { InteriorStationKind.ShopCounter, InteriorStationKind.CustomerBarter, InteriorStationKind.TeaTable, InteriorStationKind.TeaTable },
                BuildingInteriorKind.Granary => new[] { InteriorStationKind.GrainLedger, InteriorStationKind.GrainSacks, InteriorStationKind.GrainSacks, InteriorStationKind.LumberInspect },
                BuildingInteriorKind.Hall => new[] { InteriorStationKind.MagistrateDesk, InteriorStationKind.ClerkDesk, InteriorStationKind.PetitionerMat, InteriorStationKind.StudyDesk },
                _ => isNight
                    ? new[] { InteriorStationKind.HearthStove, InteriorStationKind.BedResting, InteriorStationKind.DiningTable, InteriorStationKind.LoomCraft }
                    : new[] { InteriorStationKind.DiningTable, InteriorStationKind.HearthStove, InteriorStationKind.LoomCraft, InteriorStationKind.StudyDesk }
            };

            int slot = 0;
            AppendLocalCandidates(snap, kind, stations, locals, ref slot, 4, seed);

            // Guarantee at least 3 authentic indoor residents if the settlement roster was sparse
            string[] fallbackNames = { "周伯安", "柳素娘", "陈阿满", "许大川" };
            string[] fallbackTrades = kind switch
            {
                BuildingInteriorKind.Workshop => new[] { "大木匠师", "铁匠师傅", "木工学徒", "验料伙计" },
                BuildingInteriorKind.Market => new[] { "商肆掌柜", "采买客商", "茶客乡老", "店中伙计" },
                BuildingInteriorKind.Granary => new[] { "司仓主吏", "搬运脚夫", "验粮老卒", "记账书办" },
                BuildingInteriorKind.Hall => new[] { "署理长史", "户曹书吏", "陈情乡老", "文书佐吏" },
                _ => new[] { "户主", "主妇", "学童", "长辈" }
            };
            while (slot < 3)
            {
                int idx = (Math.Abs(seed) + slot) % fallbackNames.Length;
                bool isChild = kind == BuildingInteriorKind.Cottage && slot == 2;
                var st = stations[slot % stations.Length];
                string role = fallbackTrades[slot % fallbackTrades.Length];
                string name = fallbackNames[idx];
                var (actTitle, actDetail, speech) = DescribeActivity(kind, st, name, role, isChild, snap, seed + slot);
                snap.Occupants.Add(new InteriorOccupant
                {
                    SlotIndex = slot,
                    Name = name,
                    RoleTitle = role,
                    KinshipNote = kind == BuildingInteriorKind.Cottage ? "同户家人" : snap.BuildingName + "常驻",
                    Female = slot == 1,
                    Age = isChild ? 10 : 24 + (idx * 7) % 28,
                    Health = 92,
                    Satiety = 86,
                    RobeRgb = CivilianRobes[(seed + slot) % CivilianRobes.Length],
                    AccentRgb = 0xC8A662u,
                    Station = st,
                    ActivityTitle = actTitle,
                    ActivityDetail = actDetail,
                    SpeechLine = speech
                });
                slot++;
            }
        }

        static void AppendLocalCandidates(BuildingInteriorSnapshot snap, BuildingInteriorKind kind,
            InteriorStationKind[] stations, IReadOnlyList<BuildingLocalCandidate> locals, ref int slot, int maxSlots, int seed)
        {
            if (locals == null || locals.Count == 0) return;
            int offset = Math.Abs(seed) % locals.Count;
            for (int n = 0; n < locals.Count && slot < maxSlots; n++)
            {
                var c = locals[(offset + n) % locals.Count];
                if (c == null || string.IsNullOrEmpty(c.Name)) continue;
                bool dup = false;
                for (int k = 0; k < snap.Occupants.Count; k++)
                    if (snap.Occupants[k].Name == c.Name) { dup = true; break; }
                if (dup) continue;

                var st = stations[slot % stations.Length];
                bool isChild = c.Age < Person.AdultAge;
                string role = string.IsNullOrEmpty(c.Trade) ? "居民" : c.Trade;
                var (actTitle, actDetail, speech) = DescribeActivity(kind, st, c.Name, role, isChild, snap, seed + slot);
                snap.Occupants.Add(new InteriorOccupant
                {
                    SlotIndex = slot,
                    RecordedPersonId = c.RecordedPersonId,
                    LocalResidentId = c.LocalId,
                    Name = c.Name,
                    RoleTitle = role,
                    KinshipNote = string.IsNullOrEmpty(c.Kinship) ? $"{snap.CityName}居民" : c.Kinship,
                    Female = c.Female,
                    Age = Math.Max(1, c.Age),
                    Health = c.Health,
                    Satiety = c.Satiety,
                    RobeRgb = CivilianRobes[(c.LocalId + slot + 16) % CivilianRobes.Length],
                    AccentRgb = 0xCBA868u,
                    Station = st,
                    ActivityTitle = actTitle,
                    ActivityDetail = actDetail,
                    SpeechLine = speech
                });
                slot++;
            }
        }

        static (string title, string detail, string speech) DescribeActivity(
            BuildingInteriorKind kind, InteriorStationKind st, string name, string role, bool isChild,
            BuildingInteriorSnapshot snap, int seed)
        {
            return st switch
            {
                InteriorStationKind.StudyDesk => isChild
                    ? ("灯下习字诵读", "正伏案临帖温习经史典籍", "夫子昨日留的篇章已背熟，待会再请教阿父。")
                    : ("书案批阅账册", "正整理城中公文与家中收支簿", $"今岁{snap.CityName}存粮 {snap.GrainStock} 石，家中用度尚算宽裕。"),
                InteriorStationKind.DiningTable => isChild
                    ? ("案前用膳听训", "正乖巧围坐桌前听家人讲城中轶事", "今早城外官道上来了好大一支商队，真热闹！")
                    : ("围桌饮茶叙话", "正与家人围坐谈论近日市价与家务", $"听说城外新修官道快通了，日后往来邻城方便得多。"),
                InteriorStationKind.HearthStove => ("炉灶烹茶备膳", "正添柴温火，照看灶上米粥与热汤", "天色渐凉，先把热汤温着，等外头干活的人回来正好喝。"),
                InteriorStationKind.LoomCraft => ("织机裁衣理线", "正细心织布缝补冬衣与帷帐", "这匹细布织完正好给家里老小各裁一件新袍。"),
                InteriorStationKind.BedResting => ("榻前小憩养神", "忙碌半日，正在内室榻上歇息片刻", "城里这阵子太平无事，难得清闲歇口气。"),
                InteriorStationKind.CarpenterBench => ("刨木凿榫制器", "正用墨斗刨子加工松木房梁与车辕", $"仓里还有木材 {snap.WoodStock} 方，这副车辕午后就能交活。"),
                InteriorStationKind.ForgeAnvil => ("红炉锤锻铁器", "正趁铁胚通红，挥锤锻打农具与钉铆", "火候正好！打完这批犁铧，城外农庄春耕就不愁了。"),
                InteriorStationKind.LumberInspect => ("清点木料器械", "正核验进坊原木成色与工具损耗", "这批新运来的硬木纹理密实，最适合修城门与梁柱。"),
                InteriorStationKind.ShopCounter => ("柜台拨算盘记账", "正逐笔核对谷物布帛买卖账目", $"今日谷物存市 {snap.GrainStock} 份，来往行商比上月旺了不少。"),
                InteriorStationKind.CustomerBarter => ("商肆议价换货", "正挑拣货品，与掌柜商议以物易物价码", "俺从村里拉来几车新粮，想换些上好木材与铁器回去。"),
                InteriorStationKind.TeaTable => ("茶肆品茗闲谈", "正与街坊行客打听周边诸国动静", "听说各地书院近来常开大辩，连远方学子都坐车船赶来。"),
                InteriorStationKind.GrainLedger => ("核验官仓粮簿", "正手持算筹竹简清点入库粮食账册", $"当前官仓实存谷物 {snap.GrainStock}、肉食 {snap.MeatStock}、果蔬 {snap.FruitStock}、鲜鱼 {snap.FishStock}。"),
                InteriorStationKind.GrainSacks => ("码垛翻晒粮袋", "正扛运粮袋码放高台，检查防潮通风", "底垫木板都垫高了，哪怕连下几天雨也受不了潮！"),
                InteriorStationKind.WatchMap => ("案前研判城防图", "正对照四门岗哨排班与周边路况", "城外官道与城墙箭垛视野清晰，若有敌骑十里外便能察觉。"),
                InteriorStationKind.WeaponRack => ("擦拭弓弩长矛", "正在兵架前保养弦线、检点箭囊", "弓弦已上蜡，城防炮位与滚木礌石也都备齐了。"),
                InteriorStationKind.MagistrateDesk => ("公案朱笔批文", "正审阅赋税册籍与地方修路呈文", $"传令工曹：平地优先铺石修道，非必要莫让民夫硬凿险峰。"),
                InteriorStationKind.ClerkDesk => ("录册整理户籍", "正登记新迁入城百姓与商队关牒", "本月新迁入户已悉数造册，待呈长官用印。"),
                _ => ("厅前侍立陈情", "正躬身汇报坊间民情与市井要务", "禀上官：城中坊市秩序井然，百姓皆盼政通人和。")
            };
        }

        static string DefaultBuildingName(BuildingInteriorKind kind) => kind switch
        {
            BuildingInteriorKind.Cottage => "民居宅院",
            BuildingInteriorKind.Workshop => "木工作坊",
            BuildingInteriorKind.Market => "坊市集棚",
            BuildingInteriorKind.Granary => "官粮仓房",
            BuildingInteriorKind.Watchtower => "城防望楼",
            _ => "议事厅堂"
        };

        static string BuildAtmosphere(BuildingInteriorKind kind, BuildingInteriorSnapshot snap, bool isNight)
        {
            string light = isNight ? "屋内灯火摇曳，暖光映照梁柱。" : "日光透窗洒入室内，人物各司其职。";
            return kind switch
            {
                BuildingInteriorKind.Cottage => light + " 可点击室内人物查看身份、亲属与实时起居。",
                BuildingInteriorKind.Workshop => light + " 炉火叮当与刨木声交织，源源供应城建与商货。",
                BuildingInteriorKind.Market => light + " 乡民与行商在此互通有无、打听天下时局。",
                BuildingInteriorKind.Granary => $"实存：谷物 {snap.GrainStock} · 木材 {snap.WoodStock} · 肉食 {snap.MeatStock} · 果蔬 {snap.FruitStock} · 皮毛 {snap.PeltsStock} · 鲜鱼 {snap.FishStock} · 石料 {snap.StoneStock} · 黄金 {snap.GoldStock} · 铁矿 {snap.IronStock}。",
                BuildingInteriorKind.Watchtower => light + " 戍卒轮值整备军械，守护城郭安危。",
                _ => light + " 地方官吏与乡老于此处理政务文书。"
            };
        }
    }
}
