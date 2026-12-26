using System;
using System.Collections.Generic;
using Arm=EmpireCraft.Core.CorpsArmSystem.Arm;

namespace EmpireCraft.Core
{
    // The campaign stores enlisted people as cohort strengths. A roll number
    // is a place in that actual formation, never an extra Person or a worker.
    // Slots above the current effective strength cannot be claimed.
    public readonly struct TownSoldier
    {
        public enum Source : byte { CityGuard, FieldArmy, LocalAccounts }
        public readonly Source Register;
        public readonly int RealmId, Station, Serial, Slot, Present;
        public readonly long CorpsId;
        public readonly Arm Branch;
        public readonly bool Attacking;
        public (int realm,long unit,int post,int number) Identity=>
            (RealmId,CorpsId,Register==Source.FieldArmy ? -1 : Station,Slot);

        public int Uniform=>unchecked((int)(CorpsId*37+Slot*17))&0x7fffffff;
        public string FormationName=>Register==Source.FieldArmy ? $"第{Serial}军 #{CorpsId}" :
            Register==Source.CityGuard ? "城防营" : "地方驻军";
        public string BranchName=>Branch==Arm.HeavyArtillery ? "重炮兵" : Branch==Arm.Artillery ? "炮兵" :
            Branch==Arm.Musket ? "火枪兵" : Branch==Arm.Rifle ? "步枪兵" : "步兵";

        internal TownSoldier(Source source,int realm,int station,CorpsData corps,int slot,int present,bool attacking)
        {
            Register=source;
            RealmId=realm;
            Station=station;
            CorpsId=corps?.id??-1;
            Serial=corps?.serial??0;
            Branch=corps==null || corps.arm<0 ? Arm.Infantry : (Arm)corps.arm;
            Slot=slot;
            Present=present;
            Attacking=attacking;
        }
    }

    public static partial class TownWallDefense
    {
        static int EffectiveStrength(CorpsData unit)
        {
            if(unit==null || unit.InContact || unit.id<0 || unit.embarked || !(unit.org>0) || unit.refusing ||
                !(unit.strength>=1) || float.IsInfinity(unit.strength))return 0;
            float strength=unit.strength*PalaceArmySystem.RealShare(unit);
            return strength>=1 ? (int)Math.Min(int.MaxValue,Math.Floor(strength)) : 0;
        }

        static bool HoldsPost(CorpsData unit,City city,int tile)
        {
            if(unit.zone_id!=tile || unit.target_zone_id>=0 && unit.target_zone_id!=tile ||
                unit.sector_city_id>=0 && unit.sector_city_id!=city.Id)return false;
            if(unit.task=="defend")return true;
            return unit.task=="reserve" && unit.parent_id<0 && unit.order_id<0 &&
                unit.pocket_months<=0 && unit.supply>=.5f;
        }

        // Read-only. Do not call Of, GetOrCreate, PlannedArm or recruitment
        // from the renderer. Looking at a gate must not open any accounts,
        // decide equipment, touch the random stream or change combat.
        public static int PresentInfantry(City city,int siteKey,int tile,
            List<TownSoldier> roster=null,int limit=48)
        {
            roster?.Clear();
            if(!IsSite(EmpireWorld.Current,city,siteKey,tile))return 0;
            var owner=FrontSystem.Controller(city.World.CellAt(tile));
            if(owner==null || !owner.Alive)return 0;
            int count=0;
            // A city's own peacekeeping contingent lives at the seat. A
            // separate village or an occupier cannot draw the same people.
            if(siteKey==city.Id && owner==city.Realm)
            {
                if(!PortedSystems.Enabled || !CorpsSystem.Enabled)
                    return Assign(roster,limit,TownSoldier.Source.LocalAccounts,owner.Id,tile,null,
                        Math.Max(0,city.Warriors()),false);
                if(CorpsSystem.NoMilitaryUnits &&
                    ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var record) &&
                    record.stability is CityStabilityData state && state.virtual_garrison>=1 &&
                    !float.IsInfinity(state.virtual_garrison))
                    count=Assign(roster,limit,TownSoldier.Source.CityGuard,owner.Id,tile,null,
                        (int)Math.Min(int.MaxValue,Math.Floor(state.virtual_garrison)),false);
            }
            if(!PortedSystems.Enabled || !CorpsSystem.Enabled ||
                !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(owner,out var data) ||
                data.corps==null)return count;
            foreach(var unit in data.corps)
            {
                if(unit==null || unit.kingdom_id!=owner.Id || !HoldsPost(unit,city,tile) || !AssaultInfantry(unit))continue;
                int live=EffectiveStrength(unit);
                if(live==0)continue;
                Assign(roster,limit,TownSoldier.Source.FieldArmy,owner.Id,tile,unit,live,false);
                count+=Math.Min(live,int.MaxValue-count);
            }
            return count;
        }

        // A tower or court may show a detail from the same roll. It cannot
        // take anyone already allocated outside or summon a guard from an
        // occupying enemy to protect the local ruler.
        internal static void InteriorDuty(City city,int siteKey,int tile,List<TownSoldier> roster,
            int places,Predicate<TownSoldier> posted,int sovereign=-1)
        {
            PresentInfantry(city,siteKey,tile,roster,96);
            int next=0;
            for(int i=0;i<roster.Count && next<places;i++)
            {
                var person=roster[i];
                if(sovereign>=0 && person.RealmId!=sovereign || posted?.Invoke(person)==true)continue;
                if(next!=i)roster[next]=person;
                next++;
            }
            if(next<roster.Count)roster.RemoveRange(next,roster.Count-next);
        }

        // A battery can be the leading force in a contact. Its escort must
        // be drawn from infantry facing that very wall, never from the gun.
        public static int AssaultRoll(City city,int siteKey,int tile,int realmId,int side,
            List<TownSoldier> roster,int limit=4) =>
            AttackingRoll(city,siteKey,tile,realmId,side,roster,limit,false,-1);

        // An artillery crew is drawn from the firing company, never from the
        // nearby escort. A wounded or withdrawn battery cannot keep firing.
        public static int BatteryRoll(City city,int siteKey,int tile,int realmId,int side,
            List<TownSoldier> roster,int limit=2,long company=-1) =>
            AttackingRoll(city,siteKey,tile,realmId,side,roster,limit,true,company);

        static int AttackingRoll(City city,int siteKey,int tile,int realmId,int side,
            List<TownSoldier> roster,int limit,bool guns,long company)
        {
            roster?.Clear();
            if((uint)side>=4 || !IsSite(EmpireWorld.Current,city,siteKey,tile) ||
                city.World.LiveWars.Count==0)return 0;
            var site=city.World.CellAt(tile);
            var controller=FrontSystem.Controller(site);
            var realm=city.World.RealmByKey(realmId);
            if(realm==null || !realm.Alive || controller==null || controller==realm || !Hostile(realm,controller) ||
                !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm,out var data) ||
                data.corps==null)return 0;
            int count=0;
            foreach(var unit in data.corps)
            {
                if(unit==null || unit.kingdom_id!=realmId || unit.militia || company>=0 && unit.id!=company ||
                    (guns ? (Arm)unit.arm is not (Arm.Artillery or Arm.HeavyArtillery) : !AssaultInfantry(unit)) ||
                    !Approach(city,site,unit,out int face,out _) || face!=side)continue;
                int live=EffectiveStrength(unit);
                if(live==0)continue;
                Assign(roster,limit,TownSoldier.Source.FieldArmy,realmId,tile,unit,live,true);
                count+=Math.Min(live,int.MaxValue-count);
            }
            return count;
        }

        static int Assign(List<TownSoldier> roster,int limit,TownSoldier.Source source,int realm,
            int tile,CorpsData unit,int live,bool attacking)
        {
            if(roster!=null)
            {
                int take=Math.Min(Math.Clamp(limit,0,96)-roster.Count,live);
                for(int i=0;i<take;i++)roster.Add(new TownSoldier(source,realm,tile,unit,i,live,attacking));
            }
            return live;
        }
    }
}
