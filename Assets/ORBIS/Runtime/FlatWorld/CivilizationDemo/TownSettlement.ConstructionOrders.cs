using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Test the original receipt, not its rank in a packed list of paid
        // frontages. A gap can fill while a second ring or tower is active.
        bool PaidOrder(CityBuilding b,out long id,out int assigned,out float progress)
        {
            var source=b.ContractSource;
            id=source.Job;assigned=0;progress=(b.Construction-.5f)/3;
            if(!UsesPaidStreets || source.Town!=Site.Key)return true;
            int i=source.Slot;
            float live;
            switch(source.Ledger)
            {
                case CityContractLedger.Core:
                    if(!PioneerLotFunded || i!=Completed || Current==null ||
                        PaidKind(Current.Kind)!=b.Kind)return true;
                    live=Current.Progress;
                    break;
                case CityContractLedger.Expansion:
                    if((uint)i>=ExpansionLots.Length)return true;
                    var ring=ExpansionLots[i];
                    if(!ring.Dry || ring.Completed || ring.Done<=0 || PaidKind(ring.Kind)!=b.Kind ||
                        ring.Ring>UrbanExpansionTier)return true;
                    live=ring.Progress;
                    break;
                case CityContractLedger.Reclaimed:
                    if((uint)i>=ReclaimedLots.Length)return true;
                    var infill=ReclaimedLots[i];
                    if(!infill.Dry || infill.Completed || infill.Done<=0 || PaidKind(infill.Kind)!=b.Kind ||
                        !(infill.WallEra==1?InnerWallCleared:MiddleWallCleared))return true;
                    live=infill.Progress;
                    break;
                case CityContractLedger.Modern:
                    if((uint)i>=ModernPlannedBlockCount || TowerKind(i)!=b.Kind ||
                        !GetModernBlockState(i,out live,out bool active,out _) || !active)return true;
                    break;
                case CityContractLedger.Farmstead:
                    if((uint)i>=Farmsteads.Length || Farmsteads[i].Index!=i || b.Kind!=CityBuildingKind.House)return true;
                    live=FarmsteadProgress(Farmsteads[i]);
                    if(live<=0 || live>=1)return true;
                    break;
                default:return true;
            }
            if(PaidPhase(live)!=b.Construction)return true;
            progress=live;
            if(!WallHasBuildingShift && !UnderSiegeBlockade && Site.Population>0)
                assigned=ConstructionShift(Site.Population);
            return true;
        }

        // Armories already pay for upgrades on the military ledger. Queries
        // use its read-only lookup, never initialize or advance a profile.
        bool MilitaryOrder(CityFacility plot,out long id,out int assigned,out float progress)
        {
            int i=(int)plot.Kind-(int)CityBuildingKind.Barracks;
            id=unchecked((long)CityRng.Hash((uint)Site.Key,((long)plot.Tier<<32)|(uint)i,0x45454357))|1;
            assigned=0;progress=(plot.Construction-.5f)/3;
            var city=Site.City;
            if(Village || city?.Alive!=true)return true;
            var profile=city.GetOrCreate(true)?.ee_facilities;
            if(profile?.Slots==null || profile.CityId!=city.Id || (uint)i>=profile.Slots.Length)return true;
            var project=profile.Slots[i];
            if(project==null || (int)project.Kind!=i || project.BuildTarget<=0 ||
                project.BuildTarget!=plot.Tier || PaidPhase(project.BuildProgress)!=plot.Construction)return true;
            progress=project.BuildProgress;
            if(!UnderSiegeBlockade && Site.Population>0)
                assigned=Math.Min(ConstructionShift(Site.Population),Math.Max(0,project.Workers));
            return true;
        }
    }
}
