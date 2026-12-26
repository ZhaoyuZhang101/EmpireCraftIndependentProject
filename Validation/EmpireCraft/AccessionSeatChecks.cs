using System;
using System.IO;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // Long city films exercise peerage maintenance while an empire can lose its
    // central realm. Never charge a claimant, open a reign, or log a capital
    // that no longer exists. After a replacement is found normal accession works.
    public static void AccessionSeat()
    {
        LM.Clear(); LM.LoadFile(Path.Combine(DataFolder(), "Locales", "ch.json")); LM.Language = "ch";
        GameData.Folder=DataFolder(); RuleData.Load();
        var map=FlatGenerator.Generate(256,128,"EMPIRE-EMPIRES",TerrainPreset.Continents,default);
        bool wasBanned=WorldLaws.BanAiWar.IsEnabled();
        WorldLaws.BanAiWar.Toggle(true);
        try
        {
            foreach(bool named in new[]{false,true})
            {
                PortedSystems.Reset(); PortedSystems.Enabled=true;
                Start(map).Activate();
                var (_,realm,empire,_,fault)=FoundOne(map);
                Check(fault==null && empire?.Emperor!=null,"missing founding ruler "+fault);
                var ruler=empire.Emperor;
                int fame=ruler.Renown;
                empire.data.has_year_name=named;
                empire.data.reign_emperor_id=-1;
                var before=empire.data.currentHistory;
                empire.CoreKingdom=null;
                empire.NewEmperor(ruler);
                Check(empire.data.reign_emperor_id==-1 && ruler.Renown==fame &&
                    ReferenceEquals(empire.data.currentHistory,before),"unseated ruler was registered");
                empire.CoreKingdom=realm;
                empire.CompleteSuccession(ruler);
                Check(empire.data.reign_emperor_id==ruler.Key && empire.data.currentHistory?.id==ruler.Key,
                    "accession not registered after seat restored");
                var registered=empire.data.currentHistory;
                empire.CompleteSuccession(ruler);
                Check(ReferenceEquals(registered,empire.data.currentHistory),"duplicate reign on retry");
            }
            Console.WriteLine("PASS vacant core, restored seat and idempotent registration, both reign calendars");
        }
        finally {WorldLaws.BanAiWar.Toggle(wasBanned);}
    }
}
