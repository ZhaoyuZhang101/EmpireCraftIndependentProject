using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Orbis.Flat
{
    // An unfinished right of way carries no traffic. Only the published
    // street graph participates in route finding and freight access.
    public readonly struct CityUpgradeRoad
    {
        public readonly CityPoint A,B;
        public readonly StreetClass Kind;
        public readonly double HalfWidth;
        public readonly long UpgradeJob;
        public readonly int Progress;
        public readonly bool Bridge;
        // Formation reaches a junction before the last compaction pass.
        public readonly CityPoint GradedEnd;
        public float SteelFraction=>Kind!=StreetClass.Rail || Progress<67?0:(Progress-66)/33f;

        internal CityUpgradeRoad(CityPoint a,CityPoint b,StreetClass kind,double width,long job,int progress,bool bridge,double fraction)
        {
            A=a;B=b;Kind=kind;HalfWidth=width;UpgradeJob=job;Progress=progress;Bridge=bridge;
            GradedEnd=CityPoint.Lerp(a,b,fraction);
        }
    }

    public sealed partial class CityLayout
    {
        public IReadOnlyList<CityUpgradeRoad> UpgradeRoads {get;private set;}=Array.Empty<CityUpgradeRoad>();
        public const int OpenUpgradeRoads=10;
        public CityBuilding UpgradeStation {get;private set;}
        public CityRailTerminal UpgradeTerminal {get;private set;}
        public bool UpgradePlatform {get;private set;}
        UrbanSurvey? tenderFrom,tenderTo;
        public bool MatchesUpgrade(CityUpgradeSchedule order)=>
            order?.Pending==true && tenderFrom.HasValue && tenderTo.HasValue &&
            tenderFrom.Value.SamePlan(order.Built) && tenderTo.Value.SamePlan(order.Target);
        internal double UpgradeExtent {get;private set;}
        // Published together with the plan. Far maps need not scan the
        // entire building census to find a single active renovation.
        internal bool HasRenovations {get;set;}
        internal IReadOnlyList<GradedBlock> UpgradeBlocks {get;private set;}=Array.Empty<GradedBlock>();
        internal int UpgradeGrading {get;private set;}
        internal int FutureEra {get;private set;}
        internal CityField GradingField {get;private set;}
        internal ICityGroundLimits GradingSurface {get;private set;}

        internal readonly struct GradedBlock
        {
            internal readonly List<CityPoint> Face;
            internal readonly int Start;
            internal readonly bool Paved;
            internal GradedBlock(List<CityPoint> face,int first,bool paved)
            {Face=face;Start=first;Paved=paved;}
        }

        // Both plans are immutable publications, sometimes shared with a
        // live viewport. Memoise only their differences. A discarded plan
        // must not keep the other town, its terrain or the survey alive.
        static readonly ConditionalWeakTable<CityLayout,ConditionalWeakTable<CityLayout,Editions>> upgrades=new();

        // Keep the public map at 24 publications. A caller needing finer
        // stages can sample e.g. 96 or 120 shifts without allocating that
        // many maps, changing the ledger or evicting the normal survey.
        sealed class Editions
        {
            UpgradeSurvey normal,finer;
            internal UpgradeSurvey Get(CityGrowth previous,CityLayout before,CityGrowth target,CityLayout after,int steps)
            {
                lock(this)
                {
                    if(steps==CityUpgradeSchedule.Steps)
                        return normal??=new UpgradeSurvey(previous,before,target,after,steps);
                    if(finer==null || finer.Duration!=steps)
                        finer=new UpgradeSurvey(previous,before,target,after,steps);
                    return finer;
                }
            }
        }

        public static int OpenUpgradeRoadsAt(int steps)=>
            (int)(((long)steps*OpenUpgradeRoads+CityUpgradeSchedule.Steps-1)/CityUpgradeSchedule.Steps);

        public static (CityGrowth city,CityLayout layout) StageUpgrade(CityGrowth previous,CityLayout oldLayout,
            CityGrowth target,CityLayout newLayout,int step,int steps,
            UrbanSurvey? from=null,UrbanSurvey? to=null)
        {
            if(steps<1)throw new ArgumentOutOfRangeException(nameof(steps));
            if(step>=steps || previous==null || oldLayout==null)return (target,newLayout);
            if(step<=0)return (previous,oldLayout);
            if(ReferenceEquals(oldLayout,newLayout))return (target,newLayout);
            var history=upgrades.GetValue(oldLayout,_=>new ConditionalWeakTable<CityLayout,Editions>());
            var editions=history.GetValue(newLayout,_=>new Editions());
            int ticks=Math.Clamp(steps,CityUpgradeSchedule.Steps,CityUpgradeSchedule.Steps*5);
            var survey=editions.Get(previous,oldLayout,target,newLayout,ticks);
            int phase=Math.Clamp((int)((long)step*ticks/steps),1,ticks-1);
            bool open=phase>=survey.Open;
            var print=survey.Print(oldLayout,newLayout,phase,open,target);
            print.tenderFrom=from;
            print.tenderTo=to;
            return (open?target:previous,print);
        }

        sealed partial class UpgradeSurvey
        {
            internal readonly int Duration,Open;
            const int Courses=3,FirstClear=Courses+1;
            readonly int LastClear;
            readonly double extent;
            readonly int beforeEra,afterEra;
            readonly bool beforeVillage,afterVillage;
            readonly List<GradedBlock> pads=new();
            readonly Dictionary<CityBuilding,Order> removals=new();
            readonly Dictionary<CityBuilding,Order> additions=new();
            readonly List<RoadOrder> roads=new();
            readonly Dictionary<CityLot,int> fieldClosure=new();

            readonly struct Order
            {
                internal readonly long Job;
                internal readonly int Start,Span;

                internal Order(long job,int start,int span=Courses){Job=job;Start=start;Span=span;}
            }

            readonly struct RoadOrder
            {
                internal readonly CityPoint A,B;
                internal readonly StreetClass Kind;
                internal readonly double Width;
                internal readonly bool Bridge;
                internal readonly Order Work;

                internal RoadOrder(CityPoint a,CityPoint b,StreetEdge edge,double width,Order work)
                {
                    A=a;B=b;Kind=edge.Class;Width=width;Bridge=edge.Bridge;Work=work;
                }
            }

            // Neither graph indices nor lot order survive a subdivision.
            // Quantise the surveyed metres, retaining floor and model changes.
            // Keep both signed coordinates in independent lanes. Mixing
            // signed products directly can alias antipodal radial streets.
            static ulong Position(ulong seed,CityPoint p)
            {
                long x=(long)Math.Round(p.X*1000),y=(long)Math.Round(p.Y*1000);
                return CityRng.Hash(seed,(x<<32)|unchecked((uint)y),0);
            }

            static ulong Shape(CityBuilding b)
            {
                ulong key=CityRng.Hash((ulong)b.Kind,b.Storeys,(long)b.Landmark);
                key=CityRng.Hash(key,b.RuralEra,(long)b.VillageWork);
                key=Position(Position(key,b.Centre),b.Axis);
                foreach(var p in b.Footprint)key=Position(key,p);
                return key;
            }

            static long Job(ulong seed,ulong shape,int kind)
            {
                long job=(long)(CityRng.Hash(seed,unchecked((long)shape),kind)&long.MaxValue);
                return job==0?1:job;
            }

            // Paid facilities, district works and pioneer contracts already
            // have owners, work crews and a phase in their own ledgers.
            // A paid cottage keeps its original permit. Once delivered it
            // is private housing, not a permanent municipal reservation.
            static bool Cottage(CityBuilding b)=>b.Facility is {Kind:CityBuildingKind.House,LocalLot:>=0,Construction:0};
            static bool Managed(CityBuilding b)=>b.Facility!=null && !Cottage(b) || b.DistrictWorks ||
                b.ContractIndex>=0 || b.Construction!=0 || b.Footprint==null || b.Footprint.Length<3;

            static CityParcelIndex Survey(CityGrowth city,CityLayout layout,Dictionary<ulong,CityBuilding> stock)
            {
                var fixedLots=new CityParcelIndex();
                foreach(var wall in city.Walls)
                {
                    var ring=wall.Outline;
                    if(wall.Demolished || ring==null)continue;
                    for(int i=0;i<ring.Count;i++)
                        fixedLots.Strip(ring[i],ring[(i+1)%ring.Count],WallClearance(wall),double.PositiveInfinity);
                }
                foreach(var gate in layout.PreservedGates)fixedLots.Add(gate.Shape);
                foreach(var garden in layout.Commons)fixedLots.Add(garden.Bound);
                foreach(var path in layout.Greenways)
                    for(int i=1;i<path.Length;i++)fixedLots.Strip(path[i-1],path[i],3.8,double.PositiveInfinity);
                if(layout.CountryPost!=null)fixedLots.Add(layout.CountryPost.Footprint);
                foreach(var lot in layout.Lots)
                {
                    if(lot.Zone==CityZone.Field && lot.Outline!=null)fixedLots.Add(lot.Outline.ToArray());
                    foreach(var b in lot.Buildings)
                    {
                        if(Managed(b))fixedLots.Add(b.Footprint);
                        else stock[Shape(b)]=b;
                    }
                }
                return fixedLots;
            }

            static bool Conflicts(CityGrowth city,CityParcelIndex parcels,CityBuilding building)=>
                OnRoad(city.Graph,building.Footprint) || parcels.Occupies(building.Footprint) ||
                city.StandingMasonry?.Occupies(building.Footprint)==true ||
                !city.Site.HoldsParcel(building.Footprint);

            internal UpgradeSurvey(CityGrowth previous,CityLayout before,CityGrowth target,CityLayout after,int steps)
            {
                Duration=steps;
                Open=OpenUpgradeRoadsAt(steps);
                LastClear=Duration/4;
                beforeEra=previous.Era;afterEra=target.Era;
                beforeVillage=previous.Site.UnwalledVillage && previous.Contracts==null;
                afterVillage=target.Site.UnwalledVillage && target.Contracts==null;
                extent=Math.Max(CityMapRaster.Extent(previous,before),CityMapRaster.Extent(target,after));
                var old=new Dictionary<ulong,CityBuilding>();
                var next=new Dictionary<ulong,CityBuilding>();
                var oldGround=Survey(previous,before,old);
                var newGround=Survey(target,after,next);
                ulong seed=CityRng.Hash(target.Site.Seed,previous.Era,target.Era);
                SurveyWalls(previous,target,seed);
                var outgoing=new CityParcelIndex();
                foreach(var item in old)
                    if(!next.ContainsKey(item.Key))outgoing.Add(item.Value.Footprint);

                // Reserve each future roof from its first foundation course.
                // Neighbouring projects start together, with a small local
                // stagger. Never use a render frame or a camera visit as time.
                var incoming=new CityParcelIndex[Duration];
                var queue=new List<(double block,ulong shape)>();
                foreach(var item in next)
                {
                    if(old.ContainsKey(item.Key))continue;
                    // Build out from town in adjoining neighbourhoods. A
                    // street has a lead of its own, and adjoining doors do
                    // not all reach the same scaffold course on one day.
                    var p=item.Value.Centre-target.Site.Centre;
                    var block=new CityPoint(Math.Floor(p.X/94),Math.Floor(p.Y/94));
                    double lead=Position(seed,block)%178;
                    double local=CityRng.Hash(seed,unchecked((long)item.Key),7)%67;
                    queue.Add((p.Length+lead+local,item.Key));
                }
                queue.Sort();
                bool sparse=queue.Count*Courses<Duration-1;
                for(int i=0;i<queue.Count;i++)
                {
                    ulong shape=queue[i].shape;
                    var b=next[shape];
                    long job=Job(seed,shape,1);
                    int start=sparse?1+i*(Duration-1)/queue.Count:
                        1+(int)Math.Round(i*(Duration-Courses-1d)/(queue.Count-1));
                    if(start<Open && (Cottage(b) || Conflicts(previous,oldGround,b)))
                        start=Open+(sparse?0:(int)(job%(Duration-Courses-Open+1)));
                    if(start<FirstClear && outgoing.Occupies(b.Footprint))start=FirstClear;
                    // A lone cottage still needs its final consignment. Give
                    // each small job its share of the paid shifts, up to the
                    // next start, instead of finishing everything on day 3.
                    int end=sparse?1+(i+1)*(Duration-1)/queue.Count:start+Courses;
                    additions[b]=new Order(job,start,Math.Max(Courses,end-start));
                    (incoming[start]??=new CityParcelIndex()).Add(b.Footprint);
                }

                // Vacate streets before the grading crews arrive. On an
                // occupied plot, the last demolition course precedes the
                // earliest new foundation touching it, including across lots.
                var clearance=new CityParcelIndex[LastClear+1];
                var standing=new CityParcelIndex();
                foreach(var item in old)
                {
                    var b=item.Value;
                    if(next.ContainsKey(item.Key)){standing.Add(b.Footprint);continue;}
                    long job=Job(seed,item.Key,2);
                    bool priority=Cottage(b) || Conflicts(target,newGround,b);
                    int clear=priority?FirstClear+(int)(job%(LastClear-FirstClear+1)):
                        Open+(int)(job%(Duration-Open+1));
                    for(int i=FirstClear;i<clear;i++)
                        if(incoming[i]?.Occupies(b.Footprint)==true){clear=i;break;}
                    removals[b]=new Order(job,clear-Courses);
                    if(clear<=LastClear)(clearance[clear]??=new CityParcelIndex()).Add(b.Footprint);
                    else standing.Add(b.Footprint);
                }
                foreach(var lot in before.Lots)
                    foreach(var b in lot.Buildings)
                        if(Managed(b))standing.Add(b.Footprint);
                SurveyRoads(previous.Graph,target.Graph,seed,standing,clearance,target.Site.Centre,before,after);
                var present=previous.PassengerTerminal;
                if(target.PassengerTerminal is CityRailTerminal stop &&
                    (present==null || !present.Stop.Equals(stop.Stop) || !present.Axis.Equals(stop.Axis) ||
                    present.Hall!=stop.Hall || present.Covered!=stop.Covered))
                {
                    station=stop;
                    headhouse=StationBay(previous,target,oldGround,standing,stop,out platform);
                    if(headhouse!=null)stationJob=Job(seed,Shape(headhouse),5);
                }
                if(before.planting!=null || after.planting!=null)
                {
                    // Decorative planting yields to both surveys. Close only
                    // affected plots during the works, without postponing
                    // a road or tender to protect a replaceable garden.
                    foreach(var b in additions.Keys)newGround.Add(b.Footprint);
                    foreach(var b in removals.Keys)oldGround.Add(b.Footprint);
                    earlyGardens=Retain(before,target,newGround);
                    lateGardens=Retain(after,previous,oldGround);
                }
            }

            // Survey continuous coverage. Splitting an existing avenue in
            // two to fit a side street does not order two new avenues.
            static bool AlreadyBuilt(CityStreetGraph old,CityPoint a,CityPoint b,StreetEdge edge,
                double width,List<(double start,double end)> pieces)
            {
                const double tolerance=CityStreetGraph.NodeEps;
                var axis=(b-a).Normalized;
                double length=(b-a).Length;
                pieces.Clear();
                foreach(var id in old.EdgesNear(a,b,tolerance))
                {
                    var other=old.Edges[id];
                    if(other.Class!=edge.Class || other.Bridge!=edge.Bridge ||
                        Math.Abs(old.PavedHalfWidth(other.Class)-width)>.01)continue;
                    var u=old.PA(other)-a;var v=old.PB(other)-a;
                    if(Math.Abs(CityPoint.Cross(axis,u))>tolerance || Math.Abs(CityPoint.Cross(axis,v))>tolerance)continue;
                    double p=CityPoint.Dot(axis,u),q=CityPoint.Dot(axis,v);
                    if(p>q)(p,q)=(q,p);
                    if(q<=0 || p>=length)continue;
                    if(p<=tolerance && q>=length-tolerance)return true;
                    pieces.Add((p,q));
                }
                if(pieces.Count<2)return false;
                pieces.Sort();
                double through=0;
                foreach(var piece in pieces)
                {
                    if(piece.start>through+tolerance)return false;
                    through=Math.Max(through,piece.end);
                    if(through>=length-tolerance)return true;
                }
                return false;
            }

            // Advance from the existing street front along the target graph.
            // A near road behind a river is reached via its bridge rather
            // than starting as a detached strip across the water.
            static double[] Access(CityStreetGraph old,CityStreetGraph next,CityPoint centre)
            {
                var arrival=new double[next.Nodes.Count];
                var queue=new SortedSet<(double cost,int node)>();
                double closest=double.MaxValue;
                int origin=-1;
                foreach(var node in next.Nodes)
                {
                    double radius=CityPoint.Distance(centre,node.P);
                    arrival[node.Id]=double.PositiveInfinity;
                    if(next.Degree(node.Id)==0)continue;
                    if(radius<closest){closest=radius;origin=node.Id;}
                    if(old.InPaving(node.P,.12))
                        queue.Add((arrival[node.Id]=radius*.45,node.Id));
                }
                if(origin>=0 && arrival[origin]>0)
                    queue.Add((arrival[origin]=0,origin));
                while(queue.Count>0)
                {
                    var start=queue.Min;
                    queue.Remove(start);
                    if(start.cost>arrival[start.node])continue;
                    foreach(int id in next.Nodes[start.node].Edges)
                    {
                        var e=next.Edges[id];
                        if(!e.Alive)continue;
                        int node=e.A==start.node?e.B:e.A;
                        double cost=start.cost+CityPoint.Distance(next.PA(e),next.PB(e));
                        if(cost>=arrival[node])continue;
                        arrival[node]=cost;
                        queue.Add((cost,node));
                    }
                }
                return arrival;
            }

            void SurveyRoads(CityStreetGraph old,CityStreetGraph next,ulong seed,
                CityParcelIndex standing,CityParcelIndex[] clearance,CityPoint centre,CityLayout before,CityLayout after)
            {
                var pieces=new List<(double,double)>();
                var quoted=new HashSet<long>();
                var access=Access(old,next,centre);
                var queue=new List<(double reach,long job,int edge,int clear,bool reverse)>();
                foreach(var edge in next.Edges)
                {
                    if(!edge.Alive)continue;
                    var a=next.PA(edge);var b=next.PB(edge);
                    double width=next.PavedHalfWidth(edge.Class);
                    if(AlreadyBuilt(old,a,b,edge,width,pieces) ||
                        standing.BlocksApproach(a,b,width+.12))continue;
                    double first=access[edge.A],last=access[edge.B];
                    if(double.IsInfinity(first))
                    {
                        first=extent+CityPoint.Distance(a,centre);
                        last=extent+CityPoint.Distance(b,centre);
                    }
                    bool reverse=first>last || first==last && (a.X>b.X || a.X==b.X && a.Y>b.Y);
                    if(reverse)(a,b)=(b,a);
                    ulong key=Position(Position((ulong)edge.Class,a),b);
                    long job=Job(seed,key,edge.Bridge?4:3);
                    // A rounded junction can leave two coincident survey
                    // chords. There is only one strip of earth to grade.
                    if(!quoted.Add(job))continue;
                    int clear=1;
                    for(int i=LastClear;i>=FirstClear;i--)
                        if(clearance[i]?.BlocksApproach(a,b,width+.12)==true){clear=i;break;}
                    queue.Add((Math.Min(first,last),job,edge.Id,clear,reverse));
                }
                queue.Sort();
                var starts=new Dictionary<CityPoint,int>();
                for(int i=0;i<queue.Count;i++)
                {
                    var q=queue[i];
                    var edge=next.Edges[q.edge];
                    var a=next.PA(edge);var b=next.PB(edge);
                    if(q.reverse)(a,b)=(b,a);
                    int begin=Math.Max(q.clear,1+(int)((long)i*(Open-2)/queue.Count));
                    // All track leads need time for ballast, sleepers and
                    // both rails after clearing the last condemned address.
                    if(edge.Class==StreetClass.Rail)begin=Math.Min(begin,LastClear);
                    roads.Add(new RoadOrder(a,b,edge,next.PavedHalfWidth(edge.Class),new Order(q.job,begin)));
                    int day=Math.Max(1,begin*OpenUpgradeRoads/Open);
                    if(!starts.TryGetValue(a,out int at) || at>day)starts[a]=day;
                    if(!starts.TryGetValue(b,out at) || at>day)starts[b]=day;
                }
                if(roads.Count==0)return;
                // Over the working life of the old graph a field remains
                // productive until the first crew arrives on its actual
                // right of way. Adjacent crops and the saved plan survive.
                int[] startByEdge=null;
                foreach(var lot in before.Lots)
                {
                    if(lot.Zone!=CityZone.Field || lot.Outline==null || lot.Outline.Count<3)continue;
                    if(startByEdge==null)
                    {
                        startByEdge=new int[next.Edges.Count];
                        for(int i=0;i<queue.Count;i++)startByEdge[queue[i].edge]=roads[i].Work.Start;
                    }
                    var corners=lot.Outline.ToArray();
                    double l=corners[0].X,r=l,b=corners[0].Y,t=b;
                    foreach(var p in corners)
                    {
                        l=Math.Min(l,p.X);r=Math.Max(r,p.X);
                        b=Math.Min(b,p.Y);t=Math.Max(t,p.Y);
                    }
                    int first=Open;
                    foreach(int id in next.EdgesNear(new CityPoint(l,b),new CityPoint(r,t),32))
                    {
                        int begin=startByEdge[id];
                        if(begin==0 || begin>=first)continue;
                        var edge=next.Edges[id];
                        if(CityGeometry.TouchesParcel(next.PA(edge),next.PB(edge),
                            next.PavedHalfWidth(edge.Class)+FieldVerge,corners))first=begin;
                    }
                    if(first<Open)fieldClosure[lot]=first;
                }
                if(afterVillage)return;
                // Clear the ground along the same working edge as the road.
                // The structure of a block remains the active plan's until
                // the day the new road is accepted for traffic.
                foreach(var face in after.Ground)Register(face,false);
                foreach(var block in after.Blocks)if(after.PaveBlock(block))Register(block,true);
                foreach(var lot in after.Lots)
                    if(lot.Zone==CityZone.Tribe && lot.Outline!=null && after.Doorstep(lot)==null)
                        Register(lot.Outline,true);
                void Register(List<CityPoint> face,bool paved)
                {
                    int day=OpenUpgradeRoads;
                    foreach(var p in face)
                        if(starts.TryGetValue(p,out int begin))day=Math.Min(day,begin);
                    if(day==OpenUpgradeRoads && face.Count>0)
                    {
                        var middle=default(CityPoint);
                        foreach(var p in face)middle+=p;
                        day=1+(int)(CityPoint.Distance(middle*(1d/face.Count),centre)*7/Math.Max(1,extent));
                    }
                    pads.Add(new GradedBlock(face,Math.Min(day,OpenUpgradeRoads-3),paved));
                }
            }

            internal CityLayout Print(CityLayout before,CityLayout after,int phase,bool open,CityGrowth target)
            {
                // Change the entire routable graph, bridge edge IDs, gates,
                // station and road paint as one unit. Subsets of the target
                // graph could disconnect passenger services and houses.
                var source=open?after:before;
                var result=new CityLayout
                {
                    UpgradeExtent=extent,CountryPost=source.CountryPost,FutureEra=afterEra,
                    UpgradeBlocks=open?Array.Empty<GradedBlock>():pads,
                    GradingField=open?null:target.Field,
                    GradingSurface=open?null:target.Graph.Survey??target.Site.Terrain as ICityGroundLimits,
                    UpgradeGrading=open?0:Math.Max(1,phase*OpenUpgradeRoads/Open),
                    outlets=source.outlets,frontage=source.frontage,farmBranches=source.farmBranches,
                    preservedGates=source.preservedGates,gardenParts=source.gardenParts,
                    heritageIndex=source.heritageIndex,divided=source.divided,
                    planting=open?lateGardens:earlyGardens
                };
                result.Blocks.AddRange(source.Blocks);
                result.Ground.AddRange(source.Ground);
                result.Bridges.AddRange(source.Bridges);
                result.greenways.AddRange(source.greenways);
                result.residentialWalks=source.residentialWalks;
                result.commons=source.commons;
                // Publish only facilities that actually stand this shift.
                // A private house being replaced is painted as a work site.
                Copy(source,open,true);
                Copy(open?before:after,!open,false);
                PrintStation(result,phase);
                PrintWalls(result,phase,open);

                if(!open && roads.Count>0)
                {
                    var grading=new List<CityUpgradeRoad>();
                    foreach(var road in roads)
                    {
                        var order=road.Work;
                        if(phase<order.Start)continue;
                        // Lay most of a short section in the first shift,
                        // then compact its remaining shoulder. Long roads
                        // have a moving front over several shifts.
                        int elapsed=phase-order.Start+1;
                        int progress=Math.Min(99,100*elapsed/(Open-order.Start));
                        double fraction=Math.Min(1,Math.Max(elapsed/(double)(Open-order.Start),
                            elapsed*95d/Math.Max(1,(road.B-road.A).Length)));
                        grading.Add(new CityUpgradeRoad(road.A,road.B,road.Kind,road.Width,order.Job,progress,road.Bridge,fraction));
                    }
                    result.UpgradeRoads=grading;
                }
                return result;

                void Copy(CityLayout plan,bool incoming,bool current)
                {
                    var jobs=incoming?additions:removals;
                    foreach(var lot in plan.Lots)
                    {
                        if(!incoming && lot.Zone==CityZone.Field && fieldClosure.TryGetValue(lot,out int clear) &&
                            phase>=clear)continue;
                        CityLot output=null;
                        foreach(var b in lot.Buildings)
                        {
                            CityBuilding shown=b;
                            if(jobs.TryGetValue(b,out var order))
                            {
                                int elapsed=phase-order.Start;
                                if(incoming?elapsed<0:elapsed>=order.Span)continue;
                                if(elapsed>=0 && elapsed<order.Span)
                                {
                                    shown=b.WithUpgrade(order.Job,1+elapsed*Courses/order.Span,!incoming,
                                        order.Start,order.Span,Duration,incoming?afterEra:beforeEra);
                                    if(Cottage(b))shown.Facility=null;
                                }
                            }
                            else if(!current)continue;
                            if(shown.Facility!=null)result.Facilities.Add(shown);

                            if(current)
                            {
                                output??=new CityLot {Zone=lot.Zone,Outline=lot.Outline,Frontage=lot.Frontage};
                                output.Buildings.Add(shown);
                            }
                            else
                            {
                                // The other survey's whole lot could cover
                                // an operating street or a working farm.
                                var retained=new CityLot {Zone=lot.Zone,Outline=new List<CityPoint>(shown.Footprint),
                                    UpgradeVillage=incoming?afterVillage:beforeVillage,
                                    UpgradeEra=incoming?afterEra:beforeEra};
                                retained.Buildings.Add(shown);
                                result.Lots.Add(retained);
                            }
                        }
                        if(!current)continue;
                        if(output==null)
                        {
                            if(lot.Buildings.Count==0)result.Lots.Add(lot);
                            continue;
                        }
                        if(plan.Doorstep(lot) is CityFarmyard yard)
                            (result.farmyards??=new Dictionary<CityLot,CityFarmyard>()).Add(output,yard);
                        result.Lots.Add(output);
                    }
                }
            }
        }
    }
}
