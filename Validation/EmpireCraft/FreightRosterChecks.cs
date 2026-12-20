using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static void CheckFreightRosters()
    {
        var map=RoadMap("Duty register");
        var w=new EmpireWorld(map,907); w.Activate();
        var realm=RoadRealm(w,31,15,"西渡");
        var first=realm.Capital;
        var dock=WorldOps.FoundCity(w,map.Index(41,15),realm,"东浦");
        var second=WorldOps.FoundCity(w,map.Index(21,15),realm,"北津");
        var third=WorldOps.FoundCity(w,map.Index(51,15),realm,"南村");
        first.Population=second.Population=third.Population=dock.Population=270;
        var clan=WorldOps.NewClan(w,"沈");
        Person Crew(string name,int age,Sex sex=Sex.Male)=>WorldOps.Birth(w,name,sex,clan,dock,ageYears:age);
        var governor=Crew("方伯",45);
        dock.SetLeader(governor);
        var youth=Crew("童",12);
        var student=Crew("生",19);
        var away=Crew("离",26);
        var guest=Crew("客",25);
        guest.City=third;
        var sick=Crew("病",30); sick.Health=20;
        var carrier=Crew("秋",28,Sex.Female);
        w.AW3.Schools.Memberships[student.Id]=new AW3ScholarMembership{PersonId=student.Id,ActiveJourneyId=2};
        away.City=null;
        var st=FlatHarvestResources.Of(map).CityStock(dock.Id);
        st.Wood=160;
        OverlandDispatch Book(City recipient)=>OverlandEconomyDirector.TryCreateDemandDispatch(w,
            dock.Id,false,dock.Name,dock.Id,realm.Name,"Huaxia",recipient.Id,false,recipient.Name,recipient.Id,realm.Name,
            "Huaxia",18,freightOnly:true);
        int headcount=w.Living.Count;
        var a=Book(first);
        Check(a!=null && a.LeaderName==carrier.FullName(),"use the local adult with no office or journey, not the first adult in the world");
        Check(w.Lives.FreightDuty(carrier)==a && w.Lives.FreightCaptain(a)==carrier &&
            !w.Lives.IsPresent(carrier,dock) && w.Lives.InTransit(carrier) && !w.Lives.BeginAdventure(carrier) &&
            PersonRegister.Where(w,carrier).Contains(first.Name) && a.Manifest().Contains("领队 "+carrier.FullName()),
            "register, street and cargo should agree about the outbound journey");
        var hired=Book(second);
        Check(hired!=null && !string.IsNullOrEmpty(hired.LeaderName) && hired.LeaderName!=carrier.FullName() &&
            hired.CaptainId<0 && w.Lives.FreightCaptain(hired)==null && w.Living.Count==headcount &&
            w.Lives.FreightDuty(governor)==null && w.Lives.FreightDuty(student)==null && w.Lives.FreightDuty(sick)==null,
            "a busy carrier cannot be dispatched twice, and hiring adds no imaginary population");
        var twin=Crew("秋",33);
        var b=Book(third);
        Check(b!=null && a.LeaderName==b.LeaderName && a.CaptainId==carrier.Id && b.CaptainId==twin.Id,
            "even namesakes have separate assignments");
        w.AW3.Schools.Memberships.Remove(student.Id);
        void Step(OverlandDispatch d)=>OverlandEconomyDirector.TickDispatch(w,d,d.TravelDurationSeconds+1,1);
        Step(a);
        Check(a.Returning && PersonRegister.Where(w,carrier).Contains(first.Name+" → "+dock.Name) &&
            !w.Lives.IsPresent(carrier,dock),"return trip remains reserved until the physical arrival at home");
        for(int v=1;v<=19;v++)
        {
            var bytes=EmpireSave.Encode(w,v);
            var copy=EmpireSave.Decode(bytes,map);
            Check(BitConverter.ToInt32(bytes,4)==v && bytes.SequenceEqual(EmpireSave.Encode(copy,v)) &&
                copy.OverlandDispatches.All(t=>t.CaptainId<0) && !copy.Lives.InTransit(copy.People[carrier.Id]),
                $"v{v} unchanged; a written name is not sufficient evidence of an identity");
        }
        var saved=EmpireSave.Encode(w);
        var round=EmpireSave.Decode(saved,map);
        Check(BitConverter.ToInt32(saved,4)==20 && saved.SequenceEqual(EmpireSave.Encode(round)) &&
            round.Lives.FreightCaptain(round.OverlandDispatches[0])==round.People[carrier.Id] &&
            round.Lives.FreightCaptain(round.OverlandDispatches[2])==round.People[twin.Id] &&
            round.Lives.FreightCaptain(a)==null && round.Lives.FreightDuty(carrier)==null &&
            round.OverlandDispatches[1].CrewSeed==hired.CrewSeed && round.OverlandDispatches[1].LeaderName==hired.LeaderName,
            "v20 restores exact identity, phase, work reservation and hired appearance without cross-world links");
        // An unreleased city checkpoint wrote the crew table instead of
        // alliance months. It must be readable, and resave as v20.
        var preview=(byte[])saved.Clone();
        Array.Copy(BitConverter.GetBytes(19),0,preview,4,4);
        Check(w.Alliances.Count==0 && EmpireSave.Encode(EmpireSave.Decode(preview,map)).SequenceEqual(saved),
            "read an old v19 crew table without interpreting it as alliance dates");
        void Corrupt(int offset,byte[] replacement,string reason)
        {
            var bad=(byte[])saved.Clone();
            Array.Copy(replacement,0,bad,bad.Length-offset,replacement.Length);
            bool rejected=false;
            try{EmpireSave.Decode(bad,map);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"reject a forged freight assignment: "+reason);
        }
        Corrupt(4,BitConverter.GetBytes(-1),"missing actor");
        Corrupt(4,BitConverter.GetBytes(int.MaxValue),"unknown person");
        Corrupt(4,BitConverter.GetBytes(carrier.Id),"duplicate captain");
        Corrupt(4,BitConverter.GetBytes(youth.Id),"child");
        Corrupt(4,BitConverter.GetBytes(guest.Id),"another city");
        Corrupt(4,BitConverter.GetBytes(away.Id),"absent person");
        Corrupt(12,BitConverter.GetBytes(a.Id),"duplicate consignment");
        Corrupt(12,BitConverter.GetBytes(long.MaxValue),"unknown consignment");
        Corrupt(28,BitConverter.GetBytes(int.MaxValue),"excessive count");
        Step(a);
        Check(a.IsFinished && w.Lives.FreightDuty(carrier)==null && w.Lives.IsPresent(carrier,dock),
            "settling the journey sends its original captain back to the street");
        OverlandEconomyDirector.AbortForSiegeBlockade(w,b);
        Check(w.Lives.IsPresent(twin,dock) && w.Lives.FreightDuty(twin)==null &&
            BitConverter.ToInt32(EmpireSave.Encode(w),4)<20,"cancelled carrier released without upgrading to v20");
        Step(hired); Step(hired);
        var court=EmpireSave.Decode(saved,map);
        var ruler=court.People[carrier.Id];
        var mayor=court.People[twin.Id];
        WorldOps.SetRuler(court,court.Realms[0],ruler);
        mayor.City.SetLeader(mayor);
        Check(court.Lives.FreightDuty(ruler)==null && court.Lives.FreightDuty(mayor)==null &&
            court.Lives.IsPresent(ruler,ruler.City) && court.Lives.IsPresent(mayor,mayor.City) &&
            EmpireSave.Decode(EmpireSave.Encode(court),map).OverlandDispatches.All(d=>d.CaptainId<0),
            "an immediate appointment at court or town hall hands the existing consignment to a substitute");
        w=round;w.Activate();
        a=w.OverlandDispatches[0]; b=w.OverlandDispatches[2];
        var departed=w.People[carrier.Id];
        var reassigned=w.People[twin.Id];
        var rations=b.Payload.TotalUnits;
        var receipt=a.Manifest();
        WorldOps.Death(w,departed);
        reassigned.City=w.Cities[first.Id];
        Check(a.CaptainId<0 && b.CaptainId<0 && a.Manifest()!=receipt && !a.Manifest().Contains(departed.FullName()) &&
            w.Lives.FreightDuty(departed)==null && w.Lives.FreightDuty(reassigned)==null &&
            w.Lives.IsPresent(reassigned,w.Cities[first.Id]) && b.Payload.TotalUnits==rations &&
            w.OverlandDispatches.Count==3,"crew handover after death or transfer, cargo untouched");
        var replaced=EmpireSave.Decode(EmpireSave.Encode(w),map);
        Check(replaced.OverlandDispatches[0].Manifest()==a.Manifest() && replaced.OverlandDispatches[2].Manifest()==b.Manifest(),
            "replacement crew remains stable after another load");
        Step(a);Step(b);Step(b);
        Check(a.IsFinished && b.IsFinished && w.OverlandDispatches.Count==1,"substitutes complete both trips");
    }
}
