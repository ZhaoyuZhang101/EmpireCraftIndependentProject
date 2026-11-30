#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    public static partial class TownScalePlayValidation
    {
        const string PalaceKey = "Orbis.ValidatePalace";
        static PanelSettings capturePanel;
        static RenderTexture palaceUi, previousUi;
        static bool previousClear;
        static Color previousColor;
        static TownCivilizationDemo captureTown;

        public static void RunPalace()
        {
            SessionState.SetBool(PalaceKey, true);
            Run();
        }

        static IEnumerator InspectPalace()
        {
            Stage("load Earth and found a second seat using the world simulation");
            TownCivilizationDemo layer;
            do { yield return null; layer = Object.FindFirstObjectByType<TownCivilizationDemo>(); } while (!layer || layer.DemonstrationSite == null);
            captureTown = layer;
            var app = Object.FindFirstObjectByType<FlatWorldApp>();
            var core = layer.Empire;
            var site = layer.DemonstrationSite;
            var realm = site.City.Realm;
            var ruler = realm.Ruler;
            Require(ruler != null && ruler.Alive, "The scene needs a live ruler");
            app.SetFieldSaveTestPause(true);
            WorldOps.MoveCapital(core, realm, site.City);
            int tile = Enumerable.Range(0,core.Map.Count).Where(i => core.TileCity[i] < 0 && core.Settleable(i))
                .OrderBy(i => core.Distance(site.Tile,i)).First(i => SettlementGround.TryFooting(core.Map,i,false,out _));
            var second = WorldOps.FoundCity(core,tile,realm,"新京");
            second.Population = 1600;
            var survey = new TownSiteCatalog(core); survey.Refresh();
            var newSeat = survey.Sites.First(x => !x.Village && x.City == second);
            var clan = WorldOps.NewClan(core,"邵");
            var clerk = WorldOps.Birth(core,"文清",Sex.Female,clan,second,ageYears:32);
            var clerkChild = WorldOps.Birth(core,"宁",Sex.Male,clan,second,mother:clerk,ageYears:7);
            var heir = WorldOps.Birth(core,"承安",Sex.Male,ruler.Clan,second,
                father:ruler.Sex==Sex.Male?ruler:null,mother:ruler.Sex==Sex.Female?ruler:null,ageYears:19);
            core.AW3.Court.Careers[clerk.Id] = new AW3OfficialCareerRecord { PersonId=clerk.Id, RealmId=realm.Id,
                CurrentOfficeId="prefect", CurrentOfficeTitle="司户", Active=true, Track=AW3CareerTrack.Civil, CurrentCityId=second.Id };
            // The award is a real career field and guarantees this fixture represents a titled monarch in every seed culture.
            if (!core.AW3.Court.Careers.TryGetValue(ruler.Id,out var royalCareer))
                core.AW3.Court.Careers[ruler.Id] = royalCareer = new AW3OfficialCareerRecord { PersonId=ruler.Id, RealmId=realm.Id };
            royalCareer.NobleRank = Math.Max(1,royalCareer.NobleRank);
            ruler.Health=73; ruler.Nutrition=62;
            heir.Health=91; heir.Nutrition=76;
            clerk.Health=82; clerk.Nutrition=70;
            var nav = app.Navigation;
            camera = Camera.main;
            target = new RenderTexture(Screen.width,Screen.height,24) { name="Palace validation world" };
            target.Create(); camera.targetTexture=target;
            var document=app.GetComponentInChildren<UIDocument>();
            var root=document.rootVisualElement;
            var viewport=root.Q("viewport");
            capturePanel=document.panelSettings;
            Require(!EditorUtility.IsPersistent(capturePanel),"Runtime HUD must own a cloned panel");
            previousUi=capturePanel.targetTexture; previousClear=capturePanel.clearColor; previousColor=capturePanel.colorClearValue;
            int captureWidth=Math.Max(1440,Screen.width);
            palaceUi=new RenderTexture(captureWidth,Mathf.RoundToInt((float)captureWidth*Screen.height/Screen.width),24,RenderTextureFormat.ARGB32) { name="Palace validation HUD" };
            palaceUi.Create(); capturePanel.targetTexture=palaceUi; capturePanel.clearColor=true; capturePanel.colorClearValue=Color.clear;
            void Noon(TownSite seat) => app.World.Day = Math.Ceiling(app.World.Day)+.5-seat.Location.Longitude/(2*Math.PI);
            void Approach(TownSite seat, bool palace = false)
            {
                Noon(seat);
                var center = palace ? seat.Offset(layer.DevelopmentAt(seat.Key).Lots[0].Position + new Vector2(1,-2.4f)) : seat.Location;
                nav.BeginTownView(center,1500,app.CalendarDay);
            }
            var window=root.Q("townPersonWindow");
            var tree=root.Q("townPersonGenealogy");
            var kin=root.Q<Label>("townPersonFamily");
            var name=root.Q<Label>("townPersonName");
            var health=root.Q<Label>("townPersonHealth");
            bool Visible(VisualElement e) => e != null && e.resolvedStyle.display!=DisplayStyle.None;
            Require(window!=null && !Visible(window),"Person window starts closed");
            Approach(site,true);
            while(layer.DetailView?.Site.Key!=site.Key || !layer.DetailView.MonarchActor) yield return null;
            var oldView=layer.DetailView;
            Stage("pick the visible monarch through the actual map viewport");
            // Let a newly materialized crew leave the receiving point before the photograph.
            app.SetFieldSaveTestPause(false);
            for(float seconds=0;seconds<4.5f;seconds+=Mathf.Min(.1f,Time.unscaledDeltaTime)) yield return null;
            app.SetFieldSaveTestPause(true);
            for(int i=0;i<12;i++)yield return null;
            Vector2 kingScreen;
            Require(oldView.PalaceVisible && oldView.TryGetMonarchScreen(camera,out kingScreen),"Capital pavilion and monarch must be rendered on screen");
            // Re-project after the last setup frame; the monarch can be walking.
            oldView.TryGetMonarchScreen(camera,out kingScreen);
            Require(MapClick(root,viewport,kingScreen),"Map pixel occupied by a UI control at the monarch");
            for(int i=0;i<12;i++)yield return null;
            Require(layer.Inspected==TownPersonRef.Recorded(ruler.Id) && Visible(window) && name.text==ruler.Name &&
                health.text.Contains("73") && root.Q<Label>("townPersonSatiety").text.Contains("62") && Visible(tree),
                "Click must reveal the actual monarch and recorded vitals");
            Require(kin.text.Contains(heir.Name),"Monarch immediate family omits the recorded child");
            PalaceShot("palace-monarch.png");
            ClickElement(root,tree);
            for(int i=0;i<5;i++)yield return null;
            Require(Visible(root.Q("townPersonTree")) && root.Q<Label>("townPersonTree").text.Contains(heir.Name),"Monarch genealogy lacks registered descent");
            PalaceShot("royal-genealogy.png");
            ClickElement(root,root.Q("townPersonClose"));
            yield return null;
            Require(!layer.Inspected.IsValid && !Visible(window) && layer.DetailView==oldView,"Close keeps the town open");

            Stage("replace a reigning person and transfer the residence between real cities");
            WorldOps.Death(core,ruler);
            for(int i=0;i<4;i++)yield return null;
            Require(oldView.PalaceVisible && !oldView.MonarchActor,"Vacant seat retained the previous monarch");
            WorldOps.SetRuler(core,realm,heir);
            for(int i=0;i<8;i++)yield return null;
            Require(oldView.PalaceRuler==heir && heir.City==second && oldView.TryGetMonarchScreen(camera,out kingScreen),"Successor lost their former home or was not placed at the palace");
            oldView.TryGetMonarchScreen(camera,out kingScreen);
            Require(MapClick(root,viewport,kingScreen),"Successor cannot be clicked");
            for(int i=0;i<10;i++)yield return null;
            Require(name.text==heir.Name && layer.Inspected==TownPersonRef.Recorded(heir.Id),"Selection followed the wrong successor");
            Approach(newSeat);
            while(layer.DetailView?.Site.Key!=newSeat.Key)yield return null;
            for(int i=0;i<8;i++)yield return null;
            Require(!layer.DetailView.PalaceVisible && !layer.DetailView.MonarchActor && !Visible(window),"Non-capital unexpectedly has a palace or retained selection");
            WorldOps.MoveCapital(core,realm,second);
            app.SetFieldSaveTestPause(false);
            for(float seconds=0;seconds<3.5f;seconds+=Mathf.Min(.1f,Time.unscaledDeltaTime)) yield return null;
            app.SetFieldSaveTestPause(true);
            for(int i=0;i<12;i++)yield return null;
            var view=layer.DetailView;
            Require(view.PalaceVisible && view.PalaceRuler==heir && view.MonarchActor && !oldView.PalaceVisible,"Capital relocation duplicated or lost the palace");
            PalaceShot("new-capital.png");
            Stage("pick an ordinary member of a registered local household and an appointed civil official");
            TownPersonRef chosen=default;
            app.SetFieldSaveTestPause(false);
            for(int frame=0;frame<360 && !chosen.IsValid;frame++)
            {
                for(int i=0;i<view.PedestrianCount;i++)
                {
                    if(!view.TryGetPedestrianScreen(i,out var id,out var screen) || id.IsRecorded ||
                        !view.TryHitPedestrian(camera,screen,out var hit) || hit!=id || view.Hit(camera,screen)>=0 || view.HitMonarch(camera,screen))continue;
                    var member=view.Town.StreetRecord(id.Id);
                    if(member?.SpouseIndex>=0 && MapClick(root,viewport,screen) && layer.Inspected==id){chosen=id;break;}
                }
                yield return null;
            }
            app.SetFieldSaveTestPause(true);
            Require(chosen.IsValid,"Expected a visible local street household with a clickable body");
            for(int i=0;i<12;i++)yield return null;
            var ordinary=view.Town.StreetRecord(chosen.Id);
            var partner=view.Town.StreetRecord(ordinary.SpouseIndex);
            var spouse=root.Q<Button>("townPersonSpouse");
            Require(view==layer.DetailView && Visible(window) && layer.Inspected==chosen && name.text==ordinary.Name && !Visible(tree) && Visible(spouse) && spouse.text.Contains(partner.Name) &&
                partner.SpouseIndex==ordinary.Id && root.Q<Label>("townPersonSatiety").text.Contains(ordinary.Satiety.ToString()),
                "Ordinary citizen must show personal satiety and a reciprocal spouse without the genealogy control");
            PalaceShot("street-household.png");
            ClickElement(root,spouse);
            for(int i=0;i<12;i++)yield return null;
            Require(name.text==partner.Name && spouse.text.Contains(ordinary.Name) && !Visible(tree),"Spouse button must resolve the other person's durable ID");
            ClickElement(root,root.Q("townPersonClose"));
            yield return null;
            bool pickedClerk=false;
            app.SetFieldSaveTestPause(false);
            for(int frame=0;frame<360 && !pickedClerk;frame++)
            {
                for(int i=0;i<view.PedestrianCount;i++)
                {
                    if(!view.TryGetPedestrianScreen(i,out var id,out var screen) || id!=TownPersonRef.Recorded(clerk.Id) ||
                        view.Hit(camera,screen)>=0 || view.HitMonarch(camera,screen))continue;
                    pickedClerk=MapClick(root,viewport,screen) && layer.Inspected==id;
                    if(pickedClerk)break;
                }
                yield return null;
            }
            app.SetFieldSaveTestPause(true);
            Require(pickedClerk,"Could not pick the registered civil official");
            for(int i=0;i<12;i++)yield return null;
            Require(Visible(tree) && kin.text.Contains(clerkChild.Name) && health.text.Contains("82"),"Civil appointment missing genealogy rights or real family");
            ClickElement(root,tree);
            for(int i=0;i<8;i++)yield return null;
            Require(root.Q<Label>("townPersonTree").text.Contains(clerkChild.Name),"Official genealogy lost the registered child");
            PalaceShot("civil-official.png");
            var bytes=view.Town.CaptureWork();
            Require(BitConverter.ToInt32(bytes,0)==0x36574E54 && bytes.Length<=65536,"Expected bounded v6 local register");
            var restored=new TownSettlement(newSeat.Name,Vector2.zero,true,false,newSeat.Key);
            restored.RestoreWork(bytes);
            var saved=restored.StreetRecord(ordinary.Id);
            Require(saved!=null && saved.Name==ordinary.Name && saved.Health==ordinary.Health && saved.Satiety==ordinary.Satiety &&
                restored.StreetRecord(saved.SpouseIndex)?.SpouseIndex==ordinary.Id && restored.CaptureWork().SequenceEqual(bytes),"Town household save round trip failed");
            restored.RestoreWork(bytes.Take(bytes.Length-1).ToArray());
            Require(restored.CaptureWork().SequenceEqual(bytes),"Truncated local registry partially replaced good state");
            var savedCore=EmpireSave.Decode(EmpireSave.Encode(core),core.Map);
            Require(savedCore.Realms[realm.Id].Capital.Id==second.Id && savedCore.Realms[realm.Id].Ruler.Id==heir.Id &&
                savedCore.People[clerk.Id].Health==82 && savedCore.People[clerkChild.Id].Mother.Id==clerk.Id,"Empire save lost the moved palace, succession or family");
            nav.Focus(newSeat.Location,app.CalendarDay);
            while(layer.DetailView!=null)yield return null;
            yield return null;
            Require(!view.PalaceVisible && !view.MonarchActor && !layer.Inspected.IsValid,"Regional view retained palace, monarch, or selection");
            Approach(newSeat);
            while(layer.DetailView?.Site.Key!=newSeat.Key || layer.DetailView.PedestrianCount==0)yield return null;
            Require(layer.DetailView.Town.StreetRecord(ordinary.Id)?.SpouseIndex==partner.Id,"Returning to the city changed the household");
            Report($"PASS ruler={ruler.Name}/{ruler.Id} successor={heir.Name}/{heir.Id} capital={site.Name}->{second.Name} street={ordinary.Name}/{ordinary.Id} spouse={partner.Name}/{partner.Id} official={clerk.Name}/{clerk.Id} localPayload={bytes.Length} bytes");
        }

        static bool MapClick(VisualElement root, VisualElement viewport, Vector2 screen)
        {
            var point=root.LocalToWorld(new Vector2(screen.x/Screen.width*root.resolvedStyle.width,
                (1-screen.y/Screen.height)*root.resolvedStyle.height));
            var hit=root.panel.Pick(point);
            if(hit!=viewport)return false;
            PointerClick(hit,point);
            return true;
        }

        static void ClickElement(VisualElement root, VisualElement button)
        {
            var point=button.worldBound.center;
            var hit=root.panel.Pick(point);
            Require(hit==button || button.Contains(hit),"HUD control "+button.name+" was covered by "+hit?.name+" at "+point+"; window="+root.Q("townPersonWindow").worldBound);
            PointerClick(hit,point);
        }

        static void PointerClick(VisualElement hit, Vector2 point)
        {
            using var down=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,mousePosition=point,button=0,clickCount=1});
            down.target=hit; hit.SendEvent(down);
            using var up=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,mousePosition=point,button=0,clickCount=1});
            up.target=hit; hit.SendEvent(up);
        }

        static void PalaceShot(string filename)
        {
            var previous=RenderTexture.active;
            var worldTarget=RenderTexture.GetTemporary(palaceUi.width,palaceUi.height,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(palaceUi.width,palaceUi.height,TextureFormat.RGBA32,false);
            try
            {
                camera.targetTexture=worldTarget;
                captureTown.SubmitPeopleForCapture();
                camera.Render();
                Color32[] Read(RenderTexture source)
                {
                    RenderTexture.active=source;
                    pixels.ReadPixels(new Rect(0,0,source.width,source.height),0,0);
                    return pixels.GetPixels32();
                }
                var world=Read(worldTarget);
                var ui=Read(palaceUi);
                for(int i=0;i<world.Length;i++)
                {
                    int k=255-ui[i].a;
                    world[i]=new Color32((byte)Math.Min(255,ui[i].r+k*world[i].r/255),
                        (byte)Math.Min(255,ui[i].g+k*world[i].g/255),(byte)Math.Min(255,ui[i].b+k*world[i].b/255),255);
                }
                pixels.SetPixels32(world); pixels.Apply(false,false);
                File.WriteAllBytes(Path.Combine(Folder,filename),pixels.EncodeToPNG());
            }
            finally { camera.targetTexture=target; RenderTexture.active=previous; RenderTexture.ReleaseTemporary(worldTarget); Object.Destroy(pixels); }
        }

        static void RestorePalaceCapture()
        {
            if(capturePanel)
            {
                capturePanel.targetTexture=previousUi; capturePanel.clearColor=previousClear; capturePanel.colorClearValue=previousColor;
            }
            if(palaceUi) Object.Destroy(palaceUi);
            capturePanel=null; palaceUi=null; captureTown=null;
        }
    }
}
#endif
