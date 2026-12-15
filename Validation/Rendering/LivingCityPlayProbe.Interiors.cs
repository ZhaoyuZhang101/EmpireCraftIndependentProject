// Copy into the disposable validation project beside LivingCityPlayProbe.cs.
// -cityMode Interiors checks both real lots and deterministic fixtures.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal CityInteriorUse ValidationUse(CityBuilding b,int floor=1)=>ProgramOf(b,floor);
        internal int ValidationAt(int localMinute)=>(localMinute+(int)(interiorKey%37)-18+1440)%1440;
        internal CityInteriorRoutine ValidationRoutine=>routine;
        internal float ValidationRise=>currentRise;
        internal int ValidationIndoorGear=>staff.Take(staffCount).Count(s=>s.Person.Drawn &&
            s.At.z>=-3.44f && s.Person.Outside01>.0001f);
        internal int ValidationDuplicateWorkers=>staff.Take(staffCount).Count(s=>s.Person.AtWork!=null || s.Person==Keeper);
        internal Material ValidationRoomComposite => composite;
        internal Vector3 ValidationRoomPoint(float x,float h,float z)=>bay.MultiplyPoint3x4(new Vector3(x,h,z));
        internal void ValidationRoof(bool covered)
        {
            var v=covered ? rainCentre : Vector4.zero;
            surface.SetVector(rainRoofCentre,v);
            actors?.StreetMaterial.SetVector(rainRoofCentre,v);
        }
        internal bool ValidationVisitorsSeparate()
        {
            var byCounter=staff.Take(staffCount).Where(s=>s.Person.Drawn).Select(s=>s.At.z).ToArray();
            return byCounter.Any(z=>z>=1.36f) && byCounter.Any(z=>z<=.04f);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckRuralWorkrooms()
        {
            int timings=0;
            foreach(var business in new[]{CityInteriorUse.StoneYard,CityInteriorUse.FishShop})
            foreach(int quantity in new[]{0,1,5,200})
            {
                var stock=new TownCargo{Stone=quantity,Fish=quantity};
                var recipe=CityInteriorProgram.Describe(business);
                int previous=0;
                for(int minute=recipe.Open;minute<recipe.Close;minute++)
                {
                    var state=CityInteriorProgram.Sample(business,minute,23,stock,27,0,1);
                    int wip=state.Used-state.Made;
                    Check((uint)wip<=1 && state.Left+wip+state.Awaiting+state.Shipped==quantity,
                        "rural workbench counted the same load twice");
                    Check(wip==0 || state.Producing,"unattended batch after closing");
                    if(!state.Producing)continue;
                    float before=CityInteriorProgram.BatchProgress(recipe,state,0);
                    float after=CityInteriorProgram.BatchProgress(recipe,state,1);
                    Check(before==state.Progress && after>=before && after<=1,"interior batch timer");
                    Check(state.Made>=previous,"rural dispatch rolled back");
                    previous=state.Made;
                    timings++;
                }
                var shut=CityInteriorProgram.Sample(business,recipe.Close,23,stock,27,0,1);
                Check(!shut.Open && shut.Used==shut.Made && shut.Made==shut.Shipped &&
                    shut.Made==Math.Min(quantity,(recipe.Close-recipe.Open)/recipe.Minutes),"unfinished rural shift");
            }
            var prior=new CityInteriorMotion.FishTray(0);
            for(int i=1;i<=3000;i++)
            {
                var tray=new CityInteriorMotion.FishTray(i/3000f);
                Check(Math.Abs(tray.X-prior.X)<.009f && Math.Abs(tray.Y-prior.Y)<.003f &&
                    Math.Abs(tray.Z-prior.Z)<.003f,"fish basket skipped between stations");
                Check(tray.Weight==0 || tray.Slide==0,"weight left on an empty scale");
                Check(tray.Slide<=0 || tray.Pull==1,"fish basket passed through the hanging balance");
                prior=tray;
            }
            Check(Math.Abs(prior.X-1.332f)<.001f && Math.Abs(prior.Y-.847f)<.001f,"missed salting board");
            var porter=new CityInteriorMotion.StorePorter(0);
            for(int i=1;i<=3000;i++)
            {
                var next=new CityInteriorMotion.StorePorter(i/3000f);
                Check(Math.Abs(next.Travel-porter.Travel)<.0025f && Math.Abs(next.Heading-porter.Heading)<1.3f,
                    "warehouse porter skipped across the aisle");
                Check(next.Pickup>=next.PutDown && (!next.Returning || next.PutDown==1),
                    "porter returned with a dispatched sack");
                if(next.Travel>.001f && next.Travel<.999f)
                    Check(next.Returning?next.Heading==360:next.Heading==180,"porter walks backwards");
                porter=next;
            }
            Check(porter.Travel==0 && porter.Heading==360,"porter did not return to the receiving rack");
            for(int i=0;i<4;i++)
            for(int j=0;j<i;j++)
                Check(Math.Abs(CityInteriorMotion.StorePorter.RackY(i)-CityInteriorMotion.StorePorter.RackY(j))>.41f ||
                    Math.Abs(CityInteriorMotion.StorePorter.RackX(i)-CityInteriorMotion.StorePorter.RackX(j))>.51f,
                    "two deliveries share a shelf slot");
            Check(CityInteriorMotion.MillDrive.Height-CityInteriorMotion.MillDrive.Paddle<CityInteriorMotion.MillDrive.Race,
                "lower paddles miss the mill race");
            foreach(int side in new[]{-1,1})
            for(int i=0;i<=1800;i++)
            {
                var drive=new CityInteriorMotion.MillDrive(i/30f,side<0);
                Check(Math.Abs(drive.WheelAngle*CityInteriorMotion.MillDrive.Large-
                    drive.StoneAngle*CityInteriorMotion.MillDrive.Small)<.00013f,"mill pulley slip");
                float pos=CityInteriorMotion.MillDrive.BeltLength*i/1800;
                float x=CityInteriorMotion.MillDrive.TangentX(pos);
                float y=CityInteriorMotion.MillDrive.TangentY(pos,side)-CityInteriorMotion.MillDrive.Height;
                for(int end=0;end<2;end++)
                {
                    float dx=x-(end==0?CityInteriorMotion.MillDrive.Wheel:CityInteriorMotion.MillDrive.Runner);
                    float gap=(float)Math.Sqrt(dx*dx+y*y)-
                        (end==0?CityInteriorMotion.MillDrive.Large:CityInteriorMotion.MillDrive.Small);
                    Check(gap>=-.0001f && (i!=end*1800 || gap<.0001f),"belt misses its pitch circle");
                }
            }
            Report($"RURAL 5 trades, {timings} paid minutes, 3000 balance, 3000 porter and 3602 water/wind drive samples");
        }

        static void CheckInteriorData()
        {
            var stock=new TownCargo {Grain=900,Iron=450,Wood=900,Fruit=600,Stone=990,Fish=600,Pelts=384};
            var uses=new HashSet<CityInteriorUse>();
            int samples=0,models=0,motions=0;
            foreach(var (trade,business,raw) in new[]
            {
                (CountryTrade.Grain,CityInteriorUse.Granary,CityInteriorInput.Grain),
                (CountryTrade.Forest,CityInteriorUse.Carpentry,CityInteriorInput.Wood),
                (CountryTrade.Mine,CityInteriorUse.StoneYard,CityInteriorInput.Stone),
                (CountryTrade.Pasture,CityInteriorUse.Farm,CityInteriorInput.Grain),
                (CountryTrade.Fish,CityInteriorUse.FishShop,CityInteriorInput.Fish)
            })
            foreach(var shell in new[]{CityBuildingKind.Store,CityBuildingKind.Workshop,CityBuildingKind.Pen})
            for(uint key=0;key<12;key++)
            {
                int era=(int)(key%6);
                var role=CityInteriorProgram.Choose(shell,era,key,1,work:trade);
                Check(role==business && CityInteriorProgram.Input(role)==raw,"wrong rural trade or stock "+trade);
                Check(CityInteriorProgram.Choose(shell,era,key,2,work:trade)==CityInteriorProgram.Choose(shell,era,key,2),
                    "rural ground floor changed an upstairs home");
                uses.Add(role);
            }
            CheckRuralWorkrooms();
            for(int era=0;era<6;era++)
            foreach(CityBuildingKind kind in Enum.GetValues(typeof(CityBuildingKind)))
            for(uint k=0;k<32;k++)
            {
                var use=CityInteriorProgram.Choose(kind,era,k,1);
                Check(use==CityInteriorProgram.Choose(kind,era,k,1),"changing business at same lot");
                Check(era>=4 || use is not (CityInteriorUse.Supermarket or CityInteriorUse.Metro or
                    CityInteriorUse.Hospital or CityInteriorUse.Factory or CityInteriorUse.Station or CityInteriorUse.Office),
                    "modern interior in ancient city");
                Check(era>=5 || use!=CityInteriorUse.Metro,"premature subway");
                uses.Add(use);
                if(!CityInteriorProgram.UpperSupplies(kind,CityLandmarkKind.None))
                    for(int floor=2;floor<=8;floor++)
                    {
                        var upper=CityInteriorProgram.Choose(kind,era,k,floor);
                        Check(CityInteriorProgram.Input(upper)==CityInteriorInput.People,"upper-floor resource omitted: "+kind);
                    }
            }
            foreach(CityLandmarkKind kind in Enum.GetValues(typeof(CityLandmarkKind)))
            {
                var use=CityInteriorProgram.Choose(CityBuildingKind.Midrise,5,1,1,kind);
                Check(CityInteriorProgram.Choose(CityBuildingKind.Midrise,2,1,1,kind)==
                    CityInteriorProgram.Choose(CityBuildingKind.Midrise,2,1,1),"landmark leaked into ancient home");
                uses.Add(use);
                for(int floor=1;floor<=20;floor++)
                {
                    var upper=CityInteriorProgram.Choose(CityBuildingKind.Highrise,5,41,floor,kind);
                    Check(CityInteriorProgram.Input(upper)==CityInteriorProgram.Describe(upper).Commodity,"wrong commodity");
                    if(floor>1 && !CityInteriorProgram.UpperSupplies(CityBuildingKind.Highrise,kind))
                        Check(CityInteriorProgram.Input(upper)==CityInteriorInput.People,"landmark stock share omitted: "+kind);
                }
            }
            foreach(CityInteriorUse use in Enum.GetValues(typeof(CityInteriorUse)))
            {
                Check(use==CityInteriorUse.Construction || uses.Contains(use),"unreachable use "+use);
                int previous=0;
                for(int minute=0;minute<1440;minute++)
                {
                    var s=CityInteriorProgram.Sample(use,minute,41,stock,292,0,1);
                    Check(s.Made>=previous && s.Used>=0 && s.Used<=s.Inbound && s.Awaiting>=0 && s.Shipped<=s.Made,
                        "indoor material imbalance");
                    Check(!s.Producing || s.Open,"work outside shift");
                    previous=s.Made;
                    var empty=CityInteriorProgram.Sample(use,minute,41,default,292,0,1);
                    if(CityInteriorProgram.Describe(use).Commodity!=CityInteriorInput.People)
                        Check(empty.Made==0 && empty.Used==0 && !empty.Producing,"no stock generated goods");
                    samples++;
                }
                Check(previous>0,"staffed shift never completes");
                foreach(int era in new[]{1,5})
                {
                    var kit=new CityInteriorArt(use,era,TownArchitecture.AcademyStyle.Huaxia,74,1,3);
                    var m=kit.Furnish();
                    Check(m && m.vertexCount>=1000 && m.GetIndexCount(0)>=1300 &&
                        m.bounds.size.x>=9.9f && m.bounds.size.z>=7.9f && m.bounds.size.y>.9f,"empty or invalid room "+use);
                    if(use==CityInteriorUse.Mill)
                    {
                        var race=new CityInteriorArt(use,era,TownArchitecture.AcademyStyle.Huaxia,74,1,3,true).Furnish();
                        Check(race && race.vertexCount>m.vertexCount+200,"water channel absent or also under dry sails");
                        UnityEngine.Object.Destroy(race);models++;
                    }
                    UnityEngine.Object.Destroy(m);
                    models++;
                }
            }
            for(int i=0;i<(int)CityInteriorPart.Count;i++)
            {
                var m=CityInteriorArt.Prop((CityInteriorPart)i);
                Check(m && m.vertexCount>=12 && m.GetIndexCount(0)>0 && m.bounds.size.sqrMagnitude>.0001f,
                    "empty animated prop "+(CityInteriorPart)i);
                UnityEngine.Object.Destroy(m);models++;
            }
            foreach (LabourCycle cycle in Enum.GetValues(typeof(LabourCycle)))
            {
                if(cycle<LabourCycle.SitMeal) continue;
                for (int k=0;k<LabourPose.Frames;k++)
                {
                    var p=LabourPose.At(cycle,k);
                    if(LabourPose.Travelling(cycle))
                    {
                        int side=k<LabourPose.Frames/2?7:16;
                        var at=p.Motor(side).MultiplyPoint3x4(Vector3.zero);
                        var next=LabourPose.At(cycle,(k+1)%LabourPose.Frames).Motor(side).MultiplyPoint3x4(Vector3.zero);
                        Check(Mathf.Abs(at.y)<.0001f && Mathf.Abs(next.z-at.z+LabourPose.StepMetres/LabourPose.Frames)<.0001f,
                            "sliding loaded walk");
                    }
                    else Check(p.Motor(7)==Matrix4x4.identity && p.Motor(16)==Matrix4x4.identity,"sliding seated sole");
                    Check((p.Motor(32).MultiplyPoint3x4(LabourPose.RightBind)-p.Right).sqrMagnitude<1e-6f,"loose hand tool");
                    Check(Mathf.Abs(p.Motor(0).determinant-1)<.0002f,"non-rigid leg");
                    Check((p.Right-LabourPose.At(cycle,(k+1)%LabourPose.Frames).Right).magnitude<.43f,"indoor pose discontinuity");
                    motions++;
                }
            }
            int pouring=0;
            foreach(float metres in new[]{.46f,.55f,.9f,1f,1.32f})
            {
                var scale=new Vector3(metres,1,metres);
                var feet=new Vector3(CityInteriorMotion.MillDrive.HopperX,.012f,
                    CityInteriorMotion.MillDrive.HopperZ-CityInteriorMotion.MillDrive.Reach/metres);
                int tilted=0;
                for(int k=0;k<600;k++)
                {
                    float t=k*(LabourPose.Period(LabourCycle.Pour)/600f);
                    float flow=LivingCitySurface.MillMouth(t,feet,0,scale,out var top);
                    if(flow<=.02f)continue;
                    Check(k>90 && k<510 && top.y>CityInteriorMotion.MillDrive.ThroatY+.04f,
                        "upright sack leaks or misses hopper");
                    Check(LivingCitySurface.MillMouth(t,feet,180,scale,out _)==0,"pour before facing hopper");
                    tilted++;
                }
                Check(tilted>117,"no transfer at storey width "+metres);
                pouring+=tilted;
            }
            Report($"MILL 3000 poses, 5 lot scales, {pouring} tilted pours");
            var last=LivingCitySurface.CourtPass(0);
            for(int k=1;k<=1200;k++)
            {
                var ball=LivingCitySurface.CourtPass(k/1200f);
                Check(ball.y>=.15f && ball.y<2.97f && (ball-last).sqrMagnitude<.004f,"ball clipped or jumped");
                last=ball;
            }
            Check((LivingCitySurface.CourtPass(.478f)-new Vector3(0,2.288f,2.391f)).sqrMagnitude<.00001f &&
                (LivingCitySurface.CourtPass(0)-last).sqrMagnitude<.00001f,"rim or return pass missed");
            for(int count=1;count<=37;count++)
            for(int quantity=0;quantity<97;quantity++)
            {
                int total=0;
                for(int n=0;n<count;n++)total+=CityInteriorProgram.Share(quantity,n,count);
                Check(total==quantity,"shop allocations exceeded warehouse");
            }
            Check(CityInteriorProgram.MealBudget(CityInteriorUse.Coffee,330,0)==0 &&
                CityInteriorProgram.MealBudget(CityInteriorUse.Coffee,330,100)+
                CityInteriorProgram.MealBudget(CityInteriorUse.Bakery,330,100)==330,"ration partition");
            Report($"PROGRAM {uses.Count} occupied uses + construction, {samples} shift minutes, {models} meshes, {motions} Han frames");
        }

        static void CheckIndoorRain(LivingCitySurface v,string label)
        {
            Check(v.InteriorSheltered && v.UnderInteriorRoof(v.ValidationRoomPoint(0,.03f,0)) &&
                !v.UnderInteriorRoof(v.ValidationRoomPoint(0,3.3f,0)) &&
                !v.UnderInteriorRoof(v.ValidationRoomPoint(0,-.23f,0)) &&
                !v.UnderInteriorRoof(v.ValidationRoomPoint(-5.32f,1,0)) &&
                !v.UnderInteriorRoof(v.ValidationRoomPoint(0,1,4.27f)),"shelter volume wrong");
            var material=v.ValidationRoomComposite;
            var column=material.GetTexture("_SkyTex");
            var storm=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var c=new Color(1,0,0,1);
            storm.SetPixels(new[]{c,c,c,c});
            storm.Apply();
            string[] fields={"_SkyReady","_FlatClouds","_FlatRain","_FlatCloudShadows","_SkyClock"};
            var values=Array.ConvertAll(fields,n=>material.GetFloat(n));
            try
            {
                material.SetTexture("_SkyTex",storm);
                material.SetFloat("_SkyReady",1);
                material.SetFloat("_FlatClouds",1);
                material.SetFloat("_FlatRain",1);
                material.SetFloat("_FlatCloudShadows",0);
                int width=cam.pixelWidth,height=cam.pixelHeight;
                var frame=v.Frame;
                var at=frame.Screen(v.ValidationRoomPoint(0,.025f,0));
                int r=Mathf.FloorToInt(Mathf.Min(v.RoomScale.x,v.RoomScale.z)*1.95f*
                    frame.PixelsPerMetre*Mathf.Abs(frame.Forward.y));
                int count=0,inside=0,outside=0,exposed=0,control=0;
                for(int k=0;k<2;k++)
                {
                    // Two synchronous images isolate the actual composite.
                    // The controlled reference disables the roof tag only.
                    v.ValidationRoof(k==0);
                    material.SetFloat("_SkyClock",37.5f);
                    var a=Shot(k==0?"room-rain-"+label:null,true);
                    material.SetFloat("_SkyClock",37.839f);
                    var b=Shot(null,true);
                    for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                    {
                        int p=y*width+x;
                        bool dry=Math.Abs(x-at.x)<=r && Math.Abs(y-at.y)<=r;
                        if(k==0 && dry) count++;
                        if(Math.Abs(a[p].g-b[p].g)<12)continue;
                        if(k==0){if(dry)inside++;else outside++;}
                        else {if(dry)exposed++;else control++;}
                    }
                }
                Report($"SHELTER {label} floorPixels={count} rainHits={inside} outside={outside} noRoof={exposed} outsideRef={control}");
                Check(count>1500 && exposed>18 && outside>90 && control>90,"rain stimulus missing");
                Check(inside<=1+exposed/80,"rain streaks visible indoors");
            }
            finally
            {
                v.ValidationRoof(true);
                for(int i=0;i<fields.Length;i++)material.SetFloat(fields[i],values[i]);
                material.SetTexture("_SkyTex",column);
                UnityEngine.Object.Destroy(storm);
            }
        }

        static async Task CheckInteriors()
        {
            app.SetFieldSaveTestPause(true);
            CheckInteriorData();
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            site=catalogue.Sites.FirstOrDefault(s=>s.Key==5) ?? site;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            LivingCitySurface v=null;
            var stores=FlatHarvestResources.Of(app.World);
            int id=EC.OverlandEconomyDirector.StockIdForSite(site.Key,site.Village);
            bool hadStock=stores.Cities.TryGetValue(id,out var saved);
            var fixture=new HarvestStockpile {Grain=500000,Iron=500000,Fruit=500000,Stone=500000,
                Wood=500000,Meat=500000,Pelts=500000,Fish=500000};
            void RestoreStock()
            {
                if (hadStock) stores.Cities[id]=saved;
                else stores.Cities.Remove(id);
            }
            async Task Locate(CityBuilding b,bool automatic=false)
            {
                v.SetInteriorMode(1);
                var p=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
                await CentreOn(site.Offset(p),ppt*64);
                await Wait(()=>v.StreetsOpaque && v.ResidentCount>0 && v.InteriorReveal<.005f,"resident census",35);
                Check(v.OpenRoom==null && !v.RoomAt(v.Frame.Viewport.center,out _),"off mode cut a roof");
                Check(v.SetInteriorMode(automatic?0:2),"cannot activate room");
                if(!automatic && v.OpenRoom!=b) v.ToggleRoom(b);
                await Wait(()=>v.OpenRoom==b && v.InteriorReveal>.998f,"room did not open",8);
                await Frames(6);
                Check(v.InteriorFloor==1 && v.InteriorVertices>1000,"unfurnished first floor");
                Check(v.ValidationDuplicateWorkers==0 && v.ValidationIndoorGear==0,"indoor ownership or rain gear leak");
            }
            try
            {
                foreach(int era in new[]{5,2})
                {
                    RestoreStock();
                    CityMapLayer.PreviewEra=era;
                    await CentreOn(site.Location,ppt*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                        demo.Streets.Plan.Era==era && demo.Streets.Paved && demo.Streets.StreetsOpaque,
                        "interior plan E"+era,70);
                    v=demo.Streets; v.InteriorMinuteOverride=720;
                    Check(v.InteriorMode==1 && v.OpenRoom==null,"interior should start switched off");
                    Check(!v.SetInteriorMode(-1) && !v.SetInteriorMode(3) && !v.SelectInteriorFloor(1),"invalid room request accepted");
                    var available=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                        .Where(b=>b.Width>5 && b.Depth>5 && b.Construction==0 && !(b.Facility?.Construction>0))
                        .OrderBy(b=>b.Centre.Length).ToArray();
                    var kinds=available.GroupBy(b=>v.ValidationUse(b)).ToDictionary(g=>g.Key,g=>g.First());
                    Report($"E{era} surveyed {available.Length} occupied buildings · "+string.Join(",",kinds.Keys));
                    var home=available.First(b=>v.ValidationUse(b)==CityInteriorUse.Residence);
                    await Locate(home,true);
                    Check(v.Indoors>0 && v.RoomResident!=null && v.RoomResident.Drawn,"no visible household");
                    CheckIndoorRain(v,"E"+era);
                    var resident=v.RoomResident;
                    var pick=v.Frame.Screen((resident.Feet+resident.Head)*.5f);
                    Check(v.PersonAt(pick,out var identified) && identified==resident && v.Activity(identified).Contains("室内"),
                        "indoor person not pickable");
                    var visited=new HashSet<CityInteriorRoutine>();
                    foreach(int t in new[]{135,343,364,397,430,466,730,1064,1107,1153,1240,1390})
                    {
                        v.InteriorMinuteOverride=v.ValidationAt(t);
                        await Frames(4);
                        visited.Add(v.ValidationRoutine);
                        Check(v.ValidationIndoorGear==0 && v.ValidationDuplicateWorkers==0,"actor emitted twice or indoors with rain gear");
                        if(t==397 || t==1240) Check(v.InteriorLights>0,"room light did not turn on");
                        if(t==1390) Check(v.InteriorLights==0,"occupied room left lamps burning");
                        if(t==397 || t==1240 || t==1390 || t==1153 && era==5) Shot($"room-E{era}-{t}");
                        Report($"HOUSE E{era} {v.InteriorActivity} pose={v.InteriorPose} lights={v.InteriorLights} moving={v.InteriorMovingParts} occupants={v.Indoors}");
                    }
                    Check(visited.Count==Enum.GetValues(typeof(CityInteriorRoutine)).Length,"incomplete 24-hour schedule");
                    v.SetInteriorMode(1);
                    await Wait(()=>v.InteriorReveal==0 && v.OpenRoom==null,"roof did not return",6);
                    Check(!v.InteriorSheltered,"dry tag survived closing the room");
                    v.InteriorMinuteOverride=720;
                    if(era==5)
                    {
                        var high=available.First(b=>b.Storeys>1 && b.Kind!=CityBuildingKind.Palace);
                        await Locate(high);
                        Report($"MARKET natural input {v.InteriorCaption} · {v.InteriorProcess} · {v.InteriorActivity}");
                        if(v.InteriorUse==CityInteriorUse.Coffee) Check(v.ValidationVisitorsSeparate(),"all cafe workers on same side of counter");
                        Shot("room-E5-natural-first");
                        Check(v.InteriorFloors==high.Storeys && v.SelectInteriorFloor(2),"upstairs blocked");
                        await Wait(()=>v.ValidationRise>2.95f,"floor transition",6);
                        Check(!v.SelectInteriorFloor(0) && !v.SelectInteriorFloor(v.InteriorFloors+1),"bad floor accepted");
                        Shot("room-E5-second");
                        CheckIndoorRain(v,"upstairs");
                        Check(v.SelectInteriorFloor(1),"cannot return to lobby");
                    }
                    // Explicitly seeded validation stock is restored in finally.
                    // The renderer is forbidden to consume or mutate this object.
                    stores.Cities[id]=fixture;
                    var inspect=era==5 ? new[]{CityInteriorUse.Coffee,CityInteriorUse.Hospital,CityInteriorUse.Factory,
                        CityInteriorUse.School,CityInteriorUse.Supermarket,CityInteriorUse.Parcel} :
                        new[]{CityInteriorUse.Forge,CityInteriorUse.Weave,CityInteriorUse.Mill,CityInteriorUse.Apothecary,
                            CityInteriorUse.TeaHouse,CityInteriorUse.Bakery,CityInteriorUse.Academy};
                    int opened=0;
                    foreach(var use in inspect)
                    {
                        if(!kinds.TryGetValue(use,out var building)) continue;
                        v.InteriorMinuteOverride=575;
                        await Locate(building);
                        int made=v.InteriorShift.Made;
                        v.InteriorMinuteOverride=958;
                        await Frames(6);
                        var s=v.InteriorShift;
                        Check(s.Producing && s.Made>made && s.Used>0 && s.Shipped<=s.Made,"no shift output "+use);
                        Check(v.Indoors>0 && v.ValidationDuplicateWorkers==0,"staff missing "+use);
                        if(use==CityInteriorUse.Coffee)Check(v.ValidationVisitorsSeparate(),"cafe does not serve customers");
                        if(use is CityInteriorUse.Factory or CityInteriorUse.Mill or CityInteriorUse.Hospital or CityInteriorUse.Weave)
                            Check(v.InteriorEffects>0,"missing mechanical actor "+use);
                        Report($"CONTROLLED E{era} {v.InteriorCaption} · {v.InteriorActivity} · {v.InteriorProcess} actors={v.Indoors} effects={v.InteriorEffects} batches={v.Batches}");
                        Shot($"room-E{era}-{use}");
                        opened++;
                    }
                    Check(opened>0,"no functional building in test city");
                    Check(fixture.Grain==500000 && fixture.Fruit==500000 && fixture.Wood==500000 &&
                        fixture.Iron==500000 && fixture.Fish==500000 && fixture.Pelts==500000 &&
                        fixture.Meat==500000 && fixture.Stone==500000,"camera changed campaign inventory");
                    v.SetInteriorMode(1);
                    v.InteriorMinuteOverride=-1;
                    await CentreOn(site.Location,ppt*4);
                    await Frames(10);
                    Check(v.OpenRoom==null && v.InteriorReveal<=.001f,"room stayed visible at city scale");
                }
            }
            finally
            {
                if(v!=null){v.InteriorMinuteOverride=-1;v.SetInteriorMode(1);}
                RestoreStock();
            }
        }
    }
}
#endif
