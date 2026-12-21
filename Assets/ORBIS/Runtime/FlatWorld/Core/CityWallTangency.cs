using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetWallPlan
    {
        static bool DryThreshold(CityPoint a,CityPoint b,ICityTerrain terrain)
        {
            if(terrain==null)return true;
            int n=Math.Max(1,(int)Math.Ceiling((b-a).Length*4));
            for(int i=0;i<=n;i++)
            {
                var p=CityPoint.Lerp(a,b,(double)i/n);
                if(terrain.IsWater(p.X,p.Y) || terrain.IsSteep(p.X,p.Y))return false;
            }
            return true;
        }

        bool BankWickets(CityStreetGraph graph,ICityTerrain terrain,List<Cut> roads,
            List<Cut> openings,int index,bool waterGate)
        {
            var slot=openings[index];
            var same=new List<Cut>(2);
            foreach(var road in roads)
                if(Math.Abs(Math.IEEERemainder(road.Station-slot.Station,Length))<=slot.Radius+.001)
                    same.Add(road);
            if(same.Count!=2 || same[0].Edge<0 || same[0].Edge!=same[1].Edge ||
               graph.Edges[same[0].Edge].Bridge)return false;
            var first=same[0];var last=same[1];
            if(Wrap(last.Station-first.Station)>Length*.5)(first,last)=(last,first);
            var u=(last.At-first.At).Normalized;
            double half=first.Paving+.46;
            var edge=graph.Edges[first.Edge];
            bool Clear(CityPoint a,CityPoint b)
            {
                if(!DryThreshold(a,b,terrain))return false;
                foreach(int id in graph.EdgesNear(a,b,.01))
                    if(id!=first.Edge && graph.Edges[id].Class<StreetClass.Expressway &&
                        CityGeometry.Intersect(a,b,graph.PA(graph.Edges[id]),graph.PB(graph.Edges[id]),out _,out _))
                        return false;
                return true;
            }
            double limit=Math.Min(Length*.18,slot.Radius+14);
            for(int k=0;k<openings.Count;k++)
                if(k!=index)limit=Math.Min(limit,Math.Abs(Math.IEEERemainder(
                    openings[k].Station-slot.Station,Length))-openings[k].Radius-1);
            for(double room=slot.Radius;room<=limit;room+=.5)
            {
                var left=At(slot.Station-room);var right=At(slot.Station+room);
                var along=u.Perp;
                if(CityPoint.Dot(along,left-first.At)>0)along*= -1;
                if(CityPoint.Dot(along,left-first.At)>-first.Paving-.15 ||
                   CityPoint.Dot(along,right-last.At)>-first.Paving-.15)continue;
                var offset=along*half;
                bool Fits(CityPoint p)=>CityGeometry.SegmentDistance(p,graph.PA(edge),graph.PB(edge),out _)<.01 &&
                    Clear(p-offset,p+offset);
                // Try the original crossings first. Allow a small shift
                // along the very same graph edge to clear a wet jamb.
                double Shift(int i)=>(i%2==0?1:-1)*((i+1)/2)*.25;
                for(int i=0;i<=32;i++)
                {
                    var a=first.At+u*Shift(i);
                    if(!Fits(a) || !Clear(left,a-offset))continue;
                    for(int j=0;j<=32;j++)
                    {
                        var b=last.At+u*Shift(j);
                        if(CityPoint.Dot(b-a,u)<5.5 || !Fits(b) || !Clear(b-offset,right) ||
                           !Clear(a+offset,b+offset))continue;
                        Portals.Add(new Portal(a,along,along.Perp*winding,Wrap(slot.Station-room*.5),
                            SectionAt(a),half*2,room*.5,true,waterGate));
                        Portals.Add(new Portal(b,along*(-1),along.Perp*(-winding),Wrap(slot.Station+room*.5),
                            SectionAt(b),half*2,room*.5,true,waterGate));
                        return true;
                    }
                }
            }
            return false;
        }

        List<Cut> TwinWickets(List<Cut> requests,CityStreetGraph graph)
        {
            List<Cut> pairs=null;
            for(int i=0;i<requests.Count;i++)
            {
                int j=(i+1)%requests.Count;
                var a=requests[i];var b=requests[j];
                if(a.Edge<0 || b.Edge<0 || graph.Edges[a.Edge].Class!=StreetClass.Lane ||
                    graph.Edges[b.Edge].Class!=StreetClass.Lane)continue;
                // A street can be split into two graph edges at a bend. Treat
                // the two cuts as a single through-lane only if no side street
                // reaches that vertex and the route carries on through it.
                bool bent=a.Edge!=b.Edge;
                if(bent)
                {
                    var x=graph.Edges[a.Edge]; var y=graph.Edges[b.Edge];
                    int vertex=x.A==y.A || x.A==y.B ? x.A : x.B==y.A || x.B==y.B ? x.B : -1;
                    if(vertex<0 || graph.Degree(vertex)!=2)continue;
                    var elbow=graph.P(vertex);
                    if(CityPoint.Dot((elbow-a.At).Normalized,(b.At-elbow).Normalized)<.8)continue;
                }
                double arc=b.Station-a.Station+(j==0?Length:0);
                // The two compact piers must clear each other even on a
                // very sharp turn. A metre of return is left between them.
                double separation=2*(Timber?.94:1.8)+1;
                if(arc<6 || arc>18 || (a.At-b.At).Length<separation || a.Radius+b.Radius<arc-1.1)continue;
                int occurrences=0;
                foreach(var request in requests)if(request.Edge==a.Edge || request.Edge==b.Edge)occurrences++;
                if(occurrences!=2)continue;
                // Only a genuinely parallel roof needs the pair. If a single
                // rotated opening fits the projected lane, retain that fit.
                var previous=At(a.Station-a.Radius);
                var next=At(b.Station+b.Radius);
                if(bent)
                {
                    if(CityGeometry.Intersect(previous,next,a.A,a.B,out _,out _) &&
                        CityGeometry.Intersect(previous,next,b.A,b.B,out _,out _))continue;
                }
                else if(Math.Abs(CityPoint.Cross((next-previous).Normalized,a.Axis))>.17)continue;
                // An almost parallel spur at a street tip has no room for
                // a return between the second wicket and the next junction.
                if(Math.Abs(CityPoint.Cross((At(a.Station+.05)-At(a.Station-.05)).Normalized,a.Axis))<.20 ||
                    Math.Abs(CityPoint.Cross((At(b.Station+.05)-At(b.Station-.05)).Normalized,b.Axis))<.20)continue;
                double half=Math.Min(arc*.37,3.55);
                // Both slots must survive the later union. A third street
                // absorbing just one of the pair leaves a hairpin of masonry
                // through the lane and a gate hinged to the wrong corner.
                if(requests.Count>2)
                {
                    var before=requests[(i+requests.Count-1)%requests.Count];
                    var after=requests[(j+1)%requests.Count];
                    double gap=half+(Timber?.65:1.1);
                    if(Wrap(a.Station-before.Station)<=before.Radius+gap ||
                       Wrap(after.Station-b.Station)<=after.Radius+gap)continue;
                }
                requests[i]=new Cut(a.Station,half,a.At,a.Axis,a.Paving,a.Edge,a.A,a.B,a.WaterGate);
                requests[j]=new Cut(b.Station,half,b.At,b.Axis,b.Paving,b.Edge,b.A,b.B,b.WaterGate);
                (pairs??=new List<Cut>()).Add(requests[i]);
                pairs.Add(requests[j]);
            }
            return pairs;
        }

        bool AddWicket(List<Cut> pairs,Cut cut)
        {
            foreach(var p in pairs)
            {
                if(Math.Abs(cut.Station-p.Station)>.001 || Math.Abs(cut.Radius-p.Radius)>.001)continue;
                var along=p.Axis.Perp;
                if(CityPoint.Dot(along,At(cut.Station+.05)-At(cut.Station-.05))<0)along*=-1;
                double width=2*(p.Paving+.46);
                Portals.Add(new Portal(p.At,along,along.Perp*winding,cut.Station,SectionAt(p.At),width,cut.Radius,true,p.WaterGate));
                return true;
            }
            return false;
        }

        // A lane shaving a projecting corner can enter and leave it again
        // within the width of one doorway. Two overlapping door intervals
        // would make one chord parallel to the lane. Ease only a redundant
        // corner which does not enclose a junction, crossing or building lot.
        // Preserve the original survey, street endpoints and historical gates.
        static CityWall EaseGrazingLanes(CityWall original,CityStreetGraph streets,ICityTerrain ground)
        {
            var outline=original.Outline;
            int count=outline.Count;
            if(count<5)return original;
            var cuts=new List<(int id,double at,CityPoint p)>();
            double distance=0;
            var station=new double[count+1];
            for(int i=0;i<count;i++)
            {
                var a=outline[i];var b=outline[(i+1)%count];
                double len=(b-a).Length;
                foreach(int id in streets.EdgesNear(a,b,.01))
                {
                    var e=streets.Edges[id];
                    if(e.Class!=StreetClass.Lane || e.Bridge)continue;
                    var x=streets.PA(e);var y=streets.PB(e);
                    if(!CityGeometry.Intersect(a,b,x,y,out var t,out var u) ||
                        Math.Min(u,1-u)*(y-x).Length<.02)continue;
                    cuts.Add((id,distance+len*t,CityPoint.Lerp(a,b,t)));
                }
                station[i+1]=distance+=len;
            }
            if(cuts.Count<2 || distance<44)return original;
            cuts.Sort((x,y)=>x.at.CompareTo(y.at));
            CityPoint At(double s)
            {
                s-=Math.Floor(s/distance)*distance;
                int j=Array.BinarySearch(station,s);
                if(j>=0)return outline[j%count];
                j=~j-1;
                return CityPoint.Lerp(outline[j],outline[(j+1)%count],(s-station[j])/(station[j+1]-station[j]));
            }
            for(int k=0;k<cuts.Count;k++)
            {
                var first=cuts[k];var last=cuts[(k+1)%cuts.Count];
                double lo=first.at,hi=last.at+(k+1==cuts.Count ? distance : 0);
                if(hi-lo>23 || hi-lo<.1)continue;
                var x=streets.Edges[first.id];var y=streets.Edges[last.id];
                if(x!=y)
                {
                    int node=x.A==y.A || x.A==y.B ? x.A : x.B==y.A || x.B==y.B ? x.B : -1;
                    if(node<0 || streets.Degree(node)!=2 ||
                       (streets.P(node)-first.p).Length+(streets.P(node)-last.p).Length>12)continue;
                }
                for(double pad=3;pad<=19;pad+=.5)
                {
                    double s=lo-pad,t=hi+pad;
                    if(t-s>distance*.2)break;
                    var a=At(s);var b=At(t);
                    if((b-a).Length<3)continue;
                    bool ok=true;
                    foreach(var mark in original.Gates)
                        if(CityGeometry.SegmentDistance(mark,a,b,out _)<8){ok=false;break;}
                    if(!ok)continue;
                    foreach(int id in streets.EdgesNear(a,b,2))
                    {
                        var e=streets.Edges[id];
                        if(e.Class>=StreetClass.Expressway)continue;
                        var p=streets.PA(e);var q=streets.PB(e);
                        if(CityGeometry.Intersect(a,b,p,q,out _,out _)){ok=false;break;}
                        if(id!=x.Id && id!=y.Id)continue;
                        double clear=streets.PavedHalfWidth(e.Class)+(original.Era==0?.5:2.0);
                        if(CityGeometry.SegmentDistance(p,a,b,out _)<clear ||
                           CityGeometry.SegmentDistance(q,a,b,out _)<clear ||
                           CityGeometry.SegmentDistance(a,p,q,out _)<clear ||
                           CityGeometry.SegmentDistance(b,p,q,out _)<clear){ok=false;break;}
                    }
                    if(!ok)continue;
                    int steps=(int)Math.Ceiling((a-b).Length);
                    for(int i=0;ground!=null && i<=steps;i++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)i/steps);
                        if(ground.IsWater(p.X,p.Y) || ground.IsSteep(p.X,p.Y)){ok=false;break;}
                    }
                    if(!ok)continue;
                    var line=new List<CityPoint>(count){a,b};
                    int start=(int)Math.Floor(t/distance)*count;
                    for(int j=start;j<start+2*count;j++)
                    {
                        double d=station[j%count]+distance*(j/count);
                        if(d<t+.02)continue;
                        if(d>s+distance-.02)break;
                        line.Add(outline[j%count]);
                    }
                    for(int i=2;i+1<line.Count;i++)
                        if(CityGeometry.Intersect(a,b,line[i],line[i+1],out _,out _)){ok=false;break;}
                    foreach(var link in original.Twins)
                        if(!line.Contains(link.Start) || !line.Contains(link.End))ok=false;
                    if(!ok || line.Count<4)continue;
                    var adjusted=new CityWall{Outline=line,RingStreet=original.RingStreet,Era=original.Era,
                        Twins=original.Twins,VillageRoads=original.VillageRoads};
                    adjusted.Gates.AddRange(original.Gates);
                    return adjusted;
                }
            }
            return original;
        }
    }
}
