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
        sealed class HouseholdView
        {
            internal HouseholdJourney Trip;
            internal int[] Trail;
            internal Link Highway;
            internal HanTownVillager Leader;
            internal string Caption;
            internal bool Drawn, Active;
        }

        readonly List<HouseholdJourney> manifest=new List<HouseholdJourney>();
        readonly Dictionary<int,HouseholdView> households=new Dictionary<int,HouseholdView>();
        readonly List<int> removeJourney=new List<int>();
        int lastLives=-1,lastBed=-1,lastWays=-1;
        internal int VisibleHouseholds {get; private set;}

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
                if(changed || view.Trail==null || old.From!=trip.From || old.To!=trip.To || old.Departure!=trip.Departure)
                {
                    // A completed town-to-town link already knows its approach
                    // to both gates. Otherwise walk the same four-way terrain
                    // path as the migration simulation, including funded bridges.
                    view.Highway=FindLink(trip.From,trip.To);
                    if(view.Highway!=null && !view.Highway.Open)view.Highway=null;
                    view.Trail=w.Lives.Route(from,to);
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

        bool SampleJourney(HouseholdView view,float progress,out PlanetLocation location,out float yaw)
        {
            yaw=0;
            location=default;
            var path=view.Trail;
            if(path==null || path.Length<2)return false;
            progress=Mathf.Clamp01(progress);
            var link=view.Highway;
            if(link!=null && (!links.Contains(link) || !link.Open))link=view.Highway=null;
            if(link!=null)
            {
                bool onwards=view.Trip.From==link.A.Key;
                float t=onwards ? progress : 1-progress;
                location=link.TravelAt(t);
                var next=link.TravelAt(Mathf.Clamp01(t+(onwards?.001f:-.001f)));
                var f=PlanetCoordinateSystem.LocalFrame(location,default,1);
                var h=f.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(next));
                yaw=(float)Math.Atan2(h.X,h.Y)*Mathf.Rad2Deg;
                return true;
            }
            double position=progress*(path.Length-1);
            int edge=Math.Min((int)position,path.Length-2);
            location=PioneerLocation(path[edge],path[edge+1],position-edge,out yaw);
            return true;
        }

        internal bool TryJourney(int guide,float progress,out PlanetLocation location)
        {
            RefreshHouseholds(boundWorld);
            location=default;
            return households.TryGetValue(guide,out var view) && SampleJourney(view,progress,out location,out _);
        }

        internal Transform JourneyMarker(int guide)=>households.TryGetValue(guide,out var view) && view.Drawn && view.Leader
            ? view.Leader.transform : null;

        internal void DrawHouseholds(EmpireWorld world,FlatScrollNavigator nav,Camera camera,PlanetLocation centre,
            float radius,double month,bool advancing,TownDemoHud hud)
        {
            RefreshHouseholds(world);
            VisibleHouseholds=0;
            foreach(var view in households.Values)
            {
                view.Drawn=false;
                var trip=view.Trip;
                var p=world.PersonByKey(trip.Leader);
                if(p==null || month>=trip.Arrival || month<trip.Departure ||
                    !SampleJourney(view,trip.Progress(month),out var loc,out float yaw) ||
                    Separation(loc,centre)>radius || !nav.TryProjectLocationToScreen(loc,out var pixel) ||
                    !camera.pixelRect.Contains(pixel))
                {
                    HideJourney(view);
                    continue;
                }
                if(view.Highway==null)
                {
                    double x=PlanetCoordinateSystem.MapU(loc)*map.Width;
                    double y=Math.Min(map.Height-1e-8,PlanetCoordinateSystem.MapV(loc)*map.Height);
                    int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                    if(tile<0 || (!SettlementGround.DryWorkPoint(map,tile,x,y) &&
                        !(map.Water[tile]==WaterKind.River && map.Buildings[tile]==Structure.Bridge)))
                    { HideJourney(view);continue; }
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
                var actor=view.Leader.transform;
                if(!TownDemoView.Place(actor,nav,loc,scale))continue;
                actor.rotation*=Quaternion.Euler(0,yaw,0);
                var n=PlanetCoordinateSystem.SurfaceNormal(loc);
                view.Leader.SetMapFooting(new Vector3((float)n.X,(float)n.Y,(float)n.Z),Vector3.zero);
                view.Leader.SetMotion(advancing?1f:0f,false);
                view.Drawn=true;
                VisibleHouseholds++;
                hud?.PinHousehold(world.Lives.For(p),view.Caption,pixel);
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
                if(!view.Drawn || !view.Leader || !view.Leader.gameObject.activeInHierarchy)continue;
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
            view.Drawn=false;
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
            if(VisibleHouseholds==0)return;
            foreach(var view in households.Values)HideJourney(view);
            VisibleHouseholds=0;
        }
        void ClearHouseholds()
        {
            foreach(var view in households.Values)ReleaseJourney(view);
            households.Clear(); manifest.Clear();
            VisibleHouseholds=0; lastLives=lastBed=lastWays=-1;
        }
    }
}
