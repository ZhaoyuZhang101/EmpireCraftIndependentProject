using System;
using UnityEngine;
using static Orbis.Flat.CityLightRailArt;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        static Matrix4x4 CoachPose(StreetTram service,int end)
        {
            var line=service.Line;
            double middle=service.Trip.Metres+end*CityLightRail.CoachCentre;
            var front=line.At(middle+end*TruckOffset);
            var rear=line.At(middle-end*TruckOffset);
            // Chord through the two actual pivot centres. The body bridges
            // the bend while each of its bogies follows the local tangent.
            return Matrix4x4.TRS(P((rear+front)*.5,service.Deck),Quaternion.LookRotation(P(front-rear)),Vector3.one);
        }

        void DrawStreetTram(StreetTram service,bool close,bool night)
        {
            var run=service.Trip;
            var line=service.Line;
            bool high=line.Elevated;
            var joint=Matrix4x4.TRS(P(line.At(run.Metres),service.Deck),Quaternion.LookRotation(P(line.Along(run.Metres))),Vector3.one);
            TramPiece(LightRailPart.Joint,joint,high,close);
            float opening=service.Parked?0:Mathf.SmoothStep(0,1,(float)run.DoorTravel);
            for(int end=-1;end<=1;end+=2)
            {
                bool head=end==run.Direction;
                var unit=CoachPose(service,end);
                TramPiece(LightRailPart.Body,unit,high,close,line.Number);
                if(end==1)TramPiece(LightRailPart.Collector,unit,high,close);
                TramCoaches++;
                for(int n=-1;n<=1;n+=2)
                {
                    double s=run.Metres+end*CityLightRail.CoachCentre+n*TruckOffset;
                    var truck=Matrix4x4.TRS(P(line.At(s),service.Deck),Quaternion.LookRotation(P(line.Along(s,.6))),Vector3.one);
                    TramPiece(LightRailPart.Truck,truck,high,close);
                    int side=n;
                    float travel=side*end==run.Platform.Side?opening:0;
                    float x=side*(1.239f+travel*.075f);
                    for(int pair=-1;pair<=1;pair+=2)
                    for(int leaf=-1;leaf<=1;leaf+=2)
                    {
                        var door=new Vector3(x,0,pair*DoorOffset+leaf*(.321f+travel*.582f));
                        TramPiece(LightRailPart.Door,unit*Matrix4x4.Translate(door),high,close,line.Number);
                    }
                }
                if(service.Parked)continue;
                TramPiece(head?LightRailPart.Head:LightRailPart.Tail,unit,high,close);
                if(night)TramPiece(LightRailPart.Cabin,unit,high,close);
                TramLamps++;
                if(!night && StreetRainAmount<.51f)continue;
                var forward=unit.MultiplyVector(Vector3.forward);
                var right=unit.MultiplyVector(Vector3.right);
                var nose=unit.MultiplyPoint3x4(new Vector3(0,1.335f,FrameEnd+.076f));
                int tint=head?high?0xe8f5ff:0xffdf99:0xff3427;
                for(int side=-1;side<=1;side+=2)
                {
                    var lamp=nose+side*.701f*right;
                    WatchGlow(lamp,head?.95f:.693f,tint,head?.913f:.683f);
                    if(!head && streetFilm<.05f)continue;
                    var ground=lamp-Vector3.up*1.15f+forward*(head?1.68f:.74f);
                    WatchQuad(ground,right*(head?.813f:.46f),forward*(head?2.64f:1.49f),tint,
                        .25f+streetFilm*.47f,WatchEffect.Streak);
                }
                if(head)AddRadiance(nose+forward*.75f,3.87f,high?new Vector4(.82f,.93f,1,.85f):new Vector4(1,.81f,.57f,.89f));
            }
        }

        // The two visible fares walk the same measured path in reverse.
        // Their stride through the threshold coincides with the load change,
        // only once the two sliding leaves have fully cleared the entrance.
        static bool TramExchange(StreetTram service,int index,out bool boarding,out float travelled)
        {
            boarding=false;
            travelled=-1;
            var trip=service.Trip;
            double seconds;
            if(trip.Station==index)
            {
                if(!trip.Doors && !trip.Boarding)return false;
                boarding=trip.Boarding;
                seconds=trip.Doors?CityLightRail.Run.Dwell*.5-trip.Pause:
                    -trip.SecondsToPlatform-CityLightRail.Run.Dwell*.5;
            }
            else if(!trip.Doors && trip.Boarding && index==trip.Station-trip.Direction)
            {
                boarding=false;
                seconds=trip.SecondsOut+CityLightRail.Run.Dwell*.5;
            }
            else return false;
            travelled=.673f+(float)seconds*(boarding?-1.22f:1.22f);
            return travelled>=0 && travelled<=33;
        }

        static float LiftThreshold(float z,int side)
        {
            float goal=z+side*.341f;
            float door=side*((float)CityLightRail.CoachCentre-DoorOffset);
            // The survey places the lift 2.1 m past the outside shoulder.
            return 11.934f-.623f+Mathf.Abs(goal-door);
        }

        void DrawTramExchange(StreetTram service,int index,Matrix4x4 platform,Vector3 lift,bool close)
        {
            bool high=service.Line.Elevated;
            bool active=TramExchange(service,index,out bool boarding,out float travelled) && !service.Parked;
            float liftExit=0;
            if(high)
            {
                float left=LiftThreshold(lift.z,-1),right=LiftThreshold(lift.z,1);
                // Both passengers use the same lift. It departs after the
                // second person enters, with a six-second ride between doors.
                liftExit=Mathf.Max(left,right)+7.32f;
                static float Gap(float distance)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.91f,.72f,Mathf.Abs(distance)));
                for(int floor=0;floor<=1;floor++)
                {
                    float y=floor==0?.059f-service.Deck:Floor;
                    float open=active?floor==0?Gap(travelled-liftExit):
                        Mathf.Max(Gap(travelled-left),Gap(travelled-right)):0;
                    if(open>.91f)TramDoorsAtLift++;
                    for(int s=-1;s<=1;s+=2)
                    {
                        var panel=new Vector3(lift.x-1.346f,y,lift.z+s*(.392f+open*.708f));
                        TramPiece(LightRailPart.LiftDoor,platform*Matrix4x4.Translate(panel),true,close);
                    }
                }
            }
            if(!active || actors==null || actors.SubmittedPeople>=actors.Limit || frame.PixelsPerMetre<6.5f)return;
            for(int n=0;n<2;n++)
            {
                if(actors.SubmittedPeople>=actors.Limit)break;
                int side=n==0?-1:1;
                float z=side*((float)CityLightRail.CoachCentre-DoorOffset);
                var exit=new Vector3(.623f,Floor+.023f,z);
                var lane=new Vector3(2.46f+.38f*n,Floor+.023f,z);
                float goal=high?lift.z+side*.341f:side*11.79f;
                var bend=new Vector3(lane.x,lane.y,goal);
                var end=high?new Vector3(lift.x-1.346f,lane.y,goal):
                    new Vector3(lane.x,.151f,side*14.061f);
                float a=lane.x-exit.x;
                float b=a+Mathf.Abs(bend.z-lane.z);
                float c=b+(end-bend).magnitude;
                Vector3 position,direction;
                if(travelled>c)
                {
                    // Complete the walk to the real pavement. A passenger in
                    // the opaque shaft is absent from the Han drawing budget.
                    if(high)
                    {
                        if(travelled<liftExit || travelled>liftExit+1.90f)continue;
                        direction=Vector3.left;
                        position=new Vector3(end.x-(travelled-liftExit),.117f-service.Deck,goal);
                    }
                    else
                    {
                        if(travelled>c+10.121f-end.x)continue;
                        direction=Vector3.right;
                        position=end+direction*(travelled-c);
                        position.y+=.048f*Mathf.InverseLerp(8.89f,9.19f,position.x);
                    }
                }
                else if(travelled<a)
                {
                    position=Vector3.Lerp(exit,lane,travelled/a);
                    direction=Vector3.right;
                }
                else if(travelled<b)
                {
                    position=Vector3.Lerp(lane,bend,(travelled-a)/(b-a));
                    direction=Vector3.forward*Mathf.Sign(bend.z-lane.z);
                }
                else
                {
                    position=Vector3.Lerp(bend,end,(travelled-b)/(c-b));
                    if(!high)position.y=Mathf.Lerp(lane.y,end.y,Mathf.InverseLerp(11.81f,13.44f,Mathf.Abs(position.z)));
                    direction=high?Vector3.right:Vector3.forward*side;
                }
                var world=platform.MultiplyPoint3x4(position);
                if(!frame.Visible(world,2))continue;
                int slot=2*index+n;
                var fare=service.Fares[slot];
                if(fare==null)
                {
                    uint id=TownCrowdResident.Hash(unchecked((uint)site.Key*4723u+
                        (uint)service.Line.Number*2741u+(uint)slot));
                    service.Fares[slot]=fare=new TownCrowdResident("乘客",id,
                        n==0?TownProfession.Commoner:TownProfession.Scholar,(id&1)==1);
                }
                fare.Motion=TownStreetMotion.Walk;
                // The overpass is uncovered, and the doorway is sheltered.
                float outside=Mathf.InverseLerp(1.49f,2.37f,position.x);
                if(Mathf.Abs(position.z)>4.4f && Mathf.Abs(position.z)<11.22f)
                    outside*=Mathf.InverseLerp(3.84f,4.51f,position.x);
                if(high)outside=travelled>c?Mathf.InverseLerp(0,.93f,travelled-liftExit):
                    outside*Mathf.InverseLerp(0,.89f,c-travelled);
                fare.RainDoor(outside);
                var facing=Quaternion.LookRotation(direction*(boarding?-1:1));
                int pose=548+service.Line.Number*18+slot;
                actors.Add(fare,pose,platform*Matrix4x4.TRS(position,facing,Vector3.one),streetTime);
                if(travelled>c)TramWalksAtStreet++;
                TramCustomers++;
            }
        }

        bool LightRailAt(Vector2 pixel,out string text)
        {
            text=null;
            foreach(var service in streetTrams)
            {
                // Match the two independently turning car bodies. A cursor
                // over the roadway underneath must not pick an invisible car.
                float baseY=service.Deck;
                var location=frame.Ground(pixel,baseY+2.41f);
                if(!service.Near(location,21))continue;
                bool coach=false;
                for(int end=-1;end<=1;end+=2)
                {
                    var local=CoachPose(service,end).inverse.MultiplyPoint3x4(location);
                    if(Mathf.Abs(local.x)>1.43f || Mathf.Abs(local.z)>4.536f)continue;
                    coach=true;
                    break;
                }
                for(int i=0;i<service.Line.Stops.Count;i++)
                {
                    var stop=service.Line.Stops[i];
                    if((location-P(stop.Point,baseY)).sqrMagnitude>22*22)continue;
                    var basis=PlatformBasis(service,stop).inverse;
                    var floor=basis.MultiplyPoint3x4(frame.Ground(pixel,baseY+Floor));
                    var roof=basis.MultiplyPoint3x4(frame.Ground(pixel,baseY+4.08f));
                    // At oblique headings a canopy projects onto the train.
                    // Pick visible layers in height order: roof, coach, floor.
                    bool picked=roof.x>=1.42f && roof.x<=4.17f && Mathf.Abs(roof.z)>4.45f && Mathf.Abs(roof.z)<11.24f ||
                        !coach && floor.x>=1.39f && floor.x<=4.19f && Mathf.Abs(floor.z)<CityLightRail.PlatformHalf;
                    if(!picked && service.Line.Elevated)
                    {
                        var lift=basis.MultiplyPoint3x4(P(stop.Access,baseY));
                        picked=Mathf.Abs(roof.x-lift.x)<1.39f && Mathf.Abs(roof.z-lift.z)<1.61f ||
                            !coach && floor.x>4.01f && floor.x<lift.x+1.27f && Mathf.Abs(floor.z-lift.z)<1.347f;
                    }
                    if(!picked)continue;
                    text=service.Status(i);
                    return true;
                }
                if(coach)
                {
                    text=service.Status();
                    return true;
                }
            }
            return false;
        }
    }
}
