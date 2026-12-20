using System;
using System.Collections.Generic;
using UnityEngine;
using Orbis.Planet;

namespace Orbis.Flat
{
    // Immutable frontage of a published map. Retain no growth fields, texture
    // buffers or Unity objects after a district leaves the expensive near cache.
    internal sealed partial class CityStreetAccess
    {
        internal readonly struct Edge
        {
            internal readonly CityPoint A, B;
            internal readonly StreetClass Kind;
            internal readonly bool TipA, TipB, ClippedA, ClippedB;
            // The number of chords alone cannot describe the asymmetrical
            // cap of a through bend. Preserve the signed half angles exactly.
            readonly byte facetsA,facetsB,trimA,trimB;
            readonly double splitA,splitB;

            internal Edge(CityPoint a, CityPoint b, StreetClass kind, bool tipA, bool tipB,
                bool clippedA=false,bool clippedB=false,
                CityStreetPaving.Bend start=default,CityStreetPaving.Bend end=default)
            {
                A=a; B=b; Kind=kind; TipA=tipA; TipB=tipB; ClippedA=clippedA; ClippedB=clippedB;
                facetsA=(byte)start.Count; facetsB=(byte)end.Count;
                trimA=start.Trim; trimB=end.Trim;
                splitA=start.Split; splitB=end.Split;
            }
            internal CityStreetPaving.Bend StartCap=>new(facetsA,halfTurn:splitA,trim:trimA);
            internal CityStreetPaving.Bend EndCap=>new(facetsB,halfTurn:splitB,trim:trimB);
        }

        internal readonly struct Entry
        {
            internal readonly CityPoint Point, Out;
            internal readonly StreetClass Kind;
            internal Entry(CityPoint at, CityPoint outward, StreetClass kind)
            { Point=at; Out=outward; Kind=kind; }

            internal PlanetLocation World(TownSite site, double ahead=0)
            {
                var p=Point+Out*ahead;
                return site.Offset(new Vector2((float)p.X,(float)p.Y));
            }
        }

        internal readonly int Era;
        // The cadastral age of an unwalled village stays at 0/1 so later
        // fashions never evict a farmhouse. Its funded access road can be
        // surfaced using the technology of the town that paid for it.
        readonly int ruralRoadPeriod;
        internal readonly bool OpenVillage;
        internal int RoadEra=>Math.Max(Era,ruralRoadPeriod);
        internal readonly CityPoint? Station;
        internal readonly CityRailTerminal Railway;
        // Retain a compact survey when the far-map cache sheds the 3D lots.
        internal readonly int Structures, SitesInProgress;
        internal readonly double BuildingFootprint;
        internal readonly List<Entry> Ends = new();
        internal readonly CityParcelIndex Parcels=new();
        internal readonly CityParcelIndex Curtains;
        internal double ObstacleRadius=>Math.Max(Math.Max(Parcels.Radius,Curtains?.Radius??0),Crops?.Radius+CityLayout.FieldVerge??0);
        readonly List<Edge> roads = new();
        readonly Dictionary<int,(CityPoint tip,CityPoint start,CityPoint end)> reservedOutlets;
        readonly HashSet<int> connectingLanes;
        readonly List<Entry> gates = new();
        internal readonly bool StoneGates;
        internal readonly bool MeasuredGates;
        internal bool HasStreets => roads.Count>0;
        internal readonly double Reach;

        internal readonly bool Pioneer;
        internal readonly int PioneerRevision;
        internal static int FrontierRevision(TownSettlement t) =>
            (t.Completed<<8) | (t.UrbanExpansionTier<<4) | (t.IsModernMetropolis?8:0) |
            (t.InnerWallCleared?4:0) | (t.MiddleWallCleared?2:0) | (t.FortificationsStarted?1:0);

        // Only the initial builders still use the camp survey. As soon as the first
        // cottage is complete both views use the published layout below.
        internal CityStreetAccess(TownSettlement town)
        {
            Pioneer=true;
            PioneerRevision=FrontierRevision(town);
            for(int i=0;i<town.MaterializedLotCount;i++)
            {
                var lot=town.Lots[i];
                var p=new CityPoint(lot.Position.x,lot.Position.y);
                Parcels.Add(CityGeometry.Quad(p,new CityPoint(1,0),2.2,1.9));
            }
            var openings = town.UrbanExpansionTier>0
                ? town.ExpansionRings[town.UrbanExpansionTier-1].Layout : town.FortificationLayout;
            foreach(var street in town.ActiveCrowdStreets())
            {
                if (!town.PioneerStreetVisible(street) || street.Use==TownDistrict.CropSoil) continue;
                var points=street.Points;
                for (int i=1;i<points.Length;i++)
                {
                    var a=new CityPoint(points[i-1].x,points[i-1].y);
                    var b=new CityPoint(points[i].x,points[i].y);
                    if (CityPoint.Distance(a,b)<.01)continue;
                    roads.Add(new Edge(a,b,StreetClass.Street,i==1,i==points.Length-1));
                    Reach=Math.Max(Reach,Math.Max(a.Length,b.Length));
                }
            }
            for (int side=0;side<TownFortifications.Sides;side++)
            {
                if(town.UrbanExpansionTier>0 && !town.ExpansionRings[town.UrbanExpansionTier-1].SectionDry(
                    TownFortifications.GateSection(side)))continue;
                var gate=openings.Sections[TownFortifications.GateSection(side)];
                var at=new CityPoint(gate.Center.x,gate.Center.y);
                if (Nearest(at,true,out var end) && CityPoint.Distance(at,end.Point)<.25)
                    gates.Add(new Entry(at,new CityPoint(-gate.Inward.x,-gate.Inward.y),StreetClass.Street));
            }
        }

        internal CityStreetAccess(CityGrowth city,CityLayout layout,double extent)
        {
            Era=city.Era;
            OpenVillage=city.Site.UnwalledVillage && city.Walls.Count==0;
            if(OpenVillage)ruralRoadPeriod=city.Site.RuralTechnology;
            CaptureTwinKeys(city);
            ReserveFields(layout);
            Station=city.Station;
            Railway=city.PassengerTerminal;
            var g=city.Graph;
            widths=new double[(int)StreetClass.Expressway];
            for(int i=0;i<widths.Length;i++)widths[i]=g.PavedHalfWidth((StreetClass)i);
            var spans=new HashSet<int>();
            var connectors=CityStreetInk.ConnectingLanes(g);
            foreach(var bridge in layout.Bridges) spans.Add(bridge.Edge);
            foreach (var e in g.Edges)
            {
                if (!e.Alive || e.Class==StreetClass.Rail) continue;
                if (e.Bridge)
                {
                    if(spans.Contains(e.Id))
                        Crossings.Add(new Edge(g.PA(e),g.PB(e),e.Class,false,false));
                    continue;
                }
                var a=g.PA(e); var b=g.PB(e);
                // A trunk may continue off this sheet. Connect on the visible
                // side of the paper edge, even when the far tile is unloaded.
                double t0=0,t1=1;
                bool Crop(double p,double q)
                {
                    double d=q-p, h=Math.Max(1,extent-3);
                    if(Math.Abs(d)<1e-8)return Math.Abs(p)<=h;
                    double l=(-h-p)/d,r=(h-p)/d;
                    t0=Math.Max(t0,Math.Min(l,r));
                    t1=Math.Min(t1,Math.Max(l,r));
                    return t0<t1;
                }
                if(!Crop(a.X,b.X) || !Crop(a.Y,b.Y))continue;
                var from=CityPoint.Lerp(a,b,t0);
                var to=CityPoint.Lerp(a,b,t1);
                bool shaped=Era>=2 && e.Class!=StreetClass.Expressway;
                double width=shaped?widths[(int)e.Class]:0;
                var start=shaped && t0==0 ? CityStreetPaving.InspectBend(g,e,false,width):default;
                var end=shaped && t1==1 ? CityStreetPaving.InspectBend(g,e,true,width):default;
                if(connectors?.Contains(e.Id)==true)(connectingLanes??=new HashSet<int>()).Add(roads.Count);
                if(layout.OutletSegment(e.Id,from,to,out var outlet,out var first,out var last))
                    (reservedOutlets??=new Dictionary<int,(CityPoint,CityPoint,CityPoint)>())[roads.Count]=(outlet,first,last);
                roads.Add(new Edge(from,to,e.Class,t0>0 || g.Degree(e.A)==1,t1<1 || g.Degree(e.B)==1,t0>0,t1<1,start,end));
                Reach=Math.Max(Reach,Math.Max(from.Length,to.Length));
            }
            // Join only real outgoing streets. Degree-two corners and facade
            // outlines are never used as free-standing road ends.
            foreach(var e in roads)
            {
                if(e.Kind==StreetClass.Expressway || RoadEra<4 && e.Kind!=StreetClass.Trunk)continue;
                if(e.TipA)Ends.Add(new Entry(e.A,(e.A-e.B).Normalized,e.Kind));
                if(e.TipB)Ends.Add(new Entry(e.B,(e.B-e.A).Normalized,e.Kind));
            }
            foreach(var gate in layout.PreservedGates)Parcels.Add(gate.Shape);
            foreach(var lot in layout.Lots)
                foreach(var b in lot.Buildings)
                {
                    if (b.Kind==CityBuildingKind.FishingBoat) continue;
                    Parcels.Add(b.Footprint);
                    if (b.Construction>0 || b.Facility?.Construction>0) { SitesInProgress++; continue; }
                    Structures++;
                    if(b.Footprint!=null) BuildingFootprint+=Math.Abs(CityGeometry.SignedArea(b.Footprint));
                }
            if(layout.CountryPost!=null)Parcels.Add(layout.CountryPost.Footprint);
            SurveyDepots(layout);
            // Both a timber stockade and a stone curtain must accept regional
            // roads at a measured threshold. A dry approach can belong to the
            // same graph edge as a bridge: the whole edge was excluded above
            // so a carriageway could not be joined in the middle of the water.
            if(Era>3 || city.Walls.Count==0)return;
            Curtains=new CityParcelIndex();
            var entrances=CityStreetWallPlan.RoadFrontage(city,Curtains);
            foreach(var gate in entrances)
            {
                if(gate.WaterGate)continue;
                double best=double.MaxValue;
                Entry found=default;
                foreach(int id in g.EdgesNear(gate.Centre,gate.Centre,2))
                {
                    var edge=g.Edges[id];
                    if(edge.Class>=StreetClass.Expressway || edge.Bridge && !spans.Contains(id))continue;
                    var a=g.PA(edge);var b=g.PB(edge);
                    double d=CityGeometry.SegmentDistance(gate.Centre,a,b,out var t);
                    if(d>1.35)continue;
                    var point=CityPoint.Lerp(a,b,t);
                    if(Math.Max(Math.Abs(point.X),Math.Abs(point.Y))>extent-3 ||
                        city.Site.Terrain?.IsWater(point.X,point.Y)==true)continue;
                    double facing=Math.Abs(CityPoint.Dot((b-a).Normalized,gate.Outside));
                    double score=d+(1-facing)*.9+(edge.Class==StreetClass.Lane?.36:0);
                    if(score>=best)continue;
                    found=new Entry(point,gate.Outside,edge.Class);
                    best=score;
                }
                if(best<double.MaxValue)gates.Add(found);
            }
            if(gates.Count>0)
            {
                MeasuredGates=true;
                StoneGates=Era>=2;
                return;
            }
            // A planned entrance which has not yet acquired a through street
            // can still receive a narrow trade path. Its real mouth remains
            // authoritative even if the nearest stop is on the inner ring.
            foreach(var gate in entrances)
                if(!gate.WaterGate && Nearest(gate.Centre,true,out var found,12) && CityPoint.Distance(gate.Centre,found.Point)<12)
                    gates.Add(new Entry(gate.Centre,gate.Outside,found.Kind));
        }

        bool Nearest(CityPoint target,bool exact,out Entry found, double range=double.PositiveInfinity)
        {
            double best=double.PositiveInfinity;
            found=default;
            foreach(var r in roads)
            {
                double limit=Math.Min(range,best+6);
                if (target.X < Math.Min(r.A.X,r.B.X)-limit || target.X > Math.Max(r.A.X,r.B.X)+limit ||
                    target.Y < Math.Min(r.A.Y,r.B.Y)-limit || target.Y > Math.Max(r.A.Y,r.B.Y)+limit) continue;
                double distance=CityGeometry.SegmentDistance(target,r.A,r.B,out double t);
                if(distance>best+6) continue;
                var p=CityPoint.Lerp(r.A,r.B,t);
                var axis=(r.B-r.A).Normalized;
                var dir=(target-p).Normalized;
                bool tip=t<.001 && r.TipA || t>.999 && r.TipB;
                var tangent=tip ? axis*(t<.5?-1:1) : axis.Perp*Math.Sign(CityPoint.Dot(axis.Perp,dir));
                double facing=CityPoint.Dot(dir,tangent);
                double score=distance;
                if(!exact)
                {
                    // Select the approach in the facing half of the settlement.
                    if(CityPoint.Dot(p,target)<0)continue;
                    if(r.Kind==StreetClass.Lane) score+=6;
                    if(tip && facing>.6)score-=4;
                    if(facing<.15)score+=3;
                }
                if(score>=best)continue;
                best=score;
                found=new Entry(p,facing>.3?tangent:dir,r.Kind);
            }
            return !double.IsPositiveInfinity(best);
        }

        internal bool EmptyApron(TownSite site, Entry from, PlanetLocation end)
        {
            var q=site.LocalMetres(end);
            var to=new CityPoint(q.x,q.y);
            if (Parcels.Blocked(from.Point,to,1.8)) return false;
            foreach(var road in roads)
                if(CityGeometry.Intersect(from.Point,to,road.A,road.B,out double t,out _) && t>.015 && t<.985)return false;
            return true;
        }

        // Temporary approach while the shared route to the depot is being
        // calculated. Also serves new camps without a depot. Streets have already
        // been drawn by the city and the regional builder stops at the mouth.
        internal TownMapRoad.Leg[] Inward(TownSite site, PlanetLocation mouth)
        {
            var q=site.LocalMetres(mouth);
            var cursor=new CityPoint(q.x,q.y);
            var result=new List<TownMapRoad.Leg>(3);
            double length=0, remaining=Math.Min(42,cursor.Length);
            for (int turn=0;turn<3 && remaining>.25;turn++)
            {
                double best=.005;
                CityPoint next=cursor;
                void Consider(CityPoint p)
                {
                    var d=p-cursor;
                    double span=d.Length;
                    if(span<.10) return;
                    var end=cursor+d*(Math.Min(span,remaining)/span);
                    double gain=(cursor.Length-end.Length)/Math.Min(span,remaining);
                    if(gain<=best) return;
                    best=gain;next=end;
                }
                foreach(var road in roads)
                {
                    if (road.Kind==StreetClass.Expressway ||
                        CityGeometry.SegmentDistance(cursor,road.A,road.B,out _)>.01) continue;
                    Consider(road.A); Consider(road.B);
                }
                if (best<=.005) break;
                var finish=site.Offset(new Vector2((float)next.X,(float)next.Y));
                var step=new TownMapRoad.Leg(mouth,finish,length);
                if(step.Angle<=1e-10)break;
                result.Add(step);
                length=step.End;
                remaining-=CityPoint.Distance(cursor,next);
                cursor=next;
                mouth=finish;
            }
            return result.ToArray();
        }

        // Only actual gates or surveyed street points are admissible. A second choice is useful when
        // the nearest entrance is hidden behind a corner building or a harbour installation.
        internal void Approaches(TownSite site, PlanetLocation toward, List<PlanetLocation> options)
        {
            var q=site.LocalMetres(toward);
            var p=new CityPoint(q.x,q.y);
            var choices=new List<(double score, CityPoint at)>();
            if(gates.Count>0)
            {
                foreach (var gate in gates)
                    choices.Add((CityPoint.Distance(gate.Point,p),gate.Point));
            }
            else
            {
                foreach (var edge in roads)
                {
                    if(edge.Kind==StreetClass.Expressway) continue;
                    double d=CityGeometry.SegmentDistance(p,edge.A,edge.B,out var t);
                    var at=CityPoint.Lerp(edge.A,edge.B,t);
                    if(CityPoint.Dot(at,p)<-.1 || at.Length<1) continue;
                    choices.Add((d+(edge.Kind==StreetClass.Lane?6:0),at));
                    if(t>.05) choices.Add((CityPoint.Distance(edge.A,p)+2,edge.A));
                    if(t<.95) choices.Add((CityPoint.Distance(edge.B,p)+2,edge.B));
                }
            }
            choices.Sort((a,b)=>a.score.CompareTo(b.score));
            foreach (var candidate in choices)
            {
                if (options.Count>=12) break;
                var at=candidate.at;
                if(at.Length<1)continue;
                var point=site.Offset(new Vector2((float)at.X,(float)at.Y));
                bool duplicate=false;
                foreach(var old in options)
                    if(TownRoadNetwork.Separation(old,point)<site.Scale*1.5) {duplicate=true;break;}
                if(!duplicate) options.Add(point);
            }
        }

        internal bool Join(TownSite site,PlanetLocation toward,out Entry found, double range=double.PositiveInfinity)
        {
            var q=site.LocalMetres(toward);
            var target=new CityPoint(q.x,q.y);
            if(gates.Count==0)return Nearest(target,false,out found,range);
            double best=double.PositiveInfinity;
            found=default;
            foreach(var gate in gates)
            {
                double d=CityPoint.Distance(gate.Point,target);
                if(d<best){best=d;found=gate;}
            }
            return true;
        }
    }
}
