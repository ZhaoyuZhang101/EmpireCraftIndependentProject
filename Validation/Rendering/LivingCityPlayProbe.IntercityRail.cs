#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        internal (int sampled,int skipped,int wrong) CheckWaterPanels() =>
            streetGround is ChannelSurvey survey ? survey.ComparePanels() : default;

        sealed partial class ChannelSurvey
        {
            // Compare the urban water cache to the original geographic
            // query at the centre and both edges of surveyed squares.
            internal (int sampled,int skipped,int wrong) ComparePanels()
            {
                int n=0,reused=0,wrong=0;
                foreach(int step in new[]{Pitch,Pitch*4,Pitch*16})
                for(int row=-Side/2;row<=Side/2;row+=2)
                for(int col=-Side/2;col<=Side/2;col+=2)
                for(int k=0;k<5;k++)
                {
                    double x=col*step+(k==4?.5:k%2==0?0:.999999)*step;
                    double y=row*step+(k==4?.5:k<2?0:.999999)*step;
                    Project(x,y,out float sx,out float sy);
                    bool sea=Tidal(x,y,sx,sy);
                    bool water=sea || !curves.CanExcludeBank(sx,sy,BankMargin) &&
                        curves.SampleMap(sx,sy).Distance<=BankMargin;
                    if(sea!=IsSea(x,y) || water!=IsWater(x,y))wrong++;
                    if((Panel(x,y)&(NoRiver|NoSea))!=0)reused++;
                    n++;
                }
                return (n,reused,wrong);
            }
        }
    }

    public sealed partial class TownMapRoad
    {
        internal int PrintedRailRows()=>stripMask.Count(mask=>mask!=0);
        internal bool ReusedRailDrape=>spinning;

        internal string MeasurePassengerApproach(TownSite site,CityRailTerminal stop,bool firstEnd,int exit)
        {
            int k=firstEnd?0:rows.Length-1;
            double width=rows[k].HalfTiles*tileAngle*projectedWidth/site.Scale;
            double spacing=0;
            for(int i=1;i<rows.Length;i++)
            {
                double at=firstEnd?rows[i-1].Distance:length-rows[i].Distance;
                if(at<512*site.Scale-1e-8)spacing=Math.Max(spacing,(rows[i].Distance-rows[i-1].Distance)/site.Scale);
            }
            CityPoint Local(PlanetLocation loc)
            {
                var v=site.LocalMetres(loc);
                return new CityPoint(v.x,v.y);
            }
            var start=Local(rows[k].Center);
            double miss=CityPoint.Distance(start,stop.Stop);
            double drift=0;
            if(!stop.Covered)
            {
                float t=(float)(18.62*site.Scale/length);
                drift=(Local(At(firstEnd?t:1-t))-stop.Stop-stop.Axis*(18.62*exit)).Length;
            }
            string text=$"half={width:F4}m station={miss:F5}m tangent={drift:F5}m max-sample={spacing:F4}m";
            if(!PassengerLandConnected || Math.Abs(width-CityStreetGraph.RailHalfWidth)>.002 ||
                spacing>8.001 || miss>.01 || drift>.025)
                throw new InvalidOperationException($"station #{site.Key} lost its served approach: {text}");
            return text;
        }

        // Check every draped half-strip against the full actor-orientation
        // path. Include unprinted rows so a bad early clip cannot pass by
        // simply removing the troublesome vertices from the comparison.
        internal (int used,int outside,int changed,float pixels) CompareRailDrape(FlatScrollNavigator nav,Camera camera)
        {
            int used=0,outside=0,changed=0,previous=0;
            float pixels=0;
            var inverse=root.transform.worldToLocalMatrix;
            var local=root.transform.localToWorldMatrix;
            float tile=(float)tileAngle;
            float reference=world.NaturalProvinces!=null && world.Preset==TerrainPreset.Earth
                ? 2*Mathf.PI/4096 : tile;
            float lift=Mathf.Clamp(reference*.0025f,1.5e-6f,.00013f);
            float maxHalf=tile*.85f;
            Vector3 last=default;
            for(int i=0;i<rows.Length;i++)
            {
                var row=rows[i];
                int k=i*3,mask=0;
                int ink=stripMask[i]|(i+1<rows.Length?stripMask[i+1]:0);
                Vector3 middle=default;
                if((groundMask[i]&Centre)!=0 && Reference(row.Center,k+1,ink!=0,out middle))
                {
                    mask=Centre;
                    if(projectedWidth<1)
                    {
                        var m=PlanetCoordinateSystem.SurfaceNormal(row.Center)*(1-projectedWidth);
                        row.LeftEdge=Location(m+PlanetCoordinateSystem.SurfaceNormal(row.LeftEdge)*projectedWidth);
                        row.RightEdge=Location(m+PlanetCoordinateSystem.SurfaceNormal(row.RightEdge)*projectedWidth);
                    }
                    if((groundMask[i]&Left)!=0 && Reference(row.LeftEdge,k,(ink&Left)!=0,out var left) &&
                        (left-middle).sqrMagnitude<=maxHalf*maxHalf)mask|=Left;
                    if((groundMask[i]&Right)!=0 && Reference(row.RightEdge,k+2,(ink&Right)!=0,out var right) &&
                        (right-middle).sqrMagnitude<=maxHalf*maxHalf)mask|=Right;
                }
                else if((groundMask[i]&Centre)!=0)outside++;
                int join=dryJoin[i]?mask&previous:0;
                if((join&Centre)!=0)
                {
                    float jump=Mathf.Max(tile*1.4f,(float)(row.Distance-rows[i-1].Distance)*7f);
                    if((middle-last).sqrMagnitude>jump*jump)join=0;
                }
                if(stripMask[i]!=((join&Centre)==0?0:join&(Left|Right)))changed++;
                last=middle;previous=mask;
            }
            return(used,outside,changed,pixels);

            bool Reference(PlanetLocation at,int slot,bool visible,out Vector3 reference)
            {
                reference=default;
                if(!nav.TryTownSurface(at,out var ground,out var orientation))return false;
                reference=inverse.MultiplyPoint3x4(ground+orientation*(Vector3.up*lift));
                if(visible)
                {
                    used++;
                    var a=(Vector2)camera.WorldToScreenPoint(local.MultiplyPoint3x4(reference));
                    var b=(Vector2)camera.WorldToScreenPoint(local.MultiplyPoint3x4(vertices[slot]));
                    pixels=Mathf.Max(pixels,Vector2.Distance(a,b));
                }
                return true;
            }
        }

        internal string UnbridgedRow(TownSite chart)
        {
            int index=Array.IndexOf(railOpenGround,false,1);
            if(index<1)return "no gap";
            var a=rows[index-1].Center;
            var b=rows[index].Center;
            var leg=new Leg(a,b,0);
            int n=Math.Max(1,(int)Math.Ceiling(leg.Angle/(tileAngle*GroundProbeStep)));
            for(int i=0;i<=n;i++)
            {
                var p=leg.At((double)i/n);
                if(GroundAt(p,-1,true,out _))continue;
                float x=(float)(PlanetCoordinateSystem.MapU(p)*world.Width);
                float y=(float)(PlanetCoordinateSystem.MapV(p)*world.Height);
                int tile=TileAt(p);
                return $"row={index}/{rows.Length} p={chart.LocalMetres(p):F2} xy={x:F4}/{y:F4} " +
                    $"water={WaterAt(p)} tile={world.Water[tile]} bank={world.Facts?.RiverCurves?.SampleMap(x,y).Distance:F4} " +
                    $"end={chart.LocalMetres(At(1)):F1} start={chart.LocalMetres(At(0)):F1}";
            }
            return $"row={index} failed without wet samples";
        }

        internal string SurveyRailTurns(TownSite chart,out int reversals,out double sharpest)
        {
            reversals=0;
            var heading=default(Vector2);
            double turn=0,carTurn=0;
            float stride=(float)(tileAngle*.055/length);
            int steps=(int)Math.Ceiling(1/stride);
            var p=chart.LocalMetres(At(0));
            var knots=new List<string>();
            for(int i=1;i<=steps;i++)
            {
                var q=chart.LocalMetres(At((float)i/steps));
                var forward=(q-p).normalized;
                if(i>1)turn=Math.Max(turn,Vector2.Angle(heading,forward));
                if(i==1 || (i%12)==0 || i==steps)knots.Add($"({q.x:F0}/{q.y:F0})");
                heading=forward;
                p=q;
            }
            // Repeat the same symmetric truck chord as PosePassenger. Advancing
            // a quarter of a map coach must not flip the locomotive backwards.
            Vector2 front=default;
            for(int i=0;i<=steps;i++)
            {
                float t=(float)i/steps;
                var axis=chart.LocalMetres(At(Mathf.Min(1,t+stride*1.72f)))-
                    chart.LocalMetres(At(Mathf.Max(0,t-stride*1.72f)));
                if(i>0)carTurn=Math.Max(carTurn,Vector2.Angle(axis,front));
                if(Vector2.Dot(axis,front)<0 || axis.sqrMagnitude<1e-5f)reversals++;
                front=axis;
            }
            sharpest=Math.Max(turn,carTurn);
            return $"step-max={turn:F1}deg nose-max={carTurn:F1}deg reversals={reversals} path={string.Join(" ",knots)}";
        }

        internal (int visible,int rooftops,int farmland,int repeated,int coast) SurveyRailPrint(
            List<(TownSite site,CityStreetAccess access)> near,HashSet<(long,long)> plotted)
        {
            int visible=0,roofs=0,fields=0,repeated=0,coast=0;
            for(int i=1;i<rows.Length;i++)
            {
                if(stripMask[i]==0)continue;
                visible++;
                var start=rows[i-1].Center;
                var end=rows[i].Center;
                var a=SpanPoint(start);var b=SpanPoint(end);
                if(!plotted.Add(a<b?(a,b):(b,a)))repeated++;
                if(!ClearSpan(new Leg(start,end,0),-1,0))coast++;
                foreach(var pair in near)
                {
                    var u=pair.site.LocalMetres(start);
                    var v=pair.site.LocalMetres(end);
                    var x=new CityPoint(u.x,u.y);
                    var y=new CityPoint(v.x,v.y);
                    double w=Math.Max(rows[i-1].HalfTiles,rows[i].HalfTiles)*tileAngle/pair.site.Scale;
                    if(pair.access.Parcels.Blocked(x,y,w))roofs++;
                    if(pair.access.Crops?.Blocked(x,y,w)==true)fields++;
                }
            }
            return (visible,roofs,fields,repeated,coast);
        }
    }

    internal sealed partial class CityMapLayer
    {
        // Read the real first sheet even after the GPU has switched to the
        // 2K one. A valid station and a non-empty lot do not prove a roof was drawn.
        internal (int painted,int eligible,int pixels) RailFirstRoofs(int key,CityViewResult view)
        {
            var entry=entries[key];
            if(!entry.Far || entry.Far.width!=entry.Far.height)return default;
            int size=entry.Far.width;
            if(size<CityMapRaster.OverviewSize || size>CityMapRaster.DistrictSize)return default;
            var rgba=entry.Far.GetPixelData<Color32>(0);
            var centre=view.City.Site.Centre;
            double mpp=2d*entry.Half/size;
            int painted=0,eligible=0;
            foreach(var lot in view.Layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(b.Facility!=null || b.Storeys>=4 || b.Construction>0 ||
                   b.Kind is CityBuildingKind.Pen or CityBuildingKind.Hearth ||
                   Math.Min(b.Width,b.Depth)<4*mpp)continue;
                int x=(int)Math.Floor((b.Centre.X-centre.X)/mpp+size*.5);
                int y=(int)Math.Floor((b.Centre.Y-centre.Y)/mpp+size*.5);
                if((uint)x>=size || (uint)y>=size)continue;
                eligible++;
                var colour=CityMapRaster.BuildingColour(b.Kind);
                var ink=rgba[y*size+x];
                if(ink.r==colour.r && ink.g==colour.g && ink.b==colour.b && ink.a==255)painted++;
            }
            return (painted,eligible,size);
        }

        internal string MapTiming(int key)
        {
            if(!entries.TryGetValue(key,out var item))return "no new print";
            // A direct entry can draw the first sheet before the near image
            // is complete. Do not inspect worker-owned near timings then.
            var p=item.Pending?.First>0?item.Pending:item.Last;
            if(p==null)return "no new print";
            if(p.SiteBuilds>1)throw new InvalidOperationException($"Repeated site capture for city {key} while waiting for rail");
            double index=p.Index==0?p.Layout:p.Index;
            string survey=$"ground={p.Ground-p.Survey:F1} corridorWait={p.RailEnd-p.RailStart:F1} "+
                $"corridorChecks={p.RailChecks} corridorCpu={p.RailCpu:F2} corridorPeak={p.RailPeak:F3} siteBuilds={p.SiteBuilds}";
            if(p==item.Pending)return $"first-sheet={p.First:F1}ms survey={p.Launch-p.Survey:F1} "+
                $"growth={p.Layout-p.Worker:F1} parcel={index-p.Layout:F1} near=pending "+survey;
            return $"publication={p.Publish:F1}ms queued={p.Survey:F1} survey={p.Launch-p.Survey:F1} "+
                $"pool={p.Worker-p.Launch:F1} growth={p.Layout-p.Worker:F1} parcel={index-p.Layout:F1} "+
                $"paint={p.Paint-index:F1} upload={p.Publish-p.Paint:F1} first-sheet={p.First:F1}ms " +
                $"early={(p.First>0?Math.Max(0,p.Paint-p.First):0):F1}ms "+survey;
        }

        internal string RailPublication(int key)
        {
            if(!entries.TryGetValue(key,out var item))return "not-visible";
            return item.Failed?"failed":item.Task!=null?item.Task.Status.ToString():
                item.Access!=null?"ready":item.Survey!=null?"survey":"queued";
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        long railSample;
        int railJobs,railGc,railCollections,railPeakGc;
        double railApproach,railGeometry,railMask,railPeak;
        string railSlowest;
        IntercityRailStation watching;
        int pinFrame,endsFrame,readyFrame,pinMissing,endsMissing;
        long pinTime,endsTime,readyTime;
        (int a,int b,double ms) probe;
        readonly Dictionary<(int,int),double> railCost=new();

        internal void ClearRailTimings(IntercityRailStation station)
        {
            railJobs=railCollections=railPeakGc=0;
            railApproach=railGeometry=railMask=railPeak=0;
            railSlowest="none";
            watching=station;
            pinFrame=endsFrame=readyFrame=pinMissing=endsMissing=-1;
            probe=default;
            railCost.Clear();
        }

        partial void TraceRail(int a,int b,RailWork point)
        {
            if(!CityMapLayer.MeasurePublications)return;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            double ms=(now-railSample)*1000d/System.Diagnostics.Stopwatch.Frequency;
            railSample=now;
            int gc=GC.CollectionCount(0);
            if(point==RailWork.Begin){railGc=gc;return;}
            int collections=gc-railGc;
            railCollections+=collections;railGc=gc;
            if(point==RailWork.Approach)
            {
                railApproach+=ms;railJobs++;
                if(ms>probe.ms)probe=(a,b,ms);
                if(!railCost.TryGetValue((a,b),out double old) || ms>old)railCost[(a,b)]=ms;
            }
            if(point==RailWork.Geometry)railGeometry+=ms;
            if(point==RailWork.Mask)railMask+=ms;
            if(ms>railPeak){railPeak=ms;railSlowest=$"{a}-{b}/{point}";railPeakGc=collections;}
        }

        internal string RailTimings() => $"jobs={railJobs} approach={railApproach:F2}ms geometry={railGeometry:F2} "+
            $"mask={railMask:F2} peak={railPeak:F2}ms@{railSlowest} gc={railPeakGc}/{railCollections} "+
            string.Join(" ",railCost.Select(e=>$"{e.Key.Item1}-{e.Key.Item2}={e.Value:F2}ms"));

        // The camera helper itself waits twelve frames. Observe the first
        // published pin inside the renderer to include those initial frames.
        partial void TraceStationPublication(FlatScrollNavigator nav,PlanetLocation centre,float radius)
        {
            if(!CityMapLayer.MeasurePublications || watching==null || readyFrame>=0 ||
                published==null || !nav)return;
            bool pin=false;
            foreach(var p in passengerPins)if(p.key==watching.CityId){pin=true;break;}
            if(!pin)return;
            int missing=0;
            bool all=true;
            foreach(var link in watching.Services)
            {
                if(!CurrentRailArm(link))missing++;
                if(!EndpointReady(link.A,StreetMaps.Access(link.A),nav,centre,radius) ||
                    !EndpointReady(link.B,StreetMaps.Access(link.B),nav,centre,radius))all=false;
            }
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            if(pinFrame<0){pinFrame=Time.frameCount;pinTime=now;pinMissing=missing;}
            if(endsFrame<0 && all){endsFrame=Time.frameCount;endsTime=now;endsMissing=missing;}
            if(missing==0 && all){readyFrame=Time.frameCount;readyTime=now;}
        }

        internal string StationLatency()
        {
            string Elapsed(int frame,long time)=>frame<0 || readyFrame<0?"pending":
                $"{readyFrame-frame}f/{(readyTime-time)*1000d/System.Diagnostics.Stopwatch.Frequency:F1}ms";
            return $"first-missing={pinMissing}/{watching.Degree} pin-to-full={Elapsed(pinFrame,pinTime)} "+
                $"ends-missing={endsMissing} upload={Elapsed(endsFrame,endsTime)}";
        }

        // Repeat only the worst approach, after publication and without
        // creating GPU objects or changing the timetable / visible ribbon.
        internal string ProfileSlowSurvey()
        {
            if(probe.ms<8 || published==null || !railDrawing.TryGetValue((probe.a,probe.b),out var source) ||
                source.Track==null)return null;
            var route=published.Links.FirstOrDefault(line=>line.A==probe.a && line.B==probe.b);
            if(route==null)return null;
            var scratch=new PassengerPath{A=source.A,B=source.B};
            var times=new double[9];
            int gc=GC.CollectionCount(0);
            int knots=0;
            for(int i=0;i<times.Length;i++)
            {
                long t=System.Diagnostics.Stopwatch.GetTimestamp();
                knots=SurveyPassengerApproach(route,scratch,source.Left?.Railway,source.Right?.Railway).Length;
                times[i]=(System.Diagnostics.Stopwatch.GetTimestamp()-t)*1000d/System.Diagnostics.Stopwatch.Frequency;
            }
            Array.Sort(times);
            return $"RESAMPLE {probe.a}-{probe.b} first={probe.ms:F2}ms median={times[4]:F2}ms "+
                $"max={times[8]:F2}ms n={times.Length} knots={knots} gc={GC.CollectionCount(0)-gc}";
        }

        internal string AuditRailDrape(FlatScrollNavigator nav,Camera camera,out bool valid,out int spun)
        {
            int samples=0,outside=0,changed=0,turning=0;
            float worst=0;
            foreach(var row in passengerPrint)
            {
                Inspect(row.path.Track);
                if(nav.CityMetresPerTile<=0 || nav.PixelsPerTile/nav.CityMetresPerTile<2.15f)
                    foreach(var tunnel in row.path.Tunnels)Inspect(tunnel);
            }
            valid=changed==0 && worst<=.05f;
            spun=turning;
            return $"DRAPE {nav.PixelsPerTile:F1}ppt vertices={samples} clipped={outside} changed-masks={changed} peak={worst:F6}px turning={turning}";
            void Inspect(TownMapRoad strip)
            {
                var d=strip.CompareRailDrape(nav,camera);
                if(strip.ReusedRailDrape)turning+=d.used;
                samples+=d.used;outside+=d.outside;changed+=d.changed;
                worst=Mathf.Max(worst,d.pixels);
            }
        }

        internal string PassengerClearance(int[] keys,out int faults,double maximumTurn=180,
            Dictionary<int,CityViewResult> observed=null)
        {
            int pins=0,local=0,roofs=0,doubles=0,sea=0,fields=0,segments=0,inactive=0,tunnels=0,flips=0;
            var traces=new List<string>();
            var near=new List<(TownSite site,CityStreetAccess access)>();
            foreach(int key in keys)
            {
                var info=StreetMaps.Access(key);
                if(info==null)continue;
                near.Add((railSites[key],info));
                foreach(var pin in passengerPins)
                    if(pin.key==key && InspectStation(pin.screen,out var text) &&
                        text.StartsWith(railSites[key].Name))pins++;
                var plan=StreetMaps.StreetPlan(key)??observed?[key];
                if(plan==null)continue;
                var g=plan.City.Graph;
                foreach(var edge in g.Edges)
                {
                    if(!edge.Alive || edge.Class!=StreetClass.Rail)continue;
                    var a=g.PA(edge);var b=g.PB(edge);
                    if(info.Parcels.Blocked(a,b,1.59))local++;
                }
            }
            var footprints=new HashSet<(long,long)>();
            foreach(var pair in railDrawing)
            {
                if(!keys.Contains(pair.Key.Item1) || !keys.Contains(pair.Key.Item2))continue;
                var line=pair.Value;
                if(line.Frame!=railFrame || line.Track==null){inactive++;continue;}
                var check=line.Track.SurveyRailPrint(near,footprints);
                segments+=check.visible;roofs+=check.rooftops;fields+=check.farmland;
                doubles+=check.repeated;sea+=check.coast;
                var turns=line.Track.SurveyRailTurns(near[0].site,out int backwards,out double sharpest);
                if(sharpest>maximumTurn)flips++;
                int ink=line.Tunnels.Sum(t=>t.PrintedRailRows());
                tunnels+=ink;flips+=backwards;
                string portals=string.Join(",",line.Tunnels.Select(t=>
                    $"{near[0].site.LocalMetres(t.At(0))}→{near[0].site.LocalMetres(t.At(1))}"));
                traces.Add($"  {pair.Key} surface={check.visible} tunnel={ink} smooth={line.Bypasses} {turns} guides={portals}");
            }
            faults=local+roofs+fields+doubles+sea+inactive+flips+(keys.Length-pins)+(segments>0?0:1);
            return $"pins={pins}/{keys.Length} rows={segments}/{tunnels} terminal-overlap={local} roofs={roofs} fields={fields} duplicate-rows={doubles} sea={sea} inactive={inactive}\n"+string.Join("\n",traces);
        }

        internal string PassengerDigest(int[] keys,out int lines,out int missing,out int unserved)
        {
            lines=missing=unserved=0;
            if(published==null){missing=-1;return "";}
            var parts=new List<string>();
            foreach(var key in keys)
            {
                var info=StreetMaps.Access(key);
                var stop=info?.Railway;
                if(stop==null){unserved++;parts.Add($"#{key} no terminal");continue;}
                parts.Add($"#{key}={stop.Stop}, houses={info.Structures}, ends={stop.NegativeReach:F2}/{stop.PositiveReach:F2}");
            }
            foreach(var route in published.Links.OrderBy(l=>l.A).ThenBy(l=>l.B))
            {
                if(!keys.Contains(route.A) || !keys.Contains(route.B))continue;
                var id=(route.A,route.B);
                string trace="unprojected";
                if(railDrawing.TryGetValue(id,out var passage) && passage.Track!=null)
                {
                    var track=passage.Track;
                    bool linked=track.PassengerLandConnected;
                    bool visible=passage.Frame==railFrame && linked;
                    if(visible)lines++;
                    else missing++;
                    var line=railSites[id.A];
                    var other=railSites[id.B];
                    var p=line.LocalMetres(track.At(0));
                    var q=other.LocalMetres(track.At(1));
                    trace=$"{(visible?"active":linked?"hidden":"wet")} {track.TotalLength/angle:F2} tiles, {passage.Tunnels.Count} covered, {track.PassengerPortals.Count} mouths, {p:F2}->{q:F2}";
                }
                else missing++;
                parts.Add($"{route.A}-{route.B} {trace}");
            }
            return string.Join(" | ",parts);
        }

        internal float SharedRailCells(int first,int second,int terminus,out double worst,bool verifySplit=false)
        {
            worst=0;
            TownMapRoad Arm(int other)
            {
                if(!railDrawing.TryGetValue((Math.Min(other,terminus),Math.Max(other,terminus)),out var line) ||
                    line.Frame!=railFrame)return null;
                return line.Track;
            }
            var a=Arm(first);
            var b=Arm(second);
            if(a==null || b==null)return 0;
            float common=0;
            // Compare equal chain distances from the stop, in either service
            // direction. A coincident map dash without a shared train fails.
            for(int j=0;j<=160;j++)
            {
                double distance=j*.05*angle;
                if(distance>Math.Min(a.TotalLength,b.TotalLength))break;
                float p=(float)(distance/a.TotalLength),q=(float)(distance/b.TotalLength);
                double delta=Separation(a.At(first<terminus?1-p:p),b.At(second<terminus?1-q:q))/angle;
                if(delta>.009)break;
                worst=Math.Max(worst,delta);
                common=j*.05f;
            }
            if(verifySplit)
            {
                // Equal chainage alone misses an oblique recrossing. Sample
                // both real train paths beyond the switch, in station metres,
                // and compare all segment pairs even if train speeds differ.
                CityPoint[] Branch(TownMapRoad arm,int other)
                {
                    var points=new CityPoint[61];
                    for(int i=0;i<points.Length;i++)
                    {
                        float t=(float)((common+.05+i*.025)*angle/arm.TotalLength);
                        if(t>1)throw new InvalidOperationException("short turnout at "+terminus);
                        points[i]=RailLocal(railSites[terminus],arm.At(other<terminus?1-t:t));
                    }
                    return points;
                }
                var x=Branch(a,first);
                var y=Branch(b,second);
                for(int i=1;i<x.Length;i++)
                for(int j=1;j<y.Length;j++)
                    if(CityGeometry.Intersect(x[i-1],x[i],y[j-1],y[j],out _,out _))
                        throw new InvalidOperationException($"passenger routes {first} and {second} cross again beyond #{terminus}");
            }
            return common;
        }

        internal void VerifyPassengerSeats(FlatScrollNavigator nav)
        {
            foreach(var pair in railDrawing)
            {
                var track=pair.Value;
                if(track.Frame!=railFrame)continue;
                if(track.Left?.Station==null && nav.InPassengerWindow(track.A) ||
                    track.Right?.Station==null && nav.InPassengerWindow(track.B))
                    throw new InvalidOperationException($"visible railway ends before a station was published: {pair.Key}");
                if(track.Track.PassengerPortals.Count>=2 && track.Tunnels.Count==0)
                    throw new InvalidOperationException($"underground section has no map ink: {pair.Key}");
            }
        }

        internal IEnumerable<string> MeasurePassengerBranches(TownSite focus,IntercityRailStation station)
        {
            var terminal=StreetMaps.Access(focus.Key).Railway;
            if(!NamedStationPin(focus.Key))throw new InvalidOperationException("no station hit target "+focus.Key);
            foreach(var service in station.Services)
            {
                if(!railDrawing.TryGetValue((service.A,service.B),out var rail) ||
                    rail.Track==null || rail.Frame!=railFrame)
                    throw new InvalidOperationException($"no ribbon at {service.A}-{service.B} " +
                        rail?.Track?.UnbridgedRow(focus));
                int exit=RegionalPassengerService.Departure(focus,map,terminal,
                    RegionalPassengerService.Approach(focus,map,service));
                var data=rail.Track.MeasurePassengerApproach(focus,terminal,service.A==station.CityId,exit);
                yield return $"ALIGN #{station.CityId} to #{service.Other(focus.Key)} {data}";
            }
        }

        internal IEnumerable<string> PassengerExtents(TownSite focus)
        {
            string Point(PlanetLocation point)
            {
                var p=focus.LocalMetres(point);
                return $"({p.x:F0},{p.y:F0})";
            }
            string Stop(int key)
            {
                var access=StreetMaps.Access(key);
                var town=railSites[key];
                string status=access==null?"not-loaded":access.Station.HasValue?"platform":"no-platform";
                return $"#{key} {town.Name} {status}/{access?.Structures} {Point(town.Location)}";
            }
            foreach(var pair in railDrawing)
            {
                var line=pair.Value;
                if(line.Track==null || line.Frame!=railFrame && pair.Key.Item1!=focus.Key && pair.Key.Item2!=focus.Key)continue;
                if(Math.Min(Separation(line.A,focus.Location),Separation(line.B,focus.Location))>angle*13)continue;
                string mouths=string.Join(" ",line.Track.PassengerPortals.Select(q=>Point(line.Track.At(q.position))));
                yield return $"  TRACK active={line.Frame==railFrame} dry={line.Track.PassengerLandConnected} {Stop(pair.Key.Item1)} to {Stop(pair.Key.Item2)} ends={Point(line.A)}->{Point(line.B)} cells={line.Tiles.Count} covered={line.Track.PassengerUnderpasses} tunnel-ink={line.Tunnels.Count} portals={mouths}";
            }
        }

        internal string PassengerAnchors(IntercityRailRun r, PlanetLocation p)
        {
            if(r.Link==null || !railDrawing.TryGetValue((r.Link.A,r.Link.B),out var entry))return "not projected";
            return $"tiles={r.Link.Tiles.Count} len={entry.Track.TotalLength/angle:F4} A={Separation(entry.A,railSites[r.Link.A].Location)/angle:F3} B={Separation(entry.B,railSites[r.Link.B].Location)/angle:F3} vehicle=({p.Longitude:F6},{p.Latitude:F6})";
        }

        internal bool NamedStationPin(int key)
        {
            foreach(var pin in passengerPins)
                if(pin.key==key && InspectStation(pin.screen,out string s) && s.StartsWith(railSites[key].Name))
                    return true;
            return false;
        }

        // Station plans and their incoming ribbons are published by different
        // budgets. A pin can be visible several frames before the first ribbon.
        internal bool PassengerArmsReady(IntercityRailStation station)
        {
            foreach(var link in station.Services)
                if(!CurrentRailArm(link))return false;
            return true;
        }

        bool CurrentRailArm(IntercityRailLink link) =>
            railDrawing.TryGetValue((link.A,link.B),out var arm) && arm.Frame==railFrame &&
            arm.Track!=null && !arm.Realign && arm.Track.PassengerLandConnected &&
            arm.Left==StreetMaps.Access(link.A) && arm.Right==StreetMaps.Access(link.B);

        internal string PassengerAtlasStatus(FlatScrollNavigator nav,IntercityRailStation station)
        {
            string End(int key)
            {
                if(railSites==null || !railSites.TryGetValue(key,out var town))return $"#{key} absent";
                var access=StreetMaps.Access(key);
                var hint=access==null?"pending":access.Station.HasValue?"station":"no-stop";
                bool visible=nav.InPassengerWindow(Terminus(town,access),out var screen);
                return $"#{key} {hint} era={access?.Era} dwellings={access?.Structures} " +
                    $"visible={visible} pixel={screen:F0} near={StreetMaps.StreetPlan(key)!=null} " +
                    $"ppm={CityMapLayer.PixelsPerMetre(nav,town,angle):F2} queue={StreetMaps.RailPublication(key)}";
            }
            var status=new List<string>{ End(station.CityId)+
                $" survey={(published==null?"pending":"ready")} local={railArea.Count} pins={passengerPins.Count}" };
            foreach(var link in station.Services)
            {
                if(railDrawing.TryGetValue((link.A,link.B),out var arm) && arm.Frame==railFrame)continue;
                string trace=!railArea.Exists(pair=>pair.Line.A==link.A && pair.Line.B==link.B)?"outside":
                    arm?.Track==null?"unprojected":!arm.Track.PassengerLandConnected?
                    $"wet curves={arm.Bypasses} {arm.Track.UnbridgedRow(railSites[link.B])}":"stale";
                status.Add($"{link.A}-{link.B} {trace} "+End(link.A==station.CityId?link.B:link.A));
            }
            return string.Join(" | ",status);
        }

        internal int ActiveBranches(int key,HashSet<(int,int)> seen,List<string> findings)
        {
            int n=0;
            foreach(var pair in railDrawing)
            {
                var link=pair.Value;
                if(link.Frame!=railFrame || link.Track==null ||
                    key!=pair.Key.Item1 && key!=pair.Key.Item2)continue;
                n++;
                seen.Add(pair.Key);
                if(!link.Track.PassengerLandConnected)findings.Add($"wet trace {pair.Key}");
                var turns=link.Track.SurveyRailTurns(railSites[key],out int back,out _);
                if(back>0)findings.Add($"sharp branch {pair.Key}: {turns}");
            }
            return n;
        }

        internal bool PassengerCameraHit(Camera viewer,int a,int b,out IntercityRailRun observed,
            out Vector2 screen,out PlanetLocation location,IntercityRailRun? follow=null)
        {
            observed=default;screen=default;location=default;
            float best=float.MaxValue;
            foreach(var hit in trainHits)
            {
                // A pair of expresses or two adjacent coaches can straddle the
                // camera centre. Compare the same locomotive at both instants.
                if(hit.Run.Link.A!=a || hit.Run.Link.B!=b || hit.Stop>=0 || hit.Coach!=0)continue;
                if(follow.HasValue && (hit.Run.From!=follow.Value.From ||
                    hit.Run.DepartureDay!=follow.Value.DepartureDay))continue;
                var p=viewer.WorldToScreenPoint(hit.Centre);
                if(p.z<=0 || !viewer.pixelRect.Contains(p))continue;
                var q=new Vector2(p.x,p.y);
                float d=(q-viewer.pixelRect.center).sqrMagnitude;
                if(d>=best)continue;
                best=d;screen=q;location=hit.Location;observed=hit.Run;
            }
            return observed.Link!=null;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Optional campaign sweep. Check the actual camera publication and
        // call board at every served town, not a fixed set of favourable hubs.
        static async Task CheckRailAtlas()
        {
            CityMapLayer.MeasurePublications=true;
            try { await VisitRailAtlas(); }
            finally { CityMapLayer.MeasurePublications=false;CityMapLayer.PreviewEra=-1; }
        }

        static async Task VisitRailAtlas()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            var world=demo.Empire;
            var roads=demo.Roads;
            await Wait(()=>RegionalPassengerService.Query(world,out _),"railway service survey",120);
            RegionalPassengerService.Query(world,out var network);
            var seen=new HashSet<(int,int)>();
            var findings=new List<string>();
            var subset=new HashSet<int>((Environment.GetEnvironmentVariable("ORBIS_RAIL_CITIES")??"")
                .Split(new[]{',',' '},StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            bool Include(int key)=>subset.Count==0 || subset.Contains(key);
            int expected=network.Stations.Count(s=>Include(s.CityId));
            int routes=network.Links.Count(s=>Include(s.A)||Include(s.B));
            Check(expected>0 && (subset.Count==0 || expected==subset.Count),"station filter is absent from the survey");
            int pins=0,served=0,gates=0,active=0,halls=0,squares=0,aligned=0,isolated=0,obstructed=0,covered=0;
            VerifyCoveredFlow();
            foreach(var station in network.Stations.OrderBy(s=>s.Tile))
            {
                int key=station.CityId;
                if(!Include(key))continue;
                site=demo.FindSiteForCity(key);
                if(site==null || site.Scale<=0){findings.Add("absent town "+key);continue;}
                double day=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                roads.ClearRailTimings(station);
                var total=System.Diagnostics.Stopwatch.StartNew();
                await CentreOn(site.Location,Mathf.Clamp(.94f*unit,47,86));
                // The street survey runs on worker threads. On a fast empty
                // viewport, 520 frames can finish before a dense city has
                // even published the far sheet. Keep the frame budget but
                // allow the same wall-clock window on a headless run.
                var publication=System.Diagnostics.Stopwatch.StartNew();
                bool InBudget(int frame,int count) => frame<count || publication.Elapsed.TotalSeconds<30;
                for(int i=0;InBudget(i,520) && demo.CityMaps?.StreetPlan(key)?.Era!=5;i++)
                {
                    if(i==260)await CentreOn(site.Location,Mathf.Clamp(1.21f*unit,51,98));
                    if(i==520)Report($"WAIT {publication.Elapsed.TotalSeconds:F1}s {roads.PassengerAtlasStatus(nav,station)}");
                    await Frames(1);
                }
                var plan=demo.CityMaps?.StreetPlan(key);
                var access=demo.CityMaps?.Access(key);
                double focused=total.Elapsed.TotalMilliseconds;
                if(plan==null || access?.Era!=5)
                {
                    findings.Add($"plan unavailable {roads.PassengerAtlasStatus(nav,station)} "+
                        $"focus={focused:F1}ms {roads.RailTimings()}");
                    continue;
                }
                served++;
                var stop=access.Railway;
                if(stop==null)
                {
                    Report($"NO STATION #{key} {site.Name} dwellings={access.Structures}");
                    WriteCase(site,plan);
                    continue;
                }
                int revision=demo.CityMaps.StreetRevision,stable=0;
                publication.Restart();
                for(int i=0;InBudget(i,720);i++)
                {
                    await Frames(1);
                    int next=demo.CityMaps.StreetRevision;
                    stable=next==revision?stable+1:0;
                    revision=next;
                    if(stable>=8 && roads.NamedStationPin(key) && roads.PassengerArmsReady(station))break;
                }
                // A dense cluster keeps only four full near plans. When its
                // first published object has left the cache, move the camera
                // to the platform and require a fresh matching publication.
                if(demo.CityMaps.StreetPlan(key)==null)
                {
                    var centre=site.Offset(new Vector2((float)stop.Stop.X,(float)stop.Stop.Y));
                    await CentreOn(centre,Mathf.Clamp(1.36f*unit,54,104));
                    publication.Restart();
                    for(int i=0;InBudget(i,520);i++)
                    {
                        await Frames(1);
                        if(demo.CityMaps.StreetPlan(key)?.Era==5 && roads.NamedStationPin(key) &&
                            roads.PassengerArmsReady(station))break;
                    }
                }
                plan=demo.CityMaps.StreetPlan(key);
                access=demo.CityMaps.Access(key);
                if(plan==null || access?.Railway==null)
                {findings.Add($"lost plan #{key} {roads.PassengerAtlasStatus(nav,station)}");continue;}
                Report($"TIME #{key} focus={focused:F1}ms links={total.Elapsed.TotalMilliseconds-focused:F1}ms "+
                    $"{demo.CityMaps.MapTiming(key)} {roads.RailTimings()}");
                Report($"LATENCY #{key} {roads.StationLatency()}");
                if(roads.ProfileSlowSurvey() is string timing)Report(timing);
                stop=access.Railway;
                if(!roads.NamedStationPin(key) || !roads.PassengerArmsReady(station))
                {
                    Report("DIAGNOSTIC "+roads.PassengerAtlasStatus(nav,station));
                    findings.Add($"publication incomplete #{key}");
                }
                if(roads.NamedStationPin(key))pins++;
                else findings.Add("pin not selectable "+key);
                int previousIssues=findings.Count;
                if(RecordWardAccess(plan,key)>0)findings.Add($"occupied street loop outside the network #{key}");
                StationAccess(key,plan,access,findings);
                int lines=roads.ActiveBranches(key,seen,findings);
                if(lines!=station.Degree)findings.Add($"incomplete arms #{key} {lines}/{station.Degree}");
                if(lines==0)isolated++;
                var train=new CityStreetRail(plan.City,access.Parcels);
                if(train.CrossingHalfWidth>0)gates++;
                if(train.Hall)halls++;
                if(train.Square)squares++;
                if(train.Active)
                {
                    active++;
                    var at=train.Point(train.Platform);
                    if(CityPoint.Distance(stop.Stop,new CityPoint(at.x,at.y))<.012)aligned++;
                    else findings.Add($"off-centre platform #{key}");
                }
                if(!train.Active)Report($"INACTIVE #{key} {train.InactiveReason}");
                if(!train.Active || findings.Count!=previousIssues || train.CrossingHalfWidth<=0)
                {
                    WriteCase(site,plan);
                    foreach(var branch in station.Services)
                    {
                        int other=branch.Other(key);
                        if(demo.CityMaps.StreetPlan(other) is CityViewResult neighbour)
                            WriteCase(demo.FindSiteForCity(other),neighbour);
                    }
                }
                foreach(var edge in plan.City.Graph.Edges)
                    if(edge.Alive && edge.Class==StreetClass.Rail &&
                        access.Parcels.Blocked(plan.City.Graph.PA(edge),plan.City.Graph.PB(edge),1.46))
                        obstructed++;
                Report($"ATLAS #{key} {site.Name} active={train.Active} arms={train.CrossingHalfWidth:F1} " +
                    $"covered={train.Covered} lines={lines}/{station.Degree} done={served}/{expected} snapshots={seen.Count}");
                if(train.Covered && ++covered==1)
                {
                    Shot("rail-atlas-covered");
                    await CoveredStopCamera(network,station,stop,unit,findings);
                }
            }
            foreach(var line in network.Links)
                if((Include(line.A)||Include(line.B)) && !seen.Contains((line.A,line.B)))findings.Add($"not observed {line.A}-{line.B}");
            if(subset.Count==0)await PaidStationAccess(network,findings);
            foreach(var issue in findings)Report("REVIEW "+issue);
            Report($"CAMPAIGN sites={served}/{expected} pins={pins} operable={active} aligned={aligned} " +
                $"halls={halls} squares={squares} gates={gates} covered={covered} routes={seen.Count}/{routes} " +
                $"isolated={isolated} through-lots={obstructed}");
            Check(served==expected && served==pins && served==active && active==aligned && isolated==0 &&
                obstructed==0 && findings.Count==0,"incomplete or unsafe campaign rail projection");
        }

        // Archive public road components independently of the active
        // railway. A crossing, shared terrain cell or nearby railway station
        // does not make a loading yard reachable from the town centre.
        static int RecordWardAccess(CityViewResult view,int key)
        {
            var g=view.City.Graph;
            var roots=Enumerable.Range(0,g.Nodes.Count).ToArray();
            int Find(int n)
            {
                while(n!=roots[n])n=roots[n]=roots[roots[n]];
                return n;
            }
            var roads=g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
            foreach(var e in roads)roots[Find(e.A)]=Find(e.B);
            var groups=roads.GroupBy(e=>Find(e.A))
                .OrderByDescending(z=>z.Sum(e=>(g.PA(e)-g.PB(e)).Length)).ToList();
            var index=new CityParcelIndex();
            int count=0;
            foreach(var b in view.Layout.Lots.SelectMany(l=>l.Buildings).Concat(view.Layout.Facilities))
            {
                if(b.Kind==CityBuildingKind.FishingBoat)continue;
                index.Add(b.Footprint);count++;
            }
            int secondary=0,empty=0;
            foreach(var cluster in groups.Skip(1))
            {
                bool occupied=cluster.Any(e=>index.Blocked(g.PA(e),g.PB(e),g.PavedHalfWidth(e.Class)+11));
                if(occupied)secondary++;else empty++;
            }
            var profile=view.City.Site;
            Report($"SITE #{key} {view.Name} pop={view.Population} seed={profile.Seed} " +
                $"scale={profile.FoundingScale:F4} form={profile.Form} capital={profile.IsCapital} twins={profile.Twins.Length} "+
                $"trunks={string.Join(",",profile.Trunks.Select(a=>a.Length>1?a[1].ToString():"-"))} "+
                $"rail={string.Join(",",profile.PassengerCorridors??Array.Empty<CityPoint>())}");
            Report($"WARDS #{key} roads={roads.Length} plots={count} spans={view.Layout.Bridges.Count} separate={groups.Count-1} with-eaves={secondary} no-eaves={empty}");
            using var file=new StreamWriter(Path.Combine(Folder,$"streets-{key}.tsv"));
            file.WriteLine("group\tid\tclass\tera\tbridge\ta\tb\tx0\ty0\tx1\ty1");
            for(int j=0;j<groups.Count;j++)
                foreach(var edge in groups[j])
                {
                    var p=g.PA(edge);var q=g.PB(edge);
                    file.WriteLine(FormattableString.Invariant($"{j}\t{edge.Id}\t{edge.Class}\t{edge.Era}\t{edge.Bridge}\t{edge.A}\t{edge.B}\t{p.X:R}\t{p.Y:R}\t{q.X:R}\t{q.Y:R}"));
                }
            // Preserve the exact Unity footprints around a stranded block.
            // The model dimensions and wall history are not recoverable
            // from the road graph and differ from the headless defaults.
            if(secondary>0)
            {
                Report($"WARD LIMITS #{key} walls={string.Join(",",view.City.Walls.Select(w=>w.Demolished))} "+
                    $"station={view.City.Station} era={view.City.Era} style={profile.Style}");
                var fringe=new CityParcelIndex();
                foreach(var row in groups.Skip(1))
                foreach(var edge in row)
                    fringe.Strip(g.PA(edge),g.PB(edge),190,profile.HalfExtent+190);
                using var plots=new StreamWriter(Path.Combine(Folder,$"ward-plots-{key}.tsv"));
                plots.WriteLine("plot\tzone\tkind\txy");
                void Save(int lot,CityZone zone,string kind,IReadOnlyList<CityPoint> contour)
                {
                    if(contour==null || contour.Count<3 || !contour.Any(p=>fringe.Blocked(p,p,.1)))return;
                    plots.WriteLine($"{lot}\t{zone}\t{kind}\t"+string.Join("\t",
                        contour.Select(p=>FormattableString.Invariant($"{p.X:R}\t{p.Y:R}"))));
                }
                for(int i=0;i<view.Layout.Lots.Count;i++)
                {
                    var lot=view.Layout.Lots[i];
                    Save(i,lot.Zone,"outline",lot.Outline);
                    foreach(var b in lot.Buildings)Save(i,lot.Zone,b.Kind.ToString(),b.Footprint);
                }
                foreach(var b in view.Layout.Facilities)Save(-1,default,b.Kind.ToString(),b.Footprint);
            }
            return secondary;
        }

        static void VerifyCoveredFlow()
        {
            int poses=0,doors=0;
            foreach(bool boarding in new[]{false,true})
            for(int n=0;n<8;n++)
            {
                bool entered=false;
                for(int k=0;k<=140;k++)
                {
                    float t=k*.05f;
                    var actor=new CityStreetRail.PlatformWalk(true,boarding,n,t,true);
                    if(!actor.Visible)continue;
                    poses++;
                    Check(actor.Feet.x>=-2.40f && actor.Feet.x<1.44f && Mathf.Abs(actor.Feet.z)<.89f &&
                        actor.Forward.x*(boarding?1:-1)>.99f,"passenger outside entrance walkway");
                    if(Mathf.Abs(actor.Feet.x-.064f)>.19f)continue;
                    Check(t>.68f && t<CityStreetRail.StationDwell-.68f && actor.Exposure<.01f,
                        "turnstile shut or umbrella open at vestibule");
                    entered=true;
                }
                if(entered)doors++;
            }
            Check(doors==16,"not every passenger can enter and exit a covered station");
            Report($"UNDERGROUND {poses} commuter poses / {doors} two-way turnstile passages");
        }

        static async Task CoveredStopCamera(IntercityRailNetwork book,IntercityRailStation station,
            CityRailTerminal plot,float unit,List<string> findings)
        {
            int key=station.CityId;
            var next=new List<IntercityRailRun>();
            book.Departures(key,app.CalendarDay,next,36);
            foreach(var run in next)
            {
                double day=run.DepartureDay-2.5/1440;
                double local=day+station.LocalOffset/1440d;
                local-=Math.Floor(local);
                if(local<.26 || local>.76 || !book.CallAt(key,day,out var call) || call.Alighting ||
                    call.Run.DepartureDay!=run.DepartureDay || call.Run.To!=run.To ||
                    book.CallAt(key,run.DepartureDay+1d/1440,out _))continue;
                app.World.Day+=day-app.CalendarDay;
                var location=site.Offset(new Vector2((float)plot.Stop.X,(float)plot.Stop.Y));
                await CentreOn(location,unit*22);
                await Frames(32);
                var live=demo.Streets;
                Shot("rail-atlas-entrance");
                if(!demo.InStreets || live.Site?.Key!=key || !live.MainlineDwell || live.Railway?.Covered!=true ||
                    live.InteriorCommuters<1 || live.CoachesDrawn!=0 || live.Railway.Crossing(live.Railway.Origin,2) ||
                    live.Railway.Passengers!=run.Passengers)
                    findings.Add("underground boarding failed "+key);
                Report($"UNDERGROUND #{key} passengers={live.Railway?.Passengers}/{run.Passengers} " +
                    $"commuters={live.InteriorCommuters} surface-coaches={live.CoachesDrawn}");
                app.World.Day+=run.DepartureDay+1d/1440-app.CalendarDay;
                await Frames(10);
                if(live.MainlineDwell || live.Railway?.Doors==true || live.CoachesDrawn!=0)
                    findings.Add("underground vestibule did not close "+key);
                return;
            }
            findings.Add("no daytime covered station call "+key);
        }

        // The three original cities occupy the same 67-cell island in the
        // frozen founding campaign. Keep this camera independent of the
        // current seed spacing, technology preview and the user's autosaves.
        static int CheckRailDrape(TownRoadNetwork roads)
        {
            Report(roads.AuditRailDrape(nav,cam,out bool matches,out int spun));
            Check(matches,"road triangle, clip mask or position drifted from the terrain");
            return spun;
        }

        static async Task VerifyRailSpin(TownRoadNetwork roads)
        {
            double before=app.World.Day;
            bool locked=nav.GlobeSpinLocked;
            try
            {
                if(locked)nav.SetGlobeSpinLocked(false,app.CalendarDay);
                await Frames(3);
                float angle=nav.DisplaySpin;
                int swept=0,retained=0;
                for(int i=1;i<=15;i++)
                {
                    app.World.Day=before+i*.004;
                    await Frames(2);
                    if(angle!=nav.DisplaySpin)swept++;
                    angle=nav.DisplaySpin;
                    if(CheckRailDrape(roads)>0)retained++;
                }
                Report($"TURN swept={swept}/15 reused={retained}/15 transition={nav.IsTransitioning}");
                Check(swept==15 && retained>0,"spin path was not exercised");
            }
            finally
            {
                app.World.Day=before;
                await Frames(2);
                if(locked)nav.SetGlobeSpinLocked(true,app.CalendarDay);
            }
        }

        static async Task CheckRailDelta()
        {
            CheckSharedRailInk();
            string slot=Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT");
            int[] keys={5,28,53};
            var centre=PlanetCoordinateSystem.FromMapUV(360.56/512,124.89/256);
            async Task<string> Survey(bool fresh)
            {
                await RestoreCampaign(slot,false);
                var clouds=app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Toggle>("clouds");
                bool old=clouds.value;
                clouds.SetValueWithoutNotify(false);
                void ClearShot(string name)
                {
                    var material=nav.SurfaceMaterial;
                    float rain=material.GetFloat("_FlatRain");
                    try
                    {
                        material.SetFloat("_FlatRain",0);
                        Shot(name);
                    }
                    finally {material.SetFloat("_FlatRain",rain);}
                }
                try
                {
                CityMapLayer.PreviewEra=5;
                var world=demo.Empire;
                Check(world.Map.Width==512 && world.Cities[5].Tile==world.Map.Index(359,127) &&
                    world.Cities[28].Tile==world.Map.Index(356,123) && world.Cities[53].Tile==world.Map.Index(362,121),
                    "frozen three-station island not found");
                site=demo.FindSiteForCity(5);
                Check((site.District==null)==TownSiteCatalog.HistoricalRailScale,"incorrect rail survey projection");
                Report($"ISLAND PROJECTION historical={TownSiteCatalog.HistoricalRailScale} metres-per-tile={Math.PI*2/world.Map.Width/site.Scale:F2}");
                double day=.5-centre.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                await CentreOn(centre,71);
                await Wait(()=>RegionalPassengerService.Query(world,out _),"island timetable",120);
                await Wait(()=>keys.All(k=>demo.CityMaps?.Access(k)?.Era==5),"three island plans",125);
                if(fresh)ClearShot("rail-delta-first");
                await Wait(()=>keys.All(k=>demo.CityMaps.HasNear(k) && demo.CityMaps.StreetPlan(k)?.Era==5),
                    "three complete island maps",125);
                await Frames(28);
                var roads=demo.Roads;
                var crossings=new List<string>();
                void RecordCrossings(int key,CityViewResult view,bool arterial)
                {
                    var parcels=demo.CityMaps.Access(key).Parcels;
                    var stop=view.City.PassengerTerminal;
                    var grade=CityStreetRail.VerifyRoadInterlocks(key,view.City,parcels,
                        outerArterial:arterial,independentStreets:true);
                    Report(grade);
                    var train=new CityStreetRail(view.City,parcels);
                    crossings.Add($"{key}:{stop.Crossing.X:R},{stop.Crossing.Y:R},{stop.Axis.X:R},{stop.Axis.Y:R},{stop.Offset:R} "+
                        string.Join(" ",train.Crossings.Select(g=>
                            $"{g.At:R}/{g.First:R}/{g.Last:R}/{g.HalfRoad:R}/{g.PivotX:R}/{g.PivotZ:R}/{g.Yaw:R}/{g.Equipped}")));
                }
                foreach(var key in keys)
                {
                    var town=demo.FindSiteForCity(key);
                    var district=demo.CityMaps.StreetPlan(key);
                    var station=demo.CityMaps.Access(key)?.Railway;
                    Check(station!=null && district!=null,"missing station or street plan "+key);
                    WriteCase(town,district);
                    if(site.District!=null)RecordCrossings(key,district,false);
                    var roofs=demo.CityMaps.RailFirstRoofs(key,district);
                    Report($"FIRST #{key} {roofs.pixels}px visible low-rise roofs={roofs.painted}/{roofs.eligible}");
                    Check(roofs.eligible>=10 && roofs.painted>=.75*roofs.eligible,"empty first sheet "+key);
                    if(fresh)
                    {
                        var panels=((CityViewTerrain)district.City.Site.Terrain).CheckWaterPanels();
                        Report($"WATER #{key} samples={panels.sampled} reused={panels.skipped} errors={panels.wrong}");
                        Check(panels.skipped>0 && panels.wrong==0,"cached coast or channel moved at "+key);
                    }
                    var homes=district.Layout.Lots.SelectMany(l=>l.Buildings);
                    int close=homes.Count(b=>CityPoint.Distance(station.Stop,b.Centre)<110);
                    Report($"TOWN {key} {town.Name} built within 110m={close}, station={station.Stop}, headhouse={station.Hall} square={station.Square}");
                    Check(close>0,"isolated station "+key);
                }
                string fixture=roads.PassengerDigest(keys,out int active,out int missing,out int absent);
                Report($"RESTORED active={active} missing={missing} absent={absent} {fixture}");
                Report("PRINT "+roads.PassengerClearance(keys,out int faults));
                CheckRailDrape(roads);
                if(site.District!=null)CheckTunnelEntries(roads,keys);
                void VerifyTrunk()
                {
                    if(site.District!=null)
                    {
                        VerifyDistrictTrunks(roads,false);
                        return;
                    }
                    float shared=roads.SharedRailCells(5,28,53,out var error,true);
                    Report($"TRUNK #53 shared={shared:F2} cells, max-delta={error:F6} cells, portals={roads.RailPortals}");
                    Check(shared>=5 && roads.RailPortals<=3,"parallel tunnels at the common eastern station");
                    float west=roads.SharedRailCells(5,53,28,out var dw,true);
                    float north=roads.SharedRailCells(28,53,5,out var dn,true);
                    Report($"JOINT #28 shared={west:F2} #5 shared={north:F2} cells, max-delta={Math.Max(dw,dn):F6} cells, no recrossing");
                    Check(west>=1.50f && north>=1.40f,"island passenger trains separated before the common turnout");
                }
                ClearShot(fresh?"rail-delta":"rail-delta-reopened");
                Check(active==3 && missing==0 && absent==0 && faults==0,"missing or obstructed island rail service");
                VerifyTrunk();
                async Task<string> FinishSurvey()
                {
                    if(site.District==null)return fixture;
                    // These three island stations now have narrow outer
                    // streets. Survey the 22 m outer road at the Bantu
                    // station from the same save, after all island views.
                    const int key=30;
                    var place=demo.FindSiteForCity(key);
                    Check(place?.District!=null,"missing outer arterial survey town #"+key);
                    await CentreOn(place.Location,126);
                    await Wait(()=>demo.CityMaps.HasNear(key) && demo.CityMaps.StreetPlan(key)?.Era==5 &&
                        demo.CityMaps.Access(key)?.Railway!=null,"outer arterial street plan #"+key,125);
                    RecordCrossings(key,demo.CityMaps.StreetPlan(key),true);
                    // This inland approach ends 66.56 m beyond its
                    // station. The last intersecting road node at 66.135 m
                    // still needs a pair of arms and an independent release.
                    const int last=33;
                    var inland=demo.FindSiteForCity(last);
                    Check(inland?.District!=null,"missing rail-end survey town #"+last);
                    await CentreOn(inland.Location,126);
                    await Wait(()=>demo.CityMaps.HasNear(last) && demo.CityMaps.StreetPlan(last)?.Era==5 &&
                        demo.CityMaps.Access(last)?.Railway!=null,"rail-end plan #"+last,125);
                    var plan=demo.CityMaps.StreetPlan(last);
                    RecordCrossings(last,plan,false);
                    var end=new CityStreetRail(plan.City,demo.CityMaps.Access(last).Parcels);
                    var gate=end.Crossings.FirstOrDefault(g=>g.At>66 && g.At<66.56f);
                    Check(gate!=null && gate.Equipped && gate.Last>66.5f,"missing final half-metre crossing");
                    Report($"FRACTIONAL #{last} crossing={gate.At:F5} deck={gate.First:F5}..{gate.Last:F5}");
                    return fixture+" | "+string.Join(" | ",crossings);
                }
                if(!fresh)return await FinishSurvey();
                foreach(float ppt in new[]{106f,109f,62f,36f,71f})
                {
                    await CentreOn(centre,ppt);
                    await Frames(20);
                    string trace=roads.PassengerDigest(keys,out active,out missing,out absent);
                    Report($"MAG {ppt:F1} regional={demo.RegionVisible} {trace}");
                    Report("PRINT "+roads.PassengerClearance(keys,out faults));
                    CheckRailDrape(roads);
                    ClearShot("rail-delta-"+Mathf.RoundToInt(ppt));
                    if(ppt==36)await VerifyRailSpin(roads);
                    if(ppt==71 || ppt==109)VerifyTunnelInk(roads);
                    VerifyTrunk();
                    Check(trace==fixture && faults==0,"island service changed with magnification");
                }
                await VerifyEasternTrains(roads,ClearShot);
                var access=demo.CityMaps.Access(5)?.Railway;
                if(access!=null)
                {
                    float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                    RegionalPassengerService.Query(world,out var timetable);
                    for(int minute=0;minute<120;minute++)
                    {
                        double candidate=app.CalendarDay+minute/1440d;
                        if(timetable.CallAt(site.Key,candidate,out _) || timetable.CallAt(site.Key,candidate+3d/1440,out _))continue;
                        app.World.Day+=candidate-app.CalendarDay;
                        break;
                    }
                    await CentreOn(site.Offset(new Vector2((float)access.Crossing.X,(float)access.Crossing.Y)),unit*14);
                    await Frames(40);
                    var live=demo.Streets;
                    Check(live.ServingRail && live.Site.Key==site.Key && !live.MainlineDwell,"local railway was not activated");
                    Check(!roads.ActiveTunnelInk().Any(),"map tunnel symbols survived in street view");
                    Report("STREET tunnel guides hidden at crossing");
                    CheckRailDrape(roads);
                    var train=live.Railway;
                    var parcels=demo.CityMaps.Access(site.Key).Parcels;
                    Report($"CROSSING half={train.CrossingHalfWidth:F2} platform={train.Platform:F2} buffers={train.West:F2}..{train.East:F2}");
                    ClearShot("rail-delta-crossing");
                    VerifyRailGates(live.Plan.City,parcels);
                    if(site.District!=null)
                        Report(CityStreetRail.VerifyRoadInterlocks(site.Key,live.Plan.City,parcels,
                            outerArterial:false,independentStreets:true));
                    train.Side=train.Platform<0?1:-1;
                    bool shut=false,reopened=false,warning=false;
                    for(int i=0;i<310;i++)
                    {
                        live.Tick(nav,demo.CityMaps,site,Mathf.PI*2/world.Map.Width,.1f,live.Town,.1f);
                        if(!warning && train.GateClosed>.32f && train.GateClosed<.75f)
                        {
                            ClearShot("rail-delta-closing");warning=true;
                        }
                        if(!shut && train.OnCrossing && Mathf.Abs(train.Centre)<4)
                        {
                            Check(train.Warning && train.GateClosed>=.98f,"unprotected train in traffic");
                            ClearShot("rail-delta-train");shut=true;
                        }
                        if(shut && !train.Warning && train.GateClosed<=0)
                        {
                            if(site.District!=null)
                            {
                                var other=train.Crossings.FirstOrDefault(g=>Mathf.Abs(g.At)>.25f && g.OnDeck(train.Centre));
                                Check(other!=null && other.Equipped && other.Closed>=.98f && other.Warning &&
                                    train.Crossing(train.Point(other.At),.65f) && train.Crossing(train.Point(other.At),3.5f),
                                    "station released an occupied outer railway crossing");
                                Report($"LIVE OUTER at={other.At:F2}m deck={other.First:F2}..{other.Last:F2} "+
                                    $"arm={other.Closed:F2} station-arm={train.GateClosed:F2} warning={other.Warning}");
                            }
                            ClearShot("rail-delta-open");reopened=true;break;
                        }
                    }
                    Report($"LIVE GATES warning={warning} down={shut} reopened={reopened}, centre={train.Centre:F2}, speed={train.Speed:F2}, gate={train.GateClosed:F2}");
                    Check(warning && shut && reopened,"missing road barrier sequence");
                    await CentreOn(centre,71);
                    await Frames(35);
                    string back=roads.PassengerDigest(keys,out _,out _,out _);
                    Report("BACK "+back);
                    Check(back==fixture,"returning from the gate displaced the island railway");
                }
                return await FinishSurvey();
                }
                finally {clouds.SetValueWithoutNotify(old);}
            }
            var first=await Survey(true);
            var loaded=await Survey(false);
            Check(first==loaded,"reloading the same campaign moved a surveyed railway or a crossing");
            CityMapLayer.PreviewEra=-1;
            Report("REOPEN island rail geometry stable");
            await CheckLiveIsland(slot,keys,centre);
        }

        // A real research advance preserves a different street history
        // from a forced era preview, even when the cities have equal eras.
        static async Task CheckLiveIsland(string slot,int[] keys,PlanetLocation centre)
        {
            await RestoreCampaign(slot,false);
            site=demo.FindSiteForCity(53);
            var culture=TechnologySystem.GetCultureOf(site.City);
            TechnologySystem.ForceResearchAll(culture);
            CityMapLayer.PreviewEra=5;
            try
            {
                await CentreOn(site.Location,84);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"live timetable",120);
                await Wait(()=>keys.All(k=>demo.CityMaps?.Access(k)?.Railway!=null),"live island platforms",140);
                // Six towns share four high-detail slots. Record each real
                // survey on its first complete frame. A farm can evict it
                // before the thirty-frame camera settle has finished.
                var observed=new Dictionary<int,CityViewResult>();
                await Wait(()=>
                {
                    foreach(int k in keys)
                        if(demo.CityMaps.HasNear(k) && demo.CityMaps.StreetPlan(k) is {Era:5} view)
                            observed[k]=view;
                    return observed.Count==keys.Length;
                },"three live island maps",140);
                await Frames(30);
                var roads=demo.Roads;
                var live=Directory.CreateDirectory(Path.Combine(Folder,"live")).FullName;
                foreach(int k in keys)
                {
                    var stop=demo.CityMaps.Access(k).Railway;
                    Report($"LIVE #{k} at={stop.Stop.X:R},{stop.Stop.Y:R} axis={stop.Axis.X:R},{stop.Axis.Y:R} "+
                        $"reach={stop.NegativeReach:F2}/{stop.PositiveReach:F2} ends={stop.NegativeTerminus}/{stop.PositiveTerminus}");
                    var actual=demo.CityMaps.StreetPlan(k)??observed[k];
                    Check(actual.Era==5 && actual.City.PassengerTerminal!=null &&
                        (actual.City.PassengerTerminal.Stop-stop.Stop).Length<.01,"stale live island plan "+k);
                    WriteCase(demo.FindSiteForCity(k),actual,live);
                    Report($"LIVE #{k} era={actual.Era} pop={actual.Population} graph={actual.City.Graph.Encode().Length} stop={actual.City.Station}");
                }
                if(site.District!=null)
                {
                    // At district scale the far platform lies outside the
                    // viewport when centred on the terminus. Retain both
                    // views and measure all three signs at the same zoom.
                    Shot("rail-delta-live-terminal");
                    await CentreOn(centre,84);
                    await Frames(30);
                }
                if(site.District!=null)VerifyTunnelInk(roads,"rail-delta-live");
                else Shot("rail-delta-live");
                Report("LIVE "+roads.PassengerDigest(keys,out int active,out int absent,out int missing));
                Report("LIVE PRINT "+roads.PassengerClearance(keys,out int faults,35,observed));
                CheckRailDrape(roads);
                if(site.District!=null)CheckTunnelEntries(roads,keys);
                float a=roads.SharedRailCells(28,53,5,out var offsetA);
                float b=roads.SharedRailCells(5,53,28,out var offsetB);
                Report($"LIVE SWITCH #5={a:F2} #28={b:F2} cells, maximum offset={Math.Max(offsetA,offsetB):F6}");
                Check(active==3 && absent==0 && missing==0 && faults==0,"live island lost a stop or rail clearance");
                // The through station diverges just beyond the platform.
                // At the terminal both trains must first round the same
                // bend; splitting on the platform crosses the sibling again.
                if(site.District!=null)VerifyDistrictTrunks(roads,true);
                else Check(a>=.24 && a<1.25 && b>=1.4 && b<2.5,"live junction failed to share and diverge beyond the platform");
                await VerifyLiveUnderpass(roads);
                await VerifyStationReprint(roads);
                if(site.District!=null)await VerifyLivePortalViews(roads,centre);
            }
            finally {CityMapLayer.PreviewEra=-1;}
        }

        static void CheckSharedRailInk()
        {
            var ink=new PassengerInk();
            var a=Vector3.zero;var b=new Vector3(.13f,0,0);var c=b*2;
            Check(ink.Reserve(1,2,5,53,0,a,b) && ink.Reserve(2,3,5,53,0,b,c),
                "original station throat was not plotted");
            var shift=new Vector3(0,0,.022f);
            Check(!ink.Reserve(4,5,28,53,1,c*.76f+shift,c*.24f+shift),
                "differently sampled reverse tunnel painted over an open line");
            Check(ink.Reserve(6,7,28,53,1,b+shift*2,b-shift*2) &&
                ink.Reserve(8,9,28,53,1,a+shift*4,b+shift*4),
                "a true crossing or parallel track was hidden");
            ink.Clear();
            Check(ink.Reserve(4,5,28,53,1,c*.76f+shift,c*.24f+shift),
                "a retired line kept its ink reservation");
            float cell=(float)(2*Math.PI/app.World.Width);
            PlanetLocation P(double x,double y=0)=>new PlanetLocation(x*cell,y*cell);
            TownMapRoad Guide(params PlanetLocation[] p)=>new TownMapRoad(null,app.World,p,cell,.034f);
            using var guide=Guide(P(0),P(3));
            using var reverse=Guide(P(3.15),P(.09));
            using var second=Guide(P(.1,.08),P(3.1,.08));
            using var split=Guide(P(0),P(.6),P(1.5,.34),P(2.4),P(3));
            Check(ink.ReserveGuide(5,53,guide) && !ink.ReserveGuide(53,28,reverse) &&
                ink.ReserveGuide(11,53,second) && ink.ReserveGuide(4,53,split),
                "one-row portal drift duplicated a guide or a different tunnel was erased");
            ink.Clear();
            Check(ink.ReserveGuide(53,28,reverse),"a retired line kept its tunnel guide");
            if(TownSiteCatalog.DistrictScale(app.World))
            {
                float ratio=RegionalPassengerService.RailScale(app.World);
                ink.Clear(ratio);
                Check(ink.Reserve(1,2,5,53,0,a,b) && !ink.Reserve(4,5,28,53,1,b+shift*ratio,a+shift*ratio) &&
                    ink.Reserve(8,9,28,53,1,a+shift,b+shift),"metric adjacent line or actual shared segment lost");
            }
            Report("SHARED open track before tunnel; reverse unequal sampling, portal drift, crossing, parallel line, diverging tunnels and release OK");
        }

        static void VerifyRailGates(CityGrowth city,CityParcelIndex lots)
        {
            foreach(float step in new[]{.08f,.16f})
            {
                var train=new CityStreetRail(city,lots);
                Check(train.CrossingHalfWidth>0 && train.Active,"public crossing without an operable arm");
                train.Side=train.Platform<0?1:-1;
                int warnings=0,openings=0,samples=0,halted=0;
                bool obstructed=true;
                for(int i=0;i<Mathf.CeilToInt(124/step);i++)
                {
                    float previous=train.GateClosed;
                    bool prior=train.Warning;
                    if(!train.AwaitBarrier)train.Advance(step);
                    else if(obstructed && ++halted>=8)obstructed=false;
                    train.SignalCrossing(step,obstructed);
                    if(!prior && train.Warning)
                    {
                        warnings++;
                        Check(train.GateClosed==0,"gate lowered without first warning traffic");
                    }
                    if(previous>0 && train.GateClosed==0)openings++;
                    Check(Mathf.Abs(previous-train.GateClosed)<=step*.67f,"barrier skipped a movement frame");
                    if(!train.OnCrossing)continue;
                    samples++;
                    Check(train.Warning && train.GateClosed>=.98f && train.Crossing(train.Origin,.4f),
                        "traffic released under a train");
                }
                Report($"INTERLOCK dt={step:F2}s mobile obstruction held={halted} warnings={warnings} protected-ticks={samples} openings={openings}");
                Check(halted>=8 && warnings>=2 && openings>=2 && samples>20,"railway interlock did not recover");
            }
        }

        static void VerifyPlatformWalks()
        {
            int sampled=0,threshold=0;
            foreach(bool modern in new[]{true,false})
            foreach(bool boarding in new[]{true,false})
            for(int tick=0;tick<=420;tick++)
            {
                float elapsed=tick/60f;
                for(int i=0;i<(modern?7:4);i++)
                {
                    var walk=new CityStreetRail.PlatformWalk(modern,boarding,i,elapsed);
                    if(!walk.Visible)continue;
                    sampled++;
                    if(walk.Feet.x> -1.89f)
                    {
                        threshold++;
                        Check(Mathf.Abs(Mathf.Abs(walk.Feet.z)-CityStreetRail.DoorOffset)<.001f &&
                            (modern || walk.Feet.z<0) && walk.Exposure==0 && elapsed>=1 && elapsed<=6,
                            "passenger missed the open door, boarded a locomotive or crossed with an open umbrella");
                    }
                    for(int j=0;j<i;j++)
                    {
                        var other=new CityStreetRail.PlatformWalk(modern,boarding,j,elapsed);
                        if(other.Visible)Check((walk.Feet-other.Feet).sqrMagnitude>.57f,
                            "passenger queues overlap");
                    }
                }
            }
            Check(threshold>100,"no passenger crossed the boarding threshold");
            Report($"PLATFORM WALKS steam/electric, boarding/alighting, samples={sampled}, threshold={threshold}");
        }

        static async Task CheckIntercityRail()
        {
            app.SetFieldSaveTestPause(true);
            VerifyPlatformWalks();
            CheckSharedRailInk();
            var world=demo.Empire;
            var roads=demo.Roads;
            CityMapLayer.PreviewEra=5;
            bool Ready()=>RegionalPassengerService.Query(world,out _);
            await Wait(Ready,"continental passenger survey",120);
            RegionalPassengerService.Query(world,out var book);
            var border=book.Links.Where(x=>x.International).OrderByDescending(x=>x.Kilometres).ToList();
            Report($"RAIL actual-cities={world.Cities.Count} serving={book.Stations.Count} hubs={book.Stations.Count(s=>s.Hub)} sections={book.Links.Count} cross-border={border.Count} map={world.Map.Width}");
            Check(book.Links.Count>0 && border.Count>0,"no international passenger link in this campaign");
            var board=new List<IntercityRailRun>();
            void Seek(double day) => app.World.Day+=day-app.CalendarDay;
            bool captured=false;
            foreach(var line in border.Take(6))
            {
                var a=demo.FindSiteForCity(line.A);
                var b=demo.FindSiteForCity(line.B);
                if(a==null || b==null || a.Scale<=0 || b.Scale<=0)continue;
                var run=book.Journey(line.A,line.B,app.CalendarDay)?.Legs[0]??default;
                if(run.Link!=line)
                {
                    book.Departures(line.A,app.CalendarDay,board,80);
                    run=board.FirstOrDefault(s=>s.Link==line);
                }
                if(run.Link==null)continue;
                foreach(float fraction in new[]{.5f,.32f,.72f})
                {
                    Seek(run.DepartureDay+fraction*(run.ArrivalDay-run.DepartureDay));
                    int tile=line.Tiles[(int)Math.Round((line.Tiles.Count-1)*fraction)];
                    var focus=PlanetCoordinateSystem.FromMapUV((tile%world.Map.Width+.5)/world.Map.Width,
                        (tile/world.Map.Width+.5)/world.Map.Height);
                    // The 512-wide globe reaches its flat regional transport
                    // mode at ~65px/tile in the 1600x900 acceptance camera.
                    await CentreOn(focus,Mathf.Max(78,nav.ReturnPixelsPerTile*1.1f));
                    await Wait(()=>roads.PassengerNetwork!=null,"map render after survey",75);
                    await Wait(()=>roads.RegionalRailways>0,"map after timetable resurvey",105);
                    await Frames(28);
                    Report($"CORRIDOR {a.Name}#{a.Key} to {b.Name}#{b.Key}, {line.Kilometres:F1}km, {line.DailyPairs} pairs; projected={roads.RegionalRailways} trains={roads.RegionalTrains} stopped={roads.StoppedTrains} covered={roads.CoveredRailSpans} detours={roads.RailDetours} day={nav.PassengerDay:F6} regional={demo.RegionVisible} zoom={nav.PixelsPerTile:F1}/{nav.CityMetresPerTile:F1}");
                    if(!roads.PassengerCameraHit(cam,line.A,line.B,out var observed,out var pick,out var here,run))
                    {
                        if(fraction==.5f)Shot("rail-find-"+line.A+"-"+line.B);
                        continue;
                    }
                    Check(roads.TryInspectRoadEntity(cam,pick,out var text) && text.Contains("国际客运") &&
                        text.Contains(RegionalPassengerService.Number(observed)),"cannot inspect a real train");
                    Report("TRAIN "+text);
                    var samples=new double[72];
                    for(int k=0;k<samples.Length;k++){await Frames(1);samples[k]=roads.PassengerFrameMs;}
                    Array.Sort(samples);
                    Report($"Passenger CPU only warm median={samples[36]:F3}ms, P95={samples[68]:F3}ms, max={samples.Last():F3}ms");
                    if(!roads.PassengerCameraHit(cam,line.A,line.B,out observed,out pick,out here,run))
                    {
                        Report($"AFTER SURVEY day={nav.PassengerDay:F6} published={roads.PassengerNetwork!=null} routes={roads.RegionalRailways} trains={roads.RegionalTrains}, stops={roads.StoppedTrains} masked={roads.CoveredRailSpans}");
                        Shot("rail-replanning");
                        continue;
                    }
                    Report("ANCHOR " + roads.PassengerAnchors(observed,here));
                    Shot("rail-international");
                    double frozen=nav.PassengerDay;
                    await Frames(10);
                    bool same=roads.PassengerCameraHit(cam,line.A,line.B,out var paused,out _,out var held,observed);
                    Report("HELD "+roads.PassengerAnchors(paused,held));
                    Report($"PAUSED visible={same} dt={nav.PassengerDay-frozen:E3} progress={paused.Progress-observed.Progress:E3} displacement={TownRoadNetwork.Separation(here,held):E4} pos={pick.x:F1}/{pick.y:F1} framePPM={nav.PixelsPerTile/Mathf.Max(1,nav.CityMetresPerTile):F3}");
                    Check(same && paused.DepartureDay==observed.DepartureDay && Math.Abs(paused.Progress-observed.Progress)<1e-5f &&
                        TownRoadNetwork.Separation(here,held)<2e-6,"calendar pause did not hold the same train in place");
                    Seek(nav.PassengerDay+.043*(observed.ArrivalDay-observed.DepartureDay));
                    await Frames(12);
                    Check(roads.PassengerCameraHit(cam,line.A,line.B,out var later,out _,out var moved,observed) &&
                        later.Progress>observed.Progress && TownRoadNetwork.Separation(here,moved)>1e-5,
                        "regional train did not follow the calendar");
                    Shot("rail-international-later");
                    Report($"CALENDAR {observed.Progress:F4} -> {later.Progress:F4}, displacement={TownRoadNetwork.Separation(here,moved)*6371:F2}km");
                    captured=true;
                    break;
                }
                if(captured)break;
            }
            Check(captured,"could not observe a projected international train");
            await IntercityDistrictMap();
            await IntercityDirectory();
            await IntercityPlatform();
            CityMapLayer.PreviewEra=-1;
            await Frames(12);
            Check(roads.RegionalTrains==0 && roads.RegionalRailways==0 && !demo.Streets.MainlineDwell,
                "future rail leaked into the actual opening era");
            Report("LIVE early campaign has no future infrastructure");
        }

        static async Task IntercityDistrictMap()
        {
            var world=demo.Empire;
            var roads=demo.Roads;
            int Wet(int tile)
            {
                int n=0;
                int u=tile%world.Map.Width,v=tile/world.Map.Width;
                for(int y=Math.Max(0,v-7);y<=Math.Min(v+7,world.Map.Height-1);y++)
                for(int x=u-7;x<=u+7;x++)
                    if(world.Map.Water[world.Map.Index((x+world.Map.Width)%world.Map.Width,y)]!=WaterKind.Land)n++;
                return n;
            }
            await Wait(()=>RegionalPassengerService.Query(world,out _),"map of coastal stops",95);
            RegionalPassengerService.Query(world,out var network);
            int shots=0;
            foreach(var station in network.Stations.OrderByDescending(n=>Wet(n.Tile)).Take(4)
                        .Concat(network.Stations.OrderByDescending(n=>n.Degree).Take(3)))
            {
                int key=station.CityId;
                site=demo.FindSiteForCity(key);
                if(site==null || site.Scale<=0)continue;
                double target=.5-site.Location.Longitude/PlanetCoordinateSystem.Tau;
                app.World.Day+=target+Math.Ceiling(app.CalendarDay-target)-app.CalendarDay;
                float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                await CentreOn(site.Location,Mathf.Max(71,unit*.93f));
                bool Pending(int id)
                {
                    var stop=demo.FindSiteForCity(id);
                    return stop!=null && nav.InPassengerWindow(stop.Location) && demo.CityMaps?.Access(id)?.Era!=5;
                }
                for(int k=0;k<450;k++)
                {
                    await Frames(1);
                    roads.VerifyPassengerSeats(nav);
                    if(demo.CityMaps?.StreetPlan(key)?.Era==5 && !station.Services.Any(s=>Pending(s.Other(key))))break;
                }
                await Frames(20);
                roads.VerifyPassengerSeats(nav);
                var layout=demo.CityMaps?.StreetPlan(key);
                var plan=layout?.City;
                var th=plan?.PassengerTerminal;
                Report($"ISLAND town={key} wet={Wet(station.Tile)} routes={roads.RegionalRailways} masks={roads.CoveredRailSpans} detours={roads.RailDetours} terminal={th!=null} buildings={demo.CityMaps?.Access(key)?.Structures}");
                foreach(string line in roads.PassengerExtents(site))Report(line);
                if(th==null)
                {
                    if(shots==0)Shot("rail-island-diagnostic");
                    continue;
                }
                if(world.Map.NaturalProvinces!=null)
                    foreach(string line in roads.MeasurePassengerBranches(site,station))Report(line);
                double d=CityPoint.Distance(th.Stop,plan.Site.Centre);
                int local=layout.Layout.Lots.SelectMany(l=>l.Buildings).Count(b=>CityPoint.Distance(th.Stop,b.Centre)<110);
                Report($"PLOT oldRadius={plan.OldRadius:F1} station radius={d:F1} approach={th.Offset:F1} hall={th.Hall} square={th.Square} neighbours={local}");
                Report($"BUFFER positive={th.PositiveTerminus}/{th.PositiveReach:F1} negative={th.NegativeTerminus}/{th.NegativeReach:F1}");
                if(station.Degree==1)Check(th.PositiveTerminus!=th.NegativeTerminus &&
                    (th.PositiveTerminus?th.PositiveReach:th.NegativeReach)<88,"long unused terminal spur");
                Check(plan.Station.HasValue && CityPoint.Distance(plan.Station.Value,th.Stop)<.001,"station mismatch on raster");
                Check(local>0,"station placed in an uninhabited field");
                Shot("rail-island-"+key);
                if(++shots>=2)break;
            }
            Report($"REGIONAL verified occupied sites={shots}");
            Check(shots>=2,"could not observe two different coastal station districts");
        }

        static async Task IntercityDirectory()
        {
            await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"station directory",95);
            RegionalPassengerService.Query(demo.Empire,out var network);
            var world=demo.Empire;
            IntercityRailJourney itinerary=null;
            foreach(var a in network.Stations.OrderBy(s=>s.Degree).ThenBy(s=>s.CityId))
            {
                foreach(var b in network.Stations)
                {
                    if(a.RealmId==b.RealmId || a.Services.Any(x=>x.Other(a.CityId)==b.CityId))continue;
                    var candidate=network.Journey(a.CityId,b.CityId,app.CalendarDay);
                    if(candidate?.Transfers<1 || candidate==null)continue;
                    itinerary=candidate;
                    break;
                }
                if(itinerary!=null)break;
            }
            Check(itinerary!=null,"no route with both a border crossing and a transfer");
            site=demo.FindSiteForCity(itinerary.Legs[0].From);
            int destination=itinerary.Legs.Last().To;
            await CentreOn(site.Location,Mathf.PI*2/world.Map.Width/site.Scale*5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                demo.Streets.Plan.Era==5,"open transport district "+site.Key,95);
            var doc=app.GetComponentInChildren<UIDocument>();
            var panel=doc.panelSettings;
            var old=panel.targetTexture;
            bool clears=panel.clearColor;
            var oldColor=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                demo.OpenCityWindow(site,1);
                await Frames(32);
                var ui=doc.rootVisualElement;
                var field=ui.Q<DropdownField>("townRailDestination");
                Report($"BOARD site={site.Key}, shown={demo.CityWindowSite?.Key} visible={demo.RegionVisible} field={field!=null} choices={field?.choices.Count} title={ui.Q<Label>("townRailTitle")?.text}");
                if(field!=null && field.choices.Count==0)
                    await Wait(()=>field.choices.Count>0,"route directory resurvey",105);
                Check(field!=null && field.choices.Count>0,"missing rail destination selector");
                int choice=field.choices.FindIndex(s=>s.EndsWith($"[{destination+1:00}]"));
                Check(choice>=0,"destination not reachable in directory");
                field.index=choice;
                await Frames(18);
                var journey=ui.Q<Label>("townRailJourney");
                Check(journey.text.Contains("换乘") && journey.text.Contains(world.Cities[destination].Name),
                    "transfer board did not resolve the selected destination");
                var scroll=journey.GetFirstAncestorOfType<ScrollView>();
                scroll?.ScrollTo(journey);
                await Frames(8);
                Report("DIRECTORY "+ui.Q<Label>("townRailTitle").text+" | "+journey.text.Replace("\n"," | "));
                FlatPlayViewCapture.SavePng(Path.Combine(Folder,"rail-connections.png"),cam,target);
            }
            finally
            {
                demo.CloseCityWindow();panel.targetTexture=old;
                panel.colorClearValue=oldColor;panel.clearColor=clears;
                target.Release();UnityEngine.Object.Destroy(target);
            }
        }

        static async Task IntercityPlatform()
        {
            var world=demo.Empire;
            var next=new List<IntercityRailRun>();
            await Wait(()=>RegionalPassengerService.Query(world,out _),"station timetable",95);
            RegionalPassengerService.Query(world,out var book);
            foreach(var key in book.Stations.OrderByDescending(s=>s.Degree).ThenBy(s=>s.CityId)
                .Select(s=>s.CityId).Take(12))
            {
                if(!book.TryStation(key,out var station))continue;
                site=demo.FindSiteForCity(key);
                if(site==null || site.Scale<=0)continue;
                float unit=Mathf.PI*2/world.Map.Width/site.Scale;
                await CentreOn(site.Location,unit*3.6f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==5,"open railway city "+key,75);
                var layer=demo.Streets;
                if(!layer.ServingRail){Report("No dry platform "+key);continue;}
                var train=layer.Railway;
                var exact=train.Point(train.Platform);
                var platform=layer.Plan.City.PassengerTerminal;
                var graph=layer.Plan.City.Graph;
                foreach(int sign in new[]{-1,1})
                {
                    if(!((sign<0)?train.WestBuffer:train.EastBuffer))continue;
                    var end=train.Point((sign<0?train.West:train.East)+sign*(CityStreetRail.HalfTrain+1));
                    var p=new CityPoint(end.x,end.y);
                    var clearance=graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).
                        Min(e=>CityGeometry.SegmentDistance(p,graph.PA(e),graph.PB(e),out _)-graph.PavedHalfWidth(e.Class));
                    Report($"TERMINUS city={key} side={sign} block to sidewalk={clearance:F2}m");
                    Check(clearance>1.18,"stop block overlaps a pedestrian or traffic lane");
                }
                double error=platform==null?double.MaxValue:CityPoint.Distance(platform.Stop,new CityPoint(exact.x,exact.y));
                Report($"COHERENCE town={key} hall={train.Hall} square={train.Square} error={error:F5}m");
                Check(error<.01,"street station differs from the 2D train stop");
                var stop=site.Offset(exact);
                await CentreOn(stop,unit*19);
                await Frames(18);
                if(!demo.InStreets || !layer.ServingRail || layer.Site.Key!=key)continue;
                await Wait(()=>RegionalPassengerService.Query(world,out _),"station after zoom",90);
                RegionalPassengerService.Query(world,out book);
                book.Departures(key,app.CalendarDay,next,36);
                foreach(var service in next)
                {
                    double day=service.DepartureDay-2.5/1440;
                    double local=day+station.LocalOffset/1440d;
                    local-=Math.Floor(local);
                    if(local<.26 || local>.76 || !book.CallAt(key,day,out var call) || call.Alighting ||
                        call.Run.DepartureDay!=service.DepartureDay || call.Run.To!=service.To ||
                        book.CallAt(key,service.DepartureDay+1d/1440,out _))continue;
                    app.World.Day+=day-app.CalendarDay;
                    await Frames(30);
                    Report($"PLATFORM {site.Name}#{key} day={app.CalendarDay:F6} citizen clock={layer.Town.GameDay:F6} expected={day:F6}, passenger call={layer.MainlineDwell}, platform open={train.Doors}, pax={train.Passengers}/{service.Passengers}, travellers={layer.InteriorCommuters} cars={layer.CoachesDrawn}");
                    if(!layer.MainlineDwell || layer.InteriorCommuters<=0 || train.Passengers!=service.Passengers)continue;
                    Check(train.Doors && layer.StationVisit.Run.DepartureDay==service.DepartureDay &&
                        layer.CoachesDrawn==2 && train.Centre==train.Platform &&
                        Math.Abs(train.Pause-CityStreetRail.StationDwell*.5f)<.025f,
                        "street platform dwell differs from the city passenger board");
                    Check(train.WestBuffer==train.EastBuffer || train.Side==(train.WestBuffer?1:-1),
                        "a mainline train would depart into a buffer");
                    Shot("rail-boarding");
                    app.World.Day+=service.DepartureDay+1d/1440-app.CalendarDay;
                    await Frames(8);
                    Report($"DEPARTURE world={app.CalendarDay:F7} render={nav.PassengerDay:F7} citizen={layer.Town.GameDay:F7} due={service.DepartureDay:F7} occupied={layer.MainlineDwell} doors={train.Doors}");
                    Check(!layer.MainlineDwell && !train.Doors,"mainline train stayed at the station after departure");
                    return;
                }
            }
            Check(false,"no occupied main-line platform");
        }
    }
}
#endif
