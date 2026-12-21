// -cityMode LaneSurvey. Compare a prepared survey with the live synchronous
// service, then watch registration and the first ABPath on the shared engine.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetTransit
    {
        internal (int checks,int hits) CompareBoarding(CityStreetTransit cold)
        {
            if(boarding==null || cold.boarding!=null || walks!=cold.walks)
                throw new InvalidOperationException("missing paired boarding index");
            int checks=0,hits=0;
            void Verify(Vector2 point,Vector2 direction)
            {
                bool indexed=HasFootway(point,direction);
                if(indexed!=cold.HasFootway(point,direction))
                    throw new InvalidOperationException("changed bus access at "+point);
                checks++;
                if(indexed)hits++;
            }
            for(int i=0;i<walks.Count;i+=Math.Max(1,walks.Count/128))
            {
                var w=walks[i];
                var at=V((w.a+w.b)*.5);
                var axis=V((w.b-w.a).Normalized);
                var right=new Vector2(axis.y,-axis.x);
                Verify(at,axis);
                Verify(at+right*.47f,axis);
                Verify(at-right*.501f,axis);
                Verify(at,right);
            }
            Verify(anchor+new Vector2(1800,0),Vector2.up);
            return (checks,hits);
        }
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

    internal sealed partial class CityStreetPaths
    {
        internal static void CheckDetachedEdges()
        {
            const int n=4096;
            // Skip the first two welds, so no survey vertex ID matches
            // its live slot. Repeat a crossing in the reverse direction.
            PavementDraft Street()
            {
                var plan=new PavementDraft(8192,default,0);
                plan.Append(new CityPoint(-2,0),new CityPoint(-1,0),true);
                for(int i=0;i<n-1;i++)plan.Append(new CityPoint(i,0),new CityPoint(i+1,0),true);
                for(int i=0;i<n-1;i++)plan.Admit(i,new CityPoint(i,0),new CityPoint(i+1,0),i+2,i+3,(uint)(1000+i));
                plan.AdmitCrossing(1,0,4100);
                return plan;
            }

            var partial=Street();
            partial.ReserveShells();
            if(partial.Detached!=null)throw new InvalidOperationException("partial node table considered complete");
            var fresh=Enumerable.Range(0,n).Select(i=>new PavementNode(i)).ToArray();
            using var fallback=new EdgeBatch(partial);
            fallback.Complete(fresh);
            var ready=Street();
            for(int i=0;i<8;i++)ready.ReserveShells();
            var nodes=ready.Detached;
            if(nodes==null)throw new InvalidOperationException("missing dense connection job");
            using(var batch=new EdgeBatch(ready))
            {
                batch.Complete(null);
                for(int i=0;i<n;i++)
                {
                    var edges=batch.Slots[i];
                    var live=fallback.Slots[i];
                    if(ready.Local[i].key!=PavementKey(new CityPoint(i,0)) || live.Length!=edges.Length ||
                        nodes[i].NodeIndex!=GraphNode.InvalidNodeIndex || nodes[i].connections!=null ||
                        ((PavementNode)nodes[i]).Slot!=i ||
                        edges.Length!=(i==0 || i==n-1 ? 1 : 2) ||
                        i>0 && (edges[0].node!=nodes[i-1] || edges[0].cost!=(i==1?4100:999+i)) ||
                        i<n-1 && (edges[^1].node!=nodes[i+1] || edges[^1].cost!=(i==0?4100:1000+i)))
                        throw new InvalidOperationException("premature registration or changed connection at "+i);
                    for(int j=0;j<edges.Length;j++)
                        if(live[j].node!=fresh[((PavementNode)edges[j].node).Slot] || live[j].cost!=edges[j].cost ||
                            !live[j].isOutgoing || !live[j].isIncoming || !edges[j].isOutgoing || !edges[j].isIncoming)
                            throw new InvalidOperationException("fallback connection changed at "+i);
                }
            }
            var broken=Street();
            for(int i=0;i<8;i++)broken.ReserveShells();
            broken.Links.Add((0,n-1,int.MaxValue,1));
            using(var job=new EdgeBatch(broken))
            {
                try { job.Complete(null); }
                catch(InvalidOperationException error) when(error.InnerException is IndexOutOfRangeException)
                {
                    if(broken.Detached.Take(n).All(x=>x.NodeIndex==GraphNode.InvalidNodeIndex && x.connections==null))return;
                }
                throw new InvalidOperationException("failed connection job published partial pavement");
            }
        }

        int visitedWorkPoints;
        partial void VisitWorkCandidate()=>visitedWorkPoints++;

        // The old insertion-order scan is the reference, including tied
        // distances, the strict radius and obstacles on the final approach.
        internal (int queries,int inspected,int full) CompareWorkQueries()
        {
            int queries=0;
            visitedWorkPoints=0;
            void Probe(Vector2 end,PointNode area,float radius,bool barrier)
            {
                bool Open(Vector2 a,Vector2 b)=>!barrier || a.x>b.x || a.y<b.y-1.25f;
                PointNode reference=null;
                float ds=radius*radius;
                foreach(var node in points)
                {
                    var at=Point(node);
                    var d=(at-end).sqrMagnitude;
                    if(d>=ds || !node.Walkable || area!=null && area.Area!=node.Area || !Open(at,end))continue;
                    reference=node; ds=d;
                }
                var actual=NearestWorkNode(end,area,radius,Open);
                if(reference!=actual)throw new InvalidOperationException($"work approach changed at {end} radius={radius}");
                queries++;
            }
            for(int i=0;i<points.Count;i+=Math.Max(1,points.Count/64))
            {
                var node=points[i];
                var at=Point(node);
                Probe(at+Vector2.right*14,node,14,false);
                Probe(at+new Vector2(7.1f,-4.8f),null,14,true);
                Probe(at+new Vector2(-34,39),node,40,true);
                Probe(at+new Vector2(88.3f,63.2f),null,145,false);
                Probe(centre+new Vector2((i%45-22)*32f,(i%39-19)*32f),node,25,true);
                if(node.connections?.Length>0)
                    Probe((at+Point(node.connections[0].node))*.5f,node,34,false);
            }
            Probe(centre+new Vector2(1300,1100),null,145,false);
            return (queries,visitedWorkPoints,points.Count*queries);
        }

        // Preserve both the connection order (A* tie-breaks) and the
        // directional passing width on all sides of each zebra.
        internal bool SamePavements(CityStreetPaths cold)
        {
            if(cold==null || era!=cold.era || survey==null || cold.survey?.clearance==null)return false;
            // Keep the direct graph as an independent reference. Historic
            // roads have clearance but no pavement or crossing tables.
            var reference=cold.survey;
            if(era>=4 && (reference.interior==null || reference.marked==null || reference.passing==null))return false;
            if(!ReferenceEquals(points.Array,graph.nodes) || points.Offset!=0 || points.Count!=graph.nodeCount ||
                !ReferenceEquals(cold.points.Array,cold.graph.nodes) || cold.points.Offset!=0 || cold.points.Count!=cold.graph.nodeCount ||
                points.Count!=cold.points.Count)return false;
            if(CandidateCount!=cold.CandidateCount || candidateSnapshot==null || cold.candidateSnapshot==null)return false;
            // A* components use engine-global IDs. Compare exact membership
            // in both directions rather than requiring equal numeric labels.
            var hotArea=new Dictionary<uint,uint>();
            var coldArea=new Dictionary<uint,uint>();
            for(int i=0;i<CandidateCount;i++)
            {
                var a=candidateSnapshot[i];var b=cold.candidateSnapshot[i];
                if(a.id!=b.id || !a.at.Equals(b.at) || a.radius!=b.radius ||
                    hotArea.TryGetValue(a.area,out uint s) && s!=b.area ||
                    coldArea.TryGetValue(b.area,out uint t) && t!=a.area)return false;
                hotArea[a.area]=b.area;
                coldArea[b.area]=a.area;
            }
            for(int i=0;i<points.Count;i++)
            {
                var a=points[i];var b=cold.points[i];
                if(a.position!=b.position || a.Walkable!=b.Walkable ||
                    !TryClearance(a,out float width) || !reference.clearance.TryGetValue(b,out float other) || width!=other ||
                    survey.IsInterior(a)!=(reference.interior?.Contains(b)==true) ||
                    (a.connections?.Length??0)!=(b.connections?.Length??0))return false;
                if(a.connections==null)continue;
                for(int j=0;j<a.connections.Length;j++)
                {
                    var x=a.connections[j];var y=b.connections[j];
                    (float room,float limit) n=default;
                    if(x.node.position!=y.node.position || x.cost!=y.cost || x.isOutgoing!=y.isOutgoing ||
                        x.isIncoming!=y.isIncoming || survey.IsMarked(a,x.node)!=(reference.marked?.Contains((b,y.node))==true) ||
                        survey.TryWidth(a,x.node,out var m)!=(reference.passing?.TryGetValue((b,y.node),out n)==true) ||
                        m!=n)return false;
                }
            }
            return true;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        int stopChecks;
        partial void SurveyedStop()=>stopChecks++;

        // A stationary approach may classify paint, never serve a passenger.
        // The first live bay must also match a full scan with no column index.
        internal int CheckedStripeCount()
        {
            if(platforms.Count!=0 || surveyedRiders.Count!=0 || Riders.Count!=0 ||
                stopChecks!=0 || ownStripes==null || platformStripes?.Source!=ownStripes)
                throw new InvalidOperationException("approach should prepare only the published zebra index");
            var other=new List<(CityPoint a,CityPoint b)>(ownStripes);
            if(platformStripes.Find(other,frame.Centre.x,6.31)!=null ||
                platformStripes.Find(ownStripes,frame.Centre.x,8)!=null ||
                platformStripes.Find(ownStripes,frame.Centre.x+2200,6.31)!=null)
                throw new InvalidOperationException("stale, oversized or distant stripe query used a local column");
            return ownStripes.Count;
        }

        // Compare every field, including the overlap decision for a second
        // service using the same kerb. The temporary rider never ticks or
        // draws. Restore the production list and survey before yielding.
        internal (int appended,int replayed,int total) ComparePlatformAppend()
        {
            var bus=Riders.First(r=>r.Bus);
            var original=platforms.ToArray();
            var index=platformStripes;
            int n=Riders.Count;
            try
            {
                stopChecks=0;
                Riders.Add(new Commuter {Bus=true,Line=bus.Line,Route=101});
                SurveyPlatforms();
                int appended=stopChecks;
                var incremental=platforms.ToArray();
                stopChecks=0;
                SurveyPlatforms();
                int replayed=stopChecks;
                stopChecks=0;
                platformBed=null;
                platformStripes=null;
                SurveyPlatforms();
                if(!incremental.SequenceEqual(platforms) || stopChecks!=platforms.Count ||
                    appended!=bus.Line.Stops.Count || replayed!=0)
                    throw new InvalidOperationException("platform placement or survey prefix changed");
                return (appended,replayed,stopChecks);
            }
            finally
            {
                Riders.RemoveRange(n,Riders.Count-n);
                platformStripes=index;
                SurveyPlatforms();
                if(!original.SequenceEqual(platforms))
                    throw new InvalidOperationException("platforms changed after service withdrawal");
            }
        }

        internal CityStreetTransit.LaneSurvey ValidationSurvey=>laneSurvey;
        internal CityStreetTransit ValidationTransit=>transit;
        internal bool ValidationFootpaths=>routes!=null;
        internal (int queries,int inspected,int full) CompareWorkQueries()=>routes.CompareWorkQueries();
        internal int SlotsOnApproach=>routes.InitialFootpathSlots;
        internal bool KeptFootpathArray=>routes.KeptNodeArray;
        internal double FootpathSelectMs=>routes.SelectMilliseconds;
        internal double FootpathInstallMs=>routes.InstallMilliseconds;
        internal int PreparedSlices=>routes.PreparedSlices;
        internal int ReservedConnections=>routes.ReservedConnections;
        internal int PreparedPairBuffers=>routes.PreparedPairBuffers;
        internal int PreparedReferences=>routes.PreparedReferences;
        internal int PreparedTripTables=>routes.PreparedTripTables;
        internal int TripCandidates=>routes.CandidateCount;
        internal (int n,int cold,bool equal) CompareSidewalks()
        {
            float min=1,max=1;
            if(walkSheets.Count>0)
                foreach(var link in surveyed)
                {
                    float s=(float)link.Into(site.Key).Scale;
                    min=Mathf.Min(min,s);max=Mathf.Max(max,s);
                }
            int start=PavementTests;
            using var cold=new CityStreetPaths(navigation.Engine,plan.City,frame.Centre,BlockedFootpath,footways,crossings,
                null,(ownWalks?.Count??0,min,max));
            return (cold.Nodes,PavementTests-start,routes.SamePavements(cold));
        }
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
            // A hidden editor can still deliver desktop wheel input. Keep
            // this fixed camera under script control through the era change.
            var panel=app.GetComponentInChildren<UIDocument>().rootVisualElement;
            int ignored=0;
            panel.RegisterCallback<WheelEvent>(e=>{ignored++;e.StopImmediatePropagation();},TrickleDown.TrickleDown);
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

            void FootState(string step)
            {
                var graphs=AstarPath.active.data.graphs.Where(g=>g?.name=="ORBIS · residential footpaths")
                    .Select(g=>$"{g.graphIndex}/{g.CountNodes()}");
                Report($"FOOT {step} #{view.Site?.Key} frame={Time.frameCount} era={view.Plan?.Era} " +
                    $"zoom={nav.PixelsPerTile/ppt:F3} local={view.Frame.PixelsPerMetre:F3} routes={view.ValidationFootpaths} " +
                    $"residents={view.ResidentCount} graphs=[{string.Join(",",graphs)}] height={Screen.height}");
            }
            await CentreOn(site.Location,ppt*2.35f);
            FootState("withdraw");
            CityMapLayer.PreviewEra=5;
            await Wait(()=>demo.InStreets && view.Site.Key==site.Key && view.Plan.Era==5 && view.Paved &&
                view.ValidationSurvey?.Complete==true,"approach survey",55);
            var ready=view.ValidationSurvey;
            FootState("approach");
            // Without isolation one ordinary wheel increment moves the
            // camera from 2.35 to 3.279 px/m, correctly spawning walkers.
            var viewport=panel.Q("viewport");
            int prior=ignored;
            var simulated=new Event{type=EventType.ScrollWheel,mousePosition=viewport.worldBound.center,delta=new Vector2(0,-3)};
            using(var nudge=WheelEvent.GetPooled(simulated))
            {
                nudge.target=viewport;
                viewport.SendEvent(nudge);
            }
            await Frames(44);
            FootState("prepared");
            int painted=view.CheckedStripeCount();
            Check(painted>=256 && painted<=2048,"missing medium-sized zebra sheet");
            Report($"STRIPES painted={painted} early stops=0 checked sheet and range fallbacks");
            Check(ignored>prior && Mathf.Abs(view.Frame.PixelsPerMetre-2.35f)<.01f,
                "fixed district camera accepted a wheel event");
            Check(!view.ValidationFootpaths && view.ResidentCount==0 && !AstarPath.active.data.graphs.Any(g=>
                g?.name=="ORBIS · residential footpaths"),"activated pedestrians while still on the district map");
            var origin=view.Frame.Centre;
            var focus=site.Offset(new Vector2(-1.65f,1.15f)*CityViewTerrain.TownMetresPerCityMetre);
            await CentreOn(focus,ppt*3.05f);
            Check(view.ValidationSurvey==ready && view.ValidationTransit==null && Graphs()==0 && view.Riders.Count==0 &&
                !view.ValidationFootpaths && view.ResidentCount==0 && view.RouteSearches==0 &&
                !AstarPath.active.data.graphs.Any(g=>g?.name=="ORBIS · residential footpaths"),
                "approach installed a service");
            int tests=view.PavementTests;
            nav.BeginTownView(focus,ppt*3.5f,app.CalendarDay);
            await Wait(()=>view.Frame.PixelsPerMetre>=3.2f,"activation threshold",8);
            Check(view.ValidationFootpaths && view.ValidationTransit==null && Graphs()==0 && view.RouteSearches==2 &&
                AstarPath.active.data.graphs.Count(g=>g?.name=="ORBIS · residential footpaths")==1,
                "missed footpath-only frame or the initial pair of requests");
            int hot=view.PavementTests-tests;
            var sidewalks=view.CompareSidewalks();
            Report($"PAVEMENTS nodes={sidewalks.n} cold={sidewalks.cold} at-wheel={hot} slots={view.SlotsOnApproach} equal={sidewalks.equal} prepared={view.PreparedSlices}");
            Report($"POINTS site={site.Key} initialSlots={view.SlotsOnApproach} nodes={sidewalks.n} sameArray={view.KeptFootpathArray} "+
                $"selectMs={view.FootpathSelectMs:F3} installMs={view.FootpathInstallMs:F3} reservedConnections={view.ReservedConnections} "+
                $"pairBuffers={view.PreparedPairBuffers} candidates={view.TripCandidates} firstQueries={view.RouteSearches}");
            Report($"WORKSPACE worker={view.WorkerWalkBuffers} reused={view.ReusedWalkBuffers} tripTables={view.PreparedTripTables}/3 detached={view.PreparedReferences}");
            Check(view.PreparedReferences==0 || view.PreparedReferences==sidewalks.n && sidewalks.n<=16384,
                "a partial shell array was registered against the live pavement");
            Check(view.ReservedConnections>0 && view.TripCandidates>0,"no pavement links or destinations on approach");
            if(sidewalks.n>8192)Check(view.PreparedPairBuffers>0 && view.PreparedPairBuffers<=16384,
                "missing or unbounded dense kerb buffer preparation");
            var work=view.CompareWorkQueries();
            Report($"BAYS queries={work.queries} exact=True inspected={work.inspected}/{work.full}");
            Check(work.queries>=300 && work.inspected>0 && work.inspected*3<work.full,
                "delivery anchors still scanned most of the residential graph");
            Check(view.PreparedSlices*2>sidewalks.cold,"dense pavement welds were not ready at activation");
            Check(sidewalks.equal && sidewalks.n>500,"pedestrian geometry, costs or widths changed at activation");
            Check(hot*2<sidewalks.cold,"wheel frame rechecked most of the unchanged pavement");
            Check(view.KeptFootpathArray && view.SlotsOnApproach>=sidewalks.n,
                "pre-surveyed district resized the point graph while zooming in");
            if(sidewalks.n<=8192)
                Check(view.SlotsOnApproach<=8192,"ordinary pavement exceeded the original 8192-slot bound");
            else
                Check(view.SlotsOnApproach==sidewalks.n,"dense graph must reserve exactly its live weld count");
            await Frames(1);
            var service=view.ValidationTransit;
            int start=Time.frameCount;
            Check(service!=null && !ready.Complete && view.ValidationSurvey==null && service.ValidationPending &&
                service.Queries==0 && Graphs()==0 && view.Riders.Count==0,"premature installation or missed survey");
            using(var cold=view.CompareTransit(view.Frame.Centre))
            using(var old=view.CompareTransit(origin))
            {
                Check(service.SameDirections(cold) && !service.SameDirections(old),"stale centre or lane order");
                var boarding=service.CompareBoarding(cold);
                Report($"BOARDING checks={boarding.checks} hits={boarding.hits} exact=True");
                Check(boarding.checks>=500 && boarding.hits>0 && boarding.hits<boarding.checks,"missing kerb controls");
            }
            await Frames(1);
            int install=Time.frameCount-start;
            Check(service.ValidationInstalled && Graphs()==1 && service.Queries==0 && view.Riders.Count==0,
                "first graph registration");
            await Frames(1);
            int request=Time.frameCount-start;
            Check(service.Queries==1 && view.Riders.Count==0,"first route request");
            await Frames(1);
            int first=Time.frameCount-start;
            if(service.Lines.Count!=1)Report($"REJECT frame=+{first} {view.ReportBuses()}");
            Check(service.Lines.Count==1,"the paused timetable did not open exactly one service");
            float length=service.Lines[0].Length;
            int slots=Math.Clamp((int)(length/47),3,6);
            Report($"START shift={(view.Frame.Centre-origin).magnitude:F2}m graph=+{install} query=+{request} first=+{first} circuit={length:F2}m booked={slots} {view.ReportBuses()}");
            Check(install==1 && request==2 && first==3 && view.ValidationTransit==service &&
                view.Riders.Count==slots && view.BusCount==1 && view.Riders.Any(c=>c.Bus && c.Passenger!=null) &&
                view.Riders.Count(c=>!c.Bus && c.Paint>=1 && c.Paint<=5)==slots-1 &&
                view.Riders.Count(c=>c.Patrol)==1 && view.Riders.All(c=>c.Line==service.Lines[0]),
                "first bus, patrol or private cars changed");
            var stops=view.ComparePlatformAppend();
            Report($"PLATFORMS append={stops.appended} replay={stops.replayed} full={stops.total} exact=True");
            Check(stops.appended>0 && stops.total==2*stops.appended && stops.replayed==0,
                "adding a line resurveyed an unchanged platform");
            await CentreOn(focus,ppt*3.05f);
            Check(view.ValidationTransit==service && view.Riders.All(c=>c.Odometer==0),"hysteresis or pause");
            await CentreOn(focus,ppt*2.35f);
            await Wait(()=>view.ValidationSurvey?.Complete==true,"second approach",8);
            Check(view.ValidationTransit==null && Graphs()==0 && view.Riders.Count==0,"service survived withdrawal");
            await CentreOn(focus,ppt*1.8f);
            Check(view.ValidationSurvey==null && view.ValidationTransit==null && Graphs()==0,"stale approach");
            Report("WITHDRAW paused=True cars=0 graphs=0 survey=none");
            CityStreetPaths.CheckDetachedEdges();
            Report("EDGES 4096 unregistered, partial, reverse duplicate, failed job and withdrawal PASS");
        }
    }
}
#endif
