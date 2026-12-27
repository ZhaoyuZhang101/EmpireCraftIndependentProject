using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly struct WatchPost
        {
            public readonly Vector3 Pole,Forward,Along;
            public readonly int Style, Circuit, Station;
            public readonly float Spacing;
            public readonly Quaternion Turn;
            public WatchPost(Vector3 pole,Vector3 forward,Vector3 along,int style,int circuit,int station,float spacing)
            {
                Pole=pole; Forward=forward; Along=along; Style=style; Circuit=circuit; Station=station; Spacing=spacing;
                Turn=Quaternion.LookRotation(Forward,Vector3.up);
            }
        }
        List<WatchPost> visibleLights=new(64),incomingLights=new(64);
        IEnumerator<int> lightingSurvey;
        Vector3 lightingCentre;
        float lightingReach;
        int lightingEra=-1;
        Mesh lightingBed;
        CityLightRail lightingRail;
        readonly CityStreetPaving.StreetMeasure lightSpacing=new();
        readonly Dictionary<ulong,TownCrowdResident> lampCrew=new();
        internal int LampFittings {get;private set;}
        internal int LampsOn {get;private set;}
        internal int LampLighters {get;private set;}
        internal int NightWalkers {get;private set;}
        internal int ShopLights {get;private set;}
        internal int AviationBeacons {get;private set;}
        internal Vector3 FirstLamp {get;private set;}
        internal Vector3 FirstNightWatch {get;private set;}
        internal bool LampSurveyReady => lightingSurvey==null && lightingReach>0;

        void ReleaseLighting()
        {
            ReleaseVerge();
            lightingSurvey?.Dispose();lightingSurvey=null;
            visibleLights.Clear();incomingLights.Clear();
            lightingReach=0;
            lightingBed=null;lightingRail=null;lightSpacing.Clear();
            lightingEra=-1;
            lampCrew.Clear();
            NightWalkers=LampFittings=LampsOn=LampLighters=ShopLights=AviationBeacons=0;
        }

        void SurveyLights(int era,CityStreetAccess access)
        {
            // A double-buffered local street survey. Never revisit all of a
            // metropolis's edges on wheel movement or a single change of hour.
            float extent=Mathf.Min(520,frame.Radius+106);
            var graph=plan.City.Graph;
            RefreshFrontage();
            if (lightingReach==0 || lightingEra!=era || (lightingCentre-frame.Centre).sqrMagnitude>145*145 ||
                lightingReach+20<extent || lightingBed!=streetBed || lightingRail!=lightRail ||
                vergeAccess!=access || vergeStripes!=ownStripes)
            {
                lightingSurvey?.Dispose();
                BeginVergeSurvey(access);
                lightingCentre=frame.Centre;
                lightingEra=era;
                lightingBed=streetBed;lightingRail=lightRail;
                lightSpacing.Clear();
                lightingReach=extent+84;
                incomingLights.Clear();
                var centre=new CityPoint(lightingCentre.x,lightingCentre.z);
                lightingSurvey=graph.EdgesNear(centre,centre,lightingReach).GetEnumerator();
            }
            if (lightingSurvey==null || !ReserveFrontage())return;
            int budget=74;
            while (budget-->0)
            {
                if(!lightingSurvey.MoveNext())
                {
                    lightingSurvey.Dispose();lightingSurvey=null;
                    (visibleLights,incomingLights)=(incomingLights,visibleLights);
                    (visibleVerge,incomingVerge)=(incomingVerge,visibleVerge);
                    return;
                }
                var edge=graph.Edges[lightingSurvey.Current];
                if (!edge.Alive || edge.Bridge || edge.Class==StreetClass.Rail ||
                    era<5 && edge.Class==StreetClass.Lane || era<4 && edge.Class==StreetClass.Street)continue;
                var a=graph.PA(edge);
                var b=graph.PB(edge);
                double length=CityPoint.Distance(a,b);
                bool avenue=era>=5 && edge.Class>=StreetClass.Arterial;
                if(length < (avenue ? .25 : 16))continue;
                var along=(b-a).Normalized;
                var inward=along.Perp;
                int style=era<4?0:era==4?1:edge.Era<4 || edge.Class is StreetClass.Street or StreetClass.Lane ? 3:2;
                double interval=style==2?31:style==3?26:style==1?23:29;
                int count=Math.Max(1,(int)Math.Round(length/interval)),first=0;
                double pitch=length/count,from=0,sign=1;
                var half=graph.PavedHalfWidth(edge.Class);
                if(avenue && (graph.Degree(edge.A)==2 || graph.Degree(edge.B)==2))
                {
                    var run=lightSpacing.Get(graph,edge);
                    if(run.Total<16)continue;
                    // One survey along an avenue, including fragments shorter
                    // than a normal light interval. Changing the camera crop
                    // must not move a light or put one at every control point.
                    from=run.From;
                    sign=run.To<run.From?-1:1;
                    pitch=run.Total/Math.Max(1,Math.Round(run.Total/interval));
                    first=(int)Math.Ceiling(Math.Min(run.From,run.To)/pitch-.500001);
                    count=(int)Math.Ceiling(Math.Max(run.From,run.To)/pitch-.500001);
                }
                else if(length<16)continue;
                int side=(edge.Id&1)==0?1:-1;
                for(int i=first;i<count;i++)
                {
                    double d=((i+.5)*pitch-from)*sign;
                    var q=a+along*d;
                    if((P(q)-lightingCentre).sqrMagnitude>(lightingReach+half+7)*(lightingReach+half+7))continue;
                    // A continuous avenue may pass a junction on a tiny
                    // subdivision. The bus-bay shifts only occur on blocks
                    // >=28 m, so those bases stay at least 9.22 m from an end.
                    if(era>=5 && (d<6 && graph.Degree(edge.A)>=3 ||
                        length-d<6 && graph.Degree(edge.B)>=3))continue;
                    int edgeSide=style>=2 && (i&1)==1?-side:side;
                    for(int attempt=0;attempt<2;attempt++,edgeSide=-edgeSide)
                    {
                        var sideward=inward*edgeSide;
                        // A modern alley is too narrow to put a post on its
                        // walking line. Prefer the outer shoulder on every arm.
                        bool reserved=era>=5;
                        // Keep both sides clear of the bus shelter, doors and
                        // boarding path even before transit planning finishes.
                        bool bay=reserved && edge.Class is not (StreetClass.Lane or StreetClass.Expressway)
                            && CityStreetFurniture.InBay(d,length,.13);
                        var foot=bay?(a+b)*.5+along*(edgeSide*4.78):q;
                        var p=foot+sideward*(reserved?half+.316:half-.35);
                        float ground=reserved ? .019f : .101f;
                        bool ok=LampFootClear(access,p,!reserved);
                        if(!ok && reserved && bay)
                        {
                            p=foot-along*(edgeSide*9.56)+sideward*(half+.316);
                            ok=LampFootClear(access,p,false);
                        }
                        if(!ok && reserved && .32+half*.163>=1.94)
                        {
                            // A broad pavement can hold the base inside its
                            // outward lip. Never assume the lip survived the
                            // adjacent roads' clipping at a bend or junction.
                            p=foot+sideward*(half-.252);
                            ground=.101f;
                            ok=LampFootClear(access,p,true,edge.Id);
                        }
                        if(!ok)continue;
                        var at=P(p,ground);
                        if((at-lightingCentre).sqrMagnitude>lightingReach*lightingReach)continue;
                        verge.Reserve(p,.33,CityStreetFurniture.Kind.Lamp);
                        incomingLights.Add(new WatchPost(at,P(sideward*-1),P(along),style,edge.Id+(i/2)*31,i,(float)pitch));
                        break;
                    }
                    if(era>=4 && streetBed)SurveyVerge(access,edge,a,along,length,d,i);
                }
            }
        }

        bool LampFootClear(CityStreetAccess access,CityPoint p,bool pavement,int outerLip=-1)
        {
            var g=plan.City.Graph;
            // Reject every road interior, including an unrelated one of
            // greater width. Only the outside 42 cm of a walk is admissible.
            if(!verge.ClearAt(p,CityStreetFurniture.Kind.Lamp) ||
                !changingFronts.ClearAt(p,CityStreetFurniture.Kind.Lamp) ||
                g.InPaving(p,pavement?-.42:.276) || g.Blocked(p.X,p.Y) ||
                access.Parcels.Blocked(p,p,.36) || lightRail?.Occupied(p,p,.35)==true ||
                plan.Layout.HeritageObstructs(p,.36) || access.Crops?.Blocked(p,p,.36)==true ||
                furnitureClearance?.Blocked(p,p,.18)==true ||
                plan.City.Site.Terrain?.IsWater(p.X,p.Y)==true ||
                NearGateHouse(p,.36) || SealedByWall(p,p,AllGateFaces))return false;
            if(outerLip>=0)
            {
                foreach(int id in g.EdgesNear(p,p,17))
                {
                    if(id==outerLip)continue;
                    var other=g.Edges[id];
                    if(CityGeometry.SegmentDistance(p,g.PA(other),g.PB(other),out _)<
                        g.PavedHalfWidth(other.Class)+.276)return false;
                }
            }
            foreach(var join in surveyed)
            {
                var line=join.Path(site.Key);
                double half=join.A==site.Key?join.HalfA:join.HalfB;
                for(int i=1;i<line.Length;i++)
                    if(CityGeometry.SegmentDistance(p,line[i-1],line[i],out _)<half+.218)return false;
            }
            return true;
        }

        static Vector4 LampColour(int style) => style switch
        {
            0=>new Vector4(1,.42f,.11f,.85f), 1=>new Vector4(1,.54f,.21f,1.04f),
            2=>new Vector4(.74f,.86f,1,1.02f),_=>new Vector4(1,.49f,.14f,.91f)
        };
        static int LampHue(int style) => style==2?0xd8edff:style==3?0xffbb65:0xffb05b;

        void FloorGlint(Vector3 foot,int hue,float radius,float amount)
        {
            if (amount<=.006f)return;
            var ahead=new Vector3(frame.Forward.x,0,frame.Forward.z).normalized;
            if(ahead.sqrMagnitude<.6f)ahead=Vector3.Cross(frame.Right,Vector3.up).normalized;
            var side=Vector3.Cross(ahead,Vector3.up);
            WatchQuad(foot,side*(radius*.41f),ahead*radius,hue,amount,WatchEffect.Streak,streetTime*.91f);
        }

        // Keep historical lamplighters with the night watch. Modern
        // fittings need the signs and bus platforms published this frame.
        void DrawModernStreetLights()
        {
            if(plan.Era>=5)DrawMunicipalLights(true);
        }

        void DrawMunicipalLights(bool afterTransit=false)
        {
            if(!afterTransit && plan.Era>=5 && districtOwner==null)return;
            LampFittings=LampsOn=LampLighters=NightWalkers=0;
            StreetBenches=StreetBins=ModernLampFittings=0;
            FirstStreetBench=FirstStreetBin=default;
            patrolMask=0;
            if (Town==null || districtOwner!=null || frame.PixelsPerMetre<2.1f || site.Population<1)return;
            double hour=FortificationGateController.Hour(Town.GameDay,site.Location.Longitude);
            if (Town.IsNight && plan.Era<5 && !martialLaw) DrawNightRound(hour);
            if (plan.Era<2 || plan.Era<4 && !Town.HasStreetLamps)return;
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null)return;
            SurveyLights(plan.Era,access);
            DrawVerge();
            bool detail=frame.PixelsPerMetre>=7;
            foreach (var post in visibleLights)
            {
                var pos=post.Pole;
                if (!frame.Visible(pos+Vector3.up*3,7)) continue;
                if (LampFittings==0) FirstLamp=pos;
                ++LampFittings;
                if(post.Style>=2)++ModernLampFittings;
                var pose=Matrix4x4.TRS(pos,post.Turn,Vector3.one);
                Enqueue(WatchModel(WatchPiece.Pole,post.Style,detail),pose);
                if(post.Style==1 && hour>16 && hour<20 && !martialLaw)DrawLamplighter(post,hour);
                if(!DayNightPatrolLighting.Lit(post.Style,hour,Town.IsNight,post.Circuit,post.Station))continue;
                ++LampsOn;
                Enqueue(WatchModel(WatchPiece.Lamp,post.Style),pose);
                var bulb=pose.MultiplyPoint3x4(CityWatchArt.LampSocket(post.Style));
                var hue=LampHue(post.Style);
                float radius=post.Style==2?11.76f:post.Style==3?8.1f:5.79f;
                AddRadiance(bulb,radius,LampColour(post.Style));
                WatchGlow(bulb,radius*.24f,hue,post.Style==2?.49f:.59f);
                var pool=pos+post.Forward*(post.Style==2?2.28f:.93f)+Vector3.up*.06f;
                float spread=radius*.51f;
                WatchQuad(pool,Vector3.right*spread,Vector3.forward*spread,hue,.17f,WatchEffect.Glow);
                if(streetFilm>.04f)FloorGlint(pool,hue,radius*.49f,streetFilm*.47f);
            }
        }

        void DrawLamplighter(WatchPost post,double hour)
        {
            if (actors==null || LampLighters>=4 || frame.PixelsPerMetre<3.2f) return;
            float dt=(float)((hour-DayNightPatrolLighting.ServiceHour(post.Circuit,post.Station))*
                (FlatSolarClock.SecondsPerDayAtNormalSpeed/24d));
            // Midnight reloads reconstruct each lamp from its service hour.
            // Only the visits still in progress need an actual street actor.
            if(dt< -6.65f || dt>1.24f)return;
            int slot=LampLighters++;
            bool working=dt>=-.73f;
            float walk=Mathf.Clamp01((-dt-.73f)/5.92f);
            var approach=post.Pole+post.Forward*.81f;
            var pos=approach-post.Along*(walk*Mathf.Min(post.Spacing*.41f,9.6f));
            var rot=Quaternion.LookRotation(working?-post.Forward:post.Along);
            var body=Matrix4x4.TRS(pos,rot,Vector3.one);
            // The draw slot changes with the camera. Bind the coat, gait and
            // rain preference to the actual pair of posts visited instead.
            ulong id=((ulong)(uint)post.Circuit<<32)|(uint)(post.Station/2);
            if (!lampCrew.TryGetValue(id,out var hand))
            {
                if(lampCrew.Count>=96)lampCrew.Clear();
                uint key=unchecked((uint)site.Key*1811+(uint)post.Circuit*389+(uint)(post.Station/2)*101);
                lampCrew[id]=hand=new TownCrowdResident("点灯人",
                    TownCrowdResident.Hash(key),TownProfession.Smith,false,true);
            }
            hand.Motion=working?TownStreetMotion.Work:TownStreetMotion.Walk;
            var action=working?LabourCycle.Inspect:LabourCycle.None;
            actors.Add(hand,920+slot,body,streetTime,action);
            var grip=actors.WatchGripAt(body,hand,false,working);
            float angle=working?Mathf.Sin(Mathf.PI*Mathf.Clamp01((dt+.73f)/1.97f))*9:39;
            Enqueue(WatchModel(WatchPiece.Lighter),grip*Matrix4x4.Rotate(Quaternion.Euler(angle,0,0)));
        }

        // Commit only the accepted part of the route clock. A closed
        // threshold is never crossed by catching up after a wait. At the
        // end of a round the guard turns in place before walking back.
        bool PatrolStep(ref GuardTrack watch,bool strike,out Vector3 goal,out Vector3 direction)
        {
            var path=watch.Route;
            float travel=Mathf.Repeat(watch.Travel+(strike?0:streetDelta*1.15f),2*path.Length);
            goal=watch.Feet;
            var from=new Vector2(watch.Feet.x,watch.Feet.z);
            float distance;
            Vector2 feet;
            for(int k=0;;k++)
            {
                bool returning=travel>path.Length;
                distance=returning?2*path.Length-travel:travel;
                path.SampleLocal(distance,.47f,out feet,out var facing,out _);
                if(returning)facing=-facing;
                direction=new Vector3(facing.x,0,facing.y);
                if(direction.sqrMagnitude<.1f)return false;
                if(!GateEntry(from,feet,.39f,!watch.Placed))break;
                if(watch.Placed)return true;
                // Newly observed during curfew. Place the patrol on the near
                // kerb of its own route, never silently advance through a gate.
                if(k>=96)return false;
                travel=Mathf.Repeat(travel-.4f,2*path.Length);
            }
            if(watch.Placed && (strike || Mathf.Abs(Mathf.DeltaAngle(watch.Yaw,WatchYaw(direction)))>48))return true;
            var local=OnLot(feet);
            float y=GateDeck(local,path.SurfaceHeight(distance)+(float)plan.Layout.BridgeHeight(local));
            goal=new Vector3(feet.x,y,feet.y);
            watch.Travel=travel;
            return true;
        }

        void DrawNightRound(double hour)
        {
            if(actors==null || frame.PixelsPerMetre<3.2f)return;
            bool ready=routes?.Ready==true && routes.Routes.Count!=0;
            int count=Mathf.Min(patrolPositions.Length,duty.Count-nextGuard);
            if(ready)count=Mathf.Min(count,routes.Routes.Count);
            else
            {
                // A detached TownCrowdRoute owns local metres, not A* nodes.
                // Finish visible rounds while a replacement survey is pending.
                int keep=0;
                while(keep<count && lastPosts.ContainsKey((WatchDuty.Patrol,default,keep)))keep++;
                count=keep;
            }
            bool gas=plan.Era==4;
            bool strike=!gas && DayNightPatrolLighting.Striking(hour);
            if(!strike)heardStroke=false;
            for(int i=0;i<count;i++)
            {
                var member=ClaimWatch(WatchDuty.Patrol,default,i);
                var watch=WatchTrack(member,WatchDuty.Patrol,default);
                // New routes may be published while this patrol is moving.
                // Additions and changes in headcount must not change its street.
                var path=watch.Route;
                if(path==null || ready && !frame.Visible(watch.Feet,12) && !routes.Routes.Contains(path))
                {
                    if(!ready)continue;
                    path=routes.Routes[i*routes.Routes.Count/count];
                    if(path.Length<4)continue;
                    watch.Route=path;
                    watch.Placed=false;
                    watch.Travel=Mathf.Repeat(streetTime*1.15f+(i+.36f)*13.11f,path.Length*2);
                }
                if(!PatrolStep(ref watch,strike,out var goal,out var direction))
                {
                    currentWatch[member.Identity]=watch;
                    continue;
                }
                watch.Crew??=new TownCrowdResident(gas?"巡街警员":"夜巡更夫",TownCrowdResident.Hash((uint)Uniform(member)),
                    gas?TownProfession.Scholar:TownProfession.Porter,false,true);
                var body=PlaceWatch(member,ref watch,goal,direction,1.65f);
                var pos=watch.Feet;
                patrolPositions[i]=new CityPoint(pos.x,pos.z);
                patrolMask|=1<<i;
                if(!frame.Visible(pos,3.6f))continue;
                var person=watch.Crew;
                militaryFigures.Add((member,pos,"夜巡"));
                person.Motion=strike?TownStreetMotion.Work:watch.Moving?TownStreetMotion.Walk:TownStreetMotion.Idle;
                person.AtNight=true;
                actors.Add(person,930+i,body,streetTime,strike?LabourCycle.Sort:LabourCycle.None);
                var light=actors.WatchGripAt(body,person,true,strike);
                Enqueue(WatchModel(WatchPiece.Lantern),light);
                var bulb=light.MultiplyPoint3x4(new Vector3(0,-.32f,.324f));
                AddLantern(bulb,3.87f);
                WatchGlow(bulb,.91f,0xff9e42,.71f);
                if(!gas) Enqueue(WatchModel(WatchPiece.Clapper),actors.WatchGripAt(body,person,false,strike));
                if(strike)
                {
                    if(!heardStroke)Hear(WorldCue.Clapper,pos,58,.32f);
                    heardStroke=true;
                    float pulse=(float)((hour-Math.Floor(hour))/.17);
                    float spread=.17f+1.48f*pulse;
                    WatchQuad(pos+Vector3.up,frame.Right*spread,frame.Up*spread,0xf2d7a0,
                        (1-pulse)*.71f,WatchEffect.Wave);
                }
                if(NightWalkers==0) FirstNightWatch=pos;
                NightWalkers++;
            }
        }

        void DrawNightFrontage(CityBuilding building,Vector3 at,Quaternion rot,float width,float depth,float height)
        {
            if(building.Construction>0 || frame.PixelsPerMetre<2.55f || Town?.UnderSiegeBlockade==true)return;
            int key=Math.Abs((int)(at.x*.713f+at.z*1.17f));
            bool landmark=building.Landmark!=CityLandmarkKind.None;
            bool beacon=landmark ? building.Landmark is CityLandmarkKind.DecoTower or CityLandmarkKind.HelixTower
                or CityLandmarkKind.SkyBridge or CityLandmarkKind.ForestTower or CityLandmarkKind.Observatory :
                height>36 && building.Kind is CityBuildingKind.Highrise or CityBuildingKind.Slab;
            if(plan.Era>=5 && beacon)
            {
                float beat=Mathf.Repeat(WatchTime*.56f+(key%11)*.089f,1);
                if(beat<.32f)
                {
                    var roof=building.Landmark==CityLandmarkKind.SkyBridge ?
                        at+rot*new Vector3(-.257f*width,height,-.0476f*depth) : at+Vector3.up*height;
                    Enqueue(WatchModel(WatchPiece.RoofLight),Matrix4x4.TRS(roof,rot,Vector3.one));
                    WatchGlow(roof+Vector3.up*.83f,.85f,0xfe3730,.94f);
                    ++AviationBeacons;
                }
            }
            if(landmark || frame.PixelsPerMetre<3.8f || MetroEntrance(building))return;
            var front=at+rot*new Vector3(0,.63f,-depth*.5f-.03f);
            if (building.Kind==CityBuildingKind.Factory)
            {
                Enqueue(WatchModel(WatchPiece.Foundry),Matrix4x4.TRS(front,rot,Vector3.one));
                AddLantern(front+Vector3.up*.54f,4.6f);
                WatchGlow(front+Vector3.up*.54f,2.61f,0xee5820,.91f);
            }
            else if (plan.Era>=5 && width>6 && building.Kind is CityBuildingKind.Market or CityBuildingKind.TradeMarket
                or CityBuildingKind.Midrise or CityBuildingKind.Highrise)
            {
                var sign=front+Vector3.up*2.46f;
                int colour=key%3;
                Enqueue(WatchModel(WatchPiece.Neon,colour),Matrix4x4.TRS(sign,rot,Vector3.one));
                WatchGlow(sign+Vector3.up*.21f,1.16f,colour==0?0x479ccd:colour==1?0xfa699e:0xffbe58,.47f);
                ++ShopLights;
            }
        }
    }
}
