using System;
using System.Collections.Generic;
using System.IO;

namespace EmpireCraft.Core
{
    public sealed partial class CampaignRetreat
    {
        internal CampaignRetreat(Realm realm,CorpsData corps,int[] path,City refuge,double start,double day)
        {
            Corps=corps; Realm=realm; Path=path; Refuge=refuge;
            DurationDays=Math.Clamp(3+path.Length/3,4,8);
            StartDay=start;
            corps.withdrawal=this;
            Advance(day);
        }
    }

    public sealed partial class CampaignBattleBook
    {
        // Decode can run on a worker while another world owns the ported
        // registries. Rebind by (realm, type, id) only after PortedSave.Restore.
        List<(Ck3BattleSimulation sim,int attack,int defense,bool observed)> pendingFights;
        List<(int realm,long corps,int[] path,int city,double start)> pendingRoutes;
        internal bool HasCampaign => active.Count!=0 || retreats.Count!=0 ||
            pendingFights?.Count>0 || pendingRoutes?.Count>0;

        internal void WriteCampaign(BinaryWriter w)
        {
            w.Write(lastDay); w.Write(lastSurvey); w.Write(clock);
            w.Write(active.Count+(pendingFights?.Count??0));
            foreach(var fight in active)
                Fight(fight.Simulation,fight.AttackTile,fight.DefenseTile,fight.Simulation.ObservedInRts);
            if(pendingFights!=null)foreach(var f in pendingFights)Fight(f.sim,f.attack,f.defense,f.observed);
            w.Write(retreats.Count+(pendingRoutes?.Count??0));
            foreach(var route in retreats)
                Route(route.Realm.Id,route.Corps.id,route.Path,route.Refuge?.Id??-1,route.StartDay);
            if(pendingRoutes!=null)foreach(var p in pendingRoutes)Route(p.realm,p.corps,p.path,p.city,p.start);

            void Fight(Ck3BattleSimulation sim,int at,int dt,bool watching)
            {
                w.Write(at); w.Write(dt); w.Write(watching); sim.WriteSnapshot(w);
            }
            void Route(int realm,long corps,int[] path,int city,double start)
            {
                w.Write(realm); w.Write(corps); w.Write(city); w.Write(start);
                w.Write(path.Length);
                foreach(int tile in path)w.Write(tile);
            }
        }

        internal void ReadCampaign(BinaryReader r,EmpireWorld world)
        {
            bool Tile(int i)=>(uint)i<(uint)world.Map.Count;
            int Count()
            {
                int n=r.ReadInt32();
                if((uint)n>100000)throw new InvalidDataException("Invalid campaign record count");
                return n;
            }
            lastDay=r.ReadInt32(); lastSurvey=r.ReadInt32(); clock=r.ReadDouble();
            if(lastDay< -1 || lastSurvey< -1 || lastSurvey>lastDay || !(clock>=0 && clock<int.MaxValue) ||
                lastDay>=0 && lastDay!=(int)Math.Floor(clock+1e-8))throw new InvalidDataException("Invalid campaign date");
            int fights=Count();
            pendingFights=new();
            var assigned=new HashSet<(int realm,bool naval,long unit)>();
            bool Register(Ck3BattleSide side)=>side.RealmId<world.Realms.Count &&
                assigned.Add((side.RealmId,side.IsNavalForce,side.IsNavalForce?side.FleetId:side.CorpsId));
            for(int i=0;i<fights;i++)
            {
                int at=r.ReadInt32(),dt=r.ReadInt32();
                bool observed=r.ReadBoolean();
                var sim=new Ck3BattleSimulation(r);
                if(!Tile(at) || !Tile(dt) || !Tile(sim.Tile) || !Register(sim.Attacker) || !Register(sim.Defender))
                    throw new InvalidDataException("Invalid or duplicate campaign deployment");
                pendingFights.Add((sim,at,dt,observed));
            }
            int routes=Count();
            pendingRoutes=new();
            for(int i=0;i<routes;i++)
            {
                int realm=r.ReadInt32();
                long id=r.ReadInt64();
                int refuge=r.ReadInt32();
                double start=r.ReadDouble();
                int size=r.ReadInt32();
                if((uint)realm>=(uint)world.Realms.Count || id<0 || !assigned.Add((realm,false,id)) ||
                    refuge< -1 || refuge>=world.Cities.Count || !(start>=0 && start<=clock) || size<1 || size>27)
                    throw new InvalidDataException("Invalid retreat record");
                var path=new int[size];
                for(int k=0;k<size;k++)
                {
                    int tile=r.ReadInt32();
                    if(!Tile(tile))throw new InvalidDataException("Invalid withdrawal tile");
                    if(k>0)
                    {
                        bool adjacent=false;
                        for(int d=0;d<4;d++)if(world.Map.Neighbor(path[k-1],d)==tile){adjacent=true;break;}
                        if(!adjacent)throw new InvalidDataException("Disconnected withdrawal path");
                    }
                    path[k]=tile;
                }
                pendingRoutes.Add((realm,id,path,refuge,start));
            }
        }

        internal void AttachCampaign(EmpireWorld world)
        {
            if(pendingFights==null)return;
            foreach(var f in pendingFights)
            {
                var sim=f.sim;
                var a=world.RealmByKey(sim.Attacker.RealmId);
                var b=world.RealmByKey(sim.Defender.RealmId);
                if(a==null || b==null || !a.IsAtWarWith(b))continue;
                if(!Bind(a,sim.Attacker,out var ac,out var af) || !Bind(b,sim.Defender,out var bc,out var bf))continue;
                // A fleet may have lost its last warship during pursuit. Its
                // final report still belongs to the battle, not to a rematch.
                if(af!=null)af.localBattle=sim;
                if(bf!=null)bf.localBattle=sim;
                var fight=new CampaignEncounter(sim,a,ac,af,f.attack,b,bc,bf,f.defense);
                active.Add(fight);
                if(f.observed)fight.Synchronize();
            }
            foreach(var route in pendingRoutes)
            {
                var realm=world.RealmByKey(route.realm);
                if(realm==null)continue;
                var corps=CorpsSystem.Of(realm).Find(c=>c.id==route.corps);
                if(corps==null || corps.InContact || corps.embarked)continue;
                var march=new CampaignRetreat(realm,corps,route.path,world.CityByKey(route.city),route.start,clock);
                if(!march.Complete)retreats.Add(march);
            }
            pendingFights=null;pendingRoutes=null;
            Revision++;

            static bool Bind(Realm realm,Ck3BattleSide side,out CorpsData corps,out FleetData fleet)
            {
                corps=null;fleet=null;
                if(side.IsNavalForce)
                {
                    fleet=NavySystem.Of(realm).Find(f=>f.id==side.FleetId);
                    return fleet!=null && fleet.localBattle==null;
                }
                corps=CorpsSystem.Of(realm).Find(c=>c.id==side.CorpsId);
                return corps!=null && !corps.InContact && !corps.embarked;
            }
        }
    }
}
