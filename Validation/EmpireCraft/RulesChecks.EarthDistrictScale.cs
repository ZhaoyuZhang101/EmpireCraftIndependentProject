using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void EarthDistrictScale() => CheckDistrictScale(new[]{256,512,1024});

    // Include the large maps only when requested. A 4096-wide WorldData
    // allocates the global monthly climate arrays even for a tiny test town.
    public static void EarthDistrictAllWidths()
    {
        var widths=File.ReadAllText("Assets/ORBIS/Resources/ORBIS/FlatWorld/PlayerWidths.txt")
            .Split((char[])null,StringSplitOptions.RemoveEmptyEntries).Select(int.Parse);
        CheckDistrictScale(widths.ToArray());
    }

    static void CheckDistrictScale(int[] widths)
    {
        checks=0;
        const double tau=Math.PI*2, standard=.00152;
        foreach(int width in widths)
        {
            var map=new WorldData(width,width/2,"Earth streets",TerrainPreset.Earth);
            Array.Fill(map.Water,WaterKind.DeepOcean);
            int row=map.Height/2;
            int tile=map.Index(0,row);
            int coast=map.Index(width-1,7*map.Height/8);
            map.Water[tile]=map.Water[coast]=WaterKind.Land;
            var raw=new SettlementGround.Footing(-Math.PI+Math.PI/width,Math.PI/width,
                (float)(SettlementGround.MetreInTiles*tau/width),.75f);
            Check(DistrictFootprint.Project(map,raw).Scale==raw.Scale &&
                DistrictFootprint.TilesPerMetre(map)==SettlementGround.MetreInTiles,"unprojected legacy street");
            var labels=new int[map.Count];
            labels[tile]=1;
            labels[coast]=2;
            map.NaturalProvinces=NaturalProvinceMap.Restore(map,labels,3);
            Check(DistrictFootprint.Project(map,default).Scale==0,"unavailable footing acquired a street");
            var site=DistrictFootprint.Project(map,raw);
            Console.WriteLine($"Earth {width}x{map.Height} radians/m={site.Scale:R} cells/km={site.Scale*width*1000/tau:F4}");
            Check(Math.Abs(DistrictFootprint.TilesPerMetre(map)-standard*width/4096)<1e-12,
                $"Earth {width} did not scale the regional metre");
            Check(site.Scale==(float)(standard*tau/4096),$"Earth {width} changed the geographic span of a street");
            Check(site.Longitude==raw.Longitude && site.Latitude==raw.Latitude && site.RiverScore==raw.RiverScore,
                "projection moved the founding address");
            var world=new EmpireWorld(map,2026);
            var city=new City{World=world,Tile=tile,Id=0};
            world.Cities.Add(city);
            world.TileCity[tile]=0;
            city.Tiles.Add(tile);
            var district=DistrictFootprint.Capture(city,site);
            double cell=tau/width/site.Scale;
            Check(district.ContainsDisc(0,0,.4*cell) && !district.ContainsDisc(0,0,.55*cell),
                "zoning must still stop at the natural province");
            Check(district.Tile(-.8*cell,0)==map.Index(width-1,row) && !district.Contains(-.8*cell,0),
                "wrapped province boundary moved");
            Check(SettlementGround.TryFooting(map,tile,false,out var home),"dry island footing");
            Check(CityGatheringSites.FieldLocation(city,1,out double lon,out double lat),"initial field location");
            double dx=Math.Sin((lon-home.Longitude)*.5), dy=Math.Sin((lat-home.Latitude)*.5);
            double arc=2*Math.Asin(Math.Sqrt(dy*dy+Math.Cos(lat)*Math.Cos(home.Latitude)*dx*dx));
            Check(Math.Abs(arc/site.Scale-Math.Sqrt(9.25*9.25+8.46*8.46))<.001,"farm distance changed");
            // The same ruler must still respect the shorter high-latitude parallel.
            world.TileCity[coast]=0;
            city.Tiles.Add(coast);
            Check(SettlementGround.TryFooting(map,coast,true,out var harbour),"northern coastal footing");
            var north=DistrictFootprint.Project(map,harbour);
            var chart=DistrictFootprint.Capture(city,north);
            double parallel=cell*Math.Cos(north.Latitude);
            Check(north.Scale==site.Scale && chart.ContainsDisc(0,0,.4*parallel) &&
                !chart.ContainsDisc(0,0,.55*parallel),"high latitude coast clearance");
            Check(chart.Tile(.75*parallel,0)==map.Index(0,coast/width) &&
                !chart.Contains(.75*parallel,0),"northern dateline escaped province");
            foreach(var other in new[]{TerrainPreset.Continents,TerrainPreset.Archipelago,TerrainPreset.GreatContinent,TerrainPreset.InlandSea})
            {
                map.Preset=other;
                Check(DistrictFootprint.Project(map,raw).Scale==(float)(standard*tau/width),$"{other} ruler changed");
            }
        }
        Console.WriteLine($"Earth district scale PASS | {widths.Length} sizes | {checks} checks");
    }
}
