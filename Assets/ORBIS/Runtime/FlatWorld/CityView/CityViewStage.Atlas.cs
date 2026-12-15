using System;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        internal CityPoint PlanCentre=>new CityPoint(target.x,target.y);
        internal double PlanHalfHeight=>distance*Math.Tan(stageCam.fieldOfView*Math.PI/360);
        internal void FromPlan(CityPoint centre,double halfHeight)
        {
            target=new Vector2(Mathf.Clamp((float)centre.X,-extent,extent),Mathf.Clamp((float)centre.Y,-extent,extent));
            distance=Mathf.Clamp((float)(halfHeight/Math.Tan(stageCam.fieldOfView*Math.PI/360)),46,14000);
        }

        // When only the paper is visible advance the construction clock
        // without rendering the hidden MSAA camera or issuing a blit.
        internal void TickPlan()
        {
            if(!disposed && UnderConstruction)AdvancePreview();
        }
    }

    internal sealed partial class LivingCitySurface
    {
        // A near-camera queue may raise pressure on a road. An off-screen
        // road still gets its land-use and timetable forecast. Dwell time for
        // a bus at its stop is not congestion.
        internal float[] SampleTraffic(TownSite town,CityStreetGraph g,out int observations)
        {
            observations=0;
            if(!Visible || site!=town || Riders.Count==0 || g==null)return null;
            var loads=new float[g.Edges.Count];
            foreach(var car in Riders)
            {
                if(car.Wait>0 || car.AtScene)continue;
                var p=new CityPoint(car.At.x,car.At.y);
                int index=-1;
                double cost=double.MaxValue;
                foreach(int id in g.EdgesNear(p,p,19))
                {
                    var e=g.Edges[id];
                    if(e.Class==StreetClass.Rail)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    double d=CityGeometry.SegmentDistance(p,a,b,out _);
                    if(d>g.RoadHalfWidth(e.Class)+1.6)continue;
                    var v=(b-a).Normalized;
                    double error=d+5*(1-Math.Abs(v.X*car.Dir.x+v.Y*car.Dir.y));
                    if(error>=cost)continue;
                    cost=error;index=id;
                }
                if(index<0)continue;
                observations++;
                float slow=1-Mathf.Clamp01(car.Speed/BusCruise);
                loads[index]=Mathf.Clamp01(Mathf.Max(loads[index]+.12f,slow*.66f));
            }
            return observations==0?null:loads;
        }
    }
}
