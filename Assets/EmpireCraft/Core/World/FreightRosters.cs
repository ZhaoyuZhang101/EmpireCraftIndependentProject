using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed partial class OverlandDispatch
    {
        // A name in a pre-v19 receipt is never interpreted as an actor id.
        public int CaptainId { get; internal set; }=-1;
        public uint CrewSeed=>FMath.Hash(unchecked((uint)Id^((uint)(Id>>32)*0x45d9f3bu)^
            ((uint)FromSiteKey*0x9e3779b9u)^0xb87ea5f1u));
        public bool CrewFemale=>(CrewSeed&1)!=0;

        internal void SetCaptain(int id,string name)
        {
            CaptainId=id;
            LeaderName=name;
            manifest=null;
        }

        internal void Hire(EmpireWorld w)
        {
            // Local unregistered labour uses the same name lists and order as
            // pedestrians. The signed name survives a change of calendar month.
            int key=unchecked((int)CrewSeed);
            string family=CultureFamily;
            string surname=Names.Surname(w,key,family);
            string given=Names.Given(w,CrewFemale?Sex.Female:Sex.Male,key,family);
            bool joined=given.EndsWith("·",StringComparison.Ordinal) || given.EndsWith("・",StringComparison.Ordinal) ||
                given.EndsWith(" ",StringComparison.Ordinal);
            string name=CultureNames.GivenFirst(family) ? given+(joined?"":" ")+surname : surname+given;
            // A death or reassignment must actually change the signed receipt,
            // even when a very small dictionary has produced a namesake.
            if(name==LeaderName)name+="（代班）";
            SetCaptain(-1,name);
        }
    }

    public sealed partial class NotableLives
    {
        // Transient, world-local reverse lookup. IsPresent is a very hot query
        // for pedestrians, so it must never walk active waybills or compare names.
        readonly Dictionary<int,OverlandDispatch> freight=new();
        internal int CaptainCount=>freight.Count;

        public OverlandDispatch FreightDuty(Person p)=>freight.Count>0 && Live(p) &&
            freight.TryGetValue(p.Id,out var d) && !d.IsFinished ? d : null;
        public Person FreightCaptain(OverlandDispatch d)=>d!=null && !d.IsFinished && d.CaptainId>=0 &&
            freight.TryGetValue(d.CaptainId,out var active) && active==d ? w.PersonByKey(d.CaptainId) : null;

        bool CanServe(Person p,City city)
        {
            if(!Adult(p) || p.Health<35 || p.Nutrition<15 || !IsPresent(p,city) ||
                (PersonRegister.Roles(w,p)&(Duty|LifeRole.Royal|LifeRole.Scholar|LifeRole.Historical))!=0 ||
                For(p)?.Expected>=0)return false;
            return !w.AW3.Schools.Memberships.TryGetValue(p.Id,out var member) || member?.Active!=true;
        }

        void Appoint(OverlandDispatch trip,Person p,string signature)
        {
            freight.Add(p.Id,trip);
            trip.SetCaptain(p.Id,signature);
            w.Residents.RefreshPresence(p.City);
        }

        internal void Staff(OverlandDispatch trip)
        {
            // Household migrations are counted population transfers, never a
            // licence to move a named citizen by changing a bookkeeping total.
            if(trip.IsFreight)
            {
                var origin=w.CityByKey(trip.FromCityId);
                if(origin!=null)
                {
                    var local=w.Residents.In(origin);
                    int count=local.Count;
                    int start=count==0 ? 0 : (int)(trip.CrewSeed%(uint)count);
                    for(int i=0;i<count;i++)
                    {
                        var p=local[(start+i)%count];
                        if(!CanServe(p,origin))continue;
                        string name=p.FullName();
                        if(string.IsNullOrWhiteSpace(name) || name.Length>256)continue;
                        Appoint(trip,p,name);
                        return;
                    }
                }
            }
            trip.Hire(w);
        }

        internal bool RestoreCaptain(OverlandDispatch d,Person p)
        {
            var origin=w.CityByKey(d.FromCityId);
            if(!d.IsFreight || d.IsFinished || d.PartySize<=0 || string.IsNullOrWhiteSpace(d.LeaderName) ||
                !Adult(p) || !IsPresent(p,origin) || p.IsRuler())return false;
            // Freight commitments survive changed health or a renaming. Preserve
            // the signed manifest until either physical return or a handover.
            Appoint(d,p,d.LeaderName);
            return true;
        }

        internal void EndFreight(OverlandDispatch trip)
        {
            int id=trip.CaptainId;
            if(id<0 || !freight.TryGetValue(id,out var active) || active!=trip)return;
            freight.Remove(id);
            trip.CaptainId=-1;
            w.Residents.RefreshPresence(w.CityByKey(trip.FromCityId));
        }

        internal void ReplaceCaptain(Person p)
        {
            if(freight.Count==0 || !Belongs(p) || !freight.TryGetValue(p.Id,out var active))return;
            EndFreight(active);
            if(!active.IsFinished)active.Hire(w);
        }

        internal bool CheckCaptain(OverlandDispatch trip)
        {
            if(trip.CaptainId<0)return true;
            if(!freight.TryGetValue(trip.CaptainId,out var active) || active!=trip)return false;
            var p=w.PersonByKey(trip.CaptainId);
            if(p==null || p.City?.Alive!=true || p.City.Id!=trip.FromCityId || p.IsRuler() ||
                p.IsCityLeader() || For(p)?.OnRoad==true || AcademyTrip(p))
            {
                EndFreight(trip);
                trip.Hire(w);
            }
            return true;
        }
    }
}
