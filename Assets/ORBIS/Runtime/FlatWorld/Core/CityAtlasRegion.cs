using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // All points are measured on the central city's tangent chart. The source
    // eaves, street survey and terminal are reprojected from their own city,
    // never shifted by a constant longitude offset. Regional buildings are
    // passive, so the district brush cannot grant permits across a boundary.
    public sealed class CityAtlasRegion
    {
        public readonly int Origin;
        public CityAtlasRegion(int origin=-1){Origin=origin;}

        public enum FarmRoad : byte { None, Service, Reserved }

        public readonly struct Street
        {
            public readonly CityPoint A,B;
            public readonly StreetClass Kind;
            public readonly bool Bridge,Intercity,Connector;
            public readonly FarmRoad Farm;
            public Street(CityPoint a,CityPoint b,StreetClass kind,bool bridge=false,bool intercity=false,
                bool connector=false,FarmRoad farm=FarmRoad.None)
            {A=a;B=b;Kind=kind;Bridge=bridge;Intercity=intercity;Connector=connector;Farm=farm;}
        }

        public readonly struct Town
        {
            public readonly string Name;
            public readonly CityPoint Centre;
            public readonly CityPoint? Station;
            public readonly CityPoint Axis;
            public readonly bool Underground;
            public readonly int Key;
            public Town(string name,CityPoint centre,CityPoint? station,CityPoint axis,bool underground,int key=-1)
            {Name=name;Centre=centre;Station=station;Axis=axis;Underground=underground;Key=key;}
        }

        public readonly List<Town> Towns=new();
        public readonly List<Street> Streets=new();
        // Projected street indices are local to this immutable chart.
        // Only endpoints of open and fully built links can lift a reservation.
        public readonly Dictionary<int,CityPoint> OutletTips=new();
        public readonly List<CityPoint> OpenEnds=new();
        public readonly List<CityPoint[]> Roofs=new();
        public readonly List<CityAtlasRail> Rails=new();
    }

    public sealed partial class GoogleMaps2DRenderer
    {
        CityAtlasRegion region;

        // Publishing a distant station must not invalidate a selected home,
        // re-evaluate its land price, or retrace the coastline. An in-flight
        // draw and the displayed chart retain independent region references.
        public GoogleMaps2DRenderer WithRegion(CityAtlasRegion next)
        {
            var copy=(GoogleMaps2DRenderer)MemberwiseClone();
            copy.region=next;
            copy.approaches=next?.Rails.ToArray()??Array.Empty<CityAtlasRail>();
            return copy;
        }

        sealed partial class Paper
        {
            HashSet<CityPoint> connectedOutlets;
            void SurveyConnections()
            {
                var region=map.region;
                if(region==null || region.OpenEnds.Count==0)return;
                void Inspect(CityPoint a,CityPoint b,CityPoint tip)
                {
                    foreach(var end in region.OpenEnds)
                        if(CityGeometry.SegmentDistance(end,a,b,out _)<=2 || (end-tip).Length<=2)
                        {
                            (connectedOutlets??=new HashSet<CityPoint>()).Add(tip);
                            return;
                        }
                }
                // The paid alignment can end at the printed sheet boundary
                // partway down a long, split founding trunk.
                foreach(var road in map.streets)
                    if(road.Reserved && map.layout.SurveyedOutlet(road.Edge,out var tip) ||
                       road.Field && map.layout.FarmApproach(road.Edge,out tip))Inspect(road.A,road.B,tip);
                foreach(var pair in region.OutletTips)
                {
                    var e=region.Streets[pair.Key];
                    Inspect(e.A,e.B,pair.Value);
                }
            }

            bool Pending(CityPoint tip)=>connectedOutlets?.Contains(tip)!=true;
            void FieldRoad(CityPoint a,CityPoint b,bool rim)
            {
                if(!rim)Line(a,b,Math.Max(design*.58,1.48*scale),0xEEE5C9,1);
            }

            void PlotSurvey(CityPoint a,CityPoint b,bool rim)
            {
                if(!rim || LogicalScale<.16)return;
                double period=design*9;
                double phase=CityPoint.Dot(a,(b-a).Normalized)*scale;
                Line(a,b,design*.72,0x917656,.82,period,(phase%period+period)%period);
            }

            // Adjacent towns use a quieter neutral palette on every layer.
            // They give each route a true destination without implying that
            // our current tax assessment or development policy applies there.
            void NeighbourHouses()
            {
                if(map.region==null)return;
                foreach(var roof in map.region.Roofs)
                {
                    if(roof.Length<3)continue;
                    var centre=(roof[0]+roof[roof.Length/2])*.5;
                    double diagonal=(roof[0]-roof[roof.Length/2]).Length;
                    if(diagonal*LogicalScale<1.5 || !Visible(centre,diagonal*scale+2))continue;
                    Fill(roof,0xA5A8A9,.32,design*.68,design*1.18);
                    Fill(roof,0xE2E1DD,Analytical?.57:1);
                    if(LogicalScale>.43)Border(roof,.46*design,0xC2C1BD,Analytical?.57:.9);
                }
            }

            void NeighbourStreets(bool rim)
            {
                if(map.region==null)return;
                for(int index=0;index<map.region.Streets.Count;index++)
                {
                    var road=map.region.Streets[index];
                    if(map.region.OutletTips.TryGetValue(index,out var tip) && Pending(tip))
                    {
                        if(road.Farm==CityAtlasRegion.FarmRoad.Service)FieldRoad(road.A,road.B,rim);
                        else if(road.Farm==CityAtlasRegion.FarmRoad.None)PlotSurvey(road.A,road.B,rim);
                        continue;
                    }
                    var type=road.Kind;
                    if(type==StreetClass.Lane && LogicalScale<.16 && !road.Connector)continue;
                    double r=RoadRadius(type);
                    bool main=road.Intercity && type>=StreetClass.Arterial || type==StreetClass.Expressway;
                    int colour=main?(rim?0xDDA367:0xFCD6A4):rim?0xC3CAD0:0xFFFFFF;
                    double border=Math.Min(r*.43,design*(type>=StreetClass.Arterial?.81:.52));
                    if(road.Bridge)
                    {
                        border=Math.Max(border,design*.86);
                        if(rim)colour=0x74889E;
                    }
                    Line(road.A,road.B,rim?r:Math.Max(r*.42,r-border),colour,road.Intercity?1:.96);
                }
            }

            // Reserve all platforms before district names and POIs. Draw
            // any leaders under the railway ink, including tunnel symbols.
            void StationNames()
            {
                if(map.city.Station is CityPoint main)
                    sheet.Stations.Add((map.region?.Origin??-1,main));
                if(map.region!=null)
                    foreach(var town in map.region.Towns)
                        if(town.Station is CityPoint stop)sheet.Stations.Add((town.Key,stop));
                if(map.city.Station is CityPoint here)
                    Place(here,AtlasSymbol.Rail,map.city.PassengerTerminal?.Covered==true?"地下火车站":"火车站",
                        StationInk,stationKey:map.region?.Origin??-1);
                if(map.region==null)return;
                foreach(var town in map.region.Towns)
                    if(town.Station is CityPoint station)
                        Place(station,AtlasSymbol.Rail,town.Name+(town.Underground?" · 地下站":"站"),
                            0x3C749D,stationKey:town.Key);
            }

            void NeighbourNames()
            {
                if(map.region==null || LogicalScale<=.105)return;
                foreach(var town in map.region.Towns)
                    if(!town.Station.HasValue)Place(town.Centre,AtlasSymbol.District,town.Name,0x7A807F);
            }
        }
    }
}
