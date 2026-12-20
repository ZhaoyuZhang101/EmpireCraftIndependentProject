using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Survey the last few metres at street resolution. Moving the depiction
        // within its source cell never changes the ownership or the date of harvest.
        internal sealed class WorkSurvey
        {
            internal int Tile, Target, Cover;
            internal double Started;
            internal CityStreetPaths.WorkRoute Route;
            internal bool Tree, Located;
            internal float RootClearance;
            internal int Side=1;
            internal float Inset => (Side-1)*.78f;
            internal Vector2 Middle => Route.Resource+(Route.Resource-Route.Stance)*(Inset/1.11f);
            internal float Radius => Side==3 ? 3.96f : Side==2 ? 2.63f : 1.27f;
            internal PlanetLocation Root;
        }

        readonly Dictionary<int,WorkSurvey> surveys=new();
        readonly Dictionary<(int tile,int slot),PlanetLocation> projectedRoots=new();
        internal int RootRevision {get;private set;}
        internal bool SurveyedTree(int tile,int slot,out PlanetLocation where) =>
            projectedRoots.TryGetValue((tile,slot),out where);
        internal CityStreetPaths.WorkRoute WorkPath(int id) =>
            surveys.TryGetValue(id,out var survey)?survey.Route:null;
        void ClearSurveys()
        {
            surveys.Clear();
        }
        void ForgetPlotLocations()
        {
            workStarts=null;
            projectedRoots.Clear();
            Array.Clear(plots,0,plots.Length);
            RootRevision++;
        }

        // Before the footpaths are ready, one real crew per frame can rule
        // out the start of its search under a roof, street or wall. Never
        // reserve a plot or remember that a position was free: all other
        // obstacles and the first possible position are tested on arrival.
        sealed class WorkStart
        {
            internal CityStreetAccess Access;
            internal TownSite Site;
            internal int Tile,Target,Rows,Points,ResumeAt;
            internal bool Complete;
            internal double Longitude,Latitude;
        }
        WorkStart[] workStarts;
        int workStartFrame=-1;

        WorkStart StartFor(CityStreetAccess access,in GatheringWorkerView job)
        {
            if(workStarts==null || (int)job.Kind>=workStarts.Length)return null;
            var start=workStarts[(int)job.Kind];
            return start!=null && start.Access==access && start.Site==site && start.Tile==job.SourceTile &&
                start.Target==job.Target && start.Longitude==job.SourceLongitude && start.Latitude==job.SourceLatitude
                ? start : null;
        }

        void PrepareWork(CityStreetAccess access,in GatheringWorkerView job,int tick)
        {
            if(workStartFrame==tick || (int)job.Kind>(int)CityWorkKind.Iron)return;
            workStarts??=new WorkStart[(int)CityWorkKind.Iron+1];
            var start=StartFor(access,job);
            if(start==null)
            {
                start=new WorkStart{Access=access,Site=site,Tile=job.SourceTile,Target=job.Target,
                    Longitude=job.SourceLongitude,Latitude=job.SourceLatitude,ResumeAt=tick+workStarts.Length};
                workStarts[(int)job.Kind]=start;
            }
            // Give every crew its original first turn. Then extend only a
            // fully obstructed prefix at steady zoom. Gathering runs before
            // the next street tick, so compare live zoom to the last frame.
            // The first possible point and live exclusions run on arrival.
            else if(start.Complete || tick<start.ResumeAt || !coverageNav ||
                coverageNav.PixelsPerTile!=presentedTileScale)return;
            workStartFrame=tick;
            start.Complete=LocateGround(access,job,null,start) || start.Points>=WorkPointCount;
        }

        bool FarmSpace(Vector2 centre,float pad,CityStreetAccess access,bool staging=false)
        {
            var spot=OnLot(centre);
            if(staging)return !access.Parcels.Blocked(spot,spot,pad) && !SurveyGround(P(spot),pad);
            if(InFold(centre,pad) || access.Parcels.Blocked(spot,spot,pad) || Occupied(P(spot),pad))return false;
            if(yards!=null)
                foreach(var yard in yards)
                    if((yard.Centre-spot).Length<yard.Radius+pad)return false;
            foreach(var plot in plots)
                if(plot!=null && plot.Located && (plot.Middle-centre).sqrMagnitude<Mathf.Pow(pad+plot.Radius+.39f,2))return false;
            foreach(var entry in surveys.Values)
                if(entry.Located && (entry.Route.Resource-centre).sqrMagnitude<(pad+1.46f)*(pad+1.46f))return false;
            var loc=site.Offset(centre);
            if(trees!=null && trees.CourtyardOnRoad(loc,pad*site.Scale))return false;
            var map=site.City.World.Map;
            // Only survey the whole footprint once geometry and rights of way
            // are clear. A farm on one bank must never grow through the other.
            for(int y=-1;y<=1;y++)
            for(int x=-1;x<=1;x++)
            {
                var xy=centre+new Vector2(x,y)*(.7071f*pad);
                var where=site.Offset(xy);
                double u=PlanetCoordinateSystem.MapU(where)*map.Width,v=PlanetCoordinateSystem.MapV(where)*map.Height;
                int tile=FlatScrollMath.Tile(u,v,map.Width,map.Height);
                if(tile<0 || site.City.World.TileCity[tile]!=site.City.Id ||
                    !SettlementGround.DryWorkPoint(map,tile,u,v) || !Town.IsUrbanDrySegment(centre,xy))return false;
            }
            return true;
        }

        // Enclosed courtyards can fit a terrace on several bearings. Start
        // parallel to the nearest public frontage, then favour an open working
        // edge over one hidden behind eaves. The fixed city bearing is independent
        // of the current pan, tilt and date, so rows never rotate on a wheel event.
        (Vector2 direction,int clearance) TerraceFacing(CityStreetAccess access,Vector2 centre,Vector2 outward)
        {
            var graph=plan.City.Graph;
            var spot=OnLot(centre);
            double nearest=26;
            var front=outward;
            foreach(int id in graph.EdgesNear(spot,spot,nearest))
            {
                var e=graph.Edges[id];
                if(e.Class>=StreetClass.Expressway || e.Bridge)continue;
                var a=graph.PA(e);var b=graph.PB(e);
                double d=CityGeometry.SegmentDistance(spot,a,b,out double t);
                if(d>=nearest || d<.01)continue;
                var kerb=CityPoint.Lerp(a,b,t);
                if(access.Parcels.Blocked(spot,kerb,.32) || access.Curtains?.Blocked(spot,kerb,.32)==true)continue;
                nearest=d;
                var v=(spot-kerb).Normalized;
                front=new Vector2((float)v.X,(float)v.Y);
            }
            int best=-1;
            var chosen=front;
            for(int k=0;k<8;k++)
            {
                float angle=((k+1)/2)*(k%2==0?-.7853982f:.7853982f);
                var dir=front*Mathf.Cos(angle)+new Vector2(-front.y,front.x)*Mathf.Sin(angle);
                var along=new Vector2(dir.y,-dir.x);
                var edge=centre-1.89f*dir;
                int score=0;
                for(int i=-1;i<=1;i++)
                {
                    var pos=edge+along*(i*.97f);
                    var here=OnLot(pos);
                    if(!access.Parcels.Blocked(here,OnLot(pos-SightAhead*9),.42))score+=4;
                    else if(!access.Parcels.Blocked(here,OnLot(pos-SightAhead*5),.38))score++;
                }
                if(score<=best)continue;
                best=score;
                chosen=dir;
                if(score==12)break;
            }
            return (chosen,best);
        }

        bool LocateRows(CityStreetAccess access,Vector2 source,int target,WorkSurvey work,WorkStart start)
        {
            // Try the 3x3 field, then a 2x2 terrace in the same catchment.
            // Each pass reserves the complete planted footprint and the front
            // row of moving workers. Only then fall back to a kitchen garden.
            const int candidates=138;
            bool staging=work==null;
            int clearance=-1;
            for(int n=start?.Rows??0;n<2*candidates;n++)
            {
                int i=n%candidates;
                int side=n<candidates ? 3 : 2;
                float a=i*2.3999632f+target*.65f;
                var centre=source+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(1.9f*Mathf.Sqrt(i));
                if(!FarmSpace(centre,side==3 ? 4.13f : 2.7f,access,staging))
                {
                    if(staging)start.Rows++;
                    continue;
                }
                if(staging)return true;
                var outward=centre.sqrMagnitude<1 ? Vector2.up : centre.normalized;
                int score=12;
                if(side==2)(outward,score)=TerraceFacing(access,centre,outward);
                if(score<=clearance)continue;
                clearance=score;
                work.Side=side;
                work.Route.Resource=centre-work.Inset*outward;
                work.Route.Stance=work.Route.Resource-1.11f*outward;
                if(score==12)break;
            }
            if(clearance<0)return false;
            work.Root=site.Offset(work.Route.Resource);
            RootRevision++;
            return true;
        }

        // The source and sixteen rings of 5, 10, ... 80 points.
        const int WorkPointCount=1+5*16*17/2;
        bool LocateGround(CityStreetAccess access,GatheringWorkerView job,WorkSurvey work,WorkStart start=null)
        {
            var original=new PlanetLocation(job.SourceLongitude,job.SourceLatitude);
            var source=site.LocalMetres(original);
            var map=site.City.World.Map;
            bool tree=job.Kind is CityWorkKind.Fruit or CityWorkKind.Wood;
            bool field=job.Kind==CityWorkKind.Grain;
            bool staging=work==null;
            if(!staging)
            {
                work.Tree=tree;
                start=StartFor(access,job);
            }
            if(field && LocateRows(access,source,job.Target,work,start))return true;
            float pad=tree?.74f:field?1.24f:.97f;
            float timberHeight=0;
            if(tree && FlatPhysicalTrees.TryGet(map,job.SourceTile,job.Target,out var stem))
            {
                // The renderer reserves a wider root disc for tropical
                // buttresses. A position too small for that species leaves
                // the worker chopping thin air even though the path fits.
                timberHeight=stem.HeightMetres;
                pad=Mathf.Max(pad,.105f+timberHeight*FlatTreePresenter.StreetRootRatio(stem.Species,stem.IsStump));
            }
            if(!staging && tree)work.RootClearance=pad;
            // Reserve a work face as well as a root. At the steepest street
            // angle a legal stance in a narrow yard can be completely behind
            // the next roof. Use the fixed street bearing, never the current
            // camera, so a zoom does not move an established work site.
            bool sheltered=false;
            bool Try(Vector2 pos)
            {
                var spot=new CityPoint(pos.x,pos.y);
                if(staging)
                {
                    if(!access.Parcels.Blocked(spot,spot,pad) && !SurveyGround(P(spot),pad))return true;
                    start.Points++;
                    return false;
                }
                if(InFold(pos,pad) || access.Parcels.Blocked(spot,spot,pad))return false;
                var root=new Vector3(pos.x,.035f,pos.y);
                var loc=site.Offset(pos);
                if(tree ? !CanRoot(loc,root,pad,timberHeight) : Occupied(root,pad))return false;
                if(trees!=null && trees.CourtyardOnRoad(loc,pad*site.Scale))return false;
                double x=PlanetCoordinateSystem.MapU(loc)*map.Width,y=PlanetCoordinateSystem.MapV(loc)*map.Height;
                int t=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                if(t<0 || (tree && job.SourceTile!=t) || site.City.World.TileCity[t]!=site.City.Id ||
                    !SettlementGround.DryWorkPoint(map,t,x,y))return false;
                foreach(var entry in surveys.Values)
                    if(entry!=work && entry.Located && (entry.Route.Resource-pos).sqrMagnitude<7.84f)return false;
                foreach(var plot in plots)
                    if(plot!=null && plot!=work && plot.Located && (plot.Middle-pos).sqrMagnitude<Mathf.Pow(plot.Radius+pad+.23f,2))return false;
                if(yards!=null)
                    foreach(var yard in yards)
                        if((yard.Centre-spot).Length<yard.Radius+pad*.85)return false;
                for(int n=0;n<8;n++)
                {
                    float angle=((n+1)/2)*(n%2==0?-.7853982f:.7853982f);
                    var side=new Vector2(Mathf.Sin(angle),-Mathf.Cos(angle));
                    var stand=pos+side*(field?1.11f:tree?Mathf.Max(.932f,pad+.19f):.971f);
                    var a=new CityPoint(stand.x,stand.y);
                    if(access.Parcels.Blocked(a,spot,.39) || Town.SampleUrbanTerrain(stand)!=UrbanTerrainKind.DryFlat)continue;
                    bool exposed=!tree || (Vector2.Dot(side,SightAhead)<-.15f &&
                        !access.Parcels.Blocked(a,OnLot(stand-SightAhead*12),.52));
                    // In a dense quarter a legally reachable work point still
                    // takes precedence over dropping the trip altogether.
                    if(exposed || !sheltered)
                    {
                        work.Route.Stance=stand;
                        work.Route.Resource=pos;
                        work.Root=loc;
                        if(exposed)return true;
                        sheltered=true;
                    }
                }
                return false;
            }
            if(!staging && tree && projectedRoots.TryGetValue((job.SourceTile,job.Target),out var previous) &&
                Try(site.LocalMetres(previous)))return true;
            int skipped=start?.Points??0;
            if(skipped==0 && Try(source))return true;
            // Search rings at most 24 metres from a masked source. The number
            // of probes is capped per trip and results survive camera movement.
            // A direct jump or a partial survey finishes the exact remaining
            // rings synchronously. Never remember a free point or a route.
            int end=staging ? (skipped==0 ? 51 : skipped+96) : WorkPointCount;
            int probe=0;
            for(int ring=1;ring<=16;ring++)
            {
                int count=5*ring;
                for(int n=0;n<count;n++)
                {
                    if(++probe<skipped)continue;
                    if(probe>=end)return false;
                    float angle=(n+.37f*ring)*(2f*Mathf.PI/count);
                    if(Try(source+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(ring*1.5f)))return true;
                }
            }
            return sheltered;
        }

        internal bool GroundTrip(TownSite source,ref GatheringWorkerView job,double day,out float face)
        {
            face=0;
            if(!Visible || source.Key!=site.Key || job.Kind==CityWorkKind.Fish)return false;
            if(routes==null)
            {
                if(Town!=null && frame.PixelsPerMetre>=2.15f && frame.PixelsPerMetre<2.75f &&
                    Roads?.StreetMaps?.Access(site.Key) is {Pioneer:false} published)
                    PrepareWork(published,job,Time.frameCount);
                return false;
            }
            if(!FlatHarvestResources.TryGetExisting(site.City.World.Map,out var stock) ||
                !stock.GatheringTrips.TryGetValue(job.Id,out var trip))return false;
            int rev=trees?.CourtyardRoadVersion??0;
            if(!surveys.TryGetValue(job.Id,out var survey) || survey.Tile!=job.SourceTile ||
                survey.Target!=job.Target || survey.Started!=trip.Started ||
                (survey.Cover!=rev && survey.Located && survey.Tree &&
                    trees!=null && trees.CourtyardOnRoad(survey.Root,survey.RootClearance*site.Scale)))
            {
                var access=Roads.StreetMaps?.Access(site.Key);
                if(access==null || access.Pioneer)return false;
                survey=new WorkSurvey{Tile=job.SourceTile,Target=job.Target,Started=trip.Started,Cover=rev,
                    Route=new CityStreetPaths.WorkRoute()};
                surveys[job.Id]=survey;
                if(job.Kind==CityWorkKind.Grain && (uint)job.Target<plots.Length && plots[job.Target]?.Located==true)
                {
                    var bed=plots[job.Target];
                    survey.Side=bed.Side;
                    survey.Route.Stance=bed.Route.Stance;
                    survey.Route.Resource=bed.Route.Resource;
                    survey.Root=bed.Root;
                    survey.Located=true;
                }
                else survey.Located=LocateGround(access,job,survey);
                if(survey.Located && job.Kind==CityWorkKind.Grain && (uint)job.Target<plots.Length)
                    plots[job.Target]=survey;
                if(survey.Located)
                {
                    if(survey.Tree)
                    {
                        projectedRoots[(job.SourceTile,job.Target)]=survey.Root;
                        RootRevision++;
                    }
                    var home=site.LocalMetres(new PlanetLocation(job.HomeLongitude,job.HomeLatitude));
                    if(!routes.WorkTo(access,survey.Route,home,(int)job.Kind,SealedByWall))survey.Route.Complete=true;
                }
            }
            // Other districts also publish revisions as they enter the view.
            // Keep this route until one of its own locations actually changes.
            survey.Cover=rev;
            if(!survey.Located)return false;
            var route=survey.Route;
            var direction=route.Resource-route.Stance;
            var pos=route.Stance;
            if(route.Length>.01f)
            {
                // Spend the reserved shift walking the surveyed street length.
                // Warehouse accounting still advances on its original tick.
                double seconds=FlatSolarClock.SecondsPerDayAtNormalSpeed;
                double arrive=Math.Min(trip.WorkDay,trip.Started+route.Length/(CityGatheringSites.WalkingMetresPerSecond*seconds));
                double finish=Math.Ceiling(trip.ReturnDay);
                double depart=Math.Max(Math.Ceiling(trip.FetchDay),finish-route.Length/(CityGatheringSites.HaulingMetresPerSecond*seconds));
                if(day<arrive && !trip.Fetched)
                {
                    job.Phase=WorkPhase.Outbound;
                    job.JourneyFraction=Math.Clamp((day-trip.Started)/Math.Max(.00001,arrive-trip.Started),0,1);
                    pos=route.Sample((float)job.JourneyFraction,out direction);
                }
                else if(trip.Fetched && day>=depart)
                {
                    job.Phase=WorkPhase.Returning;
                    job.JourneyFraction=Math.Clamp((finish-day)/Math.Max(.00001,finish-depart),0,1);
                    pos=route.Sample((float)job.JourneyFraction,out direction);
                    direction=-direction;
                }
                else
                {
                    job.Phase=trip.Fetched?WorkPhase.Packing:WorkPhase.Working;
                    job.WorkFraction=Math.Clamp((day-arrive)/Math.Max(.001,trip.FetchDay-arrive),0,1);
                }
                var restore=site.Offset(route.Dock);
                job.HomeLongitude=restore.Longitude;
                job.HomeLatitude=restore.Latitude;
            }
            else if(job.Phase is WorkPhase.Outbound or WorkPhase.Returning)return false;
            if(survey.Side>1 && job.Phase==WorkPhase.Working)
            {
                var side=new Vector2(direction.y,-direction.x).normalized;
                pos+=side*((survey.Side-1)*.97f*Mathf.Sin(2*Mathf.PI*(float)job.WorkFraction));
            }
            face=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
            var where=site.Offset(pos);
            job.SourceLongitude=survey.Root.Longitude;
            job.SourceLatitude=survey.Root.Latitude;
            job.Longitude=where.Longitude;
            job.Latitude=where.Latitude;
            return true;
        }
    }
}
