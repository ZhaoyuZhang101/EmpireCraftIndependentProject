using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // A field assignment has one visual identity at both map scales. The
        // resident also owns the hands-free rain preference for the whole trip.
        internal static HanTownVillager CreateFieldMember(Transform parent,string family,TownCrowdResident worker)
        {
            assets??=new SharedAssets();
            int shape=worker.Style%3*2+(worker.Female?1:0);
            var actor=CreateResident(parent,family,worker.Appearance,worker.Style,shape,worker.Female);
            actor.SetLife(worker.Profession,0);
            return actor;
        }

        // A street employee and their studio counterpart have different
        // renderers. Both use the roster identity, including for an artisan
        // without an entry in EmpireWorld.People.
        static int EverydayOutfit(TownProfession job,int? id,uint appearance,int style) =>
            ModernOutfitFor(job,unchecked((id ?? (int)(appearance%1000000))*31+style));

        static int EverydayOutfit(TownCrowdResident worker) =>
            EverydayOutfit(worker.Profession,worker.Record?.Id,worker.Appearance,worker.Style);

        internal int RegisteredOutfit(int? personId) =>
            EverydayOutfit(Profession,personId,residentSeed,residentStyle);

        int fieldEra=-1;
        internal void SetFieldEra(TownCrowdResident worker,int era)
        {
            if(fieldEra==era)return;
            fieldEra=era;
            int outfit=era>=4 ? EverydayOutfit(worker) : 0;
            // A work pose has a temporary property block. Update the base
            // block as well so setting down the tool cannot restore old attire.
            EndLabour();
            if(outfit==ModernOutfit)ApplyLifeLook();
            else SetModernOutfit(outfit);
        }

#if UNITY_EDITOR
        internal Vector4 SubmittedFieldLook { get; private set; }
#endif

        // Just two rigged meshes are resident for a detailed street, with individual
        // clothing pigments, poses and phase offsets delivered in the instance block.
        internal sealed partial class StreetArt : IDisposable
        {
            sealed class Batch
            {
                internal Mesh Mesh;
                internal int Count, Triangles, Shape;
                internal UmbrellaArm RainArm;
                internal readonly Matrix4x4[] Matrices = new Matrix4x4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Poses = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Looks = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Ids = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
                internal readonly MaterialPropertyBlock Picking = new MaterialPropertyBlock();
            }

            readonly Batch[] batches = { new Batch(), new Batch() };
            readonly Vector4[,] looks = new Vector4[2, 6];
            readonly MaterialPropertyBlock single = new MaterialPropertyBlock();
            readonly CommandBuffer draws = new CommandBuffer { name = "Animated street residents" };
            Camera drawCamera;
            readonly Vector4[] radialValues = new Vector4[TownCrowdPopulation.Capacity], northValues = new Vector4[TownCrowdPopulation.Capacity];
            readonly bool instanced = SystemInfo.supportsInstancing;
            Vector3 lastRadial, lastNorth;
            internal int Submissions { get; private set; }
            internal int Triangles { get; private set; }
            internal int Limit => instanced ? TownCrowdPopulation.Capacity : 18;
#if UNITY_EDITOR
            Material pixelIds;
            internal Material PixelIds
            {
                get => pixelIds;
                set
                {
                    pixelIds = value;
                    foreach (var batch in batches) batch.Properties.Clear();
                    single.Clear(); lastNorth = new Vector3(float.PositiveInfinity, 0, 0);
                }
            }
#endif
            internal static readonly int IdColor = Shader.PropertyToID("_TownReadbackId");
            // 18 x 16 = 288 unique linear readback IDs (supports 240 street crowd + 12 work crew = 252)
            // with 14/15-step channel separation for clean silhouette picking without rounding collisions.
            internal const int ReadbackCols = 18;
            internal static Color32 ReadbackColor(int id) => new Color32(
                (byte)(8 + (id % ReadbackCols) * 14),
                (byte)(12 + (id / ReadbackCols) * 15), 253, 255);

            internal static bool TryDecodeReadbackId(Color32 c, int maxId, int tolerance, out int id)
            {
                id = -1;
                if (Math.Abs(c.b - 253) > tolerance) return false;
                int col = Mathf.RoundToInt((c.r - 8) / 14f);
                int row = Mathf.RoundToInt((c.g - 12) / 15f);
                int candidate = row * ReadbackCols + col;
                if ((uint)col >= ReadbackCols || row < 0 || (uint)candidate >= maxId) return false;
                Color32 expected = ReadbackColor(candidate);
                if (Math.Abs(c.r - expected.r) > tolerance || Math.Abs(c.g - expected.g) > tolerance) return false;
                id = candidate;
                return true;
            }

            readonly TownArchitecture.CultureStyle streetRegion;

            internal StreetArt(string family, Outfits pending=null)
            {
                assets ??= new SharedAssets();
                RetainCache();
                try
                {
                    assets.Model(family, 0, false, out _, out _, out string name);
                    string normalized = name == "Han RT" ? "Huaxia" : name;
                    wardrobeFamily=normalized;
                    streetRegion=TownArchitecture.StyleOf(normalized);
                    Load(normalized,pending);
                    for (int style = 0; style < 6; style++)
                    {
                        assets.Model(family, style, false, out _, out var look, out _);
                        looks[0, style] = look;
                        look.y = 0;
                        looks[1, style] = look;
                    }
                }
                catch { Dispose(); throw; }
            }

            // Only the final fit against the shared socket curves and the
            // GPU upload need to run on Unity's main thread.
            void Load(string family,Outfits pending)
            {
                var pair=pending!=null && pending.Family==family
                    ? pending.Result()
                    : new Outfits(family,false).Result();
                assets.PrepareShapes();
                for(int i=0;i<pair.Length;i++)
                {
                    var batch=batches[i];
                    batch.Shape=i;
                    batch.Mesh=assets.Sew(family,i,pair[i]);
                    batch.Triangles=pair[i].Faces.Length/3;
                }
            }

            internal void Begin()
            {
                BeginStreetPass();
                Submissions = Triangles = 0;
                foreach (var batch in batches) batch.Count = 0;
            }

            /// <summary>Modern metropolis: pedestrians wear contemporary clothing.</summary>
            internal bool Modern;

            internal void Add(TownCrowdResident person, int slot, Matrix4x4 matrix, float clock, LabourCycle job=LabourCycle.None,
                bool indoor=false,int uniform=0,HanTownVillager fieldMember=null,float furrowMetres=-1f,
                ResidentUniform uniformCut=default,bool cap=false)
            {
                int sex = person.Female ? 1 : 0;
                var batch = DetailBatch(sex,person) ?? batches[sex];
                int fit=batch.Shape;
                if (job!=LabourCycle.None)
                    batch=WorkBatch(batch,sex,person);
                if(batch.Count>=batch.Matrices.Length)return;
                int i = batch.Count++;
                if(job!=LabourCycle.None)
                {
                    PoseWork(person,matrix,job,clock);
                    if(furrowMetres>=0f)person.Pose.w=LabourPose.FurrowGait(furrowMetres);
                    batch.Poses[i]=person.Pose;
                    person.ResetAnimationBlend();
                }
                else
                {
                    float time=person.AnimationTime(clock,new Vector2(matrix.m03,matrix.m23),detailOwner!=null);
                    var clip = assets.Clips[(int)person.Motion].Playback(1,time);
                    var sample=TownCrowdResident.SampleClip(clip,detailed);
                    batch.Poses[i] = person.BlendPose(sample, clock);
                }
                var look = looks[sex, person.Style];
                // Occupation garment pigment & props, then pack life stage (child proportions) and running lean.
                int row = GarmentRow(person.Profession, person.Style);
                if (row >= 0) look.z = row;
                float hat = ProfessionHat(person.Profession, look.w);
                bool special=person.IsOfficial || person.IsRoyal || person.IsScholar || person.Roaming;
                if (person.Record!=null)
                {
                    // A person keeps skin and beard on migration. Their clothes
                    // follow local tailoring and, when appropriate, their office.
                    if (person.Skin>=0) look.x=person.Skin;
                }
                look.y=FacialHair(person.Appearance,person.Female,person.AgeClass);
                if (special && person.AgeClass==0)
                {
                    hat=0;
                    look.z=person.IsRoyal ? ((person.Roles&EmpireCraft.Core.LifeRole.Ruler)!=0 ? 17 : 14) :
                        person.IsOfficial ? 12 : person.IsScholar ? 16 : 13;
                }
                if (fieldMember is not null)
                {
                    // A boat or returning worker can cross a neighbour's street
                    // overlay. Keep the home culture's palette and period.
                    look=fieldMember.properties.GetVector(LookId);
                    hat=Mathf.Repeat(look.w,10f);
                }
                // Match the sash to a fitted jacket. Distant pedestrians keep
                // the same jacket when the separate street props fade out.
                else if(Modern && person.IsRoyal && person.AgeClass==0 &&
                    job is LabourCycle.None or LabourCycle.Converse)
                {
                    look.y=Mathf.Repeat(look.y,10f)+50f+100f*(int)ResidentUniform.Formal;
                    hat=0;
                }
                // A paved industrial street can already use modern transit
                // props. Keep period dyes on its residents outside a shift.
                else if (Modern && (RainEra != 4 || uniform != 0 || uniformCut != 0))
                {
                    // Contemporary street wardrobe; carried loads read as shopping bags.
                    // The shift uniform is a presentation role. Never replace
                    // the resident's profession, identity or rain preference.
                    int suit=uniform>0 && uniform<=ModernOutfitCount && !special && person.AgeClass==0 ?
                        uniform:EverydayOutfit(person);
                    look.y=Mathf.Repeat(look.y,10f)+suit*10f;
                    hat = 0f;
                }
                // Outdoor work, transit, walking and callers crossing a doorway
                // use the same latched city event and the same identity ticket.
                int era=fieldMember?.fieldEra ?? (Modern && RainEra<4 ? 5 : RainEra);
                if(person.AgeClass==0 && !special && fieldMember==null)
                {
                    hat=OutdoorHat(streetRegion,person.Profession,person.Appearance,era,hat);
                    look.y+=100*(int)uniformCut;
                    if(cap)hat=0;
                }
                bool rain=!indoor && RainActive && person.Outside01>0 && GearQueue!=null &&
                    Shelter(person,matrix,job,batch,i,fit,era);
                bool seated=LabourPose.Seated(job);
                bool mantle=rain && (era<2 || !person.RainGearPref.Umbrella);
                bool regalia=special && detailed && person.AgeClass==0 && GearQueue!=null &&
                    job is LabourCycle.None or LabourCycle.Converse;
                // A carrier's empty hand, a seated diner and a worker gripping
                // a tool must never inherit the previous delivery basket.
                if(indoor || rain || seated || job==LabourCycle.Rest || uniform!=0)hat=0;
                if(person.HasBasket && job==LabourCycle.None && !indoor && (!rain || mantle))hat+=2;
                bool headwear=(hat==1 || hat==3) ||
                    mantle || regalia && !Modern && (person.IsRoyal || person.IsOfficial)
                    || cap || job==LabourCycle.Rest;
                // Only a rain cape, pack or resting pose stows every dress
                // layer. The court mantle covers just the front and shoulders.
                bool royalDress=regalia && person.IsRoyal && !mantle;
                bool outer=mantle || regalia && !person.IsRoyal && !person.IsOfficial || job==LabourCycle.Rest;
                look.z=TailoringTicket(look.z,person,era,headwear,outer,seated);
                bool running=!indoor && person.Running;
                look.w=PackLookW(hat,person.AgeClass,running)+(royalDress ? CourtDressFlag : 0);
                batch.Looks[i] = look;
#if UNITY_EDITOR
                if(fieldMember is not null)fieldMember.SubmittedFieldLook=look;
#endif
                batch.Matrices[i] = matrix;
                batch.Ids[i] = (Color)ReadbackColor(slot);
                if(regalia && !mantle)Dress(person,running ? matrix*RainFit(person,false) : matrix,fit,job==LabourCycle.Converse,rain);
            }

            internal void Draw(Camera camera, int layer, Vector3 radial, Vector3 north)
            {
                Material material = assets.Material;
                if (drawCamera != camera)
                {
                    if (drawCamera) drawCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                    drawCamera = camera;
                    drawCamera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                }
                draws.Clear();
                if ((camera.cullingMask & (1 << layer)) == 0) return;
                if (instanced && (radial != lastRadial || north != lastNorth))
                {
                    Array.Fill(radialValues, (Vector4)radial); Array.Fill(northValues, (Vector4)north);
                    foreach (var batch in batches)
                    {
                        batch.Properties.SetVectorArray(footingId, radialValues);
                        batch.Properties.SetVectorArray(northId, northValues);
                    }
                    lastRadial = radial; lastNorth = north;
                }
#if UNITY_EDITOR
                if (PixelIds) material = PixelIds;
#endif
                foreach (var batch in batches)
                {
                    if (batch.Count == 0) continue;
                    Triangles += batch.Triangles * batch.Count;
                    if (instanced)
                    {
                        var block = batch.Properties;
                        block.SetVectorArray(PoseId, batch.Poses); block.SetVectorArray(LookId, batch.Looks);
#if UNITY_EDITOR
                        if (PixelIds) block.SetVectorArray(IdColor, batch.Ids);
#endif
                        // HanPixel: pass 0 is the ink shell, pass 1 the body drawn over it (a picking material has one pass).
                        if (material == assets.Material)
                            draws.DrawMeshInstanced(batch.Mesh, 0, material, 0, batch.Matrices, batch.Count, block);
                        draws.DrawMeshInstanced(batch.Mesh, 0, material, material == assets.Material ? 1 : 0, batch.Matrices, batch.Count, block);
                        Submissions += material == assets.Material ? 2 : 1;
                    }
                    else
                    {
                        single.SetVector(footingId, radial); single.SetVector(northId, north);
                        for (int i = 0; i < batch.Count; i++)
                        {
                            single.SetVector(PoseId, batch.Poses[i]); single.SetVector(LookId, batch.Looks[i]);
#if UNITY_EDITOR
                            if (PixelIds) single.SetVector(IdColor, batch.Ids[i]);
#endif
                            if (material == assets.Material) draws.DrawMesh(batch.Mesh, batch.Matrices[i], material, 0, 0, single);
                            draws.DrawMesh(batch.Mesh, batch.Matrices[i], material, 0, material == assets.Material ? 1 : 0, single);
                        }
                        Submissions += batch.Count * (material == assets.Material ? 2 : 1);
                    }
                }
            }

            internal void AppendPicking(CommandBuffer command, Material idMaterial)
            {
                foreach (var batch in batches)
                {
                    if (batch.Count == 0) continue;
                    var props = batch.Picking;
                    if (instanced)
                    {
                        props.SetVectorArray(PoseId, batch.Poses);
                        props.SetVectorArray(LookId, batch.Looks);
                        props.SetVectorArray(IdColor, batch.Ids);
                        command.DrawMeshInstanced(batch.Mesh, 0, idMaterial, 0, batch.Matrices, batch.Count, props);
                    }
                    else for (int i = 0; i < batch.Count; i++)
                    {
                        props.SetVector(PoseId, batch.Poses[i]); props.SetVector(LookId, batch.Looks[i]);
                        props.SetVector(IdColor, batch.Ids[i]);
                        command.DrawMesh(batch.Mesh, batch.Matrices[i], idMaterial, 0, 0, props);
                    }
                }
            }

            public void Dispose()
            {
                if (drawCamera) drawCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                draws.Release();
                ReleaseStreetPass();
                foreach (var batch in batches)
                    RetireOutfit(batch.Mesh);
                detailOwner=null;
                ReleaseCache();
            }
        }
    }
}
