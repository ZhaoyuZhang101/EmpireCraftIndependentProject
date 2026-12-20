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

        internal CityUpgradeRoad(CityPoint a,CityPoint b,StreetClass kind,double width,long job,int progress,bool bridge)
        {
            A=a;B=b;Kind=kind;HalfWidth=width;UpgradeJob=job;Progress=progress;Bridge=bridge;
        }
    }

    public sealed partial class CityLayout
    {
        public IReadOnlyList<CityUpgradeRoad> UpgradeRoads {get;private set;}=Array.Empty<CityUpgradeRoad>();
        public const int OpenUpgradeRoads=10;
        internal double UpgradeExtent {get;private set;}

        // Both plans are immutable publications, sometimes shared with a
        // live viewport. Memoise only their differences. A discarded plan
        // must not keep the other town, its terrain or the survey alive.
        static readonly ConditionalWeakTable<CityLayout,ConditionalWeakTable<CityLayout,Lazy<UpgradeSurvey>>>
            upgrades=new();

        public static (CityGrowth city,CityLayout layout) StageUpgrade(CityGrowth previous,CityLayout oldLayout,
            CityGrowth target,CityLayout newLayout,int step,int steps)
        {
            if(steps<1)throw new ArgumentOutOfRangeException(nameof(steps));
            if(step>=steps || previous==null || oldLayout==null)return (target,newLayout);
            if(step<=0)return (previous,oldLayout);
            if(ReferenceEquals(oldLayout,newLayout))return (target,newLayout);
            var history=upgrades.GetValue(oldLayout,_=>new ConditionalWeakTable<CityLayout,Lazy<UpgradeSurvey>>());
            var survey=history.GetValue(newLayout,_=>new Lazy<UpgradeSurvey>(
                ()=>new UpgradeSurvey(previous,oldLayout,target,newLayout))).Value;
            int phase=Math.Clamp((int)((long)step*UpgradeSurvey.Duration/steps),1,UpgradeSurvey.Duration-1);
            bool open=phase>=UpgradeSurvey.Open;
            return (open?target:previous,survey.Print(oldLayout,newLayout,phase,open));
        }

        sealed class UpgradeSurvey
        {
            internal const int Duration=CityUpgradeSchedule.Steps,Open=OpenUpgradeRoads;
            const int Courses=3,FirstClear=Courses+1,LastClear=6;
            readonly double extent;
            readonly Dictionary<CityBuilding,Order> removals=new();
            readonly Dictionary<CityBuilding,Order> additions=new();
            readonly List<RoadOrder> roads=new();

            readonly struct Order
            {
                internal readonly long Job;
                internal readonly int Start;

                internal Order(long job,int start){Job=job;Start=start;}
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
            static ulong Position(ulong seed,CityPoint p)=>
                CityRng.Hash(seed,(long)Math.Round(p.X*1000),(long)Math.Round(p.Y*1000));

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
            static bool Managed(CityBuilding b)=>b.Facility!=null || b.DistrictWorks ||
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
                !city.Site.HoldsParcel(building.Footprint);

            internal UpgradeSurvey(CityGrowth previous,CityLayout before,CityGrowth target,CityLayout after)
            {
                extent=Math.Max(CityMapRaster.Extent(previous,before),CityMapRaster.Extent(target,after));
                var old=new Dictionary<ulong,CityBuilding>();
                var next=new Dictionary<ulong,CityBuilding>();
                var oldGround=Survey(previous,before,old);
                var newGround=Survey(target,after,next);
                ulong seed=CityRng.Hash(target.Site.Seed,previous.Era,target.Era);
                var outgoing=new CityParcelIndex();
                foreach(var item in old)
                    if(!next.ContainsKey(item.Key))outgoing.Add(item.Value.Footprint);

                // Reserve each future roof from its first foundation course.
                // Neighbouring projects start together, with a small local
                // stagger. Never use a render frame or a camera visit as time.
                var incoming=new CityParcelIndex[Duration];
                var queue=new List<(ulong block,ulong shape)>();
                foreach(var item in next)
                {
                    if(old.ContainsKey(item.Key))continue;
                    var p=item.Value.Centre;
                    queue.Add((CityRng.Hash(seed,(long)Math.Floor(p.X/64),(long)Math.Floor(p.Y/64)),item.Key));
                }
                queue.Sort();
                for(int i=0;i<queue.Count;i++)
                {
                    ulong shape=queue[i].shape;
                    var b=next[shape];
                    long job=Job(seed,shape,1);
                    int start=1+(int)Math.Round(i*(Duration-Courses-1d)/Math.Max(1,queue.Count-1));
                    if(start<Open && Conflicts(previous,oldGround,b))
                        start=Open+(int)(job%(Duration-Courses-Open+1));
                    if(start<FirstClear && outgoing.Occupies(b.Footprint))start=FirstClear;
                    additions[b]=new Order(job,start);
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
                    bool priority=Conflicts(target,newGround,b);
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
                SurveyRoads(previous.Graph,target.Graph,seed,standing,clearance);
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

            void SurveyRoads(CityStreetGraph old,CityStreetGraph next,ulong seed,
                CityParcelIndex standing,CityParcelIndex[] clearance)
            {
                var pieces=new List<(double,double)>();
                foreach(var edge in next.Edges)
                {
                    if(!edge.Alive)continue;
                    var a=next.PA(edge);var b=next.PB(edge);
                    double width=next.PavedHalfWidth(edge.Class);
                    if(AlreadyBuilt(old,a,b,edge,width,pieces) ||
                        standing.BlocksApproach(a,b,width+.12))continue;
                    // Start on the side nearest town, independent of graph
                    // insertion order or the orientation of a split edge.
                    if(a.Length>b.Length || a.Length==b.Length && (a.X>b.X || a.X==b.X && a.Y>b.Y))(a,b)=(b,a);
                    ulong key=Position(Position((ulong)edge.Class,a),b);
                    long job=Job(seed,key,edge.Bridge?4:3);
                    int start=1+(int)(job%LastClear);
                    for(int i=LastClear;i>start;i--)
                        if(clearance[i]?.BlocksApproach(a,b,width+.12)==true){start=i;break;}
                    roads.Add(new RoadOrder(a,b,edge,width,new Order(job,start)));
                }
            }

            internal CityLayout Print(CityLayout before,CityLayout after,int phase,bool open)
            {
                // Change the entire routable graph, bridge edge IDs, gates,
                // station and road paint as one unit. Subsets of the target
                // graph could disconnect passenger services and houses.
                var source=open?after:before;
                var result=new CityLayout
                {
                    UpgradeExtent=extent,CountryPost=source.CountryPost,
                    outlets=source.outlets,frontage=source.frontage,farmBranches=source.farmBranches,
                    preservedGates=source.preservedGates,gardenParts=source.gardenParts,
                    heritageIndex=source.heritageIndex,divided=source.divided
                };
                result.Blocks.AddRange(source.Blocks);
                result.Ground.AddRange(source.Ground);
                result.Bridges.AddRange(source.Bridges);
                result.greenways.AddRange(source.greenways);
                result.Facilities.AddRange(source.Facilities);
                Copy(source,open,true);
                Copy(open?before:after,!open,false);

                if(!open && roads.Count>0)
                {
                    var grading=new List<CityUpgradeRoad>();
                    foreach(var road in roads)
                    {
                        var order=road.Work;
                        if(phase<order.Start)continue;
                        int progress=Math.Min(99,100*(phase-order.Start+1)/(Open-order.Start));
                        grading.Add(new CityUpgradeRoad(road.A,road.B,road.Kind,road.Width,order.Job,progress,road.Bridge));
                    }
                    result.UpgradeRoads=grading;
                }
                return result;

                void Copy(CityLayout plan,bool incoming,bool current)
                {
                    var jobs=incoming?additions:removals;
                    foreach(var lot in plan.Lots)
                    {
                        CityLot output=null;
                        foreach(var b in lot.Buildings)
                        {
                            CityBuilding shown=b;
                            if(jobs.TryGetValue(b,out var order))
                            {
                                int course=phase-order.Start;
                                if(incoming?course<0:course>=Courses)continue;
                                if(course>=0 && course<Courses)shown=b.WithUpgrade(order.Job,course+1,!incoming);
                            }
                            else if(!current)continue;

                            if(current)
                            {
                                output??=new CityLot {Zone=lot.Zone,Outline=lot.Outline,Frontage=lot.Frontage};
                                output.Buildings.Add(shown);
                            }
                            else
                            {
                                // The other survey's whole lot could cover
                                // an operating street or a working farm.
                                var retained=new CityLot {Zone=lot.Zone,Outline=new List<CityPoint>(shown.Footprint)};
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
