namespace Orbis.Flat
{
    /// One immutable outfit ticket per citizen, independent of the camera,
    /// neighbours, animation frame, itinerary and local weather samples.
    public readonly struct CitizenRainPreference
    {
        public readonly bool HandsFree, Umbrella;
        public readonly byte Pattern, Colour;
        public CitizenRainPreference(uint id,bool handsFree)
        {
            uint h=id^0xa784f35du;
            unchecked
            {
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                h^=h>>16;
            }
            HandsFree=handsFree;
            Umbrella=!handsFree && (h&255u)<164u;
            Pattern=(byte)((h>>8)%6u);
            Colour=(byte)((h>>24)&3u);
        }
    }

    /// One clock per town. A coat stays on while its wearer is off screen.
    /// The dry interval is continuous simulation time, never a frame count.
    public struct CityRainSession
    {
        public const float Onset=.25f, Drizzle=.10f;
        public const double DrySeconds=8;
        public bool Active {get;private set;}
        public double DryFor {get;private set;}

        public void Advance(float liquid,double seconds)
        {
            if(liquid>=Onset)Active=true;
            if(!Active || liquid>Drizzle)
            {
                DryFor=0;
                return;
            }
            if(!(seconds>0) || !(liquid<=Drizzle))return;
            DryFor+=seconds;
            if(DryFor+1e-9<DrySeconds)return;
            DryFor=0;
            Active=false;
        }
    }
}
