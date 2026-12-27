using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        enum WatchDuty : byte { Gate, Patrol, Country, Wall, Storm, Battery }

        // Local feet are in metres. Neither the camera nor a draw/roster index
        // identifies a soldier. A new site, a casualty or a new posting must
        // never inherit a walk from the previous occupant of the same slot.
        struct GuardTrack
        {
            internal WatchDuty Duty;
            internal int File;
            internal Vector3 Station,Feet;
            internal float Yaw,Walk,Travel;
            internal bool Placed,Moving,InPassage;
            internal TownCrowdRoute Route;
            internal TownCrowdResident Crew;
        }

        Dictionary<(int,long,int,int),GuardTrack> previousWatch=new(),currentWatch=new();
        Dictionary<(WatchDuty,CityPoint,int),(int,long,int,int)> lastPosts=new(),newPosts=new();
        readonly HashSet<(int,long,int,int)> wasPosted=new();

        void BeginWatchFrame()
        {
            (previousWatch,currentWatch)=(currentWatch,previousWatch);
            currentWatch.Clear();
            (lastPosts,newPosts)=(newPosts,lastPosts);
            newPosts.Clear();
            wasPosted.Clear();
            foreach(var id in lastPosts.Values)wasPosted.Add(id);
        }

        void ClearWatchFrame()
        {
            previousWatch.Clear();currentWatch.Clear();
            lastPosts.Clear();newPosts.Clear();wasPosted.Clear();
        }

        // Keep each surviving shift in its surveyed place, even if an earlier
        // gate falls or a company leaves. Fill new duties from reserves first.
        // The accepted prefix is also the roll excluded from interior duty.
        TownSoldier ClaimWatch(WatchDuty job,CityPoint station,int file)
        {
            var key=(job,station,file);
            bool known=lastPosts.TryGetValue(key,out var prior);
            int best=-1;
            for(int n=nextGuard;n<duty.Count;n++)
            {
                var id=duty[n].Identity;
                if(known && id==prior){best=n;break;}
                if(best<0 && !wasPosted.Contains(id)){best=n;if(!known)break;}
            }
            // If every survivor already has a post, draw from the tail.
            // Taking the next file would displace the entire line in turn.
            if(best<0)best=duty.Count-1;
            var chosen=duty[best];
            duty[best]=duty[nextGuard];
            duty[nextGuard++]=chosen;
            newPosts[key]=chosen.Identity;
            return chosen;
        }

        readonly int[] stairFiles=new int[4],ladderFiles=new int[4];

        // Formations may be removed from the middle of the attacking roll.
        // Reserve survivors' original ladders before filling vacant lanes.
        void MatchWallFiles(List<TownSoldier> soldiers,int count,WatchDuty duty,Vector3 station,int[] files,int width)
        {
            System.Array.Fill(files,-1);
            int used=0;
            for(int i=0;i<count;i++)
                if(previousWatch.TryGetValue(soldiers[i].Identity,out var old) &&
                    old.Duty==duty && old.Station==station && old.File<width && files[old.File]<0)
                {
                    files[old.File]=i;
                    used|=1<<i;
                }
            int free=0;
            for(int i=0;i<count;i++)
            {
                if((used&(1<<i))!=0)continue;
                while(files[free]>=0)free++;
                files[free]=i;
            }
        }

        GuardTrack WatchTrack(TownSoldier member,WatchDuty job,Vector3 station)
        {
            if(previousWatch.TryGetValue(member.Identity,out var track) &&
                track.Duty==job && track.Station==station)return track;
            return new GuardTrack{Duty=job,Station=station,Walk=(member.Uniform%53)/53f};
        }

        const float GuardTurnRate=360f,GuardStride=1.16f;
        static float WatchYaw(Vector3 direction)=>Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;

        Matrix4x4 PlaceWatch(TownSoldier member,ref GuardTrack track,Vector3 feet,Vector3 facing,float speed,float pitch=0)
        {
            float yaw=WatchYaw(facing);
            if(track.Placed)
            {
                feet=Vector3.MoveTowards(track.Feet,feet,streetDelta*speed);
                yaw=Mathf.MoveTowardsAngle(track.Yaw,yaw,streetDelta*GuardTurnRate);
                float step=Vector3.Distance(feet,track.Feet);
                if(streetDelta>0)track.Moving=step>.00001f;
                // The street walk atlas advances one full cycle per 1.16 m.
                // Do not restart a stride on each tactical timer wrap.
                track.Walk=Mathf.Repeat(track.Walk+step/GuardStride,1);
            }
            track.Placed=true;
            track.Feet=feet;
            track.Yaw=yaw;
            currentWatch[member.Identity]=track;
            return Matrix4x4.TRS(feet,Quaternion.Euler(pitch,yaw,0),Vector3.one);
        }

        // A QA-only observer samples the same matrices used by picking and art.
        partial void ObserveWatch();
    }
}
