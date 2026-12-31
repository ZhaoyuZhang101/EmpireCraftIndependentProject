using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum CK3CourtEventKind : byte
    {
        TaxAndFamineRelief = 0,
        RoadAndTariffDispute = 1,
        NobleEstateDispute = 2,
        ForeignEnvoyAudience = 3,
        SchoolOrthodoxyFunding = 4,
        MilitaryFrontierAlert = 5,
        ArtisanAndRoyalBanquet = 6
    }

    public sealed class CK3CourtMember
    {
        public ResidentLikeness? Likeness;
        public int PersonId = -1;
        public string Name = "";
        public string Title = "";
        public bool Female;
        public int Age = 30;
        public bool IsChild => Age < Person.AdultAge;
        public bool IsRoyalFamily;
        public bool IsMilitary;
        public uint RobeRgb = 0x3A5472u;
        public uint AccentRgb = 0xD8B464u;
    }

    public sealed class CK3CourtChoice
    {
        public int Index;
        public string Label = "";          // Short button title
        public string DecreeSpeech = "";   // What the Lord proclaims aloud from the Throne!
        public string EffectSummary = "";  // Concise stat badges e.g. "国库 -35 · 稳定 +8 · 威望 +12"
        public int TreasuryDelta;
        public float StabilityDelta;
        public int LegitimacyDelta;
        public int RenownDelta;
        public int GrainDelta;
        public int WoodDelta;
        public float CorruptionDelta;
        public bool HarshTone;             // Influences Lord camera/gesture mood
    }

    public sealed class CK3CourtEvent
    {
        public ResidentLikeness? PetitionerLikeness, CounterLikeness;
        public int SequenceId;
        public CK3CourtEventKind Kind;
        public string CategoryBadge = "";
        public string Title = "";
        public string Narrative = "";
        public int PetitionerPersonId = -1;
        public string PetitionerName = "";
        public string PetitionerTitle = "";
        public bool PetitionerFemale;
        public uint PetitionerRobeRgb = 0x5C6E58u;
        public string PetitionerSpeech = "";
        public bool HasCounterPetitioner;
        public string CounterName = "";
        public string CounterTitle = "";
        public uint CounterRobeRgb = 0x6E3E4Cu;
        public readonly List<CK3CourtChoice> Choices = new List<CK3CourtChoice>();
    }

    public sealed class CK3CourtDecreeRecord
    {
        public int SequenceId;
        public int Year;
        public int Month;
        public string EventTitle = "";
        public string PetitionerName = "";
        public string ChosenLabel = "";
        public string DecreeSpeech = "";
        public string EffectSummary = "";
        public bool AutoRuledByLord;
    }

    public sealed class CK3CourtSession
    {
        public int WardrobeEra = 2;
        public ResidentLikeness? RulerLikeness;
        public int RealmId = -1;
        public string RealmName = "";
        public int CapitalCityId = -1;
        public string CapitalName = "";
        public string ArchitectureFamily = "Huaxia";
        public string CultureFamily = "Huaxia";
        public int RulerPersonId = -1;
        public string RulerName = "";
        public string RulerTitle = "君主";
        public bool RulerFemale;
        public int RulerAge = 35;
        public int Grandeur = 55; // 10..100 CK3 Court Grandeur score
        public long Treasury;
        public float CapitalStability = 65f;
        public int Legitimacy = 70;
        public int CapitalGrain;
        public int CapitalWood;
        public int EventsResolved;
        public int EventCursor;
        internal City GuardSeat;
        public readonly List<TownSoldier> Guards=new List<TownSoldier>(96);
        public void RefreshGuards(Predicate<TownSoldier> posted=null)
        {
            if(GuardSeat==null || GuardSeat.Realm?.Id!=RealmId){Guards.Clear();return;}
            TownWallDefense.InteriorDuty(GuardSeat,GuardSeat.Id,GuardSeat.Tile,Guards,2,posted,RealmId);
        }
        public readonly List<CK3CourtMember> RoyalAttendants = new List<CK3CourtMember>();
        public readonly List<CK3CourtMember> Courtiers = new List<CK3CourtMember>();
        public CK3CourtEvent ActiveEvent;
        public readonly List<CK3CourtDecreeRecord> DecreeLog = new List<CK3CourtDecreeRecord>();
    }

    /// <summary>
    /// Pure C# CK3-style Royal Court Event & Throne-Room Ruling Engine.
    /// Reads live EmpireWorld treasury, grain/wood stockpiles, stability, bordering realms,
    /// dominant schools, and living nobles/officials to stage realistic throne-room audiences.
    /// Supports both direct player rulings and autonomous AI Lord watching ("自动观朝").
    /// </summary>
    public static class CK3CourtEventEngine
    {
        static readonly uint[] CivilCourtierRobes = { 0x2F4E70u, 0x3A6658u, 0x5B4A74u, 0x48626Eu };
        static readonly uint[] MilitaryCourtierRobes = { 0x7A322Cu, 0x6E4234u, 0x5A3A36u, 0x824832u };

        public static CK3CourtSession OpenSession(EmpireWorld world, Realm realm, string architectureFamily, string cultureFamily)
        {
            if (world == null || realm == null || !realm.Alive) return null;
            var capital = realm.Capital != null && realm.Capital.Alive
                ? realm.Capital
                : (realm.Cities.Count > 0 ? realm.Cities[0] : null);
            var ruler = realm.Ruler != null && realm.Ruler.Alive ? realm.Ruler : capital?.Leader;

            var session = new CK3CourtSession
            {
                RealmId = realm.Id,
                RealmName = realm.Name,
                CapitalCityId = capital?.Id ?? -1,
                WardrobeEra = BuildingInteriorBuilder.WardrobeEra(capital),
                RulerLikeness = ResidentLikeness.Find(world, ruler?.Id ?? -1),
                CapitalName = capital?.Name ?? realm.Name,
                ArchitectureFamily = string.IsNullOrEmpty(architectureFamily) ? "Huaxia" : architectureFamily,
                CultureFamily = string.IsNullOrEmpty(cultureFamily) ? "Huaxia" : cultureFamily,
                RulerPersonId = ruler?.Id ?? -1,
                RulerName = ruler != null ? ruler.Name : (realm.Name + "执政"),
                RulerTitle = ResolveRulerTitle(realm),
                RulerFemale = ruler?.Sex == Sex.Female,
                RulerAge = ruler != null ? Math.Max(16, world.AgeOf(ruler)) : 36
            };

            session.GuardSeat=capital;
            session.RefreshGuards();
            PopulateCourtRoster(world, realm, capital, ruler, session);
            foreach (var member in session.RoyalAttendants)
                member.Likeness = ResidentLikeness.Find(world, member.PersonId);
            foreach (var member in session.Courtiers)
                member.Likeness = ResidentLikeness.Find(world, member.PersonId);
            SyncRealmMetrics(world, realm, capital, session);
            session.ActiveEvent = GenerateNextEvent(world, realm, capital, session);
            return session;
        }

        public static void SyncRealmMetrics(EmpireWorld world, Realm realm, City capital, CK3CourtSession session)
        {
            if (world == null || realm == null || session == null) return;
            var ra = world.Ledger?.Realm(realm.Id);
            var ca = capital != null ? world.Ledger?.City(capital.Id) : null;
            session.Treasury = ra?.Treasury ?? 0;
            session.Legitimacy = ra?.Legitimacy ?? 70;
            session.CapitalStability = ca?.Stability ?? 65f;

            if (world.Map != null && capital != null)
            {
                var stock = FlatHarvestResources.Of(world.Map).CityStock(capital.Id);
                if (stock != null)
                {
                    session.CapitalGrain = stock.Grain;
                    session.CapitalWood = stock.Wood;
                }
            }

            int pop = realm.PopulationCount();
            int renown = realm.GetRenown();
            int bureaus = 0;
            if (world.AW3?.Court?.Bureaus != null)
                foreach (var b in world.AW3.Court.Bureaus.Values)
                    if (b != null && b.RealmId == realm.Id) bureaus++;
            int rawGrandeur = 24 + Math.Min(28, pop / 45) + Math.Min(20, renown / 25)
                + Math.Min(14, bureaus * 4) + Math.Min(14, (int)(session.CapitalStability * 0.14f));
            session.Grandeur = Math.Max(15, Math.Min(100, rawGrandeur));
        }

        /// <summary>
        /// Evaluates which choice the Lord would autonomously make given the realm's current
        /// treasury, grain reserves, stability, and ruler temperament (for CK3 Watch Mode).
        /// </summary>
        public static int PickLordAutoChoice(EmpireWorld world, CK3CourtSession session)
        {
            if (session?.ActiveEvent == null || session.ActiveEvent.Choices.Count == 0) return 0;
            var choices = session.ActiveEvent.Choices;
            int bestIdx = 0;
            float bestScore = float.NegativeInfinity;

            // Deterministic temperament from Ruler ID so different monarchs have distinct styles!
            int traitHash = Math.Abs(session.RulerPersonId * 73 + session.RealmId * 19 + session.EventCursor * 11);
            bool benevolent = (traitHash % 3) == 0;
            bool thrifty = (traitHash % 3) == 1;

            for (int i = 0; i < choices.Count; i++)
            {
                var c = choices[i];
                float score = 0f;
                // Prioritize stabilizing realm when stability is low
                if (session.CapitalStability < 58f) score += c.StabilityDelta * 2.4f;
                else score += c.StabilityDelta * 1.1f;

                // Protect treasury if low or thrifty
                if (session.Treasury < 40 && c.TreasuryDelta < 0) score -= 22f;
                score += c.TreasuryDelta * (thrifty ? 0.45f : 0.16f);

                // Value legitimacy & renown
                score += c.LegitimacyDelta * 1.4f + c.RenownDelta * 0.7f;
                score += c.GrainDelta * (session.CapitalGrain < 16 ? 1.4f : 0.35f);
                score += c.WoodDelta * 0.25f;
                score -= c.CorruptionDelta * 90f;

                if (benevolent && !c.HarshTone) score += 8f;
                if (!benevolent && !thrifty && c.HarshTone) score += 6f;

                // Tie-breaker variety across events
                score += ((traitHash + i * 17) % 7) * 0.4f;
                if (score > bestScore) { bestScore = score; bestIdx = i; }
            }
            return bestIdx;
        }

        public static CK3CourtDecreeRecord ResolveChoice(EmpireWorld world, CK3CourtSession session, int choiceIndex, bool byAutoLord)
        {
            if (world == null || session?.ActiveEvent == null) return null;
            if (choiceIndex < 0 || choiceIndex >= session.ActiveEvent.Choices.Count) return null;
            var realm = session.RealmId >= 0 && session.RealmId < world.Realms.Count ? world.Realms[session.RealmId] : null;
            var capital = session.CapitalCityId >= 0 && session.CapitalCityId < world.Cities.Count ? world.Cities[session.CapitalCityId] : realm?.Capital;
            var ev = session.ActiveEvent;
            var ch = ev.Choices[choiceIndex];

            // Mutate REAL EmpireWorld ledgers, stockpiles, and renown!
            if (realm != null && realm.Alive)
            {
                var ra = world.Ledger?.Realm(realm.Id);
                if (ra != null)
                {
                    ra.Treasury = Math.Max(0, ra.Treasury + ch.TreasuryDelta);
                    ra.Legitimacy = Math.Max(0, Math.Min(100, ra.Legitimacy + ch.LegitimacyDelta));
                    ra.Corruption = Math.Max(0f, Math.Min(1f, ra.Corruption + ch.CorruptionDelta));
                }
                if (capital != null && capital.Alive)
                {
                    var ca = world.Ledger?.City(capital.Id);
                    if (ca != null)
                        ca.Stability = Math.Max(5f, Math.Min(100f, ca.Stability + ch.StabilityDelta));

                    if (world.Map != null && (ch.GrainDelta != 0 || ch.WoodDelta != 0))
                    {
                        var stock = FlatHarvestResources.Of(world.Map).CityStock(capital.Id);
                        if (stock != null)
                        {
                            stock.Grain = Math.Max(0, stock.Grain + ch.GrainDelta);
                            stock.Wood = Math.Max(0, stock.Wood + ch.WoodDelta);
                        }
                    }
                }
                if (ch.RenownDelta != 0 && realm.Ruler != null && realm.Ruler.Alive)
                    realm.Ruler.AddRenown(ch.RenownDelta);

                AW3ChronicleBridge.RecordRealmEvent(world, realm, PolityEventCategory.Dynasty,
                    $"御前朝会「{ev.Title}」：{session.RulerName}裁决「{ch.Label}」（{ch.EffectSummary}）。",
                    postToNews: false, targetPersonId: ev.PetitionerPersonId);
            }

            var rec = new CK3CourtDecreeRecord
            {
                SequenceId = ev.SequenceId,
                Year = world.Year,
                Month = world.Month,
                EventTitle = ev.Title,
                PetitionerName = $"{ev.PetitionerTitle} {ev.PetitionerName}",
                ChosenLabel = ch.Label,
                DecreeSpeech = ch.DecreeSpeech,
                EffectSummary = ch.EffectSummary,
                AutoRuledByLord = byAutoLord
            };
            session.DecreeLog.Insert(0, rec);
            if (session.DecreeLog.Count > 12) session.DecreeLog.RemoveAt(session.DecreeLog.Count - 1);
            session.EventsResolved++;

            if (realm != null) SyncRealmMetrics(world, realm, capital, session);
            return rec;
        }

        public static CK3CourtEvent AdvanceToNextEvent(EmpireWorld world, CK3CourtSession session)
        {
            if (world == null || session == null) return null;
            var realm = session.RealmId >= 0 && session.RealmId < world.Realms.Count ? world.Realms[session.RealmId] : null;
            var capital = session.CapitalCityId >= 0 && session.CapitalCityId < world.Cities.Count ? world.Cities[session.CapitalCityId] : realm?.Capital;
            if (realm == null || !realm.Alive) return null;
            SyncRealmMetrics(world, realm, capital, session);
            session.ActiveEvent = GenerateNextEvent(world, realm, capital, session);
            return session.ActiveEvent;
        }

        static void PopulateCourtRoster(EmpireWorld world, Realm realm, City capital, Person ruler, CK3CourtSession session)
        {
            session.RoyalAttendants.Clear();
            session.Courtiers.Clear();
            var used = new HashSet<int>();
            if (ruler != null) used.Add(ruler.Id);

            // 1. Royal Attendants flanking the Throne Dais (Spouse, Harem Consorts, Crown Prince/Children)
            if (ruler != null)
            {
                if (ruler.Spouse != null && ruler.Spouse.Alive && used.Add(ruler.Spouse.Id))
                {
                    session.RoyalAttendants.Add(new CK3CourtMember
                    {
                        PersonId = ruler.Spouse.Id,
                        Name = ruler.Spouse.Name,
                        Title = ruler.Spouse.Sex == Sex.Female ? "王后" : "王夫",
                        Female = ruler.Spouse.Sex == Sex.Female,
                        Age = Math.Max(16, world.AgeOf(ruler.Spouse)),
                        IsRoyalFamily = true,
                        RobeRgb = 0xB83E38u,
                        AccentRgb = 0xEAC664u
                    });
                }
                if (ruler.Children != null)
                {
                    for (int i = 0; i < ruler.Children.Count && session.RoyalAttendants.Count < 3; i++)
                    {
                        var ch = ruler.Children[i];
                        if (ch == null || !ch.Alive || !used.Add(ch.Id)) continue;
                        session.RoyalAttendants.Add(new CK3CourtMember
                        {
                            PersonId = ch.Id,
                            Name = ch.Name,
                            Title = ch.Sex == Sex.Female ? "公主" : "世子",
                            Female = ch.Sex == Sex.Female,
                            Age = Math.Max(4, world.AgeOf(ch)),
                            IsRoyalFamily = true,
                            RobeRgb = 0x9E3840u,
                            AccentRgb = 0xE6C260u
                        });
                    }
                }
            }

            // 2. Real Court Ministers & Bureau Officials from AW3 Court + Realm Living
            int cIdx = 0;
            if (world.AW3?.Court?.Careers != null)
            {
                foreach (var kv in world.AW3.Court.Careers)
                {
                    if (session.Courtiers.Count >= 6) break;
                    var c = kv.Value;
                    if (c == null || !c.Active || c.RealmId != realm.Id) continue;
                    if (c.PersonId < 0 || c.PersonId >= world.People.Count || !used.Add(c.PersonId)) continue;
                    var p = world.People[c.PersonId];
                    if (p == null || !p.Alive) continue;
                    bool mil = c.Track == AW3CareerTrack.Military;
                    session.Courtiers.Add(new CK3CourtMember
                    {
                        PersonId = p.Id,
                        Name = p.Name,
                        Title = string.IsNullOrEmpty(c.CurrentOfficeTitle) ? (mil ? "禁军将领" : "朝议大夫") : c.CurrentOfficeTitle,
                        Female = p.Sex == Sex.Female,
                        Age = Math.Max(18, world.AgeOf(p)),
                        IsMilitary = mil,
                        RobeRgb = mil ? MilitaryCourtierRobes[cIdx % MilitaryCourtierRobes.Length] : CivilCourtierRobes[cIdx % CivilCourtierRobes.Length],
                        AccentRgb = 0xD4B26Au
                    });
                    cIdx++;
                }
            }

            if (world.Living != null)
            {
                for (int i = 0; i < world.Living.Count && session.Courtiers.Count < 6; i++)
                {
                    var p = world.Living[i];
                    if (p == null || !p.Alive || p.Realm != realm || !p.IsAdult() || !used.Add(p.Id)) continue;
                    session.Courtiers.Add(new CK3CourtMember
                    {
                        PersonId = p.Id,
                        Name = p.Name,
                        Title = p.IsCityLeader() ? $"{p.City.Name}城守" : "文馆议郎",
                        Female = p.Sex == Sex.Female,
                        Age = Math.Max(18, world.AgeOf(p)),
                        RobeRgb = CivilCourtierRobes[cIdx % CivilCourtierRobes.Length],
                        AccentRgb = 0xCBA864u
                    });
                    cIdx++;
                }
            }

            // Guarantee a dignified full court lineup (at least 4 courtiers) even on day 1 of a fresh world
            string[] fallbackNames = { "沈清河", "韩镇岳", "杜景文", "萧破虏" };
            string[] fallbackTitles = { "户部尚书", "记事官", "礼部侍郎", "文馆议郎" };
            while (session.Courtiers.Count < 4)
            {
                int idx = session.Courtiers.Count;
                session.Courtiers.Add(new CK3CourtMember
                {
                    PersonId = -1,
                    Name = fallbackNames[idx],
                    Title = fallbackTitles[idx],
                    Age = 32 + idx * 5,
                    RobeRgb = CivilCourtierRobes[idx % CivilCourtierRobes.Length],
                    AccentRgb = 0xD2AF64u
                });
            }
        }

        static CK3CourtEvent GenerateNextEvent(EmpireWorld world, Realm realm, City capital, CK3CourtSession session)
        {
            int seq = ++session.EventCursor;
            var kind = ChooseEventKind(world, realm, session, seq);

            // Pick a real living petitioner (courtier, city official, foreign envoy, or scholar)
            CK3CourtMember pet = session.Courtiers.Count > 0 ? session.Courtiers[(seq - 1) % session.Courtiers.Count] : null;
            CK3CourtMember opp = session.Courtiers.Count > 1 ? session.Courtiers[seq % session.Courtiers.Count] : null;
            string pName = pet?.Name ?? "李敬之";
            int pId = pet?.PersonId ?? -1;
            bool pFem = pet?.Female ?? false;
            string capName = capital?.Name ?? realm.Name;
            string foreignName = PickForeignRealmName(world, realm);
            string schoolName = PickLeadingSchoolName(world, realm);

            var ev = new CK3CourtEvent
            {
                SequenceId = seq,
                Kind = kind,
                PetitionerPersonId = pId,
                PetitionerName = pName,
                PetitionerFemale = pFem
            };

            switch (kind)
            {
                case CK3CourtEventKind.RoadAndTariffDispute:
                    ev.CategoryBadge = "商政与官道";
                    ev.Title = "城际修路与关津商税之争";
                    ev.PetitionerTitle = "商行总董";
                    ev.PetitionerRobeRgb = 0x7A5C38u;
                    ev.HasCounterPetitioner = true;
                    ev.CounterName = opp?.Name ?? "杜主簿";
                    ev.CounterTitle = "度支主簿";
                    ev.CounterRobeRgb = 0x355476u;
                    ev.Narrative = $"{capName}与周边城村正铺设官道，商队请求减免关津抽税以兴贸易；度支官吏则称国库吃紧，力主加征商税补贴筑路民夫工钱。";
                    ev.PetitionerSpeech = $"启禀{session.RulerTitle}！新道既通，商旅往来渐盛，若关津抽税过重，各村商队必望而却步，恳请恩准减税通商！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "减免关津，官商合修官道",
                        DecreeSpeech = "传旨：减半关津商税，商行出资协办平原官道，以利万民通货！",
                        EffectSummary = "稳定 +7 · 威望 +12 · 木材 +10 · 国库 -20",
                        TreasuryDelta = -20, StabilityDelta = 7f, RenownDelta = 12, WoodDelta = 10
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "严征商税，充实王室府库",
                        DecreeSpeech = "修路养兵皆需用度，关津商税照章加征两成，悉数解送国库！",
                        EffectSummary = "国库 +45 · 稳定 -4 · 贪腐 +0.02",
                        TreasuryDelta = 45, StabilityDelta = -4f, CorruptionDelta = 0.02f, HarshTone = true
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "折中定例，按货价平征收税",
                        DecreeSpeech = "着户部核定平准税则，农粮免税、奇货薄征，两不相亏。",
                        EffectSummary = "国库 +15 · 稳定 +3 · 正统 +3",
                        TreasuryDelta = 15, StabilityDelta = 3f, LegitimacyDelta = 3
                    });
                    break;

                case CK3CourtEventKind.TaxAndFamineRelief:
                    ev.CategoryBadge = "民生与赈济";
                    ev.Title = "乡里请开官仓平粜减赋";
                    ev.PetitionerTitle = "乡老代表";
                    ev.PetitionerRobeRgb = 0x5C6B4Eu;
                    ev.Narrative = $"{capName}近郊农庄呈报收成不均，乡民担忧冬春粮价腾贵，跪伏丹陛之下恳请{session.RulerTitle}开仓平粜并宽减今年丁赋。";
                    ev.PetitionerSpeech = $"{session.RulerTitle}圣明！乡里存粮告急，若能开仓借粮并缓征秋赋，百姓感恩戴德，必竭力耕织以报国恩！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "开仓赈济，宽减本季赋税",
                        DecreeSpeech = "民为邦本！即刻开官仓平粜赈民，免除近郊本季赋役！",
                        EffectSummary = "稳定 +10 · 正统 +6 · 威望 +15 · 谷物 -8 · 国库 -25",
                        TreasuryDelta = -25, StabilityDelta = 10f, LegitimacyDelta = 6, RenownDelta = 15, GrainDelta = -8
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "命城中富绅出粮平抑市价",
                        DecreeSpeech = "着地方大族捐粮济困，朝廷赐以义民匾额，官仓留备军需。",
                        EffectSummary = "稳定 +4 · 谷物 +8 · 威望 +6 · 贪腐 -0.01",
                        StabilityDelta = 4f, GrainDelta = 8, RenownDelta = 6, CorruptionDelta = -0.01f
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "驳回请愿，严令按期纳粮",
                        DecreeSpeech = "朝廷用度浩繁，岂可轻开豁免之例？着县吏督催赋税，不得延误！",
                        EffectSummary = "国库 +35 · 谷物 +12 · 稳定 -7 · 正统 -4",
                        TreasuryDelta = 35, GrainDelta = 12, StabilityDelta = -7f, LegitimacyDelta = -4, HarshTone = true
                    });
                    break;

                case CK3CourtEventKind.NobleEstateDispute:
                    ev.CategoryBadge = "世家与法度";
                    ev.Title = "世家宗室争产当庭对簿";
                    ev.PetitionerTitle = "世家家主";
                    ev.PetitionerRobeRgb = 0x6D3E5Eu;
                    ev.HasCounterPetitioner = true;
                    ev.CounterName = opp?.Name ?? "周长史";
                    ev.CounterTitle = "旁支宗亲";
                    ev.CounterRobeRgb = 0x455E6Eu;
                    ev.Narrative = $"城中两大宗亲为一片临河沃田与盐铁作坊归属争执不休，双方各执先朝契书上殿请{session.RulerTitle}亲自裁断。";
                    ev.PetitionerSpeech = $"这片河湾田庄乃先祖随王室开疆所赐，今旁支无故侵夺，伏请{session.RulerTitle}主持公道，严惩僭越！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "依律核契，秉公均分田产",
                        DecreeSpeech = "王法无私！着刑曹勘验地界，依律均分田亩，双方永不得再起纷争！",
                        EffectSummary = "正统 +6 · 稳定 +5 · 贪腐 -0.03 · 威望 +10",
                        LegitimacyDelta = 6, StabilityDelta = 5f, CorruptionDelta = -0.03f, RenownDelta = 10
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "借案收归官田，充实王室",
                        DecreeSpeech = "既双方契书皆有疑窦，此间作坊沃田暂由内府代管，租入归公！",
                        EffectSummary = "国库 +55 · 谷物 +10 · 稳定 -5 · 威望 +5",
                        TreasuryDelta = 55, GrainDelta = 10, StabilityDelta = -5f, RenownDelta = 5, HarshTone = true
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "赐婚调解，令两家结秦晋之好",
                        DecreeSpeech = "何必伤了宗族和气？朕亲为两家作保联姻，共兴{capName}基业！".Replace("{capName}", capName),
                        EffectSummary = "稳定 +6 · 威望 +16 · 国库 -15",
                        TreasuryDelta = -15, StabilityDelta = 6f, RenownDelta = 16
                    });
                    break;

                case CK3CourtEventKind.ForeignEnvoyAudience:
                    ev.CategoryBadge = "外交使节";
                    ev.Title = $"{foreignName}使节入殿呈递国书";
                    ev.PetitionerName = $"{foreignName}正使";
                    ev.PetitionerTitle = "异邦使节";
                    ev.PetitionerRobeRgb = 0x326C64u;
                    ev.Narrative = $"邻邦{foreignName}派遣正使携方物入朝，提出互开边境互市、共护商道安宁，但言语间亦暗含夸耀国力之意。";
                    ev.PetitionerSpeech = $"奉敝国君主之命，特来致意{realm.Name}！愿两国共开边市、通商互利，不知贵国意下如何？";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "礼遇使节，签订边市通商约",
                        DecreeSpeech = "远来是客！准开边境互市，以礼相待，使两国商队岁岁通行！",
                        EffectSummary = "国库 +30 · 稳定 +4 · 木材 +8 · 威望 +12",
                        TreasuryDelta = 30, StabilityDelta = 4f, WoodDelta = 8, RenownDelta = 12
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "严辞立威，要求对方称臣纳贡",
                        DecreeSpeech = "我朝甲兵强盛、文教昌明！尔等既来朝觐，当谨守礼数、岁献方物！",
                        EffectSummary = "威望 +25 · 正统 +7 · 稳定 -3",
                        RenownDelta = 25, LegitimacyDelta = 7, StabilityDelta = -3f, HarshTone = true
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "厚赐宴席，暗探邻国虚实",
                        DecreeSpeech = "摆宴礼待使团，另着鸿胪寺细察其邦山川军备，以备不虞。",
                        EffectSummary = "正统 +3 · 稳定 +2 · 国库 -15 · 威望 +8",
                        TreasuryDelta = -15, LegitimacyDelta = 3, StabilityDelta = 2f, RenownDelta = 8
                    });
                    break;

                case CK3CourtEventKind.SchoolOrthodoxyFunding:
                    ev.CategoryBadge = "文教与学派";
                    ev.Title = $"{schoolName}大儒奏请扩建学院";
                    ev.PetitionerTitle = "书院山长";
                    ev.PetitionerRobeRgb = 0x3B6656u;
                    ev.Narrative = $"{schoolName}一脉学者近日在{capName}书院大辩中声势日隆，山长上殿奏请拨款扩建讲堂藏书楼，广招天下游学之士。";
                    ev.PetitionerSpeech = $"学脉兴则邦国兴！如今四方游学士子云集{capName}，恳请{session.RulerTitle}拨付工料，扩建学院并钦定正学！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "敕封正学，拨银扩建书院",
                        DecreeSpeech = "准奏！拨内帑与木材扩修书院讲堂，礼聘天下鸿儒开坛论道！",
                        EffectSummary = "正统 +8 · 威望 +18 · 稳定 +5 · 国库 -30 · 木材 -6",
                        TreasuryDelta = -30, WoodDelta = -6, LegitimacyDelta = 8, RenownDelta = 18, StabilityDelta = 5f
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "兼收百家，诏准各派自由辩难",
                        DecreeSpeech = "真理愈辩愈明！朕不独尊一脉，诸子百家皆可在学院公开论战！",
                        EffectSummary = "稳定 +6 · 威望 +14 · 贪腐 -0.02",
                        StabilityDelta = 6f, RenownDelta = 14, CorruptionDelta = -0.02f
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "暂缓兴学，优先充实农战储备",
                        DecreeSpeech = "眼下当务之急乃富国强兵，书院扩建待来岁丰登再议。",
                        EffectSummary = "国库 +15 · 谷物 +8 · 威望 -4",
                        TreasuryDelta = 15, GrainDelta = 8, RenownDelta = -4, HarshTone = true
                    });
                    break;

                case CK3CourtEventKind.MilitaryFrontierAlert:
                    ev.CategoryBadge = "军务与边防";
                    ev.Title = "边将披甲请饷加固城防炮位";
                    ev.PetitionerTitle = "镇边都尉";
                    ev.PetitionerRobeRgb = 0x82342Cu;
                    ev.Narrative = $"戍边将领入殿禀报：城防器械与守军甲胄亟待整修，请求增拨军饷、采办木石以加固城垛与火炮装填阵地。";
                    ev.PetitionerSpeech = $"末将请命！未雨绸缪方保社稷无虞，恳请拨付军费修缮城垣、演练守军出城突围战法！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "批复军饷，大举整军备战",
                        DecreeSpeech = "军国大事岂容懈怠！即刻拨银发粮，严整城防与炮兵战阵！",
                        EffectSummary = "威望 +16 · 稳定 +6 · 正统 +4 · 国库 -35",
                        TreasuryDelta = -35, RenownDelta = 16, StabilityDelta = 6f, LegitimacyDelta = 4
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "推行军屯，令戍卒农隙自给",
                        DecreeSpeech = "战时执戈、闲时荷锄！准划边地推行军屯，既省军费又充仓廪！",
                        EffectSummary = "谷物 +14 · 木材 +8 · 稳定 +3",
                        GrainDelta = 14, WoodDelta = 8, StabilityDelta = 3f
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "严查军籍空饷，整肃兵曹",
                        DecreeSpeech = "先遣御史核查兵册粮饷，杜绝吃空饷之弊，再议增拨！",
                        EffectSummary = "贪腐 -0.04 · 国库 +25 · 稳定 -2 · 正统 +4",
                        CorruptionDelta = -0.04f, TreasuryDelta = 25, StabilityDelta = -2f, LegitimacyDelta = 4, HarshTone = true
                    });
                    break;

                default:
                    ev.CategoryBadge = "宫廷盛事";
                    ev.Title = "异域巧匠献技与御前盛筵";
                    ev.PetitionerTitle = "将作巧匠";
                    ev.PetitionerRobeRgb = 0x8C6234u;
                    ev.Narrative = $"一位游历诸国的巧匠入殿献上精巧水转浑仪与新式车轴图纸，百官亦建言借此祥瑞举办宫廷盛筵，彰显{realm.Name}气度。";
                    ev.PetitionerSpeech = $"草民愿献毕生营造之术于{session.RulerTitle}！若蒙设立官营匠坊，车船筑路效率必倍增！";
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 0, Label = "重金礼聘，设立官营百工坊",
                        DecreeSpeech = "好一座奇技！赐金百两，拜为将作监大匠，传艺城中各工坊！",
                        EffectSummary = "木材 +16 · 威望 +14 · 稳定 +4 · 国库 -25",
                        WoodDelta = 16, RenownDelta = 14, StabilityDelta = 4f, TreasuryDelta = -25
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 1, Label = "大摆御宴，邀宗室百官同乐",
                        DecreeSpeech = "传膳开宴！邀王室宗亲与文武群臣共赏奇器，振奋朝堂气象！",
                        EffectSummary = "威望 +22 · 正统 +7 · 稳定 +6 · 国库 -35 · 谷物 -6",
                        RenownDelta = 22, LegitimacyDelta = 7, StabilityDelta = 6f, TreasuryDelta = -35, GrainDelta = -6
                    });
                    ev.Choices.Add(new CK3CourtChoice
                    {
                        Index = 2, Label = "嘉奖其志，尚俭不兴奢宴",
                        DecreeSpeech = "朕崇尚节俭，赐帛嘉勉即可，令其入工坊实干惠民。",
                        EffectSummary = "正统 +5 · 贪腐 -0.02 · 木材 +6",
                        LegitimacyDelta = 5, CorruptionDelta = -0.02f, WoodDelta = 6
                    });
                    break;
            }

            // Some events replace the selected courtier with a foreign envoy.
            if (ev.PetitionerName == pet?.Name) ev.PetitionerLikeness = pet?.Likeness;
            if (ev.HasCounterPetitioner && ev.CounterName == opp?.Name) ev.CounterLikeness = opp?.Likeness;
            return ev;
        }

        static CK3CourtEventKind ChooseEventKind(EmpireWorld world, Realm realm, CK3CourtSession session, int seq)
        {
            // Weight first event toward real live realm pressure, then rotate smoothly through all 7 kinds without repeating!
            if (seq == 1)
            {
                if (session.CapitalGrain < 12) return CK3CourtEventKind.TaxAndFamineRelief;
                if (session.CapitalStability < 52f) return CK3CourtEventKind.NobleEstateDispute;
                return CK3CourtEventKind.RoadAndTariffDispute;
            }
            int idx = (seq - 1 + Math.Abs(realm.Id * 3)) % 7;
            if (session.ActiveEvent != null && idx == (int)session.ActiveEvent.Kind)
                idx = (idx + 1) % 7;
            return (CK3CourtEventKind)idx;
        }

        static string ResolveRulerTitle(Realm realm)
        {
            if (realm == null) return "领主";
            int cities = realm.Cities.Count;
            if (cities >= 5) return "皇帝";
            if (cities >= 2) return "国王";
            return "领主";
        }

        static string PickForeignRealmName(EmpireWorld world, Realm realm)
        {
            if (world?.LiveRealms != null)
                for (int i = 0; i < world.LiveRealms.Count; i++)
                    if (world.LiveRealms[i] != null && world.LiveRealms[i].Alive && world.LiveRealms[i] != realm)
                        return world.LiveRealms[i].Name;
            return "远邦诸侯";
        }

        static string PickLeadingSchoolName(EmpireWorld world, Realm realm)
        {
            if (world?.AW3?.Schools?.RealmSnapshots != null && world.AW3.Schools.RealmSnapshots.TryGetValue(realm.Id, out var rs) && rs != null)
            {
                if (!string.IsNullOrEmpty(rs.StateReligionName)) return rs.StateReligionName;
                if (!string.IsNullOrEmpty(rs.DominantSchoolId))
                {
                    var list = AW3SchoolCatalog.Schools;
                    for (int i = 0; i < list.Count; i++)
                        if (list[i].Id == rs.DominantSchoolId && !string.IsNullOrEmpty(list[i].Name)) return list[i].Name;
                }
            }
            return "正统国学";
        }
    }
}
