using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;
using Seats = EmpireCraft.Core.ProvinceSettlementSystem;

public static partial class RulesChecks
{
    // Include the royal-house pass, which runs after the county tick. Looking
    // only at the transfer itself misses a same-month expulsion by a tribe.
    public static void CapitalWorld()
    {
        checks=0;
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(),"Locales","ch.json")); LM.Language="ch";
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        PortedSystems.Reset(); PortedSystems.Enabled=true;
        var map=FlatGenerator.Generate(512,256,"ORBIS-2D-2026",TerrainPreset.Continents,default);
        var w=EmpireRunner.Open(map,FMath.Seed(map.Seed));
        var seen=new HashSet<int>();
        var before=new Dictionary<int,int>();
        var owners=new Dictionary<int,int>();
        var stems=new Dictionary<int,string>();
        var promotions=new Dictionary<int,int>();
        int full=0, withParty=0, stages=0;
        for(int m=0;m<=240;m++)
        {
            if(m>0)EmpireSimulation.Month(w);
            owners.Clear();
            foreach(var c in w.Cities)
            {
                if(!c.Alive || c.Realm.IsWild)continue;
                int booked=Seats.ReservedSlots(c), used=Seats.SlotsUsed(c);
                Check(booked>=0 && used>=booked && used<=5,"Invalid number of dependent seats");
                if(used==5)full++;
                if(booked>0)withParty++;
                int pid=w.Map.NaturalProvinces.ProvinceAt(c.Tile);
                Check(pid>0 && owners.TryAdd(pid,c.Realm.Id),"Two active seats share the same natural province");
                if(seen.Add(c.Id) && Seats.ProtectionMonths(c)>0)
                {
                    Check(before.TryGetValue(pid,out int previous) && previous==c.Realm.Id &&
                        c.IsMotherCountrySettlement && c.PioneerMotherRealmId<0,
                        $"Month {m}, elevated seat {c.Id} in {pid} left country {previous} for {c.Realm.Id}");
                    Check(stems.TryGetValue(pid,out var stem) && !string.IsNullOrWhiteSpace(stem) &&
                        c.Name.StartsWith(stem,StringComparison.OrdinalIgnoreCase),
                        $"Month {m}, elevated seat {c.Id} in {pid} lost its name stem '{stem}' for '{c.Name}'");
                    promotions.Add(c.Id,c.Realm.Id);
                }
                foreach(var sub in Seats.StandingSubordinates(c))
                {
                    if(sub.fort || sub.cleared)continue;
                    int p=Seats.ProvinceIdOf(w,sub);
                    Check(p>0 && owners.TryAdd(p,c.Realm.Id) && w.CityAt(map.Index(sub.x,sub.y))==c,
                        "Overlapping or detached subordinate in the live campaign");
                    stages|=1<<(int)Seats.StageOf(sub);
                    if(Seats.StageOf(sub)==SubordinateSettlementStage.LargeCity)
                        stems[p]=sub.named_by_hand?sub.name:sub.name_stem;
                }
            }
            (owners,before)=(before,owners);
        }
        Check(PortedSystems.TotalFaults==0 && full>0 && withParty>0 && stages==31 && promotions.Count>0,
            $"Inactive campaign fixture or simulation fault: full={full}, booked={withParty}, stages={stages}, promoted={promotions.Count}");
        var developed=promotions.Keys.Select(id=>w.Cities[id])
            .Where(c=>c.Alive && Seats.StandingSubordinates(c).Count>0)
            .OrderByDescending(Seats.SlotsUsed).ThenBy(c=>c.Id).FirstOrDefault();
        Check(developed!=null && CityExpansionPatch.ProvinceCount(developed)>1,
            "No elevated seat settled another province in the live campaign");
        int branch=developed.Id, children=Seats.SlotsUsed(developed);
        Console.WriteLine($"Daughter jurisdiction #{branch}, provinces={CityExpansionPatch.ProvinceCount(developed)}, slots={children}/5");
        var active=EmpireSave.Decode(EmpireSave.Encode(w),map);
        active.Activate();
        Check(Seats.SlotsUsed(active.Cities[branch])==children,
            "Active reload lost a daughter seat's own subordinate or its survey reservation");
        foreach(var pair in promotions)
        {
            var c=active.Cities[pair.Key];
            if(!c.Alive)continue;
            Check(c.GetOrCreate(true)?.elevated_realm==pair.Value &&
                c.IsMotherCountrySettlement==(c.Realm.Id==pair.Value),"Administrative origin changed on an active reload");
        }
        Console.WriteLine($"PASS capital world 240 months, {promotions.Count} promotions, {full} full and {withParty} booked capital-months, {checks} checks");
        PortedSystems.Reset();
        EmpireWorld.Current=null;
    }
}
