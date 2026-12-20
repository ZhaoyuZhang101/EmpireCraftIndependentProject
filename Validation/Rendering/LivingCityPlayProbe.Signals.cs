// -cityMode Signals. Probe the same stop bars, pedestrian clocks and
// signal heads which are actually drawn into the play camera.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal void SignalSurvey(CityStreetGraph graph,CityParcelIndex lots,int key,Action<string> report)
        {
            int natural=0,full=0,forks=0,shortArms=0,bare=0,occupied=0,few=0,complete=0;
            foreach(var node in graph.Nodes)
            {
                var edges=node.Edges.Select(i=>graph.Edges[i]).Where(e=>e.Alive && e.Class!=StreetClass.Lane).ToArray();
                if(edges.Length<3 || edges.Any(e=>e.Bridge || e.Class>=StreetClass.Expressway) ||
                    !edges.Any(e=>e.Class>=StreetClass.Arterial))continue;
                var marks=edges.Select(e=>signalArms?.FirstOrDefault(a=>a.Node==node.Id && a.Edge==e.Id)).ToArray();
                int zebras=marks.Count(a=>a?.HasCrossing==true);
                string Detail(int i)
                {
                    var e=edges[i];
                    var d=graph.P(e.A==node.Id?e.B:e.A)-node.P;
                    return $"{e.Id}{e.Class.ToString()[0]}:{d.Length:F1}/{d.Angle*180/Math.PI:F0}"+(marks[i]==null?"-":marks[i].HasCrossing?"Z":"V");
                }
                natural++;
                if(edges.Length==4)full++;
                bool Block(Vector2 p)
                {
                    var x=new CityPoint(p.x,p.y);
                    return lots.Blocked(x,x,.25) || graph.InPaving(x,.18);
                }
                string reason;
                if(Signals?.Incoming(edges[0].Id,node.Id)!=null){complete++;reason="ok";}
                else if(edges.Length>4){forks++;reason="fork";}
                else if(edges.Any(e=>(graph.PA(e)-graph.PB(e)).Length<4.65)){shortArms++;reason="stub";}
                else if(marks.Any(a=>a==null)){bare++;reason="clearance";}
                else if(zebras==0){few++;reason="zebras";}
                else if(marks.Any(a=>Block(a.Pole) || a.HasCrossing && Block(a.OppositePole))){occupied++;reason="occupied";}
                else {forks++;reason="angle";}
                if(edges.Length>=4 || reason=="ok" || (zebras>=1 && reason!="stub"))
                    report($"NODE {key}/{node.Id} {node.P} {reason} "+string.Join(" ",Enumerable.Range(0,edges.Length).Select(Detail)));
            }
            report($"SURVEY {key} arterial={natural} four={full} controlled={complete} angle={forks} stubs={shortArms} clearance={bare} plots={occupied} sparse={few}");
        }

        internal void SignalCandidates(CityStreetGraph g,CityParcelIndex lots,Action<string> report)
        {
            report($"RAW arms={signalArms?.Count} stripes={Crossings.Count} ready={Signals?.Arms.Count}");
            if(Signals!=null)
            {
                int marked=0;
                if(bars!=null)
                foreach(var (arm,fromB,distance,first,end) in bars)
                {
                    if(Signals.Incoming(arm.Edge,arm.Node)!=arm)continue;
                    int painted=0;
                    for(int i=first;i<end;i++)
                    {
                        var m=markings[i];
                        if(m.w<.5f)continue;
                        if(Mathf.Abs((fromB?m.z:m.y)+distance)>.001f || distance<1.5f)
                            throw new InvalidOperationException("stop-only marking absent from road mesh");
                        painted++;
                    }
                    if(painted==0)throw new InvalidOperationException("unpainted short arm");
                    var delta=arm.StopBar;
                    var p=g.P(arm.Node);
                    if(Mathf.Abs(Vector2.Distance(delta,new Vector2((float)p.X,(float)p.Y))-distance-2.30f)>.015f)
                        throw new InvalidOperationException("marking disagrees with approach");
                    marked++;
                }
                if(marked!=Signals.Arms.Count(a=>!a.HasCrossing))
                    throw new InvalidOperationException("short-arm marker count");
                report($"PAINT stop-only={marked} hash={Signals.Arms.Sum(a=>a.Edge)}");
                return;
            }
            foreach(var node in g.Nodes)
            {
                var links=node.Edges.Select(i=>g.Edges[i]).Where(e=>e.Alive && e.Class!=StreetClass.Lane).ToArray();
                if(links.Length<3)continue;
                string Label(StreetEdge e)
                {
                    var end=g.P(e.A==node.Id?e.B:e.A);
                    var delta=end-node.P;
                    var mark=signalArms?.FirstOrDefault(a=>a.Edge==e.Id && a.Node==node.Id);
                    string label=e.Class.ToString().Substring(0,1)+(e.Bridge?"b":"");
                    bool Block(Vector2 p)
                    {
                        var x=new CityPoint(p.x,p.y);
                        return lots.Blocked(x,x,.25) || g.InPaving(x,.18);
                    }
                    return $"{e.Id}{label}:{delta.Length:F1}m/{delta.Angle*180/Math.PI:F0}deg/"+
                        (mark==null?"bare":Block(mark.Pole)||mark.HasCrossing && Block(mark.OppositePole)?"occupied":mark.HasCrossing?"paint":"stop");
                }
                report($"RAW node={node.Id} {node.P} "+string.Join(" ",links.Select(Label)));
                if(links.Count(e=>signalArms?.Any(a=>a.Node==node.Id && a.Edge==e.Id && a.HasCrossing)==true)<2)continue;
                foreach(int id in g.EdgesNear(node.P,node.P,29))
                {
                    var e=g.Edges[id];
                    if(!e.Alive || CityGeometry.SegmentDistance(node.P,g.PA(e),g.PB(e),out _)>28)continue;
                    report($"ADJ {id} {e.Class} bridge={e.Bridge} {e.A}={g.PA(e)}..{e.B}={g.PB(e)} half={g.PavedHalfWidth(e.Class):F3} degree={g.Degree(e.A)}/{g.Degree(e.B)}");
                }
                foreach(var a in signalArms.Where(a=>a.Node==node.Id))
                    report($"ARM {a.Edge} centre={a.Centre} post={a.Pole} other={a.OppositePole} drive={a.Drive}");
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal CityStreetSignals.Arm SurveySignalRoutes(Action<string> report)
        {
            var parcels=Roads.StreetMaps.Access(site.Key).Parcels;
            var bed=CityStreetPaving.Bake(plan.City,plan.Layout,new CityPoint(bedOrigin.x,bedOrigin.z),
                bedCoverage,surveyed,site.Key,null,parcels);
            bed.SignalSurvey(plan.City.Graph,parcels,site.Key,report);
            if(StreetSignals==null)return null;
            var eye=new Vector2(Frame.Forward.x,Frame.Forward.z).normalized;
            CityStreetSignals.Arm picked=null;
            float best=float.NegativeInfinity;
            foreach(var arm in StreetSignals.Arms)
            {
                float t=0;
                while(t<=arm.Cycle && arm.Light(t)!=CityStreetSignals.Aspect.Red)t+=.1f;
                int matches=0;
                foreach(var line in Riders.Select(r=>r.Line).Distinct())
                    for(float s=0;s<line.Length;s+=.25f)
                    {
                        float distance=line.SignalRoom(StreetSignals,t,s,0);
                        if(distance>.03f)continue;
                        var delta=line.Point(s)-arm.StopBar;
                        float side=Vector2.Dot(delta,arm.Right);
                        if(side<0 || side>arm.Drive+.15f || Mathf.Abs(Vector2.Dot(delta,arm.Inbound))>.50f)continue;
                        matches++;
                        break;
                    }
                report($"APPROACH {site.Key}/{arm.Node}/{arm.Edge} facing={Vector2.Dot(arm.Inbound,eye):F2} walk={arm.HasCrossing} routes={matches} near={arm.Centre.magnitude:F1}");
                // A new survey renumbers the street graph. Follow an actual
                // serving circuit, keeping both camera framings inside the
                // active lane survey so the test cannot respawn a queue.
                var focus=arm.StopBar-arm.Inbound*1.8f+arm.Right*2;
                var wide=focus+arm.Inbound*1.6f-arm.Right;
                if(matches==0 || transit==null || !transit.Near(new Vector3(focus.x,0,focus.y)) ||
                    !transit.Near(new Vector3(wide.x,0,wide.y)))continue;
                float score=matches*5+(arm.HasCrossing?2:0)+Vector2.Dot(arm.Inbound,eye);
                if(score<=best)continue;
                best=score;
                picked=arm;
            }
            return picked;
        }

        internal void InspectSignalPaint(Action<string> report)
        {
            var parcels=Roads.StreetMaps.Access(site.Key).Parcels;
            CityStreetPaving.Bake(plan.City,plan.Layout,new CityPoint(bedOrigin.x,bedOrigin.z),
                bedCoverage,surveyed,site.Key,null,parcels).SignalCandidates(plan.City.Graph,parcels,report);
        }
        internal double PostClearance(CityPoint at)
        {
            double gap=double.MaxValue;
            foreach(var w in ownWalks)gap=Math.Min(gap,CityGeometry.SegmentDistance(at,w.a,w.b,out _));
            foreach(var c in ownStripes)gap=Math.Min(gap,CityGeometry.SegmentDistance(at,c.a,c.b,out _));
            foreach(var r in rings)foreach(var span in r.Spans)
                gap=Math.Min(gap,CityGeometry.SegmentDistance(at,span.A,span.B,out _)-.65);
            return gap;
        }
        internal int SignalBatches()
        {
            int n=0;
            if(signalModels!=null)
                foreach(var mesh in signalModels)
                    if(mesh && groups.TryGetValue(mesh,out var batch) && batch.Count>0)n++;
            return n;
        }

        internal bool PaintedSignal(CityStreetSignals.Arm arm)
        {
            foreach(var pair in ownStripes)
            {
                var a=new Vector2((float)pair.a.X,(float)pair.a.Y);
                var b=new Vector2((float)pair.b.X,(float)pair.b.Y);
                if((a-arm.KerbA).sqrMagnitude<.0001f && (b-arm.KerbB).sqrMagnitude<.0001f ||
                    (b-arm.KerbA).sqrMagnitude<.0001f && (a-arm.KerbB).sqrMagnitude<.0001f)return true;
            }
            return false;
        }

        // Use a real painted approach in isolation to put a bus or car at
        // precise distances. A second car must queue, then follow through.
        internal void SignalDrive(CityStreetSignals.Arm arm)
        {
            var line=new CityStreetTransit.Line();
            const float bar=102;
            Vector2 target=arm.StopBar+arm.Right*(arm.Drive*.5f);
            line.Add(target-arm.Inbound*bar);
            line.Add(target+arm.Inbound*90);
            line.NoteApproach(arm.Edge,arm.Node);
            line.Add(target+arm.Inbound*90+arm.Right*40);
            line.Add(target-arm.Inbound*bar+arm.Right*40);
            line.Add(target-arm.Inbound*bar);
            // RoadBed compares the surveyed deck level of both vehicles.
            // Keep the real district plan when isolating their clocks.
            var test=new LivingCitySurface(this){site=site,plan=plan,StreetSignals=StreetSignals};
            void Require(bool ok,string reason)
            {
                if(!ok)throw new InvalidOperationException(reason);
            }
            float First(CityStreetSignals.Aspect code,int span)
            {
                for(float t=0;t<arm.Cycle+1;t+=.05f)
                    if(arm.Light(t)==code && arm.Light(t+span)==code)return t;
                throw new InvalidOperationException("missing phase");
            }
            Commuter Spawn(float distance,float speed,bool bus=false)
            {
                var car=new Commuter{Bus=bus,Line=line,Speed=speed,Paint=bus?0:3,ToStop=175};
                car.S=bar-car.Half-distance;
                line.Sample(car.S,out car.At,out car.Dir);
                test.Riders.Add(car);
                return car;
            }
            float Nose(Commuter car)=>bar-car.S-car.Half;
            // The geometric stop bar can fall on the end of the preceding
            // Bezier, including the curve shared by the first and last leg.
            foreach(bool seam in new[]{false,true}){
                var bend=new CityStreetTransit.Line();
                Vector2 Just(float x,float lane=0)=>target+arm.Inbound*x+arm.Right*lane;
                if(!seam){
                    bend.Add(Just(-21)); bend.Add(Just(-4));bend.Add(Just(-1.3f));bend.Add(Just(.82f));
                    bend.NoteApproach(-1,-1);
                }else bend.Add(Just(.82f));
                bend.Add(Just(12));
                bend.NoteApproach(arm.Edge,arm.Node);
                bend.Add(Just(27,32));bend.Add(Just(-23,32));bend.Add(Just(-21));
                if(seam){bend.Add(Just(-4));bend.Add(Just(-1.3f));bend.Add(Just(.82f));}
                bend.NoteApproach(-2,-2);
                float at=seam?bend.Length-.82f:21;
                float t=First(CityStreetSignals.Aspect.Red,3);
                float allowance=bend.SignalRoom(StreetSignals,t,at-2,0);
                Require(Math.Abs(allowance-1.62f)<.004,"previous curve missed; seam="+seam+" allowance="+allowance);
                Require(float.IsPositiveInfinity(bend.SignalRoom(StreetSignals,t,at+.3f,2)),"clearing loop erroneously held");
            }
            foreach(bool bus in new[]{true,false})
            foreach(float dt in new[]{.016f,.05f,.1f,.16f})
            {
                test.Riders.Clear();
                var leader=Spawn(28,bus?7.2f:9.7f,bus);
                var follower=Spawn(47,8);
                float red=First(CityStreetSignals.Aspect.Red,11);
                float left=28;
                bool slowed=false;
                for(float t=0;t<10;t+=dt)
                {
                    test.streetTime=red+t;
                    test.TickCommute(dt);
                    float gap=Nose(leader);
                    Require(gap>=.15f && gap<=left+.01f,"red overshoot or reversal");
                    left=gap;
                    if(gap>2 && gap<7 && leader.Speed>1 && leader.Speed<7)slowed=true;
                    Require(follower.S<leader.S-leader.Half-follower.Half,"overlapping queue");
                }
                Require(left<.64f && slowed && leader.Speed==0 && follower.Speed==0 && leader.Wait==0,
                    "stop bar, queue or bus dwell");
                float old=leader.S;
                test.streetTime=First(CityStreetSignals.Aspect.Green,7);
                test.TickCommute(0);
                Require(leader.S==old,"motion on pause");
                for(float t=0;t<6;t+=dt){test.streetTime+=dt;test.TickCommute(dt);}
                Require(Nose(leader)<-14 && Nose(follower)<-4,"failed to depart");
                test.Riders.Clear();
                var clearing=Spawn(-.2f,3);
                test.streetTime=red;
                for(int j=0;j<90;j++)test.TickCommute(dt);
                Require(Nose(clearing)<-5,"entered traffic stopped");
                test.Riders.Clear();
                var amber=Spawn(2.5f,8);
                test.streetTime=First(CityStreetSignals.Aspect.Amber,1);
                for(float t=0;t<.8f;t+=dt)test.TickCommute(dt);
                Require(Nose(amber)<-3,"emergency braking on late amber");
                test.Riders.Clear();
                var distant=Spawn(25,7.5f);
                for(float t=0;t<8;t+=dt){test.streetTime+=dt;test.TickCommute(dt);}
                Require(Nose(distant)>.15f && Nose(distant)<.64f,"distant car crossed on amber");
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // A compact old centre can legitimately have no controlled junction.
        // Survey the whole town before deciding that lights are absent, then
        // move the real camera to the nearest painted crossing. Assertions,
        // lamp pixels and vehicles below still use the live street sheet.
        static async Task<bool> FindTownSignals(TownSite town,float scale)
        {
            var view=demo.Streets;
            if(view.StreetSignals?.Arms.Any(s=>s.HasCrossing)==true)return true;
            var arm=view.SurveyOuterSignals(Report);
            if(arm==null)return false;
            await CentreOn(town.Offset(arm.Centre),scale);
            await Wait(()=>demo.InStreets && view.Site.Key==town.Key && view.Plan.Era==5 && view.Paved &&
                view.StreetSignals?.Arms.Any(s=>s.HasCrossing)==true && view.ResidentCount>0,
                "outer pedestrian lights "+town.Key,55);
            await Frames(56);
            return true;
        }

        // Follow a vehicle on one of the live A* circuits. All positions,
        // queues and phase changes come from the ordinary street simulation.
        static async Task CheckStreetQueue(TownSite district,float angle,LivingCitySurface view,
            CityStreetSignals.Arm lamp)
        {
            Check(lamp!=null,"missing live circuit signal");
            var focus=lamp.StopBar-lamp.Inbound*1.8f+lamp.Right*2;
            double noon=.5-district.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            await CentreOn(district.Offset(focus),angle/district.Scale*43);
            await Frames(65);
            LivingCitySurface.Commuter held=null;
            float station=0,elapsed=0;
            int high=0,stopped=0;
            for(int step=0;step<1750;step++)
            {
                view.Tick(nav,demo.CityMaps,district,angle,.1f,view.Town,.1f);
                var arm=view.StreetSignals?.Incoming(lamp.Edge,lamp.Node);
                Check(arm!=null,"lost live junction");
                var light=arm.Light(view.WalkClock);
                if(held==null)
                {
                    if(light==CityStreetSignals.Aspect.Red)
                    foreach(var car in view.Riders)
                    {
                        if(car.Wait>0 || car.Speed>.05f || Vector2.Dot(car.Dir,arm.Inbound)<.6f)continue;
                        var proj=car.Line.Point(car.S+car.Half)-arm.StopBar;
                        float side=Vector2.Dot(proj,arm.Right);
                        float d=-Vector2.Dot(proj,arm.Inbound);
                        if(d<.1f || d>.64f || side<0 || side>arm.Drive+.1f)continue;
                        float limit=car.Line.SignalRoom(view.StreetSignals,view.WalkClock,car.S+car.Half,car.Speed);
                        if(limit>.01f)continue;
                        held=car;
                        station=car.Odometer;
                        high=view.Riders.Count;
                        await Frames(3);
                        Report($"QUEUE {district.Key}/{arm.Node} edge={arm.Edge} route={car.Route} bus={car.Bus} nose={d:F2} speed={car.Speed:F2} riders={high} clock={view.WalkClock:F2}");
                        Shot("signal-queue");
                        var wide=focus+arm.Inbound*1.6f-arm.Right;
                        await CentreOn(district.Offset(wide),angle/district.Scale*36);
                        await Frames(8);
                        Shot("signal-queue-wide");
                        await CentreOn(district.Offset(focus),angle/district.Scale*43);
                        await Frames(8);
                        break;
                    }
                }
                else
                {
                    Check(view.Riders.Contains(held),"vehicle reset at lights");
                    float progress=held.Odometer-station;
                    if(light==CityStreetSignals.Aspect.Red)
                    {
                        Check(progress<.05f,"red-light departure");
                        stopped++;
                    }
                    if(light==CityStreetSignals.Aspect.Green && progress>4.0f)
                    {
                        await Frames(3);
                        Report($"DEPART {district.Key}/{arm.Node} redSamples={stopped} elapsed={elapsed:F1} travelled={progress:F2} speed={held.Speed:F2} clock={view.WalkClock:F2}");
                        Shot("signal-depart");
                        var wide=focus+arm.Inbound*1.6f-arm.Right;
                        await CentreOn(district.Offset(wide),angle/district.Scale*36);
                        await Frames(8);
                        Shot("signal-depart-wide");
                        return;
                    }
                    elapsed+=.1f;
                }
                if(step%30==29)await Frames(1);
            }
            Check(false,"no live stop and release");
        }

        static IGrouping<int,CityStreetSignals.Arm> FourWay(LivingCitySurface view)
        {
            if(view.StreetSignals==null)return null;
            var look=new Vector2(view.Frame.Forward.x,view.Frame.Forward.z).normalized;
            var graph=view.Plan.City.Graph;
            return view.StreetSignals.Arms.GroupBy(a=>a.Node)
                .Where(g=>g.Count()==4 && g.Where(a=>a.HasCrossing).Select(a=>a.Group).Distinct().Count()==2 &&
                    g.Any(a=>Vector2.Dot(a.Inbound,look)>.85f))
                .OrderByDescending(g=>graph.P(g.Key).Length).FirstOrDefault();
        }

        static async Task CheckFourWay(TownSite town,float angle,LivingCitySurface view)
        {
            float scale=angle/town.Scale;
            // Follow the outermost complete crossing, then leave this street
            // sheet. Reacquire all four arms after a real pan to its position.
            // Node numbers change whenever the street survey splits an edge.
            var look=new Vector2(view.Frame.Forward.x,view.Frame.Forward.z).normalized;
            var graph=view.Plan.City.Graph;
            var target=FourWay(view);
            Check(target!=null,"no four-way zebra crossing on the metropolitan sheet");
            int node=target.Key;
            var p=graph.P(node);
            var centre=town.Offset(new Vector2((float)p.X,(float)p.Y));
            await CentreOn(town.Location,scale*.88f);
            Check(view.StreetSignals==null,"metropolitan sheet held after leaving street view");
            await CentreOn(town.Location,scale*19);
            await Wait(()=>demo.InStreets && view.Site.Key==town.Key && view.Plan.Era==5 && view.Paved,"inner signal survey",55);
            await Frames(24);
            int before=view.StreetSignals?.Arms.Count(a=>a.Node==node)??0;
            await CentreOn(centre,scale*4.5f);
            await Frames(55);
            view.SurveySignalRoutes(Report);
            int arms=view.StreetSignals?.Arms.Count(a=>a.Node==node)??0;
            Report($"BORDER {town.Key}/{node} before={before} arms={arms} distance={p.Length:F1}");
            await CentreOn(centre,scale*26);
            await Frames(18);
            Shot("signal-four-way");
            Check(arms==4 && view.StreetSignals.Arms.Where(a=>a.Node==node && a.HasCrossing)
                .Select(a=>a.Group).Distinct().Count()==2,
                "incomplete four-way after recentering");
            var near=view.StreetSignals.Arms.Where(a=>a.Node==node).OrderByDescending(a=>Vector2.Dot(a.Inbound,look)).First();
            Check(Vector2.Dot(near.Inbound,look)>.85f,"no forward lamp");
            var shot=near.Pole-near.Right*SignalArt.Reach+near.Inbound*1.3f;
            await CentreOn(town.Offset(shot),scale*58);
            await Frames(18);
            foreach(var state in new[]{CityStreetSignals.Aspect.Green,CityStreetSignals.Aspect.Amber,CityStreetSignals.Aspect.Red})
            {
                for(int i=0;i<800 && near.Light(view.WalkClock)!=state;i++)
                {
                    view.Tick(nav,demo.CityMaps,town,angle,.125f,view.Town,.125f);
                    if(i%40==39)await Frames(1);
                }
                await Frames(3);
                Check(view.StreetSignals?.Incoming(near.Edge,near.Node)?.Light(view.WalkClock)==state && view.SignalBatches()>0,
                    "missing frontal lamp");
                Shot("signal-front-"+state.ToString().ToLowerInvariant());
            }
        }

        static async Task CheckSignals()
        {
            var original=site;
            try{await SurveySignals();}
            finally{site=original;}
        }

        static async Task SurveySignals()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var seats=catalogue.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.Population).ThenBy(t=>t.Key).ToArray();
            site=seats.First(t=>CityViewBuilder.EraOf(t)<=4);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float angle=Mathf.PI*2/app.World.Width;
            float ppt=angle/site.Scale;
            CityMapLayer.PreviewEra=4;
            await CentreOn(site.Location,ppt*5f);
            await Wait(()=>demo.InStreets && demo.Streets.Plan.Era==4 && demo.Streets.Paved,"pre-motor paving",55);
            var view=demo.Streets;
            Check(view.StreetSignals==null && view.SignalBatches()==0,"early traffic lights");
            CityMapLayer.PreviewEra=5;
            await Wait(()=>demo.InStreets && view.Plan.Era==5 && view.Paved && view.Site.Key==site.Key,
                "signal junctions",55);
            await Frames(90);
            async Task<TownSite> SelectSignalSite(int except,int preferred)
            {
                foreach(var town in seats.Where(t=>t.Key!=except).OrderByDescending(t=>t.Key==preferred))
                {
                    site=town;
                    float scale=angle/town.Scale;
                    if(view.Site?.Key!=town.Key)
                    {
                        await CentreOn(town.Location,scale*5);
                        await Wait(()=>demo.InStreets && view.Site?.Key==town.Key && view.Plan?.Era==5 &&
                            view.Paved,"signal survey "+town.Key,70);
                        await Frames(60);
                    }
                    if(await FindTownSignals(town,scale*5))
                    {
                        double noon=.5-town.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                        app.World.Day+=noon-Math.Floor(noon);
                        Report($"SIGNAL-SELECT city={town.Key} population={town.Population}");
                        return town;
                    }
                }
                throw new InvalidOperationException("no second town with a controlled zebra in the campaign");
            }
            site=await SelectSignalSite(-1,site.Key);
            ppt=angle/site.Scale;
            var signals=view.StreetSignals;
            view.InspectSignalPaint(Report);
            view.SurveySignalRoutes(Report);
            Check(signals!=null && signals.Arms.Count>=3,"no controlled approaches");
            float paused=view.WalkClock;
            await Frames(22);
            Check(paused==view.WalkClock,"signal clock advanced while paused");
            var lots=demo.CityMaps.Access(site.Key).Parcels;
            var graph=view.Plan.City.Graph;
            int junctions=0;
            double clearance=double.MaxValue;
            foreach(var group in signals.Arms.GroupBy(a=>a.Node))
            {
                junctions++;
                Check(group.Count()>=3 && group.Select(a=>a.Group).Distinct().Count()==2,"incomplete junction");
                var first=group.First();
                foreach(var a in group)
                {
                    Check(graph.IsSignalApproach(graph.Edges[a.Edge],a.Node,view.Plan.Layout),
                        "short blind arm received a light");
                    Check(view.PaintedSignal(a)==a.HasCrossing && Mathf.Abs(Vector2.Dot(a.Centre-a.StopBar,a.Inbound)-2.30f)<.002f,
                        "signal misaligned with crossing or stop bar");
                    Check(a.ClearanceSeconds>=a.Width/.82f && a.WalkSeconds>=5,"insufficient walk clearance");
                    foreach(var p in a.HasCrossing?new[]{a.Pole,a.OppositePole}:new[]{a.Pole})
                    {
                        var at=new CityPoint(p.x,p.y);
                        clearance=Math.Min(clearance,view.PostClearance(at));
                        Check(!graph.InPaving(at,.18) && !lots.Blocked(at,at,.24) &&
                            view.SignalPostNear(at,.18),"post conflicts with traffic or roof");
                    }
                    if(a.HasCrossing)Check(signals.FindWalk(a.KerbA,a.KerbA-a.Right*3.6f)==a &&
                        signals.FindWalk(a.KerbB,a.KerbB+a.Right*3.6f)==a,"one-sided walk detection");
                    bool amber=false,walk=false,flash=false,clear=false;
                    for(float t=0;t<a.Cycle;t+=.125f)
                    {
                        var phase=a.Light(t);
                        var step=a.Walk(t);
                        amber|=phase==CityStreetSignals.Aspect.Amber;
                        walk|=step==CityStreetSignals.Pedestrian.Green;
                        flash|=step==CityStreetSignals.Pedestrian.Flashing;
                        clear|=group.All(b=>b.Light(t)==CityStreetSignals.Aspect.Red);
                        Check(step==CityStreetSignals.Pedestrian.Red || phase==CityStreetSignals.Aspect.Red,
                            "walk and approaching cars both released");
                        Check(first.Group==a.Group?first.Light(t)==phase:first.Light(t)==CityStreetSignals.Aspect.Red ||
                            phase==CityStreetSignals.Aspect.Red,"phase conflict");
                    }
                    Check(amber && walk==a.HasCrossing && flash==a.HasCrossing && clear,"missing caution or clearance interval");
                }
            }
            Report($"POSTS gap={clearance:F3}m strips={signals.Arms.Count(a=>a.HasCrossing)} vehicle-only={signals.Arms.Count(a=>!a.HasCrossing)}");
            Check(clearance>.60,"signal post encroaches on a real footway or wall");
            var eye=new Vector2(view.Frame.Forward.x,view.Frame.Forward.z).normalized;
            var arm=signals.Arms.Where(a=>a.HasCrossing).OrderBy(a=>a.Centre.magnitude*.005f-Vector2.Dot(a.Inbound,eye)).First();
            view.SignalDrive(arm);
            Report($"SIGNALS city={site.Key} junctions={junctions} arms={signals.Arms.Count} batches={view.SignalBatches()} " +
                $"node={arm.Node} edge={arm.Edge} at={arm.Centre} cycle={arm.Cycle:F1}s width={arm.Width:F2}m " +
                $"clearance={arm.ClearanceSeconds:F2}s pause={paused:F3} queues=8");
            var centre=graph.P(arm.Node);
            await CentreOn(site.Offset(new Vector2((float)centre.X,(float)centre.Y)),ppt*19);
            await Frames(20);
            Shot("signal-junction");
            var head=arm.Pole-arm.Right*SignalArt.Reach;
            await CentreOn(site.Offset(head),ppt*58);
            await Frames(16);
            async Task Photograph(CityStreetSignals.Aspect want,string name)
            {
                for(int i=0;i<800;i++)
                {
                    if(arm.Light(view.WalkClock)==want && (want!=CityStreetSignals.Aspect.Red ||
                        arm.Walk(view.WalkClock)==CityStreetSignals.Pedestrian.Green))break;
                    view.Tick(nav,demo.CityMaps,site,angle,.125f,view.Town,.125f);
                    if(i%60==59)await Frames(1);
                }
                await Frames(3);
                var current=view.StreetSignals?.Incoming(arm.Edge,arm.Node);
                Check(current!=null && current.Light(view.WalkClock)==want && view.SignalBatches()>0 &&
                    view.SignalBatches()<=8,"selected light or shared draw batches");
                var pixels=Shot("signal-"+name,true);
                var lens=head+arm.Right*(((int)want-1)*SignalArt.Spacing)-arm.Inbound*.21f;
                var on=view.Frame.Screen(new Vector3(lens.x,SignalArt.Height+.12f,lens.y));
                int size=Mathf.CeilToInt(.27f*view.Frame.PixelsPerMetre),lit=0;
                for(int y=(int)on.y-size;y<=(int)on.y+size;y++)
                for(int x=(int)on.x-size;x<=(int)on.x+size;x++)
                {
                    if((uint)x>=cam.pixelWidth || (uint)y>=cam.pixelHeight)continue;
                    var p=pixels[x+y*cam.pixelWidth];
                    if(want==CityStreetSignals.Aspect.Red ? p.r>165 && p.r>1.7f*p.g && p.r>1.5f*p.b :
                        want==CityStreetSignals.Aspect.Green ? p.g>148 && p.g>1.5f*p.r && p.g>1.14f*p.b :
                        p.r>174 && p.g>110 && p.b<95 && p.r>1.07f*p.g)lit++;
                }
                Report($"LAMP {name} at={on} pixels={lit} walk={arm.Walk(view.WalkClock)} batches={view.SignalBatches()}");
                Check(lit>95,"missing coloured signal in the camera");
            }
            foreach(var night in new[]{false,true})
            {
                if(night){app.World.Day+=.5;await Frames(66);}
                Check(view.Town.IsNight==night,"lighting state");
                string sky=night?"night-":"day-";
                await Photograph(CityStreetSignals.Aspect.Green,sky+"green");
                await Photograph(CityStreetSignals.Aspect.Amber,sky+"amber");
                await Photograph(CityStreetSignals.Aspect.Red,sky+"red");
            }
            await CentreOn(site.Location,ppt*.88f);
            Check(view.StreetSignals==null && view.SignalBatches()==0,"unreleased signal sheet");
            var busy=await SelectSignalSite(site.Key,-1);
            site=busy;
            float tile=angle/busy.Scale;
            var city=view.StreetSignals;
            view.InspectSignalPaint(Report);
            Check(city?.Arms.Count>=3,"missing metropolitan lights");
            int complex=0;
            foreach(var group in city.Arms.GroupBy(a=>a.Node))
            {
                if(group.Count()>=4)complex++;
                foreach(var a in group)
                {
                    Check(view.PaintedSignal(a)==a.HasCrossing,"metropolitan zebra mismatch");
                    foreach(var pole in a.HasCrossing?new[]{a.Pole,a.OppositePole}:new[]{a.Pole})
                    {
                        var at=new CityPoint(pole.x,pole.y);
                        var index=demo.CityMaps.Access(busy.Key).Parcels;
                        Check(!view.Plan.City.Graph.InPaving(at,.18) && !index.Blocked(at,at,.24) &&
                            view.PostClearance(at)>.60,"metropolitan post clearance");
                    }
                }
            }
            var largest=city.Arms.GroupBy(a=>a.Node).OrderByDescending(g=>g.Count()).First();
            var junction=view.Plan.City.Graph.P(largest.Key);
            view.SignalDrive(largest.First());
            await CentreOn(busy.Offset(new Vector2((float)junction.X,(float)junction.Y)),tile*19);
            await Frames(20);
            Report($"METRO city={busy.Key} junctions={city.Arms.Select(a=>a.Node).Distinct().Count()} " +
                $"four-way={complex} arms={city.Arms.Count} largest={largest.Count()} batches={view.SignalBatches()}");
            Shot("signal-metro");
            // The largest city can put its sole junction in an outlying
            // industrial district with no passenger circuit. Find a served
            // signal and a complete four-way in the current campaign.
            bool queue=false,fourWay=false;
            var candidates=catalogue.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.Key==busy.Key).ThenByDescending(t=>t.Population).ThenBy(t=>t.Key);
            foreach(var town in candidates)
            {
                int key=town.Key;
                site=town;
                if(key!=busy.Key)
                {
                    await CentreOn(town.Location,angle/town.Scale*5);
                    await Wait(()=>demo.InStreets && view.Site.Key==key && view.Plan.Era==5 && view.Paved,
                        "search live signals "+key,55);
                    await Frames(70);
                }
                if(view.StreetSignals==null)continue;
                if(!queue)
                {
                    var served=view.SurveySignalRoutes(Report);
                    if(served!=null)
                    {
                        await CheckStreetQueue(town,angle,view,served);
                        queue=true;
                    }
                }
                if(!fourWay && FourWay(view)!=null)
                {
                    await CheckFourWay(town,angle,view);
                    fourWay=true;
                }
                if(queue && fourWay)break;
            }
            Check(queue && fourWay,"no served circuit or complete four-way in the live survey");
            int compact=0;
            foreach(var town in candidates)
            {
                if(compact>=2)break;
                int key=town.Key;
                site=town;
                double noon=.5-town.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float scale=angle/town.Scale;
                await CentreOn(town.Location,scale*4.5f);
                await Wait(()=>demo.InStreets && view.Site.Key==key && view.Plan.Era==5 && view.Paved,"survey "+key,55);
                await Frames(78);
                view.SurveySignalRoutes(Report);
                if(view.StreetSignals==null)continue;
                // Require both a surveyed zebra and a second stop-only arm
                // at the same compact junction, in two different cities.
                if(view.StreetSignals.Arms.GroupBy(a=>a.Node).Any(g=>
                    g.Any(a=>a.HasCrossing) && g.Any(a=>!a.HasCrossing)))
                {
                    compact++;
                    Report($"SIGNAL compact town {key} with zebra and stop-only arms");
                }
                var look=new Vector2(view.Frame.Forward.x,view.Frame.Forward.z).normalized;
                var chosen=view.StreetSignals.Arms.OrderByDescending(a=>Vector2.Dot(a.Inbound,look)).First();
                var pt=chosen.Pole-chosen.Right*SignalArt.Reach;
                await CentreOn(town.Offset(pt),scale*38);
                await Frames(22);
                Shot("signal-approach-"+key);
            }
            Check(compact>=2,"missing compact crossings in two live towns");

        }
    }
}
#endif
