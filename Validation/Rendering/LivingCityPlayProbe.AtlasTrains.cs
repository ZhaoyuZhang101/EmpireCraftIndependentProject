#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckChartService(CityPanoramaWindow win,TownSite origin,Action<string> save,byte[] before)
        {
            var root=win.Root;
            var roads=demo.Roads;
            var book=roads.PassengerNetwork;
            var next=new List<IntercityRailRun>();
            foreach(int key in new[]{origin.Key,5,28})
            {
                var town=demo.FindSiteForCity(key);
                var sign=root.Q<Label>("atlas-platform-"+key);
                Report($"SIGN #{key} {sign?.text} rect={sign?.worldBound}");
                Press(sign);
                await Wait(()=>win.OpenedStation==key,"station board "+key,12);
                await Frames(4);
                double day=demo.PassengerDay;
                book.Departures(key,day,next,3);
                Check(next.Count>0 && root.Q<Label>("city-station-title").text.Contains(town.Name),"empty board or wrong station "+key);
                for(int i=0;i<next.Count;i++)
                {
                    var run=next[i];
                    string text=root.Q<Label>("city-departure-"+i).text;
                    Check(text.Contains(RegionalPassengerService.Number(run)) &&
                        text.Contains(RegionalPassengerService.Clock(book,key,run.DepartureDay,day)) &&
                        text.Contains(RegionalPassengerService.Clock(book,run.To,run.ArrivalDay,day)) &&
                        text.Contains(town.City.World.Cities[run.To].Name),"wrong departure at station "+key);
                    Report("SERVICE #"+key+" "+text.Replace("\r","").Replace("\n"," "));
                }
                var card=root.Q("city-station").worldBound;
                foreach(int id in new[]{origin.Key,5,28})
                    Check(!card.Overlaps(root.Q<Label>("atlas-platform-"+id).worldBound),"station card hides another departure board");
                save("atlas-timetable-"+key);
                if(key==origin.Key)
                {
                    // Check both directions of the shared chart inspector with
                    // pointer events on the actual canvas. The two cards must
                    // never stack on top of one another.
                    var canvas=root.Q("city-canvas");
                    bool touched=false;
                    foreach(var parcel in win.Shown.Assessment.Parcels)
                    {
                        var pt=win.WindowView.Pixel(parcel.Centre);
                        if(pt.X<5 || pt.Y<5 || pt.X>=win.WindowView.Width-5 || pt.Y>=win.WindowView.Height-5)continue;
                        var where=canvas.LocalToWorld(new UnityEngine.Vector2((float)pt.X,(float)pt.Y));
                        var target=canvas.panel.Pick(where);
                        if(target==null || target!=canvas && !canvas.Contains(target) || root.Q("city-station").worldBound.Contains(where))continue;
                        using var down=PointerDownEvent.GetPooled(new UnityEngine.Event{
                            type=UnityEngine.EventType.MouseDown,button=0,mousePosition=where});
                        down.target=target;target.SendEvent(down);
                        using var up=PointerUpEvent.GetPooled(new UnityEngine.Event{
                            type=UnityEngine.EventType.MouseUp,button=0,mousePosition=where});
                        up.target=target;target.SendEvent(up);
                        if(win.Picked<0)continue;
                        touched=true;
                        break;
                    }
                    await Frames(3);
                    Check(touched && win.OpenedStation<0 && root.Q("city-station").resolvedStyle.display==DisplayStyle.None,
                        "parcel and departure board overlap, picked="+win.Picked+" station="+win.OpenedStation);
                    // Pick an exposed station to switch back without first
                    // closing the parcel card via a test-only shortcut.
                    var visible=new[]{origin.Key,5,28}.FirstOrDefault(id=>
                    {
                        var label=root.Q<Label>("atlas-platform-"+id);
                        return label.panel.Pick(label.worldBound.center)==label;
                    });
                    Check(visible>0,"parcel card blocks every station");
                    Press(root.Q<Label>("atlas-platform-"+visible));await Frames(3);
                    Check(win.Picked<0 && win.OpenedStation==visible,"cannot reopen departure board");
                    Report("INSPECT station -> lot -> station OK");
                }
                Press(root.Q("city-station-close"));await Frames(3);
                Check(win.OpenedStation==-1,"close left a live train card");
            }
            // Inspecting a station is read-only. Advancing the campaign
            // clock for the motion sample below also advances town workers.
            var townState=demo.DevelopmentAt(origin.Key);
            Check(before.SequenceEqual(townState.CaptureWork()),"station inspection changed the work ledger");
            Report("INSPECT all three stations read-only. Beginning controlled calendar advance");
            var old=app.World.Day;
            try
            {
                book.Departures(origin.Key,demo.PassengerDay,next,24);
                var service=next.First(r=>r.To==5 || r.To==28);
                var chart=roads.CaptureChart(origin,true).Project();
                var terminal=demo.CityMaps.Access(origin.Key).Railway;
                CityPoint left=terminal.Stop-terminal.Axis*terminal.NegativeReach;
                CityPoint right=terminal.Stop+terminal.Axis*terminal.PositiveReach;
                TownRoadNetwork.ChartTrain SameTrain()=>win.TrainPositions.FirstOrDefault(x=>
                    x.Run.From==service.From && x.Run.To==service.To && x.Run.DepartureDay==service.DepartureDay);
                var previous=default(CityPoint);
                int count=0,tunnels=0,printed=win.Printed;
                double gap=0,distance=0;
                foreach(double fraction in new[]{.12,.24,.37,.51,.67,.79,.9})
                {
                    double when=service.DepartureDay+(service.ArrivalDay-service.DepartureDay)*fraction;
                    app.World.Day+=when-app.CalendarDay;
                    await Wait(()=>Math.Abs(SameTrain().Run.Progress-fraction)<.00025,"locomotive at "+fraction,35);
                    await Frames(3);
                    var mark=SameTrain();
                    double error=CityGeometry.SegmentDistance(mark.At,left,right,out _);
                    foreach(var line in chart.Rails)
                        for(int i=1;i<line.Points.Length;i++)
                            error=Math.Min(error,CityGeometry.SegmentDistance(mark.At,line.Points[i-1],line.Points[i],out _));
                    gap=Math.Max(gap,error);
                    var pt=win.WindowView.Pixel(mark.At);
                    Report($"MOTION {RegionalPassengerService.Number(mark.Run)} fraction={mark.Run.Progress:F3} pt={pt} scale={win.WindowView.Scale:F4} centre={win.WindowView.Centre} tunnel={mark.Underground} off={error:F3}m");
                    Check(pt.X>=0 && pt.Y>=0 && pt.X<win.WindowView.Width && pt.Y<win.WindowView.Height &&
                        mark.Along.Length>.99,"unlocatable locomotive");
                    if(mark.Underground)tunnels++;
                    if(count>0)distance+=(mark.At-previous).Length;
                    previous=mark.At;
                    if(count==3)
                    {
                        save("atlas-train");
                        // Every frame advances a bounded subset of towns.
                        // Start the freeze check only after this town has
                        // processed the explicit clock selection above.
                        double chosen=app.CalendarDay;
                        await Wait(()=>Math.Abs(townState.GameDay-chosen)<1e-7 &&
                            Math.Abs(townState.DevelopmentDay-chosen)<1e-7,"town clock catch-up",15);
                        var paused=townState.CaptureWork();
                        var frame=win.WindowView;
                        double motion=0;
                        int missing=0,prints=win.Printed;
                        for(int tick=0;tick<64;tick++)
                        {
                            if(tick==4)win.MoveAtlas(new UnityEngine.Vector2(3,1));
                            if(tick==24)win.MoveAtlas(new UnityEngine.Vector2(-3,-1));
                            await Frames(1);
                            var seen=SameTrain();
                            if(seen.Run.Link==null)missing++;
                            else motion=Math.Max(motion,(seen.At-mark.At).Length);
                        }
                        Report($"PAUSED frame count=64 clock={chosen:F7}/{app.CalendarDay:F7} ledger={paused.Length} bytes missing={missing} movement={motion:G6}m redraws={win.Printed-prints}");
                        Check(app.CalendarDay==chosen && paused.SequenceEqual(townState.CaptureWork()),
                            "train animation advanced paused settlement");
                        Check(missing==0 && motion<1e-6,"paused timetable moved or disappeared");
                        Check(Math.Abs(win.WindowView.Scale-frame.Scale)<1e-6 &&
                            (win.WindowView.Centre-frame.Centre).Length<.01,"opposite pans changed the regional view");
                        printed+=win.Printed-prints;
                    }
                    count++;
                }
                Report($"TRAINS samples={count} distance={distance:F2}m buried={tunnels} maxError={gap:F3}m redraws={win.Printed-printed}");
                Check(distance>20 && gap<2.5 && win.Printed-printed<3,"train missed the displayed line or repainted its map");
            }
            finally { app.World.Day=old; }
        }
    }
}
#endif
