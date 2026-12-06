using System;
using System.Collections.Generic;
using System.IO;
using Orbis.Flat;

internal static class EarthNaturalGeographyRegression
{
    public static void Run()
    {
        const string path = "Assets/ORBIS/Resources/ORBIS/FlatWorld/EarthNaturalGeography.bytes";
        if (!File.Exists(path)) throw new Exception("Earth natural geography data missing.");
        var atlas = EarthNaturalGeography.Read(File.ReadAllBytes(path));
        var majors = new HashSet<string>();
        foreach (var place in atlas.Places)
        {
            if (string.IsNullOrWhiteSpace(place.Name) || string.IsNullOrWhiteSpace(place.Kind) ||
                !(place.Longitude >= -180 && place.Longitude <= 180 && place.Latitude >= -90 && place.Latitude <= 90))
                throw new Exception("Invalid Earth geography label.");
            if (place.IsMajor && !majors.Add(place.Name)) throw new Exception("Duplicate major label " + place.Name);
            if (place.Name == "吉里巴斯" || place.Name == "阿拉斯加州" || place.Name == "卡累利阿共和国")
                throw new Exception("A political unit was used as a natural geography label: " + place.Name);
        }
        if (!majors.SetEquals(new[] { "亚洲", "欧洲", "非洲", "北美洲", "南美洲", "大洋洲", "南极洲",
                "太平洋", "大西洋", "印度洋", "北冰洋", "南大洋" }))
            throw new Exception("Earth requires seven continental and five ocean labels.");

        void At(double x, double y, WaterKind surface, string major, string region = "*")
        {
            var address = atlas.Lookup(x, y, surface);
            if (address.Major?.Name != major || !address.Major.IsMajor ||
                (region != "*" && address.Region?.Name != region))
                throw new Exception($"Earth ({x}, {y}) {surface} expected {major}/{region}, got {address.Major?.Name}/{address.Region?.Name}.");
        }

        const WaterKind land = WaterKind.Land, sea = WaterKind.DeepOcean;
        At(120.8, 37, land, "亚洲", "山东半岛");
        At(123.07, 39.93, land, "亚洲", "辽东半岛");
        At(115.5, 37.5, land, "亚洲", "华北平原");
        At(124.5, 44.8, WaterKind.River, "亚洲", "东北平原");
        At(114.3, 30.6, land, "亚洲", "长江中下游平原");
        At(121.48, 31.23, land, "亚洲", "长江三角洲");
        At(113.12, 23.03, land, "亚洲", "珠江三角洲");
        At(117.7, 30.13, land, "亚洲", null); // Huangshan uplands, south of the lower Yangtze.
        At(113.7, 22.4, WaterKind.ShallowOcean, "太平洋", "南海"); // Pearl estuary on its seaward side.
        At(105, 31, land, "亚洲", "四川盆地");
        At(89, 33, land, "亚洲", "青藏高原");
        At(-98, 39, land, "北美洲", "北美大平原");
        At(-60, -3, land, "南美洲", "亚马孙盆地");
        At(11, 24, land, "非洲", "撒哈拉沙漠");
        At(118, -26, land, "大洋洲", "澳大利亚西部高原");
        At(30, -90, land, "南极洲");
        At(55.75, 58, land, "欧洲");
        At(65, 58, land, "亚洲");
        At(28.7, 41.2, land, "欧洲");
        At(29.35, 41, land, "亚洲");
        At(32.1, 30.5, land, "非洲");
        At(33.7, 29.4, land, "亚洲", "西奈半岛");
        At(138.5, -4.1, land, "大洋洲");
        At(-157.85, 21.34, land, "大洋洲", "瓦胡岛");
        At(173.1211, 1.3698, land, "大洋洲", "塔拉瓦环礁"); // Small islet between native atlas centres.
        At(173.1211, 1.3698, sea, "太平洋", null);
        At(-19, 65, land, "欧洲", "冰岛");
        At(57.5, -20.25, land, "非洲", "毛里求斯岛");
        At(-40, 74, land, "北美洲", "格陵兰岛");
        At(18.7, 36.5, sea, "大西洋", "地中海");
        At(17.8, 42.4, sea, "大西洋", "亚得里亚海");
        At(117.6, 16, WaterKind.ShallowOcean, "太平洋", "南海");
        At(65, -15, sea, "印度洋", null);
        At(-45, -64, sea, "南大洋");
        At(3, 90, sea, "北冰洋", null);
        At(179.8, 0, sea, "太平洋", null);
        At(-179.8, 0, sea, "太平洋", null);
        At(540.2, 0, sea, "太平洋", null);
        At(51.6, 31.8, land, "亚洲", null);
        At(-87, 47.5, WaterKind.Lake, "北美洲", "苏必利尔湖");
        At(50.5, 42, WaterKind.Lake, "亚洲", "里海");
        foreach (double invalid in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            if (atlas.Lookup(invalid, 0, land).Major != null || atlas.Lookup(0, invalid, sea).Major != null)
                throw new Exception("A non-finite position returned an Earth geography label.");
        }
        foreach (byte[] invalid in new[] { new byte[4], new byte[] { 79, 78, 71, 49 } })
        {
            try { EarthNaturalGeography.Read(invalid); }
            catch (InvalidDataException) { continue; }
            catch (EndOfStreamException) { continue; }
            throw new Exception("Invalid Earth geography data was accepted.");
        }
        Console.WriteLine($"PASS Earth natural geography: {majors.Count} major labels, {atlas.Places.Count} labels total.");
    }
}
