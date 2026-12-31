using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;

namespace Orbis.Flat
{
    // The shell owns the textures and caches them across visits. Unit type is
    // also spelt out on the token, so colour is never its only identifier.
    internal static class BattleArtAtlas
    {
        // On the field a banner flies a blue or vermilion panel, with the
        // realm colour confined to the hoist. This also disambiguates civil wars.
        public static uint Standard(int side) => side == 0 ? 0x255CA6u : 0xAB3320u;
        public static Color32 StandardInk(int side) => ShellColors.Hex((int)Standard(side));

        public static Color RegimentalColour(RtsUnit unit)
        {
            uint rgb = unit.TeamRgb;
            var ink = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
            var trim = unit.Side == 0 ? new Color(.14f, .45f, .82f) : new Color(.84f, .22f, .12f);
            // Preserve the heraldic colour on the flag while reserving cool and
            // warm facings for the two armies, including civil wars.
            var colour = Color.Lerp(ink, trim, .75f);
            colour.a = .84f;
            return colour;
        }

        // Powder drill uses its own weapon classes. Share the same clothing
        // with the inspection camera even when the unit has no epoch spec.
        public static EeUnitSpec FirearmUniform(RtsUnit u) => EeUnitCatalog.Get(u.Weapon switch
        {
            RtsWeaponClass.DragoonCarbine or RtsWeaponClass.CaracolePistolier => EeUnitId.CuirassierDragoon,
            RtsWeaponClass.FlintlockLine or RtsWeaponClass.FieldCannon => EeUnitId.LineMusketeer,
            RtsWeaponClass.RifleSkirmisher => EeUnitId.BoltRifleman,
            RtsWeaponClass.OrientalHandgonne => EeUnitId.HandCannoneer,
            _ => EeUnitId.MatchlockPike
        });

        public static Texture2D ArmIcon(RtsArmType arm, EeDomain domain = EeDomain.Land) =>
            ShellArt.Icon(domain == EeDomain.Sea ? "sailboat" : domain == EeDomain.Air ? "plane" : arm switch
            {
                RtsArmType.Cavalry => "chess_knight",
                RtsArmType.Archer => "military",
                RtsArmType.Artillery => "rifle_shells",
                _ => "shield"
            });

        public static string TheaterIcon(EeBattleTheater theater) => theater switch
        {
            EeBattleTheater.Naval => "sailboat",
            EeBattleTheater.Littoral => "anchor",
            _ => "swords"
        };

        public static string TheaterName(EeBattleTheater theater) => theater switch
        {
            EeBattleTheater.Naval => "海战",
            EeBattleTheater.Littoral => "陆海战",
            _ => "野战"
        };
    }
}
