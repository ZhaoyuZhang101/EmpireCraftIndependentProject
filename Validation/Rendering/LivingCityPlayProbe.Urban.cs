#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Use a real panel and hit-test each control. Keep the game camera
        // projection, HUD occlusion and pointer dispatch in the test.
        static async Task OnCityPanel(Func<VisualElement,Action<string>,Task> body)
        {
            var doc=app.GetComponentInChildren<UIDocument>();
            var panel=doc.panelSettings;
            var old=panel.targetTexture;
            bool clears=panel.clearColor;
            Color before=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                panel.targetTexture=target;
                panel.clearColor=true;
                panel.colorClearValue=Color.clear;
                await Frames(14);
                await body(doc.rootVisualElement,name=>FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target));
            }
            finally
            {
                panel.targetTexture=old;
                panel.clearColor=clears;
                panel.colorClearValue=before;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        static async Task CheckUrbanControls()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            site=catalogue.Sites.First(s=>s.Key==5);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            CityMapLayer.PreviewEra=5;
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*6);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                demo.Streets.Plan?.Era==5 && demo.Streets.Paved && demo.Streets.StreetsOpaque,"control streets",70);
            var v=demo.Streets;
            var home=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                .Where(b=>b.Storeys>1 && b.Width>5 && b.Depth>5 && b.Construction==0 &&
                    b.Kind!=CityBuildingKind.Palace && !(b.Facility?.Construction>0))
                .OrderBy(b=>b.Centre.Length).First();
            var centre=new Vector2((float)home.Centre.X,(float)home.Centre.Y);
            await CentreOn(site.Offset(centre),ppt*53);
            await Frames(42);
            await OnCityPanel(async (root,ui)=>
            {
                var pixel=v.Frame.Screen(new Vector3(centre.x,2,centre.y));
                Check(v.InteriorMode==1 && v.OpenRoom==null && !v.RoomAt(pixel,out _),"default interior visible");
                ui("roofs");
                Press(root.Q<Button>("townRoofManual"));
                await Frames(3);
                Check(v.InteriorMode==2 && v.RoomAt(pixel,out _),"manual interior switch failed");
                if(v.OpenRoom!=home)Check(demo.Pick(pixel),"manual interior pick");
                await Wait(()=>v.OpenRoom==home && v.InteriorReveal>=.99f,"manual reveal",5);
                await Frames(12);
                var tools=root.Q("townStreetTools");
                Check(tools.worldBound.xMax<root.worldBound.width*.47f,"roof switches cover the centre");
                ui("lower");
                Check(v.InteriorFloor==1 && v.InteriorFloors>1 && v.InteriorVertices>0,"no multi-storey room");
                Press(root.Q<Button>("townFloorUp"));
                await Frames(36);
                Check(v.InteriorFloor==2,"failed to move upstairs");
                ui("upper");
                Press(root.Q<Button>("townFloorDown"));
                await Frames(12);
                Check(v.InteriorFloor==1,"failed to go downstairs");
                Press(root.Q<Button>("townRoofFull"));
                await Frames(32);
                Check(v.OpenRoom==null && v.InteriorMode==1 && v.InteriorReveal==0,"roof did not return");
                Press(root.Q<Button>("townRoofAuto"));
                await Wait(()=>v.InteriorMode==0 && v.OpenRoom!=null && v.InteriorReveal>=.99f,"automatic reveal",6);
                await CentreOn(site.Location,ppt*5);
                await Frames(24);
                Check(v.OpenRoom==null,"automatic interior did not close");
                Report($"ROOF default=closed manual={home.Kind} floors={home.Storeys} up=2 down=1 auto=on exit=closed");
            });
        }
    }
}
#endif
