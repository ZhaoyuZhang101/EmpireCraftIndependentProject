using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        const float PavementY=.102f;
        Mesh[] platformModels;
        Mesh platformBed;
        CityStreetAccess platformAccess;
        CityStreetSignals platformSignals;
        CityStreetPaving.FurnitureClearance platformClearance;
        CityLightRail platformRail;
        CityViewTerrain.GroundRevision platformGround;
        int platformSigns,platformGates;
        StripeColumns platformStripes;
        readonly List<Commuter> surveyedRiders=new(32);
        partial void SurveyedStop();
        readonly List<Platform> platforms=new(8);
        // Replacing a line may move its stops without changing their count.
        int platformRevision;
        internal int SheltersOnScreen {get;private set;}
        internal int BusBaysOnScreen {get;private set;}
        internal int PlatformUsers {get;private set;}
        internal int WipersMoving {get;private set;}
        internal Vector3 FirstShelter {get;private set;}

        // The widest bus test spans 6.86 m from its origin. Keep a margin
        // around the float vehicle coordinates and the 6.31 m bay test.
        // Preserve stripe order, including a segment spanning several cells.
        sealed class StripeColumns
        {
            const int Count=64;
            static readonly List<int> Empty=new(0);
            readonly List<int>[] cells=new List<int>[Count];
            readonly int first;
            internal readonly List<(CityPoint a,CityPoint b)> Source;
            static int Cell(double x)=>(int)System.Math.Floor(x/32);

            internal StripeColumns(List<(CityPoint a,CityPoint b)> source,float x)
            {
                Source=source;
                first=Cell(x)-Count/2;
                for(int i=0;i<source.Count;i++)
                {
                    var (a,b)=source[i];
                    int lo=System.Math.Max(0,Cell(System.Math.Min(a.X,b.X)-8)-first);
                    int hi=System.Math.Min(Count-1,Cell(System.Math.Max(a.X,b.X)+8)-first);
                    for(int j=lo;j<=hi;j++)(cells[j]??=new List<int>()).Add(i);
                }
            }

            internal List<int> Find(List<(CityPoint a,CityPoint b)> source,double x,double reach)
            {
                int i=Cell(x)-first;
                return Source==source && reach<=7 && (uint)i<Count ? cells[i]??Empty : null;
            }
        }

        // A platform exists only for a live A* line. A blocked side of the
        // walk can still take passengers without claiming a building plot.
        readonly struct Platform
        {
            internal readonly Commuter Bus;
            internal readonly int Index;
            internal readonly Vector3 Flag,Back;
            internal readonly Quaternion Turn;
            internal readonly bool Mast,Seat,Shelter,Bay;
            internal CityStreetTransit.Stop Stop=>Bus.Line.Stops[Index];
            internal Platform(Commuter car,int index,Vector2 flag,Vector2 back,bool mast,bool seat,bool covered,bool paint)
            {
                Bus=car;Index=index;
                Flag=Point(flag);Back=Point(back);
                Turn=Quaternion.LookRotation(Point(car.Line.Stops[index].Ahead,0));
                Mast=mast; Seat=seat; Shelter=covered; Bay=paint;
            }
            internal static Vector3 Point(Vector2 p,float y=PavementY)=>new(p.x,y,p.y);
            internal string Status()
            {
                string name=$"公交 {Bus.Route+1} 线 · 第 {Index+1} 站";
                float d=Mathf.Repeat(Stop.At-Bus.S,Bus.Line.Length);
                string state=Index==Bus.Next && Bus.Wait>0?"到站上下客":$"距本站 {d:F0} 米";
                return $"{name} · {state} · 车内 {Bus.Occupants}/28 人";
            }
        }

        Mesh PlatformModel(PlatformPiece kind,bool close=false)
        {
            platformModels??=new Mesh[(int)PlatformPiece.Count*2];
            int k=(int)kind+(close?(int)PlatformPiece.Count:0);
            if(!platformModels[k])
            {
                BuiltModel();
                platformModels[k]=CityPlatformArt.Build(kind,close);
            }
            return platformModels[k];
        }

        void ReleasePlatforms()
        {
            if(platformModels!=null)
            foreach(var mesh in platformModels)
            {
                if(!mesh)continue;
                groups.Remove(mesh);
                ReleaseModel(mesh);
            }
            platformModels=null;
            preparedTransitArt=Mathf.Min(preparedTransitArt,9);
            ClearPlatformSurvey();
        }

        void ClearPlatformSurvey()
        {
            if(platforms.Count!=0)platformRevision++;
            platforms.Clear();
            surveyedRiders.Clear();
            platformStripes=null;
            platformBed=null;
            platformAccess=null;
            platformSignals=null;
            platformClearance=null;
            platformRail=null;
            platformGround=default;
        }

        bool PlatformAt(Vector2 cursor,out string text)
        {
            foreach(var stop in platforms)
            {
                var delta=frame.Ground(cursor,PavementY+2.51f)-stop.Flag;
                if(stop.Mast && delta.sqrMagnitude<.38f)
                {
                    text=stop.Status();
                    return true;
                }
                if(!stop.Shelter || frame.PixelsPerMetre<4.5f)continue;
                var relative=Quaternion.Inverse(stop.Turn)*(frame.Ground(cursor,PavementY+2.66f)-stop.Back);
                if(Mathf.Abs(relative.z)>1.39f || relative.x>.17f || relative.x< -1.2f)continue;
                text=stop.Status();
                return true;
            }
            text=null;
            return false;
        }

        void SurveyPlatforms(bool prepare=false)
        {
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null){ClearPlatformSurvey();return;}
            if(prepare)platformStripes=new StripeColumns(ownStripes,frame.Centre.x);
            else if(platformStripes?.Source!=ownStripes)platformStripes=null;
            // EnterService only appends. A stop tests every earlier platform
            // in order, so the unchanged prefix is also the exact obstacle
            // list for the next bus. A replacement sheet publishes its own
            // walks, zebra stripes, furniture and signals together.
            int first=surveyedRiders.Count;
            bool reuse=platformBed==streetBed && platformAccess==access &&
                platformSigns==SignRevision && platformGates==closedSides &&
                platformSignals==StreetSignals && platformClearance==furnitureClearance &&
                platformRail==lightRail && first<=Riders.Count && platformGround.Matches(Town);
            for(int i=0;reuse && i<first;i++)reuse=surveyedRiders[i]==Riders[i];
            if(!reuse)
            {
                if(platforms.Count!=0)platformRevision++;
                platforms.Clear();
                surveyedRiders.Clear();
                first=0;
                platformBed=streetBed;
                platformAccess=access;
                platformSigns=SignRevision;
                platformGates=closedSides;
                platformSignals=StreetSignals;
                platformClearance=furnitureClearance;
                platformRail=lightRail;
                platformGround=new CityViewTerrain.GroundRevision(Town);
            }
            var graph=plan.City.Graph;
            for(int rider=first;rider<Riders.Count;rider++)
            {
                var bus=Riders[rider];
                surveyedRiders.Add(bus);
                if(!bus.Bus)continue;
                for(int i=0;i<bus.Line.Stops.Count;i++)
                {
                    SurveyedStop();
                    var stop=bus.Line.Stops[i];
                    // Reserve the entire gate of the bus. The pole and shelter
                    // move outward at broad stops, never onto the tactile line.
                    float shoulder=stop.Width*.49f;
                    var trim=stop.Kerb+stop.Right*(shoulder+.30f);
                    var flag=trim+stop.Ahead*1.14f;
                    var back=trim-stop.Ahead*.606f;
                    bool Free(Vector2 p,float run)
                    {
                        var a=p-stop.Ahead*run;
                        var b=p+stop.Ahead*run;
                        var l=new CityPoint(a.x,a.y);
                        var r=new CityPoint(b.x,b.y);
                        if(graph.InPaving(l,.133) || graph.InPaving(r,.133) ||
                            graph.Blocked(l.X,l.Y) || graph.Blocked(r.X,r.Y) ||
                            access.Parcels.Blocked(l,r,.218) || SealedByWall(l,r) ||
                            furnitureClearance?.Blocked(l,r,.218)==true ||
                            lightRail?.Occupied(l,r,.33)==true || NearGateHouse((l+r)*.5,run+.35))return false;
                        if(!Town.IsUrbanDrySegment(a,b))return false;
                        if(StreetSignals!=null)foreach(var arm in StreetSignals.Arms)
                        {
                            if(Close(arm.Pole,.405f) || arm.HasCrossing && Close(arm.OppositePole,.405f))return false;
                        }
                        foreach(var s in roadSigns)if(Close(new Vector2((float)s.Point.X,(float)s.Point.Y),.618f))return false;
                        foreach(var item in platforms)
                            if(Close(new Vector2(item.Back.x,item.Back.z),1.45f))return false;
                        return true;

                        bool Close(Vector2 other,float radius)
                        {
                            var d=other-p;
                            return Mathf.Abs(Vector2.Dot(d,stop.Right))<radius &&
                                Mathf.Abs(Vector2.Dot(d,stop.Ahead))<radius+run;
                        }
                    }

                    bool shelter=Free(back,1.405f);
                    bool seat=shelter && Free(back+stop.Right*.489f,1.405f);
                    if(seat)back+=stop.Right*.489f;
                    bool mast=Free(flag,.226f);
                    if(!mast && shelter)
                    {
                        flag=trim-stop.Ahead*2.274f;
                        mast=Free(flag,.221f);
                    }
                    bool bay=stop.DoorGap-.51f*stop.Width>=1.18f;
                    var centre=new CityPoint(stop.Lane.x,stop.Lane.y);
                    var rows=platformStripes?.Find(ownStripes,centre.X,6.31);
                    int count=rows?.Count??ownStripes?.Count??0;
                    for(int j=0;bay && j<count;j++)
                    {
                        var stripe=ownStripes[rows==null?j:rows[j]];
                        // A short block can put an opening within one bus
                        // length. Do not overpaint the zebra or stopping bar.
                        if(CityGeometry.SegmentDistance(centre,stripe.a,stripe.b,out _)<6.31)
                        {bay=false;break;}
                    }
                    if(StreetSignals!=null && bay)foreach(var arm in StreetSignals.Arms)
                    {
                        var d=stop.Lane-arm.StopBar;
                        if(Mathf.Abs(Vector2.Dot(d,arm.Inbound))<3.91f &&
                            Mathf.Abs(Vector2.Dot(d,arm.Right))<arm.Drive+1.22f)
                        {bay=false;break;}
                    }
                    // Only draw a waiting shelter where its pedestrian route
                    // survives actual pavement clipping at both ends.
                    if(!transit.BoardingPath(stop))shelter=seat=false;
                    platforms.Add(new Platform(bus,i,flag,back,mast,seat,shelter,bay));
                    platformRevision++;
                }
            }
        }

        void DrawPlatforms()
        {
            if(Riders.Count>0 || platforms.Count>0)SurveyPlatforms();
            bool close=frame.PixelsPerMetre>=12f;
            foreach(var platform in platforms)
            {
                if(!frame.Visible(platform.Back,8.5f))continue;
                if(platform.Mast)Enqueue(TownArchitecture.RoadVehicle(8),
                    Matrix4x4.TRS(platform.Flag,platform.Turn,Vector3.one));
                if(frame.PixelsPerMetre<4.5f)continue;
                DrawShelter(platform,close);
            }
        }

        void DrawShelter(in Platform platform,bool close)
        {
            var stop=platform.Stop;
            if(platform.Bay)
            {
                var lane=Platform.Point(stop.Lane,.063f);
                Enqueue(PlatformModel(PlatformPiece.KerbBay,close),Matrix4x4.TRS(lane,platform.Turn,Vector3.one));
                BusBaysOnScreen++;
            }
            if(!platform.Shelter)return;
            float reach=Mathf.Min(1.65f,stop.Width+(platform.Seat?.62f:.14f));
            var root=Matrix4x4.TRS(platform.Back,platform.Turn,Vector3.one);
            Enqueue(PlatformModel(PlatformPiece.Shelter,close),root*Matrix4x4.Scale(new Vector3(reach/1.192f,1,1)));
            if(platform.Seat)Enqueue(PlatformModel(PlatformPiece.Seat),root);
            if(SheltersOnScreen++==0)FirstShelter=platform.Back;
            if(Town.IsNight)
            {
                var lamp=root.MultiplyPoint3x4(new Vector3(-reach*.58f,2.518f,0));
                AddRadiance(lamp,3.62f,new Vector4(.81f,.902f,1,.72f));
                if(streetFilm>.01f)FloorGlint(lamp-Vector3.up*2.49f,0xb6def9,2.2f,streetFilm*.42f);
            }
        }

        void DrawWipers(Commuter car,Matrix4x4 basis)
        {
            // Advance in simulation time. A paused rainy street freezes the
            // sweep, while a parked car keeps its screen clear in a shower.
            float phase=streetTime*(2.24f+StreetRainAmount*5.57f)+car.Route*.55f+car.Paint*1.46f;
            float sweep=36f+45f*Mathf.Sin(phase);
            var hinge=Quaternion.Euler(car.Bus?0:-46.9f,0,0)*Quaternion.Euler(0,0,sweep);
            for(int i=-1;i<=1;i+=2)
            {
                var at=car.Bus?new Vector3(i*.438f+.185f,1.211f,3.188f):
                    new Vector3(i*.342f+.181f,.865f,1.125f);
                Enqueue(PlatformModel(PlatformPiece.Wiper),
                    basis*Matrix4x4.TRS(at,hinge,Vector3.one*(car.Bus?.958f:.705f)));
            }
            ++WipersMoving;
        }

        bool Covered(Commuter car)
        {
            foreach(var platform in platforms)
                if(platform.Bus==car && platform.Index==car.Next)return platform.Shelter;
            return false;
        }

        // Follow one scheduled fare, before and through the door. Never spawn
        // walkers for cosmetic traffic. A closed door is a hard motion limit.
        void DrawPassenger(Commuter car,Matrix4x4 basis)
        {
            if(car.Passenger==null || frame.PixelsPerMetre<8 || actors==null || actors.SubmittedPeople>=actors.Limit)return;
            bool waiting=car.Wait<=0;
            if(waiting && (!car.WillBoard || car.ToStop>24 || !Covered(car)))return;
            var stop=car.Stop;
            var edge=Platform.Point(stop.Door);
            var end=basis.MultiplyPoint3x4(new Vector3(.643f,.439f,2.35f));
            var towards=Platform.Point(stop.Ahead,0);
            Vector3 feet,direction;
            float outside;
            bool walk=true;
            if(waiting)
            {
                float arrive=Mathf.SmoothStep(0,1,Mathf.InverseLerp(24f,17f,car.ToStop));
                float meet=Mathf.SmoothStep(0,1,Mathf.InverseLerp(14.6f,.2f,car.ToStop));
                feet=Platform.Point(stop.Kerb)+towards*Mathf.Lerp(-1.736f+arrive*1.121f,2.35f,meet);
                walk=arrive<1 || meet>0;
                direction=walk?towards:-Platform.Point(stop.Right,0);
                outside=meet;
            }
            else
            {
                float phase=car.Board ? Dwell-car.Wait : car.Wait;
                if(phase>Dwell-.72f)return;
                float progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,Dwell-.82f,phase));
                feet=Vector3.Lerp(edge,end,progress);
                // Step up at the threshold instead of walking on an invisible
                // ramp over the gutter. Close the umbrella before the opening.
                float x=Vector3.Dot(edge-feet,Platform.Point(stop.Right,0));
                float distance=stop.DoorGap-x;
                float step=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.3f,.772f,distance));
                feet.y=Mathf.Lerp(edge.y,end.y,step);
                direction=car.Board?end-edge:edge-end;
                outside=Mathf.InverseLerp(1.09f,1.81f,distance);
                walk=phase>.78f;
            }
            if(!frame.Visible(feet,1.9f))return;
            direction.y=0;
            car.Passenger.Motion=walk?TownStreetMotion.Walk:TownStreetMotion.Idle;
            car.Passenger.RainDoor(outside);
            car.Presented=true;
            actors.Add(car.Passenger,500+car.Route,Matrix4x4.TRS(feet,Quaternion.LookRotation(direction),Vector3.one),streetTime);
            PlatformUsers++;
        }
    }
}
