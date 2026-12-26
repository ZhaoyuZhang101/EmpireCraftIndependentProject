using System;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        TownArmyMapLayer.FieldBattleEncounter pendingExercise;
        // Opt-in convenience for the local preview shortcut. A normal launch
        // never opens a menu automatically, including after loading a save.
        bool showExercisePage=Array.IndexOf(Environment.GetCommandLineArgs(),"-diduDrill")>=0;

        void RequestExercise(Realm realm,RtsFieldExercise lesson)
        {
            if(!townDemo || Busy || realm==null || realm.World!=townDemo.Empire ||
                townDemo.ActiveFieldBattle!=null || !realm.Alive)
            {
                SetStatus("当前战场或地图尚未结束，请回到地图后再开始演练。");
                return;
            }
            if(!townDemo.TryExercise(realm,lesson,out var encounter))
            {
                SetStatus(lesson==RtsFieldExercise.Landing?"没有能容纳登陆战的海岸。":
                    lesson==RtsFieldExercise.Fleet?"没有可供演练的开阔海面。":"该国还没有可用的驻地。");
                return;
            }
            CloseHudWindow();
            if(!FlatPalette.UsesNaturalScenery(map.Layer))layerField.index=(int)MapLayer.Natural;
            pendingExercise=encounter;
            viewport.Focus();
        }

        void TickExerciseRequest(bool natural)
        {
            if(showExercisePage && townDemo.DemonstrationSite?.City?.Realm is Realm selectedRealm &&
                !screenshotMode && hudWindow==null)
            {
                showExercisePage=false;
                OpenCoreState(selectedRealm,"military");
                if(hudWindow?.Root is VisualElement menu)
                {
                    // Report the opt-in shortcut only after the buttons are
                    // attached. A world with no usable seat cannot open it.
                    menu.schedule.Execute(()=>
                    {
                        if(hudWindow?.Root!=menu)return;
                        int choices=0;
                        foreach(RtsFieldExercise lesson in Enum.GetValues(typeof(RtsFieldExercise)))
                            if(menu.Q("field-drill-"+lesson)?.panel!=null)choices++;
                        Debug.Log($"[ORBIS] Exercise menu ready ({choices} choices).");
                    });
                }
            }
            if(pendingExercise==null)return;
            // A thematic map can take a few frames to return to the terrain.
            // Never supersede a deliberate map switch or an actual encounter.
            if(townDemo.ActiveFieldBattle!=null || !FlatPalette.UsesNaturalScenery(map.Layer) ||
                !pendingExercise.AttackerRealm.Alive || !pendingExercise.DefenderRealm.Alive)
            {
                pendingExercise=null;
                return;
            }
            if(!natural)return;
            var lesson=pendingExercise;
            pendingExercise=null;
            townDemo.OpenFieldBattle(lesson,RtsBattleEra.Classic);
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal static string ExerciseName(RtsFieldExercise lesson) => lesson switch
        {
            RtsFieldExercise.Spears=>"矛阵投石",
            RtsFieldExercise.Combined=>"步弓骑协同",
            RtsFieldExercise.Powder=>"火器会战",
            RtsFieldExercise.Fleet=>"远海交锋",
            RtsFieldExercise.Landing=>"沿岸登陆",
            _=>throw new ArgumentOutOfRangeException(nameof(lesson))
        };

        internal bool TryExercise(Realm realm,RtsFieldExercise lesson,
            out TownArmyMapLayer.FieldBattleEncounter encounter)
        {
            encounter=null;
            TownSite origin=null;
            foreach(var place in catalog.Sites)
            {
                if(place.City?.Realm!=realm || !place.City.Alive)continue;
                if(origin==null || origin.Village && !place.Village)origin=place;
                if(place.City==realm.Capital && !place.Village){origin=place;break;}
            }
            if(origin==null)return false;
            Realm opponent=realm;
            double nearest=double.PositiveInfinity;
            foreach(var place in catalog.Sites)
            {
                var peer=place.City?.Realm;
                if(peer==null || peer==realm || !peer.Alive || !place.City.Alive)continue;
                double distance=TownRoadNetwork.Separation(origin.Location,place.Location);
                if(distance>=nearest)continue;
                opponent=peer;
                nearest=distance;
            }
            var theater=RtsFieldBattleSim.ExerciseTheater(lesson);
            var field=new TownArmyMapLayer.FieldBattleEncounter {
                Exercise=lesson, Theater=theater, AttackerRealm=realm, DefenderRealm=opponent,
                Tile=origin.Tile, Location=origin.Location
            };
            if(theater!=EeBattleTheater.Land && !FindPracticeWater(field))return false;
            encounter=field;
            return true;
        }

        bool FindPracticeWater(TownArmyMapLayer.FieldBattleEncounter field)
        {
            var world=empire.Map;
            float metre=TownBattlefieldView.NominalMetre(world,tileAngle);
            int width=world.Width,height=world.Height;
            int x0=field.Tile%width,y0=field.Tile/width;
            int attempts=0;
            // Expand in rings around the chosen garrison. Enumerate each
            // wrapped longitude once, and never fit a shoreline every frame.
            for(int r=0;r<=Math.Max(width/2,height-1);r++)
            {
                int edge=Math.Min(r,width/2);
                int east=Math.Min(edge,(width-1)/2);
                for(int dz=-Math.Min(r,y0);dz<=Math.Min(r,height-1-y0);dz++)
                {
                    bool row=Math.Abs(dz)==r;
                    if(!row && r>edge)continue;
                    for(int dx=-edge;dx<=east;dx+=row?1:Math.Max(1,2*r))
                    {
                        int tile=(y0+dz)*width+(x0+dx+width)%width;
                        if(!EeCityMilitarySystem.IsSeaTile(world,tile))continue;
                        if(field.Theater==EeBattleTheater.Naval)
                        {
                            bool open=true;
                            for(int d=0;d<4;d++)
                            {
                                int t=world.Neighbor(tile,d);
                                if(t<0 || !EeCityMilitarySystem.IsSeaTile(world,t)){open=false;break;}
                            }
                            if(!open)continue;
                            field.Tile=tile;
                            field.Location=PlanetCoordinateSystem.FromMapUV((tile%width+.5)/width,(tile/width+.5)/height);
                            return true;
                        }
                        for(int d=0;d<4;d++)
                        {
                            int land=world.Neighbor(tile,d);
                            if(land<0 || !world.Walkable(land))continue;
                            if(++attempts>96)return false;
                            if(!FlatBattleShore.TryFit(world,tile,land,true,metre,out var coast))continue;
                            field.Tile=land;
                            field.Shore=coast;
                            field.Location=new PlanetLocation(coast.Center.Longitude*Math.PI/180,coast.Center.Latitude*Math.PI/180);
                            return true;
                        }
                    }
                }
            }
            return false;
        }
    }
}
