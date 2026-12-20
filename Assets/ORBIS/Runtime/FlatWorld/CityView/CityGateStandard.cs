using System;
using System.IO;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    // One cloth per displayed settlement, shared by the intact gates. Vertex
    // colours go through the usual street light, rain and shadow passes. Both
    // faces in the panorama use the same fabric, seen reversed from behind.
    internal sealed class CityGateStandard
    {
        // One phase and one set of fold normals per city, even when a
        // panorama spans several levels of detail. Upload only the levels
        // that are actually drawn, at most once per wave sample.
        sealed class Surface
        {
            internal readonly Mesh Mesh;
            internal CityGateFlagPattern Pattern;
            internal List<CityGateFlagPattern.Patch> Patches;
            internal Vector3[] Points,Normals;
            internal int Sample;

            internal Surface(string name)
            {
                Mesh=new Mesh { name=name, hideFlags=HideFlags.DontSave };
                Mesh.MarkDynamic();
            }

            internal void Clear(bool panorama)
            {
                Mesh.Clear();
                if(panorama)Mesh.subMeshCount=1;
                Pattern=null; Patches=null;
            }
        }

        readonly Surface close=new("City · national standard");
        Surface far;
        int sample;
        internal Mesh Cloth => Draw(close);
        internal Mesh Overview => Draw(far??=new Surface("City · national standard · distant"));
        internal Mesh CloseMesh => close.Mesh;
        internal Mesh OverviewMesh => far?.Mesh;
        internal CityGateFlagPattern Pattern { get; private set; }
        readonly bool panorama;
        Realm owner;
        uint nation;
        float nextSurvey, lastMotion = float.NegativeInfinity;
        bool warned;
        Vector3[] folds, faceNormals;
        Vector3 heading = Vector3.right;
        Vector3 lastWind;
        float lastRain;

        internal CityGateStandard(bool panorama)
        {
            this.panorama=panorama;
        }

        internal static float Foot(int tier, Region region)
        {
            // The flat parapet, hipped gatehouse and western pitched roof
            // have different ridge heights. Seat the mast just below each.
            if(tier==1)return 5.98f;
            float ridge=region is Region.Terrace or Region.Earth ? 3.30f :
                region is Region.East or Region.Japan ? 6.82f : 6.02f;
            return CityStreetRampartArt.Height(tier)+ridge;
        }

        // Only the main thread may inspect the current realm. Send its
        // immutable heraldry key with the other inputs to the map worker.
        // A later change of government is always resolved by Fly itself.
        internal static string Survey(City city)
        {
            if(city?.Alive!=true || city.Realm?.Alive!=true)return null;
            var world=city.World;
            var polity=world?.Chronicle?.ActiveForRealm(city.Realm.Id);
            if(polity==null)return null;
            BindKit();
            return PolityFlags.KeyOf(world,polity.PolityId);
        }

        static void BindKit()
        {
            if(string.IsNullOrEmpty(PolityFlags.KitPath))
                PolityFlags.KitPath=Path.Combine(Application.streamingAssetsPath,"flagkit","FlagKit.bin");
        }

        internal bool Fly(City city, float now, float clock, Vector3 wind, float rain)
        {
            var realm=city?.Alive==true ? city.Realm : null;
            if(realm?.Alive!=true)
            {
                if(Pattern!=null)
                {
                    close.Clear(panorama);
                    far?.Clear(panorama);
                }
                Pattern=null; owner=null;
                return false;
            }
            // An annexation changes the live realm immediately. Also revisit
            // the flag of a sitting government while the calendar is paused.
            if(realm!=owner || now>=nextSurvey || nation!=realm.Color)
            {
                nextSurvey=now+.35f;
                PolityFlags.Picture face=null;
                try
                {
                    var world=city.World;
                    var polity=world.Chronicle?.ActiveForRealm(realm.Id);
                    if(polity!=null)
                    {
                        BindKit();
                        face=PolityFlags.FlagOf(world,polity.PolityId);
                    }
                }
                catch(Exception error)
                {
                    if(!warned)Debug.LogWarning("[ORBIS] Gate flag: "+error.Message);
                    warned=true;
                }
                if(Pattern==null || face!=Pattern.Source || face==null && nation!=realm.Color)
                {
                    Pattern=new CityGateFlagPattern(face,realm.Color);
                    folds=new Vector3[Pattern.Width+1];
                    faceNormals=new Vector3[Pattern.Width+1];
                    lastMotion=float.NegativeInfinity;
                }
                owner=realm; nation=realm.Color;
            }
            if(clock<lastMotion || clock-lastMotion>=1f/30 || (clock==lastMotion &&
                (wind!=lastWind || !Mathf.Approximately(rain,lastRain))))
            {
                lastMotion=clock; lastWind=wind; lastRain=rain;
                Wave(clock,wind,rain);
                sample++;
            }
            return Pattern.Patches.Count>0;
        }

        void Weave(Surface layer)
        {
            layer.Pattern=Pattern;
            layer.Patches=layer==close ? Pattern.Patches : Pattern.Overview();
            int count=layer.Patches.Count;
            var points=layer.Points=new Vector3[count*4];
            layer.Normals=new Vector3[points.Length];
            var colours=new Color32[points.Length];
            var indices=new int[count*(panorama?12:6)];
            int k=0;
            for(int i=0;i<count;i++)
            {
                int a=i*4;
                var colour=CityStreetCraft.Ink(layer.Patches[i].Rgb);
                colours[a]=colours[a+1]=colours[a+2]=colours[a+3]=colour;
                indices[k++]=a; indices[k++]=a+1; indices[k++]=a+2;
                indices[k++]=a; indices[k++]=a+2; indices[k++]=a+3;
                if(!panorama)continue;
                indices[k++]=a; indices[k++]=a+2; indices[k++]=a+1;
                indices[k++]=a; indices[k++]=a+3; indices[k++]=a+2;
            }
            layer.Mesh.Clear();
            layer.Mesh.indexFormat=points.Length>65534 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            layer.Mesh.SetVertices(points);
            layer.Mesh.SetColors(colours);
            var fabric=new Vector2[points.Length];
            Array.Fill(fabric,new Vector2(0,-74)); // woven cloth, no emission
            layer.Mesh.SetUVs(0,fabric);
            layer.Mesh.SetTriangles(indices,0,false);
        }

        void Wave(float time, Vector3 wind, float rain)
        {
            float speed=wind.magnitude;
            if(speed>.055f)heading=wind/speed;
            var across=new Vector3(-heading.z,0,heading.x);
            float breeze=Mathf.Clamp01(speed*.9f);
            float damp=Mathf.Clamp01(rain);
            float length=2.22f*(.84f+.16f*breeze-.055f*damp);
            float swing=(.037f+.124f*breeze)*(1-.42f*damp);
            float phase=time*(2.1f+3.5f*breeze);
            float drop=.38f-.32f*breeze+.14f*damp;
            int first=Pattern.Hoist;
            if(first>=Pattern.Width)return;
            // All coloured patches use one piecewise-linear strip. A long
            // horizontal edge must meet every shorter colour run exactly.
            int last=first;
            for(int x=first;x<=Pattern.Width;x++)
            {
                if(x!=first && x!=Pattern.Width && x%CityGateFlagPattern.Fold!=0)continue;
                float t=(x-first)/(float)(Pattern.Width-first);
                float wave=Mathf.Sin(phase-9*t)+.32f*Mathf.Sin(phase*1.74f-14*t);
                folds[x]=heading*(.045f+t*length)+across*(wave*t*swing)+
                    Vector3.up*(3.17f-t*drop+wave*t*swing*.32f);
                for(int j=last+1;j<x;j++)
                    folds[j]=Vector3.LerpUnclamped(folds[last],folds[x],(float)(j-last)/(x-last));
                if(last<x)
                {
                    // An embroidered ensign has many colours but only one
                    // direction per fold, shared by all of its patches.
                    var normal=Vector3.Cross(Vector3.up,folds[x]-folds[last]).normalized;
                    for(int j=last;j<x;j++)faceNormals[j]=normal;
                }
                last=x;
            }
        }

        Mesh Draw(Surface layer)
        {
            if(Pattern==null)return layer.Mesh;
            if(layer.Pattern!=Pattern)Weave(layer);
            else if(layer.Sample==sample)return layer.Mesh;
            layer.Sample=sample;
            float pitch=2.22f/Pattern.Width;
            var points=layer.Points;var normals=layer.Normals;
            for(int i=0;i<layer.Patches.Count;i++)
            {
                var p=layer.Patches[i];
                var a=folds[p.Left]; var b=folds[p.Right];
                int k=i*4;
                points[k]=a-Vector3.up*(pitch*p.Top);
                points[k+1]=b-Vector3.up*(pitch*p.Top);
                points[k+2]=b-Vector3.up*(pitch*p.Bottom);
                points[k+3]=a-Vector3.up*(pitch*p.Bottom);
                normals[k]=normals[k+1]=normals[k+2]=normals[k+3]=faceNormals[p.Left];
            }
            layer.Mesh.SetVertices(points,0,points.Length,MeshUpdateFlags.DontRecalculateBounds);
            layer.Mesh.SetNormals(normals);
            layer.Mesh.bounds=new Bounds(new Vector3(0,2,0),new Vector3(5,3,5));
            return layer.Mesh;
        }
    }
}
