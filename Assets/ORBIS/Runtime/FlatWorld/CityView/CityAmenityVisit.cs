using UnityEngine;

namespace Orbis.Flat
{
    // A small out-and-back walk from the resident's last accepted A* sample.
    // Every control point after the threshold is in the model's local metres.
    internal sealed class CityAmenityVisit
    {
        internal readonly Vector3[] Path=new Vector3[10];
        internal int Count,Slot;
        internal TownCrowdResident Person;
        internal CityBuilding Site;
        internal Vector2 Address;
        internal Vector3 At,Forward;
        internal LabourCycle Pose;
        internal string Action;
        internal float Travel,Clock;
        internal bool Returning,Leaving,Waiting;
        internal bool Resting=>!Leaving && leg==Count-1;
        internal bool Seated=>Resting && Pose!=LabourCycle.None;
        internal bool Back=>Leaving && leg==0;
        int leg;
        float remaining;
        Vector3 look,gardenReturn,turn;
        bool turning;

        // The bench and the accepted A* sample are fixed endpoints. The
        // garden walk has room for two lanes between those endpoints.
        internal Vector3 Waypoint(int i,bool leaving)=>
            leaving && i>0 && i<Count-1 ? Path[i]+gardenReturn : Path[i];

        internal static bool Open(CityBuildingKind? kind,int minute,bool night,bool nightMarket,
            bool shower,float rain,float snow,float temperature,float film)
        {
            if(shower || rain>=CityRainSession.Drizzle || snow>.035f || temperature< -6)return false;
            if(kind==CityBuildingKind.Eatery)
                return (!night || nightMarket) &&
                    (minute is >=390 and <570 or >=645 and <855 or >=1005 and <1275);
            if(night || minute<390 || minute>=1170)return false;
            if(kind==null)return film<.32f;
            return kind!=CityBuildingKind.Recreation || minute>=480;
        }

        internal static bool ThroughGate(in GatePassage gate,CityPoint a,CityPoint b)=>
            gate.Inside(a,.48) || gate.Entering(a,b,.48);

        internal void Clear()
        {
            Site=null;Person=null;Count=0;gardenReturn=default;
        }

        internal void Start(int slot,TownCrowdResident person,float travel,float clock,bool returning)
        {
            Slot=slot;Person=person;Travel=travel;Clock=clock;Returning=returning;
            leg=0;Leaving=Waiting=turning=false;
            At=Path[0];
            Forward=Direction(Path[1]-At);
            remaining=(Pose==LabourCycle.SitMeal?9:Pose==LabourCycle.None?4:7)+person.Appearance%5;
        }

        internal static Vector3 Direction(Vector3 v)
        {
            v.y=0;return v.normalized;
        }

        internal bool PrepareStep(float dt,bool close,out Vector3 goal)
        {
            goal=At;
            if(dt<=0 || Back)return false;
            if(Resting)
            {
                remaining-=dt;
                if(remaining>0 && !close)return false;
            }
            if(!Leaving && (Resting || close))
            {
                // leg denotes the last point actually reached. Turn back
                // towards it, taking the outbound side of a garden path.
                // If recalled half way along the straight spine, change
                // sides within a stride of the turn. A long diagonal back
                // through the approaching stream could block it again.
                if(!Resting && leg>0 && leg<Count-2 && gardenReturn!=default &&
                    (At-Path[leg]).sqrMagnitude>1.21f)
                {
                    turn=Vector3.MoveTowards(At,Path[leg],.85f)+gardenReturn;
                    turning=true;
                }
                Leaving=true;
                if(At!=Path[leg])leg++;
            }
            if(Back)return false;
            var target=turning?turn:Waypoint(leg+(Leaving?-1:1),Leaving);
            goal=Vector3.MoveTowards(At,target,dt*Person.Stride);
            return true;
        }

        internal void Step(Vector3 goal,bool free)
        {
            Waiting=!free;
            if(!free)return;
            int next=leg+(Leaving?-1:1);
            var target=turning?turn:Waypoint(next,Leaving);
            var dir=Direction(target-At);
            if(dir.sqrMagnitude>.1f)Forward=dir;
            At=goal;
            if(At==target)
            {
                if(turning)turning=false;
                else leg=next;
            }
            if(Resting)Forward=look;
        }

        internal void Garden(Vector3 start,CityCommon garden,int side)
        {
            Count=0;Site=null;
            var axis=garden.Axis;
            var inward=new Vector3((float)axis.X,0,(float)axis.Y);
            var right=new Vector3(inward.z,0,-inward.x);
            var front=right*side;
            Vector3 AtPoint(CityPoint p)=>new((float)p.X,.062f,(float)p.Y);
            Path[Count++]=start;
            var kerb=AtPoint(garden.Kerb);
            float station=Vector3.Dot(start-kerb,inward);
            // Match TownCrowdRoute.SampleLocal: keep right of travel, even
            // when the chosen bench is on the other side. The 2.58 m spine
            // leaves .68 m to the kerb and room for an oncoming walker at
            // the centreline taper of a circuit junction.
            var lane=right*.61f;
            gardenReturn=lane*(-2);
            if(station<-.24f)Path[Count++]=kerb+lane;
            var branch=AtPoint(garden.Circuit[0]);
            if(station+.22f<Vector3.Dot(branch-kerb,inward))Path[Count++]=branch+lane;
            Path[Count++]=AtPoint(garden.Centre)+lane;
            Sit(AtPoint(garden.Seat(side)),front);
            Action="街心花园 · 歇脚";
        }

        internal void Bench(Vector3 start,Vector3 centre,Vector3 front)
        {
            Count=0;Site=null;gardenReturn=default;
            Path[Count++]=start;
            Sit(centre,front);
        }

        void Sit(Vector3 centre,Vector3 front)
        {
            Address=new Vector2(centre.x,centre.z);
            look=front;
            // The front slat is 0.547 m above the plinth origin. The seated
            // rig rests 0.422 m above its drawing origin, behind its feet.
            Path[Count++]=centre+front*(.041f-LabourPose.SeatOffset.z)+Vector3.up*(.547f-.422f);
            Pose=LabourCycle.SitRest;
            Action="长椅 · 歇脚";
        }

        internal void Venue(Vector3 start,CityBuilding b,int side,bool sit)
        {
            Count=0;Site=b;gardenReturn=default;
            Address=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
            var (width,depth)=CityAmenityArt.Size(b.Kind);
            var x=new Vector3((float)b.Axis.X,0,(float)b.Axis.Y);
            var z=new Vector3(-x.z,0,x.x);
            var origin=new Vector3(Address.x,.10f,Address.y);
            float sx=(float)b.Width/width,sz=(float)b.Depth/depth;
            void Point(float u,float v,float height)=>Path[Count++]=origin+x*(u*sx)+z*(v*sz)+Vector3.up*height;
            void Seat(float u,float v,float height,Vector3 forward)
            {
                Point(u,v,height-.422f);
                look=forward;
                Path[Count-1]-=forward*LabourPose.SeatOffset.z;
            }
            int variant=CityAmenities.Variant(b);
            Path[Count++]=start;
            Point(0,-depth*.5f,.042f);
            Pose=LabourCycle.None;look=z;
            switch(b.Kind)
            {
                case CityBuildingKind.PocketPark:
                    Point(0,-6.93f,.079f);Point(-.68f,-5.30f,.079f);
                    Point(0,-3.89f,.079f);Point(0,-3.05f,.082f);
                    Action=variant==0?"口袋公园 · 观赏喷泉":"口袋公园 · 赏景";
                    if(!sit)break;
                    // The front quadrant of the gravel loop leads to the
                    // inward-facing bench, clear of the central basin.
                    Point(side*2.025f,-2.588f,.082f);
                    Point(side*3.508f,-1.325f,.082f);
                    Seat(side*5.23f,-1.44f,.512f,x*-side);
                    Pose=LabourCycle.SitRest;Action="口袋公园 · 林荫下休息";
                    break;
                case CityBuildingKind.Recreation:
                    // Approach the first row from the open centre aisle.
                    float row=variant==0?-6.439f:variant==1?-6.474f:-5.315f;
                    float seat=side*(variant==0?4.9f:variant==1?4.425f:3.232f);
                    float floor=variant==2?.05f:.057f;
                    Point(0,row+.79f,floor);
                    Action=variant==0?"球场 · 在场边观赛":variant==1?"游乐场 · 看秋千":"露天剧场 · 看向舞台";
                    if(!sit)break;
                    Point(seat,row+.79f,floor);
                    Seat(seat,row,.512f,z);
                    Pose=LabourCycle.SitRest;
                    break;
                case CityBuildingKind.Eatery:
                    // Approach the inner chair from its open side. The last
                    // short step puts the feet under the table, not the body.
                    Point(side*1.44f,-3.92f,.054f);
                    Point(side*2.11f,-3.45f,.054f);
                    Seat(side*2.11f,-2.75f,.520f,x*side);
                    Pose=LabourCycle.SitMeal;
                    Action=variant==1?"街边咖啡座 · 用点心":"餐馆外摆 · 用餐";
                    break;
            }
        }
    }
}
