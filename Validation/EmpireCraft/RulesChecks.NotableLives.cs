using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void MasterCensus()
    {
        checks=0;
        GameData.Folder=DataFolder();RuleData.Load();WorldLaws.Reset();
        bool enabled=PortedSystems.Enabled;
        try
        {
            PortedSystems.Enabled=true;
            var w=new EmpireWorld(RoadMap("late scholar"),708);
            w.Activate();
            var city=RoadRealm(w,11,12,"南").Capital;
            w.Month=12;
            w.Lives.Month();
            var master=WorldOps.Birth(w,"明",Sex.Male,WorldOps.NewClan(w,"林"),city,ageYears:41);
            var peer=WorldOps.Birth(w,"莘",Sex.Female,master.Clan,city,ageYears:38);
            var schools=w.AW3.Schools;
            var member=new AW3ScholarMembership { PersonId=master.Id, SchoolId="school", Active=true,
                JoinedMonth=w.Month, ResidenceCityId=city.Id, CanonicalMasterId="master",
                Source=AW3MembershipSource.CanonicalDescent, Standing=AW3SchoolStanding.CanonicalMaster };
            schools.Memberships.Add(master.Id,member);
            schools.Schools.Add("school",new AW3SchoolRecord { SchoolId="school", CurrentMasterPersonId=master.Id });
            Check(w.Lives.For(master)==null && !w.Lives.Protected(master),"late arrival is not yet in the census");
            schools.SpawnedCanonicalMasters["master"]=peer.Id;
            Check(!w.Lives.Protected(master) && !w.Lives.Protected(peer),"do not protect mismatched keys");
            schools.SpawnedCanonicalMasters["master"]=master.Id;
            member.Active=false;
            Check(!w.Lives.Protected(master),"inactive membership");
            member.Active=true;
            member.PersonId=peer.Id;
            Check(!w.Lives.Protected(master),"membership owner mismatch");
            member.PersonId=master.Id;
            Check(!VirtualGenealogySystem.TryVirtualize(master,city),"a new master must survive the first population pass");
            var bytes=EmpireSave.Encode(w);
            var copy=EmpireSave.Decode(bytes,w.Map.Clone());
            Check(EmpireSave.Encode(copy).SequenceEqual(bytes),"inactive master save");
            copy.Activate();
            var person=copy.People[master.Id];
            Check(!copy.Lives.Protected(master) && copy.Lives.For(person)==null &&
                !VirtualGenealogySystem.TryVirtualize(person,person.City),"restore only this world's pending master");
            copy.Month++;
            copy.Lives.Month();
            var life=copy.Lives.For(person);
            Check(life!=null && life.Has(LifeRole.Historical) && life.Has(LifeRole.Scholar) &&
                life.Events.Count(e=>e.Kind==LifeMoment.Recorded)==1,"next census records the same master once");
            WorldOps.Death(copy,person);
            Check(!copy.Lives.Protected(person),"ordinary death still applies");
            Console.WriteLine($"PASS late master ({checks} checks)");
        }
        finally { PortedSystems.Enabled=enabled; EmpireWorld.Current=null; }
    }

    // Use the same terrain and settlement census as the 512 Unity campaign.
    // A headland can exhaust the bounded search from only one side. Neither
    // faction is at war on the opening frame, so every foot route is two-way.
    public static void DistrictJourneys()
    {
        checks=0;
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        PortedSystems.Reset(); PortedSystems.Enabled=true;
        var map=FlatGenerator.Generate(512,256,"ORBIS-2D-2026",TerrainPreset.Continents,default);
        var w=EmpireRunner.Open(map,FMath.Seed(map.Seed));
        int pairs=0,links=0,edges=0;
        foreach(var a in w.Cities)
        foreach(var b in w.Cities.Where(o=>o.Id<a.Id))
        {
            pairs++;
            var outward=w.Lives.Route(a,b);
            var homeward=w.Lives.Route(b,a);
            Check(outward.SequenceEqual(homeward.Reverse()),
                $"mismatched journey {a.Id}/{b.Id} ({outward.Length}/{homeward.Length})");
            if(outward.Length==0)continue;
            links++;
            Check(outward[0]==a.Tile && outward[^1]==b.Tile,"a trip must connect both real seats");
            for(int i=1;i<outward.Length;i++)
            {
                edges++;
                Check(SettlementGround.RoadEdge(map,outward[i-1],outward[i]) &&
                    SettlementGround.RoadEdge(map,outward[i],outward[i-1]),"a return route crosses an impassable bank");
            }
        }
        Check(links>0 && links<pairs,"keep both reachable and cut-off districts in the sample");
        var origin=w.Cities[8]; var target=w.Cities[1];
        var guest=WorldOps.Birth(w,"远行",Sex.Male,WorldOps.NewClan(w,"程"),origin,null,null,25);
        Check(w.Lives.BeginAdventure(guest) && w.Lives.Travel(guest,target),"adventurer leaves the eighth district");
        w.Month=w.Lives.For(guest).Arrival; w.Lives.Refresh();
        Check(w.Lives.IsPresent(guest,target) && w.Lives.Travel(guest,origin),"a safe return cannot fail at the other end");
        w.Month=w.Lives.For(guest).Arrival; w.Lives.Refresh();
        Check(w.Lives.IsPresent(guest,origin) && !w.Lives.InTransit(guest),"the traveller is home exactly once");
        Console.WriteLine($"PASS district return routes {pairs} pairs, {links} connected, {edges} two-way edges, {checks} checks");
        EmpireWorld.Current=null;
    }

    public static void ResidentIndex()
    {
        var map=RoadMap("resident register");
        var w=new EmpireWorld(map,19);
        w.Activate();
        var a=RoadRealm(w,8,10,"东").Capital;
        var b=RoadRealm(w,21,10,"西").Capital;
        var family=WorldOps.NewClan(w,"许");
        for(int k=0;k<5000;k++)
            WorldOps.Birth(w,k.ToString(),(Sex)(k&1),family,(k&1)==0?a:b,ageYears:18+k%32);
        void Census(EmpireWorld which)
        {
            foreach(var town in which.Cities)
                Check(which.Residents.In(town).SequenceEqual(which.Living.Where(p=>p.City==town)),
                    "resident index must preserve living person order and location");
        }
        Census(w);
        var mover=w.People[3];
        for(int m=0;m<40;m++)
        {
            mover.City=m%3==0?null:m%3==1?b:a;
            w.People[160-m].City=m%2==1?a:b;
            WorldOps.Death(w,w.People[200+m]);
            WorldOps.Birth(w,"新"+m,Sex.Male,family,b);
            Census(w);
        }
        var encoded=EmpireSave.Encode(w,7);
        var resumed=EmpireSave.Decode(encoded,map);
        Census(resumed);
        Check(EmpireSave.Encode(resumed,7).SequenceEqual(encoded),"index must not change v7 bytes");
        Check(resumed.Residents.In(a).Count==0,"foreign city index");
        var timer=Stopwatch.StartNew();
        long before=GC.GetAllocatedBytesForCurrentThread();
        int touch=0;
        for(int it=0;it<100000;it++)touch+=w.Residents.In((it&1)==0?a:b).Count;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        timer.Stop();
        Check(touch>0 && bytes==0,"steady unallocated city lookup");
        Console.WriteLine($"PASS resident register: {w.Living.Count} living, 40 moves/births/deaths, v7 byte stable, 100k reads {timer.Elapsed.TotalMilliseconds:F3}ms, allocated={bytes}");
    }
    public static void NotableLives()
    {
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("river of lives");
        var w=new EmpireWorld(map,524);
        w.Activate();
        var home=RoadRealm(w,27,16,"甲城");
        var king=home.Ruler;
        king.BirthMonth=-67*12;
        var seat=home.Capital;
        var destination=WorldOps.FoundCity(w,map.Index(36,16),home,"江南");
        Person P(string name,Sex sex,int age,City city,Person father=null,Person mother=null)=>
            WorldOps.Birth(w,name,sex,WorldOps.NewClan(w,name.Substring(0,1)),city,father,mother,age);
        var prince=P("清",Sex.Male,23,seat,king);
        var maiden=P("明",Sex.Female,22,seat);
        var teacher=P("儒",Sex.Female,27,destination);
        var adventurer=P("行",Sex.Male,29,seat);
        var lord=P("令",Sex.Male,51,destination);
        destination.Leader=lord;
        var cousinParent=P("真",Sex.Female,43,seat,king);
        var cousin=P("音",Sex.Female,19,seat,null,cousinParent);
        var youth=P("少",Sex.Female,15,seat);
        var officer=P("正",Sex.Female,46,destination);
        w.AW3.Schools.SpawnedCanonicalMasters["master-test"]=teacher.Id;
        w.AW3.Court.Careers[officer.Id]=new AW3OfficialCareerRecord{PersonId=officer.Id,Rank=5,CurrentOfficeId="f"};
        var book=w.Lives;
        book.Refresh();
        Check(book.For(king).Has(LifeRole.Ruler) && book.For(prince).Has(LifeRole.Royal),"royal line");
        Check(book.For(lord).Has(LifeRole.Governor) && book.For(officer).Has(LifeRole.Officer),"local and career roles");
        Check(book.For(teacher).Has(LifeRole.Historical) && book.For(teacher).MayReadTree,"historical master retained");
        Check(book.For(maiden)==null,"ordinary population should not be fully materialised");
        Check(!book.BeginAdventure(lord) && !book.BeginAdventure(king) && !book.BeginAdventure(youth),"no child or office holder wandering");
        Check(book.BeginAdventure(adventurer) && book.For(adventurer).Has(LifeRole.Adventurer),"landless origin");
        Check(!book.CanMarry(prince,cousin) && !book.CanMarry(prince,youth) && !book.CanMarry(king,cousinParent),"kin & age safeguards");
        Check(!book.Meet(teacher,adventurer) && !book.TryMarry(prince,maiden),"no meeting in absentia or marriage to a stranger");
        Check(book.Meet(prince,maiden) && !book.Meet(prince,maiden),"one encounter per pair per month");
        Check(book.For(maiden).Has(LifeRole.Commoner) && !book.For(maiden).MayReadTree,"ordinary acquaintance");
        Check(!VirtualGenealogySystem.TryVirtualize(adventurer,seat),"a journey may not lose its person");
        Check(book.Travel(adventurer,destination) && book.InTransit(adventurer),"land route starts");
        Check(!book.IsPresent(adventurer,seat) && !book.IsPresent(adventurer,destination),"no simultaneous locations");
        Check(!book.Travel(adventurer,seat) && !book.Travel(king,destination),"no conflicting travel");
        int due=book.For(adventurer).Arrival;
        Check(due>0,"positive travel time");
        var present=new System.Collections.Generic.List<Person>();
        PersonRegister.Collect(w,seat,present);
        Check(present[0]==king && present.Contains(prince) && !present.Contains(adventurer) && !present.Contains(maiden),
            "register at city contains present notables in precedence order, not anonymous workers or travellers");
        Check(PersonRegister.Where(w,adventurer).Contains(destination.Name),"journey card knows destination");
        uint look=book.Appearance(adventurer);
        var saved=EmpireSave.Encode(w);
        Check(BitConverter.ToInt32(saved,4)==18,"a household journey alone retains its v18 format");
        var single17=EmpireSave.Encode(w,17);
        var oldTrip=EmpireSave.Decode(single17,map);
        Check(oldTrip.Lives.For(oldTrip.People[adventurer.Id]).Guide==adventurer.Id &&
             single17.SequenceEqual(EmpireSave.Encode(oldTrip,17)),"v17 independent traveller upgrade");
        var round=EmpireSave.Decode(saved,map);
        Check(EmpireSave.Encode(round).SequenceEqual(saved),"pending travel and personal histories byte stable");
        Check(round.Lives.InTransit(round.People[adventurer.Id]) && round.Lives.Appearance(round.People[adventurer.Id])==look,"saved traveller");
        var old=EmpireSave.Decode(EmpireSave.Encode(w,16),map);
        Check(old.Lives.Count==0 && old.Lives.Appearance(old.People[adventurer.Id])==look,"v16 loads without synthetic history");
        var corrupt=(byte[])saved.Clone();
        Array.Resize(ref corrupt,corrupt.Length-1);
        bool rejected=false;
        try { EmpireSave.Decode(corrupt,map); } catch(IOException) { rejected=true; } catch(InvalidDataException) { rejected=true; }
        Check(rejected,"short personal history section refused");
        w.Activate();
        w.Month=due;
        book.Refresh();
        Check(book.IsPresent(adventurer,destination) && !book.IsPresent(adventurer,seat) && adventurer.City==destination &&
            book.Appearance(adventurer)==look,"arrival changes one residence with stable appearance");
        void Wedding(Person a,Person b)
        {
            for(int i=0;i<4;i++){ w.Month++;book.Refresh();book.Meet(a,b); }
            Check(book.TryMarry(a,b) && a.Spouse==b && b.Spouse==a,"cross-estate union");
            Check(!book.TryMarry(a,b) && !book.CanMarry(king,b),"monogamy in the spouse register");
        }
        Wedding(prince,maiden);
        Wedding(adventurer,teacher);
        Check(book.For(maiden).MayReadTree && book.For(maiden).Has(LifeRole.Commoner),"commoner origin survives social rise");
        Check(book.ExpectChild(teacher,adventurer) && !book.ExpectChild(teacher,adventurer),"one pending pregnancy");
        var pregnant=EmpireSave.Encode(w);
        int born=w.Month+9;
        w.Month=born-1;book.Refresh();
        Check(teacher.Children.Count==0,"birth not early");
        w.Month++;book.Refresh();book.Refresh();
        Check(teacher.Children.Count==1 && adventurer.Children.Count==1,"one delivery after term");
        var baby=teacher.Children[0];
        Check(baby.Father==adventurer && baby.Mother==teacher && baby.City==destination && baby.BirthMonth==born && book.For(baby)!=null,
            "lineage connects city and two parents");
        Check(!book.ExpectChild(teacher,adventurer),"birth spacing");
        var resumed=EmpireSave.Decode(pregnant,map);
        resumed.Activate();
        resumed.Month=born;
        resumed.Lives.Refresh();
        var twin=resumed.People[teacher.Id].Children.Single();
        Check(twin.Id==baby.Id && twin.Sex==baby.Sex && twin.Given==baby.Given,"replay through birth");
        w.Activate();
        prince.City=destination; book.Refresh();
        Check(book.For(prince).City==destination.Id && book.For(prince).Events.Any(e=>e.Kind==LifeMoment.Arrived),"external move realised");
        var families=CityNotableFamilyRegistry.Collect(w,seat,8,12);
        Check(!families.SelectMany(g=>g.Members).Any(m=>m.PersonId==prince.Id),
            "the palace cannot duplicate a son living in another city");
        Check(PersonHousehold.Genealogy(w,teacher)?.Contains(baby.Name)==true,
            "historical figures have a real tree");
        WorldOps.Death(w,adventurer);
        Check(!book.IsPresent(adventurer,destination) && book.For(adventurer).Events.Last().Kind==LifeMoment.Died,"dead person history");
        Check(teacher.Spouse==null && book.For(teacher).Events.Any(e=>e.Kind==LifeMoment.Widowed),"widow keeps family history");
        Check(PersonHousehold.Genealogy(w,adventurer)?.Contains(baby.Name)==true &&
            PersonHousehold.Genealogy(w,baby)?.Contains("已故")==true,"deceased parent and recorded child can be inspected");
        var record=EmpireSave.Decode(EmpireSave.Encode(w),map);
        Check(record.People[baby.Id].Father==record.People[adventurer.Id] && !record.People[adventurer.Id].Alive,"genealogy survives death/load");
        var log=PersonRegister.History(record,record.People[teacher.Id]);
        Check(log.Contains("成婚") && log.Contains("丧偶") && log.Contains(baby.Name) && log.Contains(adventurer.Name) &&
              PersonRegister.Where(record,record.People[adventurer.Id]).Contains("离世"),
              "chronicle linked to saved persons, not text at last click");
        Console.WriteLine($"PASS lives: {book.Count} records, two cross-estate marriages, travel {due} months, 9-month birth, death + widow, v16–v18, {saved.Length} bytes");
    }
    public static void HouseholdJourneys()
    {
        GameData.Folder=DataFolder();RuleData.Load();WorldLaws.Reset();
        FrameClock.Reset();FrameJobs.Reset();SimulationFrameBudget.Reset();
        var map=RoadMap("a household on the move");
        var w=new EmpireWorld(map,829);
        w.Activate();
        var realm=RoadRealm(w,6,11,"岚城");
        var hill=realm.Capital;
        var sea=WorldOps.FoundCity(w,map.Index(33,14),realm,"港湾");
        var parent=WorldOps.Birth(w,"白",Sex.Female,WorldOps.NewClan(w,"苏"),hill,ageYears:32);
        var other=WorldOps.Birth(w,"平",Sex.Male,WorldOps.NewClan(w,"章"),hill,ageYears:33);
        w.AW3.Schools.SpawnedCanonicalMasters["historian"]=parent.Id;
        w.Lives.Refresh();
        WorldOps.Marry(w,parent,other);
        var child=WorldOps.Birth(w,"荷",Sex.Female,other.Clan,hill,other,parent,6);
        var eldest=WorldOps.Birth(w,"川",Sex.Male,other.Clan,hill,other,parent,19);
        int[] ids={parent.Id,other.Id,child.Id};
        var party=new System.Collections.Generic.List<HouseholdJourney>();
        var lives=w.Lives;
        Check(!lives.Travel(child,sea),"a minor must not travel alone");
        Check(lives.Travel(parent,sea),"a household can travel to another city");
        lives.CollectJourneys(party);
        Check(party.Count==1 && party[0].Count==3 && party[0].Leader==parent.Id &&
              party[0].To==sea.Id && party[0].From==hill.Id,"one route, two parents and one dependent");
        Check(ids.All(id=>lives.InTransit(w.People[id])) && !lives.InTransit(eldest),"adult children make their own choices");
        int due=party[0].Arrival;
        Check(due>1 && party[0].Progress(0)==0 && party[0].Progress(due*.5)==.5f && party[0].Progress(due)==1,"calendar interpolation");
        w.Month=1;lives.Refresh();
        Check(!lives.Travel(other,sea) && !lives.Meet(parent,realm.Ruler),"no travel or encounter during relocation");
        var archive=EmpireSave.Encode(w);
        var copy=EmpireSave.Decode(archive,map);
        Check(archive.SequenceEqual(EmpireSave.Encode(copy)),"household in transit roundtrip");
        copy.Lives.CollectJourneys(party);
        Check(party.Count==1 && party[0].Count==3 && party[0].Arrival==due,"saved group not split");
        copy.Activate();copy.Month=due;copy.Lives.Refresh();
        Check(ids.All(id=>copy.Lives.IsPresent(copy.People[id],copy.Cities[sea.Id]) &&
              copy.Lives.For(copy.People[id]).Moves==1),"everyone arrives once after reading back");
        Check(copy.Lives.For(copy.People[child.Id]).Home==hill.Id && copy.People[eldest.Id].City.Id==hill.Id,
            "origin and independent adult preserved");
        copy.Lives.CollectJourneys(party);
        Check(party.Count==0,"no travelling ghosts after arrival");
        w.Activate();
        WorldOps.Death(w,parent);
        lives.CollectJourneys(party);
        Check(party.Count==0 && lives.IsPresent(child,hill) && lives.IsPresent(other,hill),"bereavement safely cancels a group journey");
        // External appointments take precedence. The rest of the household
        // makes a separate dated trip and cannot teleport to a new post.
        w=copy;w.Activate();lives=w.Lives;
        other=w.People[other.Id];hill=w.Cities[hill.Id];sea=w.Cities[sea.Id];
        other.City=hill;hill.Leader=other;
        for(int i=0;i<6 && !lives.InTransit(w.People[parent.Id]);i++){w.Month++;lives.Month();}
        lives.CollectJourneys(party);
        Check(party.Count==1 && party[0].Count==2 && party[0].To==hill.Id && !lives.InTransit(other),
            "spouse and child follow an appointment after a scheduled departure");
        w.Month=party[0].Arrival;lives.Refresh();
        Check(ids.All(id=>lives.IsPresent(w.People[id],hill)),"reunited without duplicate occupants");
        Check(w.Living.Distinct().Count()==w.Living.Count,"relocation never creates a clone");
        Console.WriteLine($"PASS household: 3 travellers, {due} months, saved mid-route, cancelled on death, family reunited after appointment");
    }

    public static void ClanSurnameReload()
    {
        checks=0;
        GameData.Folder=DataFolder();RuleData.Load();WorldLaws.Reset();
        bool enabled=PortedSystems.Enabled;
        try
        {
            PortedSystems.Enabled=true;
            var w=new EmpireWorld(RoadMap("member surname"),33);
            w.Activate();
            var city=RoadRealm(w,15,17,"东").Capital;
            var first=WorldOps.NewClan(w,"初");
            var initial=new SpecificClan { id=RecordIds.Next(), name=first.Surname };
            SpecificClanManager.AddClan(initial);
            first.SetSpecificClan(initial);
            SpecificClanManager.SyncAllVanillaClanNames();
            Check(first.Name!="初","retain opening clan titles");
            w.Month=3;
            w.Lives.Month();
            var clan=WorldOps.NewClan(w,"美");
            var p=WorldOps.Birth(w,"月",Sex.Female,clan,city,ageYears:26);
            var line=new SpecificClan { id=RecordIds.Next(), name=clan.Surname };
            SpecificClanManager.AddClan(line);
            clan.SetSpecificClan(line);
            p.InitialPersonalIdentity(line);
            var surname=clan.Surname;
            var full=p.Name;
            for(int round=0;round<2;round++)
            {
                w=EmpireSave.Decode(EmpireSave.Encode(w),w.Map.Clone());
                w.Activate();
                clan=w.Clans[clan.Id];
                p=w.People[p.Id];
                Check(clan.GetSpecificClan()?.id==line.id && p.Clan==clan,"surname fixture still attached to this family");
                SpecificClanManager.SyncAllVanillaClanNames();
                Check(clan.Surname==surname && p.Name==full,"load must not append a clan title to a member surname");
            }
            clan.Name="旧名";
            SpecificClanManager.SyncAllVanillaClanNames();
            Check(clan.Name!="旧名" && clan.Name.StartsWith(surname,StringComparison.Ordinal),"keep repairing stale clan labels");
            Console.WriteLine($"PASS clan surname ({checks} checks)");
        }
        finally { PortedSystems.Enabled=enabled; EmpireWorld.Current=null; }
    }

    // A deceased person can retain the age at which they joined the clan.
    // In month 240 the grandmother died at 60. She joined the roll at 40.
    public static void ClanDates()
    {
        checks=0;
        // The genealogy fixture uses a hand-built world. Loading global culture
        // tables here would also assign cultures to later unseeded test worlds.
        bool enabled=PortedSystems.Enabled;
        PortedSystems.Enabled=true;
        var w=new EmpireWorld(RoadMap("three generations"),86710);
        w.Activate();
        var house=WorldOps.NewClan(w,"安");
        var grandmother=WorldOps.Birth(w,"竹",Sex.Female,house,null,ageYears:40);
        var city=RoadRealm(w,12,25,"林").Capital;
        grandmother.JoinCity(city);
        var father=WorldOps.Birth(w,"平",Sex.Male,house,city,mother:grandmother,ageYears:24);
        var later=WorldOps.Birth(w,"辰",Sex.Male,house,city,ageYears:5);
        var mother=WorldOps.Birth(w,"荷",Sex.Female,WorldOps.NewClan(w,"苏"),city,ageYears:3);
        var clan=new SpecificClan{id=RecordIds.Next(),name="安"};
        SpecificClanManager.AddClan(clan);
        var elder=grandmother.InitialPersonalIdentity(clan);
        var son=father.InitialPersonalIdentity(clan);
        var young=later.InitialPersonalIdentity(clan);
        Check(elder.actor_id==0 && young.actor_id>0,"test both zero and positive actor keys");
        son.setParent(elder,false);
        w.Month=49;
        var child=WorldOps.Birth(w,"晓",Sex.Female,house,city,father:father);
        w.Month=60;
        WorldOps.Death(w,child);
        w.Month=231;
        Check(w.Lives.BeginAdventure(later),"register the future father");
        WorldOps.Marry(w,later,mother);
        Check(w.Lives.ExpectChild(mother,later),"expecting a child before the father's death");
        w.Month=240;
        WorldOps.Death(w,grandmother);
        WorldOps.Death(w,later);
        w.Lives.Refresh();
        var baby=mother.Children.Single();
        var entry=baby.InitialPersonalIdentity(clan);
        entry.setParent(young,false);
        entry.father_in_law=son.id;
        entry.RecordPersonalHistory("入谱",eventKey:"kin",relatedActorId:later.Key,relatedPersonalIdentityId:young.id);

        // Older rolls still say both parents are alive. Their real birth and
        // death months remain in the same save, including pre-campaign dates.
        elder.is_alive=young.is_alive=true;
        elder.recordedAge=40;
        young.recordedAge=5;
        var state=EmpireSave.Encode(w);
        var restored=EmpireSave.Decode(state,w.Map);
        Check(EmpireSave.Encode(restored).SequenceEqual(state),"inactive save is unchanged");
        restored.Activate();
        restored.Month++;
        _=VirtualGenealogySystem.Count;
        var man=restored.People[father.Id];
        var daughter=restored.People[child.Id];
        Check(man.BirthMonth==-288 && man.Age()==44 && daughter.Father==man && man.Children.Single()==daughter &&
            EmpireInvariants.Check(restored).Count==0,"clan indexing changed a natural parent's age or detached a deceased child");
        var newborn=restored.People[baby.Id];
        var page=SpecificClanManager.getPerson(entry.id);
        Check(newborn.BirthMonth==240 && newborn.Father==restored.People[later.Id] && newborn.Father.DeathMonth==240 &&
            newborn.Mother==restored.People[mother.Id] && newborn.Father.Children.Single()==newborn &&
            SpecificClanManager.getPerson(young.id).birthday==GameClock.DateText(-60),"birth in father's month of death keeps both parents");
        var events=restored.Lives.For(newborn.Father).Events;
        Check(events.Any(e=>e.Month==240 && e.Kind==LifeMoment.Died) &&
            events.Count(e=>e.Month==240 && e.Kind==LifeMoment.ChildBorn && e.Other==newborn.Id)==1,
            "the late father's record contains one birth in his month of death");
        Check(page.father==young.id && page.father_in_law==son.id &&
            page.personal_history.Any(e=>e.event_key=="kin" && e.owner_personal_identity_id==page.id &&
                e.related_personal_identity_id==young.id),"biological, adoptive and history links stay distinct");
        var again=EmpireSave.Decode(EmpireSave.Encode(restored),w.Map);
        Check(again.People[child.Id].Father==again.People[father.Id] && again.People[baby.Id].Father==again.People[later.Id],
            "a second reload must retain both fathers");
        EmpireWorld.Current=null;
        PortedSystems.Enabled=enabled;
        Console.WriteLine($"PASS clan dates, three generations and two reloads ({checks} checks)");
    }

    public static void LivingHistory()
    {
        GameData.Folder=DataFolder();RuleData.Load();WorldLaws.Reset();
        FrameClock.Reset();FrameJobs.Reset();SimulationFrameBudget.Reset();
        var map=RoadMap("monthly lives");
        EmpireWorld Found()
        {
            var w=new EmpireWorld(map,86709);
            w.Activate();
            for(int i=0;i<5;i++)
            {
                var realm=RoadRealm(w,12+i*12,25,"城"+i);
                var seat=realm.Capital;
                var other=WorldOps.FoundCity(w,map.Index(12+i*12,19),realm,"集"+i);
                seat.Population=other.Population=2300;
                foreach(var c in new[]{seat,other})
                {
                    var girl=WorldOps.Birth(w,"闻"+i,Sex.Female,WorldOps.NewClan(w,"书"),c,ageYears:21);
                    w.AW3.Schools.SpawnedCanonicalMasters.Add("historic"+c.Id,girl.Id);
                    WorldOps.Birth(w,"行"+i,Sex.Male,WorldOps.NewClan(w,"顾"),c,ageYears:25);
                    WorldOps.Birth(w,"兰"+i,Sex.Female,WorldOps.NewClan(w,"樊"),c,ageYears:22);
                    WorldOps.Birth(w,"元"+i,Sex.Male,WorldOps.NewClan(w,"殷"),c,ageYears:20);
                }
            }
            return w;
        }
        void Years(EmpireWorld w,int until)
        {
            w.Activate();
            for(int i=w.Month+1;i<=until;i++)
            {
                w.Month=i;
                w.Lives.Month();
                int count=w.People.Count;
                w.Lives.Month();
                Check(w.People.Count==count,"monthly life pass double delivery");
            }
        }
        var first=Found();
        Years(first,43);
        var bytes=EmpireSave.Encode(first);
        Years(first,132);
        var resumed=EmpireSave.Decode(bytes,map);
        Years(resumed,132);
        string Signature(EmpireWorld w)=>string.Join("|",w.People.Select(p=>$"{p.Id},{p.City?.Id},{p.Spouse?.Id},{p.Father?.Id},{p.Mother?.Id},{p.Given},"+
            string.Join(";",w.Lives.For(p)?.Events.Select(e=>$"{e.Month}-{e.Kind}-{e.Place}-{e.Other}")??Enumerable.Empty<string>())));
        Check(Signature(first)==Signature(resumed),"11-year timeline must survive a mid-route reload");
        var entries=resumed.People.Select(resumed.Lives.For).Where(r=>r!=null).ToList();
        var events=entries.SelectMany(r=>r.Events).ToList();
        int met=events.Count(e=>e.Kind==LifeMoment.Met),born=events.Count(e=>e.Kind==LifeMoment.Born);
        int roads=events.Count(e=>e.Kind==LifeMoment.Arrived);
        int mixed=entries.Count(r=>r.Has(LifeRole.Family) && r.Has(LifeRole.Adventurer|LifeRole.Commoner));
        Console.WriteLine($"monthly lives, 11y: records={entries.Count} meetings={met/2} unions={events.Count(e=>e.Kind==LifeMoment.Married)/2} humble spouses={mixed} born={born} arrivals={roads}");
        Check(met>0 && mixed>0 && born>0 && roads>0,"natural meetings, settlement, travel and children");
        foreach(var p in resumed.People)
        {
            if(p.Spouse!=null)Check(p.Spouse.Spouse==p,"reciprocal parent household");
            if(p.Father!=null)Check(p.Father.Children.Count(c=>c==p)==1,"no duplicate child");
            Check((resumed.Lives.For(p)?.Events.Count??0)<=32,"bounded personal timeline");
        }
        Console.WriteLine("PASS deterministic autonomous households");
    }
}
