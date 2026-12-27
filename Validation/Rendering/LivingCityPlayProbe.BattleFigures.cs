// Render the actual pose texture, shared uniform mesh and portrait shader
// from the standalone player. No photography assets enter the runtime build.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckMilitaryDress()
        {
            var classes=new System.Collections.Generic.List<EeUnitSpec>();
            foreach(EeUnitId id in Enum.GetValues(typeof(EeUnitId)))
            {
                var spec=EeUnitCatalog.Get(id);
                if(spec!=null&&!EeBattlefieldModels.UsesVehicleOrShipMesh(spec))classes.Add(spec);
            }
            Check(classes.Count==21,"Review every new wearable line in the catalog");
            int uniforms=0,maxFoot=0,maxHorse=0,loadouts=0;
            int submitted=0;
            var rig=new GameObject("Dress validation");
            try
            {
                foreach(TownArchitecture.CultureStyle family in Enum.GetValues(typeof(TownArchitecture.CultureStyle)))
                {
                    string key=family.ToString();
                    foreach(var unit in classes)
                    {
                        bool mounted=unit.Line==EeUnitLine.CavalryArmor;
                        for(int look=0;look<6;look++)
                        {
                            var kit=new ResidentPattern(key,look,true,true,mounted,unit.Id);
                            if(mounted)maxHorse=Math.Max(maxHorse,kit.Points.Length);
                            else maxFoot=Math.Max(maxFoot,kit.Points.Length);
                            var used=new bool[kit.Points.Length];
                            int slivers=0;
                            bool prop=false;
                            for(int t=0;t<kit.Faces.Length;t+=3)
                            {
                                int a=kit.Faces[t],b=kit.Faces[t+1],c=kit.Faces[t+2];
                                used[a]=used[b]=used[c]=true;
                                var normal=Vector3.Cross(kit.Points[b]-kit.Points[a],kit.Points[c]-kit.Points[a]);
                                if(!(normal.sqrMagnitude>1e-19f))slivers++;
                            }
                            if(slivers>0)throw new InvalidOperationException($"degenerate faces {key} {unit.Id} {look} count={slivers}");
                            for(int i=0;i<kit.Points.Length;i++)
                            {
                                int socket=(int)kit.Parts[i].x;
                                if(!used[i] || !(kit.Points[i].sqrMagnitude<20) ||
                                    !(Mathf.Abs(kit.Normals[i].sqrMagnitude-1)<.002f) || socket<0 || socket>302 ||
                                    (int)kit.Fabrics[i].w>>8>302 || kit.Parts[i].z>16777215)
                                    throw new InvalidOperationException($"invalid socket, orphan or nonfinite vertex {key} {unit.Id} {look} {i}");
                                prop|=socket==302 || mounted && socket==277 && kit.Parts[i].w>=40;
                            }
                            if(!prop)throw new InvalidOperationException("missing weapon "+key+" "+unit.Id);
                            uniforms++;
                        }
                    }
                    var one=HanTownVillager.Create(rig.transform,203,key,73);
                    var two=HanTownVillager.Create(rig.transform,203,key,73);
                    foreach(var spec in classes)
                    {
                        one.SetEpochUniform(spec);two.SetEpochUniform(spec);
                        Check(one.PoseMesh==two.PoseMesh && one.PoseMesh.subMeshCount==1,"uncached military kit "+key+" "+spec.Id);
                        if(ResidentPattern.UsesTwoHands(spec.Id))
                        {
                            one.ReadyPose(1,.5f);
                            one.SetEpochUniform(spec,true);
                            Check(one.PoseMesh!=two.PoseMesh && one.PoseMesh.vertexCount<two.PoseMesh.vertexCount,"double armed "+key+" "+spec.Id);
                            loadouts++;
                        }
                        submitted++;
                    }
                    one.SetGuardRole(TownGuardRole.Infantry);
                    one.SetWallPose(true,.625f);
                    one.SetHanCombatPose("guard",.15f);
                    one.SetGuardRole(TownGuardRole.Civilian);
                    Check(!one.HasWallPose && one.PoseProperties.GetVector("_HanGunGrip").x==0,"duty grip survived demobilisation");
                    UnityEngine.Object.Destroy(one.gameObject);
                    UnityEngine.Object.Destroy(two.gameObject);
                    await Frames(2);
                }
            }
            finally { UnityEngine.Object.Destroy(rig); }
            Report($"DRESS patterns={uniforms} cachePairs={submitted} unarmed={loadouts} maxFoot={maxFoot} maxHorse={maxHorse}");
            Check(maxFoot<=8200 && maxHorse<=11600,"field dress vertex budget");
        }

        static async Task ReviewMilitaryDress()
        {
            var stage=new GameObject("Military dress inspection");
            stage.transform.position=new Vector3(1320,723,-140);
            var lens=stage.AddComponent<Camera>();
            lens.enabled=false;
            lens.orthographic=true;
            lens.cullingMask=1<<29;
            lens.backgroundColor=new Color(.155f,.182f,.202f);
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.nearClipPlane=.1f;
            lens.farClipPlane=24f;
            var active=RenderTexture.active;
            var target=new RenderTexture(1920,900,24,RenderTextureFormat.ARGB32){antiAliasing=4};
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            lens.targetTexture=target;
            var troop=new GameObject("Formation");
            troop.transform.position=stage.transform.position+Vector3.forward*9;
            try
            {
                async Task Group(string name,string[] peoples,int[] kinds,float width,float height,float yaw=155,float pace=0)
                {
                    var soldiers=new HanTownVillager[kinds.Length];
                    int vertices=0;
                    for(int i=0;i<kinds.Length;i++)
                    {
                        var actor=soldiers[i]=HanTownVillager.Create(troop.transform,64+2*i,peoples[i%peoples.Length],271);
                        actor.transform.localPosition=new Vector3((i-(kinds.Length-1)*.5f)*width,0,0);
                        actor.transform.localRotation=Quaternion.Euler(0,yaw,0);
                        if(kinds[i]<0)actor.SetGuardRole((TownGuardRole)(-kinds[i]));
                        else actor.SetEpochUniform(EeUnitCatalog.Get((EeUnitId)kinds[i]));
                        actor.ConfigureForStudio(29,0,0,true);
                        actor.SetMotion(pace,false);
                        if(pace>0)
                        {
                            // Freeze three instants of the actual gait on the pose atlas.
                            var data=actor.PoseProperties;
                            Vector4 clip=data.GetVector("_HanClip");
                            Check(clip.x==(pace>1.05f?68:48),"wrong mounted clip "+clip);
                            float key=clip.x+Mathf.Floor((i+.3f)*clip.y/kinds.Length);
                            data.SetVector("_HanPose",new Vector4(key,key,1,0));
                            actor.GetComponentInChildren<MeshRenderer>(true).SetPropertyBlock(data);
                        }
                        if(name=="aim")actor.ReadyPose(1,0);
                        if(name=="fall")actor.Fall(.38f+.22f*i);
                        if(name=="guard")actor.SetHanCombatPose("guard",.2f);
                        if(name=="block")actor.SetHanCombatPose("block",.16f);
                        if(name=="hit")actor.SetHanCombatPose("hurt",.21f,.42f,1,new Vector2(.01f,-.02f));
                        if(name=="slash")actor.SetHanCombatPose("atk1",.272f);
                        var mesh=actor.PoseMesh;
                        Check(mesh && mesh.vertexCount>0 && mesh.bounds.size.y>1 && mesh.vertexCount<65535,"bad uniform "+kinds[i]);
                        vertices+=mesh.vertexCount;
                    }
                    lens.orthographicSize=height*.5f;
                    var center=troop.transform.position+Vector3.up*(height*.416f);
                    lens.transform.position=center+new Vector3(0,1.25f,-9);
                    lens.transform.LookAt(center);
                    await Frames(5);
                    HanTownVillager.SyncStudioTextures();
                    lens.Render();
                    RenderTexture.active=target;
                    frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    frame.Apply(false,false);
                    File.WriteAllBytes(Path.Combine(Folder,name+".png"),frame.EncodeToPNG());
                    RenderTexture.active=active;
                    Report($"FIGURES {name} count={soldiers.Length} vertices={vertices}");
                    foreach(var actor in soldiers)UnityEngine.Object.Destroy(actor.gameObject);
                    await Frames(2);
                }
                string[] classic={"Huaxia","Roma","Viking","Japan","Frankish"};
                string[] mixed={"Egypt","India","Aztec","Manzhou","Youmu"};
                await Group("levies",mixed,new[]{0,1,10,2,3},1.05f,2.56f);
                await Group("shields",classic,new[]{3,3,3,3,3},1.08f,2.58f);
                await Group("ranges",classic,new[]{11,12,13,14,4},1.42f,3.31f);
                await Group("powder",new[]{"China","Western","Arab","Corporate","Aosong"},new[]{5,6,7,8,15},1.06f,2.62f);
                await Group("support",new[]{"Neutral","Western","Huaxia","China"},new[]{8,15,16,17},1.22f,2.49f);
                await Group("mounted",new[]{"Youmu","Japan","Frankish"},new[]{19,20,21},2.21f,3.64f,127f);
                await Group("trot",new[]{"Japan"},new[]{20,20,20},3.14f,4.65f,96,.95f);
                await Group("gallop",new[]{"Japan"},new[]{20,20,20},3.14f,4.65f,96,1.48f);
                await Group("watch",new[]{"Huaxia","Western","India","Aztec"},new[]{-1,-1,-2,-2},1.29f,2.67f);
                await Group("block",classic,new[]{3,3,3,3,3},1.18f,2.91f,172);
                await Group("hit",classic,new[]{3,3,3,3,3},1.28f,3.18f,132);
                await Group("fall",classic,new[]{3,3,3,3,3},1.38f,3.38f,118);
                await Group("guard",classic,new[]{3,3,3,3,3},1.2f,2.94f,129);
                await Group("slash",classic,new[]{0,1,2,3,4},1.51f,3.64f,112);
                await Group("aim",mixed,new[]{11,12,13,15,8},1.63f,3.96f,120);
                await Group("line",new[]{"Huaxia"},new[]{3,3,3,3,3},1.05f,2.56f);
                await Group("bows",mixed,new[]{11,12,13,4,53},1.44f,3.57f,110f);
                await Group("backs",classic,new[]{3,12,15,8,4},1.30f,3.28f,18f);
            }
            finally
            {
                lens.targetTexture=null;
                RenderTexture.active=active;
                target.Release();
                foreach(var obj in new UnityEngine.Object[]{stage,troop,frame,target})UnityEngine.Object.Destroy(obj);
            }
        }
    }
}
#endif
