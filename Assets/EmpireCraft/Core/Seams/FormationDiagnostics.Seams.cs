namespace EmpireCraft.Core
{
    // Hand-written half of FormationDiagnostics: why a realm does not go to war, for the report on why no empire forms.
    // The mod walks the base game's conditions one by one; here they are DiplomacyHelpers' (Core/Host/Stock.cs).
    public static partial class FormationDiagnostics
    {
        private static string WarGate(Realm kingdom)
        {
            if (kingdom == null || !kingdom.Alive) return "已亡";
            PersonView person = kingdom.RulerPerson();
            if (!person.Exists) return "没有君主";
            if (DecisionSystem.Def("empirecraft_war") == null) return "宣战谋划不存在";
            if (Schemes.Busy(person)) return $"君主正忙别的谋划({Schemes.Doing(person)})";
            if (!DiplomacySchemes.SkipsRulerGate(person))
            {
                int standing = DecisionSystem.Standing(person);
                if (standing < DiplomacySchemes.WarStanding) return $"君主资望 {standing} 档 < {DiplomacySchemes.WarStanding}";
                if (kingdom.GetRenown() < DiplomacySchemes.WarRealmRenown)
                    return $"国家声望 {kingdom.GetRenown()} < {DiplomacySchemes.WarRealmRenown}";
                if (person.Stat("warfare") < DiplomacySchemes.WarWarfare)
                    return $"君主武略 {person.Stat("warfare")} < {DiplomacySchemes.WarWarfare}";
            }
            if (DiplomacyLaws.WarBlocked) return "世界法则禁止AI宣战";
            if (!DiplomacyHelpers.isWarNeeded(kingdom))
                return $"眼下不打仗(兵{kingdom.Warriors()}、城{kingdom.CountCities()}；在打仗、停战未满年限，或兵太少)";
            return CorpsSystem.CannotFundWar(kingdom) ? "打不起仗(欠饷或国库太空)" : "条件都满足";
        }
    }
}
