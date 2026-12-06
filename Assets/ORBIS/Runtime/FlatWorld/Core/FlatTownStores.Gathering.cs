using System;
using System.IO;
using System.Linq;

namespace Orbis.Flat
{
    internal static partial class FlatTownStores
    {
        static void WriteGathering(BinaryWriter b,FlatHarvestState s)
        {
            b.Write(s.LastGatherDay);
            b.Write(s.GatheringShifts.Count);
            foreach (var key in s.GatheringShifts.Keys.OrderBy(k=>k))
            {
                var row=s.GatheringShifts[key];
                b.Write(key); b.Write(row.Month); b.Write(row.Fish); b.Write(row.Stone); b.Write(row.Gold); b.Write(row.Iron);
            }
            b.Write(s.FishingFleets.Count);
            foreach (var key in s.FishingFleets.Keys.OrderBy(k=>k))
            {
                var f=s.FishingFleets[key];
                b.Write(key); b.Write(f.DockTile); b.Write(f.WaterTile); b.Write(f.HasBoat); b.Write(f.Cargo); b.Write(f.LastDay); b.Write(f.VoyageDays);
            }
            b.Write(s.GatheringFarms.Count);
            foreach (var key in s.GatheringFarms.Keys.OrderBy(k=>k))
            {
                b.Write(key);
                foreach (var sowing in s.GatheringFarms[key].Sown) b.Write(sowing);
            }
            b.Write(s.GatheringTrips.Count);
            foreach (var key in s.GatheringTrips.Keys.OrderBy(k=>k))
            {
                var t=s.GatheringTrips[key];
                b.Write(key); b.Write(t.Month); b.Write(t.SourceTile);
                if (t.SourceTile<0) { b.Write(t.ReturnDay); continue; }
                b.Write(t.Target); b.Write(t.Count); b.Write(t.Started); b.Write(t.WorkDay); b.Write(t.FetchDay); b.Write(t.ReturnDay);
                b.Write(t.HomeLon); b.Write(t.HomeLat); b.Write(t.SourceLon); b.Write(t.SourceLat);
                b.Write(t.Road.Length); foreach(int tile in t.Road)b.Write(tile);
                b.Write(t.Fetched); var c=t.Cargo;
                b.Write(c.Grain); b.Write(c.Fruit); b.Write(c.Wood); b.Write(c.Meat); b.Write(c.Pelts); b.Write(c.Stone); b.Write(c.Gold); b.Write(c.Iron);
            }
        }

        static bool ValidGeo(double lon,double lat) => lon>=-Math.PI && lon<=Math.PI && lat>=-Math.PI/2 && lat<=Math.PI/2;
        static void ReadGathering(BinaryReader b,WorldData map,FlatHarvestState s)
        {
            s.LastGatherDay=b.ReadDouble();
            Require(s.LastGatherDay>=-1 && !double.IsInfinity(s.LastGatherDay),"Invalid crew calendar");
            int maxCity=map.Count*2;
            for(int i=0,n=Amount(b,map.Count);i<n;i++)
            {
                int t=Amount(b,map.Count-1);
                var row=new GatheringShift{Month=Amount(b),Fish=Amount(b),Stone=Amount(b),Gold=Amount(b),Iron=Amount(b)};
                Require(s.GatheringShifts.TryAdd(t,row),"Duplicate gathering shift");
            }
            for(int i=0,n=Amount(b,maxCity);i<n;i++)
            {
                int city=Amount(b,maxCity);
                var f=new FishingFleet{DockTile=Amount(b,map.Count-1),WaterTile=Amount(b,map.Count-1),HasBoat=b.ReadBoolean(),Cargo=Amount(b,8),
                    LastDay=b.ReadDouble(),VoyageDays=b.ReadDouble()};
                Require(f.LastDay>=0 && !double.IsInfinity(f.LastDay) && f.VoyageDays>=0 && f.VoyageDays<6 &&
                    (f.HasBoat || f.VoyageDays==0 && f.Cargo==0) && (f.Cargo==0 || f.VoyageDays>=3) &&
                    s.FishingFleets.TryAdd(city,f),"Invalid fishing voyage");
            }
            for(int i=0,n=Amount(b,maxCity);i<n;i++)
            {
                int city=Amount(b,maxCity); var farm=new GatheringFarm();
                for(int k=0;k<farm.Sown.Length;k++)
                {
                    farm.Sown[k]=b.ReadDouble(); Require(!double.IsInfinity(farm.Sown[k]),"Invalid crop sowing date");
                }
                Require(s.GatheringFarms.TryAdd(city,farm),"Duplicate crop register");
            }
            for(int i=0,n=Amount(b,maxCity*8);i<n;i++)
            {
                int key=Amount(b,maxCity*8); var t=new GatheringTrip{Month=b.ReadInt32(),SourceTile=b.ReadInt32()};
                Require(t.Month>=-1 && t.SourceTile>=-1 && t.SourceTile<map.Count && s.GatheringTrips.TryAdd(key,t),"Invalid crew/source");
                if(t.SourceTile<0)
                {
                    t.ReturnDay=b.ReadDouble(); Require(t.ReturnDay>=0 && !double.IsInfinity(t.ReturnDay),"Invalid next shift"); continue;
                }
                t.Target=Amount(b); t.Count=Amount(b,6);
                t.Started=b.ReadDouble(); t.WorkDay=b.ReadDouble(); t.FetchDay=b.ReadDouble(); t.ReturnDay=b.ReadDouble();
                t.HomeLon=b.ReadDouble(); t.HomeLat=b.ReadDouble(); t.SourceLon=b.ReadDouble(); t.SourceLat=b.ReadDouble();
                Require(t.Count>0 && t.Started>=0 && t.Started<t.WorkDay && t.WorkDay<t.FetchDay && t.FetchDay<t.ReturnDay &&
                    !double.IsInfinity(t.ReturnDay) && ValidGeo(t.HomeLon,t.HomeLat) && ValidGeo(t.SourceLon,t.SourceLat),"Invalid crew route");
                t.Road=new int[Amount(b,map.Count)];
                for(int k=0;k<t.Road.Length;k++) t.Road[k]=Amount(b,map.Count-1);
                t.Fetched=b.ReadBoolean();
                t.Cargo=new TownCargo{Grain=Amount(b),Fruit=Amount(b),Wood=Amount(b),Meat=Amount(b),Pelts=Amount(b),Stone=Amount(b),Gold=Amount(b),Iron=Amount(b)};
                Require(t.Fetched || t.Cargo.IsEmpty,"Cargo before pickup");
            }
        }
    }
}
