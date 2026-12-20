using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // A stand-alone navigation / architecture sample has no campaign
        // warehouse. Never invent one just to draw or exercise a wall.
        internal bool HasWallAccount=>PioneerFounded || Site?.City?.World!=null && WorkWorld!=null;
        bool WallHasBuildingShift=>navigation==null && HasWallAccount && FortificationBuildingSection>=0;
        internal int WallTimber=>BuildingTimber(TownBuildingKind.Watchtower);
        internal string WallOrderNotice { get; private set; }

        bool WallShiftAvailable()=>!InnerWallDemolished && CanSendMasons();

        bool CanSendMasons()
        {
            if(!HasWallAccount)return true;
            var city=Site?.City;
            return city?.Alive==true && city.World?.Map==WorkWorld && Site.Population>0 &&
                !UnderSiegeBlockade && !TownWallDefense.TryGetContact(city,Site.Key,Site.Tile,out _) &&
                CountWorkers(Site.Population,1,navigation==null)>0;
        }

        // The persisted target tier itself is the receipt, including the
        // interval between accepting a kit and the very first hammer stroke.
        // Restoring an older active order never asks a second time.
        bool IssueWallTimber()
        {
            if(!WallShiftAvailable())
            {
                WallOrderNotice="暂无可用工班，或城防仍在交战";
                return false;
            }
            if(HasWallAccount && !IssueUpgrade(WallTimber,0))
            {
                WallOrderNotice=$"可用木料不足，需 {WallTimber} 木";
                return false;
            }
            WallOrderNotice=null;
            return true;
        }

        internal CityFortificationOrder CaptureFortification()
        {
            if(!FortificationsStarted || InnerWallCleared || Site==null)return default;
            if(InnerWallDemolished && PioneerFounded)
                return CaptureDismantling(0,CompletedFortificationTier,InnerWallDemolishProgress);
            int section=FortificationBuildingSection;
            long job=section<0 ? 0 : unchecked((long)CityRng.Hash((uint)Site.Key,
                FortificationTargetTier*32L+section,0x57414c4c))|1;
            return new CityFortificationOrder(FortificationTargetTier,CompletedFortificationTier,section,
                section<0?1:Mathf.Clamp01(FortificationSectionWork-section),job,PioneerFounded);
        }

        CityFortificationOrder CaptureDismantling(int ring,int tier,float cleared)
        {
            float done=Mathf.Clamp01(cleared/.98f)*TownFortifications.SectionCount;
            int section=Mathf.Min(TownFortifications.SectionCount-1,Mathf.FloorToInt(done));
            long id=unchecked((long)CityRng.Hash((uint)Site.Key,ring*32L+section,0x44454d4f))|1;
            return new CityFortificationOrder(tier,tier,section,done-section,id,true,true);
        }

        internal CityFortificationOrder CaptureExpansionWall(int ring)
        {
            if(!PioneerFounded || Site==null || ring<1 || ring>ExpansionRings.Length ||
                ring==1 && MiddleWallCleared)return default;
            var line=ExpansionRings[ring-1];
            if(!line.Started)return default;
            if(ring==1 && MiddleWallDemolished)
                return CaptureDismantling(ring,line.Era,MiddleWallDemolishProgress);
            int section=line.BuildingSection;
            long id=section<0?0:unchecked((long)CityRng.Hash((uint)Site.Key,ring*32L+section,0x52494e47))|1;
            return new CityFortificationOrder(line.Era,line.Completed?line.Era:0,section,
                section<0?1:line.SectionProgress(section),id,true);
        }

        // A receipt query is read-only. A suspended project keeps its built
        // courses and stable number but cannot lend out a worker.
        internal bool TryFortificationOrder(int section,out long job,out int hands,
            out float progress,out int targetTier)=>
            TryFortificationOrder(0,section,out job,out hands,out progress,out targetTier);

        internal bool TryFortificationOrder(int ring,int section,out long job,out int hands,
            out float progress,out int targetTier)
        {
            var order=ring==0?CaptureFortification():CaptureExpansionWall(ring);
            job=0;hands=0;progress=0;targetTier=0;
            if(!order.Active || order.Section!=section)return false;
            job=order.Job;
            targetTier=order.TargetTier;
            progress=order.Progress;
            if(CanSendMasons())hands=1;
            return true;
        }

        // On the campaign clock the inner wall has one foreman. Work through
        // the paid order before advancing new houses / expansion with the
        // remainder. Do not stall a paid wall behind an unfunded house.
        double WallShift(double available)
        {
            if(!FortificationsStarted)TryStartAutomaticFortifications();
            if(FortificationBuildingSection<0)return 0;
            if(!WallShiftAvailable())return available;
            float remaining=FortificationTargetTier switch
            {
                1=>TownFortifications.TotalWork-FortificationWork,
                2=>TownFortifications.TierTwoWork-FortificationUpgradeWork,
                _=>TownFortifications.AllUpgradeWork-FortificationUpgradeWork
            };
            double slice=Math.Min(available,remaining);
            AdvanceFortifications((float)slice);
            return slice;
        }
    }
}
