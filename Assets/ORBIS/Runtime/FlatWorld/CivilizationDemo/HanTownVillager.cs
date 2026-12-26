using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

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

        public static HanTownVillager Create(Transform parent, int variant, string family, int settlementKey)
        {
            if (assets == null) assets = new SharedAssets();
            var identity = new TownResidentIdentity(settlementKey, variant);
            uint seed = unchecked((uint)identity.Subject * 2654435761u);
            int style = (int)((settlementKey == 0 ? (uint)variant : seed >> 8) % 6u);
            return CreateResident(parent,family,seed,style,identity.Appearance,identity.Female);
        }

        internal static HanTownVillager CreateRecorded(Transform parent,EmpireCraft.Core.EmpireWorld world,
            EmpireCraft.Core.Person person,string localFamily)
        {
            assets ??= new SharedAssets();
            var record=world.Lives.For(person);
            string family=string.IsNullOrEmpty(record?.AppearanceOrigin)?localFamily:record.AppearanceOrigin;
            uint seed=world.Lives.Appearance(person);
            int style=(int)(TownCrowdResident.Hash(seed+3)%6);
            bool female=person.Sex==EmpireCraft.Core.Sex.Female;
            return CreateResident(parent,family,seed,style,style%3*2+(female?1:0),female);
        }

        static HanTownVillager CreateResident(Transform parent,string family,uint seed,int style,int appearance,bool female)
        {
            using var resident=buildResident.Auto();
            assets.Model(family, style, appearance == 0, out var mesh, out var look, out var familyName);
            string normalized = familyName == "Han RT" ? "Huaxia" : familyName;
            var lease = appearance == 0 ? null : assets.AcquireIdentity(normalized, appearance, TownGuardRole.Civilian);
            if (female) look.y = 0;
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
            actor.clockStart = Time.timeSinceLevelLoad;
            actor.clip = assets.Clips[(int)Motion.Idle].Playback(1, actor.clockStart + actor.phaseSeconds);
            actor.SetPlayback(actor.clip, false);
            owners++;
            return actor;
        }

        public void SetMotion(float walking01, bool working)
        {
            if (properties == null) return;
            EndLabour();
            ClearWallPose();
            // walking01 in (1, 2] requests a run: civilians get the shader forward-lean + accelerated stride,
            // while military units & battlefield deserters keep their armor look intact with accelerated stride!
            bool run = walking01 > 1.05f && GuardRole == TownGuardRole.Civilian;
            float speed = walking01 > 1.05f ? 1f + Mathf.Clamp01(walking01 - 1f) : Mathf.Clamp01(walking01);
            if (run != running) { running = run; ApplyLifeLook(); }
            requestedWork = working;
            Motion next = speed > .04f ? Motion.Walk : working && GuardRole == TownGuardRole.Civilian ? Motion.Work : Motion.Idle;
            if (next == motion && (next != Motion.Walk || Mathf.Approximately(speed, travelSpeed))) return;

            // Preserve the fractional stride across speed changes. _Time.y shares
            // the level clock. Steady idle, work and walk never upload another block.
            float now = Time.timeSinceLevelLoad;
            Vector4 previous = clip;
            previous.w = Mathf.Repeat(previous.w + (now - clockStart) * previous.z, 1);
            if (motion == Motion.Walk) walkPhase = previous.w;
            bool blend = next != motion;
            motion = next;
            travelSpeed = speed;
            clockStart = now;
            float walkRate = speed <= 1f ? Mathf.Lerp(.25f, 1f, speed) : Mathf.Lerp(1.35f, 2.1f, speed - 1f);
            clip = next == Motion.Work ? WorkPlayback(now + phaseSeconds)
                : assets.Clips[(int)next].Playback(next == Motion.Walk ? walkRate : 1, now + phaseSeconds);
            if (next == Motion.Walk) clip.w = walkPhase;
            SetPlayback(previous, blend);
        }

        private void SetPlayback(Vector4 previous, bool blend)
        {
            properties.SetVector(PreviousClipId, previous);
            properties.SetVector(ClipId, clip);
            properties.SetVector(PoseId, new Vector4(clockStart, 1f / TransitionSeconds, blend ? 0 : 1, 1));
            body.SetPropertyBlock(properties);
        }

        private void OnDestroy()
        {
            if (properties == null) return;
            ClearWallPose();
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
            readonly int baseOffset,baseBytes,baseVertices,baseIndices;
            readonly Vector3 baseLower,baseUpper;
            public readonly Material Material;
            public readonly Clip[] Clips;
            private Texture2D ramps, poses;
            public Texture PoseAtlas => poses;
            private readonly byte[] civilianPalette;
            private readonly byte[] wardrobe;
            private readonly Dictionary<string, Outfit> outfits = new Dictionary<string, Outfit>(StringComparer.OrdinalIgnoreCase);
            private Vertex[] sharedBody;
            private int[] sharedFaces;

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
                public int Offset, Length;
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
                wardrobe = costumes.bytes;
                byte[] extraPalette;
                using(loadOutfits.Auto())extraPalette=ReadOutfitIndex();
                // The rig and palette are shared. Only an unmodified
                // Huaxia civilian needs the embedded full-resolution mesh.
                var bytes=source.GetData<byte>();
                const int fixedHeader=7*sizeof(int)+6*sizeof(float);
                using var header=new BinaryReader(new MemoryStream(bytes.GetSubArray(0,fixedHeader).ToArray(),false));
                if(header.ReadUInt32()!=0x31564e48u)throw new InvalidDataException("Unknown Han RT mesh version.");
                baseVertices=header.ReadInt32();
                baseIndices=header.ReadInt32();
                int controls=header.ReadInt32(),frames=header.ReadInt32(),paletteRows=header.ReadInt32(),clipCount=header.ReadInt32();
                baseLower=Read3(header);
                baseUpper=Read3(header);
                int directory=checked(clipCount*12+paletteRows*16);
                baseOffset=checked(fixedHeader+directory);
                baseBytes=checked(baseVertices*VertexBytes+baseIndices*sizeof(ushort));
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
                ReadSockets(motion.AsReadOnlySpan(),controls,frames);
                poses=CreateTexture(controls*3,frames,TextureFormat.RGBAFloat,"Han RT pose atlas");
                poses.LoadRawTextureData(motion);
                poses.Apply(false,true);
                Material = new Material(shader) { name = "Town residents · 地表光照像素", enableInstancing = true };
                Material.SetTexture("_HanAtlas", poses);
                Material.SetTexture("_HanPalette", ramps);
                TownArchitecture.ApplyMapLighting(Material);
            }

            private byte[] ReadOutfitIndex()
            {
                using var data = new BinaryReader(new MemoryStream(wardrobe, false));
                if (data.ReadUInt32() != 0x32545752u) throw new InvalidDataException("Unknown town wardrobe version.");
                int count = data.ReadUInt16(), rows = data.ReadUInt16();
                byte[] palette = data.ReadBytes(rows * 16);
                sharedBody = new Vertex[data.ReadInt32()];
                sharedFaces = new int[data.ReadInt32()];
                int length = data.ReadInt32();
                using (var geometry = OpenGeometry((int)data.BaseStream.Position, length))
                {
                    for (int i = 0; i < sharedBody.Length; i++) sharedBody[i] = DecodeVertex(geometry,i,sharedBody.Length);
                    DecodeFaces(geometry,sharedFaces,0,sharedFaces.Length);
                }
                data.BaseStream.Position += length;
                for (int i = 0; i < count; i++)
                {
                    var outfit = new Outfit { Family = data.ReadString(), Primary = data.ReadUInt16(), Alternate = data.ReadUInt16() };
                    for (int tone = 0; tone < outfit.Skin.Length; tone++) outfit.Skin[tone] = data.ReadUInt16();
                    outfit.Offset = data.ReadInt32();
                    outfit.Length = data.ReadInt32();
                    outfits.Add(outfit.Family, outfit);
                }
                return palette;
            }

            private BinaryReader OpenGeometry(int offset, int length)
            {
                var packed = new MemoryStream(wardrobe, offset, length, false);
                var inflated = new DeflateStream(packed, CompressionMode.Decompress);
                return new BinaryReader(new BufferedStream(inflated, 32768));
            }

            public void Model(string family, int style, bool needOriginal, out Mesh mesh, out Vector4 look, out string familyName)
            {
                family = family?.Trim();
                float accessories = style == 2 || style == 5 ? 0f : 1f;
                if (string.Equals(family, "Huaxia", StringComparison.OrdinalIgnoreCase))
                {
                    familyName = "Han RT";
                    if(needOriginal && !original)
                    {
                        var file=Resources.Load<TextAsset>(ResourcePath+"Pingmin");
                        if(!file)throw new InvalidOperationException("Missing Han RT mesh.");
                        var geometry=file.GetData<byte>().GetSubArray(baseOffset,baseBytes).ToArray();
                        using var source=new BinaryReader(new MemoryStream(geometry,false));
                        original=ReadMesh(source,baseVertices,baseIndices,baseLower,baseUpper,"Han RT · Pingmin",tailored:true);
                    }
                    mesh = original;
                    look = new Vector4((style + 2) % 5, style % 3, style == 2 ? 8 : style == 4 ? 7 : 6, accessories);
                    return;
                }
                if (family == null || !outfits.TryGetValue(family, out var outfit)) outfit = outfits["Neutral"];
                if (needOriginal && !outfit.Mesh)
                {
                    using var data = OpenGeometry(outfit.Offset, outfit.Length);
                    int vertices = data.ReadInt32(), indices = data.ReadInt32();
                    var lower = Read3(data);
                    var upper = Read3(data);
                    byte[] limbPigments = data.ReadBytes(35);
                    outfit.Mesh = ReadMesh(data, vertices, indices, lower, upper, outfit.Family + " town resident", limbPigments,tailored:true);
                }
                familyName = outfit.Family;
                mesh = outfit.Mesh;
                look = new Vector4(outfit.Skin[style % 4], style % 3, style == 2 || style == 4 ? outfit.Alternate : outfit.Primary, accessories);
            }

            private Mesh ReadMesh(BinaryReader data, int vertices, int indices, Vector3 lower, Vector3 upper, string name,
                byte[] limbPigments = null, bool mounted = false, int appearance = 0, HairMesh hair = null, bool infantry = false,
                bool tailored = false)
            {
                using var timing=fitMesh.Auto();
                int bodyCount = limbPigments == null ? 0 : sharedBody.Length;
                int bodyIndices = limbPigments == null ? 0 : sharedFaces.Length;
                int hairStart = vertices + bodyCount;
                vertices = hairStart + (hair?.Points.Length ?? 0);
                int total=vertices+(tailored?TrimPoints:0);
                var points = new Vector3[total];
                var normals = new Vector3[total];
                var parts = new List<Vector4>(total);
                var garment = new List<Vector4>(total);
                for (int i = 0; i < vertices; i++)
                {
                    Vertex v = i < bodyCount ? sharedBody[i] : i < hairStart ? DecodeVertex(data,i-bodyCount,hairStart-bodyCount) : hair.Points[i-hairStart];
                    if (i < bodyCount && v.Part.x < limbPigments.Length)
                        v.Part.y = v.Part.z = limbPigments[(int)v.Part.x];
                    if (mounted && i < bodyCount)
                        v.Part.x = v.Part.x < 35 ? 245 + v.Part.x : 280 + v.Part.x - 242;
                    if (mounted && i >= hairStart) v.Part.x = 280;
                    // Unfitted hair height remains available for close cuts,
                    // independent of which of the six body curves is used.
                    if(tailored && v.Part.w==0 && (v.Part.x==242 || v.Part.x==35))
                        v.Garment.w=v.Position.y;
                    if (appearance != 0 && v.Part.x < 283) ShapeVertex(ref v, appearance);
                    // Hands and the equipment they hold share bind-space handles in
                    // older kits. Duplicate only the two prop channels, after fitting
                    // their shapes, so climbing hands can leave the equipment slung.
                    if (infantry && i >= bodyCount && i < hairStart)
                    {
                        if (v.Part.x == 27) v.Part.x = CivilianHandles + extraGuardHandles;
                        else if (v.Part.x == 32) v.Part.x = CivilianHandles + extraGuardHandles + 1;
                    }
                    points[i] = v.Position;
                    normals[i] = v.Normal;
                    parts.Add(v.Part);
                    garment.Add(v.Garment);
                }
                int hairFaces = bodyIndices + indices;
                int originalIndices=hairFaces+(hair?.Faces.Length??0);
                var faces = new int[originalIndices+(tailored?TrimIndices:0)];
                if (bodyIndices != 0) sharedFaces.CopyTo(faces, 0);
                DecodeFaces(data,faces,bodyIndices,hairFaces);
                for (int i = hairFaces; i < originalIndices; i++) faces[i] = hairStart + hair.Faces[i-hairFaces];
                if(tailored)
                {
                    AddTailoring(appearance,points,normals,parts,garment,faces,originalIndices);
                    for(int i=vertices;i<total;i++)
                    {
                        lower=Vector3.Min(lower,points[i]);
                        upper=Vector3.Max(upper,points[i]);
                    }
                }
                using var submit=submitMesh.Auto();
                var mesh = new Mesh { name = name, vertices = points, normals = normals };
                mesh.SetUVs(0, parts);
                mesh.SetUVs(1, garment);
                mesh.SetTriangles(faces, 0, false);
                mesh.bounds = new Bounds((lower + upper) * .5f, upper - lower + Vector3.one * .04f);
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
