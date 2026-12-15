using UnityEngine;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Only a handful of nearby, pre-cleared pockets are active. Continuous
        // flight state follows the survey key even if the query order changes.
        const int BirdSpots=4;
        struct Roost
        {
            internal Vector3 Centre;
            internal Quaternion Axis;
            internal uint Seed;
            internal float Radius,Distance;
            internal bool Stall,Water;
            internal CityPlazaFlight Motion;
        }
        Roost[] roosts=new Roost[BirdSpots],lastRoosts=new Roost[BirdSpots];
        int roostCount,previousRoostCount;
        internal int PigeonsDrawn {get;private set;}
        internal int PigeonsFlying {get;private set;}
        internal int FlockStartles {get;private set;}
        internal float FlockDistance {get;private set;}
        internal int FlockObserver {get;private set;}
        internal Vector3 FeedingSquare {get;private set;}

        void BeginFlocks()
        {
            (roosts,lastRoosts)=(lastRoosts,roosts);
            previousRoostCount=roostCount;
            roostCount=PigeonsDrawn=PigeonsFlying=0;
            FlockDistance=float.PositiveInfinity;
            FlockObserver=-1;
        }
        void ClearFlocks()
        {
            roostCount=previousRoostCount=FlockStartles=0;
        }

        void AddRoost(Vector3 centre,Quaternion q,uint seed,float radius,bool water,bool stall,bool cafe)
        {
            if(cafe || radius<.928f || !frame.Visible(centre,1.6f))return;
            float distance=(centre-frame.Centre).sqrMagnitude;
            var flight=default(CityPlazaFlight);
            for(int i=0;i<previousRoostCount;i++)
            {
                ref var old=ref lastRoosts[i];
                if(old.Seed!=seed || (old.Centre-centre).sqrMagnitude>.015f)continue;
                flight=old.Motion;
                // Do not replace an airborne flock when looking a few metres off-centre.
                if(flight.Height>.05f)distance-=650;
                break;
            }
            int j=roostCount;
            while(j>0 && roosts[j-1].Distance>distance)
            {
                if(j<BirdSpots)roosts[j]=roosts[j-1];
                j--;
            }
            if(j==BirdSpots)return;
            roosts[j]=new Roost
            {
                Centre=centre,Axis=q,Seed=seed,Radius=radius,Stall=stall,Water=water,
                Distance=distance,Motion=flight
            };
            roostCount=Mathf.Min(BirdSpots,roostCount+1);
        }

        void DrawFlocks()
        {
            if(roostCount==0)return;
            bool daylight=solarMinute>=345 && solarMinute<1134 && plaza.Exposed;
            int seen=-1;
            float alarmDistance=5.35f;
            for(int i=0;i<roostCount;i++)
            {
                ref var r=ref roosts[i];
                var focus=r.Centre+r.Axis*new Vector3(0,0,r.Stall?1.24f:r.Water?1.17f:.738f);
                bool alarm=false;
                // Standing customers, indoor actors and the floor above do
                // not frighten birds. Only a visible, moving footfall counts.
                if(daylight && WalkersDrawn>0)
                {
                    for(int j=0;j<residents.Count;j++)
                    {
                        var p=residents[j];
                        if(!p.Drawn || p.AtCourt || p.Motion!=TownStreetMotion.Walk || Mathf.Abs(p.Feet.y-focus.y)>.67f)continue;
                        float d=(p.Feet-focus).sqrMagnitude;
                        if(d<FlockDistance*FlockDistance)
                        {
                            FlockDistance=Mathf.Sqrt(d);
                            seen=j;
                            FeedingSquare=focus;
                        }
                        if(d<alarmDistance*alarmDistance)alarm=true;
                    }
                }
                if(r.Motion.Advance(streetDelta,alarm,daylight))FlockStartles++;
                if(!r.Motion.Present)continue;
                int count=r.Stall||r.Water?4:3;
                for(int k=0;k<count;k++)Pigeon(r,k,count);
#if UNITY_EDITOR
                StreetLifePoint(PlazaPart.Pigeon,focus,r.Axis,r.Seed,r.Motion.Height);
#endif
            }
            FlockObserver=seen;
        }

        void Pigeon(in Roost roost,int index,int count)
        {
            float scale=.97f+.059f*((roost.Seed+(uint)index)%3);
            float phase=(roost.Seed&31)+index*2.629f;
            float t=streetTime, lift=roost.Motion.Height;
            float climb=Mathf.Clamp01(lift*(1+index*.043f)-index*.043f);
            float radius=roost.Radius*1.415f-.408f;
            float u=index/(float)(count-1)-.5f;
            float angle=roost.Motion.Angle+index*Mathf.PI*2/count;
            float swing=CityPlazaClock.Smooth((climb-(roost.Stall?.567f:.309f))/.426f);
            var floor=roost.Stall ? new Vector3(1.916f*u,0,1.236f) :
                roost.Water?new Vector3(Mathf.Sin(u*2.487f),0,Mathf.Cos(u*2.487f))*1.158f:
                new Vector3(u*1.495f,0,.736f);
            floor+=new Vector3(.064f*Mathf.Sin(t*1.71f+phase),0,.059f*Mathf.Sin(t*1.13f+phase));
            var orbit=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*radius;
            var pos=Vector3.Lerp(floor,orbit,swing);
            pos.y=.025f+climb*((roost.Stall?4.69f:3.51f)+.196f*index+.18f*Mathf.Sin(t*2.26f+phase));
            pos.y+=roost.Motion.Departure*9f;
            var world=roost.Centre+roost.Axis*pos;
            if(!frame.Visible(world,.54f))return;
            int dye=(roost.Seed+index)%4==0?1:0;
            var size=Vector3.one*scale;
            bool detail=frame.PixelsPerMetre>=27;
            if(climb<=.024f)
            {
                float peck=Mathf.Max(0,Mathf.Sin(t*5.427f+phase));
                float yaw=phase*80+Mathf.Sin(t*.85f+phase)*37;
                var rest=roost.Axis*Quaternion.Euler(peck*27,yaw,0);
                Enqueue(PlazaModel(PlazaPart.Pigeon,0,dye,detail),Matrix4x4.TRS(world,rest,size));
            }
            else
            {
                float bank=17+Mathf.Sin(t*2.28f+phase)*9;
                float pitch=-38*(1-swing)+7*swing;
                var body=Quaternion.Euler(pitch,0,bank);
                var q=roost.Axis*Quaternion.Euler(0,90+angle*Mathf.Rad2Deg,0)*body;
                var m=Matrix4x4.TRS(world,q,size);
                Enqueue(PlazaModel(PlazaPart.Flight,0,dye,detail),m);
                float flap=11+Mathf.Sin(t*31.72f+phase)*(49-22*swing);
                for(int s=-1;s<=1;s+=2)
                {
                    var wing=Matrix4x4.TRS(new Vector3(.035f*s,.142f,.017f),Quaternion.Euler(0,0,s*flap),Vector3.one);
                    Enqueue(PlazaModel(PlazaPart.Wing,0,dye+(s<0?2:0)),m*wing);
                }
                PigeonsFlying++;
            }
            PigeonsDrawn++;
        }
    }
}
