// -cityMode ArchitectureVariants -cultures 1. All street and distant shapes.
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
        static async Task CheckRegionalDwellings()
        {
            var families=TownArchitecture.SectionFamilies();
            int clashes=0,checkedModels=0,peak=0;
            bool fast=FilmOption("-quick",0)!=0;
            bool catalogue=FilmOption("-fullCatalog",0)!=0;
            await CheckFirstHomes(families,fast);
            if(FilmOption("-hutsOnly",0)!=0)return;
            for(int era=1;era<=5;era++)
            {
                if(fast && era!=3)continue;
                foreach(var kind in new[]{Kind.House,Kind.Rowhouse,Kind.Villa})
                {
                    if(fast && kind!=Kind.House)continue;
                    foreach(bool fine in new[]{true,false})
                    {
                        var global=new HashSet<ulong>();
                        foreach(string family in families)
                        {
                            var all=new HashSet<ulong>();
                            Mesh[] sheet=new Mesh[20];
                            try
                            {
                                for(int i=0;i<20;i++)
                                {
                                    var m=sheet[i]=CityStreetHouses.Build(family,era,kind,6+i,fine);
                                    var id=BuildingSignature(m);
                                    if(fine)Check(CityStreetHouses.TryFittings(m,out var door) &&
                                        Mathf.Abs(door.FrontDoor)+door.DoorWidth*.5f<=door.HalfWidth,"bad entrance "+m.name);
                                    Check(m.bounds.size.x<12 && m.bounds.size.z<12,"building too large "+m.name);
                                    int tris=(int)m.GetIndexCount(0)/3;
                                    peak=Math.Max(peak,tris);
                                    Check(tris<4200,"building budget "+m.name);
                                    if(!global.Add(id))clashes++;
                                    all.Add(id);checkedModels++;
                                }
                                if(fine && catalogue)ArchitectureStudio(sheet,$"{kind}-{family}-E{era}");
                                else if(fine && kind==Kind.House && era==3 && (!fast || family=="Arab" || family=="Egypt"))
                                    ArchitectureStudio(sheet,"homes-"+family);
                                if(all.Count<20)Report($"only {all.Count} unique designs {family} E{era} {kind} detail={fine}");
                            }
                            finally {foreach(var m in sheet)if(m)UnityEngine.Object.Destroy(m);}
                            await Frames(1);
                        }
                        Report($"E{era} {kind} detail={fine} unique={global.Count}/{families.Length*20}");
                    }
                }
            }
            Report($"families={families.Length} models={checkedModels} duplicate geometry={clashes} peak={peak}");
            Check(clashes==0,"regional house shells still shared across cultures");
        }

        static async Task CheckFirstHomes(string[] families,bool fast)
        {
            int models=0,peak=0;
            foreach(bool hall in new[]{false,true})
            foreach(bool fine in new[]{false,true})
            {
                var group=new HashSet<ulong>();
                foreach(var family in families)
                {
                    bool lodge=TownArchitecture.CampWallStyle(family);
                    var sheet=new Mesh[20];
                    var selected=new HashSet<ulong>();
                    for(int i=0;i<20;i++)
                    {
                        var m=sheet[i]=hall?CityModernModels.Longhouse(family,1000u+(uint)i,fine):
                            lodge?TownArchitecture.CampLodge(family,i+3,!fine):CityModernModels.Hut(family,i+3);
                        Check(m,"missing first home "+family);
                        int triangles=(int)(m.GetIndexCount(0)/3);
                        Check(triangles>0 && triangles<4000,"early dwelling budget "+m.name);
                        peak=Math.Max(peak,triangles);
                        if(hall)
                        {
                            var bounds=m.bounds;
                            Check(Mathf.Abs(bounds.size.x-18.2f)<.01f && Mathf.Abs(bounds.size.z-10.2f)<.01f,
                                "clan hall footprint "+m.name+" "+bounds);
                        }
                        ulong hash=BuildingSignature(m);
                        selected.Add(hash);group.Add(hash);models++;
                    }
                    Check(selected.Count==20,"early dwelling shared patterns "+family+" "+selected.Count+" hall="+hall+" close="+fine);
                    if(fine && (!fast || family is "Arab" or "Huaxia" or "Zulu" or "Youmu"))
                        ArchitectureStudio(sheet,(hall?"longhouse-":"hut-")+family);
                    await Frames(1);
                }
                Report($"ORIGINS hall={hall} close={fine} {group.Count}/{20*families.Length} shapes");
                Check(group.Count==20*families.Length,"shared origins "+group.Count);
            }
            Report($"ORIGINS models={models} peak={peak} close/atlas checked separately");
        }
    }
}
#endif
