using System.Collections.Generic;
using System.IO;

namespace EmpireCraft.Core
{
    public static partial class EmpireSave
    {
        // Personal notes supplement the existing people table. The same person id
        // survives a marriage, appointment, journey and death. No scene objects,
        // path cache, map tile pointers or copied person names enter the section.
        static void WriteLives(BinaryWriter b,EmpireWorld w,int version)
        {
            var lives=w.Lives;
            b.Write(lives.LastMonth);
            var ids=new List<int>(lives.records.Keys);
            ids.Sort();
            b.Write(ids.Count);
            foreach(int id in ids)
            {
                var r=lives.records[id];
                b.Write(id);b.Write((ushort)r.Roles);b.Write((ushort)r.Remembered);
                b.Write(r.Home);b.Write(r.City);b.Write(r.Moves);
                b.Write(r.Destination);b.Write(r.Departure);b.Write(r.Arrival);
                b.Write(r.Expected);b.Write(r.Father);b.Write(r.LastBirth);
                b.Write(r.Friend);b.Write(r.LastContact);b.Write((byte)r.Rapport);b.Write(r.UnionMonth);
                if(version>=18){ b.Write(r.Guide);b.Write(r.AppearanceOrigin??""); }
                b.Write((byte)r.History.Count);
                foreach(var e in r.History)
                {
                    b.Write(e.Month);b.Write((byte)e.Kind);b.Write(e.Place);b.Write(e.Other);
                }
            }
        }

        static void ReadLives(BinaryReader b,EmpireWorld w,int version)
        {
            var lives=w.Lives;
            lives.LastMonth=b.ReadInt32();
            int count=Count(b);
            bool Date(int t)=>t>=-1 && t<=w.Month;
            bool City(int id)=>id>=-1 && id<w.Cities.Count;
            bool Person(int id)=>id>=-1 && id<w.People.Count;
            Check(Date(lives.LastMonth) && count<=w.People.Count,"Invalid life register header");
            int prior=-1;
            for(int i=0;i<count;i++)
            {
                var r=new NotableLife
                {
                    PersonId=b.ReadInt32(),Roles=(LifeRole)b.ReadUInt16(),Remembered=(LifeRole)b.ReadUInt16(),
                    Home=b.ReadInt32(),City=b.ReadInt32(),Moves=b.ReadInt32(),
                    Destination=b.ReadInt32(),Departure=b.ReadInt32(),Arrival=b.ReadInt32(),
                    Expected=b.ReadInt32(),Father=b.ReadInt32(),LastBirth=b.ReadInt32(),
                    Friend=b.ReadInt32(),LastContact=b.ReadInt32(),Rapport=b.ReadByte(),UnionMonth=b.ReadInt32()
                };
                int id=r.PersonId;
                Check(id>prior && id<w.People.Count && r.Remembered!=0 && (ushort)r.Remembered<8192 &&
                    (r.Roles&~r.Remembered)==0, "Invalid life identity");
                Check(City(r.Home) && City(r.City) && City(r.Destination) && r.Moves>=0 &&
                    (r.OnRoad ? w.People[id].Alive && r.Destination!=r.City && r.City>=0 && Date(r.Departure) &&
                        r.Departure>=0 && r.Arrival>r.Departure : r.Departure==-1 && r.Arrival==-1),
                    "Invalid personal journey");
                Check(Person(r.Father) && (r.Father<0 ? r.Expected==-1 :
                    w.People[id].Alive && w.People[id].Sex==Sex.Female && w.People[r.Father].Sex==Sex.Male &&
                    r.Expected>=0 && r.Expected<=w.Month+9L) && (r.LastBirth==-100 || Date(r.LastBirth)),
                    "Invalid family term");
                Check(Person(r.Friend) && r.Friend!=id && Date(r.LastContact) && r.Rapport<=12 &&
                    ((r.Friend<0 && r.Rapport==0 && r.LastContact<0) || (r.Friend>=0 && r.Rapport>0 && r.LastContact>=0)) &&
                    Date(r.UnionMonth),"Invalid personal relation");
                r.Guide=version>=18 ? b.ReadInt32() : r.OnRoad ? id : -1;
                r.AppearanceOrigin=version>=18 ? Text(b) : (r.Home>=0 ? Names.PeopleOf(w.Cities[r.Home]) : null)??"";
                Check(r.OnRoad ? r.Guide>=0 && Person(r.Guide) : r.Guide==-1,"Invalid household guide");
                int n=b.ReadByte();
                Check(n>0 && n<=NotableLife.HistoryLimit,"Invalid personal history count");
                int previous=0;
                for(int j=0;j<n;j++)
                {
                    var e=new LifeEvent(b.ReadInt32(),(LifeMoment)b.ReadByte(),b.ReadInt32(),b.ReadInt32());
                    bool address=e.Kind==LifeMoment.Departed || e.Kind==LifeMoment.Arrived;
                    Check(e.Month>=previous && e.Month<=w.Month && e.Kind<=LifeMoment.Promoted && City(e.Place) &&
                        (address?City(e.Other):Person(e.Other)), "Invalid personal history");
                    r.History.Add(e);previous=e.Month;
                }
                lives.records.Add(id,r);
                prior=id;
            }
            foreach(var r in lives.records.Values)
                if(r.OnRoad) Check(lives.records.TryGetValue(r.Guide,out var guide) &&
                    guide.Guide==guide.PersonId && guide.City==r.City && guide.Destination==r.Destination &&
                    guide.Departure==r.Departure && guide.Arrival==r.Arrival,"Inconsistent travelling household");
        }
    }
}
