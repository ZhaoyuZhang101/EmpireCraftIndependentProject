namespace Orbis.Flat
{
    public static class CityTransitPalette
    {
        // The printed network and the street signs share these route colours.
        // Keep adjacent routes distinct in both hue and luminance. Colour is
        // paired with the line number, never used to identify a service alone.
        static readonly (byte r,byte g,byte b)[] colours=
        {
            (26,105,178), (215,68,74), (0,138,107), (142,79,166),
            (218,126,16), (3,137,168), (176,52,119), (105,133,41),
            (75,79,155), (161,93,51), (32,111,104), (185,88,35)
        };

        public static (byte r,byte g,byte b) LineColour(int zeroBasedIndex) =>
            colours[(uint)zeroBasedIndex%(uint)colours.Length];
    }
}
