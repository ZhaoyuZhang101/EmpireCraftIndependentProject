namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
// 原版记的账(mod KingdomRulers "原版记的账"一节)：模组在纯数据君主下替原版记国的历任君主、君主总数、空位计时。
// 本作的国从编年读历任君主与总数(Realm.History)，也没有原版的空位计时，所以即位、离位都不另记。
public static partial class KingdomRulers
{
    private static void NoteAccession(Realm kingdom, Person body, long id, string name) { }

    private static void NoteDeparture(Realm kingdom) { }

    // 原版君主实体与纯数据君主互转、存档备份(mod "君主转换")：本作的君主从来就是 Realm.Ruler 一个人，没有两种存法，不用转。
    private static void Convert(bool backup = true) { }

    private static void Revert() { }

    private static void AdoptVanillaKing(Realm kingdom) { }
}
}
