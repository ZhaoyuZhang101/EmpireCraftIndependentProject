using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum TownStreetDuty { Errand, Market, Porter, Artisan, Neighbour, Farmer, Play }
    internal enum TownStreetMotion { Idle, Walk, Work }

    internal sealed class TownCrowdResident
    {
        internal readonly TownPersonRef Person;
        internal readonly Person Record;
        internal TownSettlement.StreetPerson Household;
        internal readonly bool Female;
        internal readonly int Style;
        internal readonly LifeRole Roles;
        internal readonly int Skin=-1;
        internal bool Roaming => (Roles&(LifeRole.Adventurer|LifeRole.Family))==LifeRole.Adventurer;
        internal readonly Person Companion;
        internal readonly uint Appearance;
        internal bool Conversing { get; private set; }
        internal float ConversationClock { get; private set; }
        internal int TalkSide { get; }
        const LifeRole Officials = LifeRole.Officer|LifeRole.Commander|LifeRole.Governor;
        const LifeRole Royals = LifeRole.Ruler|LifeRole.Heir|LifeRole.Royal;
        const LifeRole Scholars = LifeRole.Historical|LifeRole.Scholar|LifeRole.Renowned;
        internal bool IsOfficial => (Roles&Officials)!=0;
        internal bool IsRoyal => (Roles&Royals)!=0;
        internal bool IsScholar => (Roles&Scholars)!=0;
        readonly string localName;
        readonly int localAge;
        internal string Name => Record != null ? Record.FullName() : Household?.Name ?? localName;
        internal int Age => Record != null ? Record.Age() : Household?.Age ?? localAge;
        internal Vector2 Position;
        internal CityBuilding AtWork;
        internal bool HasBasket => Carrying && AtWork==null;
        internal LabourCycle Assignment;
        internal float TrafficWait;
        internal Vector3 Feet, Head;
        internal bool Drawn, AtNight, InNightMarket, Carrying, AtCourt;
        internal TownStreetMotion Motion;
        internal Vector4 Pose;
        TownStreetMotion lastMotion;
        bool sampledPose;
        float transitionFrom, transitionAt;
        Vector2 lastFootprint;
        float lastSampleTime, walkTime;
        internal readonly TownCrowdRoute Route;
        readonly TownStreetDuty duty;
        internal bool FreeForLeisure=>duty is TownStreetDuty.Errand or TownStreetDuty.Neighbour &&
            AgeClass==0 && Age>=18 && Companion==null && !Carrying && !AtCourt && AtWork==null &&
            !IsOfficial && !IsRoyal && !IsScholar && !Roaming &&
            (Household!=null || Record!=null && !Record.IsProfessionCitizen);
        readonly float start, end, stride, stop, phase, lane, pairedSide;
        const float DoorTurn=1.65f;
        const float DoorArc=1.18f;
        readonly bool homeBay,marketBay;
        internal float Stride=>stride;
        internal float ActiveLane { get; private set; }
        internal readonly float PoseOffset;
        internal readonly int AgeClass;              // 0 adult, 1 child, 2 teen, 3 small child
        internal readonly TownProfession Profession;
        internal readonly CitizenRainPreference RainGearPref;
        internal float Outside01 {get;private set;}=1f;
        internal void RainDoor(float outside01)=>Outside01=Mathf.Clamp01(outside01);

        // Manual shifts, young children and riders keep both hands free.
        // Transient jobs never re-roll a garment.
        static bool NeedsHands(TownProfession role)=>role is not
            (TownProfession.Commoner or TownProfession.Merchant or TownProfession.Scholar or TownProfession.Doctor);
        internal float Inset => Mathf.Min(Route.Length * .2f, 1.65f);
        // Children dash between doorsteps: the accelerated walk cycle plus a forward lean reads as running.
        internal bool Running => Motion == TownStreetMotion.Walk && stride > 1.5f;
        internal float NormalizedLateralRatio => Route != null && Route.VisualHalfWidth > 1e-4f
            ? Mathf.Abs(ActiveLane) / Route.VisualHalfWidth : 0f;
        internal bool IsOnModernSidewalk => Route != null && Route.ModernSidewalk
            && NormalizedLateralRatio >= .73f && NormalizedLateralRatio <= .98f;

        readonly string vocation;
        internal string Trade=>vocation??TradeName(duty);
        static string TradeName(TownStreetDuty job)=>job switch
        {
            TownStreetDuty.Market => "摊商", TownStreetDuty.Porter => "搬运工", TownStreetDuty.Artisan => "工匠",
            TownStreetDuty.Farmer => "农户", TownStreetDuty.Neighbour => "街坊", TownStreetDuty.Play => "孩童", _ => "居民"
        };

        // The street register already records each local's original trade.
        // Rebuild the same occupation after loading, taking a train, or walking
        // to a different district. A visit to the market is not a career change.
        static TownStreetDuty RegisteredDuty(string trade)=>trade switch
        {
            "摊商"=>TownStreetDuty.Market, "搬运工"=>TownStreetDuty.Porter,
            "工匠"=>TownStreetDuty.Artisan, "农户"=>TownStreetDuty.Farmer,
            "孩童"=>TownStreetDuty.Play, "街坊"=>TownStreetDuty.Neighbour, _=>TownStreetDuty.Errand
        };

        // Only street households use a settlement key plus a local slot.
        internal static uint LocalAppearance(int settlementKey,int localId) =>
            Hash(unchecked((uint)settlementKey * 2654435761u + (uint)localId * 251u));

        internal static int StyleFor(uint seed) => (int)(Hash(unchecked(seed+3))%6);

        // Use the same everyday profession after entering a room. A seat
        // number, temporary assignment or walking route cannot change it.
        internal static TownProfession RecordedTrade(uint seed,LifeRole roles)
        {
            if ((roles & (Officials|Royals|Scholars)) != 0) return TownProfession.Scholar;
            var duty = (roles & LifeRole.Adventurer) != 0 ? TownStreetDuty.Errand : RecordedDuty(seed);
            return HanTownVillager.ProfessionOf(TradeName(duty),(int)(seed>>3));
        }

        // A recorded traveller has the same world appearance seed in both
        // settlements and on the road.
        static TownStreetDuty RecordedDuty(uint seed)=>((seed>>22)&7u) switch
        {
            0=>TownStreetDuty.Porter, 1=>TownStreetDuty.Farmer,
            2=>TownStreetDuty.Market, 3=>TownStreetDuty.Artisan, _=>TownStreetDuty.Errand
        };

        internal string Activity => Companion!=null && !AtNight ?
            (Conversing ? "正在与"+Companion.Name+"交谈" : "与"+Companion.Name+"在街口相约") :
            !AtNight && IsOfficial ? (Motion==TownStreetMotion.Walk ? "巡视街区" : "听取民情") :
            !AtNight && IsScholar ? (Motion==TownStreetMotion.Walk ? "到学院访学" : "翻阅书籍") :
            !AtNight && (Roles & LifeRole.Adventurer)!=0 ? (Motion==TownStreetMotion.Walk ? "步行游历" : "打听当地消息") : AtNight
            ? (InNightMarket
                ? (Motion == TownStreetMotion.Walk
                    ? (duty == TownStreetDuty.Market ? "挑灯穿行夜市" : "逛夜市赏花灯")
                    : (duty == TownStreetDuty.Market ? "夜市招徕食客" : "在夜市摊前吃宵夜"))
                : (Motion == TownStreetMotion.Walk ? "沿街灯赶路归家" : "在路灯下歇脚"))
            : Motion == TownStreetMotion.Walk ? duty switch
        {
            TownStreetDuty.Market => "往返集市", TownStreetDuty.Porter => Carrying ? "提篮沿街送货" : "空手返回取货", TownStreetDuty.Artisan => "前往工坊",
            TownStreetDuty.Farmer => "沿田边小路行走", TownStreetDuty.Neighbour => "赴街口相会", TownStreetDuty.Play => "在街巷追逐嬉戏", _ => "沿街办事"
        } : duty switch
        {
            TownStreetDuty.Market => "照看摊位", TownStreetDuty.Porter => "搬卸货物", TownStreetDuty.Artisan => "整理工具",
            TownStreetDuty.Farmer => "查看农具", TownStreetDuty.Neighbour => "与街坊交谈", TownStreetDuty.Play => "蹲在路边玩耍", _ => "在路旁歇脚"
        };

        internal LabourCycle Craft
        {
            get
            {
                if(Conversing && AgeClass==0 && !AtCourt && !AtNight) return LabourCycle.Converse;
                if(Motion==TownStreetMotion.Walk || AgeClass!=0 || Age<16 || AtCourt || IsRoyal ||
                   IsOfficial || (AtNight && !InNightMarket))return LabourCycle.None;
                if(IsScholar)return LabourCycle.Read;
                if(Motion!=TownStreetMotion.Work || Record!=null)return LabourCycle.None;
                return duty switch
                {
                    TownStreetDuty.Porter => LabourCycle.Hoist,
                    TownStreetDuty.Artisan when Profession is TownProfession.Scholar or TownProfession.Doctor => LabourCycle.Read,
                    TownStreetDuty.Farmer => LabourCycle.Inspect,
                    TownStreetDuty.Market or TownStreetDuty.Artisan => LabourCycle.Sort,
                    _ => LabourCycle.None
                };
            }
        }

        static int SkinOf(TownSite site,Person record,int style)
        {
            var book=site.City?.World.Lives.For(record);
            var home=book!=null && (uint)book.Home<site.City.World.Cities.Count ?
                site.City.World.Cities[book.Home] : record?.City ?? site.City;
            return HanTownVillager.ResidentSkin(!string.IsNullOrEmpty(book?.AppearanceOrigin) ? book.AppearanceOrigin :
                home!=null ? Names.PeopleOf(home) : site.Family,style);
        }

        // The itinerary belongs to this walker. Keep it on a neighbour's
        // birthday or household change, but never transfer it to a new person.
        internal bool Continues(TownSite site,Person record,Person companion,TownCrowdRoute path,uint seed)
        {
            if(Record!=record || Companion!=companion || Route!=path || Appearance!=seed)return false;
            return record==null || (Roles==PersonRegister.Roles(site.City.World,record) &&
                Female==(record.Sex==Sex.Female) && AgeClass==HanTownVillager.AgeClassFor(record.Age()) &&
                Skin==SkinOf(site,record,Style));
        }

        // Render-only member of an existing freight party or work group.
        // This does not add a new person to a city or its population ledger.
        internal TownCrowdResident(string name,uint seed,TownProfession job,bool female,bool handsFree=false,string culture=null)
        {
            localName=name; localAge=20+(int)(seed%35);
            Appearance=seed; Female=female; Style=StyleFor(seed);
            if(!string.IsNullOrEmpty(culture))Skin=HanTownVillager.ResidentSkin(culture,Style);
            Profession=job;
            RainGearPref=new CitizenRainPreference(seed,handsFree || NeedsHands(job));
            duty=job==TownProfession.Porter?TownStreetDuty.Porter:TownStreetDuty.Artisan;
            PoseOffset=Fraction(seed+15)*1.8f;
            stride=1.16f;
        }

        internal TownCrowdResident(TownSettlement.Resident grower,uint seed,bool female)
            :this(grower.Name,seed,TownProfession.Farmer,female,true)
        {
            Person=TownPersonRef.Local(grower.Index);
            localAge=grower.Age;
        }

        internal static string LocalName(TownSite site,int local)
        {
            var world=site.City?.World;
            if(world==null)return "居民 " + (local+1);
            var identity=new TownResidentIdentity(site.Key,local);
            string family=site.Family;
            string surname=Names.Surname(world,identity.Subject,family);
            string given=Names.Given(world,identity.Female ? Sex.Female : Sex.Male,identity.Subject,family);
            bool joined=given.EndsWith("·",StringComparison.Ordinal) || given.EndsWith("・",StringComparison.Ordinal);
            return CultureNames.GivenFirst(family) ? given+(joined ? "" : " ")+surname : surname+given;
        }

        internal TownCrowdResident(TownSite site, int slot, Person record, TownCrowdRoute route, uint seed, bool meeting,
            int routeRank = 0, int routeBudget = 1, int preferredSide = 0, Person companion = null, float meetAt = 0,
            string preparedName = null,TownSettlement.StreetPerson registered=null)
            : this(site,slot,record,route ?? throw new ArgumentNullException(nameof(route)),seed,meeting,
                routeRank,routeBudget,preferredSide,companion,meetAt,false,preparedName,registered) { }

        // This person already has a household itinerary. Reuse their appearance
        // and outfit without assigning a second daily route in the host town.
        internal TownCrowdResident(TownSite site,Person traveller)
            : this(site,0,traveller ?? throw new ArgumentNullException(nameof(traveller)),null,
                site.City.World.Lives.Appearance(traveller),false,0,1,0,null,0,true) { }

        TownCrowdResident(TownSite site,int slot,Person record,TownCrowdRoute route,uint seed,bool meeting,
            int routeRank,int routeBudget,int preferredSide,Person companion,float meetAt,bool travelling,
            string preparedName=null,TownSettlement.StreetPerson registered=null)
        {
            int local = TownSettlement.MaxCrew + slot;
            Person = record == null ? TownPersonRef.Local(local) : TownPersonRef.Recorded(record.Id);
            Record = record;
            Appearance=seed;
            Roles=record==null ? LifeRole.None : PersonRegister.Roles(site.City?.World,record);
            Companion=companion;
            TalkSide=companion==null?0:record.Id<companion.Id?-1:1;
            var identity = new TownResidentIdentity(site.Key, record?.Id ?? local);
            if(record==null && registered?.Id==local)Household=registered;
            Female = record == null ? Household?.Female??identity.Female : record.Sex == Sex.Female;
            // Roughly one street local in five is a child (small children, children and teens).
            bool youngster = record == null && !meeting && Fraction(seed + 21) < .2f;
            localAge = Household?.Age??(youngster ? 4 + (int)(seed % 12) : 18 + (int)(seed % 42));
            if(record==null)localName=Household?.Name??preparedName ?? LocalName(site,local);
            Route = route;
            Style = StyleFor(seed);
            if(record!=null)Skin=SkinOf(site,record,Style);
            stride = .82f + .43f * Fraction(seed + 4);
            PoseOffset = 3.9f * Fraction(seed + 5);
            var occupation=record!=null?RecordedDuty(seed):Household!=null?RegisteredDuty(Household.Trade):route.District switch
            {
                TownDistrict.Trade => TownStreetDuty.Market, TownDistrict.Production => (seed & 1) == 0 ? TownStreetDuty.Porter : TownStreetDuty.Artisan,
                TownDistrict.Farming => TownStreetDuty.Farmer, TownDistrict.Housing => TownStreetDuty.Errand,
                TownDistrict.Civic => TownStreetDuty.Errand, _ => (TownStreetDuty)(seed % 4)
            };
            duty=travelling?TownStreetDuty.Errand:meeting?TownStreetDuty.Neighbour:occupation;
            int ageNow = record != null ? record.Age() : localAge;
            AgeClass = HanTownVillager.AgeClassFor(ageNow);
            if(AgeClass!=0)occupation=TownStreetDuty.Play;
            if (AgeClass != 0 && !meeting)
            {
                duty = TownStreetDuty.Play;
                // Small children toddle, children & teens sprint (1.7–2.4 m/s) between short pauses.
                stride = AgeClass == 3 ? 1.05f + .25f * Fraction(seed + 4) : 1.7f + .7f * Fraction(seed + 4);
            }
            if (AgeClass==0 && (IsRoyal || IsOfficial || IsScholar || (Roles&LifeRole.Adventurer)!=0))
            {
                occupation=TownStreetDuty.Errand;
                duty=companion!=null ? TownStreetDuty.Neighbour : TownStreetDuty.Errand;
            }
            vocation=Household?.Trade??TradeName(occupation);
            Profession = AgeClass != 0 ? TownProfession.Child : record != null
                ? RecordedTrade(seed,Roles) : HanTownVillager.ProfessionOf(Trade,(int)(seed>>3));
            uint fixedId=record!=null ? (uint)record.Id : unchecked((uint)identity.Subject);
            RainGearPref=new CitizenRainPreference(fixedId,NeedsHands(Profession) ||
                occupation is TownStreetDuty.Artisan or TownStreetDuty.Farmer or TownStreetDuty.Porter);
            if (travelling) return;
            // The ends of a street may be gate leaves or doorsteps. Stop indoors of
            // both gate lines and distribute destinations cleanly along the entire usable street.
            float inset = Mathf.Min(route.Length * .2f, 1.65f);
            float usable = Mathf.Max(.4f, route.Length - inset * 2);
            uint schedule = meeting ? Hash((uint)(site.Key * 31 + slot / 12)) : seed;
            pairedSide = (slot & 1) == 0 ? 1 : -1;
            if (meeting)
            {
                stride = .95f;
                // Place meeting neighbours face-to-face ~1.0m apart along the sidewalk (NEVER overlapping shoulders!).
                float meetCenter = inset + usable * (.22f + .56f * Fraction(schedule + 12));
                float halfGap = Mathf.Min(.52f, usable * .18f);
                start = inset + usable * (.04f + .20f * Fraction(schedule + 11));
                end = Mathf.Clamp(meetCenter + pairedSide * halfGap, inset, route.Length - inset);
                if (end < start + .8f) start = Mathf.Max(inset, end - Mathf.Min(usable * .45f, 3.2f));
            }
            else if (route.HasPassingRoom && route.PavementLength>4f)
            {
                // Stagger both doorsteps as well as starting phases. Interleave
                // destinations so the next walker does not copy the same trip.
                int rank=(routeRank&1)==0 ? routeRank/2 : routeBudget-1-routeRank/2;
                float first=(routeRank+.33f+.34f*Fraction(schedule+11))/routeBudget;
                float last=(rank+.33f+.34f*Fraction(schedule+12))/routeBudget;
                inset=Mathf.Min(inset,route.PavementLength*.2f);
                usable=route.PavementLength-2*inset;
                start=route.PavementPosition(inset+usable*(.02f+.30f*first));
                end=route.PavementPosition(inset+usable*(.54f+.44f*last));
            }
            else
            {
                start = inset + usable * (.02f + .30f * Fraction(schedule + 11));
                end = inset + usable * (.54f + .44f * Fraction(schedule + 12));
            }
            if (route.ModernSidewalk)
            {
                start = route.PavementStop(start,false);
                end = route.PavementStop(end,true);
                if(!meeting && companion==null && route.HasPassingRoom)
                {
                    start=route.Doorstep(start,DoorTurn);
                    end=route.Doorstep(end,DoorTurn);
                }
                // Modern metropolis streets have raised concrete sidewalks on both sides (|x| in [0.72, 0.985] of VisualHalfWidth).
                // Pedestrians walk strictly inside the paved sidewalk band [0.77, 0.93] — NEVER down the asphalt vehicle lanes!
                float sidewalkSign = meeting
                    ? (((slot / 12) & 1) == 0 ? 1f : -1f)
                    : (preferredSide != 0 ? preferredSide : (Fraction(seed + 6) < .5f ? 1f : -1f));
                float ratio = meeting
                    ? .85f
                    : Mathf.Lerp(.77f, .93f, Fraction(seed + 13));
                lane = sidewalkSign * route.VisualHalfWidth * ratio;
            }
            else
            {
                lane = route.Width * (meeting ? pairedSide * .48f : (Fraction(seed + 6) * 2 - 1) * .62f);
            }
            ActiveLane = lane;
            if(!meeting && route.HasPassingRoom && route.ModernSidewalk && end-start>DoorTurn*2)
            {
                homeBay=!route.CrossingAhead(start,start+DoorTurn,1,out _,out _);
                marketBay=!route.CrossingAhead(end,end-DoorTurn,-1,out _,out _);
            }
            stop = duty switch
            {
                TownStreetDuty.Neighbour => 6.2f, TownStreetDuty.Market => 8f + 4f * Fraction(seed + 9),
                TownStreetDuty.Porter => 2.8f, TownStreetDuty.Errand => 1.1f, TownStreetDuty.Play => 1.4f + 1.6f * Fraction(seed + 9),
                _ => 3.5f + 2f * Fraction(seed + 9)
            };
            float cycle = 2f * Mathf.Max(.2f, end - start) / stride + stop + .6f;
            // Stratify phases across pedestrians sharing a street so they start evenly spaced rather than clumped!
            float strat = meeting
                ? Fraction(schedule + 7)
                : Mathf.Repeat((routeRank + .25f + .5f * Fraction(seed + 7)) / Mathf.Max(1, routeBudget), 1f);
            phase = strat * cycle;
            if (companion!=null)
            {
                // Both ends share the same clock and pavement. They approach from
                // opposite directions and face each other while talking.
                float reach=route.MeetingReach(meetAt);
                end=meetAt+TalkSide*.54f;
                start=route.PavementStop(meetAt+TalkSide*reach,TalkSide>0);
                // Pause near the edge of an older shared street. Both
                // neighbours use the same verge and face each other.
                lane=route.ModernSidewalk ? route.VisualHalfWidth*.84f : route.Width*.68f;
                ActiveLane=lane;
                stride=Mathf.Abs(end-start)/Mathf.Max(1f,reach-.54f);
                stop=6.4f;
                phase=Fraction(unchecked((uint)(Math.Min(record.Id,companion.Id)*97+Math.Max(record.Id,companion.Id))))*(reach*2+stop);
            }
        }

        // Never reserve a zebra beyond the errand's actual destination.
        internal float NextStride(float travel,bool returning)
        {
            return returning ? Mathf.Max(Mathf.Min(start,end),travel-stride)
                             : Mathf.Min(Mathf.Max(start,end),travel+stride);
        }

        internal bool ApproachingDoor(float travel,bool returning,out Vector2 door)
        {
            door=default;
            if(returning ? !homeBay || travel-start>DoorTurn : !marketBay || end-travel>DoorTurn)return false;
            Route.SampleLocal(returning?start:end,returning?1:-1,out door,out _,out _);
            return true;
        }

        // A new itinerary can open midway through a turn or while already at
        // work. On a shared doorway sample the beginning of its approach.
        // A bay is available only if that whole turn is on dry pavement.
        internal bool DelayFirstArrival(float clock)
        {
            if(!homeBay && !marketBay)return false;
            float trip=(end-start)/stride;
            float t=Mathf.Repeat(clock+phase,2*trip+stop+.6f);
            float turn=DoorTurn/stride;
            bool home=t>=2*trip+stop-turn;
            if(home ? !homeBay : !marketBay || t<trip-turn || t>=trip+stop)return false;
            TrafficWait+=t-(home ? 2*trip+stop-turn : trip-turn);
            return true;
        }

        // Red lights need a waiting area beside the junction. Keeping a
        // walking interval free at the tip lets people leave the perpendicular
        // stripe even while the street in front of this walker is closed.
        float WaitingRoom=>1.18f+.16f*stride;
        internal bool SignalApproach(float travel,bool returning,out float edge)
        {
            float probe=travel+(returning?-WaitingRoom:WaitingRoom);
            edge=Route.PavementStop(probe,returning);
            return edge!=probe && (returning?edge>start:edge<end) && Route.PavementStop(travel,returning)==travel;
        }

        internal bool WaitForSignal(float previous,ref float travel,bool returning,float dt,float edge,bool makeRoom=false)
        {
            // On a late change of aspect stop in place. Neither this nor the
            // physical kerb test below may pull a person backwards.
            float stand=edge+(returning?WaitingRoom:-WaitingRoom);
            if(previous==0 && (returning?stand<=end:stand>=start) &&
                !Route.CrossingAhead(travel,stand,returning?-1:1,out _,out _))
            {
                TrafficWait+=Mathf.Abs(travel-stand)/stride;
                travel=stand;
                Motion=TownStreetMotion.Idle;
                return true;
            }
            if(previous==0)previous=travel;
            if(dt<=0 || Mathf.Abs(travel-previous)>dt*stride+.001f ||
                Route.PavementStop(previous,returning)!=previous)return false;
            float stop=returning?Mathf.Min(previous,stand):Mathf.Max(previous,stand);
            bool courtesy=false;
            // A short refuge may leave the next person against a red queue.
            // Share only the extra setback, at a walking pace. Keep both
            // feet on the pavement and never advance past the scheduled step.
            if(makeRoom && stop==previous)
            {
                float sign=returning?-1:1;
                float spare=sign*(edge-previous)-.85f;
                float step=Mathf.Min(.70f*dt,spare);
                if(step>0 && sign*(travel-previous)>0)
                {
                    if(step>=sign*(travel-previous))return false;
                    stop=previous+sign*step;
                    courtesy=stop!=previous;
                }
            }
            TrafficWait+=Mathf.Min(dt,Mathf.Abs(travel-stop)/stride);
            travel=stop;
            Motion=courtesy ? TownStreetMotion.Walk : TownStreetMotion.Idle;
            return true;
        }

        // Only the step that enters a crossing can be stopped. Charge the
        // unused part of that step. A queue may have consumed some time already.
        internal bool WaitAtKerb(float previous,ref float travel,bool returning,float dt)
        {
            float edge=Route.PavementStop(travel,returning);
            // A newly populated street has no previous foot sample. Only
            // consider a crossing reached within this very first stride.
            if(previous==0)previous=edge;
            // A held foot is sampled from two accumulating clocks. Keep
            // their sub-millimetre roundoff on the kerb, using the same
            // tolerance as the stride. Never recall a committed walker.
            if (travel==edge || Mathf.Abs(travel-previous)>dt*stride+.001f ||
                (returning ? previous<edge-.001f : previous>edge+.001f)) return false;
            TrafficWait+=Mathf.Min(dt,Mathf.Abs(travel-edge)/stride);
            travel=edge;
            Motion=TownStreetMotion.Idle;
            return true;
        }

        internal static uint Hash(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; return x ^ (x >> 16); }
        }

        internal static float Fraction(uint x) => (Hash(x) >> 8) / 16777216f;

        // The Han walk moves a planted sole 0.058 m per authored frame.
        // Local street matrices are in metres, even inside a scaled building.
        // Drive the gait from actual travel, including short turns and queues.
        // The older globe renderer uses planet coordinates and its own clock.
        internal float AnimationTime(float clock, Vector2 footprint, bool metres)
        {
            bool walking=Motion==TownStreetMotion.Walk;
            float elapsed=clock-lastSampleTime;
            if(walking)
            {
                float width=LabourPose.WidthFor(AgeClass);
                var delta=footprint-lastFootprint;
                if(metres && sampledPose && lastMotion==Motion && elapsed>=0 && elapsed<.5f &&
                   delta.sqrMagnitude<=1.44f)
                {
                    if(elapsed>0)walkTime+=delta.magnitude/(1.16f*width);
                }
                else walkTime=(clock-TrafficWait)*stride/(1.16f*width)+PoseOffset;
            }
            lastSampleTime=clock;
            lastFootprint=footprint;
            return walking ? walkTime : clock+PoseOffset;
        }

        internal void ResetAnimationBlend()=>sampledPose=false;

        internal static Vector4 SampleClip(Vector4 clip,bool smooth)
        {
            // Wrap inside this clip, never into the first key of another
            // action in the same atlas. Far silhouettes keep one texture tap.
            float phase=clip.y*clip.w;
            float i=Mathf.Floor(phase),f=phase-i;
            float key=clip.x+i;
            if(!smooth || f<.0001f || clip.y<=1)return new Vector4(key,key,1,0);
            return new Vector4(key,i+1>=clip.y?clip.x:key+1,f,0);
        }

        internal Vector4 BlendPose(Vector4 sample, float clock)
        {
            if (!sampledPose) { sampledPose = true; lastMotion = Motion; transitionAt = clock-1; }
            if (lastMotion != Motion)
            {
                transitionAt = clock; transitionFrom = Pose.z<.5f?Pose.x:Pose.y; lastMotion = Motion;
            }
            float age=clock-transitionAt;
            float t = age<0?1:Mathf.Clamp01(age / .16f);
            Pose = t >= 1 ? sample :
                new Vector4(transitionFrom, sample.z<.5f?sample.x:sample.y, t * t * (3 - 2 * t), 0);
            return Pose;
        }

        internal void ClampLaneToWalkable(ref float resolvedLane)
        {
            if (Route == null) return;
            if (Route.ModernSidewalk)
            {
                float sign = lane >= 0f ? 1f : -1f;
                float lo = Route.VisualHalfWidth * .75f;
                float hi = Route.VisualHalfWidth * .95f;
                resolvedLane = sign * Mathf.Clamp(Mathf.Abs(resolvedLane), lo, hi);
            }
            else
            {
                float cap = Route.Width * .65f;
                resolvedLane = Mathf.Clamp(resolvedLane, -cap, cap);
            }
        }

        // Reflect the existing trip at the current distance, keeping the
        // same resident, destination and pavement. Do not teleport to home.
        internal bool FleeAlongRoute(float now,float distance,bool returning)
        {
            if(Companion!=null || stride<=0 || end-start<.4f)return false;
            float progress=Mathf.Clamp(distance-start,0,end-start);
            if((returning ? end-start-progress : progress)<.6f)return false;
            float travel=(end-start)/stride,cycle=2*travel+stop+.6f;
            float desired=returning ? progress/stride : 2*travel+stop-progress/stride;
            TrafficWait+=Mathf.Repeat(now-TrafficWait+phase-desired,cycle);
            return true;
        }

        internal void ComputeScheduledState(float clock, out float distance, out float baseLane, out bool returning, out bool stationary)
        {
            Conversing=false;
            if (Companion!=null)
            {
                float walk=Mathf.Max(.2f,Mathf.Abs(end-start)/stride);
                float part=Mathf.Repeat(clock+phase,2f*walk+stop);
                bool home=part>=walk+stop;
                stationary=part>=walk && !home;
                Conversing=stationary && !AtNight;
                ConversationClock=part-walk+(TalkSide>0 ? stop*.5f : 0);
                distance=home ? Mathf.Lerp(end,start,(part-walk-stop)/walk) : Mathf.Lerp(start,end,part/walk);
                baseLane=lane;
                returning=home ? TalkSide<0 : TalkSide>0;
                Motion=stationary ? TownStreetMotion.Idle : TownStreetMotion.Walk;
                Carrying=false;
                return;
            }
            float travel = Mathf.Max(.2f, end - start) / stride;
            float time = Mathf.Repeat(clock + phase, 2 * travel + stop + .6f);
            bool outward = time < travel, atEnd = !outward && time < travel + stop;
            returning = !outward && !atEnd && time < 2 * travel + stop;
            stationary = !outward && !returning;
            Carrying = !AtNight && duty == TownStreetDuty.Porter && (outward || atEnd && time < travel + stop * .45f);
            distance = outward ? start + time * stride : returning ? end - (time - travel - stop) * stride : atEnd ? end : start;
            Motion = outward || returning ? TownStreetMotion.Walk :
                !AtNight && atEnd && duty != TownStreetDuty.Errand && duty != TownStreetDuty.Neighbour ? TownStreetMotion.Work : TownStreetMotion.Idle;
            baseLane = lane;
            if (Route.HasPassingRoom)
            {
                // Arrive on the side used for the next departure. A person
                // stopping on the centre line would obstruct both streams.
                // Short walks and landings at a zebra retain the central turn.
                float home=distance-start,market=end-distance;
                if(homeBay && home<DoorTurn)
                    baseLane=returning ? Mathf.SmoothStep(1,-1,home/DoorArc) : 1;
                else if(marketBay && market<DoorTurn)
                    baseLane=returning ? -1 : Mathf.SmoothStep(-1,1,market/DoorArc);
                else baseLane=(returning ? -1f : 1f)*Mathf.Clamp01(Mathf.Min(home,market)/.86f);
            }
        }

        internal bool CommitPlacement(float distance, float resolvedLane, bool returning, bool stationary, float scale,
            out Vector3 ground, out Quaternion frame, out Vector2 facing)
        {
            ClampLaneToWalkable(ref resolvedLane);
            ActiveLane = resolvedLane;
            bool placed = Route.Sample(distance, resolvedLane, scale, out Position, out facing, out ground, out frame);
            if (returning) facing = -facing;
            else if (stationary)
            {
                if (duty == TownStreetDuty.Neighbour && Route.ModernSidewalk)
                {
                    // Face conversational partner cleanly along the sidewalk
                    facing = -facing * pairedSide;
                }
                else
                {
                    float laneSign = resolvedLane >= 0 ? 1f : -1f;
                    float side = duty == TownStreetDuty.Neighbour ? -pairedSide : laneSign;
                    facing = new Vector2(facing.y, -facing.x) * side;
                }
            }
            return placed;
        }

        internal bool Place(float clock, float scale, out Vector3 ground, out Quaternion frame, out Vector2 facing)
        {
            ComputeScheduledState(clock, out float distance, out float baseLane, out bool returning, out bool stationary);
            return CommitPlacement(distance, baseLane, returning, stationary, scale, out ground, out frame, out facing);
        }
    }
}
