using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        // Fill only the mounted columns of the shared atlas, once at upload.
        // Guards never perform civilian labour. Their otherwise unused work
        // rows give the charge a full cycle without growing the texture.
        internal static void FitMountedGait(byte[] atlas,int stride,int trot,int charge,int end)
        {
            for(int frame=0;frame<end;frame++)
            {
                var rows=MemoryMarshal.Cast<byte,Vector4>(atlas.AsSpan(frame*stride,stride));
                bool running=frame>=charge,moving=frame>=trot;
                float t=running?(float)(frame-charge)/(end-charge):
                    moving?(float)(frame-trot)/(charge-trot):(float)frame/trot;
                float a=t*Tau,beat=running?a:2*a;
                float bob=running?-.023f+.061f*Mathf.Cos(a+.82f):
                    moving?-.033f+.031f*Mathf.Cos(beat+.51f):.006f*Mathf.Sin(a);
                float pitch=running?4.4f*Mathf.Sin(a-1.66f):moving?1.13f*Mathf.Sin(beat):0;
                var seat=new Vector3(0,1.42f,-.11f);
                var horse=Matrix4x4.Translate(new Vector3(0,bob,
                    moving?.018f*Mathf.Sin(beat-.62f):0))*HorsePitch(seat,pitch);
                var neck=horse*HorsePitch(new Vector3(0,1.36f,.385f),
                    running?9+5.5f*Mathf.Sin(a-1.03f):moving?2.9f+2.5f*Mathf.Sin(beat-.6f):1.6f*Mathf.Sin(a));
                var head=neck*HorsePitch(new Vector3(0,1.84f,.69f),
                    running?-6-3.7f*Mathf.Sin(a-.58f):1.7f*Mathf.Sin(beat+.74f));
                var dock=new Vector3(0,1.29f,-.797f);
                var tail=horse*Matrix4x4.Translate(dock)*Matrix4x4.Rotate(Quaternion.Euler(
                    running?16+5*Mathf.Sin(a-.88f):moving?7+4*Mathf.Sin(beat+.58f):3*Mathf.Sin(a),
                    0,(moving?6:4)*Mathf.Sin(a+.72f)))*Matrix4x4.Translate(-dock);

                // Remove the source mount's translation before adding the
                // new seat motion. Keep the authored shoulders, grip and
                // breathing. Boots, stirrups and saddle have one rigid base.
                var source=ReadHorseRow(rows,Horse);
                var rider=horse*Matrix4x4.Translate(new Vector3(-source.m03,-source.m13,-source.m23));
                var lean=horse*HorsePitch(seat,running?8-2.5f*Mathf.Cos(a):moving?2.8f:0)*
                    Matrix4x4.Translate(new Vector3(-source.m03,-source.m13,-source.m23));
                for(int h=245;h<=282;h++)
                {
                    bool aboveSeat=h==263 || h==264 || h>=268;
                    WriteHorseRow(rows,h,(aboveSeat?lean:rider)*ReadHorseRow(rows,h));
                }
                WriteHorseRow(rows,Horse,horse);
                WriteHorseRow(rows,Withers,neck);
                WriteHorseRow(rows,Muzzle,head);
                WriteHorseRow(rows,Tail,tail);
                for(int leg=0;leg<4;leg++)
                    PlaceHoof(rows,horse,leg,t,moving,running);
            }
        }

        static Matrix4x4 HorsePitch(Vector3 pivot,float degrees)=>
            Matrix4x4.Translate(pivot)*Matrix4x4.Rotate(Quaternion.AngleAxis(degrees,Vector3.right))*
            Matrix4x4.Translate(-pivot);

        static Matrix4x4 ReadHorseRow(Span<Vector4> rows,int handle)
        {
            int i=handle*3;
            var m=Matrix4x4.identity;
            m.SetRow(0,rows[i]);m.SetRow(1,rows[i+1]);m.SetRow(2,rows[i+2]);
            return m;
        }

        static void WriteHorseRow(Span<Vector4> rows,int handle,Matrix4x4 m)
        {
            int i=handle*3;
            rows[i]=m.GetRow(0);rows[i+1]=m.GetRow(1);rows[i+2]=m.GetRow(2);
        }

        static void PlaceHoof(Span<Vector4> rows,Matrix4x4 body,int leg,float phase,bool moving,bool running)
        {
            bool fore=leg<2,lead=(leg&1)!=0;
            // The trot pairs opposite diagonals. In a gallop the hinds
            // strike first, followed by the two forefeet and a suspension.
            float start=running?(fore?.265f:0)+(lead?.137f:0):fore==lead?0:.5f;
            float time=Mathf.Repeat(phase-start,1),stance=running?.304f:.413f;
            float travel=running?.396f:.238f;
            float swing=Mathf.Clamp01((time-stance)/(1-stance));
            float rise=Mathf.Sin(Mathf.PI*swing);
            float reach=time<stance?1-2*time/stance:
                -Mathf.Cos(Mathf.PI*swing)-.28f*Mathf.Sin(Tau*swing);
            float step=moving?travel*reach:(lead?1:-1)*(fore?.037f:.049f);
            float lift=moving?rise*rise*(running?(fore?.365f:.267f):(fore?.196f:.149f)):0;
            float roll=moving?rise*rise*(1-swing)*(running?87:57):0;

            // Turn the toe out of the tucked position as the hoof reaches forward.
            float extend=fore && moving?Mathf.Clamp01((swing-.48f)*4.2f):0;
            step+=rise*rise*extend*(running?.48f:.26f);
            roll-=rise*rise*extend*44;
            var hoof=new Vector3(0,.007f,fore?.399f:-.474f);
            var ankle=new Vector3(0,fore?.191f:.466f,fore?.335f:-.571f);
            var knee=new Vector3(0,fore?.568f:.81f,fore?.353f:-.422f);
            var hip=new Vector3(0,fore?1.13f:1.168f,fore?.36f:-.557f);
            var foot=Matrix4x4.Translate(new Vector3(0,lift,step))*HorsePitch(hoof,roll);
            var lower=foot.MultiplyPoint3x4(ankle);
            var upper=moving?body.MultiplyPoint3x4(hip):hip;
            upper.z+=step*(fore?.18f:.24f);
            // A sliding scapula takes up the last few cm of reach. Fold
            // the knee/stifle forward on recovery, keeping the cannon thin.
            float thigh=(hip-knee).magnitude,shin=(knee-ankle).magnitude;
            var axis=lower-upper;
            float distance=axis.magnitude;
            if(fore)
            {
                float open=Mathf.Clamp01((lift-.025f)/.16f)*(1-.89f*extend);
                float loaded=Mathf.Lerp(thigh+shin-.002f,distance,open*open*(3-2*open));
                if(loaded>distance)
                {
                    upper-=axis*((loaded-distance)/distance);
                    axis=lower-upper;distance=axis.magnitude;
                }
            }
            if(distance>thigh+shin)
            {
                upper+=axis*((distance-thigh-shin)/distance);
                axis=lower-upper;distance=axis.magnitude;
            }
            axis/=distance;
            float along=(thigh*thigh-shin*shin+distance*distance)/(2*distance);
            float bend=Mathf.Sqrt(Mathf.Max(0,thigh*thigh-along*along));
            var joint=upper+along*axis+bend*new Vector3(0,axis.z,-axis.y);
            int first=FrontLeg+leg*3;
            WriteHorseRow(rows,first,HorseBone(hip,knee,upper,joint));
            WriteHorseRow(rows,first+1,HorseBone(knee,ankle,joint,lower));
            WriteHorseRow(rows,first+2,foot);
        }

        static Matrix4x4 HorseBone(Vector3 a,Vector3 b,Vector3 from,Vector3 to)=>
            Matrix4x4.Translate(from)*Matrix4x4.Rotate(Quaternion.FromToRotation(b-a,to-from))*
            Matrix4x4.Translate(-a);
    }
}
