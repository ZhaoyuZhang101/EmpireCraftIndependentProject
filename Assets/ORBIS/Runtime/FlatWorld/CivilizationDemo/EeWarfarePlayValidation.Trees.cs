#if UNITY_EDITOR
using System;
using System.IO;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class EeWarfarePlayValidation
    {
        static Camera treeCamera;
        static RenderTexture treeFrame, treeOldTarget;
        static int automaticTreeFrames, treeStartFrame;
        static Vector3 treeRoot;
        static float treeSpan;

        static void ObservedTreeFrame(Camera rendered)
        {
            if (rendered==treeCamera && rendered.targetTexture==treeFrame) automaticTreeFrames++;
        }

        // Observe the normal game camera first. Three more renders on that camera occur
        // within one game frame so labour, shadows, wind and daylight cannot advance.
        static bool CheckWorkerTree(string output, FlatWorldApp app, Camera camera, FlatScrollNavigator nav,
            GatheringTrip source, CityWorkKind jobKind, Transform worker)
        {
            var trees=Get<FlatTreePresenter>(app,"trees");
            if (!treeCamera)
            {
                if (jobKind!=CityWorkKind.Wood || trees==null ||
                    !FlatPhysicalTrees.TryGet(app.World,source.SourceTile,source.Target,out var target) || target.IsStump)
                    throw new InvalidOperationException("Tree-pixel control requires a standing tree at the logger's actual target");
                if (!nav.TryTownSurface(new PlanetLocation(target.Longitude,target.Latitude),out var root,out _))
                    throw new InvalidOperationException("Could not project the real logging target");
                var projected=camera.WorldToViewportPoint(root);
                treeRoot=new Vector3(projected.x*Width,projected.y*Height,projected.z);
                treeSpan=Mathf.Max(24,target.HeightInTiles*nav.PixelsPerTile);
                treeFrame=RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
                treeCamera=camera;
                treeOldTarget=camera.targetTexture;
                camera.targetTexture=treeFrame;
                Camera.onPostRender+=ObservedTreeFrame;
                automaticTreeFrames=0;
                treeStartFrame=Time.frameCount;
                lines.Add($"TREE source={target.Tile}/{target.Slot} species={target.Species} position={treeRoot} heightPixels={treeSpan:F1} visible={trees.VisibleCount} pixelsTile={nav.PixelsPerTile:F1}");
                return false;
            }
            if (Time.frameCount-treeStartFrame>180)
                throw new InvalidOperationException("Automatic game camera did not render the tree control");
            if (automaticTreeFrames<2) return false;
            Camera.onPostRender-=ObservedTreeFrame;
            int frame=Time.frameCount;
            try
            {
                var live=ReadTreeFrame(output,"04e_tree_automatic.png");
                camera.Render();
                Check(trees.ProjectsModel(source.SourceTile,source.Target),"The physical tree at the logger's slot is projected as a 3D mesh");
                var on=ReadTreeFrame(output,"04a_tree_game_on.png");
                trees.IsolateTreePixels(source.SourceTile,source.Target,true);
                camera.Render();
                Check(!trees.ProjectsModel(source.SourceTile,source.Target),"Control hides precisely the source tree mesh");
                var off=ReadTreeFrame(output,"04b_tree_game_off.png");
                var offEmpty=WithoutWorker(camera,worker,output,null);
                trees.IsolateTreePixels(source.SourceTile,source.Target,false);
                camera.Render();
                var restored=ReadTreeFrame(output,"04d_tree_restored.png");
                var coveredEmpty=WithoutWorker(camera,worker,output,"04f_worker_hidden_tree_present.png");
                var workerArea=WorkerPixels(camera,worker);
                int exposed=WorkerDifference(workerArea,restored,coveredEmpty),whole=WorkerDifference(workerArea,off,offEmpty);
                Check(whole>=50 && exposed>=whole*.55f, $"Working logger visible through the normal game camera with the tree standing: {exposed}/{whole} body pixels");
                CheckWorkingMotion(camera,worker,output,workerArea,restored,whole);
                Check(Time.frameCount==frame && FlatPhysicalTrees.TryGet(app.World,source.SourceTile,source.Target,out var physical) &&
                    !physical.IsStump && trees.ProjectsModel(source.SourceTile,source.Target),
                    "Same live game frame restores the same standing geographic tree");
                CheckTreePixels(output,live,on,off,restored);
                return true;
            }
            finally
            {
                trees.IsolateTreePixels(source.SourceTile,source.Target,false);
                camera.targetTexture=treeOldTarget;
                RenderTexture.ReleaseTemporary(treeFrame);
                treeCamera=null;
                treeFrame=null;
            }
        }

        static Color32[] ReadTreeFrame(string output, string filename)
        {
            var active=RenderTexture.active;
            var capture=ReadBack(treeFrame);
            try
            {
                if (filename!=null) File.WriteAllBytes(Path.Combine(output,filename),capture.EncodeToPNG());
                return capture.GetPixels32();
            }
            finally
            {
                RenderTexture.active=active;
                UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        static Color32[] WithoutWorker(Camera camera, Transform worker, string output, string filename)
        {
            var renderers=Array.FindAll(worker.GetComponentsInChildren<Renderer>(),r=>r.enabled);
            try
            {
                foreach (var r in renderers) r.enabled=false;
                camera.Render();
                return ReadTreeFrame(output,filename);
            }
            finally { foreach (var r in renderers) r.enabled=true; }
        }

        static RectInt WorkerPixels(Camera camera,Transform worker)
        {
            float minX=Width,minY=Height,maxX=0,maxY=0;
            for(int i=0;i<8;i++)
            {
                var corner=worker.TransformPoint(new Vector3((i&1)==0?-1.1f:1.1f,(i&2)==0?-.12f:2.14f,(i&4)==0?-.75f:.75f));
                var uv=camera.WorldToViewportPoint(corner);
                minX=Mathf.Min(minX,uv.x*Width);maxX=Mathf.Max(maxX,uv.x*Width);
                minY=Mathf.Min(minY,uv.y*Height);maxY=Mathf.Max(maxY,uv.y*Height);
            }
            int x=Mathf.Clamp(Mathf.FloorToInt(minX),0,Width),y=Mathf.Clamp(Mathf.FloorToInt(minY),0,Height);
            return new RectInt(x,y,Mathf.Clamp(Mathf.CeilToInt(maxX),x,Width)-x,Mathf.Clamp(Mathf.CeilToInt(maxY),y,Height)-y);
        }

        static int WorkerDifference(RectInt area,Color32[] actor,Color32[] empty)
        {
            int count=0;
            for(int y=area.yMin;y<area.yMax;y++)
            for(int x=area.xMin;x<area.xMax;x++)
                if(Difference(actor[y*Width+x],empty[y*Width+x])>=12)count++;
            return count;
        }

        static void CheckWorkingMotion(Camera camera,Transform worker,string output,RectInt area,Color32[] initial,int whole)
        {
            var body=worker.GetComponentInChildren<HanTownVillager>().GetComponent<MeshRenderer>();
            var saved=new MaterialPropertyBlock();
            var advanced=new MaterialPropertyBlock();
            body.GetPropertyBlock(saved);
            body.GetPropertyBlock(advanced);
            var clip=advanced.GetVector("_HanClip");
            try
            {
                // Only change phase of the actual clip selected for this logger. The
                // camera, wind, canopy and worker's placement retain their original pose.
                clip.w=Mathf.Repeat(clip.w+.45f,1);
                advanced.SetVector("_HanClip",clip);
                body.SetPropertyBlock(advanced);
                camera.Render();
                int moved=WorkerDifference(area,initial,ReadTreeFrame(output,"04g_worker_next_swing.png"));
                Check(clip.y>1 && clip.z>0 && moved>=Mathf.Max(12,whole*.035f),
                    $"A second phase of the logger's working animation moves {moved} visible pixels under the standing crown");
            }
            finally { body.SetPropertyBlock(saved); }
        }

        static void CheckTreePixels(string output, Color32[] live, Color32[] on, Color32[] off, Color32[] restored)
        {
            var mask=new Color32[on.Length];
            int overlap=0,union=0,seenLive=0,minX=Width,minY=Height,maxX=-1,maxY=-1;
            int x0=Math.Max(0,(int)(treeRoot.x-treeSpan*.82f)),x1=Math.Min(Width-1,(int)(treeRoot.x+treeSpan*.82f));
            int y0=Math.Max(0,(int)(treeRoot.y-treeSpan*.32f)),y1=Math.Min(Height-1,(int)(treeRoot.y+treeSpan*1.1f));
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            {
                int i=y*Width+x;
                bool removed=Difference(on[i],off[i])>=16;
                bool returned=Difference(restored[i],off[i])>=16;
                if (removed || returned) union++;
                if (!removed || !returned) continue;
                overlap++;
                if (Difference(live[i],on[i])<Difference(live[i],off[i])) seenLive++;
                mask[i]=new Color32(220,255,145,255);
                minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);
                minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
            }
            var delta=new Texture2D(Width,Height,TextureFormat.RGBA32,false);
            try
            {
                delta.SetPixels32(mask);
                delta.Apply(false,false);
                File.WriteAllBytes(Path.Combine(output,"04c_tree_silhouette.png"),delta.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(delta); }

            Check(overlap>=treeSpan*treeSpan*.10f && maxX-minX>=treeSpan*.45f && maxY-minY>=treeSpan*.45f &&
                overlap>=union*.95f, $"Same-frame game-camera on/off/on crown silhouette: {overlap}/{union} overlapping pixels, bounds ({minX},{minY})..({maxX},{maxY})");
            Check(overlap>0 && seenLive>=overlap*.75f,
                $"Automatic game-camera frame also contains the source tree ({seenLive}/{overlap} crown pixels)");
        }

        static int Difference(Color32 a,Color32 b) =>
            Math.Max(Math.Abs(a.r-b.r),Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
    }
}
#endif
