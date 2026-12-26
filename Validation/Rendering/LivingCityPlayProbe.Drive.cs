// The player and Editor must measure the same actual camera path.
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        partial void ProfilePlantRebuild(bool grass,bool begin)=>
            LivingCitySurface.StreetMeter.Active?.Plant(this,grass,begin);

        internal (int trunks,float heightError,int tufts,float min,float max) StreetScaleSample(float radiansPerMetre)
        {
            int trunks=0,tufts=0;
            float heightError=0,lo=float.MaxValue,hi=0;
            foreach(var item in drawn)
            {
                if(item.Fill)continue;
                trunks++;
                float metres=item.Matrix.GetColumn(1).magnitude;
                heightError=Mathf.Max(heightError,Mathf.Abs(metres-item.Tree.HeightInTiles*60));
            }
            if(grassWeight>0)
                foreach(var group in grassGroups)
                {
                    if(group==null)continue;
                    foreach(var batch in group.Batches)
                        for(int i=0;i<batch.Count;i++)
                        {
                            float metres=batch.Matrices[i].GetColumn(1).magnitude/radiansPerMetre;
                            lo=Mathf.Min(lo,metres);
                            hi=Mathf.Max(hi,metres);
                            tufts++;
                        }
                }
            return(trunks,heightError,tufts,tufts>0?lo:0,hi);
        }

        internal int MeterTrees()
        {
            if(!IsDrawingModels)return 0;
            int count=drawn.Count;
            if(street!=null)foreach(var group in courtyardTrees.Values)count+=group.Count;
            return count;
        }
    }

    public sealed partial class FlatWildlifePresenter
    {
        partial void ProfileWildlife(bool begin)=>LivingCitySurface.StreetMeter.Active?.Wildlife(navigation,begin);
    }

    internal sealed partial class TownRoadNetwork
    {
        partial void ProfilePublication(string stage,Link link)=>
            LivingCitySurface.StreetMeter.Active?.Publication(StreetView,stage,link);
    }

    public sealed partial class TownCivilizationDemo
    {
        partial void ProfileTownPhase(string stage)=>
            LivingCitySurface.StreetMeter.Active?.TownPhase(nav,streetView,stage);
    }

    internal sealed partial class LivingCitySurface
    {
        internal (int trunks,float heightError,int tufts,float min,float max) InspectPlantedScale(float radiansPerMetre)
            => trees.StreetScaleSample(radiansPerMetre);

        // Capture the city's one real update between consecutive frame
        // boundaries. Never advance agents a second time for the benchmark.
        internal struct StreetTiming
        {
            internal long total,adjacent,plants,walk,ride,bytes,tree,grass,wild;
            internal long paving,scene,buildings,walls;
            internal long wallSpans,wallJoins,canal,portals,wallScene,heritage,wallReserve;
            internal int bendsBuilt,banksBuilt,bendsPrepared,banksPrepared,wallPending;
            internal long townStart,townEnd,preparation,sheets,focus,present,labels,joins,roads,parties,armies,hud;
            // Absolute offsets within one game frame. A camera can be skipped
            // or render twice in the Editor, so record the number of passes.
            internal long tickStart,tickEnd,cull,rendered,afterRender;
            internal long corridor,farm,approach,fit,river,build,collector,publish,freight,slowLink;
            internal long townSetup,surveys,background,habitat,visibility,focusTown,evolution,households,gathering,views;
            internal long battleHud,endPins,controls,cityInfo,trunks,seamFit,frontage;
            internal int revised,linkA,linkB;
            internal long stageOutfits,entrance,makePaving,bridgeCasters,uploadPaving,reserveWalk,beginPeople,streetLife,surveyWalk,walkStep,fieldHands,transitStep;
            internal double walkSelect,walkInstall;
            internal int walkGraphs,walkRows,walkSlices,walkPairs,walkNodes,firstSearches,collections;
            internal int cameraPasses;
            internal int count,shadows,instances,terrain,promotions,releases,pending;
            static double Ms(long ticks)=>ticks*(1000.0/Clock.Frequency);
            internal double TickMs=>Ms(total);
            internal double TreeMs=>Ms(tree);
            internal double GrassMs=>Ms(grass);
            internal double WildlifeMs=>Ms(wild);
            internal double StreetStartMs=>Ms(tickStart);
            internal double StreetEndMs=>Ms(tickEnd);
            internal double CullMs=>Ms(cull);
            internal double RenderedMs=>Ms(rendered);
            internal double AfterRenderMs=>Ms(afterRender);
            internal const string Columns="streetTicks,tickMs,adjacentMs,plantsMs,walkMs,rideMs,streetBytes,"+
                "TreeRebuildMs,GrassRebuildMs,CityTickMs,WildlifeMs,ShadowDraws,TreeInstances,TerrainTris,PromotedMeshes,ReleasedMeshes,PendingMeshes,"+
                "StreetStartOffsetMs,StreetEndOffsetMs,PreCullOffsetMs,PostRenderOffsetMs,PostRenderToSampleMs,CameraPasses,"+
                "PavingMs,SceneJobsMs,BuildingsMs,WallsMs,TownStartOffsetMs,TownEndOffsetMs,TownPrepMs,SheetsMs,FocusMs,"+
                "PresentMs,LabelsMs,DistrictJoinsMs,RoadsMs,PartiesMs,ArmiesMs,TownHudMs,"+
                "RevisedLinks,CorridorMs,FarmMouthMs,ApproachMs,FitParcelsMs,FitRiverMs,BuildRoadMs,CollectorMs,PublishMs,FreightMs,SlowLinkMs,SlowLinkA,SlowLinkB,"+
                "TownSetupMs,SurveysMs,BackgroundMs,HabitatMs,VisibilityMs,FocusTownMs,EvolutionMs,HouseholdsMs,GatheringMs,TownViewsMs," +
                "BattleHudMs,EndPinsMs,StreetControlsMs,CityInfoMs,MeetTrunksMs,SeamFitMs,FrontageMs,"+
                "StageOutfitsMs,EntranceMs,MakePavingMs,BridgeCastersMs,UploadPavingMs,ReserveWalkMs,BeginPeopleMs,StreetLifeMs,SurveyWalkMs,WalkStepMs,FieldHandsMs,TransitStepMs,"+
                "WalkSelectMs,WalkInstallMs,WalkGraphs,SurveyedRows,PreparedSlices,PreparedPairs,WalkNodes,FirstSearches,FrameCollections,"+
                "WallSpansMs,WallJoinsMs,CanalMs,PortalsMs,WallSceneMs,HeritageMs,WallReserveMs,BendsBuilt,BanksBuilt,BendsPrepared,BanksPrepared,WallPending";
            internal string Csv=>FormattableString.Invariant(
                $"{count},{TickMs:F3},{Ms(adjacent):F3},{Ms(plants):F3},{Ms(walk):F3},{Ms(ride):F3},{bytes},{TreeMs:F4},{GrassMs:F4},{TickMs:F4},{WildlifeMs:F4},{shadows},{instances},{terrain},{promotions},{releases},{pending},{StreetStartMs:F4},{StreetEndMs:F4},{CullMs:F4},{RenderedMs:F4},{AfterRenderMs:F4},{cameraPasses},{Ms(paving):F4},{Ms(scene):F4},{Ms(buildings):F4},{Ms(walls):F4},{Ms(townStart):F4},{Ms(townEnd):F4},{Ms(preparation):F4},{Ms(sheets):F4},{Ms(focus):F4},{Ms(present):F4},{Ms(labels):F4},{Ms(joins):F4},{Ms(roads):F4},{Ms(parties):F4},{Ms(armies):F4},{Ms(hud):F4},{revised},{Ms(corridor):F4},{Ms(farm):F4},{Ms(approach):F4},{Ms(fit):F4},{Ms(river):F4},{Ms(build):F4},{Ms(collector):F4},{Ms(publish):F4},{Ms(freight):F4},{Ms(slowLink):F4},{linkA},{linkB},{Ms(townSetup):F4},{Ms(surveys):F4},{Ms(background):F4},{Ms(habitat):F4},{Ms(visibility):F4},{Ms(focusTown):F4},{Ms(evolution):F4},{Ms(households):F4},{Ms(gathering):F4},{Ms(views):F4},{Ms(battleHud):F4},{Ms(endPins):F4},{Ms(controls):F4},{Ms(cityInfo):F4},{Ms(trunks):F4},{Ms(seamFit):F4},{Ms(frontage):F4},{Ms(stageOutfits):F4},{Ms(entrance):F4},{Ms(makePaving):F4},{Ms(bridgeCasters):F4},{Ms(uploadPaving):F4},{Ms(reserveWalk):F4},{Ms(beginPeople):F4},{Ms(streetLife):F4},{Ms(surveyWalk):F4},{Ms(walkStep):F4},{Ms(fieldHands):F4},{Ms(transitStep):F4},{walkSelect:F4},{walkInstall:F4},{walkGraphs},{walkRows},{walkSlices},{walkPairs},{walkNodes},{firstSearches},{collections},{Ms(wallSpans):F4},{Ms(wallJoins):F4},{Ms(canal):F4},{Ms(portals):F4},{Ms(wallScene):F4},{Ms(heritage):F4},{Ms(wallReserve):F4},{bendsBuilt},{banksBuilt},{bendsPrepared},{banksPrepared},{wallPending}");
        }
        internal sealed class StreetMeter:IDisposable
        {
            internal static StreetMeter Active { get; private set; }
            LivingCitySurface street;
            readonly FlatScrollNavigator nav;
            readonly Camera camera;
            long townPhase;
            StreetTiming sample;
            long start,section,detail,allocated,plantBegin,wildBegin,origin;
            int collections;
            bool firstStep;
            internal StreetMeter(LivingCitySurface street,FlatScrollNavigator nav,Camera camera=null)
            {
                if(Active!=null)throw new InvalidOperationException("A street meter is already recording");
                this.street=street;
                this.nav=nav;
                this.camera=camera ?? street.camera;
                if(street!=null)street.Meter=this;
                Active=this;
                Camera.onPreCull+=Cull;
                Camera.onPostRender+=Rendered;
                BeginInterval();
            }
            public void Dispose()
            {
                Camera.onPreCull-=Cull;
                Camera.onPostRender-=Rendered;
                if(street!=null)street.Meter=null;
                Active=null;
            }

            // These timestamps are diagnostic only. Elapsed times still use
            // the original pair of consecutive real-time frame boundaries.
            internal void BeginInterval()
            {
                collections=GC.CollectionCount(0);
                origin=Clock.GetTimestamp();
            }
            string roadPhase;
            long roadAt,linkAt;
            int linkA,linkB;
            // The sub-stages below are nested in RoadsMs. Record the
            // largest single revision as well as the total per stage.
            internal void Publication(LivingCitySurface view,string phase,TownRoadNetwork.Link link)
            {
                if(view!=street)return;
                long now=Clock.GetTimestamp(),duration=now-roadAt;
                switch(roadPhase)
                {
                    case "corridor":sample.corridor+=duration;break;
                    case "farm":sample.farm+=duration;break;
                    case "approach":sample.approach+=duration;break;
                    case "trunks":sample.approach+=duration;sample.trunks+=duration;break;
                    case "seam-fit":sample.approach+=duration;sample.seamFit+=duration;break;
                    case "frontage":sample.approach+=duration;sample.frontage+=duration;break;
                    case "fit":sample.fit+=duration;break;
                    case "river":sample.river+=duration;break;
                    case "build":sample.build+=duration;break;
                    case "collector":sample.collector+=duration;break;
                    case "publish":sample.publish+=duration;break;
                    case "freight":sample.freight+=duration;break;
                }
                if(phase==null || phase=="corridor")
                {
                    if(linkAt!=0 && now-linkAt>sample.slowLink)
                    {
                        sample.slowLink=now-linkAt;
                        sample.linkA=linkA;
                        sample.linkB=linkB;
                    }
                    linkAt=0;
                    if(link!=null)
                    {
                        sample.revised++;
                        linkAt=now;
                        linkA=link.A.Key;
                        linkB=link.B.Key;
                    }
                }
                roadPhase=phase;
                roadAt=now;
            }

            internal void TownPhase(FlatScrollNavigator source,LivingCitySurface view,string phase)
            {
                if(source!=nav)return;
                long now=Clock.GetTimestamp();
                long delta=now-townPhase;
                townPhase=now;
                switch(phase)
                {
                    case "town":sample.townStart=now-origin;break;
                    case "surveys":sample.preparation+=delta;sample.townSetup+=delta;break;
                    case "background":sample.preparation+=delta;sample.surveys+=delta;break;
                    case "habitat":sample.preparation+=delta;sample.background+=delta;break;
                    case "visibility":sample.preparation+=delta;sample.habitat+=delta;break;
                    case "focus-town":sample.preparation+=delta;sample.visibility+=delta;break;
                    case "evolution":sample.preparation+=delta;sample.focusTown+=delta;break;
                    case "households":sample.preparation+=delta;sample.evolution+=delta;break;
                    case "gathering":sample.preparation+=delta;sample.households+=delta;break;
                    case "views":sample.preparation+=delta;sample.gathering+=delta;break;
                    case "sheets":sample.preparation+=delta;sample.views+=delta;break;
                    case "focus":sample.sheets+=delta;break;
                    case "street":
                        sample.focus+=delta;
                        if(street==null && view!=null){street=view;street.Meter=this;}
                        break;
                    case "labels":sample.present+=delta;break;
                    case "joins":sample.labels+=delta;break;
                    case "roads":sample.joins+=delta;break;
                    case "parties":sample.roads+=delta;break;
                    case "armies":sample.parties+=delta;break;
                    case "hud":sample.armies+=delta;break;
                    case "end-pins":sample.hud+=delta;sample.battleHud+=delta;break;
                    case "controls":sample.hud+=delta;sample.endPins+=delta;break;
                    case "info":sample.hud+=delta;sample.controls+=delta;break;
                    case "done":sample.hud+=delta;sample.cityInfo+=delta;sample.townEnd=now-origin;break;
                }
            }
            void Cull(Camera source)
            {
                if(source!=camera)return;
                if(sample.cameraPasses++==0)sample.cull=Clock.GetTimestamp()-origin;
            }
            void Rendered(Camera source)
            {
                if(source==camera)sample.rendered=Clock.GetTimestamp()-origin;
            }

            internal void Plant(FlatTreePresenter source,bool grass,bool begin)
            {
                if(street!=null && street.trees!=source)return;
                if(begin)plantBegin=Clock.GetTimestamp();
                else if(grass)sample.grass+=Clock.GetTimestamp()-plantBegin;
                else sample.tree+=Clock.GetTimestamp()-plantBegin;
            }

            internal void Wildlife(FlatScrollNavigator source,bool begin)
            {
                if(nav!=source)return;
                if(begin)wildBegin=Clock.GetTimestamp();
                else sample.wild+=Clock.GetTimestamp()-wildBegin;
            }

            internal StreetTiming Take()
            {
                var result=sample;
                long now=Clock.GetTimestamp();
                if(result.rendered>0)result.afterRender=now-origin-result.rendered;
                origin=now;
                int current=GC.CollectionCount(0);
                result.collections=current-collections;
                collections=current;
                result.shadows=street?.ShadowDraws??0;
                result.instances=street?.trees?.MeterTrees()??0;
                result.terrain=nav.TerrainTris;
                result.releases=street?.releasedThisFrame??0;
                result.pending=street?.pendingDestroy.Count??0;
                result.wallPending=street?.pendingWallModels??0;
                sample=default;
                firstStep=false;
                return result;
            }
            internal void Activation(CityStreetPaths graph,int surveyedRows)
            {
                firstStep=true;
                sample.walkGraphs++;
                sample.walkRows+=surveyedRows;
                sample.walkNodes+=graph.Nodes;
#if UNITY_EDITOR
                sample.walkSelect+=graph.SelectMilliseconds;
                sample.walkInstall+=graph.InstallMilliseconds;
                sample.walkPairs+=graph.PreparedPairBuffers;
                sample.walkSlices+=graph.PreparedSlices;
#endif
            }
            internal void Mark(string stage)
            {
                long t=Clock.GetTimestamp();
                switch(stage)
                {
                    case "start":
                        if(sample.count==0)sample.tickStart=t-origin;
                        start=t;allocated=GC.GetAllocatedBytesForCurrentThread();break;
                    // Detail pairs are disjoint and nested inside a major
                    // phase. Do not move its section start when timing them.
                    case "detail":detail=t;break;
                    case "stage-outfits":sample.stageOutfits+=t-detail;break;
                    case "entrance":sample.entrance+=t-detail;break;
                    case "make-paving":sample.makePaving+=t-detail;break;
                    case "bridge-casters":sample.bridgeCasters+=t-detail;break;
                    case "upload-paving":sample.uploadPaving+=t-detail;break;
                    case "reserve-walk":sample.reserveWalk+=t-detail;break;
                    case "begin-people":sample.beginPeople+=t-detail;break;
                    case "street-life":sample.streetLife+=t-detail;break;
                    case "wall-spans":sample.wallSpans+=t-detail;break;
                    case "wall-joins":sample.wallJoins+=t-detail;break;
                    case "canal":sample.canal+=t-detail;break;
                    case "portals":sample.portals+=t-detail;break;
                    case "wall-scene":sample.wallScene+=t-detail;break;
                    case "heritage":sample.heritage+=t-detail;break;
                    // The spare upload comes after drawing. It is part of
                    // CityTickMs and never part of the visible WallsMs.
                    case "wall-reserve":sample.wallReserve+=t-detail;break;
                    case "bend-built":sample.bendsBuilt++;break;
                    case "bank-built":sample.banksBuilt++;break;
                    case "bend-prepared":sample.bendsPrepared++;break;
                    case "bank-prepared":sample.banksPrepared++;break;
                    case "survey-walk":sample.surveyWalk+=t-detail;break;
                    case "walk-step":
                        sample.walkStep+=t-detail;
                        if(firstStep)sample.firstSearches+=street.routes.Searches;
                        firstStep=false;
                        break;
                    case "field-hands":sample.fieldHands+=t-detail;break;
                    case "transit-step":sample.transitStep+=t-detail;break;
                    case "paving": section=t;break;
                    case "scene": sample.paving+=t-section;section=t;break;
                    case "buildings": sample.scene+=t-section;section=t;break;
                    case "walls": sample.buildings+=t-section;section=t;break;
                    case "adjacent": sample.walls+=t-section;section=t;break;
                    case "plants": sample.adjacent+=t-section;section=t;break;
                    case "walk": sample.plants+=t-section;section=t;break;
                    case "transit": sample.walk+=t-section;section=t;break;
                    case "finish": sample.ride+=t-section;break;
                    case "end":
                        sample.tickEnd=t-origin;
                        sample.total+=t-start;
                        sample.bytes+=GC.GetAllocatedBytesForCurrentThread()-allocated;
                        if(street.detailFrame==Time.frameCount)sample.promotions++;
                        sample.count++;
                        break;
                }
            }
        }
        internal StreetMeter Meter {get;private set;}
        partial void ProfileStreetPhase(string stage)=>Meter?.Mark(stage);
        partial void ProfileActivation(CityStreetPaths graph,int surveyedRows)=>Meter?.Activation(graph,surveyedRows);

        internal (int visible,int ready,int fine) InspectCurtainDetail()
        {
            int count=0,ready=0,detail=0;
            foreach(var row in wallJoins)
            {
                if(Fallen(row.Key))continue;
                foreach(var batch in row.Value)
                {
                    if(!frame.Visible(batch.Centre,batch.Radius) || (batch.Ready&1)==0)continue;
                    count++;
                    if((batch.Ready&2)==0)continue;
                    ready++;
                    if(batch.Models[1])detail+=batch.Models[1].vertexCount;
                }
            }
            return(count,ready,detail);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // An independent geographic ruler and the actual street clip matrix.
        // Invoke outside timed windows. Never insert a resident or a test tree.
        static async Task CentreOn(Orbis.Planet.PlanetLocation centre, float ppt)
        {
            // Ignore an in-flight startup focus or wheel event when measuring another zoom level.
            for(int n=0;n<8;n++)
            {
                nav.BeginTownView(centre,ppt,app.CalendarDay);
                await Frames(12);
                if(Mathf.Abs(nav.PixelsPerTile-ppt)<.25f)return;
            }
            Check(false,$"Camera zoom {nav.PixelsPerTile} did not settle at {ppt}");
        }

        static void CheckStreetRuler(TownSite target,string label,float expected)
        {
            var city=demo.Streets;
            Check(demo.InStreets && city.Site.Key==target.Key,label+" wrong ruler site");
            var frame=city.Frame;
            var radians=target.Scale*CityViewTerrain.TownMetresPerCityMetre;
            double tileAngle=2*Math.PI/app.World.Width;
            double span=tileAngle/radians;
            float metres=expected<=5?100:10;
            // At district zoom the camera still rolls toward the street
            // bearing. Its screen-right vector then has a vertical component.
            // The ruler lies on both the ground and the image plane, so it has
            // neither a height offset nor any perspective foreshortening.
            var axis=Vector3.Cross(Vector3.up,frame.Forward);
            var right=(axis.sqrMagnitude>1e-10f ? axis.normalized : frame.Right)*metres;
            var offset=new Vector2(right.x,right.z)*CityViewTerrain.TownMetresPerCityMetre;
            var end=target.Offset(offset);
            var delta=target.LocalMetres(end)/CityViewTerrain.TownMetresPerCityMetre;
            double sx=Math.Sin(.5*(end.Longitude-target.Location.Longitude));
            double sy=Math.Sin(.5*(end.Latitude-target.Location.Latitude));
            double gap=2*Math.Asin(Math.Sqrt(sy*sy+Math.Cos(end.Latitude)*Math.Cos(target.Location.Latitude)*sx*sx));
            float length=(float)(gap/tileAngle*nav.PixelsPerTile);
            Vector2 Project(Vector3 at)
            {
                var q=frame.Clip*new Vector4(at.x,at.y,at.z,1);
                return Vector2.Scale(new Vector2(q.x,q.y),frame.Viewport.size)*(.5f/q.w);
            }
            var origin=Project(frame.Centre);
            float pixels=(Project(frame.Centre+new Vector3(delta.x,0,delta.y))-origin).magnitude;
            float adult=(Project(frame.Centre+Vector3.up*1.68f)-origin).magnitude;
            int adults=0;
            float tallest=0;
            foreach(var resident in city.Residents)
                if(resident.Drawn && resident.Age>=18 && frame.Viewport.Contains(frame.Screen(resident.Feet)))
                {
                    adults++;
                    tallest=Mathf.Max(tallest,(Project(resident.Head)-Project(resident.Feet)).magnitude);
                }
            var test=city.InspectPlantedScale(radians);
            Report($"RULER {label} site={target.Key} tileMetres={span:F6} ppt={nav.PixelsPerTile:F3} ppm={frame.PixelsPerMetre:F4} "+
                $"rulerM={metres} geoPx={length:F4} clipPx={pixels:F4} ref1.68mPx={adult:F3} visibleAdults={adults} tallestHeadPx={tallest:F3} "+
                $"trunks={test.trunks} heightErrorM={test.heightError:F6} grass={test.tufts} grassScale={test.min:F4}..{test.max:F4}");
            Check(Math.Abs(span-nav.CityMetresPerTile)<span*.00001 && Mathf.Abs(expected-frame.PixelsPerMetre)<.01f &&
                Mathf.Abs(length-pixels)<.05f && Mathf.Abs(length-metres*expected)<.05f,
                label+" town, geographic and camera rulers disagree");
            Check(test.heightError<.001f && (test.tufts==0 || test.min>=.8599f && test.max<=1.0901f),
                label+" planted geometry is not at street scale");
            if(expected>=68.9f)Check(Mathf.Abs(adult-expected*1.68f*Mathf.Sqrt(.5f))<.05f,
                label+" close-up adult reference projected at the wrong height");
        }

        // Timing samples use actual Update/pre-cull, including zero on cache
        // hits. Tree and grass work can be nested in CityTickMs. Never sum them.
        sealed class StreetRound
        {
            readonly List<double> frames=new();
            readonly List<LivingCitySurface.StreetTiming> samples=new();
            internal double MaxCold,MaxReentry;
            internal void Add(double[] elapsed,LivingCitySurface.StreetTiming[] values)
            {
                frames.AddRange(elapsed);
                samples.AddRange(values);
            }
            internal void Summary(string label)
            {
                if(frames.Count==0)return;
                frames.Sort();
                int n=frames.Count;
                double fps=1000/frames.Average(),p95=frames[n*95/100],p99=frames[n*99/100];
                int slow=frames.Count(x=>x>16.67);
                Report($"ROUND {label} Frames={n} AvgFPS={fps:F2} P95Ms={p95:F3} P99Ms={p99:F3} MaxFrameMs={frames[n-1]:F3} "+
                    $"FramesOver16.67={slow} ColdEntryS={MaxCold:F3} ReentryS={MaxReentry:F3}");
                Report($"MEAN {label} TreeRebuildMs={samples.Average(x=>x.TreeMs):F4} GrassRebuildMs={samples.Average(x=>x.GrassMs):F4} "+
                    $"CityTickMs={samples.Average(x=>x.TickMs):F4} WildlifeMs={samples.Average(x=>x.WildlifeMs):F4} "+
                    $"ShadowDraws={samples.Average(x=>x.shadows):F2} TreeInstances={samples.Average(x=>x.instances):F1} "+
                    $"TerrainTris={samples.Average(x=>x.terrain):F0} PeakReleases={samples.Max(x=>x.releases)} PeakPromotions={samples.Max(x=>x.promotions)}");
                Check(samples.All(x=>x.releases<=6 && x.promotions<=1),"street frame exceeded a release or promotion budget");
            }
        }

        // Save the unfiltered intervals as well as their percentiles. Never
        // read a screenshot, write a report or advance the simulation twice
        // inside the timed window. A cold city may not have a street yet.
        static double Transition(int key,string phase,double[] ms,LivingCitySurface.StreetTiming[] ticks)
        {
            var ordered=ms.OrderBy(x=>x).ToArray();
            int n=ordered.Length;
            int peak=Array.IndexOf(ms,ordered[n-1]);
            var worst=ticks[peak];
            double seconds=ms.Sum()/1000;
            var csv=new System.Text.StringBuilder("frame,ms,"+LivingCitySurface.StreetTiming.Columns+"\n");
            for(int i=0;i<n;i++)csv.AppendLine(FormattableString.Invariant($"{i},{ms[i]:F4},{ticks[i].Csv}"));
            File.WriteAllText(Path.Combine(Folder,$"transition-{key}-{phase}.csv"),csv.ToString());
            Report($"TRANSITION site={key} {phase} frames={n} seconds={seconds:F4} "+
                $"P95Ms={ordered[n*95/100]:F3} P99Ms={ordered[n*99/100]:F3} MaxFrameMs={ms[peak]:F3} frame={peak} "+
                $"CityTickMs={worst.TickMs:F3} TreeRebuildMs={worst.TreeMs:F3} GrassRebuildMs={worst.GrassMs:F3} "+
                $"WildlifeMs={worst.WildlifeMs:F3} ReleasedMeshes={worst.releases} PendingMeshes={worst.pending} "+
                $"StreetOffsetMs={worst.StreetStartMs:F3}..{worst.StreetEndMs:F3} CameraOffsetMs={worst.CullMs:F3}..{worst.RenderedMs:F3} "+
                $"PostRenderToSampleMs={worst.AfterRenderMs:F3} CameraPasses={worst.cameraPasses} "+
                $"SheetsMs={worst.sheets*1000d/Clock.Frequency:F3} PresentMs={worst.present*1000d/Clock.Frequency:F3} "+
                $"JoinsMs={worst.joins*1000d/Clock.Frequency:F3} RoadsMs={worst.roads*1000d/Clock.Frequency:F3} "+
                $"TownHudMs={worst.hud*1000d/Clock.Frequency:F3}");
            return seconds;
        }

        static async Task<double> MeasureStep(TownSite target,float ppt,float ppm,string phase)
        {
            await Frames(2);
            bool entry=ppm>1;
            var durations=new List<double>(512);
            var ticks=new List<LivingCitySurface.StreetTiming>(512);
            using var profile=Mode=="TraceDrive" ? new FrameCounters(phase=="cold-entry"?1536:128,target.Key,phase) : null;
            using(var meter=new LivingCitySurface.StreetMeter(demo.Streets,nav,cam))
            {
                meter.BeginInterval();
                double previous=Time.realtimeSinceStartupAsDouble,end=previous+60;
                nav.BeginTownView(target.Location,ppt*ppm,app.CalendarDay);
                for(;;)
                {
                    await Awaitable.NextFrameAsync();
                    double now=Time.realtimeSinceStartupAsDouble;
                    durations.Add((now-previous)*1000);
                    previous=now;
                    var sample=meter.Take();
                    ticks.Add(sample);
                    profile?.Record(ticks.Count-1);
                    Check(now<end,phase);
                    if(entry)
                    {
                        if(demo.InStreets && demo.Streets.Site.Key==target.Key && demo.Streets.Paved &&
                           demo.Streets.Plan.Era==Math.Max(CityMapLayer.PreviewEra,CityViewBuilder.EraOf(target)))break;
                    }
                    else if(durations.Count>=8 && !demo.InStreets && demo.Streets.Plan==null && sample.pending==0)break;
                }
            }
            var raw=durations.ToArray();
            profile?.Save(raw);
            return Transition(target.Key,phase,raw,ticks.ToArray());
        }

        static async Task<double> MeasureReentry(TownSite target,float ppt)
        {
            // A wheel usually ended on the map. Its street exit was captured
            // in the gesture. Keep the original map reset as a separate event.
            bool exiting=demo.InStreets || demo.Streets.Plan!=null;
            await MeasureStep(target,ppt,.92f,exiting?"cold-exit":"map-reset");
#if UNITY_EDITOR
            int restored=demo.Streets.RestoredSheets;
            var retained=demo.Streets.RetainedSurvey;
            int reusedWalks=demo.Streets.ReusedWalkBuffers;
#endif
            double seconds=await MeasureStep(target,ppt,2.35f,"warm-entry");
#if UNITY_EDITOR
            bool reused=demo.Streets.RestoredSheets>restored;
            if(reused)Check(retained.walks!=null && demo.Streets.SurveyObjects.Equals(retained),
                "changed streets, crossings, yards or signals on a paving cache hit");
            Report($"PAVING-REENTRY site={target.Key} restored={reused} "+
                $"lookup={demo.Streets.SheetLookup} bytes={demo.Streets.SheetBytes} vertices={demo.Streets.PavingTicket.vertexCount} "+
                $"walkBuffers={demo.Streets.ReusedWalkBuffers-reusedWalks}");
#endif
            Report($"REENTRY site={target.Key} ready={seconds:F3}s");
            await Frames(48);
            await MeasureStep(target,ppt,.92f,"warm-exit");
            return seconds;
        }

        // Feed actual camera gestures in an unpaused city at local midday.
        // Buffer the trace: avoid allocations, screenshots and file I/O during motion.
        static async Task DriveStreet(TownSite target,float ppt,StreetRound round)
        {
            var street=demo.Streets;
            var cursor=cam.pixelRect.center+new Vector2(-12,6);
            const int leg=152, pan=196, n=leg*2+pan;
            bool oldAtlas=Orbis.Planet.MarkleyProjection.Directions;
            bool atlasVisited=nav.IsAtlas;
            var frames=new double[n];
            var scales=new float[n];
            var heads=new int[n];
            var houses=new int[n];
            var ids=new int[n];
            var allocs=new long[n];
            var gen=new int[n];
            var batches=new int[n];
            var inputTime=new double[n];
            var streets=new LivingCitySurface.StreetTiming[n];
            using var meter=new LivingCitySurface.StreetMeter(street,nav);
            using var profile=Mode=="TraceDrive"?new FrameCounters(n,target.Key):null;
            float travel=0;
            var centre=target.LocalMetres(nav.ChartCentre);
            int collection=GC.CollectionCount(0);
            double hour=app.CalendarDay;
            long memory=GC.GetAllocatedBytesForCurrentThread();
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
            int previousRender=rendered,skipped=0;
#endif
            meter.BeginInterval();
            double stamp=Time.realtimeSinceStartupAsDouble;
            for(int j=0;j<n;j++)
            {
                if(j>=leg && j<leg+pan)
                {
                    float a=(j-leg)*Mathf.PI*2/pan;
                    nav.Drag(new Vector2(11f*Mathf.Cos(a),5.5f*Mathf.Sin(a*2)));
                }
                else
                {
                    int slot=j<leg?j:j-leg-pan;
                    if(slot<14*8 && slot%8==0)
                    {
                        float d=j<leg?-3:3;
                        demo.BeforeWheel(cursor,d);
                        nav.Wheel(d,cursor,app.CalendarDay);
                    }
                }
                inputTime[j]=(Time.realtimeSinceStartupAsDouble-stamp)*1000;
                await Awaitable.NextFrameAsync();
                double now=Time.realtimeSinceStartupAsDouble;
                frames[j]=(now-stamp)*1000; stamp=now;
                long bytes=GC.GetAllocatedBytesForCurrentThread();
                allocs[j]=bytes-memory; memory=bytes;
                var loc=target.LocalMetres(nav.ChartCentre);
                travel+=(centre-loc).magnitude;
                centre=loc;
                scales[j]=demo.InStreets ? street.Frame.PixelsPerMetre : nav.PixelsPerTile/ppt;
                atlasVisited|=nav.IsAtlas;
                heads[j]=street.WalkersDrawn;
                ids[j]=demo.InStreets ? street.Site.Key : -1;
                houses[j]=street.HousesDrawn;
                batches[j]=street.Batches;
                gen[j]=GC.CollectionCount(0)-collection;
                streets[j]=meter.Take();
                profile?.Record(j);
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
                if(rendered-previousRender!=1)skipped++;
                previousRender=rendered;
#endif
            }
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
            Report($"CAMERA drive-{target.Key} rendered-once={n-skipped}/{n}");
            Check(skipped==0,"a measured frame skipped or doubled the Game camera");
            Shot($"drive-{target.Key}-exit");
#endif
            profile?.Save(frames);
            round.Add(frames,streets);
            var csv=new System.Text.StringBuilder("frame,ms,inputMs,ppm,walkers,houses,batches,site,mainThreadBytes,collections,"+LivingCitySurface.StreetTiming.Columns+"\n");
            for(int i=0;i<n;i++)
                csv.AppendLine(FormattableString.Invariant($"{i},{frames[i]:F3},{inputTime[i]:F3},{scales[i]:F3},{heads[i]},{houses[i]},{batches[i]},{ids[i]},{allocs[i]},{gen[i]},{streets[i].Csv}"));
            File.WriteAllText(Path.Combine(Folder,$"drive-{target.Key}.csv"),csv.ToString());
            void Leg(string tag,int at,int count)
            {
                var dt=frames.Skip(at).Take(count).OrderBy(x=>x).ToArray();
                int worst=Array.IndexOf(frames,dt.Last(),at,count);
                Report($"DRIVE {target.Key} {target.Population} {tag} frames={count} ppm={scales[at]:F1}..{scales[at+count-1]:F1} fps={1000/dt.Average():F1} p50={dt[count/2]:F2} p95={dt[count*95/100]:F2} p99={dt[count*99/100]:F2} max={dt.Last():F2}@{worst} >16.67={dt.Count(x=>x>1000.0/60)} >33.33={dt.Count(x=>x>1000.0/30)} >47={dt.Count(x=>x>47)}");
            }
            Leg("wheel-in",0,leg); Leg("pan",leg,pan); Leg("wheel-out",leg+pan,leg);
            var retreat=streets.Skip(leg+pan).ToArray();
            Report($"WALL-RETREAT site={target.Key} bends={retreat.Sum(x=>x.bendsPrepared)}/{retreat.Sum(x=>x.bendsBuilt)} "+
                $"banks={retreat.Sum(x=>x.banksPrepared)}/{retreat.Sum(x=>x.banksBuilt)} "+
                $"queuedPeak={retreat.Max(x=>x.wallPending)} end={retreat.Last().wallPending} "+
                $"sparePeakMs={retreat.Max(x=>x.wallReserve)*1000.0/Clock.Frequency:F3}");
            Check(streets.All(x=>x.bendsPrepared+x.banksPrepared<=Math.Min(1,x.count) &&
                x.bendsPrepared<=x.bendsBuilt && x.banksPrepared<=x.banksBuilt &&
                (uint)x.wallPending<=LivingCitySurface.WallReserveLimit),
                "a spare wall upload exceeded the frame allowance");
            Check(ids[n-1]>=0 || streets[n-1].wallPending==0,
                "unseen ramparts or banks remained in the cache after leaving the street");
            int hidden=Array.FindIndex(ids,leg+pan,key=>key<0);
            if(hidden>0)
            {
                int end=hidden;
                while(end+1<n && (end<hidden+7 || streets[end].pending>0))end++;
                // Include the final visible frame and all retirement work.
                // Keep the full wheel-out result above, including the map.
                int at=hidden-1,count=end-hidden+2;
                Leg("street-exit",at,count);
                Transition(target.Key,"cold-exit",frames.Skip(at).Take(count).ToArray(),
                    streets.Skip(at).Take(count).ToArray());
            }
            bool newAtlas=Orbis.Planet.MarkleyProjection.Directions;
            Report($"PROJECTION before={oldAtlas} after={newAtlas} visited={atlasVisited}");
            Check(oldAtlas || atlasVisited || !newAtlas,"city wheel loaded the global atlas lookup");
            Report($"SIM travel={travel:F1}m days={app.CalendarDay-hour:F3} night={street.Town?.IsNight} visible={heads.Max()} collections={gen[n-1]} uniqueSites={string.Join(",",ids.Distinct())}");
            Check(scales.Max()>34 && scales.Last()<4 && travel>12 && heads.Max()>0 && app.CalendarDay>hour,"drive missed the active street");
        }

        static async Task Measure()
        {
            float angle=Mathf.PI*2/app.World.Width;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var busy=catalogue.Sites.Where(s=>!s.Village && s.Scale>0 && s.Key!=site.Key)
                .OrderByDescending(s=>s.Population).First();
            var original=site;
            var round=new StreetRound();
            int vsync=QualitySettings.vSyncCount, limit=Application.targetFrameRate;
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
#if UNITY_EDITOR
            bool measureMaps=CityMapLayer.MeasurePublications;
#endif
            Report("STREET tick source=live");
            Report($"BENCH {cam.pixelWidth}x{cam.pixelHeight} {SystemInfo.processorType} RAM={SystemInfo.systemMemorySize} MB, {(Application.isEditor?"Editor Play":"Windows player")}, original vSync={vsync} cap={limit}");
            try
            {
                foreach(var s in new[]{original,busy})
                {
                    site=s;
                    CityMapLayer.PreviewEra=s==original ? 5 : 2;
                    float ppt=angle/(s.Scale*CityViewTerrain.TownMetresPerCityMetre);
                    var cityRound=new StreetRound();
                    if(Mode=="Drive" || Mode=="TraceDrive")
                    {
                        app.SetFieldSaveTestPause(true);
                        double midday=.5-s.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                        app.World.Day+=midday-Math.Floor(midday);
#if UNITY_EDITOR
                        // Include the worker and the queued survey in the diagnostic
                        // run only. Restoring before the wheel avoids rail profiling
                        // in the moving trace and leaves formal Drive runs untouched.
                        if(Mode=="TraceDrive")CityMapLayer.MeasurePublications=true;
#endif
                        double cold=await MeasureStep(s,ppt,2.35f,"cold-entry");
                        if(Mode=="TraceDrive")Report(demo.Streets.CheckLotArrival());
#if UNITY_EDITOR
                        if(Mode=="TraceDrive")
                        {
                            CityMapLayer.MeasurePublications=measureMaps;
                            Report($"COLD-MAP {s.Key} {demo.CityMaps?.MapTiming(s.Key)}");
                        }
#endif
                        round.MaxCold=Math.Max(round.MaxCold,cold);
                        Report($"START {s.Key} {s.Name} E{demo.Streets.Plan.Era} day={app.CalendarDay:F3} ready={cold:F3}s");
                        app.SetFieldSaveTestPause(false);
                        await Frames(48);
                        CheckStreetRuler(s,"drive-start",2.35f);
                        var curved=demo.Streets.InspectCurtainDetail();
                        Report($"CURTAIN {s.Key} prepared={curved.ready}/{curved.visible} detail-vertices={curved.fine}");
                        await DriveStreet(s,ppt,round);
                        round.MaxReentry=Math.Max(round.MaxReentry,await MeasureReentry(s,ppt));
                        if(curved.visible>0)
                            Check(curved.ready>0 && curved.fine>0,"no detailed wall bends warmed before the wheel gesture");
                        continue;
                    }
                    if(Mode=="DayBench" || Mode=="LayerCost" || Mode=="Coverage" || Mode=="CoverageNight")
                    {
                        app.SetFieldSaveTestPause(true);
                        double local=(Mode=="CoverageNight"?0:.5)-s.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                        app.World.Day+=local-Math.Floor(local);
                        app.SetFieldSaveTestPause(false);
                    }
                    foreach(float ppm in new[]{2.35f,5f,13f,38f})
                    {
                        double first;
                        if(ppm<=3 && (Mode=="Bench" || Mode=="DayBench"))
                        {
                            first=await MeasureStep(s,ppt,ppm,"cold-entry");
                            await Frames(2);
                        }
                        else
                        {
                            double enter=Time.realtimeSinceStartupAsDouble;
                            nav.BeginTownView(s.Location,ppt*ppm,app.CalendarDay);
                            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==s.Key && demo.Streets.Paved &&
                                demo.Streets.Plan.Era==Math.Max(CityMapLayer.PreviewEra,CityViewBuilder.EraOf(s)) &&
                                (ppm<=3 || demo.Streets.ResidentCount>0),"benchmark ready "+s.Name,60);
                            await Frames(2);
                            first=Time.realtimeSinceStartupAsDouble-enter;
                        }
                        var city=demo.Streets;
                        await Frames(38);
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
                        if(Mode=="LayerCost" || Mode=="Coverage" || Mode=="CoverageNight")
                        {
                            if(Mode=="CoverageNight")
                            {
                                nav.Drag(new Vector2(-108,57));
                                await Frames(4);
                            }
                            if(Mode!="LayerCost")
                            {
                                Report($"COVERAGE SITE {city.Site?.Key} night={city.Town?.IsNight} ppm={nav.PixelsPerTile/ppt:F3} opacity={city.StreetOpacity:F4} early={city.EarlyPassActive} rect={cam.rect} rendering={cam.actualRenderingPath}");
                                await Wait(()=>city.EarlyPassActive && city.Site?.Key==s.Key,"opacity "+s.Key+" / "+ppm,3);
                            }
                            ProbeLayerCost(s.Key,ppm);
                            if(Mode!="LayerCost")
                            {
                                Check(city.HousesDrawn>0,"empty street layer");
                                Shot($"coverage-{s.Key}-{Mathf.RoundToInt(ppm*10)}");
                            }
                            continue;
                        }
#endif
                        Check(Mathf.Abs(city.Frame.PixelsPerMetre-ppm)<.05f,
                            $"benchmark requested {ppm:F2} px/m but rendered {city.Frame.PixelsPerMetre:F3}");
                        int n=96;
                        double[] frame=new double[n], cpu=new double[n];
                        long[] alloc=new long[n];
                        var ticks=new LivingCitySurface.StreetTiming[n];
                        var collections=new int[n];
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
                        int beginRender=rendered;
#endif
                        using(var meter=new LivingCitySurface.StreetMeter(city,nav))
                        {
                            int baseline=GC.CollectionCount(0);
                            meter.BeginInterval();
                            double t=Time.realtimeSinceStartupAsDouble;
                            for(int i=0;i<n;i++)
                            {
                                await Awaitable.NextFrameAsync();
                                double now=Time.realtimeSinceStartupAsDouble;
                                frame[i]=(now-t)*1000;t=now;
                                ticks[i]=meter.Take();
                                cpu[i]=ticks[i].TickMs;
                                alloc[i]=ticks[i].bytes;
                                collections[i]=GC.CollectionCount(0)-baseline;
                            }
                        }
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
                        Check(rendered-beginRender==n,"bench camera count differs from sample count");
#endif
                        var csv=new System.Text.StringBuilder("frame,ms,collections,"+LivingCitySurface.StreetTiming.Columns+"\n");
                        for(int i=0;i<n;i++)
                            csv.AppendLine(FormattableString.Invariant($"{i},{frame[i]:F3},{collections[i]},{ticks[i].Csv}"));
                        File.WriteAllText(Path.Combine(Folder,$"bench-{s.Key}-{Mathf.RoundToInt(ppm*10)}.csv"),csv.ToString());
                        Check(ticks.All(t=>t.count==1),"expected exactly one live street tick per benchmark frame");
                        if(ppm<3)cityRound.MaxCold=first;
                        cityRound.Add(frame,ticks);
                        round.Add(frame,ticks);
                        Array.Sort(cpu);Array.Sort(frame);Array.Sort(alloc);
                        Report($"PERF site={s.Key} {s.Name} pop={s.Population} era={city.Plan.Era} ppm={ppm:F2} ready={first:F2}s houses={city.HousesDrawn} residents={city.ResidentCount} visible={city.WalkersDrawn} A*={city.RoutedPaths} batches={city.Batches} " +
                            $"fps={1000/frame.Average():F1} frameMs p50={frame[n/2]:F2} p95={frame[n*95/100]:F2} worst={frame[n-1]:F2} p99={frame[n*99/100]:F2} >16.67={frame.Count(x=>x>16.67)} tickMs p50={cpu[n/2]:F3} p95={cpu[n*95/100]:F3} GC p50={alloc[n/2]} p95={alloc[n*95/100]}");
                        Check(city.ResidentCount<=240 && city.RoutedPaths<=22,"crowd budget");
                        if (ppm<3) Check(city.ResidentCount==0 && city.RoutedPaths==0,"unnecessary street simulation");
                        CheckStreetRuler(s,"bench",ppm);
                        Shot($"bench-{s.Key}-{Mathf.RoundToInt(ppm*10)}");
                    }
                    if(Mode=="Bench" || Mode=="DayBench")
                    {
                        cityRound.MaxReentry=await MeasureReentry(s,ppt);
                        cityRound.Summary(Mode+"-"+s.Key);
                        round.MaxCold=Math.Max(round.MaxCold,cityRound.MaxCold);
                        round.MaxReentry=Math.Max(round.MaxReentry,cityRound.MaxReentry);
                    }
                }
                round.Summary(Mode);
            }
            finally
            {
#if UNITY_EDITOR
                CityMapLayer.MeasurePublications=measureMaps;
#endif
                QualitySettings.vSyncCount=vsync;Application.targetFrameRate=limit;
                site=original;
            }
        }
    }
}
#endif
