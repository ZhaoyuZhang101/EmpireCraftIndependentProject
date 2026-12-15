using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Reserve room on long thoroughfares without emptying a short market
        // lane. Round-robin within each weight keeps the first (night) shift
        // spread out too. Runs only when the census or the A* window changes.
        readonly int[] streetSlots = new int[TownCrowdPopulation.Capacity];
        readonly int[] streetRank = new int[TownCrowdPopulation.Capacity];
        readonly int[] walkingSlots = new int[CityStreetPaths.MaxRoutes];
        readonly float[] cadence = new float[CityStreetPaths.MaxRoutes];

        void AllocateWalks(int count)
        {
            int n=routes.Routes.Count;
            routes.WalkingCapacity(cadence);
            for (int i=0;i<n;i++)
            {
                walkingSlots[i]=0;
                var path=routes.Routes[i];
                float weight=path.HasPassingRoom ? Mathf.Clamp(cadence[i],5f,137f)
                                                 : Mathf.Clamp(path.Length,46f,137f);
                cadence[i]=1f/weight;
            }
            for (int slot=0;slot<count;slot++)
            {
                float best=float.MaxValue;
                int next=0;
                for (int i=0;i<n;i++)
                {
                    float score=(walkingSlots[i]+.5f)*cadence[i];
                    if (score>=best) continue;
                    next=i;
                    best=score;
                }
                streetSlots[slot]=next;
                streetRank[slot]=walkingSlots[next]++;
            }
        }

        // A fixed hash of neighbouring metres, also used by approaching buses.
        // No colliders, physics objects, per-frame lists or per-person paths.
        struct Pedestrian
        {
            internal Vector2 Point, Direction;
            internal int Next;
            internal float Travel;
            internal bool CanQueue, Walking, InView, Crossing, Held;
        }
        readonly int[] sidewalkBins=new int[1024];
        readonly Pedestrian[] walkers=new Pedestrian[TownCrowdPopulation.Capacity];
        static int Bin(float d)=>Mathf.FloorToInt(d*.5f);
        static int HashBin(int x,int y)=>unchecked((x*73856093 ^ y*19349663)&1023);
        void ClearWalkers()=>Array.Clear(sidewalkBins,0,sidewalkBins.Length);

        void RememberWalker(int i,TownCrowdResident r,Vector2 dir,float travel,bool crossing,bool rest)
        {
            int bin=HashBin(Bin(r.Position.x),Bin(r.Position.y));
            walkers[i]=new Pedestrian
            {
                Point=r.Position, Direction=dir, Travel=travel, Next=sidewalkBins[bin], Crossing=crossing,
                CanQueue=!rest && r.Companion==null,
                Walking=r.Motion==TownStreetMotion.Walk
            };
            sidewalkBins[bin]=i+1;
        }

        // Keep pace within the same stream, leaving scripted meetings alone.
        // On a zebra separate close pairs without stopping either walker.
        void QueueOnStreet()
        {
            if (streetDelta<=0) return;
            for (int bin=0;bin<sidewalkBins.Length;bin++)
            for (int i=sidewalkBins[bin]-1;i>=0;i=walkers[i].Next-1)
            {
                ref var me=ref walkers[i];
                if (!me.CanQueue) continue;
                int x=Bin(me.Point.x),y=Bin(me.Point.y);
                float gap=1f;
                bool stopped=false;
                for (int v=y-1;v<=y+1;v++)
                for (int u=x-1;u<=x+1;u++)
                for (int j=sidewalkBins[HashBin(u,v)]-1;j>=0;j=walkers[j].Next-1)
                {
                    if (j==i) continue;
                    ref var other=ref walkers[j];
                    var d=other.Point-me.Point;
                    if (d.sqrMagnitude>1.21f || (!other.Walking && !other.CanQueue) ||
                        Vector2.Dot(me.Direction,other.Direction)<.73f) continue;
                    // Project onto the same axis for both walkers. Otherwise
                    // two approaches to one pavement can each see a leader.
                    float ahead=Vector2.Dot(d,me.Direction+other.Direction)*.5f;
                    float lateral=d.x*me.Direction.y-d.y*me.Direction.x;
                    // Walkers arriving abreast at a merge cannot both be
                    // first. Break a sub-centimetre tie by stable census slot.
                    if ((ahead>.01f || ahead>=-.01f && j<i) && ahead<gap && Mathf.Abs(lateral)<.385f)
                    {
                        gap=Mathf.Max(0,ahead);
                        stopped=!other.Walking;
                    }
                }
                if (gap<1f)
                {
                    float delay=Mathf.Clamp01((1f-gap)*2f)*.95f;
                    if (me.Crossing)
                    {
                        float pace=Mathf.Lerp(.54f,.72f,Mathf.InverseLerp(.25f,.50f,gap));
                        delay=Mathf.Min(delay,Mathf.Max(0,1-pace/residents[i].Stride));
                    }
                    // A kerb queue must come to rest instead of creeping into
                    // the front person. Never propagate that pause into a zebra.
                    else if (stopped && gap<.7f) { me.Held=true; delay=1f; }
                    residents[i].TrafficWait+=streetDelta*delay;
                }
            }
        }

        bool PedestrianAhead(Vector2 at,Vector2 dir,float front,float halfWidth)
        {
            // Visit only buckets touched by the forward half of this vehicle.
            float x=dir.x*front,y=dir.y*front,dx=Mathf.Abs(dir.y)*halfWidth,dy=Mathf.Abs(dir.x)*halfWidth;
            int l=Bin(at.x+Mathf.Min(0,x)-dx),r=Bin(at.x+Mathf.Max(0,x)+dx);
            int b=Bin(at.y+Mathf.Min(0,y)-dy),t=Bin(at.y+Mathf.Max(0,y)+dy);
            for (int j=b;j<=t;j++)
            for (int i=l;i<=r;i++)
            for (int k=sidewalkBins[HashBin(i,j)]-1;k>=0;k=walkers[k].Next-1)
            {
                ref var person=ref walkers[k];
                if (!person.Walking || !person.InView) continue;
                var delta=person.Point-at;
                float d=Vector2.Dot(delta,dir);
                if (d>0 && d<front && Mathf.Abs(delta.x*dir.y-delta.y*dir.x)<halfWidth) return true;
            }
            return false;
        }
    }
}
