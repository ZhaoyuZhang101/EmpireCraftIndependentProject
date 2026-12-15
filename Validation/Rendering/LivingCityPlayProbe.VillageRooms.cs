// -cityMode VillageRooms, using the disposable Unity validation project.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal bool GrainBinAligned()
        {
            if(!roundBin || OpenRoom==null || !upperWalls.All(w=>w && w.vertexCount>65))return false;
            var shell=Model(OpenRoom,0).bounds;
            var pivot=P(OpenRoom.Centre,.10f);
            var orientation=Alignment(OpenRoom.Axis);
            float y=Mathf.Min(RoomScale.x,RoomScale.z);
            var floor=pivot+orientation*Vector3.Scale(new Vector3(-shell.center.x,
                (Mathf.Max(plan.Era,OpenRoom.RuralEra)>=4?.28f:.97f)*y,.325f-shell.center.z),RoomScale);
            if((chamberOrigin-floor).sqrMagnitude>.0001f ||
                Quaternion.Angle(orientation,roomRotation)>.1f || !UnderInteriorRoof(floor+Vector3.up) ||
                UnderInteriorRoof(ValidationRoomPoint(2.29f,1,0)))return false;
            for(int k=0;k<staffCount;k++)
            {
                var at=staff[k].At;
                if(at.x*at.x+at.z*at.z>1.11f*1.11f)return false;
            }
            return true;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckVillageRooms()
        {
            app.SetFieldSaveTestPause(true);
            CheckRuralWorkrooms();
            var catalog=new TownSiteCatalog(demo.Empire);
            catalog.Refresh();
            var groups=catalog.Sites.Where(s=>s.Village && s.Rural!=null && s.RuralStage>=0 &&
                s.RuralStage<=2 && s.Population>0 && s.Scale>0)
                .GroupBy(s=>(CountryTrade)EC.LivelihoodSystem.Of(s.Rural)).OrderBy(g=>g.Key).ToArray();
            Check(groups.Length>0,"no working hamlet in the selected campaign");
            Report("SITES "+string.Join(", ",groups.Select(g=>$"{g.Key} ×{g.Count()}")));
            var stores=FlatHarvestResources.Of(app.World);
            int visited=0,workers=0;
            foreach(var group in groups)
            {
                site=group.OrderByDescending(v=>v.Population).ThenBy(v=>v.Key).First();
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque,"enter village "+site.Key,80);
                var view=demo.Streets;
                var lots=view.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                    .Where(b=>b.VillageWork!=CountryTrade.None).ToArray();
                Check(lots.Length==1 && lots[0].VillageWork==group.Key,"village industry changed "+group.Key);
                var shop=lots[0];
                var key=EC.OverlandEconomyDirector.StockIdForSite(site.Key,true);
                var target=site.Offset(new Vector2((float)shop.Centre.X,(float)shop.Centre.Y));
                // Preserve the same close-up envelope as the production tour.
                // The live street camera caps the final wheel step at 69 ppm.
                float zoom=Mathf.Clamp(756f/((float)Math.Max(shop.Width,shop.Depth)+1.42f),43,64);
                await CentreOn(target,ppt*zoom);
                await Wait(()=>view.Paved && view.StreetsOpaque && view.ResidentCount>0,"village labour pool",40);
                var business=view.ValidationUse(shop);
                var expected=CityInteriorProgram.Choose(shop.Kind,view.Plan.Era,0,1,work:group.Key);
                Check(business==expected,"wrong trade at inspected workshop "+group.Key);
                var recipe=CityInteriorProgram.Describe(business);
                bool saved=stores.Cities.TryGetValue(key,out var inventory);
                try
                {
                    view.InteriorMinuteOverride=720;
                    view.SetInteriorMode(2);
                    if(view.OpenRoom!=shop)view.ToggleRoom(shop);
                    await Wait(()=>view.OpenRoom==shop && view.InteriorReveal>.998f,"opening rural workplace",8);
                    await Frames(9);
                    Check(view.InteriorUse==expected && view.InteriorVertices>1000 && view.InteriorFloor==1,
                        "missing rural furniture "+group.Key);
                    Report($"LIVE {site.Name} key={site.Key} {shop.Kind}/{group.Key} {shop.Width:F2}×{shop.Depth:F2}m "+
                        $"{view.InteriorCaption} · {view.InteriorProcess} · {view.InteriorActivity}");
                    // Only the village account changes. A parent-city stockpile
                    // must never keep a shop working when its own racks empty.
                    stores.Cities[key]=new HarvestStockpile();
                    await Frames(6);
                    var empty=view.InteriorShift;
                    Check(!empty.Producing && empty.Used==0 && empty.Made==0 && view.InteriorInputPacks==0 &&
                        view.InteriorFinishedPacks==0,"borrowed parent inventory "+group.Key);
                    var supplied=new HarvestStockpile{Grain=2000,Fish=2000,Stone=2000,Wood=2000};
                    stores.Cities[key]=supplied;
                    int span=recipe.Close-recipe.Open;
                    float batch=span/(float)(span/recipe.Minutes);
                    view.InteriorMinuteOverride=recipe.Open+Mathf.RoundToInt(1.342f*batch);
                    await Frames(9);
                    var busy=view.InteriorShift;
                    Check(busy.Producing && busy.Made==1 && busy.Used==2 && busy.Awaiting==1 &&
                        view.InteriorInputPacks>0 && view.InteriorInputPacks<=busy.Left &&
                        view.InteriorFinishedPacks<=1,"unbalanced workshop stock "+business);
                    Check(view.Indoors>0 && view.ValidationIndoorGear==0 && view.ValidationDuplicateWorkers==0 &&
                        view.InteriorWorking,"missing village worker "+group.Key);
                    if(shop.Kind==CityBuildingKind.Store && group.Key==CountryTrade.Grain)
                    {
                        Check(view.GrainBinAligned() && view.Indoors<=2,"wrong circular granary alignment");
                        Report("ROUND BIN floor, stair heading, four arcs, dry volume and crew positions match");
                    }
                    if(business is CityInteriorUse.FishShop or CityInteriorUse.StoneYard)
                        Check(view.InteriorEffects>0 && view.InteriorFinishedPacks==1,
                            "missing rural workpiece "+group.Key);
                    Shot("village-"+group.Key+"-work");
                    Report($"CONTROLLED {site.Key} {view.InteriorActivity} · {view.InteriorProcess} "+
                        $"crew={view.Indoors}, pose={view.InteriorPose}, input={view.InteriorInputPacks}, "+
                        $"ready={view.InteriorFinishedPacks}, moving={view.InteriorMovingParts}");
                    workers+=view.Indoors;
                    view.InteriorMinuteOverride=recipe.Open+Mathf.RoundToInt(1.86f*batch);
                    await Frames(6);
                    if(business is CityInteriorUse.FishShop or CityInteriorUse.StoneYard)
                        Shot("village-"+group.Key+"-finish");
                    view.InteriorMinuteOverride=recipe.Close;
                    await Frames(6);
                    var shut=view.InteriorShift;
                    Check(!shut.Open && !view.InteriorWorking && view.Indoors==0 && !shut.Producing &&
                        shut.Used==shut.Made && shut.Shipped==shut.Made && view.InteriorFinishedPacks==0,
                        "rural crew still working after close "+group.Key);
                    Check(supplied.Grain==2000 && supplied.Fish==2000 && supplied.Stone==2000 &&
                        supplied.Wood==2000,"inspecting the room spent stock "+group.Key);
                    visited++;
                }
                finally
                {
                    view.InteriorMinuteOverride=-1;
                    view.SetInteriorMode(1);
                    if(saved)stores.Cities[key]=inventory;else stores.Cities.Remove(key);
                }
            }
            Check(visited==groups.Length,"skipped village trade");
            Report($"RURAL VISITS {visited}/{groups.Length} actual campaign trades, {workers} visible workers");
        }
    }
}
#endif
