using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    internal enum TownHanImpactKind { Swing=0, Hit=1, Heavy=2, Block=3, Parry=4, GuardBreak=5, Slam=6 }

    // Upper marks face the camera. Ground rings follow the actual tangent plane at the actor's feet.
    internal sealed class TownHanImpactView : IDisposable
    {
        internal const int Capacity = 8;
        static readonly int frameRect = Shader.PropertyToID("_FrameRect");
        readonly Transform owner;
        readonly bool field;
        readonly Voice[] voices = new Voice[Capacity];
        Bank data;
        int next;
        internal int ActiveCount { get; private set; }
        internal int Plays { get; private set; }

        sealed class Voice
        {
            internal Transform Root, Feet;
            internal MeshRenderer Air, Floor;
            internal AudioSource Audio;
            internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
            internal TownHanImpactKind Kind;
            internal Vector3 LocalDirection;
            internal float Age;
            internal int Frame = -1, PairSlot;
            internal bool Mirrored, Active;
        }

        internal TownHanImpactView(Transform owner,bool field=false) { this.owner = owner; this.field=field; }

        internal bool Play(TownHanImpactKind kind, Transform feet, Vector3 attackDirection, Camera camera, int pairSlot = -1, bool sound = true)
        {
            if ((uint)kind > (int)TownHanImpactKind.Slam || !owner || !feet || !camera || !feet.gameObject.activeInHierarchy)
                return false;
            Vector3 screen = camera.WorldToViewportPoint(feet.position);
            if (screen.z < camera.nearClipPlane || screen.z > camera.farClipPlane ||
                screen.x < -.08f || screen.x > 1.08f || screen.y < -.08f || screen.y > 1.08f) return false;
            data ??= Bank.Acquire();
            int index = next;
            // Fill idle voices first. At saturation the oldest scheduled slot is recycled.
            for (int i=0;i<Capacity;i++)
            {
                int available = (next+i)%Capacity;
                if (voices[available] == null || !voices[available].Active) { index = available; break; }
            }
            next = (index+1)%Capacity;
            var voice = voices[index] ??= NewVoice();
            if (!voice.Active) ActiveCount++;
            voice.Audio.Stop();
            voice.Root.gameObject.SetActive(true);
            voice.Kind = kind; voice.Feet = feet; voice.Age = 0; voice.Active = true; voice.Frame = -1;
            voice.PairSlot = pairSlot;
            Vector3 tangent = Vector3.ProjectOnPlane(attackDirection,feet.up);
            voice.LocalDirection = feet.InverseTransformDirection(tangent.sqrMagnitude > 1e-10f ? tangent.normalized : feet.forward);
            UpdateVoice(voice,camera);
            var clip = data.Clips[data.Sounds[(int)kind]];
            voice.Audio.clip = clip;
            voice.Audio.volume = Gain(feet,camera);
            if (sound && voice.Audio.volume > 0) voice.Audio.Play();
            Plays++;
            return true;
        }

        internal void Tick(Camera camera, float deltaTime)
        {
            if (ActiveCount == 0) return;
            foreach (var voice in voices)
            {
                if (voice == null || !voice.Active) continue;
                voice.Age += Mathf.Max(0,deltaTime);
                if (!camera || !voice.Feet || !voice.Feet.gameObject.activeInHierarchy ||
                    voice.Age*data.Fps >= data.Frames[(int)voice.Kind])
                {
                    Stop(voice);
                    continue;
                }
                UpdateVoice(voice,camera);
                if (voice.Audio.isPlaying) voice.Audio.volume=Gain(voice.Feet,camera);
            }
        }

        internal void StopPair(int slot)
        {
            foreach (var voice in voices)
                if (voice != null && voice.Active && voice.PairSlot == slot) Stop(voice);
        }

        void Stop(Voice voice)
        {
            voice.Active=false; voice.Feet=null; voice.Audio.Stop();
            voice.Root.gameObject.SetActive(false); ActiveCount--;
        }

        // The source attenuates by distance on the ground from the camera's focus. Planet-camera
        // altitude is independent of street scale. Let the listener spatialize the already-attenuated sample.
        float Gain(Transform feet,Camera camera)
        {
            var ground = new Plane(feet.up,feet.position);
            var ray = camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
            if (!ground.Raycast(ray,out float along)) return 0;
            float metres = Vector3.Distance(ray.GetPoint(along),feet.position)/Mathf.Max(1e-8f,feet.lossyScale.y);
            float mix=camera.TryGetComponent(out WorldSound sound) ? sound.CityGain : 1;
            return Mathf.Clamp01(1-metres/data.Hearing)*mix;
        }

        Voice NewVoice()
        {
            var v = new Voice { Root=TownDemoView.Child(owner,"Han MMO · 交锋") };
            v.Air=Layer(v.Root,"刀光与碰击"); v.Floor=Layer(v.Root,"地表冲击");
            v.Audio=v.Root.gameObject.AddComponent<AudioSource>();
            v.Audio.playOnAwake=false; v.Audio.spatialBlend=1; v.Audio.dopplerLevel=0;
            v.Audio.rolloffMode=AudioRolloffMode.Custom;
            v.Audio.SetCustomCurve(AudioSourceCurveType.CustomRolloff,AnimationCurve.Linear(0,1,1,1));
            return v;
        }

        MeshRenderer Layer(Transform parent,string name)
        {
            var node=TownDemoView.Child(parent,name);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=data.Quad;
            var renderer=node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=data.Material; renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false; renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return renderer;
        }

        void UpdateVoice(Voice v,Camera camera)
        {
            var feet = v.Feet;
            float scale = feet.lossyScale.y;
            Vector3 direction = feet.TransformDirection(v.LocalDirection), up = feet.up;
            v.Root.position = feet.position;
            var air = v.Air.transform; var floor = v.Floor.transform;
            var observer = camera.transform;
            // A regimental clash can produce several hits in one frame.
            // Keep the Han accent on the weapon side of the chest, leaving
            // the actual head, shield and reacting pose readable.
            Vector3 contact=feet.position+up*(data.Chest*scale);
            if(field)contact+=feet.forward*(.31f*scale);
            air.SetPositionAndRotation(contact-observer.forward*(.16f*scale),observer.rotation);
            floor.SetPositionAndRotation(feet.position+up*(.025f*scale),Quaternion.LookRotation(-up,Vector3.Cross(direction,up)));
            int kind=(int)v.Kind, frame=Mathf.Min(data.Frames[kind]-1,(int)(v.Age*data.Fps));
            float localMetre=scale/Mathf.Max(1e-8f,v.Root.lossyScale.y);
            if(field)localMetre*=v.Kind is TownHanImpactKind.Slam or TownHanImpactKind.GuardBreak?.38f:.255f;
            air.localScale=Vector3.one*(data.AirExtent*localMetre);
            floor.localScale=Vector3.one*(data.FloorExtent[kind]*localMetre);
            bool mirrored = Vector3.Dot(direction,observer.right) < 0;
            if (v.Frame==frame && v.Mirrored==mirrored) return;
            v.Frame=frame; v.Mirrored=mirrored;
            int cell=data.First[kind]+frame;
            if (mirrored && data.LeftFrames[kind]>0)
            {
                // Left-facing geometry and the upright glyph share one draw. The glyph alone uses the regular cell.
                int leftCell=frame<data.LeftFrames[kind] ? data.LeftFirst[kind]+frame : cell;
                SetCell(v.Air,leftCell,false);
            }
            else SetCell(v.Air,cell,mirrored);
            v.Floor.enabled=frame<data.FloorFrames[kind];
            if (v.Floor.enabled) SetCell(v.Floor,cell+data.Frames[kind],false);
            void SetCell(MeshRenderer layer,int index,bool flip)
            {
                float w=1f/data.Columns,h=1f/data.Rows;
                var rect=new Vector4(flip?-w:w,h,(index%data.Columns+(flip?1:0))*w,1-(index/data.Columns+1)*h);
                v.Properties.SetVector(frameRect,rect);
                layer.SetPropertyBlock(v.Properties);
            }
        }

        internal void Clear()
        {
            for (int i=0;i<voices.Length;i++)
            {
                var v=voices[i];
                if (v==null) continue;
                if (v.Root) { v.Audio.Stop(); v.Root.gameObject.SetActive(false); Discard(v.Root.gameObject); }
                voices[i]=null;
            }
            next=ActiveCount=0;
            if (data!=null) { data.Release(); data=null; }
        }

        public void Dispose() => Clear();

        static void Discard(Object item)
        {
            if (!item) return;
#if UNITY_EDITOR
            if (!Application.isPlaying) { Object.DestroyImmediate(item); return; }
#endif
            Object.Destroy(item);
        }

        sealed class Bank
        {
            static Bank shared;
            int users;
            internal int Columns,Rows;
            internal float Fps,AirExtent,Chest,Hearing;
            internal float[] FloorExtent;
            internal int[] First,Frames,Sounds,FloorFrames,LeftFirst,LeftFrames;
            internal AudioClip[] Clips;
            internal Mesh Quad;
            internal Material Material;
            Texture2D atlas;

            internal static Bank Acquire()
            {
                if (shared==null)
                {
                    var next=new Bank();
                    try { next.Load(); shared=next; }
                    catch { next.Destroy(); throw; }
                }
                shared.users++;
                return shared;
            }

            void Load()
            {
                const string path="ORBIS/CivilizationDemo/Han/";
                var file=Resources.Load<TextAsset>(path+"CombatImpacts");
                var shader=Resources.Load<Shader>(path+"CombatImpact");
                if (!file || !shader) throw new InvalidDataException("Missing Han MMO combat feedback");
                using var reader=new BinaryReader(new MemoryStream(file.bytes,false));
                if (reader.ReadUInt32()!=0x32584648) throw new InvalidDataException("Unexpected Han feedback version");
                Columns=reader.ReadByte(); Rows=reader.ReadByte(); int kinds=reader.ReadByte(),sounds=reader.ReadByte();
                Fps=reader.ReadSingle(); AirExtent=reader.ReadSingle(); Chest=reader.ReadSingle(); Hearing=reader.ReadSingle();
                if (kinds!=(int)TownHanImpactKind.Slam+1 || sounds==0 || Columns<1 || Rows<1 || Fps<=0 || AirExtent<=0 || Hearing<=0)
                    throw new InvalidDataException("Invalid Han feedback header");
                First=new int[kinds]; Frames=new int[kinds]; Sounds=new int[kinds];
                FloorFrames=new int[kinds]; FloorExtent=new float[kinds]; LeftFirst=new int[kinds]; LeftFrames=new int[kinds];
                for (int i=0;i<kinds;i++)
                {
                    First[i]=reader.ReadUInt16(); Frames[i]=reader.ReadByte(); Sounds[i]=reader.ReadByte();
                    FloorFrames[i]=reader.ReadByte(); FloorExtent[i]=reader.ReadSingle();
                    LeftFirst[i]=reader.ReadUInt16(); LeftFrames[i]=reader.ReadByte();
                    if (Frames[i]==0 || FloorFrames[i]>Frames[i] || First[i]+Frames[i]+FloorFrames[i]>Columns*Rows || Sounds[i]>=sounds ||
                        !(FloorExtent[i]>0) || LeftFrames[i]>Frames[i] || LeftFirst[i]+LeftFrames[i]>Columns*Rows)
                        throw new InvalidDataException("Invalid Han feedback clip");
                }
                atlas=new Texture2D(2,2,TextureFormat.RGBA32,false) { name="Han MMO combat frames",
                    filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave };
                if (!ImageConversion.LoadImage(atlas,reader.ReadBytes(reader.ReadInt32()),true)) throw new InvalidDataException("Invalid Han atlas");
                Material=new Material(shader) { name="Han MMO combat pixels",mainTexture=atlas,hideFlags=HideFlags.DontSave };
                Clips=new AudioClip[sounds];
                for (int i=0;i<sounds;i++)
                {
                    int hz=reader.ReadInt32(),length=reader.ReadInt32();
                    if (hz<8000 || hz>96000 || length<1 || length>hz*4) throw new InvalidDataException("Invalid Han audio clip");
                    var pcm=new float[length];
                    for (int j=0;j<length;j++) pcm[j]=reader.ReadInt16()/32768f;
                    Clips[i]=AudioClip.Create("Han MMO contact "+i,length,1,hz,false);
                    if (!Clips[i].SetData(pcm,0)) throw new InvalidDataException("Could not load Han audio");
                }
                if (reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidDataException("Trailing data in Han feedback");
                Quad=new Mesh { name="Han MMO effect plane",hideFlags=HideFlags.DontSave,
                    vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)},
                    uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up},triangles=new[]{0,2,1,0,3,2} };
                Quad.UploadMeshData(true);
            }

            internal void Release() { if (--users==0) { shared=null; Destroy(); } }
            void Destroy()
            {
                if (Clips!=null) foreach (var clip in Clips) Discard(clip);
                Discard(Material); Discard(Quad); Discard(atlas);
            }
        }
    }
}
