using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        internal void AddGarden(CityCommon garden,uint seed)
        {
            (commons??=new List<CityCommon>()).Add(garden);
            greenways.Add(garden.Walk);
            heritageIndex??=new CityParcelIndex();
            heritageIndex.Add(garden.Bound);
            heritageIndex.Strip(garden.Kerb,garden.Centre,1.62,double.PositiveInfinity);
            gardenParts??=new List<CityGardenPart>();

            // Plant small groups just inside the surveyed edges. Keep a clear
            // central apron and leave the entrance open for the path and users.
            var axis=(garden.Centre-garden.Kerb).Normalized;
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
                    var inside=(garden.Centre-p).Normalized;
                    p+=inside*(3.6+(seed%13)*.14);
                    if((p-garden.Centre).Length<4.1 || CityGeometry.SegmentDistance(p,garden.Kerb,garden.Centre,out _)<3.7)continue;
                    bool fits=true;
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
                var near=new List<CityPoint>();
                var access=new List<(double distance,CityPoint foot,CityPoint kerb)>();
                foreach(var (_,p) in choices)
                {
                    if(budget<=0)break;
                    if(occupied.Blocked(p,p,8.1))continue;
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
                        if(occupied.Occupies(ramp) || green.Occupies(ramp) || city.Site.Interferes(ramp) ||
                            CityLayout.OnRoad(graph,ramp,.04) || !CityLayout.OnLand(city,(kerb+p)*.5,ramp) ||
                            city.StandingMasonry?.Occupies(ramp)==true || !CityLayout.GroundOnBank(city,ramp))continue;
                        var bound=Fit(p,axis,near);
                        if(bound==null)continue;
                        var walk=new[]{foot,p};
                        sheet.AddGarden(new CityCommon{Centre=p,Bound=bound,Kerb=kerb,Walk=walk},
                            (uint)CityRng.Hash(city.Site.Seed,(long)(p.X*10),(long)(p.Y*10)));
                        occupied.Add(bound);
                        occupied.Add(ramp);
                        budget--;
                        break;
                    }
                }
            }

            // Intersect a chamfered lawn with the supporting lines of nearby
            // parcels and streets. Check the actual polygon after clipping,
            // including road end caps, protected lots and inland water.
            CityPoint[] Fit(CityPoint p,CityPoint axis,List<CityPoint> near)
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
                if(occupied.Occupies(ring) || green.Occupies(ring) || CityLayout.OnRoad(graph,ring) ||
                    CityLayout.OnWall(city,ring) || !CityLayout.OnLand(city,p,ring) ||
                    !CityLayout.GroundOnBank(city,ring))return null;
                // District ownership is proven for rectangles. Use a full
                // enclosing title instead of testing only the garden corners.
                CityGeometry.OrientedBox(poly,out var origin,out var u,out var v2,out double w,out double h);
                var centre=origin+u*(w*.5)+v2*(h*.5);
                if(city.Site.Interferes(CityGeometry.Quad(centre,u,w*.5,h*.5)))return null;
                var land=graph.Survey??city.Site.Terrain;
                if(land!=null)
                    for(double x=1;x<w;x+=3)
                    for(double y=1;y<h;y+=3)
                    {
                        var q=origin+u*x+v2*y;
                        if(CityGeometry.Contains(ring,q) && (land.IsWater(q.X,q.Y) || land.IsSteep(q.X,q.Y)))return null;
                    }
                return ring;
            }
        }
    }
}
