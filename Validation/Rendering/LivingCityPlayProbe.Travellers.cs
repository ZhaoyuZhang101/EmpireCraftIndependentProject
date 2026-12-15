// Copy beside LivingCityPlayProbe.cs in a disposable project. -cityMode Travellers
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EC = EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal (int bodies,double shift) ValidationGuide(int guide,PlanetLocation start,float scale)
        {
            if(!households.TryGetValue(guide,out var view) || !view.Drawn)return (0,0);
            bool regional=view.Leader && view.Leader.gameObject.activeInHierarchy;
            bool local=view.OnStreet && view.Traveller?.Drawn==true && StreetView?.Visible==true;
            return ((regional?1:0)+(local?1:0),Separation(view.Location,start)/scale);
        }

        internal void ValidationExport(int guide,string folder)
        {
            if(households.TryGetValue(guide,out var view) && view.Origin!=null)
                StreetView.ValidationExport(view,Path.Combine(folder,"journey-graph.tsv"));
        }

        internal string ValidationWalk(int guide)
        {
            if(!households.TryGetValue(guide,out var view))return "no trip";
            var leg=view.Origin;
            if(leg==null)return "no foot survey";
            var path=leg.Way;
            string ends=path==null?"no route":$"{path[0]} to {path[path.Length-1]} nodes={path.Length}";
            return $"start={leg.First.Start} turn={leg.First.Turn:F4} retained={leg.UseFirst} leg={leg.Fraction:F4} walk={leg.Route?.Length??0:F2}m {ends}";
        }
    }

    internal sealed partial class CityStreetPaths
    {
        internal void ValidationExport(StreamWriter output,Func<Vector2,bool> blocked,
            Func<Vector2,Vector2,bool> clear,Vector2[] anchors)
        {
            foreach(var n in points)
            {
                var at=Point(n);
                output.WriteLine(FormattableString.Invariant($"N\t{n.NodeIndex}\t{n.Area}\t{at.x:F3}\t{at.y:F3}\t{n.Walkable && !blocked(at)}"));
                if(n.connections!=null)
                    foreach(var edge in n.connections)
                        if(edge.isOutgoing)
                            output.WriteLine($"E\t{n.NodeIndex}\t{edge.node.NodeIndex}\t{edge.cost}");
                if(!n.Walkable)continue;
                for(int i=0;i<anchors.Length;i++)
                    if((anchors[i]-at).sqrMagnitude<=14*14 && clear(at,anchors[i]))
                        output.WriteLine($"V\t{n.NodeIndex}\t{i}");
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal void ValidationExport(TownRoadNetwork.HouseholdView view,string file)
        {
            using var output=new StreamWriter(file);
            var map=view.Origin.Map;
            var anchors=new Vector2[41];
            for(int i=0;i<anchors.Length;i++)
            {
                var a=site.LocalMetres(Roads.JourneyLine(view,i/80f,out _));
                anchors[i]=a;
                output.WriteLine(FormattableString.Invariant($"A\t{i}\t{a.x:F3}\t{a.y:F3}"));
            }
            CityPoint Q(Vector2 p)=>new CityPoint(p.x,p.y);
            routes.ValidationExport(output,p=>map.Parcels.Blocked(Q(p),Q(p),.24),
                (a,b)=>!map.Parcels.Blocked(Q(a),Q(b),.24) && !SealedByWall(Q(a),Q(b)) &&
                    Town.IsUrbanDrySegment(a,b),anchors);
            if(view.Origin.Way!=null)
                foreach(var p in view.Origin.Way)
                    output.WriteLine(FormattableString.Invariant($"P\t{p.x:F3}\t{p.y:F3}"));
            void Segment(string kind,CityPoint a,CityPoint b)=>
                output.WriteLine(FormattableString.Invariant($"{kind}\t{a.X:F4}\t{a.Y:F4}\t{b.X:F4}\t{b.Y:F4}"));
            if(footways!=null)foreach(var e in footways)Segment("S",e.a,e.b);
            if(crossings!=null)foreach(var e in crossings)Segment("Z",e.a,e.b);
            var graph=plan.City.Graph;
            foreach(var road in graph.Edges)
                if(road.Alive)
                {
                    Segment("R"+road.Class,graph.PA(road),graph.PB(road));
                    output.WriteLine($"I\t{road.Id}\t{road.A}\t{road.B}\t{road.Class}\t{road.Era}");
                }
        }

        internal (double gap,bool parcel,bool stripe) ValidationTravellerGround(PlanetLocation where)
        {
            var q=site.LocalMetres(where);
            var point=new CityPoint(q.x,q.y);
            double gap=double.PositiveInfinity,kerb=double.PositiveInfinity;
            if(footways!=null)
                foreach(var e in footways)gap=Math.Min(gap,CityGeometry.SegmentDistance(point,e.a,e.b,out _));
            if(crossings!=null)
                foreach(var e in crossings)kerb=Math.Min(kerb,CityGeometry.SegmentDistance(point,e.a,e.b,out _));
            return (Math.Min(gap,kerb),Roads.StreetMaps.Access(site.Key).Parcels.Blocked(point,point,.24),kerb<gap);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckTravellers()
        {
            CityMapLayer.PreviewEra=5;
            app.SetFieldSaveTestPause(true);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*1.15f);
            await Wait(()=>!demo.InStreets && demo.CityMaps?.Access(site.Key)?.Era==5,"regional departure district");
            var w=demo.Empire;
            var home=site.City;
            var roads=demo.Roads;
            var passenger=EC.WorldOps.Birth(w,"伊安",EC.Sex.Male,EC.WorldOps.NewClan(w,"勒"),home,null,null,25);
            w.Lives.Refresh();
            Check(w.Lives.BeginAdventure(passenger),"no recorded adventurer");
            uint look=w.Lives.Appearance(passenger);
            var funded=roads.Links.FirstOrDefault(l=>l.Open && !l.Building && !l.A.Village && !l.B.Village &&
                (l.A.City==home || l.B.City==home));
            var target=funded==null?null:funded.A.City==home?funded.B.City:funded.A.City;
            if(target==null || !w.Lives.Travel(passenger,target))
                target=w.Cities.FirstOrDefault(c=>c.Alive && c!=home && w.Lives.Travel(passenger,c));
            Check(target!=null && w.Lives.InTransit(passenger),"no safe household journey");
            var life=w.Lives.For(passenger);
            int guide=life.Guide;
            var arrival=life.Arrival;
            double Month()=>roads.CurrentMapMonth(w,app.CalendarDay);
            float Progress()=>(float)((Month()-life.Departure)/(arrival-life.Departure));
            PlanetLocation Position()
            {
                Check(roads.TryJourney(guide,Progress(),out var at),"lost the active journey");
                return at;
            }
            await Frames(10);
            var cold=Position();
            var coldMarker=roads.JourneyMarker(guide);
            Check(coldMarker && coldMarker.gameObject.activeInHierarchy,"missing traveller before first street visit");
            var pointer=(Vector2)cam.WorldToScreenPoint(coldMarker.TransformPoint(Vector3.up*.87f));
            Check(roads.HitHousehold(cam,pointer)==guide && demo.Pick(pointer) && demo.Inspected.Id==guide,
                "cannot select the traveller on the unopened district");
            Shot("journey-map");
            Report($"COLD map={site.LocalMetres(cold)} selected={demo.Inspected.Id} {roads.ValidationWalk(guide)}");
            nav.BeginTownView(cold,ppt*6,app.CalendarDay);
            double coldShift=0;
            int coldFrames=0,coldLoss=0,coldReady=0;
            float deadline=Time.realtimeSinceStartup+60;
            while(coldReady<18)
            {
                await Frames(1);
                var observed=roads.ValidationGuide(guide,cold,site.Scale);
                if(observed.bodies!=1 || demo.Inspected.Id!=guide)coldLoss++;
                if(observed.bodies!=1 && coldLoss<4 || observed.shift>coldShift+.025)
                    Report($"COLD frame={coldFrames} count={observed.bodies} selected={demo.Inspected.Id} " +
                        $"street={demo.InStreets} shift={observed.shift:F4}m {roads.ValidationWalk(guide)}");
                coldShift=Math.Max(coldShift,observed.shift);
                coldFrames++;
                if(demo.InStreets && demo.Streets.ResidentCount>0)coldReady++;
                Check(Time.realtimeSinceStartup<deadline,"traveller departure district not published");
            }
            Report($"COLD frames={coldFrames} lost={coldLoss} shift={coldShift:F4}m settled={site.LocalMetres(Position())}");
            demo.ClosePerson();
            Report($"TRAVEL id={guide} from={home.Id} to={target.Id} start={life.Departure} due={arrival} now={Month():F4} " +
                $"funded={funded!=null} initial={site.LocalMetres(Position())} {roads.ValidationWalk(guide)}");
            double gap=0,step=0;
            int walls=0,stripes=0,matches=0;
            var previous=Position();
            for(int i=0;i<=80;i++)
            {
                Check(roads.TryJourney(guide,i*.0015f,out var at),"missing approach");
                var sample=demo.Streets.ValidationTravellerGround(at);
                if(i>0)step=Math.Max(step,TownRoadNetwork.Separation(previous,at)/site.Scale);
                gap=Math.Max(gap,sample.gap);
                if(sample.parcel)walls++;
                if(sample.stripe)stripes++;
                if(!sample.parcel && sample.gap<=.38)matches++;
                previous=at;
            }
            Report($"WALK samples={matches}/81 support={gap:F3}m parcels={walls} stripes={stripes} step={step:F3}m");
            roads.ValidationExport(guide,Folder);
            Check(matches==81 && step<1.35,"household did not use a continuous pavement or marked crossing");
            int buildings=0;
            double longest=0;
            for(int i=0;i<=400;i++)
            {
                Check(roads.TryJourney(guide,i*.00125f,out var waypoint),"incomplete urban approach");
                if(demo.Streets.ValidationTravellerGround(waypoint).parcel)buildings++;
                if(i>0)longest=Math.Max(longest,TownRoadNetwork.Separation(previous,waypoint)/site.Scale);
                previous=waypoint;
            }
            Report($"WALK approach=401 parcels={buildings} longest={longest:F3}m");
            Check(buildings==0 && longest<1.35,"journey left the pavement to cut through a building or jump to its next leg");
            // Sample the same published A* leg repeatedly after warm-up. This
            // is the hot path for rendering, picking and following a record.
            // Some Mono players return zero even for a known allocation.
            // Keep a positive control outside the measured section.
            long calibration=GC.GetAllocatedBytesForCurrentThread();
            var control=new byte[4096];
            calibration=GC.GetAllocatedBytesForCurrentThread()-calibration;
            GC.KeepAlive(control);
            int projected=0;
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<2048;i++)
                if(roads.TryJourney(guide,(i%81)*.0015f,out _))projected++;
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            string allocation=calibration>=4096?bytes+" bytes":"unsupported";
            Report($"WALK repeat={projected} allocated={allocation} calibration={calibration}");
            Check(projected==2048 && bytes==0,"steady journey sampling allocated or lost its way");
            var homePosition=Position();
            int lost=0,seen=0,frames=0,ghosts=0;
            double excursion=0;
            foreach(float ppm in new[]{1.15f,1.53f,1.78f,6f,24f,1.53f,1.15f})
            {
                var start=Position();
                nav.BeginTownView(start,ppt*ppm,app.CalendarDay);
                for(int f=0;f<24;f++)
                {
                    await Frames(1);
                    var check=roads.ValidationGuide(guide,homePosition,site.Scale);
                    if(check.bodies!=1 || check.shift>.025)
                        Report($"SWITCH ppm={ppm:F2} frame={f} bodies={check.bodies} shift={check.shift:F4}m");
                    if(check.bodies!=1)ghosts++;
                    excursion=Math.Max(excursion,check.shift);
                    frames++;
                }
                Check(Math.Abs(nav.PixelsPerTile-ppt*ppm)<.25,"traveller zoom did not settle");
                var marker=roads.JourneyMarker(guide);
                bool regional=marker && marker.gameObject.activeInHierarchy;
                var layer=demo.Streets;
                var local=(layer.Site??site).LocalMetres(Position());
                var centre=regional ? (Vector2)cam.WorldToScreenPoint(marker.TransformPoint(Vector3.up*.87f)) :
                    demo.InStreets?layer.Frame.Screen(new Vector3(local.x,.9f,local.y)):cam.pixelRect.center;
                int hit=roads.HitHousehold(cam,centre);
                bool visible=roads.VisibleHouseholds>0 && hit==guide;
                double driftAtRest=TownRoadNetwork.Separation(homePosition,Position())/site.Scale;
                bool near=ppm>=1.72f;
                if(!visible || regional==near || near && !demo.InStreets || driftAtRest>.025)lost++;
                else seen++;
                Report($"TRAVEL ppm={ppm:F2} local={demo.InStreets} registered={roads.VisibleHouseholds} "+
                    $"map={regional} hit={hit} tracked={nav.MovingResident} at={local} pixel={centre} shift={driftAtRest:F4}m");
                Check(!nav.TrackingParty && !w.Lives.IsPresent(passenger,home) && !w.Lives.IsPresent(passenger,target),
                    "rendering registered a second resident");
                if(demo.InStreets)
                    Check(!layer.Residents.Any(q=>q.Record==passenger && q.Drawn),"duplicate person in the home census");
                if(ppm==24f && visible)
                {
                    Shot("journey-departure");
                    Check(demo.Pick(centre),"traveller could not be picked");
                    await Frames(8);
                    Check(demo.Inspected.Id==guide && demo.TryReadPerson(out var profile) &&
                        profile.Record==passenger && profile.Activity.Contains(target.Name),"wrong traveller profile");
                    demo.ClosePerson();
                }
            }
            Report($"TRAVEL visible={seen} missing={lost} frames={frames} duplicatesOrLost={ghosts} shift={excursion:F4}m");
            Check(lost==0 && ghosts==0 && excursion<.025,"untracked journey disappeared or duplicated at street handover");

            var first=Position();
            nav.BeginTownView(site.Offset(new Vector2(95,0)),ppt*24,app.CalendarDay);
            await Frames(18);
            var outside=roads.ValidationGuide(guide,homePosition,site.Scale);
            Check(outside.bodies==0 && !roads.JourneyMarker(guide) && !nav.TrackingParty &&
                roads.TryJourney(guide,Progress(),out var offscreen) &&
                TownRoadNetwork.Separation(first,offscreen)/site.Scale<.025,
                "panning away duplicated, dropped or moved the saved journey");
            Report($"TRAVEL offscreen={outside.bodies} still travelling={w.Lives.InTransit(passenger)}");
            await CentreOn(first,ppt*12);
            nav.TrackResident(guide,first,ppt*12,app.CalendarDay);
            await Frames(35);
            Check(nav.MovingResident==guide && roads.VisibleHouseholds>0,"no tracked traveller");
            app.World.Day+=.027*EC.EmpireRunner.DaysPerMonth;
            await Frames(40);
            var next=Position();
            double advance=TownRoadNetwork.Separation(first,next)/site.Scale;
            double drift=TownRoadNetwork.Separation(nav.ChartCentre,next)/site.Scale;
            Report($"TRAVEL followed={nav.MovingResident} moved={advance:F3}m camera={drift:F4}m");
            Check(advance>.05 && drift<.3 && nav.MovingResident==guide,"saved clock and camera diverged");
            nav.Drag(new Vector2(27,0));
            Check(!nav.TrackingParty,"pan did not release the journey");
            var save=EC.EmpireSave.Encode(w);
            var copy=EC.EmpireSave.Decode(save,w.Map);
            Check(copy.Lives.InTransit(copy.People[guide]) && copy.Lives.Appearance(copy.People[guide])==look,
                "save changed the travel record");
            w.Activate();
            nav.TrackResident(guide,next,ppt*7,app.CalendarDay);
            await Frames(20);
            app.World.Day+=(arrival-Month())*EC.EmpireRunner.DaysPerMonth;
            w.Month=arrival;
            w.Lives.Refresh();
            await Frames(55);
            Check(w.Lives.IsPresent(passenger,target) && !nav.TrackingParty && !roads.JourneyMarker(guide) &&
                !roads.TryJourney(guide,.5f,out _) && w.Lives.Appearance(passenger)==look,
                "arrival left a ghost or changed the resident");
            Report($"TRAVEL arrived={target.Name} id={passenger.Id} saved={save.Length} released={!nav.TrackingParty}");

            // In this disposable play world a return trip is interrupted by illness,
            // then by death. Both changes go through the campaign's own register.
            async Task ReturnJourney()
            {
                Check(w.Lives.Travel(passenger,home),"no homeward route");
                Check(roads.TryJourney(guide,0,out var start),"return did not bind to original guide");
                nav.TrackResident(guide,start,85,app.CalendarDay);
                await Frames(18);
                Check(nav.MovingResident==guide && w.Lives.InTransit(passenger),"return not followed");
            }
            await ReturnJourney();
            var health=passenger.Health;
            passenger.Health=14;
            w.Lives.Refresh();
            await Frames(20);
            Check(w.Lives.IsPresent(passenger,target) && !nav.TrackingParty && !roads.JourneyMarker(guide) &&
                !roads.TryJourney(guide,0,out _),"recall left a traveller");
            passenger.Health=health;
            await ReturnJourney();
            EC.WorldOps.Death(w,passenger);
            await Frames(20);
            Check(!passenger.Alive && !nav.TrackingParty && !roads.JourneyMarker(guide) &&
                !roads.TryJourney(guide,0,out _),"death left a traveller");
            Report($"TRAVEL return recall and death released guide={guide}");
            Check(coldLoss==0 && coldShift<.025,"first street survey moved or lost the selected household");
        }
    }
}
#endif
