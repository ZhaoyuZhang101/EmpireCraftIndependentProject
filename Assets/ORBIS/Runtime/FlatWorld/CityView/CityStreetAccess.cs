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
        readonly Dictionary<int,CityLayout.OutletRun> reservedOutlets;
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
                if(layout.PrintedOutlet(e.Id,from,to,out var run))
                    (reservedOutlets??=new Dictionary<int,CityLayout.OutletRun>())[roads.Count]=run;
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
            var terrain=city.Site.Terrain;
            var physical=(terrain as ICityRoadSurvey)?.StreetGround;
            bool Dry(CityPoint p) =>
                (terrain==null || !terrain.IsWater(p.X,p.Y) && !terrain.IsSteep(p.X,p.Y)) &&
                (physical==null || ReferenceEquals(terrain,physical) ||
                    !physical.IsWater(p.X,p.Y) && !physical.IsSteep(p.X,p.Y));
            foreach(var gate in entrances)
            {
                if(gate.WaterGate)continue;
                // Projecting the centre onto a road can pick a parallel street
                // behind the wall or land between two real carriageways.
                var half=gate.Along*(gate.Width*.5);
                int first=gates.Count;
                Entry tip=default;
                double nearest=double.PositiveInfinity;
                foreach(int id in g.EdgesNear(gate.Centre-half,gate.Centre+half,1.35))
                {
                    var edge=g.Edges[id];
                    if(edge.Class>=StreetClass.Expressway || edge.Bridge && !spans.Contains(id))continue;
                    var a=g.PA(edge);var b=g.PB(edge);
                    double da=CityPoint.Dot(a-gate.Centre,gate.Outside);
                    double db=CityPoint.Dot(b-gate.Centre,gate.Outside);
                    if(da>db){(a,b)=(b,a);(da,db)=(db,da);}
                    // At a junction on the chord only the inner arm counts.
                    if(da>=-1e-6)continue;
                    bool recessed=db< -1e-6;
                    if(recessed && (edge.Bridge || first!=gates.Count || (b-gate.Centre).Length>1.35 ||
                        CityPoint.Dot((b-a).Normalized,gate.Outside)<.95))continue;
                    var point=recessed?b:CityPoint.Lerp(a,b,Math.Min(1,da/(da-db)));
                    var sill=recessed?point-gate.Outside*db:point;
                    double width=Math.Min(2.92,widths[(int)edge.Class]);
                    if(Math.Abs(CityPoint.Dot(point-gate.Centre,gate.Along))+width>gate.Width*.5+1e-6 ||
                        Math.Max(Math.Abs(sill.X),Math.Abs(sill.Y))>extent-3 || !Dry(point) ||
                        Curtains.Blocked(point,sill,width) || BlocksApproach(point,sill,width))continue;
                    var entry=new Entry(point,gate.Outside,edge.Class);
                    if(recessed)
                    {
                        // A dry trunk can stop just inside the sill, including
                        // at an abutment. Keep its actual end as a last choice.
                        double d=(point-gate.Centre).Length;
                        if(d<nearest && Dry(sill) && Dry((point+sill)*.5)){tip=entry;nearest=d;}
                        continue;
                    }
                    int k=first;
                    while(k<gates.Count && (gates[k].Point-point).Length>CityStreetGraph.NodeEps)k++;
                    if(k==gates.Count)gates.Add(entry);
                    else if(widths[(int)gates[k].Kind]<widths[(int)edge.Class])gates[k]=entry;
                }
                if(first==gates.Count && (!double.IsInfinity(nearest) ||
                    RecessedTrunk(gate,city,extent,Dry,out tip)))gates.Add(tip);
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

        // A radial trunk can stop a few metres inside a finished outer gate.
        // The old street end, the centre of the opening and its outward axis
        // must agree. Never use a clipped line or a nearby parallel street.
        bool RecessedTrunk(CityStreetWallPlan.Portal gate,CityGrowth city,
            double extent,Func<CityPoint,bool> dry,out Entry entry)
        {
            entry=default;
            var district=city.Site.District;
            double width=HalfWidth(StreetClass.Trunk);
            if(district==null || Era<2 || gate.WaterGate || width>gate.Width*.5 ||
                Math.Max(Math.Abs(gate.Centre.X),Math.Abs(gate.Centre.Y))>extent-3)return false;
            foreach(var end in Ends)
            {
                if(end.Kind!=StreetClass.Trunk)continue;
                var delta=gate.Centre-end.Point;
                double run=CityPoint.Dot(delta,gate.Outside);
                if(run<=1.35 || run>8 || Math.Abs(CityPoint.Dot(delta,gate.Along))>CityStreetGraph.NodeEps ||
                    (delta-end.Out*run).Length>CityStreetGraph.NodeEps)continue;
                // The entire missing section must fit on the same district deed.
                var mid=(end.Point+gate.Centre)*.5;
                if(!district.ContainsDisc(mid.X,mid.Y,width+delta.Length*.5))continue;
                int node=city.Graph.FindNode(end.Point,CityStreetGraph.NodeEps);
                if(node<0 || city.Graph.Degree(node)!=1 || Curtains.Blocked(end.Point,gate.Centre,width) ||
                    BlocksApproach(end.Point,gate.Centre,width))continue;
                var side=gate.Along*width;
                int steps=(int)Math.Ceiling(run);
                bool clear=true;
                for(int i=0;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(end.Point,gate.Centre,(double)i/steps);
                    if(!dry(p) || !dry(p-side) || !dry(p+side)){clear=false;break;}
                }
                if(!clear)continue;
                entry=new Entry(end.Point,gate.Outside,end.Kind);
                return true;
            }
            return false;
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
            bool measured=MeasuredDoor(site,mouth,out var gate);
            if(measured)cursor=gate.Point;
            var previous=cursor;
            double length=0, remaining=Math.Min(42,cursor.Length);
            for (int turn=0;turn<3 && remaining>.25;turn++)
            {
                // A bent curtain may face away from the radius of the map.
                // Take the inward arm first, even when its far end is slightly
                // farther from the centre. Do not double back through the door.
                bool entering=measured && turn==0;
                double best=entering?0:.005;
                CityPoint next=cursor;
                void Consider(CityPoint p)
                {
                    var d=p-cursor;
                    double span=d.Length;
                    if(span<(entering?.001:.10) || measured && turn>0 &&
                        CityGeometry.SegmentDistance(previous,cursor,p,out _)<=.001)return;
                    var end=cursor+d*(Math.Min(span,remaining)/span);
                    double gain=entering ? -CityPoint.Dot(d,gate.Out)/span :
                        (cursor.Length-end.Length)/Math.Min(span,remaining);
                    if(gain<=best) return;
                    best=gain;next=end;
                }
                void Follow(Edge road)
                {
                    if(road.Kind==StreetClass.Expressway || entering && road.Kind!=gate.Kind ||
                        CityGeometry.SegmentDistance(cursor,road.A,road.B,out _)>.01)return;
                    Consider(road.A); Consider(road.B);
                }
                foreach(var road in roads)Follow(road);
                // A dry threshold can share an edge with a surveyed deck.
                // Bridges have their own list and never become ordinary tips.
                if(entering)foreach(var bridge in Crossings)Follow(bridge);
                if(next.Equals(cursor))break;

                // An older road can predate a second curtain or a parcel.
                // Stop the temporary trip on the last clear part of the road.
                bool Blocked(CityPoint p)=>Curtains.Blocked(cursor,p,1) || BlocksApproach(cursor,p,1);
                bool clipped=measured && Blocked(next);
                if(clipped)
                {
                    double lo=0,hi=1;
                    for(int i=0;i<10;i++)
                    {
                        double mid=(lo+hi)*.5;
                        if(Blocked(CityPoint.Lerp(cursor,next,mid)))hi=mid;
                        else lo=mid;
                    }
                    if(lo==0)break;
                    next=CityPoint.Lerp(cursor,next,lo);
                }
                var finish=site.Offset(new Vector2((float)next.X,(float)next.Y));
                var step=new TownMapRoad.Leg(mouth,finish,length);
                if(step.Angle<=1e-10)break;
                result.Add(step);
                if(clipped)break;
                length=step.End;
                remaining-=CityPoint.Distance(cursor,next);
                previous=cursor;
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
