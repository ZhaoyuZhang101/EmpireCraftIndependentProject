using System;
using System.Collections.Generic;
namespace Orbis.Flat
{
    // How a culture lays out its first walled town (era 2).
    public enum CityForm : byte { Grid, Radial, Organic }

    public enum MetropolitanStyle : byte { Auto, Imperial, Boulevards, CastleRail, Manhattan }

    public sealed partial class CitySite
    {
        public CityPoint Centre;
        public ulong Seed;
        public CityForm Form;
        public MetropolitanStyle Style;
        public double HalfExtent = 3600;
        // How grandly the first walled town is laid out (1 ordinary city; a capital is planned larger).
        public double FoundingScale = 1;
        public bool IsCapital;
        // Court occupancy follows the current title. The enclosing wall
        // and municipal parcel follow the rank recorded at foundation.
        bool? capitalPlot;
        public bool CapitalPlot { get => capitalPlot ?? IsCapital; set => capitalPlot=value; }
        // The settlement ledger, not the owning capital, sets the village scale.
        public int RuralStage=-1;
        public CountryTrade Trade;
        public bool UnwalledVillage=>RuralStage>=0 && RuralStage<=2;
        // The colour of bare soil where the town stands (loam, sand, red earth...): its trodden ground is drawn in it.
        public (byte r, byte g, byte b) Soil = (166, 141, 98);
        public ICityTerrain Terrain;
        // A district already gets its villages from the simulation ledger.
        public ICityDistrict District;
        // Roads to neighbouring places, from the centre outwards; they become the trunk roads.
        public readonly List<CityPoint[]> Trunks = new List<CityPoint[]>();

        // Trunks along bearings (radians), meandering a little and bending round steep ground. Water is crossed (fords, later bridges).
        public void AddTrunks(params double[] bearings)
        {
            var rng = new CityRng(Seed ^ 0x7A11);
            const double step = 150;
            var turns = new[] { 0, .26, -.26, .52, -.52, .8, -.8 };
            foreach (double bearing in bearings)
            {
                // Advancing the urban boundary used to consume more random
                // turns on the first artery and rotate every later one.
                // Each road starts at its original draw in the 720 m survey.
                // Rural market lanes keep their separately saved stride.
                if(!UnwalledVillage && Trunks.Count>0 && (District!=null || FoundingSizes!=null))
                {
                    const int slots=(int)((720-160+step-1)/step);
                    rng=new CityRng(Seed ^ 0x7A11);
                    rng.SkipGaussians(Trunks.Count*slots*turns.Length);
                }
                if(UnwalledVillage && Trunks.Count==1)
                {
                    // The two halves of a market road have independent bends.
                    // A detour 2 km away must not rotate the farm by the depot.
                    // Negative means replay the original route once for an
                    // existing ledger, then retain that sequence across edits.
                    int walked=Trunks[0].Length-1;
                    if(MarketSteps<0)MarketSteps=walked;
                    else if(MarketSteps==0 || MarketSteps>128)MarketSteps=Math.Max(1,(int)Math.Ceiling((HalfExtent-160)/step));
                    if(MarketSteps!=walked)
                    {
                        rng=new CityRng(Seed ^ 0x7A11);
                        rng.SkipGaussians(MarketSteps*turns.Length);
                    }
                }
                var pts = new List<CityPoint> { Centre };
                CityPoint p = Centre; double heading = bearing;
                // An enclosed basin can repeatedly turn a survey back onto
                // itself. Bound the ledger to the count accepted on reload.
                for (double r = 0; r < HalfExtent - 160 && (!UnwalledVillage || pts.Count <= 128);)
                {
                    double best = double.MaxValue, pick = heading;
                    foreach (double turn in turns)
                    {
                        double h = heading + turn + rng.Gauss(.04);
                        var q = p + CityPoint.FromAngle(h, step);
                        bool steep = Terrain != null && !Terrain.IsWater(q.X, q.Y) && Terrain.IsSteep(q.X, q.Y);
                        double cost = Math.Abs(turn) + (steep ? 10 : 0) + Math.Abs(Math.IEEERemainder(h - bearing, 2 * Math.PI)) * .6;
                        if (cost < best) { best = cost; pick = h; }
                    }
                    heading = pick; p = p + CityPoint.FromAngle(heading, step);
                    r = CityPoint.Distance(p, Centre);
                    pts.Add(p);
                }
                Trunks.Add(pts.ToArray());
            }
        }
    }

    public sealed partial class CityWall
    {
        public List<CityPoint> Outline;     // closed, on the outside of its ring street
        public List<CityPoint> RingStreet;  // the street that runs inside the wall (顺城街); becomes the ring road
        public byte Era;
        public bool Demolished;
        public CityTwinJoin[] Twins = Array.Empty<CityTwinJoin>();
        public readonly List<CityPoint> Gates = new List<CityPoint>();
    }

    // Street-network growth from a crossroads village to a metropolis (see docs/superpowers/specs/2026-12-02-city-street-growth-design.md).
    // Streets grow first and never move; blocks are the faces they enclose; houses are rebuilt as the era advances.
    // Era: 0 tribe (a stockaded ring of huts round an open ground), 1 village, 2 walled town, 3 grown town with
    // outer wall, 4 early modern (walls become ring roads, rail, planned grid district, bridges), 5 metropolis
    // (expressway ring, superblocks, CBD, suburbs).
    public sealed partial class CityGrowth
    {
        public readonly CitySite Site;
        public readonly CityStreetGraph Graph = new CityStreetGraph();
        public readonly CityField Field;
        public readonly List<CityWall> Walls = new List<CityWall>();
        public int Era = -1, Population;
        public List<CityPoint> Palace, Core, Ring;
        // The tribe's stockade (while it stands, eras 0 and 1) and the radius it was laid out with.
        public List<CityPoint> Stockade; public double StockadeRadius;
        // Daughter hamlets of a large tribe: each a smaller stockaded ring of huts near the first.
        public sealed class Hamlet { public CityPoint Centre; public double Radius; public List<CityPoint> Outline; public CityPoint Gate; }
        public readonly List<Hamlet> Hamlets = new List<Hamlet>();
        public CityPoint? Station;
        public double RailBearing = double.NaN;
        public CityPoint CbdCentre; public double CbdRadius;
        public double OldRadius;
        readonly CityRng rng;
        CityPoint C => Site.Centre;

        public static readonly double[] PeoplePerHectare = { 200, 120, 300, 220, 160, 110 };
        public const double MaxRadius = 3000;

        public CityGrowth(CitySite site)
        {
            if((site.Style!=MetropolitanStyle.Auto || site.Twins.Length!=0) && !site.UnwalledVillage)
                site=CityChronicle.Copy(site,site.Style,false);
            if (site.Twins.Length!=0) PlanTwinDrives(site);
            Site = site;
            rng = new CityRng(site.Seed);
            Field = new CityField(site.Centre, site.HalfExtent, 10, site.Terrain);
            Graph.Survey = site.Terrain as ICityGroundLimits;
            Graph.Blocked = (x, y) => Field.IsBlocked(new CityPoint(x, y));
            Graph.Water = (x, y) => Field.IsWater(new CityPoint(x, y));
            var trunkCells = new bool[Field.W * Field.H];
            foreach (var whole in site.Trunks)
            {
                if (InstallTwinDrive(whole,trunkCells)) continue;
                // a road to a neighbour across the sea ends at the shore; rivers are forded and later bridged
                var kept = new List<CityPoint> { whole[0] }; bool sea = false;
                for (int i = 0; i + 1 < whole.Length && !sea; i++)
                {
                    double len = CityPoint.Distance(whole[i], whole[i + 1]); CityPoint lastDry = whole[i];
                    var limits=site.Terrain as ICityGroundLimits;
                    int n=Math.Max(1,(int)Math.Ceiling(len/(limits!=null ? 3 : 10)));
                    for (int j=1;j<=n && !sea;j++)
                    {
                        var p = CityPoint.Lerp(whole[i],whole[i+1],(double)j/n);
                        if (Field.IsOpenWater(p) || (limits!=null && limits.StopRoad(p.X,p.Y))) sea=true;
                        else if (!Field.IsWater(p)) lastDry=p;
                    }
                    kept.Add(sea ? lastDry : whole[i + 1]);
                }
                // Resolve both approaches as one crossing before laying out
                // streets. Never rotate a bridge model off the walking path.
                if (Graph.Survey!=null)
                    kept=CityRiverRoute.Fit(kept,Graph.Survey,3.2) ??
                        (sea && !site.UnwalledVillage ? CityRiverRoute.FitClippedTrunk(kept,Graph.Survey) : null) ?? kept;
                if(site.UnwalledVillage && Site.District!=null)ClipMarketLane(kept);
                if(!site.UnwalledVillage)CityRiverRoute.TrimTidalEnd(kept,Graph.Survey);
                var t = kept.ToArray();
                Graph.InsertPolyline(t, StreetClass.Trunk, 0);
                for (int i = 0; i + 1 < t.Length; i++)
                {
                    for (double s = 0, len = CityPoint.Distance(t[i], t[i + 1]); s <= len; s += Field.Cell * .5)
                    {
                        int k = Field.Index(CityPoint.Lerp(t[i], t[i + 1], len < 1e-9 ? 0 : s / len));
                        if (k >= 0) trunkCells[k] = true;
                    }
                }
            }
            Field.Chamfer(Field.TrunkDistance, k => trunkCells[k]);
        }

        public static double TargetArea(int era, int population)
        {
            double a = population / PeoplePerHectare[Math.Max(0, Math.Min(5, era))] * 10000;
            return Math.Min(a, Math.PI * MaxRadius * MaxRadius);
        }

        public double UrbanArea => Field.Area(CityField.Urban);

        // Advance to an era and grow until the built-up area houses the population.
        public void Grow(int era, int population)
        {
            Population = Math.Max(Population, population);
            era = Math.Max(0, Math.Min(5, era));
            Graph.Generation++;
            if(Site.UnwalledVillage)
            {
                GrowVillage(era);
                return;
            }
            int firstNew=Era<era?0:Graph.Edges.Count;
            while (Era < era) { Era++; Graph.PlanEra=Era; Transition(Era); RestampUrban(); }
            if(Themed && Era==3 && !portDistrict && Chronicle.Stage==5)DockQuarter();
            Expand();
            if (Era == 3) MaybeOuterWall();
            Graph.TidyDeadEnds((byte)Era); Graph.TidyDeadEnds((byte)Era);
            if (Graph.Survey != null && Era >= 4) JoinApproaches();
            if (Era >= 4)
            {
                PruneEmptyRimLoops(Graph,Field);
                LimitBends();
                PruneConnectedStubs();
                // Removing the final short grid arms can expose a right
                // angle where a four-way intersection used to be.
                EaseNewAvenues();
                // A short return road may have been the only access at
                // this end of a clipped belt. Recheck before fitting ramps.
                if(Era==5)CityAvenueConnections.FinishBelt(Graph);
                CityAvenueConnections.Interchanges(Graph,Era);
                // A junction can become a bend when its third, temporary
                // arm is withdrawn. Each pass only reduces design width.
                while(LimitBends()!=0 || ConsolidateRingWidths()!=0){}
                // A clipped expressway can become a surface avenue during
                // interchange fitting. New subdivisions can also expose a
                // short reach opposite an older road after the first survey.
                for(int i=firstNew;i<Graph.Edges.Count;i++)
                {
                    var added=Graph.Edges[i];
                    if(!added.Alive || added.Class!=StreetClass.Arterial || added.Bridge)continue;
                    if(ResolveDualBankBoulevards()!=0)
                        while(ConsolidateRingWidths()!=0){}
                    break;
                }
                ReserveWorkingQuay();
                ReconnectTunnelEntrance();
                ConnectNewDistricts();
            }
            RestampUrban();
            if(Themed)
            {
                if(Era==3)RecordGates();
                if(Era==5)PlanMetro();
            }
        }

        // ---------------------------------------------------------------- growth engine

        struct Proposal
        {
            public double Priority; public int Seq; public CityPoint A; public int Node, Edge; public double Angle; public StreetClass Class; public int Depth;
        }

        sealed class Heap
        {
            readonly List<Proposal> items;
            public Heap(List<Proposal> seeds)
            {
                // Each insertion can move only the already visited prefix.
                // Reuse the shuffled list in the original push order.
                items=seeds;
                for(int i=1;i<items.Count;i++)MoveUp(i);
            }
            public int Count => items.Count;
            static bool Less(in Proposal a, in Proposal b) => a.Priority < b.Priority || a.Priority == b.Priority && a.Seq < b.Seq;
            public void Push(Proposal p)
            {
                items.Add(p);
                MoveUp(items.Count-1);
            }
            // Carry the pending proposal to its final slot. The comparison
            // order and sequence tie-break are the same as a pairwise swap.
            void MoveUp(int i)
            {
                int from = i;
                var pending = items[i];
                while (i > 0)
                {
                    int up = (i - 1) / 2;
                    var parent = items[up];
                    if (!Less(pending, parent)) break;
                    items[i] = parent;
                    i = up;
                }
                if (i != from) items[i] = pending;
            }
            public Proposal Pop()
            {
                var top = items[0];
                int count = items.Count - 1;
                var last = items[count];
                items.RemoveAt(count);
                if (count == 0) return top;
                int i = 0;
                while (i < count / 2)
                {
                    int left = i * 2 + 1, right = left + 1, next = i;
                    var best = last;
                    var a = items[left];
                    if (Less(a, best)) { next = left; best = a; }
                    if (right < count)
                    {
                        var b = items[right];
                        if (Less(b, best)) { next = right; best = b; }
                    }
                    if (next == i) break;
                    items[i] = best;
                    i = next;
                }
                items[i] = last;
                return top;
            }
        }

        sealed class Rules
        {
            public double LaneMin, LaneMax, StreetMin, StreetMax, Jitter, LaneBranch, StreetBranch;
            public double LocalShare=.75;
            public int MaxDepth = 40;
            public Func<CityPoint, double> Potential;
            public Func<CityPoint, bool> Allowed;
        }

        static double Sig(double d, double r, double w) => 1 / (1 + Math.Exp((d - r) / Math.Max(1, w)));

        int seq;
        int GrowFrom(List<Proposal> seeds, int budget, Rules rules, out int added)
        {
            added = 0;
            var heap = new Heap(seeds);
            int made = 0;
            while (heap.Count > 0 && made < budget)
            {
                var p = heap.Pop();
                double len = p.Class == StreetClass.Lane ? rng.Range(rules.LaneMin, rules.LaneMax) : rng.Range(rules.StreetMin, rules.StreetMax);
                CityPoint dir = CityPoint.FromAngle(p.Angle), b = p.A + dir * len;
                if (!rules.Allowed(b)) continue;
                if (rules.Potential(b) < rng.NextDouble())
                {
                    if (p.Depth < rules.MaxDepth && rng.NextDouble() < .5)
                        heap.Push(new Proposal { Priority = p.Priority + 4, Seq = seq++, A = p.A, Node = p.Node, Edge = p.Edge, Angle = p.Angle + rng.Gauss(rules.Jitter), Class = p.Class, Depth = p.Depth + 1 });
                    continue;
                }
                // A split host needs the live piece under this seed. On an
                // intact street the same end setback can reject the seed
                // before sampling the terrain along the entire proposal.
                if(p.Edge>=0 && Graph.Edges[p.Edge].Alive && Graph.NearHostEnd(p.A,Graph.Edges[p.Edge]))continue;
                int end = Graph.Grow(p.A, p.Edge >= 0 ? -1 : p.Node, p.Edge, dir, len, p.Class, (byte)Era, out bool stopped);
                if (end < 0) continue;
                made++;
                var e = Graph.Edges[Graph.Edges.Count - 1];
                added += Field.StampAndCount(CityField.Urban, Graph.PA(e), Graph.PB(e), p.Class == StreetClass.Lane ? 40 : 45);
                if (stopped || p.Depth > rules.MaxDepth) continue;
                CityPoint at = Graph.P(end);
                heap.Push(new Proposal { Priority = p.Priority + 1, Seq = seq++, A = at, Node = end, Edge = -1, Angle = p.Angle + rng.Gauss(rules.Jitter), Class = p.Class, Depth = p.Depth + 1 });
                for (int side=1;side>=-1;side-=2)
                {
                    double chance = p.Class == StreetClass.Lane ? rules.LaneBranch : rules.StreetBranch;
                    if (rng.NextDouble() >= chance) continue;
                    var cls = p.Class == StreetClass.Street && rng.NextDouble() < rules.LocalShare ? StreetClass.Lane : p.Class;
                    heap.Push(new Proposal
                    {
                        Priority = p.Priority + (cls == StreetClass.Lane ? 2.5 : 1) + rng.NextDouble(), Seq = seq++, A = at, Node = end, Edge = -1,
                        Angle = p.Angle + side * Math.PI / 2 + rng.Gauss(rules.Jitter * .6), Class = cls, Depth = p.Depth + 1
                    });
                }
            }
            return made;
        }

        void SeedsAlong(List<Proposal> seeds, Func<StreetEdge, bool> which, double step, double sideChance, Func<CityPoint, bool> within, StreetClass cls)
        {
            seeds.Clear();
            int count = Graph.Edges.Count;
            for (int id = 0; id < count; id++)
            {
                var e = Graph.Edges[id];
                if (!e.Alive || !which(e)) continue;
                CityPoint a = Graph.PA(e), b = Graph.PB(e);
                double len = CityPoint.Distance(a, b);
                // Short fragments cannot seed a branch. Inspect their
                // junctions only once a street is long enough to qualify.
                if (len < 40) continue;
                if(Era>=4 && (e.Bridge || Graph.IsSlipArm(e,e.A) || Graph.IsSlipArm(e,e.B)))continue;
                bool collector=Era>=4 && e.Class>=StreetClass.Arterial;
                var branch=collector?StreetClass.Street:cls;
                int n = Math.Max(1, (int)Math.Round(len / (collector?CollectorPitch:step)));
                double angle = 0;
                bool measured = false;
                for (int i = 0; i < n; i++)
                {
                    double t = (i + .5 + (rng.NextDouble() - .5) * (collector?.16:.4)) / n;
                    if (t <= .08 || t >= .92) continue;
                    var p = CityPoint.Lerp(a, b, t);
                    if (!within(p)) continue;
                    for (int side=1;side>=-1;side-=2)
                        if (rng.NextDouble() < sideChance)
                        {
                            if (!measured) { angle = (b - a).Angle; measured = true; }
                            seeds.Add(new Proposal { Priority = rng.NextDouble(), Seq = seq++, A = p, Node = -1, Edge = id, Angle = angle + side * Math.PI / 2 + rng.Gauss(.08), Class = branch });
                        }
                }
            }
            // deterministic shuffle
            for (int i = seeds.Count - 1; i > 0; i--) { int j = (int)(rng.NextDouble() * (i + 1)); (seeds[i], seeds[j]) = (seeds[j], seeds[i]); }
        }

        Rules RulesFor(int era, double radius)
        {
            double w = Math.Max(30, radius * .1);
            Func<CityPoint, double> pot = p =>
            {
                double dc = CityPoint.Distance(p, C);
                return Sig(dc, radius, w) + .6 * Math.Exp(-Field.TrunkDistanceAt(p) / 90) * Sig(dc, radius * 1.35, w)
                       + .3 * Math.Exp(-Field.WaterDistanceAt(p) / 100) * Sig(dc, radius * 1.2, w);
            };
            var r = new Rules { Potential = pot };
            if (era <= 3) { r.LaneMin = 28; r.LaneMax = 50; r.StreetMin = 50; r.StreetMax = 85; r.Jitter = .3; r.LaneBranch = .3; r.StreetBranch = .5; }
            // modern growth: longer, straighter streets laid out by surveyors, fewer lanes
            else { r.LaneMin = 50; r.LaneMax = 70; r.StreetMin = 80; r.StreetMax = 120; r.Jitter = .07; r.LaneBranch = .15; r.StreetBranch = .55; r.LocalShare=.62; }
            r.Allowed = p =>
            {
                int k = Field.Index(p);
                if (k < 0 || Field.Water[k] || Field.Steep[k]) return false;
                byte f = Field.Flags[k];
                if ((f & CityField.Core) != 0 && Site.Form == CityForm.Grid) return false;
                if ((f & (CityField.Grid | CityField.Super)) != 0) return false;
                if (era >= 5 && (f & CityField.Ring) == 0) return false;
                return true;
            };
            return r;
        }

        void Expand()
        {
            if (Era <= 0)
            {
                // a tribe keeps to its stockade; when it outgrows it, a daughter hamlet is founded nearby
                if (Site.District != null) return;
                int wanted = Math.Max(0, Math.Min(8, (Population - 600) / 900));
                for (int tries = 0; Hamlets.Count < wanted && tries < 40; tries++) FoundHamlet();
                return;
            }
            double target = TargetArea(Era, Population);
            double radius = Math.Sqrt(target / Math.PI);
            var rules = RulesFor(Era, radius);
            // Scratch space lasts for one expansion, even on a small
            // peninsula where several rounds exhaust the available land.
            var seeds=new List<Proposal>();
            // Only the new street stamps change the urban footprint in
            // this loop. Start fresh after each census or transition.
            int urban = Field.Count(CityField.Urban);
            int idle = 0;
            for (int round = 0; round < 40 && urban * Field.Cell * Field.Cell < target && idle < 3; round++)
            {
                double reach = radius * 1.15;
                SeedsAlong(seeds, e => e.Class <= StreetClass.Trunk,
                    Era <= 3 ? 45 : 60, .35, p => CityPoint.Distance(p, C) < reach && rules.Allowed(p), rng.NextDouble() < .5 ? StreetClass.Street : StreetClass.Lane);
                int made = GrowFrom(seeds, Math.Max(40, (int)(target / 20000)), rules, out int added);
                urban += added;
                idle = made == 0 ? idle + 1 : 0;
            }
            if (Era >= 5) ExpandMetropolis(target,seeds);
        }

        void ExpandMetropolis(double target,List<Proposal> seeds)
        {
            // superblocks: straight interior streets off the arterial grid, few dead ends
            var super = new Rules
            {
                LaneMin = 55, LaneMax = 85, StreetMin = 90, StreetMax = 140, Jitter = .06, LaneBranch = .15, StreetBranch = .45, LocalShare=.65, MaxDepth = 5,
                Potential = p => 1, Allowed = p => Field.Has(p, CityField.Super) && !Field.IsBlocked(p)
            };
            for (int round = 0; round < 6; round++)
            {
                SeedsAlong(seeds, e => e.Era == 5 && e.Class == StreetClass.Arterial, CollectorPitch, .7, p => Field.Has(p, CityField.Super), StreetClass.Street);
                if (GrowFrom(seeds, 400, super, out _) == 0) break;
            }
            // suburbs: curving roads along the radials outside the expressway ring
            double radius = Math.Sqrt(target / Math.PI) * 1.25;
            var suburb = new Rules
            {
                LaneMin = 30, LaneMax = 50, StreetMin = 50, StreetMax = 80, Jitter = .5, LaneBranch = .25, StreetBranch = .45, MaxDepth = 9,
                Potential = p => Sig(CityPoint.Distance(p, C), radius, radius * .1) * (.4 + .6 * Math.Exp(-Field.TrunkDistanceAt(p) / 400)),
                Allowed = p => !Field.Has(p, CityField.Ring) && !Field.IsBlocked(p)
            };
            for (int round = 0; round < 6; round++)
            {
                SeedsAlong(seeds, SuburbanFrontage,
                    160, .25, p => !Field.Has(p, CityField.Ring) && CityPoint.Distance(p, C) < radius, StreetClass.Street);
                if (GrowFrom(seeds, 150, suburb, out _) == 0) break;
            }
        }

        void RestampUrban()
        {
            foreach (var e in Graph.Edges)
                if (e.Alive && e.Class <= StreetClass.Arterial)
                    Field.StampSegment(CityField.Urban, Graph.PA(e), Graph.PB(e), e.Class == StreetClass.Lane ? 40 : 45);
        }

        // ---------------------------------------------------------------- era transitions

        void Transition(int era)
        {
            switch (era)
            {
                case 0:
                    if(Themed)SurveyAxis();
                    FoundTribe();
                    CityLayout.SurveyOrigins(this);
                    break;
                case 1:
                    if(Themed)Market();
                    break;
                case 2:
                    FoundWalledTown();
                    if(!Themed && Origins!=null)CharterSeat();
                    if(Themed)
                    {
                        if(Site.Style==MetropolitanStyle.CastleRail)CastleSpiral();
                        CharterSeat();
                        RecordGates();
                    }
                    break;
                case 3:
                    if(Themed && Population>=30000)DockQuarter();
                    break;
                case 4: Modernise(); break;
                case 5: Metropolis(); break;
            }
        }

        // Clip a straight line to cells where keep(p) holds and insert each run.
        void InsertClipped(CityPoint a, CityPoint b, StreetClass cls, Func<CityPoint, bool> keep, double minRun = 40)
        {
            double len = CityPoint.Distance(a, b); if (len < 1) return;
            // sample every 5 m and always at the far end, so a line reaches the street it is meant to join
            int steps = Math.Max(1, (int)Math.Ceiling(len / 5)); CityPoint? runStart = null; CityPoint prev = a;
            for (int i = 0; i <= steps; i++)
            {
                var p = i == steps ? b : CityPoint.Lerp(a, b, i * 5 / len);
                bool ok = keep(p) && (Graph.Survey == null || !Graph.Survey.StopRoad(p.X,p.Y));
                if(ok && Era>=4 && Graph.Survey!=null && cls<=StreetClass.Arterial)
                    ok=CityAvenueConnections.Landing(Graph,p,(b-a).Normalized,cls);
                if (ok && runStart == null) runStart = p;
                if ((!ok || i == steps) && runStart != null)
                {
                    var end = ok ? p : prev;
                    if (CityPoint.Distance(runStart.Value, end) >= minRun)
                    {
                        if(Themed && Era==4 && parkPerimeter!=null)
                            ClipToPark(runStart.Value,end,cls);
                        else Graph.Insert(runStart.Value, end, cls, (byte)Era);
                    }
                    runStart = null;
                }
                prev = p;
            }
        }

        void InsertRing(List<CityPoint> ring, StreetClass cls)
        {
            for(int i=0;i<ring.Count;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Count];
                if(Graph.Survey!=null && DryLine(a,b)) Graph.Insert(a,b,cls,(byte)Era);
                else InsertClipped(a,b,cls,p=>!Field.IsWater(p),1);
            }
        }

        static List<CityPoint> Scale(List<CityPoint> poly, CityPoint c, double outward)
        {
            var o = new List<CityPoint>(poly.Count);
            foreach (var p in poly) { var d = p - c; double l = d.Length; o.Add(l < 1e-9 ? p : c + d * ((l + outward) / l)); }
            return o;
        }

        // Cut trunk roads at an outline: the part inside is dropped, the part outside ends on the outline (a gate).
        void CutTrunksAt(List<CityPoint> outline, CityWall wall)
        {
            int count = Graph.Edges.Count;
            for (int id = 0; id < count; id++)
            {
                var e = Graph.Edges[id];
                if (!e.Alive || e.Class != StreetClass.Trunk) continue;
                CityPoint a = Graph.PA(e), b = Graph.PB(e);
                bool ia = CityGeometry.Contains(outline, a), ib = CityGeometry.Contains(outline, b);
                if (ia && ib) { e.Alive = false; continue; }
                if (ia == ib) continue;
                for (int i = 0; i < outline.Count; i++)
                    if (CityGeometry.Intersect(a, b, outline[i], outline[(i + 1) % outline.Count], out double t, out _))
                    {
                        var x = CityPoint.Lerp(a, b, t);
                        e.Alive = false;
                        Graph.Insert(ia ? x : a, ia ? b : x, StreetClass.Trunk, e.Era);
                        wall?.Gates.Add(x);
                        break;
                    }
            }
        }

        // Era 0: a ring ditch and stockade (环壕聚落), an open ground in the middle with the great house, huts in
        // rings facing it, and trodden paths. Sized for a few hundred people however many are counted at first.
        void FoundTribe()
        {
            double r = Math.Sqrt(TargetArea(0, Math.Max(200, Math.Min(Population, 600))) / Math.PI);
            r = Math.Max(60, Math.Min(105, r));
            StockadeRadius = r;
            Stockade = new List<CityPoint>();
            for (int b = 0; b < 48; b++)
            {
                var dir = CityPoint.FromAngle(2 * Math.PI * b / 48); double rr = r;
                while (rr > r * .5 && Field.IsBlocked(C + dir * rr)) rr -= 4;
                Stockade.Add(C + dir * rr);
            }
            if (Constrained(r+5))
                Stockade=Foothold(r,true,out _) ?? Stockade;
            var wall = new CityWall { Era = 0, Outline = Stockade };
            if (Site.Twins.Length!=0) JoinStockades(wall);
            wall.Gates.AddRange(Crossings(Stockade, StreetClass.Trunk));
            if(wall.Gates.Count==0 && Site.Terrain!=null) wall.Gates.Add(Stockade[0]);
            Walls.Add(wall);
            Func<CityPoint, bool> dry = p => !Field.IsBlocked(p) && CityGeometry.Contains(Stockade, p);
            foreach (double share in Themed ? new[] { .53 } : new[] { .26, .53, .75 })
            {
                var ring = new List<CityPoint>();
                for (int b = 0; b < 32; b++) ring.Add(C + CityPoint.FromAngle(2 * Math.PI * b / 32, r * share));
                for (int i = 0; i < ring.Count; i++) InsertClipped(ring[i], ring[(i + 1) % ring.Count], StreetClass.Lane, dry, 4);
            }
            Field.FillPolygon(CityField.Urban, Stockade);
        }

        void FoundHamlet()
        {
            // a dry spot a few minutes' walk from the first stockade, clear of the tracks and of other hamlets
            double a = rng.Range(0, 2 * Math.PI), d = StockadeRadius + rng.Range(230, 270 + 92 * Math.Sqrt(Hamlets.Count + 1)), r = rng.Range(42, 60);
            var centre = C + CityPoint.FromAngle(a, d);
            for (int b = 0; b < 16; b++) if (Field.IsBlocked(centre + CityPoint.FromAngle(2 * Math.PI * b / 16, r + 8))) return;
            if (Field.TrunkDistanceAt(centre) < r + 16) return;
            foreach (var h in Hamlets) if (CityPoint.Distance(h.Centre, centre) < h.Radius + r + 138) return;
            var outline = new List<CityPoint>();
            for (int b = 0; b < 28; b++) outline.Add(centre + CityPoint.FromAngle(2 * Math.PI * b / 28, r));
            // its gate faces the nearest track, and a path leads there
            CityPoint nearest = C; double best = double.MaxValue;
            foreach (var e in Graph.Edges)
            {
                if (!e.Alive || e.Class != StreetClass.Trunk) continue;
                double dist = CityGeometry.SegmentDistance(centre, Graph.PA(e), Graph.PB(e), out double t);
                if (dist < best) { best = dist; nearest = CityPoint.Lerp(Graph.PA(e), Graph.PB(e), t); }
            }
            var toTrack = (nearest - centre).Normalized;
            // A 10 m cell can lose a whole tributary. Sample the approach,
            // the lane ring and the fence before allocating any households.
            if(Site.Terrain is ICityRoadSurvey chart && chart.StreetGround is ICityGroundLimits shore)
            {
                bool ClearRun(CityPoint p,CityPoint q,double setback)
                {
                    int n=(int)Math.Ceiling((q-p).Length/1.25);
                    var side=(q-p).Normalized.Perp*setback;
                    bool Dry(CityPoint v)=>!shore.IsWater(v.X,v.Y) && !shore.IsSteep(v.X,v.Y);
                    for(int k=0;k<=n;k++)
                    {
                        var at=n==0 ? p : CityPoint.Lerp(p,q,(double)k/n);
                        if(!Dry(at) || !Dry(at+side) || !Dry(at-side))return false;
                    }
                    return true;
                }
                if(best==double.MaxValue || !ClearRun(centre,nearest,1.55))return;
                for(int k=0;k<outline.Count;k++)
                    if(!ClearRun(outline[k],outline[(k+1)%outline.Count],1.88))return;
                var previous=centre+new CityPoint(r*.45,0);
                for(int k=1;k<=20;k++)
                {
                    var next=centre+CityPoint.FromAngle(2*Math.PI*k/20,r*.45);
                    if(!ClearRun(previous,next,1.55))return;
                    previous=next;
                }
            }
            var hamlet = new Hamlet { Centre = centre, Radius = r, Outline = outline, Gate = centre + toTrack * r };
            Hamlets.Add(hamlet);
            var wall = new CityWall { Era = 0, Outline = outline }; wall.Gates.Add(hamlet.Gate);
            Walls.Add(wall);
            InsertClipped(centre + toTrack * (r * .25), nearest, StreetClass.Lane, p => !Field.IsBlocked(p), 6);
            var ring = new List<CityPoint>();
            for (int b = 0; b < 20; b++) ring.Add(centre + CityPoint.FromAngle(2 * Math.PI * b / 20, r * .45));
            for (int i = 0; i < ring.Count; i++) Graph.Insert(ring[i], ring[(i + 1) % ring.Count], StreetClass.Lane, 0);
            Field.FillPolygon(CityField.Urban, outline);
        }

        void FoundWalledTown()
        {
            // the town is laid out over the old stockade; the daughter hamlets lose their fences and become ordinary quarters
            foreach (var old in Walls) if (old.Era == 0) old.Demolished = true;
            if(Origins!=null)
            {
                // Keep the public buildings and the approach roads. The
                // narrow paths around the old hearth are not title deeds.
                double r=StockadeRadius*.8;
                Graph.Kill(e=>e.Era==0 && e.Class==StreetClass.Lane &&
                    (Graph.PA(e)-C).Length<r && (Graph.PB(e)-C).Length<r);
                ReserveCouncilFrontage();
            }
            Stockade = null; Hamlets.Clear();
            // a walled town is planned for the city it means to become, not for the village it is
            double area = TargetArea(2, Math.Max((int)(8000 * Site.FoundingScale), (int)(Population * 1.5 + 4000 * Site.FoundingScale))) * .8;
            var wall = new CityWall { Era = 2 };
            double radius=Math.Sqrt(area/Math.PI);
            if(Constrained(radius*(Site.Form==CityForm.Grid?1.38:1.12)) &&
                Foothold(radius,false,out var axis,reserveQuay:true) is List<CityPoint> shoreline)
            {
                // A historic quarter boxed in by the shore cannot be widened to
                // motorway dimensions without demolishing most of its frontage.
                Graph.LimitedFrontage=Math.Abs(CityGeometry.SignedArea(shoreline))<area*.68;
                PlanByShore(wall,shoreline,axis);
                return;
            }
            if (Site.Form == CityForm.Grid)
            {
                double w = Math.Sqrt(area * 1.2), h = area / w;
                // slide the planned rectangle onto the driest spot near the crossroads
                CityPoint best = C; double bestScore = -1;
                for (int dx = -4; dx <= 4; dx++)
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        var c = C + new CityPoint(dx * 40, dy * 40); int dry = 0;
                        for (int i = 0; i < 15; i++) for (int j = 0; j < 15; j++)
                                if (!Field.IsBlocked(c + new CityPoint((i / 14.0 - .5) * w, (j / 14.0 - .5) * h))) dry++;
                        double score = dry / 225.0 - Math.Sqrt(dx * dx + dy * dy) * .004;
                        if (score > bestScore) { bestScore = score; best = c; }
                    }
                double x0 = best.X - w / 2, x1 = best.X + w / 2, y0 = best.Y - h / 2, y1 = best.Y + h / 2;
                Core = new List<CityPoint> { new CityPoint(x0, y0), new CityPoint(x1, y0), new CityPoint(x1, y1), new CityPoint(x0, y1) };
                if(!Themed && Origins==null)
                {
                    Graph.Kill(e => e.Class != StreetClass.Trunk && CityGeometry.Contains(Core, CityPoint.Lerp(Graph.PA(e), Graph.PB(e), .5)));
                    CutTrunksAt(Core, wall);
                }
                else wall.Gates.AddRange(Crossings(Core,StreetClass.Trunk));
                int nx = Math.Max(3, (int)Math.Round(w / 128)), ny = Math.Max(3, (int)Math.Round(h / 104));
                if (nx % 2 == 0) nx++;
                if (ny % 2 == 0) ny++;
                double sx = w / nx, sy = h / ny;
                // palace: the block north of the centre on the main axis (坊市: 宫城居北)
                int pc = nx / 2, pr = ny / 2 - 1;
                Palace = new List<CityPoint> { new CityPoint(x0 + pc * sx, y0 + pr * sy), new CityPoint(x0 + (pc + 1) * sx, y0 + pr * sy), new CityPoint(x0 + (pc + 1) * sx, y0 + (pr + 1) * sy), new CityPoint(x0 + pc * sx, y0 + (pr + 1) * sy) };
                // streets run along the palace's edges but not through it
                var palaceInside = new List<CityPoint> { Palace[0] + new CityPoint(2, 2), Palace[1] + new CityPoint(-2, 2), Palace[2] + new CityPoint(-2, -2), Palace[3] + new CityPoint(2, -2) };
                Func<CityPoint, bool> keep = p => !Field.IsWater(p) && !CityGeometry.Contains(palaceInside, p);
                InsertRing(Core, StreetClass.Street);
                var avenueX = x0 + (pc + .5) * sx; var avenueY = y0 + (ny / 2 + .5) * sy;
                for (int i = 1; i < nx; i++) InsertClipped(new CityPoint(x0 + i * sx, y0), new CityPoint(x0 + i * sx, y1), StreetClass.Street, keep, 20);
                for (int j = 1; j < ny; j++) InsertClipped(new CityPoint(x0, y0 + j * sy), new CityPoint(x1, y0 + j * sy), StreetClass.Street, keep, 20);
                InsertClipped(new CityPoint(avenueX, y0), new CityPoint(avenueX, y1), StreetClass.Arterial, keep, 20);
                InsertClipped(new CityPoint(x0, avenueY), new CityPoint(x1, avenueY), StreetClass.Arterial, keep, 20);
                wall.Gates.Add(new CityPoint(avenueX, y0)); wall.Gates.Add(new CityPoint(avenueX, y1)); wall.Gates.Add(new CityPoint(x0, avenueY)); wall.Gates.Add(new CityPoint(x1, avenueY));
                // a cross lane through every ward (坊内十字街)
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < ny; j++)
                    {
                        var mid = new CityPoint(x0 + (i + .5) * sx + rng.Range(-6, 6), y0 + (j + .5) * sy + rng.Range(-6, 6));
                        if (CityGeometry.Contains(Palace, mid) || Math.Abs(mid.X - avenueX) < sx * .3 || Math.Abs(mid.Y - avenueY) < sy * .3) continue;
                        InsertClipped(new CityPoint(x0 + i * sx, mid.Y), new CityPoint(x0 + (i + 1) * sx, mid.Y), StreetClass.Lane, keep, 20);
                        InsertClipped(new CityPoint(mid.X, y0 + j * sy), new CityPoint(mid.X, y0 + (j + 1) * sy), StreetClass.Lane, keep, 20);
                    }
            }
            else
            {
                double r = Math.Sqrt(area / Math.PI);
                if (Site.Form == CityForm.Organic)
                {
                    // no plan: wall round what has already grown, at least the target radius
                    var urban = Field.Mask(k => (Field.Flags[k] & CityField.Urban) != 0);
                    Core = Field.RadialOutline(C, Field.Morph(Field.Morph(urban, 5), -3), r * 1.3, 80, r * .8, 90);
                }
                else
                {
                    Core = new List<CityPoint>();
                    for (int b = 0; b < 64; b++)
                    {
                        var dir = CityPoint.FromAngle(2 * Math.PI * b / 64); double rr = r;
                        while (rr > r * .4 && Field.IsBlocked(C + dir * rr)) rr -= 5;
                        Core.Add(C + dir * rr);
                    }
                }
                Core = CityGeometry.Chaikin(CityGeometry.Simplify(Core, 8), 1);
                if (!Themed && Origins==null && Site.Form == CityForm.Radial)
                {
                    Graph.Kill(e => e.Class != StreetClass.Trunk && e.Era <= 1 && CityGeometry.Contains(Core, CityPoint.Lerp(Graph.PA(e), Graph.PB(e), .5)));
                    CutTrunksAt(Core,wall);
                }
                InsertRing(Core, StreetClass.Street);
                double plaza = Math.Max(30, r * .1);
                Palace = new List<CityPoint>();
                for (int b = 0; b < 8; b++) Palace.Add(C + CityPoint.FromAngle(Math.PI * 2 * b / 8 + Math.PI / 8, plaza));
                if (Site.Form == CityForm.Radial && !Themed)
                {
                    Graph.InsertPolyline(Palace, StreetClass.Street, 2, true);
                    var mid = new List<CityPoint>();
                    for (int b = 0; b < 40; b++) mid.Add(C + CityPoint.FromAngle(2 * Math.PI * b / 40, r * .55));
                    Func<CityPoint, bool> keep = p => !Field.IsWater(p);
                    for (int i = 0; i < mid.Count; i++) InsertClipped(mid[i], mid[(i + 1) % mid.Count], StreetClass.Street, keep, 5);
                    var bearings = new List<double>();
                    foreach (var t in Site.Trunks) if (t.Length > 1) bearings.Add((t[1] - t[0]).Angle);
                    for (int b = 0; b < 8; b++) { double a = 2 * Math.PI * b / 8 + Math.PI / 8; bool near = false; foreach (var tb in bearings) near |= Math.Abs(Math.IEEERemainder(a - tb, 2 * Math.PI)) < .3; if (!near) bearings.Add(a); }
                    foreach (double a in bearings) InsertClipped(C + CityPoint.FromAngle(a, plaza), C + CityPoint.FromAngle(a, r + 2), StreetClass.Arterial, p => !Field.IsWater(p) && CityGeometry.Contains(Core, p) || CityPoint.Distance(p, C) < r, 10);
                }
            }
            Field.FillPolygon(CityField.Core, Core);
            wall.RingStreet = Core;
            wall.Outline = Scale(Core, C, 7);
            if (wall.Gates.Count == 0) wall.Gates.AddRange(Crossings(Core, StreetClass.Street));
            Walls.Add(wall);
            OldRadius = MaxDistance(Core);
        }

        double MaxDistance(List<CityPoint> poly) { double m = 0; foreach (var p in poly) m = Math.Max(m, CityPoint.Distance(p, C)); return m; }

        List<CityPoint> Crossings(List<CityPoint> outline, StreetClass min)
        {
            var o = new List<CityPoint>();
            double winding=CityGeometry.SignedArea(outline)>=0?-1:1;
            List<CityBridge> decks=null;
            foreach (var e in Graph.Edges)
            {
                if (!e.Alive || e.Class < min || e.Class == StreetClass.Rail) continue;
                for (int i = 0; i < outline.Count; i++)
                    if (CityGeometry.Intersect(Graph.PA(e), Graph.PB(e), outline[i], outline[(i + 1) % outline.Count], out double t, out _))
                    {
                        var at=CityPoint.Lerp(Graph.PA(e),Graph.PB(e),t);
                        var outside=(outline[(i+1)%outline.Count]-outline[i]).Normalized.Perp*winding;
                        var axis=(Graph.PB(e)-Graph.PA(e)).Normalized;
                        if(CityStreetWallPlan.LandExit(Graph,Site.Terrain,at,axis,outside,ref decks))
                            o.Add(at);
                        break;
                    }
            }
            return o;
        }

        // Era 3: once the suburbs outside the outermost wall have outgrown what it encloses, wall them in too
        // (外郭), up to three rings in all.
        void MaybeOuterWall()
        {
            int rings = 0; CityWall last = null;
            foreach (var w in Walls) if (w.Era >= 2) { rings++; last = w; }
            if (rings == 0 || rings >= 3 || Core == null) return;
            var innermost = last.RingStreet;
            double coreArea = Math.Abs(CityGeometry.SignedArea(innermost));
            if (UrbanArea - coreArea < coreArea * 1.2) return;
            if (terrainBound || Site.Terrain is ICityGroundLimits)
            {
                // Leave a constrained waterfront alone when the outskirts don't have
                // enough contiguous ground for a second, independently gated ring.
                double radius = Math.Sqrt(UrbanArea*1.28/Math.PI);
                var rim = Foothold(radius,false,out _);
                if (rim==null || Math.Abs(CityGeometry.SignedArea(rim))<coreArea*1.55) return;
                var outer = new CityWall { Era=3 };
                rim=ShoreWall(rim,outer,true);
                double shoulder=Graph.LimitedFrontage ? 5.36 : 11.18;
                if(!SeparateRings(innermost,rim,shoulder*2+4) ||
                   !SeparateRings(last.Outline,outer.Outline,7.5))return;
                outer.RingStreet=rim;
                for(int i=0;i<outer.Outline.Count;i++)
                    if(!DryLine(outer.Outline[i],outer.Outline[(i+1)%outer.Outline.Count])) return;
                outer.Gates.AddRange(Crossings(rim,StreetClass.Street));
                if (outer.Gates.Count<3) return;
                InsertRing(rim,StreetClass.Street);
                Field.FillPolygon(CityField.Outer,rim);
                Walls.Add(outer);
                OldRadius=MaxDistance(rim);
                return;
            }
            var urban = Field.Mask(k => (Field.Flags[k] & (CityField.Urban | CityField.Core)) != 0);
            var closed = Field.Morph(Field.Morph(urban, 6), -4);
            double coreR = MaxDistance(innermost);
            var outline = Field.RadialOutline(C, closed, MaxRadius, 90, 0, 120);
            // keep the outer wall clear of the inner one
            for (int i = 0; i < outline.Count; i++)
            {
                var d = outline[i] - C; double l = d.Length; var dir = d.Normalized;
                double inner = 0;
                for (double s = 0; s < coreR * 1.5; s += 5) if (CityGeometry.Contains(innermost, C + dir * s)) inner = s;
                if (l < inner + 70) outline[i] = C + dir * (inner + 70);
            }
            outline = CityGeometry.Chaikin(CityGeometry.Simplify(outline, 30), 2);
            var wall = new CityWall { Era = 3, RingStreet = outline, Outline = Scale(outline, C, 7) };
            wall.Gates.AddRange(Crossings(outline, StreetClass.Street));
            InsertRing(outline, StreetClass.Street);
            Field.FillPolygon(CityField.Outer, outline);
            Walls.Add(wall);
            OldRadius = MaxDistance(outline);
        }

        // Era 4: walls come down and become ring roads; rail, station, bridges, a planned grid district, industry.
        void Modernise()
        {
            if(Site.Terrain is ICityRoadSurvey source && source.StreetGround!=null)
            {
                Graph.Survey=source.StreetGround;
                Graph.Water=Graph.Survey.IsWater;
                if(Graph.Survey is ICityStreetGround surface)
                    Graph.Blocked=(x,y)=>!Field.Inside(new CityPoint(x,y)) || surface.BlocksStreet(x,y);
                else
                    Graph.Blocked=(x,y)=>!Field.Inside(new CityPoint(x,y)) || Graph.Survey.StopRoad(x,y) || Graph.Water(x,y);
            }
            var shortcuts=SurveyShortcuts();
            foreach (var wall in Walls)
            {
                wall.Demolished = true;
                var bypassed=BypassedQuays(wall.RingStreet,shortcuts);
                if(Themed && wall.RingStreet!=null)
                    Chronicle.RingRoads.Add(new List<CityPoint>(wall.RingStreet));
                foreach (var e in Graph.Edges)
                {
                    if (!e.Alive || e.Class != StreetClass.Street) continue;
                    var a=Graph.PA(e);var b=Graph.PB(e);
                    if (!OnPolyline(wall.RingStreet,a) || !OnPolyline(wall.RingStreet,b) ||
                        bypassed?.Invoke((a+b)*.5)==true) continue;
                    // Removing the rampart releases the wall, not the old
                    // workshops on its frontage. Keep the street connected
                    // at its former width where a boulevard would hit one.
                    double shoulder=Graph.PavedHalfWidth(StreetClass.Arterial)+.18;
                    if(Graph.Reserves?.Blocked(a,b,shoulder)!=true)e.Class=StreetClass.Arterial;
                }
            }
            OldRadius = Math.Max(OldRadius, UrbanRadius(.9));
            ResolveDualBankBoulevards();
            Bridges();
            Railway();
            if(Themed && Site.Style==MetropolitanStyle.Boulevards)Boulevards();
            GridDistrict();
            CityAvenueConnections.Weave(Graph,Era);
            ResolveDualBankBoulevards();
            if(Themed)CityLayout.ReserveMonuments(this);
            PromoteCollectors();
            // industry along the railway and the riverside downstream of town, outside the old walls
            if (!double.IsNaN(RailBearing))
                for (int k = 0; k < Field.Flags.Length; k++)
                {
                    if (Field.Water[k] || Field.Steep[k] || (Field.Flags[k] & (CityField.Core | CityField.Outer | CityField.Grid)) != 0) continue;
                    var p = Field.CentreOf(k);
                    double dc = CityPoint.Distance(p, C); if (dc > OldRadius * 2.2) continue;
                    double rail = RailDistance(p);
                    bool riverside = Field.WaterDistance[k] < 220 && Math.Abs(Math.IEEERemainder((p - C).Angle - RailBearing, 2 * Math.PI)) < 1.2 && dc > OldRadius;
                    if (rail < 160 || riverside) Field.Set(k, CityField.Industry);
                }
        }

        bool OnPolyline(List<CityPoint> line, CityPoint p)
        {
            if (line == null) return false;
            double left=p.X-.5,right=p.X+.5,bottom=p.Y-.5,top=p.Y+.5;
            for(int i=0;i<line.Count;i++)
            {
                var a=line[i];var b=line[(i+1)%line.Count];
                if(a.X<left && b.X<left || a.X>right && b.X>right ||
                   a.Y<bottom && b.Y<bottom || a.Y>top && b.Y>top)continue;
                if(CityGeometry.SegmentDistance(p,a,b,out _)<.5)return true;
            }
            return false;
        }

        double UrbanRadius(double share)
        {
            var d = new List<double>();
            for (int k = 0; k < Field.Flags.Length; k++) if ((Field.Flags[k] & CityField.Urban) != 0) d.Add(CityPoint.Distance(Field.CentreOf(k), C));
            if (d.Count == 0) return 0;
            d.Sort(); return d[(int)Math.Min(d.Count - 1, d.Count * share)];
        }

        CityPoint railA, railB;
        double RailDistance(CityPoint p) => double.IsNaN(RailBearing) ? 1e9 : CityGeometry.SegmentDistance(p, railA, railB, out _);

        void Bridges(bool straitsOnly=false)
        {
            var coast=Graph.Survey as ICityCoastalGround;
            if(straitsOnly && coast==null)return;
            var picked = new List<double>();
            var heads = new List<CityPoint>();
            foreach(var span in CityBridgeSurvey.Build(Graph,Era)) { heads.Add(span.Start);heads.Add(span.End); }
            double spacing=CityBridgeLandings.Spacing(Graph);
            var ground=CityBridgeAlignment.Ground(Graph);
            bool CloseToBridge(CityPoint point)
            {
                foreach(var anchor in heads)if(CityPoint.Distance(anchor,point)<spacing)return true;
                return false;
            }
            var candidates = new List<(double width, double angle, double d0, double d1,bool sea)>();
            double reach=straitsOnly ? Math.Min(Site.HalfExtent-12, Math.Max(OldRadius*2,UrbanRadius(.95)+120)) : OldRadius*1.6;
            for (int b = 0; b < 72; b++)
            {
                double a = 2 * Math.PI * b / 72; var dir = CityPoint.FromAngle(a);
                double d0 = -1, d1 = -1;
                bool marine=false;
                for (double r = 0; r < reach; r += 3)
                {
                    var sample=C+dir*r;
                    bool w = Graph.Survey?.IsWater(sample.X,sample.Y) ?? Field.IsWater(sample);
                    if(w && coast!=null && coast.IsSea(sample.X,sample.Y))marine=true;
                    if (w && d0 < 0) d0 = r;
                    if (!w && d0 >= 0) { d1 = r; break; }
                }
                if (d0 < 0 || d1 < 0 || d1 - d0 > 400 || straitsOnly && !marine) continue;
                candidates.Add((d1 - d0, a, d0, d1,marine));
            }
            // trunks already ford/bridge the river
            foreach (var e in Graph.Edges) if (e.Alive && e.Bridge) picked.Add((CityPoint.Lerp(Graph.PA(e), Graph.PB(e), .5) - C).Angle);
            candidates.Sort((x, y) => x.width.CompareTo(y.width));
            int built = 0;
            foreach (var c in candidates)
            {
                bool near = false; foreach (double a in picked) near |= Math.Abs(Math.IEEERemainder(a - c.angle, 2 * Math.PI)) < .45;
                if (near) continue;
                var dir = CityPoint.FromAngle(c.angle);
                var leftBank=C+dir*c.d0; var rightBank=C+dir*c.d1;
                if(CloseToBridge(leftBank) || CloseToBridge(rightBank))continue;
                // Rays locate candidate channels only. Resolve both banks
                // and a pair of served, dry approaches before inserting any
                // geometry. Recheck spacing after sliding to a narrower site.
                if(!CityBridgeAlignment.FindOrthogonalSpan(ground,leftBank,rightBank,
                    Graph.PavedHalfWidth(StreetClass.Arterial),out var span,allowSea:c.sea) ||
                   CloseToBridge(span.First) || CloseToBridge(span.Last) ||
                   !CityBridgeLandings.Connect(Graph,span,(byte)Era,out var first,out var last))continue;
                picked.Add(c.angle);
                heads.Add(first);heads.Add(last);heads.Add(span.First);heads.Add(span.Last);
                if (++built >= 2) break;
            }
        }

        void GridDistrict()
        {
            double inner = OldRadius + 60, outer = inner + Math.Max(500, OldRadius * .9);
            double bestScore = -1, bestA = 0;
            for (int b = 0; b < 24; b++)
            {
                double a = 2 * Math.PI * b / 24;
                if (!double.IsNaN(RailBearing) && Math.Abs(Math.IEEERemainder(a - RailBearing, 2 * Math.PI)) < 1.0) continue;
                int free = 0;
                for (double r = inner; r < outer; r += 40)
                    for (double da = -.7; da <= .7; da += .1)
                    {
                        var p = C + CityPoint.FromAngle(a + da, r); int k = Field.Index(p);
                        if (k >= 0 && !Field.Water[k] && !Field.Steep[k] && (Field.Flags[k] & (CityField.Urban | CityField.Outer)) == 0) free++;
                    }
                double score=free;
                if(Themed)
                {
                    double alignment=CityPoint.Dot(CityPoint.FromAngle(a),Chronicle.Axis);
                    score*=1+alignment*(Site.Style==MetropolitanStyle.Manhattan?.65:.22);
                }
                if (score > bestScore) { bestScore = score; bestA = a; }
            }
            var urban = Field.Mask(k => (Field.Flags[k] & (CityField.Urban | CityField.Outer | CityField.Core)) != 0);
            var keepOut = Field.Morph(urban, 3);
            for (int k = 0; k < Field.Flags.Length; k++)
            {
                if (Field.Water[k] || Field.Steep[k] || keepOut[k]) continue;
                var p = Field.CentreOf(k); var d = p - C; double r = d.Length;
                if (r < inner || r > outer || Math.Abs(Math.IEEERemainder(d.Angle - bestA, 2 * Math.PI)) > .8) continue;
                if (RailDistance(p) < 40 || Field.WaterDistance[k] < 30) continue;
                Field.Set(k, CityField.Grid);
            }
            // a planned extension follows the old town's grid when there is one, otherwise it faces the town
            double axis = Site.Form == CityForm.Grid ? Math.Round(bestA / (Math.PI / 2)) * (Math.PI / 2) : bestA;
            bool avenues=Themed && Site.Style==MetropolitanStyle.Manhattan;
            CityPoint u = avenues?Chronicle.Axis:CityPoint.FromAngle(axis), v = u.Perp;
            if(avenues)ReserveCentralPark(inner,outer,CityPoint.FromAngle(bestA));
            Func<CityPoint, bool> inGrid = p => Field.Has(p, CityField.Grid);
            int line = 0;
            for (double s = -outer; s <= outer; s += avenues?78:125, line++)
                InsertClipped(C + u * s - v * outer * 1.2, C + u * s + v * outer * 1.2, line % 3 == 1 ? StreetClass.Arterial : StreetClass.Street, inGrid);
            line = 0;
            for (double s = -outer * 1.2; s <= outer * 1.2; s += avenues?212:150, line++)
                InsertClipped(C + v * s - u * outer * 1.2, C + v * s + u * outer * 1.2, line % 3 == 0 ? StreetClass.Arterial : StreetClass.Street, inGrid);
        }

        // Era 5: expressway ring, radial expressways, superblock arterial grid, CBD, parks.
        void Metropolis()
        {
            Bridges(true);
            double target = TargetArea(5, Population);
            double rr = Math.Max(UrbanRadius(.95) * 1.1, Math.Sqrt(target / Math.PI) * .85);
            rr = Math.Min(rr, Site.HalfExtent * .8);
            Ring = RelaxBelt(rr);
            Field.FillPolygon(CityField.Ring, Ring, false);
            // trunks: arterials inside the ring, expressways outside
            foreach (var e in Graph.Edges)
                if (e.Alive && e.Class == StreetClass.Trunk)
                    e.Class = CityGeometry.Contains(Ring, CityPoint.Lerp(Graph.PA(e), Graph.PB(e), .5)) ? StreetClass.Arterial : StreetClass.Expressway;
            LayBelt(Ring);
            var builtUp = Field.Morph(Field.Mask(k => (Field.Flags[k] & (CityField.Urban | CityField.Core | CityField.Outer | CityField.Grid)) != 0), 4);
            for (int k = 0; k < Field.Flags.Length; k++)
                if ((Field.Flags[k] & CityField.Ring) != 0 && !Field.Water[k] && !Field.Steep[k] && !builtUp[k] && RailDistance(Field.CentreOf(k)) > 40)
                    Field.Set(k, CityField.Super);
            var oldTown = Field.Morph(Field.Mask(k => (Field.Flags[k] & (CityField.Core | CityField.Grid)) != 0), 2);
            Func<CityPoint, bool> arterialOk = p => { int k = Field.Index(p); return k >= 0 && !Field.Water[k] && !Field.Steep[k] && !oldTown[k] && (Field.Flags[k] & CityField.Ring) != 0 && CityPoint.Distance(p, C) < rr - 25; };
            if(Themed)DistrictArteries(rr,arterialOk);
            else
            {
                for (double s = -rr; s <= rr; s += 460) InsertClipped(C + new CityPoint(s + 230, -rr), C + new CityPoint(s + 230, rr), StreetClass.Arterial, arterialOk, 60);
                for (double s = -rr; s <= rr; s += 440) InsertClipped(C + new CityPoint(-rr, s + 220), C + new CityPoint(rr, s + 220), StreetClass.Arterial, arterialOk, 60);
            }
            CityAvenueConnections.Weave(Graph,Era);
            if(Site.Terrain is ICityRoadSurvey)CityBridgeLandings.TrimForeshore(Graph);
            CityAvenueConnections.FinishBelt(Graph);
            ResolveDualBankBoulevards();
            LimitBends();
            // Secure the two levels before suburban side streets subdivide
            // the ramp approaches. Revisit new surface junctions after infill.
            CityAvenueConnections.Interchanges(Graph,Era,true);
            // CBD next to the old town on the station side
            double bearing = Station.HasValue ? (Station.Value - C).Angle : 0;
            CityPoint cbd = C + CityPoint.FromAngle(bearing, OldRadius * .6);
            for (int i = 0; i < 60 && Core != null && CityGeometry.Contains(Core, cbd); i++) cbd = cbd + CityPoint.FromAngle(bearing, 20);
            CbdCentre = cbd; CbdRadius = Math.Max(250, OldRadius * .35);
            // A fixed 70 m waterfront setback can convert a whole peninsula into
            // parkland. Use a fraction of hydraulic radius for narrow towns and
            // keep established streets inside their historic ring.
            double waterfront=70;
            if (Core!=null && Core.Count>2)
            {
                double perimeter=0;
                for(int i=0;i<Core.Count;i++)perimeter+=CityPoint.Distance(Core[i],Core[(i+1)%Core.Count]);
                waterfront=Math.Clamp(Math.Abs(CityGeometry.SignedArea(Core))*.52/Math.Max(1,perimeter),6,70);
            }
            for (int k = 0; k < Field.Flags.Length; k++)
                if (!Field.Water[k] && Field.WaterDistance[k] < waterfront && (Field.Flags[k] & CityField.Ring) != 0 &&
                    (!Graph.LimitedFrontage || (Field.Flags[k]&CityField.Core)==0) && CityPoint.Distance(Field.CentreOf(k), C) < OldRadius * 1.25)
                    Field.Set(k, CityField.Park);
        }
    }
}
