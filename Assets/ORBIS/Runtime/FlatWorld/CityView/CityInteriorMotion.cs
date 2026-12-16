using System;

namespace Orbis.Flat
{
    // Normalized mechanical cycles are sampled by operators, cargo and
    // equipment together. Time is supplied by the pausable street clock.
    internal static class CityInteriorMotion
    {
        internal static float Ease(float start,float end,float t)
        {
            float u=Math.Max(0,Math.Min(1,(t-start)/(end-start)));
            return u*u*(3-2*u);
        }

        // Open belt between two unequal pitch circles. The wheel, belt
        // stitches, pinion and runner all sample the same angular position.
        internal readonly struct MillDrive
        {
            internal const float Wheel=-2.766f,Runner=.013f,Height=1.528f,BeltZ=2.135f,
                Race=.443f,Paddle=1.186f,Large=.318f,Small=.120f,Cog=.204f,StoneZ=1.426f,
                HopperX=-.603f,HopperZ=1.051f,ThroatY=1.375f,Reach=.731f;
            internal const float NormalX=(Large-Small)/(Runner-Wheel);
            internal static readonly float NormalY=(float)Math.Sqrt(1-NormalX*NormalX);
            internal static readonly float BeltLength=NormalY*(Runner-Wheel);
            internal readonly float WheelAngle,StoneAngle,Travel;
            internal MillDrive(float seconds,bool water)
            {
                WheelAngle=(water?-33.4f:47.2f)*seconds;
                StoneAngle=WheelAngle*Large/Small;
                Travel=WheelAngle*Large*((float)Math.PI/180f);
            }
            internal static float TangentX(float at)=>Wheel+NormalX*Large+at*NormalY;
            internal static float TangentY(float at,int side)=>Height+side*(NormalY*Large-at*NormalX);
        }

        // Two picks form a complete weave. The shuttle parks outside the
        // selvedge before the heddles swap and the reed packs the new weft.
        internal readonly struct Loom
        {
            internal const float Period=2.112f,Front=.855f,Back=2.335f,Fell=1.003f,Rear=1.888f,
                Harness=1.592f,Race=1.266f,Stop=1.078f,Throw=.257f,Pitch=.078f,Handle=.763f,Reach=.468f;
            internal readonly float Shuttle,Shed,Beat,Reed;
            internal static float Height(float z)=>Fell+(z-Front)*(Rear-Fell)/(Back-Front);
            internal Loom(float phase)
            {
                float k=phase<.5f?1:-1;
                float p=phase*2-(k<0?1:0);
                Shuttle=k*Stop*(2*Ease(.181f,.607f,p)-1);
                Shed=k*Throw*Ease(.012f,.167f,p)*(1-Ease(.624f,.752f,p));
                Beat=Ease(.686f,.826f,p)*(1-Ease(.851f,.995f,p));
                Reed=1.432f-.487f*Beat;
            }
        }

        internal readonly struct Weld
        {
            internal const float Link=.356f;
            internal const float Pitch=Link*5;
            internal readonly float Workpiece,TipX,TipY;
            internal readonly bool Contact;
            internal Weld(float phase)
            {
                Workpiece=(phase-.5f)*Pitch;
                // Track, lift and return to the *next* blank. Matching position
                // and velocity at the seam avoids a one-frame jump of 1 pitch.
                float retreat=Ease(.649f,.989f,phase);
                TipX=Workpiece-Pitch*retreat;
                TipY=1.401f+1.734f*retreat*(1-retreat);
                Contact=phase>=.239f && phase<=.619f;
            }
        }

        // One inventory unit belongs either to a customer, to a courier,
        // to the serving tray or to the display. Reservations remain stable
        // while the walk loop advances, even when only one order is ready.
        internal readonly struct Collection
        {
            internal readonly bool Courier,Counter,Tray;
            internal Collection(int ready,bool courier,bool counter,bool tray)
            {
                Courier=courier && ready>0;
                if(Courier)ready--;
                Counter=counter && ready>0;
                if(Counter)ready--;
                Tray=tray && ready>0;
            }
        }

        internal readonly struct Checkout
        {
            internal const float Centre=-1.118f, Beam=.032f;
            internal readonly float CartZ,X,Y,Z;
            internal readonly bool Scan;
            internal Checkout(float t)
            {
                float approach=Ease(.012f,.281f,t)-Ease(.771f,.991f,t);
                CartZ=-2.193f+2.297f*approach;
                // Lift, scan, return on the near lane and lower. The till and
                // the trolley both receive the same packet at matching height.
                float lift=Ease(.297f,.398f,t);
                float lower=Ease(.662f,.755f,t);
                float up=lift-lower;
                float reach=Ease(.398f,.506f,t)-Ease(.569f,.662f,t);
                float lane=Ease(.519f,.563f,t);
                X=Centre+(.258f*up+1.144f*reach);
                Z=CartZ+(1.166f-CartZ-.311f*lane)*up;
                Y=.481f+.486f*up+1.438f*up*(1-up);
                Scan=Math.Abs(X-Beam)<.15f && lane<.1f;
            }
        }

        // Lift the basket off the near pan before it can reach the central
        // post, then slide it to the packing board. The pan, clerk and load
        // consume the same timer and the single basket booked to this batch.
        internal readonly struct FishTray
        {
            internal const float PivotX=-1.509f, PivotY=1.753f, PivotZ=.956f;
            internal readonly float Pull,Slide,Weight,X,Y,Z;
            internal FishTray(float progress)
            {
                Pull=Ease(.428f,.55f,progress);
                Slide=Ease(.55f,.793f,progress);
                Weight=Ease(.161f,.218f,progress)*(1-Ease(.424f,.482f,progress));
                X=PivotX-.499f+3.34f*Slide;
                Y=PivotY-.396f-.51f*Slide+.632f*Pull*(1-Pull);
                Z=PivotZ-.422f*Pull+.513f*Slide;
            }
        }

        // One pass per completed batch. The return trip is unladen and the
        // packet stays at the outbound rack until the inventory is collected.
        internal readonly struct StorePorter
        {
            internal const float X=2.929f,Stack=2.963f,Dispatch=-3.137f;
            internal readonly float Travel,Heading,Pickup,PutDown;
            internal readonly bool Returning;
            internal StorePorter(float t)
            {
                Pickup=Ease(.021f,.094f,t);
                PutDown=Ease(.529f,.611f,t);
                Travel=Ease(.177f,.527f,t)-Ease(.738f,.974f,t);
                Heading=180*(Ease(.095f,.173f,t)+Ease(.634f,.731f,t));
                Returning=t>=.632f;
            }
            // The oldest sack never moves to make room for the next one.
            internal static float RackX(int index)=>X+((index&1)==0?-.281f:.281f);
            internal static float RackY(int index)=>index<2?.721f:.168f;
        }

        internal readonly struct Landing
        {
            internal readonly float Moored,Reach,Carry,Pass,Empty,Heading;
            internal Landing(float u)
            {
                Moored=Ease(.029f,.324f,u)-Ease(.638f,.954f,u);
                Reach=Ease(.355f,.451f,u);
                Carry=Ease(.512f,.731f,u);
                Pass=Ease(.747f,.803f,u);
                Empty=Ease(.814f,.995f,u);
                Heading=-90*Ease(.459f,.538f,u)-90*Ease(.687f,.756f,u)
                    -90*Ease(.81f,.862f,u)-90*Ease(.952f,.996f,u);
            }
        }

        internal static float Doorway(float seconds)=>Ease(.064f,.749f,seconds)-Ease(6.178f,6.911f,seconds);

        internal readonly struct Passenger
        {
            internal readonly float X,Z,Height,Turn;
            internal readonly bool Walking,Inside;
            internal Passenger(int slot,float elapsed,bool boarding)
            {
                int row=slot/2;
                float side=(slot&1)==0?-1:1;
                // Reverse queue order on alighting. The passenger heading
                // to the back row must pass before the front row fills.
                int order=boarding?row:2-row;
                float progress=Math.Max(0,Math.Min(1,(elapsed-.835f-order*.796f)/3.612f));
                Walking=progress>0 && progress<1;
                float p=boarding?progress:1-progress;
                Inside=p>=1;
                float start=row==2?-2.943f:-1.847f;
                float lane=row==1?.5835f:1.7505f;
                Z=start+(2.363f-start)*p;
                X=side*(lane+(1.879f-lane)*Ease(-.163f,1.174f,Z));
                Height=.017f+.253f*Ease(1.258f,1.958f,Z);
                Turn=(boarding?0:180)+side*(row==1?44:7)*Ease(-.161f,.398f,Z)*(1-Ease(.563f,1.124f,Z));
            }
        }

        // Patient and physician face each other across the pulse cushion.
        // Coordinates describe the room, reaches describe the unscaled rig.
        internal static class Clinic
        {
            internal const float CushionX=2.201f,CushionZ=-1.443f,Reach=.592f;
            internal const float DrawerX=-1.076f,DrawerZ=2.89f,DrawerHeight=1.047f;
            internal const float MortarX=-1.144f,MortarZ=1.033f,Pull=.176f;
            internal static float DrawerHandle(float depth)=>DrawerZ-.124f-.557f/depth;
            internal static float PositionX(float width)=>CushionX+.163f/width;
            internal static float PatientZ(float depth)=>CushionZ-Reach/depth;
            internal static float DoctorZ(float depth)=>CushionZ+Reach/depth;
        }

        internal readonly struct Emergency
        {
            internal const float Entrance=-1.739f,BedX=2.779f,BedZ=2.265f,Admitted=.542f,
                Discharge=.774f,Handle=1.067f;
            internal readonly float Van,Doors,TrolleyX,TrolleyZ,Yaw,Wheels,Admission,Rise,ExitX,ExitZ,ExitHeading;
            readonly float standBy;
            internal readonly bool Boarding,Unloading,WalkingOut,Flash,Approaching;
            internal Emergency(float t)
            {
                // Unload along the vehicle axis. The rear hinge and the
                // folding undercarriage must both clear the loading deck
                // before the porter pivots towards the ward. Retrace the
                // corridor in reverse to return the empty stretcher.
                float drive=Ease(.004f,.105f,t)-Ease(.903f,.986f,t);
                Van=2.872f-.464f*drive;
                Doors=Ease(.11f,.152f,t)-Ease(.26f,.31f,t)+Ease(.71f,.751f,t)-Ease(.855f,.896f,t);
                float slide=Ease(.158f,.255f,t)-Ease(.756f,.85f,t);
                float turn=Ease(.274f,.355f,t)-Ease(.677f,.75f,t);
                float aisle=Ease(.326f,.442f,t)-Ease(.612f,.701f,t);
                float side=Ease(.385f,.485f,t)-Ease(.554f,.64f,t);
                const float pivot=-1.354f;
                TrolleyX=(Van-.73f)*(1-slide)+pivot*slide+(1.655f-pivot)*side;
                TrolleyZ=Entrance+.514f*turn+(BedZ-Entrance-.514f)*aisle;
                Yaw=90*(1-turn);
                Wheels=Ease(.674f,.927f,slide);
                Admission=Ease(.485f,Admitted,t);
                Boarding=t<Admitted;
                Unloading=t<.274f;
                WalkingOut=t>=Discharge && t<.993f;
                Flash=t>=.008f && t<.313f || t>.864f && t<.995f;
                standBy=-1.723f+.877f*(Ease(.055f,.149f,t)-Ease(.834f,.894f,t));
                Approaching=t>.055f && t<.149f || t>.834f && t<.894f;
                Rise=Ease(.712f,Discharge,t);
                ExitX=1.916f-2.286f*Ease(Discharge,.88f,t)+.37f*Ease(.907f,.958f,t);
                ExitZ=1.228f-6.135f*Ease(.813f,.997f,t);
                ExitHeading=270-90*Ease(.806f,.881f,t);
            }

            // Furnishings follow the plot's aspect ratio. Han residents
            // retain a physical height and reach, even during a corner.
            internal (float x,float z,float heading,bool gripping) AlongBed(float sx,float sz,bool porter)
            {
                double turn=Yaw*(Math.PI/180);
                float dx=(float)Math.Sin(turn),dz=(float)Math.Cos(turn);
                float length=(float)Math.Sqrt(dx*dx*sx*sx+dz*dz*sz*sz);
                float reach=porter?Handle+.543f/length:.829f/length;
                float x=TrolleyX-dx*reach,z=TrolleyZ-dz*reach;
                // The slide handles the first and last part of the trip.
                // A porter waiting clear of the doors has no bar to hold.
                bool holding=porter && (Yaw<90 || x<=standBy);
                if(porter && !holding)x=standBy;
                return (x,z,(float)(Math.Atan2(sx*dx,sz*dz)*(180/Math.PI)),holding);
            }

            // Relative CRT deflection at one point in a single heart beat.
            internal static float Trace(float phase)
            {
                static float Peak(float x,float span)=>Math.Max(0,1-Math.Abs(x)/span);
                return .021f*Peak(phase-.177f,.073f)-.067f*Peak(phase-.338f,.04f)
                    +.179f*Peak(phase-.401f,.038f)-.086f*Peak(phase-.466f,.041f)
                    +.053f*Peak(phase-.724f,.132f);
            }
        }

        internal readonly struct Lift
        {
            internal const float Park=3.632f,Pickup=2.91f,Entry=.254f;
            internal const float Low=.228f,Bed=.830f;
            internal const float Reach=1.225f;
            internal readonly float Cab,Fork,LoadX,LoadY,LoadZ;
            internal readonly bool Visible,OnFork;
            internal Lift(float phase)
            {
                Cab=Park-(Park-Pickup)*Ease(.015f,.128f,phase)
                        -(Pickup-Entry)*Ease(.235f,.462f,phase)
                        +(Park-Entry)*Ease(.589f,.843f,phase);
                Fork=Low+.811f*Ease(.143f,.233f,phase)
                        -(Low+.811f-Bed)*Ease(.463f,.548f,phase)
                        -(Bed-Low)*Ease(.749f,.867f,phase);
                // Both hand-offs share the same support height. The closed
                // front of the truck conceals a stowed box before recycling.
                Visible=phase<=.785f || phase>=.842f;
                OnFork=phase>=.134f && phase<.557f;
                if(phase<.134f || phase>=.842f)
                {
                    LoadX=Pickup-Reach; LoadY=Low+.064f;
                    LoadZ=phase<.134f?-1.389f:-.272f-1.117f*Ease(.842f,.984f,phase);
                }
                else if(OnFork)
                {
                    LoadX=Cab-Reach;LoadY=Fork+.064f;LoadZ=-1.389f;
                }
                else
                {
                    LoadX=Entry-Reach-1.076f*Ease(.561f,.779f,phase);LoadY=Bed+.064f;LoadZ=-1.389f;
                }
            }
        }
    }
}
