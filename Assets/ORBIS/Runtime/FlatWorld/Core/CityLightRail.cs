using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        CityLightRail lightRail;
        // Main-thread renderers may poll without forcing an expensive survey.
        public CityLightRail PublishedLightRail=>Volatile.Read(ref lightRail);

        // A published layout owns the service. Neither hovering the atlas nor
        // streaming a district mutates streets or consumes a growth RNG draw.
        public CityLightRail LightRail(CityGrowth city)
        {
            var current=PublishedLightRail;
            if(current!=null)return current;
            var survey=new CityLightRail(city,this);
            return Interlocked.CompareExchange(ref lightRail,survey,null)??survey;
        }
    }

    // A tram or an elevated light railway occupies a measured surface right
    // of way. The city's underground lines never supply its geometry.
    public sealed partial class CityLightRail
    {
        public readonly List<Line> Lines=new List<Line>();
        public const double Deck=7.68;
        public const double CoachCentre=4.52;
        public const double TrainHalf=9.08;
        public const double PlatformHalf=11.85;

        public readonly struct Stop
        {
            public readonly CityPoint Point,Along,Access;
            public readonly double Distance;
            public readonly int Side,Interchange;
            // Side is relative to the driver's right along the surveyed line.
            // Interchange is zero when no underground line serves this stop.
            internal Stop(CityPoint point,CityPoint along,CityPoint access,double distance,int side,int interchange)
            { Point=point; Along=along; Access=access; Distance=distance; Side=side; Interchange=interchange; }
        }

        public sealed class Line
        {
            // All dimensions, including arc lengths, are in city metres.
            // The atlas needs only Points, Stations, Number and Elevated.
            public readonly List<CityPoint> Points=new List<CityPoint>();
            public readonly List<CityPoint> Stations=new List<CityPoint>();
            public readonly List<Stop> Stops=new List<Stop>();
            public readonly List<double> Metres=new List<double>();
            public readonly List<double> Supports=new List<double>();
            public readonly int Number;
            public readonly bool Elevated;
            public double Length => Metres.Count>0 ? Metres[Metres.Count-1] : 0;
            public int ColourIndex => 7+Number-1;

            internal Line(int number,bool elevated){ Number=number;Elevated=elevated; }

            internal void Add(CityPoint p)
            {
                double distance=Points.Count==0?0:CityPoint.Distance(Points[Points.Count-1],p);
                if(distance<.002 && Points.Count>0)return;
                Metres.Add(Length+distance);
                Points.Add(p);
            }

            public CityPoint At(double metres)
            {
                int low=0,high=Points.Count-1;
                if(metres<=0)return Points[0];
                if(metres>=Length)return Points[high];
                while(high>low+1)
                {
                    int mid=(low+high)/2;
                    if(Metres[mid]<=metres)low=mid;
                    else high=mid;
                }
                return CityPoint.Lerp(Points[low],Points[high],(metres-Metres[low])/(Metres[high]-Metres[low]));
            }

            public CityPoint Along(double metres,double span=1.4) => (At(metres+span)-At(metres-span)).Normalized;
        }

        // Independent from the heavy-rail train, the simulator and the UI
        // sample this same trip. Endpoint reversals occur only while stopped.
        public sealed class Run
        {
            public readonly Line Line;
            public const double Dwell=7.2;
            const double Acceleration=1.32;
            double start,velocity,ramp,duration,elapsed,legLength;
            public int Station {get;private set;}
            public int Direction {get;private set;}=1;
            public int Departures {get;private set;}
            public int Passengers {get;private set;}
            public double Speed {get;private set;}
            public double Metres {get;private set;}
            public double Travel {get;private set;}
            public double Pause {get;private set;}=Dwell;
            public bool Doors=>Pause>0;
            public double SecondsToPlatform=>Doors?0:Math.Max(0,duration-elapsed);
            public double SecondsOut=>Doors?0:elapsed;
            public double DoorTravel=>Doors?Math.Clamp(Math.Min(Dwell-Pause,Pause)/.81,0,1):0;
            public Stop Platform=>Line.Stops[Station];
            public bool Boarding=>((Departures+Line.Number)&1)==1;

            public Run(Line line)
            {
                if(line==null || line.Stops.Count<2)throw new ArgumentException("Two stations required",nameof(line));
                Line=line;
                Passengers=22+line.Number*3;
                Metres=Platform.Distance;
            }

            void Depart()
            {
                if(Station==Line.Stops.Count-1)Direction=-1;
                else if(Station==0)Direction=1;
                start=Metres;
                Station+=Direction;
                Departures++;
                legLength=Math.Abs(Platform.Distance-start);
                velocity=Math.Min(Line.Elevated?17.8:10.6,Math.Sqrt(Acceleration*legLength));
                ramp=velocity/Acceleration;
                duration=ramp+legLength/velocity;
                elapsed=0;
            }

            public void Advance(double seconds)
            {
                if(!(seconds>0) || double.IsInfinity(seconds))return;
                while(seconds>0)
                {
                    if(Pause>0)
                    {
                        double step=Math.Min(seconds,Pause);
                        if(Pause>Dwell*.5 && Pause-step<=Dwell*.5)Passengers+=Boarding?2:-2;
                        Pause-=step;
                        seconds-=step;
                        if(Pause>0)break;
                        Depart();
                    }
                    double dt=Math.Min(seconds,duration-elapsed);
                    elapsed+=dt;
                    seconds-=dt;
                    double left=Math.Max(0,duration-elapsed);
                    Speed=Acceleration*Math.Min(ramp,Math.Min(elapsed,left));
                    double distance=elapsed<ramp?.5*Acceleration*elapsed*elapsed :
                        left<ramp?legLength-.5*Acceleration*left*left:velocity*(elapsed-.5*ramp);
                    double old=Metres;
                    Metres=start+Direction*distance;
                    Travel+=Math.Abs(Metres-old);
                    if(left<1e-8)
                    {
                        Metres=Platform.Distance;
                        Speed=0;
                        Pause=Dwell;
                    }
                }
            }
        }
    }
}
