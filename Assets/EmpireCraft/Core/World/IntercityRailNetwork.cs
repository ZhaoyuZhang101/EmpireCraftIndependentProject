using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    /// <summary>A campaign city with at least one operating passenger link.</summary>
    public sealed class IntercityRailStation
    {
        public readonly int CityId, RealmId, Tile, Era, Population;
        public readonly bool Capital;
        public int Degree => services.Count;
        public bool Hub => Degree>=3 || Capital && Degree>=2;
        public int TransferMinutes => (Hub?9:15)+(Era==4?7:0);
        public IReadOnlyList<IntercityRailLink> Services => readonlyServices;
        internal readonly List<IntercityRailLink> services=new();
        readonly IReadOnlyList<IntercityRailLink> readonlyServices;
        public readonly int LocalOffset;
        internal readonly bool Open;
        internal readonly int Index;

        internal IntercityRailStation(City city,int era,bool open,int index)
        {
            CityId=city.Id; RealmId=city.Realm.Id; Tile=city.Tile;
            Era=era; Capital=city.IsCapital(); Open=open; Index=index;
            int width=city.World.Map.Width;
            LocalOffset=(int)Math.Round(((Tile%width+.5)/width-.5)*1440);
            Population=Math.Max(0,city.PopulationCount());
            readonlyServices=services.AsReadOnly();
        }
    }

    /// <summary>One surveyed, bidirectional section. Tiles always run from A to B.</summary>
    public sealed class IntercityRailLink
    {
        public readonly int A,B,Era,DailyPairs,Minutes,Capacity;
        public readonly bool International;
        public readonly double Kilometres;
        public readonly IReadOnlyList<int> Tiles;
        // Prefix distance in kilometres, for a map projection or interpolation
        // across latitude changes. DistanceKm[0] == 0, last == Kilometres.
        public readonly IReadOnlyList<double> DistanceKm;
        internal readonly IntercityRailStation First,Last;
        internal readonly int Grade;
        internal readonly double Terrain;

        internal IntercityRailLink(IntercityRailStation a,IntercityRailStation b,int[] tiles,
            double[] distance,int grade,double terrain)
            :this(a,b,Array.AsReadOnly(tiles),Array.AsReadOnly(distance),grade,terrain) { }

        internal IntercityRailLink(IntercityRailStation a,IntercityRailStation b,
            IReadOnlyList<int> tiles,IReadOnlyList<double> distance,int grade,double terrain)
        {
            First=a; Last=b;
            A=a.CityId; B=b.CityId; Grade=grade;
            International=a.RealmId!=b.RealmId;
            Era=Math.Min(a.Era,b.Era);
            Tiles=tiles; DistanceKm=distance; Terrain=terrain;
            Kilometres=distance[distance.Count-1];
            bool electric=Era>=5;
            double market=Math.Sqrt((double)a.Population*b.Population);
            // Assume an all-day local service. Hub connections, rail standard
            // and the smaller town constrain frequency and seat provision.
            double demand=market*(a.Capital||b.Capital?1.18:1)/(1+Kilometres/1560);
            if(International)demand*=.74;
            DailyPairs=Math.Clamp(1+(int)Math.Sqrt(demand/(electric?740:1850))+grade/4,1,electric?10:5);
            Capacity=Math.Clamp(32+(int)(Math.Sqrt(demand)*(electric?1.45:.94)),32,electric?576:328);
            double speed=(electric?158:71)*(1+.026*grade)/Math.Clamp(1+.13*(terrain-1),1,1.82);
            Minutes=Math.Max(12,(int)Math.Ceiling(60*Kilometres/speed)+(International?23:5));
        }

        public int Other(int cityId)=>cityId==A?B:cityId==B?A:-1;
        internal IntercityRailStation Across(IntercityRailStation station)=>station==First?Last:First;
    }

    /// <summary>Times are absolute world days. Ridership is a deterministic
    /// demand estimate, not a migration order or a deduction of residents.</summary>
    public readonly struct IntercityRailRun
    {
        public readonly IntercityRailLink Link;
        public readonly int From,To,Passengers;
        public readonly double DepartureDay,ArrivalDay;
        // Increases from 0 at From to 1 at To, also in the reverse direction.
        public readonly float Progress;
        public readonly int Service;
        public bool Reverse=>Link!=null && From==Link.B;
        public double KmFromA=>Link==null?0:(Reverse?1-Progress:Progress)*Link.Kilometres;

        internal IntercityRailRun(IntercityRailLink link,IntercityRailStation source,double departureMinute,
            int service,double nowMinute)
        {
            Link=link; From=source.CityId; To=link.Other(From);
            Service=service;
            DepartureDay=departureMinute/1440;
            ArrivalDay=(departureMinute+link.Minutes)/1440;
            Progress=(float)Math.Clamp((nowMinute-departureMinute)/link.Minutes,0,1);
            Passengers=IntercityRailSchedule.Load(link,source,departureMinute);
        }

        /// <summary>Adjacent surveyed tiles in the direction of motion.
        /// Interpolate their geodetic normals, not longitudes across the seam.</summary>
        public void Position(out int fromTile,out int toTile,out float fraction)
        {
            if(Link==null){fromTile=toTile=-1;fraction=0;return;}
            var d=Link.DistanceKm;
            int left=0,right=d.Count-1;
            double km=KmFromA;
            while(left+1<right)
            {
                int middle=(left+right)>>1;
                if(d[middle]<=km)left=middle;else right=middle;
            }
            double along=(km-d[left])/Math.Max(1e-9,d[right]-d[left]);
            fraction=Math.Clamp((float)(Reverse?1-along:along),0,1);
            fromTile=Link.Tiles[Reverse?right:left];
            toTile=Link.Tiles[Reverse?left:right];
        }
    }

    public sealed class IntercityRailJourney
    {
        public readonly IReadOnlyList<IntercityRailRun> Legs;
        public readonly double Kilometres;
        public int Transfers=>Legs.Count-1;
        public double DepartureDay=>Legs[0].DepartureDay;
        public double ArrivalDay=>Legs[Legs.Count-1].ArrivalDay;

        internal IntercityRailJourney(List<IntercityRailRun> reversed)
        {
            reversed.Reverse();
            foreach(var step in reversed)Kilometres+=step.Link.Kilometres;
            Legs=reversed.AsReadOnly();
        }
    }

    /// <summary>Immutable passenger service for one published survey. Fetch
    /// through IntercityRail.For after policy, ownership, or terrain changes.</summary>
    public sealed partial class IntercityRailNetwork
    {
        public readonly IReadOnlyList<IntercityRailStation> Stations;
        public readonly IReadOnlyList<IntercityRailLink> Links;
        readonly Dictionary<int,IntercityRailStation> byCity=new();
        readonly HashSet<long> hostile;
        readonly int size;

        internal static readonly IntercityRailNetwork Empty=new(new(),new(),new());

        internal IntercityRailNetwork(List<IntercityRailStation> stations,List<IntercityRailLink> links,HashSet<long> enemies)
        {
            size=stations.Count;
            // No hollow stations at a disconnected seat or an isolated island.
            stations.RemoveAll(s=>s.Degree==0);
            foreach(var station in stations)byCity.Add(station.CityId,station);
            Stations=stations.AsReadOnly(); Links=links.AsReadOnly();
            hostile=enemies;
        }

        internal IntercityRailNetwork Retime(EmpireWorld world)
        {
            var stations=new List<IntercityRailStation>(Stations.Count);
            var links=new List<IntercityRailLink>(Links.Count);
            var lookup=new IntercityRailStation[size];
            foreach(var old in Stations)
            {
                var next=new IntercityRailStation(world.Cities[old.CityId],old.Era,old.Open,stations.Count);
                stations.Add(next);
                lookup[old.Index]=next;
            }
            foreach(var line in Links)
            {
                var a=lookup[line.First.Index];var b=lookup[line.Last.Index];
                var edge=new IntercityRailLink(a,b,line.Tiles,line.DistanceKm,line.Grade,line.Terrain);
                a.services.Add(edge);b.services.Add(edge);links.Add(edge);
            }
            return new IntercityRailNetwork(stations,links,hostile);
        }

        public bool TryStation(int cityId,out IntercityRailStation station)=>byCity.TryGetValue(cityId,out station);
        internal bool Permits(IntercityRailStation a,IntercityRailStation b)=>a.RealmId==b.RealmId ||
            a.Open && b.Open && !hostile.Contains(IntercityRail.Pair(a.RealmId,b.RealmId));
    }
}
