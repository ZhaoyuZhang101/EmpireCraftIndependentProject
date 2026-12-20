using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        struct PatioSeat
        {
            internal Vector3 Foot;
            internal Quaternion Facing;
            internal int Side, Slot;
            internal uint Key;
            internal TownCrowdResident Person;
            internal float Distance;
        }
        const int Seats=6;
        PatioSeat[] patrons=new PatioSeat[Seats],previousPatrons=new PatioSeat[Seats];
        int requests;
        internal int PatronsDrawn {get;private set;}

        void ClearPatrons(bool release)
        {
            for(int i=0;i<requests;i++)
            {
                var r=patrons[i].Person;
                if(r==null)continue;
                r.AtCourt=false;
                r.RainDoor(1);
                r.Drawn=false;
            }
            (patrons,previousPatrons)=(previousPatrons,patrons);
            System.Array.Clear(patrons,0,Seats);
            if(release)System.Array.Clear(previousPatrons,0,Seats);
            requests=PatronsDrawn=0;
        }

        void AddPatio(Vector3 point,Quaternion rotation,uint key,bool cafe)
        {
            if(Town==null || Town.UnderSiegeBlockade || OpenRoom!=null || closingRoom!=null || actors==null)return;
            float distance=(point-frame.Centre).sqrMagnitude;
            for(int side=cafe?-1:0;side<=1;side+=2)
            {
                var at=point+rotation*(side==0?new Vector3(0,0,-.293f):new Vector3(side*.912f,0,0));
                if(!frame.Visible(at,1.34f))continue;
                int index=requests;
                while(index>0 && patrons[index-1].Distance>distance)
                {
                    if(index<Seats)patrons[index]=patrons[index-1];
                    index--;
                }
                if(index>=Seats)continue;
                patrons[index]=new PatioSeat{ Foot=at,Facing=rotation*Quaternion.Euler(0,-side*90,0),
                    Side=side,Key=key,Distance=distance };
                requests=Mathf.Min(requests+1,Seats);
            }
        }

        // Reserve the same anonymous off-camera adult until the table is put
        // away, using the same single-owner flag as the hall and the household.
        // A family member walking with a child or carrying goods cannot be taken.
        void ReservePatrons()
        {
            if(requests==0 || residents.Count==0 || actors==null || Town==null || commuters)return;
            bool Available(TownCrowdResident r) => r!=null && !r.AtCourt && !r.Drawn && r.AtWork==null &&
                !r.Carrying && r.Record==null && r.AgeClass==0 && r.Age>=18 && !r.IsRoyal &&
                r.Companion==null && r!=RoomResident && r!=Keeper;
            for(int i=0;i<requests;i++)
            {
                ref var seat=ref patrons[i];
                int slot=-1;
                for(int j=0;j<Seats;j++)
                {
                    ref var before=ref previousPatrons[j];
                    if(before.Key!=seat.Key || before.Side!=seat.Side || !Available(before.Person) ||
                        (uint)before.Slot>=(uint)residents.Count || residents[before.Slot]!=before.Person)continue;
                    slot=before.Slot;
                    break;
                }
                if(slot<0)
                {
                    int start=(int)((seat.Key+497u*(uint)(1+seat.Side))%(uint)residents.Count);
                    for(int j=0;j<residents.Count;j++)
                    {
                        int index=(start+j)%residents.Count;
                        var person=residents[index];
                        if(!Available(person))continue;
                        if(slot<0)slot=index;
                        if(seat.Side==0 ? person.Profession==TownProfession.Merchant:person.Profession==TownProfession.Commoner)
                        { slot=index;break; }
                    }
                }
                if(slot<0)continue;
                seat.Slot=slot;
                seat.Person=residents[slot];
                seat.Person.AtCourt=true;
            }
        }

        void DrawPatrons()
        {
            if(requests==0 || actors==null || Town==null)return;
            int free=DrawBudget-Indoors-InteriorCommuters;
            for(int i=0;i<requests && PatronsDrawn<free;i++)
            {
                ref var s=ref patrons[i];
                var r=s.Person;
                if(r==null || r.Drawn || r.AtWork!=null || r==Keeper)continue;
                bool sit=s.Side!=0;
                var foot=s.Foot;
                if(sit)foot-=s.Facing*new Vector3(0,0,LabourPose.SeatOffset.z);
                float beat=streetTime+(s.Key&7)+.827f*s.Side;
                var job=sit ? s.Side<0?LabourCycle.SitMeal:LabourCycle.SitRest:LabourCycle.Sort;
                r.Feet=foot;
                r.Head=foot+s.Facing*(Vector3.up*1.68f+(sit?LabourPose.SeatOffset:Vector3.zero));
                r.Motion=sit?TownStreetMotion.Idle:TownStreetMotion.Work;
                r.Drawn=true;
                r.AtNight=Town.IsNight;
                var model=Matrix4x4.TRS(foot,s.Facing,Vector3.one);
                actors.Add(r,s.Slot,model,beat,job);
                if(!sit)Enqueue(InteriorProp(CityInteriorPart.Apron),model*LabourPose.Attachment(r.Pose,18));
                PatronsDrawn++;
            }
        }

        string PatronDuty(TownCrowdResident r)
        {
            if(r!=null && r.AtCourt)for(int i=0;i<requests;i++)
                if(patrons[i].Person==r)return patrons[i].Side==0?"摊位 · 整理果蔬":
                    plan.Era>=4?"街边咖啡座 · 小憩":"街边茶棚 · 喝茶";
            return LeisureActivity(r);
        }
    }
}
