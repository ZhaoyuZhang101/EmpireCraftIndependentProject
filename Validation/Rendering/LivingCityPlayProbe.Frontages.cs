// Copy beside LivingCityPlayProbe.cs in a disposable project. -cityMode Frontages
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Capture the actual mesh groups sent to the instancer. Measurements
        // exclude traffic, actors, and other buildings with changing occupancy.
        internal (int count,int draws,Vector2 at,Vector2 pixel) ValidationShop(Mesh mesh,Vector2 target)
        {
            if(!groups.TryGetValue(mesh,out var rows) || rows.Count==0)return default;
            float best=float.PositiveInfinity;
            Vector2 at=default,pixel=default;
            foreach(var matrix in rows)
            {
                var point=matrix.MultiplyPoint3x4(mesh.bounds.center);
                var here=frame.Screen(point);
                float error=(here-target).sqrMagnitude;
                if(error>=best)continue;
                best=error;
                at=new Vector2(point.x,point.z);
                pixel=here;
            }
            return (rows.Count,(rows.Count+instances.Length-1)/instances.Length,at,pixel);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // A count of nominal windows misses glazing built 10 cm *inside*
        // a wall. Orthographically rasterise the closest exterior triangle
        // over the occupied storeys of each face, excluding the roof.
        static (float glass,float plain,int colours) ReadFacade(Mesh mesh,bool side,int sign,
            float width,float depth,float z,float height)
        {
            const int columns=96,rows=72;
            var faces=mesh.triangles;
            var vertices=mesh.vertices;
            var paint=mesh.colors32;
            var normals=mesh.normals;
            var samples=new int[columns*rows];
            var distance=new float[samples.Length];
            Array.Fill(distance,float.NegativeInfinity);
            float span=side?depth:width;
            Vector3 Project(Vector3 v)=>new Vector3(((side?v.z-z:v.x)/span+.5f)*columns,
                v.y/height*rows,sign*(side?v.x:v.z-z));
            for(int i=0;i<faces.Length;i+=3)
            {
                var normal=normals[faces[i]];
                if((side?normal.x:normal.z)*sign<=0)continue;
                var a=Project(vertices[faces[i]]);
                var b=Project(vertices[faces[i+1]]);
                var c=Project(vertices[faces[i+2]]);
                float area=(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
                if(Mathf.Abs(area)<.00001f)continue;
                int x0=Math.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x)));
                int x1=Math.Min(columns-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x,c.x)));
                int y0=Math.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y,c.y)));
                int y1=Math.Min(rows-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y,c.y)));
                var col=paint[faces[i]];
                int rgb=(col.r<<16)|(col.g<<8)|col.b;
                for(int y=y0;y<=y1;y++)
                for(int x=x0;x<=x1;x++)
                {
                    float dx=x+.5f-a.x,dy=y+.5f-a.y;
                    float u=(dx*(c.y-a.y)-dy*(c.x-a.x))/area;
                    float v=(dy*(b.x-a.x)-dx*(b.y-a.y))/area;
                    if(u<-.00001f || v<-.00001f || u+v>1.00001f)continue;
                    float d=a.z+u*(b.z-a.z)+v*(c.z-a.z);
                    int slot=y*columns+x;
                    if(d<=distance[slot])continue;
                    distance[slot]=d;
                    samples[slot]=rgb;
                }
            }
            int glass=0;
            var counts=new Dictionary<int,int>();
            foreach(int colour in samples)
            {
                if(colour is 0x35516a or 0x6f98b2 or 0x9cc4d8)glass++;
                counts.TryGetValue(colour,out int n);
                counts[colour]=n+1;
            }
            return (glass/(float)samples.Length,counts.Values.Max()/(float)samples.Length,counts.Count);
        }

        // Coincident flat roof caps can alternate with each other at grazing
        // angles. Only compare differently painted horizontal top triangles.
        static int ConflictingCaps(Mesh mesh)
        {
            var v=mesh.vertices;
            var t=mesh.triangles;
            var n=mesh.normals;
            var c=mesh.colors32;
            int conflicts=0;
            bool Separate(int i,int j)
            {
                for(int k=0;k<3;k++)
                {
                    var a=v[t[i+k]];
                    var edge=v[t[i+(k+1)%3]]-a;
                    bool outside=true;
                    for(int l=0;l<3;l++)
                    {
                        var p=v[t[j+l]]-a;
                        if(edge.z*p.x-edge.x*p.z>.000001f){outside=false;break;}
                    }
                    if(outside)return true;
                }
                return false;
            }
            for(int i=0;i<t.Length;i+=3)
            {
                if(n[t[i]].y<.99999f)continue;
                for(int j=0;j<i;j+=3)
                {
                    if(n[t[j]].y<.99999f || Math.Abs(v[t[i]].y-v[t[j]].y)>.0001f || c[t[i]].Equals(c[t[j]]))continue;
                    if(!Separate(i,j) && !Separate(j,i))conflicts++;
                }
            }
            return conflicts;
        }

        static async Task CheckFrontages()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            site=catalogue.Sites.First(s=>s.Key==48);
            float span=Mathf.PI*2/app.World.Width/site.Scale;
            async Task Focus(Vector2 at,float ppm)
            {
                await CentreOn(site.Offset(at),span*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==5,"modern shop facades",60);
                await Frames(18);
            }
            await Focus(default,7.5f);
            Shot("frontages-near");
            var views=new List<(string name,Vector2 at)>();
            int invalid=0,panels=0,draws=0,buildings=0,total=0,reduced=0;
            int nearSum=0,farSum=0;
            foreach(var spec in new[]{
                (id:"grocer",v:0,w:3.1f,d:1.94f,z:.18f,h:1.60f,p:new Vector2(680,500)),
                (id:"mall",v:1,w:3.2f,d:2.04f,z:.18f,h:4.20f,p:new Vector2(640,710)),
                (id:"cafe",v:2,w:2.34f,d:1.558f,z:.32f,h:1.65f,p:new Vector2(785,690)),
                (id:"shop",v:3,w:3.1f,d:1.94f,z:.18f,h:2.50f,p:new Vector2(982,384)),
                (id:"depot",v:2,w:3.4f,d:2.08f,z:.16f,h:2.05f,p:new Vector2(360,520))
            })
            {
                bool depot=spec.id=="depot";
                var kind=depot?TownBuildingKind.Granary:TownBuildingKind.Market;
                var near=TownArchitecture.ModernMesh(kind,false,spec.v);
                var far=TownArchitecture.ModernMesh(kind,true,spec.v);
                var group=demo.Streets.ValidationShop(near,spec.p);
                int close=(int)near.GetIndexCount(0)/3,distant=(int)far.GetIndexCount(0)/3;
                int atRisk=ConflictingCaps(near)+ConflictingCaps(far);
                Report($"FORM {spec.id} caps={atRisk} near={close} far={distant} bounds={near.bounds.size}/{far.bounds.size} " +
                    $"visible={group.count} groups={group.draws} centre={group.at} pixel={group.pixel}");
                if(group.count>0)views.Add((spec.id,group.at));
                buildings+=group.count;
                draws+=group.draws;
                total+=close*group.count;
                reduced+=distant*group.count;
                nearSum+=close;
                farSum+=distant;
                if(atRisk>0 || near.subMeshCount!=1 || far.subMeshCount!=1 || near==far || close<=distant ||
                    near!=TownArchitecture.ModernMesh(kind,false,spec.v) || close>1200 || distant>200 ||
                    (near.bounds.min-far.bounds.min).sqrMagnitude>.000001f ||
                    (near.bounds.max-far.bounds.max).sqrMagnitude>.000001f ||
                    near.vertices.Any(p=>!float.IsFinite(p.x+p.y+p.z)))invalid++;
                foreach(var face in new[]{("front",false,-1),("back",false,1),("left",true,-1),("right",true,1)})
                {
                    var a=ReadFacade(near,face.Item2,face.Item3,spec.w,spec.d,spec.z,spec.h);
                    var b=ReadFacade(far,face.Item2,face.Item3,spec.w,spec.d,spec.z,spec.h);
                    bool ok=a.glass>.016f && a.plain<.91f && a.colours>=4 && b.glass>.01f && b.plain<.95f;
                    if(!ok)invalid++;
                    panels++;
                    Report($"FACE {spec.id} {face.Item1} glass={a.glass:F3}/{b.glass:F3} dominant={a.plain:F3}/{b.plain:F3} " +
                        $"colours={a.colours}/{b.colours} ok={ok}");
                }
            }
            Report($"FRONTAGES buildings={buildings} drawsPerPass={draws} triangles={total}/{reduced} " +
                $"kinds={nearSum}/{farSum} sides={panels} invalid={invalid}");
            foreach(var view in views)
            {
                await Focus(view.at,27f);
                Shot("frontages-"+view.name);
            }
            // The reference frame contained 14 occupied lots in five groups.
            // Keep both the prototype sum and this frame's weighted mesh budget.
            Check(views.Count==5 && draws==5 && buildings==14 && total<=12676 && reduced<=2130 &&
                nearSum<=4462 && farSum<=790 && panels==20 && invalid==0,
                "blank facade, missing detail or excessive shop geometry");
        }
    }
}
#endif
