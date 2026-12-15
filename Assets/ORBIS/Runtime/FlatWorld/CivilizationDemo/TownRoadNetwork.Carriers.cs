using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        // A replacement survey can shorten either mouth of the same paid road.
        // Project onto its real great-circle spans once, never interpolate away
        // from the road mesh or retain a destroyed strip for the next frame.
        internal double CarrierDistance(PlanetLocation at,Leg[] left,Leg[] right)
        {
            var p=PlanetCoordinateSystem.SurfaceNormal(at);
            double best=double.MaxValue,way=0;
            void Check(Leg[] parts,double start,int sign)
            {
                if(parts==null)return;
                foreach(var leg in parts)
                {
                    if(leg.Angle<=0)continue;
                    var a=PlanetCoordinateSystem.SurfaceNormal(leg.A);
                    var b=PlanetCoordinateSystem.SurfaceNormal(leg.B);
                    var forward=Unit(Cross(Cross(a,b),a));
                    double t=Math.Atan2(PlanetVector.Dot(p,forward),PlanetVector.Dot(p,a));
                    t=Math.Max(0,Math.Min(leg.Angle,t));
                    var delta=p-(a*Math.Cos(t)+forward*Math.Sin(t));
                    double error=PlanetVector.Dot(delta,delta);
                    if(error>=best)continue;
                    best=error;
                    way=start+sign*(leg.Start+t);
                }
            }
            Check(legs,0,1);
            Check(left,0,-1);
            Check(right,length,1);
            return way;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        // Both representations and the tracking camera use the same road
        // station, including the short drive from a town mouth to its depot.
        // No clock is advanced here. All distance comes from the paid trip.
        internal sealed class CarrierPath
        {
            readonly Link link;
            TownMapRoad road;
            Drive first,last;
            double lane,angle;
            double rollOrigin;
            float scale=1;
            internal bool Forward { get; private set; }
            internal float Station { get; private set; }
            internal float Scale=>scale;
            internal bool Open=>link.Open;
            internal double Length=>first.Length+road.TotalLength+last.Length;
            internal double Rolled=>rollOrigin+(Forward?Station:1-Station)*Length;

            internal CarrierPath(Link owner) { link=owner; }

            // A fully surveyed two-way road reserves room for the whole
            // truck on the near side of the median, clear of the footway.
            static double Lateral(double half)
            {
                double drive=half*.837-.32;
                return drive<2.5 ? 0 : Math.Min(2.05,(drive-.18)*.5);
            }

            // The A* path follows street centrelines. Fit the lateral clearance
            // once per approach, then ease back to the centre at sharp corners
            // and the final stall, where the porter needs the loading apron.
            readonly struct Drive
            {
                internal readonly TownMapRoad.Leg[] Parts;
                internal readonly double Length;
                readonly double[] offsets;
                readonly TownSite town;

                internal Drive(TownMapRoad.Leg[] parts,TownSite town,CityStreetAccess access)
                {
                    this.town=town;
                    Parts=parts;
                    Length=parts==null || parts.Length==0 ? 0 : parts[parts.Length-1].End;
                    offsets=null;
                    if(Length<=0 || town.Scale<=0 || access==null || access.Era<5)return;
                    offsets=new double[parts.Length];
                    for(int i=0;i<parts.Length;i++)
                    {
                        var leg=parts[i];
                        var start=town.LocalMetres(leg.A);
                        var end=town.LocalMetres(leg.B);
                        var a=new CityPoint(start.x,start.y);
                        var b=new CityPoint(end.x,end.y);
                        if(!Covers(access.PublicRoads,a,b,out var kind) || kind>=StreetClass.Expressway)continue;
                        double width=Lateral(access.HalfWidth(kind));
                        if(width>0 && !access.Parcels.Blocked(a,b,width+1.08))offsets[i]=width;
                    }
                }

                static bool Covers(IReadOnlyList<CityStreetAccess.Edge> roads,CityPoint a,CityPoint b,out StreetClass kind)
                {
                    for(int i=0;i<roads.Count;i++)
                    {
                        var edge=roads[i];
                        if(edge.Kind==StreetClass.Rail || CityGeometry.SegmentDistance(a,edge.A,edge.B,out _)>.012 ||
                            CityGeometry.SegmentDistance(b,edge.A,edge.B,out _)>.012)continue;
                        kind=edge.Kind;
                        return true;
                    }
                    kind=default;
                    return false;
                }

                // A new map publishes its short mouth before the full A* job.
                // Keep an occupied drive only while every span is still legal
                // on the new sheet, including the exact same street junction.
                internal bool StillOpen(CityStreetAccess access,PlanetLocation mouth)
                {
                    if(Length<=0 || access==null || town.Scale<=0 ||
                        (town.LocalMetres(mouth)-town.LocalMetres(Parts[0].A)).sqrMagnitude>.000025f)return false;
                    foreach(var part in Parts)
                    {
                        var start=town.LocalMetres(part.A);
                        var end=town.LocalMetres(part.B);
                        var a=new CityPoint(start.x,start.y);
                        var b=new CityPoint(end.x,end.y);
                        if(access.Parcels.Blocked(a,b,.92) ||
                            !Covers(access.PublicRoads,a,b,out _) && !Covers(access.Crossings,a,b,out _))return false;
                    }
                    return true;
                }

                internal PlanetLocation At(double distance,bool outward,bool centre)
                {
                    for(int i=0;i<Parts.Length;i++)
                    {
                        var part=Parts[i];
                        if(distance>part.End)continue;
                        var at=part.At((distance-part.Start)/part.Angle);
                        if(centre || offsets==null || offsets[i]==0)return at;
                        var axis=(town.LocalMetres(part.B)-town.LocalMetres(part.A)).normalized;
                        double clear=Math.Min(distance-part.Start,part.End-distance);
                        float shift=(float)offsets[i]*Taper(clear/town.Scale)*(outward?1:-1);
                        return town.Offset(town.LocalMetres(at)+new Vector2(axis.y,-axis.x)*shift);
                    }
                    return Parts[Parts.Length-1].B;
                }
            }

            static float Taper(double metres)=>Mathf.SmoothStep(0,1,(float)(metres/5));

            internal void Sample(OverlandDispatch trip,bool fromA,double expressway)
            {
                bool forward=fromA!=trip.Returning;
                float clock=fromA?trip.RoadProgress:1-trip.RoadProgress;
                if(road==null)
                {
                    road=link.Road;
                    first=new Drive(link.DriveA,link.A,link.AccessA);
                    last=new Drive(link.DriveB,link.B,link.AccessB);
                    angle=Math.Max(link.A.Scale,link.B.Scale);
                    rollOrigin=trip.Returning?Length:0;
                    scale=1;
                }
                else if(Forward!=forward)
                {
                    // Turning round at a depot must not rewind the wheels.
                    rollOrigin+=Length;
                    scale=1;
                }
                Forward=forward;
                Station=Mathf.Clamp01(forward ? 1-(1-clock)*scale : clock*scale);
                double way=Station*Length-first.Length;
                bool survey=road!=link.Road;
                bool updateA=survey || way>=0 && first.Parts!=link.DriveA;
                bool updateB=survey || way<=road.TotalLength && last.Parts!=link.DriveB;
                if(updateA || updateB)
                {
                    // Keep a drive already under the wheels until its junction.
                    // For a replacement strip lock the nearest real road point.
                    // Rescale only the remaining leg to hit the original schedule.
                    double rolled=Rolled;
                    if(survey)
                    {
                        var anchor=At(Station,true);
                        bool atA=way<0,atB=way>road.TotalLength;
                        road=link.Road;
                        if(link.Open && atA && first.StillOpen(link.AccessA,road.At(0)))
                        {
                            first=new Drive(first.Parts,link.A,link.AccessA);
                            updateA=false;
                        }
                        if(link.Open && atB && last.StillOpen(link.AccessB,road.At(1)))
                        {
                            last=new Drive(last.Parts,link.B,link.AccessB);
                            updateB=false;
                        }
                        way=road.CarrierDistance(anchor,updateA?link.DriveA:first.Parts,updateB?link.DriveB:last.Parts);
                    }
                    if(updateA)first=new Drive(link.DriveA,link.A,link.AccessA);
                    if(updateB)last=new Drive(link.DriveB,link.B,link.AccessB);
                    if(clock>0 && clock<1 && Length>0)
                    {
                        Station=Mathf.Clamp01((float)((way+first.Length)/Length));
                        scale=forward ? (1-Station)/(1-clock) : Station/clock;
                        rollOrigin=rolled-(forward?Station:1-Station)*Length;
                    }
                }
                lane=road.StreetJoin is { Era:>=5 } join ? Lateral(join.HalfA)*link.A.Scale : expressway;
            }

            internal PlanetLocation At(float progress,bool centre=false)
            {
                double d=Mathf.Clamp01(progress)*Length-first.Length;
                if(d<0 && first.Length>0)return first.At(-d,!Forward,centre);
                if(d>road.TotalLength && last.Length>0)return last.At(d-road.TotalLength,Forward,centre);
                float along=(float)(d/road.TotalLength);
                var at=road.At(along);
                if(centre || lane<=0 || angle<=0)return at;
                double offset=lane*Taper(Math.Min(d,road.TotalLength-d)/angle);
                float look=(float)(1.17*angle/road.TotalLength);
                var tangent=PlanetCoordinateSystem.LocalFrame(at,default,1);
                var delta=tangent.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(road.At(along+look))-
                    PlanetCoordinateSystem.SurfaceNormal(road.At(along-look)));
                double span=Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y);
                if(span<1e-10)return at;
                var right=tangent.East*delta.Y-tangent.North*delta.X;
                return PlanetCoordinateSystem.FromWorld(tangent.Up+right*((Forward?offset:-offset)/span),default,1);
            }
        }

        internal CarrierPath ProjectCarrier(Link link,OverlandDispatch trip)
        {
            if(!link.Carriers.TryGetValue(trip,out var path))
            {
                path=new CarrierPath(link);
                if(link.Dispatches.Contains(trip))link.Carriers.Add(trip,path);
            }
            bool fromA=trip.FromSiteKey==link.A.Key;
            path.Sample(trip,fromA,DispatchLaneOffsetRadians(link));
            return path;
        }
    }
}
