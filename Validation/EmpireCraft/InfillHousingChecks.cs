using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void InfillHousing()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var world=DistrictPlain(2);
        var city=world.Cities[0];
        int baseline=city.GetPopulationMaximum();
        double food=SkeletonRules.Capacity(world,city);
        double people=city.Population;
        Check(baseline==(int)food && city.InfillResidents()==0,"Uninspected streets gave unearned housing");
        city.AcceptHousing(54,10,76);
        Check(city.GetPopulationMaximum()==baseline+76 && city.InfillResidents()==76 &&
            city.InfillAddresses()==10 && city.HasHousingSurvey(54) && !city.HasHousingSurvey(55),
            "Completed municipal apartments must raise population capacity");
        city.AcceptHousing(54,10,76);
        Check(city.GetPopulationMaximum()==baseline+76 && city.Population==people &&
            food==SkeletonRules.Capacity(world,city),"Reinspection duplicated residents or created provisions");
        city.AcceptHousing(55,8,42);
        Check(city.GetPopulationMaximum()==baseline+42,"A superseded address book must be replaced, not summed");
        var bytes=EmpireSave.Encode(world);
        var loaded=EmpireSave.Decode(bytes,world.Map);
        Check(bytes.SequenceEqual(EmpireSave.Encode(loaded)),"Population register changed the save on load");
        loaded.Activate();
        var seat=loaded.Cities[0];
        Check(seat.GetPopulationMaximum()==baseline+42 && seat.HasHousingSurvey(55) && seat.InfillAddresses()==8,
            "A reload lost the additional dwelling register");
        seat.AcceptHousing(56,0,0);
        Check(seat.InfillResidents()==0 && seat.GetPopulationMaximum()==baseline,"No housing on a vacant plan");
        Console.WriteLine($"Housing: base={baseline}, apartments=+76, replaced=+42, reloaded, empty=+0. {checks} checks passed.");
    }
}
