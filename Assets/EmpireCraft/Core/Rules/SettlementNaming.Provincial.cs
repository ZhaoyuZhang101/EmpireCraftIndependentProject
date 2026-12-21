using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public static partial class SettlementNaming
    {
        static readonly string[] TraditionalEnds = { "家村","家庄","家莊","家寨","家集","家屯","村","庄","莊","寨","屯","湾","灣",
            "坪","营","營","帐","帳","镇","鎮","集","县","縣","町","城","斡耳朵","thorpe","field","ham","dorf","ton","stadt" };

        // The opening villages consulted local families before the first census
        // added clan records. Restore those lookups without generating new names.
        internal static void RestoreOpeningSurnames(IEnumerable<RuralSettlement> villages)
        {
            if (villages == null) return;
            foreach (var village in villages)
            {
                if (village?.name_origin != Surname || village.named_by_hand || village.fort || village.cleared) continue;
                var city = RuralSettlementSystem.CityOf(village);
                if (city != null && !Surnames.ContainsKey(city.Key)) LocalSurnames(city, "");
            }
        }

        // Strip exactly one suffix. Prefer a longer cultural inflection over
        // a shorter generic one, e.g. '家村' before '村'. Never strip a stem twice.
        static void RememberStem(RuralSettlement s, string culture, SettlementSetting rule, string origin)
        {
            string name=(s.name??"").Trim(), ending="";
            void Consider(IEnumerable<string> options)
            {
                foreach (string word in options)
                {
                    if (string.IsNullOrWhiteSpace(word) || word.Length <= ending.Length || word.Length >= name.Length) continue;
                    if (name.EndsWith(word,StringComparison.OrdinalIgnoreCase)) ending=word;
                }
            }
            Consider(TraditionalEnds);
            if (s.yurt)
            {
                Consider(Pool(culture, rule?.yurt_village_suffix,"YurtVillageSuffix"));
                Consider(Pool(culture, rule?.yurt_town_suffix,"YurtTownSuffix"));
            }
            Consider(Pool(culture, rule?.village_suffix,"VillageSuffix"));
            Consider(Pool(culture, rule?.terrain_suffix,"TerrainSuffix"));
            Consider(Pool(culture, rule?.surname_suffix,"SurnameSuffix"));
            Consider(Pool(culture, rule?.town_suffix,"TownSuffix"));
            string stem=name.Substring(0,name.Length-ending.Length).TrimEnd(' ','-','·');
            if (stem.Length==0) stem=name;
            s.name_stem=stem;
            s.name_origin=s.yurt ? "yurt" : ending.StartsWith("家",StringComparison.Ordinal) ? Surname :
                !string.IsNullOrEmpty(origin) ? origin : Terrain;
        }

        public static string PromoteNameForStage(RuralSettlement s,City city,SubordinateSettlementStage nextStage,
            bool becomingIndependentCity,HashSet<string> usedCityNames)
        {
            if (s==null || s.fort || s.named_by_hand) return s?.name;
            if (string.IsNullOrWhiteSpace(s.name)) RuralSettlementSystem.Label(s);
            string culture=city==null ? "" : CultureService.GetMainCulture(city,initialize:false);
            if(!CultureService.IsValidCulture(culture)) culture=CultureService.GetRealmCulture(city?.Realm);
            OnomasticsRule.ALL_CULTURE_RULE.TryGetValue(culture??"",out var config);
            var rule=config?.Settlement;
            string original=s.name??"";
            if(string.IsNullOrWhiteSpace(s.name_stem)) RememberStem(s,culture,rule,s.name_origin);
            string stem=s.name_stem;
            if (string.IsNullOrEmpty(stem)) return original;
            bool cjk=stem[0]>='\u3040' && stem[0]<='\u9fff';
            bool japanese=culture=="Japan";
            bool surname=s.name_origin==Surname || stem.Length==1;
            bool german=culture=="Germanic" || original.EndsWith("dorf",StringComparison.OrdinalIgnoreCase);
            bool yurt=s.yurt || s.name_origin=="yurt";
            string suffix;
            if (becomingIndependentCity || nextStage==SubordinateSettlementStage.LargeCity)
            {
                suffix=Pick(Pool(culture,rule?.city_suffix,null),s.id);
                if(string.IsNullOrWhiteSpace(suffix))
                    suffix=yurt ? (cjk ? "斡耳朵" : " Ordu") : japanese ? (cjk ? "城" : "-shi") :
                        cjk ? (surname ? "城" : "") : german ? "stadt" :
                        culture=="Arab" ? "" : "chester";
            }
            else if(nextStage>=SubordinateSettlementStage.Town)
            {
                suffix=Pick(Pool(culture,rule?.town_suffix,null),s.id);
                if(yurt) suffix=Pick(Pool(culture,rule?.yurt_town_suffix,null),s.id) ?? (cjk ? "大营" : " Camp");
                else if(japanese) suffix=cjk ? "町" : "-machi";
                else if(cjk && surname) suffix="家集";
                else if(cjk && (culture=="Huaxia" || culture=="China" || string.IsNullOrEmpty(suffix)))
                    suffix=Language()=="ch" ? "鎮" : "镇";
                else if(string.IsNullOrWhiteSpace(suffix) || !cjk && suffix[0]>='\u3040' && suffix[0]<='\u9fff')
                    suffix=german ? "burg" : culture=="Arab" ? "" : "ton";
            }
            else return original;
            string name=Join(stem,suffix);
            if(usedCityNames==null || !usedCityNames.Contains(name)) return name;
            string[] alternatives=cjk ? new[]{"城","邑","州","阳","陵","安"} : new[]{"burg","ford","ton","ville"};
            foreach (string end in alternatives)
            {
                string candidate=Join(stem,end);
                if(!usedCityNames.Contains(candidate))return candidate;
            }
            for(int i=2;;i++)
            {
                string candidate=name+" "+i;
                if(!usedCityNames.Contains(candidate))return candidate;
            }
        }
    }
}
