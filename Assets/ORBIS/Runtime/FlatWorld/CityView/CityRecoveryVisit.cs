using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Only the visible remains have hit volumes. In particular a lost
        // roof must not become a tall, invisible box over a courtyard.
        readonly List<(LotHit bounds,Scar scar,bool order)> debris=new();

        void RuinFootprint(CityBuilding lot,Scar scar,Vector3 at,Quaternion rotation,Vector3 scale)
        {
            if(recovery==null || districtOwner!=null || frame.PixelsPerMetre<3.2f)return;
            void Add(float x,float z,float w,float h,float d)
            {
                var corner=at+rotation*new Vector3(scar.Facing*x*scale.x,0,z*scale.z);
                var box=new LotHit(lot,corner,rotation,new Vector3(w*scale.x,h*scale.y,d*scale.z));
                debris.Add((box,scar,lot==repairTarget));
            }
            Add(0,0,9.84f,.313f,8.8f);
            Add(0,4.12f,9.4f,scar.Stage==3?1.35f:3f,.39f);
            Add(-4.59f,0,.38f,scar.Stage==3?.91f:2.28f,8.13f);
            if(scar.Stage<3)
            {
                // Only the continuous part of the roof is a pick target.
                // A narrower band follows the raised centre of a tiled ridge.
                float remaining=scar.Stage==2?1.81f:4.34f;
                float x=-4.89f+remaining*.5f;
                Add(x,0,remaining,4.39f,8.62f);
                if(plan.Era<4)Add(x,0,remaining,5.38f,2.16f);
            }
        }

        void ScaffoldFootprint(Vector3 at,Quaternion rotation,Vector3 scale)
        {
            if(districtOwner!=null || frame.PixelsPerMetre<3.2f)return;
            var centre=at+rotation*new Vector3(0,0,.54f*scale.z);
            var size=new Vector3(8.94f*scale.x,4.8f*scale.y,1.25f*scale.z);
            debris.Add((new LotHit(repairTarget,centre,rotation,size),
                new Scar(currentRepair.Ring,currentRepair.Section,currentRepair.Stage),true));
        }

        bool DebrisHit(Vector2 screen,out Scar scar,out bool order)
        {
            scar=default;
            order=false;
            if(!Visible || debris.Count==0 || recovery==null || !frame.Viewport.Contains(screen))return false;
            var ray=new Ray(frame.Ground(screen,1024),frame.Forward);
            float nearest=float.MaxValue;
            foreach(var item in debris)
            {
                if(!item.bounds.Hit(ray,out float depth) || depth>=nearest)continue;
                nearest=depth;
                scar=item.scar;
                order=item.order;
            }
            return nearest<float.MaxValue && (HouseAt(screen,out float roof)==null || nearest<roof) &&
                (!HitGate(screen,out _,out float tower) || nearest<tower);
        }

        internal bool RecoveryAt(Vector2 screen,out string tip)
        {
            tip=null;
            if(!DebrisHit(screen,out var scar,out bool order))return false;
            string area=order && !currentRepair.District?"城垣":"街区";
            string damage=scar.Stage==3?"坍塌":scar.Stage==2?"重损":"受损";
            string status;
            if(order)
            {
                var bill=recovery.Order;
                int percent=Mathf.FloorToInt((float)(100*recovery.Work/bill.Seconds));
                status=RecoveryStatus(recovery)+" · "+percent+"%";
            }
            else status="等待修缮";
            if(recovery.IncidentAt(scar.Ring,scar.Section,out double age,out bool contained) &&
                age<EmpireCraft.Core.TownReconstruction.FireDuration && !contained)
                damage+=" · 起火";
            tip=area+" · "+damage+" · "+status;
            return true;
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal void VisitReconstruction()
        {
            if(!InStreets || streetView.RepairTarget==null || streetView.Town?.Recovery?.HasLoss!=true)return;
            var site=streetView.Site;
            var work=streetView.RepairTarget;
            var focus=new Vector2((float)work.Centre.X,(float)work.Centre.Y);
            float metres=CityViewTerrain.TownMetresPerCityMetre;
            float scale=Mathf.Clamp(636f/(Mathf.Max((float)work.Width,(float)work.Depth)+8),12f,34f);
            CancelPersonVisit();
            ClosePerson();
            streetView.CloseRoom();
            farmVisit=null;
            nav.EndPartyTracking();
            nav.BeginTownView(site.Offset(focus*metres),tileAngle/(site.Scale*metres)*scale,host.CalendarDay);
            refreshIn=0;
        }
    }
}
