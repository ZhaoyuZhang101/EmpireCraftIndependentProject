using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // All positions are in the same local metre frame as the street renderer.
        // Coalesce contributions before playing so the nearest visible action wins,
        // independent of draw order or how many people share its animation frame.
        internal WorldSound Sounds;
        internal float MotorTraffic { get;private set; }
        bool heardStroke, listening;
        int bellMask, openingMask, closingMask, latchMask;
        struct EventLevel { internal float Gain,Pan; }
        readonly EventLevel[] audibleEvents=new EventLevel[(int)WorldCue.Count];

        void BeginStreetSounds()
        {
            MotorTraffic=0;
            listening=districtOwner==null && Sounds && Sounds.Audible && streetDelta>0 && frame.PixelsPerMetre>=2;
            if(!listening)return;
            Sounds.EnterStreet(site);
            System.Array.Clear(audibleEvents,0,audibleEvents.Length);
        }

        internal void SubmitStreetSounds(float dt)
        {
            if(!Sounds)return;
            for(int i=(int)WorldCue.GateOpen;i<(int)WorldCue.Page;i++)
            {
                var action=listening?audibleEvents[i]:default;
                var cue=(WorldCue)i;
                if(cue is WorldCue.Train or WorldCue.Carriage or WorldCue.Siren or WorldCue.Burning)
                    Sounds.Follow(cue,action.Gain,action.Pan,dt);
                else if(action.Gain>0)Sounds.Play(cue,action.Gain,action.Pan);
            }
        }

        float Nearness(Vector3 at,float range)
        {
            var offset=at-frame.Centre;
            float distance2=offset.x*offset.x+offset.z*offset.z;
            float t=distance2/(range*range);
            return Mathf.Max(0,1-t)/(1+3*t);
        }

        void Hear(WorldCue cue,Vector3 at,float range,float level)
        {
            if(!listening)return;
            float gain=level*Nearness(at,range)*fade;
            ref var sample=ref audibleEvents[(int)cue];
            if(gain<=sample.Gain)return;
            sample.Gain=gain;
            sample.Pan=Vector3.Dot(at-frame.Centre,frame.Right)*frame.PixelsPerMetre*1.54f/frame.Viewport.width;
        }

        void RollingRail(Vector3 at,float metres,float radius,float level)
        {
            // A signal can hold a train without resetting its commanded speed. Only
            // distance travelled this frame counts, including on the light rail.
            if(!listening || metres<=.4f*streetDelta)return;
            float speed=metres/streetDelta;
            Hear(WorldCue.Train,at,radius,level*Mathf.Lerp(.45f,1,Mathf.InverseLerp(.4f,4,speed)));
        }

        void Motor(Vector3 at,float speed)
        {
            if(!listening || speed<.18f)return;
            MotorTraffic=Mathf.Clamp01(MotorTraffic+Nearness(at,86)*Mathf.Clamp(speed*.09f,.18f,.65f));
        }

        void Footfall(Vector3 at,float previous,float current)
        {
            if(!listening || frame.PixelsPerMetre<6 || Mathf.Abs(previous-current)>1.5f)return;
            // Route metres, including reversing on the way home. A queued pedestrian has
            // zero displacement even while its locomotion animation is blending out.
            if(Mathf.FloorToInt(previous/.72f)!=Mathf.FloorToInt(current/.72f))
                Hear(WorldCue.Step1,at,24,.275f);
        }

        void WorkSound(LabourCycle cycle,Vector3 at,float time)
        {
            if(!listening)return;
            (WorldCue cue,float offset,float radius,float level)=cycle switch
            {
                LabourCycle.Build=>(WorldCue.Hammer1,.53f,48f,.34f),
                LabourCycle.Fell=>(WorldCue.Chop1,.49f,52f,.38f),
                LabourCycle.Quarry=>(WorldCue.Quarry,.54f,49f,.30f),
                LabourCycle.Till=>(WorldCue.Hoe,.49f,30f,.25f),
                LabourCycle.Reap or LabourCycle.Pick or LabourCycle.Sow=>(WorldCue.Grain,.36f,23f,.19f),
                LabourCycle.Net or LabourCycle.Row=>(WorldCue.Oar,.27f,35f,.28f),
                _=>default
            };
            if(radius==0)return;
            float period=LabourPose.Period(cycle);
            if(Mathf.Repeat(time-offset*period,period)<streetDelta)Hear(cue,at,radius,level);
        }

        void GateSound(int face,Vector3 at)
        {
            if(!listening)return;
            int bit=1<<face;
            if((bellMask&bit)!=0 && plan.Era<4)Hear(WorldCue.Gong,at,138,.39f);
            if((openingMask&bit)!=0)Hear(WorldCue.GateOpen,at,71,.45f);
            if((closingMask&bit)!=0)Hear(WorldCue.GateClose,at,71,.42f);
            if((latchMask&bit)!=0)Hear(WorldCue.Latch,at,80,.45f);
        }
    }
}
