using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Decorative ground only. No tenure, housing capacity, paid works,
    // pathfinding nodes or additional green-space valuation.
    public readonly partial struct CityYard
    {
        public bool Planted=>Kind>=CityYardKind.Wildflowers;
        public double PlantScale=>Kind switch
        {
            CityYardKind.ShadeTree=>Radius/3.6,
            CityYardKind.Meadow=>Radius/15.5,
            _=>1
        };
        public int TreeCount=>Kind switch
        {
            CityYardKind.ShadeTree=>1,
            CityYardKind.Bower=>2,
            CityYardKind.Orchard=>4,
            CityYardKind.Meadow=>8,
            CityYardKind.WellCourt or CityYardKind.FountainCourt=>3,
            _=>0
        };

        // Keep even the widest wind-blown palm or acacia on the title.
        // These are local offsets on the same axes as the seats and beds.
        public (CityPoint root,double scale,uint seed) TreeAt(int i)
        {
            uint seed=unchecked((Variant^0xda6d255bu)*2246822519u+(uint)i*2654435761u);
            double size=.88+.12*((seed>>4)%101)/100;
            var p=Kind switch
            {
                CityYardKind.ShadeTree=>default,
                CityYardKind.Bower=>new CityPoint(i==0?-2.39:2.25,i==0?.86:1.51),
                CityYardKind.Meadow=>i switch
                {
                    0=>new CityPoint(-8.74,3.66), 1=>new CityPoint(-6.32,7.02),
                    2=>new CityPoint(-1.48,9.22), 3=>new CityPoint(4.14,7.52),
                    4=>new CityPoint(7.5,5.79), 5=>new CityPoint(8.8,-2.83),
                    6=>new CityPoint(5.71,-6.26), _=>new CityPoint(-6.41,-6.58)
                },
                CityYardKind.Orchard=>i switch
                {
                    0=>new CityPoint(-4.65,3.69), 1=>new CityPoint(.63,4.93),
                    2=>new CityPoint(4.51,-.61), _=>new CityPoint(-3.52,-3.55)
                },
                _=>i switch
                {
                    0=>new CityPoint(-4.93,-1.85), 1=>new CityPoint(3.82,4.68),
                    _=>new CityPoint(-3.28,4.44)
                }
            };
            double scale=Kind==CityYardKind.ShadeTree?.78:Kind==CityYardKind.Bower?.86:
                Kind==CityYardKind.Meadow?1.33:1.09;
            if(Kind==CityYardKind.Meadow)p*=PlantScale;
            scale*=PlantScale;
            return (Centre+Axis*p.X+Axis.Perp*p.Y,size*scale,seed);
        }
    }

    public sealed partial class CityLayout
    {
        sealed class Planting
        {
            internal readonly List<CityYard> Plots=new();
            internal readonly CityParcelIndex Index=new();
            internal void Add(CityYard yard,CityPoint[] shape)
            {
                Plots.Add(yard);
                Index.Add(shape);
            }
        }

        Planting planting;
        public IReadOnlyList<CityYard> Courtyards=>planting?.Plots??(IReadOnlyList<CityYard>)Array.Empty<CityYard>();
        public bool InCourtyard(CityPoint p,double pad)=>planting?.Index.Blocked(p,p,pad)==true;
        internal void Plant(CityYard yard,CityPoint[] shape)=>(planting??=new Planting()).Add(yard,shape);

        sealed partial class UpgradeSurvey
        {
            readonly Planting earlyGardens,lateGardens;

            static Planting Retain(CityLayout source,CityGrowth other,CityParcelIndex work)
            {
                if(source.planting==null)return null;
                var kept=new Planting();
                foreach(var yard in source.Courtyards)
                {
                    double pad=yard.Radius+.55;
                    var shape=CityGeometry.Quad(yard.Centre,yard.Axis,pad,pad);
                    if(work.Occupies(shape) || CityLayout.OnRoad(other.Graph,shape,.45) ||
                        other.StandingMasonry?.Occupies(shape)==true)continue;
                    kept.Add(yard,shape);
                }
                return kept;
            }
        }
    }

    public static partial class CityAmenities
    {
        sealed partial class Survey
        {
            // Survey gaps only on the built side of the urban edge. Faces
            // cover enclosed blocks, lots cover the stockade, hamlets and
            // open-ended streets. A road or a new garden never extends it.
            public void PlantCourtyards()
            {
                if(exists)return;
                var built=new CityParcelIndex();
                int homes=0;
                foreach(var face in sheet.Ground)built.Add(face.ToArray());
                foreach(var lot in sheet.Lots)
                {
                    if(lot.Zone is CityZone.Field or CityZone.Palace or CityZone.Industry ||
                        lot.Zone==CityZone.Tribe && lot.Frontage)
                    {
                        if(lot.Zone is CityZone.Industry or CityZone.Tribe)occupied.Add(lot.Outline?.ToArray());
                        continue;
                    }
                    if(CityLayout.HasYard(lot) && (lot.Frontage || lot.Zone==CityZone.Tribe || sheet.Ground.Count==0))
                        built.Add(lot.Outline?.ToArray());
                    homes+=lot.Buildings.Count;
                    foreach(var b in lot.Buildings)
                    {
                        if(b.Infill)occupied.Add(b.EntryStrip());
                        if(b.Construction!=0 || b.Demolishing || b.Facility!=null || b.Landmark!=CityLandmarkKind.None)
                            occupied.Add(CityGeometry.Quad(b.Centre,b.Axis,b.Width*.5+2,b.Depth*.5+2));
                    }
                }
                if(homes==0)return;
                foreach(var garden in sheet.Commons)occupied.Add(garden.Bound);
                foreach(var path in sheet.Greenways)
                    if(sheet.IsCommonWalk(path) || sheet.IsResidentialWalk(path))
                        for(int i=1;i<path.Length;i++)occupied.Strip(path[i-1],path[i],4,double.PositiveInfinity);
                if(city.Stockade!=null)Reserve(city.Site.Centre,Math.Max(7,city.StockadeRadius*.21));
                foreach(var hamlet in city.Hamlets)Reserve(hamlet.Centre,5);

                // A seeded, staggered sampling lattice, independent of lot
                // order, street IDs, camera coverage and paving detail.
                var centre=city.Site.Centre;
                double step=city.Era==0?7.45:11.7;
                double reach=Math.Min(city.Site.HalfExtent,Math.Min(940,built.Radius+centre.Length));
                int steps=(int)Math.Ceiling(reach/step);
                int limit=Math.Clamp(homes*2/3,36,1900);
                var choices=new List<(double score,CityPoint at,uint seed)>();
                for(int j=-steps;j<=steps;j++)
                for(int i=-steps;i<=steps;i++)
                {
                    ulong h=CityRng.Hash(city.Site.Seed^0xaf491e67UL,i,j);
                    var v=new CityPoint(i+(j&1)*.5+((h&255)-127.5)*.0027,
                        j+(((h>>8)&255)-127.5)*.0027)*step;
                    var p=centre+v;
                    if(CityPoint.Dot(v,v)>reach*reach || city.Field.IsBlocked(p) || !built.Blocked(p,p,0) ||
                        occupied.Blocked(p,p,2.3) || green.Blocked(p,p,2.3) || city.Graph.InPaving(p,2.85))continue;
                    uint seed=(uint)(h>>32);
                    // In a deep open block reserve a continuous green before
                    // isolated planters can fragment it into tiny circles.
                    double reachScore=v.Length*(.57+(seed%149)/132d)+((h>>16)&255)*.36;
                    if(city.Era>0 && !occupied.Blocked(p,p,9.9) && !city.Graph.InPaving(p,10.9))
                    {
                        reachScore-=147;
                        if(!occupied.Blocked(p,p,16) && !city.Graph.InPaving(p,16.5))reachScore-=222;
                    }
                    choices.Add((reachScore,p,seed));
                }
                choices.Sort((a,b)=>
                {
                    int k=a.score.CompareTo(b.score);
                    if(k==0)k=a.at.X.CompareTo(b.at.X);
                    return k==0?a.at.Y.CompareTo(b.at.Y):k;
                });
                foreach(var (_,p,seed) in choices)
                {
                    if(sheet.Courtyards.Count>=limit)break;
                    if(occupied.Blocked(p,p,2.3) || sheet.InCourtyard(p,5.5))continue;
                    var u=CityPoint.FromAngle((seed%360)*Math.PI/180);
                    if(city.Era>0 && !occupied.Blocked(p,p,6.6) && !city.Graph.InPaving(p,7))
                    {
                        // Orient a seat or court towards the nearest street.
                        double closest=48;
                        foreach(int id in city.Graph.Nearby(p,p,closest))
                        {
                            var edge=city.Graph.Edges[id];
                            if(edge.Bridge || edge.Class>StreetClass.Trunk)continue;
                            var a=city.Graph.PA(edge);var b=city.Graph.PB(edge);
                            double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                            if(d>=closest)continue;
                            closest=d;
                            u=(CityPoint.Lerp(a,b,t)-p).Normalized.Perp;
                        }
                    }
                    if(city.Era>0 && !occupied.Blocked(p,p,15.9) &&
                        (Place(CityYardKind.Meadow,20) || Place(CityYardKind.Meadow,15.5)))continue;
                    bool orchard=city.Era==0 || (seed>>8)%9<4;
                    var kind=orchard?CityYardKind.Orchard:city.Era<4?CityYardKind.WellCourt:CityYardKind.FountainCourt;
                    if((seed>>16)%6!=0 && Place(kind,9.95))continue;
                    if(city.Era>0 && Place(CityYardKind.Bower,6.25))continue;
                    if(Place(CityYardKind.ShadeTree,3.6))continue;
                    if((city.Era<2 || seed%4==0) && (seed>>15)%3!=0 && Place(CityYardKind.ShadeTree,2.32))continue;
                    if(city.Era<2 || seed%3==0)Place(CityYardKind.Wildflowers,1.85);

                    bool Place(CityYardKind use,double radius)
                    {
                        double pad=radius+.55;
                        if(occupied.Blocked(p,p,pad) || green.Blocked(p,p,pad) ||
                            sheet.InCourtyard(p,radius+2.4) || city.Graph.InPaving(p,pad+.45))return false;
                        var shape=CityGeometry.Quad(p,u,pad,pad);
                        if(radius>=6)
                        {
                            // Open street frontages can end at an irregular
                            // district edge without a road to mark the edge.
                            foreach(var corner in shape)
                                if(!built.Blocked(corner,corner,0))return false;
                        }
                        if(occupied.Occupies(shape) || green.Occupies(shape) ||
                            CityLayout.OnRoad(city.Graph,shape,.45) || city.Site.Interferes(shape) ||
                            city.StandingMasonry?.Occupies(shape)==true ||
                            !CityLayout.OnLand(city,p,shape) || !CityLayout.GroundOnBank(city,shape))return false;
                        var terrain=city.Graph.Survey??city.Site.Terrain;
                        if(terrain!=null)
                        {
                            int rings=(int)Math.Ceiling(pad/2);
                            for(int x=-rings;x<=rings;x++)
                            for(int y=-rings;y<=rings;y++)
                            {
                                var q=p+u*(x*pad/rings)+u.Perp*(y*pad/rings);
                                if(terrain.IsWater(q.X,q.Y) || terrain.IsSteep(q.X,q.Y))return false;
                            }
                        }
                        occupied.Add(shape);
                        sheet.Plant(new CityYard(use,p,u,radius,seed),shape);
                        return true;
                    }
                }
            }
        }
    }
}
