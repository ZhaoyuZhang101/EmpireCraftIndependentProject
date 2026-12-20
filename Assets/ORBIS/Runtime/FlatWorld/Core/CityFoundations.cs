using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CitySite
    {
        // Immutable dimensions taken before the background survey starts.
        // A view's level of detail cannot change the chartered parcels.
        public CitySizes FoundingSizes;
    }

    public sealed partial class CityGrowth
    {
        internal CityFoundations Origins;

        // The first urban council leases a frontage along one of the
        // founding approaches. The administrative boundary can subsequently
        // move hundreds of metres without reselecting this civic centre.
        void ReserveCouncilFrontage()
        {
            if(Origins==null || Chronicle.Seat.HasValue)return;
            var models=Site.FoundingSizes;
            int hall=(int)CityBuildingKind.Hall;
            for(int band=0;band<(Site.CapitalPlot?3:1);band++)
            {
                double w=Site.CapitalPlot?(band==0?31:band==1?24:16):models.Width[hall];
                double d=Site.CapitalPlot?(band==0?25:band==1?18:12):models.Depth[hall];
                for(double station=24;station<=144;station+=4)
                foreach(var drive in Site.Trunks)
                {
                    if(drive.Length<2)continue;
                    var u=(drive[1]-drive[0]).Normalized;
                    if(u.Length<.99)continue;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var axis=u*sign;
                        var p=C+u*station+axis.Perp*(13.8+d*.5);
                        var court=CityGeometry.Quad(p,axis,w*.5+1.35,d*.5+1.35);
                        if(Origins.Plots.Occupies(court) || !Site.HoldsParcel(court) ||
                            !CityFoundations.Clear(Graph,p,court) || CityLayout.OnRoad(Graph,court) ||
                            !CityLayout.OnLand(this,p,court))continue;
                        Chronicle.Seat=p;
                        Chronicle.SeatAxis=axis;
                        Chronicle.SeatWidth=w;
                        Chronicle.SeatDepth=d;
                        (Graph.Reserves??=new CityParcelIndex()).Add(court);
                        Origins.Plots.Add(court);
                        return;
                    }
                }
            }
        }
    }

    // A civic address is attached to its original plot, not to a street
    // edge or the centroid of the block in the current zoning plan. Huts,
    // private houses and the temporary stockade lanes can be redeveloped.
    internal sealed class CityFoundations
    {
        readonly Dictionary<CityBuildingKind,CityBuilding> civic=new();
        internal readonly CityParcelIndex Plots=new();
        internal CityBuilding Council {get;}

        internal CityFoundations(CityGrowth city,CityLayout first)
        {
            var rightOfWay=city.Graph.Reserves??=new CityParcelIndex();
            foreach(var b in first.Facilities)
            {
                civic.Add(b.Kind,b);
                Plots.Add(b.Footprint);
                rightOfWay.Add(b.Footprint);
            }
            foreach(var lot in first.Lots)
            {
                if(lot.Zone!=CityZone.Tribe || lot.Outline!=city.Stockade)continue;
                Council=lot.Buildings.Find(b=>b.Kind==CityBuildingKind.Longhouse);
                if(Council==null)continue;
                Plots.Add(Council.Footprint);
                rightOfWay.Add(Council.Footprint);
                break;
            }
        }

        // Cap streets at the planned civic entrances from day one. A
        // market permit or a cottage must not extend a paid road overnight.
        internal void AddFrontages(List<(CityPoint p,double radius)> targets)
        {
            foreach(var b in civic.Values)
                if(b.Kind is CityBuildingKind.TownCentre or CityBuildingKind.FarmGranary or
                    CityBuildingKind.TimberYard or CityBuildingKind.TradeMarket or CityBuildingKind.Watchtower)
                    targets.Add((b.Centre,Math.Max(b.Width,b.Depth)*.5+10));
        }

        internal bool Has(CityBuildingKind kind)=>civic.ContainsKey(kind);
        internal bool Lookup(CityFacility f,out CityBuilding building)
        {
            if(!f.Survey.HasValue && civic.TryGetValue(f.Kind,out var original))
            {
                building=Copy(original);
                return true;
            }
            building=null;
            return false;
        }

        internal void Reserve(List<CityBuilding> plots)
        {
            plots.AddRange(civic.Values);
            if(Council!=null)plots.Add(Council);
        }

        // Each edition owns its building objects and construction state.
        internal static CityBuilding Copy(CityBuilding b)=>new CityBuilding
        {
            Kind=b.Kind,Centre=b.Centre,Axis=b.Axis,Width=b.Width,Depth=b.Depth,
            Storeys=b.Storeys,Footprint=(CityPoint[])b.Footprint.Clone(),RuralEra=b.RuralEra
        };

        // The original radial approaches can be widened in place. Leave
        // their eventual shoulders clear. The circular paths will retire.
        internal static bool Clear(CityStreetGraph graph,CityPoint p,CityPoint[] corners)
        {
            foreach(int id in graph.EdgesNear(p,p,64))
            {
                var e=graph.Edges[id];
                if(!e.Alive || e.Class!=StreetClass.Trunk)continue;
                double half=CityStreetGraph.HalfWidth(StreetClass.Arterial);
                if(CityGeometry.TouchesParcel(graph.PA(e),graph.PB(e),half+.35,corners))return false;
            }
            return true;
        }
    }

    public sealed partial class CityLayout
    {
        // Keep the cadastral order independent of the purchase order. A
        // school built later must not claim the already built town hall.
        static readonly CityFacility[] foundingPlots={
            new(CityBuildingKind.TownCentre),new(CityBuildingKind.FarmGranary),
            new(CityBuildingKind.TimberYard),new(CityBuildingKind.TradeMarket),
            new(CityBuildingKind.Watchtower,localLot:5),new(CityBuildingKind.Academy),
            new(CityBuildingKind.Barracks),new(CityBuildingKind.ArcheryRange),
            new(CityBuildingKind.StableFactory),new(CityBuildingKind.SiegeFoundry),new(CityBuildingKind.Airbase)
        };

        internal static void SurveyOrigins(CityGrowth city)
        {
            if(city.Site.FoundingSizes==null || city.Contracts!=null || city.Site.UnwalledVillage ||
                city.Stockade==null || city.Origins!=null)return;
#if UNITY_EDITOR
            // The archived pre-rail streets predate civic deeds. A fresh
            // charter would reserve lots on a different set of roads, then
            // leave them behind when ReadBeforeRail restores the old map.
            if(city.Site.ArchivedRailPlot.HasValue)return;
#endif
            var old=sizes;
            try
            {
                sizes=city.Site.FoundingSizes;
                var initial=new CityLayout();
                Tribe(city,initial);
                foreach(var lot in initial.Lots)
                    lot.Buildings.RemoveAll(b=>OnRoad(city.Graph,b.Footprint) ||
                        b.Kind==CityBuildingKind.Longhouse && !CityFoundations.Clear(city.Graph,b.Centre,b.Footprint) ||
                        !city.Site.HoldsParcel(b.Footprint));
                Resolve(city,initial);
                CityFacility.Place(city,initial,foundingPlots,true);
                city.Origins=new CityFoundations(city,initial);
            }
            finally{sizes=old;}
        }

        void RetainCivicSites(CityGrowth city)
        {
            var origin=city.Origins;
            if(origin==null)return;
            foreach(var lot in Lots)
                lot.Buildings.RemoveAll(b=>!(lot.Zone==CityZone.Palace && city.Chronicle.Seat is CityPoint at && at.Equals(b.Centre)) &&
                    origin.Plots.Occupies(b.Footprint));
            Lots.RemoveAll(l=>l.Zone==CityZone.Field && origin.Plots.Occupies(l.Outline));
            var hall=origin.Council;
            if(hall==null || OnRoad(city.Graph,hall.Footprint) || OnWall(city,hall.Footprint) ||
                !OnLand(city,hall.Centre,hall.Footprint))return;
            var court=Lots.Find(l=>l.Zone==CityZone.Tribe && l.Outline==city.Stockade);
            if(court==null)
            {
                court=new CityLot{Zone=CityZone.Old,Outline=new List<CityPoint>(hall.Footprint)};
                Lots.Add(court);
            }
            court.Buildings.Add(CityFoundations.Copy(hall));
        }
    }
}
