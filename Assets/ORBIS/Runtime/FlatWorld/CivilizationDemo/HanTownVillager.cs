using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    /// <summary>A town resident on the Han RT rig. The returned root faces +Z and stands at ground level.</summary>
    [DisallowMultipleComponent]
    public sealed partial class HanTownVillager : MonoBehaviour
    {
        private const string ResourcePath = "ORBIS/CivilizationDemo/Han/";
        private const float TransitionSeconds = .16f;
        private static readonly int PoseId = Shader.PropertyToID("_HanPose");
        private static readonly int LookId = Shader.PropertyToID("_HanLook");
        private static readonly int ClipId = Shader.PropertyToID("_HanClip");
        private static readonly int PreviousClipId = Shader.PropertyToID("_HanPreviousClip");
        private static SharedAssets assets;
        static readonly ProfilerMarker prepareAtlas=new("ORBIS.Resident.Atlas");
        static readonly ProfilerMarker loadResources=new("ORBIS.Resident.Resources");
        static readonly ProfilerMarker loadDirectory=new("ORBIS.Resident.IdentityIndex");
        static readonly ProfilerMarker loadOutfits=new("ORBIS.Resident.Wardrobe");
        static readonly ProfilerMarker buildResident=new("ORBIS.Resident.Character");
        static readonly ProfilerMarker fitMesh=new("ORBIS.Resident.Mesh");
        static readonly ProfilerMarker submitMesh=new("ORBIS.Resident.Upload");
        static readonly ProfilerMarker fitBody=new("ORBIS.Resident.Fit");
        static readonly ProfilerMarker equipTool=new("ORBIS.Resident.Tool");
        static readonly ProfilerMarker prepareMotion=new("ORBIS.Resident.Motion");
        private static int owners;
        internal static Material SharedMaterial => assets?.Material;
        internal Mesh PoseMesh => bodyMesh.sharedMesh;
        internal MaterialPropertyBlock PoseProperties => properties;
        internal static Texture PoseAtlas => assets?.PoseAtlas;
        // The shared kit can be prepared once per live map. No resident
        // exists until there is a real assignment or a visible street.
        internal static void RetainCache() => owners++;
        internal static void ReleaseCache()
        {
            if (--owners != 0) return;
            LabourPose.DropStage();
            assets?.Release();
            assets = null;
        }

        private enum Motion { Idle, Walk, Work }
        private MeshRenderer body;
        private MaterialPropertyBlock properties;
        private Motion motion;
        private MeshFilter bodyMesh;
        private Mesh civilianMesh;
        private IdentityLease civilianLease, dutyLease;
        private string cultureFamily;
        private bool requestedWork;
        private float phaseSeconds, walkPhase, clockStart, travelSpeed;
        private Vector4 clip;

        public static HanTownVillager Create(Transform parent, int variant) => Create(parent, variant, "Huaxia");

        public int AppearanceIndex { get; private set; }
        public bool IsFemale => (AppearanceIndex & 1) != 0;

        public static HanTownVillager Create(Transform parent, int variant, string family) => Create(parent, variant, family, 0);

        public static HanTownVillager Create(Transform parent, int variant, string family, int settlementKey) =>
            Create(parent,variant,family,settlementKey,false);

        internal static HanTownVillager Create(Transform parent, int variant, string family, int settlementKey, bool portrait)
        {
            if (assets == null) assets = new SharedAssets();
            var identity = new TownResidentIdentity(settlementKey, variant);
            uint seed = unchecked((uint)identity.Subject * 2654435761u);
            int style = (int)((settlementKey == 0 ? (uint)variant : seed >> 8) % 6u);
            return CreateResident(parent,family,seed,style,identity.Appearance,identity.Female,portrait);
        }

        internal static HanTownVillager CreateRecorded(Transform parent,EmpireCraft.Core.EmpireWorld world,
            EmpireCraft.Core.Person person,string localFamily)
        {
            return CreateRecorded(parent,new ResidentLikeness(world,person),localFamily,false);
        }

        internal static HanTownVillager CreateRecorded(Transform parent, ResidentLikeness likeness,
            string localFamily, bool portrait)
        {
            string family=string.IsNullOrEmpty(likeness.Origin)?localFamily:likeness.Origin;
            return CreateStreetResident(parent,family,likeness.Seed,likeness.Female,portrait);
        }

        internal static HanTownVillager CreateStreetResident(Transform parent,string family,uint seed,
            bool female,bool portrait)
        {
            assets ??= new SharedAssets();
            int style=TownCrowdResident.StyleFor(seed);
            int shape=style%3*2+(female?1:0);
            return CreateResident(parent,family,seed,style,shape,female,portrait);
        }

        static HanTownVillager CreateResident(Transform parent,string family,uint seed,int style,int appearance,bool female,bool portrait=false)
        {
            using var resident=buildResident.Auto();
            assets.Model(family, style, appearance == 0 && !portrait, out var mesh, out var look, out var familyName);
            string normalized = familyName == "Han RT" ? "Huaxia" : familyName;
            var lease = appearance == 0 && !portrait ? null :
                assets.AcquireIdentity(normalized, appearance, TownGuardRole.Civilian, portrait);
            look.y=FacialHair(seed,female,0);
            var root = new GameObject(familyName + " · 平民");
            root.transform.SetParent(parent, false);
            if (parent) root.layer = parent.gameObject.layer;
            var actor = root.AddComponent<HanTownVillager>();
            actor.body = root.AddComponent<MeshRenderer>();
            actor.bodyMesh = root.AddComponent<MeshFilter>();
            actor.bodyMesh.sharedMesh = actor.civilianMesh = lease?.Mesh ?? mesh;
            actor.civilianLease = lease;
            actor.AppearanceIndex = appearance;
            actor.residentSeed = seed;
            actor.residentStyle = style;
            actor.cultureFamily = normalized;
            actor.body.sharedMaterial = assets.Material;
            actor.body.shadowCastingMode = ShadowCastingMode.On;
            actor.body.receiveShadows = true;
            actor.body.lightProbeUsage = LightProbeUsage.Off;
            actor.body.reflectionProbeUsage = ReflectionProbeUsage.Off;
            actor.properties = new MaterialPropertyBlock();
            actor.phaseSeconds = ((seed >> 8) & 65535u) / 65536f * 4f;
            actor.walkPhase = Mathf.Repeat(actor.phaseSeconds, 1f);
            actor.properties.SetVector(LookId, look);
            actor.residentEra=2;
            actor.ApplyLifeLook();
            actor.clockStart = Time.timeSinceLevelLoad;
            actor.clip = assets.Clips[(int)Motion.Idle].Playback(1, actor.clockStart + actor.phaseSeconds);
            actor.SetPlayback(actor.clip, false);
            owners++;
            return actor;
        }

        public void SetMotion(float walking01, bool working)
        {
            if (properties == null) return;
            if(marching)
            {
                marching=false;
                SetPlayback(clip,false);
            }
            EndLabour();
            ClearWallPose();
            // walking01 in (1, 2] requests a run: civilians get the shader forward-lean + accelerated stride,
            // while military units & battlefield deserters keep their armor look intact with accelerated stride!
            bool run = walking01 > 1.05f && GuardRole == TownGuardRole.Civilian;
            float speed = walking01 > 1.05f ? 1f + Mathf.Clamp01(walking01 - 1f) : Mathf.Clamp01(walking01);
            if (run != running) { running = run; ApplyLifeLook(); }
            requestedWork = working;
            Motion next = speed > .04f ? Motion.Walk : working && GuardRole == TownGuardRole.Civilian ? Motion.Work : Motion.Idle;
            bool gallop = next == Motion.Walk && GuardRole == TownGuardRole.Cavalry && speed > 1.05f;
            bool changeGait = motion == Motion.Walk && next == Motion.Walk &&
                (clip.x == assets.Clips[(int)Motion.Work].First) != gallop;
            if (!changeGait && next == motion && (next != Motion.Walk || Mathf.Approximately(speed, travelSpeed))) return;

            // Preserve the fractional stride across speed changes. _Time.y shares
            // the level clock. Steady idle, work and walk never upload another block.
            float now = fieldClock?.Elapsed ?? Time.timeSinceLevelLoad;
            Vector4 previous = clip;
            previous.w = Mathf.Repeat(previous.w + (now - clockStart) * previous.z, 1);
            if (motion == Motion.Walk) walkPhase = previous.w;
            bool blend = next != motion || changeGait;
            motion = next;
            travelSpeed = speed;
            clockStart = now;
            float walkRate = speed <= 1f ? Mathf.Lerp(.25f, 1f, speed) : Mathf.Lerp(1.35f, 2.1f, speed - 1f);
            clip = next == Motion.Work ? WorkPlayback(now + phaseSeconds)
                : assets.Clips[(int)next].Playback(next == Motion.Walk ? walkRate : 1, now + phaseSeconds);
            if (gallop)
            {
                // The cavalry columns of these rows contain a separate gait.
                // Keep Walk's speed and the individual rider's current phase.
                var charge = assets.Clips[(int)Motion.Work];
                clip.x = charge.First;
                clip.y = charge.Count;
            }
            if (next == Motion.Walk) clip.w = walkPhase;
            SetPlayback(previous, blend);
        }

        private void SetPlayback(Vector4 previous, bool blend)
        {
            properties.SetVector(PreviousClipId, previous);
            properties.SetVector(ClipId, clip);
            properties.SetVector(PoseId, new Vector4(clockStart, 1f / TransitionSeconds, blend ? 0 : 1, fieldClock==null?1:2));
            body.SetPropertyBlock(properties);
            if(studioCrown)studioCrown.SetPropertyBlock(properties);
        }

        private void OnDestroy()
        {
            if (properties == null) return;
            ClearWallPose();
            if(studioCrownMesh)ReleaseStudioCrown(ownerDestroyed:true);
            assets.ReturnEpoch(epochLease);
            assets.ReturnIdentity(civilianLease);
            assets.ReturnIdentity(dutyLease);
            ReleaseCache();
        }

        private readonly struct Clip
        {
            private readonly int first, count;
            private readonly float duration;

            public Clip(BinaryReader data)
            {
                first = data.ReadInt32();
                count = data.ReadInt32();
                duration = data.ReadSingle();
            }

            public Vector4 Playback(float rate, float time) =>
                new Vector4(first, count, rate / duration, Mathf.Repeat(time / duration, 1f));

            public int First => first;
            public int Count => count;
            public float Duration => duration;
        }

        // All families share a palette texture, material and 3x4 pose atlas. Only
        // families present in a detailed town allocate their own GPU costume mesh.
        private sealed partial class SharedAssets
        {
            private Mesh original;
            int kitBase;
            public readonly Material Material;
            public readonly Clip[] Clips;
            private Texture2D ramps, poses;
            public Texture PoseAtlas => poses;
            private readonly byte[] civilianPalette;
            private readonly Dictionary<string, Outfit> outfits = new Dictionary<string, Outfit>(StringComparer.OrdinalIgnoreCase);

            [StructLayout(LayoutKind.Sequential)]
            private struct Vertex
            {
                public Vector3 Position, Normal;
                public Vector4 Part, Garment;

                public Vertex(BinaryReader data)
                {
                    Position = Read3(data);
                    Normal = Read3(data);
                    Part = Read4(data);
                    Garment = Read4(data);
                }
            }

            // One scratch buffer per shared wardrobe. The detailed meshes
            // are read and uploaded serially on Unity's main thread. The
            // detached street-outfit worker owns its own data and decoder.
            // Read only complete runs, leaving pose and hair payloads intact.
            // Other layouts use the original little-endian scalar reader.
            const int VertexBytes=14*sizeof(float);
            const int GeometryBatch=128;
            readonly byte[] geometryBatch=BitConverter.IsLittleEndian &&
                MemoryMarshal.AsBytes(new Vertex[1].AsSpan()).Length==VertexBytes
                ? new byte[GeometryBatch*VertexBytes] : null;
            void FillGeometry(BinaryReader input,int wanted)
            {
                for(int n=0;n<wanted;)
                {
                    int got=input.Read(geometryBatch,n,wanted-n);
                    if(got==0)throw new EndOfStreamException();
                    n+=got;
                }
            }
            Vertex DecodeVertex(BinaryReader input,int at,int count)
            {
                if(geometryBatch==null)return new Vertex(input);
                int slot=at%GeometryBatch;
                if(slot==0)FillGeometry(input,Math.Min(GeometryBatch,count-at)*VertexBytes);
                return MemoryMarshal.Cast<byte,Vertex>(geometryBatch.AsSpan())[slot];
            }
            void DecodeFaces(BinaryReader input,int[] destination,int start,int end)
            {
                if(geometryBatch==null)
                {
                    for(int i=start;i<end;i++)destination[i]=input.ReadUInt16();
                    return;
                }
                var values=MemoryMarshal.Cast<byte,ushort>(geometryBatch.AsSpan());
                while(start<end)
                {
                    int count=Math.Min(values.Length,end-start);
                    FillGeometry(input,count*sizeof(ushort));
                    for(int i=0;i<count;i++)destination[start+i]=values[i];
                    start+=count;
                }
            }

            private sealed class Outfit
            {
                public string Family;
                public ushort Primary, Alternate;
                public readonly ushort[] Skin = new ushort[4];
                public Mesh Mesh;
            }

            public SharedAssets(TextAsset source=null,Shader shader=null,TextAsset costumes=null)
            {
                using var timing=prepareAtlas.Auto();
                using(loadResources.Auto())
                {
                    if(!source)source = Resources.Load<TextAsset>(ResourcePath + "Pingmin");
                    if(!shader)shader = Resources.Load<Shader>(ResourcePath + "HanPixel");
                    if(!costumes)costumes = Resources.Load<TextAsset>(ResourcePath + "ResidentWardrobe");
                }
                if (!source || !shader || !costumes) throw new InvalidOperationException("Missing town resident resources.");
                byte[] extraPalette;
                using(loadOutfits.Auto())extraPalette=ReadOutfitIndex(costumes.bytes);
                // Preserve the original atlas and pigments, skip the old geometry.
                var bytes=source.GetData<byte>();
                const int fixedHeader=7*sizeof(int)+6*sizeof(float);
                using var header=new BinaryReader(new MemoryStream(bytes.GetSubArray(0,fixedHeader).ToArray(),false));
                if(header.ReadUInt32()!=0x31564e48u)throw new InvalidDataException("Unknown Han RT mesh version.");
                int baseVertices=header.ReadInt32();
                int baseIndices=header.ReadInt32();
                int controls=header.ReadInt32(),frames=header.ReadInt32(),paletteRows=header.ReadInt32(),clipCount=header.ReadInt32();
                int directory=checked(clipCount*12+paletteRows*16);
                int baseOffset=checked(fixedHeader+directory);
                int baseBytes=checked(baseVertices*VertexBytes+baseIndices*sizeof(ushort));
                using var data=new BinaryReader(new MemoryStream(bytes.GetSubArray(fixedHeader,directory).ToArray(),false));
                Clips = new Clip[clipCount];
                for (int i = 0; i < clipCount; i++) Clips[i] = new Clip(data);
                // The shader applies palette accents in authored sRGB before writing scene-linear radiance.
                byte[] originalPalette = data.ReadBytes(paletteRows * 16);
                var palette = new byte[originalPalette.Length + extraPalette.Length];
                originalPalette.CopyTo(palette, 0);
                extraPalette.CopyTo(palette, originalPalette.Length);
                civilianPalette = palette;
                ramps = Texture(4, palette.Length / 16, TextureFormat.RGBA32, palette, "Town resident pigments");
                var motion=bytes.GetSubArray(checked(baseOffset+baseBytes),checked(controls*3*frames*16));
                poses=CreateTexture(controls*3,frames,TextureFormat.RGBAFloat,"Han RT pose atlas");
                poses.LoadRawTextureData(motion);
                // Adjust the writable upload buffer, leaving the shared TextAsset intact.
                var upload=poses.GetRawTextureData<byte>().AsSpan();
                FitWorkReach(upload,controls*48);
                ReadSockets(upload,controls,frames);
                poses.Apply(false,true);
                Material = new Material(shader) { name = "Town residents · 地表光照像素", enableInstancing = true };
                Material.SetTexture("_HanAtlas", poses);
                Material.SetTexture("_HanPalette", ramps);
                TownArchitecture.ApplyMapLighting(Material);
            }

            // The original work clip curls both palms through the front of a
            // full apron. Turn each arm as a unit about its animated shoulder
            // before extracting prop sockets. The left grip starts further back.
            // Only the five civilian arm controls on each side move. Mounted
            // channels use the same frame numbers for a different animation.
            void FitWorkReach(Span<byte> atlas,int stride)
            {
                var work=Clips[(int)Motion.Work];
                for(int frame=work.First;frame<work.First+work.Count;frame++)
                {
                    var rows=MemoryMarshal.Cast<byte,Vector4>(atlas.Slice(frame*stride,stride));
                    Swing(rows,23,-.155f,LabourPose.LeftBind,.283f);
                    Swing(rows,28,.203f,LabourPose.RightBind,.203f);
                }
                static void Swing(Span<Vector4> rows,int arm,float shoulderX,Vector3 grip,float arc)
                {
                    var palm=new Vector4(grip.x,grip.y,grip.z,1);
                    float reach=Vector4.Dot(rows[3*(arm+4)+2],palm);
                    float angle=arc*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.019f,.149f,reach));
                    if(angle<=0)return;
                    var shoulder=new Vector4(shoulderX,1.382f,-.014f,1);
                    float py=Vector4.Dot(rows[3*arm+1],shoulder),pz=Vector4.Dot(rows[3*arm+2],shoulder);
                    float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
                    for(int j=3*arm;j<3*(arm+5);j+=3)
                    {
                        var y=rows[j+1];var z=rows[j+2];
                        y.w-=py;z.w-=pz;
                        rows[j+1]=c*y+s*z;
                        rows[j+2]=c*z-s*y;
                        rows[j+1].w+=py;rows[j+2].w+=pz;
                    }
                }
            }

            private byte[] ReadOutfitIndex(byte[] wardrobe)
            {
                using var data = new BinaryReader(new MemoryStream(wardrobe, false));
                if (data.ReadUInt32() != 0x32545752u) throw new InvalidDataException("Unknown town wardrobe version.");
                int count = data.ReadUInt16(), rows = data.ReadUInt16();
                byte[] palette = data.ReadBytes(rows * 16);
                kitBase=data.ReadInt32();
                data.ReadInt32(); // Legacy body index count
                int length=data.ReadInt32();
                data.BaseStream.Position+=length;
                for (int i = 0; i < count; i++)
                {
                    var outfit = new Outfit { Family = data.ReadString(), Primary = data.ReadUInt16(), Alternate = data.ReadUInt16() };
                    for (int tone = 0; tone < outfit.Skin.Length; tone++) outfit.Skin[tone] = data.ReadUInt16();
                    data.BaseStream.Position+=8;
                    outfits.Add(outfit.Family, outfit);
                }
                // Winter garments reuse the steppe dyes, but never share the
                // fitted mesh. Old military archives only have the steppe kit.
                if(!outfits.ContainsKey("WinterCamp") && outfits.TryGetValue("Youmu",out var steppe))
                {
                    var winter=new Outfit {Family="WinterCamp",Primary=steppe.Primary,Alternate=steppe.Alternate};
                    steppe.Skin.CopyTo(winter.Skin,0);
                    outfits.Add(winter.Family,winter);
                }
                return palette;
            }

            static string EquipmentFamily(string family)=>family=="WinterCamp"?"Youmu":family;

            public void Model(string family, int style, bool needOriginal, out Mesh mesh, out Vector4 look, out string familyName)
            {
                family=TownArchitecture.StyleOf(family).ToString();
                float accessories = style == 2 || style == 5 ? 0f : 1f;
                if (string.Equals(family, "Huaxia", StringComparison.OrdinalIgnoreCase))
                {
                    familyName = "Han RT";
                    if(needOriginal && !original)original=Sew(family,0,new ResidentPattern(family,0,true));
                    mesh = original;
                    look = new Vector4((style + 2) % 5, style % 3, style == 2 ? 8 : style == 4 ? 7 : 6, accessories);
                    return;
                }
                if (family == null || !outfits.TryGetValue(family, out var outfit)) outfit = outfits["Neutral"];
                if(needOriginal && !outfit.Mesh)
                    outfit.Mesh=Sew(outfit.Family,0,new ResidentPattern(outfit.Family,0,true));
                familyName = outfit.Family;
                mesh = outfit.Mesh;
                look = new Vector4(outfit.Skin[style % 4], style % 3, style == 2 || style == 4 ? outfit.Alternate : outfit.Primary, accessories);
            }

            internal Mesh Sew(string family,int appearance,ResidentPattern pattern)
            {
                using var timing=fitMesh.Auto();
                if(appearance!=0)Fit(pattern,appearance);
                // Enclose the full walking, seated and working envelopes, not
                // just the rest pose. Includes optional basket and headwear.
                var bounds=new Bounds(new Vector3(0,.88f,.08f),new Vector3(2.35f,2.35f,2.6f));
                return Upload(pattern.Points,pattern.Normals,pattern.Parts,pattern.Fabrics,pattern.Faces,
                    bounds,$"{family} · resident {appearance}");
            }

            void Fit(ResidentPattern pattern,int appearance)
            {
                for(int i=0;i<pattern.Points.Length;i++)
                {
                    if(pattern.Parts[i].x>=283 && (pattern.Parts[i].x<=300 || pattern.FixedWeapon))continue; // rigid equipment
                    var v=new Vertex{Position=pattern.Points[i],Normal=pattern.Normals[i]};
                    ShapeVertex(ref v,appearance);
                    pattern.Points[i]=v.Position;
                    pattern.Normals[i]=v.Normal;
                }
            }

            // The same fitted pattern supplies campaign markers, streets,
            // portraits and the field. The original archive still owns the
            // animated carriage, the motion data and the wardrobe directory.
            Mesh Uniform(string family,int appearance,BinaryReader data,int vertices,int indices,
                Vector3 lower,Vector3 upper,EeUnitId unit,string name,bool freeHands=false,bool carriage=false)
            {
                using var timing=fitMesh.Auto();
                bool mounted=unit is EeUnitId.ScoutOutrider or EeUnitId.LightHorseman or
                    EeUnitId.HeavyCataphract or EeUnitId.CuirassierDragoon;
                var body=new ResidentPattern(family,appearance,true,true,mounted,unit,freeHands);
                if(appearance!=0)Fit(body,appearance);
                var bounds=new Bounds((lower+upper)*.5f,upper-lower+Vector3.one*(appearance==0?.22f:.36f));
                bounds.Encapsulate(body.Envelope);
                string label=$"{family} · {name} · {appearance}";
                if(!carriage)
                    return Upload(body.Points,body.Normals,body.Parts,body.Fabrics,body.Faces,bounds,label);

                // Keep only the ground and two wheel sockets. No hidden
                // soldier or orphaned triangles from the legacy coat.
                if(data.ReadBytes(35).Length!=35)throw new EndOfStreamException();
                int prefix=body.Points.Length, size=checked(prefix+vertices);
                var points=new Vector3[size];var normals=new Vector3[size];
                var parts=new Vector4[size];var garment=new Vector4[size];
                body.Points.CopyTo(points,0);body.Normals.CopyTo(normals,0);
                body.Parts.CopyTo(parts,0);body.Fabrics.CopyTo(garment,0);
                var remap=new int[vertices];
                int count=prefix;
                for(int i=0;i<vertices;i++)
                {
                    Vertex v=DecodeVertex(data,i,vertices);
                    if(v.Part.x!=283 && v.Part.x!=284)continue;
                    remap[i]=count;
                    points[count]=v.Position;normals[count]=v.Normal;
                    parts[count]=v.Part;garment[count++]=v.Garment;
                }
                var faces=new int[checked(body.Faces.Length+indices)];
                body.Faces.CopyTo(faces,0);
                DecodeFaces(data,faces,body.Faces.Length,faces.Length);
                int kept=body.Faces.Length;
                for(int i=kept;i<faces.Length;i+=3)
                {
                    int a=remap[faces[i]-kitBase],b=remap[faces[i+1]-kitBase],c=remap[faces[i+2]-kitBase];
                    if(a==0 || b==0 || c==0)continue;
                    faces[kept++]=a;faces[kept++]=b;faces[kept++]=c;
                }
                Array.Resize(ref faces,kept);Array.Resize(ref points,count);Array.Resize(ref normals,count);
                Array.Resize(ref garment,count);Array.Resize(ref parts,count);
                return Upload(points,normals,parts,garment,faces,bounds,label);
            }

            static Mesh Upload(Vector3[] points,Vector3[] normals,Vector4[] parts,Vector4[] garment,
                int[] faces,Bounds bounds,string name)
            {
                using var submit=submitMesh.Auto();
                var mesh=new Mesh{name=name};
                if(points.Length>65535)mesh.indexFormat=IndexFormat.UInt32;
                mesh.vertices=points;mesh.normals=normals;
                mesh.SetUVs(0,parts);mesh.SetUVs(1,garment);
                mesh.SetTriangles(faces,0,false);
                mesh.bounds=bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }

            private static Vector3 Read3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            private static Vector4 Read4(BinaryReader r) => new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            static Texture2D CreateTexture(int width,int height,TextureFormat format,string name)
            {
                return new Texture2D(width,height,format,false,true)
                {
                    name = name,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                    anisoLevel = 0
                };
            }

            private static Texture2D Texture(int width, int height, TextureFormat format, byte[] bytes, string name)
            {
                var texture=CreateTexture(width,height,format,name);
                texture.LoadRawTextureData(bytes);
                texture.Apply(false, true);
                return texture;
            }

            public void Release()
            {
                foreach (var outfit in outfits.Values) if (outfit.Mesh) Free(outfit.Mesh);
                if(labourAtlas)Free(labourAtlas);
                ReleaseGuardMeshes();
                ReleaseWatchTorches();
                ReleaseIdentities();
                if(original)Free(original);
                foreach (UnityEngine.Object item in new UnityEngine.Object[] { Material, poses, ramps }) Free(item);
            }

            private static void Free(UnityEngine.Object item)
            {
                if (Application.isPlaying) Destroy(item);
                else DestroyImmediate(item);
            }
        }
    }
}
