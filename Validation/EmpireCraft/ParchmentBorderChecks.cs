using System;
using System.Linq;
using System.Threading;
using EmpireCraft.Core;

public static partial class RulesChecks
{
    public static void ParchmentBorders()
    {
        const int width = 96, height = 48;
        var ids = new int[width * height];
        int Index(int x, int y) => y * width + x;
        void Map(Func<int, int, int> owner)
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) ids[Index(x, y)] = owner(x, y);
        }
        byte[] Borders() => ParchmentBorderField.Build(ids, width, height, default);
        void Require(bool valid, string test)
        {
            if (!valid) throw new InvalidOperationException("Parchment border field: " + test);
        }

        Map((x, y) => x < 48 ? 1 : 257);
        var two = Borders();
        Require(two[Index(47, 24)] < two[Index(46, 24)] && two[Index(46, 24)] < two[Index(45, 24)] &&
            two[Index(40, 24)] == 255, "the broad inner wash fades with distance inside a realm");
        Require(two[Index(0, 24)] == two[Index(47, 24)] && two[Index(95, 24)] == two[Index(48, 24)],
            "the date line matches the same border in the middle of the map");
        Require(two[Index(44, 44)] < two[Index(44, 24)],
            "meridians converge towards the pole");
        Require(two[Index(2, 0)] < two[Index(2, 24)],
            "the terminal latitude ring stays connected");

        Map((x, y) => x >= 46 && x <= 48 ? -1 : 37);
        Require(Borders().All(d => d == 255), "a same-owner strait has no far political rim");
        Map((x, y) => x >= 46 && x <= 48 ? -1 : x < 46 ? 37 : 292);
        var before = (int[])ids.Clone();
        var strait = Borders();
        Require(strait[Index(45, 24)] < 255 && strait[Index(49, 24)] < 255,
            "a narrow strait between different realms retains its political rim on both shores");
        Require(ids.SequenceEqual(before), "the water wildcard never assigns political ownership to water");
        Map((x, y) => x < 48 ? 20 : 0);
        Require(Borders()[Index(47, 24)] == two[Index(47, 24)], "unclaimed land remains a frontier");
        Map((x, y) => -1);
        Require(Borders().All(d => d == 255), "open water has no political rim");
        Map((x, y) => y < 4 ? 8 : 7);
        Require(Borders()[Index(10, height - 1)] == 255, "opposite poles are never neighbours");

        var cancel = new CancellationTokenSource();
        cancel.Cancel();
        bool cancelled = false;
        try { ParchmentBorderField.Build(ids, width, height, cancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        cancel.Dispose();
        Require(cancelled, "discarded political views abort their distance calculation");
        Console.WriteLine("PASS parchment border distance: fade, distinct IDs, wrap, poles, islands, straits, wilderness and cancellation.");
    }
}
