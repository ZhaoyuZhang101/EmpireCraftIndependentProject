// -cityMode ResidentVariants -fittings 1. Exercise real guard archives and
// make sure a citizen returning from duty recovers the original appearance.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckResidentFittings()
        {
            var holder=new GameObject("Uniform fitting");
            var block=new MaterialPropertyBlock();
            int guards=0,epochs=0,leaks=0,restored=0;
            Vector4 Look(HanTownVillager actor)
            {
                actor.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                return block.GetVector("_HanLook");
            }
            void Inspect(HanTownVillager actor,Mesh original)
            {
                var mesh=actor.PoseMesh;
                Check(mesh && mesh!=original && mesh.vertexCount>1200 && actor.LocalModelBounds.size.y>1.15f,
                    "invalid kit "+actor.name);
                var look=Look(actor);
                if(look.y>=10 || look.z>=256 || Mathf.Repeat(look.w,10)>.01f)leaks++;
            }
            try
            {
                foreach(string family in TownArchitecture.SectionFamilies())
                {
                    for(int i=0;i<2;i++)
                    {
                        var actor=HanTownVillager.Create(holder.transform,i+4,family,37);
                        actor.SetLife(TownProfession.Carpenter,0,5);
                        actor.SetModernOutfit(2+i);
                        var civilian=actor.PoseMesh;
                        var original=Look(actor);
                        Check(original.y>=10 && original.z>=256,"civilian not fitted");
                        for(int j=1;j<=4;j++)
                        {
                            actor.SetGuardRole((TownGuardRole)j);
                            Inspect(actor,civilian);
                            guards++;
                        }
                        actor.SetGuardRole(TownGuardRole.Civilian);
                        Check(actor.PoseMesh==civilian && original==Look(actor),"guard discharge "+family);
                        restored++;
                        if(family is "Huaxia" or "Arab" or "Viking" or "Roma" or "Bantu" or "Neutral")
                        {
                            foreach(var spec in EeUnitCatalog.All)
                            {
                                if(EeBattlefieldModels.UsesVehicleOrShipMesh(spec))continue;
                                actor.SetEpochUniform(spec);
                                Inspect(actor,civilian);
                                Check(actor.PoseMesh.name.Contains(spec.Id.ToString()),"missing uniform "+spec.Id);
                                epochs++;
                            }
                            actor.SetGuardRole(TownGuardRole.Civilian);
                            Check(actor.PoseMesh==civilian && original==Look(actor),"epoch discharge "+family);
                            restored++;
                        }
                        Object.Destroy(actor.gameObject);
                    }
                    await Frames(1);
                }
            }
            finally {Object.Destroy(holder);}
            Report($"FITTINGS guards={guards} epoch={epochs} restored={restored} civilian leaks={leaks}");
            const int size=254,cols=7,rows=3;
            using var stage=new RtsUnitPortraitStage(size);
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32);
            var sheet=new Texture2D(size*cols,size*rows,TextureFormat.RGB24,false);
            var bare=new Texture2D(size*cols,size*rows,TextureFormat.RGB24,false);
            var decor=new Texture2D(size,size,TextureFormat.RGB24,false);
            int conflicts=0,worst=0;
            try
            {
                int i=0;
                foreach(var spec in EeUnitCatalog.All)
                {
                    if(EeBattlefieldModels.UsesVehicleOrShipMesh(spec))continue;
                    stage.SyncAndRender(EeBattlefieldModels.ArmFor(spec),0x953f35,false,.015f,"Huaxia",spec);
                    Graphics.Blit(stage.Texture,rt);
                    RenderTexture.active=rt;
                    sheet.ReadPixels(new Rect(0,0,size,size),(i%cols)*size,(rows-1-i/cols)*size,false);
                    // Render the stage with and without its subject. Gold
                    // just behind a helmet reads like detached equipment.
                    var backdrop=GameObject.Find("RTS_UnitPortraitStage/PortraitBackdrop");
                    var rig=backdrop.transform.parent;
                    var eye=rig.Find("PortraitCamera").GetComponent<Camera>();
                    var person=rig.GetComponentInChildren<HanTownVillager>();
                    Check(person && eye && eye.targetTexture==stage.Texture,"missing portrait rig");
                    RenderTexture.active=previous;
                    backdrop.SetActive(false);
                    eye.Render();
                    Graphics.Blit(stage.Texture,rt);
                    RenderTexture.active=rt;
                    bare.ReadPixels(new Rect(0,0,size,size),(i%cols)*size,(rows-1-i/cols)*size,false);
                    RenderTexture.active=previous;
                    backdrop.SetActive(true);
                    person.gameObject.SetActive(false);
                    eye.Render();
                    Graphics.Blit(stage.Texture,rt);
                    RenderTexture.active=rt;
                    decor.ReadPixels(new Rect(0,0,size,size),0,0,false);
                    RenderTexture.active=previous;
                    person.gameObject.SetActive(true);
                    var pixels=decor.GetPixels32();
                    int bright=0;
                    for(int y=size*62/100;y<size;y++)
                    for(int x=size*39/100;x<=size*61/100;x++)
                    {
                        var p=pixels[y*size+x];
                        if(p.r>184 && p.g>118 && p.r>p.b*1.3f)bright++;
                    }
                    if(bright>8){conflicts++;Report($"CREST {spec.Id} bright={bright}");}
                    worst=Math.Max(worst,bright);
                    i++;
                }
                Check(i==rows*cols,"update uniform gallery dimensions");
                sheet.Apply(false);
                int pink=0;
                foreach(var p in sheet.GetPixels32())if(p.r>211 && p.b>211 && p.g<30)pink++;
                Check(pink<40,"missing uniform shader");
                File.WriteAllBytes(Path.Combine(Folder,"guard-catalog.png"),sheet.EncodeToPNG());
                bare.Apply(false);
                File.WriteAllBytes(Path.Combine(Folder,"unlit-stage.png"),bare.EncodeToPNG());
                Report($"PORTRAITS count={i} backdrop conflicts={conflicts} brightest area={worst}");
                Check(conflicts==0,"portrait backdrop overlaps helmet area");
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(sheet);
                Object.Destroy(bare);
                Object.Destroy(decor);
            }
            Check(guards>0 && epochs>0 && leaks==0,"civilian appearance leaked into guard kit");
        }
    }
}
#endif
