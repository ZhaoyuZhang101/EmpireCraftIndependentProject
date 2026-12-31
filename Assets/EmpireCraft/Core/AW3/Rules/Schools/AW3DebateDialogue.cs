using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum AW3DebateMood : byte
    {
        Calm = 0,
        Assertive = 1,
        Rebuttal = 2,
        Accord = 3,
        Triumph = 4
    }

    public sealed class AW3DebateLine
    {
        public int Round;
        public int SpeakerSlot; // 0 = First speaker (left), 1 = Second speaker (right), -1 = Academy assembly verdict
        public int SpeakerPersonId = -1;
        public string SpeakerName = "";
        public string SchoolId = "";
        public string SchoolName = "";
        public string CivShortName = "";
        public string PhaseTag = "";
        public string SpeechText = "";
        public AW3DebateMood Mood = AW3DebateMood.Calm;
        public float FirstScoreAfter;
        public float SecondScoreAfter;
    }

    public sealed class AW3DebateScript
    {
        public int WardrobeEra = 2;
        public ResidentLikeness? FirstLikeness, SecondLikeness;
        public long DebateId;
        public long AcademyId = -1;
        public string AcademyName = "";
        public int AcademyLevel = 1;
        public string ArchitectureFamily = "Huaxia";
        public AW3CivCircle CivCircle = AW3CivCircle.Huaxia;
        public int CityId = -1;
        public string CityName = "";
        public string RealmName = "";
        public int Year;
        public string TopicId = "";
        public string TopicName = "";
        public bool IsGrandExchange;
        public bool CrossCiv;
        public int FirstSpeakerId = -1;
        public string FirstSpeakerName = "";
        public string FirstSchoolId = "";
        public uint FirstSchoolRgb = 0xC94B38u;
        public int SecondSpeakerId = -1;
        public string SecondSpeakerName = "";
        public string SecondSchoolId = "";
        public uint SecondSchoolRgb = 0x5B7DB8u;
        public float FinalFirstScore;
        public float FinalSecondScore;
        public AW3DebateOutcome FinalOutcome = AW3DebateOutcome.Draw;
        public int AudienceCount = 6;
        public List<AW3DebateLine> Lines = new List<AW3DebateLine>();
    }

    // Pure C# deterministic philosophical debate & grand-exchange dialogue generator for the 3D Academy Interior stage.
    public static class AW3DebateDialogue
    {
        public static AW3DebateScript BuildScript(EmpireWorld w, AW3SchoolDebateRecord d)
        {
            if (d == null) return null;

            AW3AcademyRecord acad = null;
            if (w?.AW3?.Schools?.Academies != null)
            {
                for (int i = 0; i < w.AW3.Schools.Academies.Count; i++)
                {
                    var a = w.AW3.Schools.Academies[i];
                    if (a != null && (a.AcademyId == d.AcademyId || (d.AcademyId <= 0 && a.CityId == d.CityId)))
                    {
                        acad = a;
                        if (a.AcademyId == d.AcademyId) break;
                    }
                }
            }

            var def1 = AW3SchoolCatalog.FindSchool(d.FirstSchoolId);
            var def2 = AW3SchoolCatalog.FindSchool(d.SecondSchoolId);
            AW3SchoolRecord rec1 = null, rec2 = null;
            if (w?.AW3?.Schools?.Schools != null)
            {
                w.AW3.Schools.Schools.TryGetValue(d.FirstSchoolId ?? "", out rec1);
                w.AW3.Schools.Schools.TryGetValue(d.SecondSchoolId ?? "", out rec2);
            }

            AW3CivCircle civ1 = def1?.OriginCivCircle ?? AW3CivCircle.Huaxia;
            AW3CivCircle civ2 = def2?.OriginCivCircle ?? AW3CivCircle.Western;
            string civ1Short = AW3SchoolCatalog.CivCircleShortName(civ1);
            string civ2Short = AW3SchoolCatalog.CivCircleShortName(civ2);
            string s1Name = def1?.Name ?? AW3SchoolCatalog.SchoolName(d.FirstSchoolId);
            string s2Name = def2?.Name ?? AW3SchoolCatalog.SchoolName(d.SecondSchoolId);
            string doc1 = TrimPeriod(def1?.Doctrine ?? "明理致用，经世济民");
            string doc2 = TrimPeriod(def2?.Doctrine ?? "格物穷理，推陈出新");
            string work1 = PickWork(rec1, def1, d.FirstSchoolId);
            string work2 = PickWork(rec2, def2, d.SecondSchoolId);

            int level = Math.Max(1, Math.Min(3, acad != null ? acad.Level : Math.Max(1, d.AcademyLevel)));
            string archFam = acad != null && !string.IsNullOrEmpty(acad.ArchitectureFamily) ? acad.ArchitectureFamily : "Huaxia";
            AW3CivCircle hallCiv = acad != null ? acad.CivCircle : civ1;
            string acadName = !string.IsNullOrEmpty(d.AcademyName) ? d.AcademyName : (acad != null ? acad.Name : d.CityName + "书院");
            int year = w != null ? w.StartYear + d.Month / 12 : Math.Max(1, d.Month / 12 + 1);
            bool crossCiv = civ1 != civ2;
            bool exchange = d.IsGrandExchange;

            float fFinal = Math.Max(10f, d.FirstScore);
            float sFinal = Math.Max(10f, d.SecondScore);
            float mid = (fFinal + sFinal) * 0.5f;

            int cityId = acad?.CityId ?? d.CityId;
            var host = w != null && cityId >= 0 && cityId < w.Cities.Count ? w.Cities[cityId] : null;
            var script = new AW3DebateScript
            {
                WardrobeEra = BuildingInteriorBuilder.WardrobeEra(host),
                FirstLikeness = ResidentLikeness.Find(w, d.FirstSpeakerId),
                SecondLikeness = ResidentLikeness.Find(w, d.SecondSpeakerId),
                DebateId = d.DebateId,
                AcademyId = acad != null ? acad.AcademyId : d.AcademyId,
                AcademyName = acadName,
                AcademyLevel = level,
                ArchitectureFamily = archFam,
                CivCircle = hallCiv,
                CityId = d.CityId,
                CityName = d.CityName,
                RealmName = d.RealmName,
                Year = year,
                TopicId = d.TopicId,
                TopicName = string.IsNullOrEmpty(d.TopicName) ? AW3DebateTopicId.DisplayName(d.TopicId) : d.TopicName,
                IsGrandExchange = exchange,
                CrossCiv = crossCiv,
                FirstSpeakerId = d.FirstSpeakerId,
                FirstSpeakerName = d.FirstSpeakerName,
                FirstSchoolId = d.FirstSchoolId,
                FirstSchoolRgb = def1 != null ? def1.ColorRgb : 0xC94B38u,
                SecondSpeakerId = d.SecondSpeakerId,
                SecondSpeakerName = d.SecondSpeakerName,
                SecondSchoolId = d.SecondSchoolId,
                SecondSchoolRgb = def2 != null ? def2.ColorRgb : 0x5B7DB8u,
                FinalFirstScore = fFinal,
                FinalSecondScore = sFinal,
                FinalOutcome = d.Outcome,
                AudienceCount = level >= 3 ? 10 : (level == 2 ? 6 : 4)
            };

            string topicArg1 = TopicArgument(d.TopicId, def1, true);
            string topicArg2 = TopicArgument(d.TopicId, def2, false);
            string greeting1 = OpeningSalutation(civ1, acadName, d.SecondSpeakerName, exchange);
            string greeting2 = ResponseSalutation(civ2, d.FirstSpeakerName, crossCiv, exchange);

            // Round 1: First speaker opens the floor
            script.Lines.Add(new AW3DebateLine
            {
                Round = 1,
                SpeakerSlot = 0,
                SpeakerPersonId = d.FirstSpeakerId,
                SpeakerName = d.FirstSpeakerName,
                SchoolId = d.FirstSchoolId,
                SchoolName = s1Name,
                CivShortName = civ1Short,
                PhaseTag = "开宗明义",
                SpeechText = $"{greeting1}今日论「{script.TopicName}」，我{s1Name}以「{doc1}」为本，窃以为{topicArg1}。",
                Mood = AW3DebateMood.Assertive,
                FirstScoreAfter = Lerp(mid, fFinal, 0.35f) + 3.0f,
                SecondScoreAfter = Lerp(mid, sFinal, 0.25f)
            });

            // Round 2: Second speaker responds from their own tradition
            script.Lines.Add(new AW3DebateLine
            {
                Round = 2,
                SpeakerSlot = 1,
                SpeakerPersonId = d.SecondSpeakerId,
                SpeakerName = d.SecondSpeakerName,
                SchoolId = d.SecondSchoolId,
                SchoolName = s2Name,
                CivShortName = civ2Short,
                PhaseTag = exchange ? "登坛应和" : "登坛应辩",
                SpeechText = exchange
                    ? $"{greeting2}贵派所言甚有深意；而我{civ2Short}{s2Name}素重「{doc2}」，观「{script.TopicName}」一事，亦主张{topicArg2}。"
                    : $"{greeting2}此论虽善，却未尽其理！我{civ2Short}{s2Name}立「{doc2}」之旨，以为治「{script.TopicName}」当以{topicArg2}为先！",
                Mood = exchange ? AW3DebateMood.Accord : AW3DebateMood.Rebuttal,
                FirstScoreAfter = Lerp(mid, fFinal, 0.42f),
                SecondScoreAfter = Lerp(mid, sFinal, 0.48f) + 2.5f
            });

            // Round 3: First speaker cites canonical text
            script.Lines.Add(new AW3DebateLine
            {
                Round = 3,
                SpeakerSlot = 0,
                SpeakerPersonId = d.FirstSpeakerId,
                SpeakerName = d.FirstSpeakerName,
                SchoolId = d.FirstSchoolId,
                SchoolName = s1Name,
                CivShortName = civ1Short,
                PhaseTag = "援经据典",
                SpeechText = exchange
                    ? $"昔本派先贤著《{work1}》，详述此间法度。今与{d.SecondSpeakerName}同堂切磋，方觉两家虽出{civ1Short}、{civ2Short}，实可相资为用。"
                    : $"请观本派典籍《{work1}》所载：若徒尚{ShortTrait(def2)}而失其本，则国政难久；唯守「{doc1}」，方能使「{script.TopicName}」长治久安！",
                Mood = exchange ? AW3DebateMood.Calm : AW3DebateMood.Assertive,
                FirstScoreAfter = Lerp(mid, fFinal, 0.68f) + (fFinal >= sFinal ? 3.5f : 0f),
                SecondScoreAfter = Lerp(mid, sFinal, 0.56f)
            });

            // Round 4: Second speaker counters or synthesizes with their classic
            script.Lines.Add(new AW3DebateLine
            {
                Round = 4,
                SpeakerSlot = 1,
                SpeakerPersonId = d.SecondSpeakerId,
                SpeakerName = d.SecondSpeakerName,
                SchoolId = d.SecondSchoolId,
                SchoolName = s2Name,
                CivShortName = civ2Short,
                PhaseTag = exchange ? "互鉴印证" : "针锋相对",
                SpeechText = exchange
                    ? $"诚哉斯言！我派《{work2}》亦有相通之论。若将贵派「{ShortTrait(def1)}」与我派「{ShortTrait(def2)}」参合推演，必为{acadName}开一代新风。"
                    : $"不然！《{work2}》明言时移世易，岂可拘泥一端？当今天下多故，{d.FirstSpeakerName}所陈之策恐缓不济急，不若行我{s2Name}「{ShortTrait(def2)}」之道！",
                Mood = exchange ? AW3DebateMood.Accord : AW3DebateMood.Rebuttal,
                FirstScoreAfter = Lerp(mid, fFinal, 0.72f),
                SecondScoreAfter = Lerp(mid, sFinal, 0.80f) + (sFinal > fFinal ? 3.5f : 0f)
            });

            // Round 5: First speaker delivers decisive elaboration
            bool firstWins = d.Outcome == AW3DebateOutcome.DecisiveFirstWin || d.Outcome == AW3DebateOutcome.NarrowFirstWin;
            bool secondWins = d.Outcome == AW3DebateOutcome.DecisiveSecondWin || d.Outcome == AW3DebateOutcome.NarrowSecondWin;
            script.Lines.Add(new AW3DebateLine
            {
                Round = 5,
                SpeakerSlot = 0,
                SpeakerPersonId = d.FirstSpeakerId,
                SpeakerName = d.FirstSpeakerName,
                SchoolId = d.FirstSchoolId,
                SchoolName = s1Name,
                CivShortName = civ1Short,
                PhaseTag = exchange ? "会通大义" : "穷理析微",
                SpeechText = exchange
                    ? $"今日于{acadName}得闻高论，胜读十年书。愿录今日讲义藏于院阁，令后学兼通{s1Name}与{s2Name}之长！"
                    : (firstWins
                        ? $"诸君试思之：无本之木何以参天？{ShortTrait(def1)}乃百政之基，今日辨明「{script.TopicName}」是非，正欲令天下知所趋向！"
                        : $"虽与{d.SecondSpeakerName}见解各异，然我{s1Name}守道不移，今日纵未尽折众心，后世必有明辨者！"),
                Mood = exchange ? AW3DebateMood.Accord : (firstWins ? AW3DebateMood.Triumph : AW3DebateMood.Assertive),
                FirstScoreAfter = Lerp(mid, fFinal, 0.94f),
                SecondScoreAfter = Lerp(mid, sFinal, 0.88f)
            });

            // Round 6: Second speaker closing statement
            script.Lines.Add(new AW3DebateLine
            {
                Round = 6,
                SpeakerSlot = 1,
                SpeakerPersonId = d.SecondSpeakerId,
                SpeakerName = d.SecondSpeakerName,
                SchoolId = d.SecondSchoolId,
                SchoolName = s2Name,
                CivShortName = civ2Short,
                PhaseTag = "终极陈词",
                SpeechText = exchange
                    ? $"善！他日游学四方，必将今日{acadName}会讲之义播于诸邦，使{civ1Short}与{civ2Short}文脉交辉！"
                    : (secondWins
                        ? $"大道贵在行之有效！今日于{acadName}众贤之前，我{s2Name}以实理析「{script.TopicName}」，愿诸生明察其要！"
                        : $"领教{d.FirstSpeakerName}雄辩！今日虽暂逊半筹，他日重登讲坛，必再以新著相质！"),
                Mood = exchange ? AW3DebateMood.Triumph : (secondWins ? AW3DebateMood.Triumph : AW3DebateMood.Calm),
                FirstScoreAfter = fFinal,
                SecondScoreAfter = sFinal
            });

            // Round 7: Full Academy Assembly Verdict
            string verdictText = !string.IsNullOrEmpty(d.Summary)
                ? d.Summary
                : $"满堂诸生评议已毕：{d.FirstSpeakerName}（{fFinal:0.0}）与{d.SecondSpeakerName}（{sFinal:0.0}）于{acadName}论「{script.TopicName}」落幕。";
            script.Lines.Add(new AW3DebateLine
            {
                Round = 7,
                SpeakerSlot = -1,
                SpeakerPersonId = -1,
                SpeakerName = acadName + " · 满堂评议",
                SchoolId = "",
                SchoolName = AW3SchoolCatalog.AcademyTierRankName(level) + "学院",
                CivShortName = AW3SchoolCatalog.CivCircleShortName(hallCiv),
                PhaseTag = exchange ? "会讲纪要" : "满堂定论",
                SpeechText = verdictText,
                Mood = AW3DebateMood.Triumph,
                FirstScoreAfter = fFinal,
                SecondScoreAfter = sFinal
            });

            return script;
        }

        static string OpeningSalutation(AW3CivCircle civ, string acadName, string opponent, bool exchange)
        {
            string act = exchange ? "登堂会讲" : "同席论辩";
            switch (civ)
            {
                case AW3CivCircle.Western: return $"承蒙{acadName}之邀，得与{opponent}阁下{act}。";
                case AW3CivCircle.Islamic: return $"愿智慧之光普照{acadName}，幸会{opponent}学者于此{act}。";
                case AW3CivCircle.Dharmic: return $"合十敬礼{acadName}诸大德，今日与{opponent}论师{act}。";
                case AW3CivCircle.Steppe: return $"长生天佑护，今日在{acadName}当着众贤之面与{opponent}{act}！";
                case AW3CivCircle.EastAsiaRim: return $"拜谢{acadName}设席，愿向{opponent}先生请益并{act}。";
                case AW3CivCircle.AmericasAfrica: return $"日月为证，今日在{acadName}圣坛与{opponent}智者{act}。";
                default: return $"诸君肃静！今日幸聚{acadName}，得与{opponent}先生{act}。";
            }
        }

        static string ResponseSalutation(AW3CivCircle civ, string first, bool crossCiv, bool exchange)
        {
            if (exchange && crossCiv) return $"远道而来，闻{first}先生所论，令我大开眼界！";
            switch (civ)
            {
                case AW3CivCircle.Western: return $"{first}先生所言颇具条理，然依理性推演，尚有可商之处。";
                case AW3CivCircle.Islamic: return $"{first}学者引经析义，诚然可敬，容我以实证补陈一二。";
                case AW3CivCircle.Dharmic: return $"{first}论师所立之宗，尚须以因明三支细加检验。";
                case AW3CivCircle.Steppe: return $"{first}先生所说固然文雅，然草原与天下大势岂止于此！";
                default: return $"{first}先生高论已悉，敢陈愚见以相质正。";
            }
        }

        static string TopicArgument(string topicId, AW3SchoolDefinition def, bool first)
        {
            switch (topicId ?? "")
            {
                case AW3DebateTopicId.Livelihood:
                case AW3DebateTopicId.Famine:
                    return first ? "安民足食为立国之本，轻徭薄赋方能聚民心" : "兴修仓廪与统筹财用并行，乃可备荒济世";
                case AW3DebateTopicId.War:
                case AW3DebateTopicId.Defense:
                case AW3DebateTopicId.Aggression:
                    return first ? "兵者国之大事，唯严明赏罚与备战不殆方可保境" : "止戈为武，兼顾城防奇正与外交纵横方能制胜";
                case AW3DebateTopicId.Peace:
                case AW3DebateTopicId.Diplomacy:
                    return first ? "修文德以怀远人，立信义于盟会乃长久之道" : "度势合纵、知彼知己，方能化干戈为玉帛";
                case AW3DebateTopicId.Order:
                    return first ? "礼法有序、名分既定，则上下相安而百官奉职" : "明法度、严赏罚，纲纪既立则天下自安";
                case AW3DebateTopicId.Institutions:
                    return first ? "宪纲官制当循公义与理性而立，使贤能各得其位" : "审时变法、因势利导，破旧弊方能使国家日新";
                case AW3DebateTopicId.Commerce:
                    return first ? "通商惠工、货畅其流，则国库丰盈而民力自盛" : "本末相济、平准物价，不使豪强兼并伤农";
                case AW3DebateTopicId.Technology:
                case AW3DebateTopicId.Medicine:
                case AW3DebateTopicId.Epidemic:
                    return first ? "格物致知、精研器用医术，实为济世利民之要" : "以实测验其真伪，广传格致之学于天下书院";
                default:
                    return def != null ? TrimPeriod(def.Doctrine) : "明体达用，务求实效";
            }
        }

        static string ShortTrait(AW3SchoolDefinition def)
        {
            if (def == null) return "经世实学";
            var w = def.Direction;
            if (w.Order >= 0.75f) return "礼法纲纪";
            if (w.Technology >= 0.72f) return "格物致知";
            if (w.War >= 0.70f) return "强兵尚武";
            if (w.Commerce >= 0.68f) return "通商富国";
            if (w.Peace >= 0.72f) return "仁和弭兵";
            return "厚生教化";
        }

        static string PickWork(AW3SchoolRecord rec, AW3SchoolDefinition def, string schoolId)
        {
            if (rec != null && rec.Works != null && rec.Works.Count > 0 && !string.IsNullOrEmpty(rec.Works[0]))
                return rec.Works[0];
            var masters = AW3SchoolCatalog.GetMastersForSchool(schoolId);
            for (int i = 0; i < masters.Count; i++)
                if (masters[i].Works != null && masters[i].Works.Length > 0)
                    return masters[i].Works[0];
            return (def != null ? def.Name : "先贤") + "要义";
        }

        static string TrimPeriod(string s) => string.IsNullOrEmpty(s) ? "" : s.Trim().TrimEnd('。', '！', '!', '.');
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
