using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        internal bool MayVisitStation=>nav && host.StreetViewEnabled && FlatCityMaps && activeBattle==null;

        internal void VisitStation(TownSite target)
        {
            if(!MayVisitStation || target==null || target.Scale<=0 ||
                CityMaps?.Access(target.Key)?.Station is not CityPoint at)return;
            var position=new Vector2((float)at.X,(float)at.Y);
            if(InStreets && streetView.Site.Key==target.Key && streetView.ServingRail)
            {
                var railway=streetView.Railway;
                position=railway.Point(railway.Platform,railway.Covered?0:-4f);
            }
            farmVisit=null;
            CloseCityWindow();
            nav.EndPartyTracking();
            if(nav.IsAtlas)nav.GoGlobe(host.CalendarDay);
            nav.BeginTownView(target.Offset(position*CityViewTerrain.TownMetresPerCityMetre),
                VisitScale(target,14),host.CalendarDay);
            refreshIn=0;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        CityStreetRail rail;
        internal CityStreetRail Railway=>rail;
        internal bool ServingRail=>rail?.Active==true;
        internal int CoachesDrawn {get;private set;}

        void ClearRail() { rail=null;CoachesDrawn=0;ReleaseMainline(); }

        bool RailAt(Vector2 screen,out string label)
        {
            label=null;
            if(!ServingRail)return false;
            var p=frame.Ground(screen,1.82f);
            if(rail.Covered)return TimetableAt(p,out label);
            var d=new Vector2(p.x,p.z)-rail.Point(rail.Centre);
            if(Mathf.Abs(Vector2.Dot(d,rail.Axis))>CityStreetRail.HalfTrain ||
                Mathf.Abs(Vector2.Dot(d,rail.Right))>1.5f)return TimetableAt(p,out label);
            if(MainlineDwell){label=MainlineSummary();return true;}
            string kind=rail.Modern?"市郊电车":"蒸汽客车";
            string state=rail.Doors?"停站上下客":rail.AtTerminal?"折返":$"{rail.Speed*3.6f:F0} 公里/时";
            label=$"{site.Name}站 · {kind} · {rail.Passengers} 人 · {state}";
            return true;
        }

        bool HoldTrain()
        {
            if(rail.Covered || rail.Pause>0)return false;
            if(rail.AwaitBarrier)return true;
            bool InWay(Vector2 at,float radius)
            {
                var d=at-rail.Point(rail.Centre);
                float ahead=Vector2.Dot(d,rail.Axis)*rail.Side;
                return ahead>0 && ahead<CityStreetRail.HalfTrain+radius+3 &&
                    Mathf.Abs(Vector2.Dot(d,rail.Right))<1.46f+radius;
            }
            foreach(var wagon in vehicles)
                if(InWay(new Vector2(wagon.centre.x,wagon.centre.z),2.82f))return true;
            foreach(var car in Riders)
            {
                float radius=Mathf.Abs(Vector2.Dot(car.Dir,rail.Right))*car.Half+car.Width;
                if(InWay(car.At,radius))return true;
            }
            return false;
        }

        bool BarrierOccupied(CityStreetRail.LevelCrossing gate)
        {
            if(!gate.Warning || gate.Closed>=1)return false;
            // Stop new arrivals outside both arms, but let a bus already
            // past its line leave before swinging either arm across it.
            bool OnDeck(Vector2 at,Vector2 along,float half,float width)
            {
                var p=at-rail.Origin;
                float x=Mathf.Abs(Vector2.Dot(along,rail.Right));
                float z=Mathf.Abs(Vector2.Dot(along,rail.Axis));
                float alongTrack=Vector2.Dot(p,rail.Axis);
                float extent=z*half+x*width;
                return Mathf.Abs(Vector2.Dot(p,rail.Right))<gate.Limit+.15f+x*half+z*width &&
                    alongTrack>gate.First-extent && alongTrack<gate.Last+extent;
            }
            foreach(var car in Riders)
                if(OnDeck(car.At,car.Dir,car.Half,car.Width))return true;
            foreach(var haul in vehicles)
                if(OnDeck(new Vector2(haul.centre.x,haul.centre.z),new Vector2(haul.along.x,haul.along.z),3.12f,1.31f))return true;
            return false;
        }

        void DrawRailCrossing(Matrix4x4 local,CityStreetRail.LevelCrossing gate)
        {
            float half=gate.HalfRoad;
            float depth=gate.Last-gate.First;
            var middle=new Vector3(0,0,(gate.First+gate.Last)*.5f);
            if(!frame.Visible(local.MultiplyPoint3x4(middle),depth*.5f+gate.Limit))return;
            void Put(RailPart part,Matrix4x4 space,Vector3 at,Quaternion q,float depth=1)=>
                Enqueue(TownArchitecture.RailVehicle(part),space*Matrix4x4.TRS(at,q,new Vector3(1,1,depth)));
            var none=Quaternion.identity;
            Put(RailPart.CrossingDeck,local,middle,none,depth);
            if(!gate.Equipped || frame.PixelsPerMetre<2.9f)return;
            var rotate=Quaternion.AngleAxis(-78*(1-Mathf.SmoothStep(0,1,gate.Closed)),Vector3.right);
            float boom=half-.39f;
            float lens=Mathf.Repeat(streetTime,.88f)<.44f?.241f:-.241f;
            for(int side=-1;side<=1;side+=2)
            {
                var foot=new Vector3(side*gate.PivotX,0,gate.At+side*gate.PivotZ);
                var turn=Quaternion.AngleAxis(gate.Yaw+(side>0?180:0),Vector3.up);
                var space=local*Matrix4x4.TRS(foot,turn,Vector3.one);
                Put(rail.Modern?RailPart.Crossbuck:RailPart.TimberPost,space,Vector3.zero,none);
                Put(rail.Modern?RailPart.RoadGate:RailPart.TimberGate,space,new Vector3(.09f,1.033f,0),rotate,boom-.08f);
                if(rail.Modern)
                {
                    Put(RailPart.StopStripe,space,new Vector3(-.811f,0,boom*.53f),none,boom*.82f);
                    if(gate.Warning)Put(RailPart.RedLamp,space,new Vector3(0,0,lens),none);
                }
                else if(gate.Warning)Put(RailPart.RedLamp,space,new Vector3(.018f,-.065f,0),none);
                if(gate.Warning && Town?.IsNight==true)
                    AddLantern(space.MultiplyPoint3x4(new Vector3(-.43f,2.04f,lens)),2.2f);
            }
        }

        void DrawRail(CityMapLayer maps,double calendar)
        {
            CoachesDrawn=0;
            if(plan.Era<4 || !plan.City.Station.HasValue)return;
            if(rail==null)
            {
                var access=maps.Access(site.Key);
                if(access==null)return;
                rail=new CityStreetRail(plan.City,access.Parcels);
            }
            if(!rail.Active)return;
            var origin=new Vector3(rail.Origin.x,0,rail.Origin.y);
            var forward=new Vector3(rail.Axis.x,0,rail.Axis.y);
            var rot=Quaternion.LookRotation(forward);
            var local=Matrix4x4.TRS(origin,rot,Vector3.one);
            float distance=Vector3.Dot(frame.Centre-origin,forward);
            bool culled=distance<rail.West-frame.Radius-45 || distance>rail.East+frame.Radius+45 ||
                Mathf.Abs(Vector2.Dot(new Vector2(frame.Centre.x,frame.Centre.z)-rail.Origin,rail.Right))>frame.Radius+30;
            // A linked concourse can remain visible after zooming past the
            // track. Keep that train moving without submitting hidden coaches.
            if(culled && !ViewingRail)return;
            float previousTravel=rail.Metres;
            AdvanceMainline(calendar);
            foreach(var gate in rail.Crossings)gate.Obstructed=BarrierOccupied(gate);
            rail.SignalCrossing(streetDelta);
            if(culled)return;
            if(rail.Covered)
            {
                if(!frame.Visible(origin,5.3f))return;
                Enqueue(TownArchitecture.RailVehicle(rail.Modern?RailPart.Underground:RailPart.SubwayHouse),local);
                float opening=rail.Doors?Mathf.SmoothStep(0,1,Mathf.Clamp01(
                    Mathf.Min(rail.Pause,CityStreetRail.StationDwell-rail.Pause)/.68f)):0;
                for(int side=-1;side<=1;side+=2)
                    Enqueue(TownArchitecture.RailVehicle(RailPart.PortalLeaf),local*Matrix4x4.TRS(
                        new Vector3(.064f,0,side*(.505f+opening*1.053f)),Quaternion.identity,Vector3.one));
                if(Town?.IsNight==true)AddLantern(local.MultiplyPoint3x4(new Vector3(-1.74f,2.51f,0)),3.1f);
                return;
            }
            foreach(var gate in rail.Crossings)DrawRailCrossing(local,gate);

            void Part(RailPart part,float x,float y,float z,Quaternion q)
            {
                Enqueue(TownArchitecture.RailVehicle(part),local*Matrix4x4.TRS(new Vector3(x,y,z),q,Vector3.one));
            }
            var identity=Quaternion.identity;
            var reverse=Quaternion.AngleAxis(180,Vector3.up);
            float station=rail.Platform;
            if(frame.Visible(origin+forward*station,rail.Hall?30:23))
            {
                for(int n=-1;n<=1;n++)Part(RailPart.Board,-3.09f,0,station+n*10,identity);
                if(rail.Hall)
                {
                    var apron=TownArchitecture.RailVehicle(RailPart.Apron);
                    Enqueue(apron,local*Matrix4x4.TRS(new Vector3(-9f,0,station),identity,new Vector3(10.29f,1,28)));
                    Enqueue(CityModernModels.Station(),local*Matrix4x4.TRS(new Vector3(-10.35f,.069f,station),
                        Quaternion.Euler(0,90,0),new Vector3(.175f,.484f,.264f)));
                    Part(RailPart.HallFront,-10.35f,.072f,station,identity);
                    Part(RailPart.Clock,-13.752f,10.968f,station,Quaternion.Euler(0,0,90));
                    double day=calendar+site.Location.Longitude/(2*System.Math.PI);
                    float localTime=(float)(day-System.Math.Floor(day));
                    for(int i=0;i<2;i++)
                    {
                        float degrees=localTime*(i==0?720f:8640f);
                        Enqueue(TownArchitecture.RailVehicle(RailPart.Hand),local*Matrix4x4.TRS(
                            new Vector3(-14.073f-i*.074f,10.968f,station),Quaternion.Euler(degrees,0,0),
                            new Vector3(1,i==0?.67f:1,1)));
                    }
                    if(rail.Square)
                    {
                        Part(RailPart.Square,-14.08f,0,station,identity);
                        if(Town?.IsNight==true)
                            for(int side=-1;side<=1;side+=2)
                                AddLantern(local.MultiplyPoint3x4(new Vector3(-20.48f,3.34f,station+4.37f*side)),5f);
                    }
                    else if(rail.Forecourt>.16f)
                        Enqueue(apron,local*Matrix4x4.TRS(new Vector3(-14-rail.Forecourt*.5f,0,station),
                            Quaternion.Euler(0,90,0),new Vector3(3.6f,1,rail.Forecourt+.21f)));
                }
                if(rail.Approach>.34f)
                {
                    float z=station-Mathf.Sign(station)*(17+rail.Approach*.5f);
                    Enqueue(TownArchitecture.RailVehicle(RailPart.Apron),
                        local*Matrix4x4.TRS(new Vector3(-3.09f,0,z),identity,new Vector3(2.62f,1,rail.Approach+.32f)));
                }
                if(!rail.Hall)Part(RailPart.Shelter,-3.09f,0,station+7.1f,identity);
                Part(RailPart.Stairs,-3.09f,0,station-15,reverse);
                Part(RailPart.Stairs,-3.09f,0,station+15,identity);
                Part(RailPart.Semaphore,-4.21f,1,station-14.6f,identity);
                Part(RailPart.Semaphore,-4.21f,1,station+14.6f,identity);
                if(Town?.IsNight==true)AddLantern(local.MultiplyPoint3x4(new Vector3(-3,3.77f,station)),6f);
            }
            if(rail.WestBuffer && frame.Visible(origin+forward*rail.West,20))
                Part(RailPart.Buffer,0,0,rail.West-CityStreetRail.HalfTrain-1,reverse);
            if(rail.EastBuffer && frame.Visible(origin+forward*rail.East,20))
                Part(RailPart.Buffer,0,0,rail.East+CityStreetRail.HalfTrain+1,identity);
            float at=rail.Centre;
            if(!frame.Visible(origin+forward*at,17) || frame.PixelsPerMetre<2.1f)return;
            if(rail.Pause<=0)RollingRail(origin+forward*at,rail.Metres-previousTravel,115,.46f);
            float slide=rail.Doors?Mathf.SmoothStep(0,1,Mathf.Min(rail.Pause,CityStreetRail.StationDwell-rail.Pause)):0;
            for(int end=-1;end<=1;end+=2)
            {
                float pos=at+end*CityStreetRail.CoachCentre;
                CoachesDrawn++;
                if(!rail.Modern && end==1)
                {
                    Part(RailPart.Boiler,0,.135f,pos,identity);
                    Part(RailPart.Tank,0,2.384f,pos-1.197f,Quaternion.AngleAxis(90,Vector3.right));
                    for(int side=-1;side<=1;side+=2)
                    {
                        float angle=at/.692f+(side==1?1.571f:0);
                        var turn=Quaternion.AngleAxis(angle*Mathf.Rad2Deg,Vector3.right)*Quaternion.AngleAxis(90,Vector3.forward);
                        for(int j=-1;j<=1;j++)
                            Part(RailPart.Wheel,.79f*side,.81f,pos+.713f+j*1.49f,turn);
                        Part(RailPart.Rod,side*.996f,.81f+.32f*Mathf.Cos(angle),pos+.713f+.32f*Mathf.Sin(angle),identity);
                    }
                }
                else
                {
                    var part=rail.Modern?RailPart.Motor:RailPart.Coach;
                    Part(part,0,.117f,pos,end>0?identity:reverse);
                    for(int side=-1;side<=1;side+=2)
                    for(int door=-1;door<=1;door+=2)
                    {
                        float d=side<0?slide:0;
                        Part(RailPart.Doors,side*(1.398f+.042f*d),.117f,pos-CityStreetRail.DoorInset*end+door*(.313f+.57f*d),identity);
                    }
                }
                var rolling=Quaternion.AngleAxis(at/.41f*Mathf.Rad2Deg,Vector3.right)*Quaternion.AngleAxis(90,Vector3.forward);
                for(int truck=-1;truck<=1;truck+=2)
                for(int axle=-1;axle<=1;axle+=2)
                for(int side=-1;side<=1;side+=2)
                {
                    float z=pos+truck*3.584f+axle*.691f;
                    if(!rail.Modern && end==1 && truck==1 && axle==-1)continue;
                    Enqueue(TownArchitecture.Carrier(FreightPart.Tyre),
                        local*Matrix4x4.TRS(new Vector3(.76f*side,.527f,z),rolling,Vector3.one));
                }
            }
            // DrawStationCrowd submits the actual roster with the same doors.
        }
    }
}
