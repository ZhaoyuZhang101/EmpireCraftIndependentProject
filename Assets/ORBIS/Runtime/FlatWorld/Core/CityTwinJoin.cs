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
        public CityVillageChart(CitySite village,CityPoint origin,CityPoint east,CityPoint north)
        {
            survey=village;this.origin=origin;this.east=east;this.north=north;
        }
        public CityVillageRoad[] Roads()
        {
            if(survey==null || !survey.UnwalledVillage)return Array.Empty<CityVillageRoad>();
            var plan=new CityGrowth(survey);
            plan.Grow(0,600);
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
                if(!ExpandToSill(twin,joined,out var outline))continue;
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
        bool ExpandToSill(CityTwinJoin twin,List<CityTwinJoin> joined,out List<CityPoint> result)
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
                        if(Site.Terrain!=null)
                        {
                            var margin=(to-from).Normalized.Perp*.18;
                            int n=Math.Max(1,(int)Math.Ceiling((to-from).Length*4));
                            for(int j=1;j<=n;j++)
                            {
                                var p=CityPoint.Lerp(from,to,(double)j/n);
                                if(Site.Terrain.IsWater(p.X,p.Y) || Site.Terrain.IsWater(p.X+margin.X,p.Y+margin.Y) ||
                                    Site.Terrain.IsWater(p.X-margin.X,p.Y-margin.Y)){dry=false;break;}
                            }
                        }
                        from=to;
                    }
                    if(dry)return points;
                    if(h==0)return null;
                }
            }
            (bool tried,double at,CityPoint p,CityPoint[] curve) Cast(CityPoint q,int sign,double slope)=>
                Hit(q,sign,slope,out var at,out var p) ? (true,at,p,DryReturn(q,p)) : (true,-1,default,null);

            for(int lIndex=0;lIndex<slopes.Length;lIndex++)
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
                if(lIndex==0 && rIndex==0)return true;
            }
            return result!=null;
        }
    }
}
