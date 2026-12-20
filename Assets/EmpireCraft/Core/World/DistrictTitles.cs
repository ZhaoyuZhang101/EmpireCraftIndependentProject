using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    public static partial class CityExtension
    {
        public partial class CityExtraData
        {
            [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
            public string original_district_title;
        }
    }

    // Province IDs remain stable physical geography. Only the title, label
    // geometry and map ink are shared by a contiguous administrative district.
    public static class DistrictTitles
    {
        public static City Owner(EmpireWorld world,int province) =>
            world?.SyncProvinceNames==true ? ProvinceSettlementSystem.OwningAdminProvince(world,province) : null;

        static string Scope(City city,int province) =>
            ParchmentProvinceLabels.CultureScopeForRealm(city.World,city.Realm,province);

        static bool Editable(City city) => city?.Realm?.Alive==true && city.World?.Map?.NaturalProvinces!=null &&
            city.World.SyncProvinceNames && ReferenceEquals(city.World,EmpireWorld.Current);

        internal static void CityRenamed(City city)
        {
            var world=city.World;
            world.ProvinceNameRevision++;
            if (!Editable(city)) return;
            world.TerritoryRevision++;
            var data=city.GetOrCreate(true);
            if (data!=null) data.original_district_title=null;
            if (world.CustomProvinceNameCount==0) return;
            foreach(int pid in ProvinceSettlementSystem.OwnedNaturalProvinces(world,city))
                if (Owner(world,pid)==city) world.ClearCustomProvinceName(pid,Scope(city,pid));
        }

        internal static string Rename(City city,string name)
        {
            var world=city.World;
            var data=city.GetOrCreate();
            if (string.IsNullOrWhiteSpace(name) || name==data.original_district_title)
            {
                name=null;
                if (!string.IsNullOrWhiteSpace(data.original_district_title))
                    city.AssignDisplayTitle(data.original_district_title);
                data.original_district_title=null;
            }
            else
            {
                if (name==city.Name) return name;
                data.original_district_title??=city.Name;
                city.AssignDisplayTitle(name);
            }
            foreach(int pid in ProvinceSettlementSystem.OwnedNaturalProvinces(world,city))
            {
                if (Owner(world,pid)!=city) continue;
                string scope=Scope(city,pid);
                if (name==null) world.ClearCustomProvinceName(pid,scope);
                else world.SetCustomProvinceName(pid,scope,name);
            }
            world.TerritoryRevision++;
            return city.Name;
        }

        // On capture, recover the previous name used by the new owner's
        // culture. Other cultures keep their endonyms for future transfers.
        internal static void SovereignChanged(City city)
        {
            if (!Editable(city)) return;
            var data=city.GetOrCreate(true);
            var world=city.World;
            int pid=world.Map.NaturalProvinces.ProvinceAt(city.Tile);
            if (world.TryGetCustomProvinceName(pid,Scope(city,pid),out var title))
                Rename(city,title);
            else if (!string.IsNullOrWhiteSpace(data?.original_district_title))
                city.AssignDisplayTitle(data.original_district_title);
        }

        internal static void ProvinceJoined(City city,int province)
        {
            if (!Editable(city) || province<=0 || city.World.CustomProvinceNames.Count==0) return;
            var world=city.World;
            int seat=world.Map.NaturalProvinces.ProvinceAt(city.Tile);
            if (seat==province) return;
            if (world.TryGetCustomProvinceName(seat,Scope(city,seat),out var name))
                world.SetCustomProvinceName(province,Scope(city,province),name);
            else world.ClearCustomProvinceName(province,Scope(city,province));
        }

        // Union only four-neighbour holdings of the same living city. Use
        // the lower province id as canonical key, also across the dateline.
        internal static Dictionary<int,int> Components(EmpireWorld world,Realm asViewedBy)
        {
            var units=world.Map.NaturalProvinces;
            var roots=new Dictionary<int,int>();
            if (!world.SyncProvinceNames || units==null) return roots;
            int Find(int id)
            {
                if (!roots.TryGetValue(id,out int root))return id;
                while (roots.TryGetValue(root,out int parent) && parent!=root)root=parent;
                roots[id]=root;
                return root;
            }
            foreach (var city in world.Cities)
            {
                if (!city.Alive || city.Realm?.Alive!=true || asViewedBy?.Alive==true && city.Realm!=asViewedBy) continue;
                var whole=new HashSet<int>();
                foreach (int id in ProvinceSettlementSystem.OwnedNaturalProvinces(world,city))
                    if (Owner(world,id)==city) whole.Add(id);
                if (whole.Count<2) continue;
                foreach (int tile in city.Tiles)
                {
                    int id=units.ProvinceAt(tile);
                    if (!whole.Contains(id)) continue;
                    for(int d=0;d<4;d+=2)
                    {
                        int n=world.Map.Neighbor(tile,d);
                        if (n<0 || world.TileCity[n]!=city.Id) continue;
                        int adjacent=units.ProvinceAt(n);
                        if(adjacent==id || !whole.Contains(adjacent)) continue;
                        int a=Find(id), b=Find(adjacent);
                        if(a!=b) roots[Math.Max(a,b)]=Math.Min(a,b);
                    }
                }
            }
            foreach(int id in new List<int>(roots.Keys))Find(id);
            return roots;
        }
    }
}
