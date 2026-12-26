// -cityMode ArchitectureVariants -tradeDesigns 1
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Use=Orbis.Flat.CityInteriorUse;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Ignore floors, material changes, colour variations and the room
        // envelope. A different paving bond alone is not a different set of
        // furniture. Sample the above-floor indexed shape on a 1 cm grid.
        static ulong FittingSignature(Mesh mesh,int first)
        {
            var points=mesh.vertices;
            var indices=mesh.triangles;
            ulong code=14695981039346656037UL;
            void Mix(float n)=>code=unchecked((code^(uint)Mathf.RoundToInt(n*100))*1099511628211UL);
            for(int i=first;i<indices.Length;i++)
            {
                var p=points[indices[i]];
                if(p.y<.18f)continue;
                Mix(p.x);Mix(p.y);Mix(p.z);
            }
            return code;
        }

        static async Task CheckVenueFurnishings()
        {
            var families=TownArchitecture.SectionFamilies();
            int total=0,peak=0;
            foreach(Use use in new[]{Use.Palace,Use.Concert,Use.Athletics,Use.Observation})
            {
                int era=use==Use.Palace?3:5;
                var group=new HashSet<ulong>();
                foreach(string family in families)
                {
                    var sheet=new Mesh[20];
                    var layouts=new HashSet<ulong>();
                    var style=TownArchitecture.ResolveAcademyStyle(family);
                    try
                    {
                        for(int i=0;i<sheet.Length;i++)
                        {
                            uint seed=(uint)(1000+i);
                            Mesh m;
                            int first;
                            if(use==Use.Palace)
                            {
                                m=TownArchitecture.CityRoyalHallMesh(style,family,seed);
                                first=0;
                            }
                            else
                            {
                                // Identical envelope for all twenty. Changing the
                                // stadium radius must not count as new equipment.
                                CityInteriorDeck deck=use switch
                                {
                                    Use.Athletics=>new(CityLandmarkKind.Stadium,28,24,1,1,0),
                                    Use.Observation=>new(CityLandmarkKind.Observatory,18,18,1,1,0),
                                    _=>default
                                };
                                var art=new CityInteriorArt(use,era,style,seed,1,1,polygon:deck.Sides,
                                    venue:deck,family:family);
                                m=art.Furnish(keepCpuCopy:true);
                                first=art.FurnitureStart;
                            }
                            sheet[i]=m;
                            var s=m.bounds.size;
                            Check(s.y>1 && s.y<6.21f && s.x<25 && s.z<22,$"bad venue {use} {family} #{i}: {s}");
                            Check(group.Add(BuildingSignature(m)),$"same venue {use} {family} #{i}");
                            Check(layouts.Add(FittingSignature(m,first)),$"same seating {use} {family} #{i}");
                            peak=Math.Max(peak,(int)m.GetIndexCount(0)/3);total++;
                        }
                        ArchitectureStudio(sheet,$"workplace-{family}-{use}",true);
                    }
                    finally {foreach(var m in sheet)if(m)UnityEngine.Object.Destroy(m);}
                    await Frames(1);
                }
                Report($"{use} E{era} {group.Count}/{families.Length*20} regional finishes");
            }
            Report($"Special venues={total} peak={peak}");
        }

        static async Task CheckRegionalWorkplaces()
        {
            var families=TownArchitecture.SectionFamilies();
            int total=0,peak=0,walls=0,shortfalls=0;
            bool quick=FilmOption("-quick",0)!=0;
            bool publishAll=FilmOption("-allRooms",0)!=0;
            // Palace courtyards, stadiums and other radial venues have their
            // own geometry. Test the regular rooms used by the street camera.
            foreach(Use use in Enum.GetValues(typeof(Use)))
            {
                if(use is Use.Residence or Use.Palace or Use.Observation or Use.Athletics or Use.Concert)continue;
                if(quick && use is not (Use.Forge or Use.Hospital or Use.Civic or Use.Office))continue;
                int era=use is Use.Factory or Use.Hospital or Use.Office or Use.Station or Use.Coffee or
                    Use.Supermarket or Use.Parcel or Use.School or Use.Metro or Use.Depot?5:3;
                var group=new HashSet<ulong>();
                foreach(string family in families)
                {
                    var sheet=new Mesh[20];
                    var layouts=new HashSet<ulong>();
                    var style=TownArchitecture.ResolveAcademyStyle(family);
                    try
                    {
                        for(int i=0;i<20;i++)
                        {
                            var art=new CityInteriorArt(use,era,style,(uint)(1000+i),1,1,family:family);
                            var m=sheet[i]=art.Furnish(keepCpuCopy:true);
                            var s=m.bounds.size;
                            Check(s.y>1 && s.y<7 && s.x<15 && s.z<14,$"abnormal workplace bounds {family} {use} {s}");
                            if(!group.Add(BuildingSignature(m)))throw new InvalidOperationException($"same shop {use} {family} #{i}");
                            layouts.Add(FittingSignature(m,art.FurnitureStart));
                            peak=Math.Max(peak,(int)m.GetIndexCount(0)/3);total++;
                            if(i%5==0)
                            {
                                var wall=art.UpperWall(i/5);
                                try
                                {
                                    Check(wall && wall.bounds.size.y<=2.5f,"bad wall "+wall.name);
                                    walls++;
                                }
                                finally {if(wall)UnityEngine.Object.Destroy(wall);}
                            }
                        }
                        if(layouts.Count!=20)
                        {
                            shortfalls++;
                            if(family=="Huaxia" || shortfalls<4)Report($"FURNITURE {family}/{use} {layouts.Count}/20");
                        }
                        if(publishAll || family is "Huaxia" or "Arab" or "Western" ||
                            !quick && use is Use.Civic or Use.Academy or Use.Bakery or Use.Office)
                            ArchitectureStudio(sheet,$"workplace-{family}-{use}",true);
                    }
                    finally {foreach(var m in sheet)if(m)UnityEngine.Object.Destroy(m);}
                    await Frames(1);
                }
                Report($"{use} E{era} {group.Count}/{families.Length*20} regional finishes");
            }
            Report($"Workplaces={total} walls={walls} peak={peak} furnitureShortfalls={shortfalls}");
            Check(shortfalls==0,"repeated shop furnishings excluding floor");
        }
    }
}
#endif
