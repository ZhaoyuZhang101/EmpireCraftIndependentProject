// -cityMode ArchitectureVariants -interiorDesigns 1. Signatures use only
// 3-D positions, never colours, UVs, instance IDs or model names.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckRegionalRooms()
        {
            var families=TownArchitecture.SectionFamilies();
            bool quick=FilmOption("-quick",0)!=0;
            bool catalogue=FilmOption("-fullCatalog",0)!=0;
            int duplicates=0,total=0,peak=0,outside=0,round=0;
            for(int era=0;era<6;era++)
            {
                if(quick && era!=3)continue;
                var group=new HashSet<ulong>();
                foreach(string family in families)
                {
                    var sheet=new Mesh[20];
                    var fixtures=new HashSet<ulong>();
                    var style=TownArchitecture.ResolveAcademyStyle(family);
                    try
                    {
                        for(int j=0;j<20;j++)
                        {
                            int sides=0;
                            if(era==0)
                                sides=TownArchitecture.CampWallStyle(family)?
                                    TownArchitecture.CottageSection(family,0).Sides:
                                    CityModernModels.HutSection(CityModernModels.StyleOf(TownArchitecture.StyleOf(family).ToString()),0).Sides;
                            var art=new CityInteriorArt(CityInteriorUse.Residence,era,style,(uint)(1000+j),
                                1,1,polygon:sides,family:family);
                            var m=sheet[j]=art.Furnish(keepCpuCopy:true);
                            Check(fixtures.Add(FittingSignature(m,art.FurnitureStart)),
                                $"same residential fittings {family} E{era} #{j}");
                            if(sides>0)
                            {
                                round++;
                                // The inner face of each wall is 86 mm
                                // inside its polygonal centre line.
                                var points=m.vertices;var indices=m.triangles;
                                float error=0;
                                var worst=Vector3.zero;
                                for(int k=0;k<sides;k++)
                                {
                                    float angle=(k+.5f)*Mathf.PI*2/sides;
                                    var normal=new Vector3(Mathf.Cos(angle)/5,0,Mathf.Sin(angle)/4);
                                    float limit=Mathf.Cos(Mathf.PI/sides)-.086f*normal.magnitude;
                                    for(int i=art.FurnitureStart;i<indices.Length;i++)
                                    {
                                        var p=points[indices[i]];
                                        float over=(Vector3.Dot(p,normal)-limit)/normal.magnitude;
                                        if(over>error){worst=p;error=over;}
                                    }
                                }
                                if(error>.001f)
                                {
                                    if(j==0 || outside<3)Report($"FURNITURE {family} {j} {sides} sides protrudes {error:F4}m at {worst}");
                                    outside++;
                                }
                            }
                            if(!group.Add(BuildingSignature(m)))duplicates++;
                            total++;
                            peak=Math.Max(peak,(int)(m.GetIndexCount(0)/3));
                            Check(m.bounds.size.x<10.5f && m.bounds.size.z<8.5f &&
                                m.bounds.size.y<3.96f,"room footprint "+family+" "+m.bounds);
                        }
                        if(catalogue || era==3 && (!quick || family=="Arab" || family=="Huaxia") ||
                            (era==0 || era==5) && family is "Huaxia" or "Japan" or "Zulu")
                            ArchitectureStudio(sheet,$"rooms-{family}-E{era}",true);
                    }
                    finally{foreach(var model in sheet)if(model)UnityEngine.Object.Destroy(model);}
                    await Frames(1);
                }
                Report($"INTERIOR E{era} geometries {group.Count}/{families.Length*20}");
            }
            Report($"INTERIOR total={total} duplicate geometry={duplicates} peak={peak} round={round} outside={outside}");
            Check(round==0 && quick || round>0 && outside==0,"furniture outside round wall");
            Check(duplicates==0,"interior layouts differ only by tint");
        }
    }
}
#endif
