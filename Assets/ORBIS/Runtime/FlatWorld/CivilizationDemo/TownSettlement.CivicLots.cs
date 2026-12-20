using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // A local work order can already be paid while the first timber
        // carrier is still on the way. Once work starts the lot itself is
        // the receipt. Rural settlements use their agricultural survey.
        const int LocalReceipt=0x3154424C; // LBT1
        int paidLocalLot=-1;
        internal bool HasLocalContracts=>!PioneerFounded && !Village && UpgradeSchedule!=null;
        bool LocalLotPaid=>Current!=null && (Current.Done>0 || paidLocalLot==Completed);
        internal bool LocalLotStarted=>HasLocalContracts && LocalLotPaid;
        internal int FirstUnbuiltLot=>Site?.PromotedSeat==true?0:InitialCompleted;

        // The old warehouse and market are delivered deeds. Their new
        // municipal indices are not consecutive, so carry their individual
        // receipts in the existing work array. A town hall or a dwelling
        // still needs its own timber before it appears on the new charter.
        void InheritCivicLots(TownSettlement previous)
        {
            Completed=0;
            paidLocalLot=-1;
            foreach(var lot in Lots)
            {
                lot.Done=0;
                if(lot.Kind is not (TownBuildingKind.Granary or TownBuildingKind.Market))continue;
                foreach(var old in previous.Lots)
                    if(old.Kind==lot.Kind && old.Done>=old.Work)
                    {lot.Done=lot.Work;break;}
            }
        }
        internal long LocalJob(int lot)=>unchecked((long)CityRng.Hash((uint)SettlementSeed,lot,0x4C425431))|1;

        static int LocalStage(Lot lot)=>lot.Progress>=1?0:Math.Clamp((int)Math.Ceiling(lot.Progress*3),1,3);

        bool SupplyLocalLot()
        {
            if(!HasSurvey || Current==null || Site.Population<1 || UnderSiegeBlockade ||
                TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))return false;
            if(LocalLotPaid)return true;
            if(!IssueUpgrade(BuildingTimber(Current.Kind),0))return false;
            paidLocalLot=Completed;
            UpgradeRevision++;
            return true;
        }

        bool LocalOrder(CityFacility plot,out long id,out int assigned,out float progress)
        {
            id=plot.WorkId;assigned=0;progress=(plot.Construction-.5f)/3;
            if(!HasLocalContracts || plot.LocalLot<0)return false;
            if(Current==null || plot.LocalLot!=Completed || id!=LocalJob(Completed) ||
                !LocalLotPaid || LocalStage(Current)!=plot.Construction)return true;
            progress=Current.Progress;
            if(HasSurvey && !WallHasBuildingShift && Site.Population>0 && !UnderSiegeBlockade &&
                !TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))
                assigned=ConstructionShift(Site.Population);
            return true;
        }
    }
}
