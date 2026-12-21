using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.Core.Flags;

public static partial class RulesChecks
{
    // Use fresh copies of this test assembly, which also contains the Core
    // sources. Neither the generated kitTried latch nor the published index,
    // masks or picture cache can leak between orders or into the main suite.
    public static void FlagKitStartup()
    {
        string file=Path.Combine(Directory.GetCurrentDirectory(),"Assets","StreamingAssets","flagkit","FlagKit.bin");
        if(!File.Exists(file))throw new FileNotFoundException("Missing installed flag kit",file);
        foreach(bool legacyFirst in new[]{true,false})
        {
            var copy=new System.Runtime.Loader.AssemblyLoadContext("flag-kit-order",isCollectible:true);
            try
            {
                var test=copy.LoadFromAssemblyPath(typeof(RulesChecks).Assembly.Location)
                    .GetType(typeof(RulesChecks).FullName,true);
                test.GetMethod(nameof(ProbeKitOrder),System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Static).Invoke(null,new object[]{file,legacyFirst});
            }
            finally {copy.Unload();}
        }
        Console.WriteLine("FlagKitStartup both first-use orders passed");
    }

    private static void ProbeKitOrder(string file,bool legacyFirst)
    {
        // The stand-alone game does not carry the mod's GameResources tree.
        GameData.Folder=Path.Combine(Path.GetDirectoryName(file),"absent-mod-root");
        var ensure=typeof(KingdomFlagSystem).GetMethod("EnsureKit",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        bool LegacyLoad()=>(bool)ensure.Invoke(null,null);
        if(legacyFirst && LegacyLoad())throw new Exception("unexpected legacy flag kit");
        // Same guarded first bind as CityGateStandard. No mask has been loaded.
        if(string.IsNullOrEmpty(PolityFlags.KitPath))PolityFlags.KitPath=file;
        if(!LegacyLoad() || PolityFlags.KitPath!=file || !FlagKit.HasSeal('梁') ||
            PolityFlags.FlagOfKey(new FlagSpec{Civ="华夏",Name="梁"}.Key)?.Rgba?.Length!=120*86*4)
            throw new Exception($"installed flag kit was lost, legacyFirst={legacyFirst}");
    }

    // --groups PolityGateFlags. All flag consumers share this source. Compare
    // independent owners, archived keys and real pixels, not two UI calls.
    public static void PolityGateFlags()
    {
        FlagKitStartup();
        GameData.Folder=DataFolder();
        RuleData.Load(); WorldLaws.Reset(); PortedSystems.Reset(); PortedSystems.Enabled=true;
        PolityFlags.KitPath=Path.Combine(Directory.GetCurrentDirectory(),"Assets","StreamingAssets","flagkit","FlagKit.bin");
        var world=new EmpireWorld(RoadMap("Flags and dependencies"),455);
        world.Activate();
        var central=RoadRealm(world,8,12,"中原");
        var member=RoadRealm(world,24,12,"北境");
        var subject=RoadRealm(world,41,12,"东海");
        var master=RoadRealm(world,62,12,"海东");
        var outer=RoadRealm(world,79,12,"远洋");
        var book=world.Chronicle;
        book.Polities.Clear();book.ActivePolityByRealmId.Clear();
        PolityRecord Record(Realm realm,string name,int clan)
        {
            var p=new PolityRecord{PolityId=book.Polities.Count,RealmId=realm.Id,Name=name,
                RegimeType=nameof(RegimeType.LvLing),CultureId="Huaxia",RulingClanId=clan};
            book.Polities.Add(p);book.ActivePolityByRealmId[realm.Id]=p.PolityId;
            var data=realm.GetOrCreate();
            data.realm_culture="Huaxia";data.regimeType=RegimeType.LvLing;
            data.regime_manually_selected=true;
            realm.LoadRegime();
            return p;
        }
        var old=Record(central,"前朝",77);old.EndedMonth=1;
        var ruler=Record(central,"大梁",78);ruler.PredecessorPolityId=old.PolityId;
        var province=Record(member,"北|地",55);
        var local=Record(subject,"属|地|c:海口",68);
        var lord=Record(master,"宗|主",84);
        var senior=Record(outer,"远洋",21);
        var empire=new Empire{CoreKingdom=central,data=new EmpireData{id=9,name="大梁",core_name="梁"}};
        world.Empires.AddObject(empire);
        var crown=central.GetOrCreate();
        crown.EmpireID=member.GetOrCreate().EmpireID=empire.Key;
        crown.isEmpire=true;
        crown.kingdomType=KingdomType.LvLing_centre;
        var division=member.GetOrCreate();division.kingdomType=KingdomType.LvLing_province;
        var localData=subject.GetOrCreate();
        FlagSpec Spec(PolityRecord p)=>PolityFlags.SpecOf(world,p.PolityId);
        PolityFlags.Picture Face(PolityRecord p)=>PolityFlags.FlagOf(world,p.PolityId);
        var failures=new List<string>();
        int n=0;
        void Expect(bool pass,string why){n++;if(!pass)failures.Add(why);}
        // A new district can begin warming its first standard as the
        // national panel asks for the same artwork. Share one published
        // instance so the fluttering mesh isn't rebuilt a second time.
        string firstKey=PolityFlags.KeyOf(world,ruler.PolityId);
        var station=PolityFlags.LiveSpecOf(world,central);
        var prepared=new PolityFlags.Picture[3];
        using(var ready=new System.Threading.Barrier(prepared.Length))
        {
            var readers=Enumerable.Range(0,prepared.Length).Select(i=>new System.Threading.Thread(()=>
            {
                ready.SignalAndWait();
                prepared[i]=i==0 ? PolityFlags.FlagOfKey(firstKey) : PolityFlags.FlagOf(station);
            })).ToArray();
            foreach(var thread in readers)thread.Start();
            foreach(var thread in readers)thread.Join();
        }
        var current=Face(ruler);
        Expect(current?.Rgba is { Length: >0 } && prepared.All(flag=>ReferenceEquals(flag,current)),
            "map worker and nation panel published different copies of a single flag");

        Expect(Spec(ruler)?.Name=="梁" && Spec(ruler).Virtue==(central.Id+1)%5 &&
            Spec(province)?.Key==Spec(ruler).Key,"the province must inherit the central dynasty and virtue");
        ruler.RulingClanId=-1;
        Expect(Spec(province)?.Key==Spec(ruler)?.Key,"missing central clan must not select a regional dynasty");
        ruler.RulingClanId=78;
        crown.puppet_master_id=master.Key;
        Expect(Spec(ruler)?.Canton?.Realm==master.Key && Spec(province)?.Key==Spec(ruler).Key,
            "a dependent crown's entire flag must be used by its provinces");
        crown.puppet_master_id=-1;
        ruler.EndedMonth=1;
        Expect(Spec(province)==null,"a province must not borrow an extinct dynasty");
        ruler.EndedMonth=-1;
        division.kingdomType=KingdomType.Colonial_governorate;
        Expect(Spec(province)?.Key==Spec(ruler)?.Key,"a directly administered governorate uses the central flag");
        division.kingdomType=KingdomType.LvLing_kingdom;
        Expect(Spec(province)?.Realm==member.Key && Spec(province).Canton==null,
            "a self-ruling vassal must retain its own flag");
        var independent=Face(local);
        string plain=Spec(local).Key;
        Expect(independent!=null && PolityFlags.SpecFromKey(plain)?.Key==plain,
            "ordinary history keys with a pipe and a literal canton marker must round-trip");
        localData.puppet_master_id=master.Key;
        var puppet=Spec(local);
        var subordinate=Face(local);
        Expect(puppet?.Realm==subject.Key && puppet.Canton?.Key==Spec(lord)?.Key,"missing puppet canton");
        Expect(subordinate!=null && independent!=null && !subordinate.Rgba.SequenceEqual(independent.Rgba),
            "changing only the master must change rendered flag pixels");
        string archived=PolityFlags.KeyOf(world,local.PolityId);
        var restored=PolityFlags.SpecFromKey(archived);
        Expect(restored?.Key==archived && restored.Name==local.Name && restored.Canton?.Name==lord.Name,
            "flag history must recover both names and the immediate master");
        restored.Name+="|t:字|";
        restored.A=0x124569;
        restored.Canton.Name+="|c:山|水";
        restored.Canton.Charge=4210000000L;
        restored.Canton.D=0x445566;
        var tuned=PolityFlags.SpecFromKey(restored.Key);
        Expect(tuned?.Key==restored.Key && tuned.Canton?.Charge==4210000000L &&
            tuned.Name==restored.Name && tuned.Canton.Name==restored.Canton.Name,
            "manual colours or a name marker consumed the other half of a saved key");
        Expect(PolityFlags.SpecFromKey(archived+"|c:"+Spec(senior).Key)==null,
            "a nested canton cannot be smuggled into the master name");
        var plainLong=Spec(lord);
        plainLong.Name="|甲|乙|2|3|c:国|盛|东|t:吾|北|1|2|3";
        var named=PolityFlags.SpecFromKey(plainLong.Key);
        Expect(named?.Name==plainLong.Name && named.Canton==null,"a marker inside a long name cannot split that name");
        master.GetOrCreate().puppet_master_id=outer.Key;
        Expect(Spec(lord)?.Canton?.Realm==outer.Key && Spec(local)?.Canton?.Realm==master.Key &&
            Spec(local).Canton.Canton==null,"a master's own canton must not be nested");
        master.GetOrCreate().puppet_master_id=-1;
        lord.RulingClanId++;
        Expect(PolityFlags.KeyOf(world,local.PolityId)!=archived,"a new ruling house must refresh dependent flags");
        Expect(PolityFlags.FlagOfKey(archived)?.Rgba.SequenceEqual(subordinate.Rgba)==true,
            "a historical flag changed together with the live master");
        localData.puppet_master_id=-1;
        Expect(Face(local)==independent,"ending a dependency did not restore the original cached flag");
        foreach(int kind in new[]{ColonyState.Governorate,ColonyState.Company,ColonyState.Protectorate,
            ColonyState.Dominion,ColonyState.Mandate,ColonyState.Lease})
        {
            localData.colony=new ColonyState{kind=kind,metropole_id=master.Key};
            Expect(Spec(local)?.Canton?.Key==Spec(lord)?.Key,"missing metropole for colony type "+kind);
        }
        lord.EndedMonth=2;
        Expect(Spec(local)?.Canton==null,"an extinct chronicle entry cannot supply a live canton");
        lord.EndedMonth=-1;
        master.EndedMonth=2;
        Expect(Spec(local)?.Canton==null,"a dead master must not supply a live canton");
        master.EndedMonth=-1;
        localData.colony.metropole_id=subject.Key;
        Expect(Spec(local)?.Canton==null,"a self-dependency created a canton");
        localData.colony.metropole_id=999999;
        Expect(Spec(local)?.Canton==null,"unknown metropole must leave the local flag usable");
        localData.colony.metropole_id=master.Key;
        localData.puppet_master_id=outer.Key;
        Expect(Spec(local)?.Canton?.Realm==outer.Key,"a puppet's direct master takes priority over its metropole");
        localData.puppet_master_id=-1;
        book.ActivePolityByRealmId[master.Id]=province.PolityId;
        Expect(Spec(local)?.Canton==null,"an unrelated live archive cannot supply a canton");
        book.ActivePolityByRealmId[master.Id]=lord.PolityId;
        book.ActivePolityByRealmId[subject.Id]=senior.PolityId;
        Expect(PolityFlags.LiveSpecOf(world,subject)==null,"a gate did not reject a foreign chronicle entry");
        book.ActivePolityByRealmId.Remove(subject.Id);
        local.EndedMonth=3;
        Expect(PolityFlags.LiveSpecOf(world,subject)==null && Face(local)!=null,
            "a fallen dynasty must be visible only in the archive");
        book.ActivePolityByRealmId[subject.Id]=local.PolityId;
        Expect(Spec(local)?.Canton==null,"an archived polity must not inherit today's master");
        local.EndedMonth=-1;
        Expect(PolityFlags.SpecOf(world,9999)==null && PolityFlags.SpecFromKey("bad|key")==null,
            "a missing archive should not fabricate a state flag");
        // In older archives a complete canton delimiter can also be part
        // of a player-chosen name. A worker cannot reinterpret that name or
        // reuse the wrong pixels after someone looked at an archived flag.
        var originalName=local.Name;
        localData.colony.metropole_id=-1;
        local.Name="梁|中间派|1|0|c:埃及|Ancient|7|14|海";
        var live=PolityFlags.LiveSpecOf(world,subject);
        var oldKey="华夏|Ancient|"+live.Realm+"|"+live.Dynasty+
            "|梁|中间派|1|0|c:埃及|Ancient|7|14|海|中间派|"+live.Virtue+"|"+live.Shift;
        var historical=PolityFlags.FlagOfKey(oldKey);
        var literal=Face(local);
        local.Name=originalName;
        localData.colony.metropole_id=master.Key;
        Expect(live.Name!=local.Name && live.Canton==null && literal!=null && historical!=null &&
            !literal.Rgba.SequenceEqual(historical.Rgba) && ReferenceEquals(literal,PolityFlags.FlagOf(live)),
            "an archive key collision replaced a detached live flag");
        Expect(PolityFlags.LiveSpecOf(world,subject)?.Canton?.Realm==master.Key,
            "a detached design leaked into the next live survey");
        // Prime first-save migrations, then prove the baseline is stable.
        EmpireSave.Encode(world);
        var control=EmpireSave.Encode(world);
        var before=EmpireSave.Encode(world);
        Expect(before.SequenceEqual(control),"the save fixture changed without inspection");
        long next=world.NextRecordId;
        for(int i=0;i<4;i++)
        {
            Face(local);Face(province);PolityFlags.BadgeOf(world,ruler.PolityId);
            PolityFlags.MapMarkOf(world,local.PolityId);
        }
        long afterId=world.NextRecordId;
        var after=EmpireSave.Encode(world);
        Expect(next==afterId && before.SequenceEqual(after),
            "repeated inspection mutated the saved world");

        // Loading a modern country with saved parties but no active cabinet
        // must use those parties without creating any replacement records.
        crown.regime=null;
        crown.regimeType=crown.saved_factions_regime=RegimeType.Modern;
        division.kingdomType=KingdomType.Modern_province;
        crown.saved_factions=new List<FixedFaction>{
            new FixedFaction{_id="first",IsParty=true,Ideology=PartyIdeology.Socialism},
            new FixedFaction{_id="second",IsParty=true,Ideology=PartyIdeology.SocialLiberalism}};
        var cabinet=empire.data.constitutional_economy=new ConstitutionalEconomyState{
            is_republic=true,prime_minister_faction_id="second",one_party_id="first"};
        next=world.NextRecordId;
        var first=Spec(ruler);
        Expect(first?.Stage==FlagStage.Modern && first.Ideology=="社会主义" && Spec(province)?.Key==first.Key,
            "one-party priority or modern provincial inheritance changed");
        cabinet.one_party_id="";
        var second=Spec(ruler);
        Expect(second?.Ideology=="社会自由" && PolityFlags.ChangeReason(first.Key,second.Key)=="执政理念易帜",
            "a new parliamentary government must change the modern flag");
        cabinet.republic_transition_stage=1;
        Expect(Spec(ruler)?.Ideology=="社会主义","a provisional assembly must not override the ruling party");
        cabinet.is_republic=false;
        cabinet.constitutional_monarchy=true;
        crown.regimeType=crown.saved_factions_regime=RegimeType.LvLing;
        crown.transmigrant=new TransmigrantState();
        Expect(Spec(ruler)?.Ideology=="社会自由","a constitutional parliament also chooses a prime minister");
        crown.transmigrant=null;
        Expect(Spec(ruler)?.Stage==FlagStage.Transition,"a constitutional monarchy must retain its transition flag");
        crown.regimeType=crown.saved_factions_regime=RegimeType.Modern;
        cabinet.is_republic=true;
        cabinet.constitutional_monarchy=false;
        crown.saved_factions.Clear();
        cabinet.republic_ideology=PartyIdeology.Communism;
        Expect(Spec(ruler)?.Ideology=="共产主义","republic fallback must retain its founding ideology");
        cabinet.is_republic=false;
        central.Ruler.GetOrCreate().personal_ideology=nameof(PartyIdeology.Capitalism);
        Expect(Spec(ruler)?.Ideology=="资本主义","the ruler's recorded belief must precede the capital");
        var remote=outer.GetOrCreate();
        remote.regime=null;
        remote.regimeType=RegimeType.Modern;
        outer.Ruler.GetOrCreate().personal_ideology=nameof(PartyIdeology.Fascism);
        Expect(Spec(senior)?.Ideology=="军国主义","a numbered ruler's recorded belief must remain visible");
        Expect(crown.regime==null && world.NextRecordId==next,"a flag query loaded a missing cabinet");
        var other=new EmpireWorld(RoadMap("Unrelated world"),456);
        other.Activate();
        Expect(Spec(local)?.Canton==null && EmpireWorld.Current==other,
            "an inactive world must not resolve another world's dependencies");
        world.Activate();
        ExtensionManager<Realm,KingdomExtension.KingdomExtraData>.Remove(outer);
        next=world.NextRecordId;
        Expect(Spec(senior)!=null && world.NextRecordId==next &&
            !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(outer,out _),
            "reading a bare realm initialized an extension or government");
        Console.WriteLine($"PolityGateFlags {n-failures.Count}/{n} checks passed");
        if(failures.Count>0)throw new Exception(string.Join(Environment.NewLine,failures));
    }
}
