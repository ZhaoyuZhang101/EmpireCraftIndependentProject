using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        TownSite gateNation;
        TownCivilizationDemo gateDemo;
        CityGateStandard gateStandard;
        Vector3 standardWind;
        float standardRain, nextStandardWeather;
        FlatSkyRenderer standardSky;

        internal void SetGateNation(TownSite site,TownCivilizationDemo demo=null)
        {
            gateNation=site;
            gateDemo=demo;
            nextStandardWeather=0;
            standardSky=demo ? demo.GetComponent<FlatSkyRenderer>() : null;
        }

        void AddGateStandard(Bucket bucket,Mesh pole,Vector3 at,Quaternion rot,int tier,CityStreetHouses.Region region,float size=1)
        {
            if(gateStandard==null)
            {
                gateStandard=new CityGateStandard(true);
                UpdateGateStandards();
                meshes.Add(gateStandard.CloseMesh);
                prominent.Add(gateStandard.CloseMesh);
            }
            // At a distance a proxy still carries the gateway. Both the
            // pole and cloth must stay with it in the same culling bucket.
            prominent.Add(pole);
            var mast=at+Vector3.up*(CityGateStandard.Foot(tier,region)*size);
            AddModel(bucket,pole,mast,rot,size);
            AddModel(bucket,gateStandard.Cloth,mast,Quaternion.identity,size);
        }

        Mesh GateCloth(bool near)
        {
            if(near)return gateStandard.Cloth;
            bool first=!gateStandard.OverviewMesh;
            var mesh=gateStandard.Overview;
            if(first)meshes.Add(mesh);
            return mesh;
        }

        void UpdateGateStandards()
        {
            if(gateStandard==null || gateNation==null)return;
            float now=Time.unscaledTime;
            var live=gateDemo ? gateDemo.Streets : null;
            if(live?.Visible==true && live.Site?.City==gateNation.City)
            {
                gateStandard.Fly(gateNation.City,now,live.StandardClock,live.StandardWind,live.StreetRainAmount);
                return;
            }
            // A panorama can also be opened over the globe or another city.
            // Sample the flag's home climate, never the map camera's weather.
            if(now>=nextStandardWeather)
            {
                nextStandardWeather=now+.3f;
                var world=gateNation.City?.World?.Map;
                standardWind=world==null ? Vector3.zero : LivingCitySurface.RegionalWind(gateNation,world);
                standardRain=standardSky && standardSky.TrySampleRegionalPrecipitation(
                    PlanetCoordinateSystem.MapU(gateNation.Location),PlanetCoordinateSystem.MapV(gateNation.Location),out var d)
                    ? Mathf.Clamp01((1-d.HighIceFalloutShare)*d.SurfacePrecipKgM2Per6h/8f) : 0;
            }
            gateStandard.Fly(gateNation.City,now,now,standardWind,standardRain);
        }
    }
}
