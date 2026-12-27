using System.Collections.Generic;
using UnityEngine;
using EmpireCraft.Core;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        // The map shadow caster follows the sun. A small, diffuse patch of
        // contact occlusion anchors feet, wheels and hooves even under clouds.
        readonly List<Vector3> footprintVertices=new(1600);
        readonly List<Vector2> footprintUv=new(1600);
        readonly List<Color32> footprintColours=new(1600);
        readonly List<int> footprintTriangles=new(2400);
        Mesh footprintMesh;
        Material footprintMaterial;
        MeshRenderer footprintRenderer;
        Matrix4x4 fieldSpace;

        void BeginFootprints()
        {
            if (Sim.Theater==EeBattleTheater.Naval) return;
            if (!footprintMesh)
            {
                var shade=Resources.Load<Shader>("ORBIS/CivilizationDemo/TownBattleFooting");
                if(!shade) return;
                footprintMaterial=new Material(shade){ hideFlags=HideFlags.DontSave };
                footprintMesh=new Mesh { name="战阵接地投影",hideFlags=HideFlags.DontSave };
                footprintMesh.MarkDynamic();
                var batch=TownDemoView.Child(root,"战阵接地").gameObject;
                batch.AddComponent<MeshFilter>().sharedMesh=footprintMesh;
                footprintRenderer=batch.AddComponent<MeshRenderer>();
                footprintRenderer.sharedMaterial=footprintMaterial;
                footprintRenderer.shadowCastingMode=ShadowCastingMode.Off;
                footprintRenderer.receiveShadows=false;
            }
            fieldSpace=footprintRenderer.transform.worldToLocalMatrix;
            footprintVertices.Clear(); footprintColours.Clear();
            footprintUv.Clear(); footprintTriangles.Clear();
        }

        void AddFootprint(Transform feet,bool horse,bool wheel,float fallen=0)
        {
            if (!footprintMesh || footprintVertices.Count>=4096) return;
            float width=horse?.59f+.53f*fallen:wheel?.88f:.44f+.12f*fallen;
            float length=horse?1.26f:wheel?1.3f:.41f+.74f*fallen;
            int start=footprintVertices.Count;
            Vector3 centre=fieldSpace.MultiplyPoint3x4(feet.position+feet.up*(scale*.045f));
            if(fallen>0)
                centre-=fieldSpace.MultiplyVector((horse?feet.right*.37f:feet.forward*.29f)*(fallen*scale));
            Vector3 side=fieldSpace.MultiplyVector(feet.right*(scale*width));
            Vector3 along=fieldSpace.MultiplyVector(feet.forward*(scale*length));
            footprintVertices.Add(centre-side-along);
            footprintVertices.Add(centre+side-along);
            footprintVertices.Add(centre+side+along);
            footprintVertices.Add(centre-side+along);
            footprintUv.Add(new Vector2(-1,-1));footprintUv.Add(new Vector2(1,-1));
            footprintUv.Add(new Vector2(1,1));footprintUv.Add(new Vector2(-1,1));
            var shadow=new Color32(8,10,13,horse||wheel?(byte)133:(byte)119);
            for(int k=0;k<4;k++)footprintColours.Add(shadow);
            footprintTriangles.Add(start); footprintTriangles.Add(start+1); footprintTriangles.Add(start+2);
            footprintTriangles.Add(start); footprintTriangles.Add(start+2); footprintTriangles.Add(start+3);
        }

        void EndFootprints()
        {
            if(!footprintRenderer)return;
            footprintRenderer.enabled=footprintVertices.Count>0;
            if(!footprintRenderer.enabled)return;
            footprintMesh.Clear();
            footprintMesh.SetVertices(footprintVertices);
            footprintMesh.SetColors(footprintColours);
            footprintMesh.SetUVs(0,footprintUv);
            footprintMesh.SetTriangles(footprintTriangles,0,true);
        }

        // Six depth-separated billows. Their smooth normals give a continuous
        // view-dependent optical thickness instead of showing the polygon facets.
        static Mesh MakeBillows(bool sand)
        {
            const int rings=6, steps=10;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var colours=new List<Color32>();
            var triangles=new List<int>();
            void Lobe(float x,float y,float z,float r,byte light)
            {
                var centre=new Vector3(x,y,z);
                int start=points.Count;
                Color32 tone=sand ? new Color32(light,(byte)(light*.84f),(byte)(light*.64f),185)
                    : new Color32(light,(byte)(light*.98f),(byte)(light*.94f),193);
                for(int j=0;j<=rings;j++)
                for(int k=0;k<steps;k++)
                {
                    float a=2*Mathf.PI*k/steps, b=Mathf.PI*(j/(float)rings-.5f);
                    var n=new Vector3(Mathf.Cos(b)*Mathf.Cos(a),Mathf.Sin(b),Mathf.Cos(b)*Mathf.Sin(a));
                    points.Add(centre+n*r); normals.Add(n); colours.Add(tone);
                    if(j==rings)continue;
                    int lo=start+j*steps+k, hi=start+j*steps+(k+1)%steps;
                    if(j>0){triangles.Add(lo);triangles.Add(lo+steps);triangles.Add(hi);}
                    if(j+1<rings){triangles.Add(hi);triangles.Add(lo+steps);triangles.Add(hi+steps);}
                }
            }
            Lobe(0,.06f,0,.70f,165);
            Lobe(-.38f,.18f,.09f,.47f,189);
            Lobe(.4f,.24f,-.03f,.52f,176);
            Lobe(.07f,.44f,.15f,.46f,193);
            Lobe(-.14f,.11f,-.40f,.45f,142);
            Lobe(.22f,-.04f,.39f,.41f,157);
            var mesh=new Mesh {name=sand?"尘浪":"战地硝烟",hideFlags=HideFlags.DontSave};
            mesh.SetVertices(points); mesh.SetNormals(normals);
            mesh.SetColors(colours); mesh.SetTriangles(triangles,0,true);
            return mesh;
        }
    }
}
