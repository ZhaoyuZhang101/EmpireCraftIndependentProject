using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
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
}
