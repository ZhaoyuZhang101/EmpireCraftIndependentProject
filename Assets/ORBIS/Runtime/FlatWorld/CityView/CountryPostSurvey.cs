using System;
using System.Collections.Generic;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal static class CountryPostSurvey
    {
        static int Technology(TownSite site)
        {
            int tier=EmpireCraft.Core.TechnologySystem.GetEraTier(EmpireCraft.Core.TechnologySystem.GetCultureOf(site.City));
            return tier<=2?0:tier<6?2:tier<8?4:5;
        }

        // Called with the usual settlement revision check, not every frame.
        // A change of colours, land grant or ownership repaints an old sheet.
        internal static int Stamp(TownSite site)
        {
            var city=site?.City;
            var provinces=city?.World?.Map?.NaturalProvinces;
            if(provinces==null || !city.Alive || city.Realm==null || site.Population<2)return 0;
            int id=provinces.ProvinceAt(site.Tile);
            if(id<=0 || city.World.CityAt(site.Tile)!=city)return 0;
            int source=unchecked(((id*397^city.Realm.Id)*397^(int)city.Realm.Color)*397^provinces.Revision);
            return unchecked(source*397 ^ Technology(site));
        }

        // Only the resident province is sampled. The closure captures an
        // immutable chart and local tile set, never a live world or Unity object.
        internal static void Bind(CitySite target,TownSite site)
        {
            var city=site?.City;
            var state=city?.World;
            var world=state?.Map;
            var provinces=world?.NaturalProvinces;
            if(provinces==null || site.Scale<=0 || !city.Alive || city.Realm==null ||
                city.PioneerMotherRealmId>=0 || site.Population<2 || state.CityAt(site.Tile)!=city)return;
            int id=provinces.ProvinceAt(site.Tile);
            if(id<=0)return;
            var tiles=new HashSet<int>();
            foreach(int tile in provinces.TilesOf(id))
                if(state.CityAt(tile)==city)tiles.Add(tile);
            int w=world.Width,h=world.Height;
            double unit=site.Scale;
            var district=site.District;
            var projection=new PlanetLocalProjection(site.Location);
            int Owner(CityPoint p)
            {
                var location=PlanetCoordinateSystem.FromWorld(projection.Exp(p.X*unit,p.Y*unit),default,1);
                double u=PlanetCoordinateSystem.MapU(location);
                int x=(int)Math.Floor((u-Math.Floor(u))*w);
                int y=Math.Max(0,Math.Min(h-1,(int)Math.Floor(PlanetCoordinateSystem.MapV(location)*h)));
                int i=y*w+Math.Min(w-1,x);
                return tiles.Contains(i)?i:-1;
            }
            int era=Technology(site);
            bool Owned(CityPoint p,double radius)=>district.ContainsDisc(p.X,p.Y,radius,tiles);
            target.CountryClaim=new CountryPostClaim(id,city.Realm.Id,city.Realm.Color,site.Population,era,Owner,
                district!=null?Owned:null);
        }
    }
}
