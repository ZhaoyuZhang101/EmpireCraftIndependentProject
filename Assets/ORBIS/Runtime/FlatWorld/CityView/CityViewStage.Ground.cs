using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class CityViewStage
    {
        // One ground receiver for the entire view. Project just the downstream
        // edges. Their shared vertex never doubles the darkness of a corner.
        Material shadowInk;
        sealed class Silhouettes
        {
            readonly Batch strip=new();
            readonly List<Vector4> phases=new();
            public void Project(Vector3 a,Vector3 b,float height,Vector4 curve)
            {
                a.y=b.y=.232f;
                curve.y=height;
                var dark=new Color32(0,86,0,255);
                var end=new Color32(255,48,0,255);
                int i=strip.V.Count;
                strip.Quad(a,b,b,a,dark);
                strip.C[i+2]=strip.C[i+3]=end;
                for(int n=0;n<4;n++)phases.Add(curve);
            }

            public void Plot(Vector3 centre,Quaternion rotation,Vector3 size,Vector4 curve)
            {
                var x=rotation*Vector3.right*(size.x*.468f);
                var z=rotation*Vector3.forward*(size.z*.468f);
                if(x.x*.60f-x.z*.80f<0)x=-x;
                if(z.x*.60f-z.z*.80f<0)z=-z;
                var corner=centre+x+z;
                float shadow=size.y*.77f;
                Project(corner-z*2,corner,shadow,curve);
                Project(corner-x*2,corner,shadow,curve);
            }

            public Mesh Finish()
            {
                if(strip.V.Count==0)return null;
                var mesh=strip.ToMesh("CityView / Footprint shade");
                mesh.SetUVs(0,phases);
                var bounds=mesh.bounds;
                bounds.Expand(520);
                mesh.bounds=bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
        Silhouettes shade;

        void SealGroundShadows()
        {
            var mesh=shade.Finish();
            shade=null;
            if(!mesh)return;
            VertexCount+=mesh.vertexCount;
            meshes.Add(mesh);
            var go=new GameObject(mesh.name){layer=StageLayer,hideFlags=HideFlags.DontSave};
            go.transform.SetParent(root.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=go.AddComponent<MeshRenderer>();
            mr.sharedMaterial=shadowInk;
            mr.shadowCastingMode=ShadowCastingMode.Off;
            mr.receiveShadows=false;
            parts.Add(go);
        }

        // Parcels may surround an inlet. Paint water after their ground fill,
        // below surveyed roads and bridge decks. Full-water spans merge into
        // one strip. Only shoreline triangles call the exact terrain sampler.
        static void Waterfront(Batch flats,CityGrowth city)
        {
            const float y=.204f;
            var f=city.Field;
            var terrain=city.Site.Terrain;
            var bank=new Color32(113,164,194,255);
            var edge=new Dictionary<(int,int),Vector3>();
            var poly=new Vector3[4];
            var colours=new Color32[4];
            Vector3 Wet(int n)=>P(f.CentreOf(n),y);
            Vector3 Edge(int wet,int dry)
            {
                if(edge.TryGetValue((wet,dry),out var p))return p;
                var a=f.CentreOf(wet);var b=f.CentreOf(dry);
                if(terrain!=null)for(int i=0;i<5;i++)
                {
                    var c=(a+b)*.5;
                    if(terrain.IsWater(c.X,c.Y))a=c;else b=c;
                }
                p=P((a+b)*.5,y);
                edge[(wet,dry)]=p;
                return p;
            }

            void WetTriangle(int a,int b,int c)
            {
                int start=flats.V.Count;
                int n=0,id=c;
                for(int s=0;s<3;s++)
                {
                    int next=s==0?a:s==1?b:c;
                    bool wet=f.Water[next];
                    if(wet!=f.Water[id])
                    {
                        poly[n]=wet?Edge(next,id):Edge(id,next);
                        colours[n++]=bank;
                    }
                    if(wet)
                    {
                        poly[n]=Wet(next);
                        colours[n++]=Water;
                    }
                    id=next;
                }
                if(n<3)return;
                for(int i=0;i<n;i++){flats.V.Add(poly[i]);flats.C.Add(colours[i]);}
                for(int i=2;i<n;i++)
                {
                    flats.T.Add(start);flats.T.Add(start+i-1);flats.T.Add(start+i);
                }
            }

            int w=f.W;
            var wet=f.Water;
            for(int j=0;j+1<f.H;j++)
            {
                int row=j*w;
                for(int i=0;i+1<w;i++)
                {
                    int a=row+i,b=a+1,c=a+w,d=c+1;
                    if(!wet[a] && !wet[b] && !wet[c] && !wet[d])continue;
                    if(wet[a] && wet[b] && wet[c] && wet[d])
                    {
                        while(i+2<w && wet[row+i+2] && wet[row+i+w+2])i++;
                        int end=row+i+1;
                        flats.Quad(Wet(a),Wet(c),Wet(end+w),Wet(end),Water);
                    }
                    else
                    {
                        WetTriangle(a,c,b);
                        WetTriangle(b,c,d);
                    }
                }
            }
        }

        static (Color32 body,Color32 casing,float y) StreetPalette(StreetClass street,int era)
        {
            var style=RoadStyle(street);
            if(era>=4)return style;
            bool axis=street is StreetClass.Trunk or StreetClass.Arterial;
            return (axis?new Color32(226,206,169,255):new Color32(218,211,193,255),
                axis?new Color32(190,165,128,255):new Color32(187,181,164,255),style.y);
        }
    }
}
