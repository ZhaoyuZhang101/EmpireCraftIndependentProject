#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using EC = EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Isolated work payloads, no campaign ledger, view or native agents.
        // The last 1/8 second of a staffed shift survives withdrawal and reload.
        internal static string ValidateBuildingCrew()
        {
            var failed=new List<string>();
            void Test(bool ok,string label){if(!ok)failed.Add(label);}
            TownSettlement Fresh(bool rural=false)=>new("工班",Vector2.zero,false,rural,53);
            var empty=Fresh(true);
            empty.AdvanceDevelopment(8,0);
            Test(empty.Current.Done==0 && CrewSize(true,0)==0,"empty village advanced "+empty.Current.Done);
            Test(CrewSize(true,1)==1 && CrewSize(true,2)==2 && CrewSize(true,12)==3,"village overstaffing");
            empty.AdvanceDevelopment(2,1);
            Test(empty.Current.Done==1,"first household failed to start a farmstead");
            empty.AdvanceDevelopment(200,0);
            Test(empty.Current.Done==1,"farmstead completed without a household");
            empty.AdvanceDevelopment(2,2);
            Test(empty.Current.Done==2,"returning households failed to resume the farmstead");
            Test(Fresh().ConstructionShift(85)==1 && Fresh().ConstructionShift(120)==2 &&
                 Fresh().ConstructionShift(5000)==3,"unvisited towns lost their regular crew");
            if(failed.Count!=0)throw new InvalidOperationException(string.Join(", ",failed));
            return "BUILDER zero-pop=0 village cap=0/1/2/3";
        }

        internal static string ValidateOnSiteCrew()
        {
            var failed=new List<string>();
            void Test(bool ok,string label){if(!ok)failed.Add(label);}
            var live=new TownSettlement("工人",Vector2.zero,false);
            var site=live.Current;
            var hand=new Resident("白","木匠",27,0,Door(site,0))
                {Health=0,Task=Activity.Build,Remaining=2,Destination=live.Completed};
            live.People=live.roster=new[]{hand};
            Test(live.BuildersAtSite==0,"unfit citizen booked at the door");
            live.Tick(.125f,.5,1);
            Test(site.Done==0 && !hand.Working,"unfit builder did work at noon");
            hand.Health=100;
            hand.Task=Activity.Build;
            hand.Remaining=2;
            live.Tick(.125f,.5,1);
            Test(site.Done==.125f*BuildingWorkPerSecond && live.BuildersAtSite==1,"recovered builder could not work");
            float dawn=site.Done;
            live.Tick(.125f,.99,-1);
            Test(site.Done==dawn && live.BuildersAtSite==0,"night watch credited construction");
            if(failed.Count!=0)throw new InvalidOperationException(string.Join(", ",failed));
            return $"BUILDER unfit=0 night=0 resumed={dawn:F5}";
        }

        // The small legacy plots remain in use while a permanent survey is
        // unavailable. Their work and grain must be tied to the local crew.
        internal static string ValidateFieldCrew()
        {
            var map=new WorldData(64,32,"farmer shifts",TerrainPreset.Continents);
            int tile=map.Index(32,16);
            for(int i=0;i<map.Count;i++)
            {
                map.DrainOrder[i]=i;
                map.Biomes[i]=Biome.Grassland;
                map.Climates[i]=Koppen.Cfb;
                map.Elevation[i]=map.WaterLevel[i]=100;
            }
            if(!EC.SettlementGround.TryFooting(map,tile,true,out var ground))
                throw new InvalidOperationException("no farm ground");
            var rural=new EC.RuralSettlement{id=7,trade=EC.LivelihoodSystem.Farm,trade_manual=true};
            var parent=new EC.City{Id=3,Tile=tile,Population=3};
            var site=new TownSite(-7,tile,"田庄","农户",true,1,ground,parent,rural:rural);
            TownSettlement Restore(byte[] bytes)
            {
                var town=new TownSettlement(site.Name,Vector2.zero,true,true,site.Key);
                town.BindWorksite(map,site,2,parent.Id);
                if(bytes!=null)town.RestoreWork(bytes);
                return town;
            }
            var farm=Restore(null);
            farm.roster=new[]
            {
                new Resident("罗","农户",36,0){Health=0},
                new Resident("梁","商贩",17,1),
                new Resident("宋","居民",65,2)
            };
            int key=EC.OverlandEconomyDirector.StockIdForSite(site.Key,true);
            var stock=FlatHarvestResources.Of(map).CityStock(key);
            farm.AdvanceBackgroundFields(0,48);
            if(stock.Grain!=0 || farm.Beds.Any(b=>b.Sown))
                throw new InvalidOperationException("absent farmers produced "+stock.Grain+" grain");
            farm.roster[0].Health=60;
            farm.AdvanceBackgroundFields(48,54);
            if(stock.Grain!=0 || farm.Beds.Count(b=>b.Sown)!=1)
                throw new InvalidOperationException("one field hand must sow exactly one bed");
            farm.roster[0].Health=0;
            farm=Restore(farm.CaptureWork());
            farm.AdvanceBackgroundFields(54,96);
            if(stock.Grain!=0 || farm.Beds.Count(b=>b.Sown)!=1)
                throw new InvalidOperationException("mature grain credited before the farmer returned");
            farm.roster[0].Health=60;
            farm.AdvanceBackgroundFields(96,102);
            if(stock.Grain!=7 || farm.Beds.Any(b=>b.Sown))
                throw new InvalidOperationException("one reoccupied bed paid "+stock.Grain);
            // A new census can repopulate an existing permanent survey while
            // the player is elsewhere. No camera bind or resurvey may be needed.
            FlatTerrainAnalysis.Build(map,default,false);
            var seat=new TownSite(parent.Id,tile,"农场","农户",false,1,ground,parent);
            var fields=new TownSettlement(seat.Name,Vector2.zero,true,false,seat.Key);
            fields.BindWorksite(map,seat,2,parent.Id);
            var layout=new CityLayout();
            layout.Lots.Add(new CityLot{Zone=CityZone.Field,
                Outline=CityGeometry.Quad(default,CityPoint.FromAngle(.3),6,5).ToList()});
            var survey=new CityFarm(new FarmChart(seat.Location.Longitude,seat.Location.Latitude,seat.Scale),
                new CityPoint(-12,12),layout);
            parent.Population=0;
            fields.RegisterFarm(survey,false);
            var plot=survey.Plots[0];
            double slice=.5;
            fields.FieldShift(.5,.5,1,ref slice);
            if(plot.Worker!=-1 || fields.roster.Length!=0)throw new InvalidOperationException("unoccupied survey hired a farmer");
            parent.Population=1;
            fields.FieldShift(.5,.5,1,ref slice);
            if(plot.Worker!=0 || plot.Elapsed!=.5 || fields.roster.Length!=1 || fields.FarmResident(0)!=fields.roster[0])
                throw new InvalidOperationException("a resettled field waited for a new survey");
            parent.Population=0;
            fields.FieldShift(.5,.5,1,ref slice);
            if(plot.Elapsed!=.5 || fields.FarmResident(0)!=null)
                throw new InvalidOperationException("abandoned survey advanced its job");
            parent.Population=1;
            fields.FieldShift(.5,.5,1,ref slice);
            if(plot.Elapsed!=1 || fields.People.Length!=0 || fields.FarmResident(0)!=fields.roster[0])
                throw new InvalidOperationException("returning farmer did not resume the original trip");
            fields.RegisterFarm(null,false);
            return "FIELD vacant=0 returned=1 reload=1 delivered=7 survey=0/0.5/0.5/1";
        }

        internal static string ValidateMealCrew()
        {
            // A four-minute stoppage before breakfast moves both the first
            // bell and the end of the shift away from a quarter-hour mark.
            var map=new WorldData(64,32,"meal shifts",TerrainPreset.Continents);
            var city=new EC.City{Id=MaxCrew,Tile=32,Population=5000,World=new EC.EmpireWorld(map,17)};
            var site=new TownSite(city.Id,city.Tile,"灶房","粮仓",false,1,default,city);
            var stock=FlatHarvestResources.Of(map).CityStock(city.Id);
            stock.Grain=56;stock.Fish=25;
            TownSettlement NewTown(byte[] saved=null)
            {
                var t=new TownSettlement(site.Name,Vector2.zero,true,false,site.Key);
                if(saved!=null)t.RestoreWork(saved);else t.ResetBuildings(t.Lots.Length);
                t.Site=site;t.WorkWorld=map;t.CityId=city.Id;t.RealmId=2;
                return t;
            }
            var town=NewTown();
            for(int i=0;i<TownCrowdPopulation.Capacity;i++)
                town.RegisterStreetResident(MaxCrew+i,"居民"+i,21+i%40,i%2==0).Nutrition=65;
            var today=town.StreetRecord(MaxCrew);
            var tomorrow=town.StreetRecord(MaxCrew+31);
            void Shift(int start,int end)
            {
                double from=(start+.125)/1440d,day=(end+.125)/1440d;
                town.DevelopmentDay=day;
                bool changed=town.ProvisionMeals(from,day);
                town.ServeMeals(from,day,changed);
            }
            void Served(StreetPerson p,bool received)
            {
                double hour=town.LocalHour(town.DevelopmentDay);
                int due=AfterMeals(p.Id,p.Nutrition,hour)+(received?6:0);
                if(p.Satiety!=due || p.Satiety!=town.HouseholdMeal(p.Id,p.Nutrition,hour))
                    throw new InvalidOperationException($"meal due at {town.Provision.Through}, id={p.Id}: {p.Satiety}/{due}");
            }
            Shift(0,449);
            town.districtHealth=0;
            Shift(449,453);
            if(town.Provision?.Worked!=119 || town.Provision.ServedToday!=0 || !town.ProvisionPaused)
                throw new InvalidOperationException("kitchen progressed without a crew");
            town.districtHealth=100;
            Shift(453,454);
            Served(today,true);Served(tomorrow,false);
            if(today.Satiety!=70)throw new InvalidOperationException("late serving missed the hunger meter");
            Shift(454,1441);
            if(town.Provision?.Worked!=776 || town.Provision.ServedToday!=0)
                throw new InvalidOperationException("unserved meals did not carry over at midnight");
            var midnight=town.CaptureWork();
            town=NewTown(midnight);
            today=town.StreetRecord(MaxCrew);tomorrow=town.StreetRecord(MaxCrew+31);
            Shift(1441,1773);
            Served(today,false);Served(tomorrow,false);
            Shift(1773,1774);
            Served(today,false);Served(tomorrow,true);
            var split=town.CaptureWork();
            town=NewTown(midnight);
            Shift(1441,1774);
            if(!split.SequenceEqual(town.CaptureWork()))
                throw new InvalidOperationException("quarter-hour batching changed a household receipt");
            foreach(var p in town.streetRegister)
                Served(p,p.Id>=MaxCrew+31 && p.Id<MaxCrew+31+town.Provision.ServedToday);
            if(!town.Provision.Complete || town.Provision.ServedToday<=0 || stock.Grain!=48 || stock.Fish!=9)
                throw new InvalidOperationException("interrupted order lost a meal or issued another invoice");
            return $"MEALS pause=4 first=454 resume=1774 people={town.streetRegister.Length} carry={town.Provision.ServedToday} withdrawals=1";
        }

        internal static string ValidateOffscreenCrew()
        {
            var failed=new List<string>();
            void Test(bool ok,string label){if(!ok)failed.Add(label);}
            TownSettlement Fresh()=>new("工班",Vector2.zero,false,false,53);
            var away=Fresh();
            away.AdvanceDevelopment(.125,4);
            away.roster=new[]
            {
                new Resident("王","巡夜",33,0){GuardRole=TownGuardRole.Infantry},
                new Resident("宋","工匠",28,1){Health=0},
                new Resident("刘","学徒",16,2),
                new Resident("何","居民",69,3)
            };
            var before=away.CaptureWork();
            Test(away.ConstructionShift(4)==0 && away.RecoveryHands(4)==0,"unavailable citizen borrowed by another shift");
            away.AdvanceDevelopment(5,4);
            Test(before.SequenceEqual(away.CaptureWork()),"leaving street hired absent workers");
            var saved=away.CaptureWork();
            var resumed=Fresh(); resumed.RestoreWork(saved);
            Test(resumed.CaptureWork().SequenceEqual(saved) && resumed.People.Length==0,"crew save failed");
            resumed.AdvanceDevelopment(4,4);
            Test(resumed.CaptureWork().SequenceEqual(saved),"reload hired absent workers");
            resumed.roster[1].Health=100;
            resumed.AdvanceDevelopment(.125,4);
            Test(resumed.ConstructionShift(4)==1 && resumed.Current.Done==.15625f,
                "one adult failed to resume fractional work");
            var journal=resumed.CaptureWork();
            var split=Fresh(); split.RestoreWork(journal);
            const double start=.68,end=2.433, seconds=3.7;
            resumed.AdvanceDevelopment(DaylightDays(start,end,0,0)*seconds,4);
            for(int i=0;i<311;i++)
            {
                split.AdvanceDevelopment(DaylightDays(start+(end-start)*i/311,start+(end-start)*(i+1)/311,0,0)*seconds,4);
                if(i==107 || i==204)
                {
                    var reload=Fresh();
                    reload.RestoreWork(split.CaptureWork());
                    split=reload;
                }
            }
            Test(resumed.Current.Done==split.Current.Done && resumed.Completed==split.Completed &&
                 resumed.Current.Done>.15625f && Math.Abs(resumed.pendingWorkSeconds-split.pendingWorkSeconds)<1e-9,
                 "work skipped or duplicated after sunset and reload");
            if(failed.Count!=0)throw new InvalidOperationException(string.Join(", ",failed));
            return $"BUILDER parked=0 split=311 reloads=4 work={split.Current.Done:F5}";
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal bool PendingRepairVisit=>repairVisit!=null;
        internal TownSite NextUndamagedTown(int exclude)=>byKey.Values.First(t=>!t.Village &&
            t.Key!=exclude && states.TryGetValue(t.Key,out var s) && s.Recovery?.HasLoss!=true);

        internal (int matched,int absent) InspectTownWarehouses()
        {
            if(!FlatHarvestResources.TryGetExisting(empire.Map,out var store))return (-1,-1);
            int before=store.Cities.Count,matched=0,absent=0;
            foreach(var t in byKey.Values)
            {
                int key=EC.OverlandEconomyDirector.StockIdForSite(t.Key,t.Village);
                if(store.Cities.TryGetValue(key,out var existing))matched++;
                else absent++;
                if(DisplayStock(t)!=(existing??emptyStockDisplay))return (-1,-1);
            }
            return before==store.Cities.Count ? (matched,absent) : (-1,-1);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal int RuinBearings()=>ruins.Values.Aggregate(0,(mask,lot)=>mask|(lot.Mirrored?1:2));
        internal (bool Court,bool Bridge) PortalWorks(CityStreetWallPlan.Portal gate) =>
            surveyedGates.TryGetValue(gate.Centre,out var p) ? (p.Court,p.Bridge) : default;
        internal float StreetHeightAtPortal(CityStreetWallPlan.Portal gate)
        {
            if(!surveyedGates.TryGetValue(gate.Centre,out var p) || !p.Bridge)return -1;
            var point=gate.Centre+gate.Outside*(p.DeckStart+3.1f);
            return GateDeck(point,.056f);
        }
        internal bool CanalSample(out CityPoint point)
        {
            point=default;
            if(!CanalReady || ditch.Banks.Count==0)return false;
            foreach(var bank in ditch.Banks)
            {
                if(bank.Reach(.5)!=1 || bank.Start!=(bank.Reach(0)<.2) || bank.End!=(bank.Reach(1)<.2))
                    throw new InvalidOperationException("canal taper crosses the drain or a shared bank joint");
                for(int i=0;i<=12;i++)
                {
                    double u=i/12d;
                    double surveyed=CityPoint.Distance(bank.At(u,0),bank.At(u,1));
                    double wet=CityPoint.Distance(bank.Shore(u,0),bank.Shore(u,1));
                    if(wet>surveyed+.0001 || wet<surveyed*.145)
                        throw new InvalidOperationException("canal terminal outside the reserved bank strip");
                }
            }
            var sample=ditch.Banks.OrderByDescending(b=>b.Drain).ThenByDescending(b=>!b.Start && !b.End)
                .ThenBy(b=>b.Span.Outside.Y).First();
            point=sample.At(.5,.5);
            return true;
        }
        internal bool LampVisit(out Vector3 pole,out double service)
        {
            pole=default;service=0;
            foreach(var lamp in visibleLights.OrderBy(l=>(l.Pole-frame.Centre).sqrMagnitude))
            {
                if(lamp.Style!=1)continue;
                pole=lamp.Pole;
                service=DayNightPatrolLighting.ServiceHour(lamp.Circuit,lamp.Station);
                return true;
            }
            return false;
        }
        internal bool CurrentServiceCovers(Vector2 point)=>transit!=null && transit.Near(new Vector3(point.x,0,point.y));
        internal bool TransitSurveyComplete=>transit?.Ready==true;
        internal string NightSurveyReport()
        {
            var access=site==null ? null : Roads?.StreetMaps?.Access(site.Key);
            return $"site={site?.Key} pop={site?.Population} era={plan?.Era} ppm={frame.PixelsPerMetre:F2} centre={frame.Centre} "+
                $"paved={Paved} walks={ownWalks?.Count} graph={access?.HasStreets} closure={Town?.UnderSiegeBlockade} "+
                $"lanesReady={laneSurvey?.Complete} tourReady={transit?.Ready} lampsReady={LampSurveyReady} fittings={LampFittings} {ReportBuses()}";
        }
        internal string RepairTestReport()
        {
            var key=RepairTarget;
            BuildingShift reserved=null;
            bool found=key!=null && construction.TryGetValue(key,out reserved);
            bool dry=reserved!=null && Town.IsUrbanDrySegment(reserved.Carpenter,reserved.Carpenter);
            int eligible=residents.Count(r=>r.Record==null && r.AgeClass==0 && r.Age>=18 && r.Age<=64 &&
                !r.AtCourt && r.Companion==null && r!=RoomResident && r.RainGearPref.HandsFree);
            return $"ready={routes?.Ready} routes={RoutedPaths} searches={RouteSearches} registered={ResidentCount} eligible={eligible} "+
                $"staffed={StaffingRepair()} cached={found} station={reserved!=null} deck={reserved?.Deck} dryTile={dry} "+
                $"visible={BuildersDrawn} ceiling={actors?.Limit} ppm={frame.PixelsPerMetre:F2}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        sealed class WatchTestPlain : ICityTerrain
        {
            public bool IsWater(double x,double z)=>false;
            public bool IsSteep(double x,double z)=>false;
        }

        static void CheckSmallGateLoss()
        {
            int tiny=0;
            foreach(int span in new[]{9,11,16,19,21,25,33,44})
            foreach(byte era in new byte[]{0,2,3})
            {
                var chart=new CitySite{Centre=new CityPoint(0,0),Seed=544,HalfExtent=175,Terrain=new WatchTestPlain()};
                var city=new CityGrowth(chart);
                var wall=new CityWall{Era=era,Outline=new List<CityPoint>{
                    new(-span,-span),new(span,-span),new(span,span),new(-span,span)}};
                wall.Gates.Add(new CityPoint(0,-span));
                city.Walls.Add(wall);
                var ring=CityStreetWallPlan.Build(city).First();
                foreach(var gate in ring.Portals)
                {
                    if(ring.HitSpan(gate.Section).Length>0)continue;
                    var work=new CityWatchDamageSite(ring,gate.Section);
                    Check(work.Portal && work.Centre.Equals(gate.Centre) && work.Length==gate.Width &&
                        CityPoint.Distance(work.Bench,gate.Centre)>gate.Width*.41 && work.WorkWidth<=2.5,
                        "missing gate repair site or workbench in the opening");
                    ++tiny;
                }
            }
            Check(tiny>0,"tiny stockade sample did not exercise a gate-only sector");
            Report($"Tiny enclosure gate-only repair sites={tiny}");
        }

        static void CheckWatchCalendar()
        {
            CheckSmallGateLoss();
            for(int i=0;i<=1200;i++)
            {
                float work=i/1200f;
                var s=LivingCitySurface.JoineryShift(6,work,true);
                var parked=LivingCitySurface.JoineryShift(6,work,false);
                int remaining=6-Mathf.FloorToInt(6*Mathf.Clamp01(work/.85f));
                Check(s.Inbound==5 && s.Shipped>=0 && s.Shipped<=s.Made && s.Made<=s.Used &&
                    s.Used<=s.Inbound && s.Left+s.Awaiting+s.Used-s.Made==5-s.Shipped &&
                    remaining>=5-s.Shipped && s.Open==(work<.6f) &&
                    s.Producing==(s.Open && s.Used>s.Made) && !parked.Open && !parked.Producing &&
                    s.Used==parked.Used && s.Made==parked.Made && s.Shipped==parked.Shipped,
                    "paid panel inventory, dispatch or stoppage at "+i);
            }
            Report("Joinery receipts and pauses checked at 1201 stages of the same paid timber order");
            float left=1;
            for(int damage=3;damage>=1;damage--)
            for(int i=0;i<=200;i++)
            {
                float debris=LivingCitySurface.DebrisLevel(damage,i/200f);
                Check(debris>=0 && debris<=left && (i!=0 || left==debris),"debris reappeared on stage change");
                left=debris;
            }
            Check(left==0,"debris remains after final clearing");
            float lastHeap=1;
            for(int i=0;i<=500;i++)
            {
                float next=LivingCitySurface.SpoilRemaining(i/500f);
                Check(next>=0 && next<=lastHeap && (i>20 || next==1),"wall rubble rose during paid clearance");
                lastHeap=next;
            }
            Check(lastHeap==0,"wall rubble remained at completion");
            int samples=0;
            foreach (double longitude in new[]{ -Math.PI,-2.25,0,1.35,Math.PI })
            for (int minute=0;minute<1440;minute++)
            {
                double day=861+minute/1440d-longitude/(2*Math.PI);
                double local=FortificationGateController.Hour(day,longitude);
                float progress=FortificationGateController.Schedule(local);
                float expected=Mathf.Clamp01(Mathf.Min((minute-330)/30f,(1200-minute)/60f));
                Check(Mathf.Abs(progress-expected)<.00001f,"gate calendar drifts at "+minute+" "+longitude);
                var motion=FortificationGateController.Sample(progress);
                Check(!motion.CanCross || motion.Bridges>.999f && motion.Leaves>.999f && motion.Grille>.999f,
                    "gate admitted pedestrians before all stages cleared");
                ++samples;
            }
            Check(FortificationGateController.Target(.45f,false,true,true)==0 &&
                FortificationGateController.Target(.45f,true,false,false)==0 &&
                FortificationGateController.Target(0,false,false,false)==1,"alarm/manual order precedence");
            Check(FortificationGateController.CrossedDawn(1.91,4.28) &&
                !FortificationGateController.CrossedDawn(2.91,3.19),"overnight pass lifetime");
            for(int step=1;step<=29;step++)
            {
                int bells=0;
                float before=0;
                for(int minute=0;minute<1440;minute+=step)
                {
                    float progress=FortificationGateController.Schedule(minute/60d);
                    if(FortificationGateController.DepartedStop(before,progress))bells++;
                    before=progress;
                }
                Check(bells==2,"opening or closing bell was missed or repeated");
            }
            double service=DayNightPatrolLighting.ServiceHour(7,0);
            Check(!DayNightPatrolLighting.Lit(1,service-.01,true,7,0) &&
                DayNightPatrolLighting.Lit(1,service+.01,true,7,0) &&
                !DayNightPatrolLighting.Lit(1,service+.01,true,7,1) &&
                DayNightPatrolLighting.Lit(1,service+1.7,true,7,1),"gas lamps switched simultaneously");
            Report($"Watch calendar checked {samples} minute/longitude pairs and timed lamp service");
        }

        // Only the disposable, paused playscene receives these accounts.
        // Give the asynchronous street graph real frames to submit its residents.
        static async Task CheckRecoverySite(LivingCitySurface layer,int section,float angle)
        {
            var city=site.City;
            var ext=EC.CityExtension.GetOrCreate(city);
            var posts=ext.town_wall_posts;
            var stock=FlatHarvestResources.Of(city.World.Map);
            bool oldLocal=stock.Cities.TryGetValue(city.Id,out var local);
            bool oldRealm=stock.Realms.TryGetValue(city.Realm.Id,out var realm);
            var camp=stock.Camp;
            int wood=camp.Wood,stone=camp.Stone,grain=camp.Grain;
            var post=new EC.CityExtension.TownWallPost
            {
                site_key=site.Key,tier=2,standing_rings_mask=1,damage=3UL<<(2*section)
            };
            double Work(double seconds,int crew,bool alarm=false) =>
                EC.TownWallDefense.AdvanceRecovery(city,site.Key,site.Tile,seconds,crew,alarm);
            void Draw() => layer.Tick(nav,demo.CityMaps,site,angle,.1f,layer.Town,.1f);
            var plan=layer.Plan;
            byte[] Map(CityPoint at,CitySiegeMarks marks,string label,bool detail=true)
            {
                const int size=384;
                var chart=CityMapRaster.Render(plan.City,plan.Layout,size,detail?32:180,detail,marks,windowCentre:at);
                if(label==null)return chart;
                var t=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
                try
                {
                    t.LoadRawTextureData(chart);
                    t.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,"watch-map-"+label+".png"),t.EncodeToPNG());
                }
                finally { UnityEngine.Object.Destroy(t); }
                return chart;
            }
            int Differ(byte[] a,byte[] b)
            {
                int different=0;
                for(int i=0;i<a.Length;i+=4)
                    if(a[i]!=b[i] || a[i+1]!=b[i+1] || a[i+2]!=b[i+2] || a[i+3]!=b[i+3])++different;
                return different;
            }
            async Task Published(CitySiegeMarks snapshot)
            {
                long key=snapshot?.Signature??0;
                await Wait(()=>demo.CityMaps.ShownSiege(site.Key)==key,"damage map publication "+key,18);
                Check(layer.Plan==plan,"repair repainted a different street plan");
            }
            try
            {
                ext.town_wall_posts=new Dictionary<int,EC.CityExtension.TownWallPost>{{site.Tile,post}};
                var pantry=stock.Cities[city.Id]=new HarvestStockpile();
                var regional=stock.Realms[city.Realm.Id]=new HarvestStockpile();
                Check(Work(4,2)==0 && post.recovery?.State==EC.TownRepairState.ShortStock,"depleted stores still repaired damage");
                var job=post.recovery;
                Draw();
                Report($"Unfunded district section={section} visible ruins={layer.RuinsDrawn} work={layer.RecoveryLine}");
                Check(layer.RuinsDrawn<2 || layer.RuinBearings()==3,"adjacent houses retained the same broken wing");
                Check(job.Order.District && layer.RuinsDrawn>0 && layer.RepairFrames==0 &&
                    layer.RepairStock==0 && layer.RepairLift==0 && layer.RepairCourses==0,
                    "missing unfunded ruins or phantom scaffolding or supplies");
                Shot("watch-06-unfunded");
                // Keep the old-save adoption path above, then exercise the
                // public recovery clock on a live incident on that same lot.
                var recordLoss=typeof(EC.TownWallDefense).GetMethod("RecordLoss",
                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                int fire0=layer.VisibleFires, smoke0=layer.SmokePlumes;
                void Ignite()=>recordLoss.Invoke(null,new object[] { post,section });
                void Age(double seconds)
                {
                    Check(EC.TownWallDefense.AdvanceRecovery(city,site.Key,site.Tile,0,0,false,seconds)==0,
                        "unfunded ageing applied work");
                    Draw();
                }
                Ignite();
                Draw();
                int hot=layer.VisibleFires-fire0, activeSmoke=layer.SmokePlumes-smoke0;
                Check(hot>0 && activeSmoke>0 && job.EmergencySite>0,"missing live parcel fire");
                Shot("watch-06b-live");
                Age(EC.TownReconstruction.FireDuration+.1);
                int cold=layer.SmokePlumes-smoke0;
                Check(layer.VisibleFires==fire0 && cold>0 && job.EmergencySite==0,"missing smoke-only stage");
                Shot("watch-06c-smoke");
                Age(EC.TownReconstruction.SmokeDuration-EC.TownReconstruction.FireDuration);
                Check(layer.SmokePlumes==smoke0 && layer.VisibleFires==fire0 && !job.Funded && job.Labour==0,
                    "expired incident still smoking or repaired for free");
                Report($"Live incident fires={hot} smoke={activeSmoke} residual={cold} expired={layer.SmokePlumes-smoke0}");
                Ignite();
                Draw();
                var unpaid=demo.SiegeMarks(site);
                Check(unpaid?.Reconstruction?.Funded==false && layer.RepairTarget!=null,"missing damage survey");
                var parcel=layer.RepairTarget.Centre;
                var intact=Map(parcel,null,null);
                var ruined=Map(parcel,unpaid,"01-ruins");
                var wallOnly=new CitySiegeMarks { Damage=unpaid.Damage, FallenWalls=unpaid.FallenWalls,
                    Remaining=unpaid.Remaining, UnderAttack=unpaid.UnderAttack };
                int closeLost=Differ(ruined,Map(parcel,wallOnly,null));
                int farLost=Differ(Map(parcel,unpaid,null,false),Map(parcel,wallOnly,null,false));
                Check(closeLost>10 && farLost>0,"ruins missing from close or distant sheets");
                foreach(var pile in new[]{camp,regional,pantry}) pile.Wood=pile.Stone=pile.Grain=500;
                Check(Work(10,0)==0 && Work(10,3,true)==0 && !job.Funded && pantry.Wood==500,"idle workers consumed material");
                Check(Work(1,2)==1 && job.Work>0 && job.Workers>0 && job.Funded &&
                    pantry.Wood==500-job.SpentWood && camp.Stone==500-job.SpentStone &&
                    regional.Grain==500-job.SpentGrain,"repair did not reserve the same invoice in all three ledgers");
                Draw();
                Check(layer.RepairFrames>0 && layer.RepairTarget!=null,"no scaffolding at funded homes");
                var focus=layer.RepairTarget.Centre;
                var first=demo.SiegeMarks(site);
                var stocked=Map(focus,first,"02-timber");
                Check(first.Signature!=unpaid.Signature && first.Reconstruction.Courses==0 &&
                    focus.Equals(parcel) && Differ(ruined,stocked)>5,"funded scaffold not on the ruined home");
                float ppm=angle/site.Scale;
                var ui=app.GetComponentInChildren<UIDocument>().rootVisualElement;
                Button visit=null;
                await Wait(()=>(visit??=ui.Q<Button>("townVisitReconstruction"))!=null && visit.resolvedStyle.display!=DisplayStyle.None &&
                    visit.worldBound.width>20,"visible reconstruction control",12);
                Press(visit);
                await Frames(20);
                var landed=site.LocalMetres(nav.ChartCentre);
                double error=CityPoint.Distance(focus,new CityPoint(landed.x,landed.y));
                Report($"Reconstruction pointer error={error:F3}m scale={layer.Frame.PixelsPerMetre:F2}");
                Check(error<1.5 && layer.Frame.PixelsPerMetre>=12,"work order did not locate the funded site");
                await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)),ppm*30);
                await Frames(100);
                await Published(first);
                var heldAccess=demo.CityMaps.Access(site.Key);
                Draw();
                var centre=layer.Frame.Screen(new Vector3((float)focus.X,.3f,(float)focus.Y));
                Check(layer.RecoveryAt(centre,out var repairTip) && repairTip.Contains("施工") &&
                    !layer.RoomAt(centre,out _),"destroyed home offers a working interior or lacks its repair label");
                Check(job.FireContained && repairTip.Contains("余烟") && !repairTip.Contains("起火"),
                    "working crew left an uncontrolled active fire");
                Report("Construction site hover "+repairTip);
                int candidates=layer.Residents.Count(r=>r.Record==null && r.AgeClass==0 && r.Age>=18 &&
                    r.Age<=64 && r.RainGearPref.HandsFree);
                Report($"Funded district section={section} works={layer.RecoveryLine} builders={layer.BuildersDrawn} " +
                    $"roster={layer.ResidentCount} eligible={candidates} atNight={layer.Town.IsNight} frames={layer.RepairFrames}");
                Shot("watch-07-rebuild");
                var builder=layer.Residents.FirstOrDefault(r=>r.Drawn && r.AtWork==layer.RepairTarget && r.Assignment==LabourCycle.Build);
                Check(builder!=null && layer.BuildersDrawn>0 && layer.BuildersDrawn<=job.Workers && !builder.IsRoyal &&
                    builder.Age>=18 && builder.Age<=64 && layer.Activity(builder).Contains("施工"),
                    "no eligible resident physically repairing the funded home");
                Check(layer.PersonAt(layer.Frame.Screen((builder.Head+builder.Feet)*.5f),out var hit) && hit==builder,
                    "a builder at the repair site cannot be selected");
                int identity=builder.Person.Id;
                var start=builder.Pose;
                LabourPose.Grip(builder.Assignment,start,out var a,out _);
                float movement=0;
                int samples=0;
                // The A* route survey and GPU pose batches advance on real
                // editor frames. Reacquire by persistent ID across a recensus.
                for(int i=0;i<90 && samples<8;++i)
                {
                    await Frames(1);
                    Draw();
                    var live=layer.Residents.FirstOrDefault(r=>r.Drawn && r.Person.Id==identity &&
                        r.AtWork==layer.RepairTarget && r.Assignment==LabourCycle.Build);
                    if(live==null)
                    {
                        if(i==0 || i%20==0)Report($"Rebind frame={i} roster={layer.ResidentCount} workers={layer.BuildersDrawn} masks={layer.BlockMask} status={layer.RecoveryLine}");
                        samples=0;
                        continue;
                    }
                    builder=live;
                    ++samples;
                    LabourPose.Grip(builder.Assignment,builder.Pose,out var b,out _);
                    movement=Mathf.Max(movement,(b-a).magnitude);
                }
                Report($"Restorer {builder.Name} id={identity} age={builder.Age} task={layer.Activity(builder)} pose={start} -> {builder.Pose} grip travel={movement:F3}m continuous={samples}");
                Shot("watch-07b-stroke");
                Check(samples==8 && builder.Drawn && builder.Pose!=start && movement>.07f,"worker at the bench is motionless");
                int initial=job.Order.Timber+job.Order.Stone+job.Order.Grain;
                float firstPile=layer.RepairDebris;
                Check(layer.RepairStock+layer.TimberAtShop==initial && layer.RepairCourses==0 && layer.RepairLift>0,
                    "new invoice has incorrect supplies or premature wall courses");
                double paidWork=job.Work;
                float low=layer.RepairLift,high=low;
                for(int i=0;i<50;++i)
                {
                    if(i%8==0)await Frames(1);
                    Draw();
                    low=Mathf.Min(low,layer.RepairLift);
                    high=Mathf.Max(high,layer.RepairLift);
                }
                Check(high-low>1.55f && job.Work==paidWork && layer.RepairStock+layer.TimberAtShop==initial,
                    "hoist is stationary or street rendering advances construction");
                var shop=layer.RepairJoinery;
                if(shop!=null)
                {
                    Button visitShop=null;
                    await Wait(()=>(visitShop??=ui.Q<Button>("townVisitJoinery"))!=null &&
                        visitShop.resolvedStyle.display!=DisplayStyle.None && visitShop.worldBound.width>20,
                        "work order to joinery control",12);
                    Check(layer.HandsOnSite==job.Workers-1 && layer.TimberAtShop==5 &&
                        layer.BuildersDrawn<=layer.HandsOnSite,"joiner was also working at the scaffold");
                    int stockedOnSite=layer.RepairStock;
                    Press(visitShop);
                    await Wait(()=>layer.OpenRoom==shop && layer.InteriorReveal>.998f &&
                        layer.MakingFrames && layer.InteriorWorking,"funded carpenter at bench",18);
                    Check(layer.InteriorUse==CityInteriorUse.Carpentry && layer.InteriorStaff==1 &&
                        layer.HandsOnSite+layer.InteriorStaff==job.Workers && layer.CrewIsUnique() &&
                        layer.InteriorInputPacks==4 && layer.InteriorFinishedPacks==0 && layer.PanelOnBench &&
                        layer.RoomResident?.AtWork==null && layer.RoomResident?.RainGearPref.HandsFree==true &&
                        job.Work==paidWork && pantry.Wood==500-job.Order.Timber,
                        "carpenter, timber or wages counted twice");
                    Report($"Paid joinery {shop.Kind}, {layer.InteriorProcess}, stock at site={stockedOnSite}, " +
                        $"on duty={layer.HandsOnSite}+{layer.InteriorStaff}, {layer.TradeCrew()}");
                    Shot("watch-07d-joinery");
                    Check(Work(2,0)==0,"unstaffed joinery advanced");
                    Draw();
                    await Frames(2);
                    Draw();
                    Check(!layer.InteriorWorking && layer.InteriorStaff==0 && layer.HandsOnSite==0 &&
                        layer.TimberAtShop==5 && job.Work==paidWork && layer.InteriorInputPacks==4 &&
                        layer.PanelOnBench && layer.InteriorEffects==0,
                        "unattended workbench still working or lost stock");
                    Check(Work((job.Order.Seconds*.10-job.Work)/2,2)>0,"joinery could not resume");
                    Draw();
                    await Frames(2);
                    Draw();
                    Check(layer.InteriorShift.Awaiting==1 && layer.InteriorFinishedPacks==1 &&
                        layer.InteriorShift.Shipped==0 && !layer.PanelOnBench && layer.TimberAtShop==5,
                        "finished door arrived before collection");
                    Shot("watch-07e-awaiting-pickup");
                    Check(Work((job.Order.Seconds*.20-job.Work)/2,2)>0,"paid panel could not be collected");
                    Draw();
                    await Frames(2);
                    Draw();
                    Check(layer.InteriorShift.Shipped==1 && layer.TimberAtShop==4 &&
                        layer.InteriorFinishedPacks==0 && pantry.Wood==500-job.Order.Timber,
                        "door left on shelf after collection or another payment");
                    Report($"Joinery halted without workers, resumed, one door collected. {layer.InteriorProcess}");
                    Press(visit);
                    layer.SetInteriorMode(1);
                    await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)),ppm*30);
                    await Frames(30);
                    Draw();
                    Check(layer.OpenRoom==null && !layer.MakingFrames &&
                        layer.RepairStock+layer.TimberAtShop==initial-1,
                        "returning to the job lost a door or a workbench");
                }
                else
                {
                    Check(layer.HandsOnSite==job.Workers && layer.TimberAtShop==0,
                        "unreachable shop claimed crew or stock");
                    Report("No reachable joinery, all material and labour retained at the scaffold");
                }
                Check(Work(job.Order.Seconds*.67-job.Work,1)>0,"funded rebuild did not advance");
                Draw();
                int late=layer.RepairStock,courses=layer.RepairCourses;
                Check(firstPile>.92f && layer.RepairDebris<firstPile-.24f && layer.RepairDebris>0,
                    "clearing the site did not lower rubble before rebuilding");
                Report($"Debris retained {firstPile:P1} -> {layer.RepairDebris:P1} during paid clearance");
                Check(late>0 && late<initial && courses>=3 && layer.RecoveryLine.Contains("砌筑加固") &&
                    pantry.Wood==500-job.Order.Timber && camp.Stone==500-job.Order.Stone &&
                    regional.Grain==500-job.Order.Grain,"wrong work phase or invoice charged twice");
                Shot("watch-07c-worksite");
                var raised=demo.SiegeMarks(site);
                var progress=Map(focus,raised,"03-courses");
                int newCourses=Differ(stocked,progress);
                Check(raised.Reconstruction.Courses==courses && first.Reconstruction.Courses==0 &&
                    raised.Signature!=first.Signature && newCourses>4 && Differ(stocked,Map(focus,first,null))==0,
                    "city map missed a course or retained a mutable payroll record");
                Check(layer.RecoveryAt(centre,out var laterTip) && laterTip.Contains("砌筑加固") &&
                    laterTip!=repairTip,"progress and inspector are out of sync");
                paidWork=job.Work;
                Check(Work(2,0)==0,"unstaffed site advanced");
                Draw();
                float parked=layer.RepairLift;
                for(int i=0;i<14;++i)Draw();
                Check(parked>0 && parked==layer.RepairLift && layer.RepairStock==late &&
                    layer.RepairDebris==LivingCitySurface.DebrisLevel(3,.67f) &&
                    layer.RepairCourses==courses && job.Work==paidWork &&
                    !layer.Residents.Any(r=>r.Drawn && r.AtWork==layer.RepairTarget),
                    "work crew or hoist remained active without staff");
                Report($"Rebuilding supplies {initial} -> {late}, courses={courses}, hoist travel={high-low:F3}m, parked={parked:F3}m, labour={job.Work:F1}s");
                await Published(raised);
                Check(heldAccess!=null && demo.CityMaps.Access(site.Key)==heldAccess &&
                    demo.SiegeMarks(site).Signature==raised.Signature,
                    "wait for workers invalidated streets or changed the worksite");
                await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)),ppm*9);
                for(int stage=0;stage<3 && job.Order.District;++stage)
                    Check(Work(job.Order.Seconds-job.Work,1)>0,"district repair stalled");
                Work(2,1);
                Draw();
                Check(job.DistrictStage(section)==2 && layer.RuinsDrawn>0 && layer.RepairFrames>0 &&
                    !job.Order.District,"an entire district cleared before staged wall work began");
                var wallOrder=demo.SiegeMarks(site);
                await Published(wallOrder);
                int readyFrames=0;
                for(int i=0;i<220 && readyFrames<12;++i)
                {
                    await Frames(1);
                    Draw();
                    if(i==0 || i%24==0)Report("Masonry survey "+i+" "+layer.RepairTestReport());
                    readyFrames=layer.BuildersDrawn>0?readyFrames+1:0;
                }
                Report($"Masonry workers={layer.BuildersDrawn}, scaffold={layer.RepairFrames}, works={layer.RecoveryLine}, continuous={readyFrames}");
                Check(readyFrames==12 && layer.Residents.Any(r=>r.AtWork==layer.RepairTarget && r.Drawn),
                    "no visible workers repairing the wall");
                float atPier=layer.WallSpoil;
                Shot("watch-08-masonry");
                var pier=layer.RepairTarget.Centre;
                var scaffolds=Map(pier,demo.SiegeMarks(site),"04-wall");
                Check(Work(job.Order.Seconds*.78-job.Work,1)>0,"masonry invoice did not advance");
                Draw();
                Check(layer.RepairStock>0 && layer.RepairCourses>=4 && layer.RepairLift>0,
                    "masonry lift and repaired shoulders missing");
                Check(atPier>.94f && layer.WallSpoil==0,"paid ground clearance did not retire the heap");
                Report($"Wall loose fill retained {atPier:P1} -> {layer.WallSpoil:P1} during paid clearance");
                Shot("watch-08b-bonded");
                int bonded=Differ(scaffolds,Map(pier,demo.SiegeMarks(site),"05-masonry"));
                Check(bonded>2,"map did not show the new masonry at the wall");
                Work(9999,3);
                Draw();
                Report($"Restored labour={job.Labour:F1}s wood={job.SpentWood} stone={job.SpentStone} rations={job.SpentGrain}");
                Check(post.damage==0 && post.recovery==null && layer.RuinsDrawn==0 && layer.RepairFrames==0 &&
                    layer.RepairStock==0 && layer.RepairCourses==0 && layer.RepairLift==0 &&
                    layer.RepairTarget==null && layer.RepairDebris==0 && job.Labour>0,"street did not clear after final invoice");
                Shot("watch-09-restored");
                var whole=demo.SiegeMarks(site);
                Check(whole==null && Differ(intact,Map(parcel,whole,"06-restored"))==0,"restored parcel retained damage");
                await Published(whole);
                Report($"Damage chart pixels near/far={closeLost}/{farLost}, new courses={newCourses}, stone={bonded}, restored exact, retained access");
                await Wait(()=>visit.resolvedStyle.display==DisplayStyle.None,"remove completed work control",10);
                Check(!layer.RecoveryAt(layer.Frame.Screen(new Vector3((float)focus.X,.3f,(float)focus.Y)),out _),
                    "stale damage picking after the final invoice");

                // A second order verifies off-screen accounting independently
                // of the chart damage/repaint equality checks above.
                post.damage=3UL<<(2*section);
                Check(Work(1,2)==1 && post.recovery?.Funded==true,"missing second paid customer");
                Draw();
                await CheckWarehouseRecovery(layer,post.recovery,ppm,()=>Work(9999,3));
            }
            finally
            {
                ext.town_wall_posts=posts;
                if(oldLocal)stock.Cities[city.Id]=local; else stock.Cities.Remove(city.Id);
                if(oldRealm)stock.Realms[city.Realm.Id]=realm; else stock.Realms.Remove(city.Realm.Id);
                camp.Wood=wood; camp.Stone=stone; camp.Grain=grain;
            }
        }

        // The main recovery case has only short street ends. Look for another
        // real town where the outer road has room for an entire cart and horse.
        static async Task CheckWatchRoutes()
        {
            int originalEra=CityMapLayer.PreviewEra;
            var original=site;
            var day=app.World.Day;
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var mat=nav.SurfaceMaterial;
            var sun=mat.GetVector("_FlatSun");
            int ferries=0,arches=0,carts=0,canals=0,gas=0;
            app.SetFieldSaveTestPause(true);
            float angle=Mathf.PI*2/app.World.Width;
            try
            {
                foreach(var (key,era) in new[]{(5,3),(53,2),(4,2),(5,1),(53,3),(4,3),(5,4)})
                {
                    if(era!=4 && carts>0 && canals>0 && ferries>0 && arches>0)continue;
                    site=catalogue.Sites.FirstOrDefault(s=>s.Key==key);
                    if(site==null)continue;
                    CityMapLayer.PreviewEra=era;
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float unit=angle/site.Scale;
                    await CentreOn(site.Location,unit*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && demo.Streets.Plan?.Era==era,"market survey "+key,80);
                    var layer=demo.Streets;
                    var town=layer.Town;
                    if(town==null)continue;
                    var savedStage=town.NightStageOverride;
                    double previous=town.GameDay,zero=Math.Floor(previous)+2-site.Location.Longitude/(2*Math.PI);
                    Vector2 At(CityPoint p)=>new Vector2((float)p.X,(float)p.Y);
                    bool Focused()=>demo.InStreets && layer.Site?.Key==key && layer.Town==town && layer.Plan?.Era==era;
                    void Clock(double hour,bool dark=false)
                    {
                        Check(Focused(),"clock sampled while focused in another town");
                        var light=layer.Frame.Radial*(dark?-1:1);
                        mat.SetVector("_FlatSun",light);
                        town.SampleNightWatch(zero+hour/24,light);
                        layer.Tick(nav,demo.CityMaps,site,angle,1,town,.08f);
                    }
                    try
                    {
                        town.WatchClockPreview=true;
                        town.NightStageOverride=era==4?(int)TownNightStage.OilLamps:0;
                        await Frames(48);
                        if(!Focused())continue;
                        if(era==4)
                        {
                            await Wait(()=>layer.LampSurveyReady,"gas lamp survey",45);
                            if(!layer.LampVisit(out var lamp,out var service))continue;
                            await CentreOn(site.Offset(new Vector2(lamp.x,lamp.z)),unit*21);
                            if(!Focused())continue;
                            Clock(service-.008,true);
                            int before=layer.LampsOn;
                            Shot("watch-gas-arrival");
                            Clock(service+.008,true);
                            gas=layer.LampLighters;
                            Report($"Gas circuit at {service:F3}, fitters={gas}, lit {before}->{layer.LampsOn}/{layer.LampFittings}");
                            Check(layer.LampsOn>before && gas>0,"lamplighter did not ignite the surveyed post");
                            Shot("watch-gas-lit");
                            continue;
                        }
                        var ring=layer.Rings?.FirstOrDefault(r=>r.Rank==0);
                        if(ring==null)continue;
                        var gates=ring.Portals.Select(g=>(Gate:g,Lane:layer.MarketApproach(ring,g),Works:layer.PortalWorks(g)))
                            .OrderByDescending(x=>x.Lane.Carts).ThenByDescending(x=>x.Works.Court)
                            .ThenByDescending(x=>x.Works.Bridge).ThenBy(x=>x.Gate.Outside.Y).ToArray();
                        int bridges=gates.Count(g=>g.Works.Bridge),courts=gates.Count(g=>g.Works.Court);
                        Report($"Market site={key} E{era} gates={gates.Length} cart roads={gates.Count(g=>g.Lane.Carts>0)} " +
                            $"drawbridges={bridges} courts={courts} canal ready={layer.CanalReady}");
                        if(canals==0 && layer.CanalSample(out var channel))
                        {
                            await CentreOn(site.Offset(At(channel)),unit*16);
                            await Frames(36);
                            if(!Focused())continue;
                            Clock(5.45);
                            canals=layer.CanalBanksDrawn;
                            Report($"Bank site={key} spans={canals} grates={layer.WaterGates} reed fans={layer.CanalTufts}");
                            if(canals>0)Shot("watch-canal");
                        }
                        foreach(var entry in gates)
                        {
                            bool queue=carts==0 && entry.Lane.Carts>0;
                            bool opening=ferries==0 && entry.Works.Bridge || arches==0 && entry.Works.Court;
                            if(!queue && !opening)continue;
                            var centre=entry.Gate.Centre+entry.Gate.Outside*(entry.Works.Court?13:6);
                            await CentreOn(site.Offset(At(centre)),unit*16);
                            if(!Focused())break;
                            Clock(5.65);
                            if (entry.Works.Bridge)
                                Check(Mathf.Abs(layer.StreetHeightAtPortal(entry.Gate)-.056f)<.0001f,
                                    "raised bridge left a walkable deck");
                            int waiting=layer.WaitingCarts;
                            var held=layer.FirstMarketCart;
                            Report($"Before bell gate={entry.Gate.Section} capacity={entry.Lane.Carts} waiting={waiting} " +
                                $"inspectors={layer.MarketChecks} bridges={layer.Drawbridges} courts={layer.GateCourts}");
                            if(queue && waiting>0)Shot("watch-market-line");
                            if(opening)Shot(entry.Works.Court?"watch-court-up":"watch-bridge-up");
                            Clock(5.90);
                            if(opening)Shot(entry.Works.Court?"watch-court-turn":"watch-bridge-turn");
                            Clock(6.01);
                            Check(layer.GateMotion(entry.Gate.Face).CanCross,"market gate has not opened");
                            if(entry.Works.Bridge)
                                Check(Mathf.Abs(layer.StreetHeightAtPortal(entry.Gate)-.241f)<.0001f,
                                    "street users have not been placed on the deck");
                            if(opening)
                            {
                                ferries+=layer.Drawbridges;
                                arches+=layer.GateCourts;
                                Shot(entry.Works.Court?"watch-court-down":"watch-bridge-down");
                            }
                            if(!queue || waiting==0)continue;
                            Clock(6.32);
                            float travel=Vector3.Distance(held,layer.FirstMarketCart);
                            Report($"After bell carts={layer.MarketCartsDrawn}, travel={travel:F2}m");
                            Check(layer.MarketCartsDrawn>0 && travel>.4f,"cart remains stationary");
                            carts=layer.MarketCartsDrawn;
                            Shot("watch-market-admission");
                        }
                    }
                    finally
                    {
                        town.NightStageOverride=savedStage;
                        town.WatchClockPreview=false;
                        mat.SetVector("_FlatSun",sun);
                        town.SampleNightWatch(previous,sun);
                    }
                }
                Report($"Route totals carts={carts} banks={canals} bridges={ferries} courts={arches} lamplighters={gas}");
                Check(carts>0 && canals>0 && gas>0,"no evidence for market, ditch or lamplighter");
            }
            finally
            {
                CityMapLayer.PreviewEra=originalEra;
                site=original;
                app.World.Day=day;
                mat.SetVector("_FlatSun",sun);
            }
        }

        static async Task CheckWarehouseRecovery(LivingCitySurface layer,EC.TownReconstruction job,float ppm,Action complete)
        {
            var other=demo.NextUndamagedTown(site.Key);
            var left=job.RemainingCosts();
            var labour=job.Labour;
            await CentreOn(site.Location,ppm*.93f);
            await Wait(()=>!demo.InStreets,"leave street for repair ledger",10);
            var inspected=demo.InspectTownWarehouses();
            Check(inspected.matched>0,"reading warehouses created stock or swapped a city and its rural depot");
            Report($"Observed depots {inspected.matched} existing, {inspected.absent} empty, none allocated");
            try
            {
                await OnCityPanel(async (root,capture)=>
                {
                    demo.OpenCityWindow(site,2);
                    await Frames(22);
                    var receipt=root.Q<Label>("townRepairAccount");
                    var locate=root.Q<Button>("townLocateRepair");
                    bool Ready()=>receipt!=null && locate!=null &&
                        locate.resolvedStyle.display!=DisplayStyle.None && receipt.resolvedStyle.display!=DisplayStyle.None &&
                        receipt.text.Contains($"木 {job.SpentWood}　石 {job.SpentStone}　口粮 {job.SpentGrain}") &&
                        receipt.text.Contains($"木 {left.Timber}　石 {left.Stone}　口粮 {left.Food}") &&
                        receipt.text.Contains($"尚需 {Math.Ceiling(left.Seconds)} 人秒");
                    bool Cleared()=>receipt.text.Length==0 && receipt.resolvedStyle.display==DisplayStyle.None &&
                        locate.resolvedStyle.display==DisplayStyle.None;
                    async Task Reopen()
                    {
                        demo.OpenCityWindow(site,2);
                        await Wait(Ready,"read selected town repair invoice",8);
                        locate.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(locate);
                        await Frames(7);
                    }
                    Report($"Repair receipt at regional scale inStreets={demo.InStreets} region={demo.RegionVisible} "+
                        $"ppt={nav.PixelsPerTile:F2} site={site.Key} selected={demo.CityWindowSite?.Key} "+
                        $"town={demo.ActiveUiTown?.Site?.Key} current={demo.ActiveUiTown?.Recovery==job} "+
                        $"direct={EC.TownWallDefense.RecoveryAt(site.City,site.Key,site.Tile)==job} left={job.HasLoss} "+
                        $"receipt={receipt?.resolvedStyle.display} button={locate?.resolvedStyle.display} {receipt?.text}");
                    if(!Ready())capture("watch-09a-failure");
                    Check(!demo.InStreets && Ready(),"missing off-screen invoice");
                    Press(root.Q<Button>("townCityTab0"));
                    await Wait(Cleared,"invoice leaked onto the overview",8);
                    Press(root.Q<Button>("townCityTab2"));
                    await Wait(Ready,"failed to restore warehouse after tab change",8);
                    for(int i=0;i<3;i++)
                    {
                        demo.OpenCityWindow(other,2);
                        await Wait(Cleared,"prior town's account still visible",8);
                        await Reopen();
                    }
                    capture("watch-09a-warehouse");
                    Press(locate);
                    Check(demo.PendingRepairVisit && !demo.IsCityWindowOpen,"warehouse did not request a streamed survey");
                    demo.OpenCityWindow(other,2);
                    await Frames(8);
                    Check(!demo.PendingRepairVisit && demo.CityWindowSite?.Key==other.Key &&
                        site.LocalMetres(nav.ChartCentre).sqrMagnitude<9,"cancelled visit stole the camera");
                    demo.CloseCityWindow();
                    await CentreOn(site.Location,ppm*.93f);
                    await Wait(()=>!demo.InStreets,"return to map after cancellation",10);
                    await Reopen();
                    capture("watch-09-warehouse-reopened");
                    Press(locate);
                    Check(demo.PendingRepairVisit,"expected a pending visit before hand navigation");
                    Vector2 elsewhere=new Vector2(17,-11);
                    nav.BeginTownView(site.Offset(elsewhere),ppm*6,app.CalendarDay);
                    await Frames(12);
                    Check(!demo.PendingRepairVisit && (site.LocalMetres(nav.ChartCentre)-elsewhere).sqrMagnitude<2.25f,
                        "manual camera movement was overwritten by the survey");
                    await CentreOn(site.Location,ppm*.93f);
                    await Wait(()=>!demo.InStreets,"return to map after panning",10);
                    await Reopen();
                    Press(locate);
                    await Wait(()=>!demo.PendingRepairVisit && !demo.IsCityWindowOpen &&
                        demo.InStreets && layer.Site?.Key==site.Key && layer.RepairTarget!=null &&
                        layer.Frame.PixelsPerMetre>=12,"regional warehouse to active repair",30);
                    await Frames(15);
                    var p=site.LocalMetres(nav.ChartCentre);
                    double error=CityPoint.Distance(new CityPoint(p.x,p.y),layer.RepairTarget.Centre);
                    Check(error<1.5 && job.Labour==labour && job.RemainingCosts()==left,
                        "inspecting the invoice moved the clock, spent resources or selected the wrong street");
                    Report($"Warehouse visit error={error:F3} m swaps=3 tabs=2 cancelled=2 paid work stayed {job.Labour:F1} s");
                    complete();
                    demo.OpenCityWindow(site,2);
                    await Frames(14);
                    Check(Cleared(),"completed invoice still present on city resource page");
                });
            }
            finally {demo.CloseCityWindow();}
        }

        // Drill a real formation in this paused, disposable campaign.
        // Do not turn an empty gate into a source of free practice soldiers.
        sealed class PracticeDetachment : IDisposable
        {
            readonly List<EC.CorpsData> roll;
            readonly EC.CorpsData group;
            public PracticeDetachment(TownSite seat)
            {
                var city=seat.City;
                roll=EC.CorpsSystem.Of(city.Realm);
                group=new EC.CorpsData{id=city.World.NextRecordId,serial=57,kingdom_id=city.Realm.Id,
                    home_city_id=city.Id,zone_id=seat.Tile,arm=(int)EC.CorpsArmSystem.Arm.Infantry,
                    task="reserve",strength=64,full=64};
                roll.Add(group);
            }

            public void Dispose()=>roll.Remove(group);
        }

        static async Task CheckWatch()
        {
            Report(TownSettlement.ValidateBuildingCrew());
            Report(TownSettlement.ValidateOnSiteCrew());
            Report(TownSettlement.ValidateOffscreenCrew());
            Report(TownSettlement.ValidateFieldCrew());
            Report(TownSettlement.ValidateMealCrew());
            CheckWatchCalendar();
            app.SetFieldSaveTestPause(true);
            int originalEra=CityMapLayer.PreviewEra;
            var originalDay=app.World.Day;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float angle=Mathf.PI*2/app.World.Width;
            float ppt=angle/site.Scale;
            var mat=nav.SurfaceMaterial;
            Vector4 originalSun=mat.GetVector("_FlatSun");
            CityMapLayer.PreviewEra=2;
            await CentreOn(site.Location,ppt*6);
            await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                demo.Streets.Rings?.Any(r=>r.Rank==0 && r.Portals.Count>0)==true && demo.Streets.Town!=null,
                "watch district",75);
            var layer=demo.Streets;
            var town=layer.Town;
            int originalStage=town.NightStageOverride;
            using var detachment=new PracticeDetachment(site);
            double previous=town.GameDay;
            double localMidnight=Math.Floor(previous)+1-site.Location.Longitude/(2*Math.PI);
            void Clock(double hour,bool night)
            {
                Vector3 light=layer.Frame.Radial*(night?-1:1);
                mat.SetVector("_FlatSun",light);
                town.SampleNightWatch(localMidnight+hour/24,light);
                layer.Tick(nav,demo.CityMaps,site,angle,1,town,.08f);
            }
            try
            {
                var ring=layer.Rings.First(r=>r.Rank==0);
                // Do not use a decorative gate at a dead end to test a caravan.
                // Rank existing roads, preferring one with the longest queue.
                var approaches=ring.Portals.Select(g=>(Gate:g,Lane:layer.MarketApproach(ring,g))).ToArray();
                var gate=approaches.OrderByDescending(x=>x.Lane.Carts)
                    .ThenByDescending(x=>x.Lane.Available).ThenBy(x=>x.Gate.Compact)
                    .ThenBy(x=>x.Gate.Outside.Y).First().Gate;
                Report($"Surveyed {approaches.Length} portals, {approaches.Count(x=>x.Lane.Available)} " +
                    $"walkable, {approaches.Count(x=>x.Lane.Carts>0)} cart lanes");
                Vector2 At(CityPoint p)=>new Vector2((float)p.X,(float)p.Y);
                await CentreOn(site.Offset(At(gate.Centre-gate.Outside*3)),ppt*15);
                await Wait(()=>layer.Site?.Key==site.Key && layer.PortalsDrawn>0 &&
                    layer.Rings?.Any(r=>r.Rank==0 && r.Portals.Count>0)==true,"surveyed portal inside district",35);
                ring=layer.Rings.First(r=>r.Rank==0);
                var door=gate.Centre;
                gate=ring.Portals.OrderBy(g=>CityPoint.Distance(g.Centre,door)).First();
                var lane=layer.MarketApproach(ring,gate);
                town.NightStageOverride=0;
                town.WatchClockPreview=true;
                int mask=1<<gate.Face;
                Clock(5.40,true);
                if(layer.GateMotion(gate.Face).CanCross)
                {
                    ClearGateBeforeTravel(layer,gate.Face,angle);
                    Clock(5.40,true);
                }
                Check(layer.Opening(gate.Face)==0 && (layer.BlockMask&mask)!=0,"pre-dawn route open");
                Clock(5.75,false);
                var half=layer.GateMotion(gate.Face);
                Check(half.Grille>.999 && Mathf.Abs(half.Leaves-.5f)<.005f && half.Bridges==0 &&
                    (layer.BlockMask&mask)!=0,"05:45 gate mechanism out of order");
                Shot("watch-01-daybreak");
                Report($"Gate visits capacity={lane.Carts} wait={layer.WaitingCarts} inspectors={layer.MarketChecks} " +
                    $"inside={lane.Inner:F2}m outside={lane.Outer:F2}m");
                var queueStart=layer.FirstMarketCart;
                int waiting=layer.WaitingCarts;
                Clock(6.04,false);
                Check(layer.GateMotion(gate.Face).CanCross && (layer.BlockMask&mask)==0,"entry stayed blocked after 06:00");
                Report($"Open side={gate.Face} grilles={layer.LiftedGrilles} bridges={layer.Drawbridges} outer courts={layer.GateCourts}");
                Shot("watch-02-open");
                if(waiting>0)
                {
                    Clock(6.32,false);
                    bool drove=layer.MarketCartsDrawn>0 && Vector3.Distance(queueStart,layer.FirstMarketCart)>.4f;
                    Report($"Market queue released={drove}, carts moving={layer.MarketCartsDrawn-layer.WaitingCarts}");
                    Check(drove,"queue failed to move after the door cleared");
                    Shot("watch-02b-market");
                }
                // Observe the front pedestrian at the threshold on short streets too.
                double returning=lane.Available ? 18.96-(lane.Inner-.62)/(3.31*FlatSolarClock.SecondsPerDayAtNormalSpeed/24) : 18.34;
                Clock(returning,false);
                Report($"Late returns={layer.ReturningDrawn}");
                if(layer.ReturningDrawn>0)Shot("watch-02c-return");
                Clock(19.5,false);
                if(layer.GateMotion(gate.Face).CanCross)
                {
                    ClearGateBeforeTravel(layer,gate.Face,angle);
                    Clock(19.5,false);
                }
                Check(layer.ReturningDrawn==0,"visits continue through closed doors");
                Check(Mathf.Abs(layer.Opening(gate.Face)-.5f)<.005f && (layer.BlockMask&mask)!=0,
                    "19:30 reversed gate lost its closing reservation");
                Shot("watch-03-dusk");
                Clock(20.02,true);
                int present=layer.VerifyWatchRoll();
                Check(layer.Opening(gate.Face)==0 && (layer.BlockMask&mask)!=0,"night gate not secured");
                Check(present>=2 && layer.WatchDrawn>=2 && layer.LitTorches>=2,"unmanned night post");
                Report($"Closed gate side={gate.Face}, guards={layer.WatchDrawn}/{present}, lights={layer.LitTorches}, " +
                    $"quads={layer.WatchEffectQuads}, canals ready={layer.CanalReady} banks={layer.CanalBanksDrawn}, drains={layer.WaterGates}");
                Shot("watch-04-night");
                Clock(36,false);
                var part=Enumerable.Range(0,20).Select(k=>ring.HitSpan(k)).Where(layer.CanPractice)
                    .OrderByDescending(s=>s.Length-Math.Abs(s.Outside.Y+1)*3).First();
                await CentreOn(site.Offset(At(part.Centre-part.Outside*10)),ppt*7);
                await Wait(()=>layer.Site?.Key==site.Key && layer.Rings!=null,"damaged street",30);
                Clock(36,false);
                var originalLedger=town.Recovery;
                Check(layer.ToggleExercise(part.Section),"damage exercise unavailable");
                for(int i=0;i<142;++i) layer.Tick(nav,demo.CityMaps,site,angle,.1f,town,.1f);
                Report($"Preview section={part.Section}, stage={layer.ContactStage}, ruins={layer.RuinsDrawn}, flames={layer.VisibleFires}, smoke={layer.SmokePlumes}");
                Shot("watch-05-ruins");
                Check(layer.RuinsDrawn>0 && layer.SmokePlumes>0 && layer.VisibleFires>0 &&
                    layer.WatchEffectQuads>0 && town.Recovery==originalLedger,"preview did not stay local or omitted debris/fire");
                await CentreOn(site.Offset(At(part.Centre-part.Outside*10)),ppt*19);
                Clock(36,false);
                Shot("watch-05b-aftershock");
                Check(layer.ToggleExercise(part.Section),"unable to leave damage preview");
                await CentreOn(site.Offset(At(part.Centre-part.Outside*10)),ppt*7);
                Clock(36,false);
                Check(layer.RuinsDrawn==0 && town.Recovery==originalLedger,"preview left permanent scars");
                await CheckRecoverySite(layer,part.Section,angle);

                town.NightStageOverride=(int)TownNightStage.ElectricNight;
                CityMapLayer.PreviewEra=5;
                await CentreOn(site.Location,ppt*4.6f);
                int survey=0;
                await Wait(()=>
                {
                    if(survey++%240==0)
                        Report($"Night survey {survey} streets={demo.InStreets} same={layer==demo.Streets} "+
                            $"shown={demo.CityMaps.ShownEra(site.Key)} target={site.Key} {layer.NightSurveyReport()}");
                    if(layer.Plan?.Era==5 && layer.TransitSurveyComplete && !layer.Riders.Any(r=>r.Patrol))
                        Check(false,"finished street survey has no patrol "+layer.NightSurveyReport());
                    return demo.InStreets && layer.Site?.Key==site.Key && layer.Plan?.Era==5 &&
                        layer.Riders.Any(r=>r.Patrol) && layer.LampSurveyReady;
                },"night service survey",90);
                var patrol=layer.Riders.First(r=>r.Patrol);
                Check(!patrol.Bus && patrol.Line.Length>=76 && patrol.Line.Length<=1950 &&
                    !layer.Riders.Any(r=>r.Bus && r.Line.Stops.Count==0),"invalid patrol cycle or phantom bus");
                Report($"Patrol survey target {patrol.At} inside old anchor={layer.CurrentServiceCovers(patrol.At)} {layer.ReportBuses()}");
                await CentreOn(site.Offset(patrol.At),ppt*10);
                await Wait(()=>layer.LampSurveyReady,"lamp survey at patrol",30);
                Report($"Patrol reacquired={layer.Riders.Contains(patrol)} target={patrol.At} centre={layer.Frame.Centre} {layer.ReportBuses()}");
                Clock(46.1,true);
                Report($"Patrol cars={layer.PatrolCarsDrawn}, road beams={layer.RoadBeams}, fittings={layer.LampFittings}, lamps on={layer.LampsOn}, shop lights={layer.ShopLights}");
                Shot("watch-10-patrol");
                Check(layer.PatrolCarsDrawn>0 && layer.RoadBeams>0 && layer.LampsOn>0 &&
                    layer.LampsOn==layer.LampFittings,"unlit modern street or missing night patrol");
                Clock(51,true);
                Check(layer.LampsOn==layer.LampFittings && layer.LampsOn>0,"premature switch-off");
                Clock(60,false);
                Check(layer.LampsOn==0,"street lamps left on at noon");
            }
            finally
            {
                CityMapLayer.PreviewEra=originalEra;
                app.World.Day=originalDay;
                town.NightStageOverride=originalStage;
                town.WatchClockPreview=false;
                mat.SetVector("_FlatSun",originalSun);
                town.SampleNightWatch(previous,originalSun);
            }
        }
    }
}
#endif
