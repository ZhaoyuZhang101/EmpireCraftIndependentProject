using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        // Paths may arrive one frame after the station. Do not freeze a
        // half loaded atlas for the rest of a visit. No frame number or
        // vehicle animation is part of this key.
        internal int RoadRevision
        {
            get
            {
                int h=StreetMaps?.StreetRevision??0;
                void Add(int k)=>h=unchecked(h*397^k);
                foreach(var pair in junctions)
                {
                    var joint=pair.Value;
                    Add(RuntimeHelpers.GetHashCode(joint));Add(joint.Surfaces.Count);
                    Add(joint.Passable?1:0);
                }
                foreach(var link in links)
                    if(link.Open && !link.Building && link.Road!=null && link.Road.BuiltProgress>=.99999f &&
                       link.RejectedA==null && link.RejectedB==null)Add(RuntimeHelpers.GetHashCode(link.Road));
                return h;
            }
        }

        internal int ChartRevision
        {
            get
            {
                int h=RoadRevision;
                foreach(var service in passengerPrint)
                {
                    h=unchecked(h*397^RuntimeHelpers.GetHashCode(service.path.Track));
                    h=unchecked(h*397^service.path.MaskRevision);
                }
                return h;
            }
        }

        internal readonly struct ChartTrain
        {
            public readonly CityPoint At,Along;
            public readonly bool Underground;
            public readonly EmpireCraft.Core.IntercityRailRun Run;
            public ChartTrain(CityPoint at,CityPoint along,bool tunnel,in EmpireCraft.Core.IntercityRailRun run)
            {At=at;Along=along;Underground=tunnel;Run=run;}
        }

        // A map texture can outlive the globe's visible set. Retain only its
        // printed service lines, not the globe's mutable drawing dictionary.
        // Chart and timetable are swapped together on the UI thread. Sampling
        // reads the arc locations, mileage and tunnel flags, never a Unity mesh.
        internal sealed class ChartTraffic
        {
            internal readonly EmpireCraft.Core.IntercityRailNetwork Timetable;
            internal readonly Dictionary<(int,int),TownMapRoad> Lines=new();
            readonly List<EmpireCraft.Core.IntercityRailRun> runs=new();

            internal ChartTraffic(EmpireCraft.Core.IntercityRailNetwork book)=>Timetable=book;

            internal void Sample(TownSite focus,double day,List<ChartTrain> result)
            {
                result.Clear();
                if(Timetable==null || Lines.Count==0 || focus==null || focus.Scale<=0)return;
                Timetable.Runs(day,runs);
                foreach(var train in runs)
                {
                    var link=train.Link;
                    if(!Lines.TryGetValue((link.A,link.B),out var track))continue;
                    var d=track.PassengerChainage(train,0);
                    var position=track.At(d);
                    if(Separation(focus.Location,position)>CityViewTerrain.MapHalfExtent*1.46*focus.Scale)continue;
                    var q=focus.LocalMetres(position);
                    float step=(float)Math.Min(.022,focus.Scale/Math.Max(1e-10,track.TotalLength));
                    var v=focus.LocalMetres(track.At(Mathf.Min(1,d+step)))-focus.LocalMetres(track.At(Mathf.Max(0,d-step)));
                    var heading=new CityPoint(v.x,v.y).Normalized*(train.Reverse?-1:1);
                    if(heading.Length<.9)continue;
                    result.Add(new ChartTrain(new CityPoint(q.x,q.y),heading,!track.PassengerAboveGround(d,0),train));
                }
            }
        }

        // The small list of published immutable street surveys survives an
        // eviction. All expensive reprojection runs on the drawing worker.
        internal sealed class ChartSnapshot
        {
            internal readonly CityAtlasRegion Region;
            internal ChartTraffic Traffic;
            internal readonly List<(TownSite site,CityStreetAccess access)> Nearby=new();
            internal readonly TownSite Focus;
            internal ChartSnapshot(TownSite focus){Focus=focus;Region=new CityAtlasRegion(focus.Key);}
            internal CityAtlasRegion Project()
            {
                Nearby.Sort((a,b)=>a.site.Key.CompareTo(b.site.Key));
                foreach(var next in Nearby)
                    if(next.site.Key!=Focus.Key && !next.access.Pioneer)
                        next.access.ProjectInto(Region,Focus,next.site);
                return Region;
            }
        }

        internal ChartSnapshot CaptureChart(TownSite site,bool modern)
        {
            if(site==null || site.Scale<=0 || StreetMaps==null)return null;
            var chart=new ChartSnapshot(site);
            double radius=CityViewTerrain.MapHalfExtent*1.46*site.Scale;
            StreetMaps.Surroundings(site.Location,radius,chart.Nearby);
            if(modern)
            {
                chart.Traffic=new ChartTraffic(published);
                chart.Region.Rails.AddRange(CityApproaches(site,chart.Traffic));
            }
            ExportRoads(site,chart.Region,false);
            return chart;
        }

        internal void ExportRoads(TownSite site,CityAtlasRegion region,bool endsOnly)
        {
            foreach(var link in links)
            {
                if(!link.Open || link.Building || link.Road==null || link.Road.BuiltProgress<.99999f ||
                   link.RejectedA!=null || link.RejectedB!=null)continue;
                if(endsOnly && link.A.Key!=site.Key && link.B.Key!=site.Key)continue;
                link.Road.ExportStreet(site,region,link.A.Village || link.B.Village?StreetClass.Street:StreetClass.Trunk,endsOnly);
            }
            foreach(var pair in junctions)
            {
                var joint=pair.Value;
                if(!joint.Passable || StreetMaps.Access(pair.Key.Item1)!=joint.Left ||
                    StreetMaps.Access(pair.Key.Item2)!=joint.Right)continue;
                if(endsOnly && pair.Key.Item1!=site.Key && pair.Key.Item2!=site.Key)continue;
                joint.Walk?.ExportStreet(site,region,joint.Market?StreetClass.Street:StreetClass.Trunk,endsOnly);
                foreach(var side in joint.Surfaces)side.ExportStreet(site,region,StreetClass.Street,endsOnly);
            }
        }

        // Copy only published geometry in the city chart. A buried stretch
        // must not reappear on the surface when a camera changes projection.
        internal CityAtlasRail[] CityApproaches(TownSite site,ChartTraffic traffic=null)
        {
            if(site==null || site.Scale<=0 || site.Village || passengerPrint.Count==0)
                return Array.Empty<CityAtlasRail>();
            var result=new List<CityAtlasRail>();
            foreach(var item in passengerPrint)
            {
                var path=item.path;
                if(!path.Track.PassengerLandConnected)continue;
                // The globe can show part of a remote line before the off-
                // screen town has loaded. Never end at an invented station
                // inside the panorama, whose viewport is independent.
                double radius=CityViewTerrain.MapHalfExtent*1.46*site.Scale;
                if(path.Left?.Railway==null && Separation(site.Location,path.A)<radius ||
                   path.Right?.Railway==null && Separation(site.Location,path.B)<radius)continue;
                if(traffic!=null)traffic.Lines[(item.a,item.b)]=path.Track;
                path.Track.ExportRail(site,result,false);
                foreach(var tunnel in path.Tunnels)tunnel.ExportRail(site,result,true);
            }
            return result.ToArray();
        }
    }

    internal sealed partial class CityMapLayer
    {
        int? outletRevision;
        // Take a new immutable snapshot only on real route changes. Both
        // texture sizes and a magnified window can outlive the link.
        internal void UpdateOutlets(TownRoadNetwork roads)
        {
            int revision=roads.RoadRevision;
            if(outletRevision==revision)return;
            outletRevision=revision;
            foreach(var e in entries.Values)
            {
                if(e.Access?.HasOutlets!=true){e.OpenOutlets=null;continue;}
                var chart=new CityAtlasRegion(e.Site.Key);
                roads.ExportRoads(e.Site,chart,true);
                e.OpenOutlets=e.Access.ActiveOutlets(chart.OpenEnds,e.OpenOutlets);
            }
        }
    }

    internal sealed partial class CityStreetAccess
    {
        internal bool HasOutlets=>reservedOutlets!=null;

        internal CityPoint[] ActiveOutlets(List<CityPoint> ends,CityPoint[] previous)
        {
            if(ends.Count==0 || reservedOutlets==null)return null;
            HashSet<CityPoint> active=null;
            foreach(var pair in reservedOutlets)
            {
                var e=pair.Value;
                foreach(var end in ends)
                    if((end-e.Tip).Length<=2 || CityGeometry.SegmentDistance(end,e.Door,e.End,out _)<=2)
                    {
                        (active??=new HashSet<CityPoint>()).Add(e.Tip);
                        break;
                    }
            }
            if(active==null)return null;
            if(previous!=null && active.SetEquals(previous))return previous;
            var result=new CityPoint[active.Count];
            active.CopyTo(result);
            return result;
        }

        internal void ProjectInto(CityAtlasRegion chart,TownSite focus,TownSite source)
        {
            CityPoint Convert(CityPoint p)
            {
                var v=focus.LocalMetres(source.Offset(new Vector2((float)p.X,(float)p.Y)));
                return new CityPoint(v.x,v.y);
            }
            void Add(Edge e,bool bridge,bool connector=false)
            {
                chart.Streets.Add(new CityAtlasRegion.Street(Convert(e.A),Convert(e.B),e.Kind,bridge,connector:connector));
            }
            for(int i=0;i<roads.Count;i++)
            {
                var e=roads[i];
                if(reservedOutlets==null || !reservedOutlets.TryGetValue(i,out var part))
                {Add(e,false,connectingLanes?.Contains(i)==true);continue;}
                if(!part.Start.Equals(part.Door))
                    chart.Streets.Add(new CityAtlasRegion.Street(Convert(part.Start),Convert(part.Door),e.Kind));
                if(!part.Door.Equals(part.Field))
                {
                    chart.OutletTips[chart.Streets.Count]=Convert(part.Tip);
                    chart.Streets.Add(new CityAtlasRegion.Street(Convert(part.Door),Convert(part.Field),e.Kind,
                        farm:CityAtlasRegion.FarmRoad.Service));
                }
                if(!part.Field.Equals(part.End))
                {
                    chart.OutletTips[chart.Streets.Count]=Convert(part.Tip);
                    chart.Streets.Add(new CityAtlasRegion.Street(Convert(part.Field),Convert(part.End),e.Kind,
                        farm:OpenVillage?CityAtlasRegion.FarmRoad.Reserved:CityAtlasRegion.FarmRoad.None));
                }
            }
            foreach(var edge in Crossings)Add(edge,true);
            Parcels.VisitFootprints(poly=>
            {
                var copy=new CityPoint[poly.Length];
                for(int i=0;i<poly.Length;i++)copy[i]=Convert(poly[i]);
                chart.Roofs.Add(copy);
            });
            CityPoint? station=null;
            CityPoint axis=default;
            if(Railway is CityRailTerminal stop)
            {
                station=Convert(stop.Stop);
                axis=(Convert(stop.Stop+stop.Axis)-station.Value).Normalized;
                if(!stop.Covered)
                {
                    // Include the complete reserved station roadbed. The
                    // shared through service deliberately omits these rows.
                    var bed=new List<CityPoint>();
                    double from=-stop.NegativeReach,to=stop.PositiveReach;
                    for(double d=from;d<0;d+=8)bed.Add(Convert(stop.Stop+stop.Axis*d));
                    bed.Add(station.Value);
                    for(double d=8;d<to;d+=8)bed.Add(Convert(stop.Stop+stop.Axis*d));
                    if(to>0)bed.Add(Convert(stop.Stop+stop.Axis*to));
                    if(bed.Count>1)chart.Rails.Add(new CityAtlasRail(bed.ToArray(),false));
                }
            }
            chart.Towns.Add(new CityAtlasRegion.Town(source.Name,Convert(default),station,axis,Railway?.Covered==true,source.Key));
        }
    }

    public sealed partial class TownMapRoad
    {
        internal void ExportStreet(TownSite site,CityAtlasRegion chart,StreetClass kind,bool endsOnly=false)
        {
            if(disposed || rows.Length<2 || builtProgress<.99999f)return;
            double limit=CityViewTerrain.MapHalfExtent*1.46*site.Scale;
            if(TownRoadNetwork.Separation(site.Location,rows[0].Center)>limit+length)return;
            int span=0;
            var a=Local(site,rows[0].Center);
            for(int i=1;i<rows.Length;i++)
            {
                if(endsOnly && i>1 && i<rows.Length-1)
                {
                    i=rows.Length-1;
                    a=Local(site,rows[i-1].Center);
                }
                var b=Local(site,rows[i].Center);
                double along=(rows[i-1].Distance+rows[i].Distance)*.5/tileAngle;
                while(span<crossings.Count && along>crossings[span].to)span++;
                bool bridge=span<crossings.Count && along>=crossings[span].from;
                if((dryJoin[i] || bridge) && sharedSpansHidden?[i]!=true &&
                   (b-a).Length>.001 && (Math.Min(a.Length,b.Length)*site.Scale<limit+rows[i].Distance-rows[i-1].Distance))
                {
                    if(i==1)chart.OpenEnds.Add(a);
                    if(i==rows.Length-1)chart.OpenEnds.Add(b);
                    if(!endsOnly)chart.Streets.Add(new CityAtlasRegion.Street(a,b,kind,bridge,true));
                }
                a=b;
            }
        }

        internal void ExportRail(TownSite site,List<CityAtlasRail> result,bool tunnel)
        {
            if(disposed || rows.Length<2 || railRows==null)return;
            // dryJoin includes the rail publication and common-line ownership
            // masks. stripMask additionally clips to the active world camera
            // and therefore cannot be used to build an independent map.
            var limit=CityViewTerrain.MapHalfExtent*1.46*site.Scale;
            List<CityPoint> piece=null;
            void Flush()
            {
                if(piece?.Count>1)result.Add(new CityAtlasRail(piece.ToArray(),tunnel));
                piece=null;
            }
            for(int i=1;i<rows.Length;i++)
            {
                if(!dryJoin[i] || TownRoadNetwork.Separation(site.Location,rows[i].Center)>
                    limit+rows[i].Distance-rows[i-1].Distance)
                {Flush();continue;}
                if(piece==null)piece=new List<CityPoint>{Local(site,rows[i-1].Center)};
                piece.Add(Local(site,rows[i].Center));
            }
            Flush();
        }
    }
}
