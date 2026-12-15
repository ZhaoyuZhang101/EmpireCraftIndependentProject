// -cityMode StreetLife. Real residents, geometry, survey, route graph and
// Unity camera. Only the publication clock and weather are controlled.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal readonly struct SquareObject
        {
            internal readonly PlazaPart Kind;
            internal readonly Vector3 Point;
            internal readonly Quaternion Direction;
            internal readonly uint Id;
            internal readonly float Open;
            internal SquareObject(PlazaPart kind,Vector3 point,Quaternion direction,uint id,float open)
            { Kind=kind;Point=point;Direction=direction;Id=id;Open=open; }
        }
        internal bool SurveySquare;
        internal float ProbeSnow;
        internal float ProbeHeat=20f;
        internal Vector3 ProbeWind=new(.73f,0,.49f);
        internal readonly List<SquareObject> SquareObjects=new(320);
        internal CityPlazaClock SquareClock=>plaza;
        internal int SquareMeshCount=>plazaModels.Count;
        partial void StreetLifeWeather(ref float rain,ref bool shower,ref float temperature,
            ref float snow,ref Vector3 wind,ref float seconds)
        {
            if(!SurveySquare)return;
            SquareObjects.Clear();
            temperature=ProbeHeat;snow=ProbeSnow;wind=ProbeWind;
        }
        partial void StreetLifePoint(PlazaPart part,Vector3 at,Quaternion direction,uint id,float openness)
        {
            if(!SurveySquare)return;
            SquareObjects.Add(new SquareObject(part,at,direction,id,openness));
        }
        internal bool PlazaUnique()
        {
            var seen=new HashSet<TownCrowdResident>();
            foreach(var s in patrons)
                if(s.Person!=null && s.Person.Drawn && (!s.Person.AtCourt || s.Person.AtWork!=null ||
                    s.Person==Keeper || s.Person==RoomResident || s.Person.Record!=null || !seen.Add(s.Person)))return false;
            return true;
        }
        internal string PlazaMerchant=>patrons.FirstOrDefault(s=>s.Person!=null && s.Person.Drawn).Person?.Name;
        internal float PlazaVisibility(SquareObject s)
        {
            var mark=s.Point;
            var q=s.Direction;
            float direction=0;
            if(s.Kind==PlazaPart.CornerSign)
            {
                mark+=q*new Vector3(0,-.57f,-.654f);
                direction=8*Mathf.Abs(Vector3.Dot(q*Vector3.right,frame.Forward));
            }
            else if(s.Kind is PlazaPart.Rail or PlazaPart.Canvas)
            {
                mark+=q*new Vector3(0,-.311f,-.365f);
                direction=7*Vector3.Dot(q*Vector3.forward,frame.Forward);
            }
            else if(s.Kind==PlazaPart.Patio)
            {
                mark+=Vector3.up;
                direction=5*Vector3.Dot(q*Vector3.back,frame.Forward);
            }
            else mark+=Vector3.up*.83f;
            bool Uncovered(Vector3 point)
            {
                var pixel=frame.Screen(point);
                return HouseAt(pixel,out var roof)==null ||
                    Vector3.Dot(point-frame.Ground(pixel,1024),frame.Forward)<roof+.1f;
            }
            if(Uncovered(mark))direction+=12;
            if(Uncovered(mark+frame.Right*.51f))direction+=3;
            if(Uncovered(mark-frame.Right*.51f))direction+=3;
            if(Uncovered(mark+Vector3.up*1.94f))direction+=1;
            return direction;
        }
        internal int BirdsInFront
        {
            get
            {
                int n=0;
                foreach(var entry in plazaModels)
                {
                    if(entry.Key.Item1!=PlazaPart.Flight || !groups.TryGetValue(entry.Value,out var poses))continue;
                    foreach(var m in poses)
                    {
                        var point=m.MultiplyPoint3x4(new Vector3(0,.12f,0));
                        var px=frame.Screen(point);
                        if(frame.Viewport.Contains(px) && (HouseAt(px,out var near)==null ||
                            Vector3.Dot(point-frame.Ground(px,1024),frame.Forward)<near))n++;
                    }
                }
                return n;
            }
        }
        internal bool PlazaNearActor(Vector3 point,out string description,out bool picked)
        {
            picked=false;
            description=null;
            for(int i=0;i<requests;i++)
            {
                var s=patrons[i];
                if(s.Person==null || !s.Person.Drawn || !s.Person.AtCourt || (s.Foot-point).sqrMagnitude>2)continue;
                for(int k=0;k<5;k++)
                {
                    var pixel=frame.Screen(Vector3.Lerp(s.Person.Feet,s.Person.Head,.85f-.13f*k));
                    if(PersonAt(pixel,out var p) && p==s.Person){picked=true;break;}
                }
                description=$"{s.Person.Name} · {Activity(s.Person)} · pick={picked}";
                if(picked)return true;
            }
            return description!=null;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void PlazaParts()
        {
            int meshes=0,worst=0;
            foreach(PlazaPart part in Enum.GetValues(typeof(PlazaPart)))
            foreach(int era in new[]{1,2,4,5})
            foreach(bool near in new[]{false,true})
            {
                var mesh=CityPlazaArt.Build(part,era,era%4,near);
                try
                {
                    int t=(int)mesh.GetIndexCount(0)/3;
                    var b=mesh.bounds;
                    Check(t>0 && t<3200 && float.IsFinite(b.size.sqrMagnitude),"empty or excessive plaza "+part+" "+t);
                    if(part is PlazaPart.Fountain or PlazaPart.Ice)
                        Check(b.size.x<2.035f && b.size.z<2.035f,"fountain overspill");
                    if(part is PlazaPart.Patio or PlazaPart.Parasol or PlazaPart.Market or PlazaPart.Groceries)
                        Check(b.size.x<2.851f && b.size.z<2.851f,"stall overspill");
                    worst=Math.Max(worst,t);meshes++;
                }
                finally { UnityEngine.Object.Destroy(mesh); }
            }
            int homes=0,lines=0,canvas=0;
            foreach(string region in new[]{"Egypt","Japan","Huaxia","Roma","Zulu","France"})
            foreach(int era in new[]{1,2,3,4,5})
            foreach(var kind in new[]{CityBuildingKind.House,CityBuildingKind.Rowhouse,CityBuildingKind.Villa})
            for(int i=0;i<6;i++)
            {
                var m=CityStreetHouses.Build(region,era,kind,i,true);
                try
                {
                    Check(CityStreetHouses.TryFittings(m,out var f),"missing fittings");
                    if(f.Span>0)
                    {
                        Check(f.Span<2*f.HalfWidth && f.Projection>.3f && f.Projection<.87f &&
                            m.bounds.Contains(f.Cloth),"laundry mount outside facade");
                        lines++;
                    }
                    if(f.ShadeWidth>0)
                    {
                        Check(f.Shop && era>=3 && m.bounds.Contains(f.Shade),"false shop mount");
                        canvas++;
                    }
                    homes++;
                }
                finally { UnityEngine.Object.Destroy(m); }
            }
            int checks=0;
            foreach(bool late in new[]{false,true})
            for(uint seed=0;seed<64;seed++)
            {
                float before=0;
                for(int t=0;t<1440;t++)
                {
                    float f=CityPlazaClock.Stall(t,seed,late);
                    Check(f>=0 && f<=1 && Math.Abs(f-before)<.095f,"market cloth jumped");
                    if(t==720)Check(f==1,"closed market");
                    if(t==1240)Check((f==1)==late,"night market schedule");
                    if(t<=315 || t>=1380)Check(f==0,"overnight canvas");
                    before=f;checks++;
                }
            }
            Report($"PLAZA MODELS {meshes}, peak triangles={worst}, homes={homes}, rail sockets={lines}, roller sockets={canvas}, market minutes={checks}");
        }

        static async Task CheckStreetLife()
        {
            int previous=CityMapLayer.PreviewEra;
            app.SetFieldSaveTestPause(true);
            PlazaParts();
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            float angle=Mathf.PI*2/app.World.Width;
            float ppt=0;
            LivingCitySurface v=null;
            void Step(float dt=.1f)
            {
                v.Tick(nav,demo.CityMaps,site,angle,dt,v.Town,dt);
                Check(v.PlazaUnique(),"patron drawn in two roles");
            }
            void Clear()
            {
                if(v==null)return;
                v.SurveySquare=false;
                v.InteriorMinuteOverride=-1;
                v.ProbeHeat=20;v.ProbeSnow=0;
                if(v.WeatherFixture)UnityEngine.Object.Destroy(v.WeatherFixture);
                v.WeatherFixture=null;
                v=null;
            }
            async Task Enter(int key,int era)
            {
                Clear();
                site=catalogue.Sites.First(s=>s.Key==key);
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                CityMapLayer.PreviewEra=era;
                ppt=angle/site.Scale;
                await CentreOn(site.Location,ppt*7.3f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key &&
                    demo.Streets.Plan?.Era==era && demo.Streets.Paved && demo.Streets.StreetsOpaque,"plaza "+key,80);
                v=demo.Streets;
                v.InteriorMinuteOverride=720;
                v.SurveySquare=true;
                v.OpticClock=36;
                v.Column(Color.clear);
                await Wait(()=>v.Moisture.x<.015f && v.ResidentCount>0,"dry street census "+key,50);
                v.ProbeAdvanceFilm(35);
                for(int i=0;i<75;i++)Step(.16f);
                await Frames(5);
                Report($"SQUARE city={key} E{era} residents={v.ResidentCount}, places="+
                    string.Join(", ",v.SquareObjects.GroupBy(x=>x.Kind).Select(g=>g.Key+"="+g.Count())));
            }

            async Task<bool> Look(LivingCitySurface.SquareObject target,float ppm)
            {
                var p=target.Point;
                var where=v.Frame.Ground(v.Frame.Screen(p));
                await CentreOn(site.Offset(new Vector2(where.x,where.z)),ppt*Math.Min(ppm,nav.StreetClose-.15f));
                await Frames(16);
                if(!demo.InStreets || v.Site?.Key!=site.Key)return false;
                Step();
                return v.SquareObjects.Any(x=>x.Id==target.Id && x.Kind==target.Kind);
            }
            int merchant=0,terrace=0,jet=0,clothes=0,fold=0,sign=0,flocks=0,picks=0,flightPixels=0;
            bool checkedBirds=false;
            async Task Street(string file,LivingCitySurface.SquareObject[] inventory,uint selector=0)
            {
                var focus=inventory.Where(p=>selector==0 || p.Id==selector).ToArray();
                if(focus.Length==0)return;
                var use=focus[0].Kind;
                foreach(var p in focus.Take(4))
                {
                    if(!await Look(p,62))continue;
                    for(int i=0;i<8;i++)Step();
                    bool actor=v.PlazaNearActor(p.Point,out var who,out bool picked);
                    if(picked)picks++;
                    Shot(file);
                    Report($"PLAZA SHOT {file}, id={p.Id}, current={who??"-"}, active={v.MarketServing}, merchants & guests={v.PatronsDrawn}, first={v.PlazaMerchant}, jets={v.PlazaJets}, laundry={v.HangingLaundry}, models={v.SquareMeshCount}, batches={v.Batches}");
                    if(use==PlazaPart.CornerSign)sign++;
                    if(use==PlazaPart.Market || use==PlazaPart.Patio)
                    {
                        if(actor && picked)
                        {
                            if(use==PlazaPart.Market)merchant++;
                            else terrace++;
                        }
                        else if(p.Id!=focus.Take(4).Last().Id)continue;
                    }
                    if(use==PlazaPart.Canvas || use==PlazaPart.Market || use==PlazaPart.Patio)
                    {
                        v.InteriorMinuteOverride=156;
                        Step();
                        Check(v.SquareObjects.Any(h=>h.Kind==use && h.Id==p.Id && h.Open<.001f),"stall stayed open");
                        Check(v.MarketServing==0 && v.PatronsDrawn==0,"out-of-hours patrons");
                        Shot(file+"-shut");
                        v.InteriorMinuteOverride=720;
                        Step();
                        Check(v.SquareObjects.Any(h=>h.Kind==use && h.Id==p.Id && h.Open>.998f),"morning reopening");
                        fold++;
                    }
                    if(use==PlazaPart.Rail || use==PlazaPart.Fountain)
                    {
                        if(use==PlazaPart.Rail)
                        {
                            Check(v.HangingLaundry>0,"dry laundry missing");
                            v.ProbeWind=-v.ProbeWind;
                            for(int i=0;i<7;i++)Step();
                            Shot(file+"-wind");
                            v.Column(new Color(1,.4f,0,.88f));
                            await Wait(()=>v.Moisture.x>.81f,"plaza rain",15);
                            for(int i=0;i<18;i++)Step(.16f);
                            Check(v.HangingLaundry==0 && v.SquareClock.Canopy==0 && v.PatronsDrawn==0,
                                "active storm left washing and seated patrons");
                            Shot(file+"-rain");
                            v.Column(Color.clear);
                            await Wait(()=>v.Moisture.x<.015f,"plaza drying",15);
                            for(int i=0;i<34;i++)Step(.16f);
                            Check(v.HangingLaundry==0,"wet clothes rehung before dry interval");
                            for(int i=0;i<82;i++)Step(.16f);
                            Check(v.HangingLaundry>0,"dry laundry did not return");
                            v.ProbeAdvanceFilm(28);
                            clothes++;
                        }
                        else
                        {
                            Check(v.PlazaJets>0,"fountain is dry");
                            jet++;
                        }
                        v.ProbeHeat=-7;v.ProbeSnow=.82f;
                        for(int i=0;i<15;i++)Step(.16f);
                        Check(v.HangingLaundry==0 && v.PlazaJets==0 && v.SquareClock.Frozen,"snow left laundry or running jets");
                        Shot(file+"-freeze");
                        v.ProbeHeat=19;v.ProbeSnow=0;
                        for(int i=0;i<72;i++)Step(.16f);
                        Check(v.SquareClock.Fountain==1 && v.SquareClock.Canopy==1 && v.SquareClock.Laundry==1,"did not dry and thaw");
                    }
                    if(!checkedBirds && use is PlazaPart.Market or PlazaPart.Fountain or PlazaPart.Patio)
                    {
                        int old=v.FlockStartles;
                        float min=float.PositiveInfinity;
                        for(int i=0;i<228;i++)
                        {
                            Step(.118f);
                            min=Math.Min(min,v.FlockDistance);
                            if(v.FlockStartles==old || v.PigeonsFlying<=0)continue;
                            var aim=v.FeedingSquare;
                            Report($"FLOCK encounter {file}: dist={min:F2}m, launches={v.FlockStartles-old}, slot={v.FlockObserver}, feeding area={aim}");
                            for(int n=0;n<10;n++)Step(.084f);
                            Shot(file+"-flight");
                            Check(v.PigeonsFlying>0,"no bank after takeoff");
                            Report($"FLOCK airborne {v.PigeonsFlying}, unobstructed={v.BirdsInFront}");
                            checkedBirds=true;
                            flocks++;
                            break;
                        }
                        if(!checkedBirds)Report($"FLOCK survey {file}: nearest={min:F2}m, birds={v.PigeonsDrawn}");
                    }
                    break;
                }
            }
            async Task CaptureFlock(string label,LivingCitySurface.SquareObject[] inventory)
            {
                // A fountain can be on the far side of a three-storey building.
                // Select a real visible approach, never turn off occluding houses.
                foreach(var target in inventory.Where(p=>p.Kind==PlazaPart.Fountain || p.Kind==PlazaPart.Market).Take(5))
                {
                    if(!await Look(target,41))continue;
                    int best=0;
                    for(int i=0;i<123 && best<3;i++)
                    {
                        Step(.13f);
                        if(v.PigeonsFlying<2)continue;
                        int clear=v.BirdsInFront;
                        if(clear<=best)continue;
                        best=clear;
                        if(best<2)continue;
                        Shot(label+"flock");
                        Report($"FLOCK visible figures={clear} airborne={v.PigeonsFlying} distance={v.FlockDistance:F2}m city={site.Key}");
                        flightPixels=Math.Max(flightPixels,clear);
                    }
                    if(flightPixels>=3)return;
                }
            }
            try
            {
                foreach(var entry in new[]{(5,5),(68,5),(5,2)})
                {
                    (int key,int era)=entry;
                    await Enter(key,era);
                    var inventory=v.SquareObjects.OrderByDescending(s=>v.PlazaVisibility(s))
                        .ThenBy(s=>s.Point.sqrMagnitude).ToArray();
                    LivingCitySurface.SquareObject[] Find(PlazaPart kind)=>inventory.Where(p=>p.Kind==kind)
                        .ToArray();
                    string label="plaza-"+key+"-E"+era+"-";
                    Shot(label+"district");
                    if(sign==0)await Street(label+"corner",Find(PlazaPart.CornerSign));
                    if(clothes==0)await Street(label+"wash",Find(PlazaPart.Rail));
                    if(fold==0)await Street(label+"awning",Find(PlazaPart.Canvas));
                    if(merchant==0 || era==2)await Street(label+"market",Find(PlazaPart.Market));
                    if(terrace==0 || era==2)await Street(label+"cafe",Find(PlazaPart.Patio));
                    if(jet==0 || !checkedBirds || key==68)await Street(label+"fountain",Find(PlazaPart.Fountain));
                    if(flightPixels<3)await CaptureFlock(label,inventory);
                }
                Report($"PLAZA TOTAL clicks={picks} flight sightlines={flightPixels} market staffed={merchant} patio staffed={terrace} jets={jet} clothes={clothes} folds={fold} junction={sign} flocks={flocks}");
                Check(merchant>0 && terrace>0 && picks>=2,"no pickable serving staff and patrons on real streets");
                Check(jet>0 && clothes>0 && fold>0 && sign>0 && flocks>0 && flightPixels>0,"missing street visuals");
            }
            finally{Clear();CityMapLayer.PreviewEra=previous;}
        }
    }
}
#endif
