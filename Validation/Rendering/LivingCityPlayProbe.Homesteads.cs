// -cityMode ArchitectureVariants -homesteads 1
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
        static async Task CheckHomesteads()
        {
            int checkedPlots=0,peak=0;
            var styles=TownArchitecture.SectionFamilies();
            foreach(bool fine in new[]{false,true})
            {
                var all=new HashSet<ulong>();
                foreach(string family in styles)
                {
                    var sheet=new Mesh[20];
                    for(int i=0;i<20;i++)
                    {
                        var house=TownArchitecture.Homestead(family,i,!fine);
                        var m=sheet[i]=CityModernModels.Facility(Kind.House,1,0,family,fine,i);
                        var b=m.bounds;
                        Check(Math.Abs(b.center.x)+b.extents.x<7.01f && Math.Abs(b.center.z)+b.extents.z<5.51f,
                            "oversized homestead "+family+" "+i);
                        Check(b.size.y>2 && b.size.y<15,"house height "+family+" "+b);
                        Check(all.Add(BuildingSignature(m)),"duplicate court or cache alias "+family+" "+i);
                        Check(m==CityModernModels.Facility(Kind.House,1,0,family,fine,i),
                            "unstable dwelling "+family);
                        if(fine)
                        {
                            var shape=TownArchitecture.CottageSection(family,i%3);
                            var yard=TownArchitecture.HomesteadYard(family,i);
                            try
                            {
                                var box=house.bounds;
                                var margin=new Vector3(.025f,.03f,.025f);
                                var lo=yard.bounds.min-(box.min-margin);
                                var hi=(box.max+margin)-yard.bounds.max;
                                Check(lo.x>=0 && lo.z>=0 && hi.x>=0 && hi.z>=0,
                                    $"cutaway moved {family} {i} hull {box} yard {yard.bounds}");
                                Check(shape.Width>0 && shape.Depth>0 &&
                                    Mathf.Abs(shape.Entry)+.14f<shape.Width*.5f,"bad threshold "+family+" "+i);
                            }
                            finally {UnityEngine.Object.Destroy(yard);}
                        }
                        peak=Math.Max(peak,(int)m.GetIndexCount(0)/3);
                        checkedPlots++;
                    }
                    if(fine)ArchitectureStudio(sheet,"court-"+family);
                    await Frames(1);
                }
                Report($"Courts detail={fine} {all.Count}/{20*styles.Length} geometries");
            }
            Report($"Homesteads total={checkedPlots} peak={peak}");
        }
    }
}
#endif
