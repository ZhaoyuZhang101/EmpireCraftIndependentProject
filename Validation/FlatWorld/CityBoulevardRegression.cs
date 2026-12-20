using System;
using System.Linq;
using Orbis.Flat;

internal static class CityBoulevardRegression
{
    internal sealed class Peninsula : ICityCoastalGround
    {
        readonly double phase;
        public Peninsula(double theta){phase=theta;}
        public bool IsWater(double x,double y)
        {
            double a=y-29*Math.Sin(x/44+phase);
            double width=99+41*Math.Cos(x/53+phase)-.12*x;
            return Math.Abs(a)>width || x>382 ||
                Math.Abs(a+.05*x)<12+4*Math.Cos(x/30) && x>76+18*Math.Sin(y/60);
        }
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || IsWater(x,y);
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool IsSteep(double x,double y)=>x< -305 || (x<-114 && y>67+.12*x);
    }

    sealed class Coast : ICityCoastalGround,ICityRoadSurvey
    {
        public ICityGroundLimits StreetGround=>this;
        readonly double phase;
        readonly int shape;
        public Coast(double theta,int form){phase=theta;shape=form;}
        public bool IsWater(double x,double y){
            double a=y-48*Math.Sin(x/96+phase);
            if(shape==0)return Math.Abs(a)>205+96*Math.Cos(x/121+phase)-.08*x || x>740 ||
                 (Math.Abs(a+.06*x)<28+6*Math.Cos(x/80) && x>145+18*Math.Sin(y/60));
            if(shape==1)return x>300+112*Math.Sin(y/112+phase)+59*Math.Cos(y/71+phase) ||
                 Math.Abs(a-220)<26+12*Math.Cos(x/74) && x> -260+28*Math.Sin(y/60);
            return x*x+1.45*a*a>355*355+70500*Math.Sin(phase+Math.Atan2(y,x)*4) ||
                (Math.Abs(a+.13*x)<12 && x>160+81*Math.Sin(y/130));
        }
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || IsWater(x,y);
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool IsSteep(double x,double y)=>x< -732 || (x<-375 && y>322+.12*x);
    }

    // --city-coast-fragments [count]. Evaluate the final, published plan,
    // including the addresses. A rail crossing isn't a public road junction.
    public static void SurveyCoasts(string[] args)
    {
        CheckClippedBypass();
        CheckUnservedFragments();
        CheckNewDistricts();
        CheckFloodedFords();
        CheckSunkenJunctions();
        CheckBeltOverlays();
        CheckFoundingCorners();
        CheckOccupiedWard();
        CheckOutletWard();
        CheckWardAprons();
        CheckBypassHomes();
        CheckBypassApproach();
        CheckIslandQuay();
        CheckDeferredIslandQuay();
        CheckWorkingQuay();
        CheckRingWidths();
        NoEmptyRimEarLoops();
        CheckWardFronts();
        CheckVacantCorners();
        CheckStationFronts();
        CheckThroughWidths();
        CheckClippedTurn();
        CheckProtectedBend();
        CheckGridArcs();
        CheckOverlappingApproaches();
        CheckTightGridTurns();
        CheckClippedCross();
        CheckForeshoreService();
        int count=args.Length>1?int.Parse(args[1]):160;
        if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));
        int streets=0,addresses=0,bridges=0,express=0,secondary=0,blind=0,empty=0,walks=0,drift=0,stubs=0;
        var bends=new BendSurvey();
        var landings=new CityBridgeRegression.LandingAudit();
        int pairs=0,doubles=0;
        for(int i=0;i<count;i++)
        {
            int shape=i%4,seed=i/4;
            double phase=seed*.47;
            var site=new CitySite{Terrain=shape==3?new Peninsula(phase):new Coast(phase,shape),
                Seed=(ulong)(27+seed*4243),Form=(CityForm)(seed%3),HalfExtent=1200};
            site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
            var city=new CityGrowth(site);
            city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);
            city.Grow(3,9800);city.Grow(4,19600);city.Grow(5,27700);
            var g=city.Graph;
            var layout=CityLayout.Build(city);
            var houses=layout.Lots.SelectMany(l=>l.Buildings).Concat(layout.Facilities).ToArray();
            layout.FinishApproaches(city);
            var snapshot=g.Encode();
            int countWalks=layout.Greenways.Count;
            walks+=countWalks;
            bool changed=layout.FinishApproaches(city)!=0 || !snapshot.SequenceEqual(g.Encode()) ||
                countWalks!=layout.Greenways.Count;
            if(changed || layout.Greenways.Any(line=>{
                int start=g.FindNode(line[0],.05);
                return start<0 || !g.Nodes[start].Edges.Any(id=>g.Edges[id].Alive && g.Edges[id].Class!=StreetClass.Rail);
            }))
            {
                drift++;
                Console.WriteLine($"Street reprint changed or promenade out of reach at coast {i}");
            }
            var nodes=Enumerable.Range(0,g.Nodes.Count).ToArray();
            var degree=new int[nodes.Length];
            int Root(int id)
            {
                while(id!=nodes[id])id=nodes[id]=nodes[nodes[id]];
                return id;
            }
            var roads=g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToList();
            foreach(var e in roads){nodes[Root(e.A)]=Root(e.B);degree[e.A]++;degree[e.B]++;}
            CheckPublishedBends(g,degree,i,bends);
            CheckPublishedBanks(city,i,ref pairs,ref doubles);
            CheckPublishedRim(city,layout,i);
            var parts=roads.GroupBy(e=>Root(e.A)).OrderByDescending(z=>z.Sum(e=>(g.PB(e)-g.PA(e)).Length)).ToArray();
            streets+=roads.Count;
            addresses+=houses.Length;
            bridges+=layout.Bridges.Count;
            foreach(var deck in layout.Bridges)landings.Measure(g,deck,"coast "+i);
            if(parts.Length==0 || houses.Length==0 || layout.Bridges.Any(d=>!g.Edges[d.Edge].Alive))
                throw new Exception($"empty city or bridge without its road at coast {i}");
            foreach(var group in parts.Skip(1))
            {
                secondary++;
                bool served=group.Any(e=>houses.Any(b=>CityGeometry.SegmentDistance(b.Centre,g.PA(e),g.PB(e),out _)<
                    Math.Max(b.Depth,b.Width)*.55+g.PavedHalfWidth(e.Class)+11));
                if(served)continue;
                empty++;
                Console.WriteLine($"No frontage at coast {i}, roads {string.Join(",",group.Select(e=>e.Id))}");
            }
            foreach(var e in roads)
            {
                if(!e.Bridge && e.Class is StreetClass.Arterial or StreetClass.Trunk &&
                    (degree[e.A]==1 || degree[e.B]==1))
                {
                    int leaf=degree[e.A]==1?e.A:e.B;
                    double depth=g.ReachLength(e,leaf,out int hub);
                    if(depth<75 && degree[hub]>=2)
                    {
                        if(++stubs<=12)Console.WriteLine($"Short {e.Class} coast={i} E{e.Era} leaf={g.P(leaf)} length={depth:F1}");
                    }
                }
                if(e.Era!=5 || e.Class!=StreetClass.Expressway)continue;
                express++;
                if(degree[e.A]==1 || degree[e.B]==1)
                {
                    int leaf=degree[e.A]==1?e.A:e.B;
                    double depth=g.ReachLength(e,leaf,out int hub);
                    Console.WriteLine($"Blind belt coast={i} road={e.Id} leaf={g.P(leaf)} hub={g.P(hub)} length={depth:F2}");
                    blind++;
                }
            }
        }
        Console.WriteLine($"Measured two-arm curves: arterial n={bends.Avenues} Rmin={bends.MinAvenue:F3}m "+
            $"expressway n={bends.Belts} Rmin={bends.MinBelt:F3}m");
        Console.WriteLine($"Coastal districts towns={count} roads={streets} buildings={addresses} bridges={bridges} "+
            $"additional districts={secondary} without addresses={empty} beltways={express} blind={blind} "+
            $"walks={walks} stubs={stubs} reprint or access failures={drift}");
        Console.WriteLine($"Published waterfront transects={pairs} double arterials={doubles} empty rim ears=0");
        if(landings.Count>0)Console.WriteLine(landings.Report);
        if(empty!=0 || blind!=0 || drift!=0 || stubs!=0 || doubles!=0 || count>=160 && (express==0 || bridges==0 || secondary==0 || pairs==0))
            throw new Exception("coastal street survey failed: check addresses, ring ends, promenade access and reprints");
    }

    // Use the published roads and an independent one-metre water transect.
    // A narrow strip of land between two separate channels is not a river.
    static void CheckPublishedBanks(CityGrowth city,int key,ref int pairs,ref int doubles)
    {
        var g=city.Graph;
        ICityTerrain water=g.Survey??city.Site.Terrain;
        if(water==null)return;
        bool Wet(CityPoint p)=>water.IsWater(p.X,p.Y);
        foreach(var e in g.Edges)
        {
            if(!e.Alive || e.Bridge || e.Class!=StreetClass.Arterial)continue;
            var a=g.PA(e);var b=g.PB(e);var u=(b-a).Normalized;
            foreach(int id in g.EdgesNear(a,b,151))
            {
                var f=g.Edges[id];
                if(!f.Alive || f.Bridge || f.Class is not (StreetClass.Street or StreetClass.Arterial) ||
                   f.Class==StreetClass.Arterial && f.Id<=e.Id)continue;
                var x=g.PA(f);var y=g.PB(f);
                if(Math.Abs(CityPoint.Dot((y-x).Normalized,u))<.78)continue;
                double p=CityPoint.Dot(x-a,u),q=CityPoint.Dot(y-a,u);
                double from=Math.Max(0,Math.Min(p,q)),to=Math.Min((b-a).Length,Math.Max(p,q));
                if(to-from<.1)continue;
                double mid=(from+to)*.5;
                var left=a+u*mid;
                var right=CityPoint.Lerp(x,y,(mid-p)/(q-p));
                double span=(left-right).Length;
                if(span<12 || span>151 || Wet(left) || Wet(right))continue;
                int steps=(int)Math.Ceiling(span);
                int banks=0;
                double near=0,far=0;
                for(int j=1;j<=steps;j++)
                {
                    bool wet=Wet(CityPoint.Lerp(left,right,(double)j/steps));
                    if(wet==((banks&1)!=0))continue;
                    if(++banks>2)break;
                    double lo=(j-1.0)/steps,hi=(double)j/steps;
                    for(int k=0;k<11;k++)
                    {
                        double half=(lo+hi)*.5;
                        if(Wet(CityPoint.Lerp(left,right,half))==wet)hi=half;else lo=half;
                    }
                    if(wet)near=(lo+hi)*span*.5;else far=(lo+hi)*span*.5;
                }
                if(banks!=2 || near>43 || span-far>43 || far-near<12 || far-near>65)continue;
                pairs++;
                if(f.Class==StreetClass.Arterial && ++doubles<=8)
                    Console.WriteLine($"Double arterial coast={key} e{e.Id}/e{f.Id} water={far-near:F2} m {left}..{right}");
            }
        }
    }

    // Rebuild an independent property index for the final graph. An empty
    // protrusion can become eligible after the last temporary spur disappears.
    static void CheckPublishedRim(CityGrowth city,CityLayout layout,int key)
    {
        var plots=new CityParcelIndex();
        foreach(var lot in layout.Lots)
        {
            if(lot.Zone is CityZone.Field or CityZone.Park)plots.Add(lot.Outline?.ToArray());
            foreach(var b in lot.Buildings)plots.Add(b.Footprint);
        }
        foreach(var b in layout.Facilities)plots.Add(b.Footprint);
        foreach(var gate in layout.PreservedGates)plots.Add(gate.Shape);
        foreach(var parts in layout.Greenways)
            for(int i=1;i<parts.Length;i++)plots.Strip(parts[i-1],parts[i],1.51,city.Site.HalfExtent);
        if(city.PassengerTerminal is CityRailTerminal station)
        {
            plots.Add(station.Plot);
            plots.Add(station.Walk);
        }
        int loose=city.PruneEmptyRimLoops(city.Graph,city.Field,plots,null,layout);
        if(loose!=0)throw new Exception($"Empty rim ear at coast {key}, {loose} roads");
    }

    sealed class BendSurvey
    {
        public double MinAvenue=double.PositiveInfinity,MinBelt=double.PositiveInfinity;
        public int Avenues,Belts;
    }

    static void CheckPublishedBends(CityStreetGraph g,int[] degree,int key,BendSurvey survey)
    {
        foreach(var n in g.Nodes)
        {
            if(degree[n.Id]!=2)continue;
            var arms=n.Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
            var kind=arms[0].Class;
            if(kind!=arms[1].Class || kind!=StreetClass.Arterial && kind!=StreetClass.Expressway ||
               arms.Any(e=>e.Bridge))continue;
            double radius=g.BendRadius(n.Id,arms[0],arms[1]);
            if(double.IsNaN(radius))throw new Exception("undefined curve at "+n.P);
            if(double.IsInfinity(radius))continue;
            if(kind==StreetClass.Arterial)
            { survey.Avenues++; survey.MinAvenue=Math.Min(survey.MinAvenue,radius); }
            else
            { survey.Belts++; survey.MinBelt=Math.Min(survey.MinBelt,radius); }
            if(radius+.0001<(kind==StreetClass.Expressway?85:40))
                throw new Exception($"Published {kind} bend at coast {key} {n.P} radius {radius:F2}");
        }
    }

    sealed class Strait : ICityCoastalGround,ICityRoadSurvey
    {
        public string Test;
        public ICityGroundLimits StreetGround=>this;
        public bool IsWater(double x,double y)=>Test!="dry" && y>(Test=="seat"?5:18) && y<(Test=="wide"?418:118);
        public bool IsSteep(double x,double y)=>Test=="cliff" && y>5 && y<12;
        public bool StopRoad(double x,double y)=>IsWater(x,y)||IsSteep(x,y);
        public bool IsSea(double x,double y)=>IsWater(x,y) && Test!="river";
    }

    static void CheckIslandQuay()
    {
        foreach(string mode in new[]{"open","reverse","dry","river","wide","isolated","seat","cliff",
            "reserved","rail","junction","twin","early","station","neighbour"})
        {
            var land=new Strait{Test=mode};
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=660}){Era=mode=="early"?4:5};
            var g=city.Graph;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                g.InsertSurveyed(mode=="reverse"?b:a,mode=="reverse"?a:b,kind,era);
            var west=new CityPoint(-100,0);var east=new CityPoint(100,0);
            Road(west,default,StreetClass.Arterial,2);
            Road(default,east,StreetClass.Arterial,2);
            double y=mode=="wide"?450:160;
            var tip=new CityPoint(60,y);
            Road(new CityPoint(-80,y),tip,StreetClass.Street,4);
            if(mode!="isolated")
            {
                Road(tip,new CityPoint(145,y),StreetClass.Street,4);
                Road(tip,new CityPoint(60,y+96),StreetClass.Arterial,4);
            }
            if(mode=="junction")Road(default,new CityPoint(0,-70),StreetClass.Street,3);
            if(mode=="rail")Road(new CityPoint(-115,147),new CityPoint(110,147),StreetClass.Rail,4);
            if(mode=="reserved")(g.Reserves=new CityParcelIndex()).Add(
                CityGeometry.Quad(new CityPoint(0,12),new CityPoint(1,0),70,4));
            if(mode=="station")city.Station=new CityPoint(0,10);
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=tip}};
            if(mode=="neighbour")Road(new CityPoint(52,0),new CityPoint(52,y),StreetClass.Arterial,5);
            byte[] original=g.Encode();
            bool made=city.JoinIslandQuays();
            if(made!=(mode=="open" || mode=="reverse") || !made && !original.SequenceEqual(g.Encode()))
                throw new Exception("island quay changed a refused crossing or missed a dry T in "+mode);
            if(!made)continue;
            var deck=CityBridgeSurvey.Build(g,city.Era).Single();
            var edge=g.Edges[deck.Edge];
            if(!edge.Alive || !deck.Marine || Math.Abs(deck.WaterLength-100)>.03 ||
               Math.Abs(deck.Axis.Y)<.985 || g.Degree(edge.A)!=3 || g.Degree(edge.B)!=3 ||
               !CityBridgeSurvey.CanCross(g,g.PA(edge),g.PB(edge),edge.Class,5))
                throw new Exception("unsafe access to a working island");
            var bytes=g.Encode();
            if(city.JoinIslandQuays() || !bytes.SequenceEqual(g.Encode()) ||
               !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
                throw new Exception("duplicate or unstable island access");
        }
    }

    // The grid arrives before sea crossings are surveyed. It may not
    // serve frontages before the bridge or displace a later public work.
    static void CheckDeferredIslandQuay()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(string mode in new[]{"open","river","isolated","station","rail","belt","funded","bridge","reserve","submerged"})
        {
            var land=new Strait{Test=mode};
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=660,FoundingSizes=CitySizes.Default}){Era=4};
            var g=city.Graph;
            g.PlanEra=4;g.Generation=3;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                g.InsertSurveyed(reverse?b:a,reverse?a:b,kind,era);
            var west=new CityPoint(-100,0);var east=new CityPoint(100,0);
            Road(west,default,StreetClass.Arterial,2);
            Road(default,east,StreetClass.Arterial,2);
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=new(){west,default,east}});
            g.Generation++;
            var tip=new CityPoint(60,160);
            Road(new CityPoint(-80,160),tip,StreetClass.Street,4);
            if(mode!="isolated")
            {
                Road(tip,new CityPoint(145,160),StreetClass.Street,4);
                Road(tip,new CityPoint(60,256),StreetClass.Arterial,4);
            }
            city.ConnectNewDistricts();
            g.Generation++;
            city.ConnectNewDistricts();
            if(g.Edges.Count(e=>e.Alive)!=2 || g.FindNode(tip,.1)>=0)
                throw new Exception("unserved island published before its approach "+mode);
            city.Era=5;g.PlanEra=5;g.Generation++;
            if(mode=="station")city.Station=tip;
            if(mode=="rail")Road(new CityPoint(-115,174),new CityPoint(110,174),StreetClass.Rail,5);
            if(mode=="belt")Road(new CityPoint(-120,190),new CityPoint(180,190),StreetClass.Expressway,5);
            if(mode=="funded")city.Site.ReserveRightOfWay(tip,new CityPoint(60,208),4);
            if(mode=="bridge")city.Site.ReserveRightOfWay(new CityPoint(-120,12),new CityPoint(140,12),4);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(tip,new CityPoint(1,0),32,4));
            if(mode=="submerged")land.Test="wide";
            var before=g.Encode();
            bool made=city.JoinIslandQuays();
            if(made!=(mode=="open") || !made && !before.SequenceEqual(g.Encode()))
                throw new Exception("invalid deferred quay "+mode);
            foreach(var e in g.Edges)
                if(g.EdgesNear(g.PA(e),g.PB(e),1).Count(i=>i==e.Id)!=(e.Alive?1:0))
                    throw new Exception("stale quay street index "+mode);
            if(made)
            {
                var deck=CityBridgeSurvey.Build(g,5).Single();
                var edge=g.Edges[deck.Edge];
                if(!deck.Marine || g.Degree(edge.A)!=3 || g.Degree(edge.B)!=3 || g.FindNode(tip,.1)<0)
                    throw new Exception("deferred bridge lost its delivery streets");
            }
            var saved=g.Encode();
            if(city.JoinIslandQuays() || !saved.SequenceEqual(g.Encode()) ||
               !saved.SequenceEqual(CityStreetGraph.Decode(saved).Encode()))
                throw new Exception("unstable deferred quay "+mode);
        }
    }

    static void CheckRingWidths()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(string mode in new[]{"short","near","long","feeder","crossing","unrelated","gate","branch"})
        {
            var city=new CityGrowth(new CitySite{Terrain=new ChannelTerrain(),HalfExtent=650}){Era=5};
            var g=city.Graph;
            double span=mode=="long"?60:mode=="near"?59.99:18.5;
            var west=new CityPoint(-span*.5,0);var east=west*(-1);
            var start=new CityPoint(-136,0);var finish=new CityPoint(125,0);
            var axis=new CityPoint(0,1);
            int Road(CityPoint a,CityPoint b,StreetClass kind,byte era=2)=>
                g.InsertSurveyed(reverse?b:a,reverse?a:b,kind,era).Single();
            Road(start,west,StreetClass.Street);
            int left=Road(west,default,StreetClass.Arterial);
            int right=Road(default,east,StreetClass.Arterial);
            Road(east,finish,mode=="feeder"?StreetClass.Arterial:StreetClass.Street);
            if(mode=="crossing")Road(default,axis*80,StreetClass.Arterial,5);
            if(mode=="branch")Road(default,axis*55,StreetClass.Lane);
            if(mode!="unrelated")city.Walls.Add(new CityWall{Era=2,Demolished=mode!="gate",
                RingStreet=new[]{start,finish,finish+axis*131,start+axis*131}.ToList()});
            var original=g.Encode();
            bool local=mode is "short" or "near" or "branch";
            if(city.ConsolidateRingWidths()!=(local?2:0) || city.ConsolidateRingWidths()!=0 ||
               !local && !original.SequenceEqual(g.Encode()) ||
               local && (g.Edges[left].Class!=StreetClass.Street || g.Edges[right].Class!=StreetClass.Street))
                throw new Exception("isolated arterial on a sampled ring "+mode);
        }
        foreach(bool reverse in new[]{false,true})
        foreach(string mode in new[]{"local","wide","station","regional","lane","modern","offRing"})
        {
            var land=new ChannelTerrain{Width=12};
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=570}){Era=5};
            var g=city.Graph;
            double spread=mode=="wide"?41:19;
            byte age=(byte)(mode=="modern"?4:0);
            var north=new CityPoint(0,12);var south=north*(-1);
            var u=new CityPoint(94,0);
            void Road(CityPoint a,CityPoint b,StreetClass cls,byte era)=>
                g.InsertSurveyed(reverse?b:a,reverse?a:b,cls,era);
            Road(north,south,StreetClass.Arterial,age);
            var ring=CityGeometry.Quad(default,new CityPoint(1,0),94,spread);
            if(mode!="offRing")city.Walls.Add(new CityWall{Era=2,Demolished=true,RingStreet=ring.ToList()});
            foreach(int sign in new[]{1,-1})
            {
                var join=new CityPoint(0,sign*spread);
                Road(north*sign,join,StreetClass.Arterial,age);
                Road(join,join+u,sign==1 && mode=="regional"?StreetClass.Arterial:StreetClass.Street,2);
                Road(join,join-u,sign==1 && mode=="lane"?StreetClass.Lane:StreetClass.Street,2);
            }
            if(mode=="station")city.Station=north;
            var sheet=new CityLayout();
            sheet.Bridges.AddRange(CityBridgeSurvey.Build(g,5));
            var original=sheet.Bridges.Single();
            var before=g.Edges.Select(e=>(e.Id,e.A,e.B,e.Bridge,e.Alive)).ToArray();
            sheet.FinishApproaches(city);
            var deck=sheet.Bridges.Single();
            var expected=mode=="local"?StreetClass.Street:StreetClass.Arterial;
            if(!before.SequenceEqual(g.Edges.Select(e=>(e.Id,e.A,e.B,e.Bridge,e.Alive))) ||
               deck.Class!=expected || g.Edges.Any(e=>e.Era==age && e.Class!=expected) ||
               deck.Half!=g.PavedHalfWidth(expected) || !deck.Start.Equals(original.Start) ||
               !deck.End.Equals(original.End) || sheet.FinishApproaches(city)!=0)
                throw new Exception("a quay crossing changed class or lost an abutment "+mode);
        }
    }

    static void CheckWorkingQuay()
    {
        foreach(string mode in new[]{"open","reverse","dry","island","old","park","rail","reserved","short"})
        {
            var coast=new Strait{Test=mode};
            var city=new CityGrowth(new CitySite{Terrain=coast,HalfExtent=670,
                PassengerCorridors=Array.Empty<CityPoint>()}){Era=5};
            var g=city.Graph;
            var axis=new CityPoint(1,0);
            var p=new CityPoint(80,-55);var corner=p+new CityPoint(0,-108);
            void Road(CityPoint a,CityPoint b,StreetClass kind=StreetClass.Street)=>
                g.InsertSurveyed(mode=="reverse"?b:a,mode=="reverse"?a:b,kind,4);
            if(mode!="island")Road(default,p,StreetClass.Arterial);
            else{Road(default,axis*(-80));Road(p-axis*60,p);}
            Road(p,p+axis*(mode=="short"?18:116));
            if(mode!="short")
            {
                Road(p,corner);Road(corner,corner+axis*116);Road(corner+axis*116,p+axis*116);
            }
            var ward=CityGeometry.Quad(p,axis,150,140);
            city.Field.FillPolygon(CityField.Grid|CityField.Urban,ward);
            if(mode=="old")city.Field.FillPolygon(CityField.Core,ward);
            if(mode=="park")city.Field.FillPolygon(CityField.Park,ward);
            if(mode=="reserved")(g.Reserves=new CityParcelIndex()).Add(ward);
            if(mode=="rail")city.RailBearing=.4;
            var streets=g.Encode();
            bool expected=mode is "open" or "reverse";
            if(city.ReserveWorkingQuay()!=expected || city.ReserveWorkingQuay() ||
               !streets.SequenceEqual(g.Encode()) || (city.Field.Count(CityField.Industry)>0)!=expected)
                throw new Exception("wrong industrial reservation in "+mode);
            var layout=CityLayout.Build(city);
            var buildings=layout.Lots.Where(l=>l.Zone==CityZone.Industry).SelectMany(l=>l.Buildings).ToArray();
            if(buildings.Any()!=expected || buildings.Any(b=>b.Kind is not (CityBuildingKind.Factory or CityBuildingKind.Warehouse) ||
               !CityLayout.OnLand(city,b.Centre,b.Footprint) || CityLayout.OnRoad(g,b.Footprint)))
                throw new Exception("warehouses lost access or built over water in "+mode);
        }
    }

    static void NoEmptyRimEarLoops()
    {
        foreach(string mode in new[]{"small","shallow","deep","threshold","inner","reserve","historic",
            "rail","bridge","terminal","heritage","frontage","branch","transfer","broken","outer","twin","courtyard"})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new ChannelTerrain(),HalfExtent=720}){Era=5};
            var g=city.Graph;
            g.Generation=7;
            city.Ring=CityGeometry.Quad(default,new CityPoint(1,0),200,255).ToList();
            city.Field.FillPolygon(CityField.Ring,city.Ring,false);
            double half=mode=="shallow"?84:mode=="threshold"?20:mode=="deep"?50:19;
            double size=mode is "threshold" or "deep" or "small" or "courtyard"?60:mode=="inner"?-26:35;
            var a=new CityPoint(200,-half);var b=new CityPoint(200,half);
            var mid=new CityPoint(200,0);var beyond=new CityPoint(size,0);
            int Road(CityPoint p,CityPoint q,StreetClass kind,byte era=5)=>
                g.Insert(reverse?q:p,reverse?p:q,kind,era).Single();
            Road(new CityPoint(200,-160),a,StreetClass.Expressway);
            Road(a,mid,StreetClass.Expressway);
            if(mode!="broken")Road(mid,b,StreetClass.Expressway);
            Road(b,new CityPoint(200,160),StreetClass.Expressway);
            int primary=g.Edges.Count;
            var cls=mode=="outer"?StreetClass.Arterial:StreetClass.Street;
            byte age=(byte)(mode=="historic"?2:5);
            Road(a,a+beyond,cls,age);
            Road(a+beyond,b+beyond,cls,age);
            Road(b+beyond,b,cls,age);
            if(mode=="branch")Road(b+beyond,b+beyond*2,StreetClass.Street);
            if(mode=="bridge")g.Edges[1].Bridge=true;
            if(mode=="rail")Road(a,a-new CityPoint(80,0),StreetClass.Rail);
            if(mode=="transfer")city.Site.PassengerCorridors=new[]{a+beyond};
            if(mode=="terminal")city.Station=mid+beyond;
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=a+beyond}};
            var index=new CityParcelIndex();var protectedArea=new CityParcelIndex();
            var roof=CityGeometry.Quad(mid+beyond,new CityPoint(1,0),3,3);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(roof);
            if(mode=="courtyard")(g.Reserves=new CityParcelIndex()).Add(
                CityGeometry.Quad(mid+beyond*.5,new CityPoint(1,0),.8,.8));
            if(mode=="frontage")index.Add(roof);
            if(mode=="heritage")protectedArea.Add(roof);
            var before=g.Encode();
            bool late=mode is "frontage" or "heritage";
            int retired=late?city.PruneEmptyRimLoops(g,city.Field,index,protectedArea):
                city.PruneEmptyRimLoops(g,city.Field);
            bool remove=mode is "small" or "shallow" or "outer";
            if(retired!=(remove?3:0) || g.Edges.Take(primary).Any(e=>!e.Alive) ||
               !remove && !before.SequenceEqual(g.Encode()) || remove && g.Edges.Skip(primary).Any(e=>e.Alive))
                throw new Exception("incorrect treatment of "+mode+" rim loop");
            if(city.PruneEmptyRimLoops(g,city.Field,index,protectedArea)!=0)
                throw new Exception("a second rim pass moved "+mode);
        }
    }

    sealed class WardTerrain : ICityCoastalGround,ICityRoadSurvey
    {
        public string Limit;
        public ICityGroundLimits StreetGround {get;set;}
        public bool IsWater(double x,double y)=>(Limit=="water" || Limit=="ford" && y<205) && x>34 && x<42 ||
            Limit=="verge" && x>20 && x<33 && y< -2 ||
            (Limit=="shore" || Limit=="pinch") && y<(Limit=="shore"?5.4:6.1)-.38*Math.Max(0,x-15);
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool StopRoad(double x,double y)=>Limit=="border" && x>34 && x<42;
        public bool IsSteep(double x,double y)=>Limit=="cliff" && x>34 && x<42;
    }

    static void CheckBeltOverlays()
    {
        foreach(string mode in new[]{"shared","wide","street","old","bridge","prior","ramp","lane","branch",
            "reserve","front","gate","paid","station","market","angle","slow","rail","twin",
            "long","approach","wall","old-site","corridor","no-belt"})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=480,
                FoundingSizes=mode=="old-site"?null:CitySizes.Default}){Era=5};
            var g=city.Graph;g.Generation=6;
            city.Walls.Add(new CityWall{Demolished=mode!="wall"});
            if(mode!="no-belt")city.Ring=CityGeometry.Quad(default,new CityPoint(1,0),240,240).ToList();
            double distance=mode=="long"?96:60;
            var a=new CityPoint(-distance,220);var b=new CityPoint(distance,220);var c=(a+b)*.5;
            if(reverse)g.NodeAt(b);
            var x=CityPoint.Lerp(a,b,.3)+new CityPoint(0,mode=="wide"?38:11);
            var y=CityPoint.Lerp(a,b,.7)+new CityPoint(0,11);
            int Road(CityPoint p,CityPoint q,StreetClass kind,byte era)=>
                g.InsertSurveyed(reverse?q:p,reverse?p:q,kind,era).Single();
            Road(a-new CityPoint(85,mode=="angle"?86:0),a,StreetClass.Arterial,0);
            Road(a,c,mode=="street"?StreetClass.Street:StreetClass.Arterial,0);
            Road(c,b,StreetClass.Arterial,0);Road(b,b+new CityPoint(85,0),StreetClass.Arterial,0);
            int near=Road(a,x,StreetClass.Arterial,5);
            int belt=Road(x,y,mode=="slow"?StreetClass.Arterial:StreetClass.Expressway,5);
            int far=Road(y,b,mode=="ramp"?StreetClass.Street:StreetClass.Arterial,5);
            if(mode=="old")g.Edges[near].Era=4;
            if(mode=="bridge")g.Edges[belt].Bridge=true;
            if(mode=="prior")g.Edges[far].Born--;
            if(mode=="lane")Road(c,c-new CityPoint(0,45),StreetClass.Lane,1);
            if(mode=="rail")Road(b,b+new CityPoint(0,65),StreetClass.Rail,4);
            if(mode=="branch")Road(y,y+new CityPoint(0,45),StreetClass.Street,5);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(x,new CityPoint(1,0),3,3));
            if(mode=="front")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(x+new CityPoint(0,24),new CityPoint(1,0),3,3));
            if(mode=="corridor")city.Site.PassengerCorridors=new[]{x};
            if(mode=="approach")g.Edges[3].Bridge=true;
            if(mode=="gate")g.GateApproaches=new(){near};
            if(mode=="paid")city.Site.ReserveRightOfWay(y,y+new CityPoint(0,60),4);
            if(mode=="station")city.Station=c;
            if(mode=="market")city.Site.Trunks.Add(new[]{default(CityPoint),x});
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=b}};
            var before=g.Encode();
            city.ConnectNewDistricts();
            if(mode=="shared")
            {
                if(g.Edges.Take(4).Any(e=>!e.Alive) || g.Edges.Skip(4).Any(e=>e.Alive) ||
                   g.Degree(g.FindNode(a,.1))!=2 || g.Degree(g.FindNode(b,.1))!=2)
                    throw new Exception("new belt duplicated an unbroken founding avenue");
            }
            else if(!before.SequenceEqual(g.Encode()))
                throw new Exception("lost independent or protected belt "+mode);
            var saved=g.Encode();
            city.ConnectNewDistricts();
            if(!saved.SequenceEqual(g.Encode()) || !saved.SequenceEqual(CityStreetGraph.Decode(saved).Encode()))
                throw new Exception("belt drift "+mode);
        }
    }

    static void CheckSunkenJunctions()
    {
        foreach(string mode in new[]{"through","island","submerged","rail","station","gate","protected",
            "frontage","behind","old","market","paid","existing","centre"})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=450,Seed=19,
                FoundingSizes=mode=="old"?null:CitySizes.Default}){Era=5};
            city.Walls.Add(new CityWall{Demolished=mode!="gate",RingStreet=new(){default,new CityPoint(0,100)}});
            var g=city.Graph;g.Generation=6;
            var a=new CityPoint(0,mode=="centre"?0:150);
            var b=a+new CityPoint(106,0);var upper=new CityPoint(0,105);
            var mid=a+new CityPoint(38,1);var tip=mid+new CityPoint(0,25);
            void Road(CityPoint x,CityPoint y,StreetClass kind=StreetClass.Arterial,byte era=0)=>
                g.InsertSurveyed(reverse?y:x,reverse?x:y,kind,era);
            Road(a,mid);Road(mid,b);Road(mid,tip,mode=="rail"?StreetClass.Rail:StreetClass.Street,
                (byte)(mode=="existing"?2:0));
            foreach(var e in g.Edges)e.Bridge=true;
            Road(a-new CityPoint(129,0),a);Road(b,b+new CityPoint(131,0));Road(a,a+upper);Road(b,b+upper);
            if(mode!="island")Road(a+upper,b+upper);
            if(mode=="submerged")g.Edges.Last().Bridge=true;
            if(mode=="station")city.Station=tip;
            if(mode=="paid")city.Site.ReserveRightOfWay(tip,tip+upper,2);
            if(mode=="market")city.Site.Trunks.Add(new[]{default(CityPoint),tip});
            var prop=new CityParcelIndex();
            var lot=CityGeometry.Quad(a+new CityPoint(mode=="behind"?-16:18,-17),new CityPoint(1,0),3,3);
            if(mode=="frontage" || mode=="behind")prop.Add(lot);
            if(mode=="protected")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(tip,new CityPoint(1,0),3,3));
            g.Survey=new WardTerrain{Limit=mode=="submerged"?"water":"ford"};
            var layout=new CityLayout();
            var before=g.Encode();
            int count=layout.FinishOutlets(city,prop);
            if(mode is "through" or "behind")
            {
                if(count!=3 || g.Edges.Take(3).Any(e=>e.Alive) || g.Edges.Skip(3).Any(e=>!e.Alive) ||
                   g.Degree(g.FindNode(a,.1))!=2 || g.Degree(g.FindNode(b,.1))!=2)
                    throw new Exception("unbuilt bridge left a junction in water "+mode);
            }
            else if(count!=0 || !before.SequenceEqual(g.Encode()))
                throw new Exception("lost protected approach at a submerged junction "+mode);
            var after=g.Encode();
            if(layout.FinishOutlets(city,prop)!=0 || !after.SequenceEqual(g.Encode()) ||
               !CityStreetGraph.Decode(after).Encode().SequenceEqual(after))throw new Exception("submerged reprint "+mode);
        }
    }

    // A detailed river survey supersedes the founding ford. The approach
    // is sometimes still marked dry although a few metres are now in water.
    // Test both drawing orders, unpaid surveys and protected crossings.
    static void CheckFloodedFords()
    {
        foreach(string mode in new[]{"linked","aligned","narrow","empty","paid","gate","station","reserve","house",
            "bank","rail","public","twin","property","detour","legacy","steep","junction","inside"})
        foreach(bool reverse in new[]{false,true})
        foreach(int era in new[]{4,5})
        {
            var land=new WardTerrain();
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=480,Seed=15,FoundingSizes=CitySizes.Default}){Era=era};
            var g=city.Graph;g.Generation=6;g.PlanEra=era;
            city.Walls.Add(new CityWall{Demolished=mode!="gate",RingStreet=new(){default,new CityPoint(-180,0)}});
            var a=new CityPoint(0,mode=="inside"?0:150);
            var x=a+new CityPoint(38,mode=="aligned"?0:.72);var y=a+new CityPoint(45,mode=="detour"?19:1);
            bool blind=mode is "empty" or "paid" or "gate" or "house" or "twin" or "inside";
            var b=a+new CityPoint(blind?47:55,0);
            void Road(CityPoint p,CityPoint q,StreetClass kind=StreetClass.Trunk,byte age=0)=>
                g.InsertSurveyed(reverse?q:p,reverse?p:q,kind,age);
            Road(a-new CityPoint(105,0),a);
            if(blind)Road(a,a+new CityPoint(0,95),StreetClass.Lane,3);
            Road(a,x,mode=="narrow"?StreetClass.Street:StreetClass.Trunk);
            var crossing=g.Edges.Last();
            crossing.Bridge=true;
            Road(x,y,StreetClass.Trunk,(byte)(mode=="legacy"?2:0));
            Road(y,b);
            if(!blind)
            {
                Road(b,b+new CityPoint(75,0),StreetClass.Arterial);
                Road(b,b+new CityPoint(0,-110),StreetClass.Street,3);
            }
            if(mode=="rail")Road(x,x+new CityPoint(0,58),StreetClass.Rail,4);
            if(mode=="junction")Road(x,x+new CityPoint(0,58),StreetClass.Street,3);
            if(mode=="station")city.Station=b;
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=b}};
            if(mode=="bank")city.Site.Trunks.Add(new[]{a,b});
            if(mode=="paid")city.Site.ReserveRightOfWay(b,b+new CityPoint(0,20),3);
            if(mode=="public")city.Site.ReserveRightOfWay(x,x+new CityPoint(0,20),3);
            var footprint=CityGeometry.Quad(b+new CityPoint(0,mode=="house"?15:4),new CityPoint(1,0),3,3);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(footprint);
            var lots=new CityParcelIndex();
            if(mode=="house" || mode=="property")lots.Add(footprint);
            g.Survey=new WardTerrain{Limit=mode=="steep"?"cliff":"water"};
            var layout=new CityLayout();
            var before=g.Encode();
            int count=layout.FinishOutlets(city,lots);
            if(mode is "linked" or "aligned" or "narrow")
            {
                if(count!=1 || crossing.Alive || layout.Bridges.Count!=1 || g.FindNode(x,.1)>=0 ||
                    g.FindNode(y,.1)>=0 || !g.Connected(g.FindNode(a,.1),g.FindNode(b,.1)))
                    throw new Exception($"missing real dry-bank span {mode} reverse={reverse} era={era} count={count} decks={layout.Bridges.Count} approved={CityBridgeSurvey.CanCross(g,a,b,crossing.Class,era)}");
                var deck=layout.Bridges.Single();
                if(!g.Edges[deck.Edge].Alive || !g.Edges[deck.Edge].Bridge || deck.WaterLength<7.99 ||
                   deck.Class!=crossing.Class || layout.BridgeHeight(x)<=0 || g.Degree(g.FindNode(b,.1))!=3)
                    throw new Exception("missing or misplaced carriageway "+mode);
            }
            else if(mode=="empty")
            {
                if(count!=3 || crossing.Alive || g.FindNode(b,.1)>=0 || g.Degree(g.FindNode(a,.1))!=2 ||
                   layout.Bridges.Count!=0)throw new Exception("orphan on a vacant far bank");
            }
            else if(count!=0 || !before.SequenceEqual(g.Encode()))throw new Exception("replaced protected ford "+mode);
            var after=g.Encode();
            if(layout.FinishOutlets(city,lots)!=0 || !after.SequenceEqual(g.Encode()) ||
               !CityStreetGraph.Decode(after).Encode().SequenceEqual(after))throw new Exception("ford drift "+mode);
        }
    }

    // No lot should be issued before its new grid has an approach. A
    // larger but disconnected proposal cannot replace the established core.
    static void CheckNewDistricts()
    {
        foreach(string mode in new[]{"clear","dense","wide","station","historic","founded","bridge",
            "reserve","water","border","cliff","inner","funded","arch","across","rail","old-site","twin"})
        foreach(bool reverse in new[]{false,true})
        {
            var land=new WardTerrain{Limit=mode};
            land.StreetGround=mode=="inner"?new WardTerrain{Limit="water"}:land;
            var site=new CitySite{Terrain=land,HalfExtent=440,Seed=16,
                FoundingSizes=mode=="old-site"?null:CitySizes.Default};
            var city=new CityGrowth(site){Era=4};
            var g=city.Graph;
            g.PlanEra=4;g.Generation=3;
            void Road(CityPoint p,CityPoint q,StreetClass kind,byte era)=>
                g.InsertSurveyed(reverse?q:p,reverse?p:q,kind,era);
            var north=new CityPoint(0,135);var south=new CityPoint(0,-135);
            Road(north,default,StreetClass.Arterial,2);Road(default,south,StreetClass.Arterial,2);
            city.Walls.Add(new CityWall{Demolished=mode!="arch",RingStreet=new(){north,default,south}});
            g.Generation++;
            var a=new CityPoint(mode=="wide"?199:82,0);var b=a+new CityPoint(68,0);
            Road(a,b,StreetClass.Street,(byte)(mode=="founded"?1:4));
            var proposal=g.Edges.Last();
            int root=g.NodeAt(default),head=g.NodeAt(a);
            if(mode=="dense")
            {
                Road(b,b+new CityPoint(0,70),StreetClass.Street,4);
                Road(a,a+new CityPoint(0,70),StreetClass.Street,4);
            }
            if(mode=="historic")proposal.Born--;
            if(mode=="station")city.Station=b;
            if(mode=="bridge")proposal.Bridge=true;
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(
                CityGeometry.Quad(b,new CityPoint(1,0),5,5));
            if(mode=="funded")site.ReserveRightOfWay(b,b+new CityPoint(20,0),3);
            if(mode=="across")site.ReserveRightOfWay(new CityPoint(36,-225),new CityPoint(36,225),3);
            if(mode=="rail")Road(b,b+new CityPoint(0,80),StreetClass.Rail,4);
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=b}};
            var before=g.Encode();
            city.ConnectNewDistricts();
            if(mode=="clear" || mode=="dense")
            {
                if(!proposal.Alive || !g.Connected(root,head) ||
                   !g.Edges.Any(e=>e.Alive && e.Class==StreetClass.Street && e.Era==4 &&
                        (e.A==root && e.B==head || e.A==head && e.B==root)))
                    throw new Exception("no dry vehicle approach to "+mode);
            }
            else if(mode is "wide" or "water" or "border" or "cliff" or "inner" or "across")
            {
                if(proposal.Alive || g.Degree(head)!=0 || g.Degree(root)!=2 || g.Edges.Count(e=>e.Alive)!=2)
                    throw new Exception("unserved lots on "+mode);
            }
            else if(!before.SequenceEqual(g.Encode()))throw new Exception("changed protected survey "+mode);
            var saved=g.Encode();
            city.Era=5;g.PlanEra=5;g.Generation++;
            city.ConnectNewDistricts();
            if(!saved.SequenceEqual(g.Encode()) || !saved.SequenceEqual(CityStreetGraph.Decode(saved).Encode()))
                throw new Exception("district changed on later survey "+mode);
        }
    }

    // Two empty overruns can survive a turn at the boundary after both
    // founding streets are cut. Keep every paid, occupied or connected tip.
    static void CheckFoundingCorners()
    {
        foreach(string mode in new[]{"clear","short","wide","rail","bridge","lot","building","station",
            "reserve","gate","market","funded","water","cliff","border","inner","third","past","twin"})
        foreach(int sign in new[]{-1,1})
        foreach(bool reverse in new[]{false,true})
        {
            var land=new WardTerrain{Limit=mode};
            land.StreetGround=mode=="inner"?new WardTerrain{Limit="water"}:land;
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=600}){Era=5};
            city.Walls.Add(new CityWall{Demolished=mode!="gate",RingStreet=new(){default,new CityPoint(-210,0)}});
            var g=city.Graph;g.Generation=6;
            var layout=new CityLayout();
            var hub=new CityPoint(49,219*sign);
            var u=new CityPoint(0,-sign);var v=new CityPoint(-1,0);
            var inner=hub+u*7;var outer=hub+v*22;
            var p=hub+u*(mode=="short"?50:155);var q=hub+v*135;
            var x=hub-u*(mode=="wide"?52:11);var y=hub-v*14;
            var arc=hub+(u+v)*12;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era=0)=>
                g.InsertSurveyed(reverse?b:a,reverse?a:b,kind,era);
            Road(p,inner,StreetClass.Arterial);Road(inner,hub,StreetClass.Arterial);
            Road(q,outer,StreetClass.Trunk);Road(outer,hub,StreetClass.Arterial);
            Road(hub,x,StreetClass.Street);Road(hub,y,StreetClass.Street,(byte)(mode=="past"?1:0));
            int old=g.NodeAt(hub);
            if(mode=="rail")Road(arc+v*3,arc-v*3,StreetClass.Rail,4);
            if(mode=="third")Road(x,x+v*80,StreetClass.Street,2);
            if(mode=="bridge")g.Edges[2].Bridge=true;
            if(mode=="lot")layout.Lots.Add(new CityLot{Zone=CityZone.Industry,Outline=CityGeometry.Quad(x,u,3,4).ToList()});
            if(mode=="building")layout.Facilities.Add(new CityBuilding{Centre=arc,Kind=CityBuildingKind.Workshop,
                Footprint=CityGeometry.Quad(arc,u,4,4)});
            if(mode=="station")city.Station=x;
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(x,u,3,3));
            if(mode=="market")city.Site.Trunks.Add(new[]{default(CityPoint),y});
            if(mode=="funded")city.Site.ReserveRightOfWay(x,x-u*80,2);
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=y}};
            var before=g.Encode();
            layout.FinishOutlets(city,Property());
            CityParcelIndex Property()
            {
                var result=new CityParcelIndex();
                foreach(var b in layout.Facilities)result.Add(b.Footprint);
                return result;
            }
            if(mode!="clear")
            {
                if(!before.SequenceEqual(g.Encode()))throw new Exception("lost protected founding turn "+mode);
                continue;
            }
            var turns=g.Edges.Where(e=>e.Alive && e.Era==5 && e.Class==StreetClass.Arterial).ToArray();
            if(g.Degree(old)!=0 || g.FindNode(x,.1)>=0 || g.FindNode(y,.1)>=0 ||
               turns.Length!=11 || turns.Any(e=>e.Bridge || (g.PA(e)-g.PB(e)).Length>6) ||
               g.Degree(g.FindNode(p,.1))!=1 || g.Degree(g.FindNode(q,.1))!=1 ||
               g.Edges.Count(e=>e.Alive)!=13)throw new Exception("empty founding cross still protrudes");
            foreach(var n in g.Nodes.Where(t=>g.Degree(t.Id)==2))
            {
                var pair=n.Edges.Where(id=>g.Edges[id].Alive).Select(id=>g.Edges[id]).ToArray();
                if(g.BendRadius(n.Id,pair[0],pair[1])<40)
                    throw new Exception("tight founding turn on former cross street");
            }
            var bytes=g.Encode();
            if(layout.FinishOutlets(city,Property())!=0 || !bytes.SequenceEqual(g.Encode()) ||
                !bytes.SequenceEqual(CityStreetGraph.Decode(bytes).Encode()))
                throw new Exception("founding turn shifted on reprint");
        }
    }

    // A single street with an inhabited block needs a way in. Keep the
    // existing plots and find a modest, two-ended public street if possible.
    static void CheckOccupiedWard()
    {
        foreach(string limit in new[]{"clear","face","short","water","border","cliff","inner","reserve","yard",
            "field","gate","station","rail","bridge","park","remote","no-address","joined","motorway","twin",
            "industrial","outlying","suburb"})
        foreach(bool reverse in new[]{false,true})
        {
            var land=new WardTerrain{Limit=limit};
            land.StreetGround=limit=="inner"?new WardTerrain{Limit="water"}:land;
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=840,Seed=19}){Era=5};
            var g=city.Graph;
            g.PlanEra=5;g.Generation=6;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                g.Insert(reverse?b:a,reverse?a:b,kind,era);
            var a=new CityPoint(0,-160);var b=new CityPoint(0,160);
            var side=limit=="motorway"?StreetClass.Expressway:StreetClass.Arterial;
            if(limit=="face")Road(a,b,side,2);
            else {Road(a,default,side,2);Road(default,b,side,2);}
            if(limit=="bridge")foreach(var e in g.Edges)e.Bridge=true;
            Road(a,new CityPoint(-125,-160),StreetClass.Street,3);
            Road(b,new CityPoint(-125,160),StreetClass.Street,3);
            Road(new CityPoint(-125,-160),new CityPoint(-125,160),StreetClass.Trunk,2);
            city.Walls.Add(new CityWall{Demolished=limit!="gate",RingStreet=new(){a,default,b}});
            bool row=limit is "industrial" or "outlying" or "suburb";
            double x=limit=="remote"?188:limit=="short"?13:limit=="outlying"?182:row?175:82;
            var tip=new CityPoint(x,0);var far=new CityPoint(x+(row?55:100),0);
            Road(tip,far,StreetClass.Street,(byte)(limit=="suburb"?5:4));
            int first=g.NodeAt(tip),last=g.NodeAt(far);
            if(limit=="joined")Road(a,tip,StreetClass.Street,4);
            if(limit=="rail")Road(new CityPoint(36,-180),new CityPoint(36,180),StreetClass.Rail,4);
            if(limit=="station")city.Station=new CityPoint(36,1);
            if(limit=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=far}};
            var layout=new CityLayout();
            if(limit!="no-address")
            {
                var home=new CityLot{Zone=CityZone.Industry};
                var p=new CityPoint(x+45,14);
                home.Buildings.Add(new CityBuilding{Centre=p,Width=12,Depth=8,Axis=new CityPoint(1,0),
                    Kind=CityBuildingKind.Workshop,Footprint=CityGeometry.Quad(p,new CityPoint(1,0),6,4)});
                layout.Lots.Add(home);
            }
            var wall=CityGeometry.Quad(new CityPoint(36,0),new CityPoint(1,0),3,152);
            if(limit=="reserve")(g.Reserves=new CityParcelIndex()).Add(wall);
            if(limit=="yard" || limit=="park" || limit=="field")
                layout.Lots.Add(new CityLot{Zone=limit=="park"?CityZone.Park:limit=="yard"?CityZone.Industry:CityZone.Field,
                    Outline=wall.ToList()});
            int before=g.Edges.Count;
            layout.FinishApproaches(city);
            var made=g.Edges.Skip(before).Where(e=>e.Alive && e.Class<=StreetClass.Street).ToArray();
            bool allowed=limit is "clear" or "short" or "face" or "industrial";
            if(allowed && (made.Length!=1 || made[0].Bridge || !g.Connected(first,g.FindNode(default,.1)) ||
                g.Degree(first)!=2 || g.Degree(g.FindNode(default,.1))!=3) || !allowed && g.Edges.Count!=before ||
                limit!="no-address" && !g.Connected(first,last))
                throw new Exception($"occupied ward approach {limit} reverse={reverse} created={made.Length}");
            var bytes=g.Encode();
            if(layout.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(bytes) ||
                !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
                throw new Exception("occupied ward shifted on reprint "+limit);
        }
    }

    // A reserved E0 axis can become the only public road to an occupied
    // district. Its new tee must be visible even before the outlet is paid.
    static void CheckOutletWard()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(bool longer in new[]{false,true})
        {
            var site=new CitySite{Terrain=new WardTerrain(),HalfExtent=600};
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;g.PlanEra=5;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                g.Insert(reverse?b:a,reverse?a:b,kind,era);
            var a=new CityPoint(0,-160);var b=new CityPoint(0,160);
            Road(a,default,StreetClass.Street,2);
            Road(default,b,StreetClass.Street,2);
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=new(){a,default,b}});
            var axis=new CityPoint(1,0);
            var near=axis*266;var tip=longer?axis*370:near;
            Road(default,near,StreetClass.Expressway,0);
            if(longer)Road(near,tip,StreetClass.Expressway,0);
            var tee=axis*216;var entry=tee+axis.Perp*100;var end=entry+axis.Perp*100;
            Road(entry,end,StreetClass.Street,4);
            var home=new CityLot{Zone=CityZone.Industry};
            var door=entry+new CityPoint(14,45);
            home.Buildings.Add(new CityBuilding{Centre=door,Width=12,Depth=8,Axis=axis,
                Kind=CityBuildingKind.Workshop,Footprint=CityGeometry.Quad(door,axis,6,4)});
            var layout=new CityLayout();
            layout.Lots.Add(home);
            layout.FinishApproaches(city);
            int At(CityPoint p)=>g.FindNode(p,.001);
            if(At(tee)<0 || !g.Connected(At(tee),At(default)) || !g.Connected(At(tee),At(entry)) ||
               !g.Connected(At(entry),At(end)) || !g.Connected(At(tee),At(near)) ||
               longer && !g.Connected(At(near),At(tip)) || g.Degree(At(tee))!=3)
                throw new Exception("outlet ward lost its original axis or access");
            foreach(var e in g.Edges)
            {
                bool tail=e.Alive && e.Era==0 && Math.Min(g.PA(e).X,g.PB(e).X)>215;
                if(layout.SurveyedOutlet(e.Id,out var p)!=tail || tail && (!p.Equals(tip) ||
                    e.Class!=(longer?StreetClass.Trunk:StreetClass.Street)))
                    throw new Exception("reserved the wrong half of an outlet");
            }
            var bytes=g.Encode();
            byte[] Raster(CityPoint[] paid)=>CityMapRaster.Render(city,layout,256,128,true,windowCentre:tee,openOutlets:paid);
            var closed=Raster(null);var paid=Raster(new[]{tip});
            bool Changed(int x,int y)=>!closed.AsSpan(4*((128+y)*256+128+x),3)
                .SequenceEqual(paid.AsSpan(4*((128+y)*256+128+x),3));
            if(Changed(-40,0) || Changed(0,35) || !Changed(32,0) ||
                !Raster(null).SequenceEqual(closed) || layout.FinishApproaches(city)!=0 ||
                !bytes.SequenceEqual(g.Encode()) || !Raster(new[]{tip}).SequenceEqual(paid) ||
                !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
                throw new Exception("payment or reprint altered a working district");
        }
    }

    // A four-lane bridge can straddle the metropolitan ring. A short
    // motorway label in its landing cannot force a van onto a footpath.
    // Conversely, an actual modern expressway must retain its designation.
    static void CheckFoundingApproaches()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(bool modern in new[]{false,true})
        foreach(bool bypass in new[]{false,true})
        foreach(bool fastDeck in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain{Limit="water"},HalfExtent=450}){Era=5};
            var g=city.Graph;g.PlanEra=5;
            int Road(CityPoint a,CityPoint b,StreetClass kind,byte era=0)=>
                g.InsertSurveyed(reverse?b:a,reverse?a:b,kind,era).Single();
            var left=new CityPoint(-100,0);var right=new CityPoint(196,0);
            Road(left,new(10,0),StreetClass.Arterial);
            byte age=(byte)(modern?5:0);
            int deck=Road(new(10,0),new(58,0),fastDeck?StreetClass.Expressway:StreetClass.Arterial,
                fastDeck?age:(byte)0);
            int first=Road(new(58,0),new(69,0),StreetClass.Expressway,age);
            int last=Road(new(69,0),new(80,0),StreetClass.Expressway,age);
            Road(new(80,0),right,StreetClass.Arterial);
            if(bypass)
            {
                Road(left,new(-100,100),StreetClass.Lane,2);
                Road(new(-100,100),new(196,100),StreetClass.Lane,2);
                Road(new(196,100),right,StreetClass.Lane,2);
            }
            var layout=new CityLayout();
            layout.Bridges.AddRange(CityBridgeSurvey.Build(g,5));
            var span=layout.Bridges.Single(b=>b.Edge==deck);
            layout.FinishApproaches(city);
            var printed=CityStreetInk.Trace(g,false,layout);
            var after=layout.Bridges.Single(b=>b.Edge==deck);
            var expected=modern && fastDeck?StreetClass.Expressway:StreetClass.Arterial;
            if(!span.Start.Equals(after.Start) || !span.End.Equals(after.End) || !g.Edges[deck].Bridge ||
               after.Class!=expected || g.Edges[deck].Class!=expected || after.Half!=g.PavedHalfWidth(expected))
                throw new Exception("a landing moved its established bridge");
            foreach(int id in new[]{first,last})
                if(g.Edges[id].Class!=(modern?StreetClass.Expressway:StreetClass.Arterial) ||
                   !printed.Any(s=>s.Edge==id && !s.Reserved) || layout.SurveyedOutlet(id,out _))
                    throw new Exception("landing interrupted the public avenue or consumed a motorway");
            var record=g.Encode();
            if(layout.FinishApproaches(city)!=0 || !record.SequenceEqual(g.Encode()))
                throw new Exception("a second survey changed the bridge approach");
        }

        foreach(bool reverse in new[]{false,true})
        {
            var g=new CityStreetGraph();
            int Road(double x,double y,StreetClass kind,byte era=0)=>
                g.Insert(new(reverse?y:x,0),new(reverse?x:y,0),kind,era).Single();
            Road(0,100,StreetClass.Arterial);
            int foot=Road(100,145,StreetClass.Lane,1);
            int local=Road(145,216,StreetClass.Street,3);
            Road(216,330,StreetClass.Trunk);
            int blind=g.Insert(new(145,0),new(145,40),StreetClass.Lane,2).Single();
            var trace=CityStreetInk.Trace(g,false);
            if(!trace.Any(x=>x.Edge==foot) || !trace.Any(x=>x.Edge==local) || trace.Any(x=>x.Edge==blind))
                throw new Exception("low zoom must preserve the only through lanes");
            int link=Road(330,520,StreetClass.Expressway);
            Road(520,612,StreetClass.Street,4);
            Road(612,812,StreetClass.Expressway,5);
            Road(812,904,StreetClass.Street,4);
            if(CityStreetInk.FoundingLinks(g)?.SetEquals(new[]{link})!=true)
                throw new Exception("wrong historic link between occupied streets");
        }
    }

    sealed class OpenPlain : ICityTerrain
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    // Build the stop on a real trunk, then upgrade the same city without
    // moving its plot. The full length of the platform must clear the road.
    static void CheckStationKerb()
    {
        var site=new CitySite{Terrain=new OpenPlain(),Seed=31,Form=CityForm.Organic,HalfExtent=1200,
            PassengerCorridors=new[]{new CityPoint(-1100,180)}};
        site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
        var city=new CityGrowth(site);
        city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);city.Grow(3,9800);city.Grow(4,19600);
        var g=city.Graph;
        var terminal=city.PassengerTerminal;
        bool Crossing(StreetClass kind)=>g.Edges.Any(e=>e.Alive && e.Class==kind &&
            CityGeometry.SegmentDistance(terminal.Crossing,g.PA(e),g.PB(e),out _)<.1);
        if(terminal==null || terminal.Covered || !Crossing(StreetClass.Trunk))
            throw new Exception("missing station on a historic trunk");
        city.Grow(5,127700);
        CityLayout.Build(city).FinishApproaches(city);
        if(!Crossing(StreetClass.Arterial) || city.PassengerTerminal==null ||
           !city.PassengerTerminal.Stop.Equals(terminal.Stop))
            throw new Exception("avenue displaced the historic passenger platform");
        for(double d=-18;d<=18;d+=1.5)
        {
            var p=terminal.Stop-terminal.Outward*3.09+terminal.Axis*d;
            foreach(int id in g.EdgesNear(p,p,18))
            {
                var e=g.Edges[id];
                if(e.Class!=StreetClass.Rail && CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)<
                   g.PavedHalfWidth(e.Class)+1.5)
                    throw new Exception("road widened onto the passenger platform");
            }
        }
    }

    static void CheckWardAprons()
    {
        // A surveyed lot outline can overlap an existing turning head.
        // The new lane must not consume even a sliver of vacant ground.
        foreach(string mode in new[]{"paved","outside","house","park","field","palace","protected"})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;
            var a=new CityPoint(0,-172);var b=new CityPoint(0,172);
            g.InsertPolyline(new[]{a,default,b},StreetClass.Lane,2);
            g.InsertPolyline(new[]{a,new CityPoint(-190,-172),new CityPoint(-190,172),b},StreetClass.Trunk,0);
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=new(){a,default,b}});
            var tip=new CityPoint(mode=="outside"?2.4:1.4,0);
            var end=tip+new CityPoint(70,0);
            g.Insert(reverse?end:tip,reverse?tip:end,StreetClass.Street,4);
            var layout=new CityLayout();
            var rim=CityGeometry.Quad(new CityPoint(2,0),new CityPoint(1,0),1,122);
            var plot=new CityLot{Zone=mode=="park"?CityZone.Park:mode=="field"?CityZone.Field:
                mode=="palace"?CityZone.Palace:CityZone.Industry,Outline=rim.ToList()};
            layout.Lots.Add(plot);
            var home=new CityLot{Zone=CityZone.Industry};
            var p=new CityPoint(42,14);
            home.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.Workshop,Centre=p,Width=12,Depth=8,
                Footprint=CityGeometry.Quad(p,new CityPoint(1,0),6,4)});
            layout.Lots.Add(home);
            if(mode=="house")plot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,
                Centre=new CityPoint(2,0),Width=2,Depth=8,Footprint=CityGeometry.Quad(new CityPoint(2,0),new(1,0),1,4)});
            if(mode=="protected")(g.Reserves=new CityParcelIndex()).Add(rim);
            int before=g.Edges.Count;
            layout.FinishApproaches(city);
            var links=g.Edges.Skip(before).Where(e=>e.Alive).ToArray();
            if(!g.Connected(g.FindNode(tip,.01),g.FindNode(end,.01)) ||
               (mode=="paved"?(links.Length!=1 || links[0].Class!=StreetClass.Lane ||
                !g.Connected(g.FindNode(tip,.01),g.FindNode(default,.01))):links.Length!=0))
                throw new Exception($"paved ward head {mode} reverse={reverse} made={links.Length}");
            if(layout.FinishApproaches(city)!=0)throw new Exception("paved ward head shifted on reopen");
        }
    }

    static void CheckBypassHomes()
    {
        // The occupied edge of the loop is a motorway. Only an ordinary
        // cross street may carry the access, even when there are no tips.
        foreach(string mode in new[]{"occupied","empty","motorway"})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;
            var a=new CityPoint(0,-174);var b=new CityPoint(0,174);
            g.InsertPolyline(new[]{a,default,b},StreetClass.Arterial,2);
            g.InsertPolyline(new[]{a,new CityPoint(-182,-174),new CityPoint(-182,0),
                new CityPoint(-182,174),b},StreetClass.Trunk,0);
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=new(){a,default,b}});
            var south=new CityPoint(193,-72);var north=new CityPoint(193,72);
            g.InsertPolyline(new[]{south,new CityPoint(83,-72),new CityPoint(83,0),
                new CityPoint(83,72),north},mode=="motorway"?StreetClass.Expressway:StreetClass.Street,5);
            g.Insert(north,south,StreetClass.Expressway,5);
            var layout=new CityLayout();
            if(mode!="empty")
            {
                var home=new CityLot{Zone=CityZone.Suburb};
                var p=new CityPoint(215,0);
                home.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=p,Width=8,Depth=10,
                    Footprint=CityGeometry.Quad(p,new CityPoint(1,0),4,5)});
                layout.Lots.Add(home);
            }
            int before=g.Edges.Count;
            layout.FinishApproaches(city);
            var links=g.Edges.Skip(before).Where(e=>e.Alive && e.Class<=StreetClass.Street).ToArray();
            if(g.Degree(g.FindNode(south,.01))!=2 || g.Degree(g.FindNode(north,.01))!=2 ||
                (mode=="occupied"?(links.Length!=1 || links[0].Bridge ||
                    Math.Abs((g.PA(links[0])-g.PB(links[0])).Length-83)>.01):g.Edges.Count!=before))
                throw new Exception($"occupied bypass loop {mode} made={links.Length}");
            if(layout.FinishApproaches(city)!=0)throw new Exception("second approach to bypass homes");
        }
    }

    // The diagonal between two corners fits a walk but fouls the
    // motorway setback as a street. A pair of gentle reverse curves
    // should admit cars unless the outer shoulder would use private land.
    static void CheckBypassApproach()
    {
        foreach(string mode in new[]{"open","reserve","plot","home"})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;
            void Road(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                g.Insert(reverse?b:a,reverse?a:b,kind,era);
            var from=default(CityPoint);var to=new CityPoint(-40,106);
            var shoulder=new CityPoint(-17.9,105.2);
            var east=new CityPoint(4,112);var west=new CityPoint(-60,114);
            Road(east,shoulder,StreetClass.Expressway,0);
            Road(shoulder,to,StreetClass.Arterial,0);
            Road(to,west,StreetClass.Arterial,0);
            var rim=new[]{west,new CityPoint(-100,169),new CityPoint(-100,234),
                new CityPoint(36,234),new CityPoint(82,169),east};
            for(int i=1;i<rim.Length;i++)Road(rim[i-1],rim[i],StreetClass.Trunk,0);
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=rim.ToList()});
            var south=new CityPoint(0,-170);var tip=new CityPoint(-57,0);
            Road(south,from,StreetClass.Arterial,5);
            Road(from,tip,StreetClass.Street,5);
            Road(tip,new CityPoint(-68,-75),StreetClass.Expressway,5);
            Road(new CityPoint(-68,-75),south,StreetClass.Expressway,5);
            var layout=new CityLayout();
            var lot=new CityLot{Zone=CityZone.Suburb};
            var p=new CityPoint(-86,-75);
            lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=p,Width=8,Depth=10,
                Footprint=CityGeometry.Quad(p,new CityPoint(1,0),4,5)});
            layout.Lots.Add(lot);
            var edge=new CityPoint(-1,23);
            var reserve=CityGeometry.Quad(edge,new CityPoint(1,0),1,2);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(reserve);
            if(mode=="plot")lot.Outline=reserve.ToList();
            if(mode=="home")lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,
                Centre=edge,Width=2,Depth=4,Footprint=reserve});
            int before=g.Edges.Count;
            layout.FinishApproaches(city);
            var links=g.Edges.Skip(before).Where(e=>e.Alive).ToArray();
            bool open=mode=="open";
            double clearance=g.PavedHalfWidth(StreetClass.Street)+.36+g.PavedHalfWidth(StreetClass.Expressway);
            if(CityGeometry.SegmentDistance(shoulder,from,to,out _)>=clearance ||
                g.Degree(g.FindNode(from,.01))!=3 || g.Degree(g.FindNode(to,.01))!=3 ||
                g.Degree(g.FindNode(shoulder,.01))!=2 ||
                (open ? links.Length<3 || links.Any(e=>e.Bridge || e.Class!=StreetClass.Street ||
                    CityGeometry.SegmentDistance(shoulder,g.PA(e),g.PB(e),out _)<clearance) :
                    links.Length!=1 || links[0].Class!=StreetClass.Lane))
                throw new Exception($"bypass shoulder {mode} reverse={reverse} made={links.Length}");
            for(int i=1;i<links.Length;i++)
                if(links[i-1].B!=links[i].A || g.BendRadius(links[i].A,links[i-1],links[i])<24)
                    throw new Exception("broken or tight bypass approach");
            var encoded=g.Encode();
            if(layout.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(encoded) ||
                !CityStreetGraph.Decode(encoded).Encode().SequenceEqual(encoded))
                throw new Exception("bypass approach changed on reprint");
        }
    }

    static void CheckWardFronts()
    {
        // A factory street parallel to a river promenade. Both of its ends
        // have been built up. A new lane may split either frontage but
        // cannot use the fast road, cross a reserve or go through the quay.
        foreach(string situation in new[]{"plain","curve","promenade","coarse","reserve","bridge"})
        {
            var site=new WardTerrain{Limit=situation=="coarse"?"border":""};
            var city=new CityGrowth(new CitySite{Terrain=site,HalfExtent=410,Seed=5}){Era=5};
            var g=city.Graph;g.PlanEra=5;g.Generation=5;
            g.Survey=new WardTerrain(); // Channel detail must still respect the region survey.
            var x=new CityPoint(0,-160);var y=new CityPoint(0,160);
            var tip=new CityPoint(82,-57);var end=new CityPoint(82,57);
            bool curve=situation=="curve";
            var row=curve?new[]{x,new CityPoint(-.41,-6),default,new CityPoint(-.41,6),y}:new[]{x,y};
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=row.ToList()});
            g.InsertPolyline(row,StreetClass.Arterial,2);
            g.InsertPolyline(new[]{x,new CityPoint(-125,-160),new CityPoint(-125,160),y},StreetClass.Trunk,0);
            g.Insert(tip,end,StreetClass.Street,4);
            if(situation=="bridge")g.Edges.Last().Bridge=true;
            var layout=new CityLayout();
            var frontage=new CityLot{Zone=CityZone.Industry};
            foreach(int side in new[]{-1,1})
            {
                var p=new CityPoint(96,side*37);
                frontage.Buildings.Add(new CityBuilding{Centre=p,Width=20,Depth=9,
                    Kind=CityBuildingKind.Factory,Footprint=CityGeometry.Quad(p,new CityPoint(0,1),10,4.5)});
                layout.Lots.Add(new CityLot{Zone=CityZone.Field,
                    Outline=CityGeometry.Quad(new CityPoint(36,side*82),new CityPoint(1,0),19,76).ToList()});
            }
            layout.Lots.Add(frontage);
            if(situation=="promenade")g.Insert(new CityPoint(46,-159),new CityPoint(46,159),StreetClass.Rail,4);
            if(situation=="reserve")(g.Reserves=new CityParcelIndex()).Add(
                CityGeometry.Quad(new CityPoint(52,0),new CityPoint(0,1),8,7));
            int before=g.Edges.Count;
            layout.FinishApproaches(city);
            var lanes=g.Edges.Skip(before).Where(e=>e.Alive && e.Class==StreetClass.Lane).ToArray();
            bool allow=situation=="plain" || curve;
            if(allow && (lanes.Length!=1 || lanes[0].Bridge ||
                !g.Connected(g.FindNode(new CityPoint(82,0),.05),g.FindNode(default,.05))) ||
                !allow && before!=g.Edges.Count)
                throw new Exception("occupied ward parallel street "+situation+" lanes="+lanes.Length);
            if(layout.FinishApproaches(city)!=0)throw new Exception("extra ward link on second print");
        }
    }

    static void CheckVacantCorners()
    {
        var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=1400,Seed=43}){Era=5};
        var g=city.Graph;g.PlanEra=5;
        void Road(double x,double y,double x1,double y1,StreetClass kind,byte era)=>
            g.Insert(new CityPoint(x,y),new CityPoint(x1,y1),kind,era);
        var ring=new System.Collections.Generic.List<CityPoint>{new(0,-240),new(0,-80),new(0,80),new(0,240)};
        g.InsertPolyline(ring,StreetClass.Arterial,2);
        city.Walls.Add(new CityWall{Demolished=true,RingStreet=ring});
        var layout=new CityLayout();
        int upper=g.Edges.Count;
        // A clipped outer crossing, too short even to continue towards
        // the boulevard. Its other arm extends away from that boulevard.
        Road(-114,-205,-114,-60,StreetClass.Street,4);
        Road(-85,-100,-150,-100,StreetClass.Arterial,4);
        Road(85,70,145,70,StreetClass.Arterial,4);
        Road(115,70,115,165,StreetClass.Street,4);
        Road(90,-412,179,-412,StreetClass.Arterial,5);
        Road(90,-412,90,-307,StreetClass.Arterial,5);
        Road(90,-412,60,-412,StreetClass.Arterial,5);
        Road(90,-412,90,-432,StreetClass.Arterial,5);
        Road(310,-133,335,-135,StreetClass.Street,1);
        Road(335,-135,340,-103,StreetClass.Lane,1);
        int protectedStart=g.Edges.Count;
        Road(-75,81,-141,81,StreetClass.Arterial,4);
        Road(-141,81,-141,126,StreetClass.Street,4);
        Road(-141,81,-141,38,StreetClass.Street,4);
        // This stand-alone axis survives because it belongs to the founding settlement.
        Road(315,-251,332,-253,StreetClass.Street,0);
        var keep=g.Edges.Where(e=>e.Alive && (e.Id<upper || e.Id>=protectedStart)).ToArray();
        layout.FinishApproaches(city);
        if(keep.Any(e=>!e.Alive) || g.Edges.Skip(upper).Take(protectedStart-upper).Any(e=>e.Alive))
            throw new Exception("a clipped industrial or village corner remained or a live reservation disappeared");
    }

    // A cropped plan can stop two perpendicular avenues just shy
    // of the same corner. Check the whole turn before adding either arm.
    static void CheckGridArcs()
    {
        foreach(var mode in new[]{"grid","flat","short","water","cliff","border","old","past","bridge",
            "station","protected","third","rail","exit"})
        foreach(int sign in new[]{-1,1})
        foreach(bool reverse in new[]{false,true})
        {
            var land=new WardTerrain{Limit=mode};
            var site=new CitySite{Terrain=land,HalfExtent=260};
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;g.Generation=4;
            var a=new CityPoint(mode=="short"?12:-95,0);
            var p=new CityPoint(48,0);
            var b=mode=="flat"?new CityPoint(177,3):new CityPoint(48,sign*125);
            void Road(CityPoint x,CityPoint y,byte era)=>g.InsertSurveyed(reverse?y:x,reverse?x:y,StreetClass.Arterial,era);
            Road(a,p,(byte)(mode=="old"?3:5));Road(p,b,5);
            if(mode=="past")g.Edges[0].Born--;
            if(mode=="bridge")g.Edges[0].Bridge=true;
            var centre=new CityPoint(36,12*sign);
            if(mode=="station")city.Station=centre;
            if(mode=="protected")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(centre,new CityPoint(1,0),3,3));
            if(mode=="third")g.InsertSurveyed(p,new CityPoint(159,0),StreetClass.Street,5);
            if(mode=="rail")g.InsertSurveyed(centre-new CityPoint(5,0),centre+new CityPoint(5,0),StreetClass.Rail,5);
            if(mode=="exit")site.ReserveRightOfWay(p,p+new CityPoint(100,0),5);
            var before=g.Encode();
            int made=city.EaseNewAvenues();
            if(mode!="grid")
            {
                if(made!=0 || !before.SequenceEqual(g.Encode()))throw new Exception("moved protected grid turn "+mode);
                continue;
            }
            if(made!=1 || g.FindNode(p,.1)>=0 || g.FindNode(a,.01)<0 || g.FindNode(b,.01)<0 ||
               g.Edges.Count(e=>e.Alive)!=13)throw new Exception("right angled grid corner was not rounded");
            int samples=0;
            foreach(var n in g.Nodes.Where(z=>g.Degree(z.Id)==2))
            {
                var arms=n.Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive).ToArray();
                double radius=g.BendRadius(n.Id,arms[0],arms[1]);
                if(radius<40)throw new Exception("short grid arc "+radius);
                if(Math.Abs(radius-41)<.0001)samples++;
                foreach(var e in arms)
                {
                    double chord=(g.PA(e)-g.PB(e)).Length;
                    if(e.A==g.FindNode(a,.01) || e.B==g.FindNode(b,.01))continue;
                    if(chord>6 || 41-Math.Sqrt(41*41-chord*chord*.25)>.12)throw new Exception("coarse grid arc");
                }
            }
            var saved=g.Encode();
            if(samples!=10 || city.EaseNewAvenues()!=0 || !saved.SequenceEqual(g.Encode()) ||
               !saved.SequenceEqual(CityStreetGraph.Decode(saved).Encode()))throw new Exception("unstable grid turn");
        }
    }

    static void CheckOverlappingApproaches()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(string mode in new[]{"covered","gap","detour","bridge","rail","new","belt","past"})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=300,Centre=new CityPoint(-110,-85)}){Era=5};
            var g=city.Graph;g.Generation=4;
            var p=new CityPoint(0,0);var a=new CityPoint(20,0);
            var b=new CityPoint(40,15);var q=new CityPoint(40,25);
            var u=new CityPoint(17,mode=="detour"?42:9);var v=new CityPoint(34,21);
            void Road(CityPoint x,CityPoint y,StreetClass kind=StreetClass.Lane,byte era=4)=>
                g.InsertSurveyed(reverse?y:x,reverse?x:y,kind,era);
            Road(p,a,StreetClass.Arterial,5);Road(b,q,StreetClass.Arterial,5);
            if(mode=="past")g.Edges[1].Born--;
            Road(p,new CityPoint(-90,-15));Road(q,new CityPoint(46,110));
            Road(p,u);Road(v,q);
            if(mode!="gap")
            {
                var kind=mode=="rail"?StreetClass.Rail:mode=="belt"?StreetClass.Expressway:StreetClass.Lane;
                Road(u,v,kind,(byte)(mode is "new" or "belt"?5:4));
                if(mode=="bridge")g.Edges.Last().Bridge=true;
            }
            var original=g.Encode();
            int added=CityAvenueConnections.Weave(g,5);
            if(mode=="covered")
            {
                if(added!=0 || !original.SequenceEqual(g.Encode()))throw new Exception("wove over an existing lane");
                if(city.PruneConnectedStubs(extend:false)!=2 || g.FindNode(a,.1)>=0 || g.FindNode(b,.1)>=0 ||
                   !g.Connected(g.FindNode(u,.1),g.FindNode(v,.1)))
                    throw new Exception("damaged through lane while trimming duplicate diagonal");
                continue;
            }
            if(added!=1 || !g.Connected(g.FindNode(a,.01),g.FindNode(b,.01)))
                throw new Exception("lost real gap between two clipped roads "+mode);
        }
        foreach(bool connected in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=200}){Era=4};
            var g=city.Graph;g.Generation=2;g.PlanEra=4;
            var p=new CityPoint(0,5);var q=new CityPoint(-5.4,-6.6);
            g.InsertSurveyed(p,default,StreetClass.Arterial,4);
            g.InsertSurveyed(p,new CityPoint(0,120),StreetClass.Lane,3);
            g.InsertSurveyed(q,new CityPoint(-80,-16),StreetClass.Lane,3);
            if(connected)g.InsertSurveyed(p,q,StreetClass.Lane,3);
            city.JoinApproaches();
            if(g.Connected(g.FindNode(default,.01),g.FindNode(q,.01))==connected ||
               g.Connected(g.FindNode(p,.01),g.FindNode(q,.01))!=connected)
                throw new Exception("return from a 5 m overhang did not respect the existing connection");
        }
    }

    static void CheckTightGridTurns()
    {
        foreach(var mode in new[]{"tangent","earlier","branch","end","old","bridge","junction","exit",
            "station","reserve","cross","border","water","cliff","road-reserve"})
        foreach(int sign in new[]{-1,1})
        foreach(bool reverse in new[]{false,true})
        {
            var site=new CitySite{Terrain=new WardTerrain{Limit=mode},HalfExtent=280};
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;g.Generation=4;
            void Road(CityPoint x,CityPoint y,StreetClass kind=StreetClass.Arterial)=>
                g.InsertSurveyed(reverse?y:x,reverse?x:y,kind,4);
            if(mode is "tangent" or "earlier" or "branch")
            {
                // One R41 arc ends 35.23 m before the next 59.69 degree
                // turn. Its last chords lie inside the pavement of the next
                // tangent, with no other street, exit or published frontage.
                var u=new CityPoint(-45.95,sign*1.42);
                var v=new CityPoint(-40.64,sign*.36);
                var a=new CityPoint(-35.23,0);
                var b=CityPoint.FromAngle(sign*59.69*Math.PI/180,115);
                Road(u,v);Road(v,a);Road(a,default);Road(default,b);
                if(mode=="earlier")g.Edges[0].Born--;
                if(mode=="branch")Road(v,v+new CityPoint(0,-sign*120),StreetClass.Street);
                var snapshot=g.Encode();
                int made=city.EaseNewAvenues();
                if(mode!="tangent")
                {
                    if(made!=0 || !snapshot.SequenceEqual(g.Encode()))throw new Exception("shared grid clearance "+mode);
                    continue;
                }
                if(made!=1 || g.FindNode(default,.1)>=0 || !g.Edges[0].Alive || !g.Edges[1].Alive ||
                   g.FindNode(b,.01)<0)throw new Exception("blocked a continuous avenue at its own tangent");
                foreach(var n in g.Nodes.Where(z=>g.Degree(z.Id)==2))
                {
                    var arms=n.Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive).ToArray();
                    if(g.BendRadius(n.Id,arms[0],arms[1])<40)throw new Exception("tight return below R40");
                }
                continue;
            }

            // A new road can turn back on itself after its far branch
            // is trimmed. Keep both accesses and their existing geometry.
            var start=new CityPoint(160,0);var p=new CityPoint(60,0);
            var q=new CityPoint(45,30*sign);var end=new CityPoint(2,-18*sign);
            var tail=new CityPoint(-102,-18*sign);
            Road(start,p);Road(p,q);Road(q,end,StreetClass.Lane);Road(end,tail,StreetClass.Street);
            if(mode=="old")g.Edges[2].Born--;
            if(mode=="bridge"){Road(start,new CityPoint(210,0));g.Edges.Last().Bridge=true;}
            if(mode=="junction")Road(q,q+new CityPoint(0,90*sign),StreetClass.Lane);
            if(mode=="exit")site.ReserveRightOfWay(q,q+new CityPoint(100,0),5);
            if(mode=="station")city.Station=end;
            if(mode=="road-reserve")site.ReserveRightOfWay((q+end)*.5,(q+end)*.5+new CityPoint(0,55*sign),2);
            var mid=(p+end)*.5;
            if(mode=="cross")Road(mid-new CityPoint(0,5),mid+new CityPoint(0,5),StreetClass.Rail);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(mid,new CityPoint(1,0),3,3));
            var before=g.Encode();
            int changed=city.EaseNewAvenues();
            if(mode!="end")
            {
                if(changed!=0 || !before.SequenceEqual(g.Encode()))throw new Exception("moved protected return "+mode);
                continue;
            }
            if(changed!=1 || g.FindNode(q,.1)>=0 || !g.Edges[0].Alive || !g.Edges[3].Alive ||
               !g.Connected(g.FindNode(p,.01),g.FindNode(end,.01)) || g.Edges.Last().Class!=StreetClass.Street ||
               city.EaseNewAvenues()!=0)throw new Exception("isolated or bent new district access");
        }
    }

    static void CheckProtectedBend()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(bool bridge in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=500}){Era=5};
            var g=city.Graph;
            var a=new CityPoint(-54,0);var b=new CityPoint(-17,0);var c=new CityPoint(0,18);
            var kind=bridge?StreetClass.Arterial:StreetClass.Expressway;
            StreetEdge Road(CityPoint x,CityPoint y,StreetClass width)=>
                g.Edges[g.Insert(reverse?y:x,reverse?x:y,width,4).Single()];
            var deck=Road(a,b,kind);deck.Bridge=bridge;
            var landing=Road(b,default,kind);
            var local=Road(default,c,kind);
            if(!bridge)
            {
                var ramp=Road(b,new CityPoint(-58,11),StreetClass.Street);
                if(!g.IsSlipArm(ramp,g.FindNode(b,.01)))throw new Exception("missing slip arm fixture");
            }
            var before=g.Edges.Select(e=>(g.PA(e),g.PB(e),e.Bridge,e.Alive)).ToArray();
            if(city.LimitBends()!=1 || deck.Class!=kind || landing.Class!=kind ||
               local.Class!=StreetClass.Street || city.LimitBends()!=0 ||
               !before.SequenceEqual(g.Edges.Select(e=>(g.PA(e),g.PB(e),e.Bridge,e.Alive))))
                throw new Exception("lost a landing or extended its protected width around a tight bend");
        }
    }

    static void CheckClippedTurn()
    {
        foreach(string mode in new[]{"open","reverse","modern","short","short-reverse","short-modern",
            "shore","pinch","rail-root","verge","skinny","away","old","gate","bridge",
            "water","cliff","border","second","rail","roof","reserve","farm","proximity","station","twin"})
        {
            var ground=new WardTerrain{Limit=mode=="second"?"":mode};
            ground.StreetGround=mode=="second"?new WardTerrain{Limit="water"}:ground;
            var city=new CityGrowth(new CitySite{Terrain=ground,HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;g.LimitedFrontage=mode!="modern" && mode!="short-modern";
            bool reverse=mode=="reverse" || mode=="short-reverse";
            bool wide=mode is "open" or "reverse" or "modern";
            bool tight=mode is "short" or "short-reverse" or "short-modern";
            var first=new CityPoint(10,wide?44:mode=="short-modern"?21:mode=="skinny"?2:10);
            var last=new CityPoint(wide?54:45,0);
            var rear=new CityPoint(10,90);
            var far=new CityPoint(mode=="away"?-85:140,0);
            void Avenue(CityPoint p,CityPoint q,byte era)=>g.Insert(reverse?q:p,reverse?p:q,StreetClass.Arterial,era);
            Avenue(rear,first,(byte)(mode=="old"?2:5));
            if(mode=="bridge")g.Edges.Last().Bridge=true;
            Avenue(last,far,5);
            if(mode=="rail-root")g.Insert(rear,new CityPoint(10,140),StreetClass.Rail,4);
            else Avenue(rear,new CityPoint(10,140),2);
            Avenue(far,new CityPoint(far.X,90),2);
            // The rear street already serves both sides. A denied
            // corner must not trigger an unrelated orphan ward survey.
            Avenue(new CityPoint(10,140),new CityPoint(far.X,90),2);
            if(mode=="rail")g.Insert(new CityPoint(30,-50),new CityPoint(30,60),StreetClass.Rail,4);
            if(mode=="proximity")g.Insert(new CityPoint(26,7),new CityPoint(42,7),StreetClass.Street,3);
            if(mode=="station")city.Station=new CityPoint(28,-20);
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=far}};
            city.Walls.Add(new CityWall{Demolished=mode!="gate"});
            var layout=new CityLayout();
            var area=CityGeometry.Quad(new CityPoint(27,8),new CityPoint(1,0),5,4);
            if(mode=="farm")layout.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=area.ToList()});
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(area);
            if(mode=="roof")layout.Facilities.Add(new CityBuilding{Kind=CityBuildingKind.House,
                Width=10,Depth=8,Centre=new CityPoint(27,8),Footprint=area});
            var initial=g.Encode();int begin=g.Edges.Count;
            var approaches=g.Edges.Select(e=>(g.PA(e),g.PB(e),e.Class,e.Era,e.Alive)).ToArray();
            layout.FinishApproaches(city);
            bool narrow=mode=="shore" || mode=="verge";
            bool expect=narrow || wide || tight;
            if(!expect)
            {
                if(!g.Encode().SequenceEqual(initial))throw new Exception($"incomplete or unsafe turn {mode}");
                continue;
            }
            if(!approaches.SequenceEqual(g.Edges.Take(begin).Select(e=>(g.PA(e),g.PB(e),e.Class,e.Era,e.Alive))))
                throw new Exception("published approach moved or narrowed "+mode);
            int start=g.FindNode(first,.01),end=g.FindNode(last,.01);
            int prev=-1,n=start,steps=0;
            double minRadius=double.PositiveInfinity;
            var direction=(first-rear).Normalized;
            while(n!=end && steps<14)
            {
                if(g.Degree(n)!=2)throw new Exception($"disconnected corner {mode} at {g.P(n)}");
                int next=g.Nodes[n].Edges.Single(id=>id>=begin && g.Edges[id].Alive && id!=prev);
                var e=g.Edges[next];
                int point=e.A==n?e.B:e.A;
                var v=g.P(point)-g.P(n);
                var expected=wide?StreetClass.Arterial:StreetClass.Street;
                if(prev>=0 && !narrow)
                {
                    double radius=g.BendRadius(n,g.Edges[prev],e);
                    minRadius=Math.Min(minRadius,radius);
                    if(radius<=41.01 && (v.Length>6.0001 ||
                       radius-Math.Sqrt(radius*radius-v.Length*v.Length*.25)>.12001))
                        throw new Exception("clipped turn overshot its chord budget "+mode);
                }
                if(e.Bridge || e.Class!=expected || CityPoint.Dot(direction,v.Normalized)<(narrow && steps==0?-.06:.93) ||
                    v.Length<1 || !CityAvenueConnections.DryShoulders(g,g.P(n),g.P(point),expected))
                    throw new Exception($"bad transition at {n} in {mode}");
                steps++;n=point;direction=v.Normalized;prev=next;
            }
            var snapshot=g.Encode();
            if(n!=end || g.Degree(end)!=2 || steps<4 || CityPoint.Dot(direction,(far-last).Normalized)<(narrow?.76:.93) ||
                wide && (minRadius<40 || minRadius>41.01) || tight && !(minRadius<40) ||
                layout.FinishApproaches(city)!=0 || !snapshot.SequenceEqual(g.Encode()))
                throw new Exception("incomplete street turn "+mode);
        }
    }

    // Both short arms of a raster-clipped cross street have just one
    // junction between them. Keep front doors accessible at local width.
    static void CheckClippedCross()
    {
        foreach(string mode in new[]{"empty","south","both","mirrored","through","long","rail","historic",
            "station","span","twin","walls","reservation","gate","nonorthogonal","track","trunk","parallel"})
        {
            var ground=new WardTerrain();
            ground.StreetGround=ground;
            var city=new CityGrowth(new CitySite{Terrain=ground,HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;g.LimitedFrontage=true;
            var hub=new CityPoint(115,0);
            var south=new CityPoint(115,-25);
            var north=new CityPoint(mode=="nonorthogonal"?145:115,mode=="long"?145:50);
            var way=mode=="rail"?StreetClass.Rail:StreetClass.Street;
            g.Insert(new CityPoint(0,0),hub,way,4);
            g.Insert(hub,new CityPoint(240,0),way,4);
            bool flip=mode=="mirrored";
            var s=g.Edges[g.Insert(flip?hub:south,flip?south:hub,StreetClass.Arterial,4).Single()];
            var n=g.Edges[g.Insert(flip?north:hub,flip?hub:north,StreetClass.Arterial,(byte)(mode=="historic"?2:4)).Single()];
            var wall=new CityWall{Demolished=mode!="walls"};
            city.Walls.Add(wall);
            if(mode=="span")n.Bridge=true;
            if(mode=="twin")city.Site.Twins=new[]{new CityTwinJoin{Centre=north}};
            if(mode=="through")g.Insert(north,north+new CityPoint(100,0),StreetClass.Street,3);
            if(mode=="station")city.Station=north;
            if(mode=="reservation")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(north,new CityPoint(1,0),5,4));
            if(mode=="gate")wall.Gates.Add(south);
            if(mode=="track")city.Site.PassengerCorridors=new[]{north};
            if(mode=="trunk")city.Site.Trunks.Add(new[]{north,north+new CityPoint(80,10)});
            if(mode=="parallel")city.Site.Trunks.Add(new[]{new CityPoint(132,-80),new CityPoint(132,120)});
            var layout=new CityLayout();
            void Home(CityPoint at)
            {
                var lot=new CityLot{Zone=CityZone.Slab};
                lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=at,Width=9,Depth=8,
                    Footprint=CityGeometry.Quad(at,new CityPoint(1,0),9,8)});
                layout.Lots.Add(lot);
            }
            if(mode=="both" || mode=="mirrored")Home(north+new CityPoint(10,-7));
            if(mode!="empty")Home(south+new CityPoint(10,3));
            layout.FinishApproaches(city);
            bool local=mode is "both" or "mirrored" or "south" or "empty";
            bool Good(StreetEdge e,bool serves)=>!local ? e.Alive && e.Class==StreetClass.Arterial :
                serves ? e.Alive && e.Class==StreetClass.Street : !e.Alive;
            if(!Good(n,mode=="both" || mode=="mirrored") || !Good(s,mode!="empty") ||
               !g.Edges[0].Alive || !g.Edges[1].Alive || layout.FinishApproaches(city)!=0)
                throw new Exception($"unserved or over-wide grid crossing {mode} south={s.Alive}/{s.Class} north={n.Alive}/{n.Class}");
        }
    }

    // A new route continuing a street at both ends should carry traffic.
    // Measure the shoulders first. Keep the smaller access between yards
    // and on the last few metres of a pedestrian street.
    static void CheckThroughWidths()
    {
        foreach(string mode in new[]{"wide","old","narrow","only-foot","short","roof","reserve"})
        {
            var city=new CityGrowth(new CitySite{Terrain=new WardTerrain(),HalfExtent=500}){Era=5};
            var g=city.Graph;g.PlanEra=5;
            var layout=new CityLayout();
            var left=new CityPoint(-80,0);var target=new CityPoint(0,0);
            var a=new CityPoint(mode=="short"?9:68,0);var b=a+new CityPoint(90,0);
            g.Insert(left,target,mode=="only-foot"?StreetClass.Lane:StreetClass.Street,3);
            g.Insert(left,new CityPoint(-80,-120),StreetClass.Arterial,2);
            g.Insert(left,new CityPoint(-80,120),StreetClass.Arterial,2);
            var first=g.Insert(a,b,mode=="old"?StreetClass.Lane:StreetClass.Arterial,4).Single();
            city.Walls.Add(new CityWall{Demolished=true});
            var lot=new CityLot{Zone=CityZone.Industry};
            var house=b-new CityPoint(22,-18);
            lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.Factory,Centre=house,Width=18,Depth=10,
                Footprint=CityGeometry.Quad(house,new CityPoint(1,0),9,5)});
            layout.Lots.Add(lot);
            var barrier=CityGeometry.Quad(new CityPoint(32,9),new CityPoint(1,0),8,5);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(barrier);
            if(mode=="roof")lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=new CityPoint(32,9),
                Width=16,Depth=10,Footprint=barrier});
            if(mode=="narrow")layout.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=barrier.ToList()});
            layout.FinishApproaches(city);
            var link=g.Edges.Skip(first+1).Single(e=>e.Alive);
            if(link.Class!=(mode=="wide"?StreetClass.Street:StreetClass.Lane) ||
               !g.Connected(g.FindNode(a,.01),g.FindNode(target,.01)) || layout.FinishApproaches(city)!=0)
                throw new Exception($"ward traffic width {mode} got {link.Class}");
        }
    }

    // Old approach lanes that touch a widened pavement must also have
    // a graph junction. Proximity to a station never permits crossing rail.
    static void CheckStationFronts()
    {
        foreach(string mode in new[]{"under","bend","rim","station","reserve","rail","cliff","remote"})
        {
            var terrain=new WardTerrain{Limit=mode};
            var city=new CityGrowth(new CitySite{Terrain=terrain,HalfExtent=600}){Era=5};
            var g=city.Graph;
            g.PlanEra=5;g.LimitedFrontage=true;
            double gap=mode is "under" or "bend"?1.3:mode=="rim"?5.6:mode=="remote"?48:9.8;
            var ring=new System.Collections.Generic.List<CityPoint>{new(30,-120),new(30,-12),
                new(30,mode is "under" or "bend"?.8:6),new(30,100)};
            if(mode=="bend")ring.Insert(3,new CityPoint(30,1.25));
            city.Walls.Add(new CityWall{Demolished=true,RingStreet=ring});
            g.InsertPolyline(ring,StreetClass.Arterial,2);
            g.Insert(new CityPoint(0,-120),ring[0],StreetClass.Street,2);
            if(mode=="bend")g.Insert(new CityPoint(8,1.25),ring[3],StreetClass.Street,4);
            var start=new CityPoint(30+gap,0);var end=start+new CityPoint(16,42);
            city.Station=end+new CityPoint(42,0);
            g.Insert(start,end,StreetClass.Lane,1);
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(
                CityGeometry.Quad(new CityPoint(35,0),new CityPoint(1,0),1.5,60));
            if(mode=="rail")g.Insert(new CityPoint(35,-60),new CityPoint(35,65),StreetClass.Rail,4);
            var layout=new CityLayout();
            int begin=g.Edges.Count;
            layout.FinishApproaches(city);
            int tip=g.FindNode(start,.01);
            var joints=g.Edges.Skip(begin).Where(e=>e.Alive && e.Class==StreetClass.Lane).ToArray();
            bool expected=mode is "rim" or "under" or "bend" or "station";
            if(!g.Connected(tip,g.FindNode(end,.01)) || (joints.Length>0)!=expected || expected &&
                (joints.Length!=1 || g.Degree(tip)!=2 || (g.PA(joints[0])-g.PB(joints[0])).Length>11))
                throw new Exception("old station street "+mode+" links="+joints.Length);
            if(layout.FinishApproaches(city)!=0)throw new Exception("station link changed on reprint");
        }
    }

    // A path to a lookout can spring from an accessible avenue. It
    // cannot justify the rest of an isolated grid that has no addresses.
    sealed class InletEdge : ICityCoastalGround
    {
        public bool IsWater(double x,double y)=>y>70;
        public bool IsSea(double x,double y)=>IsWater(x,y);
        public bool StopRoad(double x,double y)=>IsWater(x,y);
        public bool IsSteep(double x,double y)=>false;
    }

    static void CheckForeshoreService()
    {
        foreach(bool occupied in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new InletEdge(),HalfExtent=1320}){Era=5};
            var g=city.Graph;
            g.PlanEra=5;
            var l=new CityLayout();
            void Road(int x,int y,int endX,int endY,StreetClass kind=StreetClass.Arterial)=>
                g.Insert(new CityPoint(x,y),new CityPoint(endX,endY),kind,5);
            Road(-180,-130,50,-130);
            Road(-180,-130,-180,0);
            Road(-180,0,50,0);
            Road(50,0,50,-130);
            Road(-60,0,-60,60,StreetClass.Street);
            int lastActive=g.Edges.Count;
            Road(295,-30,354,-30);
            Road(324,-30,324,60,StreetClass.Street);
            Road(480,-386,480,-177);
            Road(480,-237,234,-237,StreetClass.Street);
            Road(480,-302,343,-302,StreetClass.Street);
            Road(343,-302,343,-237,StreetClass.Lane);
            if(occupied)
            {
                foreach(var house in new[]{new CityPoint(318,-52),new CityPoint(364,-251)})
                {
                    var plot=new CityLot{Zone=CityZone.Slab};
                    plot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=house,
                        Width=18,Depth=8,Axis=new CityPoint(1,0),
                        Footprint=CityGeometry.Quad(house,new CityPoint(1,0),9,4)});
                    l.Lots.Add(plot);
                }
            }
            l.FinishApproaches(city);
            if(l.Greenways.Count!=(occupied?2:1) ||
               g.Edges.Skip(lastActive).Any(e=>e.Alive)!=occupied ||
               g.Edges.Skip(lastActive).Any(e=>e.Alive && g.PA(e).Y<-200)!=occupied ||
               l.Greenways.Any(w=>g.FindNode(w[0],.05)<0 || g.Degree(g.FindNode(w[0],.05))==0))
                throw new Exception($"isolated suburban loop or self-supporting waterfront path occupied={occupied} paths={l.Greenways.Count}");
            var copy=g.Encode();
            if(l.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(copy))
                throw new Exception("waterfront path changed on second print");
        }
    }

    sealed class HiddenBrook : ICityCoastalGround
    {
        public bool IsWater(double x,double y)=>y>68 && Math.Abs(x-y+50)<2;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSea(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }

    // A clipped outer ring once painted a 35 m motorway in a residential
    // block. A crossing rail or a vertex in a bend is not a second exit.
    static void CheckClippedBypass()
    {
        var g=new CityStreetGraph();
        g.Generation=7;
        void Road(double x,double y,double a,double b,StreetClass cls,byte era=5)=>
            g.Insert(new CityPoint(x,y),new CityPoint(a,b),cls,era);
        Road(-100,0,100,0,StreetClass.Arterial,2);
        Road(-100,100,100,100,StreetClass.Street,3);
        Road(10,0,10,100,StreetClass.Expressway);
        Road(10,100,18,132,StreetClass.Expressway);
        Road(18,132,43,146,StreetClass.Expressway);
        Road(-50,0,-50,35.5,StreetClass.Expressway);
        Road(-74,0,-74,-60,StreetClass.Expressway,0);
        Road(-80,26,-30,26,StreetClass.Rail,4);
        Road(30,-45,100,-45,StreetClass.Expressway);
        Road(170,-60,210,-60,StreetClass.Expressway);
        Road(210,-60,193,-20,StreetClass.Expressway);
        Road(193,-20,170,-60,StreetClass.Expressway);
        g.TidyDeadEnds(5);
        var roads=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Expressway).ToList();
        if(roads.Count!=2 || roads.Count(e=>e.Era==0)!=1 ||
           !roads.Any(e=>(g.PB(e)-g.PA(e)).Length==100) ||
           Math.Abs(g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail).Sum(e=>(g.PB(e)-g.PA(e)).Length)-50)>.01)
            throw new Exception($"clipped motorway left {roads.Count} pieces instead of one through link and an older trunk");
        var bytes=g.Encode();
        g.TidyDeadEnds(5);
        if(!g.Encode().SequenceEqual(bytes) || !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
            throw new Exception("repeated junction survey or graph reload moved a driveway");
        CheckLocalBelt();
    }

    // A long clipped waterfront strip may cross dozens of lanes and
    // still have only one radial leading to another district. The two
    // arms of that radial count once, even if its outer half is upgraded.
    static void CheckLocalBelt()
    {
        foreach(var mode in new[]{"lanes","streets","radial","multiple","trunk","bridge","platform","old"})
        foreach(bool reverse in new[]{false,true})
        {
            var g=new CityStreetGraph{Generation=7};
            void Cross(int x,StreetClass kind,byte era)=>
                g.Insert(new CityPoint(x,-68),new CityPoint(x,68),kind,era);
            bool lane=mode=="lanes";
            Cross(-254,mode=="trunk"?StreetClass.Trunk:lane?StreetClass.Lane:StreetClass.Street,1);
            Cross(254,lane?StreetClass.Lane:StreetClass.Street,1);
            Cross(-171,StreetClass.Lane,1);
            Cross(-100,StreetClass.Street,3);
            Cross(0,mode=="lanes"?StreetClass.Lane:mode=="radial"?StreetClass.Expressway:StreetClass.Arterial,0);
            Cross(127,mode=="multiple"?StreetClass.Arterial:StreetClass.Lane,2);
            int first=g.Edges.Count;
            for(int i=0;i<52;i++)
            {
                double x=reverse?260-10*i:-260+10*i;
                g.Insert(new CityPoint(x,0),new CityPoint(x+(reverse?-10:10),0),StreetClass.Expressway,5);
            }
            if(mode=="bridge")g.Edges.First(e=>e.Alive && e.Era==2).Bridge=true;
            if(mode=="platform")g.PassengerTerminal=new CityRailTerminal(new CityPoint(172,10),new CityPoint(0,1));
            if(mode=="old")g.Generation++;
            int before=g.Edges.Count;
            var former=g.Edges.Where(e=>e.Alive && e.Era!=5).Select(e=>(e.Id,e.Class)).ToArray();
            CityAvenueConnections.FinishBelt(g);
            var strip=g.Edges.Skip(first).Where(e=>e.Alive && e.Era==5).ToList();
            double length=strip.Sum(e=>(g.PA(e)-g.PB(e)).Length);
            bool local=mode is "lanes" or "streets" or "radial";
            if(Math.Abs(length-(mode=="old"?520:508))>.01 || before!=g.Edges.Count ||
               strip.Any(e=>e.Class!=(local?StreetClass.Street:StreetClass.Expressway)) ||
               former.Any(t=>!g.Edges[t.Id].Alive || g.Edges[t.Id].Class!=t.Class))
                throw new Exception($"incorrect belt role {mode} reverse={reverse} length={length}");
            var bytes=g.Encode();
            CityAvenueConnections.FinishBelt(g);
            if(!bytes.SequenceEqual(g.Encode()) || !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
                throw new Exception("clipped belt changed on repeated survey "+mode);
        }
    }

    // A bend can have two, three or more edges even though neither end
    // goes anywhere. A rail crossing splits it again without adding access.
    static void CheckUnservedFragments()
    {
        var city=new CityGrowth(new CitySite{Terrain=new HiddenBrook(),HalfExtent=850,Seed=137}){Era=5};
        var g=city.Graph;
        g.PlanEra=5;g.Generation=6;
        void Road(double x,double y,double a,double b,StreetClass kind,byte era=4)=>
            g.Insert(new CityPoint(x,y),new CityPoint(a,b),kind,era);
        Road(-110,0,110,0,StreetClass.Arterial,2);
        Road(0,0,0,-40,StreetClass.Street);
        // The west detached group folds round a bay, the east one is a
        // small grid junction. Neither touches a street, gate or building.
        Road(-215,-90,-215,-114,StreetClass.Lane,1);
        Road(-215,-114,-203,-126,StreetClass.Lane,1);
        Road(-203,-126,-184,-126,StreetClass.Lane,1);
        Road(-195,-150,-195,-90,StreetClass.Rail);
        Road(130,-90,199,-90,StreetClass.Arterial);
        Road(166,-90,166,-133,StreetClass.Street);
        // Do not sacrifice a bridge, a farm entry, an
        // inhabited lane or a historical alignment for being short.
        Road(-250,-218,-190,-218,StreetClass.Street);
        Road(-190,-218,-157,-242,StreetClass.Lane,1);
        Road(105,-243,161,-243,StreetClass.Street);
        Road(-82,-311,-35,-311,StreetClass.Lane,2);
        Road(168,-310,203,-311,StreetClass.Street);
        g.Edges[g.Edges.Count-1].Bridge=true;
        var l=new CityLayout();
        var home=new CityLot{Zone=CityZone.Old};
        home.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=new CityPoint(-228,-230),
            Width=8,Depth=10,Footprint=CityGeometry.Quad(new CityPoint(-228,-230),new CityPoint(1,0),4,5)});
        l.Lots.Add(home);
        l.Lots.Add(new CityLot{Zone=CityZone.Field,
            Outline=CityGeometry.Quad(new CityPoint(127,-264),new CityPoint(1,0),18,11).ToList()});
        Road(-100,-416,-50,-416,StreetClass.Street);
        city.Station=new CityPoint(-75,-435);
        var keep=g.Edges.Where(e=>e.Alive && (e.Class==StreetClass.Rail ||
            g.PA(e).Y> -60 || g.PA(e).Y< -160)).ToArray();
        int ghosts=g.Edges.Count(e=>e.Alive)-keep.Length;
        if(ghosts<6 || keep.Length<8)throw new Exception("invalid clipped street fixture");
        l.FinishApproaches(city);
        if(keep.Any(e=>!e.Alive) || g.Edges.Count(e=>e.Alive)!=keep.Length)
            throw new Exception($"unserved coastal roads {g.Edges.Count(e=>e.Alive)-keep.Length}/{ghosts} remain or access was lost");
        var bytes=g.Encode();
        if(l.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(bytes) ||
           !CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes))
            throw new Exception("repeated frontage pass changed the retained road sheet");
    }

    static void NoUselessRiverbankCrosswalks()
    {
        var graph=new CityStreetGraph();
        var u=new CityPoint(1,0);
        graph.Insert(u*-100,u*130,StreetClass.Arterial,5);
        graph.Insert(default,new CityPoint(0,-100),StreetClass.Street,5);
        int node=graph.FindNode(default,.01);
        var east=graph.Edges.Single(e=>e.Alive && e.Class==StreetClass.Arterial && e.A==node);
        var west=graph.Edges.Single(e=>e.Alive && e.Class==StreetClass.Arterial && e.B==node);
        var centre=new CityPoint(12,0);
        var layout=new CityLayout();
        var survey=new CityCrossingSurvey(graph,layout);
        if(survey.HasCrossingDestination(east,centre,u.Perp) ||
           !survey.HasCrossingDestination(east,centre,u.Perp*-1))
            throw new Exception("an empty river railing counted as an opposite destination");
        var lot=new CityLot();
        layout.Lots.Add(lot);
        void House(double x)
        {
            var p=new CityPoint(x,19);
            lot.Buildings.Add(new CityBuilding{Centre=p,Footprint=CityGeometry.Quad(p,u,3,3)});
        }
        House(63);
        if(new CityCrossingSurvey(graph,layout).HasCrossingDestination(east,centre,u.Perp))
            throw new Exception("a distant address justified a zebra beyond 45 m");
        House(51);
        if(!new CityCrossingSurvey(graph,layout).HasCrossingDestination(east,centre,u.Perp))
            throw new Exception("a reachable riverbank house lost its crossing");
        graph.Water=(x,y)=>y>12 && y<14;
        if(new CityCrossingSurvey(graph,layout).HasCrossingDestination(east,centre,u.Perp))
            throw new Exception("a building across water justified a zebra");
        graph.Water=(x,y)=>false;
        graph.Insert(default,new CityPoint(0,100),StreetClass.Street,5);
        if(!survey.HasCrossingDestination(east,centre,u.Perp))
            throw new Exception("a true four-way crossing was treated as a dead bank");
        var spacing=new CityCrossingSpacing(graph);
        if(!spacing.TryAdd(west,u*-12) || spacing.TryAdd(east,u*14) || spacing.TryAdd(east,u*47.99) ||
           !spacing.TryAdd(east,u*48))throw new Exception("broken 60 m stationing through a four-way");
        var links=new CityStreetGraph();
        links.InsertPolyline(new[]{0,4,20,27,66}.Select(x=>u*x).ToList(),StreetClass.Street,5);
        var local=new CityCrossingSpacing(links);
        if(!local.TryAdd(links.Edges[0],u) || local.TryAdd(links.Edges[3],u*32.99) ||
           !local.TryAdd(links.Edges[3],u*33))throw new Exception("short samples erased the 32 m spacing");
    }

    static void NoShortDeadEndSignals()
    {
        foreach(int length in new[]{37,64,65,79})
        {
            var g=new CityStreetGraph();
            g.Insert(new CityPoint(-110,0),new CityPoint(110,0),StreetClass.Arterial,5);
            g.InsertPolyline(new[]{0,11,26,length}.Select(y=>new CityPoint(0,y)).ToArray(),StreetClass.Street,5);
            int hub=g.FindNode(default,.05);
            var arm=g.Edges.Single(e=>e.Alive && e.Class==StreetClass.Street && e.A==hub);
            var layout=new CityLayout();
            var stop=new CityPoint(0,length);
            if(g.ReachLength(arm,hub,out int end)!=length || !g.P(end).Equals(stop) ||
                g.IsSignalApproach(arm,hub,layout)!=(length>=65))
                throw new Exception("traffic light depth ignored the full blind chain "+length);
            g.PassengerTerminal=new CityRailTerminal(stop,new CityPoint(1,0));
            if(!g.IsSignalApproach(arm,hub,layout))
                throw new Exception("station square did not protect its approach");
            g.PassengerTerminal=null;
            layout.Facilities.Add(new CityBuilding{Centre=stop,Landmark=CityLandmarkKind.Stadium});
            if(!g.IsSignalApproach(arm,hub,layout))
                throw new Exception("landmark square did not protect its approach");
        }
    }

    static void CheckInlandApproaches()
    {
        foreach(string mode in new[]{"empty","old","bridge","rail","market","yard","crops","park","crossing",
            "quarry","lookout","station","reservation","twin","future","turn","overrun"})
        foreach(bool reverse in new[]{false,true})
        {
            var terrain=new WardTerrain();
            var site=new CitySite { Terrain=terrain,HalfExtent=460,
                Centre=mode=="market"?default:new CityPoint(0,-106) };
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;
            var map=new CityLayout();
            var u=new CityPoint(1,0);var v=u.Perp;
            var tip=mode=="overrun"?u*32:new CityPoint(112,16);
            g.Insert(v*(-175),default,StreetClass.Street,2);
            g.Insert(default,mode=="turn"?u*(-155):v*175,StreetClass.Street,2);
            if(mode=="overrun")
            {
                g.Kill(e=>e.Alive);
                g.Insert(u*(-100),default,StreetClass.Lane,4);
                g.Insert(v*(-175),default,StreetClass.Street,2);
                g.Insert(u*(-100),v*(-175),StreetClass.Street,2);
            }
            var trace=mode=="overrun"?new[]{default(CityPoint),tip}:new[]{default(CityPoint),u*56,tip};
            if(reverse)Array.Reverse(trace);
            g.InsertPolyline(trace,StreetClass.Lane,(byte)(mode=="old"?3:5));
            var leaf=g.FindNode(tip,.1);
            if(mode=="bridge")g.Edges[g.Nodes[leaf].Edges.First()].Bridge=true;
            if(mode=="rail")g.Insert(u*31-v*70,u*31+v*70,StreetClass.Rail,4);
            var pt=new CityPoint(24,12);
            var plot=CityGeometry.Quad(pt,u,5,4);
            if(mode=="crops" || mode=="park")map.Lots.Add(new CityLot{
                Zone=mode=="crops"?CityZone.Field:CityZone.Park,Outline=plot.ToList()});
            if(mode=="quarry" || mode=="yard")
            {
                var b=new CityBuilding { Kind=mode=="yard"?CityBuildingKind.House:CityBuildingKind.Quarry,
                    Centre=pt,Axis=u,Width=10,Depth=8,Footprint=plot };
                if(mode=="quarry")map.Facilities.Add(b);
                else {var lot=new CityLot();lot.Buildings.Add(b);map.Lots.Add(lot);}
            }
            if(mode=="station")city.Station=tip;
            if(mode=="reservation")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(tip,u,2,2));
            if(mode=="lookout")map.Facilities.Add(new CityBuilding {Kind=CityBuildingKind.Watchtower,Centre=tip+v*13,
                Axis=u,Width=7,Depth=7,Footprint=CityGeometry.Quad(tip+v*13,u,3.5,3.5)});
            if(mode=="twin")site.Twins=new[]{new CityTwinJoin {Centre=tip}};
            if(mode=="future")site.Trunks.Add(new[]{site.Centre,tip+u*5,tip+u*318});
            if(mode=="crossing")site.ReserveRightOfWay(tip+u*2,tip+u*100,4);
            map.FinishApproaches(city);
            if((g.Degree(leaf)==0)!=(mode=="empty" || mode=="overrun") ||
               mode=="empty" && g.Edges.Any(e=>e.Alive && e.Class==StreetClass.Lane))
                throw new Exception($"inland approach {mode}, reverse={reverse}, degree={g.Degree(leaf)}");
            var bytes=g.Encode();
            if(map.FinishApproaches(city)!=0 || !g.Encode().SequenceEqual(bytes))
                throw new Exception("inland approach changed on publication "+mode);
        }
    }

    static void NoConnectedArterialStubs()
    {
        CheckInlandApproaches();
        foreach(string mode in new[]{"clear","water","oblique","served","reserved","long"})
        {
            var terrain=new WardTerrain{Limit=mode};
            var site=new CitySite{Terrain=terrain,HalfExtent=480,Centre=new CityPoint(-155,-155)};
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;
            var u=new CityPoint(1,0);
            g.Insert(new CityPoint(0,-100),new CityPoint(0,100),StreetClass.Street,5);
            var end=u*(mode=="long"?78:33);
            g.InsertPolyline(new[]{default(CityPoint),u*16,end},StreetClass.Arterial,5);
            var target=mode=="oblique"?CityPoint.FromAngle(.51):u.Perp;
            if(mode=="clear" || mode=="water" || mode=="oblique")
                g.Insert(u*61-target*70,u*61+target*70,StreetClass.Street,5);
            var property=new CityParcelIndex();
            var roof=CityGeometry.Quad(new CityPoint(26,16),u,3,3);
            if(mode=="served")property.Add(roof);
            if(mode=="reserved"){g.Reserves=new CityParcelIndex();g.Reserves.Add(roof);}
            int leaf=g.FindNode(end,.01);
            city.PruneConnectedStubs(property);
            bool joins=g.Degree(leaf)>1;
            bool kept=g.Degree(leaf)>0;
            bool primary=g.Nodes[leaf].Edges.Any(id=>g.Edges[id].Alive && g.Edges[id].Class==StreetClass.Arterial);
            if(mode=="clear" ? !joins || !primary :
                mode=="long" ? !primary :
                mode=="served" || mode=="reserved" ? !kept || primary : kept)
                throw new Exception("wrong treatment of "+mode+" connected street stub");
            var snapshot=g.Encode();
            if(city.PruneConnectedStubs(property)!=0 || !g.Encode().SequenceEqual(snapshot) ||
               !CityStreetGraph.Decode(snapshot).Encode().SequenceEqual(snapshot))
                throw new Exception("stub cleanup drifted or broke a V1 graph "+mode);
        }
    }

    sealed class ChannelTerrain : ICityGroundLimits
    {
        public double Width;
        public bool Shallow;
        public bool IsWater(double x,double y)=>Math.Abs(y)<Width*.5;
        public bool IsSteep(double x,double y)=>Shallow && y< -Width*.5-42;
        public bool StopRoad(double x,double y)=>IsWater(x,y)||IsSteep(x,y);
    }

    static void NoDualArterialNarrowRiverTrench()
    {
        foreach(string test in new[]{"empty","brook","narrow","wide","estuary","access","slope","bridge","skew",
            "curtain","fork","brooklet"})
        foreach(bool reverse in new[]{false,true})
        {
            double width=test switch{"empty"=>0,"brook"=>11.95,"narrow"=>12,"wide"=>65,"estuary"=>65.05,
                "curtain" or "fork"=>8.5,"brooklet"=>2.9,_=>35};
            var ground=new ChannelTerrain{Width=width,Shallow=test=="slope"};
            var city=new CityGrowth(new CitySite{Terrain=ground,HalfExtent=600,Centre=new CityPoint(0,90)});
            var g=city.Graph;
            double y=width*.5+23;
            var southA=new CityPoint(-120,-y);var southB=new CityPoint(120,-y);
            var northA=new CityPoint(-120,y);var northB=new CityPoint(120,y);
            if(test=="skew")northB=new CityPoint(25,225);
            if(test=="fork")northB=new CityPoint(-73,y);
            if(test is "curtain" or "fork" or "brooklet")
                city.Walls.Add(new CityWall{Demolished=true,RingStreet=new[]{southA,southB,northB,northA}.ToList()});
            void Road(CityPoint a,CityPoint b)=>g.Insert(reverse?b:a,reverse?a:b,StreetClass.Arterial,2);
            Road(southA,southB);
            Road(northA,northB);
            if(test=="access")Road(new CityPoint(0,y),new CityPoint(0,190));
            if(test=="bridge")g.Edges[1].Bridge=true;
            int changed=city.ResolveDualBankBoulevards();
            bool match=test is "access" or "slope" or "narrow" or "wide" or "curtain";
            bool north=test is "access" or "slope";
            if(changed!=(match?1:0) || g.Edges.Any(e=>e.Alive && e.Class!=
               (match && (g.PA(e).Y<0)==north?StreetClass.Street:StreetClass.Arterial)))
                throw new Exception("incorrect paired quays "+test);
            var flags=city.Field;
            if(match!=(flags.Count(CityField.Park)>0))throw new Exception("missing or spurious waterfront park "+test);
            for(int i=0;i<flags.Flags.Length;i++)
            {
                if((flags.Flags[i]&CityField.Park)==0)continue;
                var p=flags.CentreOf(i);
                if(ground.IsWater(p.X,p.Y) || (p.Y<0)!=north || Math.Abs(p.Y)>=y-5 || Math.Abs(p.Y)<y-17)
                    throw new Exception("waterfront park escaped the released bank "+test);
            }
            var bytes=g.Encode();
            if(city.ResolveDualBankBoulevards()!=0 || !bytes.SequenceEqual(g.Encode()))
                throw new Exception("bank choice drifted "+test);
        }
    }

    sealed class BeltTerrain : ICityGroundLimits
    {
        public bool Headland;
        public bool IsWater(double x,double y)=>Headland?x>204:x>312+37*Math.Sin(y/92)+7*Math.Cos(y/36);
        public bool IsSteep(double x,double y)=>y>362+28*Math.Cos(x/90);
        public bool StopRoad(double x,double y)=>IsSteep(x,y)||IsWater(x,y);
    }

    static void NoClippedMotorwayBends()
    {
        foreach(var ground in new ICityGroundLimits[]{new ChannelTerrain(),new BeltTerrain(),new Peninsula(.47)})
        {
            var city=new CityGrowth(new CitySite{Terrain=ground,HalfExtent=720}){Era=5};
            var g=city.Graph;
            var ring=city.RelaxBelt(430);
            int laid=city.LayBelt(ring);
            if(ground is ChannelTerrain && (laid!=ring.Count || ring.Any(p=>Math.Abs(p.Length-430)>.001) ||
                g.Edges.Any(e=>g.Degree(e.A)!=2 || g.Degree(e.B)!=2 || (g.PA(e)-g.PB(e)).Length>=30)))
                throw new Exception("a short sampling chord was omitted on a dry belt");
            if(ground is BeltTerrain && (laid<ring.Count*.65 || ring.Min(p=>p.Length)>=391))
                throw new Exception("the ring did not retreat from the breaking shore and cliff");
            foreach(var e in g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Expressway))
            {
                var a=g.PA(e);var b=g.PB(e);
                if(e.Bridge || !city.BeltRibbon(a,b))throw new Exception("illegal motorway shoulder");
                foreach(int id in g.Nodes[e.B].Edges)
                {
                    var f=g.Edges[id];
                    if(!f.Alive || f==e || f.Class!=e.Class)continue;
                    if(CityBridgeAlignment.Radius(a,b,g.P(f.A==e.B?f.B:f.A))<85-.0001)
                        throw new Exception("an outer bend fell below the 85 m radius");
                }
                if(ground is ChannelTerrain)continue;
                var normal=(b-a).Normalized.Perp;
                for(double d=0;d<(b-a).Length;d++)
                for(int side=-1;side<=1;side+=2)
                {
                    var p=a+(b-a).Normalized*d+normal*(side*(g.PavedHalfWidth(e.Class)+18));
                    if(ground.IsSteep(p.X,p.Y) || ground.IsWater(p.X,p.Y))
                        throw new Exception("a motorway consumed its seafront park");
                }
            }
            CityAvenueConnections.FinishBelt(g);
            if(g.Edges.Any(e=>e.Alive && e.Class==StreetClass.Expressway &&
                (g.StreetDegree(e.A)<2 || g.StreetDegree(e.B)<2)))
                throw new Exception("a clipped peninsula left a blind motorway");
        }
        // An eastern headland leaves enough dry land to turn onto two
        // cross streets but too little to continue with a 32 m motorway.
        var coast=new CityGrowth(new CitySite{Terrain=new BeltTerrain{Headland=true},HalfExtent=600}){Era=5};
        var graph=coast.Graph;
        foreach(int side in new[]{-1,1})
            graph.Insert(new CityPoint(120,side*94),new CityPoint(187,side*94),StreetClass.Arterial,4);
        var loop=Enumerable.Range(0,192).Select(i=>CityPoint.FromAngle(i*Math.PI/96,210)).ToArray();
        coast.LayBelt(loop);
        CityAvenueConnections.FinishBelt(graph);
        var exits=graph.Edges.Where(e=>e.Alive && e.Era==5 && e.Class==StreetClass.Arterial).ToArray();
        if(exits.Length!=2 || graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Expressway)<96 ||
           exits.Any(e=>e.Bridge || !CityAvenueConnections.DryShoulders(graph,graph.PA(e),graph.PB(e),e.Class) ||
               graph.StreetDegree(e.A)<2 || graph.StreetDegree(e.B)<2))
            throw new Exception("a dry returning pair of headland avenues was lost");
    }

    static void NoPolygonalAvenueBends()
    {
        var city=new CityGrowth(new CitySite{Terrain=new ChannelTerrain(),HalfExtent=700});
        var g=city.Graph;
        var pivot=new CityPoint(0,0);
        var left=new CityPoint(-18,0);var right=new CityPoint(10,2);
        g.Insert(left,pivot,StreetClass.Arterial,2);
        g.Insert(pivot,right,StreetClass.Arterial,2);
        g.Insert(new CityPoint(-.75,0),new CityPoint(-.75,55),StreetClass.Lane,4);
        g.Insert(right*.05,new CityPoint(20,-50),StreetClass.Lane,4);
        int n=g.FindNode(pivot,.01);
        var arms=g.Nodes[n].Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive).ToArray();
        if(Math.Abs(g.BendRadius(n,arms[0],arms[1])-CityBridgeAlignment.Radius(left,pivot,right))>.001 ||
           city.LimitBends()!=0)throw new Exception("a driveway split distorted the surveyed bend");
        var wall=new[]{new CityPoint(-345,-345),new CityPoint(345,-345),
            new CityPoint(345,345),new CityPoint(-345,345)}.ToList();
        var square=wall.Select(p=>p*.80).ToList();
        var corner=new CityPoint(0,-276);
        square.Insert(1,corner);
        square[2]=new CityPoint(276,-176);
        var eased=city.EaseInnerCourse(square,wall);
        if(eased.Count<30 || eased.Any(p=>(p-corner).Length<.1) || !eased.Any(p=>(p-corner).Length<9))
            throw new Exception("20 degree avenue bend was skipped");
        for(int i=0;i<eased.Count;i++)
        {
            var a=eased[(i+eased.Count-1)%eased.Count];var b=eased[i];var c=eased[(i+1)%eased.Count];
            double radius=CityBridgeAlignment.Radius(a,b,c);
            if(radius<40)throw new Exception("a free avenue turn needs a 40 m fillet");
            double chord=(c-b).Length;
            if(radius>42)continue;
            if(chord>6.0001 || radius-Math.Sqrt(radius*radius-.25*chord*chord)>.12001)
                throw new Exception("a curved avenue chord exceeds the sagitta budget");
        }
    }

    // A deep inlet in the 80-town survey used to turn back 107 degrees
    // as soon as the inner road was laid out, well before modernisation.
    static void CheckTightInlet()
    {
        var coast=new Peninsula(49*.47);
        var site=new CitySite{Terrain=coast,Seed=207934,Form=CityForm.Radial,HalfExtent=1200};
        site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
        var town=new CityGrowth(site);
        town.Grow(0,600);town.Grow(1,1800);town.Grow(2,6400);
        var wall=town.Walls.Single(w=>w.Era==2);
        var street=wall.RingStreet;
        var point=new CityPoint(53.96,-31.64);
        int samples=0;
        for(int k=0;k<street.Count;k++)
        {
            var p=street[k];
            if((p-point).Length>12)continue;
            var a=street[(k+street.Count-1)%street.Count];var b=street[(k+1)%street.Count];
            double gap=Enumerable.Range(0,wall.Outline.Count).Min(i=>CityGeometry.SegmentDistance(p,
                wall.Outline[i],wall.Outline[(i+1)%wall.Outline.Count],out _));
            if(gap<5.35 || !CityGeometry.Contains(wall.Outline,p) || coast.StopRoad(p.X,p.Y) ||
                CityGeometry.AngleBetween(p-a,b-p,true)>25*Math.PI/180 ||
                CityBridgeAlignment.Radius(a,p,b)<CityStreetGraph.HalfWidth(StreetClass.Street))
                throw new Exception("a port street folds into the inlet wall at "+p);
            samples++;
        }
        if(samples<4)throw new Exception("missing inlet turn");
    }

    internal static void StreetSafety()
    {
        NoUselessRiverbankCrosswalks();
        NoShortDeadEndSignals();
        NoConnectedArterialStubs();
        CheckFoundingApproaches();
    }

    public static void Run(string[] args)
    {
        StreetSafety();
        CheckStationKerb();
        NoDualArterialNarrowRiverTrench();
        NoClippedMotorwayBends();
        NoPolygonalAvenueBends();
        CheckTightInlet();
        CheckClippedBypass();
        CheckUnservedFragments();
        int count=args.Length>1?int.Parse(args[1]):12;
        // A concave channel can cut a rectangle even though every corner
        // passes the inside test and the annex more than doubles its area.
        CityPoint[] Square(double r)=>new[]{new CityPoint(-r,-r),new CityPoint(r,-r),new CityPoint(r,r),new CityPoint(-r,r)};
        var first=Square(100);
        var brook=new HiddenBrook();
        var bank=CityGrowth.DryCircuit(first.ToList(),default,brook);
        if(CityGeometry.SignedArea(bank)<34000 || !CityGeometry.Contains(bank,default))
            throw new Exception("a narrow brook deleted the old town");
        for(int i=0;i<bank.Count;i++)
        {
            var a=bank[i];var b=bank[(i+1)%bank.Count];
            int n=(int)Math.Ceiling((b-a).Length*2);
            for(int j=0;j<=n;j++)
            {
                var q=CityPoint.Lerp(a,b,(double)j/n);
                if(brook.IsWater(q.X,q.Y))throw new Exception("a wall circuit entered a tributary");
            }
        }
        if(!ReferenceEquals(bank,CityGrowth.DryCircuit(bank,default,brook)))
            throw new Exception("an already dry quay drifted on re-survey");
        var notch=new[]{new CityPoint(-250,-250),new CityPoint(250,-250),new CityPoint(250,250),
            new CityPoint(68,250),new CityPoint(68,76),new CityPoint(50,76),new CityPoint(50,250),new CityPoint(-250,250)};
        if(!CityGrowth.SeparateRings(first,Square(140),22) || CityGrowth.SeparateRings(first,Square(117),22) ||
           CityGrowth.SeparateRings(first,notch,22) || CityGrowth.SeparateRings(Square(180),first,22) ||
           CityGrowth.SeparateRings(first,Square(140).Select(p=>p+new CityPoint(0,39)).ToArray(),22))
            throw new Exception("overlapping ring streets claimed the same bank");
        var inlet=new[]{new CityPoint(-48,-45),new CityPoint(48,-45),new CityPoint(48,45),
            new CityPoint(15,45),new CityPoint(15,-21),new CityPoint(-15,-21),new CityPoint(-15,45),new CityPoint(-48,45)};
        var quays=CityGrowth.BypassedQuays(inlet,new[]{(new CityPoint(-15,34),new CityPoint(15,34))});
        if(quays==null || !quays(new CityPoint(0,-21)) || quays(new CityPoint(-48,0)) || quays(new CityPoint(-15,42)) ||
            CityGrowth.BypassedQuays(inlet,Array.Empty<(CityPoint,CityPoint)>())!=null)
            throw new Exception("bridge bypass incorrectly promoted the warehouse quays");
        int vertices=0,old=0,pinched=0,loops=0,wet=0,sharp=0,shortEnds=0,roads=0;
        double peak=0,area=0;
        for(int i=0;i<count;i++)
        {
            var terrain=new Peninsula(i*.47);
            var site=new CitySite{Terrain=terrain,Seed=(ulong)(27+i*4243),Form=(CityForm)(i%3),HalfExtent=1200};
            site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
            var city=new CityGrowth(site);
            city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);city.Grow(3,9800);
            var graph=city.Graph;
            var original=graph.Edges.Where(e=>e.Alive && e.Class==StreetClass.Street)
                .Select(e=>(a:graph.PA(e),b:graph.PB(e))).ToArray();
            city.Grow(4,19600);
            foreach(var (a,b) in original)
            {
                var p=(a+b)*.5;
                if(!graph.EdgesNear(p,p,.2).Any(id=>CityGeometry.SegmentDistance(p,graph.PA(graph.Edges[id]),
                    graph.PB(graph.Edges[id]),out _)<=.08))throw new Exception($"realignment moved existing street {i} {p}");
                old++;
            }
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Class!=StreetClass.Arterial || e.Bridge)continue;
                roads++;
                if((graph.Degree(e.A)==1 || graph.Degree(e.B)==1) && (graph.PA(e)-graph.PB(e)).Length<graph.PavedHalfWidth(e.Class)*1.5)
                    shortEnds++;
            }
            foreach(var wall in city.Walls)
            {
                var path=wall.RingStreet;
                if(path==null || path.Count<3)continue;
                loops++;
                double half=graph.PavedHalfWidth(StreetClass.Arterial);
                area+=Math.Abs(CityGeometry.SignedArea(path));
                if(!CityGeometry.Contains(path,site.Centre))throw new Exception("empty district");
                for(int k=0;k<path.Count;k++)
                {
                    var a=path[(k+path.Count-1)%path.Count];var b=path[k];var c=path[(k+1)%path.Count];
                    var u=b-a;var v=c-b;
                    if(u.Length<.12 || v.Length<.12)throw new Exception("collapsed bend");
                    double rad=CityGeometry.AngleBetween(u,v,true), degrees=rad*180/Math.PI;
                    double radius=(u.Length+v.Length)/(4*Math.Max(1e-6,Math.Sin(.5*rad)));
                    if(degrees>25 && radius<1.35*half)pinched++;
                    if(degrees>32)sharp++;
                    peak=Math.Max(peak,degrees);
                    vertices++;
                    for(double d=0;d<v.Length;d+=1)
                    {
                        var q=b+v.Normalized*d;
                        if(terrain.StopRoad(q.X,q.Y))wet++;
                    }
                }
            }
        }
        Console.WriteLine($"Coastal avenues towns={count} rings={loops} vertices={vertices} turns>32={sharp} pinch={pinched} peak={peak:F2} wet={wet} shortTips={shortEnds}/{roads} area={area/count:F0} retained={old}");
        if(loops<count || vertices==0 || roads<count*5 || area<count*40000 || wet>0 ||
            sharp>.06*vertices || pinched>.018*vertices || peak>105 || shortEnds>.05*roads)
            throw new Exception("bank boulevard has sharp returns, collapsed kerbs or inadequate dry land");
    }
}
