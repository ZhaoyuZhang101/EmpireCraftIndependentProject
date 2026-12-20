using System;
using System.Text;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Version-six saves put a hall first. Do not reinterpret its index as
        // a pioneer roof or make an established province pay a second kit.
        internal bool HasPioneerMilestones => PioneerFounded && pioneerLayout;

        // Provenance is permanent. The founding scene lasts only until the first completed roof,
        // including for a restored town or a player restart with a new supply of timber.
        internal bool UsesPioneerCamp => PioneerFounded && Completed == 0;
        internal bool UsesPaidStreets => PioneerFounded && Completed != 0;

        static int PaidPhase(float progress) => progress >= 1 ? 0 : Math.Max(1, (int)Math.Ceiling(progress * 3));
        static CityBuildingKind PaidKind(TownBuildingKind kind) => kind switch {
            TownBuildingKind.Hall => CityBuildingKind.Hall,
            TownBuildingKind.Granary => CityBuildingKind.Granary,
            TownBuildingKind.Market => CityBuildingKind.Market,
            TownBuildingKind.Workshop => CityBuildingKind.Workshop,
            TownBuildingKind.Watchtower => CityBuildingKind.Watchtower,
            _ => CityBuildingKind.House
        };
        static CityBuildingKind TowerKind(int i) => i%5==0 ? CityBuildingKind.Highrise : CityBuildingKind.Midrise;

        internal CityConstructionBook CapturePaidStreets()
        {
            if (!UsesPaidStreets) return null;
            var parcels = new System.Collections.Generic.List<CityContract>();
            CityContractSource Source(CityContractLedger ledger,int slot) => new(ledger, Site?.Key??0, slot);
            for (int i = 0; i < MaterializedLotCount; i++)
                parcels.Add(new CityContract(PaidKind(Lots[i].Kind), i < Completed ? 0 : PaidPhase(Lots[i].Progress),
                    false,Source(CityContractLedger.Core,i)));
            foreach (var lot in ExpansionLots)
                if (lot.Dry)
                    parcels.Add(new CityContract(PaidKind(lot.Kind), lot.Completed ? 0 : PaidPhase(lot.Progress),
                        lot.Done<=0,Source(CityContractLedger.Expansion,lot.Index)));
            foreach (var lot in ReclaimedLots)
                if (lot.Dry)
                    parcels.Add(new CityContract(PaidKind(lot.Kind), lot.Completed ? 0 : PaidPhase(lot.Progress),
                        lot.Done<=0,Source(CityContractLedger.Reclaimed,lot.Index)));
            // Keep the farm belt in founding order even if a crane is paid
            // first. The construction book trims all unused trailing slots.
            // Old detailed plans stored a model per tower before farms had
            // frontages. Leave those towers in their original street slots.
            bool towersFirst=ModernBlockModels.Length>0 && ModernBlockModels.Length==ModernPlannedBlockCount;
            if(!towersFirst) AddFarms();
            bool showTowers=IsModernMetropolis;
            if (showTowers || towersFirst && pioneerFarmWork!=null)
                for (int i=0; i<ModernPlannedBlockCount; i++)
                {
                    bool paid=GetModernBlockState(i,out float progress,out bool active,out _);
                    parcels.Add(new CityContract(TowerKind(i),active ? PaidPhase(progress) : 0,
                        !paid,Source(CityContractLedger.Modern,i)));
                }
            if(towersFirst) AddFarms();
            return new CityConstructionBook(parcels, Site?.Population ?? 0, InnerWallCleared ? 0 : CompletedFortificationTier,
                CaptureFortification(),new CityExpansionWalls(CaptureExpansionWall(1),CaptureExpansionWall(2)));

            void AddFarms()
            {
                if(pioneerFarmWork==null && ModernPlannedBlockCount==0)return;
                for(int i=0;i<MaxFarmsteads;i++)
                {
                    float progress=i<Farmsteads.Length ? FarmsteadProgress(Farmsteads[i]) : 0;
                    parcels.Add(new CityContract(CityBuildingKind.House,PaidPhase(progress),
                        progress<=0,Source(CityContractLedger.Farmstead,i)));
                }
            }
        }

        internal bool HasTentCamp => HasPioneerMilestones && Completed==0 && HallLotIndex>=0;

        // A pin only needs the rank. Defer surveying expansion rings until
        // local growth can actually promote a seat or the detail panel opens.
        internal string PioneerRank
        {
            get
            {
                int population=Site?.Population ?? 0;
                return Completed<Lots.Length || population<PioneerProgress.CityPopulation
                    ? new PioneerProgress(Completed,population,0,0).Name : PioneerGrowth.Name;
            }
        }

        internal PioneerProgress PioneerGrowth
        {
            get
            {
                int population=Site?.Population ?? 0;
                int finished=0, available=0;
                if (Completed >= PioneerProgress.MarketCore && CanExpandUrbanRings)
                {
                    // Use only legal plots. A headland with no outer belt
                    // must never demand a house on a sea tile.
                    int inner=CountDryExpansionLots(1);
                    available=inner==0 ? 0 : inner+CountDryExpansionLots(2);
                    finished=CountCompletedExpansionLots(1)+CountCompletedExpansionLots(2)+CountCompletedReclaimedLots();
                }
                return new PioneerProgress(Completed,population,finished+ModernCompletedBlocks,available);
            }
        }

        internal bool RingDemand(int tier, int population) => !HasPioneerMilestones ||
            population >= (tier==1 ? PioneerProgress.CityPopulation : PioneerProgress.OuterPopulation);

        // Count contracts as soon as the timber is paid. Middle and outer
        // streets can have crews working at the same time, so counting only
        // finished houses lets both crews claim the same household.
        int PioneerRoom(int population, int ownRing=0, bool ownModern=false)
        {
            if (!HasPioneerMilestones) return int.MaxValue;
            int limit=PioneerProgress.GrowthLimit(population);
            if (limit==int.MaxValue) return limit;
            if (!ownModern) limit-=ModernCompletedBlocks+ActiveModernSites.Count;
            foreach (var lot in ExpansionLots)
                if (lot.Ring!=ownRing && lot.Dry && lot.Done>0) limit--;
            if (ReclaimedLots!=null)
                foreach (var lot in ReclaimedLots)
                    if (lot.Dry && lot.Done>0) limit--;
            return Math.Max(0,limit);
        }

        internal string NextPioneerWork(PioneerProgress p, int timber)
        {
            if (p.Complete) return "都市已成形，后续按人口、经济和可建用地继续发展。";
            var note=new StringBuilder(72);
            note.Append("下一阶段  ").Append(p.NextName).Append("    ");
            int items=0;
            void Gap() { if (items++>0) note.Append("  ·  "); }
            for(int i=Completed;i<p.NextCore && i<Lots.Length;i++)
            {
                Gap();
                note.Append(Lots[i].Name);
                if (i!=Completed) continue;
                if (PioneerLotFunded || Current.Done>0)
                    note.Append(" ").Append((int)(100*Current.Progress)).Append('%');
                else if (i==0 && Site?.City?.PioneerSiteTimber>=CurrentTimberCost)
                    note.Append("（母城随队木料）");
                else if (timber < CurrentTimberCost)
                    note.Append("（缺木料 ").Append(CurrentTimberCost-timber).Append("）");
                else note.Append("（木料已备）");
            }
            if (p.NextPopulation>p.Population)
            {
                Gap(); note.Append("还需 ").Append(p.NextPopulation-p.Population).Append(" 人");
            }
            if (p.NextPlots>p.FinishedLots)
            {
                Gap();
                if (!FortificationsStarted) note.Append("完成内城防护，再");
                else if (CompletedFortificationTier==0) note.Append("内墙施工后");
                note.Append("扩建 ").Append(p.FinishedLots).Append('/').Append(p.NextPlots).Append(" 栋");
            }
            return note.ToString();
        }
    }
}
