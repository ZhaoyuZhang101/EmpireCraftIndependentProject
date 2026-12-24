using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Commuter dispatched;
        CityBuilding incident;
        BridgeWeatherWatch bridgeWeather;
        bool wetDuty, attended;
        int checkedRiders=-1;
        float timeOnSite;
        internal int PatrolCarsDrawn {get;private set;}
        internal int RoadBeams {get;private set;}
        internal int Responses {get;private set;}
        internal bool PatrolResponding => dispatched?.Responding==true;
        internal Vector3 FirstPatrol {get;private set;}

        void CancelPatrolCall()
        {
            if(dispatched!=null)
            {
                dispatched.Responding=false;
                dispatched.AtScene=false;
                dispatched.BridgeDuty=false;
                dispatched=null;
            }
            incident=null;
            wetDuty=attended=false;
            checkedRiders=-1;
            timeOnSite=0;
        }

        // Respect existing traffic lights, queues, crossings and lane routes.
        // Assign one designated patrol to the nearest legal stop along those
        // routes. No second local graph, spawned vehicle or straight-line shortcut.
        void DispatchPatrol()
        {
            bool fire=surveyedIncident!=0 && recentIncident!=null;
            bool storm=plan.Layout.Bridges.Count>0 && bridgeWeather.Advance(StreetRainAmount,streetPools,streetDelta) && !fire;
            if(!fire && !storm)
            {
                if(checkedRiders>=0)CancelPatrolCall();
                return;
            }
            var target=fire ? recentIncident : null;
            if(incident==target && wetDuty==storm)
            {
                if(dispatched!=null)
                {
                    if(dispatched.AtScene)
                    {
                        timeOnSite+=streetDelta;
                        if(timeOnSite>=3.6f)
                        {
                            // Clear the lane and stay on patrol after one visit.
                            dispatched.Responding=dispatched.AtScene=dispatched.BridgeDuty=false;
                            dispatched=null;
                            attended=true;
                        }
                    }
                    return;
                }
                if(attended || checkedRiders==Riders.Count)return;
            }
            CancelPatrolCall();
            incident=target;
            wetDuty=storm;
            checkedRiders=Riders.Count;
            var destination=fire ? Plane(target.Centre) : default;
            if(storm)
            {
                float nearest=float.MaxValue;
                foreach(var bridge in plan.Layout.Bridges)
                {
                    if(bridge.Class==StreetClass.Rail)continue;
                    var point=Plane(bridge.Start-bridge.Axis*7);
                    var distance=(point-new Vector2(frame.Centre.x,frame.Centre.z)).sqrMagnitude;
                    if(distance>=nearest)continue;
                    destination=point;
                    nearest=distance;
                }
                if(nearest==float.MaxValue)return;
            }
            float best=float.MaxValue;
            foreach (var vehicle in Riders)
            {
                if (!vehicle.Patrol || vehicle.Line.Length<2)continue;
                float spacing=Mathf.Max(3f,vehicle.Line.Length/128);
                for(float delta=0;delta<vehicle.Line.Length;delta+=spacing)
                {
                    float stop=vehicle.S+delta;
                    var p=vehicle.Line.Point(stop);
                    if (ServingRail && rail.Crossing(p,3.5f))continue;
                    float distance=(p-destination).magnitude;
                    if (distance>160)continue;
                    float score=distance+delta*.017f;
                    if (score>=best) continue;
                    if (RoadBed(p)>.16f || vehicle.Line.SignalRoom(StreetSignals,streetTime,stop+vehicle.Half,0)<6) continue;
                    best=score;
                    dispatched=vehicle;
                    vehicle.ToIncident=delta;
                }
            }
            if(dispatched==null)return;
            dispatched.Responding=true;
            dispatched.BridgeDuty=storm;
            Responses++;
        }

        void DrawRoadLights(Commuter car,Matrix4x4 basis)
        {
            var centre=basis.MultiplyPoint3x4(Vector3.zero);
            bool dark=Town.IsNight;
            bool lit=dark || StreetRainAmount>=.46f || car.Responding;
            if (car.Patrol)
            {
                if(PatrolCarsDrawn==0)FirstPatrol=centre;
                ++PatrolCarsDrawn;
                Enqueue(WatchModel(WatchPiece.PatrolTrim),basis);
                for(int side=-1;side<=1;side+=2)
                {
                    var offset=new Vector3(side*.362f,1.512f,-.09f);
                    var pos=basis.MultiplyPoint3x4(offset+Vector3.up*.13f);
                    bool red=side<0;
                    bool rapid=car.Responding && !car.AtScene;
                    float pulse=DayNightPatrolLighting.PatrolPulse(streetTime,rapid,red);
                    if (pulse>(rapid?.55f:.29f))
                        Enqueue(WatchModel(WatchPiece.Beacons,red?0:1),basis*Matrix4x4.Translate(offset));
                    int hue=red?0xff3935:0x3476ff;
                    float spread=rapid?2.37f:1.13f;
                    WatchGlow(pos,spread,hue,pulse);
                    if (rapid || dark)
                        AddRadiance(pos,rapid?5.2f:3.15f,red?new Vector4(1,.044f,.033f,pulse):new Vector4(.089f,.26f,1,pulse));
                    if(streetFilm>.06f)
                        FloorGlint(basis.MultiplyPoint3x4(new Vector3(side*1.21f,.074f,0)),hue,
                            2.9f,pulse*streetFilm*.98f);
                }
                if(car.Responding && !car.AtScene)Hear(WorldCue.Siren,basis.MultiplyPoint3x4(Vector3.zero),116,.32f);
            }
            if(lit)DrawHeadlights(car,basis,centre);
        }

        void DrawHeadlights(Commuter car,Matrix4x4 basis,Vector3 centre)
        {
            Enqueue(WatchModel(WatchPiece.Headlamps,car.Bus?1:0),basis);
            Enqueue(WatchModel(WatchPiece.TailLamps,car.Bus?1:0),basis);
            var axis=basis.MultiplyVector(Vector3.forward);
            var right=basis.MultiplyVector(Vector3.right);
            var head=centre+axis*car.Half;
            var tail=centre-axis*car.Half;
            var eye=Vector3.up*(car.Bus?.86f:.65f);
            var floor=Vector3.up*.075f;
            float trail=Mathf.Min(2.2f,car.Speed*.21f);
            float wet=.29f+.48f*streetFilm;
            // Two narrow bands at wheel height convey moving traffic even on
            // a viaduct. Their length drops to zero when a car waits at red.
            for(int sign=-1;sign<=1;sign+=2)
            {
                var shift=right*(sign*(car.Bus?.785f:.61f));
                WatchGlow(head+shift+eye,.77f,0xfff4d5,.87f);
                WatchGlow(tail+shift+eye,.62f,0xff3521,.91f);
                WatchQuad(head+shift+floor+axis*1.81f,right*.96f,axis*2.49f,0xffecd2,wet,WatchEffect.Streak);
                if (trail>.08f)
                {
                    WatchQuad(tail+eye+shift-axis*trail*.45f,right*.17f,axis*trail,0xff3923,wet,WatchEffect.Streak);
                    if (streetFilm>.02f)
                        WatchQuad(tail+shift+floor-axis*1.14f,right*.52f,axis*1.35f,0xfe422b,
                            streetFilm*.58f,WatchEffect.Streak);
                }
            }
            ++RoadBeams;
            AddRadiance(head+axis*1.1f+eye,3.55f,new Vector4(1,.91f,.77f,.81f));
        }
    }
}
