using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CitySite
    {
        public CityTwinJoin[] Twins = Array.Empty<CityTwinJoin>();
    }

    // Surveyed once for both towns. Coordinates are in the receiving site's metres.
    // Start -> End follows its counter-clockwise perimeter, so the two towns see
    // the same two corners and the same door in opposite order.
    public sealed class CityTwinJoin
    {
        public int OtherKey;
        public CityPoint Centre, Start, End, Across;
        public bool Owner;
        public CityVillageChart[] Hamlets=Array.Empty<CityVillageChart>();
        public CityPoint Approach => Centre-Across*12;
        public CityPoint[] Divider=Array.Empty<CityPoint>();
        public CityPoint[] StartBank=Array.Empty<CityPoint>(), EndBank=Array.Empty<CityPoint>();
        public bool OnDivider(CityPoint p)
        {
            if(Divider.Length<2)return CityGeometry.SegmentDistance(p,Start,End,out _)<=.015;
            for(int i=1;i<Divider.Length;i++)
                if(CityGeometry.SegmentDistance(p,Divider[i-1],Divider[i],out _)<=.015)return true;
            return false;
        }
    }

    // A guest road is measured in the host town's metres. It can require
    // an opening, without becoming a second road or a parcel in that town.
    public readonly struct CityVillageRoad
    {
        public readonly CityPoint A,B;
        public readonly double HalfWidth;
        public CityVillageRoad(CityPoint a,CityPoint b,double halfWidth)
        {A=a;B=b;HalfWidth=halfWidth;}
    }

    public sealed class CityVillageChart
    {
        readonly CitySite survey;
        readonly CityPoint origin,east,north;
        readonly int population;
        public CityVillageChart(CitySite village,CityPoint origin,CityPoint east,CityPoint north,int population=600)
        {
            survey=village;this.origin=origin;this.east=east;this.north=north;
            this.population=population;
        }
        public CityVillageRoad[] Roads()
        {
            if(survey==null || !survey.UnwalledVillage)return Array.Empty<CityVillageRoad>();
            var plan=new CityGrowth(survey);
            plan.Grow(0,population);
            // The growth survey reserves extra lanes for future farms. Cut a
            // gate only where today's market or frontage actually has a road.
            CityLayout.Build(plan).FinishApproaches(plan);
            var graph=plan.Graph;
            var result=new List<CityVillageRoad>();
            CityPoint Project(CityPoint p)=>origin+east*p.X+north*p.Y;
            foreach(var edge in graph.Edges)
            {
                if(!edge.Alive || edge.Class>=StreetClass.Expressway)continue;
                var a=Project(graph.PA(edge));var b=Project(graph.PB(edge));
                result.Add(new CityVillageRoad(a,b,graph.PavedHalfWidth(edge.Class)*east.Length));
            }
            return result.ToArray();
        }
    }

    public sealed partial class CityWall
    {
        internal List<(CityPoint At,double Radius)> JunctionArcs;
        public CityVillageRoad[] VillageRoads=Array.Empty<CityVillageRoad>();
        public CityTwinJoin AtTwin(CityPoint p)
        {
            foreach(var twin in Twins)
                if(twin.OnDivider(p))return twin;
            return null;
        }
    }

    public sealed partial class CityGrowth
    {
        // The published terrain marks the last few metres of either town
        // as Occupied. Ignore that administrative mask along this surveyed
        // approach only, never on water or an unsurveyed neighbouring road.
        internal bool TwinApproach(CityPoint p,double radius)
        {
            if(Site.Twins.Length==0 || Era>1)return false;
            foreach(var wall in Walls)
            {
                if(wall.Demolished)continue;
                foreach(var twin in wall.Twins)
                    if((CityGeometry.SegmentDistance(p,twin.Approach,twin.Centre,out _)<=radius ||
                        CityGeometry.SegmentDistance(p,C,twin.Approach,out _)<=radius) &&
                        Site.Terrain?.IsWater(p.X,p.Y)!=true)return true;
            }
            return false;
        }

        // The two plans have separate histories, taxes and centres. Only the
        // carriageway and its sill are shared. Replace the corresponding radial
        // track before parcel allocation so the entrance cannot land on a house.
        static void PlanTwinDrives(CitySite site)
        {
            var drives=new List<CityTwinJoin>();
            foreach(var twin in site.Twins)
            {
                if(twin==null || (twin.Centre-site.Centre).Length<36 ||
                   (twin.Start-twin.End).Length<18 || twin.Across.Length<.99)continue;
                if(Wet(site.Centre,twin.Approach) || Wet(twin.Approach,twin.Centre)
                    || Wet(twin.Start,twin.End))continue;
                var axis=(twin.Approach-site.Centre).Normalized;
                site.Trunks.RemoveAll(t=>t.Length>1 && (CityPoint.Dot((t[1]-t[0]).Normalized,axis)>.932 ||
                    CityPoint.Dot((t[1]-t[0]).Normalized,twin.Across)>.93));
                drives.Add(twin);
            }
            site.Twins=drives.ToArray();
            foreach(var twin in drives)site.Trunks.Add(new[]{site.Centre,twin.Approach,twin.Centre});

            bool Wet(CityPoint a,CityPoint b)
            {
                if(site.Terrain==null)return false;
                int n=(int)Math.Ceiling(CityPoint.Distance(a,b));
                for(int i=0;i<=n;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/n);
                    if(site.Terrain.IsWater(p.X,p.Y))return true;
                }
                return false;
            }
        }

        bool InstallTwinDrive(CityPoint[] pts,bool[] cells)
        {
            if(pts.Length!=3 || Site.Twins.Length==0)return false;
            foreach(var twin in Site.Twins)
            {
                if(!pts[2].Equals(twin.Centre) || !pts[1].Equals(twin.Approach))continue;
                // Only the pre-surveyed apron may reach the exact mathematical
                // boundary. Survey.StopRoad rejects even dry land at the border.
                for(int j=1;j<pts.Length;j++)
                {
                    var a=pts[j-1];var b=pts[j];
                    Graph.InsertSurveyed(a,b,StreetClass.Trunk,0);
                    int n=(int)Math.Ceiling(CityPoint.Distance(a,b)/(Field.Cell*.5));
                    for(int k=0;k<=n;k++)
                    {
                        int cell=Field.Index(CityPoint.Lerp(a,b,(double)k/n));
                        if(cell>=0)cells[cell]=true;
                    }
                }
                return true;
            }
            return false;
        }

        void JoinStockades(CityWall wall)
        {
            var joined=new List<CityTwinJoin>();
            foreach(var twin in Site.Twins)
            {
                if(!ExpandToSill(wall,twin,joined,out var outline))continue;
                Stockade=wall.Outline=outline;
                joined.Add(twin);
                wall.Gates.Add(twin.Centre);
            }
            wall.Twins=joined.ToArray();
            List<CityVillageRoad> roads=null;
            foreach(var joint in joined)
            foreach(var chart in joint.Hamlets)
                (roads??=new List<CityVillageRoad>()).AddRange(chart.Roads());
            if(roads!=null)wall.VillageRoads=roads.ToArray();
        }

        // Extend only the facing arc. Cast from the two common corners back
        // to the nearest dry old frontage. Prefer a tangent return, falling
        // back towards the town centre in the confined space of a valley.
        bool ExpandToSill(CityWall wall,CityTwinJoin twin,List<CityTwinJoin> joined,out List<CityPoint> result)
        {
            result=null;
            var source=Stockade;
            int count=source.Count;
            // Independent support on each side is essential: a landlocked
            // flank must not inherit a sharp bank's fallback slope.
            var slopes=new[]{double.NaN,.32,.15,0,-.23,-.5,-.75,-1,-1.18,-1.38,-1.55};
            double bestArea=CityGeometry.SignedArea(source)-.1;
            var start=twin.StartBank;var end=twin.EndBank;
            var sa=start.Length>1 ? start[start.Length-1] : twin.Start;
            var sb=end.Length>1 ? end[end.Length-1] : twin.End;
            // Each half depends only on its own bank. Cache both successes
            // and failures while pairing the two shores in this survey.
            var starts=new (bool tried,double at,CityPoint p,CityPoint[] curve)[slopes.Length];
            var ends=new (bool tried,double at,CityPoint p,CityPoint[] curve)[slopes.Length];
            bool Hit(CityPoint q,int sign,double slope,out double at,out CityPoint p)
            {
                // Find the supporting line from this corner to the old
                // outline on its own bank. A vertical maximum is not the
                // tangent on a sloping headland, so compare rise over run.
                double rise=double.MinValue;
                bool tangent=double.IsNaN(slope);
                if(tangent)
                {
                    foreach(var v in source)
                    {
                        double run=CityPoint.Dot(q-v,twin.Across);
                        if(run<.05)continue;
                        rise=Math.Max(rise,sign*CityPoint.Dot(v-q,twin.Across.Perp)/run);
                    }
                    if(rise<-.9 || rise>1.2){at=-1;p=default;return false;}
                }
                var dir=tangent ? twin.Across*(-1)+twin.Across.Perp*(sign*(rise-.0001)) :
                    slope>=0 ? twin.Across*(-1)+twin.Across.Perp*(sign*slope) :
                    CityPoint.Lerp(twin.Across*(-1),(C-q).Normalized,-slope);
                double best=double.MaxValue;
                at=-1;p=default;
                for(int i=0;i<count;i++)
                {
                    if(!CityGeometry.Intersect(q,q+dir*220,source[i],source[(i+1)%count],out double t,out double u)
                        || t>=best)continue;
                    best=t;at=i+u;p=CityPoint.Lerp(source[i],source[(i+1)%count],u);
                }
                if(at<0)return false;
                int n=(int)Math.Ceiling((p-q).Length);
                for(int i=1;i<n;i++)
                {
                    var a=CityPoint.Lerp(q,p,(double)i/n);
                    if(Site.Terrain?.IsWater(a.X,a.Y)==true)return false;
                }
                return true;
            }

            bool DrySpan(CityPoint from,CityPoint to)
            {
                if(Site.Terrain==null)return true;
                var margin=(to-from).Normalized.Perp*.18;
                int n=Math.Max(1,(int)Math.Ceiling((to-from).Length*4));
                for(int j=1;j<=n;j++)
                {
                    var p=CityPoint.Lerp(from,to,(double)j/n);
                    if(Site.Terrain.IsWater(p.X,p.Y) || Site.Terrain.IsWater(p.X+margin.X,p.Y+margin.Y) ||
                        Site.Terrain.IsWater(p.X-margin.X,p.Y-margin.Y))return false;
                }
                return true;
            }

            // A dry straight return can still have a wet tangent at a narrow
            // inlet. Shorten that handle only. Keep the common T, its other bank
            // and every earlier gate fixed. Test the chords actually rendered.
            CityPoint[] DryReturn(CityPoint q,CityPoint old)
            {
                var d=old-q;
                int count=Math.Min(9,(int)(d.Length/2.5));
                if(count<2)return Array.Empty<CityPoint>();
                double depth=Math.Min(44,Math.Max(0,-CityPoint.Dot(d,twin.Across)));
                var points=new CityPoint[count-1];
                for(double h=depth*.34;;h=h>.04?h*.5:0)
                {
                    bool dry=true;
                    var from=q;
                    for(int i=1;i<=count && dry;i++)
                    {
                        double t=(double)i/count;
                        var to=i==count ? old : q-twin.Across*(h*(1-t)*(1-t)*3*t)+d*(t*t*(2-t));
                        if(i<count)points[i-1]=to;
                        dry=DrySpan(from,to);
                        from=to;
                    }
                    if(dry)return points;
                    if(h==0)return null;
                }
            }
            (bool tried,double at,CityPoint p,CityPoint[] curve) Cast(CityPoint q,int sign,double slope)=>
                Hit(q,sign,slope,out var at,out var p) ? (true,at,p,DryReturn(q,p)) : (true,-1,default,null);

            int startRun=0,endRun=0;
            bool flush=false;
            for(int lIndex=0;lIndex<slopes.Length && !flush;lIndex++)
            for(int rIndex=0;rIndex<slopes.Length;rIndex++)
            {
                if(!starts[lIndex].tried)starts[lIndex]=Cast(sa,-1,slopes[lIndex]);
                var (_,left,a,curveA)=starts[lIndex];
                if(curveA==null)continue;
                if(!ends[rIndex].tried)ends[rIndex]=Cast(sb,1,slopes[rIndex]);
                var (_,right,b,curveB)=ends[rIndex];
                if(curveB==null)continue;
                if(right>=left)left+=count;
                var line=new List<CityPoint>(count+32);
                if(twin.Divider.Length>1)line.AddRange(twin.Divider);
                else{line.Add(twin.Start);line.Add(twin.End);}
                int divider=line.Count-1;
                for(int i=1;i<end.Length;i++)line.Add(end[i]);
                line.AddRange(curveB);
                int stopB=line.Count;
                if((b-sb).Length>.1)line.Add(b);
                for(int j=(int)Math.Floor(right)+1;j<left;j++)
                {
                    var v=source[j%count];
                    if((v-b).Length>.2 && (v-a).Length>.2)line.Add(v);
                }
                if((a-sa).Length>.1)line.Add(a);
                int startA=line.Count-1;
                for(int i=curveA.Length-1;i>=0;i--)line.Add(curveA[i]);
                for(int i=start.Length-1;i>0;i--)line.Add(start[i]);
                if(line.Count<4 || !CityGeometry.Contains(line,C))continue;
                double area=CityGeometry.SignedArea(line);
                if(area<=bestArea)continue;
                bool valid=true;
                foreach(var prior in joined)
                {
                    if(!line.Contains(prior.Start) || !line.Contains(prior.End))valid=false;
                    foreach(var knot in prior.Divider)if(!line.Contains(knot)){valid=false;break;}
                }
                for(int i=0;i<line.Count && valid;i++)
                {
                    int j=(i+1)%line.Count;
                    if(i<divider)continue;
                    if(CityGeometry.Intersect(line[i],line[j],C,twin.Approach,out _,out _) ||
                        CityGeometry.Intersect(line[i],line[j],twin.Approach,twin.Centre,out _,out _))valid=false;
                    if(i>=stopB && i<startA)continue;
                    var d=line[j]-line[i];
                    int steps=(int)Math.Ceiling(d.Length);
                    for(int m=0;m<=steps;m++)
                    {
                        var test=line[i]+d*((double)m/Math.Max(1,steps));
                        if(Site.Terrain?.IsWater(test.X,test.Y)==true){valid=false;break;}
                    }
                    for(int k=0;k<line.Count;k++)
                    {
                        int l=(k+1)%line.Count;
                        if(k==i || k==j || l==i)continue;
                        if(CityGeometry.Intersect(line[i],line[j],line[k],line[l],out _,out _))valid=false;
                    }
                }
                if(!valid)continue;
                result=line;
                bestArea=area;
                startRun=line.Count-startA;
                endRun=stopB-divider;
                if(lIndex==0 && rIndex==0){flush=true;break;}
            }
            if(result==null)return false;
            int last=twin.Divider.Length>1?twin.Divider.Length-1:1;
            RoundJunction(result,0,-1,startRun);
            RoundJunction(result,last,1,endRun);
            return true;

            // At a constrained T the two dry banks can leave the divider
            // at very different angles. Fit a circle tangent to the common
            // frontage and the line to an existing support on this bank.
            // Keep the survey as is if a quay, gate or old wall gets in the way.
            void RoundJunction(List<CityPoint> line,int corner,int sign,int available)
            {
                int At(int step)=>(corner+line.Count+sign*step)%line.Count;
                var q=line[corner];
                var axis=twin.Across*(-1);
                if(available<2 || CityPoint.Dot(axis,(line[At(1)]-q).Normalized)>.985)return;
                int k=1;
                while(k<available && (line[At(k)]-q).Length<14)k++;
                var p=line[At(k)];
                var chord=p-q;
                if(chord.Length<8 || chord.Length>22)return;
                double x=CityPoint.Dot(axis,chord),y=CityPoint.Dot(axis.Perp,chord);
                if(x<3 || Math.Abs(y)<.5)return;
                var side=axis.Perp*Math.Sign(y);
                y=Math.Abs(y);

                bool Clear(CityPoint a,CityPoint b)
                {
                    if(!DrySpan(a,b) || CityGeometry.Intersect(a,b,C,twin.Approach,out _,out _) ||
                        CityGeometry.Intersect(a,b,twin.Approach,twin.Centre,out _,out _))return false;
                    for(int j=k;j<line.Count;j++)
                    {
                        if((j==k && b.Equals(p)) || (j==line.Count-1 && a.Equals(q)))continue;
                        if(CityGeometry.Intersect(a,b,line[At(j)],line[At(j+1)],out _,out _))return false;
                    }
                    return true;
                }

                var arc=new List<CityPoint>(12);
                for(double r=Math.Min(6,chord.Length*.32);r>1.35;r*=.77)
                {
                    double angle=Math.Atan2(y-r,x)+Math.Asin(r/Math.Sqrt(x*x+(y-r)*(y-r)));
                    if(angle>Math.PI*.5)continue;
                    var tangent=axis*Math.Cos(angle)+side*Math.Sin(angle);
                    if(CityPoint.Dot(tangent,(line[At(k+1)]-p).Normalized)<.95)continue;
                    int n=Math.Max(3,(int)Math.Ceiling(angle/.14));
                    arc.Clear();
                    var from=q;
                    for(int t=1;t<=n;t++)
                    {
                        double theta=angle*t/n;
                        var to=q+axis*(r*Math.Sin(theta))+side*(r*(1-Math.Cos(theta)));
                        if(!Clear(from,to))break;
                        arc.Add(to);
                        from=to;
                    }
                    if(arc.Count<n || !Clear(from,p))continue;
                    (wall.JunctionArcs??=new List<(CityPoint,double)>()).Add((q,(q-from).Length));
                    if(sign<0)arc.Reverse();
                    int begin=sign>0?corner+1:line.Count-k+1;
                    line.RemoveRange(begin,k-1);
                    line.InsertRange(begin,arc);
                    return;
                }
            }
        }
    }
}
