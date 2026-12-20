using System;

namespace Orbis.Flat
{
    public sealed partial class ZoningAndLandValueEngine
    {
        // Keep the road, parcel and doorway. Additional capacity is vertical
        // and still requires completed daylight work in the municipal ledger.
        // Sample a bounded grid from the immutable survey, never the live map.
        double HousingPressure()
        {
            var deeds=city.Site.District;
            if(deeds==null || city.Site.UnwalledVillage || city.Contracts!=null ||
                !Districts.Renewal || city.Population<6000 || city.Era<2)return 0;
            var field=city.Field;
            double radius=Math.Min(city.Site.HalfExtent,deeds.RadiusAt(city.Era));
            const int samples=36;
            double pitch=2*radius/samples;
            int good=0;
            for(int y=0;y<samples;y++)
            for(int x=0;x<samples;x++)
            {
                var offset=new CityPoint((x+.5)*pitch-radius,(y+.5)*pitch-radius);
                if(CityPoint.Dot(offset,offset)>radius*radius)continue;
                var point=city.Site.Centre+offset;
                if(!field.IsBlocked(point) && deeds.Contains(point.X,point.Y))good++;
            }
            // Reserve the rest of the dry belt for parks, utilities and streets.
            double usable=Math.Max(1,good)*pitch*pitch*.65;
            return Math.Clamp((CityGrowth.TargetArea(city.Era,city.Population)/usable-1)*.65,0,1);
        }

        int InfillStoreys(in Assessment p,CityBuilding b,double pressure)
        {
            if(pressure<=0 || p.District.Policy!=DistrictPolicy.Inherit ||
                p.Use is not (CivicUse.Homes or CivicUse.Flats or CivicUse.Towers) ||
                p.Lot.Zone is CityZone.Palace or CityZone.Industry or CityZone.Field or CityZone.Park ||
                b.ContractIndex>=0 || b.Facility!=null || b.Landmark!=0 || b.Construction!=0 ||
                b.VillageWork!=CountryTrade.None || city.IsHistoric(b.Centre) ||
                b.Kind is not (CityBuildingKind.House or CityBuildingKind.Villa or CityBuildingKind.Rowhouse or
                    CityBuildingKind.Midrise or CityBuildingKind.Slab))return 0;
            if(city.Era>=4 && p.Lot.Zone==CityZone.Old)return 0;
            ulong address=CityRng.Hash(city.Site.Seed+741,(long)b.Centre.X,(long)b.Centre.Y);
            // Stable addresses group along the best served streets first.
            // Increasing pressure admits more lots, without re-rolling the old.
            double access=(p.Access+p.Services+p.Value)/300.0;
            if((address%1000)*.001>=pressure*(.25+.7*access))return 0;
            if(city.Era<=3)return city.Era==2 ? 2 : 3;
            int floors=city.Era==4 ? 3+(int)(2*pressure) :
                4+(int)(pressure*(4+10*access))+(int)((address>>12)%3);
            if(b.Width<11 || b.Depth<9)floors=Math.Min(5,floors);
            return floors;
        }
    }
}
