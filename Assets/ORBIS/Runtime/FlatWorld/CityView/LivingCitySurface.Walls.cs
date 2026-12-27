using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        static readonly Unity.Profiling.ProfilerMarker timeWallSpans=new("ORBIS.Walls.Spans");
        static readonly Unity.Profiling.ProfilerMarker timeWallJoins=new("ORBIS.Walls.Joins");
        static readonly Unity.Profiling.ProfilerMarker timeCanal=new("ORBIS.Walls.Canal");
        static readonly Unity.Profiling.ProfilerMarker timePortals=new("ORBIS.Walls.Portals");
        static readonly Unity.Profiling.ProfilerMarker timeWallScene=new("ORBIS.Walls.Scene");
        static readonly Unity.Profiling.ProfilerMarker timeHeritage=new("ORBIS.Walls.Heritage");
        Dictionary<int,Mesh> wallArt => activeArt.Walls;
        List<CityStreetWallPlan> rings,entranceWalls;
        CityGateStandard gateStandard;
        bool checkedFlag,flyFlag;
        bool NationalColours()
        {
            if(!checkedFlag)
            {
                checkedFlag=true;
                gateStandard??=new CityGateStandard(false);
                flyFlag=gateStandard.Fly(site?.City,Time.unscaledTime,WatchTime,StandardWind,WatchRain);
            }
            return flyFlag;
        }

        void RaiseStandard(Vector3 at,Quaternion rot,int tier,CityStreetHouses.Region style,float size=1)
        {
            if(!NationalColours())return;
            var mast=at+Vector3.up*(CityGateStandard.Foot(tier,style)*size);
            Enqueue(Part(WallPart.Standard,tier),Matrix4x4.TRS(mast,rot,Vector3.one*size));
            Enqueue(finest ? gateStandard.Cloth : gateStandard.Overview,
                Matrix4x4.TRS(mast,Quaternion.identity,Vector3.one*size));
        }

        internal Vector3 StandardWind => (districtOwner??this).squareWind;
        internal float StandardClock => WatchTime;
        CitySiegeMarks marks;
        int taken;
        int closedSides;
        readonly ulong[] wallOpenings=new ulong[3];
        int wallsLost;
        internal int CurtainsDrawn { get; private set; }
        internal int PortalsDrawn { get; private set; }
        internal IReadOnlyList<CityStreetWallPlan> Rings => rings;
        partial void DrawWallJoins(CityStreetWallPlan ring,int tier,bool fallen,CitySiegeMarks attacks);
        partial void ReleaseWallJoins();
        partial void BentCurtain(CityStreetWallPlan.Span span,ref bool handled);
        partial void CompactGate(CityStreetWallPlan.Portal gate,ref bool compact);

        Mesh WallMesh(WallPart part,int tier,bool detail)
        {
            var cache=districtOwner!=null && districtOwner.region==region ? districtOwner.wallArt : wallArt;
            int key=((int)part*8+tier)*2+(detail?1:0);
            if (cache.TryGetValue(key,out var model)) return model;
            BuiltModel();
            return cache[key]=CityStreetRampartArt.Make(part,tier,region,detail);
        }

        Mesh Part(WallPart part,int tier)
        {
            bool changes=!(tier==1 && part is WallPart.Tower or WallPart.Gate);
            var model=WallMesh(part,tier,finest && changes);
            if (primeDetail && changes)
            {
                WallMesh(part,tier,true);
                if (primeDetail && tier>1 && part==WallPart.Tower) WallMesh(WallPart.Steps,tier,true);
                if (primeDetail && tier>1 && part==WallPart.Gate) WallMesh(WallPart.Standard,tier,true);
            }
            return model;
        }
        int Tier(CityStreetWallPlan ring) => Tier(ring,Town);
        static int Tier(CityStreetWallPlan ring,TownSettlement town) => ring.Timber ? 1 :
            ring.Wall.Era>=3 || ring.Wall.PioneerRing<0 && (town?.CompletedFortificationTier??0)>=3 ? 3 : 2;
        bool Fallen(CityStreetWallPlan ring) => ring.Rank>=0 && ring.Rank<taken;
        CitySiegeMarks Damage(CityStreetWallPlan ring) => VisibleDamage(ring);
        // A lamp or bench must clear even a lowered portcullis and a raised
        // bridge. Its survey does not change when the street closes at dusk.
        const int AllGateFaces=(1<<TownFortifications.Sides)-1;
        bool SealedByWall(CityPoint a,CityPoint b)=>SealedByWall(a,b,closedSides);
        bool SealedByWall(CityPoint a,CityPoint b,int mask)
        {
            foreach (var ring in rings)
                if (!Fallen(ring) && ring.Blocks(a,b,mask,Damage(ring))) return true;
            return CrossesGateCourt(a,b,mask);
        }
        void DrawWalls(CitySiegeMarks active,float dt)
        {
            if(rings==null)rings=entranceWalls??EntryWallSurvey();
            else if(entranceWalls!=null || wallEntrance?.Unbound==true)
            {
                // Recovery can install a fresh survey before the first draw.
                ClearWallEntrance();
                ReleaseWallJoins();
            }
            entranceWalls=null;
            marks=ReadAssault(active,dt);
            int count=0;
            foreach (var r in rings) if (r.Rank>=0) count++;
            taken=marks==null ? 0 : Math.Min(marks.FallenWalls,
                marks.Remaining>0 || marks.FallenWalls==0 ? Math.Max(0,count-1) : count);
            ReadBattery();
            // Only stage 3 changes the graph. Chipped blocks, smoke and
            // masonry work must not evict the citizens building that wall.
            bool changed=wallsLost!=taken;
            wallsLost=taken;
            foreach(var ring in rings)
            {
                if((uint)ring.Rank>=wallOpenings.Length)continue;
                ulong sections=Damage(ring)?.Damage??0;
                ulong gaps=sections & (sections>>1) & 0x5555555555UL;
                changed|=wallOpenings[ring.Rank]!=gaps;
                wallOpenings[ring.Rank]=gaps;
            }
            CurtainsDrawn=PortalsDrawn=0;
            bool surveyDoors=!surveyedGateWorks;
            PrepareGateWorks();
            if(surveyDoors || changed)MeasureDoorways();
            UpdateGates(dt);
            BeginMarketVisits();
            if(changed) { ReleaseRoutes();ClearTransit(); }
            AlignAssault();
            PrepareGarrison();
            checkedFlag=false;
            foreach (var ring in rings)
            {
                UpdateTwinVisibility(ring);
                int tier=Tier(ring);
                float height=CityStreetRampartArt.Height(tier);
                bool fallen=Fallen(ring);
                var attacks=Damage(ring);
                double watch=0;
                ProfileStreetPhase("detail");
                using(timeWallSpans.Auto())
                foreach (var span in ring.Spans)
                {
                    watch+=span.Length;
                    if (span.Gate>=0 || SharedElsewhere(ring,span.Centre)) { watch=0; continue; }
                    bool tower=watch>(ring.Timber?69:84);
                    if (tower) watch=0;
                    var at=P(span.Centre);
                    if(!frame.Visible(at+Vector3.up*(height*.5f),18)) continue;
                    int stage=fallen?3:ring.SpanStage(span,attacks);
                    var part=stage switch { 3=>WallPart.Rubble, 2=>WallPart.Ruined, 1=>WallPart.Chipped, _=>WallPart.Curtain };
                    var rot=Quaternion.LookRotation(P(span.Outside)*-1,Vector3.up);
                    float w=(float)span.Length;
                    bool joined=false;
                    if (stage==0) BentCurtain(span,ref joined);
                    var course=stage==0?plan.Layout.WallAt(span.Centre):default;
                    if (!joined) PlaceStructure(Part(part,course.TierOf(tier)),at,rot,new Vector3(w*.1f,course.Height,1));
                    CurtainsDrawn++;
                    if(stage>0) DrawWallLoss(ring,span.Section,span.Centre,at,rot,stage,tier);
                    if (!tower || course.Unfinished || stage>=2 || w<4.5f || (Engaged && ring==front && contact.Centre.Equals(span.Centre))) continue;
                    bool nearGate=false;
                    foreach (var gate in ring.Portals)
                        if (CityPoint.Distance(gate.Centre,span.Centre)<gate.Width*.5+10) { nearGate=true; break; }
                    if (!nearGate) DrawWatchTower(ring,span,at,rot,course.TierOf(tier));
                }
                ProfileStreetPhase("wall-spans");
                ProfileStreetPhase("detail");
                using(timeWallJoins.Auto())DrawWallJoins(ring,tier,fallen,attacks);
                ProfileStreetPhase("wall-joins");
                ProfileStreetPhase("detail");
                using(timeCanal.Auto())DrawCanal(ring,tier,attacks);
                ProfileStreetPhase("canal");
                ProfileStreetPhase("detail");
                using(timePortals.Auto())
                foreach (var gate in ring.Portals)
                {
                    if(SharedElsewhere(ring,gate.Centre))continue;
                    bool broken=fallen || ring.GateLost(gate,attacks);
                    int first=broken ? -1 : AssignGate(gate);
                    var at=P(gate.Centre,(float)plan.Layout.BridgeHeight(gate.Centre));
                    if(!frame.Visible(at+Vector3.up*height,28)) continue;
                    var rot=Quaternion.LookRotation(-P(gate.Outside),Vector3.up);
                    var course=broken?default:plan.Layout.WallAt(gate.Centre);
                    int gateTier=course.TierOf(tier);
                    float k=(float)gate.Width/(gateTier==1?5.5f:8.4f);
                    var lintel=broken?WallPart.Rubble:course.FramedGate?WallPart.GateFrame:WallPart.Gate;
                    PlaceStructure(Part(lintel,gateTier),at,rot,new Vector3(k,1,1));
                    if (attacks!=null && ring.HitSpan(gate.Section).Length<=0)
                        DrawWallLoss(ring,gate.Section,gate.Centre,at,rot,CityStreetWallPlan.Stage(attacks,gate.Section),tier);
                    if (broken) continue;
                    bool compact=false;
                    CompactGate(gate,ref compact);
                    float gateHeight=CityStreetRampartArt.Height(gateTier);
                    if (gateTier>1)
                    {
                        var pier=course.FramedGate?Part(WallPart.GatePierCourse,gateTier):
                            compact ? WatchModel(WatchPiece.Pier,gateTier) : Part(WallPart.GateTower,gateTier);
                        float half=compact?.63f:2.46f;
                        float offset=(float)gate.Width*.5f+half;
                        var size=course.FramedGate?new Vector3(half*2,(gateHeight+1.55f)*course.Height,
                            compact?3.5f:CityStreetRampartArt.Width(gateTier)+3):Vector3.one;
                        for (int sign=-1;sign<=1;sign+=2)
                            PlaceStructure(pier,at+rot*(Vector3.right*(sign*offset)),rot,size);
                    }
                    PortalsDrawn++;
                    GateSound(gate.Face,at);
                    if(!course.FramedGate)RaiseStandard(at,rot,gateTier,region);
                    DrawGateGear(gate,at,rot,gateTier,k);
                    DrawWatch(gate,rot,first);
                    if(ring.Rank==0)DrawGateVisits(gate,gateTier);
                }
                ProfileStreetPhase("portals");
            }
            ProfileStreetPhase("detail");
            using(timeWallScene.Auto())
            {
                DrawBombardment();
                DrawAssault();
                DrawMunicipalLights();
                DrawCountryPost();
                ObserveWatch();
            }
            ProfileStreetPhase("wall-scene");
        }

        void DrawLeaves(CityStreetWallPlan.Portal gate,Vector3 at,Quaternion rot,int tier,float scale,float t)
        {
            // A broad joint outlet can be more than twenty metres across.
            // Fold each wing back on itself instead of sweeping a neighbouring
            // dwelling or sticking a twelve-metre plank down its approach.
            float half=(float)gate.Width*.5f;
            int panels=Mathf.Max(1,Mathf.CeilToInt(half/4.41f));
            float leaf=half/panels;
            for (int sign=-1;sign<=1;sign+=2)
            {
                var hinge=at+rot*(Vector3.right*(sign*half));
                for (int j=0;j<panels;j++)
                {
                    var spin=rot*Quaternion.Euler(0,sign*(j%2==0?1:-1)*(panels==1?89:86)*t,0);
                    var along=spin*(Vector3.right*(-sign*leaf));
                    Enqueue(Part(WallPart.Leaf,tier),Matrix4x4.TRS(hinge+along*.50f,spin,new Vector3(scale/panels,1,1)));
                    hinge+=along;
                }
            }
        }
        void ReleaseWalls()
        {
            if(gateStandard!=null)
            {
                ReleaseModel(gateStandard.CloseMesh);
                if(gateStandard.OverviewMesh)ReleaseModel(gateStandard.OverviewMesh);
            }
            gateStandard=null;
            ReleaseWallJoins();
            ReleaseCountryPost();
            ResetGateWorks();
            ResetCanal();
            farmGround=null;
            surveyedFarms=false;
            ReleaseRecovery();
            ReleaseWatchArt();
            ReleaseWatchEffects();
            ReleaseLighting();
            listening=heardStroke=false;
            ClearAssault();
            DisposeBattery();
            ClearGarrison();
            ClearWatchFrame();
            reservationsAtGates.Clear();
            patrolMask=0;
            Array.Clear(wallOpenings,0,wallOpenings.Length);
            wallsLost=0;
            rings=entranceWalls=null;
            marks=null;
            CurtainsDrawn=PortalsDrawn=closedSides=0;
            gateInitialised=false;
            lanternCount=WatchDrawn=0;
        }
    }
}
