using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        readonly List<(TownSite site, CityStreetAccess access)> corridor = new();

        bool CutsBuilding(TownMapRoad road)
        {
            foreach (var (site,access) in corridor)
                if (road.CrossesParcels(site,access)) return true;
            return false;
        }

        // Fit just the approach to the A* itinerary. Keep the paid waypoints away from town,
        // validate the actual smoothed ribbon, and use precisely that geometry for travellers.
        bool FitToParcels(Link link,CityStreetAccess a, CityStreetAccess b, ref PlanetLocation[] path,
            ref float width,ref float startWidth,ref float endWidth)
        {
            var route=link.Road;
            var direct=new List<PlanetLocation>(path);
            if (route.FitsRoute(direct,width,startWidth,endWidth,corridor)) return true;

            var x=link.A; var y=link.B;
            if((x.District!=null || y.District!=null) &&
                DistrictDetour(link,a,b,direct,width,startWidth,endWidth))
            {
                path=direct.ToArray();
                return true;
            }
            int last=path.Length-1;
            var left=new List<PlanetLocation>{path[0]};
            var right=new List<PlanetLocation>{path[last]};
            a?.Approaches(x,path[last],left);
            b?.Approaches(y,path[0],right);
            bool shortTrip=Separation(x.Location,y.Location)<angle*3;
            var pairs=new List<(double distance,int i,int j)>();
            for(int i=0;i<left.Count;i++)
            for(int j=0;j<right.Count;j++)
            {
                double d=Separation(left[i],right[j]);
                if(d>1e-9)pairs.Add((d+(i+j)*.035*angle,i,j));
            }
            pairs.Sort((u,v)=>u.distance.CompareTo(v.distance));
            var input=new List<PlanetLocation>(path.Length+6);
            float w=width, sw=startWidth, ew=endWidth;
            for (int pass=0;pass<3;pass++)
            {
                // At a confined gate, taper the local approach to the width of a minor street.
                // The width of the trunk outside the settlements stays unchanged.
                if (pass==2)
                {
                    if (shortTrip) w=Mathf.Min(width,1.45f*Mathf.Min(x.Scale,y.Scale)/angle);
                    sw=Mathf.Min(sw,w,1.45f*x.Scale/angle);
                    ew=Mathf.Min(ew,w,1.45f*y.Scale/angle);
                    if (sw<=0 || ew<=0) break;
                }
                int attempts=0;
                foreach(var (_,i,j) in pairs)
                {
                    if(++attempts>(pass==0?32:10))break;
                    input.Clear();
                    input.Add(left[i]);
                    if (!shortTrip)
                        for(int k=1;k<last;k++) input.Add(path[k]);
                    input.Add(right[j]);
                    if(shortTrip && (a?.MeasuredGates==true || b?.MeasuredGates==true))
                    {
                        // Replacing both endpoints used to erase the straight
                        // gate thresholds inserted by Approach. Keep the turn
                        // outside each portal and clear its whole swept strip.
                        EaseGate(input,x,a,true,pass);
                        EaseGate(input,y,b,false,pass);
                    }
                    if (pass>0 && !RoundBuildings(input,w)) continue;
                    if (!route.FitsRoute(input,w,sw,ew,corridor)) continue;
                    path=input.ToArray();
                    width=w;startWidth=sw;endWidth=ew;
                    return true;
                }
            }
            // There may be no straight line from a public trunk through
            // the farm belt. Keep the paid route and curve only its last leg.
            if(link.Plan==null && link.Construction!=null && !link.Construction.UsesMountainPass &&
                x.Village!=y.Village && path.Length>=3)
            {
                var village=x.Village?x:y;
                var survey=x.Village?a:b;
                var paid=link.Construction.Tiles;
                if(paid.Length>2 && paid[x.Village?0:paid.Length-1]==village.Tile &&
                    village.District!=null && village.Scale>0 && survey?.OpenVillage==true &&
                    !survey.MeasuredGates && survey.Crops!=null && !survey.Pioneer)
                {
                    var bend=route.VillageFieldBend(path,x.Village,village,survey,width,startWidth,endWidth,corridor);
                    if(bend!=null){path=bend;return true;}
                }
            }
            return false;
        }

        static void EaseGate(List<PlanetLocation> path,TownSite town,CityStreetAccess access,bool start,int pass)
        {
            int index=start?0:path.Count-1;
            if(access==null || !access.MeasuredDoor(town,path[index],out var gate))return;
            var endpoint=town.LocalMetres(path[index+(start?1:-1)]);
            var delta=new CityPoint(endpoint.x,endpoint.y)-gate.Point;
            if(delta.Length<5 || CityPoint.Dot(delta.Normalized,gate.Out)>.995)return;
            double reach=Math.Min(pass==0 ? 7 : pass==1 ? 5 : 3,delta.Length*.27);
            var corner=gate.Out*reach;
            var along=(delta-corner).Normalized;
            var from=corner*.46;
            var to=corner+along*(reach*.85);
            for(int i=0;i<=6;i++)
            {
                double t=i/6d,s=1-t;
                var p=gate.Point+from*(s*s)+corner*(2*s*t)+to*(t*t);
                path.Insert(start?1+i:path.Count-1-i,town.Offset(new Vector2((float)p.X,(float)p.Y)));
            }
        }

        // Treat the house as a set of tangent corners with space for the verge and the
        // quadratic trim. This local cartographic operation never adds a new bridge or a
        // connection across water: FitsRoute rechecks the original corridor's ground mask.
        bool RoundBuildings(List<PlanetLocation> path, float width)
        {
            int budget=16;
            foreach (var (site,access) in corridor)
            {
                double radius=angle*width/site.Scale+.20;
                bool Blocked(CityPoint a,CityPoint b)=>access.RoadObstacle(a,b,radius)!=null;
                CityPoint Local(PlanetLocation at)
                {
                    var v=site.LocalMetres(at);
                    return new CityPoint(v.x,v.y);
                }
                PlanetLocation World(CityPoint p)=>site.Offset(new Vector2((float)p.X,(float)p.Y));
                for(int i=path.Count-2;i>0;i--)
                {
                    var p=Local(path[i]);
                    if(Blocked(p,p))path.RemoveAt(i);
                }
                for(int i=1;i<path.Count;i++)
                {
                    var a=Local(path[i-1]);var b=Local(path[i]);
                    var hit=access.RoadObstacle(a,b,radius);
                    if(hit==null)continue;
                    if (budget--<=0 || Blocked(a,a) || Blocked(b,b))return false;
                    var centre=(hit[0]+hit[2])*.5;
                    var x=(hit[1]-hit[0]);var y=(hit[2]-hit[1]);
                    double pad=radius*1.35+1.1+CityLayout.FieldVerge;
                    var corners=CityGeometry.Quad(centre,x.Normalized,x.Length*.5+pad,y.Length*.5+pad);
                    double best=double.MaxValue;
                    CityPoint start=default,finish=default;
                    foreach (var p in corners)
                    {
                        if(Blocked(a,p))continue;
                        foreach (var q in corners)
                        {
                            if(Blocked(p,q) || CityGeometry.TouchesParcel(q,b,radius,hit))continue;
                            double cost=(p-a).Length+(q-p).Length+(b-q).Length;
                            if(cost>=best)continue;
                            best=cost;start=p;finish=q;
                        }
                    }
                    if (best==double.MaxValue)return false;
                    path.Insert(i,World(start));
                    if(!start.Equals(finish))path.Insert(i+1,World(finish));
                    i--;
                }
            }
            return true;
        }
    }
}
