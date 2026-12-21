using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // Area growth alone cannot justify a second curtain. A city on a
        // peninsula can double in area but still have a single viable quay.
        // Check segment pairs so a narrow inlet between two dry corners
        // cannot cut back through the old ring.
        internal static bool SeparateRings(IReadOnlyList<CityPoint> inner,IReadOnlyList<CityPoint> outer,double gap)
        {
            if(inner==null || outer==null || inner.Count<3 || outer.Count<3 || !CityGeometry.Contains(outer,inner[0]))return false;
            for(int i=0;i<inner.Count;i++)
            {
                var a=inner[i];var b=inner[(i+1)%inner.Count];
                double xmin=Math.Min(a.X,b.X)-gap,xmax=Math.Max(a.X,b.X)+gap;
                double ymin=Math.Min(a.Y,b.Y)-gap,ymax=Math.Max(a.Y,b.Y)+gap;
                for(int j=0;j<outer.Count;j++)
                {
                    var p=outer[j];var q=outer[(j+1)%outer.Count];
                    if(p.X<xmin && q.X<xmin || p.X>xmax && q.X>xmax ||
                       p.Y<ymin && q.Y<ymin || p.Y>ymax && q.Y>ymax)continue;
                    if(CityGeometry.Intersect(a,b,p,q,out _,out _) ||
                       CityGeometry.SegmentDistance(a,p,q,out _)<gap || CityGeometry.SegmentDistance(b,p,q,out _)<gap ||
                       CityGeometry.SegmentDistance(p,a,b,out _)<gap || CityGeometry.SegmentDistance(q,a,b,out _)<gap)return false;
                }
            }
            return true;
        }

        // At a long, narrow inlet the historic walk led all the way to the
        // head of the creek. Where an existing crossing now carries through
        // traffic, retain both old streets as local frontage roads.
        internal static Predicate<CityPoint> BypassedQuays(IReadOnlyList<CityPoint> ring,
            IReadOnlyList<(CityPoint a,CityPoint b)> crossings)
        {
            if(ring==null || ring.Count<3 || crossings.Count==0)return null;
            var station=new double[ring.Count+1];
            for(int i=0;i<ring.Count;i++)
                station[i+1]=station[i]+(ring[(i+1)%ring.Count]-ring[i]).Length;
            double circuit=station[ring.Count];
            if(circuit<90)return null;
            double Locate(CityPoint p,out CityPoint foot)
            {
                double best=double.PositiveInfinity,at=0;
                foot=default;
                for(int i=0;i<ring.Count;i++)
                {
                    var a=ring[i];var b=ring[(i+1)%ring.Count];
                    double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                    if(d>=best)continue;
                    best=d;foot=CityPoint.Lerp(a,b,t);
                    at=station[i]+(station[i+1]-station[i])*t;
                }
                return at;
            }
            var bypasses=new List<(double from,double length)>();
            foreach(var (a,b) in crossings)
            {
                if((a-b).Length>95)continue;
                double lo=Locate(a,out var p);double hi=Locate(b,out var q);
                if((p-a).Length>22 || (q-b).Length>22)continue;
                double across=(q-p).Length;
                if(across<7 || across>85 || CityPoint.Dot((p-q).Normalized,(a-b).Normalized)<.63)continue;
                if(lo>hi)(lo,hi)=(hi,lo);
                double distance=hi-lo;
                if(distance>circuit*.5){lo=hi;distance=circuit-distance;}
                if(distance>=Math.Max(48,across*2.3) && distance<Math.Min(500,circuit*.38))
                    bypasses.Add((lo,distance));
            }
            if(bypasses.Count==0)return null;
            return p=>
            {
                double at=Locate(p,out _);
                foreach(var section in bypasses)
                {
                    double delta=at-section.from;
                    if(delta<0)delta+=circuit;
                    if(delta<section.length)return true;
                }
                return false;
            };
        }

        // Pair whole stretches, not individual chords. Otherwise splitting one
        // side at a gate can make the winning bank alternate every few metres.
        internal int ResolveDualBankBoulevards()
        {
            var g=Graph;
            ICityTerrain terrain=g.Survey??Site.Terrain;
            if(terrain==null)return 0;
            var normals=new Dictionary<int,CityPoint>();
            var pairs=new List<(int first,int second,double overlap)>();
            var historic=new Dictionary<int,bool>();
            bool Wall(StreetEdge edge)
            {
                if(historic.TryGetValue(edge.Id,out bool known))return known;
                bool found=false;
                if(edge.Era==2 || edge.Era==3)
                foreach(var wall in Walls)
                    if(wall.Demolished && OnPolyline(wall.RingStreet,g.PA(edge)) &&
                       OnPolyline(wall.RingStreet,g.PB(edge))){found=true;break;}
                historic.Add(edge.Id,found);
                return found;
            }
            bool Wet(CityPoint p)=>terrain.IsWater(p.X,p.Y);
            bool Channel(CityPoint a,CityPoint b,out double width)
            {
                width=0;
                double distance=(b-a).Length;
                if(distance<12 || distance>151 || Wet(a) || Wet(b))return false;
                // Locate both physical banks to centimetres. Centre-line
                // spacing includes the two quays, which may be asymmetric.
                int n=(int)Math.Ceiling(distance/2);
                // A valid channel has one wet interval flanked by at most
                // 43 m of dry quay on either side. On a long section the
                // existing middle sample must be inside that interval.
                int middle=distance>=90 ? n/2 : -1;
                if(middle>=0 && !Wet(CityPoint.Lerp(a,b,(double)middle/n)))return false;
                int bankLimit=(int)Math.Ceiling(44*n/distance);
                var last=a;
                bool wet=false;
                double start=-1;
                for(int i=1;i<=n;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/n);
                    if((i==middle || Wet(p))!=wet)
                    {
                        var lo=last;var hi=p;
                        for(int j=0;j<10;j++)
                        {
                            var mid=(lo+hi)*.5;
                            if(Wet(mid)==wet)lo=mid;else hi=mid;
                        }
                        double at=((lo+hi)*.5-a).Length;
                        if(!wet)
                        {
                            if(start>=0 || at>43)return false;
                            start=at;
                        }
                        else
                        {
                            if(distance-at>43)return false;
                            width=at-start;
                        }
                        wet=!wet;
                    }
                    if(i>=bankLimit && start<0)return false;
                    last=p;
                }
                return width>=3 && width<=65.002;
            }
            bool Eligible(StreetEdge e)=>e.Alive && !e.Bridge && e.Class==StreetClass.Arterial;
            foreach(var e in g.Edges)
            {
                if(!Eligible(e))continue;
                var a=g.PA(e);var b=g.PB(e);var axis=(b-a).Normalized;
                foreach(int id in g.Nearby(a,b,151))
                {
                    var f=g.Edges[id];
                    if(id<=e.Id || !Eligible(f))continue;
                    var c=g.PA(f);var d=g.PB(f);
                    if(Math.Abs(CityPoint.Dot(axis,(d-c).Normalized))<.78)continue;
                    double x=CityPoint.Dot(c-a,axis),y=CityPoint.Dot(d-a,axis);
                    double lo=Math.Max(0,Math.Min(x,y)),hi=Math.Min((b-a).Length,Math.Max(x,y));
                    if(hi-lo<.1)continue;
                    double s=(lo+hi)*.5;
                    var p=a+axis*s;var q=CityPoint.Lerp(c,d,(s-x)/(y-x));
                    if(!Channel(p,q,out double width))continue;
                    // An old curtain can wrap around both sides of a
                    // tapering creek. Use its historic alignment to join
                    // the narrow reaches of a longer, measured channel.
                    bool creek=width<11.998;
                    if(creek && (!Wall(e) || !Wall(f)))continue;
                    var inward=(q-p).Normalized;
                    if(!normals.ContainsKey(e.Id))normals.Add(e.Id,inward);
                    if(!normals.ContainsKey(id))normals.Add(id,inward*(-1));
                    pairs.Add((e.Id,id,creek?hi-lo:double.PositiveInfinity));
                }
            }
            if(pairs.Count==0)return 0;
            var groups=new Dictionary<int,int>();
            var banks=new List<List<int>>();
            var scores=new List<double>();
            var rivals=new List<HashSet<int>>();
            var order=new List<int>();
            foreach(var first in g.Edges)
            {
                if(!normals.ContainsKey(first.Id) || groups.ContainsKey(first.Id))continue;
                int index=banks.Count;
                var bank=new List<int>{first.Id};
                banks.Add(bank);groups.Add(first.Id,index);order.Add(index);
                rivals.Add(new HashSet<int>());
                var exits=new HashSet<int>();
                double weighted=0,length=0;
                bool protectedRoad=false;
                for(int k=0;k<bank.Count;k++)
                {
                    int id=bank[k];var e=g.Edges[id];var water=normals[id];
                    var a=g.PA(e);var b=g.PB(e);var mid=(a+b)*.5;
                    double extent=(b-a).Length;
                    int blocks=0;
                    for(int s=1;s<=6;s++)
                    {
                        var p=mid-water*(s*20);
                        if(!Field.Inside(p) || Wet(p) || terrain.IsSteep(p.X,p.Y))break;
                        blocks+=Field.Has(p,CityField.Urban|CityField.Grid|CityField.Outer)?2:1;
                    }
                    length+=extent;
                    weighted+=extent*(blocks*2+Math.Min(12,(mid-C).Length/45));
                    Visit(e.A);Visit(e.B);
                    void Visit(int node)
                    {
                        foreach(int next in g.Nodes[node].Edges)
                        {
                            var f=g.Edges[next];
                            if(!f.Alive || f==e || f.Class==StreetClass.Rail)continue;
                            if(g.IsSlipArm(f,node)){protectedRoad=true;continue;}
                            if(f.Class<StreetClass.Arterial)continue;
                            double dot=Math.Abs(CityPoint.Dot((b-a).Normalized,(g.PB(f)-g.PA(f)).Normalized));
                            if(f.Bridge && dot>=.78)protectedRoad=true;
                            if(dot>=.78 && normals.TryGetValue(next,out var n) && CityPoint.Dot(n,water)>.65)
                            {
                                if(!groups.ContainsKey(next)){groups.Add(next,index);bank.Add(next);}
                            }
                            else exits.Add(next);
                        }
                    }
                }
                scores.Add(protectedRoad?double.PositiveInfinity:exits.Count*20+weighted/length);
            }
            var reach=new Dictionary<(int,int),double>();
            foreach(var pair in pairs)
            {
                int i=groups[pair.first],j=groups[pair.second];
                if(i==j)continue;
                var key=i<j?(i,j):(j,i);
                reach.TryGetValue(key,out double metres);
                reach[key]=metres+pair.overlap;
                // A short brook under 12 m wide by itself is not a
                // competing waterfront. Require a sustained double wall.
                if(reach[key]<48)continue;
                rivals[i].Add(j);rivals[j].Add(i);
            }
            order.Sort((i,j)=>scores[i]!=scores[j]?scores[j].CompareTo(scores[i]):i.CompareTo(j));
            var local=new bool[banks.Count];
            int changed=0;
            foreach(int i in order)
            {
                if(!local[i])
                {
                    foreach(int rival in rivals[i])if(!double.IsInfinity(scores[rival]))local[rival]=true;
                    continue;
                }
                foreach(int id in banks[i])
                {
                    var e=g.Edges[id];e.Class=StreetClass.Street;changed++;
                    // Reserve one 10 m strip on the water side only. Leave
                    // the dry back street, established gates and water alone.
                    var a=g.PA(e);var b=g.PB(e);var n=normals[id];
                    double half=g.PavedHalfWidth(e.Class);
                    int steps=Math.Max(1,(int)Math.Ceiling((a-b).Length/4));
                    for(int j=0;j<=steps;j++)
                    for(double width=half+1;width<half+11;width+=3)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/steps)+n*width;
                        int cell=Field.Index(p);
                        if(cell<0 || Field.Water[cell] || Field.Steep[cell])continue;
                        var q=Field.CentreOf(cell);
                        double offset=CityPoint.Dot(q-a,n);
                        if(offset>=half && offset<=half+11 && !Wet(q) && g.Reserves?.Blocked(q,q,1)!=true)
                            Field.Set(cell,CityField.Park);
                    }
                }
            }
            return changed;
        }

        List<(CityPoint,CityPoint)> SurveyShortcuts()
        {
            var result=new List<(CityPoint,CityPoint)>();
            if(Graph.Survey==null)return result;
            foreach(var e in Graph.Edges)
            {
                if(!e.Alive || !e.Bridge || e.Class<StreetClass.Arterial || e.Class==StreetClass.Rail)continue;
                var a=Graph.PA(e);var b=Graph.PB(e);
                if(Graph.Degree(e.A)<2 || Graph.Degree(e.B)<2 || (a-b).Length>95)continue;
                result.Add((a,b));
            }
            return result;
        }
    }
}
