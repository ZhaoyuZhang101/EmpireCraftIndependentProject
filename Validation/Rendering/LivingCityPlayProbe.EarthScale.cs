// -cityMode EarthScale -earthWidth 256 (or another PlayerWidths entry).
// Use the unedited Earth resources, the normal game camera and real residents.
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal bool ScreenEnd(bool first,Camera view,out Vector2 point)
        {
            int index=first?1:rows.Length-1;
            int slot=first?1:(rows.Length-1)*3+1;
            point=view.WorldToScreenPoint(root.transform.TransformPoint(vertices[slot]));
            return renderer.enabled && (stripMask[index]!=0 || surveyInMesh && surveyMask[index]!=0);
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal float StationHitError(int id,Camera view)
        {
            int i=passengerPins.FindIndex(p=>p.key==id);
            if(i<0)return -1;
            Vector2 pin=view.WorldToScreenPoint(root.TransformPoint(pinPositions[4*i]));
            return InspectStation(pin,out _)?Vector2.Distance(passengerPins[i].screen,pin):float.PositiveInfinity;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // This changes the isolated scene instance only, before FlatWorldApp.Awake.
        static void ConfigureEarth(string[] args)
        {
            int option=Array.IndexOf(args,"-earthWidth");
            var game=UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>(FindObjectsInactive.Include);
            game.initialWidth=option<0?512:int.Parse(args[option+1]);
            game.startInTownDemo=true;
        }

        static async Task CheckEarthScale()
        {
            var map=app.World;
            Check(map.Preset==TerrainPreset.Earth && map.Width==app.initialWidth &&
                map.NaturalProvinces!=null,"wrong Earth map");
            const double reference=.00152*2*Math.PI/4096;
            float angle=Mathf.PI*2/map.Width;
            float unit=(float)(angle/reference);
            var sites=demo.ChartSites.Where(s=>s.Scale>0).ToArray();
            Check(sites.Length>0 && sites.All(s=>s.District!=null && s.Scale==(float)reference),
                "a town or village changed geographic scale");
            Check(Math.Abs(nav.GroundMetre*unit-1)<1e-6 &&
                Math.Abs(TownMapRoad.TilesPerRoadMetre(map)*unit-1)<1e-6 &&
                Math.Abs(RegionalPassengerService.RailScale(map)*RegionalPassengerService.LegacyRailHalfTiles*unit-
                    CityStreetGraph.RailHalfWidth)<1e-5,"ground, track or road scale");
            Report($"EARTH width={map.Width} locations={sites.Length} metres/tile={unit:F4}");
            app.SetFieldSaveTestPause(true);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            map.Day+=noon-Math.Floor(noon);
            CityMapLayer.PreviewEra=2;
            nav.BeginTownView(site.Location,unit*2.35f,app.CalendarDay);
            float initial=nav.PixelsPerTile/unit;
            Report($"ENTRY first={initial:F4} px/m, ruler={nav.CityMetresPerTile:F4}");
            Check(Mathf.Abs(initial-2.35f)<.001f && Mathf.Abs(nav.CityMetresPerTile/unit-1)<1e-5f,
                "entry clamped before the survey could supply its metre");
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.HousesDrawn>0 &&
                demo.Streets.StreetOpacity>=1 && !nav.UsingShaderPreview,"Earth district");
            await Frames(18);
            var view=demo.Streets;
            CheckStreetRuler(site,"district",2.35f);
            Shot("earth-district");
            if(map.Width==256)await CheckParkBlock(unit);
            await CentreOn(site.Location,unit*13);
            await Frames(16);
            CheckStreetRuler(site,"detail",13);
            Shot("earth-detail");
            var person=view.Residents.Where(r=>r.Drawn && r.Age>=18 && !r.AtCourt && r.AtWork==null)
                .OrderBy(r=>r.Position.sqrMagnitude).FirstOrDefault();
            var at=person==null?site.Location:site.Offset(person.Position*CityViewTerrain.TownMetresPerCityMetre);
            await CentreOn(at,unit*13);
            var cursor=cam.pixelRect.center+new Vector2(-17,11);
            var anchor=view.Frame.Ground(cursor);
            float slip=0;
            for(int step=0;step<24 && view.Frame.PixelsPerMetre<nav.StreetClose-.5f;step++)
            {
                demo.BeforeWheel(cursor,-3);
                nav.Wheel(-3,cursor,app.CalendarDay);
                await Frames(6);
                slip=Mathf.Max(slip,(view.Frame.Screen(anchor)-cursor).magnitude);
            }
            // A fast uncapped player can finish a fixed number of frames
            // before the real-time zoom spring reaches its requested stop.
            await Wait(()=>!nav.IsZoomMoving,"doorway zoom settled",8);
            await Frames(2);
            slip=Mathf.Max(slip,(view.Frame.Screen(anchor)-cursor).magnitude);
            Report($"WHEEL displacement={slip:F3}px");
            Check(slip<=3.5f,"lost Earth pointer anchor while zooming");
            CheckStreetRuler(site,"doorway",nav.StreetClose);
            Shot("earth-doorway");
            await CentreOn(site.Location,unit*.7f);
            await Frames(25);
            Check(!demo.InStreets && view.HousesDrawn==0 && view.ResidentCount==0 &&
                demo.CityMaps.StreetPlan(site.Key)!=null,"map handoff did not release the street");
            Shot("earth-paper");
            CheckEarthDoors();
            // Enter again with the normal wheel from the printed map, without
            // supplying an explicit street limit or a fresh camera jump.
            var centre=cam.pixelRect.center;
            for(int step=0;step<14 && nav.PixelsPerTile/unit<3;step++)
            {
                demo.BeforeWheel(centre,-2);
                nav.Wheel(-2,centre,app.CalendarDay);
                await Frames(6);
            }
            await Wait(()=>demo.InStreets && view.Site?.Key==site.Key &&
                view.StreetOpacity>=1 && view.HousesDrawn>0,"wheel arrival from region",25);
            await Frames(30);
            float shift=site.LocalMetres(nav.ChartCentre).magnitude;
            Report($"REENTRY wheel={nav.PixelsPerTile/unit:F4}px/m centreShift={shift:F4}m");
            Check(shift<.25f && nav.PixelsPerTile/unit>2,"wheel lost the settlement or stopped before street scale");
            demo.OpenSiegeBattle(new TownArmyMapLayer.SiegeBattleEncounter {
                CityId=site.City.Id,Tile=site.Tile,Location=site.Offset(new Vector2(100,0)),CityName=site.Name });
            float siegePpm=nav.PixelsPerTile/unit;
            Report($"SIEGE zoom={siegePpm:F4}px/m");
            Check(Mathf.Abs(siegePpm-1080f*.00152f)<.001f && site.LocalMetres(nav.ChartCentre).magnitude<.01f,
                "siege view missed the surveyed town or used a different geographic scale");
#if UNITY_EDITOR
            var holder=new GameObject("Earth highway section");
            holder.SetActive(false);
            try
            {
                using var streets=new TownRoadNetwork(holder.transform,map,null,null);
                Report("HIGHWAY "+streets.VerifyHighwayScale());
            }
            finally { UnityEngine.Object.Destroy(holder); }
#endif
            CheckEarthBattle();
            if(map.Width==512)await CheckEarthStation(unit);
        }

        static void CheckEarthDoors()
        {
            var graph=demo.CityMaps.StreetPlan(site.Key).City.Graph;
            int visible=0;
            foreach(var link in demo.Roads.Links)
            {
                bool first=link.A.Key==site.Key;
                if(!first && link.B.Key!=site.Key || link.Road==null || link.Road.SurveyRows<2)continue;
                var door=first?link.AccessA:link.AccessB;
                var loc=link.Road.At(first?0:1);
                var local=site.LocalMetres(loc);
                var p=new CityPoint(local.x,local.y);
                double gap=double.PositiveInfinity;
                foreach(var edge in graph.Edges)
                    if(edge.Alive && edge.Class<StreetClass.Expressway)
                        gap=Math.Min(gap,CityGeometry.SegmentDistance(p,graph.PA(edge),graph.PB(edge),out _));
                bool drawn=link.Road.ScreenEnd(first,cam,out var end);
                bool found=nav.TryTownSurface(loc,out var ground,out _);
                Vector2 street=cam.WorldToScreenPoint(ground);
                float drift=drawn && found?Vector2.Distance(end,street):0;
                Report($"DOOR {(first?link.B:link.A).Key} accepted={door!=null} built={link.Road.BuiltProgress:F3} "+
                    $"printed={link.Road.IsPrinted} measured={gap:F4}m entry={local} drawn={drawn} "+
                    $"street={street} road={end} offset={drift:F3}px");
                if(door!=null && link.Road.IsPrinted)
                {
                    Check(gap<.1,"road end missed the district street");
                    if(drawn)
                    {
                        Check(found && drift<1.5f,"road lifted off the city sheet");
                        visible++;
                    }
                }
            }
            if(app.World.Width==256)Check(visible>0,"no road end tested at the smallest map size");
        }

        static void CheckEarthBattle()
        {
            var peer=demo.ChartSites.First(t=>!t.Village && t.City?.Realm!=null && t.City.Realm!=site.City.Realm);
            var encounter=new TownArmyMapLayer.FieldBattleEncounter {
                Tile=site.Tile, Location=site.Location, AttackerRealm=peer.City.Realm, DefenderRealm=site.City.Realm,
                AttackerTotal=1200, DefenderTotal=1200 };
            demo.OpenFieldBattle(encounter,EmpireCraft.Core.RtsBattleEra.Classic);
            try
            {
                var battle=demo.ActiveFieldBattle;
                var end=battle.OffsetMetres(10,0);
                double arc=TownRoadNetwork.Separation(site.Location,end);
                float frame=nav.PixelsPerTile*app.World.Width/4096;
                float error=(battle.FieldCoordinates(end)-new Vector2(10,0)).magnitude;
                Report($"BATTLE tenMetres={arc:R} frame={frame:F3} inverseError={error:F6}m");
                Check(Math.Abs(arc-10*2*Math.PI/(62*4096))<1e-9 &&
                    Mathf.Abs(frame-1580)<.01f && error<.001f,
                    "field models, coordinates and battle camera use different scales");
            }
            finally { demo.CloseFieldBattle(false); }
        }

        static async Task CheckEarthStation(float unit)
        {
            CityMapLayer.PreviewEra=5;
            await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"Earth rail timetable",120);
            RegionalPassengerService.Query(demo.Empire,out var book);
            var hub=book.Stations.OrderByDescending(s=>s.Degree).ThenBy(s=>s.CityId).First();
            var target=demo.FindSiteForCity(hub.CityId);
            await CentreOn(target.Location,unit*.7f);
            await Wait(()=>!demo.InStreets && demo.CityMaps.StreetPlan(target.Key)?.Era==5 &&
                demo.CityMaps.Access(target.Key)?.Station!=null,"modern station plan");
            await Wait(()=>demo.Roads.StationHitError(target.Key,cam)>=0,"station pin",30);
            float pin=demo.Roads.StationHitError(target.Key,cam);
            Report($"PIN site={target.Key} hitError={pin:F4}px");
            Check(pin<.1f,"visible station and station hit box disagree");
            var stop=demo.CityMaps.Access(target.Key).Station.Value;
            var destination=new Vector2((float)stop.X,(float)stop.Y)*CityViewTerrain.TownMetresPerCityMetre;
            // Jump from the map without inheriting an earlier street's zoom limit.
            nav.SetStreetScale(0);
            demo.VisitStation(target);
            float platform=nav.PixelsPerTile/unit;
            float distance=(target.LocalMetres(nav.ChartCentre)-destination).magnitude;
            Report($"STATION site={target.Key} zoom={platform:F4}px/m error={distance:F5}m");
            Check(Mathf.Abs(platform-14f)<.001f && distance<.01f,"regional station visit was clamped or off target");
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==target.Key &&
                demo.Streets.ServingRail && demo.Streets.StreetOpacity>=1,"street station arrival");
            await Frames(20);
            site=target;
            Shot("earth-station");
        }
    }
}
#endif
