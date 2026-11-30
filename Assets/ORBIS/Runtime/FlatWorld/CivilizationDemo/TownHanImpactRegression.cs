#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownHanImpactRegression
    {
        public static void Run()
        {
            var root=new GameObject("Han MMO contact feedback checks");
            using var view=new TownHanImpactView(root.transform);
            try
            {
                var feet=TownDemoView.Child(root.transform,"Contact");
                var camera=TownDemoView.Child(root.transform,"Listener").gameObject.AddComponent<Camera>();
                camera.enabled=false; camera.nearClipPlane=.025f; camera.farClipPlane=300;
                camera.pixelRect=new Rect(0,0,600,400);
                feet.rotation=Quaternion.Euler(0,0,17);
                camera.transform.position=new Vector3(0,6,-12); camera.transform.LookAt(feet);
                foreach (TownHanImpactKind kind in Enum.GetValues(typeof(TownHanImpactKind)))
                    Require(view.Play(kind,feet,Vector3.right,camera),"Missing "+kind);
                view.Tick(camera,.07f);
                var sources=root.GetComponentsInChildren<AudioSource>();
                Require(sources.Length==7 && view.ActiveCount==7,"Seven original outcomes were not scheduled");
                var properties=new MaterialPropertyBlock();
                var rightFrames=new Vector4[sources.Length];
                for (int i=0;i<sources.Length;i++)
                {
                    var source=sources[i];
                    Require(source.clip && source.clip.frequency==48000 && source.clip.channels==1 &&
                        source.volume>.99f && source.spatialBlend==1,"Invalid near-field Han sound "+i);
                    var planes=source.GetComponentsInChildren<MeshRenderer>();
                    Require(planes.Length==2 && planes[1].enabled==(i!=(int)TownHanImpactKind.Swing) &&
                        Vector3.Dot(planes[0].transform.forward,camera.transform.forward)>.999f &&
                        Vector3.Dot(planes[1].transform.forward,-feet.up)>.999f,"Misoriented contact or ground ring "+i);
                    float floorExtent=i==(int)TownHanImpactKind.Slam ? 6.4f : 4f;
                    Require(Mathf.Approximately(planes[0].transform.lossyScale.x,4f*feet.lossyScale.y) &&
                        Mathf.Approximately(planes[1].transform.lossyScale.x,floorExtent*feet.lossyScale.y),
                        "Contact mark or ground ring has the wrong world size "+i);
                    rightFrames[i]=FrameRect(planes[0]);
                }
                float energy=Rms(sources[(int)TownHanImpactKind.Hit].clip);
                // Both envelopes decay to the same source floor. Their recorded RMS ratio is 1.187.
                Require(energy>.005f && Mathf.Abs(Rms(sources[(int)TownHanImpactKind.Heavy].clip)/energy-1.187f)<.01f,
                    "Original normal and heavy WebAudio gain differs");
                var clang=sources[(int)TownHanImpactKind.Block].clip;
                Require(clang==sources[(int)TownHanImpactKind.Parry].clip && clang==sources[(int)TownHanImpactKind.GuardBreak].clip,
                    "Block, parry and guard break lost the source's shared clang");
                var slam=sources[(int)TownHanImpactKind.Slam].clip;
                Require(slam.length>=.37f && Rms(slam,.26f)>.0001f,"Slam lost the original low thud tail");
                camera.transform.position=new Vector3(0,6,12); camera.transform.LookAt(feet);
                view.Tick(camera,0);
                for (int i=0;i<sources.Length;i++)
                {
                    var left=FrameRect(sources[i].GetComponentInChildren<MeshRenderer>());
                    if (i>=(int)TownHanImpactKind.Block)
                        Require(left.x>0 && left!=rightFrames[i],"Screen-left contact mirrored its status glyph "+i);
                    else Require(left.x<0,"Screen-left contact did not mirror its strike direction "+i);
                }
                view.Tick(camera,.53f);
                var breakFloor=sources[(int)TownHanImpactKind.GuardBreak].GetComponentsInChildren<MeshRenderer>()[1];
                var slamFloor=sources[(int)TownHanImpactKind.Slam].GetComponentsInChildren<MeshRenderer>()[1];
                Require(!breakFloor.enabled && slamFloor.enabled,"The delayed slam ground ring ended early");
                view.Tick(camera,.06f);
                Require(!slamFloor.enabled,"Slam kept drawing a ground ring after the source ring expired");
                for(int i=0;i<15;i++) view.Play(TownHanImpactKind.Swing,feet,Vector3.left,camera);
                Require(view.ActiveCount==TownHanImpactView.Capacity && root.GetComponentsInChildren<AudioSource>().Length==view.ActiveCount,
                    "Voice budget grew during simultaneous contact");
                view.Tick(camera,1.1f);
                Require(view.ActiveCount==0 && root.GetComponentsInChildren<AudioSource>().Length==0,"Completed feedback still active");
                Require(view.Play(TownHanImpactKind.Parry,feet,Vector3.right,camera,0) &&
                    view.Play(TownHanImpactKind.Heavy,feet,Vector3.left,camera,1),"Missing simultaneous fight feedback");
                view.StopPair(0);
                view.Tick(camera,0);
                Require(view.ActiveCount==1 && root.GetComponentsInChildren<AudioSource>().Length==1,
                    "Changing one opponent during a pause left its cues alive or muted the other pair");
                view.StopPair(1);
                camera.transform.position=new Vector3(18,12,-52);
                camera.transform.LookAt(Vector3.right*18);
                Require(view.Play(TownHanImpactKind.Heavy,feet,Vector3.right,camera),"Visible distant contact missing");
                sources=root.GetComponentsInChildren<AudioSource>();
                Require(sources.Length==1 && sources[0].volume<=.0001f,"Distant sample exceeded the source listening radius");
                view.Clear();
                Require(view.ActiveCount==0 && root.GetComponentsInChildren<AudioSource>().Length==0,"Regional LOD retained active voices");

                Vector4 FrameRect(MeshRenderer plane)
                {
                    plane.GetPropertyBlock(properties);
                    return properties.GetVector("_FrameRect");
                }
            }
            finally { view.Clear(); UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Han MMO feedback PASS | seven source outcomes, shared shield clang, full slam thud, scaled tangent rings, camera marks, distance, eight-voice budget and LOD release");
        }

        static float Rms(AudioClip clip,float startSeconds=0)
        {
            int start=Mathf.RoundToInt(startSeconds*clip.frequency);
            Require(start<clip.samples,"Missing imported PCM tail");
            var samples=new float[clip.samples-start];
            Require(clip.GetData(samples,start),"Could not read imported PCM");
            double energy=0;
            foreach(float value in samples) energy+=value*value;
            return (float)Math.Sqrt(energy/samples.Length);
        }

        static void Require(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
#endif
