// -cityMode ResidentVariants -fittings 1. Exercise real guard archives and
// make sure a citizen returning from duty recovers the original appearance.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Compare mesh positions, including the rear and side trim. A new
        // pigment alone must not make a duplicate profile pass this check.
        static void CheckCourtRegalia()
        {
            var pieces = new[] { StreetGear.Diadem, StreetGear.Tiara, StreetGear.Cap,
                StreetGear.Collar, StreetGear.Sash, StreetGear.Pendant };
            var profiles = new List<(string name, Vector3[] points)>();
            int largest = 0, dressPieces = 0;
            foreach (string family in TownArchitecture.SectionFamilies())
            foreach (var piece in pieces)
            {
                bool hat = piece is StreetGear.Diadem or StreetGear.Tiara or StreetGear.Cap;
                var mesh = TownArchitecture.Wearable(piece, family, piece==StreetGear.Sash);
                string name = family + " " + piece;
                try
                {
                    var vertices = mesh.vertices;
                    var normals = mesh.normals;
                    var faces = mesh.triangles;
                    var bounds = mesh.bounds;
                    Check(vertices.Length == normals.Length && mesh.colors32.Length == vertices.Length &&
                        faces.Length > 0 && faces.Length <= 1600 * 3, "invalid ceremonial mesh " + name);
                    bool fits = piece switch
                    {
                        StreetGear.Collar => bounds.min.y < -.36f && bounds.min.y > -.60f &&
                            bounds.max.y > .09f && bounds.size.x > .41f && bounds.size.x < .55f &&
                            bounds.min.z < -.19f && bounds.max.z < .18f,
                        StreetGear.Sash => bounds.min.x < -.14f && bounds.max.x > .12f &&
                            bounds.min.y < -.33f && bounds.max.y > .07f && bounds.min.z < -.10f &&
                            bounds.max.z > .10f && bounds.size.z < .35f,
                        StreetGear.Pendant => bounds.min.x > .03f && bounds.max.x < .15f &&
                            bounds.min.y > -.20f && bounds.max.y < -.06f &&
                            bounds.min.z > .04f && bounds.max.z < .15f,
                        _ => bounds.max.y > .08f && bounds.max.y < .225f && bounds.min.y > -.22f &&
                            bounds.min.y < 0 && bounds.size.x > .20f && bounds.size.x <= .48f &&
                            bounds.size.z > .23f && bounds.size.z < .38f
                    };
                    Check(fits, "unfitted ceremonial mesh " + name);
                    bool solid = true;
                    for (int i = 0; i < faces.Length; i += 3)
                    {
                        var a = vertices[faces[i]];
                        solid &= Vector3.Cross(vertices[faces[i+1]] - a, vertices[faces[i+2]] - a).sqrMagnitude > 1e-21f;
                    }
                    Check(solid && normals.All(n => Mathf.Abs(n.sqrMagnitude - 1f) < .02f),
                        "collapsed face or invalid normal " + name);
                    largest = Math.Max(largest, faces.Length / 3);
                    // Each crown must have its own silhouette. Orders and
                    // mantles deliberately share cuts between related styles.
                    if (!hat) { dressPieces++; continue; }
                    foreach (var other in profiles)
                        if (vertices.Length == other.points.Length && vertices.SequenceEqual(other.points))
                            Check(false, "same ceremonial mesh " + name + " and " + other.name);
                    profiles.Add((name, vertices));
                }
                finally { Object.Destroy(mesh); }
            }
            Report($"REGALIA crowns={profiles.Count} dress={dressPieces} largest={largest}");
        }

        static void CheckWorkAndRainGear()
        {
            // Indoor props may already have discarded their CPU arrays.
            // Both rendering paths retain bounds and index counts.
            foreach (var piece in new[] { CityInteriorPart.Chef, CityInteriorPart.ScrubCap, CityInteriorPart.Cap })
            {
                var mesh = CityInteriorArt.Prop(piece);
                try
                {
                    var size = mesh.bounds.size;
                    Check(size.x > .20f && size.z > .22f && mesh.bounds.min.y < 0 &&
                        mesh.bounds.max.y > .085f && mesh.bounds.max.y < .19f &&
                        mesh.GetIndexCount(0) > 0 && mesh.GetIndexCount(0) <= 1200 * 3,
                        "invalid work hat " + piece);
                }
                finally { Object.Destroy(mesh); }
            }
            int count = 0;
            foreach (RainCloth cloth in Enum.GetValues(typeof(RainCloth)))
            foreach (var part in new[] { RainPiece.Hat, RainPiece.Mantle })
            for (int tone = 0; tone < (cloth == RainCloth.Shell ? 8 : 4); tone++)
            {
                var street = TownArchitecture.RainGear(part, cloth, tone, false);
                var detail = TownArchitecture.RainGear(part, cloth, tone, true);
                try
                {
                    string key = cloth + " " + part + " " + tone;
                    var lo = street.GetIndexCount(0);
                    var hi = detail.GetIndexCount(0);
                    Check(lo > 0 && lo < hi && hi <= 1200 * 3, "rain gear detail " + key);
                    Check(detail.bounds.min.y < 0 && detail.bounds.max.y > .08f &&
                        detail.bounds.size.x > (part == RainPiece.Hat ? .2f : .45f),
                        "rain gear scale or socket " + key);
                    count += 2;
                }
                finally { Object.Destroy(street); Object.Destroy(detail); }
            }
            Report($"WORKWEAR hats=3 rain={count}");
        }

        static async Task CheckResidentFittings()
        {
            CheckCourtRegalia();
            CheckWorkAndRainGear();
            var holder=new GameObject("Uniform fitting");
            var block=new MaterialPropertyBlock();
            int guards=0,epochs=0,leaks=0,restored=0,builders=0;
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
            void CheckDoorway(int id,int age,int era)
            {
                const int key=37;
                const string family="Huaxia";
                bool street=id>=TownSettlement.MaxCrew;
                uint seed=TownCrowdResident.LocalAppearance(key,id);
                var occupant=new InteriorOccupant
                {
                    LocalResidentId=id, Age=age, Female=new TownResidentIdentity(key,id).Female,
                    RoleTitle="工匠"
                };
                var outside=street
                    ? HanTownVillager.CreateStreetResident(holder.transform,family,seed,occupant.Female,false)
                    : HanTownVillager.Create(holder.transform,id,family,key);
                var profession=HanTownVillager.ProfessionOf(occupant.RoleTitle,street?(int)(seed>>3):id);
                outside.SetLife(profession,HanTownVillager.AgeClassFor(age),era);
                int paletteSeed=street?(int)(seed%1000000)*31+TownCrowdResident.StyleFor(seed):id;
                int suit=HanTownVillager.ModernOutfitFor(outside.Profession,paletteSeed);
                outside.SetWardrobeEra(5,modernOverride:street?(int?)null:suit);
                Check(outside.ModernOutfit==suit,"everyday palette changed");
                outside.SetWardrobeEra(4);
                Check(outside.ModernOutfit==0 && Look(outside).y<10,"industrial worker retained modern clothes");
                outside.SetWardrobeEra(era,modernOverride:street?(int?)null:suit);
                var expected=Look(outside);
                if (street && occupant.IsChild)
                    Check(((int)expected.z & 255) == HanTownVillager.GarmentRow(
                        TownProfession.Child,TownCrowdResident.StyleFor(seed)), "child changed pigment row");
                // Remove only the outdoor headwear flag, leaving the exact cut and dye.
                expected.z=(int)expected.z & ~(8192<<8);
                expected.w-=Mathf.Repeat(expected.w,10);
                foreach(int seat in new[]{1,8})
                {
                    occupant.SlotIndex=seat;
                    var rig=TownArchitecture.CreateStudioCharacter(holder.transform,"Door",family,271+seat,
                        0xAA6633u,0xAA9933u,occupant.Female,occupant.IsChild,false,false,false,
                        TownGuardRole.Civilian,29,era:era,occupant:occupant,settlementKey:key);
                    Check(rig.Actor.AppearanceIndex==outside.AppearanceIndex &&
                        rig.Actor.Profession==outside.Profession && Look(rig.Actor).Equals(expected),
                        $"room changed resident {id}, age {age}, era {era}, seat {seat}");
                    Check(rig.Head.localPosition==LabourPose.FitAge(new Vector3(0,1.56f,0),outside.AgeClass),
                        "head pivot lost the age fit");
                    Object.Destroy(rig.Root.gameObject);
                }
                Object.Destroy(outside.gameObject);
            }
            try
            {
                CheckDoorway(3,32,3);
                CheckDoorway(6,20,5);
                CheckDoorway(TownSettlement.MaxCrew+1,13,4);
                CheckDoorway(TownSettlement.MaxCrew+2,25,5);
                CheckDoorway(TownSettlement.MaxCrew+5,8,5);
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
                        actor.SetConstructionEra(5);
                        var work=Look(actor);
                        int ticket=(int)work.z>>8;
                        Check(actor.Profession==TownProfession.Mason && actor.ModernOutfit==8 &&
                            (int)work.y/10==8 && ((ticket>>5)&7)==5 && ((ticket>>8)&15)==(int)TownProfession.Mason &&
                            (ticket&8192)!=0 && Mathf.Repeat(work.w,10)==1 && actor.PoseMesh==civilian,
                            "missing integrated hard hat "+family);
                        actor.SetMotion(1.25f,false);
                        Check(Look(actor).w==41,"hard hat lost during run "+family);
                        actor.SetConstructionEra(4);
                        var old=Look(actor);
                        Check(old.y<10 && (((int)old.z>>13)&7)==4 && old.w==41,
                            "industrial road crew retained modern outfit "+family);
                        actor.SetMotion(0,true);
                        actor.SetConstructionEra(5);
                        Check(Look(actor)==work,"construction crew refit "+family);
                        builders++;
                        Object.Destroy(actor.gameObject);
                    }
                    await Frames(1);
                }
            }
            finally {Object.Destroy(holder);}
            Report($"FITTINGS guards={guards} epoch={epochs} restored={restored} civilian leaks={leaks} builders={builders}");
            const int size=254,cols=7,rows=3;
            using var stage=new RtsUnitPortraitStage(size);
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32);
            var sheet=new Texture2D(size*cols,size*rows,TextureFormat.RGB24,false);
            var bare=new Texture2D(size*cols,size*rows,TextureFormat.RGB24,false);
            var helmets=new Texture2D(size*cols,size*rows,TextureFormat.RGB24,false);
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
                    int fullVertices=person.PoseMesh.vertexCount;
                    var scale=eye.orthographicSize;
                    var portraitTexture=stage.Texture;
                    var livery=new Color(.19f,.43f,.77f,.84f);
                    stage.Livery=livery;
                    stage.CloseUp=true;
                    stage.SyncAndRender(EeBattlefieldModels.ArmFor(spec),0x953f35,false,0f,"Huaxia",spec);
                    Check(stage.CanInspectUniform && person && eye && person.PoseMesh.vertexCount<fullVertices &&
                        stage.Texture==portraitTexture && eye.orthographicSize<scale,"helmet framing "+spec.Id);
                    Graphics.Blit(stage.Texture,rt);
                    RenderTexture.active=rt;
                    helmets.ReadPixels(new Rect(0,0,size,size),(i%cols)*size,(rows-1-i/cols)*size,false);
                    RenderTexture.active=previous;
                    person.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                    Check(block.GetVector("_HanLivery")==(Vector4)livery,"wrong uniform dye "+spec.Id);
                    stage.Livery=Color.clear;
                    stage.CloseUp=false;
                    stage.SyncAndRender(EeBattlefieldModels.ArmFor(spec),0x953f35,false,0f,"Huaxia",spec);
                    Check(person.PoseMesh.vertexCount==fullVertices && Mathf.Approximately(eye.orthographicSize,scale) &&
                        stage.Texture==portraitTexture,"full equipment did not return "+spec.Id);
                    person.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                    Check(block.GetVector("_HanLivery")==Vector4.zero,"previous dye leaked "+spec.Id);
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
                helmets.Apply(false);
                File.WriteAllBytes(Path.Combine(Folder,"guard-helmets.png"),helmets.EncodeToPNG());
                Report($"PORTRAITS count={i} backdrop conflicts={conflicts} brightest area={worst}");
                Check(conflicts==0,"portrait backdrop overlaps helmet area");
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(sheet);
                Object.Destroy(bare);
                Object.Destroy(helmets);
                Object.Destroy(decor);
            }
            Check(guards>0 && epochs>0 && leaks==0,"civilian appearance leaked into guard kit");
        }
    }
}
#endif
