using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // The paths meet on the exact same vertex in the mesh and the
        // walking graph. Round the inside of the plot, keeping the entire
        // strip away from the protected perimeter, including acute corners.
        static void LayCircuit(CityCommon garden)
        {
            const int n=32;
            var bound=garden.Bound;
            var centre=garden.Centre;
            var u=garden.Axis;
            var loop=garden.Circuit=new CityPoint[n+1];
            for(int i=0;i<n;i++)
            {
                var axis=(u*-1).Rotate(i*Math.PI*2/n);
                double radius=32;
                for(int k=0;k<bound.Length;k++)
                {
                    var a=bound[k];var b=bound[(k+1)%bound.Length];
                    var normal=(b-a).Perp.Normalized;
                    double dot=-CityPoint.Dot(axis,normal);
                    if(dot<.001)continue;
                    radius=Math.Min(radius,(CityPoint.Dot(centre-a,normal)-1.45)/dot);
                }
                loop[i]=centre+axis*Math.Min(radius,5.4+Math.Max(0,radius-6)*.558);
            }
            // A symmetric filter leaves the start on the access axis. Each
            // new point is a convex combination of safe inset points.
            for(int pass=0;pass<2;pass++)
            {
                var last=loop[0];
                for(int i=1;i<n;i++)
                {
                    var p=loop[i];
                    loop[i]=p*.5+(last+loop[(i+1)%n])*.25;
                    last=p;
                }
            }
            loop[n]=loop[0];
            garden.Walk=new[]{garden.Walk[0],loop[0],centre};
        }

        static bool OffCircuit(CityCommon g,CityPoint p,double gap)
        {
            for(int i=1;i<g.Circuit.Length;i++)
                if(CityGeometry.SegmentDistance(p,g.Circuit[i-1],g.Circuit[i],out _)<gap)return false;
            return true;
        }

        static bool OffEntrances(CityCommon garden,CityPoint p,double gap)
        {
            foreach(var path in garden.Entrances)
                for(int i=1;i<path.Length;i++)
                    if(CityGeometry.SegmentDistance(p,path[i-1],path[i],out _)<gap)return false;
            return true;
        }

        void FurnishCommon(CityCommon g,uint seed)
        {
            int court=gardenParts.Count;
            var axis=g.Axis;
            var q=g.Centre;
            // The seats face each other across the paved centre. The rear
            // bed is kept open at the axis when the court has a pavilion.
            for(int sign=-1;sign<=1;sign+=2)
            {
                gardenParts.Add(new CityGardenPart(g.Seat(sign),axis*(-sign),CityGardenKind.ParkSeat,1.2,seed));
                var bed=q+axis*2.15+axis.Perp*(sign*1.72);
                gardenParts.Add(new CityGardenPart(bed,axis,CityGardenKind.FlowerBed,1.16,seed));
            }
            var pavilion=q+axis*7.15;
            bool shelter=CityGeometry.Contains(g.Bound,pavilion) &&
                CityGeometry.Contains(g.Circuit,pavilion) && OffCircuit(g,pavilion,5.02);
            if(shelter)
            {
                g.Pavilion=pavilion;
                gardenParts.Add(new CityGardenPart(pavilion,axis.Perp,CityGardenKind.Pavilion,3.84,seed));
            }
            if(g.Entrances.Length>1)
            {
                PlantGlades(g,court,seed);
                return;
            }
            // Short drifts follow the inner curve. Size them to the space
            // left between the two walks, the seating and the shelter. Keep
            // opposite petals clear of the entrance, even in clipped lawns.
            int first=gardenParts.Count;
            bool Plant(CityPoint radial,uint variety)
            {
                var p=q+radial;
                if(radial.Length<6.5 || !CityGeometry.Contains(g.Circuit,p) || !OffCircuit(g,p,2.48) ||
                    CityGeometry.SegmentDistance(p,g.Kerb,q,out _)<2.74 ||
                    shelter && ((p-pavilion).Length<6 || CityGeometry.SegmentDistance(p,pavilion,q,out _)<2.8))return false;
                for(int k=first;k<gardenParts.Count;k++)
                    if((gardenParts[k].Position-p).Length<2.48)return false;
                gardenParts.Add(new CityGardenPart(p,radial.Normalized.Perp,CityGardenKind.FlowerBed,1.24,variety));
                return true;
            }
            for(int i=3;i<g.Circuit.Length-2;i+=4)
            {
                var radial=(g.Circuit[i]-q)*.65;
                uint variety=seed^(uint)(i/4);
                if(!Plant(radial,variety) || radial.Length<8.3)continue;
                double angle=2.57/radial.Length;
                Plant(radial.Rotate(angle),variety^1u);
                Plant(radial.Rotate(-angle),variety^1u);
            }
        }

        // Give a large green a few shaded glades beside the promenade.
        // Space by walking distance, so a junction or short bend doesn't
        // generate extra flower beds. Leave the middle open as meadow.
        void PlantGlades(CityCommon garden,int first,uint seed)
        {
            var loop=garden.Circuit;
            bool Plant(CityPoint p,CityPoint along,CityGardenKind kind,double radius,uint variant)
            {
                if(!CityGeometry.Contains(loop,p) || !OffCircuit(garden,p,radius+1.2) ||
                    !OffEntrances(garden,p,radius+1.57) || (p-garden.Centre).Length<radius+5)return false;
                for(int k=first;k<gardenParts.Count;k++)
                    if((gardenParts[k].Position-p).Length<radius+gardenParts[k].Radius+.1)return false;
                gardenParts.Add(new CityGardenPart(p,along,kind,radius,variant));
                return true;
            }

            double until=15;
            for(int i=1;i<loop.Length;i++)
            {
                until-=(loop[i]-loop[i-1]).Length;
                if(until>0)continue;
                seed=unchecked(seed*1664525u+1013904223u);
                until+=33+seed%19;
                var dir=(loop[i]-loop[i-1]).Normalized;
                var inward=dir.Perp;
                var at=loop[i-1]+inward*(7+seed%5);
                for(int k=0;k<4;k++)
                {
                    var delta=CityPoint.FromAngle(k*2.39+seed%7,k==0?0:5.65+k*.46);
                    Plant(at+delta,dir,k==0?CityGardenKind.Grove:CityGardenKind.Avenue,2.5,seed+(uint)k*47);
                }
                var bed=loop[i-1]+inward*3.25+dir*9;
                for(int k=-1;k<=1;k++)
                    Plant(bed+dir*(2.58*k),dir,CityGardenKind.FlowerBed,1.22,seed);
            }
        }

        internal void AddGarden(CityCommon garden,uint seed)
        {
            (commons??=new List<CityCommon>()).Add(garden);
            if(garden.Entrances.Length==0)
            {
                LayCircuit(garden);
                garden.Entrances=new[]{garden.Walk};
            }
            heritageIndex??=new CityParcelIndex();
            heritageIndex.Add(garden.Bound);
            foreach(var corner in garden.Bound)
                garden.Radius=Math.Max(garden.Radius,(corner-garden.Centre).Length);
            foreach(var path in garden.Entrances)
            {
                greenways.Add(path);
                if(path==garden.Walk)
                    heritageIndex.Strip(garden.Kerb,garden.Centre,1.62,double.PositiveInfinity);
                else
                    heritageIndex.Strip(path[0],path[1],1.62,double.PositiveInfinity);
            }
            gardenParts??=new List<CityGardenPart>();
            FurnishCommon(garden,seed);

            // Plant small groups just inside the surveyed edges. Keep a clear
            // central apron and leave the entrance open for the path and users.
            var axis=garden.Axis;
            var ring=garden.Bound;
            var last=ring[ring.Length-1];
            int first=gardenParts.Count;
            foreach(var corner in ring)
            {
                double len=(corner-last).Length;
                int count=Math.Max(1,(int)Math.Round(len/8));
                for(int i=0;i<count;i++)
                {
                    seed=unchecked(seed*1664525u+1013904223u);
                    var p=CityPoint.Lerp(last,corner,(i+.34+.28*(seed%37)/37)/count);
                    bool large=garden.Entrances.Length>1;
                    var inside=large?(corner-last).Normalized.Perp:(garden.Centre-p).Normalized;
                    p+=inside*(3.6+(seed%13)*.14);
                    if((p-garden.Centre).Length<4.1 || !OffEntrances(garden,p,3.94))continue;
                    bool fits=OffCircuit(garden,p,large?3.56:2.6) && (!large || CityGeometry.Contains(ring,p));
                    for(int k=0;k<ring.Length && fits;k++)
                        if(CityGeometry.SegmentDistance(p,ring[k],ring[(k+1)%ring.Length],out _)<2.42)fits=false;
                    for(int k=first;k<gardenParts.Count && fits;k++)
                        if((gardenParts[k].Position-p).Length<5.35)fits=false;
                    if(!fits)continue;
                    gardenParts.Add(new CityGardenPart(p,axis,
                        seed%3==0?CityGardenKind.Grove:CityGardenKind.Avenue,2.4,seed));
                }
                last=corner;
            }
        }
    }

    public static partial class CityAmenities
    {
        sealed partial class Survey
        {
            // Reclaim only unused space inside established blocks. Bound the
            // survey to the core so its cost does not scale with the suburbs.
            void Gardens()
            {
                var field=city.Field;
                var graph=city.Graph;
                double reach=Math.Min(city.Site.HalfExtent,Math.Clamp(Math.Sqrt(people)*1.5,88,254));
                int steps=(int)(reach/13);
                var choices=new List<(double score,CityPoint centre)>();
                for(int j=-steps;j<=steps;j++)
                for(int i=-steps;i<=steps;i++)
                {
                    var offset=new CityPoint(i*13+((j&1)==0?0:6.5),j*13);
                    var p=city.Site.Centre+offset;
                    if(offset.Length>reach || field.IsBlocked(p) ||
                        !field.Has(p,CityField.Urban|CityField.Core|CityField.Grid|CityField.Outer|CityField.Super) ||
                        field.Has(p,CityField.Industry) || occupied.Blocked(p,p,7.6) || green.Blocked(p,p,7.6) ||
                        graph.InPaving(p,8) || city.Site.District?.ContainsDisc(p.X,p.Y,8)==false)continue;
                    double clear=8;
                    while(clear<26 && !occupied.Blocked(p,p,clear+4) && !graph.InPaving(p,clear+4))clear+=4;
                    choices.Add((offset.Length-clear*3.4,p));
                }
                choices.Sort((a,b)=>
                {
                    int k=a.score.CompareTo(b.score);
                    if(k==0)k=a.centre.X.CompareTo(b.centre.X);
                    return k!=0?k:a.centre.Y.CompareTo(b.centre.Y);
                });
                int budget=Math.Clamp((int)(Math.Sqrt(people)/13),2,28);
                // Reserve the same surveyed lawns and ramps during selection.
                // Hold back paths and furniture until the block is complete.
                var plots=new List<CityCommon>(budget);
                var reserved=new CityParcelIndex();
                var near=new List<CityPoint>();
                var access=new List<(double distance,CityPoint foot,CityPoint kerb)>();
                foreach(var (_,p) in choices)
                {
                    if(budget<=0)break;
                    if(occupied.Blocked(p,p,8.1) || reserved.Blocked(p,p,8.1))continue;
                    access.Clear();
                    foreach(int id in graph.Nearby(p,p,70))
                    {
                        var e=graph.Edges[id];
                        if(e.Class>StreetClass.Trunk || e.Bridge)continue;
                        var a=graph.PA(e);var b=graph.PB(e);
                        double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                        double pad=graph.PavedHalfWidth(e.Class);
                        if(d-pad<7.6 || d-pad>53)continue;
                        // A terminating street has a walk around its cap. A
                        // radial entrance there can serve an enclosed block.
                        if(Math.Min(t,1-t)*(b-a).Length<3.5 &&
                            !((t==0 && graph.Degree(e.A)==1) || (t==1 && graph.Degree(e.B)==1)))continue;
                        var foot=CityPoint.Lerp(a,b,t);
                        var kerb=foot+(p-foot).Normalized*pad;
                        access.Add((d-pad,foot,kerb));
                    }
                    if(access.Count==0)continue;
                    access.Sort((a,b)=>a.distance!=b.distance?a.distance.CompareTo(b.distance):
                        a.foot.X!=b.foot.X?a.foot.X.CompareTo(b.foot.X):a.foot.Y.CompareTo(b.foot.Y));
                    foreach(var (d,foot,kerb) in access)
                    {
                        var axis=(p-kerb).Normalized;
                        var ramp=CityGeometry.Quad((p+kerb)*.5,axis,d*.5-.16,1.62);
                        if(reserved.Occupies(ramp) || occupied.Occupies(ramp) || green.Occupies(ramp) ||
                            city.Site.Interferes(ramp) ||
                            CityLayout.OnRoad(graph,ramp,.04) || !CityLayout.OnLand(city,(kerb+p)*.5,ramp) ||
                            city.StandingMasonry?.Occupies(ramp)==true || !CityLayout.GroundOnBank(city,ramp))continue;
                        var bound=Fit(p,axis,near,reserved);
                        if(bound==null)continue;
                        plots.Add(new CityCommon{Centre=p,Bound=bound,Kerb=kerb,Walk=new[]{foot,p}});
                        reserved.Add(bound);
                        reserved.Add(ramp);
                        budget--;
                        break;
                    }
                }
                PublishGardens(city,sheet,occupied,green,plots);
            }

            // Intersect a chamfered lawn with the supporting lines of nearby
            // parcels and streets. Check the actual polygon after clipping,
            // including road end caps, protected lots and inland water.
            CityPoint[] Fit(CityPoint p,CityPoint axis,List<CityPoint> near,CityParcelIndex reserved)
            {
                var graph=city.Graph;
                const double radius=32;
                var poly=new List<CityPoint>(12);
                for(int i=0;i<12;i++)
                {
                    var v=CityPoint.FromAngle(i*Math.PI/6+Math.PI/12);
                    poly.Add(p+axis*(v.X*radius*.83)+axis.Perp*(v.Y*radius));
                }
                void Trim(CityPoint delta,double margin)
                {
                    double limit=delta.Length-margin;
                    if(limit>=radius || poly.Count<3)return;
                    var outwards=delta.Normalized;
                    foreach(var vertex in poly)
                        if(CityPoint.Dot(vertex-p,outwards)>limit)
                        {
                            poly=CityGeometry.ClipHalfPlane(poly,p,outwards*(-1),-limit);
                            break;
                        }
                }
                occupied.NearbyEaves(p,radius+1.5,near);
                foreach(var v in near)Trim(v,1.25);
                reserved.NearbyEaves(p,radius+1.5,near);
                foreach(var v in near)Trim(v,1.25);
                green.NearbyEaves(p,radius+1.5,near);
                foreach(var v in near)Trim(v,.8);
                foreach(int id in graph.Nearby(p,p,radius+20))
                {
                    var e=graph.Edges[id];
                    var a=graph.PA(e);var b=graph.PB(e);
                    CityGeometry.SegmentDistance(p,a,b,out double t);
                    Trim(CityPoint.Lerp(a,b,t)-p,graph.PavedHalfWidth(e.Class)+.9);
                }
                if(poly.Count<3 || CityGeometry.SignedArea(poly)<189 || !CityGeometry.Contains(poly,p))return null;
                var ring=poly.ToArray();
                return !reserved.Occupies(ring) && GardenClear(city,occupied,green,p,ring)?ring:null;
            }
        }

        static bool GardenClear(CityGrowth city,CityParcelIndex occupied,CityParcelIndex green,
            CityPoint p,CityPoint[] ring)
        {
            if(occupied.Occupies(ring) || green.Occupies(ring) || CityLayout.OnRoad(city.Graph,ring) ||
                CityLayout.OnWall(city,ring) || !CityLayout.OnLand(city,p,ring) ||
                !CityLayout.GroundOnBank(city,ring))return false;
            // District ownership is proven for rectangles. Use a full
            // enclosing title instead of testing only the garden corners.
            CityGeometry.OrientedBox(ring,out var origin,out var u,out var v2,out double w,out double h);
            var centre=origin+u*(w*.5)+v2*(h*.5);
            if(city.Site.Interferes(CityGeometry.Quad(centre,u,w*.5,h*.5)))return false;
            var land=city.Graph.Survey??city.Site.Terrain;
            if(land!=null)
                for(double x=1;x<w;x+=3)
                for(double y=1;y<h;y+=3)
                {
                    var q=origin+u*x+v2*y;
                    if(CityGeometry.Contains(ring,q) && (land.IsWater(q.X,q.Y) || land.IsSteep(q.X,q.Y)))return false;
                }
            return true;
        }
    }
}
