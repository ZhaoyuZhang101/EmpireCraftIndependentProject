using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public enum CityYardKind : byte
    {
        Tree, Garden, Stall, Bench, Well, Pots,
        Wildflowers, ShadeTree, Bower, Orchard, WellCourt, FountainCourt, Meadow
    }

    public readonly partial struct CityYard
    {
        public readonly CityYardKind Kind;
        public readonly CityPoint Centre, Axis;
        public readonly double Radius;
        public readonly uint Variant;

        internal CityYard(CityYardKind kind,CityPoint centre,CityPoint axis,double radius,uint variant)
        {
            Kind=kind; Centre=centre; Axis=axis; Radius=radius; Variant=variant;
        }
    }

    // Off-thread survey of a few usable spaces beside real, completed homes.
    // Decorative only: these cannot consume a resource slot or create a farm.
    public static class CityStreetYards
    {
        static uint Hash(CityPoint p,ulong seed)
        {
            unchecked
            {
                uint h=(uint)(int)(p.X*37)*2654435761u ^ (uint)(int)(p.Y*37)*2246822519u ^ (uint)seed ^ (uint)(seed>>32);
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return h^(h>>16);
            }
        }

        static CityYardKind Use(CityBuilding b,uint seed,int era)
        {
            if (b.Kind==CityBuildingKind.Market || b.Kind==CityBuildingKind.TradeMarket) return CityYardKind.Stall;
            if (b.Kind==CityBuildingKind.Hall || b.Kind==CityBuildingKind.TownCentre)
                return era>=4 ? CityYardKind.Bench : CityYardKind.Well;
            if (b.Kind==CityBuildingKind.Granary || b.Kind==CityBuildingKind.Workshop) return CityYardKind.Pots;
            return (seed%16) switch
            {
                <7 => CityYardKind.Tree,
                <10 => CityYardKind.Garden,
                <12 => CityYardKind.Bench,
                12 => CityYardKind.Stall,
                _ => CityYardKind.Pots
            };
        }

        static double Radius(CityYardKind kind) => kind switch
        {
            CityYardKind.Tree=>1.77, CityYardKind.Garden=>1.45, CityYardKind.Stall=>1.55,
            CityYardKind.Well=>1.17, CityYardKind.Bench=>1.02, _=>.64
        };

        public static List<CityYard> Survey(CityGrowth city,CityLayout layout,CityPoint centre,double halfExtent)
        {
            var result=new List<CityYard>();
            if (halfExtent<=0 || layout.Lots.Count==0) return result;
            var blocked=CityParcelIndex.Paving(city,Math.Max(Math.Abs(centre.X),Math.Abs(centre.Y))+halfExtent+20);
            bool Within(CityPoint p,double pad=0) =>
                Math.Max(Math.Abs(p.X-centre.X),Math.Abs(p.Y-centre.Y))<=halfExtent+pad;

            var buildings=new List<CityBuilding>();
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(!Within(b.Centre,b.Width+b.Depth+20)) continue;
                blocked.Add(b.Footprint);
                if(b.Construction!=0 || CityFacility.Waterfront(b.Kind) || b.Axis.Length<.9 ||
                    b.Kind==CityBuildingKind.Totem || b.Kind==CityBuildingKind.Watchtower) continue;
                buildings.Add(b);
            }

            // Use a small halo and compare priorities directly, never greedily.
            // A neighbour outside the viewport therefore cannot move a detail
            // in the overlapping region of the next paving bake.
            var cells=new Dictionary<(int,int),List<CityYard>>();
            int Bin(double x)=>(int)Math.Floor(x/6);
            foreach(var home in buildings)
            {
                uint h=Hash(home.Centre,city.Site.Seed);
                var preferred=Use(home,h,city.Era);
                int count=home.Width>=14 || h%5==0 ? 2 : 1;
                for(int index=0;index<count;index++)
                {
                    uint variant=unchecked(h+0x9e3779b9u*(uint)index);
                    var kind=index==0 ? preferred : (preferred==CityYardKind.Tree ? CityYardKind.Bench : CityYardKind.Tree);
                    for(int trial=0;trial<12;trial++)
                    {
                        // A tight alley has space for a small pot group only.
                        if (trial==8) kind=CityYardKind.Pots;
                        double r=Radius(kind);
                        int side=(int)((variant>>8)+(uint)trial)&3;
                        CityPoint axis=side%2==0 ? home.Axis : home.Axis.Perp;
                        if(side>=2)axis=axis*(-1);
                        double d=side%2==0 ? home.Depth : home.Width;
                        double w=side%2==0 ? home.Width : home.Depth;
                        double hand=(((variant>>5)^(uint)(trial/4))&1)==0 ? 1 : -1;
                        // Keep the centre of each facade free for its entrance.
                        double off=Math.Min(w*.48,Math.Max(1.95,w*.32));
                        var p=home.Centre+axis*(hand*off)+axis.Perp*(d*.5+r*1.44+.36+(trial>=4 && trial<8 ? 1.35 : 0));
                        if(blocked.Blocked(p,p,r*1.415+.15) || layout.HeritageObstructs(p,r*1.415+.15) ||
                            layout.InCourtyard(p,r*1.415+.15))continue;
                        var footprint=CityGeometry.Quad(p,axis,r,r);
                        if(!CityLayout.OnLand(city,p,footprint))continue;
                        if(Within(p,6))
                        {
                            var key=(Bin(p.X),Bin(p.Y));
                            if(!cells.TryGetValue(key,out var list)) cells[key]=list=new List<CityYard>(2);
                            list.Add(new CityYard(kind,p,axis,r,variant));
                        }
                        break;
                    }
                }
            }

            bool Winner(CityYard candidate)
            {
                var p=candidate.Centre;
                int x=Bin(p.X),y=Bin(p.Y);
                for(int i=x-1;i<=x+1;i++)
                for(int j=y-1;j<=y+1;j++)
                {
                    if(!cells.TryGetValue((i,j),out var near))continue;
                    foreach(var other in near)
                    {
                        if(other.Variant<candidate.Variant)continue;
                        if(other.Variant==candidate.Variant &&
                            (other.Centre.X<p.X || other.Centre.X==p.X && other.Centre.Y<=p.Y))continue;
                        if(CityPoint.Distance(other.Centre,p)<(other.Radius+candidate.Radius)*1.415+.2) return false;
                    }
                }
                return true;
            }
            foreach(var list in cells.Values)
                foreach(var spot in list)
                    if(Within(spot.Centre) && Winner(spot)) result.Add(spot);
            foreach(var garden in layout.Courtyards)
                if(Within(garden.Centre,garden.Radius))result.Add(garden);
            return result;
        }
    }
}
