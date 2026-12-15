using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public enum CityGardenKind : byte { Avenue, Grove, Plaza, Tablet, Fountain }

    public readonly struct CityGardenPart
    {
        public readonly CityPoint Position,Along;
        public readonly CityGardenKind Kind;
        public readonly double Radius;
        public readonly uint Variant;
        internal CityGardenPart(CityPoint p,CityPoint u,CityGardenKind kind,double r,uint variant)
        {
            Position=p; Along=u; Kind=kind; Radius=r; Variant=variant;
        }
    }

    public readonly struct CityPreservedGate
    {
        public readonly CityPoint Origin,Position,Along;
        public readonly CityPoint[] Shape;
        public readonly bool Compact;
        internal CityPreservedGate(CityStreetWallPlan.Portal gate,CityPoint centre,bool compact)
        {
            Origin=gate.Centre; Position=centre; Along=gate.Along; Compact=compact;
            Shape=CityGeometry.Quad(centre,Along,compact?5.45:10,compact?3.45:4.6);
        }
    }

    public sealed partial class CityLayout
    {
        List<CityPreservedGate> preservedGates;
        List<CityGardenPart> gardenParts;
        CityParcelIndex heritageIndex;
        public IReadOnlyList<CityPreservedGate> PreservedGates =>
            (IReadOnlyList<CityPreservedGate>)preservedGates??Array.Empty<CityPreservedGate>();
        public IReadOnlyList<CityGardenPart> GardenParts =>
            (IReadOnlyList<CityGardenPart>)gardenParts??Array.Empty<CityGardenPart>();
        public bool HeritageObstructs(CityPoint p,double radius) =>
            heritageIndex!=null && heritageIndex.Blocked(p,p,radius);

        // Survey once on the layout worker. The surviving wall buildings sit in
        // the nearest dry court along the old curtain. The original crossing
        // (Origin) still carries traffic once its carriageway has been widened.
        public void SurveyHeritage(CityGrowth city)
        {
            if(city.Era<4 || city.Site.Style==MetropolitanStyle.Auto ||
                city.Site.UnwalledVillage || city.Contracts!=null || heritageIndex!=null)return;
            var archive=city.Chronicle;
            if(archive.RingRoads.Count==0 && archive.Park.Count<3)return;
            preservedGates=new List<CityPreservedGate>();
            gardenParts=new List<CityGardenPart>();
            heritageIndex=new CityParcelIndex();
            var occupied=new CityParcelIndex();
            foreach(var parcel in Lots)
            {
                if(parcel.Zone==CityZone.Field && parcel.Outline!=null)occupied.Add(parcel.Outline.ToArray());
                foreach(var building in parcel.Buildings)occupied.Add(building.Footprint);
            }
            if(city.Station.HasValue)
            {
                var n=CityPoint.FromAngle(city.RailBearing);
                occupied.Add(CityGeometry.Quad(city.Station.Value-n*21,n.Perp,71,23));
            }
            foreach(var gate in archive.Relics)
            {
                if(!Keep(gate,false))Keep(gate,true);
            }

            foreach(var ring in archive.RingRoads)
            {
                double next=6;
                for(int j=0;j<ring.Count;j++)
                {
                    var a=ring[j];var b=ring[(j+1)%ring.Count];
                    var u=(b-a).Normalized;
                    double len=CityPoint.Distance(a,b);
                    while(next<len)
                    {
                        var p=a+u*next;
                        double margin=city.Graph.PavedHalfWidth(StreetClass.Arterial)+4.4;
                        for(int side=-1;side<=1;side+=2)
                            Plant(p+u.Perp*(margin*side),u,CityGardenKind.Avenue,2.28);
                        next+=12.7;
                    }
                    next-=len;
                }
            }

            // Keep a central walk, a transverse walk and a fountain terrace
            // between irregular groups of trees. No building or existing road
            // is removed to force a formal park onto a small plot.
            if(archive.Park.Count!=4)return;
            var middle=CityGeometry.Centroid(archive.Park);
            var axis=archive.Axis;
            double half=0,width=0;
            foreach(var q in archive.Park)
            {
                half=Math.Max(half,Math.Abs(CityPoint.Dot(q-middle,axis)));
                width=Math.Max(width,Math.Abs(CityPoint.Dot(q-middle,axis.Perp)));
            }
            Plant(middle,axis,CityGardenKind.Fountain,5.2);
            for(double x=-half+14;x<half-11;x+=17)
            for(double y=-width+14;y<width-11;y+=17)
            {
                if(Math.Abs(y)<6 || Math.Abs(x)<6)continue;
                var hash=CityRng.Hash(city.Site.Seed,(int)x,(int)y);
                if(hash%7<2)continue;
                var p=middle+axis*(x+((hash>>4)%701)*.01-3.5)+axis.Perp*(y+((hash>>15)%701)*.01-3.5);
                Plant(p,axis,CityGardenKind.Grove,2.76);
            }

            bool Keep(CityStreetWallPlan.Portal gate,bool compact)
            {
                double best=double.MaxValue;
                CityPoint chosen=default;
                double span=compact?5.45:10,depth=compact?3.45:4.6;
                // Retain the original orientation and minimise the distance
                // from the gate. Near a widened ring the old right of way is
                // usually just outside the paved shoulder, not on top of it.
                for(int offset=0;offset<=42;offset+=3)
                for(int cross=-27;cross<=27;cross+=3)
                for(int sign=-1;sign<=1;sign+=2)
                {
                    double cost=offset*offset+cross*cross*1.35;
                    if(cost>=best || offset==0 && sign==1)continue;
                    var p=gate.Centre+gate.Along*(offset*sign)+gate.Outside*cross;
                    if(!city.Field.Inside(p) || city.Graph.InPaving(p,depth+1.6))continue;
                    if(occupied.Blocked(p-gate.Along*span,p+gate.Along*span,depth+1.45))continue;
                    var fp=CityGeometry.Quad(p,gate.Along,span+1.65,depth+1.65);
                    if(OnRoad(city.Graph,fp) || !OnLand(city,p,fp))continue;
                    bool entirelyDry=true;
                    for(double x=-span;x<=span && entirelyDry;x+=2.5)
                    for(double y=-depth;y<=depth;y+=2.5)
                    {
                        var q=p+gate.Along*x+gate.Outside*y;
                        if(!city.Field.Inside(q) || city.Site.Terrain.IsWater(q.X,q.Y) ||
                            city.Site.Terrain.IsSteep(q.X,q.Y)){entirelyDry=false;break;}
                    }
                    if(!entirelyDry)continue;
                    best=cost;chosen=p;
                }
                if(best==double.MaxValue)return false;
                var monument=new CityPreservedGate(gate,chosen,compact);
                preservedGates.Add(monument);
                Register(monument.Shape);
                for(int side=-1;side<=1;side+=2)
                {
                    var p=chosen+gate.Along*(span+3.1)*side;
                    Plant(p,gate.Along,CityGardenKind.Plaza,2.45);
                    Plant(chosen+gate.Outside*(depth+2.35)+gate.Along*(span*.63*side),
                        gate.Along,CityGardenKind.Tablet,1.19);
                }
                return true;
            }

            void Register(CityPoint[] shape)
            {
                occupied.Add(shape);
                heritageIndex.Add(shape);
            }

            void Plant(CityPoint p,CityPoint u,CityGardenKind kind,double r)
            {
                if(gardenParts.Count>=1400 || !city.Field.Inside(p) || city.Field.IsBlocked(p) ||
                    city.Graph.InPaving(p,r+1.45) || occupied.Blocked(p,p,r*1.42+.68))return;
                var fp=CityGeometry.Quad(p,u,r,r);
                if(!OnLand(city,p,fp) || OnRoad(city.Graph,fp))return;
                var variant=(uint)CityRng.Hash(city.Site.Seed,(long)Math.Round(p.X*11),(long)Math.Round(p.Y*11));
                gardenParts.Add(new CityGardenPart(p,u,kind,r,variant));
                Register(fp);
            }
        }
    }
}
