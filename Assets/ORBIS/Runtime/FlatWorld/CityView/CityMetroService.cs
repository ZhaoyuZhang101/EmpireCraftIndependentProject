using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // One station's observation of an underground train. Linked remains true
    // overnight so a closed hall never silently switches to the main railway.
    internal readonly struct MetroCall
    {
        internal readonly bool Linked,Active,Doors;
        internal readonly int Line,Station,Passengers,Departures;
        internal readonly float Offset,Pause;
        internal float Travel=>Math.Abs(Offset);

        internal MetroCall(int line,int station,bool active,int passengers,int departures,float offset,float pause)
        {
            Linked=true;
            Line=line;
            Station=station;
            Active=active;
            Passengers=active?passengers:0;
            Departures=departures;
            Offset=offset;
            Pause=active?pause:0;
            Doors=Pause>0;
        }
    }

    // The survey fixes both lengths and station order. Evaluate one analytical
    // train per line only when a hall is open or hovered. No per-frame graph
    // traversal, object per rider or separate train spawned on entering a room.
    internal sealed class CityMetroService
    {
        const double Dwell=CityStreetRail.StationDwell;
        internal const double WalkLimit=150;

        readonly struct Leg
        {
            const double Acceleration=1.23, Cruise=16.4;
            internal readonly int Station;
            internal readonly double Arrival,Duration,Start,End;
            readonly double ramp;
            internal Leg(int station,double arrival,double start,double end)
            {
                Station=station;
                Arrival=arrival;
                Start=start;
                End=end;
                double span=Math.Abs(end-start);
                ramp=Math.Min(Cruise/Acceleration,Math.Sqrt(span/Acceleration));
                Duration=ramp+span/(Acceleration*ramp);
            }
            internal double Position(double seconds)
            {
                if(seconds<=0)return Start;
                int dir=End>Start?1:-1;
                double left=Duration-seconds;
                if(left<ramp)return End-dir*.5*Acceleration*left*left;
                if(seconds<ramp)return Start+dir*.5*Acceleration*seconds*seconds;
                return Start+dir*Acceleration*ramp*(seconds-.5*ramp);
            }
        }

        // On an open route the same physical carriage reverses direction at
        // the ends. A loop has no duplicate dwell at its repeated first node.
        internal sealed class Line
        {
            internal readonly int Number,Count;
            internal readonly bool Loop;
            internal readonly double Period,Length;
            readonly Leg[] legs;
            readonly double[] metrage;
            readonly int initialLoad;
            readonly double stagger;

            internal Line(int number,List<CityPoint> points,int population,ulong seed)
            {
                Number=number;
                Loop=points.Count>2 && points[0].Equals(points[points.Count-1]);
                Count=points.Count-(Loop?1:0);
                metrage=new double[points.Count];
                for(int i=1;i<points.Count;i++)
                    metrage[i]=metrage[i-1]+CityPoint.Distance(points[i-1],points[i]);
                Length=metrage[points.Count-1];
                legs=new Leg[Loop?Count:2*(Count-1)];
                for(int i=0;i<legs.Length;i++)
                {
                    int at=i<Count?i:legs.Length-i;
                    int next=i<Count-1 || Loop?at+1:at-1;
                    var leg=new Leg(at,Period,metrage[at],metrage[next]);
                    Period+=Dwell+leg.Duration;
                    legs[i]=leg;
                }
                initialLoad=Math.Clamp(population/9100,1,78);
                stagger=Period*((seed^(ulong)number*2654435761ul)%991)/991;
            }

            internal MetroCall At(int station,double clock,bool active)
            {
                double t=Math.Max(0,clock)+stagger;
                int cycles=(int)Math.Floor(t/Period);
                t-=cycles*Period;
                int i=0;
                while(i+1<legs.Length && legs[i+1].Arrival<=t)++i;
                var leg=legs[i];
                double elapsed=t-leg.Arrival;
                double offset=leg.Position(elapsed-Dwell)-metrage[station];
                if(Loop)offset-=Math.Round(offset/Length)*Length;
                double dwell=leg.Station==station?Math.Max(0,Dwell-elapsed):0;
                bool twice=!Loop && station>0 && station<Count-1;
                int calls=(twice?2:1)*cycles;
                if(t>=legs[station].Arrival+Dwell)calls++;
                if(twice && t>=legs[legs.Length-station].Arrival+Dwell)calls++;

                // Match the platform animation's alternation. Exchange one
                // representative passenger halfway through each dwell. The
                // number aboard is common to every observer of this train.
                int completed=i+(elapsed>=Dwell*.5?1:0);
                int riders;
                if(Loop)riders=(cycles&1)==0?completed:Count-completed;
                else
                {
                    int ends=(completed>=1?1:0)+(completed>=Count?1:0);
                    int interior=Math.Min(Math.Max(0,completed-1),Count-2)-Math.Max(0,completed-Count);
                    riders=interior+((cycles&1)==0?ends:2-ends);
                }
                return new MetroCall(Number,station,active,initialLoad+riders,calls,(float)offset,(float)dwell);
            }
        }

        internal sealed class Stop
        {
            internal readonly Line Route;
            internal readonly int Station;
            internal readonly CityPoint Point;
            internal CityBuilding Hall;
            internal double Walk=WalkLimit;
            internal Stop(Line route,int station,CityPoint point)
            {Route=route;Station=station;Point=point;}
        }

        // Index only the short street spans served by an entrance. A block
        // outside walking range does not even ask the global graph for its
        // nearby roads. Keep this scale independent of the render chunks.
        const double Cell=96;
        static int Block(double metre)=>(int)Math.Floor(metre/Cell);
        readonly struct Approach
        {
            internal readonly Stop Stop;
            internal readonly CityPoint Start,End;
            internal readonly double Length,Gap,From;

            internal Approach(Stop stop,CityPoint start,CityPoint end,double length,double gap,double from)
            {Stop=stop; Start=start; End=end; Length=length; Gap=gap; From=from;}
        }
        readonly Dictionary<CityBuilding,Stop> halls=new();
        readonly Dictionary<(int,int),List<Approach>> survey=new();
        readonly CityStreetGraph graph;

        internal CityMetroService(CityGrowth city)
        {
            graph=city.Graph;
            var approach=new Dictionary<int,(Stop stop,double distance)>();
            var queue=new Queue<int>();
            var lines=city.Chronicle.Transit;
            for(int i=0;i<lines.Count;i++)
            {
                var points=lines[i];
                if(points.Count<2)continue;
                var route=new Line(i+1,points,city.Population,city.Site.Seed);
                for(int j=0;j<route.Count;j++)
                {
                    var node=graph.FindNode(points[j],.1);
                    // An interchange needs a single street entrance. Its
                    // platform view follows the first (oldest) surveyed line.
                    if(node<0 || approach.ContainsKey(node))continue;
                    approach.Add(node,(new Stop(route,j,points[j]),0));
                    queue.Enqueue(node);
                }
            }
            // Simultaneously grow bounded catchments over the real walking
            // graph. Water, expressways, broken rail stubs and overpasses
            // cannot link a residential lobby to a station on another bank.
            while(queue.Count>0)
            {
                int id=queue.Dequeue();
                var path=approach[id];
                foreach(int link in graph.Nodes[id].Edges)
                {
                    var e=graph.Edges[link];
                    if(!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway)continue;
                    int next=e.A==id?e.B:e.A;
                    double d=path.distance+CityPoint.Distance(graph.P(id),graph.P(next));
                    if(d>WalkLimit || approach.TryGetValue(next,out var known) && known.distance<=d)continue;
                    approach[next]=(path.stop,d);
                    queue.Enqueue(next);
                }
            }
            foreach(var entry in approach)
            {
                int node=entry.Key;
                var path=entry.Value;
                var a=graph.P(node);
                foreach(int id in graph.Nodes[node].Edges)
                {
                    var e=graph.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway)continue;
                    var b=graph.P(node==e.A?e.B:e.A);
                    double length=CityPoint.Distance(a,b);
                    double gap=graph.PavedHalfWidth(e.Class)+10;
                    if(length<.01 || path.distance>=WalkLimit)continue;
                    var reach=CityPoint.Lerp(a,b,Math.Min(1,(WalkLimit-path.distance)/length));
                    var item=new Approach(path.stop,a,b,length,gap,path.distance);
                    for(int x=Block(Math.Min(a.X,reach.X)-gap);x<=Block(Math.Max(a.X,reach.X)+gap);x++)
                    for(int y=Block(Math.Min(a.Y,reach.Y)-gap);y<=Block(Math.Max(a.Y,reach.Y)+gap);y++)
                    {
                        if(!survey.TryGetValue((x,y),out var cell))survey[(x,y)]=cell=new List<Approach>(4);
                        cell.Add(item);
                    }
                }
            }
        }

        internal void Offer(CityBuilding b)
        {
            var door=b.Centre-b.Axis.Perp*(b.Depth*.5);
            if(!survey.TryGetValue((Block(door.X),Block(door.Y)),out var spans))return;
            Stop chosen=null;
            double best=WalkLimit;
            foreach(var span in spans)
            {
                if(span.From>=best)continue;
                double across=CityGeometry.SegmentDistance(door,span.Start,span.End,out double fraction);
                double walk=span.From+span.Length*fraction+across;
                if(across>span.Gap || walk>=best)continue;
                var pavement=CityPoint.Lerp(span.Start,span.End,fraction);
                bool dry=true;
                for(double d=0;d<across;d+=1.5)
                {
                    var p=CityPoint.Lerp(door,pavement,d/across);
                    if(graph.Blocked(p.X,p.Y)){dry=false;break;}
                }
                if(!dry)continue;
                best=walk;
                chosen=span.Stop;
            }
            if(chosen==null || best>=chosen.Walk)return;
            if(chosen.Hall!=null)halls.Remove(chosen.Hall);
            chosen.Hall=b;chosen.Walk=best;
            halls[b]=chosen;
        }

        internal bool Serves(CityBuilding b)=>b!=null && halls.ContainsKey(b);
        internal Stop For(CityBuilding b)=>b!=null && halls.TryGetValue(b,out var platform)?platform:null;
        internal MetroCall At(CityBuilding b,double clock,bool active)
        {
            var stop=For(b);
            return stop==null?default:stop.Route.At(stop.Station,clock,active);
        }
    }
}
