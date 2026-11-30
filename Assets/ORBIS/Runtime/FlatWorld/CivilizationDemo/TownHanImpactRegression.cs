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
                Require(sources.Length==5 && view.ActiveCount==5,"Five original outcomes were not scheduled");
                for (int i=0;i<sources.Length;i++)
                {
                    var source=sources[i];
                    Require(source.clip && source.clip.frequency==48000 && source.clip.channels==1 &&
                        source.volume>.99f && source.spatialBlend==1,"Invalid near-field Han sound "+i);
                    var planes=source.GetComponentsInChildren<MeshRenderer>();
                    Require(planes.Length==2 && planes[1].enabled==(i!=(int)TownHanImpactKind.Swing) &&
                        Vector3.Dot(planes[0].transform.forward,camera.transform.forward)>.999f &&
                        Vector3.Dot(planes[1].transform.forward,-feet.up)>.999f,"Misoriented contact or ground ring "+i);
                }
                float energy=Rms(sources[(int)TownHanImpactKind.Hit].clip);
                // Both envelopes decay to the same source floor. Their recorded RMS ratio is 1.187.
                Require(energy>.005f && Mathf.Abs(Rms(sources[(int)TownHanImpactKind.Heavy].clip)/energy-1.187f)<.01f,
                    "Original normal and heavy WebAudio gain differs");
                Require(sources[(int)TownHanImpactKind.Block].clip==sources[(int)TownHanImpactKind.Parry].clip,
                    "Shield and parry lost the source's shared clang");
                for(int i=0;i<15;i++) view.Play(TownHanImpactKind.Swing,feet,Vector3.left,camera);
                Require(view.ActiveCount==TownHanImpactView.Capacity && root.GetComponentsInChildren<AudioSource>().Length==view.ActiveCount,
                    "Voice budget grew during simultaneous contact");
                view.Tick(camera,1.1f);
                Require(view.ActiveCount==0 && root.GetComponentsInChildren<AudioSource>().Length==0,"Completed feedback still active");
                camera.transform.position=new Vector3(18,12,-52);
                camera.transform.LookAt(Vector3.right*18);
                Require(view.Play(TownHanImpactKind.Heavy,feet,Vector3.right,camera),"Visible distant contact missing");
                sources=root.GetComponentsInChildren<AudioSource>();
                Require(sources.Length==1 && sources[0].volume<=.0001f,"Distant sample exceeded the source listening radius");
                view.Clear();
                Require(view.ActiveCount==0 && root.GetComponentsInChildren<AudioSource>().Length==0,"Regional LOD retained active voices");
            }
            finally { view.Clear(); UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Han MMO feedback PASS | five source outcomes, contrasting PCM, tangent rings, camera marks, distance, eight-voice budget and LOD release");
        }

        static float Rms(AudioClip clip)
        {
            var samples=new float[clip.samples];
            Require(clip.GetData(samples,0),"Could not read imported PCM");
            double energy=0;
            foreach(float value in samples) energy+=value*value;
            return (float)Math.Sqrt(energy/samples.Length);
        }

        static void Require(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
#endif
