// Copy with the other LivingCityPlayProbe partials. Run with -cityMode Haul.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using EC = EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal TownCrowdResident ValidationCaptain(EC.OverlandDispatch d)=>
            porters.TryGetValue(d.Id,out var p) ? p : null;
        internal TownCrowdResident ValidationLoader(EC.OverlandDispatch d)=>
            assistants.TryGetValue(d.Id,out var p) ? p : ValidationCaptain(d);
        internal Vector2 ValidationCrewPoint(EC.OverlandDispatch d,bool assistant)
        {
            foreach(var body in freightCrew)
                if(body.d==d && body.assistant==assistant)return frame.Screen(body.worker.Feet+Vector3.up*.95f);
            throw new InvalidOperationException($"missing drawn freight crew {d.Id} assistant={assistant}");
        }
        internal string ValidationCrewTrace(EC.OverlandDispatch d,Vector2 point)
        {
            var worker=ValidationCaptain(d);
            var at=worker.Feet+.95f*Vector3.up;
            var blocker=HouseAt(point,out var roof);
            float depth=Vector3.Dot(at-frame.Ground(point,1024),frame.Forward);
            float best=float.MaxValue;
            var body=HitTraveller(worker,point,ref best);
            ShipmentAt(point,out var picked,out var helper);
            PersonAt(point,out var passer);
            return $"pointer={point} torso={at} drawn={worker.Drawn} body={body} cover={blocker?.Kind} "+
                $"depth={depth:F3} roofGap={(blocker==null?0:depth-roof):F3} trip={picked?.Id}/{d.Id} "+
                $"assistant={helper} pedestrian={passer?.Name}";
        }

        // Sample the rendered mesh, not the collision formula. Check both
        // LODs on a rotated, stretched lot at the roof, canopy and van.
        internal string ValidationDepot()
        {
            var test=new LivingCitySurface(this);
            var origin=new Vector3(121,.1f,-71);
            var turn=Quaternion.Euler(0,37,0);
            var scale=new Vector3(3.41f,2.72f,4.16f);
            int rays=0;
            float max=0;
            foreach(bool fine in new[]{false,true})
            {
                test.finest=fine;
                test.lotsInFront.Clear();
                test.DepotHits(null,origin,turn,scale);
                var mesh=TownArchitecture.ModernMesh(TownBuildingKind.Granary,!fine,2);
                var points=mesh.vertices;var indices=mesh.triangles;
                foreach(float z in new[]{-1.43f,-1.04f,.14f})
                for(int k=0;k<47;k++)
                {
                    float x=-1.678f+k*.073f;
                    float top=-1;
                    for(int i=0;i<indices.Length;i+=3)
                    {
                        var p=points[indices[i]];var a=points[indices[i+1]]-p;var b=points[indices[i+2]]-p;
                        float det=a.x*b.z-a.z*b.x;
                        if(Mathf.Abs(det)<1e-7f)continue;
                        float u=((x-p.x)*b.z-(z-p.z)*b.x)/det;
                        float v=((z-p.z)*a.x-(x-p.x)*a.z)/det;
                        if(u<-.0001f || v<-.0001f || u+v>1.0001f)continue;
                        top=Mathf.Max(top,p.y+u*a.y+v*b.y);
                    }
                    var ray=new Ray(origin+turn*Vector3.Scale(scale,new Vector3(x,4,z)),Vector3.down);
                    float measured=-1;
                    foreach(var hull in test.lotsInFront)
                        if(hull.Hit(ray,out float dist))measured=Mathf.Max(measured,4-dist/scale.y);
                    rays++;
                    max=Mathf.Max(max,Mathf.Abs(top-measured));
                    if(max>.012f)throw new InvalidOperationException(
                        $"inaccurate depot picking {fine} ({x}/{z}) mesh={top} collider={measured}");
                }
            }
            return $"DEPOT LODs=2 meshRays={rays} maxGap={max:F4} local";
        }
        internal float ValidationCarrierError(EC.OverlandDispatch trip,Orbis.Planet.PlanetLocation marker)
        {
            if(!Visible)return -1;
            foreach(var (d,centre,_) in vehicles)
                if(d==trip)return (site.LocalMetres(marker)-new Vector2(centre.x,centre.z)).magnitude;
            return -1;
        }

        // Keep the detached crossing on a separate, valid stock ledger. A
        // missing ledger deliberately pauses a dispatch until a world is bound.
        internal (float gap,float wait,int asphalt,float passed,float drift) ValidationHaul(
            EC.EmpireWorld ledger,TownRoadNetwork.Link link,bool returning,bool walkBack,float pace,float ratio,float lead)
        {
            var test=new LivingCitySurface(this){site=site,plan=plan,Roads=Roads};
            var pts=new[]{new Vector2(-20,-4),new Vector2(0,-4),new Vector2(0,4),new Vector2(20,4)};
            var route=new TownCrowdRoute(pts,TownDistrict.Housing,0,0,null,true,
                new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var walker=new TownCrowdResident(site,0,null,route,8,false);
            float metres=(float)(link.TripLength/site.Scale);
            var cargo=new EC.OverlandCargoBundle{Wood=12};
            var d=new EC.OverlandDispatch{Kind=EC.OverlandDispatchKind.InterCityCaravan,Id=37,
                Phase=returning ? EC.OverlandPhase.Returning : EC.OverlandPhase.Outbound,
                FromSiteKey=link.A.Key,ToSiteKey=link.B.Key,ForwardOnLink=true,OutboundCargo=cargo,ReturnCargo=cargo,
                TravelDurationSeconds=metres/pace+4.4f};
            var path=new TownRoadNetwork.CarrierPath(link);
            float at=(4.65f/walker.Stride-lead)*ratio;
            float sign=returning?-1:1;
            d.Progress=.5f-sign*at/d.TravelDurationSeconds;
            float parked=d.Progress;
            EC.OverlandEconomyDirector.TickDispatch(null,d,.125f,1);
            if(d.Progress!=parked)throw new InvalidOperationException("cargo moved without a bound ledger");
            float lane=walkBack?-1:1,edge=walkBack?28:20;
            float previous=edge-lane*.65f,clock=0,gap=100,passed=0,drift=0;
            var steps=new[]{.05f,.16f,.015f,.04f,.08f};
            int asphalt=0;
            for(int i=0;i<360;i++)
            {
                float dt=test.streetDelta=steps[i%steps.Length];
                clock+=dt;
                EC.OverlandEconomyDirector.TickDispatch(ledger,d,ratio*dt,1);
                path.Sample(d,true,0);
                var hub=test.FreightPosition(path,path.Station);
                test.FreightDelta=ratio*dt;
                test.approaching.Clear();
                test.approaching.Add((path,d,new Vector2(hub.x,hub.z)));
                test.vehicles.Clear();
                test.vehicles.Add((d,hub+Vector3.up,Vector3.right*sign));
                float travel=edge+lane*((clock-walker.TrafficWait)*walker.Stride-.65f);
                walker.Motion=TownStreetMotion.Walk;
                bool held=false;
                route.SampleLocal(travel,lane,out walker.Position,out var dir,out var side);
                test.YieldToTraffic(walker,previous,ref travel,lane,walkBack,ref dir,ref side,ref held);
                if(held && route.SurfaceHeight(travel)<.103f)asphalt++;
                previous=travel;
                // The main bed and cab are 4.86 m by 1.96 m, before mirrors.
                float delta=Mathf.Max(Mathf.Abs(walker.Position.x-hub.x)-2.43f,
                    Mathf.Abs(walker.Position.y-hub.z)-.98f);
                gap=Mathf.Min(gap,delta);
                drift=Mathf.Max(drift,Mathf.Abs(hub.x-sign*(ratio*clock-at)*pace));
                passed=(travel-edge)*lane-8;
                if(passed>.5f && sign*hub.x>3)break;
            }
            return (gap,walker.TrafficWait,asphalt,passed,drift);
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal (double fastest,double slowest,double reset,double jump,double finish,long bytes)
            ValidationSurvey(EC.OverlandDispatch trip)
        {
            var path=new ShipmentSurvey();
            int w=map.Width;
            int[] tiles={map.Index(w-2,6),map.Index(w-1,6),map.Index(0,6),map.Index(1,6),
                map.Index(1,7),map.Index(1,8),map.Index(1,8),map.Index(2,8)};
            path.Build(map,tiles);
            if(!(path.Length>0))throw new InvalidOperationException("empty dateline freight plan");
            object stamp=path.Stamp;
            path.Build(map,tiles);
            if(path.Stamp!=stamp)throw new InvalidOperationException("unrelated ground edits restart a stable survey");
            const int frames=2048;
            double high=0,low=1,reset=0;
            var head=path.At(0);
            var current=head;
            double expected=path.Length/frames;
            for(int i=1;i<=2*frames;i++)
            {
                double f=i<=frames?(double)i/frames:(double)(2*frames-i)/frames;
                var next=path.At(f);
                double ratio=Separation(current,next)/expected;
                high=Math.Max(high,ratio);low=Math.Min(low,ratio);
                current=next;
            }
            reset=Separation(current,head);
            if(!LocateDistantShipment(trip,out var remote,out var from) ||
                !LocateShipment(trip,out var exported,out var target) || from==target)
                throw new InvalidOperationException("missing rural handover geometry");
            var follow=default(FreightFocus);
            var p=follow.Follow(trip.Id,from,remote,0);
            double span=Separation(p,exported),jump=0;
            for(int i=0;i<30;i++)
            {
                var next=follow.Follow(trip.Id,target,exported,1d/60);
                jump=Math.Max(jump,span>1e-9?Separation(p,next)/span:0);
                p=next;
            }
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<frames;i++)current=path.At(i/(double)frames);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            GC.KeepAlive(current);
            return(high,low,reset,jump,Separation(p,exported),bytes);
        }

        // The map draws after the street pass. Measure against the very
        // station the player was tracking at the start of this update.
        internal (float drift,float jump,float survey,float wheel,float elapsed) ValidationHandover(TownSite town,FlatScrollNavigator nav,
            Camera camera,bool returning)
        {
            using var isolated=new TownRoadNetwork(null,map,null,null);
            var a=town.Offset(new Vector2(-70,0));
            var b=town.Offset(new Vector2(70,0));
            var road=new TownMapRoad(null,map,new[]{a,b},angle);
            var link=new Link{A=town,B=town,Road=road,NextDemandPoll=200};
            isolated.links.Add(link);
            isolated.projected.Add(Pair(town.Key,town.Key),link);
            var trip=new EC.OverlandDispatch{Id=29,FromSiteKey=town.Key,ToSiteKey=town.Key,
                Kind=EC.OverlandDispatchKind.InterCityCaravan,Progress=.5f,TravelDurationSeconds=18,
                Phase=returning ? EC.OverlandPhase.Returning : EC.OverlandPhase.Outbound};
            link.Dispatches.Add(trip);
            if(!isolated.LocateShipment(trip,out var at) || !nav.TryTownSurface(at,out var ground,out var basis))
                throw new InvalidOperationException("no terrain under departing freight");
            isolated.Draw(nav,at,angle*5,0,camera,null,true,false,town.City.World,.16f,true);
            var icon=link.DispatchActors[trip.Id];
            float drift=Vector3.ProjectOnPlane(icon.position-ground,basis*Vector3.up).magnitude/town.Scale;
            float elapsed=Mathf.Abs(trip.Progress-.5f)*trip.TravelDurationSeconds;
            isolated.LocateShipment(trip,out var before);
            // A depot survey publishes after the town mouth. The carrier is
            // already on the shared middle strip and its clock is now paused.
            link.DriveA=new[]{new TownMapRoad.Leg(a,town.Offset(new Vector2(-102,0)),0)};
            isolated.LocateShipment(trip,out var after);
            float jump=(float)(Separation(before,after)/town.Scale);
            // Re-publishing a street can replace the entire road, not just
            // its drives. Use the shared (unchanged) middle of the real arc.
            var projection=isolated.ProjectCarrier(link,trip);
            double wheel=projection.Rolled;
            link.Road=new TownMapRoad(null,map,new[]{road.At(.0975f),road.At(.9531f)},angle);
            road.Dispose();
            link.DriveA=new[]{new TownMapRoad.Leg(link.Road.At(0),a,0)};
            link.DriveB=new[]{new TownMapRoad.Leg(link.Road.At(1),b,0)};
            isolated.LocateShipment(trip,out var revised);
            float survey=(float)(Separation(after,revised)/town.Scale);
            float spin=(float)(Math.Abs(projection.Rolled-wheel)/town.Scale);
            return (drift,jump,survey,spin,elapsed);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Replay the compact delta and its literal two-way street, then run
        // Haul separately on the live district projection of the same slot.
        static async Task CheckArchivedHaul()
        {
            Check(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT")),"missing legacy freight slot");
            TownSiteCatalog.HistoricalRailScale=true;
            try { await CheckHaul(); }
            finally { TownSiteCatalog.HistoricalRailScale=false; }
        }

        static async Task CheckHaul()
        {
            var fixture=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            if(!string.IsNullOrWhiteSpace(fixture))
            {
                await RestoreCampaign(fixture);
                site=demo.DemonstrationSite;
            }
            CityMapLayer.PreviewEra=5;
            float angle=Mathf.PI*2/app.World.Width;
            Report($"HAUL projection historical={TownSiteCatalog.HistoricalRailScale} site={site.Key} metres-per-tile={angle/site.Scale:F3}");
            if(TownSiteCatalog.HistoricalRailScale)Check(site.District==null,"legacy freight projection lost");
            await CentreOn(site.Location,angle/site.Scale*6);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key,"haul view");
            using var road=new TownMapRoad(null,app.World,new[]{site.Offset(new Vector2(-190,0)),
                site.Offset(new Vector2(190,0))},angle);
            var link=new TownRoadNetwork.Link{A=site,B=site,Road=road};
            var ledger=new EC.EmpireWorld(new WorldData(64,32,"detached-haul",TerrainPreset.Continents),37);
            int cases=0,fail=0;
            foreach(bool returning in new[]{false,true})
            foreach(bool walkBack in new[]{false,true})
            foreach(float pace in new[]{4,9,12})
            foreach(float ratio in new[]{1,1/3f})
            foreach(float lead in new[]{0,4.1f,-5.25f})
            {
                var result=demo.Streets.ValidationHaul(ledger,link,returning,walkBack,pace,ratio,lead);
                bool valid=result.asphalt==0 && result.gap>.14f && result.passed>.48f &&
                    (lead==0 ? result.wait>0 : result.wait==0) && result.drift<.02f;
                cases++;
                if(!valid)fail++;
                Report($"HAUL return={returning} reverse={walkBack} speed={pace} ratio={ratio:F2} lead={lead:F2} "+
                    $"gap={result.gap:F3} wait={result.wait:F2} asphalt={result.asphalt} passed={result.passed:F2} "+
                    $"drift={result.drift:F4} valid={valid}");
            }
            Report($"HAUL {cases} attempted encounters and controls, failed={fail}");
            Check(fail==0,"freight did not clear the crossing safely and on its saved timetable");
            int broken=0;
            foreach(bool returning in new[]{false,true})
            {
                var h=demo.Roads.ValidationHandover(site,nav,cam,returning);
                Report($"TRANSFER returning={returning} regional drift={h.drift:F4}m route jump={h.jump:F4}m "+
                    $"survey={h.survey:F4}m wheel={h.wheel:F4}m advanced={h.elapsed:F4}s");
                if(h.drift>.025f || h.jump>.005f || h.survey>.005f || h.wheel>.005f || Mathf.Abs(h.elapsed-.16f)>.0001f)broken++;
            }

            // The old demonstration offset may have no village at all after
            // a world rebuild. Survey the actual parent roads from both ends,
            // retaining the same 13 m strip and both real A* loading bays.
            app.SetFieldSaveTestPause(false);
            TownRoadNetwork.Link Ready()=>demo.Roads.Links.FirstOrDefault(l=>l.Open && !l.Building &&
                l.A.Village!=l.B.Village && l.Road.StreetJoin is { Era:5,HalfA:>=3.6 } && l.Road.TotalLength>=13*l.A.Scale &&
                l.BayA.HasValue && l.BayB.HasValue);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var farms=catalogue.Sites.Where(t=>t.Village && t.City?.Alive==true &&
                catalogue.Records.TryGetValue(t.City.Id,out var c) && c.Scale>0)
                .OrderBy(t=>t.Key==-11?0:1)
                .ThenBy(t=>t.LocalMetres(catalogue.Records[t.City.Id].Location).sqrMagnitude)
                .Take(6).ToArray();
            Report("HAUL candidates "+string.Join(", ",farms.Select(v=>$"{v.Key}/{v.City.Id}")));
            foreach(var farm in farms)
            {
                var home=catalogue.Records[farm.City.Id];
                bool delta=farm.Key==-11 && home.Key==55;
                if(delta)
                {
                    // Old offsets refer to the geographical footprint of the
                    // saved #5 river delta, independent of today's ruler and
                    // which settlement the demo now chooses to feature.
                    Check(catalogue.Records.TryGetValue(5,out var origin) && origin.Scale>0,"missing delta origin");
                    Check(EC.SettlementGround.TryFooting(app.World,origin.Tile,false,out var survey),"missing delta survey");
                    float ratio=survey.Scale/origin.Scale;
                    var sheets=catalogue.Sites.Where(s=>origin.LocalMetres(s.Location).magnitude<500*ratio).ToArray();
                    Report($"HAUL delta origin={origin.Key} ratio={ratio:F4} sheets={string.Join(",",sheets.Select(s=>s.Key))}");
                    Check(sheets.Length>=4,"missing four delta settlements");
                    await CentreOn(origin.Offset(new Vector2(98,-126)*ratio),61);
                    await Wait(()=>sheets.Count(s=>demo.CityMaps?.ShownEra(s.Key)==5)>=4,"surveyed delta E5 freight sheets",60);
                    Report("HAUL E5 "+string.Join(",",sheets.Where(s=>demo.CityMaps?.ShownEra(s.Key)==5).Select(s=>s.Key)));
                }
                else await CentreOn(farm.Location,61);
                await Frames(142);
                await CentreOn(home.Location,72);
                double end=UnityEditor.EditorApplication.timeSinceStartup+(delta?35:12);
                for(int i=0;i<110 || Ready()==null && UnityEditor.EditorApplication.timeSinceStartup<end;i++)
                    await Frames(1);
                foreach(var l in demo.Roads.Links.Where(t=>t.A.Village!=t.B.Village))
                    Report($"HAUL ROAD {l.A.Key}/{l.B.Key} open={l.Open} length={l.Road.TotalLength/l.A.Scale:F2}m " +
                        $"era={l.AccessA?.Era}/{l.AccessB?.Era} roadEra={l.AccessA?.RoadEra}/{l.AccessB?.RoadEra} legs={l.DriveA?.Length}/{l.DriveB?.Length} " +
                        $"join={l.Road.StreetJoin?.Era} half={l.Road.StreetJoin?.HalfA:F3} " +
                        $"bays={l.AccessA?.Bays.Count}/{l.AccessB?.Bays.Count} reached={l.BayA.HasValue}/{l.BayB.HasValue}");
                if(Ready()!=null)break;
                // The existing compact delta is the permanent benchmark. If
                // it regresses, fail here instead of moving to a different city.
                if(delta && !string.IsNullOrWhiteSpace(fixture))break;
            }
            var actual=Ready();
            Check(actual!=null,"no two-way freight approach connecting both real depots");
            app.SetFieldSaveTestPause(true);
            double prefix=actual.DriveA[actual.DriveA.Length-1].End;
            float point=(float)((prefix+actual.Road.TotalLength*.5)/actual.TripLength);
            var town=actual.A;
            var centre=town.LocalMetres(actual.TravelAt(point));
            float look=(float)(1.17*town.Scale/actual.TripLength);
            var tangent=(town.LocalMetres(actual.TravelAt(point+look))-town.LocalMetres(actual.TravelAt(point-look))).normalized;
            var right=new Vector2(tangent.y,-tangent.x);
            foreach(bool back in new[]{false,true})
            {
                var d=new EC.OverlandDispatch{Id=back?-124:-123,Kind=EC.OverlandDispatchKind.InterCityCaravan,
                    FromSiteKey=actual.A.Key,ToSiteKey=actual.B.Key,Progress=point,
                    Phase=back?EC.OverlandPhase.Returning:EC.OverlandPhase.Outbound};
                Check(demo.Roads.LocateShipment(d,out var marker),"no shipment on surveyed approach");
                float lateral=Vector2.Dot(town.LocalMetres(marker)-centre,right)*(back?-1:1);
                float asphalt=(float)actual.Road.StreetJoin.HalfA*.837f-.32f;
                Report($"LANE {actual.A.Key}/{actual.B.Key} returning={back} right={lateral:F3}m drive={asphalt:F3}m");
                if(lateral<1.11f || lateral+1.07f>asphalt)broken++;
            }
            Check(broken==0,"cargo station drifted on handover or used the opposing lane");
            await CheckCarrierZoom(actual,angle);
        }

        static async Task CheckCarrierZoom(TownRoadNetwork.Link link,float angle)
        {
            // Paused, disposable play world. Book through the real stock ledger
            // and advance that order exclusively through the production clock.
            var a=link.A;var b=link.B;
            var village=a.Village?a:b;
            var city=a.Village?b:a;
            // Background freight can have reserved this village before the
            // camera arrived. Settle that order through its normal clock before
            // booking the controlled round trip. Never evict a paid dispatch.
            var earlier=demo.Empire.OverlandDispatches.Where(d=>d.IsFreight && !d.IsFinished &&
                (d.FromSiteKey==village.Key || d.ToSiteKey==village.Key)).ToArray();
            Check(earlier.Length<=1,"village was double-booked before opening its depot");
            foreach(var prior in earlier)
            {
                for(int i=0;i<2 && !prior.IsFinished;i++)
                    EC.OverlandEconomyDirector.TickDispatch(demo.Empire,prior,prior.TravelDurationSeconds+1,1);
                Check(prior.IsFinished && prior.DestinationSettled && prior.HomeSettled,
                    "existing order did not settle both ends of the village road");
            }
            var stocks=FlatHarvestResources.Of(app.World);
            var supply=stocks.CityStock(EC.OverlandEconomyDirector.StockIdForSite(village.Key,true));
            var warehouse=stocks.CityStock(city.Key);
            supply.Wood=40; supply.Grain=2;
            supply.Meat=supply.Fish=supply.Fruit=supply.Pelts=supply.Stone=supply.Iron=supply.Gold=0;
            warehouse.Grain=40; warehouse.Wood=3;
            var trip=EC.OverlandEconomyDirector.TryCreateDemandDispatch(demo.Empire,a.Key,a.Village,a.Name,a.City.Id,a.Realm,a.Family,
                b.Key,b.Village,b.Name,b.City.Id,b.Realm,b.Family,24,freightOnly:true);
            Check(trip!=null && trip.IsFreight && trip.Payload.Wood>0 && trip.ToSiteKey==city.Key,"no real loaded cargo");
            bool hired=trip.CaptainId<0;
            Report($"HAUL original ledger captain={trip.CaptainId} name={trip.LeaderName} synthetic={hired}");
            int wood=trip.Payload.Wood;
            Check(supply.Wood+wood==40 && warehouse.Wood==3,"dispatch did not reserve the outbound timber once");
            var duplicate=EC.OverlandEconomyDirector.TryCreateDemandDispatch(demo.Empire,b.Key,b.Village,b.Name,b.City.Id,b.Realm,b.Family,
                a.Key,a.Village,a.Name,a.City.Id,a.Realm,a.Family,24,freightOnly:true);
            Check(duplicate==null && supply.Wood+wood==40,"reverse discovery duplicated a village reservation");
            link.Dispatches.Add(trip);
            void Step(float seconds)=>EC.OverlandEconomyDirector.TickDispatch(demo.Empire,trip,seconds,1);
            float stop=trip.HandlingFraction;
            Step(trip.TravelDurationSeconds*(stop+(1-2*stop)*.92f));
            Check(trip.Stop==EC.FreightStop.OnRoad && demo.Roads.LocateShipment(trip,out _),"missing mid-drive cargo");
            float saved=trip.Progress;
            demo.Roads.LocateShipment(trip,out var start);
            float worst=0;
            string last=null;
            void CheckPose(float ppm,int frame)
            {
                var current=demo.Roads.Links.FirstOrDefault(l=>l.Dispatches.Contains(trip));
                if(current==null || !current.Carriers.TryGetValue(trip,out var projection))
                {
                    Report($"POSE target={ppm:F2} frame={frame} detached={current==null} clock={trip.Progress:F4}");
                    return;
                }
                var at=projection.At(projection.Station);
                var diff=(float)(TownRoadNetwork.Separation(start,at)/city.Scale);
                worst=Mathf.Max(worst,diff);
                string pose=$"clock={trip.Progress:F4} same={current==link} anchor={city.LocalMetres(start)} location={city.LocalMetres(at)} "+
                    $"mouth={city.LocalMetres(current.Road.At(city==current.A?0:1))} road={current.Road.TotalLength/city.Scale:F2}m "+
                    $"prefix={current.DriveA?.Length}/{current.BayA.HasValue} suffix={current.DriveB?.Length}/{current.BayB.HasValue} "+
                    $"length={projection.Length/city.Scale:F2}m station={projection.Station:F4} deviation={diff:F4}m";
                if(pose!=last)Report($"POSE target={ppm:F2} frame={frame} "+pose);
                last=pose;
            }
            CheckPose(0,-1);
            foreach(float ppm in new[]{1.15f,1.68f,1.77f,9f,1.77f,1.68f,1.15f})
            {
                float ppt=ppm*angle/city.Scale;
                nav.BeginTownView(start,ppt,app.CalendarDay);
                for(int i=0;i<12;i++){await Frames(1);CheckPose(ppm,i);}
                Check(Mathf.Abs(nav.PixelsPerTile-ppt)<.25f,"unsettled carrier camera");
                nav.TrackShipment(trip.Id,start,ppt,app.CalendarDay);
                for(int i=12;i<18;i++){await Frames(1);CheckPose(ppm,i);}
                Check(demo.Roads.LocateShipment(trip,out var marker),"lost the paid consignment on zoom");
                float movement=(float)(TownRoadNetwork.Separation(start,marker)/city.Scale);
                float camera=(float)(TownRoadNetwork.Separation(nav.ChartCentre,marker)/city.Scale);
                float street=demo.Streets.ValidationCarrierError(trip,marker);
                float map=-1;
                if(link.DispatchActors.TryGetValue(trip.Id,out var icon) && icon && icon.gameObject.activeInHierarchy)
                {
                    Check(nav.TryTownSurface(marker,out var foot,out var basis),"missing regional ground");
                    map=Vector3.ProjectOnPlane(icon.position-foot,basis*Vector3.up).magnitude/city.Scale;
                    var pointOnScreen=(Vector2)cam.WorldToScreenPoint(icon.position);
                    Check(demo.Roads.TryInspectRoadEntity(cam,pointOnScreen,out _,out var tapped) && tapped==trip,
                        "regional receipt opened an unrelated freight order");
                    if(hired)Check(demo.Pick(pointOnScreen) && !demo.Inspected.IsValid,
                        "a hired driver opened a stranger's register");
                }
                Report($"ZOOM id={trip.Id} target={ppm:F2} street={street:F4}m map={map:F4}m motion={movement:F4}m camera={camera:F4}m");
                Check((street>=0)!=(map>=0) && (street>=0)==(ppm>=1.72f),"cargo duplicated or absent at crossover");
                Check(street<.025f && map<.025f && movement<.005f && worst<.005f && camera<.25f &&
                    trip.Progress==saved && nav.MovingShipment==trip.Id,"inconsistent position during zoom");
                if(ppm==9)Shot("haul-in-transit");
            }
            Step(trip.TravelDurationSeconds);
            int grain=trip.Payload.Grain;
            Check(trip.Returning && trip.DestinationSettled && warehouse.Wood==3+wood && grain>0 && warehouse.Grain+grain==40,
                "tracked order did not deliver timber and collect its return load");
            Step(trip.TravelDurationSeconds);
            Check(trip.HomeSettled && supply.Grain==2+grain && supply.Wood==40-wood,
                "tracked order did not return grain to the village");
            Report($"HAUL ledger prior={earlier.Length} timber={wood} grain={grain} reservation=single");
            await Frames(6);
            Check(trip.IsFinished && nav.MovingShipment==0 && !demo.Empire.OverlandDispatches.Contains(trip),
                "in-transit order was not cleared after settlement");
            await CheckReliefHaul(link,city,village,angle,hired);
        }

        // Follow a completely new order from a real village warehouse to the
        // city's repair site. Only this disposable, paused Play copy is changed.
        static async Task CheckReliefHaul(TownRoadNetwork.Link link,TownSite city,TownSite village,float angle,bool addApplicant)
        {
            var world=demo.Empire;
            var target=city.City;
            var a=link.A;var b=link.B;
            int route=new EC.FreightService().RouteLength(world,village.Rural,target);
            Report($"RELIEF lane {city.Key}/{village.Key} stamped={route} site={city.Tile} parent={target.Tile}");
            Check(route>0,"the displayed village drive has no stamped all-weather lane");
            foreach(var prior in world.OverlandDispatches.Where(d=>d.IsFreight && !d.IsFinished &&
                (d.FromSiteKey==city.Key || d.ToSiteKey==city.Key)).ToArray())
            {
                for(int i=0;i<2 && !prior.IsFinished;i++)
                    EC.OverlandEconomyDirector.TickDispatch(world,prior,prior.TravelDurationSeconds+1,1);
                Check(prior.IsFinished,"other paid cargo pending on the test city's account");
            }
            var ext=EC.CityExtension.GetOrCreate(target);
            var old=ext.town_wall_posts;
            int reserve=target.PioneerTimberReserve;
            int villageId=EC.OverlandEconomyDirector.StockIdForSite(village.Key,true);
            int realmId=target.Realm.Id;
            var stores=FlatHarvestResources.Of(app.World);
            var oldCity=stores.CityStock(city.Key);
            var oldVillage=stores.CityStock(villageId);
            bool oldRealm=stores.Realms.TryGetValue(realmId,out var regional);
            int wood=stores.Camp.Wood,stone=stores.Camp.Stone,grain=stores.Camp.Grain;
            var post=new EC.CityExtension.TownWallPost{site_key=city.Key,tier=2,standing_rings_mask=1,damage=1};
            EC.OverlandDispatch trip=null;
            EC.Person applicant=null;
            double Work(double seconds,int hands)=>EC.TownWallDefense.AdvanceRecovery(target,city.Key,city.Tile,seconds,hands,false);
            try
            {
                target.PioneerTimberReserve=0;
                ext.town_wall_posts=new System.Collections.Generic.Dictionary<int,EC.CityExtension.TownWallPost>{{city.Tile,post}};
                var source=stores.Cities[villageId]=new HarvestStockpile();
                var dest=stores.Cities[city.Key]=new HarvestStockpile();
                stores.Realms[realmId]=new HarvestStockpile();
                stores.Camp.Wood=stores.Camp.Grain=stores.Camp.Stone=0;
                FlatHarvestResources.StoreCargo(app.World,realmId,villageId,new TownCargo{Wood=20,Stone=7,Grain=22});
                // Some old slots have only the ruler and a child. Let the
                // original exchange above use ordinary hired labour. For a
                // second trip, add a real adult to this disposable Play copy
                // and let the unmodified dispatcher decide who is available.
                if(addApplicant)
                {
                    int subject=world.People.Count;
                    string family=EC.Names.PeopleOf(target);
                    var clan=EC.WorldOps.NewClan(world,EC.Names.Surname(world,subject,family));
                    applicant=EC.WorldOps.Birth(world,EC.Names.Given(world,EC.Sex.Female,subject,family),
                        EC.Sex.Female,clan,target,ageYears:28);
                    Report($"RELIEF disposable applicant id={applicant.Id} name={applicant.FullName()}");
                }
                Check(Work(2,3)==0 && post.recovery?.State==EC.TownRepairState.ShortStock,"missing initial shortage");
                var job=post.recovery;
                trip=EC.OverlandEconomyDirector.TryCreateDemandDispatch(world,a.Key,a.Village,a.Name,a.City.Id,a.Realm,a.Family,
                    b.Key,b.Village,b.Name,b.City.Id,b.Realm,b.Family,24,freightOnly:true);
                Check(trip?.Kind==EC.OverlandDispatchKind.ReconstructionAid && trip.Payload.Wood==12 &&
                    trip.Payload.Stone==3 && trip.Payload.Grain==3 && source.Wood==8 && source.Stone==4 &&
                    source.Grain==19 && Work(2,3)==0 && job.Labour==0,"reserving relief should not pay a crew");
                var captain=world.Lives.FreightCaptain(trip);
                uint expected=captain==null?trip.CrewSeed:world.Lives.Appearance(captain);
                Check(captain!=null && !world.Lives.IsPresent(captain,target) &&
                    world.Lives.FreightDuty(captain)==trip && captain.FullName()==trip.LeaderName,
                    "available named driver was skipped or remained simultaneously on the street");
                if(!link.Dispatches.Contains(trip))link.Dispatches.Add(trip);
                void Step(float fraction)=>EC.OverlandEconomyDirector.TickDispatch(world,trip,trip.TravelDurationSeconds*fraction,1);
                float stop=trip.HandlingFraction;
                Step(stop+(1-2*stop)*.92f);
                Check(demo.Roads.LocateShipment(trip,out var marker),"unprojected recovery freight");
                var measured=demo.Roads.ValidationSurvey(trip);
                Report($"RELIEF seam=4096 fastest={measured.fastest:F5}x slowest={measured.slowest:F5}x "+
                    $"home={measured.reset:E2} jump={measured.jump:P2} end={measured.finish:E2} alloc={measured.bytes}");
                Check(measured.fastest<=1.00001 && measured.slowest>.65 && measured.reset<1e-10 &&
                    measured.jump<.071 && measured.finish<1e-10 && measured.bytes==0,
                    "stair-step or allocation in detached shipment tracking");
                await OnCityPanel(async (root,capture)=>
                {
                    demo.OpenCityWindow(city,2);
                    await Frames(22);
                    var receipt=root.Q<Label>("townRepairAccount");
                    var line=root.Q<Button>("townShipment0");
                    Report($"RELIEF invoice {receipt?.text} | row {line?.text}");
                    Check(receipt?.text.Contains("在途　木 12　石 3　口粮 3　1 队")==true &&
                        line?.text.Contains("重建援运")==true && line.tooltip.Contains("领队 "+trip.LeaderName),
                        "warehouse and freight book disagree");
                    line.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(line);
                    await Frames(9);
                    Check(!root.Query<Label>(className:"town-party-pin").ToList().Any(p=>p.resolvedStyle.display!=DisplayStyle.None),
                        "regional party pins cover the warehouse account");
                    capture("haul-relief-ledger");
                    var leader=root.Q<Button>("townShipmentLeader0");
                    Check(leader?.tooltip?.Contains(trip.LeaderName)==true,"missing roster button on relief receipt");
                    Press(leader);
                    await Wait(()=>demo.ReadingRegister && demo.Inspected.IsRecorded && demo.Inspected.Id==captain.Id,
                        "captain dossier",10);
                    await Frames(12);
                    var locate=root.Q<Button>("townPersonLocate");
                    Check(demo.TryReadPerson(out var dossier) && dossier.Record==captain &&
                        dossier.Health==captain.Health && dossier.Satiety==captain.Nutrition &&
                        dossier.Activity.Contains("重建援运") && dossier.Activity.Contains(trip.Destination) &&
                        root.Q<Label>("townPersonName").text==trip.LeaderName &&
                        root.Q<Button>("townVisitResident").resolvedStyle.display==DisplayStyle.None &&
                        locate.text.Contains("跟随车队") && locate.text.Contains(trip.Destination),
                        "the captain was listed as at home or missing live vitals");
                    capture("haul-relief-dossier");
                    Press(locate);
                    await Wait(()=>demo.FollowsRecord(captain.Id) && nav.MovingShipment==trip.Id &&
                        locate.text.Contains("停止跟随"),"tracking a captain from the register",10);
                    await Frames(6);
                    Press(locate);
                    await Wait(()=>nav.MovingShipment==0 && locate.text.Contains("跟随车队"),"stop tracking a captain",10);
                    Press(root.Q<Button>("townRegisterBack"));
                    await Frames(16);
                    Check(demo.CityWindowSite?.Key==city.Key && !demo.ReadingRegister,"lost the warehouse on returning from a dossier");
                    line.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(line);
                    await Frames(9);
                    Press(line);
                    await Wait(()=>nav.MovingShipment==trip.Id,"following the relief order",10);
                    Report($"RELIEF dossier={captain.Id} details={dossier.Health}/{dossier.Satiety} follow=1 stop=1 back=warehouse");
                });
                nav.TrackShipment(trip.Id,marker,angle/city.Scale*18,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.HasCarrier(trip),"loaded recovery carrier",25);
                await Frames(15);
                Shot("haul-relief-carrier");
                Step(1f-.47f*stop-trip.Progress);
                Check(trip.Stop==EC.FreightStop.Unloading && demo.Roads.LocateShipment(trip,out marker),
                    "unloading bay is missing");
                nav.TrackShipment(trip.Id,marker,angle/city.Scale*53,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.HasCarrier(trip) &&
                    demo.Streets.ValidationCaptain(trip)!=null,"driver and porter at the unloading bay",22);
                await Frames(16);
                var lead=demo.Streets.ValidationCaptain(trip);
                var loader=demo.Streets.ValidationLoader(trip);
                var original=new TownCrowdResident(city,captain);
                Report($"RELIEF captain={trip.CaptainId} roster={world.Residents.In(target).Count} name={trip.LeaderName} "+
                    $"appearance={lead.Appearance} skin={lead.Skin} role={lead.Roles} helper={lead!=loader} "+
                    $"porters={demo.Streets.PortersDrawn} drivers={demo.Streets.DriversDrawn} parcels={demo.Streets.PackagesDrawn}");
                Check(lead.Record==captain && lead.Appearance==expected && lead.Name==trip.LeaderName &&
                    lead.Style==original.Style && lead.Skin==original.Skin && lead.Roles==original.Roles &&
                    lead.RainGearPref.Umbrella==original.RainGearPref.Umbrella &&
                    lead.RainGearPref.Colour==original.RainGearPref.Colour &&
                    lead.Female==(captain!=null?captain.Sex==EC.Sex.Female:trip.CrewFemale) &&
                    loader.RainGearPref.HandsFree && demo.Streets.PortersDrawn>0 && demo.Streets.PackagesDrawn>0 &&
                    (captain==null || !demo.Streets.Residents.Any(r=>r.Record==captain && r.Drawn)),
                    "driver identity, warehouse shift or assigned rain gear mismatch");
                Shot("haul-relief-unload");
                if(lead!=loader)
                {
                    var helper=demo.Streets.ValidationCrewPoint(trip,true);
                    Check(demo.Streets.ShipmentAt(helper,out var handled,out bool assistant) && handled==trip &&
                        assistant && demo.Pick(helper) && !demo.Inspected.IsValid,
                        "assistant borrowed the captain's identity");
                }
                var officer=demo.Streets.ValidationCrewPoint(trip,false);
                Report(demo.Streets.ValidationDepot());
                bool showsName=demo.Streets.FreightAt(officer,out var tip) && tip.Contains(trip.LeaderName);
                Report("RELIEF street "+demo.Streets.ValidationCrewTrace(trip,officer)+
                    $" guide={demo.Roads.HitHousehold(cam,officer)} name={showsName} track={nav.MovingShipment}");
                bool clicked=demo.Pick(officer);
                bool read=demo.TryReadPerson(out var onStreet);
                Report($"RELIEF clicked={clicked} register={demo.ReadingRegister} selected={demo.Inspected.Id} "+
                    $"profile={read}/{onStreet.Record?.Id} follow={demo.FollowsRecord(captain.Id)} track={nav.MovingShipment}");
                Check(showsName && clicked && demo.ReadingRegister && demo.Inspected.Id==captain.Id &&
                    read && onStreet.Record==captain && demo.FollowsRecord(captain.Id),
                    "could not inspect the working captain in the street");
                await OnCityPanel(async (root,capture)=>
                {
                    await Frames(5);
                    var pin=root.Q<Label>("townSelectedResident");
                    var panel=root.Q("townPersonWindow");
                    Check(pin?.text==trip.LeaderName && pin.resolvedStyle.display!=DisplayStyle.None &&
                        panel.resolvedStyle.display!=DisplayStyle.None && !pin.worldBound.Overlaps(panel.worldBound),
                        "street captain's name was hidden behind the dossier");
                    capture("haul-relief-portrait");
                });
                Check(job.Labour==0 && dest.Wood==0,"early unload at a zoom change");
                Step(1);
                Check(trip.Returning && trip.Payload.IsEmpty && dest.Wood==12 && dest.Stone==3 &&
                    dest.Grain==3 && Work(100,3)>0 && Math.Abs(job.Labour-88)<.001 && post.recovery==null &&
                    dest.Wood==0 && dest.Stone==0 && dest.Grain==0,"paid recovery did not consume exactly one delivery");
                await Frames(10);
                Check(demo.TryReadPerson(out var moving) && moving.Record==captain &&
                    moving.Activity.EndsWith(trip.FromName) && demo.FollowsRecord(captain.Id),
                    "return manifest was stale in the open dossier");
                Step(1);
                await Frames(8);
                Check(trip.IsFinished && !world.OverlandDispatches.Contains(trip) && nav.MovingShipment==0 &&
                    stores.Camp.Wood==8 && stores.Camp.Stone==4 && stores.Camp.Grain==19 &&
                    (captain==null || world.Lives.IsPresent(captain,target)),
                    "recovery carrier did not return empty exactly once");
                Check(demo.TryReadPerson(out var home) && home.Record==captain &&
                    !home.Activity.Contains("重建援运") && !demo.FollowsRecord(captain.Id),
                    "returned captain lost the open card or was still shown at work");
                Report($"RELIEF selected={captain.Id} helper={lead!=loader} returning={moving.Activity} home={home.Activity}");
                Report($"RELIEF delivery=12/3/3 labour={job.Labour} remaining=8/4/19 route={route} pointer=followed");
            }
            finally
            {
                if(trip!=null && !trip.IsFinished)EC.OverlandEconomyDirector.AbortForSiegeBlockade(world,trip);
                demo.ClosePerson();
                if(applicant?.Alive==true)EC.WorldOps.Death(world,applicant);
                demo.CloseCityWindow();
                ext.town_wall_posts=old;
                target.PioneerTimberReserve=reserve;
                stores.Cities[villageId]=oldVillage;
                stores.Cities[city.Key]=oldCity;
                if(oldRealm)stores.Realms[realmId]=regional;
                else stores.Realms.Remove(realmId);
                stores.Camp.Wood=wood;stores.Camp.Stone=stone;stores.Camp.Grain=grain;
            }
        }
    }
}
#endif
