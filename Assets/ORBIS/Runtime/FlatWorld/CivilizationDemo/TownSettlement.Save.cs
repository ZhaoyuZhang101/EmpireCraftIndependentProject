using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using System.IO;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        const int PioneerWorkRecord = 0x50574E54; // TNWP wraps an ordinary, versioned town record.
        internal static string CargoLabel(TownCargo cargo)
        {
            var parts = new List<string>(5);
            if (cargo.Wood > 0) parts.Add("木材 " + cargo.Wood);
            if (cargo.Grain > 0) parts.Add("谷物 " + cargo.Grain);
            if (cargo.Fruit > 0) parts.Add("果实 " + cargo.Fruit);
            if (cargo.Meat > 0) parts.Add("肉 " + cargo.Meat);
            if (cargo.Pelts > 0) parts.Add("皮革 " + cargo.Pelts);
            if (cargo.Fish > 0) parts.Add("鲜鱼 " + cargo.Fish);
            if (cargo.Stone > 0) parts.Add("石材 " + cargo.Stone);
            if (cargo.Gold > 0) parts.Add("黄金 " + cargo.Gold);
            if (cargo.Iron > 0) parts.Add("铁矿 " + cargo.Iron);
            return string.Join("、", parts);
        }

        // The world host stores this payload by real settlement key. Paths and
        // graphics are reconstructed. Standing resources and warehouse stock live
        // in the world's resource ledger; only undelivered cargo belongs here.
        public byte[] CaptureWork()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            bool hasWallOrders = Array.Exists(roster, p => p.WallSide >= 0 || p.OrderedWallSection >= 0);
            bool hasDemolition = DemolishedWallMask != 0 || Array.Exists(ReclaimedLots, l => l.Done > 0f);
            bool hasExpansion = hasDemolition || HasNonDefaultExpansion || NeedsExtendedStreetRegister;
            bool hasHouseholds = hasExpansion || districtHealth != 100 || districtNutrition != 100 || streetRegister != null ||
                Array.Exists(roster, p => p.Health != 100 || p.Nutrition != 100 || p.Satiety != 100 || p.SpouseIndex >= 0);
            bool gathering=Array.Exists(roster,p=>IsMining(p.Task) || p.Carrying.Fish>0 || p.Carrying.Stone>0 || p.Carrying.Gold>0 || p.Carrying.Iron>0);
            if (PioneerFounded)
            {
                w.Write(PioneerWorkRecord);
                w.Write(pioneerLayout);
                w.Write(PioneerLotFunded);
                w.Write(DevelopmentDay);
            }
            if (gathering) w.Write(0x39574E54);
            w.Write(hasDemolition ? 0x38574E54 : hasExpansion ? 0x37574E54 : hasHouseholds ? 0x36574E54 : hasWallOrders ? 0x35574E54 : 0x34574E54);
            w.Write(Village); w.Write(observedSun); w.Write(IsNight); w.Write(GameDay);
            w.Write(Completed); w.Write(Lots.Length);
            foreach (var lot in Lots) w.Write(lot.Done);
            w.Write(Beds.Length);
            foreach (var bed in Beds) w.Write(bed.SownDay);
            w.Write(roster.Length);
            foreach (var p in roster)
            {
                w.Write(p.Name); w.Write(p.Trade); w.Write(p.Age);
                w.Write((byte)p.Task); w.Write(p.Position.x); w.Write(p.Position.y);
                w.Write(p.Facing.x); w.Write(p.Facing.y); w.Write(p.Remaining);
                w.Write(p.Loads); w.Write(p.Visits); w.Write(p.JobCycle); w.Write(p.Destination);
                w.Write(p.Bed); w.Write(p.TreeTile); w.Write(p.TreeSlot); w.Write(p.PreyId);
                w.Write(p.WorkPoint.x); w.Write(p.WorkPoint.y); w.Write(p.WorkingAtSource);
                w.Write(p.Carrying.Wood); w.Write(p.Carrying.Grain); w.Write(p.Carrying.Fruit);
                w.Write(p.Carrying.Meat); w.Write(p.Carrying.Pelts);
                if (gathering) { w.Write(p.Carrying.Fish); w.Write(p.Carrying.Stone); w.Write(p.Carrying.Gold); w.Write(p.Carrying.Iron); }
                w.Write((byte)p.GuardRole); w.Write(p.NightShift); w.Write((byte)p.PostAttempt);
            }
            w.Write(FortificationsStarted); w.Write(FortificationWork); w.Write(ManualGateMask);
            w.Write(pendingWorkSeconds); w.Write(establishedLayout);
            // The accepted tier is the wall's paid receipt, even at zero
            // progress. Keep the existing representation for older saves.
            w.Write(LayoutPlan); w.Write((byte)FortificationTargetTier); w.Write(FortificationUpgradeWork);
            if (hasHouseholds) w.Write(hasWallOrders);
            if (hasWallOrders)
            {
                foreach (var p in roster)
                {
                    w.Write((sbyte)p.OrderedWallSection); w.Write((sbyte)p.WallSide);
                    w.Write((sbyte)p.WallSlot); w.Write((sbyte)p.WallOrder);
                    w.Write(p.OnWallWalk); w.Write(p.WallProgress);
                }
            }
            if (hasHouseholds)
            {
                w.Write((byte)districtHealth); w.Write((byte)districtNutrition);
                foreach (var p in roster) { w.Write((byte)p.Health); w.Write((byte)p.Nutrition); w.Write((byte)p.Satiety); w.Write((sbyte)p.SpouseIndex); }
                if (hasExpansion)
                {
                    WriteStreetRegisterV7(w);
                    WriteExpansionState(w);
                    if (hasDemolition) WriteWallDemolitionState(w);
                }
                else WriteStreetRegister(w);
            }
            if (PioneerFounded) WritePioneerOutskirts(w);
            if (Cropland!=null && (Cropland.Plots.Count!=0 || Cropland.Returning)) Cropland.Write(w);
            Provision?.Write(w);
            if(districtPlan.HasOrders)Districts.Write(w);
            UpgradeSchedule?.Write(w);
            if(LocalLotStarted && Current.Done==0){w.Write(LocalReceipt);w.Write((byte)Completed);}
            FacilityWorks?.Write(w);
            w.Flush(); return stream.ToArray();
        }

        public void RestoreWork(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 65536) return;
            using var stream = new MemoryStream(data, false);
            using var r = new BinaryReader(stream);
            try
            {
                int version = r.ReadInt32();
                bool pioneer = version == PioneerWorkRecord;
                bool savedPioneerLayout = pioneer && r.ReadBoolean();
                bool funded = pioneer && r.ReadBoolean();
                double workedThrough = pioneer ? r.ReadDouble() : double.NaN;
                if (pioneer)
                {
                    if (Village || double.IsInfinity(workedThrough)) return;
                    version = r.ReadInt32();
                }
                bool gathering=version==0x39574E54;
                if (gathering) { version=r.ReadInt32(); if (version<0x34574E54 || version>0x38574E54) return; }
                bool legacy = version == 0x31574E54;
                bool hasDemolition = version == 0x38574E54;
                bool hasExpansion = hasDemolition || version == 0x37574E54;
                bool hasHouseholds = hasExpansion || version == 0x36574E54;
                bool hasWallOrders = version == 0x35574E54;
                bool paidFieldTroops = version == 0x34574E54 || hasWallOrders || hasHouseholds;
                bool hasDistricts = paidFieldTroops || version == 0x33574E54;
                if ((!legacy && !hasDistricts && version != 0x32574E54) || r.ReadBoolean() != Village) return;
                bool hadSun = r.ReadBoolean(), night = r.ReadBoolean();
                double day = r.ReadDouble();
                int completed = r.ReadInt32();
                bool transfer=!pioneer && !Village && Site?.PromotedSeat==true;
                if (double.IsNaN(day) || double.IsInfinity(day) || completed < (savedPioneerLayout || transfer ? 0 : 1) ||
                    completed > Lots.Length || r.ReadInt32() != Lots.Length || funded && completed == Lots.Length) return;
                var template = savedPioneerLayout == pioneerLayout ? Lots : MakeLots(false, 1, savedPioneerLayout, out _);
                var progress = new float[Lots.Length];
                for (int i = 0; i < progress.Length; i++)
                {
                    progress[i] = r.ReadSingle();
                    float work = template[i].Work;
                    if (!FMath.Finite(progress[i]) || progress[i] < 0 || progress[i] > work || i < completed && progress[i] < work ||
                        pioneer && (i > completed && progress[i] > 0 || i == completed && (progress[i] >= work || progress[i] > 0 && !funded))) return;
                }
                if (r.ReadInt32() != Beds.Length) return;
                var sowing = new double[Beds.Length];
                for (int i = 0; i < sowing.Length; i++) { sowing[i] = r.ReadDouble(); if (double.IsInfinity(sowing[i])) return; }
                int count = r.ReadInt32();
                if ((uint)count > MaxCrew || legacy && (Village ? count != 3 : count != 4 && count != 6)) return;
                var back = new Resident[count];
                for (int i = 0; i < back.Length; i++)
                {
                    var p = legacy ? NewResident(i, true, count) : new Resident(r.ReadString(), r.ReadString(), r.ReadInt32(), i);
                    if (p.Name.Length > 512 || p.Trade.Length > 128 || (uint)p.Age > 150) return;
                    p.Task = (Activity)r.ReadByte(); p.Position = ReadPoint(r); p.Facing = ReadPoint(r); p.Remaining = r.ReadSingle();
                    p.Loads = r.ReadInt32(); p.Visits = r.ReadInt32(); p.JobCycle = r.ReadInt32(); p.Destination = r.ReadInt32();
                    p.Bed = r.ReadInt32(); p.TreeTile = r.ReadInt32(); p.TreeSlot = r.ReadInt32(); p.PreyId = r.ReadInt32();
                    p.WorkPoint = ReadPoint(r); p.WorkingAtSource = r.ReadBoolean();
                    p.Carrying = new TownCargo { Wood = r.ReadInt32(), Grain = r.ReadInt32(), Fruit = r.ReadInt32(),
                        Meat = r.ReadInt32(), Pelts = r.ReadInt32() };
                    if (gathering)
                    {
                        p.Carrying.Fish=r.ReadInt32(); p.Carrying.Stone=r.ReadInt32(); p.Carrying.Gold=r.ReadInt32(); p.Carrying.Iron=r.ReadInt32();
                        if (p.Carrying.Fish<0 || p.Carrying.Stone<0 || p.Carrying.Gold<0 || p.Carrying.Iron<0) return;
                    }
                    if (hasDistricts)
                    {
                        p.GuardRole = (TownGuardRole)r.ReadByte(); p.NightShift = r.ReadBoolean(); p.PostAttempt = r.ReadByte();
                        if (p.GuardRole > TownGuardRole.Artillery || p.PostAttempt >= TownFortifications.Sides * 4 ||
                            p.GuardRole == TownGuardRole.Civilian && (p.NightShift || p.Task == Activity.Guard)) return;
                    }
                    if (p.Task < Activity.Collect || p.Task > (gathering ? Activity.MineIron : paidFieldTroops ? Activity.Muster : hasDistricts ? Activity.Guard : Activity.Unload) || !ValidPoint(p.Position) || !ValidPoint(p.Facing) ||
                        !ValidPoint(p.WorkPoint) || !FMath.Finite(p.Remaining) || p.Loads < 0 || p.Visits < 0 || p.JobCycle < 0 ||
                        (uint)p.Destination >= Lots.Length || (uint)p.Bed >= Beds.Length || p.Carrying.Wood < 0 ||
                        p.Carrying.Grain < 0 || p.Carrying.Fruit < 0 || p.Carrying.Meat < 0 || p.Carrying.Pelts < 0) return;
                    if (!paidFieldTroops && IsFieldTroop(p.GuardRole))
                    {
                        // V3 assigned equipment freely to sentries. These citizens never entered a paid field unit.
                        p.GuardRole = TownGuardRole.Civilian; p.NightShift = false; p.PostAttempt = 0;
                        if (p.Task == Activity.Guard) { p.Task = Activity.Collect; p.WorkingAtSource = false; }
                    }
                    if (paidFieldTroops && (p.Task == Activity.Guard && p.GuardRole != TownGuardRole.Infantry ||
                        p.Task == Activity.Muster && !IsFieldTroop(p.GuardRole) || p.NightShift && p.GuardRole != TownGuardRole.Infantry)) return;
                    if (!p.Carrying.IsEmpty && p.Task != Activity.Sleep && p.Task != Activity.GoHome) p.Task = Activity.Unload;
                    if (legacy && (p.Task == Activity.Deliver || p.Task == Activity.Build))
                    {
                        if (completed < Lots.Length) p.Destination = completed;
                        else p.Task = Activity.Return;
                    }
                    back[i] = p;
                }
                bool started = !legacy && r.ReadBoolean();
                float wallWork = legacy ? 0 : r.ReadSingle();
                byte closed = legacy ? (byte)0 : r.ReadByte();
                double partial = legacy ? 0 : r.ReadDouble();
                // In V1 the 4- and 6-person urban crews uniquely identified the two
                // different street plans. A founding date can cross a month on reload.
                bool established = legacy ? (Village ? establishedLayout : count == 4) : r.ReadBoolean();
                byte plan = hasDistricts ? r.ReadByte() : (byte)0;
                int targetTier = hasDistricts ? r.ReadByte() : started ? 1 : 0;
                float upgradeWork = hasDistricts ? r.ReadSingle() : 0;
                if (hasHouseholds) hasWallOrders = r.ReadBoolean();
                if (hasWallOrders)
                {
                    foreach (var p in back)
                    {
                        p.OrderedWallSection = r.ReadSByte(); p.WallSide = r.ReadSByte(); p.WallSlot = r.ReadSByte();
                        p.WallOrder = r.ReadSByte(); p.OnWallWalk = r.ReadBoolean(); p.WallProgress = r.ReadSingle();
                        if (p.OrderedWallSection < -1 || p.OrderedWallSection >= TownFortifications.SectionCount ||
                            p.OrderedWallSection >= 0 && p.GuardRole != TownGuardRole.Infantry ||
                            p.WallSide < -1 || p.WallSide >= TownFortifications.Sides ||
                            p.WallSlot < -1 || p.WallSlot >= TownWallWalk.SlotsPerSide ||
                            (p.WallSide < 0) != (p.WallSlot < 0) || (p.WallSide < 0) != (p.WallOrder < 0) ||
                            p.WallOrder < -1 || p.WallOrder >= TownFortifications.Sides + TownFortifications.SectionCount ||
                            !FMath.Finite(p.WallProgress) || p.WallProgress < 0 || p.WallProgress > 1 ||
                            p.OnWallWalk && p.WallSide < 0 || !p.OnWallWalk && p.WallProgress != 0) return;
                        if (p.WallSide >= 0 &&
                            (TownFortifications.Progress(wallWork, TownWallWalk.StairSection(p.WallSide,p.WallSlot)) < 1 ||
                             TownFortifications.Progress(wallWork, TownWallWalk.PostSection(p.WallSide,p.WallSlot)) < 1)) return;
                    }
                }
                int streetHealth = 100, streetSatiety = 100;
                StreetPerson[] savedStreet = null;
                float savedGrowthWork = 0f;
                int savedExpansionTier = 0;
                (bool started, float work, byte closed)[] savedRings = null;
                float[] savedExpansionLots = null;
                byte savedDemolishedMask = 0;
                float savedInnerDemoP = 0f, savedMidDemoP = 0f;
                float[] savedReclaimedLots = null;
                if (hasHouseholds)
                {
                    streetHealth = r.ReadByte(); streetSatiety = r.ReadByte();
                    if (streetHealth > 100 || streetSatiety > 100) return;
                    foreach (var p in back)
                    {
                        p.Health = r.ReadByte(); p.Nutrition = r.ReadByte(); p.Satiety = r.ReadByte(); p.SpouseIndex = r.ReadSByte();
                        if (p.Health > 100 || p.Nutrition > 100 || p.Satiety > 100 || p.SpouseIndex < -1 || p.SpouseIndex >= count || p.SpouseIndex == p.Index) return;
                    }
                    foreach (var p in back)
                        if (p.SpouseIndex >= 0 && back[p.SpouseIndex].SpouseIndex != p.Index) return;
                    if (hasExpansion)
                    {
                        if (!ReadStreetRegisterV7(r, out savedStreet)) return;
                        if (!ReadExpansionState(r, out savedGrowthWork, out savedExpansionTier, out savedRings, out savedExpansionLots)) return;
                        if (hasDemolition && !ReadWallDemolitionState(r, out savedDemolishedMask, out savedInnerDemoP, out savedMidDemoP, out savedReclaimedLots)) return;
                    }
                    else if (!ReadStreetRegister(r, out savedStreet)) return;
                }
                SavedPioneerOutskirts outskirts = null;
                if (pioneer && !ReadPioneerOutskirts(r, out outskirts)) return;
                CityFarm farm=null;
                CityProvisions provision=null;
                CityDistrictPlan districts=null;
                CityUpgradeSchedule schedule=null;
                int receipt=-1;
                CityFacilityWorks facilityWorks=null;
                while(stream.Position<stream.Length)
                {
                    int tag=r.ReadInt32();
                    stream.Position-=4;
                    if(tag==CityProvisions.Magic && provision==null)provision=CityProvisions.Read(r);
                    else if((tag==CityUpgradeSchedule.Magic || tag==CityUpgradeSchedule.LegacyMagic) && schedule==null && !pioneer)
                        schedule=CityUpgradeSchedule.Read(r);
                    else if(tag==LocalReceipt && schedule!=null && !Village && !pioneer && receipt<0)
                    {
                        r.ReadInt32();receipt=r.ReadByte();
                        if(receipt!=completed || receipt>=progress.Length || progress[receipt]!=0)return;
                    }
                    else if(tag==CityFacilityWorks.Magic && facilityWorks==null && !Village)
                        facilityWorks=CityFacilityWorks.Read(r);
                    else if(CityDistrictPlan.IsRecord(tag))
                    {
                        if(districts!=null || Village || pioneer)return;
                        districts=CityDistrictPlan.Read(r);
                    }
                    else if(farm==null)farm=CityFarm.Read(r,WorkWorld?.Count??int.MaxValue);
                    else return;
                }
                if(transfer && completed==0 && schedule==null)return;
                if (!ValidLayoutPlan(plan) || !ValidFortificationTiers(started, wallWork, targetTier, upgradeWork) ||
                    !ValidFortifications(started, wallWork, closed) || !(partial >= 0 && partial < WorkQuantum) || stream.Position != stream.Length) return;
                var previousNav = navigation;
                previousNav?.UnbindTown(this);
                // An older city can have a real hall-first payload from before camps existed.
                // Keep its layout, progress, and inhabitants even when its core record identifies a pioneer origin.
                PioneerFounded |= pioneer;
                pioneerLayout = savedPioneerLayout;
                PioneerLotFunded = funded || !pioneer && PioneerFounded && completed < progress.Length && progress[completed] > 0;
                if (pioneer) DevelopmentDay = workedThrough;
                RestoreLayout(established, plan);
                for (int i = 0; i < Lots.Length; i++) Lots[i].Done = progress[i];
                for (int i = 0; i < Beds.Length; i++) Beds[i].SownDay = sowing[i];
                if (SharesUrbanFields)
                {
                    RegisterGatheringGround();
                    var state=FlatHarvestResources.Of(WorkWorld);
                    if (!state.GatheringFarms.ContainsKey(Site.City.Id))
                        {
                        var seed=CityGatheringSites.Farm(Site.City); double origin=FarmCalendarOrigin();
                        for(int i=0;i<sowing.Length;i++)seed.Sown[i]=sowing[i]-origin;
                    }
                    SyncUrbanFields();
                }
                roster = back;
                districtHealth = streetHealth; districtNutrition = streetSatiety; streetRegister = savedStreet;
                observedSun = hadSun; IsNight = night; GameDay = day; Completed = completed;
                foreach (var person in roster) person.SleepingOutdoors = PioneerFounded && completed == 0 && person.Sleeping;
                PublishTimberReserve();
                if (PioneerFounded) RegisterGatheringGround();
                pendingWorkSeconds = partial;
                RestoreFortifications(started, wallWork, closed);
                RestoreFortificationTiers(targetTier, upgradeWork);
                if (hasExpansion) ApplyExpansionState(savedGrowthWork, savedExpansionTier, savedRings, savedExpansionLots);
                if (hasDemolition) ApplyWallDemolitionState(savedDemolishedMask, savedInnerDemoP, savedMidDemoP, savedReclaimedLots);
                else ResetWallDemolition();
                if (pioneer) RestorePioneerOutskirts(outskirts);
                RegisterFarm(farm,false);
                Provision=provision;
                InstallDistricts(districts);
                UpgradeSchedule=schedule;
                paidLocalLot=receipt;
                InstallFacilityWorks(facilityWorks);
                if(schedule!=null)
                {
                    UpgradeRevision++;
                    activeUpgradeHands=schedule.Funded?ConstructionShift(Site?.Population??0):0;
                }
                wallPassages = null;
                previousNav?.BindTown(this);
                PublishWallWatch();
            }
            catch (InvalidDataException) { }
            catch (IOException) { }
            catch (FormatException) { }
        }

        // Modern masterplans are surveyed by a shift or an older detailed map. Once a real
        // site has been paid for, keep its plot and model available at every zoom.
        sealed class SavedPioneerOutskirts
        {
            public float[] FarmWork, BlockWork;
            public float Banked;
            public int Target;
            public Vector2[] Positions;
            public bool[] Built;
            public (TownArchitecture.ModernBlockKind Kind, Quaternion Yaw, Vector3 Scale)[] Models;
            public readonly List<ModernBuildSite> Active = new List<ModernBuildSite>();
        }

        void WritePioneerOutskirts(BinaryWriter w)
        {
            w.Write(pioneerFarmWork != null);
            if (pioneerFarmWork != null) foreach (float work in pioneerFarmWork) w.Write(work);
            w.Write(bankedModernWorkSeconds);
            int blocks = modernPlanPositions.Length;
            w.Write(blocks);
            if (blocks == 0) return;
            bool models = ModernBlockModels.Length == blocks;
            w.Write(models);
            w.Write(ModernTargetBlocks);
            for (int i = 0; i < blocks; i++)
            {
                var pos = modernPlanPositions[i];
                w.Write(pos.x); w.Write(pos.y);
                w.Write(i < modernPlanWork.Length ? modernPlanWork[i] : 14f);
                w.Write(modernBlockBuilt[i]);
                if (!models) continue;
                var model = ModernBlockModels[i];
                w.Write((byte)model.Kind);
                w.Write(model.Yaw.x); w.Write(model.Yaw.y); w.Write(model.Yaw.z); w.Write(model.Yaw.w);
                w.Write(model.Scale.x); w.Write(model.Scale.y); w.Write(model.Scale.z);
            }
            w.Write(ActiveModernSites.Count);
            foreach (var site in ActiveModernSites)
            {
                w.Write(site.BlockIndex); w.Write(site.Progress); w.Write(site.CraneYaw);
            }
        }

        static bool ReadPioneerOutskirts(BinaryReader r, out SavedPioneerOutskirts saved)
        {
            saved = new SavedPioneerOutskirts();
            bool Between(float value, float min, float max) => FMath.Finite(value) && value >= min && value <= max;
            if (r.ReadBoolean())
            {
                saved.FarmWork = new float[MaxFarmsteads];
                for (int i = 0; i < saved.FarmWork.Length; i++)
                    if (!Between(saved.FarmWork[i] = r.ReadSingle(), 0, FarmBuildWork)) return false;
            }
            saved.Banked = r.ReadSingle();
            int count = r.ReadInt32();
            // The largest supported grid contains 26 × 26 cells. Leave room for extensions.
            if (!Between(saved.Banked, 0, 20000) || (uint)count > 1024) return false;
            if (count == 0) return true;
            bool models = r.ReadBoolean();
            saved.Target = r.ReadInt32();
            if ((uint)saved.Target > count) return false;
            saved.Positions = new Vector2[count];
            saved.BlockWork = new float[count];
            saved.Built = new bool[count];
            if (models) saved.Models = new (TownArchitecture.ModernBlockKind, Quaternion, Vector3)[count];
            for (int i = 0; i < count; i++)
            {
                var pos = saved.Positions[i] = ReadPoint(r);
                if (!Between(pos.x, -4096f, 4096f) || !Between(pos.y, -4096f, 4096f) ||
                    !Between(saved.BlockWork[i] = r.ReadSingle(), 0f, 10000f)) return false;
                saved.Built[i] = r.ReadBoolean();
                if (!models) continue;
                var kind = (TownArchitecture.ModernBlockKind)r.ReadByte();
                var yaw = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var scale = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (!Enum.IsDefined(typeof(TownArchitecture.ModernBlockKind), kind) ||
                    !Between(yaw.x, -1, 1) || !Between(yaw.y, -1, 1) || !Between(yaw.z, -1, 1) || !Between(yaw.w, -1, 1) ||
                    !Between(scale.x, .001f, 4096f) || !Between(scale.y, .001f, 4096f) || !Between(scale.z, .001f, 4096f)) return false;
                saved.Models[i] = (kind, yaw, scale);
            }
            int active = r.ReadInt32();
            if ((uint)active > 6 || active > count) return false;
            for (int i = 0; i < active; i++)
            {
                int id = r.ReadInt32();
                float progress = r.ReadSingle(), yaw = r.ReadSingle();
                if ((uint)id >= count || saved.Built[id] || saved.Active.Exists(site => site.BlockIndex == id) ||
                    !Between(progress, 0, 1) || !Between(yaw, 0, 360)) return false;
                saved.Active.Add(new ModernBuildSite { BlockIndex = id, Progress = progress, CraneYaw = yaw,
                    LocalPos = saved.Positions[id], WorkRequired = Mathf.Max(6f, saved.BlockWork[id]) });
            }
            return true;
        }

        void RestorePioneerOutskirts(SavedPioneerOutskirts saved)
        {
            pioneerFarmWork = saved.FarmWork;
            bankedModernWorkSeconds = saved.Banked;
            modernPlanPositions = saved.Positions ?? Array.Empty<Vector2>();
            modernPlanWork = saved.BlockWork ?? Array.Empty<float>();
            modernBlockBuilt = saved.Built ?? Array.Empty<bool>();
            ModernBlockModels = saved.Models ?? Array.Empty<(TownArchitecture.ModernBlockKind, Quaternion, Vector3)>();
            ModernTargetBlocks = saved.Target;
            ModernPlannedBlockCount = modernPlanPositions.Length;
            ModernCompletedBlocks = 0;
            foreach (bool built in modernBlockBuilt) if (built) ModernCompletedBlocks++;
            modernPlanSeeded = ModernPlannedBlockCount > 0;
            ActiveModernSites.Clear();
            ActiveModernSites.AddRange(saved.Active);
        }

        static Vector2 ReadPoint(BinaryReader r) => new Vector2(r.ReadSingle(), r.ReadSingle());
        static bool ValidPoint(Vector2 p) => FMath.Finite(p.x) && FMath.Finite(p.y) && Mathf.Abs(p.x) <= GatheringRadius+3 && Mathf.Abs(p.y) <= GatheringRadius+3;
    }
}
