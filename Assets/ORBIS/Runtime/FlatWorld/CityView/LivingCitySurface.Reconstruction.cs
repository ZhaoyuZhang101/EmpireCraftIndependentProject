using EmpireCraft.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The campaign already pays one invoice per damage level. This is a
        // read-only projection of that invoice. Zoom, camera, frame rate and
        // rebuilding a render cache cannot consume a second resource or hour.
        readonly struct RepairSurvey
        {
            public const int Rows=CityDamageSurvey.Rows;
            public readonly int Timber,Stone,Grain,Courses;
            public readonly float Fraction;
            public string Task => Fraction<.17f ? "清场备料" : Fraction<.52f ? "支模架梁" :
                Fraction<.85f ? "砌筑加固" : "收面验收";
            public RepairSurvey(TownReconstruction bill)
            {
                var order=bill.Order;
                Fraction=Mathf.Clamp01((float)(bill.Work/order.Seconds));
                Timber=order.Timber-Mathf.FloorToInt(order.Timber*Mathf.Clamp01(Fraction/.85f));
                Stone=order.Stone-Mathf.FloorToInt(order.Stone*Mathf.InverseLerp(.17f,1,Fraction));
                Grain=order.Grain-Mathf.FloorToInt(order.Grain*Fraction);
                Courses=CityDamageSurvey.FinishedRows(Fraction);
            }
        }

        // A single visual clock for an active crew, independent of the bills.
        // Retain the parked position while the city is under curfew or idle.
        float repairClock;
        CityBuilding joinery;
        int joineryDistance;
        bool makingFrames;
        internal bool MakingFrames=>makingFrames && OpenRoom!=null && OpenRoom==RepairJoinery;
        internal CityBuilding RepairJoinery=>joinery!=null && recovery?.Funded==true && currentRepair.District &&
            Town?.Recovery==recovery && !IsSiteWork(joinery) ? joinery:null;

        // One timber stays on site for immediate shoring. The rest of the
        // paid lot passes through a measured workshop: survey, plane, collect.
        // At 60% the last frame reaches the site, before the last timber
        // goes into place at 85%. This is derived entirely from saved labour.
        internal static CityInteriorShift JoineryShift(int timber,float fraction,bool staffed)
        {
            int input=Math.Max(0,timber-1);
            float t=Mathf.Clamp01(fraction/.6f)*input;
            int sent=(int)t;
            float phase=t-sent;
            int used=sent+(phase>=.14f?1:0);
            int made=sent+(phase>=.78f?1:0);
            bool open=staffed && sent<input;
            return new CityInteriorShift(input,used,made,sent,open,open && used>made,phase);
        }

        CityInteriorShift WorkshopShift()
        {
            if(RepairJoinery==null)return default;
            return JoineryShift(currentRepair.Timber,(float)(recovery.Work/currentRepair.Seconds),StaffingRepair());
        }
        internal int TimberAtShop
        {
            get
            {
                var shift=WorkshopShift();
                return shift.Inbound-shift.Shipped;
            }
        }
        internal int HandsOnSite=>!StaffingRepair()?0:recovery.Workers-(WorkshopShift().Open?1:0);

        void SurveyJoinery()
        {
            joinery=null;
            joineryDistance=0;
            if(repairTarget==null || !currentRepair.District || districtOwner!=null)return;
            var sources=new List<CityBuilding>();
            var benches=new List<CityBuilding>();
            foreach(var lot in plan.Layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(b.Kind is not (CityBuildingKind.Workshop or CityBuildingKind.TimberYard or
                    CityBuildingKind.Factory or CityBuildingKind.Warehouse) ||
                    !HasInterior(b) || IsSiteWork(b) || ruins.ContainsKey(b) ||
                    CityPoint.Distance(b.Centre,repairTarget.Centre)>900)continue;
                var use=ProgramOf(b,1,false);
                if(use==CityInteriorUse.Carpentry)sources.Add(b);
                // A multipurpose workshop or timber depot may lend its ground
                // floor. Keep households, public services and food mills open.
                else if(use is CityInteriorUse.Depot or CityInteriorUse.Factory or CityInteriorUse.Weave or
                    CityInteriorUse.Forge or CityInteriorUse.Pottery)benches.Add(b);
            }
            // No reachable craft shop means the original crew dresses the
            // timbers at the scaffold. Never invent a road through a river.
            void Locate(List<CityBuilding> choices)=>MeasureSupplyLinks(choices,new[]{repairTarget},(_,source,metres)=>
            {
                joinery=choices[source];
                joineryDistance=metres;
            });
            Locate(sources);
            if(joinery==null)Locate(benches);
        }

        bool ReadJoinery()
        {
            if(interiorUse!=CityInteriorUse.Carpentry || roomLevel!=1 || OpenRoom==null ||
                OpenRoom!=RepairJoinery || Town?.Recovery!=recovery)return false;
            InteriorFlour=default;
            interiorShift=WorkshopShift();
            supplySource="重建木作";
            makingFrames=true;
            return true;
        }

        void ShowJoinery(string time)
        {
            var s=interiorShift;
            string task=s.Shipped==s.Inbound?"交付完毕":!s.Open?"留料停工":
                s.Awaiting>0?"封装待运":s.Producing?"刨平装配":"选料放样";
            interiorStatus=time+" · 木匠 · "+task;
            interiorProcess=$"重建木作 · 原木 {s.Used}/{s.Inbound} → 门框 {s.Made} · 已送 {s.Shipped} · 工地 {joineryDistance} 米";
        }

        internal int RepairStock {get;private set;}
        internal int RepairCourses {get;private set;}
        internal float RepairLift {get;private set;}
        internal float RepairDebris {get;private set;}
        internal static float DebrisLevel(int level,float progress) =>
            (level-Mathf.SmoothStep(0,1,Mathf.Clamp01(progress/.215f)))/3f;
        void ClearRepairScene()
        {
            RepairStock=RepairCourses=0;
            RepairLift=RepairDebris=0;
        }

        bool MasonryShift => !currentRepair.District && currentRepair.Stone>currentRepair.Timber;
        string RepairActivity(TownCrowdResident person)
        {
            if(person.Motion==TownStreetMotion.Walk)
                return !person.Carrying?"重建施工 · 返回取材":MasonryShift?"重建施工 · 运送条石":"重建施工 · 运送木料";
            if(person.Assignment==LabourCycle.Hoist)return MasonryShift?"重建施工 · 卸放石料":"重建施工 · 卸放木料";
            if(person.Assignment==LabourCycle.Sort)return MasonryShift?"重建施工 · 整理石料":"重建施工 · 整理木料";
            return recovery?.Funded==true?"重建施工 · "+new RepairSurvey(recovery).Task:"重建施工 · 待命";
        }

        void DrawRestoration(Vector3 origin,Quaternion rotation,Vector3 scale,float edge,float width,bool timber,bool portal,
            int facing=1)
        {
            var survey=new RepairSurvey(recovery);
            bool home=currentRepair.District;
            bool close=frame.PixelsPerMetre>=8;
            // The house scaffold faces -Z. The measured wall scaffold faces
            // into the city (+Z). Keep stock away from the central workbench.
            float side=home?-1:1;
            float footprint=Mathf.Clamp(width*.133f,.55f,1);
            float leg=portal?0:2.15f*scale.x;
            // Reserve the full tray width even on a tiny gate pier. The
            // outside plank ends then clear the load at its lowest point.
            float rackX=Mathf.Max(leg+.516f+.812f*footprint,Mathf.Min(width*.347f,4.8f));
            var basis=Matrix4x4.TRS(origin,rotation,Vector3.one);
            var stock=basis*Matrix4x4.TRS(new Vector3(rackX,home?0:.078f,side*(edge+.328f)),
                home?Quaternion.Euler(0,180,0):Quaternion.identity,Vector3.one*footprint);
            if(!finest)
            {
                if(survey.Fraction<.86f)Enqueue(WatchModel(WatchPiece.Materials),stock);
                return;
            }

            void Bundle(WatchPiece piece,Vector3 at)
            {
                Enqueue(WatchModel(piece,0,close),stock*Matrix4x4.Translate(at));
                ++RepairStock;
            }
            int onSite=survey.Timber-TimberAtShop;
            for(int i=0;i<onSite;i++)
                Bundle(WatchPiece.Plank,new Vector3((i%3-1)*.041f,.149f*i,0));
            for(int i=0;i<survey.Stone;i++)
                Bundle(WatchPiece.Ashlar,new Vector3((i%2-.5f)*.415f,.261f*(i/2),.426f));
            for(int i=0;i<survey.Grain;i++)
                Bundle(WatchPiece.Ration,new Vector3(i==1?-.624f:.624f,0,i==2?.864f:.447f));

            if(survey.Courses>0)
            {
                // Rebuild the missing end bay on private lots and the
                // shoulders of the gap on a curtain. The centre remains open
                // until the campaign changes its corresponding pathing graph.
                float patchWidth=home?width*.316f:portal?width*.68f:width*.233f;
                float x=home?facing*width*.285f:portal?0:width*.363f;
                float z=home?-edge*.58f:-.37f;
                float depth=home?.381f:timber?.55f:.835f;
                float height=home?scale.y*(currentRepair.Stage==3?1.47f:currentRepair.Stage==2?2.88f:4.05f):
                    scale.y*(currentRepair.Stage==3?2.58f:currentRepair.Stage==2?3.77f:4.32f);
                float step=height/RepairSurvey.Rows;
                var size=new Vector3(patchWidth,step,depth);
                for(int i=0;i<survey.Courses;i++)
                {
                    var row=WatchModel(WatchPiece.Course,timber?2:i%2);
                    float baseY=(home?.256f:.023f)+step*i;
                    Enqueue(row,basis*Matrix4x4.TRS(new Vector3(x,baseY,z),Quaternion.identity,size));
                    if(!home && !portal)
                        Enqueue(row,basis*Matrix4x4.TRS(new Vector3(-x,baseY,z),Quaternion.identity,size));
                }
                RepairCourses=survey.Courses;
            }

            // The lift and its cargo are independent of the scaffold scale.
            // Only the reach from the upright to the front edge varies.
            if(frame.PixelsPerMetre<4f)return;
            int steel=plan.Era>=3?1:0;
            float deck=3.54f*scale.y+.16f*scale.y;
            float boom=home?edge+.125f:1.09f*scale.z+.079f;
            var frameBase=basis*Matrix4x4.TRS(new Vector3(leg,deck,0),home?Quaternion.Euler(0,180,0):
                Quaternion.identity,Vector3.one);
            Enqueue(WatchModel(WatchPiece.Derrick,steel,close),frameBase*Matrix4x4.Scale(new Vector3(1,1,boom)));
            float t=Mathf.Repeat(repairClock*.172f,1);
            // Load at the foot, pause on the platform, return unloaded.
            float travel=t<.55f?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.09f,.55f,t)):
                Mathf.SmoothStep(1,0,Mathf.InverseLerp(.67f,.983f,t));
            float y=Mathf.Lerp(.146f,deck+.014f,travel);
            float pin=CityWatchArt.PinY,radius=CityWatchArt.Radius;
            float spin=-(y-.146f)*Mathf.Rad2Deg/radius;
            var wheel=Quaternion.AngleAxis(spin,Vector3.right)*Quaternion.AngleAxis(90,Vector3.forward);
            Enqueue(WatchModel(WatchPiece.Sheave,steel,close),frameBase*
                Matrix4x4.TRS(new Vector3(0,pin,boom),wheel,Vector3.one));
            var tray=frameBase*Matrix4x4.Translate(new Vector3(0,y-deck,boom+radius));
            float line=pin+deck-y-CityWatchArt.SlingHeight;
            Enqueue(WatchModel(WatchPiece.Cable,steel),tray*Matrix4x4.TRS(new Vector3(0,CityWatchArt.SlingHeight,0),
                Quaternion.identity,new Vector3(1,line,1)));
            Enqueue(WatchModel(WatchPiece.Sling,steel),tray);
            if(t>=.047f && t<.609f)
            {
                if(MasonryShift || onSite==0 || !timber && survey.Fraction>.52f)
                    Enqueue(WatchModel(WatchPiece.Ashlar,0,close),tray*Matrix4x4.Translate(new Vector3(0,.111f,0)));
                else Enqueue(WatchModel(WatchPiece.Plank,0,close),tray*Matrix4x4.TRS(new Vector3(0,.111f,0),
                    Quaternion.identity,new Vector3(.425f,1,1)));
            }
            RepairLift=y;
        }
    }
}
