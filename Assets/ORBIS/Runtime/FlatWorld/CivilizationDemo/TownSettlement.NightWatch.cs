using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum TownNightStage : byte
    {
        Curfew = 0,        // 古代宵禁：入夜关门清街，仅有巡夜士兵持火把巡逻
        OilLamps = 1,      // 街灯初设：官道与坊市点亮油灯/宫灯路灯，夜禁渐弛
        NightMarket = 2,   // 解除宵禁：繁华夜市、连串灯笼与夜游市民，城门夜开
        ElectricNight = 3  // 电灯不夜城：近代/现代铸铁电灯路灯遍布各环，夜市通宵达旦
    }

    internal sealed partial class TownSettlement
    {
        const float NightWatchStart = -.055f, NightWatchEnd = .015f;
        byte nightClosedGates, nightGateOverrides;
        bool nightWatchFilled;
        // Optional test/preview override (-1 = automatic from real civilization technology & urban era).
        internal int NightStageOverride = -1;
        // The work payload keeps the day orders. Scheduled closures are recalculated on load.
        // Generated street rings can exist before the individual crew finishes the
        // corresponding guard post. Keep orders for those doors in this settlement
        // for the session. Never write an invalid construction bit to the save.
        int streetClosing, streetNightPass;
#if UNITY_EDITOR
        // The city probe can select a historic curfew without changing its local clock.
        internal bool WatchClockPreview;
        bool ClockGates => Site!=null && (NightStageOverride<0 || WatchClockPreview);
#else
        bool ClockGates => Site!=null && NightStageOverride<0;
#endif
        internal float GateSchedule => ClockGates ?
            FortificationGateController.Schedule(FortificationGateController.Hour(GameDay,Site.Location.Longitude)) :
            IsNight ? 0 : 1;
        internal bool StreetCurfew => !WallsAreCeremonial && GateSchedule<1 && NightLifeStage<=TownNightStage.OilLamps;
        internal bool ScheduledGate(int side) => GateBuilt(side) ? (nightClosedGates & (1<<side))!=0 :
            ((streetClosing|streetNightPass) & (1<<side))==0;
        internal int StreetOrders(bool curfew)
        {
            if (WallsAreCeremonial) { streetClosing=streetNightPass=0; return 0; }
            int bits=0;
            for (int s=0;s<TownFortifications.Sides;s++)
            {
                int bit=1<<s;
                if (GateBuilt(s))
                {
                    if ((streetClosing&bit)!=0 && (GateClosed(s) || SetGateClosed(s,true))) streetClosing&=~bit;
                    if (GateClosed(s)) bits|=bit;
                }
                else if ((streetClosing&bit)!=0 || curfew && (streetNightPass&bit)==0) bits|=bit;
            }
            return bits;
        }

        internal bool SetStreetOrder(int side,bool close)
        {
            if ((uint)side>=TownFortifications.Sides || WallsAreCeremonial) return false;
            int bit=1<<side;
            if (GateBuilt(side))
            {
                if (!SetGateClosed(side,close)) return false;
                if (!close && StreetCurfew) nightGateOverrides|=(byte)bit;
                return true;
            }
            if (close) streetClosing|=bit;
            else streetClosing&=~bit;
            if (StreetCurfew && !close) streetNightPass|=bit;
            else streetNightPass&=~bit;
            return true;
        }

        byte ManualGateMask => (byte)(ClosedGateMask & ~nightClosedGates);

        internal TownNightStage NightLifeStage
        {
            get
            {
                if (Village) return TownNightStage.Curfew;
                if (NightStageOverride >= 0)
                    return (TownNightStage)Mathf.Clamp(NightStageOverride, 0, (int)TownNightStage.ElectricNight);

                var city = Site?.City;
                int eraTier = 1;
                bool hasElectric = false, hasNightMarketTech = false, hasLampTech = false;
                if (city != null && TechnologySystem.IsEnabled)
                {
                    TechnologySystem.EnsureLoaded();
                    string techCulture = TechnologySystem.GetCultureOf(city);
                    if (!string.IsNullOrEmpty(techCulture))
                    {
                        eraTier = TechnologySystem.GetEraTier(techCulture);
                        hasElectric = eraTier >= 7
                            || TechnologySystem.HasTech(techCulture, "electricity")
                            || TechnologySystem.HasTech(techCulture, "industrialization");
                        hasNightMarketTech = eraTier >= 5
                            || TechnologySystem.HasTech(techCulture, "charter_towns")
                            || TechnologySystem.HasTech(techCulture, "printing")
                            || TechnologySystem.HasTech(techCulture, "banking");
                        hasLampTech = eraTier >= 4
                            || TechnologySystem.HasTech(techCulture, "architecture")
                            || TechnologySystem.HasTech(techCulture, "postal_roads")
                            || TechnologySystem.HasTech(techCulture, "currency");
                    }
                }

                if (hasElectric) return TownNightStage.ElectricNight;
                if (hasNightMarketTech || UrbanExpansionTier >= 2) return TownNightStage.NightMarket;
                if (hasLampTech || UrbanExpansionTier >= 1) return TownNightStage.OilLamps;
                return TownNightStage.Curfew;
            }
        }

        internal bool CurfewActive => IsNight && !Village && (UnderSiegeBlockade || NightLifeStage == TownNightStage.Curfew);
        internal bool HasStreetLamps => !Village && NightLifeStage >= TownNightStage.OilLamps;
        internal bool HasNightMarket => IsNight && !Village && !UnderSiegeBlockade && NightLifeStage >= TownNightStage.NightMarket;

        internal string NightLifeLabel => UnderSiegeBlockade
            ? "战时戒严宵禁"
            : NightLifeStage switch
            {
                TownNightStage.ElectricNight => "电灯路灯 · 不夜夜市",
                TownNightStage.NightMarket => "解除宵禁 · 繁华夜市",
                TownNightStage.OilLamps => "官道街灯 · 夜禁初弛",
                _ => "古代宵禁 · 巡夜执勤"
            };

        internal void SampleNightWatch(double day, Vector3 sun)
        {
            if (Site == null) return;
            var up = PlanetCoordinateSystem.SurfaceNormal(Site.Location);
            SampleNightWatch(day, (float)(up.X * sun.x + up.Y * sun.y + up.Z * sun.z));
        }

        void SampleNightWatch(double day, float altitude)
        {
            // A manual overnight pass expires at the following dawn, including
            // when a parked settlement is next visited several days later.
            double offset=ClockGates ? Site.Location.Longitude/(2*System.Math.PI) : 0;
            bool dawn=ClockGates ? FortificationGateController.CrossedDawn(GameDay+offset,day+offset) :
                day<GameDay || altitude<=0 && (nightGateOverrides!=0 || nightWatchFilled || streetNightPass!=0) && ElapsedDaylight(day);
            if (dawn)
            {
                streetNightPass = 0;
                nightGateOverrides = 0;
                nightWatchFilled = false;
            }
            GameDay = day;
            if (GateSchedule>=1) streetNightPass = 0;
            if (altitude < NightWatchStart) IsNight = true;
            else if (altitude > NightWatchEnd) IsNight = false;

            // Modern metropolis: the historic walls are heritage only — every gate stays open day & night.
            if (WallsAreCeremonial)
            {
                ReleaseCeremonialGates();
                return;
            }

            if (!FortificationsStarted) return;
            if (IsNight) TryFillNightWatch();
            else nightWatchFilled=false;
            // Residents follow solar light. Gatekeepers follow the local civil
            // clock, so summer twilight never changes the posted trading hours.
            if (StreetCurfew || UnderSiegeBlockade)
            {
                for (int side=0;side<TownFortifications.Sides;side++)
                {
                    int bit=1<<side;
                    if (((ClosedGateMask|nightGateOverrides)&bit)==0 && MoveGate(side,true))
                        nightClosedGates|=(byte)bit;
                }
                return;
            }

            nightGateOverrides = 0;
            if (nightClosedGates == 0 || WallContactActive) return;
            // Parked districts have no encounter actors, but the campaign can still
            // report an actual force at the wall.
            if (navigation == null && Site?.City is City city &&
                TownWallDefense.TryGetContact(city, Site.Key, Site.Tile, out _)) return;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                int bit = 1 << side;
                if ((nightClosedGates & bit) != 0 && MoveGate(side, false))
                    nightClosedGates &= (byte)~bit;
            }
        }

        bool ElapsedDaylight(double day)
        {
            if (day <= GameDay) return false;
            if (Site == null) return day - GameDay >= 1;
            var site = Site.Location;
            return DaylightDays(GameDay, day, site.Longitude, site.Latitude) > 0;
        }

        void TryFillNightWatch()
        {
            if (nightWatchFilled || Village || Site?.City == null || CompletedFortificationTier == 0 || People.Length == 0) return;
            foreach (var member in roster)
            {
                if (member.GuardRole != TownGuardRole.Infantry) continue;
                nightWatchFilled = true;
                return;
            }
            if (!CanEquip(TownGuardRole.Infantry)) return;
            // Prefer the second resident so that the first remains available for the works.
            for (int offset = 0; offset < People.Length; offset++)
            {
                var candidate = People[(offset + 1) % People.Length];
                if (candidate.GuardRole != TownGuardRole.Civilian || !candidate.Carrying.IsEmpty || candidate.AttendingWall ||
                    !FortificationLayout.IsWithinWall(candidate.Position)) continue;
                SetRole(candidate, TownGuardRole.Infantry);
                candidate.NightShift = true;
                return;
            }
        }
    }
}
