using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int HerdDrawn {get;private set;}
        internal int HerdSpecies {get;private set;}
        internal int HerdParts {get;private set;}
        internal int Sleepers {get;private set;}
        internal Vector4 HerdPose {get;private set;}
        internal bool HasFold {get;private set;}
        internal Vector2 FoldCentre {get;private set;}
        internal int FoldProbes {get;private set;}

        const int MaxFoldProbes=320;
        const float FoldRadius=9.13f;
        int foldRoads;
        internal TownCrowdResident Keeper {get;private set;}
        internal bool Drinking {get;private set;}

        // The feed rack and trough sit on the same dry strip at the rear of
        // the enclosure. The keeper walks it at the authored Han stride.
        float FoldClock=>Mathf.Repeat(streetTime,24.8f);
        void AttendFold()
        {
            if(HerdDrawn==0 || !HasFold || Town.IsNight || Town.UnderSiegeBlockade ||
               WalkersDrawn+LabourersDrawn+PortersDrawn+DriversDrawn>=actors.Limit)return;
            int slot=-1;
            for(int i=0;i<residents.Count;i++)
            {
                var candidate=residents[i];
                if(!candidate.RainGearPref.HandsFree || candidate.AtWork!=null || candidate.AtCourt || candidate==RoomResident ||
                   candidate.Record!=null || candidate.Companion!=null || candidate.AgeClass!=0 ||
                   candidate.Age<18 || candidate.Age>65)continue;
                if(slot<0)slot=i;
                if(candidate.Profession==TownProfession.Farmer) { slot=i;break; }
            }
            if(slot<0)return;
            // Two bundles at the hayrack, then two pailfuls by the trough.
            // Stock and winter feed belong to CityLivestock.Settle; the
            // observer never consumes a second ration or creates a new citizen.
            float t=FoldClock;
            var action=t<5.2f?LabourCycle.Fodder:t>=11.8f && t<18.2f?LabourCycle.Water:LabourCycle.None;
            float x=t<5.2f?-3.55f:t<11.8f?Mathf.Lerp(-3.55f,3.61f,(t-5.2f)/6.6f)
                :t<18.2f?3.61f:Mathf.Lerp(3.61f,-3.55f,(t-18.2f)/6.6f);
            float yaw=t<5.2f?-90:90;
            if(t>=4.9f && t<5.5f)yaw=Mathf.SmoothStep(-90,90,(t-4.9f)/.6f);
            if(t>=17.9f)yaw=Mathf.SmoothStep(90,-90,(t-17.9f)/.6f);
            var at=FoldCentre+new Vector2(x,4.563f);
            var feet=new Vector3(at.x,.047f,at.y);
            if(!frame.Visible(feet,2.2f))return;
            var r=Keeper=residents[slot];
            r.Drawn=true;
            r.AtNight=r.InNightMarket=r.Carrying=false;
            r.Motion=action==LabourCycle.None ? TownStreetMotion.Walk : TownStreetMotion.Work;
            r.Position=at; r.Feet=feet; r.Head=feet+Vector3.up*1.68f;
            r.Assignment=action;
            float beat=t<5.2f?t:t-11.8f;
            var model=Matrix4x4.TRS(feet,Quaternion.Euler(0,yaw,0),Vector3.one);
            actors.Add(r,slot,model,action==LabourCycle.None?streetTime:beat,action);
            WalkersDrawn++;
        }
        internal bool FoldSurveyDone => HasFold || FoldProbes>=MaxFoldProbes;

        void ClearFold()
        {
            Keeper=null;
            if(HasFold)RootRevision++;
            HasFold=false;
            FoldProbes=0;
            foldRoads=0;
            HerdDrawn=Sleepers=HerdParts=HerdSpecies=0;
        }

        bool InFold(Vector2 pos,float radius) => HasFold &&
            Mathf.Abs(pos.x-FoldCentre.x)<6.92f+radius && Mathf.Abs(pos.y-FoldCentre.y)<5.61f+radius;

        void SurveyFold(CityStreetAccess access)
        {
            // Search the edge of the worked land in short bounded batches.
            // Never place a pen across a street, a parcel or the river.
            float range=Mathf.Clamp((float)access.Reach*.6f,28,183);
            int stop=Mathf.Min(MaxFoldProbes,FoldProbes+7);
            while(FoldProbes<stop)
            {
                int n=FoldProbes++;
                float a=n*2.3999632f+site.Key*.784f;
                float d=n<64?20+Mathf.Sqrt(n)*7:Mathf.Lerp(38,range,(n-64)/256f);
                var centre=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*d;
                if(!FarmSpace(centre,FoldRadius,access))continue;
                HasFold=true;
                FoldCentre=centre;
                RootRevision++;
                foldRoads=trees?.CourtyardRoadVersion??0;
                break;
            }
        }

        // Keep the two smaller fowl near the feed store, and reserve turning
        // clearance at the manger, the drinking trough and the gate.
        static readonly Vector2[] runs={
            new(-3.38f,-2.31f),new(1.33f,-3.14f),new(-5.78f,2.86f),
            new(-4.72f,3.47f),new(-1.07f,.73f),new(4.38f,-.86f),
            new(-3.41f,1.78f),new(1.42f,2.48f),new(3.68f,-3.61f)
        };
        void DrawFold()
        {
            HerdDrawn=HerdParts=HerdSpecies=Sleepers=0;
            Drinking=false;
            Keeper=null;
            if(Town==null || site.Village || site.City==null || frame.PixelsPerMetre<3.2f)return;
            int live=CityLivestock.Head(site.City);
            if(live<=0) { if(HasFold)ClearFold(); return; }
            if(Roads?.StreetMaps?.Access(site.Key) is not { Pioneer:false } access)return;
            int version=trees?.CourtyardRoadVersion??0;
            if(HasFold && version!=foldRoads)
            {
                if(trees!=null && trees.CourtyardOnRoad(site.Offset(FoldCentre),FoldRadius*site.Scale))ClearFold();
                foldRoads=version;
            }
            if(!FoldSurveyDone)SurveyFold(access);
            if(!HasFold)return;
            Vector3 baseAt=new Vector3(FoldCentre.x,.042f,FoldCentre.y);
            if(!frame.Visible(baseAt,FoldRadius+1))return;
            Enqueue(TownArchitecture.StockModel(FarmAnimal.Cattle,StockPart.Fold),Matrix4x4.Translate(baseAt));
            int kinds=0;
            // A bounded sample of the persisted head count. Neither a distant
            // settlement nor its rural children draw another copy of the herd.
            for(int i=0;i<Mathf.Min(live,9);i++)
            {
                var animal=CityLivestock.Kind(site.City,i);
                bool hen=animal==FarmAnimal.Hen;
                float size=TownArchitecture.Withers(animal)*(i>=7?.75f:1);
                var origin=baseAt+new Vector3(runs[i].x,0,runs[i].y);
                if(!frame.Visible(origin,i==7?6.7f:2.7f))continue;
                bool asleep=Town.IsNight;
                float seed=i*2.1691f+site.Key*.6083f;
                float phase=asleep?seed:streetTime*(hen?1.82f:.613f+.1f*Mathf.Sin(seed))+seed;
                float swing=Mathf.Sin(phase);
                float forward=Mathf.Cos(phase);
                float move=asleep?0:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.21f,.83f,Mathf.Abs(forward)));
                float gait=hen?phase*8f:phase*10;
                float step=move*Mathf.Sin(gait);
                float bearing=i==5?23:i==4?139:i==0?-38:i*57+46;
                float yaw=asleep?bearing:bearing+Mathf.Atan2(forward,.44f*Mathf.Cos(2*phase))*Mathf.Rad2Deg;
                var feet=asleep?origin:origin+Quaternion.Euler(0,bearing,0)*new Vector3(.56f*swing,0,.123f*Mathf.Sin(2*phase));
                float drink=0, dip=0;
                if(i==7 && !asleep)
                {
                    // The young stock reaches water from the south. The
                    // attendant works from the west, outside its approach.
                    float t=FoldClock;
                    float go=Mathf.SmoothStep(0,1,Mathf.InverseLerp(6.1f,12.1f,t));
                    float back=Mathf.SmoothStep(0,1,Mathf.InverseLerp(17.1f,23.1f,t));
                    float path=go-back;
                    var stand=TownArchitecture.DrinkingStand(animal,size,out dip);
                    var to=baseAt+stand;
                    // Approach parallel to the rail and curve north only on
                    // the last stretch. Stay behind the lip while turning.
                    float turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1f,path));
                    float approach=Mathf.Atan2(to.x-origin.x,to.z-origin.z-.45f)*Mathf.Rad2Deg;
                    feet=Vector3.Lerp(feet,to-Vector3.forward*.45f,path)+Vector3.forward*(turn*.45f);
                    float visit=Mathf.SmoothStep(0,1,Mathf.InverseLerp(11.6f,13.2f,t))*
                        (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(16.2f,17.4f,t)));
                    float direction=t<14f ? approach : approach-180f;
                    float travel=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.15f,path));
                    yaw=Mathf.LerpAngle(yaw,direction*(1-turn),travel);
                    float stride=Mathf.Clamp01((1-path)*9);
                    step=Mathf.Lerp(step,Mathf.Sin(t*6.29f)*stride,travel)*(1-visit);
                    move=Mathf.Max(move,travel);
                    drink=visit;
                    Drinking=visit>.85f;
                }
                float lower=asleep?-.56f:Mathf.Abs(step)*.018f;
                if(hen)lower*=.56f;
                var frameAt=Matrix4x4.TRS(feet+Vector3.up*lower*size,Quaternion.Euler(0,yaw,0),Vector3.one*size);
                if((kinds&(1<<(int)animal))==0){kinds|=1<<(int)animal;HerdSpecies++;}
                HerdDrawn++;
                if(asleep)Sleepers++;
                if(!asleep && frame.PixelsPerMetre<11)
                {
                    Enqueue(TownArchitecture.StockModel(animal,StockPart.Distant),frameAt);
                    HerdParts++;
                    continue;
                }
                void Bone(StockPart part,Matrix4x4 m)
                {
                    Enqueue(TownArchitecture.StockModel(animal,part),m);
                    HerdParts++;
                }
                Bone(StockPart.Torso,frameAt);
                // Flexible neck, independent jaw-height/ear and tail clocks.
                float peck=hen?Mathf.Sin(gait*2):Mathf.Sin(streetTime*2.66f+seed);
                float nod=asleep?18:Mathf.Lerp(hen?61:56,2,move)+(1-move)*peck*(hen?19:4);
                if(drink>0)nod=Mathf.Lerp(nod,dip+peck*1.1f,drink);
                if(asleep && hen)nod=2;
                var neck=frameAt*Matrix4x4.TRS(TownArchitecture.FarmPivot(animal,StockPart.Head),
                    Quaternion.Euler(nod,asleep?(hen?131:51):Mathf.Sin(phase*1.538f)*10*(1-drink),0),Vector3.one);
                Bone(StockPart.Head,neck);
                float twitch=Mathf.Max(0,Mathf.Sin(phase*3.33f)-.71f)*62;
                Bone(StockPart.Ears,neck*Matrix4x4.TRS(TownArchitecture.FarmPivot(animal,StockPart.Ears),
                    Quaternion.Euler(asleep?-22:twitch,0,0),Vector3.one));
                float wag=asleep?4:Mathf.Sin(streetTime*3.4f+seed)*27;
                Bone(StockPart.Tail,frameAt*Matrix4x4.TRS(TownArchitecture.FarmPivot(animal,StockPart.Tail),
                    Quaternion.Euler(asleep?51:0,hen?wag:0,hen?0:wag),Vector3.one));
                for(int leg=hen?2:0;leg<4;leg++)
                {
                    var part=leg<2?StockPart.Fore:StockPart.Hind;
                    int sign=(leg&1)*2-1;
                    float stride=leg<2?step:-step;
                    var pivot=TownArchitecture.FarmPivot(animal,part,sign);
                    if(asleep)
                    {
                        pivot.y-=hen?.09f:.17f;
                        pivot.x*=1.14f;
                    }
                    float bend=asleep?(leg<2?-83:83):(hen?24:10)*sign*stride;
                    Bone(part,frameAt*Matrix4x4.TRS(pivot,Quaternion.Euler(bend,0,0),Vector3.one));
                }
                if(i==0)HerdPose=new Vector4(phase,step,nod,wag);
            }
        }
    }
}
