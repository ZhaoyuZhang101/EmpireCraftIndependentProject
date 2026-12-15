using System;

namespace Orbis.Flat
{
    // Calendar and controller are independent of camera cadence, Unity's
    // wall clock and the latitude-dependent length of twilight.
    internal static class FortificationGateController
    {
        internal const double DawnBell = 5.5, OpenHour = 6, DuskBell = 19, ShutHour = 20;

        internal static double Hour(double day,double longitude)
        {
            double time=day+longitude/(2*Math.PI);
            return (time-Math.Floor(time))*24;
        }

        internal static bool CrossedDawn(double previous,double current) =>
            current<previous || Math.Floor(previous-OpenHour/24)!=Math.Floor(current-OpenHour/24);

        internal static float Schedule(double hour)
        {
            if (hour<=DawnBell || hour>=ShutHour) return 0;
            if (hour<OpenHour) return (float)((hour-DawnBell)/(OpenHour-DawnBell));
            return hour<=DuskBell ? 1 : (float)((ShutHour-hour)/(ShutHour-DuskBell));
        }

        internal static float Target(float scheduled, bool closed, bool automatic, bool alarm) =>
            alarm ? 0 : !closed ? 1 : automatic ? scheduled : 0;

        internal static bool DepartedStop(float previous,float current) =>
            previous<=0 && current>0 || previous>=1 && current<1;

        internal static bool Cleared(float progress) => progress>=.9999f;

        static float Ease(float n,float a,float b)
        {
            float u=Math.Max(0,Math.Min(1,(n-a)/(b-a)));
            return u*u*(3-2*u);
        }

        // The geometry always derives from this one reversible shaft position.
        // A mid-travel manual order therefore never teleports a leaf or chain.
        internal readonly struct Motion
        {
            internal readonly float Bell, Drum, Grille, Leaves, Bridges;
            internal readonly bool CanCross;
            internal Motion(float progress)
            {
                float t=Math.Max(0,Math.Min(1,progress));
                Bell=(float)Math.Sin(Math.PI*Ease(Math.Min(t,1-t),0,.13f));
                Drum=Ease(t,.07f,.96f);
                Grille=Ease(t,.095f,.40f);
                Leaves=Ease(t,.30f,.70f);
                Bridges=Ease(t,.63f,.96f);
                CanCross=Cleared(t);
            }
        }
        internal static Motion Sample(float progress) => new Motion(progress);
    }

    // Traffic duty responds to a prolonged downpour on the actual approach
    // roads. This never inserts a flood event into the water simulation.
    internal struct BridgeWeatherWatch
    {
        bool active;
        float elapsed;
        internal bool Advance(float rain,float pools,float seconds)
        {
            bool changing=active ? rain<=.17f && pools<=.37f : rain>=.74f && pools>=.83f;
            elapsed=changing ? elapsed+Math.Max(seconds,0) : 0;
            if (elapsed>=(active?8f:6f)) { active=!active; elapsed=0; }
            return active;
        }
    }

    // Lamp crews service paired fittings on one side of one street. Every
    // daily circuit has the same sequence regardless of visibility or speed.
    internal static class DayNightPatrolLighting
    {
        internal static double ServiceHour(int circuit,int post) =>
            17.08+((uint)circuit%17)*.069+(post&1)*1.66;

        internal static bool Lit(int type,double hour,bool dark,int circuit,int post)
        {
            if (type!=1) return dark;
            if(hour<12) return dark;
            return hour>=ServiceHour(circuit,post);
        }

        internal static bool Striking(double hour) =>
            (hour>=20 || hour<5) && hour-Math.Floor(hour)<.17;

        internal static float PatrolPulse(double seconds,bool alert,bool red)
        {
            double t=seconds*(alert?2.55:.63)+(red?.5:0);
            t-=Math.Floor(t);
            return alert ? t<.16 || t>.23 && t<.36 ? 1f : .07f :
                .23f+.30f*(float)Math.Max(0,Math.Cos(2*Math.PI*t));
        }
    }
}
