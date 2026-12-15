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
            public Scar(int ring,int section,int stage) { Ring=ring; Section=section; Stage=stage; }
        }
        TownReconstruction recovery;
        TownRepairOrder currentRepair;
        CityBuilding repairTarget, recentIncident;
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
        internal CityBuilding RepairTarget => repairTarget;

        string RecoveryStatus(TownReconstruction ledger)=>Town.UnderSiegeBlockade ? "戒严停工" :
            Town.IsNight ? "夜间停工" : ledger.State switch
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
                string status=RecoveryStatus(ledger);
                string face=(order.Section/5) switch { 0=>"南",1=>"东",2=>"北",_=>"西" };
                string place=order.District ? "街区" : "城垣";
                string issued=ledger.Funded ? "已领" : "需";
                return $"重建 · {face}{place} · {status} · {ledger.Work:0}/{order.Seconds} 工秒 · {issued}木{order.Timber} 石{order.Stone} 粮{order.Grain} · 余{ledger.Outstanding}道工序";
            }
        }

        int RankOfRing(int era)
        {
            int rank=0;
            if (era<3 && (recoveryMask&4)!=0) ++rank;
            if (era<2 && (recoveryMask&2)!=0) ++rank;
            while (rank>0 && (rank>=rings.Count || rings[rank].Rank<0)) --rank;
            return rank;
        }

        // A city may have fewer geographical outlines than recorded defensive
        // rings. Preserve the worst damage where two old outlines coincide.
        static ulong OverlayStage(ulong a,ulong b)
        {
            if(a==0 || b==0)return a|b;
            for(int i=0;i<40;i+=2)
                if(((b>>i)&3)>((a>>i)&3)) a=(a & ~(3UL<<i)) | (b & (3UL<<i));
            return a;
        }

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
            ruins.Clear();
            Array.Clear(damagedRings,0,damagedRings.Length);
            Array.Clear(surveyedStreets,0,surveyedStreets.Length);
            Array.Clear(surveyedWalls,0,surveyedWalls.Length);
            practiceInStreet=false;
            currentRepair=default;
            RuinsDrawn=RepairFrames=0;
            ClearRepairScene();
            debris.Clear();
            repairClock=0;
        }

        void BeginRecoveryLots()
        {
            BeginWatchEffects();
            ShopLights=AviationBeacons=0;
            RuinsDrawn=RepairFrames=0;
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
                if(working)repairClock+=streetDelta;
                ReserveRepairShift(working);
                return;
            }
            recovery=ledger; currentRepair=order; recoveryMask=mask;
            repairClock=(float)(ledger?.Work??0);
            practiceInStreet=drill;
            recentIncident=null;
            surveyedIncident=incidentKey;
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
                    scar.Damage=OverlayStage(scar.Damage,surveyedWalls[n]);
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
            ReserveRepairShift(StaffingRepair());
        }

        void IndexScar(Scar scar,CityWatchDamageSite span)
        {
            // The damage register stores survey sectors, not transient lot
            // indices. Rebuild this association only on a new loss/repair or plan.
            var centre=plan.City.Site.Centre;
            var direction=(scar.Section/5) switch
            {
                0=>new CityPoint(0,-1),1=>new CityPoint(1,0),2=>new CityPoint(0,1),_=>new CityPoint(-1,0)
            };
            var target=span.Length>0 ? span.Centre-span.Outside*18 : centre+direction*30;
            CityBuilding a=null,b=null,c=null;
            double d1=double.MaxValue,d2=double.MaxValue,d3=double.MaxValue;
            void Consider(CityBuilding lot)
            {
                if (lot.Facility!=null || lot.Construction>0 || lot.Kind is not
                    (CityBuildingKind.House or CityBuildingKind.Rowhouse or CityBuildingKind.Villa or CityBuildingKind.Hut
                    or CityBuildingKind.Longhouse or CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Workshop
                    or CityBuildingKind.Store or CityBuildingKind.Granary or CityBuildingKind.Warehouse)) return;
                double dist=CityPoint.Distance(lot.Centre,target);
                if(span.Length>0 && CityPoint.Dot(lot.Centre-span.Centre,span.Outside)>0) dist+=26;
                if (dist<d1) { c=b;d3=d2;b=a;d2=d1;a=lot;d1=dist; }
                else if (dist<d2) { c=b;d3=d2;b=lot;d2=dist; }
                else if (dist<d3) { c=lot;d3=dist; }
            }
            int x=Block((float)target.X),y=Block((float)target.Y);
            for(int i=x-1;i<=x+1;++i)
            for(int j=y-1;j<=y+1;++j)
                if(blocks.TryGetValue(new Vector2Int(i,j),out var lots))
                    foreach(var lot in lots) Consider(lot);
            if(a==null)
                foreach(var group in blocks.Values)
                foreach(var lot in group) Consider(lot);
            if(a==null) return;
            void Mark(CityBuilding lot,int level)
            {
                if (lot==null || level<=0)return;
                if (ruins.TryGetValue(lot,out var previous))
                {
                    if (20*previous.Ring+previous.Section==surveyedIncident ||
                        previous.Stage>=level && 20*scar.Ring+scar.Section!=surveyedIncident)
                    {
                        if(level>previous.Stage)ruins[lot]=new Scar(previous.Ring,previous.Section,level);
                        return;
                    }
                    level=Math.Max(previous.Stage,level);
                }
                ruins[lot]=new Scar(scar.Ring,scar.Section,level);
            }
            Mark(a,scar.Stage);
            if(surveyedIncident==20*scar.Ring+scar.Section) recentIncident=a;
            if (d2<d1+19) Mark(b,scar.Stage-1);
            if (d3<d1+25) Mark(c,scar.Stage-1);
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
            Enqueue(WatchModel(model,style,frame.PixelsPerMetre>3.5f),Matrix4x4.TRS(pos,rotation,scale));
            ++RuinsDrawn;
            float heat=FlameStrength(scar.Ring,scar.Section,out float smoke);
            if(repairTarget==b && recovery?.Funded==true && recovery.Workers>0)heat=0;
            if (heat>.01f)
            {
                var p=pos+rotation*new Vector3(width*.23f,.44f,depth*.03f);
                WatchFire(p,scar.Stage*.48f+.73f,pos.x*.064f+pos.z*.37f,true,heat);
            }
            else if(smoke>0)Wreath(pos+Vector3.up,1.25f,pos.z*.37f,smoke);
            if (repairTarget==b && recovery?.Funded==true)
            {
                var frameAt=pos+rotation*new Vector3(0,0,-depth*.38f);
                var heights=new Vector3(width*.104f,Mathf.Clamp(h,.95f,1.87f),.88f);
                Enqueue(WatchModel(WatchPiece.Scaffold,0,finest),Matrix4x4.TRS(frameAt,rotation,heights));
                ScaffoldFootprint(frameAt,rotation,heights);
                DrawRestoration(frameAt,rotation,heights,depth*.12f,width,style==0,false);
                ++RepairFrames;
            }
            return true;
        }

        void DrawWallLoss(CityStreetWallPlan ring,int section,CityPoint centre,Vector3 pos,Quaternion rot,int stage,int tier)
        {
            if (stage<=0 || ring.Rank<0) return;
            var span=new CityWatchDamageSite(ring,section);
            if (span.Length<=0 || !centre.Equals(span.Centre))return;
            if(stage>=3 && !span.Portal && frame.PixelsPerMetre>2)
            {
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
                if(heat>.02f)WatchFire(p,1+stage*.29f,section*.91f,true,heat);
                else Wreath(p,1.15f,section*.91f,smoke);
            }
            if (recovery?.Funded!=true || currentRepair.District || repairTarget==null ||
                !repairTarget.Centre.Equals(span.Bench))return;
            // Keep the gate entrance and its actual approach clear. The small
            // sector bench is at the jamb, not the middle of its scaffold.
            var frameAt=P(span.Bench,pos.y)+rot*new Vector3(span.Portal?(float)span.WorkWidth*.46f:0,
                0,CityStreetRampartArt.Width(tier)*.5f+.15f);
            var scale=new Vector3(Mathf.Clamp((float)span.WorkWidth/9,span.Portal?.24f:.56f,1.07f),
                CityStreetRampartArt.Height(tier)/4.22f,.91f);
            Enqueue(WatchModel(WatchPiece.Scaffold,0,finest),Matrix4x4.TRS(frameAt,rot,scale));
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
            if(residents.Count>0 && StaffingRepair())AssignBuilders(repairTarget,recovery.Workers);
        }

        bool AssignRecoveryBuilders()
        {
            if (!StaffingRepair())return false;
            AssignBuilders(repairTarget,recovery.Workers);
            return true;
        }
    }
}
