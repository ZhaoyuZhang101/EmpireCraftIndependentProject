using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Cartographic widths include the rim. Paving, parcel clearance and walking
    // distances keep their own surveyed widths at street level.
    public static class CityStreetInk
    {
        // At low zoom omit cul-de-sacs and parallel alleys, but never omit
        // the sole way from a group of public streets to the parent town.
        // First contract the always-visible roads, span separate parts via
        // their actual lanes, then prune unused twigs from the lane forest.
        public static HashSet<int> ConnectingLanes(CityStreetGraph g) => Links(g,StreetClass.Street);

        // The first survey also reserved radial country roads. A later
        // expressway label cannot sever the only public way into a ward.
        internal static HashSet<int> FoundingLinks(CityStreetGraph g) => Links(g,StreetClass.Expressway);

        static HashSet<int> Links(CityStreetGraph g,StreetClass threshold)
        {
            bool founding=threshold==StreetClass.Expressway;
            bool Public(StreetEdge e)=>founding?e.Class<StreetClass.Expressway:e.Class>=threshold;
            bool Candidate(StreetEdge e)=>founding?e.Class==StreetClass.Expressway && e.Era==0:e.Class<threshold;
            var parent=new int[g.Nodes.Count];
            for(int i=0;i<parent.Length;i++)parent[i]=i;
            int Root(int i)
            {
                while(parent[i]!=i)i=parent[i]=parent[parent[i]];
                return i;
            }
            bool Union(StreetEdge e)
            {
                int a=Root(e.A),b=Root(e.B);
                if(a==b)return false;
                parent[b]=a;return true;
            }
            int first=-1;
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Class==StreetClass.Rail || !Public(e))continue;
                Union(e);first=e.A;
            }
            if(first<0)return null;
            first=Root(first);
            bool divided=false;
            foreach(var e in g.Edges)
                if(e.Alive && e.Class!=StreetClass.Rail && Public(e) && Root(e.A)!=first)
                {divided=true;break;}
            if(!divided)return founding?null:g.GateApproaches;
            var lanes=new List<(double length,int id)>();
            var branches=new int[parent.Length];
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Class==StreetClass.Rail)continue;
                if(Public(e))
                {
                    branches[e.A]=branches[e.B]=-1;
                    continue;
                }
                if(!Candidate(e))continue;
                var d=g.PA(e)-g.PB(e);
                lanes.Add((CityPoint.Dot(d,d),e.Id));
            }
            lanes.Sort();
            var keep=new HashSet<int>();
            foreach(var lane in lanes)
            {
                var e=g.Edges[lane.id];
                if(!Union(e))continue;
                keep.Add(e.Id);
                if(branches[e.A]>=0)branches[e.A]++;
                if(branches[e.B]>=0)branches[e.B]++;
            }
            for(int i=0;i<branches.Length;i++)
            {
                int at=i;
                while(branches[at]==1)
                {
                    branches[at]=0;
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        if(!keep.Remove(id))continue;
                        var e=g.Edges[id];
                        at=e.A==at?e.B:e.A;
                        if(branches[at]>0)branches[at]--;
                        break;
                    }
                }
            }
            if(!founding && g.GateApproaches!=null)keep.UnionWith(g.GateApproaches);
            return keep.Count==0?null:keep;
        }

        public static double Radius(StreetClass cls, double pavement) => cls switch
        {
            StreetClass.Expressway => Math.Min(5.05, pavement * .55),
            StreetClass.Trunk or StreetClass.Arterial => Math.Min(3.62, pavement * .64),
            StreetClass.Street => Math.Min(2.26, pavement * .70),
            StreetClass.Rail => Math.Min(2.16,pavement),
            _ => Math.Min(1.48, pavement * .70)
        };

        public static (byte r, byte g, byte b) Colour(StreetClass cls, bool rim) => cls switch
        {
            StreetClass.Expressway => rim ? ((byte)222,(byte)153,(byte)76) : ((byte)255,(byte)203,(byte)126),
            StreetClass.Trunk or StreetClass.Arterial => rim ? ((byte)221,(byte)185,(byte)109) : ((byte)255,(byte)236,(byte)169),
            StreetClass.Rail => rim ? ((byte)140,(byte)140,(byte)144) : ((byte)215,(byte)216,(byte)214),
            _ => rim ? ((byte)194,(byte)190,(byte)179) : ((byte)252,(byte)250,(byte)244)
        };

        internal readonly struct Segment
        {
            public readonly CityPoint A, B;
            public readonly StreetClass Class;
            public readonly int Edge;
            public readonly bool Reserved,Field;
            public Segment(CityPoint a, CityPoint b, StreetClass kind,int edge,bool reserved=false,bool field=false)
            { A=a; B=b; Class=kind; Edge=edge; Reserved=reserved; Field=field; }
        }

        // Trim degree-two bends only. Quadratic fillets fit inside the reserved
        // verge, and an actual T, bridge or gate keeps its surveyed anchor.
        internal static List<Segment> Trace(CityStreetGraph g, bool detail,CityLayout layout=null)
        {
            var result = new List<Segment>(g.Edges.Count);
            var connectors=detail?null:Links(g,StreetClass.Arterial);
            void Add(CityPoint a,CityPoint b,StreetClass kind,int id)
            {
                if(layout==null || !layout.PrintedOutlet(id,a,b,out var run))
                {result.Add(new Segment(a,b,kind,id));return;}
                if(!run.Start.Equals(run.Door))result.Add(new Segment(run.Start,run.Door,kind,id));
                if(!run.Door.Equals(run.Field))result.Add(new Segment(run.Door,run.Field,kind,id,field:true));
                if(!run.Field.Equals(run.End))result.Add(new Segment(run.Field,run.End,kind,id,true));
            }
            var trim = new double[g.Nodes.Count];
            foreach (var n in g.Nodes)
            {
                if (g.Degree(n.Id) != 2) continue;
                StreetEdge a = null, b = null;
                foreach (int id in n.Edges)
                {
                    var e = g.Edges[id];
                    if (!e.Alive) continue;
                    if (a == null) a = e; else b = e;
                }
                if (a.Bridge || b.Bridge || a.Class != b.Class || a.Class == StreetClass.Rail ||
                    !detail && a.Class < StreetClass.Arterial) continue;
                var u = g.P(a.A == n.Id ? a.B : a.A)-n.P;
                var v = g.P(b.A == n.Id ? b.B : b.A)-n.P;
                double cosine = CityPoint.Dot(u.Normalized,v.Normalized);
                if (cosine < -.998 || cosine > .68) continue;
                double half = g.RoadHalfWidth(a.Class);
                double amount = Math.Min(.39 * Math.Min(u.Length,v.Length),1.65*half);
                // The curve deviates by at most a quarter of either arm at
                // the vertex, with more clearance left on sharper bends.
                amount = Math.Min(amount, 3.6*(half-Radius(a.Class,half)));
                if (g.GateTurnLimits!=null && g.GateTurnLimits.TryGetValue(n.Id,out double limit))
                    amount=Math.Min(amount,limit);
                if (amount < .15) continue;
                trim[n.Id] = amount;
                var p = n.P + u.Normalized*amount;
                var q = n.P + v.Normalized*amount;
                var prev = p;
                for (int i=1;i<=5;i++)
                {
                    double t = i*.2;
                    var next = CityPoint.Lerp(CityPoint.Lerp(p,n.P,t),CityPoint.Lerp(n.P,q,t),t);
                    Add(prev,next,a.Class,i<3?a.Id:b.Id);
                    prev = next;
                }
            }
            foreach (var e in g.Edges)
            {
                if (!e.Alive || !detail && e.Class < StreetClass.Arterial && connectors?.Contains(e.Id)!=true) continue;
                var a = g.PA(e); var b = g.PB(e);
                var axis = (b-a).Normalized;
                Add(a+axis*trim[e.A],b-axis*trim[e.B],e.Class,e.Id);
            }
            return result;
        }

        internal static void Paint(CityGrowth city, int size, double mpp, double ox, double oy,
            bool detail, Action<int,int,(byte,byte,byte),int> paint,CityLayout layout=null,
            IReadOnlyCollection<CityPoint> openOutlets=null)
        {
            var survey = city.Site.Terrain as ICityGroundLimits;
            var g = city.Graph;
            var lines = Trace(g,detail,layout);
            bool Pending(int id,bool field)
            {
                if(layout==null)return false;
                CityPoint tip;
                if(!(field?layout.FarmApproach(id,out tip):layout.SurveyedOutlet(id,out tip)))return false;
                if(openOutlets!=null)
                    foreach(var paid in openOutlets)
                        if(tip.Equals(paid))return false;
                return true;
            }
            // Prefer main roads in the final layer, irrespective of insertion order.
            for (int pass=0;pass<2;pass++)
            for (StreetClass cls=StreetClass.Lane;cls<=StreetClass.Rail;cls++)
            {
                bool rim = pass == 0;
                bool major = cls >= StreetClass.Arterial && cls != StreetClass.Rail;
                var colour = Colour(cls,rim);
                double outer = Math.Max(major ? 1.35 : .89, Radius(cls,g.RoadHalfWidth(cls))/mpp);
                double radius = rim ? outer : outer-Math.Clamp(outer*.19, .36, Math.Max(.36,.64/mpp));
                foreach (var s in lines)
                {
                    if (s.Class != cls) continue;
                    bool pending=s.Reserved && Pending(s.Edge,false);
                    bool field=s.Field && Pending(s.Edge,true);
                    if(pending && city.Site.UnwalledVillage || field && rim)continue;
                    // Regional textures are mipmapped far below their first
                    // resolution. A broad amber line survives that reduction
                    // as a false motorway. Print survey marks on details only.
                    if(pending && (!rim || !detail || mpp>1.35))continue;
                    // Beyond the final house keep one light, narrow farm
                    // road as far as the working headland. An open market
                    // route retains the full trunk and its casing throughout.
                    double r=field?Math.Max(.58,1.48/mpp):pending?.67:radius;
                    var axis=pending?(s.B-s.A).Normalized:default;
                    var a = new CityPoint((s.A.X-ox)/mpp,(s.A.Y-oy)/mpp);
                    var b = new CityPoint((s.B.X-ox)/mpp,(s.B.Y-oy)/mpp);
                    int y0 = Math.Max(0,(int)Math.Floor(Math.Min(a.Y,b.Y)-r-1));
                    int y1 = Math.Min(size-1,(int)Math.Ceiling(Math.Max(a.Y,b.Y)+r));
                    // Bound work to the strip even for kilometre-long diagonals.
                    double dx=b.X-a.X, dy=b.Y-a.Y;
                    double slope = Math.Abs(dy)<1e-8 ? 0 : dx/dy;
                    double pad = (r+1)*Math.Sqrt(1+slope*slope);
                    double x0 = Math.Min(a.X,b.X)-r-1, x1=Math.Max(a.X,b.X)+r+1;
                    for (int y=y0;y<=y1;y++)
                    {
                        double xmid=a.X+(y+.5-a.Y)*slope;
                        int lo=(int)Math.Max(0,Math.Floor(Math.Abs(dy)<1e-8 ? x0 : Math.Max(x0,xmid-pad)));
                        int hi=(int)Math.Min(size-1,Math.Ceiling(Math.Abs(dy)<1e-8 ? x1 : Math.Min(x1,xmid+pad)));
                        for (int x=lo;x<=hi;x++)
                        {
                            double coverage = r+.5-CityGeometry.SegmentDistance(new CityPoint(x+.5,y+.5),a,b,out _);
                            if(coverage<=0)continue;
                            if(survey!=null)
                            {
                                var p=new CityPoint(ox+(x+.5)*mpp,oy+(y+.5)*mpp);
                                if(survey.StopRoad(p.X,p.Y) && !(cls==StreetClass.Trunk &&
                                    city.TwinApproach(p,Math.Max(3.65,(outer+.5)*mpp))))continue;
                            }
                            var ink=field?((byte)238,(byte)229,(byte)201):colour;
                            if(pending)
                            {
                                double course=((ox+(x+.5)*mpp)*axis.X+(oy+(y+.5)*mpp)*axis.Y)/Math.Max(9,10*mpp);
                                if(course-Math.Floor(course)>.5)continue;
                                ink=((byte)145,(byte)118,(byte)86);
                                coverage*=.75;
                            }
                            if(cls==StreetClass.Rail && city.PassengerTerminal is CityRailTerminal stop)
                            {
                                var local=new CityPoint(ox+(x+.5)*mpp,oy+(y+.5)*mpp);
                                double phase=CityPoint.Dot(local-stop.Stop,stop.Axis)/Math.Max(10.4,mpp*6.4);
                                bool dash=phase-Math.Floor(phase)>.55;
                                ink=rim || !dash ? ((byte)82,(byte)97,(byte)114) : ((byte)235,(byte)238,(byte)240);
                            }
                            paint(x,y,ink,(int)(255*Math.Min(coverage,1)));
                        }
                    }
                }
            }
        }
    }
}
