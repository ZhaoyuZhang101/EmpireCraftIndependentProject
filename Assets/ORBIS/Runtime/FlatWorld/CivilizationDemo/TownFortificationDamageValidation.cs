#if UNITY_EDITOR
using System.IO;
using Orbis.Flat;
using UnityEngine;

namespace Orbis.Editor
{
    public static partial class TownFortificationArtValidation
    {
        static void CheckBreachBarriers()
        {
            foreach (bool village in new[]{false,true})
            {
                var layout=TownFortifications.For(village);
                for (int i=0;i<layout.Sections.Length;i++)
                {
                    var section=layout.Sections[i];
                    uint bits=1u<<i;
                    var full=TownFortifications.BlockMask(TownFortifications.TotalWork,15);
                    var broken=TownFortifications.TraversalMask(TownFortifications.BlockMask(TownFortifications.TotalWork,15,0,bits),bits);
                    float beforeFoundation=i*TownFortifications.SecondsPerSection;
                    uint earlier=TownFortifications.BlockMask(beforeFoundation,0,0,bits);
                    if (TownFortifications.TraversalMask(earlier,bits,beforeFoundation)!=earlier)
                        throw new InvalidDataException("An unbuilt or reset curtain kept invisible rubble: "+i);
                    bool Hit(int k,float x,ulong active)
                    {
                        var delta=layout.Sections[k].Tangent*x;
                        return layout.Intersections(layout.BreachPoint(k,-1)+delta,layout.BreachPoint(k,1)+delta,active)!=0;
                    }
                    if (!Hit(i,0,full)) throw new InvalidDataException("Initial wall or shut gate is open: "+i);
                    if (section.Gate)
                    {
                        if (!Hit(i,0,broken) || full!=(uint)broken) throw new InvalidDataException("Damage removed a gate: "+i);
                        continue;
                    }
                    float clear=layout.BreachClearHalfWidth(i);
                    if (clear<.375f || Hit(i,0,broken) || Hit(i,clear-.008f,broken) || Hit(i,-clear+.008f,broken) ||
                        !Hit(i,clear+.008f,broken) || !Hit(i,-clear-.008f,broken))
                        throw new InvalidDataException($"Breach clearance or rubble differs: village={village}, section={i}");
                    for (int j=0;j<layout.Sections.Length;j++)
                        if (j!=i && !Hit(j,0,broken)) throw new InvalidDataException($"Breach {i} opened adjacent section {j}");
                }
            }
        }

        static void CheckWallDamage(string family,bool village,int tier,bool simple,int seed)
        {
            int side=seed%TownFortifications.Sides, j=(seed/4)%4;
            if (j>=2) j++;
            float length=TownFortifications.For(village).Sections[side*TownFortifications.SectionsPerSide+j].Length;
            float half=length*.5f, end=TownFortifications.BreachEndWidth(length);
            string name=$"{family}, village={village}, tier={tier}, regional={simple}, side={side}, section={j}";
            int previous=int.MaxValue;
            for (int stage=0;stage<=3;stage++)
            {
                var mesh=TownArchitecture.FortSectionMesh(family,village,side,j,simple,tier,0,stage);
                var v=mesh.vertices; var t=mesh.triangles;
                if (stage==3)
                {
                    float depth=TownFortifications.CurtainHalfDepth(village);
                    for(int i=0;i<t.Length;i+=3)
                    {
                        var a=v[t[i]]; var b=v[t[i+1]]; var c=v[t[i+2]];
                        float lo=Mathf.Min(a.x,Mathf.Min(b.x,c.x)), hi=Mathf.Max(a.x,Mathf.Max(b.x,c.x));
                        if (lo < half-end-.001f && hi > -half+end+.001f)
                            throw new InvalidDataException("A surviving triangle bridges the aperture: "+name);
                    }
                    if (mesh.bounds.max.y>.84f || mesh.bounds.max.y<.29f ||
                        Mathf.Abs(mesh.bounds.min.x+half)>.001f || Mathf.Abs(mesh.bounds.max.x-half)>.001f ||
                        Mathf.Abs(mesh.bounds.min.z+depth)>.001f || Mathf.Abs(mesh.bounds.max.z-depth)>.001f)
                        throw new InvalidDataException("Rubble dimensions differ from the navigation barriers: "+name);
                }
                // Sample the exterior face beneath the gallery in both LODs.
                int covered=0;
                for (int ix=-2;ix<=2;ix++)
                for (int iy=0;iy<8;iy++)
                    if (ExteriorFaceAt(v,t,ix*Mathf.Min(.15f,length*.035f)+.013f,.66f+iy*.24f)) covered++;
                if (covered>=previous || (covered==0)!=(stage==3))
                    throw new InvalidDataException($"Wall face did not recede at damage {stage}: {covered}/{previous}, {name}");
                previous=covered;
            }
        }

        static bool ExteriorFaceAt(Vector3[] v,int[] t,float x,float y)
        {
            for (int i=0;i<t.Length;i+=3)
            {
                var a=v[t[i]]; var b=v[t[i+1]]-a; var c=v[t[i+2]]-a;
                float det=b.x*c.y-b.y*c.x;
                if (Mathf.Abs(det)<1e-7f) continue;
                float u=((x-a.x)*c.y-(y-a.y)*c.x)/det, w=(b.x*(y-a.y)-b.y*(x-a.x))/det;
                if (u>=0 && w>=0 && u+w<=1 && a.z+b.z*u+c.z*w<-.14f) return true;
            }
            return false;
        }

        static void CheckDamagedRegionalSide()
        {
            const int side=1,j=1;
            var layout=TownFortifications.For(true);
            var gate=layout.Sections[TownFortifications.GateSection(side)];
            var wing=layout.Sections[side*TownFortifications.SectionsPerSide+j];
            float x=Vector2.Dot(wing.Center-gate.Center,gate.Tangent);
            Mesh owned=null;
            try
            {
                owned=TownArchitecture.FortSideMesh("Aosong",true,side,2,3,0,2<<(2*j));
                if (!ExteriorFaceAt(owned.vertices,owned.triangles,x,.66f))
                    throw new InvalidDataException("The heavy regional curtain opened early");
                var merged=TownArchitecture.FortSideMesh("Aosong",true,side,2,3,0,3<<(2*j),owned);
                if (merged!=owned || ObstructsPassage(merged.vertices,merged.triangles,Matrix4x4.Translate(Vector3.left*x),
                    layout.BreachClearHalfWidth(side*TownFortifications.SectionsPerSide+j)))
                    throw new InvalidDataException("Regional side kept a collapsed curtain or gallery");
                var intact=TownArchitecture.FortSideMesh("Aosong",true,side,2,3,0);
                if (intact==owned || !ExteriorFaceAt(intact.vertices,intact.triangles,x,.66f))
                    throw new InvalidDataException("A damaged town changed another town's intact regional curtain");
            }
            finally { if (owned) UnityEngine.Object.DestroyImmediate(owned); }
        }

        static void DrawWallDamage()
        {
            string[] names={"Huaxia","Frankish","Viking","Aosong"}, headings={"INTACT","CRACKED","HEAVY","BREACH"};
            int w=Label+4*W,h=Header+names.Length*H;
            var pixels=new Color32[w*h];
            for(int i=0;i<pixels.Length;i++) pixels[i]=paper;
            for(int j=0;j<4;j++) Font(pixels,w,Label+j*W+6,h-20,headings[j]);
            for(int i=0;i<names.Length;i++)
            {
                bool rural=i==2;
                int y=(names.Length-1-i)*H,tier=i%3+1;
                Font(pixels,w,7,y+H/2-4,names[i]);
                for(int stage=0;stage<4;stage++)
                {
                    var card=new Card(W-3,H-3,rural?31f:25f);
                    card.Draw(TownArchitecture.FortSectionMesh(names[i],rural,0,0,i==3,tier,1,stage),Matrix4x4.identity);
                    card.Copy(pixels,w,Label+stage*W+1,y+1);
                }
            }
            Save("wall-damage.png",w,h,pixels);
        }
    }
}
#endif
