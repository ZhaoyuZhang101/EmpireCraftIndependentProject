using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Crossing permission is deliberately narrower than IsWater: only a coastal
    // survey can distinguish an arm of the sea from a cliff or a neighbour.
    public interface ICityCoastalGround : ICityGroundLimits
    {
        bool IsSea(double x,double y);
    }

    public enum CityBridgeKind : byte { Timber, StoneArch, Truss, Girder, CableStayed }

    // A derived, shore-to-shore piece of a street, in the same metres as the
    // city graph. It is safe to rebuild this from older street/save versions.
    public readonly struct CityBridge
    {
        public readonly int Edge, Bays;
        public readonly CityPoint Start, End, Axis;
        public readonly StreetClass Class;
        public readonly CityBridgeKind Kind;
        public readonly double Length, WaterLength, Half, Rise;
        public readonly bool Marine, Flyover;

        internal CityBridge(StreetEdge edge, CityPoint a,CityPoint b,double wet,double half,int era,bool sea,bool flyover=false)
        {
            Edge=edge.Id; Class=edge.Class; Start=a; End=b;
            Axis=(b-a).Normalized; Length=(b-a).Length; WaterLength=wet;
            Marine=sea; Half=half; Flyover=flyover;
            Kind=era<=1 ? CityBridgeKind.Timber :
                era<=3 ? CityBridgeKind.StoneArch :
                era>=5 && wet>=82 && edge.Class!=StreetClass.Rail ? CityBridgeKind.CableStayed :
                era==4 && wet>18 || edge.Class==StreetClass.Rail && wet>24 ? CityBridgeKind.Truss :
                CityBridgeKind.Girder;
            // Odd bay counts keep a clear opening on the channel centreline.
            double maxBay=Kind switch {
                CityBridgeKind.Timber=>9, CityBridgeKind.StoneArch=>17,
                CityBridgeKind.Truss=>56, _=>42
            };
            Bays=flyover || Kind==CityBridgeKind.CableStayed ? 3 : Math.Max(1,(int)Math.Ceiling(Length/maxBay))|1;
            // A gently crowned deck joins both pavements at grade. These are
            // stylised dimensions for the game, not engineering load ratings.
            Rise=flyover?5.1:Math.Min(sea ? 6 : 3.8,Length*(Class==StreetClass.Rail ? .008 : .019));
        }

        public double PierFraction(int i) => Flyover && i>0 && i<Bays ? (i==1?.25:.75) :
            Kind!=CityBridgeKind.CableStayed || i<=0 || i>=Bays ? (double)i/Bays : i==1 ? .235 : .765;

        public double Height(CityPoint p)
        {
            var offset=p-Start;
            double d=CityPoint.Dot(offset,Axis);
            if (d<=0 || d>=Length || Math.Abs(CityPoint.Dot(offset,Axis.Perp))>Half+.3)return 0;
            if(Flyover)
            {
                // Short vertical easements lead into a constant-grade ramp.
                // A level crown keeps full clearance across both lower walks.
                double run=Length*.37,along=Math.Min(d,Length-d);
                if(along>=run)return Rise;
                const double ease=4;
                double station=along<ease?along*along/(2*ease):
                    along>run-ease?run-ease-(run-along)*(run-along)/(2*ease):along-ease*.5;
                return Rise*station/(run-ease);
            }
            double t=d/Length;
            return 4*t*(1-t)*Rise;
        }
    }

    public static class CityBridgeSurvey
    {
        static bool Wet(CityStreetGraph g,CityPoint p) =>
            g.Survey?.IsWater(p.X,p.Y) ?? g.Water(p.X,p.Y);

        // Resolve to about a centimetre even when a river falls between two
        // street vertices. A dry island splits the crossing into two decks.
        static double Bank(CityStreetGraph g, CityPoint a, CityPoint u, double lo, double hi, bool wasWet)
        {
            for(int k=0;k<9;k++)
            {
                double mid=(lo+hi)*.5;
                if(Wet(g,a+u*mid)==wasWet)lo=mid;
                else hi=mid;
            }
            return (lo+hi)*.5;
        }

        // Recognise a genuine two-level crossing in a V1 save. Neither
        // elevation nor extra flags are stored. A motorway above a river
        // without the separate, intersecting lower road is a normal span.
        public static bool IsFlyover(CityStreetGraph graph,StreetEdge edge)
        {
            if(!edge.Alive || edge.Class!=StreetClass.Expressway || !edge.Bridge || edge.Era<5)return false;
            var a=graph.PA(edge);var b=graph.PB(edge);var u=(b-a).Normalized;
            foreach(int id in graph.EdgesNear(a,b,1))
            {
                var other=graph.Edges[id];
                if(other.Bridge || other.Class<StreetClass.Street || other.Class>StreetClass.Trunk ||
                   Math.Abs(CityPoint.Dot(u,(graph.PB(other)-graph.PA(other)).Normalized))>.46)continue;
                if(CityGeometry.Intersect(a,b,graph.PA(other),graph.PB(other),out double t,out _) &&
                   t>.35 && t<.65)return true;
            }
            return false;
        }

        public static List<CityBridge> Build(CityStreetGraph graph,int era)
        {
            var result=new List<CityBridge>();
            var joined=new HashSet<int>();
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || joined.Contains(e.Id))continue;
                var a=graph.PA(e); var b=graph.PB(e);
                if(IsFlyover(graph,e))
                {
                    result.Add(new CityBridge(e,a,b,0,graph.PavedHalfWidth(e.Class),era,false,true));
                    continue;
                }
                bool wetA=Wet(graph,a),wetB=Wet(graph,b);
                if(wetA!=wetB)
                {
                    // A later grid/rail intersection can split a straight street in
                    // the river. Follow that street only; never turn onto a branch.
                    if(wetA)(a,b)=(b,a);
                    int at=wetA ? e.A : e.B;
                    var axis=(b-a).Normalized;
                    for(int k=0;k<24 && Wet(graph,b);k++)
                    {
                        int next=-1,edge=-1;
                        foreach(int id in graph.Nodes[at].Edges)
                        {
                            var other=graph.Edges[id];
                            if(!other.Alive || other.Class!=e.Class || joined.Contains(id))continue;
                            int n=other.A==at?other.B:other.A;
                            if(CityPoint.Dot((graph.P(n)-b).Normalized,axis)<.9999 ||
                                Math.Abs(CityPoint.Cross(graph.P(n)-a,axis))>.18)continue;
                            next=n; edge=id; break;
                        }
                        if(next<0)break;
                        joined.Add(edge);
                        at=next; b=graph.P(next);
                    }
                }
                double length=(b-a).Length;
                if(length<1)continue;
                var u=(b-a).Normalized;
                double half=graph.PavedHalfWidth(e.Class);
                int steps=Math.Max(1,(int)Math.Ceiling(length/1.25));
                double step=length/steps;
                bool wet=Wet(graph,a),marine=false;
                double start=-1,previous=0;
                for(int i=1;i<=steps;i++)
                {
                    var p=a+u*(step*i);
                    bool hit=Wet(graph,p);
                    if(hit && graph.Survey is ICityCoastalGround coast && coast.IsSea(p.X,p.Y))marine=true;
                    if(wet==hit)continue;
                    double at=Bank(graph,a,u,step*(i-1),step*i,wet);
                    wet=hit;
                    if(hit) { start=at;continue; }
                    double water=at-start;
                    if(start>=0 && water>=.65 && water<=MaxSpan(era,marine))
                    {
                        // Preserve short historical abutments. Newly surveyed
                        // spans reserve six dry metres on both shoulders.
                        double seat=era>=4?6:Math.Max(1,Math.Min(4,half*.57));
                        double from=start-Math.Min(seat,(start-previous)*(previous>0?.45:1));
                        double to=Math.Min(length,at+seat);
                        // Reserve the opposite approach when channels are separated
                        // by a small dry bar. Never join the banks over that bar.
                        for(double offset=.25;offset<seat*2 && at+offset<length;offset+=.25)
                            if(Wet(graph,a+u*(at+offset))) { to=at+offset*.42; break; }
                        // A short old culvert can end at a junction just
                        // past one bank. Trim only the longer dry extension,
                        // keeping the deck crown in the middle half of the
                        // measured water. New 6 m seats remain unchanged.
                        double apron=Math.Min(start-from,to-at);
                        from=Math.Max(from,start-apron-water*.5);
                        to=Math.Min(to,at+apron+water*.5);
                        if(from>=0 && to>from && !Wet(graph,a+u*from) && !Wet(graph,a+u*to))
                            result.Add(new CityBridge(e,a+u*from,a+u*to,water,half,era,marine));
                    }
                    previous=at;
                    start=-1;marine=false;
                }
            }
            return result;
        }

        static double MaxSpan(int era,bool sea) => sea ? era>=5 ? 320 : era>=4 ? 105 : 0 : 400;

        // New bridges use a dry approach, a single continuous crossing and a
        // dry exit on all three survey lines. Test both shoulders, not only the
        // road centre. A strait may be crossed only by this explicit operation.
        internal static bool CanCross(CityStreetGraph g,CityPoint a,CityPoint b,StreetClass cls,int era,
            List<int> replacing=null)
        {
            double length=(b-a).Length,half=g.PavedHalfWidth(cls);
            if(length<5 || length>820)return false;
            var u=(b-a).Normalized;
            int steps=(int)Math.Ceiling(length);
            double step=length/steps;
            bool sea=false;
            double l0=0,r0=0;
            for(int rail=-1;rail<=1;rail++)
            {
                var origin=a+u.Perp*(half*rail);
                bool wet=false;
                double start=-1,end=-1;
                for(int i=0;i<=steps;i++)
                {
                    var p=origin+u*(step*i);
                    bool hit=Wet(g,p);
                    bool ocean=g.Survey is ICityCoastalGround coast && coast.IsSea(p.X,p.Y);
                    if(g.Survey!=null && (g.Survey.IsSteep(p.X,p.Y) ||
                        g.Survey.StopRoad(p.X,p.Y) && !(hit && ocean))) return false;
                    if(hit && ocean)sea=true;
                    if(hit==wet) continue;
                    if(hit && (i==0 || start>=0))return false;
                    double cut=Bank(g,origin,u,(i-1)*step,i*step,wet);
                    if(hit)start=cut;else end=cut;
                    wet=hit;
                }
                double apron=era>=4?6:Math.Max(2,half*.42);
                if(start<apron-.002 || end<=start+1 || length-end<apron-.002 ||
                    end-start>MaxSpan(era,sea))return false;
                // Reject longitudinal causeways and glancing approaches. Skew
                // is measured from bank displacement across the actual width.
                if(rail==-1) { l0=start; r0=end; }
                if(rail==1 && Math.Max(Math.Abs(start-l0),Math.Abs(end-r0))>
                    (era>=4?CityBridgeAlignment.MaximumBankSkew:.9)*half)return false;
            }
            foreach(int id in g.EdgesNear(a,b,1))
            {
                var edge=g.Edges[id];
                // A submerged control vertex of the very ford being
                // replaced is not an independent crossing in the channel.
                if(!edge.Alive || replacing?.Contains(id)==true)continue;
                if(CityGeometry.Intersect(a,b,g.PA(edge),g.PB(edge),out double t,out _) &&
                    Wet(g,CityPoint.Lerp(a,b,t)))return false;
            }
            return true;
        }
    }
}
