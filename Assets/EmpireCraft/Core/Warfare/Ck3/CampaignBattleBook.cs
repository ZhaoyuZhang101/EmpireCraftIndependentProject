using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    /// <summary>One roster and one loss ledger for the strategic clock and the tactical camera.</summary>
    public sealed class CampaignEncounter
    {
        public readonly Realm Attacker, Defender;
        public readonly CorpsData AttackerCorps, DefenderCorps;
        public readonly FleetData AttackerFleet, DefenderFleet;
        public readonly int AttackTile, DefenseTile;
        public readonly Ck3BattleSimulation Simulation;
        public CampaignRetreat Retreat { get; internal set; }
        public bool Cancelled { get; private set; }
        public int EndDay { get; internal set; }

        internal CampaignEncounter(Ck3BattleSimulation sim, Realm attacker, CorpsData a, FleetData af, int at,
            Realm defender, CorpsData d, FleetData df, int dt)
        {
            Simulation=sim;
            Attacker=attacker; AttackerCorps=a; AttackerFleet=af; AttackTile=at;
            Defender=defender; DefenderCorps=d; DefenderFleet=df; DefenseTile=dt;
            if (a!=null) a.localBattle=sim;
            if (d!=null) d.localBattle=sim;
        }

        internal bool Valid => Attacker.Alive && Defender.Alive && Attacker.IsAtWarWith(Defender) &&
            Present(Attacker,AttackerCorps,AttackerFleet) && Present(Defender,DefenderCorps,DefenderFleet);

        bool Present(Realm realm, CorpsData corps, FleetData fleet) => corps != null
            ? corps.localBattle==Simulation && !corps.embarked && CorpsSystem.Of(realm).Contains(corps)
            : fleet?.localBattle==Simulation && NavySystem.Of(realm).Contains(fleet);

        public void Synchronize()
        {
            if (Cancelled || Simulation.AftermathApplied || Simulation.ObservedInRts) return;
            Apply(Simulation.Attacker,AttackerCorps,AttackerFleet);
            Apply(Simulation.Defender,DefenderCorps,DefenderFleet);
        }

        void Apply(Ck3BattleSide side, CorpsData corps, FleetData fleet)
        {
            if (corps?.localBattle==Simulation)
            {
                // Population contributions and campaign chronicles must receive each delta once.
                if (corps.strength>side.AliveSoldiers)
                    CorpsSystem.Casualties(corps,corps.strength-side.AliveSoldiers);
                corps.org=Math.Clamp(side.Morale,0f,100f);
            }
            if (fleet?.localBattle==Simulation) side.SynchronizeFleet(fleet);
        }

        internal void Release(bool cancel)
        {
            Cancelled=cancel;
            if (AttackerCorps?.localBattle==Simulation) AttackerCorps.localBattle=null;
            if (DefenderCorps?.localBattle==Simulation) DefenderCorps.localBattle=null;
            Simulation.ReleaseFleets(AttackerFleet,DefenderFleet);
        }
    }

    /// <summary>Retreat along a connected land route, never straight across open water.</summary>
    public sealed partial class CampaignRetreat
    {
        public readonly CorpsData Corps;
        public readonly Realm Realm;
        public readonly int[] Path;
        public readonly City Refuge;
        public readonly int DurationDays;
        public readonly double StartDay;
        public float Progress { get; private set; }
        public bool Complete { get; private set; }
        public bool Sheltered { get; private set; }
        public int Destination => Path[Path.Length-1];

        internal CampaignRetreat(EmpireWorld world, Realm realm, CorpsData corps, int enemy, double day)
        {
            Corps=corps; Realm=realm; StartDay=day;
            Path=FindRoute(world,realm,corps.zone_id,enemy,out var city);
            Refuge=city;
            DurationDays=Math.Clamp(3+Path.Length/3,4,8);
            Corps.withdrawal=this;
            Advance(day);
        }

        internal void Advance(double day)
        {
            if (Complete || Corps.withdrawal!=this) return;
            Progress=Math.Clamp((float)((day-StartDay)/DurationDays),0,1);
            float along=Progress*(Path.Length-1);
            int leg=Math.Min((int)along,Path.Length-1);
            Corps.zone_id=Path[leg];
            Corps.task="retreat";
            Corps.march_progress=along-leg;
            Corps.target_zone_id=leg<Path.Length-1 ? Path[leg+1] : -1;
            if (Progress<1f) return;
            Complete=true;
            Corps.withdrawal=null;
            Sheltered=Refuge!=null && Refuge.Alive && Refuge.Realm==Realm && Refuge.Tile==Destination;
            if (Sheltered) Corps.home_city_id=Refuge.Id;
            // Keep 'retreat' until the ordinary reorganisation threshold is met.
        }

        static int[] FindRoute(EmpireWorld world, Realm realm, int start, int enemy, out City refuge)
        {
            refuge=null;
            var map=world.Map;
            var parent=new Dictionary<int,int> { [start]=-1 };
            var frontier=new Queue<(int tile,int steps)>();
            frontier.Enqueue((start,0));
            int best=start, bestScore=int.MinValue;
            while (frontier.Count>0)
            {
                var (tile,steps)=frontier.Dequeue();
                if (steps>0)
                {
                    var city=world.CityByKey(world.TileCity[tile]);
                    if (city!=null && city.Alive && city.Realm==realm && city.Tile==tile)
                    {
                        refuge=city;
                        best=tile;
                        break;
                    }
                    if (steps<=5)
                    {
                        int dx=Math.Abs(tile%map.Width-enemy%map.Width);
                        int separation=Math.Min(dx,map.Width-dx)+Math.Abs(tile/map.Width-enemy/map.Width);
                        int score=separation*3-steps+(city?.Realm==realm ? 4 : 0);
                        if (score>bestScore) { best=tile; bestScore=score; }
                    }
                }
                if (steps>=26) continue;
                for (int d=0;d<4;d++)
                {
                    int next=map.Neighbor(tile,d);
                    if (next<0 || next==enemy || parent.ContainsKey(next) || !map.Walkable(next)) continue;
                    var town=world.CityByKey(world.TileCity[next]);
                    if (town?.Realm!=null && town.Realm!=realm && realm.IsAtWarWith(town.Realm) && town.Tile==next) continue;
                    parent.Add(next,tile);
                    frontier.Enqueue((next,steps+1));
                }
            }
            var path=new List<int>();
            for (int t=best;t>=0;t=parent[t]) path.Add(t);
            path.Reverse();
            return path.ToArray();
        }
    }

    /// <summary>
    /// Calendar-driven contacts owned by the world. No frame time, camera checks or Unity objects.
    /// The monthly server and fractional EmpireRunner clock can call AdvanceTo with the same date.
    /// </summary>
    public sealed partial class CampaignBattleBook
    {
        readonly List<CampaignEncounter> active = new List<CampaignEncounter>();
        readonly List<CampaignEncounter> recent = new List<CampaignEncounter>();
        readonly List<CampaignRetreat> retreats = new List<CampaignRetreat>();
        public IReadOnlyList<CampaignEncounter> Active => active;
        public IReadOnlyList<CampaignEncounter> Recent => recent;
        public IReadOnlyList<CampaignRetreat> Retreats => retreats;
        public int Revision { get; private set; }
        int lastDay=-1, lastSurvey=-1;
        double clock;
        public double CurrentDay => clock;

        // The diplomatic clock can stop while watching a fight. Only a signed
        // settlement or a completed withdrawal from a war ends hostilities.
        // A second war may still make these two realms enemies.
        internal void ReleasePeacefulContacts()
        {
            for (int i=active.Count-1;i>=0;i--)
            {
                var fight=active[i];
                if (fight.Attacker.IsAtWarWith(fight.Defender)) continue;
                if (fight.Simulation.ObservedInRts)
                {
                    fight.Simulation.CollectFieldLosses();
                    fight.Synchronize();
                }
                fight.Release(true);
                active.RemoveAt(i);
                Revision++;
            }
        }

        public void AdvanceTo(EmpireWorld world, double day)
        {
            if (world?.FieldBattles!=this || !ReferenceEquals(EmpireWorld.Current,world) ||
                (double.IsNaN(day) || double.IsInfinity(day)) || day<clock) return;
            int target=(int)Math.Floor(day+1e-8);
            if (lastDay<0)
            {
                lastDay=Math.Min(target,world.Month*30);
                Survey(world);
            }
            if (target==lastDay && day==clock) return;
            for (;lastDay<target;)
            {
                lastDay++;
                AdvanceRetreats(lastDay);
                for (int i=active.Count-1;i>=0;i--)
                {
                    var action=active[i];
                    var sim=action.Simulation;
                    if (!action.Valid)
                    {
                        action.Release(true);
                        active.RemoveAt(i);
                        Revision++;
                        continue;
                    }
                    if (sim.ObservedInRts) continue;
                    if (!sim.IsFinished)
                    {
                        sim.RefreshConditions(world,action.AttackerCorps,action.DefenderCorps,lastDay);
                        sim.StepBattleDay();
                        action.Synchronize();
                    }
                    if (sim.IsFinished) Resolve(action,world);
                }
                // March advances on the monthly beat. During a contact use a local spatial
                // survey every other day for withdrawals, arrivals and fresh reserves.
                if (lastDay-lastSurvey>=2) Survey(world);
            }
            clock=day;
            AdvanceRetreats(day);
        }

        void AdvanceRetreats(double day)
        {
            for (int i=retreats.Count-1;i>=0;i--)
            {
                var route=retreats[i];
                route.Advance(day);
                if (route.Complete || route.Corps.withdrawal!=route) retreats.RemoveAt(i);
            }
        }

        public void Resolve(CampaignEncounter action, EmpireWorld world)
        {
            var sim=action?.Simulation;
            if (sim==null || !sim.IsFinished || sim.AftermathApplied || !active.Contains(action)) return;
            action.Synchronize();
            if (!sim.ApplyCampaignOutcome(action.AttackerCorps,action.AttackerFleet,action.DefenderCorps,action.DefenderFleet)) return;
            action.Release(false);
            bool won=sim.WinnerSide==0;
            var loser=won ? action.DefenderCorps : action.AttackerCorps;
            var winner=won ? action.AttackerCorps : action.DefenderCorps;
            if (loser!=null && loser.strength>=1f)
            {
                action.Retreat=new CampaignRetreat(world,won ? action.Defender : action.Attacker,loser,
                    winner?.zone_id ?? sim.Tile,lastDay);
                retreats.Add(action.Retreat);
            }
            action.EndDay=lastDay;
            active.Remove(action);
            recent.Add(action);
            if (recent.Count>24) recent.RemoveAt(0);
            Revision++;
        }
    }
}
