using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // Reuse the two original street batches and Han RT wardrobe, including guard
        // and encounter animation atlases. No resident GameObjects are needed.
        internal sealed partial class StreetArt
        {
            string wardrobeFamily, foeFamily, crewFamily;
            readonly Batch[] near = new Batch[6];
            readonly IdentityLease[] clothing = new IdentityLease[6];
            readonly Batch[] soldiers = new Batch[5]; // guard, night shift, visitors, own/visiting gun crews
            bool wallPoses, detailed;
            Material street;
            Mesh torch, flame;
            int caster;
            internal bool FullSize => detailed;
            internal int SubmittedPeople { get; private set; }
            internal Material StreetMaterial => street;
            static readonly int EyeId=Shader.PropertyToID("_StreetEye"), PpmId=Shader.PropertyToID("_StreetPpm");
            static readonly int AtlasId=Shader.PropertyToID("_HanAtlas"), PaletteId=Shader.PropertyToID("_HanPalette");

            LivingCitySurface detailOwner;
            void RetireOutfit(Mesh mesh)
            {
                if(!mesh)return;
                if(detailOwner!=null)detailOwner.ReleaseModel(mesh);
                else UnityEngine.Object.Destroy(mesh);
            }

            internal void BeginStreets(float pixels, bool modern,LivingCitySurface owner=null)
            {
                if (!street)
                {
                    street = new Material(assets.Material) { name="Han RT · street depth", hideFlags=HideFlags.DontSave, enableInstancing=instanced };
                    street.EnableKeyword("HAN_STREET");
                    caster = street.FindPass("StreetCaster");
                }
                detailOwner=owner;
                detailed=pixels > (detailed ? 14 : 18);
                if(owner!=null && pixels>=11)
                {
                    for(int look=0;look<near.Length;look++)
                    {
                        if(near[look]!=null)continue;
                        if(owner.ClaimDetail())LoadLook(look);
                        break;
                    }
                }
                Modern=modern;
                Begin();
            }

            void BeginStreetPass()
            {
                LabourCount=0;
                foreach (var b in labour) if (b!=null)b.Count=0;
                ResetRainGear();
                GearPieces=0;
                CrownPosition=Vector3.zero;
                SubmittedPeople=0;
                foreach (var batch in near) if (batch!=null) batch.Count=0;
                foreach (var batch in soldiers) if (batch!=null) batch.Count=0;
            }

            Batch DetailBatch(int sex,TownCrowdResident resident)
            {
                if (!detailed) return null; // Both LODs carry their basket on the hand rig.
                int look=sex+2*(resident.Style%3);
                if (near[look]!=null) return near[look];
                // A direct jump into a dense crowd keeps the two distant
                // rigged outfits until each detailed look has its own frame.
                if(detailOwner!=null && !detailOwner.ClaimDetail())return null;
                return LoadLook(look);
            }

            Batch LoadLook(int look)
            {
                Mesh mesh;
                if (look==0) assets.Model(wardrobeFamily,0,true,out mesh,out _,out _);
                else
                {
                    clothing[look]=assets.AcquireIdentity(wardrobeFamily,look,TownGuardRole.Civilian);
                    mesh=clothing[look].Mesh;
                }
                return near[look]=new Batch{ Mesh=mesh, Shape=look, Triangles=(int)mesh.GetIndexCount(0)/3 };
            }

            internal void Soldier(Matrix4x4 model, string enemy, bool lit, string action, float phase, int variant, bool gunner=false)
            {
                int k=gunner ? (enemy==null?3:4) : enemy!=null ? 2 : lit ? 1 : 0;
                var batch=soldiers[k];
                if (batch==null || (k==2 && enemy!=foeFamily) || (k==4 && enemy!=crewFamily))
                {
                    if (k==2) foeFamily=enemy;
                    if (k==4) crewFamily=enemy;
                    var mesh=assets.GuardModel(enemy??wardrobeFamily,gunner?TownGuardRole.Artillery:TownGuardRole.Infantry);
                    batch=soldiers[k]=new Batch{ Mesh=mesh, Triangles=(int)mesh.GetIndexCount(0)/3 };
                    if (lit)
                    {
                        var watch = new float[TownCrowdPopulation.Capacity];
                        Array.Fill(watch,1f);
                        batch.Properties.SetFloatArray(nightWatchId,watch);
                    }
                }
                if (batch.Count>=batch.Matrices.Length) return;
                Vector4 pose;
                if (action=="walk" || action==null)
                {
                    var clip=assets.Clips[(int)(action=="walk"?Motion.Walk:Motion.Idle)].Playback(1,phase);
                    pose=TownCrowdResident.SampleClip(clip,detailed && !lit);
                }
                else
                {
                    if (!wallPoses) { assets.AcquireWallPoses(wardrobeFamily,0); wallPoses=true; }
                    var clip=assets.EncounterClip(action);
                    float t=Mathf.Clamp01(phase)*(clip.Count-1);
                    int i=(int)t;
                    int f=assets.FirstWallFrame+clip.First;
                    pose=new Vector4(f+i,f+Mathf.Min(i+1,clip.Count-1),t-i,0);
                }
                int index=batch.Count++;
                var look=looks[0,variant%6];
                look.w=0;
                if (k==2 || k==4) look.z=8;
                batch.Poses[index]=pose;
                batch.Looks[index]=look;
                batch.Matrices[index]=model;
            }

            internal Vector3 HoldTorch(Matrix4x4 person,Action<Mesh,Matrix4x4> enqueue)
            {
                if (!torch)
                {
                    street.SetMatrix(watchUpperId,WatchArm(WatchShoulder,WatchElbow,WatchShoulder,RaisedElbow));
                    street.SetMatrix(watchForeId,WatchArm(WatchElbow,WatchPalm,RaisedElbow,RaisedPalm));
                    street.SetMatrix(watchHandId,WatchHand);
                    torch=TownArchitecture.WatchTorchMesh(false);
                    flame=TownArchitecture.WatchTorchMesh(true);
                    var col=flame.colors32;
                    for(int i=0;i<col.Length;i++) col[i].a=160;
                    flame.colors32=col;
                    torch.UploadMeshData(true);
                    flame.UploadMeshData(true);
                }
                var shaft=person*Matrix4x4.TRS(WatchHand.MultiplyPoint3x4(WatchGrip),HeldTorchRotation,Vector3.one);
                enqueue(torch,shaft);
                Vector3 at=shaft.MultiplyPoint3x4(Vector3.up*.38f);
                enqueue(flame,Matrix4x4.Translate(at));
                return at+Vector3.up*.07f;
            }

            internal void PrepareStreets(Material ground,CityStreetFrame frame)
            {
                // First use of a guard/encounter replaces the shared pose textures.
                street.SetTexture(AtlasId,assets.PoseAtlas);
                street.SetTexture(PaletteId,assets.Material.GetTexture(PaletteId));
                FlatSkyRenderer.CopySurfaceLighting(ground,street);
                street.SetMatrix("_CityClip",frame.Clip);
                street.SetVector("_CityRadial",frame.Radial);
                street.SetVector(EyeId,-frame.Forward);
                street.SetFloat(PpmId,frame.PixelsPerMetre);
            }

            internal int SubmitStreet(CommandBuffer cmd,bool shadows, bool ink)
            {
                int before=Submissions;
                if (!street || shadows && caster<0) return 0;
                foreach(var b in batches) Issue(b,false);
                foreach(var b in near) Issue(b,false);
                for (int k=0;k<soldiers.Length;k++) Issue(soldiers[k],k==1);
                foreach(var b in labour)Issue(b,false,true);
                return Submissions-before;

                void Issue(Batch b,bool lit,bool work=false)
                {
                    if (b==null || b.Count==0) return;
                    if (!shadows) SubmittedPeople+=b.Count;
                    if(RainUmbrellasDrawn!=0 && b.RainArm!=null)b.RainArm.Bind(instanced?b.Properties:single);
                    if (instanced)
                    {
                        var props=b.Properties;
                        props.SetVectorArray(PoseId,b.Poses);
                        props.SetVectorArray(LookId,b.Looks);
                        if (!shadows && ink) cmd.DrawMeshInstanced(b.Mesh,0,street,0,b.Matrices,b.Count,props);
                        cmd.DrawMeshInstanced(b.Mesh,0,street,shadows?caster:1,b.Matrices,b.Count,props);
                        Submissions+=!shadows && ink ? 2 : 1;
                    }
                    else for (int i=0;i<b.Count;i++)
                    {
                        BindPoseMap(single,work?assets.Labour:assets.PoseAtlas);
                        single.SetVector(PoseId,b.Poses[i]);
                        single.SetVector(LookId,b.Looks[i]);
                        single.SetFloat(nightWatchId,lit?1:0);
                        if (!shadows && ink) cmd.DrawMesh(b.Mesh,b.Matrices[i],street,0,0,single);
                        cmd.DrawMesh(b.Mesh,b.Matrices[i],street,0,shadows?caster:1,single);
                        Submissions+=!shadows && ink ? 2 : 1;
                    }
                }
            }
            void ReleaseStreetPass()
            {
                ReleaseRainGear();
                ReleaseGear();
                if (wallPoses) assets.ReleaseWallPoses();
                foreach(var lease in clothing) if (lease!=null) assets.ReturnIdentity(lease);
                RetireOutfit(torch);
                RetireOutfit(flame);
                if (street) UnityEngine.Object.Destroy(street);
            }
        }
    }
}
