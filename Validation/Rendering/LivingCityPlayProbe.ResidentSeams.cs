// Topology check for the actual street mesh, including distant and mounted fits.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void CheckResidentSeams()
        {
            int count=0,peak=0,light=0;
            foreach(var family in TownArchitecture.SectionFamilies())
            for(int look=0;look<6;look++)
            for(int mode=look<2?0:1;mode<=3;mode++)
            {
                var p=new ResidentPattern(family,look,mode!=0,mode>=2,mode==3);
                int tris=p.Faces.Length/3;
                if(mode==0)light=Math.Max(light,tris);
                else peak=Math.Max(peak,tris);
                var edges=new HashSet<(int a,int b)>();
                var connected=new Dictionary<int,int>();
                int Find(int a)
                {
                    while(connected[a]!=a)a=connected[a];
                    return a;
                }
                void Pair(int a,int b)
                {
                    if(!edges.Remove((b,a)))Check(edges.Add((a,b)),"double oriented seam edge");
                    if(!connected.ContainsKey(a))connected.Add(a,a);
                    if(!connected.ContainsKey(b))connected.Add(b,b);
                    connected[Find(a)]=Find(b);
                }
                int weights=0;
                for(int i=0;i<p.Points.Length;i++)
                {
                    var part=p.Parts[i];
                    Check(part.w==19 || part.w>=24,"obsolete resident component");
                    Check(Mathf.Abs(p.Normals[i].sqrMagnitude-1)<.001f,"bad surface normal");
                    if(p.Fabrics[i].w>0)
                    {
                        int joint=(int)p.Fabrics[i].w>>8;
                        Check(joint<=(mode==3?280:242),"bad second joint");
                        weights++;
                    }
                }
                for(int i=0;i<p.Faces.Length;i+=3)
                {
                    int a=p.Faces[i],b=p.Faces[i+1],c=p.Faces[i+2];
                    var u=p.Points[b]-p.Points[a];var v=p.Points[c]-p.Points[a];
                    if(Vector3.Cross(u,v).sqrMagnitude<=1e-21f)throw new InvalidOperationException("collapsed bind triangle "+p.Parts[a]);
                    // Boots, head, hats and cargo have independent seams.
                    // The trousers, neck, trunk, sleeves and palms form one
                    // connected, closed and consistently oriented surface.
                    bool body(int k)=>p.Parts[k].w is 24 or 25 or 26 or 31;
                    if(!body(a) || !body(b) || !body(c))continue;
                    Pair(a,b);Pair(b,c);Pair(c,a);
                }
                Check(edges.Count==0,"open armhole, crotch or wrist");
                int root=-1;
                foreach(var pair in connected)
                {
                    if(p.Parts[pair.Key].w==26)continue; // ears and curled thumbs
                    if(root<0)root=Find(pair.Key);
                    Check(Find(pair.Key)==root,"disconnected item of clothing");
                }
                Check(weights>32 && root>=0,"missing joint influence");
                count++;
            }
            Check(light<1500 && peak<5200,$"character triangle budget exceeded {peak}/{light}");
            Report($"SEWN {count} patterns. One continuous suit and limbs, paired directed edges, two-joint blends, max triangles near={peak} far={light}");
        }
    }
}
#endif
