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
        public string Heading = "";
        public string Years = "";
        public string Summary = "";
        public List<WikiEventLine> Lines = new List<WikiEventLine>();
    }

    public sealed class WikiEventLine
    {
        public string YearLabel = "";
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

            // Para 4: wars, faith, script
            string faithClause = string.IsNullOrEmpty(p.ReligionName) ? "" : $"国中奉{p.ReligionName}为国教、";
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
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("文明"), Value = T(culture) });
            if (!string.IsNullOrEmpty(clan)) art.InfoboxFacts.Add(new WikiFactRow { Key = T(p.IsRepublic ? "执政" : "王朝"), Value = T(clan) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("国祚"), Value = T(alive ? $"第 {startY} 年至今（{spanYears} 年）" : $"第 {startY}–{endY} 年（{spanYears} 年）") });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("都城"), Value = T(capital) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("极盛"), Value = T($"{peakProvinces} 省（第 {peakYear} 年）") });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T(p.IsRepublic ? "首任元首" : (p.IsEmpire ? "开国皇帝" : "开国君主")), Value = T(founderName), LinkPersonId = p.Rulers.Count > 0 ? p.Rulers[0].PersonId : -1 });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("战争"), Value = T($"{wars.Count} 场 · 胜 {warsWon} 败 {warsLost}") });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("政体"), Value = T(regime) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("国教"), Value = T(string.IsNullOrEmpty(p.ReligionName) ? "多元信仰" : p.ReligionName) });
            art.InfoboxFacts.Add(new WikiFactRow { Key = T("文字"), Value = T(p.ScriptName) });

            // 4. Build all 13 Wikipedia chapters & assign sequential TOC numbers.
            var sections = new List<WikiSection>(13);

            // Ch 1: 历史
            sections.Add(BuildHistorySection(w, p, alive, startY, endY, peakYear, capital, T));

            // Ch 2: 天灾与饥疫
            sections.Add(BuildDisasterSection(w, p, T));

            // Ch 3: 重要战争
            sections.Add(BuildWarSection(wars, T));

            // Ch 4: 疆域与行政区划 (large interactive map!)
            sections.Add(new WikiSection
            {
                Id = "territory",
                Title = T("疆域与行政区划"),
                HasTerritoryMap = true
            });

            // Ch 5: 政治体制
            sections.Add(BuildPolitySection(w, p, realm, alive, regime, T));

            // Ch 6: 外交
            sections.Add(BuildDiplomacySection(w, p, realm, alive, refSnap, T));

            // Ch 7: 军事
            sections.Add(BuildMilitarySection(w, p, realm, alive, wars, warsWon, warsLost, T));

            // Ch 8: 人口
            sections.Add(BuildPopulationSection(w, p, realm, alive, peakPop, T));

            // Ch 9: 经济
            sections.Add(BuildEconomySection(w, p, realm, alive, T));

            // Ch 10: 文化与宗教
            sections.Add(BuildCultureSection(w, p, culture, T));

            // Ch 11: 改朝换代
            sections.Add(BuildDynastySection(w, p, art, startY, endY, alive, T));

            // Ch 12: 皇帝年表 (6-column table matching Screenshot 3)
            sections.Add(BuildRulersSection(w, p, alive, headWord, T));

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

        static WikiSection BuildHistorySection(EmpireWorld w, PolityRecord p, bool alive, int startY, int endY, int peakYear, string capital, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "history", Title = T("历史") };
            string founderNote = !string.IsNullOrEmpty(p.FoundingNote) && p.FoundingNote != "开国" ? p.FoundingNote : (p.Rulers.Count > 0 ? p.Rulers[0].Name + "开国" : "立国建政");

            var foundingBlock = new WikiEraBlock
            {
                Heading = T("开国：" + founderNote),
                Years = T(alive ? $"第 {startY}–{Math.Min(endY, Math.Max(startY, peakYear))} 年" : $"第 {startY}–{Math.Max(startY, peakYear)} 年"),
                Summary = T($"第 {startY} 年，{founderNote}，定都{capital}，{p.Name}由此开始。" +
                    (p.Disasters.Count > 0 ? $"天灾亦曾降临：第 {YearOf(w, p.Disasters[0].Month)} 年{p.Disasters[0].RegionName}{DisasterKindName(p.Disasters[0].Kind)}，波及 {p.Disasters[0].CityCount} 省。" : ""))
            };

            var laterBlock = new WikiEraBlock
            {
                Heading = T(alive ? "拓土与近况" : "中衰与亡国"),
                Years = T($"第 {Math.Max(startY, peakYear)}–{endY} 年"),
                Summary = T(alive
                    ? $"至第 {endY} 年，{p.Name}仍屹立于世，都城设于{capital}。"
                    : $"第 {endY} 年，{p.Name}{(string.IsNullOrEmpty(p.FallCause) ? "国祚告终" : p.FallCause)}。")
            };

            foreach (var ev in p.Events.Take(24))
            {
                int ey = YearOf(w, ev.Month);
                var line = new WikiEventLine
                {
                    YearLabel = T($"第 {ey} 年"),
                    Text = T($"第 {ey} 年，{ev.Text}"),
                    LinkPolityId = ev.TargetPolityId
                };
                if (ey <= peakYear || foundingBlock.Lines.Count < 4) foundingBlock.Lines.Add(line);
                else laterBlock.Lines.Add(line);
            }

            sec.Eras.Add(foundingBlock);
            if (laterBlock.Lines.Count > 0 || endY > peakYear) sec.Eras.Add(laterBlock);
            return sec;
        }

        static WikiSection BuildDisasterSection(EmpireWorld w, PolityRecord p, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "disasters", Title = T("天灾与饥疫") };
            if (p.Disasters.Count == 0)
            {
                sec.Paragraphs.Add(T("史载存续期间未见特大天灾与大规模饥疫。"));
                return sec;
            }
            foreach (var d in p.Disasters)
            {
                int y = YearOf(w, d.Month);
                string rulerPart = string.IsNullOrEmpty(d.RulerName) ? "" : $"（{d.RulerName}在位）";
                string levelWord = d.Level >= 3 ? "特大" : "";
                sec.BulletItems.Add(T($"第 {y} 年{rulerPart}，{d.RegionName}{levelWord}{DisasterKindName(d.Kind)}，灾荒波及 {d.CityCount} 省。"));
            }
            return sec;
        }

        static WikiSection BuildWarSection(List<WikiWarItem> wars, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "wars", Title = T("重要战争") };
            if (wars.Count == 0)
            {
                sec.Paragraphs.Add(T("本国尚无载入史册之重大战事。"));
                return sec;
            }
            sec.Wars.AddRange(wars);
            return sec;
        }

        static WikiSection BuildPolitySection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, string regime, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "polity", Title = T("政治体制") };
            sec.TableRows.Add(new WikiFactRow { Key = T("政体类型"), Value = T(regime) });
            sec.TableRows.Add(new WikiFactRow { Key = T("国家元首"), Value = T(string.IsNullOrEmpty(p.HeadTitle) ? (p.IsEmpire ? "皇帝" : "君主") : p.HeadTitle) });
            if (alive && realm != null && realm.Id < w.Ledger.Realms.Count)
            {
                var acct = w.Ledger.Realms[realm.Id];
                sec.TableRows.Add(new WikiFactRow { Key = T("法统正统度"), Value = acct.Legitimacy + " / 100" });
                sec.TableRows.Add(new WikiFactRow { Key = T("行政腐败"), Value = (acct.Corruption * 100f).ToString("F0") + "%" });
            }
            sec.Paragraphs.Add(T($"{p.Name}行{regime}，{(p.IsRepublic ? "由推举或议政产生元首" : "以宗法与朝堂官制维系统治")}。"));
            return sec;
        }

        static WikiSection BuildDiplomacySection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, TerritorySnapshot refSnap, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "diplomacy", Title = T("外交") };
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
            foreach (var ev in p.Events.Where(e => e.Category == PolityEventCategory.Diplomacy).Take(10))
                sec.BulletItems.Add(T($"第 {YearOf(w, ev.Month)} 年，{ev.Text}"));
            if (sec.BulletItems.Count == 0 && sec.Links.Count == 0)
                sec.Paragraphs.Add(T("外交以睦邻自守为主，未结长期大型同盟。"));
            return sec;
        }

        static WikiSection BuildMilitarySection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, List<WikiWarItem> wars, int won, int lost, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "military", Title = T("军事") };
            int curWarriors = alive && realm != null ? realm.Warriors() : 0;
            int peakWarriors = Math.Max(p.PeakWarriors, curWarriors);
            sec.TableRows.Add(new WikiFactRow { Key = T("历史战绩"), Value = T($"{wars.Count} 战 · 胜 {won} 败 {lost}") });
            sec.TableRows.Add(new WikiFactRow { Key = T("极盛常备兵力"), Value = T($"{FormatCount(peakWarriors)} 人（第 {YearOf(w, p.PeakWarriorsMonth > 0 ? p.PeakWarriorsMonth : p.FoundedMonth)} 年）") });
            if (alive) sec.TableRows.Add(new WikiFactRow { Key = T("现有常备兵力"), Value = T($"{FormatCount(curWarriors)} 人") });
            sec.Paragraphs.Add(T($"全朝累计对外用兵 {wars.Count} 次，胜率 {(wars.Count == 0 ? "—" : (100 * won / wars.Count) + "%")}。"));
            return sec;
        }

        static WikiSection BuildPopulationSection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, int peakPop, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "population", Title = T("人口") };
            int startPop = p.PopulationHistory.Count > 0 ? p.PopulationHistory[0].Population : peakPop;
            int endPop = alive && realm != null ? realm.PopulationCount() : (p.PopulationHistory.Count > 0 ? p.PopulationHistory[p.PopulationHistory.Count - 1].Population : 0);
            sec.TableRows.Add(new WikiFactRow { Key = T("立国人口"), Value = T(FormatPop(startPop)) });
            sec.TableRows.Add(new WikiFactRow { Key = T("历史极盛人口"), Value = T($"{FormatPop(peakPop)}（第 {YearOf(w, p.PeakPopulationMonth > 0 ? p.PeakPopulationMonth : p.FoundedMonth)} 年）") });
            sec.TableRows.Add(new WikiFactRow { Key = T(alive ? "现有人口" : "末年人口"), Value = T(FormatPop(endPop)) });
            sec.PopSeries.AddRange(p.PopulationHistory);
            if (alive && realm != null && realm.Cities.Count > 0)
            {
                var topCities = realm.Cities.Where(c => c.Alive).OrderByDescending(c => c.Population).Take(5).ToList();
                sec.Paragraphs.Add(T("主要重镇：" + string.Join("、", topCities.Select(c => $"{c.Name}（{FormatPop((int)c.Population)}）")) + "。"));
            }
            return sec;
        }

        static WikiSection BuildEconomySection(EmpireWorld w, PolityRecord p, Realm realm, bool alive, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "economy", Title = T("经济") };
            long curTreasury = alive && realm != null && realm.Id < w.Ledger.Realms.Count ? w.Ledger.Realms[realm.Id].Treasury : 0;
            long peakTreasury = Math.Max(p.PeakTreasury, curTreasury);
            sec.TableRows.Add(new WikiFactRow { Key = T("历史极盛国库"), Value = T($"{FormatCount(peakTreasury)}（第 {YearOf(w, p.PeakTreasuryMonth > 0 ? p.PeakTreasuryMonth : p.FoundedMonth)} 年）") });
            if (alive && realm != null && realm.Id < w.Ledger.Realms.Count)
            {
                var acct = w.Ledger.Realms[realm.Id];
                sec.TableRows.Add(new WikiFactRow { Key = T("当前国库"), Value = T(FormatCount(curTreasury)) });
                sec.TableRows.Add(new WikiFactRow { Key = T("财政状况"), Value = T(acct.InArrears ? "财政吃紧（欠饷）" : "收支平稳") });
            }
            return sec;
        }

        static WikiSection BuildCultureSection(EmpireWorld w, PolityRecord p, string culture, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "culture", Title = T("文化与宗教") };
            sec.TableRows.Add(new WikiFactRow { Key = T("主体文明"), Value = T(culture) });
            sec.TableRows.Add(new WikiFactRow { Key = T("通用文字"), Value = T(p.ScriptName) });
            sec.TableRows.Add(new WikiFactRow { Key = T("国教"), Value = T(string.IsNullOrEmpty(p.ReligionName) ? "多元信仰" : p.ReligionName) });
            sec.Paragraphs.Add(T($"{p.Name}承袭{culture}礼俗，通行{p.ScriptName}。"));
            return sec;
        }

        static WikiSection BuildDynastySection(EmpireWorld w, PolityRecord p, WikiArticleModel art, int startY, int endY, bool alive, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "dynasty", Title = T("改朝换代") };
            string lineage = art.Predecessor != null
                ? $"第 {startY} 年，承接前朝「{art.Predecessor.Label}」法统，{p.FoundingNote}。"
                : $"第 {startY} 年，{p.Name}独立开基立国。";
            string ending = alive
                ? $"截至第 {endY} 年，社稷犹存。"
                : (art.Successor != null
                    ? $"第 {endY} 年，改朝换代，由后继政权「{art.Successor.Label}」承续。"
                    : $"第 {endY} 年，{p.FallCause}。");
            sec.Paragraphs.Add(T(lineage + ending));
            sec.FlagChanges.AddRange(p.FlagHistory);
            return sec;
        }

        static WikiSection BuildRulersSection(EmpireWorld w, PolityRecord p, bool alive, string headWord, Func<string, string> T)
        {
            string title = p.IsRepublic ? "元首年表" : (p.IsEmpire ? "皇帝年表" : "君主年表");
            var sec = new WikiSection { Id = "rulers", Title = T(title) };
            for (int i = 0; i < p.Rulers.Count; i++)
            {
                var r = p.Rulers[i];
                int sy = YearOf(w, r.StartMonth);
                bool reigning = r.EndMonth < 0 && alive;
                int ey = reigning ? w.Year : YearOf(w, r.EndMonth >= 0 ? r.EndMonth : w.Month);
                int dur = Math.Max(1, ey - sy);
                string disp = r.Name;
                if (!string.IsNullOrEmpty(r.TempleName)) disp = r.TempleName + " · " + r.Name;
                else if (!string.IsNullOrEmpty(r.PosthumousName)) disp = r.PosthumousName + " · " + r.Name;
                sec.EmperorRows.Add(new WikiEmperorRow
                {
                    Order = r.Order > 0 ? r.Order : i + 1,
                    PersonId = r.PersonId,
                    DisplayName = T(disp),
                    EraNote = T(r.EraName ?? ""),
                    ReignYears = reigning ? $"{sy}–今" : $"{sy}–{ey}",
                    DurationYears = dur,
                    AccessionKind = T(string.IsNullOrEmpty(r.AccessionKind) ? "继承" : r.AccessionKind),
                    AccessionAge = r.AccessionAge >= 0 ? T($"{r.AccessionAge} 岁") : "",
                    IsAbnormalAccession = r.IsAbnormalAccession,
                    EndKind = reigning ? "—" : T(string.IsNullOrEmpty(r.EndKind) ? "去世" : r.EndKind),
                    EndAge = reigning || r.EndAge < 0 ? "" : T($"{r.EndAge} 岁")
                });
            }
            return sec;
        }

        static WikiSection BuildSeeAlsoSection(EmpireWorld w, PolityRecord p, WikiArticleModel art, List<WikiWarItem> wars, TerritorySnapshot refSnap, Func<string, string> T)
        {
            var sec = new WikiSection { Id = "see_also", Title = T("参见") };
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
