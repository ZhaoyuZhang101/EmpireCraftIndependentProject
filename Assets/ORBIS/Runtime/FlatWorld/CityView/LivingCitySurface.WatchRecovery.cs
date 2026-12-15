using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly struct Scar
        {
            public readonly int Ring, Section, Stage;
            public readonly bool Mirrored;
            public int Facing=>Mirrored?-1:1;
            public Scar(int ring,int section,int stage,bool mirrored=false)
            { Ring=ring; Section=section; Stage=stage; Mirrored=mirrored; }
        }
        TownReconstruction recovery;
        TownRepairOrder currentRepair;
        CityBuilding repairTarget, recentIncident;
        Matrix4x4? masonryPlatform;
        int surveyedIncident;
        bool reserveRepairCrew;
        readonly Dictionary<CityBuilding,Scar> ruins=new();
        readonly CitySiegeMarks[] damagedRings=new CitySiegeMarks[3];
        readonly ulong[] surveyedStreets=new ulong[3];
        readonly ulong[] surveyedWalls=new ulong[3];
        int recoveryMask;
        bool practiceInStreet;
        internal int RuinsDrawn {get;private set;}
        internal int RepairFrames {get;private set;}
        internal float WallSpoil {get;private set;}
        internal static float SpoilRemaining(float paid)=>1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.41f,paid));
        internal CityBuilding RepairTarget => repairTarget;

        internal static string RecoveryStatus(TownSettlement town,TownReconstruction ledger)=>town.UnderSiegeBlockade ? "戒严停工" :
            town.IsNight ? "夜间停工" : ledger.State switch
            {
                TownRepairState.Alarm => "戒严停工",
                TownRepairState.NoHands => "待工匠",
                TownRepairState.ShortStock => "材料不足",
                TownRepairState.Working => ledger.Workers+" 人施工 · "+new RepairSurvey(ledger).Task,
                _ => "待排班"
            };

        internal string RecoveryLine
        {
            get
            {
                if (Exercising && practiceInStreet) return "演练 · 战损预览，未动用仓库";
                var ledger=Town?.Recovery;
                if (ledger==null || !ledger.HasLoss) return null;
                var order=ledger.Order;
                string status=RecoveryStatus(Town,ledger);
                if(WorkshopShift().Open)status+=$" · 木作坊 1 人，现场 {HandsOnSite} 人";
                string face=(order.Section/5) switch { 0=>"南",1=>"东",2=>"北",_=>"西" };
                string place=order.District ? "街区" : "城垣";
                var left=ledger.RemainingCosts();
                string issued=ledger.Funded ? "已领" : "需领";
                string supply=left.Timber+left.Stone+left.Food==0 ? "物料已全部领齐" :
                    $"全城待领　木 {left.Timber}　石 {left.Stone}　口粮 {left.Food}";
                return $"重建 · {face}{place} · {status}\n"+
                    $"本单 {ledger.Work:0}/{order.Seconds} 人秒 · {issued}木{order.Timber} 石{order.Stone} 粮{order.Grain}\n"+
                    $"剩余工序　街区 {left.Homes}　城墙 {left.Walls}　共 {Math.Ceiling(left.Seconds)} 人秒\n"+supply;
            }
        }

        int RankOfRing(int era) => CityDamageSurvey.Rank(recoveryMask,rings,era);

        CitySiegeMarks DamageFor(CityStreetWallPlan ring)
        {
            if (!Exercising && (uint)ring.Rank<damagedRings.Length &&
                damagedRings[ring.Rank] is CitySiegeMarks scar && scar.Damage!=0) return scar;
            return ring.Rank==taken ? marks : null;
        }

        void ReleaseRecovery()
        {
            if(repairTarget!=null)construction.Remove(repairTarget);
            ReserveRepairShift(false);
            recovery=null;
            recentIncident=null;
            surveyedIncident=0;
            repairTarget=null;
            joinery=null;
            joineryDistance=0;
            CheckFlourClosures();
            ruins.Clear();
            Array.Clear(damagedRings,0,damagedRings.Length);
            Array.Clear(surveyedStreets,0,surveyedStreets.Length);
            Array.Clear(surveyedWalls,0,surveyedWalls.Length);
            practiceInStreet=false;
            currentRepair=default;
            RuinsDrawn=RepairFrames=0;
            WallSpoil=0;
            ClearRepairScene();
            debris.Clear();
            repairClock=0;
        }

        void BeginRecoveryLots()
        {
            masonryPlatform=null;
            BeginWatchEffects();
            ShopLights=AviationBeacons=0;
            RuinsDrawn=RepairFrames=0;
            WallSpoil=0;
            ClearRepairScene();
            debris.Clear();
            var ledger=Town?.Recovery;
            if (ledger==null && districtOwner!=null && site.City!=null)
                ledger=TownWallDefense.RecoveryAt(site.City,site.Key,site.Tile);
            bool drill=Exercising && exerciseStage>0 && ledger==null;
            if (ledger==null && !drill)
            {
                if (recovery!=null || practiceInStreet) ReleaseRecovery();
                return;
            }

            rings ??= CityStreetWallPlan.Build(plan.City);
            int mask=TownWallDefense.StandingRingsMask(site.City,site.Key,site.Tile);
            var order=ledger?.Order ?? default;
            int incidentKey=ledger?.EmergencySite??0;
            bool changed=!ReferenceEquals(ledger,recovery) || mask!=recoveryMask || drill!=practiceInStreet || surveyedIncident!=incidentKey ||
                currentRepair.Ring!=order.Ring || currentRepair.Section!=order.Section || currentRepair.District!=order.District;
            for (int n=0;n<3;++n)
            {
                ulong homes=ledger?.District(n+1) ?? (n==0 ? exerciseMarks.Damage : 0);
                ulong wall=ledger?.Wall(n+1) ?? 0;
                changed|=surveyedStreets[n]!=homes || surveyedWalls[n]!=wall;
                surveyedStreets[n]=homes; surveyedWalls[n]=wall;
            }
            if (!changed)
            {
                bool working=StaffingRepair();
                if(working && HandsOnSite>0)repairClock+=streetDelta;
                ReserveRepairShift(working);
                return;
            }
            recovery=ledger; currentRepair=order; recoveryMask=mask;
            repairClock=(float)(ledger?.Work??0);
            practiceInStreet=drill;
            recentIncident=null;
            surveyedIncident=incidentKey;
            CheckFlourClosures();
            ruins.Clear();
            if (repairTarget!=null) construction.Remove(repairTarget);
            repairTarget=null;
            for(int n=0;n<3;n++) if(damagedRings[n]!=null)damagedRings[n].Damage=0;
            for(int n=2;n>=0;--n)
            {
                if((surveyedStreets[n]|surveyedWalls[n])==0)continue;
                int rank=drill ? 0 : RankOfRing(n+1);
                var ring=rank<rings.Count ? rings[rank] : null;
                if(surveyedWalls[n]!=0)
                {
                    var scar=damagedRings[rank]??=new CitySiegeMarks();
                    scar.Damage=CityDamageSurvey.OverlayStage(scar.Damage,surveyedWalls[n]);
                }
                for (int sector=0;sector<20;++sector)
                {
                    int stage=(int)(surveyedStreets[n]>>(sector*2))&3;
                    var span=new CityWatchDamageSite(ring,sector);
                    if(stage>0) IndexScar(new Scar(n+1,sector,stage),span);
                    if (currentRepair.Ring!=n+1 || currentRepair.District || currentRepair.Section!=sector || span.Length<=0) continue;
                    // Feed the measured curtain into the normal builder shift.
                    // This is a work site, not a newly constructed city parcel.
                    repairTarget=new CityBuilding { Centre=span.Bench, Axis=span.Outside.Perp*(-1),
                        Width=span.WorkWidth, Depth=CityStreetRampartArt.Width(Tier(ring))+.52, Kind=CityBuildingKind.Watchtower };
                }
            }
            if(OpenRoom!=null && ruins.ContainsKey(OpenRoom)) CloseRoom();
            CheckFlourClosures();
            SurveyJoinery();
            ReserveRepairShift(StaffingRepair());
        }

        void IndexScar(Scar scar,CityWatchDamageSite span)
        {
            // The damage register stores survey sectors, not transient lot
            // indices. Rebuild this association only on a new loss/repair or plan.
            var (a,b,c)=CityDamageSurvey.Parcels(plan.Layout,plan.City.Site.Centre,scar.Section,span);
            if(a==null) return;
            void Mark(CityBuilding lot,int level,bool mirrored)
            {
                if (lot==null || level<=0)return;
                if (ruins.TryGetValue(lot,out var previous))
                {
                    // Priority can change with an incident. Keep the surveyed
                    // side fixed if two sectors meet at this same building.
                    mirrored=previous.Mirrored;
                    if (20*previous.Ring+previous.Section==surveyedIncident ||
                        previous.Stage>=level && 20*scar.Ring+scar.Section!=surveyedIncident)
                    {
                        if(level>previous.Stage)ruins[lot]=new Scar(previous.Ring,previous.Section,level,previous.Mirrored);
                        return;
                    }
                    level=Math.Max(previous.Stage,level);
                }
                ruins[lot]=new Scar(scar.Ring,scar.Section,level,mirrored);
            }
            // Neighbouring roofs rarely break on exactly the same side.
            // Stable survey order keeps the fallen rafters, the fire and the
            // reconstructed bay on their original side through every zoom.
            bool reverse=CityDamageSurvey.MirrorFirst(plan.City,a);
            Mark(a,scar.Stage,reverse);
            if(surveyedIncident==20*scar.Ring+scar.Section) recentIncident=a;
            Mark(b,scar.Stage-1,!reverse);
            Mark(c,scar.Stage-1,reverse);
            if(currentRepair.District && currentRepair.Ring==scar.Ring && currentRepair.Section==scar.Section)
                repairTarget=a;
        }

        float FlameStrength(int era,int sector,out float smoke)
        {
            smoke=0;
            if(practiceInStreet && sector==exerciseSection)return .91f;
            if (recovery==null || !recovery.IncidentAt(era,sector,out double age,out bool contained))return 0;
            float life=(float)age;
            smoke=.36f*Mathf.InverseLerp(TownReconstruction.SmokeDuration,TownReconstruction.FireDuration-5,life);
            return contained ? 0 : Mathf.SmoothStep(1,0,Mathf.InverseLerp(16,TownReconstruction.FireDuration,life))*(1-.68f*WatchRain);
        }

        bool DrawRecoveryLot(CityBuilding b,Vector3 pos)
        {
            if (ruins.Count==0 || !ruins.TryGetValue(b,out var scar)) return false;
            if (OpenRoom==b) CloseRoom();
            int style=plan.Era==0?0:plan.Era<4?1:4;
            WatchPiece model=scar.Stage==3 ? WatchPiece.Ruin : scar.Stage==2 ? WatchPiece.Shell : WatchPiece.Scorched;
            var rotation=Alignment(b.Axis);
            float width=(float)b.Width,depth=(float)b.Depth;
            float h=Mathf.Clamp(1+.36f*(b.Storeys-1),.94f,2.7f);
            var scale=new Vector3(width*.1f,h,depth/9);
            RuinFootprint(b,scar,pos,rotation,scale);
            // Curated variants follow the doorway, never the camera or the
            // order of a visibility query. Structure and loose debris use the
            // same pattern. The cellar and its sill stay at their old level.
            int lot=(int)(RoomKey(b)%4u);
            int pattern=style+8*lot+(scar.Mirrored?32:0);
            Enqueue(WatchModel(model,pattern,frame.PixelsPerMetre>3.5f),Matrix4x4.TRS(pos,rotation,scale));
            bool workingLot=repairTarget==b && recovery?.Funded==true;
            float progress=workingLot?(float)(recovery.Work/currentRepair.Seconds):0;
            float remaining=DebrisLevel(scar.Stage,progress);
            if(workingLot)RepairDebris=remaining;
            if(remaining>.017f && frame.PixelsPerMetre>=2)
            {
                var bed=pos+Vector3.up*(h*.278f);
                var layer=new Vector3(scale.x,Mathf.Sqrt(h)*remaining,scale.z);
                Enqueue(WatchModel(WatchPiece.LooseDebris,pattern,frame.PixelsPerMetre>=8),
                    Matrix4x4.TRS(bed,rotation,layer));
            }
            ++RuinsDrawn;
            float heat=FlameStrength(scar.Ring,scar.Section,out float smoke);
            if(workingLot && recovery.Workers>0)heat=0;
            if (heat>.01f || smoke>.01f)
            {
                var axes=new Vector3(scale.x*scar.Facing,scale.y,scale.z);
                Vector3 Place(Vector3 p)=>pos+rotation*Vector3.Scale(axes,p);
                var root=Place(CityWatchArt.BurnMark(lot,1))+Vector3.up*.08f;
                float seed=pos.x*.064f+pos.z*.37f;
                IncidentEffects(root,scar.Stage*.48f+.73f,seed,heat,smoke);
                // Close up, the same fallen lintel as the shell mesh carries
                // glowing knots. The timber stays black once the crew arrives.
                if(heat>.035f && frame.PixelsPerMetre>5)
                {
                    float strength=heat*Mathf.InverseLerp(5,12,frame.PixelsPerMetre);
                    for(int i=0;i<5;i++)
                    {
                        float phase=.09f+i*.18f+.042f*Mathf.Sin(seed+i*3.38f);
                        var point=Place(CityWatchArt.FallenBeam(lot,phase)+Vector3.up*.143f);
                        float glow=.74f+.23f*Mathf.Sin(WatchTime*3.2f+seed+i*2.8f);
                        WatchGlow(point,.29f+.14f*glow,0xff5a13,glow*strength);
                        WatchQuad(point,frame.Right*.083f,frame.Up*.119f,0xff8d25,glow*strength,WatchEffect.Spark);
                    }
                }
            }
            if (workingLot)
            {
                var frameAt=pos+rotation*new Vector3(0,0,-depth*.38f);
                var heights=new Vector3(width*.104f,Mathf.Clamp(h,.95f,1.87f),.88f);
                Enqueue(WatchModel(WatchPiece.Scaffold,0,finest),Matrix4x4.TRS(frameAt,rotation,heights));
                ScaffoldFootprint(frameAt,rotation,heights);
                DrawRestoration(frameAt,rotation,heights,depth*.12f,width,style==0,false,scar.Facing);
                ++RepairFrames;
            }
            return true;
        }

        void DrawWallLoss(CityStreetWallPlan ring,int section,CityPoint centre,Vector3 pos,Quaternion rot,int stage,int tier)
        {
            if (stage<=0 || ring.Rank<0) return;
            var span=new CityWatchDamageSite(ring,section);
            if (span.Length<=0 || !centre.Equals(span.Centre))return;
            bool funded=recovery?.Funded==true && !currentRepair.District && repairTarget!=null &&
                repairTarget.Centre.Equals(span.Bench);
            if(stage>=3 && !span.Portal && frame.PixelsPerMetre>2)
            {
                // The turf extends beneath a standing wall. Leave a visible
                // bed of soot above it even after the builders clear the heap.
                // Hold the middle 45% open and never add a new path blocker.
                float left=funded?SpoilRemaining((float)(recovery.Work/currentRepair.Seconds)):1;
                if(funded)WallSpoil=left;
                int pattern=tier+8*((section+3*ring.Rank)&3)+(span.Length<6.8 || left<=.018f?32:0);
                var shape=new Vector3((float)span.Length*.1f,Mathf.Max(.028f,left),1);
                Enqueue(WatchModel(WatchPiece.FallenFooting,pattern,frame.PixelsPerMetre>=8),
                    Matrix4x4.TRS(pos+Vector3.up*.053f,rot,shape));
                float half=(float)span.Length*.55f;
                float width=CityStreetRampartArt.Width(tier)*.63f+1.17f;
                WatchQuad(pos+Vector3.up*.026f,rot*Vector3.right*half,rot*Vector3.forward*width,
                    Town?.IsNight==true?0x1a1512:0x4f392a,.91f,WatchEffect.Ash);
            }
            float heat=0,smoke=0;
            if (practiceInStreet && ring.Rank==0) heat=FlameStrength(1,section,out smoke);
            else if(recovery!=null)
                for(int era=1;era<=3;++era)
                {
                    if (((surveyedWalls[era-1]>>(2*section))&3)==0 || RankOfRing(era)!=ring.Rank) continue;
                    heat=Mathf.Max(heat,FlameStrength(era,section,out float vapour));
                    smoke=Mathf.Max(smoke,vapour);
                }
            if(heat>.02f || smoke>.01f)
            {
                var p=pos+rot*new Vector3((float)span.Length*(span.Portal?.43f:.28f),
                    stage<3?CityStreetRampartArt.Height(tier)+.03f:.41f,stage<3?0:-1.1f);
                IncidentEffects(p,1+stage*.29f,section*.91f,heat,smoke);
            }
            if(!funded)return;
            // Keep the gate entrance and its actual approach clear. The small
            // sector bench is at the jamb, not the middle of its scaffold.
            var frameAt=P(span.Bench,pos.y)+rot*new Vector3(span.Portal?(float)span.WorkWidth*.46f:0,
                0,CityStreetRampartArt.Width(tier)*.5f+.15f);
            var scale=new Vector3(Mathf.Clamp((float)span.WorkWidth/9,span.Portal?.24f:.56f,1.07f),
                CityStreetRampartArt.Height(tier)/4.22f,.91f);
            var platform=Matrix4x4.TRS(frameAt,rot,scale);
            masonryPlatform=platform;
            Enqueue(WatchModel(WatchPiece.Scaffold,0,finest),platform);
            ScaffoldFootprint(frameAt,rot,scale);
            DrawRestoration(frameAt,rot,scale,1.09f*scale.z,(float)span.WorkWidth,tier==1,span.Portal);
            ++RepairFrames;
        }

        bool StaffingRepair()=>repairTarget!=null && recovery?.Funded==true && recovery.Workers>0 &&
            Town!=null && !Town.IsNight && !Town.UnderSiegeBlockade;

        void ReserveRepairShift(bool needed)
        {
            if(needed==reserveRepairCrew)return;
            reserveRepairCrew=needed;
            // A completed, cleared or rezoned lot must release its place
            // immediately, even if the calendar has not reached a new month.
            censusRevision=-1;
        }

        void DrawPendingRepairShift()
        {
            if(hadBuilders)
            {
                foreach(var r in residents)r.AtWork=null;
                hadBuilders=false;
            }
            if(residents.Count>0 && HandsOnSite>0)AssignBuilders(repairTarget,HandsOnSite);
        }

        bool AssignRecoveryBuilders()
        {
            if (!StaffingRepair())return false;
            if(HandsOnSite>0)AssignBuilders(repairTarget,HandsOnSite);
            return true;
        }
    }
}
