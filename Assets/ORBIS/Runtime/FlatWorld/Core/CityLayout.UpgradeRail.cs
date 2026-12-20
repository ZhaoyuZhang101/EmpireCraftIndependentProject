using System;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        sealed partial class UpgradeSurvey
        {
            readonly CityRailTerminal station;
            readonly CityBuilding headhouse;
            readonly long stationJob;
            readonly bool platform;

            // The station may occupy a street which cannot close before
            // acceptance. Build the largest clear bay on its own reserved
            // plot. Never move the survey point to a nearby empty field.
            static CityBuilding StationBay(CityGrowth previous,CityGrowth target,CityParcelIndex held,
                CityParcelIndex standing,CityRailTerminal stop,out bool platform)
            {
                platform=false;
                var axis=stop.Axis;
                bool Clear(CityPoint[] box)=>target.Site.HoldsParcel(box) &&
                    !OnRoad(previous.Graph,box) && !held.Occupies(box) && !standing.Occupies(box);

                CityBuilding Bay(double along,double inward,double width,double depth,int levels)
                {
                    var centre=stop.Stop+axis*along-stop.Outward*inward;
                    var footprint=CityGeometry.Quad(centre,axis,width*.5,depth*.5);
                    if(!Clear(footprint))return null;
                    return new CityBuilding{Centre=centre,Axis=axis,Width=width,Depth=depth,
                        Storeys=levels,Kind=CityBuildingKind.Hall,Landmark=CityLandmarkKind.RailHall,
                        Footprint=footprint};
                }
                if(stop.Covered)
                    return Bay(0,0,5.36,3.54,1)??Bay(0,.12,3.12,2.68,1);

                if(stop.Hall)
                {
                    var hall=Bay(0,10.35,26.8,8.18,2);
                    for(int sign=-1;hall==null && sign<=1;sign+=2)
                        hall=Bay(sign*7.3,10.35,11.7,7.8,2)??Bay(sign*10.5,10.35,5.1,5.6,2);
                    if(hall!=null)
                    {
                        platform=Clear(CityGeometry.Quad(stop.Stop-stop.Outward*3.09,axis,17.51,1.32));
                        return hall;
                    }
                }

                // An uncovered halt starts with the waiting shelter. Leave
                // the track axis free for sleepers, rails and the work train.
                foreach(double offset in new[]{7.1,-7.1,0,14,-14})
                {
                    var shelter=Bay(offset,3.91,7.3,2.81,1);
                    if(shelter!=null)return shelter;
                }
                return null;
            }

            void PrintStation(CityLayout sheet,int phase)
            {
                if(headhouse==null || phase<LastClear || phase>=Open)return;
                int span=Open-LastClear;
                int course=1+(phase-LastClear)*Courses/span;
                sheet.UpgradeStation=headhouse.WithUpgrade(stationJob,course,false,LastClear,span,Duration,afterEra);
                sheet.UpgradeTerminal=station;
                sheet.UpgradePlatform=platform;
            }
        }
    }
}
