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
            for (int i=0;i<n;i++)
            {
                walkingSlots[i]=0;
                cadence[i]=1f/Mathf.Clamp(routes.Routes[i].Length,46f,137f);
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
            internal bool CanQueue, Walking, InView;
        }
        readonly int[] sidewalkBins=new int[1024];
        readonly Pedestrian[] walkers=new Pedestrian[TownCrowdPopulation.Capacity];
        static int Bin(float d)=>Mathf.FloorToInt(d*.5f);
        static int HashBin(int x,int y)=>unchecked((x*73856093 ^ y*19349663)&1023);
        void ClearWalkers()=>Array.Clear(sidewalkBins,0,sidewalkBins.Length);

        void RememberWalker(int i,TownCrowdResident r,Vector2 dir,bool waiting)
        {
            int bin=HashBin(Bin(r.Position.x),Bin(r.Position.y));
            walkers[i]=new Pedestrian
            {
                Point=r.Position, Direction=dir, Next=sidewalkBins[bin], CanQueue=waiting,
                Walking=r.Motion==TownStreetMotion.Walk
            };
            sidewalkBins[bin]=i+1;
        }

        // Slow down behind a walker in the same file. Do not detain people
        // on a zebra, across an opposing stream, or at a scripted rendezvous.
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
                for (int v=y-1;v<=y+1;v++)
                for (int u=x-1;u<=x+1;u++)
                for (int j=sidewalkBins[HashBin(u,v)]-1;j>=0;j=walkers[j].Next-1)
                {
                    if (j==i) continue;
                    ref var other=ref walkers[j];
                    var d=other.Point-me.Point;
                    if (d.sqrMagnitude>1.21f || !other.Walking || Vector2.Dot(me.Direction,other.Direction)<.73f) continue;
                    float ahead=Vector2.Dot(d,me.Direction);
                    float lateral=d.x*me.Direction.y-d.y*me.Direction.x;
                    if (ahead>.01f && ahead<gap && Mathf.Abs(lateral)<.385f)
                        gap=ahead;
                }
                if (gap<1f)
                    residents[i].TrafficWait+=streetDelta*Mathf.Clamp01((1f-gap)*2f)*.95f;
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
