using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLightRail
    {
        readonly CityParcelIndex access=new CityParcelIndex();

        // Street trees, wayfinding and shelters observe the physical footprint
        // of the glass lift, not its projection over the road.
        public bool Occupied(CityPoint a,CityPoint b,double clearance)=>access.Blocked(a,b,clearance);

        internal CityLightRail(CityGrowth city,CityLayout layout)
        {
            if(city==null)throw new ArgumentNullException(nameof(city));
            if(city.Era<4 || city.Population<9000 || city.Contracts!=null || city.Site.UnwalledVillage)return;
            new Survey(city,layout,this).Build();
        }

        sealed class Survey
        {
            readonly CityGrowth city;
            readonly CityLayout layout;
            readonly CityStreetGraph graph;
            readonly CityLightRail network;
            readonly CityParcelIndex occupied=new CityParcelIndex();
            readonly CityParcelIndex reservations=new CityParcelIndex();
            readonly List<(List<int> nodes,double score)> routes=new List<(List<int>,double)>();
            readonly List<int> left=new List<int>(),right=new List<int>();
            readonly HashSet<int> visited=new HashSet<int>();
            readonly double road;
            readonly byte[] flags;
            readonly int limit;
            const double RailClear=4.28, Overrun=15.6;

            internal Survey(CityGrowth city,CityLayout layout,CityLightRail network)
            {
                this.city=city;
                this.layout=layout;
                this.network=network;
                graph=city.Graph;
                road=graph.PavedHalfWidth(StreetClass.Arterial);
                flags=new byte[graph.Edges.Count];
                limit=city.Era<5 || city.Population<75000 ? 1 : city.Population<270000 ? 2 : 3;
            }

            bool Dry(CityPoint p)
            {
                var t=city.Site.Terrain;
                return city.Field.Inside(p) && (t==null || !t.IsWater(p.X,p.Y) && !t.IsSteep(p.X,p.Y));
            }

            bool Protected(CityPoint p,double clearance) =>
                city.IsHistoric(p) || city.Field.Has(p,CityField.Core|CityField.Park) ||
                layout.HeritageObstructs(p,clearance) ||
                city.Station.HasValue && CityPoint.Distance(p,city.Station.Value)<76+clearance;

            bool Available(StreetEdge edge)
            {
                if(flags[edge.Id]!=0)return flags[edge.Id]==1;
                flags[edge.Id]=2;
                if(!edge.Alive || edge.Bridge || edge.Class!=StreetClass.Arterial)return false;
                var a=graph.PA(edge);var b=graph.PB(edge);
                double length=CityPoint.Distance(a,b);
                if(length<3.5)return false;
                var m=(a+b)*.5;
                if(!Dry(m) || Protected(m,RailClear))return false;
                flags[edge.Id]=1;
                return true;
            }

            // Trace the continuous avenue in both directions. A branch with
            // a sharp turn is a street transfer, never a kink in the rails.
            void Extend(List<int> side,int previous,int node)
            {
                side.Clear();
                for(double distance=0;distance<2100;)
                {
                    side.Add(node);
                    var p=graph.P(node);
                    var direction=(p-graph.P(previous)).Normalized;
                    int best=-1,next=-1;
                    double alignment=.962;
                    foreach(int id in graph.Nodes[node].Edges)
                    {
                        var edge=graph.Edges[id];
                        if(!Available(edge))continue;
                        int other=edge.A==node?edge.B:edge.A;
                        if(visited.Contains(other))continue;
                        var q=graph.P(other);
                        double score=CityPoint.Dot(direction,(q-p).Normalized);
                        if(score<=alignment)continue;
                        best=id;next=other;alignment=score;
                    }
                    if(next<0)break;
                    flags[best]=3;
                    visited.Add(next);
                    distance+=CityPoint.Distance(p,graph.P(next));
                    previous=node;node=next;
                }
            }

            internal void Build()
            {
                // An arterial median must leave space on each side for the
                // through carriageway, the cycle strip and a real footway.
                if(road<10.5)return;
                foreach(var e in graph.Edges)
                {
                    if(!Available(e))continue;
                    flags[e.Id]=3;
                    visited.Clear();
                    visited.Add(e.A);visited.Add(e.B);
                    Extend(left,e.B,e.A);
                    Extend(right,e.A,e.B);
                    left.Reverse();
                    left.AddRange(right);
                    double length=0,centre=double.MaxValue;
                    for(int k=1;k<left.Count;k++)
                    {
                        var a=graph.P(left[k-1]); var b=graph.P(left[k]);
                        length+=CityPoint.Distance(a,b);
                        centre=Math.Min(centre,CityGeometry.SegmentDistance(city.Site.Centre,a,b,out _));
                    }
                    if(length<168)continue;
                    double score=Math.Min(length,1750)-.25*centre;
                    routes.Add((new List<int>(left),score));
                }
                if(routes.Count==0)return;
                routes.Sort((a,b)=>a.score!=b.score?b.score.CompareTo(a.score):a.nodes[0].CompareTo(b.nodes[0]));
                // A survey never cuts through an existing building, warehouse
                // platform or planted shoulder in order to fit an entrance.
                foreach(var lot in layout.Lots)
                {
                    if(lot.Zone==CityZone.Field && lot.Outline?.Count>=3)occupied.Add(lot.Outline.ToArray());
                    foreach(var b in lot.Buildings)occupied.Add(b.Footprint);
                }
                bool elevated=city.Era>=5;
                // Survey one viable interchange before allocating long
                // outer corridors. The terminal and its reserved rail land
                // can change which of the former trunk routes survive.
                List<int> linked=null;
                if(elevated && city.Chronicle.Transit.Count>0)
                foreach(var candidate in routes)
                {
                    if(!NearMetro(candidate.nodes))continue;
                    var line=Fit(candidate.nodes,true);
                    if(line==null || !line.Stops.Exists(s=>s.Interchange!=0))continue;
                    Accept(line);
                    linked=candidate.nodes;
                    if(network.Lines.Count>=limit)return;
                    break;
                }
                foreach(var candidate in routes)
                {
                    if(candidate.nodes==linked)continue;
                    var line=Fit(candidate.nodes,elevated);
                    if(line==null)continue;
                    Accept(line);
                    if(network.Lines.Count>=limit)return;
                }

                void Accept(Line line)
                {
                    network.Lines.Add(line);
                    for(int i=1;i<line.Points.Count;i++)
                        reservations.Strip(line.Points[i-1],line.Points[i],8,city.Site.HalfExtent);
                    if(elevated)foreach(var stop in line.Stops)
                        network.access.Add(CityGeometry.Quad(stop.Access,stop.Along,1.69,1.51));
                }
            }

            bool NearMetro(List<int> nodes)
            {
                // Cheap corridor test only. A lift is linked exclusively
                // by Connection() after its exact footprint has passed.
                double reach=126+road+6;
                for(int i=1;i<nodes.Count;i++)
                {
                    var a=graph.P(nodes[i-1]);var b=graph.P(nodes[i]);
                    double x0=Math.Min(a.X,b.X)-reach,x1=Math.Max(a.X,b.X)+reach;
                    double y0=Math.Min(a.Y,b.Y)-reach,y1=Math.Max(a.Y,b.Y)+reach;
                    foreach(var route in city.Chronicle.Transit)
                    foreach(var station in route)
                        if(station.X>=x0 && station.X<=x1 && station.Y>=y0 && station.Y<=y1 &&
                            CityGeometry.SegmentDistance(station,a,b,out _)<reach)return true;
                }
                return false;
            }

            // Trim each bend to a short quadratic easement. This preserves
            // the measured tangent on every platform and keeps both trucks of
            // the short articulated cars inside the surveyed road corridor.
            Line Smooth(List<int> nodes,bool elevated)
            {
                var line=new Line(network.Lines.Count+1,elevated);
                line.Add(graph.P(nodes[0]));
                for(int j=1;j<nodes.Count-1;j++)
                {
                    var p=graph.P(nodes[j]);
                    var a=graph.P(nodes[j-1])-p;
                    var b=graph.P(nodes[j+1])-p;
                    double trim=Math.Min(11,Math.Min(a.Length,b.Length)*.34);
                    if(CityPoint.Dot(a.Normalized,b.Normalized)<-.99992)
                    {line.Add(p);continue;}
                    var enter=p+a.Normalized*trim;
                    var exit=p+b.Normalized*trim;
                    for(int n=0;n<=4;n++)
                    {
                        double t=n*.25;
                        line.Add(CityPoint.Lerp(CityPoint.Lerp(enter,p,t),CityPoint.Lerp(p,exit,t),t));
                    }
                }
                line.Add(graph.P(nodes[nodes.Count-1]));
                return line;
            }

            bool Clear(CityPoint p,double span)
            {
                if(!Dry(p) || Protected(p,span) || occupied.Blocked(p,p,span) ||
                    reservations.Blocked(p,p,span))return false;
                return !network.Occupied(p,p,span);
            }

            bool Junction(CityPoint p,CityPoint direction,double margin)
            {
                foreach(int id in graph.EdgesNear(p,p,margin+17))
                {
                    var edge=graph.Edges[id];
                    var a=graph.PA(edge);var b=graph.PB(edge);
                    if(edge.Class==StreetClass.Arterial &&
                        Math.Abs(CityPoint.Dot(direction,(b-a).Normalized))>.925)continue;
                    if(CityGeometry.SegmentDistance(p,a,b,out _)<margin+graph.PavedHalfWidth(edge.Class))return true;
                }
                return false;
            }

            int Connection(CityPoint entrance)
            {
                double best=126;
                int chosen=0;
                var transit=city.Chronicle.Transit;
                for(int i=0;i<transit.Count;i++)foreach(var stop in transit[i])
                {
                    double d=CityPoint.Distance(entrance,stop);
                    if(d>=best)continue;
                    bool accessible=true;
                    for(double t=2;t<d;t+=3)
                        if(!Dry(CityPoint.Lerp(entrance,stop,t/d))){accessible=false;break;}
                    if(accessible){best=d;chosen=i+1;}
                }
                return chosen;
            }

            bool TryStop(Line line,double distance,out Stop stop)
            {
                stop=default;
                if(distance<Overrun+5 || distance>line.Length-Overrun-5)return false;
                var p=line.At(distance);var axis=line.Along(distance);
                if(!Clear(p,RailClear) || Junction(p,axis,PlatformHalf+2))return false;
                for(int side=-1;side<=1;side+=2)
                {
                    var end=line.At(distance+side*PlatformHalf);
                    if(CityPoint.Distance(end,p+axis*(side*PlatformHalf))>.024)return false;
                }
                var normal=new CityPoint(axis.Y,-axis.X);
                for(int side=1;side>=-1;side-=2)
                {
                    var outward=normal*side;
                    if(!line.Elevated)
                    {
                        var island=p+outward*2.54;
                        stop=new Stop(p,axis,island,distance,side,Connection(island));
                        return true;
                    }
                    // The bridge crosses above the traffic and kerb. Its lift
                    // must have clear land at the outer edge of the pavement.
                    for(int j=0;j<4;j++)
                    {
                        double along=(j<2?8.87:5.34)*(j%2==0?1:-1);
                        var lift=p+outward*(road+2.1)+axis*along;
                        if(!Clear(lift,2.02) || graph.InPaving(lift,1.81))continue;
                        var shape=CityGeometry.Quad(lift,axis,1.76,1.61);
                        if(!CityLayout.OnLand(city,lift,shape) || CityLayout.OnRoad(graph,shape) ||
                            CityLayout.OnWall(city,shape))continue;
                        var gate=p+axis*along+outward*3.13;
                        if(occupied.Blocked(gate,lift,1.55))continue;
                        stop=new Stop(p,axis,lift,distance,side,Connection(lift));
                        return true;
                    }
                }
                return false;
            }

            Line Fit(List<int> nodes,bool elevated)
            {
                var raw=Smooth(nodes,elevated);
                double separation=elevated?182:130;
                double last=-separation;
                for(double d=Overrun+6;d<raw.Length-Overrun-5;d+=5)
                {
                    if(d-last<separation || !TryStop(raw,d,out var stop))continue;
                    if(raw.Stops.Count>0 && d-last>530)
                    {
                        if(raw.Stops.Count>=2)break;
                        raw.Stops.Clear();
                    }
                    raw.Stops.Add(stop);last=d;
                    if(raw.Stops.Count>=9)break;
                }
                if(raw.Stops.Count<2)return null;
                double from=raw.Stops[0].Distance-Overrun;
                double to=raw.Stops[raw.Stops.Count-1].Distance+Overrun;
                var line=new Line(raw.Number,elevated);
                line.Add(raw.At(from));
                for(int i=1;i<raw.Metres.Count;i++)
                    if(raw.Metres[i]>from && raw.Metres[i]<to)line.Add(raw.Points[i]);
                line.Add(raw.At(to));
                foreach(var stop in raw.Stops)
                {
                    line.Stations.Add(stop.Point);
                    line.Stops.Add(new Stop(stop.Point,stop.Along,stop.Access,stop.Distance-from,stop.Side,stop.Interchange));
                }
                for(int i=1;i<line.Points.Count;i++)
                {
                    var a=line.Points[i-1];var b=line.Points[i];
                    if(occupied.Blocked(a,b,RailClear) || reservations.Blocked(a,b,RailClear))return null;
                    var side=(b-a).Normalized.Perp*RailClear;
                    int count=(int)Math.Ceiling(CityPoint.Distance(a,b)/3.3);
                    for(int k=0;k<=count;k++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)k/count);
                        if(Protected(p,RailClear) || !Dry(p) || !Dry(p+side) || !Dry(p-side))return null;
                    }
                }
                return Piers(line)?line:null;
            }

            bool Piers(Line line)
            {
                // Keep shafts clear of crossing alignments and zebra pads.
                bool Safe(double s)
                {
                    var p=line.At(s);
                    if(Junction(p,line.Along(s),4.46))return false;
                    if(!line.Elevated)
                        foreach(var stop in line.Stops)
                            if(Math.Abs(stop.Distance-s)<PlatformHalf+.7)return false;
                    return true;
                }
                double previous=-1;
                while(previous<line.Length-9)
                {
                    double best=double.PositiveInfinity;
                    double chosen=-1;
                    double first=previous<0?1:previous+12;
                    double limit=Math.Min(line.Length-1,previous<0?9:previous+46);
                    for(double d=first;d<=limit;d+=1)
                    {
                        double target=previous<0?3:Math.Min(previous+25,line.Length-3);
                        double score=Math.Abs(d-target);
                        if(score>=best || !Safe(d))continue;
                        chosen=d;
                        best=score;
                    }
                    if(chosen<0)return false;
                    line.Supports.Add(chosen);
                    previous=chosen;
                }
                return true;
            }
        }
    }
}
