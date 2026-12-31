// Standalone field contacts and siege probe. Run with -cityMode Battle -earthWidth 256.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using EmpireCraft.Core;
using Orbis.Planet;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        internal void OpenExerciseMenuForTest(Realm realm)=>OpenCoreState(realm,"military");
    }

    internal sealed partial class TownBattlefieldView
    {
        readonly List<(Vector3 centre,bool mounted)> reviewFiles=new();
        // Intersect eight ranks in a fresh grid at 24 bearings. The probe
        // borrows the scratch list but never touches a deployed file or army.
        internal string StressRankClearance()
        {
            var original=fieldRanks.ToArray();
            const int turns=24,files=8*8*3;
            int crowded=0;
            double ticks=0;
            long memory=0;
            try
            {
                fieldRanks.Clear();
                for(int i=0;i<files;i++)
                {
                    var anchor=new Vector2((i/3%8-3.5f)*2.6f,(i/24-3.5f)*2.6f);
                    bool mounted=i%3==0;
                    fieldRanks.Add(new RankStation{Desired=anchor,Radius=mounted?.42f:.335f,
                        HalfLength=mounted?.6f:0});
                }
                for(int turn=-1;turn<turns;turn++)
                {
                    for(int i=0;i<fieldRanks.Count;i++)
                    {
                        var f=fieldRanks[i];
                        float angle=(turn*15+i%3*90)*Mathf.Deg2Rad;
                        f.Axis=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                        f.Position=f.Desired;
                    }
                    long allocated=GC.GetAllocatedBytesForCurrentThread();
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    SeparateRanks();
                    long elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-start;
                    if(turn<0)continue;
                    memory+=GC.GetAllocatedBytesForCurrentThread()-allocated;
                    ticks+=elapsed;
                    for(int i=0;i<fieldRanks.Count;i++)
                    {
                        var a=fieldRanks[i];
                        if(!((a.Position-a.Desired).sqrMagnitude<4.01f))
                            throw new InvalidOperationException("Unbounded rank correction");
                        for(int j=0;j<i;j++)
                        {
                            var b=fieldRanks[j];
                            float gap=(a.HalfLength>0?.37f:.23f)+(b.HalfLength>0?.37f:.23f);
                            if((a.Position-b.Position).sqrMagnitude<gap*gap)crowded++;
                        }
                    }
                }
            }
            finally
            {
                fieldRanks.Clear();
                fieldRanks.AddRange(original);
            }
            var log=$"RANK-STRESS files={files} turns={turns} congested={crowded} managedBytes={memory} meanMs={ticks*1000/turns/System.Diagnostics.Stopwatch.Frequency:F3}";
            if(crowded!=0 || memory!=0)throw new InvalidOperationException(log);
            return log;
        }
        internal void ObserveAmmunition(HashSet<string> seen)
        {
            foreach(var item in projectilePool)
            {
                if(!item || !item.activeInHierarchy)continue;
                var mesh=item.GetComponent<MeshFilter>().sharedMesh;
                if(mesh && (mesh.name=="Sling stone" || mesh.name=="Stone shot" ||
                    mesh.name=="Fletched arrow" || mesh.name=="Crossbow bolt"))
                {
                    if(item.GetComponent<MeshRenderer>().sharedMaterial!=groundMat ||
                        !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal))
                        throw new InvalidOperationException("Unlit physical missile "+mesh.name);
                    seen.Add(mesh.name);
                }
            }
        }
        internal int CountCompressedPairs(bool beforeSeparation=false)
        {
            int close=0;
            reviewFiles.Clear();
            foreach(var row in regiments.Values)
            {
                if(row.UsesVehicles || !row.Unit.IsAlive || row.Unit.IsHeavyArtillery)continue;
                for(int slot=0;slot<row.Unit.VisualModels;slot++)
                {
                    var actor=row.Soldiers[slot];
                    if(!actor.gameObject.activeInHierarchy)continue;
                    var p=actor.transform.position;
                    if(beforeSeparation)
                    {
                        var anchor=row.Stations[slot].Desired;
                        p=new Vector3(anchor.x,0,anchor.y)*scale;
                    }
                    bool horse=row.Unit.Mounted;
                    foreach(var prior in reviewFiles)
                    {
                        float limit=scale*((horse?.37f:.23f)+(prior.mounted?.37f:.23f));
                        if((p-prior.centre).sqrMagnitude<limit*limit)close++;
                    }
                    reviewFiles.Add((p,horse));
                }
            }
            return close;
        }

        internal float FleetPenetration()
        {
            float worst=0;
            for(int a=0;a<shipPlaces.Count;a++)
            for(int b=0;b<a;b++)
                if(Overlap(shipPlaces[a],shipPlaces[b],out _,out float depth))worst=Mathf.Max(worst,depth);
            return worst;
        }

        internal int HullsUnder => regiments.Values.Where(r=>r.Sinking!=null).Sum(
            r=>r.Sinking.Count(h=>h.Spray && h.Spray.activeInHierarchy));
    }

    public static partial class LivingCityPlayProbe
    {
        // Optional raw camera frames for a review movie, paired with the
        // listener samples of that exact update. Disabled for normal tests.
        static string captureDirectory;

        // A standalone, disposable campaign. Exercise the real day ledger, both
        // UI transitions and the lock between tactical and strategic clocks.
        static async Task CheckCampaignPlay(TownSite peer)
        {
            var world=demo.Empire;
            var map=world.Map;
            var book=world.FieldBattles;
            var left=peer.City.Realm;
            var right=site.City.Realm;
            int tile=Enumerable.Range(map.Count/3,map.Count/3)
                .Where(t=>map.Walkable(t) && world.TileCity[t]<0 &&
                    Enumerable.Range(0,4).All(k=>map.Neighbor(t,k)>=0 && map.Walkable(map.Neighbor(t,k))))
                .OrderBy(t=>Math.Abs(t%map.Width-site.Tile%map.Width)+Math.Abs(t/map.Width-site.Tile/map.Width))
                .First();
            var at=PlanetCoordinateSystem.FromMapUV((tile%map.Width+.5)/map.Width,(tile/map.Width+.5)/map.Height);
            nav.Focus(at,app.CalendarDay);
            await Frames(36);
            app.SetFieldSaveTestPause(true);
            if (!left.IsAtWarWith(right)) WorldOps.StartWar(world,left,right);
            CorpsData Deploy(Realm realm,int men,string task,float supply)
            {
                var army=CorpsSystem.Of(realm);
                var c=new CorpsData { id=world.TakeRecordId(),serial=army.Count+1,kingdom_id=realm.Id,home_city_id=realm.Capital.Id,
                    zone_id=tile,target_zone_id=tile,task=task,arm=(int)CorpsArmSystem.Arm.Infantry,strength=men,full=men,org=97,supply=supply };
                army.Add(c);
                return c;
            }
            var a=Deploy(left,1920,"attack",.92f);
            var b=Deploy(right,1720,"defend",.72f);
            book.Survey(world);
            var pair=book.Active.FirstOrDefault(f=>f.AttackerCorps==a && f.DefenderCorps==b || f.AttackerCorps==b && f.DefenderCorps==a);
            Check(pair!=null,"no campaign pair");
            var sim=pair.Simulation;
            book.AdvanceTo(world,book.CurrentDay+8);
            demo.ArmyMap.RefreshCampaignMap(world);
            demo.ArmyMap.SelectedCorpsId=-1;
            demo.ArmyMap.InspectedFieldBattleKey=sim.Key;
            await Frames(8);
            var root=app.GetComponentInChildren<UIDocument>().rootVisualElement;
            Report($"OFFSCREEN day={sim.BattleDay} field={sim.ObservedInRts} men={a.strength}+{b.strength} phase={sim.Phase} reports={sim.ReportCount} flat={nav.IsFlat} ppt={nav.PixelsPerTile} hud={demo.BattleHud.IsCk3BattlePanelVisible}");
            Check(demo.ActiveFieldBattle==null && sim.BattleDay>=9 && sim.ReportCount>0 && !sim.ObservedInRts &&
                a.strength+b.strength<3640 && demo.BattleHud.IsCk3BattlePanelVisible,"day ledger and strategic panel");
            await CaptureSoundPage("map-battle");
            var panel=root.Q("ck3MapNumericalBattlePanel");
            Check(panel!=null && panel.worldBound.xMin>root.worldBound.center.x &&
                panel.worldBound.yMax<root.worldBound.yMax-180,"battle report covers centre or minimap");
            foreach(int page in new[]{1,2,0})
            {
                // Each tab repaints the scroll content. Always select the current row.
                var tabs=panel.Q("field-report-tabs");
                Check(tabs!=null && tabs.childCount==3,"missing strategic report tabs");
                PressSound(tabs[page]);
                await Frames(4);
                Check(panel.Q("field-report-page-"+page)?.panel!=null,"battle report tab "+page);
            }
            await Frames(5);
            int day=sim.BattleDay;
            PressSound(root.Q<Button>("field-inspect"));
            await Frames(4);
            var battle=demo.ActiveFieldBattle;
            Check(battle!=null && sim.ObservedInRts,"cannot enter player battle");
            battle.Sim.Summary(out int enteredA,out int enteredD,out _,out _,out _,out _);
            Check(enteredA==sim.Attacker.AliveSoldiers && enteredD==sim.Defender.AliveSoldiers,"troops changed on zoom in");
            book.AdvanceTo(world,book.CurrentDay+3);
            app.SetFieldSaveTestPause(false);
            battle.SpeedMultiplier=2f;
            await RecordSound("campaign",195);
            battle.Paused=true;
            Check(sim.BattleDay==day && sim.ObservedInRts,"clock charged same days twice");
            battle.Sim.Summary(out int survivorsA,out int survivorsD,out _,out _,out _,out _);
            Report($"OBSERVED day={day} entered={enteredA}+{enteredD} left={survivorsA}+{survivorsD} effects={battle.ContactEffects}");
            await CaptureSoundPage("map-tactical");
            await Frames(5);
            PressSound(root.Q<Button>("field-exit"));
            app.SetFieldSaveTestPause(true);
            await Frames(30);
            Check(demo.ActiveFieldBattle==null && !sim.ObservedInRts && pair.AttackerCorps.strength==survivorsA &&
                pair.DefenderCorps.strength==survivorsD,"exit handoff once to real corps");
            demo.ArmyMap.InspectedFieldBattleKey=sim.Key;
            int resume=sim.BattleDay;
            book.AdvanceTo(world,book.CurrentDay+1);
            Check(sim.BattleDay==resume+1 || sim.IsFinished,"campaign did not take over");
            for(int i=0;i<100 && !sim.IsFinished;i++)book.AdvanceTo(world,book.CurrentDay+1);
            demo.ArmyMap.RefreshCampaignMap(world);
            await Frames(6);
            Report($"AFTERMATH day={sim.BattleDay} phase={sim.Phase} result={sim.WinnerSide} retreats={book.Retreats.Count} title={demo.BattleHud.BattlePanelTitle}");
            Check(sim.IsFinished && sim.AftermathApplied && book.Recent.Contains(pair) &&
                demo.BattleHud.IsCk3BattlePanelVisible,"campaign aftermath or recent battle report missing");
            await CaptureSoundPage("map-aftermath");
        }

        static async Task CheckDrillControls()
        {
            var document=app.GetComponentInChildren<UIDocument>();
            var root=document.rootVisualElement;
            var research=EeUnitCatalog.Technology;
            app.SetFieldSaveTestPause(true);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-diduDrill")>=0)
            {
                await Frames(10);
                foreach(RtsFieldExercise choice in Enum.GetValues(typeof(RtsFieldExercise)))
                {
                    var control=root.Q("field-drill-"+choice);
                    Check(control?.panel!=null && control.enabledInHierarchy && control.worldBound.width>4 &&
                        control.worldBound.height>4 && root.worldBound.Contains(control.worldBound.center),
                        "exercise startup shortcut did not present "+choice);
                }
                Report("SHORTCUT live military page found without test navigation");
            }
            foreach(RtsFieldExercise lesson in Enum.GetValues(typeof(RtsFieldExercise)))
            {
                if(root.Q("field-drill-"+lesson)==null)app.OpenExerciseMenuForTest(site.City.Realm);
                await Frames(12);
                var forces=root.Q("military-forces");
                Check(forces?.Q("military-realm")?.panel!=null &&
                    forces.Contains(root.Q("field-drill-"+lesson)), "exercise outside military archive "+lesson);
                if(lesson==RtsFieldExercise.Spears)await CaptureSoundPage("exercise-menu");
                await Frames(5);
                PressSound(root.Q("field-drill-"+lesson));
                await Frames(12);
                var battle=demo.ActiveFieldBattle;
                Check(battle!=null && battle.Encounter.Exercise==lesson,"failed to start "+lesson);
                Check(battle.Encounter.Contact==null && battle.Encounter.Ck3Sim==null &&
                    battle.Encounter.AttackerCorps==null && battle.Encounter.DefenderCorps==null &&
                    battle.Encounter.AttackerFleet==null && battle.Encounter.DefenderFleet==null,
                    "exercise took a campaign unit");
                var sim=battle.Sim;
                Check(battle.Paused && sim.Elapsed==0 && battle.SpeedMultiplier==.5f,"practice must await start");
                Check(root.Q<Button>("field-pause").text=="开战","missing start control");
                double noon=.5-battle.Center.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                await Frames(10);
                if(lesson==RtsFieldExercise.Spears)
                {
                    Report(battle.StressRankClearance());
                    await CaptureSoundPage("exercise-deploy");
                    await Frames(4);
                    foreach(float speed in new[]{1f,2f,.25f,.5f})
                    {
                        PressSound(root.Q<Button>("field-tempo"));
                        await Frames(4);
                        Check(battle.SpeedMultiplier==speed && sim.Elapsed==0,"wrong tempo on deployment");
                    }
                }
                if(lesson==RtsFieldExercise.Powder || lesson==RtsFieldExercise.Landing || lesson==RtsFieldExercise.Fleet)
                {
                    PressSound(root.Q<Button>("field-tempo"));
                    await Frames(4);
                }
                float pixels=Mathf.PI*2/app.World.Width/battle.RadiansPerMetre;
                await CentreOn(battle.Center,pixels*(sim.Theater==EeBattleTheater.Land?
                    sim.Era==RtsBattleEra.Classic?23f:15f:14f));
                if(sim.Theater==EeBattleTheater.Land)
                {
                    var bar=root.Q("field-doctrine");
                    Check(bar!=null && bar.resolvedStyle.display==DisplayStyle.Flex,"missing tactic bar");
                    Check(root.Q("battle-routes").resolvedStyle.display==DisplayStyle.Flex,"missing plan preview");
                    if(lesson==RtsFieldExercise.Combined)
                    {
                        var header=root.Q("rtsBattleBanner");
                        var facts=root.Q("field-statistics");
                        foreach(bool show in new[]{true,false})
                        {
                            PressSound(root.Q<Button>("field-stats"));
                            await Frames(4);
                            Check((facts.resolvedStyle.display==DisplayStyle.Flex)==show,"battle facts toggle");
                            if(show)Check(header.worldBound.yMax<=facts.worldBound.yMin &&
                                facts.worldBound.yMax<=bar.worldBound.yMin,"battle facts overlap commands");
                        }
                        var initial=sim.Units.Select(u=>(u.X,u.Z,u.Hp)).ToArray();
                        foreach(var choice in new[]{FieldPlan.LeftHook,FieldPlan.CentrePush,FieldPlan.Counter,FieldPlan.RightHook,FieldPlan.Automatic})
                        {
                            var option=root.Q<Button>("field-plan-"+choice);
                            Check(option!=null && option.enabledInHierarchy && option.worldBound.width>40 && option.worldBound.height>=18,"hidden "+choice);
                            PressSound(option);
                            await Frames(4);
                            Check(sim.RequestedPlan==choice && sim.Elapsed==0 &&
                                initial.SequenceEqual(sim.Units.Select(u=>(u.X,u.Z,u.Hp))),"control changed deployment "+choice);
                            Check(sim.Units.Any(u=>u.Side==0 && u.HasObjective),"empty order");
                            Report($"PLAN {choice} role={sim.Plan(0)} tasks={string.Join(",",sim.Units.Where(u=>u.Side==0).Select(u=>u.Mission))}");
                            await CaptureSoundPage("plan-"+choice);
                        }
                        foreach(bool show in new[]{true,false,true})
                        {
                            PressSound(root.Q<Button>("field-route-toggle"));
                            await Frames(4);
                            Check((root.Q("battle-routes").resolvedStyle.display==DisplayStyle.Flex)==show,"route toggle");
                        }
                    }
                }
                else Check(root.Q("field-doctrine").resolvedStyle.display==DisplayStyle.None,"land toolbar on water");
                Heard.Clear();
                var ammunition=new HashSet<string>();
                float clashBed=0, windAtClash=0, wildlifeAtClash=0;
                int crowdFrames=0,pairs=0,worst=0,planned=0,peakPlan=0;
                bool CountPairs()
                {
                    battle.ObserveAmmunition(ammunition);
                    float battleBed=app.Sounds.TargetGain(WorldCue.BattleRanks);
                    if(battleBed>clashBed)
                    {
                        clashBed=battleBed;
                        windAtClash=app.Sounds.TargetGain(WorldCue.Wind);
                        wildlifeAtClash=app.Sounds.TargetGain(WorldCue.Canopy);
                    }
                    int initial=battle.CountCompressedPairs(true);
                    planned+=initial;
                    peakPlan=Math.Max(peakPlan,initial);
                    int n=battle.CountCompressedPairs();
                    if(n>0)crowdFrames++;
                    worst=Math.Max(n,worst);pairs+=n;
                    return false;
                }
                PressSound(root.Q<Button>("field-pause"));
                await RecordSound("practice-"+lesson,164,CountPairs);
                Shot("practice-"+lesson);
                if(lesson==RtsFieldExercise.Spears || lesson==RtsFieldExercise.Combined)
                {
                    var line=sim.Units.First(u=>u.Side==0 && u.IsAlive && u.Arm==RtsArmType.Infantry);
                    var target=sim.Units.FirstOrDefault(u=>u.UnitId==line.TargetUnitId && u.IsAlive);
                    float cx=target==null?line.X:(line.X+target.X)*.5f;
                    float cz=target==null?line.Z:(line.Z+target.Z)*.5f;
                    PressSound(root.Q<Button>("field-pause"));
                    await Frames(4);
                    float stopped=sim.Elapsed;
                    await CentreOn(battle.OffsetMetres(cx,cz),pixels*nav.BattleClose*.78f);
                    Check(battle.Paused && sim.Elapsed==stopped && Mathf.Approximately(
                        Shader.GetGlobalFloat("_HanBattleClock"),stopped),"motion advanced during tactical pause");
                    PressSound(root.Q<Button>("field-pause"));
                    // A holding line and an outside hook may not meet at the old fixed
                    // capture time. Observe an actual exchange before judging its mix.
                    int observed=0;
                    await RecordSound("practice-"+lesson+"-close",480,()=>
                    {
                        CountPairs();
                        int impacts=sim.TotalMeleeHits+sim.TotalCharges;
                        if(impacts>0)observed++;
                        return observed>=52 && sim.Elapsed>=5.6f;
                    });
                    Check(observed>0,"no physical contact in "+lesson);
                    Shot("practice-"+lesson+"-close");
                }
                Report($"SPACING {lesson} congested={crowdFrames} summed={pairs} worst={worst} planned={planned} peakPlan={peakPlan}");
                if(lesson==RtsFieldExercise.Spears || lesson==RtsFieldExercise.Combined)
                {
                    Report("AMMUNITION "+lesson+" "+string.Join(", ",ammunition));
                    Report($"FOCUS {lesson} ranks={clashBed:F3} wind={windAtClash:F3} canopy={wildlifeAtClash:F3}");
                    Check(clashBed>.28f && windAtClash<.14f && wildlifeAtClash<.09f,
                        "field contact masked by landscape in "+lesson);
                    Check(ammunition.Contains("Fletched arrow") && (lesson==RtsFieldExercise.Spears ?
                        ammunition.Contains("Sling stone"):ammunition.Contains("Crossbow bolt") && ammunition.Contains("Stone shot")),
                        "missing projectile model in "+lesson);
                }
                Check(pairs<=Math.Max(1,planned/500) && worst<=1,"crowded ranks in "+lesson);
                Check(Heard.Contains("BattleRanks") || Heard.Contains("DistantGuns"),"world pause muted "+lesson);
                Report($"EXERCISE-MENU {lesson} units={sim.Units.Count} orders={sim.PlansIssued} contacts={sim.ContactSerial} effects={battle.ContactEffects} time={sim.Elapsed:F2} tilt={nav.StreetTilt*Mathf.Rad2Deg:F1}");
                Check(sim.ContactSerial>0 && sim.PlansIssued>0 && battle.ContactEffects>0,"exercise inactive "+lesson);
                if(lesson==RtsFieldExercise.Combined)
                {
                    battle.SelectedUnitId=sim.Units.First(u=>u.Side==0 && u.IsCombatCapable).UnitId;
                    await Frames(5);
                    await CaptureSoundPage("practice-command");
                }
                await Frames(4);
                PressSound(root.Q<Button>("field-exit"));
                await Frames(9);
                Check(demo.ActiveFieldBattle==null && ReferenceEquals(research,EeUnitCatalog.Technology) &&
                    root.Q("ecDesk")?.resolvedStyle.display!=DisplayStyle.None,
                    "failed to leave "+lesson);
            }
        }

        static async Task CheckRegimentControls(TownBattlefieldView battle)
        {
            battle.Paused=true;
            var sim=battle.Sim;
            var unit=sim.Units.First(u=>u.Side==0 && u.IsCombatCapable);
            var enemy=sim.Units.First(u=>u.Side==1 && u.IsCombatCapable);
            battle.SelectedUnitId=unit.UnitId;
            await Frames(5);
            var root=app.GetComponentInChildren<UIDocument>().rootVisualElement;
            Check(root.Q("ecDesk")?.resolvedStyle.display==DisplayStyle.None,"terrain desk covers field controls");
            var console=root.Q("rtsBottomCenterConsole");
            var orders=root.Q("field-doctrine");
            Check(console.resolvedStyle.display==DisplayStyle.Flex &&
                (orders.resolvedStyle.display==DisplayStyle.None || orders.worldBound.yMax<=console.worldBound.yMin),
                "formation toolbar covers selected regiment");
            Color32 Standard(string name) => root.Q(name).resolvedStyle.backgroundColor;
            var friendlyFlag=Standard("field-attacker-flag");
            var enemyFlag=Standard("field-defender-flag");
            Check(friendlyFlag.Equals(BattleArtAtlas.StandardInk(0)) && enemyFlag.Equals(BattleArtAtlas.StandardInk(1))
                && !friendlyFlag.Equals(enemyFlag) && Standard("field-unit-flag").Equals(friendlyFlag),
                "selected regiment and field standards disagree");
            await CaptureSoundPage("field-controls");
            await Frames(4);
            var portraitButton=root.Q<Button>("field-portrait-view");
            bool inspect=unit.EeSpec!=null ? !EeBattlefieldModels.UsesVehicleOrShipMesh(unit.EeSpec)
                : unit.IsFirearmInfantry || unit.IsFirearmCavalry;
            Check(portraitButton!=null && (portraitButton.parent.resolvedStyle.display==DisplayStyle.Flex)==inspect,
                "wrong portrait action for "+unit.Name);
            if(inspect)
            {
                var before=portraitButton.text;
                PressSound(portraitButton);
                await Frames(4);
                Check(portraitButton.text!=before && battle.SelectedUnitId==unit.UnitId && battle.Paused,
                    "portrait action changed selection or battle clock");
                PressSound(portraitButton);
                await Frames(4);
                Check(portraitButton.text==before && battle.SelectedUnitId==unit.UnitId,"portrait did not return");
            }
            foreach(var item in new (string label,RtsTacticalOrder? order)[]{
                ("坚守",RtsTacticalOrder.Hold),("出击",RtsTacticalOrder.Charge),
                ("回撤",RtsTacticalOrder.Recall),("归队",null),("坚守",RtsTacticalOrder.Hold)})
            {
                PressSound(root.Q<Button>("field-order-"+item.label));
                await Frames(4);
                Check(unit.OrderOverride==item.order && sim.PlayerAiAutoControl,"order "+item.label);
                Check(sim.Units.All(u=>u==unit || !u.OrderOverride.HasValue),"other regiments lost control");
            }
            PressSound(root.Q<Button>("field-order-auto"));
            await Frames(3);
            Check(sim.PlayerAiAutoControl && unit.OrderOverride==null,"army command restore");
            battle.SelectedUnitId=enemy.UnitId;
            await Frames(4);
            Check(root.Q<Button>("field-order-坚守")==null,"enemy exposed player commands");
            Check(Standard("field-unit-flag").Equals(enemyFlag),"opposing standard did not change");
            PressSound(root.Q<Button>("field-deselect"));
            await Frames(4);
            Check(battle.SelectedUnitId<0 && console.resolvedStyle.display==DisplayStyle.None,
                "regiment controls still open after clearing selection");
            Report("COMMAND player="+unit.UnitId+" enemy="+enemy.UnitId+" hold charge recall release AI and enemy lock passed");
            // Do not carry the preceding button confirmation into the next sound capture.
            await Frames(14);
        }

        static Texture2D battleFrame;
        static void CaptureBattleFrame(string name,int number)
        {
            if(captureDirectory==null)return;
            var path=Path.Combine(captureDirectory,name);
            if(number==0)Directory.CreateDirectory(path);
            var active=RenderTexture.active;
            try
            {
                if(!battleFrame)battleFrame=new Texture2D(view.width,view.height,TextureFormat.RGB24,false);
                RenderTexture.active=view;
                battleFrame.ReadPixels(new Rect(0,0,view.width,view.height),0,0,false);
                File.WriteAllBytes(Path.Combine(path,number.ToString("00000")+".jpg"),battleFrame.EncodeToJPG(93));
            }
            finally { RenderTexture.active=active; }
        }

        static async Task CheckBattlePlay()
        {
            string[] arguments=Environment.GetCommandLineArgs();
            int output=Array.IndexOf(arguments,"-battleFrames");
            if(output>=0 && output+1<arguments.Length)captureDirectory=arguments[output+1];
            var sound=app.Sounds;
            await Wait(()=>sound!=null && sound.Ready,"sound bank",30);
            int old=Time.captureFramerate,vsync=QualitySettings.vSyncCount,target=Application.targetFrameRate;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=30;
            Time.captureFramerate=30;
            Check(AudioRenderer.Start(),"cannot start audio renderer");
            try
            {
                sound.ResetLevels();
                var peer=demo.ChartSites.First(t=>!t.Village && t.City?.Realm!=null && t.City.Realm!=site.City.Realm);
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                app.SetFieldSaveTestPause(false);
                await Frames(6);
                if(Array.IndexOf(arguments,"-battleArmyMotion")>=0) { await CheckArmyMotion(peer); return; }
                if(Array.IndexOf(arguments,"-battleGuardMotion")>=0) { await CheckSiegePlay(); return; }
                if(Array.IndexOf(arguments,"-battleMotion")>=0) { await CheckFormationMotion(peer); return; }
                if(Array.IndexOf(arguments,"-battleDrills")>=0)
                {
                    await CheckDrillControls();
                    return;
                }
                if(Array.IndexOf(arguments,"-battleArmourAudit")>=0)
                {
                    await CheckMilitaryDress();
                    return;
                }
                if(Array.IndexOf(arguments,"-battleFigures")>=0)
                {
                    await ReviewMilitaryDress();
                    return;
                }
                if(Array.IndexOf(arguments,"-battleCampaign")>=0)
                {
                    await CheckCampaignPlay(peer);
                    return;
                }
                if(Array.IndexOf(arguments,"-battleSea")>=0)
                {
                    app.ShowSoundWeather(false);
                    await CheckJointArms(peer,true);
                    return;
                }
                foreach(var era in new[]{RtsBattleEra.EastVsWestGunpowder,RtsBattleEra.Classic})
                {
                    var encounter=new TownArmyMapLayer.FieldBattleEncounter {
                        Tile=site.Tile,Location=site.Location,AttackerRealm=peer.City.Realm,DefenderRealm=site.City.Realm,
                        AttackerTotal=1850,DefenderTotal=1850 };
                    demo.OpenFieldBattle(encounter,era);
                    try
                    {
                        var battle=demo.ActiveFieldBattle;
                        Check(battle!=null,"no encounter");
                        var sim=battle.Sim;
                        string key=era==RtsBattleEra.Classic?"melee":"battery";
                        battle.SpeedMultiplier=2f;
                        Heard.Clear();
                        await RecordSound(key,160);
                        Report($"BATTLE {key} units={sim.Units.Count} contacts={battle.ContactCount} effects={battle.ContactEffects} shells={sim.TotalCannonSalvos} volleys={sim.TotalArrowVolleys} time={sim.Elapsed:F2} ppt={nav.PixelsPerTile:F1}");
                        Shot(key);
                        if(key=="melee")
                        {
                            await RecordSound("clash",140);
                            Report($"MELEE contacts={battle.ContactCount} effects={battle.ContactEffects} guards={sim.Parries} breaks={sim.GuardsBroken}");
                            Shot("clash");
                        }
                        if(key=="melee")
                        {
                            await RecordSound("guard",90,()=>battle.VisibleBursts>0);
                            Check(battle.VisibleBursts>0,"combat flash missing");
                            Report($"MELEE active sparks={battle.VisibleBursts}");
                        }
                        battle.Paused=true;
                        var u=sim.Units.First(r=>r.IsAlive);
                        await CentreOn(battle.OffsetMetres(u.X,u.Z),Mathf.PI*2/app.World.Width/battle.RadiansPerMetre*68f);
                        await Frames(4);
                        Shot(key+"-close");
                        Report($"FILES {key} losses={battle.PlayedFalls} alive={sim.Units.Sum(r=>r.SoldiersAlive)}");
                        if(key=="melee")
                        {
                            var foe=sim.Units.First(r=>r.Side!=u.Side && r.IsAlive);
                            float ruler=Mathf.PI*2/app.World.Width/battle.RadiansPerMetre;
                            await CentreOn(battle.OffsetMetres((u.X+foe.X)*.5f,(u.Z+foe.Z)*.5f),ruler*(nav.BattleClose*.915f));
                            battle.SpeedMultiplier=1f;
                            battle.Paused=false;
                            await RecordSound("infantry",148);
                            Shot("infantry");
                            Report($"CLOSE {nav.PixelsPerTile/ruler:F2} px/m tilt={nav.StreetTilt*Mathf.Rad2Deg:F1} falls={battle.PlayedFalls} colour={QualitySettings.activeColorSpace}");
                            if(Array.IndexOf(arguments,"-battleLight")>=0)
                            {
                                battle.Paused=true;
                                foreach(int hour in new[]{0,8,12})
                                {
                                    double offset=hour/24.0-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                                    app.World.Day+=offset-Math.Floor(offset);
                                    await Frames(24);
                                    Shot("infantry-"+hour);
                                    Report($"LOCAL {hour} calendar={app.CalendarDay:F6} world={app.World.Day:F6}");
                                }
                                return;
                            }
                        }
                        if(key=="battery")
                        {
                            battle.Paused=false;
                            battle.SpeedMultiplier=1;
                            await RecordSound("volley",130);
                            Shot("volley");
                            await CheckRegimentControls(battle);
                        }
                    }
                    finally { demo.CloseFieldBattle(false); }
                    await Frames(3);
                    Check(app.GetComponentInChildren<UIDocument>().rootVisualElement.Q("ecDesk")?.resolvedStyle.display==DisplayStyle.Flex,
                        "surface toolbar did not return");
                }
                app.ShowSoundWeather(false);
                await CheckSiegePlay();
                await CheckJointArms(peer);
            }
            finally
            {
                if(battleFrame)UnityEngine.Object.Destroy(battleFrame);
                sound.Silence();
                AudioRenderer.Stop();
                Time.captureFramerate=old;
                QualitySettings.vSyncCount=vsync;
                Application.targetFrameRate=target;
            }
        }

        sealed class BattleTech : IMilitaryTechnology
        {
            public int Tier;
            public int EpochOf(string culture)=>Tier;
            public bool CanTrain(string culture,EeUnitSpec spec)=>spec.EpochTier<=Tier;
        }

        static async Task CheckJointArms(TownSite peer,bool seaOnly=false)
        {
            var world=site.City.World;
            var a=peer.City.Realm;
            var b=site.City.Realm;
            var map=world.Map;
            var original=EeUnitCatalog.Technology;
            var technology=new BattleTech {Tier=4};
            EeUnitCatalog.Technology=technology;
            // This is a disposable, seeded player world. No production
            // technology, templates or save files are changed by this probe.
            bool clean=true;
            try
            {
                foreach(var realm in new[]{a,b})
                    foreach(var works in EeCityMilitarySystem.GetOrSyncCityProfile(world,realm.Capital).Slots)works.Level=9;
                var coast=default(FlatBattleShore);
                int sea=-1,land=-1;
                float metre=TownBattlefieldView.NominalMetre(map,Mathf.PI*2/map.Width);
                for(int t=map.Count/3; t<map.Count*2/3 && coast==null;t++)
                {
                    if(!map.Walkable(t))continue;
                    for(int d=0;d<4;d++)
                    {
                        int wet=map.Neighbor(t,d);
                        if(wet<0 || !EeCityMilitarySystem.IsSeaTile(map,wet) ||
                            !FlatBattleShore.TryFit(map,wet,t,true,metre,out coast))continue;
                        sea=wet;land=t;break;
                    }
                }
                Check(coast!=null,"no SW3 shoreline");
                foreach(string scenario in new[]{"combined","naval","littoral"})
                {
                    bool field=scenario=="combined",ocean=scenario=="naval";
                    if(field && seaOnly)continue;
                    technology.Tier=field?4:9;
                    var point=field?site.Location:ocean?PlanetCoordinateSystem.FromMapUV((sea%map.Width+.5)/map.Width,
                        (sea/map.Width+.5)/map.Height):new PlanetLocation(coast.Center.Longitude*Math.PI/180,coast.Center.Latitude*Math.PI/180);
                    var encounter=new TownArmyMapLayer.FieldBattleEncounter
                    {
                        Tile=field?site.Tile:ocean?sea:land,Location=point,
                        Theater=field?EeBattleTheater.Land:ocean?EeBattleTheater.Naval:EeBattleTheater.Littoral,
                        AttackerRealm=a,DefenderRealm=b,AttackerTotal=1800,DefenderTotal=1700,
                        AttackerFleet=field?null:new FleetData {id=56001,kingdom_id=a.Id,home_city_id=a.Capital.Id,
                            zone_id=sea,warships=12,transports=4,org=100,task="patrol"},
                        DefenderFleet=ocean?new FleetData {id=56002,kingdom_id=b.Id,home_city_id=b.Capital.Id,
                            zone_id=sea,warships=11,transports=2,org=99,task="patrol"}:null,
                        Shore=field || ocean ? null : coast
                    };
                    double midday=.5-point.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=midday-Math.Floor(midday);
                    demo.OpenFieldBattle(encounter,RtsBattleEra.Classic);
                    try
                    {
                        var battle=demo.ActiveFieldBattle;
                        Check(battle!=null,scenario+" missing");
                        float pixels=(Mathf.PI*2/map.Width)/battle.RadiansPerMetre;
                        battle.SpeedMultiplier=1.65f;
                        await CentreOn(point,pixels*(field?16f:12f));
                        Heard.Clear();
                        float penetration=0;
                        bool MeasureHulls()
                        {
                            penetration=Mathf.Max(penetration,battle.FleetPenetration());
                            return false;
                        }
                        await RecordSound(scenario,180,MeasureHulls);
                        var sim=battle.Sim;
                        Report($"THEATER {scenario} units={sim.Units.Count} plans={sim.PlansIssued} contacts={battle.ContactCount} effects={battle.ContactEffects} teams={string.Join(",",sim.Units.Select(u=>u.EeSpec?.Id).Distinct())}");
                        Shot(scenario);
                        if(!field)
                        {
                            var water=GameObject.Find("战场水面").GetComponent<MeshRenderer>();
                            var mat=water.sharedMaterial;
                            Report($"WATER {scenario} gear={mat.GetFloat("_VendorWaterReady")} size={mat.GetVector("_ArenaExtent")} shore={mat.GetVector("_ArenaShore")} marks={sim.GroundMarks.Count} normals={mat.GetTexture("_VendorOceanNormal")?.name} sky={mat.GetFloat("_FlatDayNight")}");
                            clean&=ocean ? CheckOpenWater() && sim.GroundMarks.Count==0 && sim.Deserters.Count==0 &&
                                !Heard.Contains("Hooves") :
                                sim.GroundMarks.All(mark=>sim.SeaOnWestSide?mark.X>=sim.ShorelineX:mark.X<=sim.ShorelineX);
                            if(seaOnly)
                            {
                                battle.Paused=true;
                                water.enabled=false;
                                await Frames(4);
                                Shot(scenario+"-without");
                                water.enabled=true;
                                battle.Paused=false;
                            }
                            var ship=sim.Units.First(x=>x.IsAlive && x.Domain==EeDomain.Sea);
                            // Frame the moving formation rather than its starting point.
                            var hulls=sim.Units.Where(x=>x.IsAlive && x.Domain==EeDomain.Sea && x.Side==ship.Side);
                            float cx=hulls.Average(x=>x.X), cz=hulls.Average(x=>x.Z);
                            await CentreOn(battle.OffsetMetres(cx,cz),pixels*40);
                            await RecordSound(scenario+"-close",110,MeasureHulls);
                            Shot(scenario+"-close");
                            Report($"HULL {scenario} overlap={penetration:F3}");
                            clean&=penetration<.18f;
                            if(seaOnly && ocean)
                            {
                                // Deliberate loss in the fixture only. Never include it
                                // in the ordinary review capture or a campaign save.
                                battle.Paused=true;
                                await CentreOn(battle.OffsetMetres(ship.X,ship.Z),pixels*50);
                                battle.Paused=false;
                                ship.ApplyDamage(ship.MaxHp*8,true,true);
                                await Frames(13);
                                Shot("foundering");
                                Report($"HULL sinking={battle.HullsUnder}");
                                clean&=battle.HullsUnder>0;
                                await Frames(64);
                                clean&=battle.HullsUnder==0;
                            }
                        }
                        Check(sim.Units.Count>=4 && sim.PlansIssued>0 && battle.ContactCount>0 && battle.ContactEffects>0,
                            "inactive "+scenario);
                        if(field)
                        {
                            var contact=sim.Units.Where(x=>x.IsAlive && x.Arm==RtsArmType.Infantry)
                                .OrderByDescending(x=>x.LastStrikeAt).FirstOrDefault();
                            if(contact!=null)
                            {
                                var opponent=sim.Units.FirstOrDefault(x=>x.UnitId==contact.TargetUnitId && x.IsAlive);
                                float tx=opponent==null?contact.X:(contact.X+opponent.X)*.5f;
                                float tz=opponent==null?contact.Z:(contact.Z+opponent.Z)*.5f;
                                battle.Paused=true;
                                await CentreOn(battle.OffsetMetres(tx,tz),pixels*nav.BattleClose*.856f);
                                battle.SpeedMultiplier=1;
                                battle.Paused=false;
                                await RecordSound("shieldwall",148);
                                Shot("shieldwall");
                            }
                            var pick=sim.Units.Where(x=>x.IsAlive && x.Domain==EeDomain.Land)
                                .OrderByDescending(x=>x.Arm==RtsArmType.Infantry).ThenByDescending(x=>x.LastStrikeAt).FirstOrDefault();
                            if(pick!=null)
                            {
                                battle.Paused=true;
                                await CentreOn(battle.OffsetMetres(pick.X,pick.Z),pixels*43);
                                battle.SpeedMultiplier=1.3f;
                                battle.Paused=false;
                                await RecordSound("ranks",129);
                                Shot("ranks");
                            }
                        }
                    }
                    finally {demo.CloseFieldBattle(false);}
                }
            }
            finally { EeUnitCatalog.Technology=original; }
            Check(clean,"check water, land cues, hull spacing and sinking");
        }

        static bool CheckOpenWater()
        {
            var previous=RenderTexture.active;
            var screen=new Texture2D(view.width,view.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=view;
                screen.ReadPixels(new Rect(0,0,view.width,view.height),0,0,false);
                var pixels=screen.GetRawTextureData<Color32>();
                int total=0, pale=0, blue=0;
                // Probe the sea inside the tactical patch. Exclude the central fleet.
                for(int y=view.height*35/100;y<view.height*65/100;y+=3)
                for(int x=view.width*35/100;x<view.width*65/100;x+=3)
                {
                    var p=pixels[y*view.width+x];
                    if(p.r>185 && p.g>185 && p.b>185)pale++;
                    if(p.b>p.r+24 && p.g>p.r+14)blue++;
                    total++;
                }
                Report($"WATER blue={blue}/{total} white={pale}/{total}");
                return blue>.74f*total && pale<.07f*total;
            }
            finally {RenderTexture.active=previous; UnityEngine.Object.Destroy(screen);}
        }

        static async Task CheckSiegePlay()
        {
            CityMapLayer.PreviewEra=2;
            float unit=Mathf.PI*2/app.World.Width/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            var city=site.City;
            var army=CorpsSystem.Of(city.Realm);
            var post=new CorpsData {id=city.World.TakeRecordId(),serial=98,kingdom_id=city.Realm.Id,home_city_id=city.Id,
                zone_id=site.Tile,target_zone_id=site.Tile,sector_city_id=city.Id,arm=(int)CorpsArmSystem.Arm.Infantry,
                task="defend",strength=42,full=42,org=100};
            army.Add(post);
            try
            {
                await CentreOn(site.Location,unit*4.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetOpacity>.999f &&
                    demo.Streets.Rings.Count>0 && demo.Streets.HousesDrawn>0,"walled district",120);
                var town=demo.Streets;
                // Prewarmed street outlines can be replaced by a completed
                // survey on the next frame. Never keep a portal from the old plan.
                await Frames(55);
                var outer=town.Rings.First(w=>w.Rank==0);
                var opening=Enumerable.Range(0,20).Select(outer.HitSpan).Where(town.CanPractice)
                    .OrderByDescending(e=>e.Length).First();
                Report(TownDemoView.CheckSortieMotion());
                ulong initial=TownWallDefense.DamageStages(city,site.Key,site.Tile);
                BeginGuardMotion(town);
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-battleGuardMotion")>=0)
                {
                    foreach(var gate in town.WatchPosts.ToArray())
                    {
                        var point=new Vector2((float)gate.X,(float)gate.Y);
                        await CentreOn(site.Offset(point*CityViewTerrain.TownMetresPerCityMetre),unit*30);
                        await Frames(8);
                        if(town.WatchDrawn<1)continue;
                        await RecordSound("gate-watch",60);
                        Shot("gate-watch");
                        break;
                    }
                    Report($"WATCH stationary={town.WatchProbe.Gate} posts={town.WatchPosts.Count()} visible={town.WatchDrawn}");
                    Check(town.WatchProbe.Gate>=30,"did not observe the gate guard");
                }
                Check(town.ToggleExercise(opening.Section),"could not open wall drill");
                var contact=town.Contact;
                var aim=new Vector3((float)contact.Centre.X,0,(float)contact.Centre.Y);
                await CentreOn(site.Offset(new Vector2(aim.x,aim.z)*CityViewTerrain.TownMetresPerCityMetre),unit*26);
                Report($"Aim {contact.Section} site={site.Key}/{town.Site?.Key} now={town.Frame.Centre} expected={aim} error={(town.Frame.Centre-aim).magnitude:F2} ppm={town.Frame.PixelsPerMetre:F2} town={town.Visible}");
                Report($"EXERCISE begin {town.WalkClock} target={town.Contact.Centre.X},{town.Contact.Centre.Y} guard={TownWallDefense.PresentInfantry(city,site.Key,site.Tile)}");
                Heard.Clear();
                await RecordSound("wall-climb",187);
                Report($"EXERCISE at {town.WalkClock} centre={town.Frame.Centre} target={town.Contact.Centre.X},{town.Contact.Centre.Y} guard={TownWallDefense.PresentInfantry(city,site.Key,site.Tile)} site={town.Site?.Key}");
                Report($"SIEGE drill section={opening.Section} rank={outer.Rank} guards={town.WallGuardCount} attackers={town.WallOpponents} exercise={town.Exercising} stage={town.ContactStage}");
                Shot("wall-climb");
                bool testedActors=town.WallGuardCount>0 && town.WallOpponents>0;
                await RecordSound("wall-flight",98,()=>town.IncomingShot);
                Shot("wall-flight");
                Report($"CREW drill assigned={town.BatteryCrewCount} diversions={town.StreetRetreats}");
                Check(town.BatteryCrewCount==2,"missing operators");
                await RecordSound("wall-impact",102,()=>town.SiegeStrikes>0);
                await Frames(5);
                Shot("wall-impact");
                await RecordSound("wall-breach",245,()=>town.SiegeBreaches>0);
                await Frames(10);
                Shot("wall-breach");
                Report($"SIEGE shots={town.SiegeShots} strikes={town.SiegeStrikes} breaches={town.SiegeBreaches} stage={town.ContactStage} fire={town.VisibleFires} smoke={town.SmokePlumes} clips={string.Join(",",Heard)}");
                await RecordSound("wall-rush",168);
                Shot("wall-rush");
                Report($"BREACH path={town.HasPassage} pending={town.PassagePending} through={town.InsideCount} guards={town.WallGuardCount}");
                Check(testedActors,"no real drill participants");
                Check(town.SiegeShots==3 && town.SiegeStrikes==3 && town.SiegeBreaches==1,"one event per shot");
                Check(Heard.Contains("Breach") && Heard.Contains("Burning") && (Heard.Contains("Thrower") || Heard.Contains("Cannon")),"missing siege audio");
                Check(initial==TownWallDefense.DamageStages(city,site.Key,site.Tile) && town.ToggleExercise(opening.Section),"drill changed campaign");
                await Frames(8);
                Shot("wall-restored");
                await CheckCampaignSiege(town);
                EndGuardMotion(town);
            }
            finally
            {
                army.Remove(post);
                CityMapLayer.PreviewEra=-1;
            }
        }

        static async Task CheckCampaignSiege(LivingCitySurface town)
        {
            var city=site.City;
            var world=city.World;
            var foe=demo.ChartSites.First(t=>!t.Village && t.City?.Realm!=null && t.City.Realm!=city.Realm).City.Realm;
            var direction=new[]{-world.Width,1,world.Width,-1};
            var outer=town.Rings.First(w=>w.Rank==0);
            var face=Enumerable.Range(0,4).Where(f=>world.CellAt(site.Tile+direction[f])?.IsWater==false)
                .Where(f=>town.CanPractice(outer.HitSpan(5*f+1))).OrderByDescending(f=>outer.HitSpan(5*f+1).Length)
                .DefaultIfEmpty(-1).First();
            Check(face>=0,"no usable curtain for campaign siege");
            var force=CorpsSystem.Of(foe);
            CorpsData Attack(CorpsArmSystem.Arm arm,int strength)
            {
                var c=new CorpsData { id=world.TakeRecordId(),serial=force.Count+1,kingdom_id=foe.Id,home_city_id=foe.Capital.Id,
                    zone_id=site.Tile+direction[face],target_zone_id=site.Tile,sector_city_id=city.Id,arm=(int)arm,
                    task="attack",strength=strength,full=strength,org=100,supply=1 };
                force.Add(c);
                return c;
            }
            var gun=Attack(CorpsArmSystem.Arm.Artillery,60);
            var line=Attack(CorpsArmSystem.Arm.Infantry,264);
            int month=world.Month;
            try
            {
                WorldOps.StartWar(world,foe,city.Realm);
                // Publish the actual monthly watch before running the front.
                // The QA era controls the art only; make the test post match
                // the campaign's own defensive ring mask if already fortified.
                world.Month=month+2;
                town.Town.PublishWallWatch();
                int mask=town.Town.StandingWallRingsMask;
                TownWallDefense.Sync(city,site.Key,site.Tile,2,6,mask);
                var order=new List<CorpsData>{gun,line};
                var volley=typeof(TownWallDefense).GetMethod("ResolveVolleys",BindingFlags.NonPublic|BindingFlags.Static);
                Check(volley!=null,"siege resolution entry");
                int section=face*5+1;
                // This isolated scenario advances the front's monthly volley
                // gate twice. It does not manufacture wall hit points or hits.
                for(int n=0;n<3;n++)
                {
                    world.Month=month+n;
                    volley.Invoke(null,new object[]{city,order});
                    Check(TownWallDefense.DamageStage(city,site.Key,site.Tile,section)==n+1,"wrong volley "+n);
                }
                Check(TownWallDefense.TryGetContact(city,site.Key,site.Tile,out var contact) &&
                    contact.HasAssaultInfantry && contact.Side==face,"assault contact missing");
                int shots=town.SiegeShots, hits=town.SiegeStrikes, gaps=town.SiegeBreaches;
                Heard.Clear();
                Report($"CAMPAIGN begin {site.Key} face={face} section={section} month={world.Month} crew={gun.id} escort={line.id}");
                demo.OpenSiegeBattle(new TownArmyMapLayer.SiegeBattleEncounter { CityId=city.Id,CityName=site.Name,
                    Tile=site.Tile,Location=site.Location,AttackerRealm=foe,DefenderRealm=city.Realm,AttackerTotal=324,DefenderTotal=42 });
                int crew=0;
                await RecordSound("assault",240,()=>{crew=Math.Max(crew,town.BatteryCrewCount);return false;});
                Shot("assault");
                var target=town.SiegeTarget();
                var distance=(town.Frame.Centre-new Vector3((float)target.Centre.X,0,(float)target.Centre.Y)).magnitude;
                Report($"CAMPAIGN wall={target.Section} on={town.Contact.Section} month={world.Month} stage={town.ContactStage} centreError={distance:F2} ppm={town.Frame.PixelsPerMetre:F2} shots={town.SiegeShots-shots} hits={town.SiegeStrikes-hits} gaps={town.SiegeBreaches-gaps} crew={crew} defenders={town.WallGuardCount} through={town.InsideCount} path={town.HasPassage} diversions={town.StreetRetreats}");
                Report($"CAMPAIGN position={town.Frame.Centre} target=({target.Centre.X:F1},{target.Centre.Y:F1})");
                Report($"CAMPAIGN liveMask={mask}/{TownWallDefense.StandingRingsMask(city,site.Key,site.Tile)} coreDamage={TownWallDefense.DamageStages(city,site.Key,site.Tile)} mapDamage={demo.SiegeMarks(site)?.Damage} last={TownWallDefense.TryGetLastVolley(city,site.Key,site.Tile,out var last)} gun={last.Company} lastMonth={last.Month}");
                Check(!town.Exercising && target.Section==section && distance<1.5f && town.Frame.PixelsPerMetre>16,"camera missed the real curtain");
                Check(crew==2 && town.SiegeShots-shots==1 && town.SiegeStrikes-hits==1 && town.SiegeBreaches-gaps==1,"one real battery volley");
                Check(town.HasPassage && town.InsideCount>0 && town.WallGuardCount>0,"no campaign breach response");
                Check(TownWallDefense.DamageStage(city,site.Key,site.Tile,section)==3 && gun.strength==60 && line.strength==264,
                    "observing changed campaign units or damage");
            }
            finally {force.Remove(gun);force.Remove(line);world.Month=month;}
        }
    }
}
#endif
