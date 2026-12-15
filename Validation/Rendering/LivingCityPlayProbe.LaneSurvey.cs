// -cityMode LaneSurvey. Compare a prepared survey with the live synchronous
// service, then watch registration and the first ABPath on the shared engine.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetTransit
    {
        internal int ValidationLanes=>entries.Count;
        internal bool ValidationPending=>pendingLanes!=null && graph==null;
        internal bool ValidationInstalled=>pendingLanes==null && graph!=null;
        internal bool SameDirections(CityStreetTransit other)
        {
            if(entries.Count!=other.entries.Count)return false;
            for(int i=0;i<entries.Count;i++)
            {
                var a=entries[i];var b=other.entries[i];
                if(a==b || a.A!=b.A || a.B!=b.B || a.Id!=b.Id || a.Priority!=b.Priority ||
                    a.Half!=b.Half || a.Drive!=b.Drive || a.Length!=b.Length || a.Offset!=b.Offset ||
                    !a.Source.Equals(b.Source) || !a.End.Equals(b.End) || !a.Axis.Equals(b.Axis) ||
                    !a.Side.Equals(b.Side) || a.Shelter!=b.Shelter || a.MayTurn!=b.MayTurn ||
                    a.Sibling?.Id!=b.Sibling?.Id || a.Sibling?.B!=b.Sibling?.B)return false;
            }
            return true;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal CityStreetTransit.LaneSurvey ValidationSurvey=>laneSurvey;
        internal CityStreetTransit ValidationTransit=>transit;
        internal bool ValidationFootpaths=>routes!=null;
        internal CityStreetTransit CompareTransit(Vector3 point,CityStreetTransit.LaneSurvey prepared=null)=>
            new(navigation.Engine,plan,Roads.StreetMaps.Access(site.Key),point,SealedByWall,ownWalks,prepared);

        // This town's old gates become ring roads in era 4. Exercise its real
        // wall mask on detached candidates only, without enabling early motors.
        internal (int open,int closed,bool equal) CompareGateSurvey(CityStreetTransit.LaneSurvey prepared)
        {
            int original=closedSides;
            try
            {
                closedSides=0;
                using var opened=CompareTransit(frame.Centre);
                closedSides=15;
                using var shut=CompareTransit(frame.Centre);
                using var warmed=CompareTransit(frame.Centre,prepared);
                return (opened.ValidationLanes,shut.ValidationLanes,warmed.SameDirections(shut));
            }
            finally {closedSides=original;}
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckLaneSurvey()
        {
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            int Graphs()=>AstarPath.active.data.graphs.Count(g=>g?.name=="ORBIS · streets / right-hand traffic");
            CityMapLayer.PreviewEra=2;
            await CentreOn(site.Location,ppt*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 &&
                demo.Streets.Paved && demo.Streets.Rings?.Count>0,"historic walls",55);
            var view=demo.Streets;
            await Frames(20);
            Check(view.ValidationSurvey==null && view.ValidationTransit==null && view.Riders.Count==0 && Graphs()==0,
                "motor service in historic streets");
            var gates=new CityStreetTransit.LaneSurvey(view.Plan,demo.CityMaps.Access(site.Key).Parcels,view.Frame.Centre);
            await Wait(()=>gates.Complete,"gate survey",8);
            var wall=view.CompareGateSurvey(gates);
            Report($"GATES early motors={view.Riders.Count} open={wall.open} shut={wall.closed} same={wall.equal}");
            Check(!gates.Complete && wall.open>wall.closed && wall.equal && Graphs()==0,"gate order ignored at activation");

            await CentreOn(site.Location,ppt*2.35f);
            CityMapLayer.PreviewEra=5;
            await Wait(()=>demo.InStreets && view.Site.Key==site.Key && view.Plan.Era==5 && view.Paved &&
                view.ValidationSurvey?.Complete==true,"approach survey",55);
            var ready=view.ValidationSurvey;
            var origin=view.Frame.Centre;
            var focus=site.Offset(new Vector2(-1.65f,1.15f)*CityViewTerrain.TownMetresPerCityMetre);
            await CentreOn(focus,ppt*3.05f);
            Check(view.ValidationSurvey==ready && view.ValidationTransit==null && Graphs()==0 && view.Riders.Count==0,
                "approach installed a service");
            nav.BeginTownView(focus,ppt*3.5f,app.CalendarDay);
            await Wait(()=>view.Frame.PixelsPerMetre>=3.2f,"activation threshold",8);
            Check(view.ValidationFootpaths && view.ValidationTransit==null && Graphs()==0,"missed footpath-only frame");
            await Frames(1);
            var service=view.ValidationTransit;
            int start=Time.frameCount;
            Check(service!=null && !ready.Complete && view.ValidationSurvey==null && service.ValidationPending &&
                service.Queries==0 && Graphs()==0 && view.Riders.Count==0,"premature installation or missed survey");
            using(var cold=view.CompareTransit(view.Frame.Centre))
            using(var old=view.CompareTransit(origin))
                Check(service.SameDirections(cold) && !service.SameDirections(old),"stale centre or lane order");
            await Frames(1);
            int install=Time.frameCount-start;
            Check(service.ValidationInstalled && Graphs()==1 && service.Queries==0 && view.Riders.Count==0,
                "first graph registration");
            await Frames(1);
            int request=Time.frameCount-start;
            Check(service.Queries==1 && view.Riders.Count==0,"first route request");
            await Frames(1);
            int first=Time.frameCount-start;
            Report($"START shift={(view.Frame.Centre-origin).magnitude:F2}m graph=+{install} query=+{request} first=+{first} {view.ReportBuses()}");
            Check(install==1 && request==2 && first==3 && view.ValidationTransit==service &&
                view.Riders.Count==3 && view.BusCount==1 && view.Riders.Any(c=>c.Bus && c.Passenger!=null) &&
                view.Riders.Count(c=>!c.Bus && c.Paint>=1 && c.Paint<=5)==2,"first bus or cars changed");
            await CentreOn(focus,ppt*3.05f);
            Check(view.ValidationTransit==service && view.Riders.All(c=>c.Odometer==0),"hysteresis or pause");
            await CentreOn(focus,ppt*2.35f);
            await Wait(()=>view.ValidationSurvey?.Complete==true,"second approach",8);
            Check(view.ValidationTransit==null && Graphs()==0 && view.Riders.Count==0,"service survived withdrawal");
            await CentreOn(focus,ppt*1.8f);
            Check(view.ValidationSurvey==null && view.ValidationTransit==null && Graphs()==0,"stale approach");
            Report("WITHDRAW paused=True cars=0 graphs=0 survey=none");
        }
    }
}
#endif
