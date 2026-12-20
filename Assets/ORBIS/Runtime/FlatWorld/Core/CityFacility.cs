using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Captured on the campaign thread. Placement, street-map painting and the panorama share this record.
    public sealed class CityFacility
    {
        public readonly CityBuildingKind Kind;
        public readonly int Tier, Construction, Workers;
        public readonly string Name;
        public readonly CityPoint? Survey;
        public readonly CityPoint Axis;
        public readonly long WorkId;
        public readonly int LocalLot;
        public CityFacility(CityBuildingKind kind, int tier = 1, int construction = 0, string name = null,
            CityPoint? survey = null, CityPoint axis = default, int workers = 0, long workId = 0, int localLot = -1)
        {
            Kind = kind; Tier = tier; Construction = construction; Survey = survey;
            Axis = axis.Length < .01 ? new CityPoint(1, 0) : axis.Normalized;
            Name = name ?? Label(kind, tier); Workers = workers; WorkId=workId; LocalLot=localLot;
        }

        public static string Label(CityBuildingKind kind, int tier) => kind switch
        {
            CityBuildingKind.House => "民居", CityBuildingKind.Watchtower => "望楼",
            CityBuildingKind.Barracks => "兵营", CityBuildingKind.ArcheryRange => tier >= 7 ? "支援武器营" : "射箭场",
            CityBuildingKind.StableFactory => tier >= 8 ? "装甲工厂" : "马厩", CityBuildingKind.SiegeFoundry => tier >= 6 ? "火炮铸造厂" : "攻城器械坊",
            CityBuildingKind.NavalDockyard => "海军船坞", CityBuildingKind.Airbase => "军用机场", CityBuildingKind.TownCentre => "市镇中心",
            CityBuildingKind.FarmGranary => "粮仓与农田", CityBuildingKind.TradeMarket => "集市", CityBuildingKind.TimberYard => "木工作坊",
            CityBuildingKind.Academy => "书院", CityBuildingKind.Quarry => "采石场", CityBuildingKind.GoldMine => "金矿",
            CityBuildingKind.IronMine => "铁矿", CityBuildingKind.FishingDock => "渔港", CityBuildingKind.FishingBoat => "渔船", _ => ""
        };

        public static (double width, double depth) Size(CityBuildingKind kind) => kind switch
        {
            CityBuildingKind.House => (14, 11), CityBuildingKind.Watchtower => (9, 9),
            CityBuildingKind.Barracks => (34, 27), CityBuildingKind.ArcheryRange => (30, 23),
            CityBuildingKind.StableFactory => (34, 24), CityBuildingKind.SiegeFoundry => (29, 25),
            CityBuildingKind.NavalDockyard => (42, 30), CityBuildingKind.Airbase => (68, 35),
            CityBuildingKind.FarmGranary => (37, 29), CityBuildingKind.FishingDock => (24, 18),
            CityBuildingKind.FishingBoat => (9, 4), CityBuildingKind.Academy => (32, 26),
            CityBuildingKind.TownCentre => (34, 28), _ => (26, 22)
        };

        // Moving boats are kept on their actual surveyed course, including beyond the bounds of the urban grid.
        public static bool Waterfront(CityBuildingKind kind) => kind == CityBuildingKind.NavalDockyard ||
            kind == CityBuildingKind.FishingDock || kind == CityBuildingKind.FishingBoat;

        public static void Place(CityGrowth city, CityLayout layout, CityFacility[] facilities,bool founding=false)
        {
            if (facilities == null || facilities.Length == 0) return;
            var reserved = new List<CityBuilding>();
            city.Origins?.Reserve(reserved);
            // A school, mine or armed-services building may not evict a paid home.
            if (city.Frontages != null) reserved.AddRange(city.Frontages);
            if(city.Site.Style!=MetropolitanStyle.Auto || city.Origins!=null && city.Era>=2)
                foreach(var block in layout.Lots)
                    if(block.Zone==CityZone.Palace)reserved.AddRange(block.Buildings);
            int fixedLots=reserved.Count;
            // The charter uses the first district's limit in every replay.
            // Keep one survey cell inside its rim for the corner samples.
            double charterLimit=founding && city.Site.District!=null?
                Math.Max(0,city.Site.District.RadiusAt(0)-10):double.PositiveInfinity;
            var lots = new Dictionary<CityBuildingKind, CityBuilding>();
            CityParcelIndex occupied=null;
            // Allocate each municipal plot even if its building is still on the drawing board.
            // Starting a different project cannot evict an earlier establishment.
            for (var kind = CityBuildingKind.Barracks; kind <= CityBuildingKind.Academy; kind++)
            {
                if (Waterfront(kind) || city.Origins?.Has(kind)==true) continue;
                if (city.Contracts != null && !Array.Exists(facilities, p => p.Kind == kind && !p.Survey.HasValue)) continue;
                int index = (int)kind - (int)CityBuildingKind.Barracks;
                double angle = index * 2.399963 + (city.Site.Seed % 29) * .04;
                double radius = kind == CityBuildingKind.TownCentre ? 38 : 74 + 13 * (index % 4);
                var at = city.Site.Centre + CityPoint.FromAngle(angle, radius);
                var plot = Find(kind, at, CityPoint.FromAngle(angle + Math.PI * .5), false);
                if (plot == null && city.Contracts != null)
                {
                    // A landlocked courtyard or an island may fit a compact institution.
                    // Align the smaller compound to a vacant street instead of erasing houses.
                    foreach (var scale in new[]{.8,.6,.48})
                    {
                        var size = Size(kind);
                        foreach (var edge in city.Graph.Edges)
                        {
                            if(!edge.Alive) continue;
                            var a=city.Graph.PA(edge); var b=city.Graph.PB(edge);
                            var axis=(b-a).Normalized;
                            foreach(var hand in new[]{1,-1})
                            {
                                var p=CityPoint.Lerp(a,b,.5)+axis.Perp*(hand*(city.Graph.PavedHalfWidth(edge.Class)+size.depth*.5*scale+1));
                                plot=Find(kind,p,axis*hand,false,scale);
                                if (plot!=null) break;
                            }
                            if (plot!=null) break;
                        }
                        if (plot!=null) break;
                    }
                }
                if (plot == null) continue;
                reserved.Add(plot); lots.Add(kind, plot);
            }
            if(founding && (!lots.ContainsKey(CityBuildingKind.TownCentre) ||
                !lots.ContainsKey(CityBuildingKind.FarmGranary) || !lots.ContainsKey(CityBuildingKind.TimberYard) ||
                !lots.ContainsKey(CityBuildingKind.TradeMarket) || !lots.ContainsKey(CityBuildingKind.Academy)))
            {
                // A constricted shore cannot reserve an airfield and parade
                // grounds before its first town hall. Repack the *unissued*
                // survey in civic order, facing the usable edges of the site.
                reserved.RemoveRange(fixedLots,reserved.Count-fixedLots);
                lots.Clear();
                foreach(var grant in facilities)
                {
                    var kind=grant.Kind;
                    if(kind==CityBuildingKind.Watchtower)continue;
                    var plot=Compact(kind);
                    if(plot==null)continue;
                    reserved.Add(plot);
                    lots.Add(kind,plot);
                }
            }
            foreach (var facility in facilities)
            {
                CityBuilding plot;
                if(city.Origins!=null && city.Origins.Lookup(facility,out plot))
                {
                    // Do not find a second address for the same paid deed.
                    // Terrain edits can invalidate the plot until restored.
                    if(CityLayout.OnRoad(city.Graph,plot.Footprint) || CityLayout.OnWall(city,plot.Footprint) ||
                        !CityLayout.OnLand(city,plot.Centre,plot.Footprint) || !city.Site.HoldsParcel(plot.Footprint))continue;
                }
                else if(facility.LocalLot>=0 && facility.Kind is CityBuildingKind.House or CityBuildingKind.Watchtower)
                {
                    // Auxiliary homes and towers insert into vacant ground.
                    // A later permit cannot clear the neighbouring household.
                    if(occupied==null)
                    {
                        occupied=new CityParcelIndex();
                        foreach(var existing in layout.Lots)
                            foreach(var roof in existing.Buildings)occupied.Add(roof.Footprint);
                    }
                    double angle=facility.LocalLot*2.399963+(city.Site.Seed%29)*.04;
                    var at=city.Site.Centre+CityPoint.FromAngle(angle,facility.Kind==CityBuildingKind.House?96:131);
                    plot=Find(facility.Kind,at,CityPoint.FromAngle(angle+Math.PI*.5),false,vacant:true);
                    if(plot==null)continue;
                    reserved.Add(plot);
                }
                else if (facility.Survey.HasValue)
                {
                    plot = Find(facility.Kind, facility.Survey.Value, facility.Axis, true);
                    if (plot == null) continue;
                    reserved.Add(plot);
                }
                else if (!lots.TryGetValue(facility.Kind, out plot) || plot.Facility != null) continue;
                plot.Facility = facility;
                layout.Facilities.Add(plot);
            }
            if (layout.Facilities.Count == 0) return;
            foreach (var lot in layout.Lots)
                lot.Buildings.RemoveAll(b =>
                {
                    foreach (var landmark in layout.Facilities)
                        if (Math.Abs(b.Centre.X - landmark.Centre.X) <= b.Width + b.Depth + landmark.Width &&
                            Math.Abs(b.Centre.Y - landmark.Centre.Y) <= b.Width + b.Depth + landmark.Width &&
                            CityGeometry.ConvexOverlap(b.Footprint, landmark.Footprint)) return true;
                    return false;
                });
            foreach (var plot in layout.Facilities)
            {
                var lot = new CityLot { Outline = new List<CityPoint>(plot.Footprint), Zone = CityZone.Old };
                lot.Buildings.Add(plot); layout.Lots.Add(lot);
            }

            CityBuilding Compact(CityBuildingKind kind)
            {
                var size=Size(kind);
                foreach(double scale in new[]{.8,.65,.54,.48})
                {
                    double w=size.width*scale,d=size.depth*scale;
                    foreach(var edge in city.Graph.Edges)
                    {
                        if(!edge.Alive || edge.Bridge)continue;
                        var a=city.Graph.PA(edge);var b=city.Graph.PB(edge);
                        double length=(b-a).Length;
                        if(length<1)continue;
                        var along=(b-a).Normalized;
                        double setback=(edge.Class==StreetClass.Trunk?11.5:city.Graph.PavedHalfWidth(edge.Class))+d*.5+1;
                        int slices=Math.Max(1,(int)Math.Ceiling(length/Math.Max(4,w*.4)));
                        for(int i=0;i<slices;i++)
                        for(int hand=-1;hand<=1;hand+=2)
                        {
                            var p=CityPoint.Lerp(a,b,(i+.5)/slices)+along.Perp*(hand*setback);
                            var candidate=Find(kind,p,along*hand,false,scale,exact:true);
                            if(candidate!=null)return candidate;
                        }
                    }
                }
                return null;
            }

            CityBuilding Find(CityBuildingKind kind, CityPoint at, CityPoint axis, bool surveyed, double scale = 1,bool vacant=false,bool exact=false)
            {
                var (w, d) = Size(kind);
                w *= scale; d *= scale;
                bool marine = Waterfront(kind);
                for (int ring = 0; ring <= (exact ? 0 : scale < 1 ? 1 : surveyed ? 9 : 30); ring++)
                {
                    int samples = ring == 0 ? 1 : Math.Min(96, 8 * ring);
                    for (int i = 0; i < samples; i++)
                    {
                        double radius = surveyed ? ring * 7 : ring < 8 ? ring * 11 : 88 + (ring - 8) * 28;
                        var point = at + CityPoint.FromAngle(i * 2 * Math.PI / samples, radius);
                        // A dock may span the shoreline. Its survey supplies the real dry berth and water bearing.
                        // Ordinary plots must fit wholly on buildable ground and clear all roads and walls.
                        var quad = CityGeometry.Quad(point, axis, w * .5 + .5, d * .5 + .5);
                        if(founding && !double.IsInfinity(charterLimit))
                        {
                            bool beyond=false;
                            foreach(var p in quad)
                                if((p-city.Site.Centre).Length>charterLimit){beyond=true;break;}
                            if(beyond)continue;
                        }
                        // Real resource sites can be outside the local street
                        // sheet. The district still owns their whole plot.
                        if(kind!=CityBuildingKind.FishingBoat && !city.Site.HoldsParcel(quad))continue;
                        bool outside = city.Field.Index(point) < 0;
                        if (outside && !surveyed) continue;
                        if (!outside && (CityLayout.OnRoad(city.Graph, quad) || CityLayout.OnWall(city, quad) ||
                            CityLayout.ObstructsMonument(city,quad))) continue;
                        if (!outside && !marine)
                        {
                            if(!CityLayout.OnLand(city,point,quad)) continue;
                            bool blocked = false;
                            foreach (var corner in quad) if (city.Field.IsBlocked(corner)) { blocked = true; break; }
                            if (blocked) continue;
                        }
                        if(founding && !CityFoundations.Clear(city.Graph,point,quad))continue;
                        if(vacant && occupied.Occupies(quad))continue;
                        bool used = false;
                        foreach (var other in reserved)
                            if (CityPoint.Distance(point, other.Centre) < w + d + other.Width &&
                                CityGeometry.ConvexOverlap(quad, other.Footprint)) { used = true; break; }
                        if (!used)
                            return new CityBuilding { Kind = kind, Centre = point, Axis = axis, Width = w, Depth = d,
                                Storeys = 1, Footprint = quad };
                    }
                }
                return null;
            }
        }
    }
}
