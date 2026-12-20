// Generated from the EmpireCraft mod: Scripts/GeneralSystems/EmpireLaw/EmpireLawSystem.ClaimPerson.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Linq;

namespace EmpireCraft.Core
{

// 诉求查罪、论处的人物版(2026-12-02 朝堂人物纯数据化第 7 期第 4 步)：要罪名的诉求(TemporaryFaction.RequireCrimeTarget)以城为目标时
// 罪责主体是城主，纯净地图下城主多是没有实体的纯数据人(见 CityLeaders)。未发之罪本来就记在族谱上(RecordCrime(PersonView))，
// 这里照实体版的规矩按人查、按人论处(走 ExecuteVirtual，同一套量刑)，不为查罪落成。有实体的一律转回实体版
public static partial class EmpireLawSystem
{
    // 这人身上 kingdom 眼下究得了的一桩未发之罪(没有为空)。"过于强大"是拥兵的封国君主的罪，没有实体的人不领兵，不论
    public static CrimeRecord GetResolvableCrimeRecord(PersonView person, Realm kingdom)
    {
        if (person.Body != null) return GetResolvableCrimeRecord(person.Body, kingdom);
        PersonalClanIdentity identity = person.Identity;
        if (!person.Alive || identity == null || kingdom == null || !IsVirtualSubject(person)) return null;
        CleanupCrimeRecords(identity);
        if (identity.crime_records == null || identity.crime_records.Count <= 0) return null;
        if (!CanEnforceLawInEmpireScope(person, kingdom)) return null;
        foreach (CrimeRecord record in identity.crime_records)
        {
            if (record == null || record.resolved || (LawType)record.law_type == LawType.过于强大) continue;
            if (!InJurisdiction(record, kingdom)) continue;
            return record;
        }
        return null;
    }

    public static bool HasResolvableCrimeRecord(PersonView person, Realm kingdom) =>
        GetResolvableCrimeRecord(person, kingdom) != null;

    public static string GetResolvableCrimeName(PersonView person, Realm kingdom)
    {
        CrimeRecord record = GetResolvableCrimeRecord(person, kingdom);
        return record == null ? null : GetLawName((LawType)record.law_type);
    }

    // 诉求办成、按旧案论处(同实体版 TryEnforceCrimeForClaim)：罢了官、夺了爵的另记一条"落马"
    public static LawEnforcementContext TryEnforceCrimeForClaim(PersonView person, Realm kingdom)
    {
        if (person.Body != null) return TryEnforceCrimeForClaim(person.Body, kingdom);
        CrimeRecord record = GetResolvableCrimeRecord(person, kingdom);
        if (record == null) return null;

        record.discovered = true;
        record.discovered_timestamp = GameClock.Now;
        record.discovered_date = GameClock.DateText(record.discovered_timestamp);

        LawType lawType = (LawType)record.law_type;
        string lawName = GetLawName(lawType);
        // 论处后人可能已伏诛：名字先取
        string name = person.Name;
        LawEnforcementContext context = TryEnforceLaw(person, lawType, kingdom, ApplyRecordedOptionalPunishments, record.crime_date,
            record.amount);
        if (context == null) return null;
        if (context.AppliedPunishments != null && context.AppliedPunishments.Any(p =>
                p == PunishmentLevel.剥夺官职 || p == PunishmentLevel.剥夺爵位))
            LogOfficialFall(kingdom.GetEmpire(), kingdom, name, lawName);
        record.resolved = true;
        return context;
    }

    // 同 TranslateHelper.LogTemporaryFactionOfficialFall(那个要实体取名字、颜色)：没有实体的人名字按人取，颜色用本国的
    private static void LogOfficialFall(Empire empire, Realm kingdom, string name, string crimeName)
    {
        if (empire == null || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(crimeName)) return;
        new News(NewsKinds.temporary_faction_official_fall_log, name, LocalizeCrimeName(crimeName))
        {
            Color1 = kingdom?.GetColor()?.ColorText ?? Tint.Warning,
            Color2 = empire.CoreKingdom?.GetColor()?.ColorText ?? Tint.Warning,
        }.RecordIntoEmpire(empire);
    }
}
}
