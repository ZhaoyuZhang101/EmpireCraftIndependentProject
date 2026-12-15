using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal sealed class HouseholdView
        {
            internal HouseholdJourney Trip;
            internal int[] Trail;
            internal Link Highway;
            internal CityStreetPaths.JourneyWalk Origin,Destination;
            internal float FootHeight;
            internal HanTownVillager Leader;
            internal string Caption;
            internal Person Record;
            internal TownCrowdResident Traveller;
            internal PlanetLocation Location;
            internal Vector2 Pixel;
            internal float Heading;
            internal bool Drawn,Active,Nearby,OnStreet;
        }

        readonly List<HouseholdJourney> manifest=new List<HouseholdJourney>();
        readonly Dictionary<int,HouseholdView> households=new Dictionary<int,HouseholdView>();
        readonly List<int> removeJourney=new List<int>();
        int lastLives=-1,lastBed=-1,lastWays=-1;
        internal int VisibleHouseholds {get; private set;}
        int nearbyHouseholds,trackedGuide=-1;
        bool walkingHouseholds;

        internal double CurrentMapMonth(EmpireWorld world,double day)
        {
            var driver=EmpireCoreDriver.Instance;
            return driver && driver.Runner?.World==world ? driver.Runner.MapMonth(day) : world.Month;
        }

        void RefreshHouseholds(EmpireWorld w)
        {
            if(w==null || (lastLives==w.Lives.Revision && lastBed==map.EffectiveTerrainRevision &&
                lastWays==map.TileRevision))return;
            bool changed=lastBed!=map.EffectiveTerrainRevision || lastWays!=map.TileRevision;
            lastLives=w.Lives.Revision; lastBed=map.EffectiveTerrainRevision; lastWays=map.TileRevision;
            foreach(var view in households.Values)view.Active=false;
            w.Lives.CollectJourneys(manifest);
            foreach(var trip in manifest)
            {
                var person=w.PersonByKey(trip.Leader);
                var from=w.CityByKey(trip.From);
                var to=w.CityByKey(trip.To);
                if(person==null || from==null || to==null || person.City!=from)continue;
                if(!households.TryGetValue(trip.Leader,out var view))
                    households.Add(trip.Leader,view=new HouseholdView());
                var old=view.Trip;
                view.Active=true;
                view.Record=person;
                if(changed || view.Trail==null || old.From!=trip.From || old.To!=trip.To || old.Departure!=trip.Departure)
                {
                    // A completed town-to-town link already knows its approach
                    // to both gates. Otherwise walk the same four-way terrain
                    // path as the migration simulation, including funded bridges.
                    view.Trail=w.Lives.Route(from,to);
                    view.Origin=view.Destination=null;
                }
                view.Trip=trip;
                var life=w.Lives.For(person);
                string kind=life.Wandering ? "游历" : "迁居";
                view.Caption=person.Name+" · "+trip.Count+"人\n"+kind+" · 赴"+to.Name;
            }
            removeJourney.Clear();
            foreach(var pair in households)if(!pair.Value.Active)removeJourney.Add(pair.Key);
            foreach(int key in removeJourney)
            {
                ReleaseJourney(households[key]);
                households.Remove(key);
            }
        }

        void PrepareFirstBlock(HouseholdView view,TownSite district,bool departing,float part,
            ref CityStreetPaths.JourneyWalk leg)
        {
            if(district==null || part>=.12f ||
                district.Key!=(departing?view.Trip.From:view.Trip.To) || district.Scale<=0)return;
            var access=StreetMaps?.Access(district.Key);
            if(access==null || access.Era<4 || access.Pioneer ||
                leg!=null && leg.Map==access && TownDemoView.SameGround(district,leg.Town))return;
            var host=SettlementOf?.Invoke(district);
            if(host==null || host.UnderSiegeBlockade)return;
            var start=district.LocalMetres(JourneyLine(view,departing?0:1,out _));
            float edge=Mathf.Min(.12f,1f/(view.Trail.Length-1));
            float run=edge;
            var next=district.LocalMetres(JourneyLine(view,departing?edge:1-edge,out _));
            var at=next;
            float length=Vector2.Distance(start,at);
            if(length>18)
            {
                run*=18/length;
                at=district.LocalMetres(JourneyLine(view,departing?run:1-run,out _));
            }
            if(run<=part || length<5)return;
            leg=new CityStreetPaths.JourneyWalk(district,access,null);
            leg.First=CityStreetPaths.LocateStart(access,host,start,at,run);
            // A dense block may cover both the centre and the first 18 m of
            // the terrain line. Try the next opening on this same tile edge.
            if(leg.First.Turn<=0 && run<edge)
                leg.First=CityStreetPaths.LocateStart(access,host,start,next,edge,12);
        }

        bool SampleJourney(HouseholdView view,float progress,out PlanetLocation location,out float yaw,
            TownSite district=null)
        {
            yaw=0;
            location=default;
            var path=view.Trail;
            if(path==null || path.Length<2)return false;
            progress=Mathf.Clamp01(progress);
            // The survey or a funded construction may complete after departure.
            projected.TryGetValue(Pair(view.Trip.From,view.Trip.To),out var link);
            if(link!=null && (!link.Open || !link.Road.HasPath))link=null;
            if(link!=view.Highway)
            {
                view.Highway=link;
                view.Origin=view.Destination=null;
            }
            bool departing=progress<=.5f;
            ref var side=ref (departing?ref view.Origin:ref view.Destination);
            int key=departing ? view.Trip.From : view.Trip.To;
            float part=departing?progress:1-progress;
            PrepareFirstBlock(view,district,departing,part,ref side);
            if(StreetView?.Visible==true && StreetView.Site.Key==key)
                StreetView.ApproachWalk(this,view,departing,progress,ref side);
            view.FootHeight=.061f;
            if(side?.Route!=null && part<side.Fraction)
            {
                float metres=side.Metres(part);
                side.Route.SampleLocal(metres,0,out var pos,out var along,out _);
                location=side.Town.Offset(pos);
                if(!departing)along=-along;
                yaw=Mathf.Atan2(along.x,along.y)*Mathf.Rad2Deg;
                view.FootHeight=side.Route.SurfaceHeight(metres);
                return true;
            }
            if(side!=null && side.Route==null && side.First.Sample(part,out var start,out var heading))
            {
                location=side.Town.Offset(start);
                if(!departing)heading=-heading;
                yaw=Mathf.Atan2(heading.x,heading.y)*Mathf.Rad2Deg;
                view.FootHeight=.104f;
                return true;
            }
            location=JourneyLine(view,progress,out yaw);
            return true;
        }

        internal PlanetLocation JourneyLine(HouseholdView view,float progress,out float yaw)
        {
            var path=view.Trail;
            var link=view.Highway;
            if(link!=null)
            {
                bool onwards=view.Trip.From==link.A.Key;
                float t=onwards ? progress : 1-progress;
                var location=link.TravelAt(t);
                var next=link.TravelAt(Mathf.Clamp01(t+(onwards?.001f:-.001f)));
                var f=PlanetCoordinateSystem.LocalFrame(location,default,1);
                var h=f.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(next));
                yaw=(float)Math.Atan2(h.X,h.Y)*Mathf.Rad2Deg;
                return location;
            }
            double position=progress*(path.Length-1);
            int edge=Math.Min((int)position,path.Length-2);
            return PioneerLocation(path[edge],path[edge+1],position-edge,out yaw);
        }

        internal bool TryJourney(int guide,float progress,out PlanetLocation location)
        {
            RefreshHouseholds(boundWorld);
            location=default;
            return households.TryGetValue(guide,out var view) && SampleJourney(view,progress,out location,out _);
        }

        internal Transform JourneyMarker(int guide)=>households.TryGetValue(guide,out var view) && view.Drawn && !view.OnStreet && view.Leader
            ? view.Leader.transform : null;

        internal void DrawHouseholds(EmpireWorld world,FlatScrollNavigator nav,Camera camera,PlanetLocation centre,
            float radius,double month,bool advancing,TownDemoHud hud)
        {
            PrepareHouseholds(world,nav,camera,centre,radius,month,advancing);
            PresentHouseholds(world,nav,hud);
        }

        bool JourneyGround(HouseholdView view,PlanetLocation loc,float progress)
        {
            if(view.Highway!=null)return true;
            double x=PlanetCoordinateSystem.MapU(loc)*map.Width;
            double y=Math.Min(map.Height-1e-8,PlanetCoordinateSystem.MapV(loc)*map.Height);
            int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
            if(tile<0)return false;
            if(SettlementGround.DryWorkPoint(map,tile,x,y) ||
                map.Water[tile]==WaterKind.River && map.Buildings[tile]==Structure.Bridge)return true;

            // Some river cells include a full dry block. Only a published
            // street walk can use its finer shoreline and daily channel.
            var leg=progress<=.5f?view.Origin:view.Destination;
            float part=progress<=.5f?progress:1-progress;
            if(leg==null || part>=(leg.Route==null?leg.First.Join:leg.Fraction) ||
                StreetMaps?.Access(leg.Town.Key)!=leg.Map)return false;
            var town=SettlementOf?.Invoke(leg.Town);
            if(town?.Site==null || town.WorkWorld!=map || !TownDemoView.SameGround(town.Site,leg.Town))return false;
            var p=leg.Town.LocalMetres(loc);
            if(leg.Route!=null && StreetView?.Visible==true && StreetView.Site.Key==leg.Town.Key &&
                StreetView.Plan.Layout.BridgeHeight(new CityPoint(p.x,p.y))>0)return true;
            var rivers=map.Facts?.RiverCurves;
            return rivers!=null && rivers.SegmentCount>0 && town.SurveyTerrain(p,true)==UrbanTerrainKind.DryFlat &&
                rivers.SampleMapAtDay((float)x,(float)y,map.Day).Distance>.006f;
        }

        // Sample the household clock before the street render. At either zoom
        // the register, map, view model and hit test refer to this one record.
        internal void PrepareHouseholds(EmpireWorld world,FlatScrollNavigator nav,Camera camera,PlanetLocation centre,
            float radius,double month,bool advancing,TownSite district=null)
        {
            RefreshHouseholds(world);
            nearbyHouseholds=VisibleHouseholds=0;
            trackedGuide=nav.MovingResident>=0 ? world.Lives.For(world.PersonByKey(nav.MovingResident))?.Guide??-1 : -1;
            walkingHouseholds=advancing;
            foreach(var view in households.Values)
            {
                view.Nearby=view.Drawn=view.OnStreet=false;
                var trip=view.Trip;
                var p=view.Record;
                float progress=trip.Progress(month);
                if(p==null || !p.Alive || !world.Lives.InTransit(p) || month>=trip.Arrival || month<trip.Departure ||
                    !SampleJourney(view,progress,out var loc,out float yaw,district) ||
                    Separation(loc,centre)>radius || !nav.TryProjectLocationToScreen(loc,out var pixel) ||
                    !camera.pixelRect.Contains(pixel) || !JourneyGround(view,loc,progress))
                {
                    HideJourney(view);
                    continue;
                }
                view.Location=loc;
                view.Pixel=pixel;
                view.Heading=yaw;
                view.Nearby=true;
                nearbyHouseholds++;
            }
        }

        internal void StreetHouseholds(LivingCitySurface street)
        {
            if(nearbyHouseholds==0)return;
            foreach(var view in households.Values)
            {
                if(!view.Nearby)continue;
                view.OnStreet=true;
                view.Drawn=street.DrawTraveller(view.Record,ref view.Traveller,view.Location,view.Heading,view.FootHeight,
                    walkingHouseholds,view.Trip.Leader==trackedGuide,out view.Pixel);
            }
        }

        internal void PresentHouseholds(EmpireWorld world,FlatScrollNavigator nav,TownDemoHud hud)
        {
            if(nearbyHouseholds==0)return;
            foreach(var view in households.Values)
            {
                if(!view.Nearby)continue;
                var p=view.Record;
                if(view.OnStreet)
                {
                    if(view.Leader && view.Leader.gameObject.activeSelf)view.Leader.gameObject.SetActive(false);
                    if(view.Drawn)
                    {
                        VisibleHouseholds++;
                        hud?.PinHousehold(world.Lives.For(p),view.Caption,view.Pixel);
                    }
                    continue;
                }
                if(!view.Leader)
                {
                    view.Leader=HanTownVillager.CreateRecorded(root,world,p,Names.PeopleOf(p.City)??"Huaxia");
                    view.Leader.name="行旅 · "+p.Name;
                    view.Leader.SetLife(world.Lives.For(p).Wandering ? TownProfession.Porter : TownProfession.Commoner,0);
                }
                float scale=angle*(float)SettlementGround.MetreInTiles;
                scale=nav.StreetModelScale(Mathf.Clamp(angle*8f/Mathf.Max(1f,nav.PixelsPerTile),scale,
                    Mathf.Max(scale*2.1f,angle*.11f)),angle);
                var loc=view.Location;
                var actor=view.Leader.transform;
                if(!TownDemoView.Place(actor,nav,loc,scale))continue;
                actor.rotation*=Quaternion.Euler(0,view.Heading,0);
                var n=PlanetCoordinateSystem.SurfaceNormal(loc);
                view.Leader.SetMapFooting(new Vector3((float)n.X,(float)n.Y,(float)n.Z),Vector3.zero);
                view.Leader.SetMotion(walkingHouseholds?1f:0f,false);
                view.Drawn=true;
                VisibleHouseholds++;
                hud?.PinHousehold(world.Lives.For(p),view.Caption,view.Pixel);
            }
        }

        internal int HitHousehold(Camera camera,Vector2 pixel)
        {
            if(VisibleHouseholds==0)return -1;
            float closest=float.MaxValue;
            int winner=-1;
            foreach(var pair in households)
            {
                var view=pair.Value;
                if(!view.Drawn)continue;
                if(view.OnStreet)
                {
                    if(StreetView!=null && StreetView.HitTraveller(view.Traveller,pixel,ref closest))winner=pair.Key;
                    continue;
                }
                if(!view.Leader || !view.Leader.gameObject.activeInHierarchy)continue;
                var model=view.Leader.transform;
                var a=camera.WorldToScreenPoint(model.position);
                var b=camera.WorldToScreenPoint(model.TransformPoint(Vector3.up*1.75f));
                var axis=(Vector2)(b-a);
                float t=Mathf.Clamp01(Vector2.Dot(pixel-(Vector2)a,axis)/Mathf.Max(.01f,axis.sqrMagnitude));
                float sq=((Vector2)a+t*axis-pixel).sqrMagnitude;
                if(a.z<=0 || sq>=closest || sq>Mathf.Max(49f,axis.sqrMagnitude*.09f))continue;
                winner=pair.Key;closest=sq;
            }
            return winner;
        }

        static void HideJourney(HouseholdView view)
        {
            view.Nearby=view.Drawn=view.OnStreet=false;
            if(view.Leader && view.Leader.gameObject.activeSelf)view.Leader.gameObject.SetActive(false);
        }
        static void ReleaseJourney(HouseholdView view)
        {
            if(!view.Leader)return;
            HideJourney(view);
            UnityEngine.Object.Destroy(view.Leader.gameObject);
        }
        internal void HideHouseholds()
        {
            if(nearbyHouseholds==0 && VisibleHouseholds==0)return;
            foreach(var view in households.Values)HideJourney(view);
            nearbyHouseholds=VisibleHouseholds=0;
        }
        void ClearHouseholds()
        {
            foreach(var view in households.Values)ReleaseJourney(view);
            households.Clear(); manifest.Clear();
            nearbyHouseholds=VisibleHouseholds=0; lastLives=lastBed=lastWays=-1;
        }
    }
}
