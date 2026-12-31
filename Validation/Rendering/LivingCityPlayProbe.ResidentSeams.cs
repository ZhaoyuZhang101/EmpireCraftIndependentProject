// Topology check for the street, studio, infantry and mounted meshes.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Both the hair base and the main hat are disks with one open rim.
        // A missing crown fan or a split along the back adds another boundary.
        static void CheckHeadShell(ResidentPattern p,int kind,int vertices)
        {
            // Portrait-only folds and emblems have their own open edges.
            bool InShell(int i)=>p.Parts[i].w==kind && (kind==29 || p.Fabrics[i].y<20);
            var edges=new HashSet<(int a,int b)>();
            void Edge(int a,int b)
            {
                if(!edges.Remove((b,a)))Check(edges.Add((a,b)),"reversed hair or hat seam");
            }
            int faces=0;
            for(int i=0;i<p.Faces.Length;i+=3)
            {
                int a=p.Faces[i],b=p.Faces[i+1],c=p.Faces[i+2];
                bool x=InShell(a),y=InShell(b),z=InShell(c);
                if(!x && !y && !z)continue;
                Check(x && y && z,"triangle crosses hair or hat boundary");
                Edge(a,b);Edge(b,c);Edge(c,a);
                faces++;
            }
            // Euler's formula for a triangulated disk, including its rim.
            Check(edges.Count>=3 && faces+edges.Count==2*vertices-2,
                kind==29?"open scalp or detached hair root":"split hat or missing crown");
            var rim=new Dictionary<int,int>();
            int start=-1;
            foreach(var edge in edges)
            {
                if(kind==32)Check(((int)p.Parts[edge.a].z>>9)==0,"open edge above hat lining");
                Check(!rim.ContainsKey(edge.a),"branched hair or hat rim");
                rim.Add(edge.a,edge.b);
                start=edge.a;
            }
            int current=start;
            do
            {
                Check(rim.TryGetValue(current,out int next),"broken hair or hat rim");
                rim.Remove(current);
                current=next;
            } while(current!=start);
            Check(rim.Count==0,"multiple hair or hat openings");
        }

        static void CheckResidentSeams()
        {
            int count=0,peak=0,light=0,field=0,studio=0;
            foreach(var family in TownArchitecture.SectionFamilies())
            for(int look=0;look<6;look++)
            for(int mode=look<2?0:1;mode<=4;mode++)
            {
                bool duty=mode==2 || mode==3;
                bool mounted=mode==3, fullFace=mode==4;
                var regiment=mounted ? EeUnitId.HeavyCataphract : EeUnitId.IronSwordsman;
                var p=new ResidentPattern(family,look,mode!=0,duty,mounted,regiment,portrait:fullFace);
                int tris=p.Faces.Length/3;
                if(mode==0)light=Math.Max(light,tris);
                else if(mode==1)peak=Math.Max(peak,tris);
                else if(fullFace)studio=Math.Max(studio,tris);
                else field=Math.Max(field,tris);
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
                int weights=0,sash=0,layers=0,skirt=0;
                // FieldDress replaces material numbers on suit and boots with
                // armoured surfaces. The sewn body always precedes Portrait().
                int portrait=Array.FindIndex(p.Parts,part=>part.w==28);
                Check(portrait>0,"missing resident head");
                int helm=mounted?280:242;
                int face=0,left=0,right=0,hatRings=0;
                int scalp=0,cap=0,helmet=0;
                var hatRows=new int[18];
                int profile=(int)p.Parts[portrait].z&511;
                bool backCurve=false;
                var lids=new HashSet<Vector3>();
                var eyes=new List<Vector3>();
                for(int i=0;i<p.Points.Length;i++)
                {
                    var part=p.Parts[i];
                    Check(part.w==19 || part.w>=24,"obsolete resident component");
                    Check(Mathf.Abs(p.Normals[i].sqrMagnitude-1)<.001f,"bad surface normal");
                    int piece=(int)part.z>>9;
                    if(part.w is 29 or 30 or 32 or 33 or 35 or 36 or 37 or 38)
                    {
                        Check(part.x==helm && ((int)part.z&511)==profile,
                            "hair or headwear detached from fitted head");
                        // A free lock below the binding may follow the neck.
                        // Tress starts the blend 24% from the root, up to 84%.
                        var hairSkin=p.Fabrics[i];
                        if(!duty && (part.w==30 || part.w==35) && hairSkin.y>=0 && hairSkin.y<.76f)
                        {
                            int packed=(int)hairSkin.w;
                            Check(packed==hairSkin.w && (packed>>8)==18 && (packed&255)>0 && (packed&255)<=214,
                                "unexpected joint or weight on a free lock");
                        }
                        else Check(hairSkin.w==0,"movement on a rigid hair root, tie or hat");
                        if(part.w==29)scalp++;
                    }
                    if(part.w>=40 && part.x==helm)helmet++;
                    if(part.w==28)
                    {
                        Check(part.x==helm && piece<=2 && p.Fabrics[i].w==0,"bad portrait socket");
                        face|=1<<piece;
                        if(piece==0)lids.Add(p.Points[i]);
                        else if(piece==1)eyes.Add(p.Points[i]);
                    }
                    if(part.w==32)
                    {
                        var f=p.Fabrics[i];
                        Check(part.x==helm && piece<=6 && Mathf.Abs(f.x*f.x+f.z*f.z-1)<.001f,
                            "bad hat pivot or course");
                        // The shader reads a dense 18-row table. Only the
                        // separate portrait ornaments may use higher values.
                        if(f.y>=20)Check(fullFace && piece==4,"unexpected hat ornament");
                        else
                        {
                            Check(f.y>=0 && f.y<hatRows.Length && f.y==(int)f.y,"invalid hat profile index");
                            hatRows[(int)f.y]++;
                            cap++;
                        }
                        hatRings|=1<<piece;
                    }
                    if(part.w==39)
                    {
                        layers|=1<<piece;
                        if(piece==1)
                        {
                            var uv=p.Fabrics[i];
                            // The two folded lips alone make a straight chord through the back.
                            backCurve|=uv.y>.2f && uv.y<.8f && uv.z<-.8f;
                        }
                    }
                    if(part.w==34)skirt|=1<<piece;
                    if(part.w==39 && piece==0)
                    {
                        var uv=p.Fabrics[i];
                        Check(part.x==20 && ((int)uv.w>>8)==19,"sash detached from hip or waist");
                        Check(uv.y>=0 && uv.y<=1 && Mathf.Abs(uv.x*uv.x+uv.z*uv.z-1)<.001f,"bad sash coordinates");
                        sash++;
                    }
                    if(p.Fabrics[i].w>0)
                    {
                        int joint=(int)p.Fabrics[i].w>>8;
                        Check(joint<=(duty?302:242),"bad second joint");
                        weights++;
                    }
                }
                foreach(var eye in eyes)
                {
                    if(!lids.Contains(eye))continue;
                    if(eye.x<.026f)left++;else right++;
                }
                Check((lids.Count>2000)==fullFace,"wrong head detail level");
                Check(face==7 && left>=4 && right==left,"cornea detached from eyelid, missing face or brow");
                // The distant cap drops rings 3 and 5. Retain both edges of the brim.
                Check(hatRings==(duty?0:mode==0?87:127),"incomplete hat or hat under helmet");
                Check((helmet>0)==duty,"missing helmet or helmet on civilian");
                CheckHeadShell(p,29,scalp);
                if(!duty)
                {
                    int rows=0;
                    foreach(int n in hatRows)
                    {
                        if(n==0)continue;
                        Check(n==hatRows[0],"hat course width differs from lining");
                        rows++;
                    }
                    Check(rows==(fullFace?18:mode==0?5:9),"wrong hat profile detail level");
                    CheckHeadShell(p,32,cap);
                }
                Check(duty || backCurve,"missing bend over the shoulder blades");
                Check(!duty ? layers==(mode==0?63:255) && skirt==7 : layers==0 && skirt==0,
                    "missing garment layer or civilian layer on duty");
                int headwear=0;
                for(int i=0;i<p.Faces.Length;i+=3)
                {
                    int a=p.Faces[i],b=p.Faces[i+1],c=p.Faces[i+2];
                    var u=p.Points[b]-p.Points[a];var v=p.Points[c]-p.Points[a];
                    if(Vector3.Cross(u,v).sqrMagnitude<=1e-21f)throw new InvalidOperationException("collapsed bind triangle "+p.Parts[a]);
                    var part=p.Parts[a];
                    if(part.w is 29 or 30 or 32 or 33 or 35 or 36 or 37 or 38 || part.w>=40 && part.x==helm)headwear++;
                    if(a>=portrait || b>=portrait || c>=portrait)continue;
                    Pair(a,b);Pair(b,c);Pair(c,a);
                }
                // Reserve the additional triangles for locks and headgear. The
                // sewn body, head, weapons and mount retain their previous limits.
                int baseLimit=fullFace?9388:duty?10668:mode==0?1242:4252;
                int detailLimit=fullFace?5800:duty?1250:mode==0?254:1080;
                Check(tris-headwear<=baseLimit && headwear<=detailLimit && p.Points.Length<65536,
                    $"mesh budget {family}/{look}/{mode}: base={tris-headwear} hair and headwear={headwear}");
                Check(duty?sash==0:sash>0,"misplaced civilian sash");
                Check(edges.Count==0,"open armhole, crotch or wrist");
                int root=-1;
                foreach(var pair in connected)
                {
                    // Shoes, curled fingers and thumbs are closed separately.
                    // The remainder must be a single component.
                    var part=p.Parts[pair.Key];
                    int bone=(int)part.x-(mounted?245:0);
                    if(part.w==26 || bone==7 || bone==16)continue;
                    if(root<0)root=Find(pair.Key);
                    Check(Find(pair.Key)==root,"disconnected item of clothing");
                }
                Check(weights>32 && root>=0,"missing joint influence");
                count++;
            }
            Check(light<1500 && peak<5350,$"character triangle budget exceeded {peak}/{light}");
            Check(field<11980,"field dress triangle budget exceeded "+field);
            Check(studio<15200,"portrait triangle budget exceeded "+studio);
            Report($"SEWN {count} patterns. One continuous suit and limbs, paired directed edges, two-joint blends, max triangles near={peak} far={light} duty={field} studio={studio}");
        }
    }
}
#endif
