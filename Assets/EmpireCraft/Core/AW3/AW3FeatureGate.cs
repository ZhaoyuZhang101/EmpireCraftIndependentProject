using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Feature gate for AncientWarfare 3.0 (AW3) Spring & Autumn fusion systems.
    // Policy (confirmed 2026-11-30):
    //   1) Enabled by default for the Huaxia (华夏) cultural line.
    //   2) Any other culture can opt in cleanly from CultureRule.jsonc by adding
    //      "aw3_features" (all AW3 modules) or "aw3_<module>" (e.g. "aw3_schools",
    //      "aw3_court", "aw3_unrest", "aw3_diplomacy", "aw3_slavery") to
    //      setting.political_traits — requiring zero edits to PortTool-generated CultureRules.cs.
    //   3) World-level overrides in EmpireWorld.AW3.CultureFeatureOverrides take precedence.
    public static class AW3FeatureGate
    {
        public const string AllFeaturesTag = "aw3_features";
        public const string SchoolsFeature = "schools";
        public const string CourtFeature = "court";
        public const string UnrestFeature = "unrest";
        public const string DiplomacyFeature = "diplomacy";
        public const string SlaveryFeature = "slavery";

        public static bool IsEnabledForRealm(EmpireWorld w, Realm realm, string feature = null)
        {
            if (!AW3Systems.Enabled || w == null || realm == null || !realm.Alive) return false;
            string family = ResolveCultureFamily(realm);
            return IsEnabledForCulture(w, family, feature);
        }

        public static bool IsEnabledForCulture(EmpireWorld w, string cultureId, string feature = null)
        {
            if (!AW3Systems.Enabled || string.IsNullOrWhiteSpace(cultureId)) return false;
            string key = cultureId.Trim();

            if (w?.AW3?.CultureFeatureOverrides != null)
            {
                if (!string.IsNullOrEmpty(feature) &&
                    w.AW3.CultureFeatureOverrides.TryGetValue(key + ":" + feature, out bool featOverride))
                    return featOverride;
                if (w.AW3.CultureFeatureOverrides.TryGetValue(key, out bool cultOverride))
                    return cultOverride;
            }

            if (IsHuaxiaCulture(key)) return true;

            // Multi-civilization schools (2026-11-30): every recognized EmpireCraft civilization circle
            // has its own native schools (Huaxia, Western, Islamic, Dharmic, EastAsiaRim, Steppe,
            // AmericasAfrica), while synthetic/unknown test culture names stay off unless opted in.
            if (string.Equals(feature, SchoolsFeature, StringComparison.OrdinalIgnoreCase) &&
                AW3SchoolCatalog.ResolveCivCircle(key).HasValue)
                return true;

            // Opt-in via CultureRule.jsonc -> setting.political_traits without editing generated CultureRules.cs.
            try
            {
                if (string.Equals(key.GetInstitutionLine(), "Huaxia", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (key.HasPoliticalTrait(AllFeaturesTag))
                    return true;
                if (!string.IsNullOrEmpty(feature) && key.HasPoliticalTrait("aw3_" + feature))
                    return true;
            }
            catch { }

            return false;
        }

        public static bool IsHuaxiaCulture(string cultureId)
        {
            if (string.IsNullOrWhiteSpace(cultureId)) return false;
            string s = cultureId.Trim();
            if (string.Equals(s, "Huaxia", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "Culture_Huaxia", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("Huaxia_", StringComparison.OrdinalIgnoreCase))
                return true;
            if (s.IndexOf("华夏", StringComparison.Ordinal) >= 0 || s.IndexOf("華夏", StringComparison.Ordinal) >= 0)
                return true;
            try
            {
                if (CultureService.IsValidCulture(s) &&
                    string.Equals(InstitutionSystem.GetCultureLine(s), "Huaxia", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }
            return false;
        }

        public static string ResolveCultureFamily(Realm realm)
        {
            if (realm == null || !realm.HasCulture()) return "";
            if (!string.IsNullOrWhiteSpace(realm.Culture.Family))
                return realm.Culture.Family;
            if (!string.IsNullOrWhiteSpace(realm.Culture.Name))
                return realm.Culture.Name;
            return "";
        }

        public static AW3CivCircle? TryResolveRealmCivCircle(Realm realm)
        {
            string family = ResolveCultureFamily(realm);
            return AW3SchoolCatalog.ResolveCivCircle(family);
        }

        public static AW3CivCircle ResolveRealmCivCircle(Realm realm)
        {
            return TryResolveRealmCivCircle(realm) ?? AW3CivCircle.Huaxia;
        }
    }
}
