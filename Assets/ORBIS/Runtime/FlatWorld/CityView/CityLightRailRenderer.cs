using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using static Orbis.Flat.CityLightRailArt;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // The service outlives an individual pavement window. A wheel zoom
        // must not reset a train, its direction or the people walking to it.
        internal sealed class StreetTram
        {
            internal readonly CityLightRail.Run Trip;
            internal readonly TownCrowdResident[] Fares;
            internal readonly Vector2 Low,High;
            internal readonly float Deck;
            internal bool Parked,Waiting;
            internal CityLightRail.Line Line=>Trip.Line;
            internal Vector2 Centre=>Plane(Line.At(Trip.Metres));
            internal Vector2 Forward=>Plane(Line.Along(Trip.Metres))*Trip.Direction;
            internal StreetTram(CityLightRail.Line line)
            {
                Trip=new CityLightRail.Run(line);
                Fares=new TownCrowdResident[2*line.Stops.Count];
                // The tread on the industrial tram sits only 18 mm above
                // the stone channel. The high route clears freight traffic.
                Deck=line.Elevated?(float)CityLightRail.Deck:-.063f;
                Low=High=Plane(line.Points[0]);
                foreach(var p in line.Points)
                {
                    Low=Vector2.Min(Low,Plane(p));
                    High=Vector2.Max(High,Plane(p));
                }
            }
            internal bool Near(Vector3 at,float radius)=>at.x+radius>=Low.x && at.z+radius>=Low.y &&
                at.x-radius<=High.x && at.z-radius<=High.y;
            internal string Status(int number=-1)
            {
                string line=Line.Elevated?"高架轻轨":"有轨电车";
                string heading=$"{line} {Line.Number} 线";
                if(number>=0)
                {
                    var stop=Line.Stops[number];
                    string transfer=stop.Interchange>0?$" · 换乘地铁 {stop.Interchange} 线":"";
                    string next=Parked?"夜间停运":Trip.Station!=number?"候车":
                        Trip.Doors?"到站上下客":Waiting?"礼让通行":$"{Math.Ceiling(Trip.SecondsToPlatform)} 秒到站";
                    return $"{heading} · 第 {number+1} 站{transfer} · {next}";
                }
                string state=Parked?"停运":Waiting?"礼让通行":Trip.Doors?"停站上下客":
                    $"{Trip.Speed*3.6:F0} 公里/时 · 下一站 第 {Trip.Station+1} 站";
                return $"{heading} · {Trip.Passengers} 人 · {state}";
            }
        }

        readonly List<StreetTram> streetTrams=new(3);
        readonly Dictionary<(LightRailPart,bool,bool,int),Mesh> tramModels=new();
        Task<CityLightRail> railSurvey;
        CityLightRailPiers[] tramSupports;
        CityLightRail lightRail;
        bool railUnavailable;
        internal IReadOnlyList<StreetTram> StreetTrams=>streetTrams;
        internal int TramCoaches {get;private set;}
        internal int TramStops {get;private set;}
        internal int TramCustomers {get;private set;}
        internal int TramPortals {get;private set;}
        internal int TramSupports {get;private set;}
        internal int TramPieces {get;private set;}
        internal int TramLamps {get;private set;}
        internal int TramDoorsAtLift {get;private set;}
        internal int TramWalksAtStreet {get;private set;}
        bool HasSurfaceTram=>streetTrams.Count>0 && !streetTrams[0].Line.Elevated;

        void ReleaseLightRail()
        {
            foreach(var mesh in tramModels.Values)
            {
                if(!mesh)continue;
                groups.Remove(mesh);
                ReleaseModel(mesh);
            }
            tramModels.Clear();
            streetTrams.Clear();
            lightRail=null;
            tramSupports=null;
            railSurvey=null;
            railUnavailable=false;
        }

        bool ReadLightRail()
        {
            if(lightRail!=null)return streetTrams.Count>0;
            if(railUnavailable || plan.Era<4 || plan.City.Population<9000 || plan.City.Contracts!=null ||
                plan.City.Site.UnwalledVillage)return false;
            lightRail=plan.Layout.PublishedLightRail;
            if(lightRail==null)
            {
                if(railSurvey==null)
                {
                    // Normally the atlas has already measured it. A direct
                    // jump from space still never does that work on a frame.
                    var snapshot=plan;
                    railSurvey=Task.Run(()=>snapshot.Layout.LightRail(snapshot.City));
                }
                if(!railSurvey.IsCompleted)return false;
                if(!railSurvey.IsCompletedSuccessfully)
                {
                    railUnavailable=true;
                    if(railSurvey.Exception!=null)Debug.LogException(railSurvey.Exception.GetBaseException());
                    return false;
                }
                lightRail=railSurvey.Result;
            }
            railSurvey=null;
            foreach(var line in lightRail.Lines)
            {
                var service=new StreetTram(line);
                if(line.Number>1)service.Trip.Advance(15.7*(line.Number-1));
                streetTrams.Add(service);
            }
            if(streetTrams.Count==0)return false;
            // A new lift can displace a pole or a small shelter.
            platformBed=signBed=null;
            return true;
        }

        void TramPiece(LightRailPart part,Matrix4x4 placement,bool high,bool close,int number=0)
        {
            var key=(part,high,close,number);
            if(!tramModels.TryGetValue(key,out var mesh))
            {
                BuiltModel();
                tramModels.Add(key,mesh=CityLightRailArt.Build(part,high,close,number));
            }
            Enqueue(mesh,placement);
            TramPieces++;
        }

        // The tram only controls its own median. A walker already off the
        // kerb gets priority, using the same swept crossing as street buses.
        bool TramCrossing(Vector2 a,Vector2 b)
        {
            var train=streetTrams[0];
            var at=train.Centre;
            if((at-a).sqrMagnitude>52*52)return false;
            float half=(float)CityLightRail.TrainHalf+.54f;
            float range=train.Trip.Doors?0:Mathf.Clamp((float)train.Trip.Speed*1.98f,2.4f,21.4f);
            return AcrossVehicle(a,b,at,train.Forward,half,half+range,1.74f);
        }

        bool YieldOnRails(StreetTram train)
        {
            if(train.Line.Elevated || train.Trip.Doors)return false;
            var dir=train.Forward;
            var nose=train.Centre+dir*7.76f;
            if(!frame.Visible(new Vector3(nose.x,1,nose.y),15))return false;
            if(PedestrianAhead(nose,dir,1.49f+(float)train.Trip.Speed*streetDelta,1.34f))return true;
            foreach(var wagon in vehicles)
            {
                var d=new Vector2(wagon.centre.x,wagon.centre.z)-nose;
                float front=Vector2.Dot(d,dir);
                if(front>0 && front<5.6f && Mathf.Abs(d.x*dir.y-d.y*dir.x)<2.61f)return true;
            }
            return false;
        }

        void DrawLightRail()
        {
            TramCoaches=TramStops=TramCustomers=TramPortals=TramSupports=TramPieces=TramLamps=0;
            TramDoorsAtLift=TramWalksAtStreet=0;
            if(!ReadLightRail())return;
            int minute=LocalMinute();
            bool night=Town?.IsNight==true || minute<328 || minute>=1152;
            bool close=frame.PixelsPerMetre>=10;
            foreach(var service in streetTrams)
            {
                var trip=service.Trip;
                bool high=service.Line.Elevated;
                bool open=Town?.UnderSiegeBlockade!=true &&
                    (high?minute>=305 && minute<1425:minute>=326 && minute<1350);
                // The last run reaches a platform and completes its door
                // cycle. Closing time never strands a train between stops.
                service.Waiting=YieldOnRails(service);
                if(open)service.Parked=false;
                double dt=service.Waiting?0:streetDelta;
                if(!open && trip.Doors && (trip.Pause<=dt+.001 || trip.Departures==0 &&
                    trip.Pause==CityLightRail.Run.Dwell))
                {
                    service.Parked=true;
                    if(trip.Pause<CityLightRail.Run.Dwell)dt=Math.Max(0,trip.Pause-.0001);
                    else dt=0;
                }
                double previousTravel=trip.Travel;
                trip.Advance(dt);
                if(!service.Near(frame.Centre,frame.Radius+32))continue;
                // A new approach can close an entire viaduct reservation.
                // Wait for a continuous safe sheet before showing its deck.
                if(high && (tramSupports==null || tramSupports[service.Line.Number-1].Seats.Length==0))continue;
                DrawGuideway(service,close);
                for(int i=0;i<service.Line.Stops.Count;i++)
                {
                    var stop=service.Line.Stops[i];
                    if(frame.Visible(P(stop.Point,service.Deck+2),22))
                        DrawTramStop(service,i,stop,close,night);
                }
                var train=P(service.Line.At(trip.Metres),service.Deck+2);
                if(frame.Visible(train,13))
                {
                    if(!service.Parked && trip.Pause<=0)RollingRail(train,(float)(trip.Travel-previousTravel),94,.36f);
                    DrawStreetTram(service,close,night);
                }
            }
        }

        void DrawGuideway(StreetTram service,bool close)
        {
            var line=service.Line;
            bool high=line.Elevated;
            float deck=service.Deck;
            for(int n=1;n<line.Points.Count;n++)
            {
                var a=P(line.Points[n-1],deck);
                var b=P(line.Points[n],deck);
                var along=b-a;
                float length=along.magnitude;
                if(length<.001f || !frame.Visible((a+b)*.5f,length*.5f+6))continue;
                int count=Mathf.CeilToInt(length/(close?WaySpan:23f));
                float size=length/count;
                var scale=new Vector3(1,1,size/WaySpan);
                var turn=Quaternion.LookRotation(along);
                along/=count;
                for(int i=0;i<count;i++)
                {
                    var mid=a+along*(i+.5f);
                    if(!frame.Visible(mid,size*.5f+5.7f))continue;
                    TramPiece(LightRailPart.Way,Matrix4x4.TRS(mid,turn,scale),high,close);
                }
            }
            // Industrial tram masts still use their original stations. An
            // elevated line never reverts to unchecked planning anchors.
            var piers=high?tramSupports?[line.Number-1]?.Seats:null;
            int countFeet=high?(piers?.Length??0):line.Supports.Count;
            for(int i=0;i<countFeet;i++)
            {
                double metres=high?piers[i].Metres:line.Supports[i];
                var centre=P(line.At(metres),deck);
                var tangent=line.Along(metres);
                double foot=high?piers[i].Foot:metres;
                var footAxis=foot==metres?tangent:line.Along(foot);
                var wing=high?piers[i].Wing(footAxis):default;
                float half=(float)wing.Length;
                if(!frame.Visible(centre,8.9f+half+(float)Math.Abs(foot-metres)))continue;
                int side=1;
                if(high)
                    foreach(var stop in line.Stops)
                        if(Math.Abs(stop.Distance-metres)<CityLightRail.PlatformHalf+1){side=stop.Side;break;}
                var facing=Quaternion.LookRotation(P(tangent)*side);
                var pose=Matrix4x4.TRS(centre,facing,Vector3.one);
                if(half<=0 && foot==metres)TramPiece(LightRailPart.Support,pose,high,close);
                else
                {
                    // The catenary mast sits over the bearing. Keep both
                    // bases on their surveyed positions when the bracket
                    // reaches along the rails or the portal crosses at skew.
                    TramPiece(LightRailPart.Portal,pose,true,close);
                    var root=foot==metres?centre:P(line.At(foot),deck);
                    if(foot!=metres)
                    {
                        var span=centre-root;
                        TramPiece(LightRailPart.Cantilever,Matrix4x4.TRS(root,Quaternion.LookRotation(span),
                            new Vector3(1,1,span.magnitude)),true,close);
                    }
                    if(half>0)
                    {
                        var cap=Matrix4x4.TRS(root,Quaternion.LookRotation(P(wing.Perp)),Vector3.one);
                        TramPiece(LightRailPart.Lintel,cap*Matrix4x4.Scale(new Vector3(half,1,1)),true,close);
                        TramPiece(LightRailPart.Column,cap*Matrix4x4.Translate(Vector3.left*half),true,close);
                        TramPiece(LightRailPart.Column,cap*Matrix4x4.Translate(Vector3.right*half),true,close);
                    }
                    else TramPiece(LightRailPart.MedianColumn,Matrix4x4.TRS(root,
                        Quaternion.LookRotation(P(footAxis)),Vector3.one),true,close);
                }
                TramSupports++;
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                double metres=sign<0?1.06:line.Length-1.06;
                var centre=P(line.At(metres),deck);
                if(!frame.Visible(centre,2))continue;
                TramPiece(LightRailPart.Terminal,Matrix4x4.TRS(centre,
                    Quaternion.LookRotation(P(line.Along(metres))*sign),Vector3.one),high,close);
            }
        }

        static Matrix4x4 PlatformBasis(StreetTram service,CityLightRail.Stop stop) =>
            Matrix4x4.TRS(P(stop.Point,service.Deck),Quaternion.LookRotation(P(stop.Along)*stop.Side),Vector3.one);

        void DrawTramStop(StreetTram service,int index,CityLightRail.Stop stop,bool close,bool night)
        {
            var line=service.Line;
            var platform=PlatformBasis(service,stop);
            TramPiece(LightRailPart.Platform,platform,line.Elevated,close,line.Number);
            TramStops++;
            var landing=platform.inverse.MultiplyPoint3x4(P(stop.Access,service.Deck));
            if(line.Elevated)
            {
                float end=landing.x-1.273f;
                var bridge=Matrix4x4.TRS(new Vector3((4.018f+end)*.5f,0,landing.z),Quaternion.identity,
                    new Vector3((end-4.018f)/8,1,1));
                TramPiece(LightRailPart.Walkway,platform*bridge,true,close);
                TramPiece(LightRailPart.Lift,platform*Matrix4x4.Translate(landing),true,close,line.Number);
                void Guard(float a,float b)
                {
                    var m=Matrix4x4.TRS(new Vector3(4.01f,0,(a+b)*.5f),Quaternion.identity,
                        new Vector3(1,1,b-a));
                    TramPiece(LightRailPart.Rail,platform*m,true,close);
                }
                Guard(-11.783f,landing.z-1.22f);
                Guard(landing.z+1.22f,11.783f);
                TramPortals++;
            }
            if(night && frame.PixelsPerMetre>4)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var light=platform.MultiplyPoint3x4(new Vector3(2.86f,3.87f,sign*7.85f));
                    AddRadiance(light,4.87f,line.Elevated?new Vector4(.79f,.91f,1,.84f):new Vector4(1,.66f,.33f,.79f));
                }
            }
            DrawTramExchange(service,index,platform,landing,close);
        }
    }
}
