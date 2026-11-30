using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    public sealed class WikiLink
    {
        public int PolityId = -1;
        public int PersonId = -1;
        public int WarId = -1;
        public string Label = "";
        public string Sub = "";
        public uint Color;
        public bool Alive = true;
    }

    public sealed class WikiIndexEntry
    {
        public int PolityId;
        public string Name = "";
        public string CultureKey = "";
        public string CultureName = "";
        public string RegimeName = "";
        public string RulingClan = "";
        public string Lifespan = "";
        public int PeakProvinces;
        public int PeakPopulation;
        public int CurrentPopulation;
        public int CurrentProvinces;
        public int FoundedYear;
        public int DurationYears;
        public uint Color;
        public bool Alive;
    }

    public sealed class WikiIndexModel
    {
        public List<(string key, string label, int count)> CultureTabs = new List<(string, string, int)>();
        public List<WikiIndexEntry> Entries = new List<WikiIndexEntry>();
    }

    public sealed class TerritoryMilestoneTab
    {
        public string Key = "";         // "founding", "peak", "present", "before_fall"
        public string Label = "";       // e.g. "建国·极盛", "最大疆域", "现在", "灭亡前"
        public string Caption = "";     // e.g. "第 191 年 · 15 省 + 封国 8 国 21 省"
        public TerritorySnapshot Snapshot;
    }

    public sealed class WikiFactRow
    {
        public string Key = "";
        public string Value = "";
        public int LinkPolityId = -1;
        public int LinkPersonId = -1;
    }

    public sealed class WikiEraBlock
    {
        public string PeriodKey = "";
        public int RulerOrder;
        public int RulerPersonId = -1;
        public bool HasMonarch;
        public bool IsAbnormal;
        public string Heading = "";
        public string Years = "";
        public string BadgeText = "";
        public string Summary = "";
        public string Verdict = "";
        public List<WikiEventLine> Lines = new List<WikiEventLine>();
    }

    public sealed class WikiEventLine
    {
        public string YearLabel = "";
        public int Year;
        public PolityEventCategory Category = PolityEventCategory.Other;
        public string Text = "";
        public int LinkPolityId = -1;
    }

    public sealed class WikiWarItem
    {
        public int WarId;
        public string Title = "";
        public string Years = "";
        public string EnemyName = "";
        public int EnemyPolityId = -1;
        public string ResultSummary = "";
        public string DetailText = "";
        public bool Won;
        public bool IsKeyWar;
    }

    public sealed class WikiEmperorRow
    {
        public int Order;
        public int PersonId = -1;
        public string DisplayName = "";
        public string EraNote = "";
        public string ReignYears = "";
        public int DurationYears;
        public string AccessionKind = "";
        public string AccessionAge = "";
        public bool IsAbnormalAccession;
        public string EndKind = "";
        public string EndAge = "";
    }

    public sealed class WikiSection
    {
        public string Id = "";
        public int Number;
        public string Title = "";
        public string Question = "";
        public string Verdict = "";
        public List<string> Paragraphs = new List<string>();
        public List<WikiEraBlock> Eras = new List<WikiEraBlock>();
        public List<string> BulletItems = new List<string>();
        public List<WikiWarItem> Wars = new List<WikiWarItem>();
        public List<WikiFactRow> TableRows = new List<WikiFactRow>();
        public List<WikiEmperorRow> EmperorRows = new List<WikiEmperorRow>();
        public List<WikiLink> Links = new List<WikiLink>();
        public List<FlagChangeEntry> FlagChanges = new List<FlagChangeEntry>();
        public List<PopulationPoint> PopSeries = new List<PopulationPoint>();
        public bool HasTerritoryMap;
    }

    public sealed class WikiArticleModel
    {
        public int PolityId;
        public int RealmId = -1;
        public bool Traditional;
        public bool Alive;
        public uint Color;
        public int BannerIconId;
        public int BannerBackgroundId;

        public string Title = "";
        public string Subtitle = "";
        public string CultureKey = "";
        public string CultureName = "";
        public string RegimeName = "";
        public string RulingClan = "";
        public string Lifespan = "";
        public string CapitalName = "";
        public string HeadTitle = "";
        public int PeakProvinces;
        public int CurrentProvinces;
        public int PeakPopulation;
        public int WarsCount;
        public int WarsWon;
        public int WarsLost;
        public WikiLink Predecessor;
        public WikiLink Successor;

        public List<string> LeadParagraphs = new List<string>();
        public List<WikiFactRow> InfoboxFacts = new List<WikiFactRow>();
        public List<TerritoryMilestoneTab> Milestones = new List<TerritoryMilestoneTab>();
        public int DefaultMilestoneIndex;
        public string TerritorySummary = "";

        public List<WikiSection> Sections = new List<WikiSection>();
    }

    // Pure-C# encyclopedia compiler turning PolityRecord + live EmpireWorld into a structured
    // Wikipedia article with Simplified/Traditional Chinese support, smart merged map milestones,
    // clickable chapter TOC, and 6-column Emperor/Monarch chronicle table.
    public static class ChronicleCompiler
    {
        public static WikiIndexModel BuildWorldIndex(EmpireWorld w, bool traditional)
        {
            string T(string s) => ChineseScript.Format(s, traditional);
            ChronicleTracker.EnsureInitialized(w);
            var model = new WikiIndexModel();
            var cultureCounts = new Dictionary<string, (string label, int count)>(StringComparer.Ordinal);

            for (int i = 0; i < w.Chronicle.Polities.Count; i++)
            {
                var p = w.Chronicle.Polities[i];
                if (p == null) continue;
                var realm = p.RealmId >= 0 && p.RealmId < w.Realms.Count ? w.Realms[p.RealmId] : null;
                bool alive = p.Alive && realm != null && realm.Alive;
                int startY = YearOf(w, p.FoundedMonth);
                int endY = alive ? w.Year : YearOf(w, p.EndedMonth >= 0 ? p.EndedMonth : w.Month);
                int dur = Math.Max(1, endY - startY + 1);
                int curPop = alive ? realm.PopulationCount() : 0;
                int curProv = alive ? realm.Cities.Count(c => c.Alive) : 0;
                int peakProv = Math.Max(p.PeakProvinces, curProv);
                int peakPop = Math.Max(p.PeakPopulation, curPop);
                string cKey = string.IsNullOrEmpty(p.CultureName) ? "诸夏" : p.CultureName;

                if (cultureCounts.TryGetValue(cKey, out var cur)) cultureCounts[cKey] = (cur.label, cur.count + 1);
                else cultureCounts[cKey] = (T(cKey), 1);

                model.Entries.Add(new WikiIndexEntry
                {
                    PolityId = p.PolityId,
                    Name = T(string.IsNullOrEmpty(p.FullName) ? p.Name : p.FullName),
                    CultureKey = cKey,
                    CultureName = T(cKey),
                    RegimeName = T(string.IsNullOrEmpty(p.RegimeName) ? (p.IsEmpire ? "帝国" : "王国") : p.RegimeName),
                    RulingClan = T(string.IsNullOrEmpty(p.RulingClanName) ? "—" : p.RulingClanName + "氏"),
                    Lifespan = alive ? T($"第 {startY} 年至今（{dur} 年）") : T($"第 {startY}–{endY} 年（{dur} 年）"),
                    PeakProvinces = peakProv,
                    PeakPopulation = peakPop,
                    CurrentPopulation = curPop,
                    CurrentProvinces = curProv,
                    FoundedYear = startY,
                    DurationYears = dur,
                    Color = p.Color,
                    Alive = alive
                });
            }

            model.CultureTabs.Add(("", T("全览"), model.Entries.Count));
            foreach (var kv in cultureCounts.OrderByDescending(k => k.Value.count).ThenBy(k => k.Key, StringComparer.Ordinal))
                model.CultureTabs.Add((kv.Key, kv.Value.label, kv.Value.count));

            return model;
        }

        public static WikiArticleModel BuildArticle(EmpireWorld w, int polityId, bool traditional)
        {
            string T(string s) => ChineseScript.Format(s, traditional);
            ChronicleTracker.EnsureInitialized(w);
            var p = w.Chronicle.Get(polityId);
            if (p == null) return null;

            var realm = p.RealmId >= 0 && p.RealmId < w.Realms.Count ? w.Realms[p.RealmId] : null;
            bool alive = p.Alive && realm != null && realm.Alive;
            int startY = YearOf(w, p.FoundedMonth);
            int endY = alive ? w.Year : YearOf(w, p.EndedMonth >= 0 ? p.EndedMonth : w.Month);
            int spanYears = Math.Max(1, endY - startY);
            string displayName = string.IsNullOrEmpty(p.FullName) ? p.Name : p.FullName;
            string culture = string.IsNullOrEmpty(p.CultureName) ? "诸夏" : p.CultureName;
            string regime = string.IsNullOrEmpty(p.RegimeName) ? (p.IsEmpire ? "帝国" : "王国") : p.RegimeName;
            string clan = string.IsNullOrEmpty(p.RulingClanName) ? "" : p.RulingClanName + "氏";
            string headWord = p.IsRepublic ? (string.IsNullOrEmpty(p.HeadTitle) ? "元首" : p.HeadTitle) : (p.IsEmpire ? "皇帝" : "君主");

            // 1. Collect milestones & live "现在" snapshot.
            var presentSnap = alive ? TerritorySnapshot.Capture(w, realm, p.PolityId, w.Chronicle.PolityIdOfRealm) : null;
            var milestones = BuildMilestones(w, p, alive, presentSnap, traditional);
            int defaultMilestone = PickDefaultMilestone(milestones, alive);

            int curProvinces = presentSnap != null ? presentSnap.DirectProvinces : (p.BeforeFallSnapshot?.DirectProvinces ?? p.PeakProvinces);
            int peakProvinces = Math.Max(p.PeakProvinces, presentSnap?.DirectProvinces ?? 0);
            int peakYear = YearOf(w, p.PeakSnapshot != null ? p.PeakSnapshot.Month : p.PeakMonth);
            int peakPop = Math.Max(p.PeakPopulation, alive ? realm.PopulationCount() : 0);
            string capital = !string.IsNullOrEmpty(p.LastCapitalName) ? p.LastCapitalName : p.FoundingCapitalName;
            if (alive && realm.Capital != null && realm.Capital.Alive) capital = realm.Capital.Name;
            if (string.IsNullOrEmpty(capital)) capital = "未详";

            // Gather all wars involving this polity.
            var wars = CollectWars(w, p, traditional);
            int warsWon = wars.Count(x => x.Won);
            int warsLost = wars.Count(x => !x.Won && !x.ResultSummary.Contains(T("和")) && !x.ResultSummary.Contains(T("进行")));
            var keyWar = wars.OrderByDescending(x => x.IsKeyWar ? 1 : 0).FirstOrDefault();

            var art = new WikiArticleModel
            {
                PolityId = p.PolityId,
                RealmId = p.RealmId,
                Traditional = traditional,
                Alive = alive,
                Color = p.Color,
                BannerIconId = p.BannerIconId,
                BannerBackgroundId = p.BannerBackgroundId,
                Title = T(displayName),
                Subtitle = T($"出自万国史馆，{culture}{regime}史"),
                CultureKey = culture,
                CultureName = T(culture),
                RegimeName = T(regime),
                RulingClan = T(clan),
                Lifespan = T(alive ? $"第 {startY} 年至今（{spanYears} 年）" : $"第 {startY}–{endY} 年（{spanYears} 年）"),
                CapitalName = T(capital),
                HeadTitle = T(headWord),
                PeakProvinces = peakProvinces,
                CurrentProvinces = curProvinces,
                PeakPopulation = peakPop,
                WarsCount = wars.Count,
                WarsWon = warsWon,
                WarsLost = warsLost,
                Milestones = milestones,
                DefaultMilestoneIndex = defaultMilestone
            };

            // Predecessor / Successor links
            if (p.PredecessorPolityId >= 0)
            {
                var pre = w.Chronicle.Get(p.PredecessorPolityId);
                if (pre != null)
                {
                    string preClan = string.IsNullOrEmpty(pre.RulingClanName) ? "" : $"（{pre.RulingClanName}氏）";
                    art.Predecessor = new WikiLink { PolityId = pre.PolityId, Label = T(pre.Name + preClan), Color = pre.Color, Alive = pre.Alive };
                }
            }
            if (p.SuccessorPolityId >= 0)
            {
                var suc = w.Chronicle.Get(p.SuccessorPolityId);
                if (suc != null)
                {
                    string sucClan = string.IsNullOrEmpty(suc.RulingClanName) ? "" : $"（{suc.RulingClanName}氏）";
                    art.Successor = new WikiLink { PolityId = suc.PolityId, Label = T(suc.Name + sucClan), Color = suc.Color, Alive = suc.Alive };
                }
            }

            // 2. Compose 4 Wikipedia lead paragraphs (matching Screenshot 1 cadence).
            string founderName = p.Rulers.Count > 0 ? p.Rulers[0].Name : "开国之君";
            string polityFlavor = p.IsRepublic ? "共和政权" : (p.IsEmpire ? "天命王朝" : regime);
            string lifespanSentence = alive
                ? $"建立于第 {startY} 年，今仍存续，已历 {spanYears} 年"
                : $"存续于第 {startY} 年至第 {endY} 年，国祚 {spanYears} 年";
            string clanClause = string.IsNullOrEmpty(clan) ? "" : (p.IsRepublic ? $"，初由{clan}执政" : $"，由{clan}统治");
            string foundingClause = !string.IsNullOrEmpty(p.FoundingNote) && p.FoundingNote != "开国"
                ? $"第 {startY} 年，{p.FoundingNote}，定都{capital}"
                : $"第 {startY} 年，{founderName}定都{capital}立国";
            art.LeadParagraphs.Add(T($"{displayName}是{culture}文明的{polityFlavor}{clanClause}，{lifespanSentence}。{foundingClause}；共历 {Math.Max(1, p.Rulers.Count)} 位{headWord}。"));

            // Para 2: turning point, succession, disasters, fall
            int abnormalCount = p.Rulers.Count(r => r.IsAbnormalAccession);
            string succTone = abnormalCount == 0 ? "皇位传承大致平顺" : $"期间历经 {abnormalCount} 次非常规政变或废立";
            if (!p.IsEmpire) succTone = abnormalCount == 0 ? "政权传承大致平顺" : $"期间历经 {abnormalCount} 次政变与更迭";
            string disasterTone = p.Disasters.Count > 0 ? $"，期间遭遇 {p.Disasters.Count} 次较大的天灾" : "";
            string fallSentence = "";
            if (!alive)
            {
                if (art.Successor != null && !string.IsNullOrEmpty(p.FallCause))
                    fallSentence = $"第 {endY} 年，{p.FallCause}。";
                else if (!string.IsNullOrEmpty(p.FallCause))
                    fallSentence = $"第 {endY} 年，{displayName}{p.FallCause}。";
                else
                    fallSentence = $"第 {endY} 年，国祚终结。";
            }
            string arcClause = peakYear <= startY
                ? $"建国之初即达疆域最广（第 {peakYear} 年）"
                : (alive && peakYear >= endY - 1
                    ? $"自建国以来国势持续上升，第 {peakYear} 年达到迄今最广疆域"
                    : $"历史大致可以第 {peakYear} 年为界：此前国势上升，疆域在这一年达到最广；此后由盛转衰");
            art.LeadParagraphs.Add(T($"{displayName}的{arcClause}；{succTone}{disasterTone}。{fallSentence}"));

            // Para 3: territory, population, vassals
            var refSnap = alive ? presentSnap : (p.BeforeFallSnapshot ?? p.PeakSnapshot ?? p.FoundingSnapshot);
            string vassalClause = "";
            if (refSnap != null && (refSnap.VassalRealmCount > 0 || refSnap.TributaryCount > 0))
            {
                var parts = new List<string>();
                if (refSnap.VassalRealmCount > 0) parts.Add($"封国/藩镇 {refSnap.VassalRealmCount} 国");
                if (refSnap.TributaryCount > 0) parts.Add($"朝贡附庸 {refSnap.TributaryCount} 国");
                vassalClause = $"，另有 {refSnap.VassalRealmCount + refSnap.TributaryCount} 个附庸（{string.Join("、", parts)}）";
            }
            string endTerritoryPhrase = alive ? $"现领有 {curProvinces} 省" : $"灭亡前领有 {curProvinces} 省";
            art.LeadParagraphs.Add(T($"极盛时领有 {peakProvinces} 省，人口最多时约 {FormatPop(peakPop)}；{endTerritoryPhrase}{vassalClause}。"));

            // Para 4: wars, faith (backed by strongest school when AW3 schools are active), script
            var topSchoolSnap = (w?.AW3?.Schools != null && w.AW3.Schools.HasData && p.RealmId >= 0)
                ? AW3SchoolAdapter.GetRealmSnapshot(w, p.RealmId) : null;
            string effectiveRel = topSchoolSnap != null && !string.IsNullOrEmpty(topSchoolSnap.StateReligionName)
                ? topSchoolSnap.StateReligionName
                : p.ReligionName;
            string faithClause = string.IsNullOrEmpty(effectiveRel) ? "" : $"国中奉{effectiveRel}为国教、";
            string warClause = wars.Count == 0
                ? $"{displayName}立国以来尚未爆发重大对外战事。"
                : $"{displayName}一共打过 {wars.Count} 场战争，胜 {warsWon} 败 {warsLost}" + (keyWar != null ? $"，以{keyWar.Title}最为关键。" : "。");
            art.LeadParagraphs.Add(T($"{warClause}{faithClause}通用{p.ScriptName}。"));

            // Territory summary prose (under Section 4 large map, matching Screenshot 2)
            string titleClause = p.HeldTitles.Count > 0 ? $"当时持有的头衔有 {string.Join("、", p.HeldTitles.Take(4))}。" : "";
            string vassalTail = refSnap != null && (refSnap.VassalRealmCount + refSnap.TributaryCount) > 0
                ? $"本土之外另有 {refSnap.VassalRealmCount + refSnap.TributaryCount} 个附庸（封臣 {refSnap.VassalRealmCount}，朝贡 {refSnap.TributaryCount}）。"
                : "本土之外尚无直属附庸。";
            art.TerritorySummary = T($"{displayName}{(alive ? "目前" : "末年")}领有 {curProvinces} 省；极盛时（第 {peakYear} 年）达 {peakProvinces} 省，都城设在{capital}。{titleClause}{vassalTail}");

            // 3. Infobox Fact Table (matching Screenshot 1 right sidebar)
            var ctx = BuildPortedContext(w, p, realm, alive);
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("文明"), Value = T(culture) });
            if (!string.IsNullOrEmpty(clan)) art.InfoboxFacts.Add(new WikiFactRow { Key = T(p.IsRepublic ? "执政" : "王朝"), Value = T(clan) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("国祚"), Value = T(alive ? $"第 {startY} 年至今（{spanYears} 年）" : $"第 {startY}–{endY} 年（{spanYears} 年）") });
            if (!string.IsNullOrEmpty(ctx.ProclaimedText)) art.InfoboxFacts.Add(new WikiFactRow { Key = T("称帝"), Value = T(ctx.ProclaimedText) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("都城"), Value = T(capital) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("极盛"), Value = T($"{peakProvinces} 省（第 {peakYear} 年）") });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T(p.IsRepublic ? "首任元首" : (p.IsEmpire ? "开国皇帝" : "开国君主")), Value = T(founderName), LinkPersonId = p.Rulers.Count > 0 ? p.Rulers[0].PersonId : -1 });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("战争"), Value = T($"{wars.Count} 场 · 胜 {warsWon} 败 {warsLost}") });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("政体"), Value = T(regime) });
            string infoboxRel = topSchoolSnap != null && !string.IsNullOrEmpty(topSchoolSnap.StateReligionName)
                ? $"{topSchoolSnap.StateReligionName}（{AW3SchoolCatalog.SchoolName(topSchoolSnap.StateReligionSchoolId)}）"
                : (string.IsNullOrEmpty(p.ReligionName) ? "多元信仰" : p.ReligionName);
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("国教"), Value = T(infoboxRel) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("文字"), Value = T(p.ScriptName) });
            if (!alive && ctx.FallenEmpire != null)
            {
                if (!string.IsNullOrEmpty(ctx.FallenEmpire.fallen_by))
                    art.InfoboxFacts.Add(new WikiFactRow { Key = T("亡于"), Value = T(ctx.FallenEmpire.fallen_by) });
                if (!string.IsNullOrEmpty(ctx.FallenEmpire.remnant))
                    art.InfoboxFacts.Add(new WikiFactRow { Key = T("王朝余部"), Value = T(ctx.FallenEmpire.remnant) });
            }

            // 4. Build all 13 Wikipedia chapters & assign sequential TOC numbers.
            var sections = new List<WikiSection>(13);

            // Ch 1: 历史（按「君主时期 - 年份」编排；无君主时期按「年份」记录）
            sections.Add(BuildHistorySection(w, p, ctx, alive, startY, endY, peakYear, capital, T));

            // Ch 2: 天灾与饥疫
            sections.Add(BuildDisasterSection(w, p, T));

            // Ch 3: 重要战争
            sections.Add(BuildWarSection(wars, T));

            // Ch 4: 疆域与行政区划 (large interactive map!)
            sections.Add(new WikiSection
            {
                Id = "territory",
                Title = T("疆域与行政区划"),
                Question = T("建国、极盛、现在与灭亡前版图如何演进"),
                Verdict = art.TerritorySummary,
                HasTerritoryMap = true
            });

            // Ch 5: 政治体制
            sections.Add(BuildPolitySection(w, p, ctx, realm, alive, regime, T));

            // Ch 6: 外交
            sections.Add(BuildDiplomacySection(w, p, ctx, realm, alive, refSnap, T));

            // Ch 7: 军事
            sections.Add(BuildMilitarySection(w, p, ctx, realm, alive, wars, warsWon, warsLost, T));

            // Ch 8: 人口
            sections.Add(BuildPopulationSection(w, p, realm, alive, peakPop, T));

            // Ch 9: 经济
            sections.Add(BuildEconomySection(w, p, ctx, realm, alive, T));

            // Ch 10: 文化与宗教
            sections.Add(BuildCultureSection(w, p, ctx, culture, T));

            // Ch 11: 改朝换代
            sections.Add(BuildDynastySection(w, p, ctx, art, startY, endY, alive, T));

            // Ch 12: 皇帝年表 (6-column table matching Screenshot 3)
            sections.Add(BuildRulersSection(w, p, ctx, alive, headWord, T));

            // Ch 13: 参见
            sections.Add(BuildSeeAlsoSection(w, p, art, wars, refSnap, T));

            for (int i = 0; i < sections.Count; i++) sections[i].Number = i + 1;
            art.Sections = sections;
            return art;
        }

        static List<TerritoryMilestoneTab> BuildMilestones(EmpireWorld w, PolityRecord p, bool alive, TerritorySnapshot present, bool traditional)
        {
            string T(string s) => ChineseScript.Format(s, traditional);
            var list = new List<TerritoryMilestoneTab>(4);

            var founding = p.FoundingSnapshot;
            var peak = p.PeakSnapshot;
            var beforeFall = p.BeforeFallSnapshot ?? p.PreFallBuffer;

            bool sameFP = founding != null && peak != null &&
                (YearOf(w, founding.Month) == YearOf(w, peak.Month) || founding.TerritoryHash == peak.TerritoryHash);

            if (alive)
            {
                bool samePP = peak != null && present != null &&
                    (YearOf(w, peak.Month) == YearOf(w, present.Month) || peak.TerritoryHash == present.TerritoryHash);
                if (sameFP && samePP && present != null)
                {
                    list.Add(MakeTab(w, "present", T("建国·极盛·现在"), present, traditional));
                }
                else if (sameFP)
                {
                    if (peak != null) list.Add(MakeTab(w, "peak", T("建国·极盛"), peak, traditional));
                    if (present != null) list.Add(MakeTab(w, "present", T("现在"), present, traditional));
                }
                else if (samePP)
                {
                    if (founding != null) list.Add(MakeTab(w, "founding", T("建国"), founding, traditional));
                    if (present != null) list.Add(MakeTab(w, "present", T("极盛·现在"), present, traditional));
                }
                else
                {
                    if (founding != null) list.Add(MakeTab(w, "founding", T("建国"), founding, traditional));
                    if (peak != null) list.Add(MakeTab(w, "peak", T("最大疆域"), peak, traditional));
                    if (present != null) list.Add(MakeTab(w, "present", T("现在"), present, traditional));
                }
            }
            else
            {
                bool samePF = peak != null && beforeFall != null &&
                    (YearOf(w, peak.Month) == YearOf(w, beforeFall.Month) || peak.TerritoryHash == beforeFall.TerritoryHash);
                if (sameFP && samePF && beforeFall != null)
                {
                    list.Add(MakeTab(w, "before_fall", T("建国·极盛·灭亡前"), beforeFall, traditional));
                }
                else if (sameFP)
                {
                    if (peak != null) list.Add(MakeTab(w, "peak", T("建国·极盛"), peak, traditional));
                    if (beforeFall != null) list.Add(MakeTab(w, "before_fall", T("灭亡前"), beforeFall, traditional));
                }
                else if (samePF)
                {
                    if (founding != null) list.Add(MakeTab(w, "founding", T("建国"), founding, traditional));
                    if (beforeFall != null) list.Add(MakeTab(w, "before_fall", T("极盛·灭亡前"), beforeFall, traditional));
                }
                else
                {
                    if (founding != null) list.Add(MakeTab(w, "founding", T("建国"), founding, traditional));
                    if (peak != null) list.Add(MakeTab(w, "peak", T("最大疆域"), peak, traditional));
                    if (beforeFall != null) list.Add(MakeTab(w, "before_fall", T("灭亡前"), beforeFall, traditional));
                }
            }
            return list;
        }

        static TerritoryMilestoneTab MakeTab(EmpireWorld w, string key, string label, TerritorySnapshot snap, bool traditional)
        {
            string T(string s) => ChineseScript.Format(s, traditional);
            int y = YearOf(w, snap.Month);
            string cap = $"第 {y} 年 · {snap.DirectProvinces} 省";
            if (snap.VassalRealmCount > 0) cap += $" + 封国 {snap.VassalRealmCount} 国 {snap.VassalProvinces} 省";
            if (snap.TributaryCount > 0) cap += $" + 朝贡 {snap.TributaryCount} 国";
            return new TerritoryMilestoneTab { Key = key, Label = label, Caption = T(cap), Snapshot = snap };
        }

        static int PickDefaultMilestone(List<TerritoryMilestoneTab> tabs, bool alive)
        {
            if (tabs.Count == 0) return 0;
            // Prefer "最大疆域" / "建国·极盛" as opening map just like reference Screenshots 1 & 2.
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Key == "peak") return i;
            if (alive)
            {
                for (int i = 0; i < tabs.Count; i++)
                    if (tabs[i].Key == "present") return i;
            }
            return 0;
        }

        // Records national history strictly by "君主时期 - 第 X 年" when ruled by a monarch,
        // and by "第 X 年" when monarchless (interregnum, republic, or rulerless period).
        static WikiSection BuildHistorySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, bool alive, int startY, int endY, int peakYear, string capital, Func<string, string> T)
        {
            bool hasMonarchSystem = !p.IsRepublic && p.Rulers.Count > 0;
            var sec = new WikiSection
            {
                Id = "history",
                Title = T("历史"),
                Question = T(hasMonarchSystem ? "按君主时期 - 年份编年记事" : "无君主政体，按年份编年记事")
            };

            // 1. Merge PolityRecord events + disasters + wars + WorldChronicle entries into one chronological stream.
            var rawEvents = new List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)>();
            var dedupe = new HashSet<string>(StringComparer.Ordinal);

            void AddRaw(int month, int prio, PolityEventCategory cat, string text, int linkPid = -1)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                string clean = text.Trim();
                int y = YearOf(w, month);
                string key = y + "|" + clean;
                if (!dedupe.Add(key)) return;
                rawEvents.Add((month, prio, cat, clean, linkPid));
            }

            for (int i = 0; i < p.Events.Count; i++)
            {
                var ev = p.Events[i];
                AddRaw(ev.Month, 2, ev.Category, ev.Text, ev.TargetPolityId);
            }
            for (int i = 0; i < p.Disasters.Count; i++)
            {
                var d = p.Disasters[i];
                string levelWord = d.Level >= 3 ? "特大" : "";
                AddRaw(d.Month, 3, PolityEventCategory.Disaster,
                    $"{d.RegionName}{levelWord}{DisasterKindName(d.Kind)}，灾荒波及 {d.CityCount} 省。", -1);
            }
            for (int i = 0; i < w.Chronicle.Wars.Count; i++)
            {
                var ws = w.Chronicle.Wars[i];
                if (ws == null) continue;
                bool isAtt = ws.MainAttackerPolityId == p.PolityId || ws.AttackerPolityIds.Contains(p.PolityId);
                bool isDef = ws.MainDefenderPolityId == p.PolityId || ws.DefenderPolityIds.Contains(p.PolityId);
                if (!isAtt && !isDef) continue;
                string enemy = isAtt ? ws.MainDefenderName : ws.MainAttackerName;
                int enemyPid = isAtt ? ws.MainDefenderPolityId : ws.MainAttackerPolityId;
                string wname = string.IsNullOrEmpty(ws.Name) ? $"与{enemy}之战" : ws.Name;
                AddRaw(ws.StartedMonth, 2, PolityEventCategory.War, $"爆发{wname}（对手：{enemy}）。", enemyPid);
                if (ws.EndedMonth >= 0)
                {
                    bool won = (isAtt && ws.Outcome == WarOutcome.Attackers) || (isDef && ws.Outcome == WarOutcome.Defenders);
                    bool lost = (isAtt && ws.Outcome == WarOutcome.Defenders) || (isDef && ws.Outcome == WarOutcome.Attackers);
                    string res = won ? "获胜" : lost ? "战败" : "议和";
                    AddRaw(ws.EndedMonth, 4, PolityEventCategory.War, $"{wname}结束，{p.Name}{res}。", enemyPid);
                }
            }
            if (ctx != null && ctx.WorldEntries.Count > 0)
            {
                for (int i = 0; i < ctx.WorldEntries.Count; i++)
                {
                    var ce = ctx.WorldEntries[i];
                    if (ce.kind == WorldChronicle.Law && !ce.major) continue;
                    int cm = Math.Max(p.FoundedMonth, (int)Math.Floor(ce.t));
                    AddRaw(cm, 5, MapChronicleCategory(ce.kind), ce.text, -1);
                }
            }

            rawEvents.Sort((a, b) =>
            {
                int cmp = a.month.CompareTo(b.month);
                return cmp != 0 ? cmp : a.prio.CompareTo(b.prio);
            });

            // Helper to create a monarchless year-only block ("第 X 年")
            WikiEraBlock MakeYearOnlyBlock(string key, string heading, string badge, List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)> items, int fallbackStartY, int fallbackEndY)
            {
                int sy = items.Count > 0 ? YearOf(w, items[0].month) : fallbackStartY;
                int ey = items.Count > 0 ? YearOf(w, items[items.Count - 1].month) : fallbackEndY;
                var blk = new WikiEraBlock
                {
                    PeriodKey = key,
                    RulerOrder = 0,
                    RulerPersonId = -1,
                    HasMonarch = false,
                    IsAbnormal = false,
                    Heading = T(heading),
                    Years = T(sy == ey ? $"第 {sy} 年" : $"第 {sy}–{ey} 年"),
                    BadgeText = T(badge),
                    Verdict = T(items.Count > 0 ? $"此期无在位君主，按年辑录大事 {items.Count} 则。" : $"第 {sy} 年定都{capital}，按年记事。")
                };
                foreach (var it in items)
                {
                    int y = YearOf(w, it.month);
                    blk.Lines.Add(new WikiEventLine
                    {
                        YearLabel = T($"第 {y} 年"),
                        Year = y,
                        Category = it.cat,
                        Text = T(it.text),
                        LinkPolityId = it.linkPid
                    });
                }
                if (blk.Lines.Count == 0)
                {
                    blk.Lines.Add(new WikiEventLine
                    {
                        YearLabel = T($"第 {startY} 年"),
                        Year = startY,
                        Category = PolityEventCategory.Founding,
                        Text = T($"定都{capital}，{p.Name}立国。")
                    });
                }
                return blk;
            }

            // 2. Monarchless polity (Republic or zero monarchs): strictly record by Year ("第 X 年").
            if (!hasMonarchSystem)
            {
                string heading = p.IsRepublic ? "共和纪年" : "无君主时期";
                string badge = p.IsRepublic ? "无君主" : "按年记事";
                sec.Eras.Add(MakeYearOnlyBlock("no_monarch_0", heading, badge, rawEvents, startY, endY));
                sec.Verdict = T($"全史按年份辑录 {sec.Eras[0].Lines.Count} 则大事。");
                return sec;
            }

            // 3. Monarch-ruled polity: partition chronologically into Monarch Periods ("君主时期 - 第 X 年")
            //    plus any interregnum / pre-monarch gaps recorded strictly by Year ("第 X 年").
            var placed = new bool[rawEvents.Count];

            // 3a. Any events strictly before the first monarch took the throne
            var preEvents = new List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)>();
            int firstStart = p.Rulers[0].StartMonth;
            for (int i = 0; i < rawEvents.Count; i++)
            {
                if (rawEvents[i].month < firstStart)
                {
                    preEvents.Add(rawEvents[i]);
                    placed[i] = true;
                }
            }
            if (preEvents.Count > 0)
                sec.Eras.Add(MakeYearOnlyBlock("no_monarch_pre", "立朝前（无君主）", "无君主", preEvents, startY, YearOf(w, firstStart)));

            // 3b. Each monarch period in strict chronological order
            int worldEndMonth = alive ? w.Month : Math.Max(p.FoundedMonth, p.EndedMonth);
            for (int ri = 0; ri < p.Rulers.Count; ri++)
            {
                var r = p.Rulers[ri];
                int order = r.Order > 0 ? r.Order : ri + 1;
                int rStart = r.StartMonth;
                bool reigning = r.EndMonth < 0 && alive;
                int nextStart = ri + 1 < p.Rulers.Count ? p.Rulers[ri + 1].StartMonth : int.MaxValue;
                int rEnd = r.EndMonth >= 0 ? r.EndMonth : (ri + 1 < p.Rulers.Count ? nextStart : worldEndMonth);
                if (rEnd < rStart) rEnd = rStart;

                int sy = YearOf(w, rStart);
                int ey = reigning ? w.Year : YearOf(w, rEnd);
                int dur = Math.Max(1, ey - sy);
                string rulerShort = string.IsNullOrEmpty(r.Name) ? $"第 {order} 世君" : r.Name;
                string periodTitle = rulerShort + "时期";
                string dispName = !string.IsNullOrEmpty(r.TempleName) ? $"{rulerShort}（{r.TempleName}）" : rulerShort;
                string headText = string.IsNullOrEmpty(r.EraName) ? $"{dispName}时期" : $"{dispName}时期 · {r.EraName}";
                string acc = string.IsNullOrEmpty(r.AccessionKind) ? (ri == 0 ? "开国" : "继承") : r.AccessionKind;

                var block = new WikiEraBlock
                {
                    PeriodKey = "ruler_" + order,
                    RulerOrder = order,
                    RulerPersonId = r.PersonId,
                    HasMonarch = true,
                    IsAbnormal = r.IsAbnormalAccession,
                    Heading = T(headText),
                    Years = T(reigning ? $"第 {sy} 年至今（{dur} 年）" : $"第 {sy}–{ey} 年（{dur} 年）"),
                    BadgeText = T(acc)
                };

                var periodItems = new List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)>();
                var localDedupe = new HashSet<string>(StringComparer.Ordinal);

                void PushPeriodEvent(int month, int prio, PolityEventCategory cat, string text, int linkPid = -1)
                {
                    int y = YearOf(w, month);
                    string k = y + "|" + text;
                    if (!localDedupe.Add(k)) return;
                    periodItems.Add((month, prio, cat, text, linkPid));
                }

                // Collect raw events belonging to this monarch's reign
                for (int i = 0; i < rawEvents.Count; i++)
                {
                    if (placed[i]) continue;
                    int em = rawEvents[i].month;
                    bool inSpan = em >= rStart && (em < rEnd || (em == rEnd && (ri == p.Rulers.Count - 1 || rawEvents[i].cat != PolityEventCategory.Founding && rawEvents[i].cat != PolityEventCategory.Ruler)));
                    if (inSpan)
                    {
                        PushPeriodEvent(em, rawEvents[i].prio, rawEvents[i].cat, rawEvents[i].text, rawEvents[i].linkPid);
                        placed[i] = true;
                    }
                }

                // Ensure reign opening & closing milestones exist so no monarch period is ever blank!
                bool hasStartNote = periodItems.Any(x => YearOf(w, x.month) == sy && (x.cat == PolityEventCategory.Founding || x.cat == PolityEventCategory.Ruler));
                if (!hasStartNote)
                {
                    string ageNote = r.AccessionAge >= 0 ? $"，时年 {r.AccessionAge} 岁" : "";
                    string openText = ri == 0 && !string.IsNullOrEmpty(p.FoundingNote) && p.FoundingNote != "开国"
                        ? $"{p.FoundingNote}，定都{capital}{ageNote}。"
                        : $"{rulerShort}以「{acc}」即位{ageNote}。";
                    PushPeriodEvent(rStart, 0, ri == 0 ? PolityEventCategory.Founding : PolityEventCategory.Ruler, openText);
                }

                if (!reigning && r.EndMonth >= 0)
                {
                    string endKind = string.IsNullOrEmpty(r.EndKind) ? "去世" : r.EndKind;
                    bool hasEndNote = periodItems.Any(x => YearOf(w, x.month) == ey && (x.cat == PolityEventCategory.Fall || x.text.Contains(endKind) || x.text.Contains("驾崩") || x.text.Contains("去世")));
                    if (!hasEndNote)
                    {
                        string ageTail = r.EndAge >= 0 ? $"，终年 {r.EndAge} 岁" : "";
                        PushPeriodEvent(rEnd, 9, PolityEventCategory.Ruler, $"{rulerShort}{endKind}{ageTail}。");
                    }
                }

                periodItems.Sort((a, b) =>
                {
                    int cmp = a.month.CompareTo(b.month);
                    return cmp != 0 ? cmp : a.prio.CompareTo(b.prio);
                });

                int warsInReign = 0, disastersInReign = 0;
                foreach (var it in periodItems)
                {
                    int y = YearOf(w, it.month);
                    if (it.cat == PolityEventCategory.War) warsInReign++;
                    if (it.cat == PolityEventCategory.Disaster) disastersInReign++;
                    block.Lines.Add(new WikiEventLine
                    {
                        YearLabel = T($"{periodTitle} - 第 {y} 年"),
                        Year = y,
                        Category = it.cat,
                        Text = T(it.text),
                        LinkPolityId = it.linkPid
                    });
                }

                // Crisp orange verdict per docs/design/ui-style.md §1.5
                if (r.IsAbnormalAccession)
                    block.Verdict = T($"非常规即位（{acc}），在位 {dur} 年" + (reigning ? "，现仍在位。" : $"，终以{r.EndKind}告终。"));
                else if (peakYear >= sy && peakYear <= ey && r.MaxCities > 0)
                    block.Verdict = T($"在位 {dur} 年，国势达于极盛（领 {Math.Max(r.MaxCities, p.PeakProvinces)} 省）" + (disastersInReign > 0 ? $"，期间历 {disastersInReign} 次天灾。" : "。"));
                else if (reigning)
                    block.Verdict = T($"今仍在位（已历 {dur} 年），政局尚稳。");
                else
                    block.Verdict = T($"在位 {dur} 年" + (warsInReign > 0 ? "，期间屡兴兵戈" : "，朝局大致平稳") + (disastersInReign > 0 ? $"，遭遇 {disastersInReign} 次天灾。" : "。"));

                sec.Eras.Add(block);

                // 3c. Interregnum / monarchless gap between this ruler and the next -> pure Year format ("第 X 年")
                if (r.EndMonth >= 0 && ri + 1 < p.Rulers.Count && nextStart > r.EndMonth + 12)
                {
                    var gapItems = new List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)>();
                    for (int i = 0; i < rawEvents.Count; i++)
                    {
                        if (placed[i]) continue;
                        if (rawEvents[i].month > r.EndMonth && rawEvents[i].month < nextStart)
                        {
                            gapItems.Add(rawEvents[i]);
                            placed[i] = true;
                        }
                    }
                    if (gapItems.Count > 0)
                        sec.Eras.Add(MakeYearOnlyBlock("interregnum_" + ri, "空位时期（无君主）", "无君主", gapItems, YearOf(w, r.EndMonth), YearOf(w, nextStart)));
                }
            }

            // 3d. Any unplaced trailing events after the last monarch -> pure Year format ("第 X 年")
            var postEvents = new List<(int month, int prio, PolityEventCategory cat, string text, int linkPid)>();
            for (int i = 0; i < rawEvents.Count; i++)
            {
                if (!placed[i]) { postEvents.Add(rawEvents[i]); placed[i] = true; }
            }
            if (postEvents.Count > 0)
                sec.Eras.Add(MakeYearOnlyBlock("no_monarch_post", "末年无君主时期", "无君主", postEvents, endY, endY));

            int monarchPeriods = sec.Eras.Count(e => e.HasMonarch);
            int totalEntries = sec.Eras.Sum(e => e.Lines.Count);
            sec.Verdict = T($"全朝分 {monarchPeriods} 个君主时期，共辑录编年大事 {totalEntries} 则。");
            return sec;
        }

        static WikiSection BuildDisasterSection(EmpireWorld w, PolityRecord p, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "disasters", Title = T("天灾与饥疫"), Question = T("历年重大灾荒与波及范围") };
            if (p.Disasters.Count == 0)
            {
                sec.Paragraphs.Add(T("史载存续期间未见特大天灾与大规模饥疫。"));
                sec.Verdict = T("全朝风调雨顺，未见特大灾异。");
                return sec;
            }
            foreach (var d in p.Disasters)
            {
                int y = YearOf(w, d.Month);
                string prefix = string.IsNullOrEmpty(d.RulerName) ? $"第 {y} 年" : $"{d.RulerName}时期 - 第 {y} 年";
                string levelWord = d.Level >= 3 ? "特大" : "";
                sec.BulletItems.Add(T($"{prefix}：{d.RegionName}{levelWord}{DisasterKindName(d.Kind)}，灾荒波及 {d.CityCount} 省。"));
            }
            sec.Verdict = T($"累计载录较大天灾 {p.Disasters.Count} 次，最重一次波及 {p.Disasters.Max(x => x.CityCount)} 省。");
            return sec;
        }

        static WikiSection BuildWarSection(List<WikiWarItem> wars, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "wars", Title = T("重要战争"), Question = T("历次对外大战的胜负与得失") };
            if (wars.Count == 0)
            {
                sec.Paragraphs.Add(T("本国尚无载入史册之重大战事。"));
                sec.Verdict = T("立国以来尚无大战，边境安宁。");
                return sec;
            }
            sec.Wars.AddRange(wars);
            int won = wars.Count(x => x.Won);
            sec.Verdict = T($"共载大战 {wars.Count} 场，胜 {won} 场；点击条目下方可展开详细战损。");
            return sec;
        }

        static WikiSection BuildPolitySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, Realm realm, bool alive, string regime, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "polity", Title = T("政治体制"), Question = T("政体形态、官署朝堂、门阀与法统状态") };
            sec.TableRows.Add(new WikiFactRow { Key = T("政体类型"), Value = T(regime) });
            sec.TableRows.Add(new WikiFactRow { Key = T("国家元首"), Value = T(string.IsNullOrEmpty(p.HeadTitle) ? (p.IsEmpire ? "皇帝" : "君主") : p.HeadTitle) });

            string courtVerdict = null;
            if (ctx != null && ctx.PortedActive && alive && realm != null)
            {
                // 1. d59c1b16: Central court & provincial/city offices
                try
                {
                    if (ctx.LiveEmpire?.data?.centerOffice is { } center)
                    {
                        int coreCount = center.CoreOffices?.Count ?? 0;
                        int divCount = center.Divisions?.Count ?? 0;
                        if (coreCount + divCount > 0)
                            sec.TableRows.Add(new WikiFactRow { Key = T("中枢官署"), Value = T($"三公宰执 {coreCount} 席 · 诸部院曹 {divCount} 席") });
                        var ministers = new List<string>();
                        foreach (long oid in (center.CoreOffices ?? new List<long>()).Concat(center.Divisions ?? new List<long>()).Distinct())
                        {
                            if (!OfficeManager.Offices.TryGetValue(oid, out var off) || off == null) continue;
                            var holder = off.GetActor();
                            if (holder?.Record == null || holder.IsGone() || !holder.Alive) continue;
                            string title = off.GetName(realm);
                            ministers.Add(string.IsNullOrWhiteSpace(title) ? w.FullName(holder) : $"{title} {w.FullName(holder)}");
                            if (ministers.Count >= 4) break;
                        }
                        if (ministers.Count > 0)
                            sec.TableRows.Add(new WikiFactRow { Key = T("当朝重臣"), Value = T(string.Join("、", ministers)) });
                    }
                    int liveCities = 0, cityOffices = 0, staffedCities = 0;
                    foreach (var c in realm.Cities)
                    {
                        if (!c.Alive) continue;
                        liveCities++;
                        long coid = c.GetOfficeID();
                        if (coid >= 0 && OfficeManager.Offices.TryGetValue(coid, out var co) && co != null)
                        {
                            cityOffices++;
                            var gov = co.GetActor();
                            if (gov?.Record != null && !gov.IsGone() && gov.Alive) staffedCities++;
                        }
                    }
                    long roid = realm.GetOfficeID();
                    bool hasRealmOffice = roid >= 0 && OfficeManager.Offices.ContainsKey(roid);
                    if (hasRealmOffice || cityOffices > 0)
                        sec.TableRows.Add(new WikiFactRow { Key = T("地方官署"), Value = T($"{cityOffices}/{Math.Max(1, liveCities)} 省设署（在任主官 {staffedCities} 人）") });
                }
                catch { }

                // 2. eccc31be: Gentry clans (官·田·商三足) & court grip (门阀把持与恩荫补官)
                try
                {
                    var gentry = ctx.LiveEmpire != null
                        ? GentrySystem.Of(ctx.LiveEmpire)
                        : realm.Cities.Where(c => c.Alive).SelectMany(GentrySystem.SeatedIn).Distinct().OrderByDescending(GentrySystem.Pedigree).ToList();
                    if (gentry != null && gentry.Count > 0)
                    {
                        var top = gentry[0];
                        var (legOff, legLand, legWealth) = GentrySystem.Legs(top);
                        string topDesc = $"{GentrySystem.JunWang(top)}（{GentrySystem.GradeName(top)} · 官{legOff:0}/田{legLand:0}/商{legWealth:0}）";
                        sec.TableRows.Add(new WikiFactRow { Key = T("国内世家"), Value = T($"{gentry.Count} 族 · 首望 {topDesc}") });
                    }
                    if (ctx.LiveEmpire != null)
                    {
                        var pic = GentrySystem.Picture(ctx.LiveEmpire);
                        int gripLv = GentrySystem.GripLevel(ctx.LiveEmpire);
                        string gripWord = gripLv >= 2 ? "门阀专权" : gripLv == 1 ? "门阀势盛" : "皇权尚固";
                        if (pic.seats > 0)
                        {
                            sec.TableRows.Add(new WikiFactRow { Key = T("中枢门阀"), Value = T($"占中枢 {pic.gentrySeats}/{pic.seats} 席 · {gripWord}") });
                            if (gripLv >= 2) courtVerdict = "世家大族把持中枢奏议，皇权旁落，须防门阀专擅。";
                        }
                    }
                    float mono = GentrySystem.Monopoly(realm);
                    if (mono >= 0.05f)
                        sec.TableRows.Add(new WikiFactRow { Key = T("仕途门第占比"), Value = T($"恩荫与门第补官约 {(mono * 100f):F0}%") });
                }
                catch { }
            }

            // AW3 Phase 1B: Enrich Section 5 (政治体制) with Nine-Rank Official Careers, Civil Exams, Bureaus & Harem.
            if (w?.AW3?.Court != null && w.AW3.Court.HasData && p.RealmId >= 0)
            {
                var cSnap = AW3CourtAdapter.GetRealmSnapshot(w, p.RealmId);
                var exams = AW3CourtAdapter.GetExamSessions(w, p.RealmId, limit: 6);
                var harem = AW3CourtAdapter.GetHaremSeats(w, p.RealmId, activeOnly: true);
                if (cSnap != null)
                {
                    sec.TableRows.Add(new WikiFactRow
                    {
                        Key = T("官品与中枢"),
                        Value = T($"在任官员 {cSnap.ActiveOfficials} 人（中枢 {cSnap.CentralFilled}/{cSnap.CentralSlots} 席 · 候补 {cSnap.WaitingReserveCount} 人）")
                    });
                    sec.TableRows.Add(new WikiFactRow
                    {
                        Key = T("民州与军府"),
                        Value = T($"民州 {cSnap.CivilPrefectures} 署 · 军府 {cSnap.MilitaryCommanderies} 镇（平均署效 {cSnap.AvgBureauEfficiency:0}%）")
                    });
                    string modeWord = cSnap.ExamMode == AW3ExamMode.Imperial ? "三阶殿试科举" : "诸侯贡举";
                    string lastTop = exams.Count > 0 && exams[0].TopLaureates.Count > 0
                        ? $"，近科{exams[0].TopLaureates[0].HonorTitle} {exams[0].TopLaureates[0].PersonName}"
                        : "";
                    sec.TableRows.Add(new WikiFactRow
                    {
                        Key = T("科举取士"),
                        Value = T($"{modeWord} · 历开 {exams.Count} 科{lastTop}")
                    });
                    var empress = harem.FirstOrDefault(h => h.Kind == AW3HaremKind.PrincipalWife);
                    string empNote = empress != null ? $"{empress.Title} {empress.ConsortName} · " : "";
                    sec.TableRows.Add(new WikiFactRow
                    {
                        Key = T("后宫位份"),
                        Value = T($"{empNote}现位妃嫔 {cSnap.ActiveConsorts}/{cSnap.ConsortCapacity} 席")
                    });
                    foreach (var ex in exams.Take(2))
                        sec.BulletItems.Add(T($"第 {ex.Year} 年：{ex.Summary}"));
                    if (string.IsNullOrEmpty(courtVerdict))
                        courtVerdict = $"行九品官制与{modeWord}，分设民州 {cSnap.CivilPrefectures} 署、军府 {cSnap.MilitaryCommanderies} 镇。";
                }
            }

            if (ctx != null)
            {
                foreach (var ce in ctx.WorldEntries.Where(e => e.kind == WorldChronicle.Court || (e.kind == WorldChronicle.Law && e.major)).Reverse().Take(5))
                    sec.BulletItems.Add(T($"第 {YearOf(w, (int)Math.Floor(ce.t))} 年：{ce.text}"));
            }

            if (alive && realm != null && realm.Id < w.Ledger.Realms.Count)
            {
                var acct = w.Ledger.Realms[realm.Id];
                sec.TableRows.Add(new WikiFactRow { Key = T("法统正统度"), Value = acct.Legitimacy + " / 100" });
                sec.TableRows.Add(new WikiFactRow { Key = T("行政腐败"), Value = (acct.Corruption * 100f).ToString("F0") + "%" });
                sec.Verdict = T(courtVerdict ?? (acct.Legitimacy < 50 ? "正统偏低，须防内乱与篡立。" : acct.Corruption > 0.35f ? "行政腐败偏高，国势渐耗。" : $"{p.Name}行{regime}，官署齐备，朝纲尚稳。"));
            }
            else
            {
                sec.Verdict = T($"{p.Name}行{regime}，{(p.IsRepublic ? "由推举或议政产生元首" : "以宗法与朝堂官制维系统治")}。");
            }
            return sec;
        }

        static WikiSection BuildDiplomacySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, Realm realm, bool alive, TerritorySnapshot refSnap, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "diplomacy", Title = T("外交"), Question = T("同盟、藩属与朝贡体系") };
            if (alive && realm != null && realm.HasAlliance())
                sec.BulletItems.Add(T($"现属同盟：{realm.Alliance.Name}（成员 {realm.Alliance.Members.Count} 国）。"));
            if (refSnap != null)
            {
                foreach (var entry in refSnap.Palette)
                {
                    if (entry.Relation == MapRelationKind.VassalFief || entry.Relation == MapRelationKind.TributaryExternal)
                    {
                        sec.Links.Add(new WikiLink
                        {
                            PolityId = entry.PolityId,
                            Label = T(entry.NameAtTime),
                            Sub = T(entry.SubRoleLabel + (entry.CityCount > 0 ? $" · {entry.CityCount} 省" : ""))
                        });
                    }
                }
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ev in p.Events.Where(e => e.Category == PolityEventCategory.Diplomacy).Take(8))
            {
                string line = $"第 {YearOf(w, ev.Month)} 年：{ev.Text}";
                if (seen.Add(line)) sec.BulletItems.Add(T(line));
            }
            if (ctx != null)
            {
                foreach (var ce in ctx.WorldEntries.Where(e => e.kind == WorldChronicle.Diplomacy).Reverse().Take(6))
                {
                    string line = $"第 {YearOf(w, (int)Math.Floor(ce.t))} 年：{ce.text}";
                    if (seen.Add(line)) sec.BulletItems.Add(T(line));
                }
            }
            sec.Verdict = sec.Links.Count > 0
                ? T($"体系内含 {sec.Links.Count} 个藩属或朝贡国；点击可直达对应史馆词条。")
                : T("外交以睦邻自守为主，未结长期大型同盟。");
            return sec;
        }

        static WikiSection BuildMilitarySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, Realm realm, bool alive, List<WikiWarItem> wars, int won, int lost, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "military", Title = T("军事"), Question = T("兵力峰值、军需供应与历战成败") };
            int curWarriors = alive && realm != null ? realm.Warriors() : 0;
            int peakWarriors = Math.Max(p.PeakWarriors, curWarriors);
            sec.TableRows.Add(new WikiFactRow { Key = T("历史战绩"), Value = T($"{wars.Count} 战 · 胜 {won} 败 {lost}") });
            sec.TableRows.Add(new WikiFactRow { Key = T("极盛常备兵力"), Value = T($"{FormatCount(peakWarriors)} 人（第 {YearOf(w, p.PeakWarriorsMonth > 0 ? p.PeakWarriorsMonth : p.FoundedMonth)} 年）") });
            if (alive) sec.TableRows.Add(new WikiFactRow { Key = T("现有常备兵力"), Value = T($"{FormatCount(curWarriors)} 人") });
            if (ctx != null && ctx.PortedActive && alive && realm != null)
            {
                try
                {
                    float mun = CompanySystem.Munition(realm);
                    if (mun > 0.005f)
                        sec.TableRows.Add(new WikiFactRow { Key = T("军需工坊供应"), Value = T($"{(mun * 100f):F0}%（战力加成 +{((CompanySystem.MunitionsFirepower(realm) - 1f) * 100f):F0}%）") });
                }
                catch { }
            }
            sec.Verdict = T($"全朝累计对外用兵 {wars.Count} 次，胜率 {(wars.Count == 0 ? "—" : (100 * won / wars.Count) + "%")}。");
            return sec;
        }

        static WikiSection BuildPopulationSection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, int peakPop, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "population", Title = T("人口"), Question = T("历代户籍消长与重镇分布") };
            int startPop = p.PopulationHistory.Count > 0 ? p.PopulationHistory[0].Population : peakPop;
            int endPop = alive && realm != null ? realm.PopulationCount() : (p.PopulationHistory.Count > 0 ? p.PopulationHistory[p.PopulationHistory.Count - 1].Population : 0);
            sec.TableRows.Add(new WikiFactRow { Key = T("立国人口"), Value = T(FormatPop(startPop)) });
            sec.TableRows.Add(new WikiFactRow { Key = T("历史极盛人口"), Value = T($"{FormatPop(peakPop)}（第 {YearOf(w, p.PeakPopulationMonth > 0 ? p.PeakPopulationMonth : p.FoundedMonth)} 年）") });
            sec.TableRows.Add(new WikiFactRow { Key = T(alive ? "现有人口" : "末年人口"), Value = T(FormatPop(endPop)) });
            sec.PopSeries.AddRange(p.PopulationHistory);
            if (alive && realm != null && realm.Cities.Count > 0)
            {
                var topCities = realm.Cities.Where(c => c.Alive).OrderByDescending(c => c.Population).Take(5).ToList();
                sec.Verdict = T("主要重镇：" + string.Join("、", topCities.Select(c => $"{c.Name}（{FormatPop((int)c.Population)}）")) + "。");
            }
            else
            {
                sec.Verdict = T($"全朝极盛人口约 {FormatPop(peakPop)}。");
            }
            return sec;
        }

        static WikiSection BuildEconomySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, Realm realm, bool alive, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "economy", Title = T("经济"), Question = T("国库蓄积、商号公司资本与公债") };
            long curTreasury = alive && realm != null && realm.Id < w.Ledger.Realms.Count ? w.Ledger.Realms[realm.Id].Treasury : 0;
            long peakTreasury = Math.Max(p.PeakTreasury, curTreasury);
            sec.TableRows.Add(new WikiFactRow { Key = T("历史极盛国库"), Value = T($"{FormatCount(peakTreasury)}（第 {YearOf(w, p.PeakTreasuryMonth > 0 ? p.PeakTreasuryMonth : p.FoundedMonth)} 年）") });
            string companyVerdict = null;
            if (alive && realm != null && realm.Id < w.Ledger.Realms.Count)
            {
                var acct = w.Ledger.Realms[realm.Id];
                sec.TableRows.Add(new WikiFactRow { Key = T("当前国库"), Value = T(FormatCount(curTreasury)) });
                sec.TableRows.Add(new WikiFactRow { Key = T("财政状况"), Value = T(acct.InArrears ? "财政吃紧（欠饷）" : "收支平稳") });
                if (ctx != null && ctx.PortedActive)
                {
                    try
                    {
                        var crealm = CompanyRealm.Of(realm);
                        var form = crealm != null ? CompanySystem.RealmForm(crealm) : null;
                        string term = form != null && form.guild ? "商号" : "公司";
                        var own = crealm != null
                            ? CompanySystem.All.Where(c => !CompanySystem.IsCharter(c) && CompanySystem.HostOf(c) == crealm).ToList()
                            : new List<CompanyData>();
                        int sitesCount = realm.Cities.Where(c => c.Alive).Sum(c => FactorySystem.InCity(c).Count);
                        if (own.Count > 0)
                        {
                            int stCount = own.Count(c => c.state);
                            int pvCount = own.Count - stCount;
                            long capSum = (long)own.Sum(c => Math.Max(0f, c.capital));
                            long taxSum = (long)own.Sum(c => Math.Max(0f, c.tax_paid));
                            long divSum = (long)own.Sum(c => Math.Max(0f, c.dividend));
                            long lentSum = own.Sum(c => CompanySystem.Lent(c));
                            int contracts = own.Count(c => c.state && c.contractor_clan_id >= 0);
                            var top = own.OrderByDescending(CompanySystem.Worth).First();
                            string ownerNote = !string.IsNullOrEmpty(top.owner_name) ? $"东家 {top.owner_name} · " : (!string.IsNullOrEmpty(top.owner) ? $"{top.owner}氏 · " : "");
                            sec.TableRows.Add(new WikiFactRow { Key = T($"本国{term}"), Value = T($"{own.Count} 家（私营 {pvCount} · 官办 {stCount}）") });
                            sec.TableRows.Add(new WikiFactRow { Key = T($"头号{term}"), Value = T($"{top.name}（{ownerNote}资本 {FormatCount((long)top.capital)}）") });
                            sec.TableRows.Add(new WikiFactRow { Key = T($"{term}留存真钱"), Value = T($"{FormatCount(capSum)}（年商税 {FormatCount(taxSum)} · 分红 {FormatCount(divSum)}）") });
                            if (lentSum > 0)
                                sec.TableRows.Add(new WikiFactRow { Key = T($"{term}借予国库"), Value = T(FormatCount(lentSum)) });
                            if (contracts > 0)
                                sec.TableRows.Add(new WikiFactRow { Key = T("官督商办"), Value = T($"世家承办官厂 {contracts} 处") });
                            if (top.notes != null)
                            {
                                foreach (var note in Enumerable.Reverse(top.notes).Take(3))
                                    if (note != null && !string.IsNullOrWhiteSpace(note.text))
                                        sec.BulletItems.Add(T($"第 {YearOf(w, (int)Math.Floor(note.at))} 年：{note.text}"));
                            }
                            companyVerdict = $"国内现有{term} {own.Count} 家，共蓄真钱资本 {FormatCount(capSum)}，以{top.short_name}居首。";
                        }
                        else
                        {
                            sec.TableRows.Add(new WikiFactRow { Key = T($"工坊与{term}"), Value = T(sitesCount > 0 ? $"工坊厂区 {sitesCount} 处" : "民间手工作坊与田赋为主") });
                        }
                        long debt = StateDebtSystem.Outstanding(realm);
                        if (debt > 0)
                            sec.TableRows.Add(new WikiFactRow { Key = T("国债未偿余额"), Value = T(FormatCount(debt)) });
                        if (crealm != null && StockMarketSystem.ExchangeOf(crealm) is { } ex)
                            sec.TableRows.Add(new WikiFactRow { Key = T("证券交易所"), Value = T($"股指 {ex.index:F1}（上市 {own.Count(c => c.listed)} 家）") });
                    }
                    catch { }
                }
                sec.Verdict = T(acct.InArrears ? "当前国库吃紧，须节用开源。" : (companyVerdict ?? $"当前国库尚余 {FormatCount(curTreasury)}，财政平稳。"));
            }
            else
            {
                sec.Verdict = T($"极盛时期国库存银 {FormatCount(peakTreasury)}。");
            }
            if (ctx != null)
            {
                foreach (var ce in ctx.WorldEntries.Where(e => e.kind == WorldChronicle.Economy).Reverse().Take(4))
                    sec.BulletItems.Add(T($"第 {YearOf(w, (int)Math.Floor(ce.t))} 年：{ce.text}"));
            }
            return sec;
        }

        static WikiSection BuildCultureSection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, string culture, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "culture", Title = T("文化与宗教"), Question = T("主体文明、文字、国教与科技制度") };
            sec.TableRows.Add(new WikiFactRow { Key = T("主体文明"), Value = T(culture) });
            sec.TableRows.Add(new WikiFactRow { Key = T("通用文字"), Value = T(p.ScriptName) });
            var earlySchoolSnap = (w?.AW3?.Schools != null && w.AW3.Schools.HasData && p.RealmId >= 0)
                ? AW3SchoolAdapter.GetRealmSnapshot(w, p.RealmId) : null;
            string religionRowVal;
            if (earlySchoolSnap != null && !string.IsNullOrEmpty(earlySchoolSnap.StateReligionName))
            {
                var relSchoolDef = AW3SchoolCatalog.FindSchool(earlySchoolSnap.StateReligionSchoolId);
                string relOrigin = relSchoolDef != null
                    ? $"{AW3SchoolCatalog.CivCircleShortName(relSchoolDef.OriginCivCircle)}·{relSchoolDef.Name}"
                    : earlySchoolSnap.StateReligionSchoolId;
                religionRowVal = $"{earlySchoolSnap.StateReligionName}（源于最强学派【{relOrigin}】）";
            }
            else
            {
                religionRowVal = string.IsNullOrEmpty(p.ReligionName) ? "多元信仰" : p.ReligionName;
            }
            sec.TableRows.Add(new WikiFactRow { Key = T("国教"), Value = T(religionRowVal) });
            if (ctx != null && ctx.PortedActive && !string.IsNullOrEmpty(p.CultureId))
            {
                try
                {
                    string eraName = TechnologySystem.GetEraName(p.CultureId);
                    var tech = TechnologySystem.GetState(p.CultureId);
                    var inst = InstitutionSystem.GetOrCreateCultureState(p.CultureId);
                    if (!string.IsNullOrEmpty(eraName))
                        sec.TableRows.Add(new WikiFactRow { Key = T("文明时代"), Value = T(eraName) });
                    if (tech?.researched_techs != null)
                        sec.TableRows.Add(new WikiFactRow { Key = T("已研科技"), Value = T($"{tech.researched_techs.Count} 项") });
                    if (inst?.enacted_node_ids != null)
                        sec.TableRows.Add(new WikiFactRow { Key = T("已行制度"), Value = T($"{inst.enacted_node_ids.Count} 项") });
                }
                catch { }
            }
            // AW3 Multi-Civilization Schools: Enrich Section 10 (文化与宗教) with native/foreign schools,
            // cross-civilization school adoption, mutual influence edges, academies, guest ministers & debates.
            string schoolVerdict = null;
            if (w?.AW3?.Schools != null && w.AW3.Schools.HasData && p.RealmId >= 0)
            {
                var snap = AW3SchoolAdapter.GetRealmSnapshot(w, p.RealmId);
                var acads = AW3SchoolAdapter.GetRealmAcademies(w, p.RealmId);
                var guests = AW3SchoolAdapter.GetGuestMinisters(w, p.RealmId, activeOnly: false);
                var debates = AW3SchoolAdapter.GetRecentDebates(w, p.RealmId, limit: 6);
                var adopted = AW3SchoolAdapter.GetActiveAdoptedSchool(w, p.RealmId);
                if (snap != null)
                {
                    sec.TableRows.Add(new WikiFactRow { Key = T("文明学派圈"), Value = T(AW3SchoolCatalog.CivCircleName(snap.NativeCivCircle)) });
                }
                if (snap != null && !string.IsNullOrEmpty(snap.DominantSchoolId))
                {
                    var domDef = AW3SchoolCatalog.FindSchool(snap.DominantSchoolId);
                    string domName = AW3SchoolCatalog.SchoolName(snap.DominantSchoolId);
                    bool domForeign = domDef != null && domDef.OriginCivCircle != snap.NativeCivCircle;
                    string domPrefix = domForeign ? AW3SchoolCatalog.CivCircleShortName(domDef.OriginCivCircle) + "·" : "";
                    string trend = !string.IsNullOrEmpty(snap.OrthodoxSchoolId)
                        ? $"定于一尊（独尊{AW3SchoolCatalog.SchoolName(snap.OrthodoxSchoolId)}）"
                        : snap.Contending ? "百家争鸣" : "学派初兴";
                    sec.TableRows.Add(new WikiFactRow { Key = T("主导学派"), Value = T($"{domPrefix}{domName}（占比 {snap.DominantShare * 100f:0}% · {trend}）") });
                    schoolVerdict = $"{p.Name}承袭{culture}礼俗，学术以{domPrefix}{domName}居首（{trend}）。";
                }
                if (adopted != null && !string.IsNullOrEmpty(adopted.SchoolId))
                {
                    string srcCiv = AW3SchoolCatalog.CivCircleShortName(adopted.SourceCivCircle);
                    string aSchool = AW3SchoolCatalog.SchoolName(adopted.SchoolId);
                    string aVia = AW3SchoolRules.AdoptionSourceName(adopted.Source);
                    sec.TableRows.Add(new WikiFactRow { Key = T("采纳外邦学派"), Value = T($"【{srcCiv}·{aSchool}】（{aVia} · 第 {YearOf(w, adopted.AdoptedMonth)} 年）") });
                    schoolVerdict = $"{p.Name}本属{AW3SchoolCatalog.CivCircleName(adopted.RealmCivCircle)}，兼采{srcCiv}之{aSchool}（{aVia}），兼容并蓄。";
                }
                if (snap != null && !string.IsNullOrEmpty(snap.DominantSchoolId))
                {
                    var edges = AW3SchoolAdapter.GetInfluenceEdges(w, snap.DominantSchoolId, crossCivOnly: false);
                    if (edges.Count > 0)
                    {
                        var topE = edges[0];
                        string sName = AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(topE.SourceSchoolId)) + "·" + AW3SchoolCatalog.SchoolName(topE.SourceSchoolId);
                        string tName = AW3SchoolCatalog.CivCircleShortName(AW3SchoolCatalog.SchoolCivCircle(topE.TargetSchoolId)) + "·" + AW3SchoolCatalog.SchoolName(topE.TargetSchoolId);
                        string kindW = AW3SchoolRules.InfluenceKindName(topE.Kind);
                        sec.TableRows.Add(new WikiFactRow { Key = T("学派交融影响"), Value = T($"{sName} → {tName}（{kindW} · 强度 {topE.Strength:0}）") });
                    }
                }
                if (acads.Count > 0)
                {
                    int totalStudents = acads.Sum(a => a.StudentTally);
                    sec.TableRows.Add(new WikiFactRow { Key = T("书院与学舍"), Value = T($"{acads.Count} 处（生徒约 {totalStudents} 人，代表：{acads[0].Name}）") });
                }
                if (guests.Count > 0)
                {
                    int activeG = guests.Count(g => g.Active && g.HostRealmId == p.RealmId);
                    int hostedG = guests.Count(g => g.HostRealmId == p.RealmId);
                    var topG = guests.FirstOrDefault(g => g.HostRealmId == p.RealmId) ?? guests[0];
                    string gNote = topG != null ? $"，代表：{topG.PersonName}（{AW3SchoolCatalog.SchoolName(topG.SchoolId)}·{topG.OfficeTitle}）" : "";
                    sec.TableRows.Add(new WikiFactRow { Key = T("游学客卿"), Value = T($"在任 {activeG} 人 · 历聘 {hostedG} 人{gNote}") });
                }
                if (debates.Count > 0)
                {
                    sec.TableRows.Add(new WikiFactRow { Key = T("学派大辩论"), Value = T($"录得 {debates.Count} 场") });
                    foreach (var d in debates.Take(3))
                        sec.BulletItems.Add(T($"第 {YearOf(w, d.Month)} 年：{d.Summary}"));
                }
            }
            if (ctx != null)
            {
                foreach (var ce in ctx.WorldEntries.Where(e => e.kind == WorldChronicle.Culture || e.kind == WorldChronicle.Faith).Reverse().Take(5))
                    sec.BulletItems.Add(T($"第 {YearOf(w, (int)Math.Floor(ce.t))} 年：{ce.text}"));
            }
            sec.Verdict = T(schoolVerdict ?? $"{p.Name}承袭{culture}礼俗，通行{p.ScriptName}。");
            return sec;
        }

        static WikiSection BuildDynastySection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, WikiArticleModel art, int startY, int endY, bool alive, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "dynasty", Title = T("改朝换代"), Question = T("法统承续与国旗变迁") };
            string lineage = art.Predecessor != null
                ? $"第 {startY} 年，承接前朝「{art.Predecessor.Label}」法统，{p.FoundingNote}。"
                : $"第 {startY} 年，{p.Name}独立开基立国。";
            string ending = alive
                ? $"截至第 {endY} 年，社稷犹存。"
                : (art.Successor != null
                    ? $"第 {endY} 年，改朝换代，由后继政权「{art.Successor.Label}」承续。"
                    : $"第 {endY} 年，{p.FallCause}。");
            if (!alive && ctx?.FallenEmpire != null)
            {
                if (!string.IsNullOrEmpty(ctx.FallenEmpire.fallen_by) && !ending.Contains(ctx.FallenEmpire.fallen_by))
                    ending += $"末都失陷，亡于{ctx.FallenEmpire.fallen_by}。";
                if (!string.IsNullOrEmpty(ctx.FallenEmpire.remnant))
                    ending += $"王朝余部退守为「{ctx.FallenEmpire.remnant}」。";
            }
            sec.Paragraphs.Add(T(lineage + ending));
            sec.FlagChanges.AddRange(p.FlagHistory);
            sec.Verdict = T(art.Successor != null ? $"后继政权为「{art.Successor.Label}」，点击顶部或下方链接可续读。" : alive ? "王朝法统延绵至今。" : "国祚告终，史册长存。");
            return sec;
        }

        static WikiSection BuildRulersSection(EmpireWorld w, PolityRecord p, PortedPolityContext ctx, bool alive, string headWord, Func<string, string> T)
        {
            string title = !string.IsNullOrEmpty(headWord) ? headWord + "年表" : (p.IsRepublic ? "元首年表" : (p.IsEmpire ? "皇帝年表" : "君主年表"));
            var sec = new WikiSection
            {
                Id = "rulers",
                Title = T(title),
                Question = T("历代在位起止、即位方式与结局；点击可跳转对应时期史事")
            };
            int abnormal = 0;
            for (int i = 0; i < p.Rulers.Count; i++)
            {
                var r = p.Rulers[i];
                if (r.IsAbnormalAccession) abnormal++;
                int sy = YearOf(w, r.StartMonth);
                bool reigning = r.EndMonth < 0 && alive;
                int ey = reigning ? w.Year : YearOf(w, r.EndMonth >= 0 ? r.EndMonth : w.Month);
                int dur = Math.Max(1, ey - sy);
                string temple = r.TempleName;
                string posthumous = r.PosthumousName;
                string era = r.EraName;
                if (ctx?.ModWiki?.Reigns != null && (string.IsNullOrEmpty(temple) || string.IsNullOrEmpty(era)))
                {
                    var mh = ctx.ModWiki.Reigns.FirstOrDefault(h => h != null && (h.id == r.PersonId || (!string.IsNullOrEmpty(h.emperor) && h.emperor == r.Name)));
                    if (mh != null)
                    {
                        if (string.IsNullOrEmpty(temple) && !string.IsNullOrEmpty(mh.miaohao_name)) temple = mh.miaohao_name + (mh.miaohao_suffix ?? "");
                        if (string.IsNullOrEmpty(posthumous) && !string.IsNullOrEmpty(mh.shihao_name)) posthumous = mh.shihao_name;
                        if (string.IsNullOrEmpty(era) && !string.IsNullOrEmpty(mh.year_name)) era = mh.year_name;
                    }
                }
                string disp = r.Name;
                if (!string.IsNullOrEmpty(temple)) disp = temple + " · " + r.Name;
                else if (!string.IsNullOrEmpty(posthumous)) disp = posthumous + " · " + r.Name;
                sec.EmperorRows.Add(new WikiEmperorRow
                {
                    Order = r.Order > 0 ? r.Order : i + 1,
                    PersonId = r.PersonId,
                    DisplayName = T(disp),
                    EraNote = T(era ?? ""),
                    ReignYears = reigning ? $"{sy}–今" : $"{sy}–{ey}",
                    DurationYears = dur,
                    AccessionKind = T(string.IsNullOrEmpty(r.AccessionKind) ? "继承" : r.AccessionKind),
                    AccessionAge = r.AccessionAge >= 0 ? T($"{r.AccessionAge} 岁") : "",
                    IsAbnormalAccession = r.IsAbnormalAccession,
                    EndKind = reigning ? "—" : T(string.IsNullOrEmpty(r.EndKind) ? "去世" : r.EndKind),
                    EndAge = reigning || r.EndAge < 0 ? "" : T($"{r.EndAge} 岁")
                });
            }
            sec.Verdict = p.Rulers.Count == 0
                ? T("本政权无常设君主，史事按年份编排。")
                : T($"共历 {p.Rulers.Count} 位{headWord}" + (abnormal > 0 ? $"，其中 {abnormal} 次非常规即位（标红警示）。" : "，传承大致平顺。"));
            return sec;
        }

        sealed class PortedPolityContext
        {
            public bool PortedActive;
            public Empire LiveEmpire;
            public FallenEmpireRecord FallenEmpire;
            public NationArticle ModWiki;
            public string ProclaimedText = "";
            public List<ChronicleEntry> WorldEntries = new List<ChronicleEntry>();
        }

        static PortedPolityContext BuildPortedContext(EmpireWorld w, PolityRecord p, Realm realm, bool alive)
        {
            var ctx = new PortedPolityContext
            {
                PortedActive = PortedSystems.Enabled && ReferenceEquals(EmpireWorld.Current, w)
            };
            if (!ctx.PortedActive) return ctx;

            try
            {
                if (alive && realm != null)
                {
                    var emp = realm.GetEmpire();
                    if (emp != null && emp.Alive && emp.CoreKingdom == realm)
                        ctx.LiveEmpire = emp;
                }
                if (FallenEmpireRecords.Records != null)
                {
                    if (p.EmpireRecordId >= 0)
                        ctx.FallenEmpire = FallenEmpireRecords.Records.FirstOrDefault(r => r != null && r.id == p.EmpireRecordId);
                    if (ctx.FallenEmpire == null && !alive && p.RealmId >= 0)
                        ctx.FallenEmpire = FallenEmpireRecords.Records.LastOrDefault(r => r != null && r.core_id == p.RealmId);
                }
                if (ctx.LiveEmpire != null) ctx.ModWiki = NationWiki.For(ctx.LiveEmpire);
                else if (ctx.FallenEmpire != null) ctx.ModWiki = NationWiki.For(ctx.FallenEmpire);
                else if (alive && realm != null) ctx.ModWiki = NationWiki.For(realm);

                if (ctx.LiveEmpire?.data != null && ctx.LiveEmpire.data.timestamp_established_time > 0)
                    ctx.ProclaimedText = $"第 {YearOf(w, (int)Math.Floor(ctx.LiveEmpire.data.timestamp_established_time))} 年";
                else if (ctx.FallenEmpire != null && ctx.FallenEmpire.established_at > 0)
                    ctx.ProclaimedText = $"第 {YearOf(w, (int)Math.Floor(ctx.FallenEmpire.established_at))} 年";

                if (p.RealmId >= 0 && WorldChronicle.Entries != null && WorldChronicle.Entries.Count > 0)
                {
                    int minM = p.FoundedMonth;
                    int maxM = p.EndedMonth >= 0 ? p.EndedMonth : int.MaxValue;
                    for (int i = 0; i < WorldChronicle.Entries.Count; i++)
                    {
                        var ce = WorldChronicle.Entries[i];
                        if (ce == null || ce.kingdom != p.RealmId || string.IsNullOrWhiteSpace(ce.text)) continue;
                        int m = (int)Math.Floor(ce.t);
                        if (m >= minM && m <= maxM)
                            ctx.WorldEntries.Add(ce);
                    }
                }
            }
            catch { }
            return ctx;
        }

        static PolityEventCategory MapChronicleCategory(string kind)
        {
            switch (kind)
            {
                case WorldChronicle.War: return PolityEventCategory.War;
                case WorldChronicle.Throne: return PolityEventCategory.Ruler;
                case WorldChronicle.ModRealm: return PolityEventCategory.Expansion;
                case WorldChronicle.Diplomacy: return PolityEventCategory.Diplomacy;
                case WorldChronicle.Disaster: return PolityEventCategory.Disaster;
                case WorldChronicle.Court:
                case WorldChronicle.Law:
                case WorldChronicle.Culture:
                case WorldChronicle.Faith: return PolityEventCategory.Culture;
                default: return PolityEventCategory.Other;
            }
        }

        static WikiSection BuildSeeAlsoSection(EmpireWorld w, PolityRecord p, WikiArticleModel art, List<WikiWarItem> wars, TerritorySnapshot refSnap, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "see_also", Title = T("参见"), Question = T("前身、后继、交战国与邻邦史馆直达") };
            var added = new HashSet<int> { p.PolityId };
            void TryAdd(int pid, string sub)
            {
                if (pid < 0 || !added.Add(pid)) return;
                var other = w.Chronicle.Get(pid);
                if (other == null) return;
                sec.Links.Add(new WikiLink { PolityId = other.PolityId, Label = T(other.Name), Sub = T(sub), Color = other.Color, Alive = other.Alive });
            }
            if (art.Predecessor != null) TryAdd(art.Predecessor.PolityId, "前身");
            if (art.Successor != null) TryAdd(art.Successor.PolityId, "后继");
            if (p.FallConquerorPolityId >= 0) TryAdd(p.FallConquerorPolityId, "灭国之敌");
            foreach (var war in wars.Take(4)) TryAdd(war.EnemyPolityId, "交战国");
            if (refSnap != null)
            {
                foreach (var entry in refSnap.Palette)
                    if (entry.PolityId >= 0 && entry.PolityId != p.PolityId)
                        TryAdd(entry.PolityId, entry.SubRoleLabel);
            }
            foreach (var other in w.Chronicle.Polities)
            {
                if (sec.Links.Count >= 12) break;
                if (other.CultureName == p.CultureName) TryAdd(other.PolityId, "同文明诸国");
            }
            return sec;
        }

        static List<WikiWarItem> CollectWars(EmpireWorld w, PolityRecord p, bool traditional)
        {
            string T(string s) => ChineseScript.Format(s, traditional);
            var result = new List<(int weight, WikiWarItem item)>();
            for (int i = 0; i < w.Chronicle.Wars.Count; i++)
            {
                var ws = w.Chronicle.Wars[i];
                if (ws == null) continue;
                bool isAtt = ws.MainAttackerPolityId == p.PolityId || ws.AttackerPolityIds.Contains(p.PolityId);
                bool isDef = ws.MainDefenderPolityId == p.PolityId || ws.DefenderPolityIds.Contains(p.PolityId);
                if (!isAtt && !isDef) continue;

                int sy = YearOf(w, ws.StartedMonth);
                int ey = ws.EndedMonth >= 0 ? YearOf(w, ws.EndedMonth) : w.Year;
                string enemyName = isAtt ? ws.MainDefenderName : ws.MainAttackerName;
                int enemyPid = isAtt ? ws.MainDefenderPolityId : ws.MainAttackerPolityId;
                int ourLoss = isAtt ? ws.AttackerCasualties : ws.DefenderCasualties;
                int enemyLoss = isAtt ? ws.DefenderCasualties : ws.AttackerCasualties;

                bool won = (isAtt && ws.Outcome == WarOutcome.Attackers) || (isDef && ws.Outcome == WarOutcome.Defenders);
                bool lost = (isAtt && ws.Outcome == WarOutcome.Defenders) || (isDef && ws.Outcome == WarOutcome.Attackers);
                string verdict = ws.EndedMonth < 0 ? "交战中" : won ? "获胜" : lost ? "战败" : "议和";
                string cityNote = ws.TransferredCityNames.Count > 0 ? $"；涉及城池：{string.Join("、", ws.TransferredCityNames.Take(4))}" : "";
                string summary = $"与 {enemyName} 交战，{verdict}{cityNote}。阵亡 {FormatCount(ourLoss)}、歼敌 {FormatCount(enemyLoss)} 人。";
                string detail = $"起止：第 {sy}–{ey} 年（历时 {Math.Max(1, (ws.EndedMonth >= 0 ? ws.EndedMonth : w.Month) - ws.StartedMonth)} 月） · " +
                                $"易手城池：{ws.CitiesTransferred} 座 · 我方损兵约 {FormatCount(ourLoss)}，敌方损兵约 {FormatCount(enemyLoss)}。";

                int weight = ws.CitiesTransferred * 500 + enemyLoss + (won ? 200 : 100);
                result.Add((weight, new WikiWarItem
                {
                    WarId = ws.WarId,
                    Title = T(string.IsNullOrEmpty(ws.Name) ? $"{p.Name}与{enemyName}之战" : ws.Name),
                    Years = T(ws.EndedMonth < 0 ? $"第 {sy} 年至今" : $"第 {sy}–{ey} 年"),
                    EnemyName = T(string.IsNullOrEmpty(enemyName) ? "敌国" : enemyName),
                    EnemyPolityId = enemyPid,
                    ResultSummary = T(summary),
                    DetailText = T(detail),
                    Won = won
                }));
            }
            var ordered = result.OrderByDescending(x => x.weight).ToList();
            if (ordered.Count > 0) ordered[0].item.IsKeyWar = true;
            return ordered.Select(x => x.item).ToList();
        }

        static int YearOf(EmpireWorld w, int month) => w.StartYear + (int)Math.Floor(month / 12.0);

        static string DisasterKindName(string kind)
        {
            switch (kind)
            {
                case "cold": return "寒冬饥荒";
                case "flood": return "洪涝";
                case "locust": return "蝗灾";
                case "pestilence": return "瘟疫";
                case "hail": return "寒冬冰雹";
                default: return "大旱饥荒";
            }
        }

        static string FormatPop(int count)
        {
            if (count >= 10000) return (count / 10000.0).ToString("0.#") + " 万人";
            return count.ToString("N0") + " 人";
        }

        static string FormatCount(long count)
        {
            if (Math.Abs(count) >= 10000) return (count / 10000.0).ToString("0.#") + " 万";
            return count.ToString("N0");
        }
    }
}
