using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // The only mutators of polity state. Each call either completes and leaves
    // EmpireInvariants satisfied (given a ruler is assigned before the tick ends)
    // or throws without changing anything.
    public static partial class WorldOps
    {
        static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        static Realm Live(EmpireWorld w,Realm r){Require(r!=null&&r.Alive&&r.Id<w.Realms.Count&&w.Realms[r.Id]==r,"No such living realm");return r;}
        static City Live(EmpireWorld w,City c){Require(c!=null&&c.Alive&&c.Id<w.Cities.Count&&w.Cities[c.Id]==c,"No such living city");return c;}
        static Person Live(EmpireWorld w,Person p){Require(p!=null&&p.Alive&&p.Id<w.People.Count&&w.People[p.Id]==p,"No such living person");return p;}

        public static Clan NewClan(EmpireWorld w,string surname,Person founder=null)
        {
            Require(!string.IsNullOrEmpty(surname),"Clan needs a surname");
            var c=new Clan{Id=w.Clans.Count,Surname=surname,Founder=founder,FoundedMonth=w.Month};w.Clans.Add(c);return c;
        }

        public static Person Birth(EmpireWorld w,string given,Sex sex,Clan clan,City city,Person father=null,Person mother=null,int ageYears=0)
        {
            Require(clan!=null&&clan.Id<w.Clans.Count&&w.Clans[clan.Id]==clan,"Unknown clan");
            Require(city==null||city.Alive,"Birth city must be alive");
            if(father!=null)Require(father.Sex==Sex.Male,"Father must be male");
            if(mother!=null)Require(mother.Sex==Sex.Female,"Mother must be female");
            var p=new Person{Id=w.People.Count,Given=given,Sex=sex,Clan=clan,City=city,Father=father,Mother=mother,BirthMonth=w.Month-ageYears*12};
            w.People.Add(p);w.Living.Add(p);w.Residents.Add(p);
            Talents(w,p);
            if(father!=null)father.Children.Add(p);
            if(mother!=null)mother.Children.Add(p);
            w.Lives.OnBirth(p);
            return p;
        }

        // A person's four talents (stewardship, warfare, intelligence, diplomacy) are drawn at birth: each 1 + three draws of
        // 0..6 (1 to 19, most near 10). Each draw is fixed by the world's seed and the person's id, so it does not take from
        // the world's random stream. This game's own rule: the base game gave talents from the kind of creature and traits.
        static void Talents(EmpireWorld w,Person p)
        {
            int Roll(uint which){int total=1;for(uint k=0;k<3;k++)total+=(int)(Orbis.Flat.FMath.Hash((uint)w.Seed^(uint)(w.Seed>>32)^(uint)p.Id*0x9E3779B9u^which*0x85EBCA6Bu^k*0xC2B2AE35u)%7u);return total;}
            p.Stewardship=Roll(1);p.Warfare=Roll(2);p.Intelligence=Roll(3);p.Diplomacy=Roll(4);
        }

        public static void Marry(EmpireWorld w,Person a,Person b)
        {
            Live(w,a);Live(w,b);
            Require(a.Sex!=b.Sex&&a.Spouse==null&&b.Spouse==null,"Marriage needs two unmarried people of opposite sex");
            a.Spouse=b;b.Spouse=a;
            w.Lives.OnMarriage(a,b);
        }

        // Death clears the spouse link's survivor side and vacates any throne.
        public static void Death(EmpireWorld w,Person p)
        {
            Live(w,p);
            w.Lives.OnDeath(p);
            p.DeathMonth=w.Month;w.Living.Remove(p);w.Residents.Remove(p);
            if(p.Spouse!=null){p.Spouse.Spouse=null;p.Spouse=null;}
            foreach(var r in w.Realms)if(r.Alive&&r.Ruler==p){r.Ruler=null;r.PreviousRuler=p;w.Annals.Add(w,AnnalKind.RulerDied,r.Id,p.Id,w.AgeOf(p));}
            p.Throne=null;
        }

        public static void SetRuler(EmpireWorld w,Realm r,Person p)
        {
            Live(w,r);Live(w,p);
            foreach(var other in w.Realms)Require(!(other.Alive&&other!=r&&other.Ruler==p),"Person already rules another realm");
            w.Lives.ReplaceCaptain(p);
            bool newHouse=r.RulingClan!=null&&r.RulingClan!=p.Clan;
            if(r.Ruler!=null)r.Ruler.Throne=null;
            r.Ruler=p;p.Throne=r;r.RulingClan=p.Clan;
            if(newHouse)w.Annals.Add(w,AnnalKind.NewDynasty,r.Id,p.Id,p.Clan.IdOf());
            else w.Annals.Add(w,AnnalKind.Accession,r.Id,p.Id);
        }

        public static City FoundCity(EmpireWorld w,int tile,Realm r,string name,int initialPopulation=200,int promotedFrom=-1)
        {
            Require(CanFoundAt(w,tile),"City site must be in a free settleable province");
            Require(initialPopulation>=0,"Negative founding population");
            Live(w,r);
            var c=new City{Id=w.Cities.Count,World=w,Name=name,Tile=tile,Realm=r,FoundedMonth=w.Month,Population=initialPopulation};
            w.Cities.Add(c);r.Cities.Add(c);AcquireLand(w,c,tile);
            if(r.Capital==null)r.Capital=c;
            w.Annals.Add(w,AnnalKind.CityFounded,c.Id,r.Id,promotedFrom);
            return c;
        }

        // A new realm is founded at a city (taking it from its current realm, if any).
        public static Realm FoundRealm(EmpireWorld w,string name,uint color,City city,Person ruler)
        {
            Live(w,city);Live(w,ruler);
            foreach(var other in w.Realms)Require(!(other.Alive&&other.Ruler==ruler),"Ruler already rules a realm");
            var r=new Realm{Id=w.Realms.Count,World=w,Name=name,Color=color,FoundedMonth=w.Month};
            w.Realms.Add(r);w.LiveRealms.Add(r);
            Realm previous=city.Realm;
            if(previous!=null){ChronicleTracker.OnBeforeCityLoss(w,previous,city,r);TransferWarehouse(w,city,previous,r);Detach(city);}
            city.Realm=r;r.Cities.Add(city);r.Capital=city;w.TerritoryRevision++;
            w.Map.MarkProvinceOwnershipEdited();
            r.Ruler=ruler;ruler.Throne=r;r.RulingClan=ruler.Clan;
            w.Annals.Add(w,previous!=null?AnnalKind.Secession:AnnalKind.RealmFounded,r.Id,previous!=null?city.Id:ruler.Id,previous!=null?previous.Id:city.Id);
            if(previous!=null)AfterLoss(w,previous);
            return r;
        }

        // Founding a realm on a city site that has no city yet.
        public static Realm FoundRealmAt(EmpireWorld w,string name,uint color,int tile,string cityName,Person ruler)
        {
            Require(CanFoundAt(w,tile),"Realm seat must be in a free settleable province");
            Live(w,ruler);
            var r=new Realm{Id=w.Realms.Count,World=w,Name=name,Color=color,FoundedMonth=w.Month,Ruler=ruler,RulingClan=ruler.Clan};
            w.Realms.Add(r);w.LiveRealms.Add(r);ruler.Throne=r;
            var c=new City{Id=w.Cities.Count,World=w,Name=cityName,Tile=tile,Realm=r,FoundedMonth=w.Month,Population=200};
            w.Cities.Add(c);r.Cities.Add(c);r.Capital=c;AcquireLand(w,c,tile);
            if(ruler.City==null)ruler.City=c;
            w.Annals.Add(w,AnnalKind.RealmFounded,r.Id,ruler.Id,c.Id);
            return r;
        }

        public static void TransferCity(EmpireWorld w,City c,Realm to)
        {
            Live(w,c);Live(w,to);
            Require(c.Realm!=to,"City already belongs to that realm");
            Realm from=c.Realm;ChronicleTracker.OnBeforeCityLoss(w,from,c,to);TransferWarehouse(w,c,from,to);Detach(c);
            c.Realm=to;to.Cities.Add(c);if(to.Capital==null)to.Capital=c;w.TerritoryRevision++;
            w.Map.MarkProvinceOwnershipEdited();
            DistrictTitles.SovereignChanged(c);
            w.Annals.Add(w,AnnalKind.CityTransferred,c.Id,from.IdOf(),to.Id);
            AfterLoss(w,from);
        }

        // City and world totals already include this warehouse. Move only the
        // realm's share; harvest history stays with the realm that produced it.
        static void TransferWarehouse(EmpireWorld w, City city, Realm from, Realm to)
        {
            if (from == null || !FlatHarvestResources.TryGetExisting(w.Map,out var stores) ||
                !stores.Realms.TryGetValue(from.Id,out var old)) return;
            var next=stores.RealmStock(to.Id);
            void Transfer(int held, ref int source, ref int destination)
            {
                int count=Math.Min(held,Math.Min(source,int.MaxValue-destination));
                source-=count; destination+=count;
            }
            void Move(int id)
            {
                if(!stores.Cities.TryGetValue(id,out var local))return;
                Transfer(local.Grain,ref old.Grain,ref next.Grain);
                Transfer(local.Wood,ref old.Wood,ref next.Wood);
                Transfer(local.Pelts,ref old.Pelts,ref next.Pelts);
                Transfer(local.Fruit,ref old.Fruit,ref next.Fruit);
                Transfer(local.Meat,ref old.Meat,ref next.Meat);
                Transfer(local.Fish,ref old.Fish,ref next.Fish);
                Transfer(local.Stone,ref old.Stone,ref next.Stone);
                Transfer(local.Gold,ref old.Gold,ref next.Gold);
                Transfer(local.Iron,ref old.Iron,ref next.Iron);
            }
            Move(city.Id);
            if(ReferenceEquals(w,EmpireWorld.Current))
                foreach(var rural in RuralSettlementSystem.InCity(city))
                    if(!rural.cleared && !rural.fort && RuralSettlementSystem.CityOf(rural)==city)
                        Move(OverlandEconomyDirector.StockIdForSite(-rural.id,true));
        }

        public static void MoveCapital(EmpireWorld w,Realm r,City c)
        {
            Live(w,r);Live(w,c);
            Require(c.Realm==r,"Capital must be one of the realm's cities");
            if(r.Capital==c)return;
            r.Capital.PreserveFoundations();
            c.PreserveFoundations();
            r.Capital=c;w.Annals.Add(w,AnnalKind.CapitalMoved,r.Id,c.Id);
        }

        public static void ClaimTile(EmpireWorld w,City c,int tile)
        {
            Live(w,c);
            Require((uint)tile<(uint)w.Map.Count&&w.Claimable(tile)&&w.TileCity[tile]<0,"Tile must be free land");
            Require(ClaimEntryObstacle(w,c,tile)==null,"A city grows only across a shared passable frontier");
            Require(ProvinceObstacle(w,tile,c)==null,"A city cannot annex a protected or disputed province");
            AcquireLand(w,c,tile);
        }

        // A city gives up a tile of its territory, never its seat.
        public static void ReleaseTile(EmpireWorld w,City c,int tile)
        {
            Live(w,c);
            Require(tile>=0&&tile<w.TileCity.Length&&w.TileCity[tile]==c.Id,"Tile is not this city's");
            Require(CanReleaseLand(w,c,tile),"A city keeps its seat province and existing disputed borders");
            var provinces=w.Map.NaturalProvinces;
            if(provinces==null){w.TileCity[tile]=-1;c.Tiles.Remove(tile);}
            else
            {
                int province=provinces.ProvinceAt(tile);
                foreach(int member in provinces.TilesOf(province))
                {
                    if (w.TileCity[member] != c.Id) continue;
                    ClearOccupation(w,c,member);
                    w.TileCity[member]=-1;
                }
                c.Tiles.RemoveAll(member=>provinces.ProvinceAt(member)==province);
                w.Map.MarkProvinceOwnershipEdited();
            }
            w.TerritoryRevision++;
        }

        // The ruler steps down or is removed; the throne stays empty until SetRuler.
        public static void Dethrone(EmpireWorld w,Realm r)
        {
            Live(w,r);
            if(r.Ruler==null)return;
            r.PreviousRuler=r.Ruler;r.Ruler.Throne=null;r.Ruler=null;
        }

        public static void EndRealm(EmpireWorld w,Realm r)
        {
            Live(w,r);
            Require(r.Cities.Count==0,"A realm ends only after losing its last city");
            foreach(var war in r.Wars.ToArray())LeaveWar(w,war,r);
            if(r.Alliance!=null&&r.Alliance.Alive)LeaveAlliance(w,r.Alliance,r);
            ChronicleTracker.OnBeforeRealmEnd(w,r);
            if(r.Ruler!=null)r.Ruler.Throne=null;
            r.EndedMonth=w.Month;r.Ruler=null;r.Capital=null;w.LiveRealms.Remove(r);
            w.Annals.Add(w,AnnalKind.RealmEnded,r.Id);
        }

        // War. The sides live on the war and on each realm's own list; nothing else may change them.
        static War LiveWar(EmpireWorld w,War war){Require(war!=null&&war.Alive&&war.Id<w.Wars.Count&&w.Wars[war.Id]==war,"No such running war");return war;}

        // Declares war, or returns the war the two already fight against each other.
        public static War StartWar(EmpireWorld w,Realm attacker,Realm defender,WarKind kind=null,string name=null)
        {
            Live(w,attacker);Live(w,defender);
            Require(attacker!=defender,"A realm cannot fight itself");
            Require(!(attacker.HasAlliance()&&attacker.Alliance==defender.Alliance),"Allies cannot go to war with each other");
            foreach(var running in attacker.Wars){var enemies=running.EnemiesOf(attacker);if(enemies!=null&&enemies.Contains(defender))return running;}
            var war=new War{Id=w.Wars.Count,Kind=kind??WarKinds.Normal,MainAttacker=attacker,MainDefender=defender,StartedMonth=w.Month,
                Name=name??attacker.Name+"与"+defender.Name+"之战"};
            war.Attackers.Add(attacker);war.Defenders.Add(defender);
            w.Wars.Add(war);w.LiveWars.Add(war);attacker.Wars.Add(war);defender.Wars.Add(war);
            attacker.LastWarAt=w.Month;defender.LastWarAt=w.Month;
            w.Annals.Add(w,AnnalKind.WarStarted,war.Id,attacker.Id,defender.Id);
            return war;
        }

        public static void JoinWar(EmpireWorld w,War war,Realm r,bool asAttacker)
        {
            LiveWar(w,war);Live(w,r);
            Require(!war.HasRealm(r),"Realm already fights in this war");
            (asAttacker?war.Attackers:war.Defenders).Add(r);r.Wars.Add(war);
            r.LastWarAt=w.Month;
        }

        // A realm that leaves hands its side's lead on; a side left empty has lost.
        public static void LeaveWar(EmpireWorld w,War war,Realm r)
        {
            LiveWar(w,war);
            bool attacker=war.IsAttacker(r);
            Require(attacker||war.IsDefender(r),"Realm does not fight in this war");
            var side=attacker?war.Attackers:war.Defenders;
            side.Remove(r);(attacker?war.PastAttackers:war.PastDefenders).Add(r);r.Wars.Remove(war);
            w.FieldBattles.ReleasePeacefulContacts();
            if(side.Count==0){EndWar(w,war,attacker?WarOutcome.Defenders:WarOutcome.Attackers);return;}
            if(attacker&&war.MainAttacker==r)war.MainAttacker=side[0];
            if(!attacker&&war.MainDefender==r)war.MainDefender=side[0];
        }

        // Ending a war goes through EndWarHandler first (the mod's war end, WarPatch.end_war, as Harmony put it in front of
        // the base game's): it settles the peace (cities ceded, annexation, reparations), clears the occupation the two sides
        // left in each other's cities, writes the chronicle and the endings of rebellions and claims, and ends the war through
        // War.EndForSides (FinishWar). It may keep the war on (no peace before the shortest war). It answers true when the
        // war is not its to end (then it ends here). A war already being ended by it ends here when asked again, and with the
        // ported systems switched off (the skeleton alone) a war simply ends.
        public static Func<War,WarOutcome,bool> EndWarHandler;
        static readonly HashSet<War> Ending=new HashSet<War>();
        public static void EndWar(EmpireWorld w,War war,WarOutcome outcome)
        {
            LiveWar(w,war);
            if(EndWarHandler!=null&&PortedSystems.Enabled&&Ending.Add(war))
            {
                bool ours;
                try{ours=EndWarHandler(war,outcome);}finally{Ending.Remove(war);}
                if(!ours||!war.Alive)return;
            }
            FinishWar(w,war,outcome);
        }

        // This game's bookkeeping of a war's end: the outcome, the sides' lists of wars, the annals.
        public static void FinishWar(EmpireWorld w,War war,WarOutcome outcome)
        {
            LiveWar(w,war);
            war.EndedMonth=w.Month;war.Outcome=outcome;
            foreach(var r in war.Attackers)r.Wars.Remove(war);
            foreach(var r in war.Defenders)r.Wars.Remove(war);
            w.LiveWars.Remove(war);
            w.FieldBattles.ReleasePeacefulContacts();
            w.Diplomacy.WarEnded(war);
            w.Annals.Add(w,AnnalKind.WarEnded,war.Id,(int)outcome);
        }

        // Alliances. Membership lives on the alliance and on each realm; nothing else may change it.
        static Alliance LiveAlliance(EmpireWorld w,Alliance a){Require(a!=null&&a.Alive&&a.Id<w.Alliances.Count&&w.Alliances[a.Id]==a,"No such standing alliance");return a;}

        // Two realms with no alliance and no war between them found one.
        public static Alliance FormAlliance(EmpireWorld w,Realm a,Realm b,string name=null)
        {
            Live(w,a);Live(w,b);
            Require(a!=b,"A realm cannot ally with itself");
            Require(!a.HasAlliance()&&!b.HasAlliance(),"Both realms must be free of alliances");
            Require(!a.IsAtWarWith(b),"Realms at war with each other cannot ally");
            var alliance=new Alliance{Id=w.Alliances.Count,Name=name??a.Name+"与"+b.Name+"之盟",Founder=a,FoundedMonth=w.Month,LastJoinedMonth=w.Month};
            alliance.Members.Add(a);alliance.Members.Add(b);a.Alliance=alliance;b.Alliance=alliance;
            w.Alliances.Add(alliance);w.LiveAlliances.Add(alliance);
            w.Annals.Add(w,AnnalKind.AllianceFormed,alliance.Id,a.Id,b.Id);
            return alliance;
        }

        public static void JoinAlliance(EmpireWorld w,Alliance alliance,Realm r)
        {
            LiveAlliance(w,alliance);Live(w,r);
            Require(!r.HasAlliance(),"Realm already stands in an alliance");
            foreach(var member in alliance.Members)Require(!member.IsAtWarWith(r),"A realm at war with a member cannot join");
            alliance.Members.Add(r);r.Alliance=alliance;alliance.LastJoinedMonth=w.Month;
        }

        // An alliance of one is none: it ends when its second-last member leaves.
        public static void LeaveAlliance(EmpireWorld w,Alliance alliance,Realm r)
        {
            LiveAlliance(w,alliance);
            Require(alliance.Has(r),"Realm does not stand in this alliance");
            alliance.Members.Remove(r);alliance.PastMembers.Add(r);r.Alliance=null;
            if(alliance.Members.Count<2)DissolveAlliance(w,alliance);
        }

        public static void DissolveAlliance(EmpireWorld w,Alliance alliance)
        {
            LiveAlliance(w,alliance);
            foreach(var member in alliance.Members){member.Alliance=null;alliance.PastMembers.Add(member);}
            alliance.Members.Clear();alliance.EndedMonth=w.Month;w.LiveAlliances.Remove(alliance);
            w.Annals.Add(w,AnnalKind.AllianceEnded,alliance.Id);
        }

        static void Detach(City c)
        {
            c.PreserveFoundations();
            Realm r=c.Realm;if(r==null)return;
            r.Cities.Remove(c);
            if(r.Capital==c)r.Capital=null;
        }

        // A realm that lost a city re-seats its capital on its most populous city,
        // or ends when nothing is left.
        static void AfterLoss(EmpireWorld w,Realm r)
        {
            if(r==null||!r.Alive)return;
            if(r.Cities.Count==0){EndRealm(w,r);return;}
            if(r.Capital!=null)return;
            City best=r.Cities[0];
            foreach(var c in r.Cities)if(c.Population>best.Population||(c.Population==best.Population&&c.Id<best.Id))best=c;
            best.PreserveFoundations();
            r.Capital=best;w.Annals.Add(w,AnnalKind.CapitalMoved,r.Id,best.Id);
        }
    }

    // The same operations as members of the entities, acting on the current world:
    // the form the ported systems call them in.
    public static class WorldActions
    {
        static EmpireWorld World=>EmpireWorld.Current??throw new InvalidOperationException("No current world");
        public static void SetRuler(this Realm realm,Person person,bool fromLoad=false)=>WorldOps.SetRuler(World,realm,person);
        public static void RemoveRuler(this Realm realm)=>WorldOps.Dethrone(World,realm);
        // The base game's Kingdom.clearKingData, called before a successor is seated (mod EmpireCraftKingdomBehCheckKing).
        public static void clearKingData(this Realm realm){if(realm?.Ruler!=null)realm.RemoveRuler();}
        // The base game's Kingdom.generateColor: a fresh colour of its own (the mod gives one to realms leaving a union), made
        // from the realm's number and the month as City.MakeOwnRealm does for a new realm.
        public static void generateColor(this Realm realm){if(realm==null)return;unchecked{uint h=(uint)realm.Id*2654435761u^(uint)World.Month*40503u;realm.Color=(((h&0x7F)+0x60)<<16)|((((h>>8)&0x7F)+0x60)<<8)|(((h>>16)&0x7F)+0x60);}}
        public static void SetCapital(this Realm realm,City city)=>WorldOps.MoveCapital(World,realm,city);
        public static void JoinAttackers(this War war,Realm realm){if(war.Alive&&!realm.IsGone()&&!war.HasRealm(realm))WorldOps.JoinWar(World,war,realm,true);}
        public static void JoinDefenders(this War war,Realm realm){if(war.Alive&&!realm.IsGone()&&!war.HasRealm(realm))WorldOps.JoinWar(World,war,realm,false);}
        // Joining answers whether the realm is in afterwards; a realm that cannot join (gone, allied elsewhere, at war with a member) is not.
        public static bool Join(this Alliance alliance,Realm realm,bool recalculate=true,bool forced=false)
        {
            if(alliance==null||!alliance.Alive||realm.IsGone())return false;
            if(alliance.Has(realm))return true;
            if(realm.HasAlliance())return false;
            foreach(var member in alliance.Members)if(member.IsAtWarWith(realm))return false;
            WorldOps.JoinAlliance(World,alliance,realm);return true;
        }
        public static void Leave(this Alliance alliance,Realm realm,bool recalculate=true){if(alliance!=null&&alliance.Alive&&alliance.Has(realm))WorldOps.LeaveAlliance(World,alliance,realm);}
        public static void Leave(this War war,Realm realm){if(war.Alive&&war.HasRealm(realm))WorldOps.LeaveWar(World,war,realm);}
        // Territory by cell. A cell that is not free land next to the city is left alone.
        public static void AddZone(this City city,Cell cell)
        {
            if(city==null||cell==null||!city.Alive||!ReferenceEquals(cell.World,World)||city.World!=World||
                World.TileCity[cell.Index]>=0||!World.Claimable(cell.Index)||WorldOps.ClaimEntryObstacle(World,city,cell.Index)!=null||
                WorldOps.ProvinceObstacle(World,cell.Index,city)!=null)return;
            WorldOps.ClaimTile(World,city,cell.Index);
        }
        public static void RemoveZone(this City city,Cell cell){if(city!=null&&cell?.World==World&&city.World==World&&city.Alive&&World.TileCity[cell.Index]==city.Id&&WorldOps.CanReleaseLand(World,city,cell.Index))WorldOps.ReleaseTile(World,city,cell.Index);}
        // A person dies by a system's hand. The cause is for whoever writes the biography.
        public static void Die(this Person person,bool destroy=false,DeathCause cause=DeathCause.Other,bool countDeath=true,bool announce=true){if(person!=null&&person.Alive)WorldOps.Death(World,person);}
        // A person goes over to another realm: home becomes its capital. A reigning ruler stays where the throne is.
        public static void SetRealm(this Person person,Realm realm){if(person!=null&&person.Alive&&person.Throne==null&&!realm.IsGone()&&realm.Capital!=null&&person.Realm!=realm)person.City=realm.Capital;}
        // A city stands up as a realm of its own under a leader who rules nothing yet; it is named after the city.
        // Whether it rose in rebellion or the realm fell apart around it makes no difference to how it stands up here.
        public static Realm MakeOwnRealm(this City city,Person leader,bool rebellion=false,bool fellApart=false)
        {
            if(city==null||!city.Alive||leader==null||!leader.Alive||leader.Throne!=null)return null;
            unchecked
            {
                uint h=(uint)city.Id*2654435761u^(uint)World.Realms.Count*40503u;
                uint color=(((h&0x7F)+0x60)<<16)|((((h>>8)&0x7F)+0x60)<<8)|(((h>>16)&0x7F)+0x60);
                var realm=WorldOps.FoundRealm(World,city.Name,color,city,leader);
                leader.City=city;
                return realm;
            }
        }
        // A founder builds a city on a free cell: in the founder's realm, or as a realm of its own for a founder who has none.
        // Named after the place (the ported naming systems rename it as they see fit).
        // Whoever sees to a new city is told twice: as it is set up (NewCityHandler: its culture, the founder's) and once
        // it stands (CityBuiltHandler: whether it stays in the founder's realm or goes its own way).
        public static Action<City,Person> NewCityHandler,CityBuiltHandler;
        public static City BuildNewCity(Person founder,Cell zone)
        {
            var w=World;if(w==null||founder==null||!founder.Alive||zone==null||zone.World!=w||!WorldOps.CanFoundAt(w,zone.Index))return null;
            var realm=founder.Realm;City built;
            if(realm!=null&&realm.Alive){built=WorldOps.FoundCity(w,zone.Index,realm,Names.Place(w,zone.Index+w.Month,Names.PeopleOf(founder)));if(founder.Throne==null)founder.City=built;}
            else
            {
                if(founder.Throne!=null)return null;
                unchecked
                {
                    uint h=(uint)zone.Index*2654435761u^(uint)w.Realms.Count*40503u;
                    uint color=(((h&0x7F)+0x60)<<16)|((((h>>8)&0x7F)+0x60)<<8)|(((h>>16)&0x7F)+0x60);
                    string name=Names.Place(w,zone.Index+w.Month,Names.PeopleOf(founder));
                    built=WorldOps.FoundRealmAt(w,name,color,zone.Index,name,founder).Capital;
                }
            }
            if(built!=null){NewCityHandler?.Invoke(built,founder);CityBuiltHandler?.Invoke(built,founder);}
            return built;
        }
        public static void JoinCity(this Person person,City city){if(person!=null&&person.Alive&&(city==null||city.Alive))person.City=city;}
        // A city changes hands. Whoever handles the change (the ported city rules: exiles, an empire's list of cities, the
        // culture of an occupier) is told first and does the move itself with SetKingdom, or turns it down; a city it is
        // already handling moves as it is.
        public static Func<City,Realm,bool,bool,bool> JoinHandler;
        static readonly HashSet<City> Joining=new HashSet<City>();
        public static void JoinRealm(this City city,Realm realm,bool pCaptured=false,bool rebellion=false)
        {
            if(city==null||realm==null||city.Realm==realm)return;
            if(JoinHandler!=null&&Joining.Add(city))
            {
                try{if(!JoinHandler(city,realm,pCaptured,rebellion))return;}
                finally{Joining.Remove(city);}
            }
            city.SetKingdom(realm);
            TownWallDefense.OnCityTransferred(city);
        }
        // The move itself: the city leaves its realm for the other one. The ported city rules set the city up for its new
        // realm before (its kind of city and offices under the new regime) and after (its name, its title's control).
        public static Action<City,Realm> BeforeSetKingdom;
        public static Action<City> AfterSetKingdom;
        public static void SetKingdom(this City city,Realm realm)
        {
            if(city==null||realm==null||!city.Alive||!realm.Alive||city.Realm==realm)return;
            BeforeSetKingdom?.Invoke(city,realm);
            WorldOps.TransferCity(World,city,realm);city.timestamp_kingdom=World.Month;
            AfterSetKingdom?.Invoke(city);
        }
        // A city taken in war. The handler (the ported capture rules: tribes submit instead, city states, feudal conquest,
        // raids that sack and leave, wartime custody ...) decides what happens; without one the taker simply gets the city.
        // It may hand the city to another realm than the one whose troops took it (a vassal fights for its overlord).
        public delegate bool CaptureRule(City city,ref Realm taker);
        public static CaptureRule CaptureHandler;
        public static void FinishCapture(this City city,Realm taker)
        {
            if(city==null||taker==null||!city.Alive||!taker.Alive||city.Realm==taker)return;
            if(CaptureHandler!=null&&!CaptureHandler(city,ref taker))return;
            city.JoinRealm(taker,true);
        }
        // What the base game did around a change of hands that is a matter of display or of its own bookkeeping here:
        // capture points (occupation is kept by the ported rules), the event shown to the townsfolk, a realm's mood.
        public static void ClearCapture(this City city){}
        // The base game re-sorted its realms' city lists a frame after they changed; here WorldOps keeps them current.
        public static void beginChecksCities(this List<Realm> realms){}
        public static void RemoveFromCurrentKingdom(this City city){}
        public static void SwitchedKingdom(this City city){}
        public static void NewForceKingdomEvent(this City city,IEnumerable<Person> people,IEnumerable<Person> boats,Realm realm,string happinessEvent){}
        public static void CapturedFrom(this Realm realm,Realm from){}
        // The ruler leaves a city about to be lost for another of the realm's cities, if it has one.
        public static void KingFledCity(this Realm realm)
        {
            var ruler=realm?.Ruler;if(ruler==null||!ruler.Alive)return;
            foreach(var other in realm.Cities)if(other!=ruler.City&&other.Alive){ruler.City=other;return;}
        }
    }
}
