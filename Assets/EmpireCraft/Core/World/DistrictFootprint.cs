using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Snapshot captured on the simulation thread. A survey can outlive an
    // annexation or a stroke of the terrain brush, so the planner must never
    // read the live TileCity array on a worker thread.
    public sealed class DistrictFootprint : ICityDistrict
    {
        readonly int width, height, owner;
        readonly double longitude, latitude, sin, cos, radians;
        readonly HashSet<int> deeds;
        readonly NaturalProvinceMap geography;
        readonly int geographyRevision;
        int checkedRevision;
        public readonly int ProvinceCount;
        // Independent of the order of the saved tile list. A remote conquest
        // cannot invalidate every city's completed housing register.
        public readonly ulong DeedSignature;

        // On Earth the same model must subtend the same angle at every
        // resolution. Keep the largest playable globe's original metre.
        // Fictional maps retain their tile-based districts, and unsurveyed
        // maps still use the old regional scale.
        const double ReferenceTilesPerMetre=.00152;
        public static double ResolutionScale(WorldData map) =>
            map?.NaturalProvinces!=null && map.Preset==TerrainPreset.Earth
                ? (double)map.Width/WorldData.MaxWidth : 1;

        public static double TilesPerMetre(WorldData map) =>
            map?.NaturalProvinces==null ? SettlementGround.MetreInTiles : ReferenceTilesPerMetre*ResolutionScale(map);

        // A founding/harvest survey needs a generous dry buffer. Keep that
        // clearance independent from the actual metric street projection.
        // One scale from the first cottage through the metro, including all
        // members of a district, on both sides of a city limit.
        public static SettlementGround.Footing Project(WorldData map,SettlementGround.Footing survey)
        {
            if(map?.NaturalProvinces==null || survey.Scale<=0) return survey;
            float scale=(float)(TilesPerMetre(map)*2*Math.PI/map.Width);
            return new SettlementGround.Footing(survey.Longitude,survey.Latitude,scale,survey.RiverScore);
        }

        public static DistrictFootprint Capture(City city,SettlementGround.Footing origin) =>
            city?.World?.Map?.NaturalProvinces==null || origin.Scale<=0 ? null : new DistrictFootprint(city,origin);

        DistrictFootprint(City city,SettlementGround.Footing origin)
        {
            var world=city.World;
            width=world.Map.Width;
            height=world.Map.Height;
            longitude=origin.Longitude;
            latitude=origin.Latitude;
            sin=Math.Sin(latitude);
            cos=Math.Cos(latitude);
            radians=origin.Scale;
            owner=city.Id;
            geography=world.Map.NaturalProvinces;
            geographyRevision=geography.Revision;
            checkedRevision=world.TerritoryRevision;
            deeds=new HashSet<int>();
            var districts=new HashSet<int>();
            foreach(int tile in city.Tiles)
                if((uint)tile<(uint)world.TileCity.Length && world.TileCity[tile]==owner)
                {
                    if(!deeds.Add(tile))continue;
                    DeedSignature^=CityRng.Hash((ulong)width,tile,height);
                    int province=geography.ProvinceAt(tile);
                    if(province>0)districts.Add(province);
                }
            ProvinceCount=districts.Count;
        }

        // Called by the presentation thread once per check. A change on the
        // far side of the planet does not evict an otherwise valid town.
        public bool Matches(City city)
        {
            if(city?.World?.Map?.NaturalProvinces!=geography || city==null || !city.Alive ||
                city.Id!=owner || geography.Revision!=geographyRevision || deeds.Count!=city.Tiles.Count)return false;
            var world=city.World;
            if(checkedRevision==world.TerritoryRevision)return true;
            foreach(int tile in deeds) if(world.TileCity[tile]!=owner)return false;
            checkedRevision=world.TerritoryRevision;
            return true;
        }

        public bool Owns(int tile) => deeds.Contains(tile);
        // Same exponential projection as TownSite.Offset. Do not round to
        // the nearest centre: the far edge of a lot can be across the line.
        void Coordinates(double east,double north,out double lon,out double lat)
        {
            double length=Math.Sqrt(east*east+north*north);
            if(length<1e-10) {lon=longitude;lat=latitude;return;}
            double run=Math.Sin(length*radians)/length, up=Math.Cos(length*radians);
            lon=longitude+Math.Atan2(east*run,cos*up-sin*north*run);
            lat=Math.Asin(Math.Clamp(sin*up+cos*north*run,-1,1));
        }

        int Row(double lat)=>Math.Clamp((int)Math.Floor((lat/Math.PI+.5)*height),0,height-1);
        int Column(double lon)=>(int)Math.Floor((lon/(2*Math.PI)+.5)*width);
        int Index(int x,int y)=>y*width+((x%width)+width)%width;
        public int Tile(double east,double north)
        {
            Coordinates(east,north,out double lon,out double lat);
            return Index(Column(lon),Row(lat));
        }
        public bool Contains(double east,double north) => Owns(Tile(east,north));

        // This is an enclosing box on the sphere, including high-latitude
        // plots and those straddling the date line. Exp cannot expand distance.
        // A mixed box needs exact point tests or a smaller sub-box.
        public bool ContainsDisc(double east,double north,double radius) =>
            ContainsDisc(east,north,radius,null);

        // Outposts additionally require one specific province. Its tile set
        // was copied alongside the survey, before the worker was launched.
        public bool ContainsDisc(double east,double north,double radius,ISet<int> province)
        {
            Coordinates(east,north,out double lon,out double lat);
            double a=Math.Max(0,radius)*radians;
            int y0=Row(lat-a),y1=Row(lat+a);
            double spread=Math.Abs(lat)+a>=Math.PI*.5 ? Math.PI :
                Math.Asin(Math.Min(1,Math.Sin(a)/Math.Cos(lat)));
            int x0=Column(lon-spread),x1=Math.Min(x0+width-1,Column(lon+spread));
            for(int row=y0;row<=y1;row++)
                for(int x=x0;x<=x1;x++)
                {
                    int tile=Index(x,row);
                    if(!Owns(tile) || province!=null && !province.Contains(tile))return false;
                }
            return true;
        }

        // Exp does not expand distances. A cap at the midpoint with the
        // half-span added contains every smaller survey disc on this row.
        // Its latitude/longitude box therefore contains their boxes too.
        // Only answer if all touched tiles agree. Keep the original per-disc
        // queries at mixed boundaries, the poles and unusually large scales.
        public bool TryClassifyDiscRow(double west,double east,double north,double radius,out bool held)
        {
            held=false;
            double half=(east-west)*.5;
            double angle=(half+radius)*radians+1e-7; // extra angular room for projection roundoff
            double centre=west+half;
            if(!(half>0 && radius>=0 && radians>0 && angle<.1 &&
                Math.Abs(latitude)+(Math.Abs(centre)+Math.Abs(north))*radians+angle<1.45))return false;
            Coordinates(centre,north,out double lon,out double lat);
            int y0=Row(lat-angle),y1=Row(lat+angle);
            double spread=Math.Asin(Math.Sin(angle)/Math.Cos(lat));
            int x0=Column(lon-spread),x1=Column(lon+spread);
            if(x1-x0>8 || y1-y0>8)return false;
            held=Owns(Index(x0,y0));
            for(int y=y0;y<=y1;y++)
                for(int x=x0;x<=x1;x++)
                    if(Owns(Index(x,y))!=held)return false;
            return true;
        }

        public double RadiusAt(int era) => BuiltRadius(era,ProvinceCount);

        // Harvest reservations are made before the camera has visited a
        // capital. Use the same inhabited radius that its street survey will
        // clear, independent of camera position and of the era preview slider.
        // The settlement is the inhabited belt outside the founding stockade.
        // It belongs to the same province. A district cannot spawn satellite
        // hamlets in that province to absorb its population as a free site can.
        public const int SettlementPopulation=900;
        public const int ExpansionPopulation=15000;
        public static int CapitalEra(int tier,int population) =>
            tier<=0 ? 0 : tier<=2 ? (population>=SettlementPopulation ? 1 : 0) :
            tier>=8 ? 5 : tier>=6 ? 4 : population>=ExpansionPopulation ? 3 : 2;

        public static double OccupiedRadius(int era,int population,int provinces) =>
            Math.Min(BuiltRadius(era,provinces),Math.Sqrt(CityGrowth.TargetArea(era,population)/Math.PI));

        public static double BuiltRadius(int era,int provinces)
        {
            switch(era)
            {
                case 0: return 184;
                case 1: return 314;
                case 2: return 572;
                case 3: return 905;
                default: return provinces<2?905:
                    Math.Min(era==4?1340:CityGrowth.MaxRadius,1000+225*(provinces-1));
            }
        }
    }
}
