#if UNITY_EDITOR
using System;
using UnityEngine;
using Fitting=Orbis.Flat.CityStreetFurniture.Kind;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Called by the street probe after the camera and municipal pass
        // settle. Sample the placed models, not the pre-clipping candidates.
        internal string CheckStreetFurniture()
        {
            if(!LampSurveyReady)return "STREET FURNITURE survey pending";
            var graph=plan.City.Graph;
            var spacing=new CityStreetFurniture();
            int seats=0,bins=0,poles=0,modern=0,checks=0;
            double gap=double.MaxValue,guide=double.MaxValue;
            void Test(CityPoint p,Fitting item)
            {
                double radius=CityStreetFurniture.Radius(item);
                if(!spacing.ClearAt(p,item))throw new InvalidOperationException($"duplicate {item} at {p}");
                spacing.Reserve(p,radius,item);
                if(plan.Layout.HeritageObstructs(p,radius-.01))
                    throw new InvalidOperationException($"{item} on greenway or protected site at {p}");
                if(furnitureClearance?.Blocked(p,p,0)==true || !changingFronts.ClearAt(p,item))
                    throw new InvalidOperationException($"{item} blocks a corner, sign or platform at {p}");
                if(ownStripes!=null)foreach(var (a,b) in ownStripes)
                {
                    double clearance=Math.Min(CityPoint.Distance(p,a),CityPoint.Distance(p,b))-radius;
                    if(clearance<1.64)throw new InvalidOperationException($"{item} on crossing at {p}");
                }
            }
            foreach(var lamp in visibleLights)
            {
                var p=new CityPoint(lamp.Pole.x,lamp.Pole.z);
                Test(p,Fitting.Lamp);poles++;
                if(lamp.Style<2)continue;
                modern++;
                foreach(int id in graph.EdgesNear(p,p,18))
                {
                    var edge=graph.Edges[id];
                    if(!edge.Alive)continue;
                    double half=graph.PavedHalfWidth(edge.Class);
                    double d=CityGeometry.SegmentDistance(p,graph.PA(edge),graph.PB(edge),out _);
                    double walk=.32+half*.163;
                    double driveGap=d-(half-walk)-.18;
                    if(driveGap<.06)throw new InvalidOperationException($"lamp on road {id} at {p}");
                    gap=Math.Min(gap,driveGap);
                    if(edge.Class is StreetClass.Lane or StreetClass.Expressway or StreetClass.Rail)continue;
                    double tactile=d-(half-.49*walk)-.18-.158;
                    if(tactile<0)throw new InvalidOperationException($"lamp on guide strip {id} at {p}");
                    guide=Math.Min(guide,tactile);
                }
            }
            foreach(var spot in visibleVerge)
            {
                var p=new CityPoint(spot.at.x,spot.at.z);
                var along=spot.turn*Vector3.right;
                double half=spot.item==Fitting.Bench?1.095:.506;
                if(spot.item==Fitting.Bench)seats++;else bins++;
                Test(p,spot.item);
                for(int i=-4;i<=4;i++)
                {
                    var at=p+new CityPoint(along.x,along.z)*(half*i/4);
                    if(graph.InPaving(at,.427) || vergeAccess.Parcels.Blocked(at,at,.482) ||
                        lightRail?.Occupied(at,at,.45)==true)
                        throw new InvalidOperationException($"{spot.item} crosses street or parcel at {at}");
                    checks++;
                }
            }
            string drive=gap==double.MaxValue?"n/a":gap.ToString("F3");
            string tactileGap=guide==double.MaxValue?"n/a":guide.ToString("F3");
            return $"STREET FURNITURE poles={poles} modern={modern} benches={seats} bins={bins} "+
                $"visible={ModernLampFittings}/{StreetBenches}/{StreetBins} lit={LampsOn}/{LampFittings} "+
                $"samples={checks} driveClear={drive} tactileClear={tactileGap}";
        }
    }
}
#endif
