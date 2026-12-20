using System;

namespace Orbis.Flat
{
    // Address and approved end state of a policy-driven retrofit. Keeping
    // the occupied floors separate stops a two-storey shop turning into a
    // finished tower on the last tick or being levelled before work starts.
    public sealed class CityRenovation
    {
        public readonly long Permit, Job;
        public readonly int Start, Finish, From, To;
        public readonly CityBuildingKind Target;
        public readonly float Published;
        public CityRenovation(CityBuilding b,long permit,int worked,int start,int duration,CityBuildingKind target,int floors)
        {
            Permit=permit;Start=start;Finish=start+duration;
            Target=target;From=Math.Max(1,b.Storeys);To=Math.Max(1,floors);
            long x=(long)Math.Round(b.Centre.X*1000), y=(long)Math.Round(b.Centre.Y*1000);
            Job=unchecked((long)CityRng.Hash((ulong)permit^((ulong)target<<48)^((ulong)To<<32),x,y))|1;
            Published=Progress(worked);
        }
        public float Progress(double days)=>(float)Math.Clamp((days-Start)/(Finish-Start),0,1);

        // The construction mesh gets floors already in place, plus the
        // new courses. For a height reduction strip only the surplus.
        public int Floors(float completion)=>
            (int)Math.Round(From+(To-From)*Math.Clamp(completion,0,1));
        public int Section(float completion)=>completion>=.88f?9:8;
    }
}
