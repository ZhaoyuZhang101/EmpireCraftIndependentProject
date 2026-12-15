using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            // Each clothing batch has one bind-space body shape. Align the
            // elbow and fist to that shape before applying the live chest pose
            // on both the GPU (arm) and CPU (shaft). Do not pin the legs.
            sealed class UmbrellaArm
            {
                static readonly int Upper=Shader.PropertyToID("_HanRainUpper");
                static readonly int Fore=Shader.PropertyToID("_HanRainFore");
                static readonly int Hand=Shader.PropertyToID("_HanRainHand");
                readonly Matrix4x4 upper,fore,hand;
                internal readonly Vector3 Grip;

                internal UmbrellaArm(int fit)
                {
                    var shoulder=assets.FitSocket(WatchShoulder,fit);
                    var elbow=assets.FitSocket(WatchElbow,fit);
                    var palm=assets.FitSocket(WatchPalm,fit);
                    var bend=shoulder+new Vector3(.088f,-.25f,.10f).normalized*(elbow-shoulder).magnitude;
                    Grip=bend+new Vector3(-.113f,.139f,.236f).normalized*(palm-elbow).magnitude;
                    upper=WatchArm(shoulder,elbow,shoulder,bend);
                    fore=WatchArm(elbow,palm,bend,Grip);
                    var wrist=Quaternion.FromToRotation(Vector3.up,TownArchitecture.UmbrellaTip);
                    hand=Matrix4x4.TRS(Grip,wrist,Vector3.one)*Matrix4x4.Translate(-palm);
                }

                internal void Bind(MaterialPropertyBlock props)
                {
                    props.SetMatrix(Upper,upper);
                    props.SetMatrix(Fore,fore);
                    props.SetMatrix(Hand,hand);
                }
            }

            // The weather pass has its own counts. A cloak and its hood are
            // two meshes on one resident, never two submitted people.
            internal int RainGearDrawn {get;private set;}
            internal int RainUmbrellasDrawn {get;private set;}
            internal int RainHatsDrawn {get;private set;}
            internal int RainCapesDrawn {get;private set;}
            internal int RainChildrenDrawn {get;private set;}
            internal int RainTravellersDrawn {get;private set;}
            internal string RainGearStyle {get;private set;}
            internal TownCrowdResident RainGearSubject {get;private set;}
            internal Vector3 RainGrip {get;private set;}
            internal Vector3 RainCanopy {get;private set;}

#if UNITY_EDITOR
            // Pick from actual submissions on demand, never reveal a hidden
            // actor or change a pose to stage the street inspection.
            internal readonly List<(TownCrowdResident person,Vector3 grip,Vector3 top)> RainSubjects=new();
#endif
            Dictionary<(RainPiece,RainCloth,int,bool),Mesh> rainKit;
            internal bool RainActive;
            internal int RainEra;
            internal System.Action<Mesh,Matrix4x4> CanopyQueue;
            static readonly Quaternion PoleAxis=Quaternion.FromToRotation(Vector3.up,TownArchitecture.UmbrellaTip);
            static readonly Quaternion UndoPole=Quaternion.Inverse(PoleAxis);

            void ResetRainGear()
            {
                RainGearDrawn=RainUmbrellasDrawn=RainHatsDrawn=RainCapesDrawn=0;
                RainChildrenDrawn=RainTravellersDrawn=0;
                RainGearStyle="";
                RainGearSubject=null;
                RainGrip=RainCanopy=default;
#if UNITY_EDITOR
                RainSubjects.Clear();
#endif
            }

            void ReleaseRainGear()
            {
                if(rainKit==null)return;
                foreach(var piece in rainKit.Values)if(piece)UnityEngine.Object.Destroy(piece);
                rainKit.Clear();
            }

            Mesh RainMesh(RainPiece part,RainCloth cloth,int variant)
            {
                rainKit??=new();
                var key=(part,cloth,variant,detailed);
                if(!rainKit.TryGetValue(key,out var piece))
                {
                    piece=TownArchitecture.RainGear(part,cloth,variant,detailed);
                    piece.UploadMeshData(true);
                    rainKit.Add(key,piece);
                }
                return piece;
            }

            // Mirror the neck pivot, child proportions and running shear in
            // HanTownPose. A small child gets a fitted hood, not an adult pole.
            static Matrix4x4 RainFit(TownCrowdResident p,bool head)
            {
                (float torso,float skull,float width)=p.AgeClass switch
                {
                    1=>(.64f,.82f,.70f), 2=>(.84f,.92f,.86f), 3=>(.52f,.76f,.62f),
                    _=>(1f,1f,1f)
                };
                var fit=Matrix4x4.Scale(head ? Vector3.one*skull : new Vector3(width,torso,width));
                if(head)fit.m13=1.42f*(torso-skull);
                if(p.Running)
                {
                    fit.m21=.20f*fit.m11;
                    fit.m23=.20f*fit.m13;
                    fit.m11*=.97f;
                    fit.m13*=.97f;
                }
                return fit;
            }

            void OpenUmbrella(TownCrowdResident p,Matrix4x4 model,Batch batch,int i,int fit,
                LabourCycle job,RainCloth cloth,int era)
            {
                batch.RainArm??=new UmbrellaArm(fit);
                ref readonly var pref=ref p.RainGearPref;
                // Never test neighbouring submissions to choose an outfit. A
                // slightly different pole length and tilt stagger nearby rims.
                var handle=model*assets.SocketPose(Socket.Chest,p.Pose,job!=LabourCycle.None)*
                    Matrix4x4.Translate(batch.RainArm.Grip);
                float extent=Mathf.SmoothStep(0,1,p.Outside01);
                float spread=Mathf.Lerp(.085f,1,extent);
                float angle=3f*(pref.Colour-1.5f);
                float length=.97f+.048f*pref.Colour;
                if(era==4)length+=.075f;
                handle*=Matrix4x4.Rotate(Quaternion.Euler(82f*(1-extent),0,angle)*PoleAxis)
                    *Matrix4x4.Scale(new Vector3(spread,length,spread))*Matrix4x4.Rotate(UndoPole);
                var top=handle.MultiplyPoint3x4(TownArchitecture.UmbrellaTip);
                if(RainUmbrellasDrawn==0)
                {
                    RainGearSubject=p;
                    RainGrip=handle.GetColumn(3);
                    RainCanopy=top;
                }
#if UNITY_EDITOR
                RainSubjects.Add((p,handle.GetColumn(3),top));
#endif
                RainUmbrellasDrawn++;
                batch.Poses[i].w=-1;
                int pattern=era==4 ? 0 : era<4 ? pref.Colour : pref.Pattern;
                GearQueue(RainMesh(RainPiece.Umbrella,cloth,pattern),handle);
                if(era>=5 && pattern==5)
                    CanopyQueue?.Invoke(RainMesh(RainPiece.ClearCanopy,cloth,pattern),handle);
            }

            bool Shelter(TownCrowdResident p,Matrix4x4 model,LabourCycle job,Batch batch,int i,int fit,int era)
            {
                if(p.AtCourt)return false;
                if(RainGearDrawn==0)
                {
                    assets.PrepareShapes();
                    RainGearSubject=p;
                }
                RainGearDrawn++;
                if(p.AgeClass!=0)RainChildrenDrawn++;
                if(p.Record!=null && p.Route==null)RainTravellersDrawn++;
                var cloth=TownArchitecture.RainFabric(wardrobeFamily,era);
                RainGearStyle=cloth switch
                {
                    RainCloth.Reed=>era>=2 ? "油纸伞、斗笠与蓑衣" : "斗笠与蓑衣",
                    RainCloth.Flax=>"布伞、亚麻头巾与披巾",
                    RainCloth.Wool=>"布伞与羊毛斗篷", RainCloth.Waxed=>"长柄黑伞与油布风衣",
                    _=>"折叠伞、透明伞与连帽雨衣"
                };
                if(era>=2 && p.RainGearPref.Umbrella)
                {
                    OpenUmbrella(p,model,batch,i,fit,job,cloth,era);
                    return true;
                }
                int tone=era<=1 ? 0 : p.RainGearPref.Colour;
                if(era>=5 && p.RainGearPref.HandsFree && p.AgeClass==0)tone=6+tone%2;
                var head=assets.FitSocket(new Vector3(.027f,1.600f,.005f),fit);
                var headPose=assets.SocketPose(Socket.Head,p.Pose,job!=LabourCycle.None);
                GearQueue(RainMesh(RainPiece.Hat,cloth,tone),model*RainFit(p,true)*headPose*Matrix4x4.Translate(head));
                RainHatsDrawn++;
                var neck=assets.FitSocket(new Vector3(.026f,1.307f,-.014f),fit);
                var pose=assets.SocketPose(Socket.Chest,p.Pose,job!=LabourCycle.None);
                GearQueue(RainMesh(RainPiece.Mantle,cloth,tone),model*RainFit(p,false)*pose*Matrix4x4.Translate(neck));
                RainCapesDrawn++;
#if UNITY_EDITOR
                RainSubjects.Add((p,default,default));
#endif
                return true;
            }
        }
    }
}
