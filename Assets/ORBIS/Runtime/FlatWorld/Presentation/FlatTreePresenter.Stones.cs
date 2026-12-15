using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // Ground debris shares the terrain camera, light frame and contact pass
    // with the understorey. Pebbles are rigid closed meshes; no billboard LOD.
    public sealed partial class FlatTreePresenter
    {
        readonly List<SurfaceStone> stoneSites=new(192);
        readonly Group[] stoneGroups=new Group[4];
        PlanetLocation stoneCentre;
        double stoneRadius;
        int stoneCount;
        float stoneWeight;
#if UNITY_EDITOR
        bool hideStones;
        internal bool HideStonesForValidation
        {
            get=>hideStones;
            set{if(value!=hideStones){hideStones=value;hasView=false;}}
        }
        internal int VisibleStones=>IsDrawingModels && !hideStones && stoneWeight>0?stoneCount:0;
        internal int StoneDraws
        {
            get{if(VisibleStones==0)return 0;int n=0;foreach(var g in stoneGroups)if(g!=null)foreach(var b in g.Batches)if(b.Count>0)n++;return n;}
        }
#endif
        float StonesVisible(float pixels)
        {
            if(!IsDrawingModels || !nav.IsFlat || !grassMaterial || (camera.cullingMask & (1<<layer))==0 || !SystemInfo.supportsInstancing)return 0;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.1f,6.7f,pixels*GrassMetre(pixels)));
        }

        void RebuildStones(PlanetLocation centre,float pixels,bool changedState)
        {
            stoneCount=0;
            if(stoneWeight<=0)return;
            foreach(var g in stoneGroups)if(g!=null)
            {
                g.Count=0;
                foreach(var batch in g.Batches)batch.Count=0;
            }
            var rect=camera.pixelRect;
            float metre=GrassMetre(pixels);
            double required=Math.Min(10,tileAngle>0 ? .81*rect.size.magnitude/pixels+metre*2 : 0)*tileAngle;
            if(changedState || stoneRadius<=0 || Distance(centre,stoneCentre)+required>stoneRadius || required<stoneRadius*.42)
            {
                stoneCentre=centre;stoneRadius=required*1.24;
                FlatPhysicalTrees.CollectStones(world,centre.Longitude,centre.Latitude,stoneRadius,stoneSites);
            }
            var cover=nav.StreetCover;
            float margin=2+1.7f*metre*pixels;
            bool clipped=nav.TryTownBounds(camera,rect,margin,out var bounds);
            for(int i=0;i<stoneSites.Count;i++)
            {
                var s=stoneSites[i];
                float apparent=s.Scale*metre*pixels;
                if(apparent<1.05f)continue;
                float visibility=stoneWeight*Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.05f,3.8f,apparent));
                if(visibility<.008f)continue;
                var loc=new PlanetLocation(s.Longitude,s.Latitude);
                if(clipped && !nav.InTownBounds(loc,bounds))continue;
                if(cover!=null && !cover.Empty && cover.Covers(loc,metre*s.Scale*.81))continue;
                if(!nav.TryTownSurface(loc,camera,rect,margin,out var at,out var frame))continue;
                if(street!=null && street.StoneObstructed(loc,s.Scale*.76f))continue;
                var g=stoneGroups[s.Form]??=new Group{Mesh=FlatStoneModels.Build(s.Form)};
                int block=g.Count/BatchSize,index=g.Count%BatchSize;
                if(block>=g.Batches.Count)g.Batches.Add(new Batch());
                var b=g.Batches[block];
                float scale=tileAngle*metre*s.Scale;
                b.Matrices[index]=Matrix4x4.TRS(at,frame*Quaternion.Euler(0,s.Turn*Mathf.Rad2Deg,0),Vector3.one*scale);
                FlatEcology.SampleSurfaceSeason(world,s.Tile,world.Day,out _,out _,out float snow,out float wetness);
                b.Life[index]=new Vector4(0,snow,wetness,s.Tint);
                b.Geo[index]=new Vector4((float)s.Longitude,(float)s.Latitude,s.Turn,visibility);
                b.Count++;g.Count++;stoneCount++;
            }
            foreach(var g in stoneGroups)if(g!=null)
                foreach(var b in g.Batches)if(b.Count>0)
                {
                    b.Properties.SetVectorArray(GrassLifeId,b.Life);
                    b.Properties.SetVectorArray(GrassGeoId,b.Geo);
                }
        }
        void RecordStones(Material draw)
        {
            if(stoneWeight<=0 || stoneCount==0 || !draw)return;
#if UNITY_EDITOR
            if(hideStones)return;
#endif
            foreach(var g in stoneGroups)if(g!=null && g.Count>0)
                foreach(var b in g.Batches)if(b.Count>0)
                    forest.DrawMeshInstanced(g.Mesh,0,draw,0,b.Matrices,b.Count,b.Properties);
        }
    }

    static class FlatStoneModels
    {
        // Each rock has a buried skirt, an eroded shoulder and a slightly
        // pitched crown. Split normals carry the individual fracture planes.
        internal static Mesh Build(int form)
        {
            var points=new List<Vector3>(258);
            var normals=new List<Vector3>(258);
            var colours=new List<Color32>(258);
            var face=new List<Vector4>(258);
            var triangles=new List<int>(258);
            var rng=new System.Random(37091+form*211);
            float Range(float a,float b)=>a+(b-a)*(float)rng.NextDouble();
            void Triangle(Vector3 a,Vector3 b,Vector3 c,Vector3 inside,float shade)
            {
                var n=Vector3.Cross(b-a,c-a).normalized;
                if(Vector3.Dot(n,(a+b+c)/3-inside)<0){n=-n;(b,c)=(c,b);}
                float l=shade*Range(.947f,1.05f);
                byte tone=(byte)Mathf.Clamp(Mathf.RoundToInt(l*255),0,255);
                Color32 colour=new(tone,tone,tone,255);
                void Point(Vector3 p)
                {
                    triangles.Add(points.Count);
                    points.Add(p);normals.Add(n);colours.Add(colour);
                    face.Add(new Vector4(1,1,-1,0));
                }
                Point(a);Point(b);Point(c);
            }
            void Rock(float x,float z,float width,float depth,float height,int facets,float hue)
            {
                var centre=new Vector3(x,0,z);
                var core=centre+Vector3.up*height*.37f;
                var foot=new Vector3[facets];
                var rim=new Vector3[facets];
                var top=new Vector3[facets];
                var lean=new Vector3(Range(-.27f,.27f)*width,0,Range(-.25f,.25f)*depth);
                float radius=Range(.32f,.67f);
                for(int i=0;i<facets;i++)
                {
                    float angle=(i+Range(-.19f,.19f))*6.2831853f/facets;
                    var delta=new Vector3(width*Mathf.Cos(angle),0,depth*Mathf.Sin(angle))*Range(.82f,1.045f);
                    foot[i]=centre+delta*.89f-Vector3.up*height*.25f;
                    rim[i]=centre+delta+Vector3.up*(height*Range(.21f,.55f));
                    top[i]=centre+lean+delta*radius+Vector3.up*(height*(.84f+Mathf.Cos(angle)*.09f+Range(-.025f,.03f)));
                }
                var crown=centre+lean+Vector3.up*height;
                for(int i=0;i<facets;i++)
                {
                    int j=(i+1)%facets;
                    Triangle(centre-Vector3.up*height*.25f,foot[j],foot[i],core,hue*.62f);
                    Triangle(foot[i],foot[j],rim[j],core,hue*.72f);
                    Triangle(rim[j],rim[i],foot[i],core,hue*.79f);
                    Triangle(rim[i],rim[j],top[j],core,hue*.95f);
                    Triangle(top[i],rim[i],top[j],core,hue);
                    Triangle(top[i],top[j],crown,core,hue*1.07f);
                }
            }
            switch(form)
            {
                case 0: Rock(-.08f,0,.43f,.32f,.41f,8,.95f);Rock(.41f,-.17f,.14f,.10f,.136f,5,.78f);break;
                case 1: Rock(0,0,.49f,.29f,.205f,7,.87f);Rock(-.26f,.36f,.103f,.08f,.079f,5,.98f);break;
                case 2: Rock(-.18f,.055f,.33f,.27f,.31f,6,.84f);Rock(.29f,-.12f,.26f,.19f,.21f,6,.97f);
                    Rock(.23f,.19f,.1f,.083f,.093f,5,.74f);break;
                default:Rock(-.11f,-.1f,.34f,.23f,.245f,7,.96f);Rock(.19f,.26f,.21f,.157f,.13f,6,.89f);
                    Rock(.365f,-.11f,.094f,.086f,.084f,5,.73f);break;
            }
            var mesh=new Mesh{name="地表碎石 "+form,hideFlags=HideFlags.DontSave};
            mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetColors(colours);mesh.SetUVs(0,face);
            mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
            return mesh;
        }
    }
}
