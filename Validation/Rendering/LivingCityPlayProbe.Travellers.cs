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
    internal sealed partial class CityMapLayer
    {
        internal float ValidationSurveyCheck(int key)=>entries.TryGetValue(key,out var e)?e.NextCheck:-1;
        internal string ValidationSurveyInfo(int key)
        {
            var e=entries[key];
            var plan=StreetPlan(key);
            return $"step={e.Step} capital={e.Capital} works={e.ShownWorks} live={e.LiveEra} " +
                $"roads={e.Access?.PublicRoads.Count} plan={plan?.City?.Site?.Seed} survey={e.Survey?.GetHashCode()}";
        }
    }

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

        internal string ValidationVisibility(int guide,TownSite district,FlatScrollNavigator nav,Camera camera)
        {
            if(!households.TryGetValue(guide,out var view))return "unbound";
            var loc=view.Location;
            var pos=district.LocalMetres(loc);
            var center=district.LocalMetres(nav.ChartCentre);
            bool projected=nav.TryProjectLocationToScreen(loc,out var pixel);
            bool valid=view.Leader && view.Leader.gameObject.activeInHierarchy;
            return $"bound={view.Active} near={view.Nearby} drawn={view.Drawn} street={view.OnStreet} " +
                $"object={valid} local={pos} camera={center} projected={projected && camera.pixelRect.Contains(pixel)} " +
                $"visible={VisibleHouseholds} cached={nearbyHouseholds} graph={StreetView?.Site?.Key} " +
                $"map={StreetMaps?.Access(district.Key)?.Era} {ValidationWalk(guide)}";
        }

        internal PlanetLocation ValidationAnchor(int guide,bool outward,TownSite district)
        {
            RefreshHouseholds(boundWorld);
            var view=households[guide];
            if(!SampleJourney(view,outward?.0009f:.9991f,out var location,out _,district))
                throw new InvalidOperationException("accepted trip lost its trail");
            return location;
        }

        internal string ValidationCorridor(int guide,bool outward,TownSite district,PlanetLocation marker,float tile,out float bank,out int faults)
        {
            var view=households[guide];
            var leg=outward?view.Origin:view.Destination;
            var access=StreetMaps.Access(district.Key);
            int roof=0,wall=0,wet=0,deck=0,channel=0,coast=0,dry=0,hidden=0;
            float minBank=999f;
            bank=-1;
            float longest=0;
            string first="";
            var now=ValidationAnchor(guide,outward,district);
            double shift=Separation(marker,now)/district.Scale;
            float limit=Math.Min(.5f,220f/(tile*(view.Trail.Length-1)));
            var previous=default(Vector2);
            // Probe the full portions at both ends that lie in the street
            // aperture, including the return to the campaign trail.
            for(int i=0;i<=500;i++)
            {
                float part=limit*i/500;
                if(!SampleJourney(view,outward?part:1-part,out var loc,out _))
                    throw new InvalidOperationException("lost the active trip");
                var here=district.LocalMetres(loc);
                if(!JourneyGround(view,loc,outward?part:1-part))hidden++;
                if(i==0)previous=here;
                var a=new CityPoint(previous.x,previous.y);
                var b=new CityPoint(here.x,here.y);
                if(access.Parcels.Blocked(a,b,.24))roof++;
                if(StreetView.ValidationClosed(a,b))wall++;
                double x=PlanetCoordinateSystem.MapU(loc)*map.Width;
                double y=Math.Min(map.Height-1e-8,PlanetCoordinateSystem.MapV(loc)*map.Height);
                int index=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                bool broad=index<0 || !EC.SettlementGround.DryWorkPoint(map,index,x,y) &&
                    !(map.Water[index]==WaterKind.River && map.Buildings[index]==Structure.Bridge);
                var terrain=StreetView.Town.SurveyTerrain(here,true);
                float bankDistance=map.Facts?.RiverCurves?.SampleMapAtDay((float)x,(float)y,map.Day).Distance??999;
                if(StreetView.Plan.Layout.BridgeHeight(b)>0)deck++;
                else
                {
                    if(broad)
                    {
                        wet++;
                        if(Math.Abs(part-.18f)<Math.Abs(bank-.18f))bank=part;
                        if(terrain==UrbanTerrainKind.DryFlat)dry++;
                    }
                    minBank=Math.Min(minBank,bankDistance);
                    if(terrain==UrbanTerrainKind.SeaWater)coast++;
                    if(bankDistance<=0 || terrain==UrbanTerrainKind.River)channel++;
                }
                if(first.Length==0 && roof+wall+wet>0)first=$" at={part:F4} local={here}";
                longest=Mathf.Max(longest,Vector2.Distance(previous,here));
                previous=here;
            }
            faults=roof+wall+coast+channel+hidden+(longest>1.35f || shift>.025 || leg?.Route==null ? 1 : 0);
            return $"id={guide} route={view.Trip.From}->{view.Trip.To} out={outward} tiles={view.Trail.Length} " +
                $"funded={view.Highway!=null} max={limit:F4} first={leg?.First.Turn??0:F4} " +
                $"retained={leg?.UseFirst==true} shift={shift:F4}m street={leg?.Fraction??0:F4} " +
                $"length={leg?.Route?.Length??0:F2}m step={longest:F3}m roof={roof} wall={wall} wet={wet} "+
                $"dry={dry} hidden={hidden} bridge={deck} channel={channel} sea={coast} minBank={minBank:F4} " +
                $"marker={district.LocalMetres(marker)} now={district.LocalMetres(now)}{first}";
        }

        internal float ValidationClearBank(int guide,TownSite district,float after)
        {
            // Check against the close camera's actual occlusion boxes. Its
            // tilt differs from the one used for the district overview.
            for(int i=0;i<=90;i++)
            {
                float t=after+.035f+i*.001f;
                if(!TryJourney(guide,t,out var where))continue;
                var p=district.LocalMetres(where);
                if(!StreetView.ValidationOpenBank(p))continue;
                double x=PlanetCoordinateSystem.MapU(where)*map.Width;
                double y=PlanetCoordinateSystem.MapV(where)*map.Height;
                int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                if(tile<0 || EC.SettlementGround.DryWorkPoint(map,tile,x,y) ||
                    StreetView.Town.SurveyTerrain(p,true)!=UrbanTerrainKind.DryFlat ||
                    map.Facts.RiverCurves.SampleMapAtDay((float)x,(float)y,map.Day).Distance<=.006f)continue;
                return t;
            }
            return -1;
        }

        internal void ValidationExitGraph(int guide,string file)
        {
            var view=households[guide];
            if(view.Origin!=null)StreetView.ValidationExport(view,file);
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
        internal bool ValidationWalkReady=>routes?.Ready==true;
        internal bool ValidationOpenBank(Vector2 here)
        {
            for(float height=.25f;height<2.25f;height+=.4f)
            {
                var px=frame.Screen(new Vector3(here.x,height,here.y));
                if(!frame.Viewport.Contains(px) || HouseAt(px,out _)!=null ||
                    HouseAt(px+Vector2.left*8,out _)!=null || HouseAt(px+Vector2.right*8,out _)!=null)return false;
            }
            return true;
        }

        internal bool ValidationClosed(CityPoint a,CityPoint b)=>SealedByWall(a,b);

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
            foreach(var e in map.PublicRoads)
                Segment("M"+e.Kind,e.A,e.B);
            for(int i=0;i<(int)StreetClass.Expressway;i++)
                output.WriteLine(FormattableString.Invariant($"H\t{(StreetClass)i}\t{map.HalfWidth((StreetClass)i):F4}"));
            foreach(var lot in plan.Layout.Lots)
                foreach(var building in lot.Buildings)
                {
                    if(building.Kind==CityBuildingKind.FishingBoat || building.Footprint==null)continue;
                    output.Write("B");
                    foreach(var p in building.Footprint)
                        output.Write(FormattableString.Invariant($"\t{p.X:F4}\t{p.Y:F4}"));
                    output.WriteLine();
                }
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
        // Advance the actual campaign clock to a sample on the disputed bank.
        static async Task ReportBankGuide(int guide,TownSite district,float progress,bool pick=false)
        {
            var roads=demo.Roads;
            var w=demo.Empire;
            var r=w.Lives.For(w.PersonByKey(guide));
            double instant=r.Departure+(r.Arrival-r.Departure)*progress;
            app.World.Day+=(instant-roads.CurrentMapMonth(w,app.CalendarDay))*EC.EmpireRunner.DaysPerMonth;
            Check(roads.TryJourney(guide,progress,out var position),"lost guide at the waterfront");
            float tile=Mathf.PI*2/app.World.Width/district.Scale;
            await CentreOn(position,tile*19);
            await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==district.Key &&
                demo.Streets.StreetsOpaque && demo.Streets.ValidationWalkReady,"waterfront travel",55);
            await Frames(20);
            var seen=roads.ValidationGuide(guide,position,district.Scale);
            var current=roads.CurrentMapMonth(w,app.CalendarDay);
            double t=(current-r.Departure)/(r.Arrival-r.Departure);
            var at=district.LocalMetres(position);
            var pointer=demo.Streets.Frame.Screen(new Vector3(at.x,1.05f,at.y));
            int hit=roads.HitHousehold(cam,pointer);
            Report($"BANK city={district.Key} id={guide} sample={progress:F5} current={t:F5} " +
                $"at={at} bodies={seen.bodies} shift={seen.shift:F3} hit={hit} pixel={pointer} " +
                roads.ValidationVisibility(guide,district,nav,cam));
            Shot(pick?"journey-bank-visible":"journey-bank");
            Check(Math.Abs(t-progress)<.003 && seen.bodies==1 && seen.shift<.025 && (!pick || hit==guide),
                "recorded journey disappeared on the surveyed river bank");
        }

        // Use actual campaign routes and records, in both directions, after
        // all life-cycle checks on the original traveller have finished.
        static async Task SurveyHouseholdExits(EC.EmpireWorld w,EC.City destination)
        {
            var catalogue=new TownSiteCatalog(w);
            catalogue.Refresh();
            var cities=catalogue.Sites.Where(x=>x.Scale>0&&!x.Village&&x.City?.Alive==true)
                .OrderBy(x=>x.City==destination?0:1).ThenBy(x=>x.Key).ToArray();
            var forms=new System.Collections.Generic.HashSet<int>();
            var roads=demo.Roads;
            int tested=0,faults=0,bankGuide=-1;
            float tide=0;
            TownSite quay=null;
            foreach(var district in cities)
            {
                int shape=TownArchitecture.UrbanFormOf(district.ArchitectureFamily??district.Family);
                if(forms.Contains(shape) && district.City!=site.City)continue;
                var from=district.City;
                var near=cities.Where(x=>x.City!=from).OrderBy(x=>district.LocalMetres(x.Location).sqrMagnitude)
                    .FirstOrDefault(x=>w.Lives.Route(from,x.City).Length>=2 && w.Lives.Route(x.City,from).Length>=2);
                if(near==null)continue;
                int NewTrip(EC.City town,EC.City to)
                {
                    var person=EC.WorldOps.Birth(w,"行旅",EC.Sex.Male,EC.WorldOps.NewClan(w,"郭"),town,null,null,25);
                    w.Lives.Refresh();
                    Check(w.Lives.BeginAdventure(person) && w.Lives.Travel(person,to),"accepted route did not depart");
                    return w.Lives.For(person).Guide;
                }
                float tile=Mathf.PI*2/app.World.Width/district.Scale;
                await CentreOn(district.Location,tile*1.15f);
                // Use the published regional sheet. A previous district
                // may still hold an old far-map survey while its visible
                // replacement is being painted.
                var maps=demo.CityMaps;
                await Wait(()=>!demo.InStreets && maps.HasNear(district.Key) &&
                    maps.StreetPlan(district.Key)?.Era==5,"departure map "+from.Name,55);
                var scheduled=maps.ValidationSurveyCheck(district.Key);
                Report($"BEFORE city={district.Key} map={maps.Access(district.Key).GetHashCode()} "+
                    maps.ValidationSurveyInfo(district.Key));
                // The life-cycle test above advances an entire campaign month.
                // Let the regional cache compare the new history once, still
                // below the threshold for any street geometry or walk graph.
                await Wait(()=>!demo.InStreets && maps.ValidationSurveyCheck(district.Key)>scheduled &&
                    maps.HasNear(district.Key) && maps.StreetPlan(district.Key)?.Era==5,
                    "current regional survey "+from.Name,55);
                int leave=NewTrip(from,near.City),arrive=NewTrip(near.City,from);
                var a=roads.ValidationAnchor(leave,true,district);
                var b=roads.ValidationAnchor(arrive,false,district);
                Report($"PRE city={district.Key} map={demo.CityMaps.Access(district.Key)?.GetHashCode()} "+
                    $"marker={district.LocalMetres(a)} {roads.ValidationWalk(leave)} "+
                    maps.ValidationSurveyInfo(district.Key));
                await Frames(10);
                Report($"MAP city={district.Key} map={demo.CityMaps.Access(district.Key)?.GetHashCode()} " +
                    roads.ValidationVisibility(leave,district,nav,cam));
                Check(roads.JourneyMarker(leave),"departure guide missing on the regional sheet");
                await CentreOn(district.Location,tile*6);
                // Publication can retire a sheet between the graph becoming
                // ready and the callback. Sample only a live plan, retaining
                // the original pre-zoom markers across every replacement.
                int stable=0;
                CityViewResult observed=null;
                float deadline=Time.realtimeSinceStartup+55;
                while(stable<18)
                {
                    await Frames(1);
                    Check(Time.realtimeSinceStartup<deadline,"street exits "+from.Name);
                    var plan=demo.Streets?.Plan;
                    if(!demo.InStreets || demo.Streets.Site?.Key!=district.Key ||
                        plan?.Era!=5 || !demo.Streets.ValidationWalkReady)
                    {
                        stable=0;
                        continue;
                    }
                    if(observed!=plan)
                    {
                        stable=0;
                        observed=plan;
                    }
                    if(stable==0)
                    {
                        roads.ValidationAnchor(leave,true,district);
                        roads.ValidationAnchor(arrive,false,district);
                    }
                    stable++;
                }
                Report($"POST city={district.Key} map={demo.CityMaps.Access(district.Key)?.GetHashCode()} "+
                    maps.ValidationSurveyInfo(district.Key)+" "+
                    roads.ValidationVisibility(leave,district,nav,cam));
                Report($"EXIT city={from.Id} form={demo.Streets.Plan.City.Site.Form} "+
                    roads.ValidationCorridor(leave,true,district,a,tile,out var crossing,out int x));
                Report($"EXIT city={from.Id} form={demo.Streets.Plan.City.Site.Form} "+
                    roads.ValidationCorridor(arrive,false,district,b,tile,out _,out int y));
                roads.ValidationExitGraph(leave,Path.Combine(Folder,$"journey-{district.Key}.tsv"));
                faults+=x+y;
                if(crossing>=0 && bankGuide<0)
                {
                    bankGuide=leave;
                    tide=crossing;
                    quay=district;
                }
                tested+=2;
                forms.Add(shape);
                if(forms.Count>=3 && tested>=8)break;
            }
            Report($"EXITS forms={forms.Count} cases={tested} faults={faults}");
            if(quay!=null)
            {
                await ReportBankGuide(bankGuide,quay,tide);
                float clearTide=roads.ValidationClearBank(bankGuide,quay,tide);
                Check(clearTide>tide,"no unobscured point on the surveyed bank");
                await ReportBankGuide(bankGuide,quay,clearTide,true);
            }
            Check(tested>=4 && faults==0,"missing street exit, cold jump, blocked or submerged guide");
        }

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
            for(int i=0;i<10;i++)
            {
                await Frames(1);
                if(i==0 || i==9 || !roads.JourneyMarker(guide))
                    Report($"BIND frame={i+1} id={guide} from={home.Id} to={target.Id} progress={Progress():F5} " +
                        $"ppt={nav.PixelsPerTile:F3} inStreet={demo.InStreets} " +
                        roads.ValidationVisibility(guide,site,nav,cam));
            }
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
            await SurveyHouseholdExits(w,target);
        }
    }
}
#endif
