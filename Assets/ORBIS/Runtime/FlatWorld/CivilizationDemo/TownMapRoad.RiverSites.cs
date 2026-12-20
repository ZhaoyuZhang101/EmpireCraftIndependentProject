using System;
using System.Collections.Generic;
using Orbis.Planet;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        // A projected bridge stays inside the purchased strip. Work in one
        // tangent chart about the crossing, including at ±180 longitude.
        sealed class ChannelSurvey : ICityGroundLimits
        {
            readonly TownMapRoad road;
            readonly PlanetLocalProjection chart;
            readonly FlatRiverCurves curves;
            readonly double scale;
            double lastX=double.NaN,lastY;
            bool wet,forbidden;

            internal ChannelSurvey(TownMapRoad road,PlanetLocation centre,double scale)
            {
                this.road=road;this.scale=scale;
                chart=new PlanetLocalProjection(centre);
                curves=road.world.Facts.RiverCurves;
            }

            internal CityPoint Point(PlanetLocation p)
            {
                var q=chart.Log(PlanetCoordinateSystem.SurfaceNormal(p));
                return new CityPoint(q.X/scale,q.Y/scale);
            }

            internal PlanetLocation World(CityPoint p)=>Location(chart.Exp(p.X*scale,p.Y*scale));

            void Probe(double x,double y)
            {
                if(x==lastX && y==lastY)return;
                lastX=x;lastY=y;
                var p=Location(chart.Exp(x*scale,y*scale));
                float gx=(float)(PlanetCoordinateSystem.MapU(p)*curves.Width);
                float gy=(float)(PlanetCoordinateSystem.MapV(p)*curves.Height);
                wet=!curves.CanExcludeBank(gx,gy,.012f) && curves.SampleMap(gx,gy).Distance<=.012f;
                // An adjacent lake, sea or another owner's bridge is never
                // an alternate site, even if it happens to be closer.
                forbidden=wet && !road.empireTiles.Contains(road.TileAt(p));
            }

            public bool IsWater(double x,double y){Probe(x,y);return wet;}
            public bool StopRoad(double x,double y){Probe(x,y);return forbidden;}
            public bool IsSteep(double x,double y)=>false;
        }

        internal PlanetLocation[] FitRiverSites(PlanetLocation[] stops,float width,float firstWidth,float lastWidth,
            List<(TownSite site,CityStreetAccess access)> neighbours)
        {
            var curves=world.Facts?.RiverCurves;
            if(empireTiles==null || curves==null || curves.SegmentCount==0 || stops.Length<2)return stops;
            bool river=false;
            foreach(var tile in empireTiles)
                if((uint)tile<(uint)world.Count && curves.TileSegmentCount(tile)>0)
                {river=true;break;}
            if(!river)return stops;
            // CityRiverRoute works in street metres (search radius, bridge
            // deck, setbacks and dry bank probes). The river atlas itself
            // retains its own geographic width in ChannelSurvey.Probe.
            double unit=tileAngle*TilesPerRoadMetre(world);
            double half=tileAngle*Math.Max(width,Math.Max(firstWidth,lastWidth))/unit;
            var ground=new ChannelSurvey(this,stops.Length>2?stops[stops.Length/2]:new Leg(stops[0],stops[1],0).At(.5),unit);
            var raw=new CityPoint[stops.Length];
            for(int i=0;i<raw.Length;i++)
            {
                raw[i]=ground.Point(stops[i]);
                // Preserve the original long-distance itinerary beyond
                // the range of a local orthogonal survey.
                if(raw[i].Length*unit>.63)return stops;
            }
            bool Obstacle(CityPoint a,CityPoint b,double radius)
            {
                if(neighbours.Count==0)return false;
                var p=ground.World(a);var q=ground.World(b);
                foreach(var (site,access) in neighbours)
                {
                    var x=Local(site,p);var y=Local(site,q);
                    double margin=radius*unit/site.Scale+.12;
                    if(access.RoadObstacle(x,y,margin)!=null || access.Curtains?.Blocked(x,y,margin)==true)return true;
                }
                return false;
            }
            var fitted=CityRiverRoute.Fit(raw,ground,half,blocked:Obstacle);
            if(fitted==null || fitted.Count<3)return stops;
            var way=new List<PlanetLocation>(fitted.Count){stops[0]};
            for(int i=1;i+1<fitted.Count;i++)way.Add(ground.World(fitted[i]));
            way.Add(stops[stops.Length-1]);
            var candidate=PreparePath(way,tileAngle*Math.Max(width,Math.Max(firstWidth,lastWidth)));
            if(candidate.Length==0)return stops;
            var trial=BuildRows(candidate,tileAngle,width,firstWidth,lastWidth);
            foreach(var (s,access) in neighbours)
                if(CrossesParcels(trial,s,access))return stops;
            var original=PreparePath(new List<PlanetLocation>(stops),tileAngle*Math.Max(width,Math.Max(firstWidth,lastWidth)));
            if(original.Length==0 || candidate[candidate.Length-1].End>original[original.Length-1].End*1.32)return stops;

            // Test the rounded edges as well as the centre. A smooth
            // approach must never swallow a dry median, add a crossing or
            // lengthen a span for the sake of changing its appearance.
            bool Measure(Leg[] path,bool shoulders,out int spans,out double lengthWet)
            {
                spans=0;lengthWet=0;
                bool wet=false;
                foreach(var leg in path)
                {
                    double step=Math.Min(unit*.42,tileAngle*GroundProbeStep);
                    int count=Math.Max(1,(int)Math.Ceiling(leg.Angle/step));
                    var across=shoulders?Unit(Cross(PlanetCoordinateSystem.SurfaceNormal(leg.A),
                        PlanetCoordinateSystem.SurfaceNormal(leg.B)))*Math.Sin(half*unit):default;
                    for(int i=0;i<count;i++)
                    {
                        var pt=leg.At((i+.5)/count);
                        if(!GroundAt(pt,-1,true,out bool deck))return false;
                        if(deck)
                        {
                            if(!empireTiles.Contains(TileAt(pt)) || WaterAt(pt)==WaterKind.Lake)return false;
                            if(!wet)spans++;
                            lengthWet+=leg.Angle/count;
                        }
                        wet=deck;
                        if(!shoulders)continue;
                        var normal=PlanetCoordinateSystem.SurfaceNormal(pt);
                        if(!GroundAt(Location(normal+across),-1,true,out var l) || !GroundAt(Location(normal-across),-1,true,out var r))return false;
                        if((l && !empireTiles.Contains(TileAt(Location(normal+across)))) ||
                           (r && !empireTiles.Contains(TileAt(Location(normal-across)))))return false;
                    }
                }
                return true;
            }
            if(!Measure(original,false,out var old,out double before) || old==0 ||
               !Measure(candidate,true,out var count,out double after) || count!=old ||
               after>before-Math.Max(unit*.55,before*.028))return stops;
            return way.ToArray();
        }
    }
}
