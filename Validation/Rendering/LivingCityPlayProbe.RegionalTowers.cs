// -cityMode ArchitectureVariants -regionalTowers 1. Same address,
// dimensions, corner, age and number of storeys in every culture.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Kind=Orbis.Flat.CityBuildingKind;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckRegionalTowers()
        {
            var families=TownArchitecture.SectionFamilies();
            var keys=new HashSet<ulong>();
            int total=0,peak=0,duplicates=0;
            bool quick=FilmOption("-quick",0)!=0;
            bool catalogue=FilmOption("-fullCatalog",0)!=0;
            foreach(bool industrial in new[]{false,true})
            foreach(var kind in new[]{Kind.Midrise,Kind.Slab,Kind.Highrise,Kind.Rowhouse})
            {
                if(industrial && kind==Kind.Rowhouse)continue;
                var site=new CityBuilding { Kind=kind,Width=26,Depth=17,Storeys=kind==Kind.Highrise?31:8 };
                int trials=quick?3:20;
                var signatures=new[]{new HashSet<ulong>(),new HashSet<ulong>(),new HashSet<ulong>()};
                foreach(string family in families)
                {
                    var sheet=new Mesh[trials];
                    var band=CityModernModels.StyleOf(family);
                    var style=TownArchitecture.StyleOf(family);
                    try
                    {
                        for(int i=0;i<trials;i++)
                        {
                            var high=new CityLandmarkSpec(site,12+i,0,2,band,industrial,family:style);
                            for(int lod=0;lod<3;lod++)
                            {
                                var s=new CityLandmarkSpec(site,12+i,0,lod,band,industrial,family:style);
                                Check(high.Lower(lod).Key==s.Key && keys.Add(s.Key),"skyline cache collision "+family+" "+kind+" "+s.Key);
                                var model=new CityLandmarkGeometry(s).Build(false);
                                try
                                {
                                    VerifyPlot(s,model,family);
                                    if(!signatures[lod].Add(BuildingSignature(model)))duplicates++;
                                    peak=Math.Max(peak,(int)model.GetIndexCount(0)/3);
                                    total++;
                                }
                                finally {if(lod==2)sheet[i]=model;else UnityEngine.Object.Destroy(model);}
                            }
                        }
                        if(!quick && catalogue)ArchitectureStudio(sheet,$"sky-{kind}-{family}-E{(industrial?4:5)}");
                        else if(!quick && !industrial && (kind==Kind.Midrise || kind==Kind.Highrise))
                            ArchitectureStudio(sheet,(kind==Kind.Midrise?"blocks-":"towers-")+family);
                    }
                    finally {foreach(var model in sheet)if(model)UnityEngine.Object.Destroy(model);}
                    await Frames(1);
                }
                Report($"{kind} industrial={industrial} LOD 0/1/2 unique={signatures[0].Count}/{signatures[1].Count}/{signatures[2].Count} expected={families.Length*trials}");
                Check(duplicates==0,"shared regional tower geometry "+duplicates);
            }
            Report($"Regional tower models={total} duplicate geometry={duplicates} peak={peak} unique keys={keys.Count}");

            // The shop footprint at 6m, and a corner with a metro entrance,
            // leave particularly little room for projecting balconies.
            int constrained=0;
            foreach(string family in families)
            {
                foreach(var kind in new[]{Kind.Midrise,Kind.Rowhouse,Kind.Highrise})
                for(int corner=1;corner<=4;corner++)
                {
                    int edge=kind==Kind.Rowhouse?6:9;
                    var lot=new CityBuilding {Kind=kind,Width=edge,Depth=edge,Storeys=kind==Kind.Highrise?27:4};
                    var spec=new CityLandmarkSpec(lot,31-corner,corner,2,CityModernModels.StyleOf(family),
                        false,kind==Kind.Midrise,255,TownArchitecture.StyleOf(family));
                    var m=new CityLandmarkGeometry(spec).Build(false);
                    try { VerifyPlot(spec,m,family); constrained++; }
                    finally {UnityEngine.Object.Destroy(m);}
                }
                await Frames(1);
            }
            Report($"Narrow and corner parcels checked={constrained}");
        }

        static void VerifyPlot(CityLandmarkSpec spec,Mesh m,string family)
        {
            var b=m.bounds;
            Check(b.size.y>4 && b.size.y<=spec.MaxHeight+.11f &&
                Mathf.Abs(b.center.x)+b.extents.x<=spec.Width*.5f+.07f &&
                Mathf.Abs(b.center.z)+b.extents.z<=spec.Depth*.5f+.07f,
                $"parcel envelope {family} {m.name} {b} max={spec.MaxHeight}");
        }
    }
}
#endif
