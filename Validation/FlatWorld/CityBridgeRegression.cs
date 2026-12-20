using System;
using System.Linq;
using System.Collections.Generic;
using Orbis.Flat;

static class CityBridgeRegression
{
    sealed class Coast : ICityCoastalGround
    {
        internal double Left=0,Right=30;
        internal bool Sea, Cliff, Island, ParcelCliff;
        public bool IsWater(double x,double y) => x>Left && x<Right && (!Island || x<26 || x>50);
        public bool IsSteep(double x,double y) => Cliff && x>=Right && x<Right+4 ||
            ParcelCliff && x> -135 && x< -70 && y< -4 && y> -10;
        public bool IsSea(double x,double y) => Sea && IsWater(x,y);
        public bool StopRoad(double x,double y) => IsSea(x,y) || IsSteep(x,y);
    }

    sealed class Meander : ICityCoastalGround
    {
        public bool Cliff;
        public bool IsSea(double x,double y)=>false;
        public static double Radius(double y)=>7+Math.Min(6,Math.Abs(y-19)*.38);
        public bool IsWater(double x,double y)=>Math.Abs(x-2*Math.Sin(y*.052))<Radius(y);
        public bool IsSteep(double x,double y)=>Cliff && x>3 && y>8;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }

    // A stream narrower than the strategic growth lattice runs under the
    // only circular daughter hamlet in an otherwise level coastal survey.
    sealed class Coarse : ICityCoastalGround, ICityRoadSurvey
    {
        public ICityGroundLimits StreetGround {get;set;}
        public bool IsWater(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSea(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }
    sealed class HiddenStream : ICityCoastalGround
    {
        internal CityPoint Centre=new CityPoint(-8000,-8000);
        public bool IsWater(double x,double y)=>Math.Abs(x-Centre.X)<1.4 && Math.Abs(y-Centre.Y)<86;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSea(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
    }
    static void SurveyVisibleRiver(Action<bool,string> check)
    {
        // Probe a real indexed river, including the narrow bank that the
        // former .012 tile road test treated as dry at district scale.
        var world=new WorldData(64,32,"bank-margin",TerrainPreset.Continents);
        Array.Fill(world.Water,WaterKind.Land);
        Array.Fill(world.Downstream,-1);
        var facts=world.Facts=new FlatTerrainFacts(world.Count);
        for(int y=8;y<=24;y++)
        {
            int cell=world.Index(32,y);
            world.Water[cell]=WaterKind.River;
            facts.HalfWidth[cell]=.042f;
            if(y<24)world.Downstream[cell]=cell+world.Width;
        }
        var curves=FlatRiverCurves.Build(world,facts,default);
        check(curves.SegmentCount>0 && !FlatWaterGeometry.SurveyedRiver(null,32,16),"empty river survey");
        int outside=0,inside=0,edges=0;
        for(int row=0;row<8;row++)
        for(int column=0;column<=2500;column++)
        {
            float x=31.25f+.001f*column,y=12.5f+row;
            float d=curves.SampleMap(x,y).Distance;
            double t=Math.Clamp((.025-d)/.05,0,1);
            bool visible=t*t*(3-2*t)>.08;
            check(FlatWaterGeometry.SurveyedRiver(curves,x,y)==visible,"road and river disagree at "+x+","+y);
            if(visible)inside++;else outside++;
            if(visible && d>.012f)edges++;
        }
        check(inside>100 && outside>100 && edges>=48,"missing wet land or visible fringe");
        Console.WriteLine($"River transects: water={inside}, land={outside}, recovered edge={edges}");
    }

    static void OrthogonalBridgeAndSmoothApproachRadius(Action<bool,string> check)
    {
        var plain=new Coast { Left=-12,Right=12 };
        var g=new CityStreetGraph { Survey=plain, Water=plain.IsWater };
        foreach(double slope in new[]{-.92,-.46,-.446,-.444,-.44,.0,.44,.444,.446,.46,.92})
        {
            var a=new CityPoint(-75,-75*slope);
            bool accepted=CityBridgeSurvey.CanCross(g,a,a*(-1),StreetClass.Arterial,5);
            double angle=Math.Atan2(1,Math.Abs(slope))*180/Math.PI;
            check(accepted==(angle>=66),"66-degree bridge limit at slope "+slope);
            if(Math.Abs(slope)==.446)
                check(CityBridgeSurvey.CanCross(g,a,a*(-1),StreetClass.Arterial,3),
                    "old bridge survey was retroactively tightened");
        }
        check(!CityBridgeSurvey.CanCross(g,new CityPoint(-17.8,0),new CityPoint(29,0),StreetClass.Arterial,5),
            "a bridge needs six dry metres at both banks");
    }

    static void NoScissorFiveWayBridgeHeads(Action<bool,string> check)
    {
        var coast=new Coast{Left=0,Right=44,Sea=true};
        foreach(int count in new[]{2,3,4,5})
        {
            var g=new CityStreetGraph{Survey=coast,Water=coast.IsWater};
            var p=new CityPoint(-34,0);
            for(int i=0;i<count;i++)
            {
                double angle=i==0?90:i==1?-90:i==2?180:i==3?35:-31;
                g.Insert(p,p+CityPoint.FromAngle(angle*Math.PI/180,20),StreetClass.Arterial,4);
            }
            g.Insert(new CityPoint(84,-95),new CityPoint(84,95),StreetClass.Arterial,4);
            var original=g.Encode();
            bool ok=CityBridgeLandings.Connect(g,default,new CityPoint(44,8),5,out _,out _);
            check(ok==(count<=3),"bridge accepted a crowded or oblique landing: "+count);
            if(!ok){check(original.SequenceEqual(g.Encode()),"vetoed crossing left graph debris");continue;}
            var span=CityBridgeSurvey.Build(g,5).Single();
            var edge=g.Edges[span.Edge];
            check(g.Degree(edge.A)<=3 && g.Degree(edge.B)<=3,"five-way bridge head");
            check(Math.Abs(span.Axis.Y)<.04 && span.WaterLength<44.1,"bridge follows the survey ray");
        }
        foreach(double angle in new[]{28d,45,59,60.1,78,89})
        {
            var g=new CityStreetGraph();
            var v=CityPoint.FromAngle(angle*Math.PI/180,100);
            g.Insert(v*(-1),v,StreetClass.Arterial,4);
            check(CityBridgeLandings.Accepts(g,-1,v.Normalized,new CityPoint(1,0),false)==(angle>=60),
                "minimum avenue angle "+angle);
        }
        // A shifted quay forces a curved dry approach, not a relabelled
        // straight deck. Recover and measure its actual six graph chords.
        var river=new CityStreetGraph{Survey=coast,Water=coast.IsWater};
        river.Insert(new CityPoint(-60,-12),new CityPoint(-60,116),StreetClass.Arterial,4);
        river.Insert(new CityPoint(84,-96),new CityPoint(84,118),StreetClass.Arterial,4);
        check(CityBridgeLandings.Connect(river,default,new CityPoint(44,0),5,out _,out _),
            "unbuilt approach on a dry shifted quay");
        var bridge=CityBridgeSurvey.Build(river,5).Single();
        var deck=river.Edges[bridge.Edge];
        int at=river.PA(deck).X<0?deck.A:deck.B,previous=deck.Id,steps=0;
        var last=river.P(at);var before=default(CityPoint);
        double radius=double.PositiveInfinity,angle0=0;
        while(river.Degree(at)==2 && steps<9)
        {
            var e=river.Nodes[at].Edges.Select(id=>river.Edges[id]).Single(e=>e.Alive && e.Id!=previous);
            at=e.A==at?e.B:e.A;
            var next=river.P(at);
            if(steps==0)angle0=CityGeometry.AngleBetween(next-last,bridge.Axis,false)*180/Math.PI;
            else radius=Math.Min(radius,CityBridgeAlignment.Radius(before,last,next));
            check(!e.Bridge && CityAvenueConnections.DryShoulders(river,last,next,e.Class),"wet fillet");
            before=last;last=next;steps++;previous=e.Id;
        }
        check(steps>=4 && steps<=6 && radius>=river.PavedHalfWidth(StreetClass.Arterial)*2.5 &&
            angle0<12 && river.Degree(at)==3,"dry approach curvature or seam");
        Console.WriteLine($"River bridge axis={bridge.Axis}, dry chords={steps} R={radius:F2}m seam={angle0:F2}deg");
    }

    static void InterchangeRouting(Action<bool,string> check)
    {
        foreach(string mode in new[]{"slip","flyover","cliff","reserve"})
        {
            var ground=new Coast{Left=330,Right=360,Cliff=mode=="cliff"};
            if(mode=="cliff"){ground.Left=-205;ground.Right=-58;}
            var g=new CityStreetGraph{Survey=ground,Water=ground.IsWater,Generation=1};
            // Create the roads first. A new conflicting survey can veto an
            // interchange even when the historic roads already exist.
            g.Survey=null;
            var ends=new[]{new CityPoint(-128,0),new CityPoint(128,0),new CityPoint(0,-128),new CityPoint(0,128)};
            g.Insert(ends[0],ends[1],mode=="slip"?StreetClass.Arterial:StreetClass.Expressway,5);
            g.Insert(ends[2],ends[3],StreetClass.Arterial,4);
            g.Survey=ground;
            if(mode=="reserve")(g.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(default,new CityPoint(1,0),47,47));
            int made=CityAvenueConnections.Interchanges(g,5);
            var bridges=CityBridgeSurvey.Build(g,5);
            var decks=bridges.Where(e=>e.Flyover).ToList();
            var ramps=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Street).ToList();
            check(made>0 && decks.Count==(mode=="flyover"?1:0),"interchange type "+mode);
            int hub=g.FindNode(default,.01);
            check(g.Nodes[hub].Edges.All(id=>!g.Edges[id].Alive || g.Edges[id].Class!=StreetClass.Expressway),
                "uncontrolled motorway intersection");
            if(mode=="slip")check(ramps.Count==8 && g.Degree(hub)==4,"missing channelised turn");
            if(mode=="reserve")check(ramps.Count==0,"ramp or island on a reserved plot");
            if(mode=="flyover")
            {
                var deck=decks.Single();
                var layout=new CityLayout();
                layout.Bridges.Add(deck);
                check(g.Degree(hub)==2 && deck.Rise>=4.5 && deck.Rise<=5.2 && deck.WaterLength==0 &&
                    layout.BridgeHeight(default)==0 && layout.BridgeHeight(default,deck.Edge)>=4.5 &&
                    ramps.Count==24,"grade separation, ramp pair or layer selection");
            }
            var encoded=g.Encode();var copy=CityStreetGraph.Decode(encoded);
            check(BitConverter.ToInt32(encoded,0)==1 && encoded.SequenceEqual(copy.Encode()) &&
                CityBridgeSurvey.Build(copy,5).Count(e=>e.Flyover)==decks.Count,"V1 interchange roundtrip");
            if(mode=="slip")
            {
                int count=0;
                foreach(var e in copy.Edges)
                {
                    if(!copy.TrySlipIsland(e,out var triangle))continue;
                    count++;
                    check(Math.Abs(CityGeometry.SignedArea(triangle))>2 &&
                          triangle.All(q=>!copy.InPaving(q,.15)),"green island overlaps a live wheel path");
                }
                check(count==1,"missing or duplicated island on V1 load");
            }
            var transfers=new HashSet<int>();
            double radius=double.PositiveInfinity;
            foreach(var ramp in ramps)
            {
                int node=ramp.B;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || id==ramp.Id || e.Class!=StreetClass.Street)continue;
                    radius=Math.Min(radius,CityBridgeAlignment.Radius(g.PA(ramp),g.P(node),g.P(e.A==node?e.B:e.A)));
                }
                foreach(int n in new[]{ramp.A,ramp.B})
                    if(CityAvenueConnections.SlipArm(g,ramp,n))transfers.Add(n);
            }
            check(radius>=(mode=="flyover"?26:24),"sharp ramp in "+mode);
            if(mode=="flyover" || mode=="slip")check(transfers.Count==2,"missing ramp tapers "+mode);
            foreach(var source in ends)
            {
                var queue=new Queue<(int last,int here)>();
                var seen=new HashSet<(int,int)>();
                int start=g.FindNode(source,.01);
                queue.Enqueue((-1,start));
                while(queue.Count>0)
                {
                    var (last,here)=queue.Dequeue();
                    foreach(int id in g.Nodes[here].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        int next=e.A==here?e.B:e.A;
                        if(last==next || last>=0 && CityPoint.Dot((g.P(here)-g.P(last)).Normalized,
                            (g.P(next)-g.P(here)).Normalized)<-.74 || !seen.Add((here,next)))continue;
                        queue.Enqueue((here,next));
                    }
                }
                foreach(var target in ends)
                    check(target.Equals(source) || seen.Any(pair=>pair.Item2==g.FindNode(target,.01)),
                        $"no legal vehicle turns {mode}: {source} to {target}");
            }
            CityAvenueConnections.Interchanges(g,5);
            check(encoded.SequenceEqual(g.Encode()),"repeated interchange synthesis "+mode);
            Console.WriteLine($"Interchange {mode}: decks={decks.Count}, ramp segments={ramps.Count}, minimum R={radius:F1}, 12/12 directed trips");
        }
    }

    // Measure the graph as published, after width changes and late access
    // roads. In particular, do not reuse the survey's acceptance predicate.
    internal sealed class LandingAudit
    {
        int rivers,straits,pairs,chords;
        double worstBank=90,minAngle=180,minSeat=double.PositiveInfinity,minRadius=double.PositiveInfinity;
        internal int Count=>rivers+straits;
        internal string Report=>$"Road bridges river={rivers} marine={straits} bank={worstBank:F2}deg seat={minSeat:F3}m "+
            $"road pairs={pairs} min={minAngle:F2}deg chords={chords} Rmin={minRadius:F2}m";

        internal void Measure(CityStreetGraph g,CityBridge bridge,string site)
        {
            var e=g.Edges[bridge.Edge];
            if(bridge.Flyover || e.Class==StreetClass.Rail || e.Era<4)return;
            if(bridge.Marine)straits++;else rivers++;
            var a=g.PA(e);var b=g.PB(e);var axis=(b-a).Normalized;
            double length=(b-a).Length;
            void Check(bool ok,string reason)
            {
                if(!ok)throw new Exception($"{site} E{e.Era} {e.Class} bridge {e.Id} at {a}: {reason}");
            }
            Check(e.Alive && e.Bridge && bridge.Class==e.Class,"published bridge lost its street");
            // Trace both shoulders at quarter-metre stations and refine
            // shoreline intersections. A dry island requires another deck.
            (double start,double end) Bank(int side)
            {
                var origin=a+axis.Perp*(side*bridge.Half);
                bool Wet(double d)
                {
                    var p=origin+axis*d;
                    return g.Survey?.IsWater(p.X,p.Y)??g.Water(p.X,p.Y);
                }
                double first=-1,last=-1;
                bool wet=Wet(0);
                Check(!wet,"wet landing");
                int steps=(int)Math.Ceiling(length*4);
                for(int i=1;i<=steps;i++)
                {
                    double hi=length*i/steps;
                    if(Wet(hi)==wet)continue;
                    double lo=length*(i-1)/steps;
                    for(int j=0;j<12;j++)
                    {
                        double mid=(lo+hi)*.5;
                        if(Wet(mid)==wet)lo=mid;else hi=mid;
                    }
                    if(wet)last=(lo+hi)*.5;
                    else
                    {
                        Check(first<0,"more than one channel on a single deck");
                        first=(lo+hi)*.5;
                    }
                    wet=!wet;
                }
                double seat=Math.Min(first,length-last);
                Check(!wet && last>first && seat>=6-.002,$"side {side} dry seat {seat:F3}m");
                minSeat=Math.Min(minSeat,seat);
                return (first,last);
            }
            var left=Bank(-1);var right=Bank(1);
            Bank(0);
            double displacement=Math.Max(Math.Abs(left.start-right.start),Math.Abs(left.end-right.end));
            double angle=Math.Atan2(bridge.Half*2,displacement)*180/Math.PI;
            Check(angle>=66-1e-4,$"bank angle {angle:F3}deg");
            worstBank=Math.Min(worstBank,angle);
            foreach(int node in new[]{e.A,e.B})
            {
                var arms=g.Nodes[node].Edges.Select(i=>g.Edges[i]).Where(road=>road.Alive &&
                    road.Class>=StreetClass.Street && road.Class!=StreetClass.Rail && !g.IsSlipArm(road,node)).ToArray();
                Check(g.Degree(node)<=3,$"degree {g.Degree(node)} at {node}");
                CityPoint Away(StreetEdge road)=>(g.P(road.A==node?road.B:road.A)-g.P(node)).Normalized;
                for(int i=0;i<arms.Length;i++)
                for(int j=0;j<i;j++)
                {
                    double dot=CityPoint.Dot(Away(arms[i]),Away(arms[j]));
                    double opening=Math.Acos(Math.Clamp(dot,-1,1))*180/Math.PI;
                    Check(opening>=60-1e-6,$"road angle {opening:F3}deg at {node}");
                    minAngle=Math.Min(minAngle,opening);pairs++;
                }
                // The bridge is a tangent, not a lengthy arc chord. Use
                // the first dry chord and its tangent angle at the seam.
                int at=node;
                var previous=e;
                double dry=0;
                for(int i=0;i<6 && dry<45 && g.Degree(at)==2;i++)
                {
                    var next=g.Nodes[at].Edges.Select(k=>g.Edges[k]).Single(t=>t.Alive && t!=previous);
                    if(next.Bridge || next.Class<StreetClass.Street || next.Class==StreetClass.Rail ||
                        g.IsSlipArm(next,at))break;
                    int end=next.A==at?next.B:next.A;
                    var chord=g.P(end)-g.P(at);
                    double radius;
                    if(previous==e)
                    {
                        double cosine=CityPoint.Dot(Away(e)*(-1),chord.Normalized);
                        Check(cosine>Math.Cos(12*Math.PI/180),$"hard bridge seam at {node}");
                        double sine=Math.Abs(CityPoint.Cross(Away(e),chord.Normalized));
                        radius=sine<1e-9?double.PositiveInfinity:chord.Length/(2*sine);
                    }
                    else radius=g.BendRadius(at,previous,next);
                    Check(radius>=Math.Max(24,2.5*bridge.Half)-.001,$"approach radius {radius:F3}m at {at}");
                    minRadius=Math.Min(minRadius,radius);chords++;
                    dry+=chord.Length;previous=next;at=end;
                }
            }
        }
    }

    // Coastal survey 371. The siding can extend over 350 m east of
    // this station. Its last dry metres used to split a bridge approach
    // on the peninsula, replacing the abutment with a four-way junction.
    static void RailwayAtBridgeLanding(Action<bool,string> check)
    {
        const int seed=371/4;
        var site=new CitySite{Terrain=new CityBoulevardRegression.Peninsula(seed*.47),
            Seed=27+seed*4243,Form=(CityForm)(seed%3),HalfExtent=1200};
        site.AddTrunks(.34,.13+Math.PI,-1.28,1.7);
        var city=new CityGrowth(site);
        city.Grow(0,600);city.Grow(1,1800);city.Grow(2,6400);city.Grow(3,9800);
        var g=city.Graph;
        var audit=new LandingAudit();
        foreach(int era in new[]{4,5})
        {
            city.Grow(era,era==4?19600:27700);
            var layout=CityLayout.Build(city);
            layout.FinishApproaches(city);
            var span=layout.Bridges.Single(d=>d.Marine && d.Class==StreetClass.Arterial);
            var deck=g.Edges[span.Edge];
            var rails=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail).ToList();
            check(city.PassengerTerminal is { Covered:false } && rails.Count>0,
                "coastal bridge displaced the surface station");
            audit.Measure(g,span,"peninsula railway");
            var station=city.PassengerTerminal;
            bool east=CityPoint.Dot(span.Start-station.Stop,station.Axis)>0;
            var buffer=station.Stop+station.Axis*(east?station.PositiveReach-1:1-station.NegativeReach);
            foreach(var road in g.Edges)
                if(road.Alive && road.Class!=StreetClass.Rail)
                    check(CityGeometry.SegmentDistance(buffer,g.PA(road),g.PB(road),out _)>=g.PavedHalfWidth(road.Class)+1.72,
                        $"bridge setback moved a train buffer {buffer} onto road {road.Id}");
            var roadbed=CityGeometry.Quad((g.PA(deck)+g.PB(deck))*.5,span.Axis,
                (g.PB(deck)-g.PA(deck)).Length*.5,span.Half);
            foreach(var rail in rails)
                check(!CityGeometry.TouchesParcel(g.PA(rail),g.PB(rail),CityStreetGraph.RailHalfWidth,roadbed),
                    "railway clips a dry bridge landing");
            Console.WriteLine($"Peninsula E{era} road bridge={deck.Id} degree={g.Degree(deck.A)}/{g.Degree(deck.B)} "+
                $"rail edges={rails.Count} station={city.Station}");
        }
    }

    static void GeneratedJunctions(Action<bool,string> check)
    {
        var survey=new LandingAudit();
        int slips=0,under=0,conflicts=0;
        foreach(var style in new[]{MetropolitanStyle.Auto,MetropolitanStyle.Manhattan})
        {
            var site=new CitySite{Seed=7,Form=CityForm.Grid,Style=style,HalfExtent=3600,
                Terrain=new Coast{Left=315,Right=365}};
            site.AddTrunks(-Math.PI/2,Math.PI/2,Math.PI,0,Math.PI*.75);
            var city=new CityGrowth(site);
            int[] population={400,1500,16000,60000,160000,420000};
            for(int era=0;era<population.Length;era++)city.Grow(era,population[era]);
            var g=city.Graph;
            var layout=CityLayout.Build(city);
            layout.FinishApproaches(city);
            foreach(var bridge in layout.Bridges)
            {
                var e=g.Edges[bridge.Edge];
                check(e.Alive,"retired deck in generated district");
                if(bridge.Flyover){under++;continue;}
                survey.Measure(g,bridge,style.ToString());
            }
            foreach(var n in g.Nodes)
            {
                if(g.Degree(n.Id)<3)continue;
                int roads=0;
                bool fast=false,slip=false;
                foreach(int id in n.Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail)continue;
                    if(e.Class==StreetClass.Expressway)fast=true;
                    if(CityAvenueConnections.SlipArm(g,e,n.Id))slip=true;
                    roads++;
                }
                if(slip)slips++;
                if(roads>=3 && fast && !slip)conflicts++;
            }
            Console.WriteLine($"Generated {style}: river={survey.Count}, flyovers={under}, slip mouths={slips}, uncontrolled={conflicts}");
        }
        Console.WriteLine(survey.Report);
        check(survey.Count>0 && under>0 && slips>0 && conflicts==0,"untreated generated crossing");
    }

    internal static void Run()
    {
        int tests=0;
        void Check(bool ok,string why)
        {
            if(!ok)throw new InvalidOperationException(why);
            tests++;
        }
        SurveyVisibleRiver(Check);
        OrthogonalBridgeAndSmoothApproachRadius(Check);
        NoScissorFiveWayBridgeHeads(Check);
        InterchangeRouting(Check);
        GeneratedJunctions(Check);
        RailwayAtBridgeLanding(Check);
        // At atlas resolution a habitable upland hundreds of metres above
        // the seat can still be a gentle hillside. Test east/west wrap, a
        // real escarpment and a deep inlet next to the same dry ground.
        {
            var world=new WorldData(512,256,"terrace",TerrainPreset.Continents);
            Array.Fill(world.Elevation,(short)2000);
            Array.Fill(world.Water,WaterKind.Land);
            int seat=world.Index(511,128),pad=world.Index(0,128);
            world.Elevation[seat]=1210;
            Check(!CityHillside.Steep(world,seat,pad,.25,128.5),"long gradual climb cut off by elevation difference");
            world.Elevation[seat]=-2;
            Check(CityHillside.Steep(world,seat,pad,.25,128.5),"steep approach from western wrapped neighbour");
            world.Elevation[seat]=-5000;world.Water[seat]=WaterKind.DeepOcean;
            Check(!CityHillside.Steep(world,world.Index(510,128),pad,.25,128.5),"quay wrongly inherited ocean bathymetry");
            // Shoreline masks resolve dry land inside a coarse ocean cell.
            // A sound dry pad uses its upland neighbours, never the seabed.
            Check(!CityHillside.Steep(world,pad,seat,511.75,128.5),"dry point in coarse ocean inherited seabed height");
            int high=world.Index(0,255);
            world.Elevation[world.Index(511,255)]=1800;
            Check(CityHillside.Steep(world,world.Index(511,255),high,.25,255.5),"polar cliff lost longitude contraction");
            world.Elevation[high]=4560;
            Check(CityHillside.Steep(world,pad,high,.5,255.5),"uninhabitable summit opened to buildings");
        }

        {
            var brook=new HiddenStream();
            CityGrowth Found()
            {
                var s=new CitySite{Seed=41411,HalfExtent=1500,Terrain=new Coarse{StreetGround=brook}};
                s.AddTrunks(.21,1.21,2.14,-.84);
                var town=new CityGrowth(s);town.Grow(0,2600);
                return town;
            }
            var initial=Found();
            Check(initial.Hamlets.Count==2,"unobstructed founding hamlets");
            brook.Centre=initial.Hamlets[0].Centre;
            var planned=Found();
            Check(planned.Hamlets.Count==2,"stream should move the hamlet, not cancel its households");
            foreach(var h in planned.Hamlets)
                Check(!brook.IsWater(h.Centre.X,h.Centre.Y),"ring of houses founded across a narrow creek");
            Check(!planned.Graph.Edges.Any(e=>e.Alive && e.Class==StreetClass.Lane && e.Bridge),
                "an unserved hamlet acquired a circular bridge");
        }

        // A skew bridge across a pair of quays can leave survey extensions
        // on both sides. Side alleys split the road several times, and the
        // final metres may turn sharply to meet the old market lane.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"local","through","freight","early","station","turn","gate","reserve","marine"})
        {
            var water=new Coast{Left=-9,Right=9,Sea=use=="marine"};
            var ward=new CityGrowth(new CitySite{HalfExtent=205,Terrain=water}){Era=5};
            var net=ward.Graph;net.PlanEra=5;net.Water=water.IsWater;
            var sheet=new CityLayout();
            int Road(CityPoint x,CityPoint y,StreetClass kind,byte era)=>
                net.InsertSurveyed(sign>0?x:y,sign>0?y:x,kind,era).Single();
            byte age=(byte)(use=="early"?2:4);
            var westBank=new CityPoint(-26,5);var eastBank=new CityPoint(26,-5);
            int crossing=Road(westBank,eastBank,StreetClass.Arterial,age);
            var firstArm=new System.Collections.Generic.List<int>();
            var secondArm=new System.Collections.Generic.List<int>();
            foreach(int direction in new[]{-1,1})
            {
                var arms=direction<0?firstArm:secondArm;
                var bank=direction<0?westBank:eastBank;
                var axis=bank.Normalized;
                var mid=bank+axis*17;
                var bend=bank+axis*54;
                var end=bend+axis*1.6+axis.Perp*1.2;
                if(direction<0 && use=="turn")end=bend+axis.Perp*28;
                foreach(int side in new[]{-1,1})
                {
                    Road(bank,bank+new CityPoint(0,side*43),StreetClass.Arterial,2);
                    Road(mid,mid+new CityPoint(0,side*16),StreetClass.Lane,2);
                    var local=direction<0 && use=="through"?StreetClass.Arterial:
                        direction<0 && use=="freight"?StreetClass.Street:StreetClass.Lane;
                    Road(end,end+new CityPoint(0,side*20),local,2);
                }
                arms.Add(Road(bank,mid,StreetClass.Arterial,age));
                arms.Add(Road(mid,bend,StreetClass.Arterial,age));
                arms.Add(Road(bend,end,StreetClass.Arterial,age));
                var shop=mid+axis*19+axis.Perp*17;
                sheet.Facilities.Add(new CityBuilding{Kind=CityBuildingKind.TradeMarket,Centre=shop,
                    Axis=axis,Footprint=CityGeometry.Quad(shop,axis,6,5)});
                if(direction<0)
                {
                    if(use=="station")ward.Station=end;
                    if(use=="gate"){var wall=new CityWall();wall.Gates.Add(mid);ward.Walls.Add(wall);}
                    if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(mid,axis,3,3));
                }
            }
            sheet.Bridges.AddRange(CityBridgeSurvey.Build(net,5));
            var deck=sheet.Bridges.Single();
            var before=net.Edges.Where(e=>e.Alive).Select(e=>(e.Id,e.A,e.B)).ToArray();
            sheet.FinishApproaches(ward);
            Check(before.SequenceEqual(net.Edges.Where(e=>e.Alive).Select(e=>(e.Id,e.A,e.B))),
                "lost a bridge, market delivery or crosswalk");
            Check(firstArm.All(id=>net.Edges[id].Class==(use=="local"?StreetClass.Street:StreetClass.Arterial)),
                $"urban bridge extension west {use} side {sign}");
            Check(secondArm.All(id=>net.Edges[id].Class==(use=="early" || use=="marine"?StreetClass.Arterial:StreetClass.Street)),
                $"urban bridge extension east {use} side {sign}");
            Check(net.Edges[crossing].Class==StreetClass.Arterial && sheet.Bridges.Single().Equals(deck),
                "a local delivery street changed the actual deck");
            Check(sheet.FinishApproaches(ward)==0,"market street changed again on reopening");
        }

        // The bank stub may already be present when the new ring street
        // is laid across its end. A millimetre error or cell seam must not
        // leave the roads connected only by the printed line.
        foreach(double x in new[]{-64.0,0,37,64,128})
        foreach(int sign in new[]{-1,1})
        {
            var roads=new CityStreetGraph();
            var end=new CityPoint(x+sign*.003,18.001);
            roads.Insert(new CityPoint(x+sign*.003,48),end,StreetClass.Trunk,0);
            int node=roads.NodeAt(end);
            Check(roads.NodeAt(new CityPoint(x-sign*.003,18))==node,"index split a junction at "+x);
            roads.Insert(new CityPoint(x-25,18),new CityPoint(x+25,18),StreetClass.Street,2);
            Check(roads.Degree(node)==3,"new ring ignored the end of a former causeway");
            Check(roads.Edges.Count(e=>e.Alive && e.Class==StreetClass.Trunk && e.Era==0)==1,"approach changed owner");
            var restored=CityStreetGraph.Decode(roads.Encode());
            Check(restored.Degree(node)==3 && restored.NodeAt(end)==node,"road junction lost on reload");
        }
        {
            var parallel=new CityStreetGraph();
            parallel.Insert(new CityPoint(12,0),new CityPoint(34,0),StreetClass.Trunk,0);
            parallel.Insert(new CityPoint(0,0),new CityPoint(50,0),StreetClass.Street,2);
            Check(parallel.Edges.Count(e=>e.Alive)==3 && parallel.Degree(parallel.NodeAt(new CityPoint(12,0)))==2,
                "a new collinear run bypassed both old junctions");
        }

        // The industrial grid leaves an undeveloped belt between the first
        // block and the former wall. A dry approach longer than the local
        // 50 m infill limit is warranted only for a separate street network.
        foreach(int sign in new[]{1,-1})
        foreach(string use in new[]{"free","wet","bank","coast","reserve","field","yard","house","depot","nearby",
            "station","rail","bridge","park","extended","bend","active","existing","other","later","isolated"})
        {
            var ground=new Coast{Left=210,Right=232};
            var ward=new CityGrowth(new CitySite{HalfExtent=350,Terrain=ground}){Era=5};
            var sheet=new CityLayout();var net=ward.Graph;
            net.PlanEra=5;net.LimitedFrontage=true;
            var tip=new CityPoint(use=="extended"?-103:-75,0);
            var grid=new CityPoint(-145,0);
            var mouth=new CityPoint(0,use=="bend"?44:8);
            var ringA=new CityPoint(0,-34);var ringB=new CityPoint(0,79);
            int Add(CityPoint x,CityPoint y,StreetClass kind,byte era)=>
                net.Insert(sign>0?x:y,sign>0?y:x,kind,era).Single();
            int stem=Add(grid,tip,StreetClass.Arterial,4);
            if(use!="isolated")
            {
                Add(grid,new CityPoint(-145,58),StreetClass.Street,4);
                Add(grid,new CityPoint(-145,-63),StreetClass.Street,4);
            }
            int west=Add(ringA,mouth,StreetClass.Arterial,2);
            int east=Add(mouth,ringB,StreetClass.Arterial,2);
            ward.Walls.Add(new CityWall{Demolished=use!="active",RingStreet=new(){ringA,mouth,ringB,new CityPoint(30,80)}});
            var obstacle=CityGeometry.Quad(new CityPoint(-38,4),new CityPoint(1,0),6,4);
            if(use=="field" || use=="yard" || use=="park")sheet.Lots.Add(new CityLot{
                Zone=use=="field"?CityZone.Field:use=="park"?CityZone.Park:CityZone.Industry,Outline=obstacle.ToList()});
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(obstacle);
            if(use=="house")
            {
                var lot=new CityLot();lot.Buildings.Add(new CityBuilding{Footprint=obstacle});sheet.Lots.Add(lot);
            }
            if(use=="depot")sheet.Facilities.Add(new CityBuilding{Footprint=obstacle});
            if(use=="station")ward.Station=new CityPoint(-38,4);
            if(use=="rail")Add(new CityPoint(-21,35),new CityPoint(-21,-26),StreetClass.Rail,4);
            if(use=="bridge")net.Edges[east].Bridge=true;
            if(use=="later")net.Edges[east].Era=5;
            if(use=="other")ward.Site.Twins=new[]{new CityTwinJoin{Centre=tip}};
            if(use=="nearby")Add(new CityPoint(-60,-4),new CityPoint(-27,-4),StreetClass.Arterial,4);
            if(use=="existing")
            {
                Add(new CityPoint(-145,-63),new CityPoint(0,-63),StreetClass.Street,4);
                Add(new CityPoint(0,-63),ringA,StreetClass.Street,4);
            }
            if(use=="wet" || use=="coast"){ground.Left=-42;ground.Right=-28;ground.Sea=use=="coast";}
            if(use=="bank")ground.ParcelCliff=true;
            int before=net.Edges.Count;
            sheet.FinishApproaches(ward);
            bool built=use=="free";
            Check(net.Connected(net.NodeAt(tip),net.NodeAt(mouth))==built,$"industrial grid return {use} side {sign}");
            Check(net.Edges[stem].Alive && net.Edges[west].Alive && net.Edges[east].Alive &&
                net.Edges.Count==before+(built?1:0),"a district link moved existing streets");
            if(built)
            {
                var link=net.Edges[before];
                Check(link.Class==StreetClass.Arterial && !link.Bridge && link.Era==4 &&
                    net.Degree(net.NodeAt(tip))==2 && net.Degree(net.NodeAt(mouth))==3,"no two-ended built grid connection");
            }
            Check(sheet.FinishApproaches(ward)==0,"duplicate industrial return");
        }
        // The last metre after a snap can be across a narrow stream that
        // the 10 m strategic field and the original midpoint test both miss.
        for(int i=0;i<6;i++)
        {
            var banks=new Coast{Left=43.3,Right=46.8};
            var plot=new CityStreetGraph{Survey=i<4?new Coarse{StreetGround=banks}:banks,PlanEra=i,Generation=1};
            var spur=plot.NodeAt(new CityPoint(0,0));
            var opposite=plot.NodeAt(new CityPoint(44,0));
            int result=plot.Grow(spur,new CityPoint(1,0),40,StreetClass.Lane,(byte)i,out _);
            Check(result<0 && !plot.Connected(spur,opposite) && plot.Edges.Count==0,"unfunded lane snapped into water era "+i);
            result=plot.Grow(spur,new CityPoint(-1,0),40,StreetClass.Lane,(byte)i,out _);
            Check(result>=0,"dry lane refused era "+i);
        }

        // A planned arterial clipped by the raster on opposite banks and
        // the second avenue approaching the old riverside ring.
        foreach(double width in new[]{8.0,16.0,31.0})
        {
            var bank=new Coast {Left=-width*.5,Right=width*.5};
            var g0=new CityStreetGraph {Survey=bank,Water=bank.IsWater,PlanEra=5,Generation=2};
            var x=new CityPoint(-126,0);var y=new CityPoint(124,0);
            var left=bank.Left-8;var right=bank.Right+8;
            int road=g0.Insert(x,new CityPoint(left,0),StreetClass.Arterial,5).Single();
            g0.Insert(new CityPoint(right,0),y,StreetClass.Arterial,5);
            g0.Insert(new CityPoint(-125,112),new CityPoint(left,112),StreetClass.Arterial,5);
            int ring=g0.Insert(new CityPoint(42,54),new CityPoint(42,165),StreetClass.Arterial,2).Single();
            g0.Edges[ring].Born=1;
            int tip=g0.NodeAt(new CityPoint(left,0));
            int result=CityAvenueConnections.Weave(g0,5);
            Check(result==2 && CityBridgeSurvey.Build(g0,5).Count==2,"a clipped avenue still ends on the bank");
            Check(g0.Degree(tip)!=1 && g0.Nodes.Any(n=>g0.Degree(n.Id)==3 && (n.P-new CityPoint(42,112)).Length<.06),
                "bridge without a through route or old-ring junction");
            Check(!g0.Nodes.Any(n=>g0.Degree(n.Id)>0 && bank.IsWater(n.P.X,n.P.Y)),"wet bridge junction");
            Check(CityAvenueConnections.Weave(g0,5)==0,"duplicate bridge on second pass");
            Check(g0.Edges.Count(e=>e.Alive && e.Born==1 && e.Class==StreetClass.Arterial)==2,"older boulevard moved");
        }
        foreach(bool seaBarrier in new[]{false,true})
        {
            var ground=new Coast {Left=-8,Right=8,Cliff=!seaBarrier,Sea=seaBarrier};
            var isolated=new CityStreetGraph {Survey=ground,Water=ground.IsWater,PlanEra=5,Generation=1};
            isolated.Insert(new CityPoint(-126,0),new CityPoint(-14,0),StreetClass.Arterial,5);
            isolated.Insert(new CityPoint(18,0),new CityPoint(128,0),StreetClass.Arterial,5);
            Check(CityAvenueConnections.Weave(isolated,5)==0,"a clipped street authorised its own sea bridge or climbed a cliff");
        }
        // A rail-free industrial grid on the far bank may have no axial
        // avenue. Finish the last block between two quays first, then tee
        // the river crossing into that collector.
        {
            var reach=new Coast{Left=0,Right=16};
            var g1=new CityStreetGraph{Survey=reach,Water=reach.IsWater,PlanEra=4,Generation=5};
            g1.Insert(new CityPoint(155,-77),new CityPoint(39,-77),StreetClass.Street,4);
            g1.Insert(new CityPoint(155,77),new CityPoint(40,77),StreetClass.Street,4);
            g1.Insert(new CityPoint(155,-77),new CityPoint(155,77),StreetClass.Street,4);
            CityAvenueConnections.Weave(g1,4);
            g1.PlanEra=5; g1.Generation++;
            g1.Insert(new CityPoint(-160,0),new CityPoint(-18,0),StreetClass.Arterial,5);
            CityAvenueConnections.Weave(g1,5);
            Check(CityBridgeSurvey.Build(g1,5).Count==1 && g1.Nodes.Any(n=>g1.Degree(n.Id)==3 && n.P.X>38 && n.P.X<41),
                "rail-free industrial shore never reaches the old town");
        }
        // A frontage is split into three segments by adjacent older lanes.
        // The projected junction falls between them. Sliding along that
        // frontage is better than a left-only spur ending at the water.
        foreach(int sign in new[]{-1,1})
        {
            var bank=new Coast{Left=0,Right=17};
            var z=new CityStreetGraph{Survey=bank,Water=bank.IsWater,PlanEra=5,Generation=2};
            var origin=new CityPoint(-14,0);
            z.Insert(new CityPoint(-110,0),origin,StreetClass.Arterial,5);
            z.Insert(new CityPoint(40,-82),new CityPoint(40,81),StreetClass.Street,4);
            foreach(double offset in new[]{-15d,8d})
                z.Insert(new CityPoint(40,offset*sign),new CityPoint(98,offset*sign),StreetClass.Street,4);
            int joins=CityAvenueConnections.Weave(z,5);
            var decks=CityBridgeSurvey.Build(z,5);
            Check(joins==1 && decks.Count==1,"partial quay junction blocked the bridge");
            var deck=decks[0];
            Check(deck.WaterLength<19.4 && !z.Edges.Any(e=>e.Alive && !e.Bridge &&
                CityPoint.Distance(z.PA(e),z.PB(e))<8),"skewed deck or leftover microblock beside quay");
        }
        // The blind end of a modern quay street must retain a dry
        // turning head. Two dry parallel kerbs alone are insufficient.
        foreach(var extent in new[]{16d,20d})
        {
            var bank=new Coast{Left=0,Right=17};
            var quay=new CityStreetGraph{Survey=bank,Water=bank.IsWater,Blocked=bank.StopRoad,PlanEra=4};
            var root=quay.NodeAt(new CityPoint(43,0));
            int turn=quay.Grow(root,new CityPoint(-1,0),extent,StreetClass.Street,4,out _);
            Check((turn<0)==(extent>=20),"a turning head would hang in the river");
        }
        // A spur with no address on a narrow floodplain should become
        // a walk from the real kerb. A street serving a house must stay.
        foreach(bool serving in new[]{true,false})
        {
            var plain=new Coast {Left=71,Right=88};
            var district=new CityGrowth(new CitySite {HalfExtent=180,Terrain=plain}) {Era=5};
            var network=district.Graph;
            network.PlanEra=5;
            var k=new CityPoint(0,0);var turn=new CityPoint(54,0);var tail=new CityPoint(54,48);
            network.Insert(new CityPoint(0,-100),new CityPoint(0,100),StreetClass.Arterial,2);
            network.Insert(k,turn,StreetClass.Lane,5);
            network.Insert(turn,tail,StreetClass.Lane,5);
            // Tiny, redundant diagonal into the same junction.
            int shortcut=network.Insert(new CityPoint(20,0),new CityPoint(0,14),StreetClass.Street,5).Single();
            var lots=new CityLayout();
            if(serving)
            {
                var yard=new CityLot();
                yard.Buildings.Add(new CityBuilding{Centre=new CityPoint(44,36),
                    Footprint=CityGeometry.Quad(new CityPoint(44,36),new CityPoint(1,0),4,4)});
                lots.Lots.Add(yard);
            }
            int retired=lots.FinishApproaches(district);
            Check(!network.Edges[shortcut].Alive && retired>0,"paved triangle left in front of the bridge");
            Check((network.Degree(network.NodeAt(tail))==1)==serving,"unserved tip or lost a house entrance");
            Check(lots.Greenways.Count==(serving?0:1),"promenade entitlement mismatch");
            if(!serving)Check(lots.GardenParts.Count>0 && lots.Greenways[0].Length>=5 &&
                lots.Greenways[0].All(q=>!plain.IsWater(q.X,q.Y)),"riverside walk is missing trees, smooth bends or dry ground");
            Check(network.Edges.Where(x=>x.Alive && x.Era==2).All(e=>Math.Abs(network.PA(e).X)<.01),
                "heritage road displaced");
            Check(lots.FinishApproaches(district)==0,"unstable right of way on second pass");
        }
        // A former trunk turned back a few metres after a bridge, just
        // upstream of a bridge serving the industrial quarter. The bank
        // itself is not an address. A house, a field or a crossing is.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"empty","yard","field","through","only"})
        {
            var streamBank=new Coast{Left=-60,Right=-50};
            var cityBank=new CityGrowth(new CitySite{Terrain=streamBank,HalfExtent=240}){Era=5};
            var g0=cityBank.Graph;
            g0.PlanEra=5;g0.Water=streamBank.IsWater;g0.LimitedFrontage=true;
            var paper=new CityLayout();
            var bank=new CityPoint(-65,0);var end=new CityPoint(-70,3);
            g0.Insert(new CityPoint(-30,-100),new CityPoint(-30,100),StreetClass.Arterial,2);
            void Add(CityPoint a,CityPoint b)=>g0.Insert(sign>0?a:b,sign>0?b:a,StreetClass.Arterial,0);
            Add(new CityPoint(-30,0),new CityPoint(-44,0));
            Add(new CityPoint(-44,0),bank);
            Add(bank,new CityPoint(-67,1));Add(new CityPoint(-67,1),end);
            if(use!="only")
            {
                Add(new CityPoint(-30,-42),new CityPoint(-65,-42));
                Add(new CityPoint(-65,-42),new CityPoint(-115,-98));
            }
            if(use=="through")Add(new CityPoint(-100,3),new CityPoint(-67,3));
            if(use=="yard" || use=="field")
            {
                var centre=new CityPoint(-83,7);
                var roof=CityGeometry.Quad(centre,new CityPoint(1,0),6,5);
                var lot=new CityLot{Zone=use=="field"?CityZone.Field:CityZone.Mid,Outline=roof.ToList()};
                if(use=="yard")lot.Buildings.Add(new CityBuilding{Centre=centre,Footprint=roof});
                paper.Lots.Add(lot);
            }
            paper.Bridges.AddRange(CityBridgeSurvey.Build(g0,5));
            int before=paper.Bridges.Count;
            paper.FinishApproaches(cityBank);
            Check(before==(use=="only"?1:2) && paper.Bridges.Count==(use=="empty"?1:before),
                $"unused bridge or lost an address {sign} {use} bridges {before}->{paper.Bridges.Count}");
            Check(paper.Bridges.All(b=>g0.Edges[b.Edge].Alive) &&
                (g0.Degree(g0.NodeAt(bank))==0)==(use=="empty"),"bridge deck disagrees with street graph");
            Check(paper.FinishApproaches(cityBank)==0,"successive surveys retired another bridge");
        }
        // An isolated timber yard needs access, not a second parallel
        // carriageway a single road width upstream. Keep the original
        // east-west reservation if the dry-bank connector hits a farm.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"works","field","cliff","through"})
        {
            var plain=new Coast {Left=-60,Right=-50};
            var district=new CityGrowth(new CitySite {HalfExtent=200,Terrain=plain}) {Era=5};
            var net=district.Graph;net.PlanEra=5;net.LimitedFrontage=true;net.Water=plain.IsWater;
            var yards=new CityLayout();
            void Add(CityPoint a,CityPoint b,byte era)=>net.Insert(sign>0?a:b,sign>0?b:a,StreetClass.Arterial,era);
            var door=new CityPoint(-147,0);
            var joint=new CityPoint(-39,0);
            var j=new CityPoint(-39,-13);
            Add(new CityPoint(-39,-100),new CityPoint(-39,100),2);
            Add(door,new CityPoint(-66,0),5);
            Add(new CityPoint(-66,0),joint,5);
            Add(j,new CityPoint(-66,-13),0);
            Add(new CityPoint(-66,-13),new CityPoint(-77,-21),0);
            Add(new CityPoint(-77,-21),new CityPoint(-86,-34),0);
            Add(new CityPoint(-86,-34),new CityPoint(-120,-68),0);
            if(use=="through")Add(door,new CityPoint(-147,64),4);
            if(use=="cliff")plain.ParcelCliff=true;
            var roof=CityGeometry.Quad(new CityPoint(-137,-21),new CityPoint(1,0),10,10);
            var property=new CityLot{Outline=roof.ToList()};
            property.Buildings.Add(new CityBuilding{Footprint=roof,Kind=CityBuildingKind.TimberYard,Centre=new CityPoint(-137,-21)});
            yards.Lots.Add(property);
            if(use=="field")
                yards.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=CityGeometry.Quad(
                    new CityPoint(-101,-9),new CityPoint(1,0),24,3.5).ToList()});
            yards.Bridges.AddRange(CityBridgeSurvey.Build(net,5));
            yards.FinishApproaches(district);
            int count=yards.Bridges.Count;
            Check(count==(use=="works"?1:2),$"duplicate crossing or an unsafe link: {sign} {use} spans={count}");
            Check(net.Degree(net.NodeAt(door))==(use=="through"?2:1),"missing service entrance");
            Check(!CityLayout.OnRoad(net,roof),"access drive through industrial building");
            Check(yards.Bridges.All(b=>net.Edges[b.Edge].Alive),"retired girder left behind");
            if(use=="works")
            {
                Check(net.Edges.Any(e=>e.Alive && e.Class==StreetClass.Street &&
                    (net.PA(e).Equals(door) || net.PB(e).Equals(door))),"yard not connected to a local service street");
                Check(yards.Bridges.Single().Start.Y< -11 && net.Degree(net.NodeAt(j))==3,"original bridge displaced");
            }
            Check(yards.FinishApproaches(district)==0,"market driveway keeps moving");
        }
        // A widened wall boulevard cuts the old radial just short of its
        // end. A few metres of unused paving would become a yellow tooth.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"empty","split","cross","field","roof","reserve","far","ramp","early"})
        {
            var ward=new CityGrowth(new CitySite{HalfExtent=250,Terrain=new Coast{Left=150,Right=169}}){Era=5};
            var net=ward.Graph;
            net.LimitedFrontage=true;
            net.PlanEra=5;
            var lots=new CityLayout();
            var mouth=new CityPoint(72,0);
            var p=new CityPoint(72+sign*(use=="far"?18:6.6),0);
            void Road(CityPoint x,CityPoint y,StreetClass type,byte era)=>
                net.Insert(sign>0?x:y,sign>0?y:x,type,era);
            Road(new CityPoint(72,60),mouth,StreetClass.Arterial,(byte)(use=="early"?0:2));
            Road(mouth,new CityPoint(72,-60),StreetClass.Arterial,2);
            if(use=="split")
            {
                var q=CityPoint.Lerp(mouth,p,.48);
                Road(mouth,q,StreetClass.Arterial,0);
                Road(q,p,StreetClass.Arterial,0);
            }
            else Road(mouth,p,use=="ramp"?StreetClass.Trunk:StreetClass.Arterial,0);
            if(use=="cross")Road(p,new CityPoint(p.X,-36),StreetClass.Street,1);
            var post=p+new CityPoint(sign*8,0);
            var polygon=CityGeometry.Quad(post,new CityPoint(1,0),2,3);
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(polygon);
            if(use=="field")lots.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=polygon.ToList()});
            if(use=="roof")
            {
                var lot=new CityLot();
                lot.Buildings.Add(new CityBuilding{Centre=post,Footprint=polygon});
                lots.Lots.Add(lot);
            }
            lots.FinishApproaches(ward);
            bool trim=use=="empty" || use=="split";
            Check((net.Degree(net.NodeAt(p))==0)==trim && net.Degree(net.NodeAt(mouth))==(trim?2:3),
                $"old radial return {use} side {sign}");
            Check(lots.FinishApproaches(ward)==0,"radial return changed on reopening");
        }
        // A short gate spoke ends in two lanes of the same coast walk.
        // It is a real route, but has no full-width vehicular continuation.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"sea","river","dry","late","bridge","quay","live","no gate",
            "different","long","station","reserve","farm","works","village","collector","road end"})
        {
            var ground=new Coast{Left=use=="dry"?129:28,Right=196,Sea=use!="river"};
            var ward=new CityGrowth(new CitySite{HalfExtent=230,Terrain=ground}){Era=5};
            var net=ward.Graph;net.PlanEra=5;net.LimitedFrontage=true;
            var sheet=new CityLayout();
            var gate=new CityPoint(0,0);var walk=new CityPoint(use=="long"?14:8.03,1.1);
            var u1=new CityPoint(-1,-12);var u2=new CityPoint(1,12);
            int Add(CityPoint x,CityPoint y,StreetClass kind,byte era)=>
                net.Insert(sign>0?x:y,sign>0?y:x,kind,era).Single();
            int west=Add(u1,gate,StreetClass.Arterial,2);
            int east=Add(gate,u2,StreetClass.Arterial,2);
            int stem=Add(gate,walk,StreetClass.Arterial,(byte)(use=="late"?4:0));
            int north=Add(walk,new CityPoint(use=="different"?15:7,9),
                use=="collector"?StreetClass.Street:StreetClass.Lane,0);
            int south=Add(walk,new CityPoint(9,-7),StreetClass.Lane,0);
            var wall=new CityWall{Demolished=use!="live",RingStreet=new(){u1,u2,new CityPoint(-30,0)}};
            if(use!="no gate")wall.Gates.Add(gate);
            ward.Walls.Add(wall);
            if(use=="bridge")net.Edges[north].Bridge=true;
            if(use=="village")ward.Site.Twins=new[]{new CityTwinJoin{Centre=walk}};
            if(use=="quay")wall.VillageRoads=new[]{new CityVillageRoad(walk,new CityPoint(23,9),2)};
            if(use=="station")ward.Station=walk;
            var plot=CityGeometry.Quad(new CityPoint(16,3),new CityPoint(1,0),2,2);
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(plot);
            if(use=="farm")sheet.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=plot.ToList()});
            if(use=="works")sheet.Facilities.Add(new CityBuilding{Footprint=plot});
            ward.Site.Trunks.Add(new[]{new CityPoint(-35,0),new CityPoint(use=="road end"?12:150,0)});
            sheet.FinishApproaches(ward);
            Check(net.Edges[stem].Class==(use=="sea"?StreetClass.Lane:StreetClass.Arterial),
                $"waterfront street width {use} side {sign}");
            Check(new[]{west,east,stem,north,south}.All(i=>net.Edges[i].Alive) &&
                net.Degree(net.NodeAt(gate))==3 && net.Degree(net.NodeAt(walk))==3,
                "lost a waterfront walking route");
            Check(sheet.FinishApproaches(ward)==0,"waterfront profile changed twice");
        }
        // The grid clipped an avenue 3.14 m after a pair of cross streets
        // with 3.38 m paved half-widths. Its rounded cap overlapped the
        // opposite pavement even though it had no external destination.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"vacant","warehouse","goods yard","field","reserved","terminal","spur",
            "approach","bridge","crossing","rail","active","heritage","gate","village","long","skew","bend","late","door","works"})
        {
            var ward=new CityGrowth(new CitySite{HalfExtent=310,Terrain=new Coast{Left=205,Right=229}}){Era=5};
            var net=ward.Graph;net.PlanEra=5;net.LimitedFrontage=true;
            var area=new CityLayout();
            var axis=CityPoint.FromAngle(-.26);
            CityPoint At(double x,double y)=>new CityPoint(22,-107)+axis*x+axis.Perp*(sign*y);
            int Add(CityPoint x,CityPoint y,StreetClass kind,byte era=4)=>
                net.Insert(sign>0?x:y,sign>0?y:x,kind,era).Single();
            var hub=At(0,0);var last=At(0,use=="long"?-4:-3.139);
            int approachRoad=Add(At(use=="bend"?10:0,125),hub,StreetClass.Arterial);
            int cap=Add(hub,last,StreetClass.Arterial,(byte)(use=="late"?5:4));
            int west=Add(At(-55,0),hub,StreetClass.Street);
            var shortBend=At(15,use=="skew"?2:0);
            int east=Add(hub,shortBend,StreetClass.Street);
            Add(shortBend,At(16,125),StreetClass.Street);
            var wall=new CityWall{Demolished=use!="active"};
            ward.Walls.Add(wall);
            if(use=="gate" || use=="active")wall.Gates.Add(At(0,-11));
            if(use=="heritage")wall.VillageRoads=new[]{new CityVillageRoad(At(-42,-15),At(42,-15),2.5)};
            if(use=="village")ward.Site.Twins=new[]{new CityTwinJoin{Centre=last}};
            if(use=="approach")ward.Site.Trunks.Add(new[]{At(-41,-12),At(53,-12)});
            if(use=="terminal")ward.Station=At(8,8);
            if(use=="spur")ward.Site.PassengerCorridors=new[]{At(4,6)};
            if(use=="bridge")net.Edges[approachRoad].Bridge=true;
            if(use=="rail")Add(At(-28,-12),At(32,-12),StreetClass.Rail);
            if(use=="crossing")Add(last,At(5,-21),StreetClass.Lane);
            var close=CityGeometry.Quad(At(0,-13),axis,2,2);
            var loading=CityGeometry.Quad(At(0,-21),axis,4,4);
            if(use=="reserved")(net.Reserves=new CityParcelIndex()).Add(close);
            if(use=="field")area.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=close.ToList()});
            if(use=="goods yard")area.Lots.Add(new CityLot{Zone=CityZone.Industry,Outline=loading.ToList()});
            if(use=="door")area.Facilities.Add(new CityBuilding{Footprint=close});
            var plot=new CityLot{Zone=CityZone.Grid};
            if(use=="warehouse" || use=="works")plot.Buildings.Add(new CityBuilding{
                Kind=use=="warehouse"?CityBuildingKind.Warehouse:CityBuildingKind.House,
                DistrictWorks=use=="works",Footprint=loading});
            area.Lots.Add(plot);
            area.FinishApproaches(ward);
            Check(net.Edges[cap].Alive==(use!="vacant"),$"industrial cross street cap {use} side {sign}");
            Check(net.Edges[approachRoad].Alive && net.Edges[west].Alive && net.Edges[east].Alive &&
                net.Degree(net.NodeAt(hub))==(use=="vacant"?3:4),$"lost a surveyed grid arm {use} side {sign}");
            Check(area.FinishApproaches(ward)==0,"grid cap changed on a second pass");
        }
        // A former quay gate can keep a short right-angled lane attached
        // to the radial. Both centres now lie within a single paved ring
        // segment, yet the wide radial end cap sticks out over the verge.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"retired","field","reserve","side door","long","bridge","live",
            "branch","retained","station","later","no gate","modern lane","street","neighbour","bend"})
        {
            var ward=new CityGrowth(new CitySite{HalfExtent=250,Terrain=new Coast{Left=180,Right=210}}){Era=5};
            var net=ward.Graph;net.PlanEra=5;net.LimitedFrontage=true;
            var lots=new CityLayout();
            var u=CityPoint.FromAngle(.72);
            CityPoint At(double x,double y)=>new CityPoint(68,10)+u*x+u.Perp*(y*sign);
            var joint=At(0,0);var bend=At(-3.2,use=="long"?-5.91:-5.14);var end=At(-6.77,-3.115);
            var ringA=At(-7.49,0);var ringB=At(.431,use=="bend"?.1:0);
            int Add(CityPoint x,CityPoint y,StreetClass kind,byte era)=>
                net.Insert(sign>0?x:y,sign>0?y:x,kind,era).Single();
            int west=Add(ringA,joint,StreetClass.Arterial,2);
            int east=Add(joint,ringB,StreetClass.Arterial,2);
            int stem=Add(joint,bend,StreetClass.Arterial,(byte)(use=="later"?1:0));
            int lane=Add(bend,end,use=="street"?StreetClass.Street:StreetClass.Lane,(byte)(use=="modern lane"?4:0));
            var wall=new CityWall{Demolished=use!="live",RingStreet=new(){ringA,ringB,At(6,25)}};
            if(use!="no gate")wall.Gates.Add(use=="retained"?end:joint);
            ward.Walls.Add(wall);
            if(use=="neighbour")ward.Site.Twins=new[]{new CityTwinJoin{Centre=joint}};
            if(use=="station")ward.Station=end;
            if(use=="bridge")net.Edges[stem].Bridge=true;
            if(use=="branch")Add(end,At(-29,-11),StreetClass.Lane,1);
            var obstruction=CityGeometry.Quad(At(-13,-6),u,1,1);
            if(use=="field")lots.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=obstruction.ToList()});
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(obstruction);
            if(use=="side door")lots.Facilities.Add(new CityBuilding{Footprint=obstruction});
            lots.FinishApproaches(ward);
            bool keep=use!="retired";
            Check(net.Edges[stem].Alive==keep && net.Edges[lane].Alive==keep,
                $"coastal former gate return {use} side {sign}");
            Check(net.Edges[west].Alive && net.Edges[east].Alive && net.Degree(net.NodeAt(joint))==(keep?3:2),
                "ring broke at a former quay entrance");
            Check(lots.FinishApproaches(ward)==0,"return changed on reopening");
        }
        // The first village path can run along several bends of the
        // *same* former ring. Keep the return if the live pavement stops,
        // the shore is a channel or an address still depends on the lane.
        foreach(int sign in new[]{1,-1})
        foreach(string use in new[]{"buried","house","field","station","trunk","reserve","gate","channel",
            "beyond","bridge","through","split","gap","recent","no gate","live","later","unrelated"})
        {
            var water=new Coast{Left=29,Right=118,Sea=use!="channel"};
            var ward=new CityGrowth(new CitySite{HalfExtent=180,Terrain=water}){Era=5};
            var net=ward.Graph;
            CityPoint At(double x,double y)=>new CityPoint(x,sign*y);
            int Road(CityPoint x,CityPoint y,StreetClass kind,byte era)=>
                net.InsertSurveyed(sign>0?x:y,sign>0?y:x,kind,era).Single();
            var ring=new[]{At(-.58,-1.12),At(2.991,5.83),At(6.34,17),At(7.29,25.08),At(7.28,29.79)};
            var joint=CityPoint.Lerp(ring[0],ring[1],1.12/6.95);
            var elbow=At(use=="beyond"?14:13.32,1.46);
            var tip=At(9.23,27.37);
            int left=Road(ring[0],joint,StreetClass.Arterial,2);
            int right=Road(joint,ring[1],StreetClass.Arterial,2);
            int back=Road(ring[1],ring[2],StreetClass.Arterial,2);
            Road(ring[2],ring[3],StreetClass.Arterial,2);
            Road(ring[3],ring[4],StreetClass.Arterial,2);
            int stem=Road(joint,elbow,StreetClass.Arterial,(byte)(use=="later"?2:0));
            int lane=Road(elbow,tip,StreetClass.Lane,(byte)(use=="recent"?4:1));
            if(use=="gap")net.Edges[back].Alive=false;
            if(use=="bridge")net.Edges[back].Bridge=true;
            if(use=="through")Road(tip,At(22,38),StreetClass.Lane,2);
            if(use=="split")Road(ring[1],At(-11,10),StreetClass.Lane,2);
            if(use=="trunk")ward.Site.Trunks.Add(new[]{At(50,50),tip});
            if(use=="station")ward.Station=tip;
            var wall=new CityWall{RingStreet=ring.ToList(),Demolished=use!="live",Era=2};
            if(use=="unrelated")wall.RingStreet[2]=At(18,13);
            if(use!="no gate")wall.Gates.Add(joint);
            if(use=="gate")wall.Gates.Add(tip);
            ward.Walls.Add(wall);
            var lots=new CityLayout();
            var roof=CityGeometry.Quad(At(18,24),new CityPoint(1,0),2,2);
            if(use=="house")lots.Facilities.Add(new CityBuilding{Footprint=roof});
            if(use=="field")lots.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=roof.ToList()});
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(roof);
            lots.FinishApproaches(ward);
            bool keep=use!="buried";
            Check(net.Edges[stem].Alive==keep && net.Edges[lane].Alive==keep,
                $"coastal ring return {use} side {sign}");
            Check(net.Edges[left].Alive && net.Edges[right].Alive && net.Degree(net.NodeAt(joint))==(keep?3:2),
                "coastal return broke the old gate boulevard");
            Check(lots.FinishApproaches(ward)==0,"coastal return changed after reopening");
        }

        // Former wall road on the west island. The radial returns into the
        // *opposite* verge. Its printed cap still protrudes 1.56 m even
        // though the whole centreline lies inside the paved ring.
        foreach(int sign in new[]{1,-1})
        foreach(string use in new[]{"front","field","roof","reserve","station","gate","landmark","cross",
            "old","near","back","beyond","turn","bridge","plain","other","works","side","porch","active","deed"})
        {
            var ward=new CityGrowth(new CitySite{HalfExtent=230,Terrain=new Coast{Left=106,Right=150}}){Era=5};
            var net=ward.Graph;net.LimitedFrontage=true;net.PlanEra=5;
            var sheet=new CityLayout();
            var u=new CityPoint(3,-5).Normalized;
            var n=u.Perp;
            CityPoint Local(double x,double y)=>new CityPoint(18,-43)+u*x+n*y;
            var p=Local(0,0);var ringA=Local(-5.9644,0);var ringB=Local(8.613,use=="turn"?1:0);
            var tip=Local(2.83774,-1.56072);
            int Road(CityPoint a,CityPoint b,byte era)=>
                net.Insert(sign>0?a:b,sign>0?b:a,StreetClass.Arterial,era).Single();
            int left=Road(ringA,p,2);int right=Road(p,ringB,2);
            int spur=Road(p,tip,(byte)(use=="old"?1:0));
            if(use=="cross")net.Insert(tip,Local(18,-25),StreetClass.Street,0);
            if(use=="bridge")net.Edges[right].Bridge=true;
            if(use!="plain")
            {
                var wall=new CityWall{Demolished=use!="active",RingStreet=new(){ringA,ringB,Local(11,11)}};
                if(use=="gate" || use=="active")wall.Gates.Add(tip);
                ward.Walls.Add(wall);
            }
            var axis=use=="back"?u*(-1):use=="side"?n:u;
            var centre=Local(use=="beyond"?5.45:4.48649,use=="near"?-9.9:9.9);
            var house=new CityBuilding{Kind=CityBuildingKind.Rowhouse,Width=7.46,Depth=7.64,Centre=centre,Axis=axis,
                Footprint=CityGeometry.Quad(centre,axis,3.73,3.82)};
            if(use=="landmark")house.Landmark=CityLandmarkKind.OperaHouse;
            if(use=="works")house.Construction=1;
            if(use=="deed")house.ContractIndex=0;
            var lot=new CityLot();lot.Buildings.Add(house);sheet.Lots.Add(lot);
            var obstacle=CityGeometry.Quad(Local(3,-9),u,2,2);
            if(use=="field")sheet.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=obstacle.ToList()});
            if(use=="roof")lot.Buildings.Add(new CityBuilding{Footprint=obstacle});
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(obstacle);
            if(use=="station")ward.Station=tip;
            if(use=="other")sheet.Facilities.Add(new CityBuilding{Footprint=obstacle});
            if(use=="porch")sheet.Facilities.Add(new CityBuilding{Footprint=CityGeometry.Quad(Local(7,5.8),u,.3,.12)});
            int Overhang()
            {
                const int size=80;
                const double mpp=.2;
                double ink=CityStreetInk.Radius(StreetClass.Arterial,net.RoadHalfWidth(StreetClass.Arterial));
                int covered=0;
                CityStreetInk.Paint(ward,size,mpp,p.X-8,p.Y-8,true,(x,y,colour,alpha)=>
                {
                    var d=new CityPoint((x+.5)*mpp-8,(y+.5)*mpp-8);
                    if(alpha>80 && CityPoint.Dot(d,n)<-ink-mpp && Math.Abs(CityPoint.Dot(d,u))<5)covered++;
                });
                return covered;
            }
            if(use=="front")Check(Overhang()>0,"test no longer reproduces the printed cap");
            sheet.FinishApproaches(ward);
            Check(net.Edges[spur].Alive==(use!="front"),$"ring opposite frontage {use} orientation {sign}");
            Check(net.Edges[left].Alive && net.Edges[right].Alive &&
                net.Connected(net.NodeAt(ringA),net.NodeAt(p)) && net.Connected(net.NodeAt(p),net.NodeAt(ringB)),
                $"ring continuity at the former wall {use} orientation {sign}");
            if(use=="front")
            {
                Check(Overhang()==0,"retired return still printed over the ring verge");
                var door=house.Centre-house.Axis.Perp*(house.Depth*.5);
                double gap=CityGeometry.SegmentDistance(door,p,ringB,out double along)-net.PavedHalfWidth(StreetClass.Arterial);
                Check(Math.Abs(gap-.72)<.001 && along>.5 && along<.54,"opposite house lost its direct ring access");
            }
            Check(sheet.FinishApproaches(ward)==0,"opposite-frontage trimming changed after reprint");
        }
        // The old west gate already has a continuous boulevard before the
        // market arrives. A new corner of its court enters the old survey
        // radius even though both the stalls and door are on the inside.
        foreach(int direction in new[]{1,-1})
        foreach(string use in new[]{"empty","market","crew","live","retained","branch","field","station",
            "reserve","side","blocked","wet","long","paid","other","bridge","bend","back",
            "entrance","straddle","unknown","surveyed","historic","later","park"})
        {
            var land=new Coast{Left=102,Right=115};
            var ward=new CityGrowth(new CitySite{HalfExtent=230,Terrain=land}){Era=5};
            var net=ward.Graph;net.LimitedFrontage=true;net.PlanEra=5;
            var ringA=new CityPoint(-11.031,0);var ringB=new CityPoint(19.032,use=="bend"?2:0);
            var tip=new CityPoint(3.829,use=="long"?-6.1:-5.435);
            int Road(CityPoint a,CityPoint b,byte era)=>
                net.Insert(direction>0?a:b,direction>0?b:a,StreetClass.Arterial,era).Single();
            int left=Road(ringA,default,2);
            int right=Road(default,ringB,2);
            int spur=Road(default,tip,0);
            var wall=new CityWall{Demolished=use!="live",RingStreet=new(){ringA,ringB,new CityPoint(20,37)}};
            wall.Gates.Add(use=="retained"?tip:default);
            ward.Walls.Add(wall);
            var sheet=new CityLayout();
            var axis=new CityPoint(.123,.9924).Normalized*(use=="back"?-1:1);
            var market=new CityBuilding{Kind=CityBuildingKind.TradeMarket,Centre=new CityPoint(.7145,use=="side"?-20.644:20.644),
                Width=26,Depth=22,Axis=axis,Facility=new CityFacility(CityBuildingKind.TradeMarket,
                    construction:use=="crew"?2:0)};
            if(use=="entrance")
            {
                market.Axis=new CityPoint(-1,0);
                market.Centre=tip+new CityPoint(0,-market.Depth*.5-6.5);
            }
            if(use=="straddle")market.Centre=tip;
            if(use=="surveyed")market.Facility=new CityFacility(market.Kind,survey:market.Centre);
            if(use=="historic")market.Landmark=CityLandmarkKind.DecoTower;
            market.Footprint=CityGeometry.Quad(market.Centre,market.Axis,13.5,11.5);
            var original=(CityPoint[])market.Footprint.Clone();
            if(use!="empty")
            {
                var lot=new CityLot();lot.Buildings.Add(market);
                sheet.Lots.Add(lot);sheet.Facilities.Add(market);
            }
            if(use=="field")sheet.Lots.Add(new CityLot{Zone=CityZone.Field,
                Outline=CityGeometry.Quad(new CityPoint(4,-13),new CityPoint(1,0),2,2).ToList()});
            if(use=="station")ward.Station=tip;
            if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(tip,new CityPoint(1,0),1,1));
            if(use=="blocked")sheet.Facilities.Add(new CityBuilding{Footprint=CityGeometry.Quad(
                new CityPoint(13.65,12),new CityPoint(1,0),.48,.48)});
            if(use=="wet"){land.Left=13.25;land.Right=14.1;}
            if(use=="unknown")net.Survey=null;
            if(use=="later")net.Edges[spur].Era=1;
            if(use=="park")(net.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(
                new CityPoint(13.4,16),new CityPoint(1,0),1,1));
            if(use=="paid")market.ContractIndex=1;
            if(use=="other")market.Kind=CityBuildingKind.Academy;
            if(use=="branch")net.Insert(tip,new CityPoint(20,-35),StreetClass.Street,1);
            if(use=="bridge")net.Edges[left].Bridge=true;
            sheet.FinishApproaches(ward);
            bool trim=use is "empty" or "market" or "crew";
            Check(net.Edges[spur].Alive!=trim,$"former gate reappeared at inside market {use} direction {direction}");
            Check(net.Edges[left].Alive && net.Edges[right].Alive && net.Degree(net.NodeAt(default))==(trim?2:3),
                $"market lost ring approach {use}");
            if(use!="empty")Check(sheet.Facilities.Contains(market) && market.Footprint.SequenceEqual(original),
                "street cleanup relocated the market");
            var door=market.Centre-market.Axis.Perp*(market.Depth*.5);
            if(use=="entrance")
                Check(Math.Abs(CityGeometry.SegmentDistance(door,default,tip,out _)-6.5)<1e-6 &&
                    net.Degree(net.NodeAt(tip))==1,"lost the only street serving the outside door");
            if(use is "market" or "crew")
            {
                var approach=door-market.Axis.Perp*1.8;
                double walk=CityGeometry.SegmentDistance(approach,default,ringB,out var t);
                var kerb=ringB*t+new CityPoint(0,net.PavedHalfWidth(StreetClass.Arterial));
                Check(t>.70 && t<.75 && Math.Abs((approach-kerb).Length-13.71)<.02 &&
                    walk+1.8<CityGeometry.SegmentDistance(door,default,tip,out _) &&
                    !CityGeometry.TouchesParcel(approach,kerb,.75,market.Footprint),
                    "west market lost its clear walk to the inside kerb");
            }
            Check(sheet.FinishApproaches(ward)==0,"market frontage changed on reprint");
        }
        // The survey around an old ford can double back onto the same
        // upgraded ring. A 10 by 19 metre sliver cannot hold a frontage.
        // A real cross street, a parcel or an older protected gate stays.
        foreach(int sign in new[]{-1,1})
        foreach(string use in new[]{"empty","side","reserve","yard","larger"})
        {
            var district=new CityGrowth(new CitySite{HalfExtent=240,Terrain=new Coast{Left=110,Right=155}}){Era=5};
            var net=district.Graph;net.LimitedFrontage=true;net.PlanEra=5;
            var sheet=new CityLayout();
            var at=new CityPoint(0,0);var end=new CityPoint(19,0);
            var corner=new CityPoint(16,sign*(use=="larger"?34:10));
            var side=new CityPoint(18,sign*5);
            net.Insert(new CityPoint(-80,0),new CityPoint(80,0),StreetClass.Arterial,2);
            net.Insert(at,corner,StreetClass.Arterial,0);
            net.Insert(corner,side,StreetClass.Lane,0);
            net.Insert(side,end,StreetClass.Lane,0);
            if(use=="side")net.Insert(corner,new CityPoint(16,100*sign),StreetClass.Lane,1);
            if(use=="reserve" || use=="yard")
            {
                var centre=corner+new CityPoint(0,sign*9);
                var quad=CityGeometry.Quad(centre,new CityPoint(1,0),2.5,2.5);
                if(use=="reserve")(net.Reserves=new CityParcelIndex()).Add(quad);
                else
                {
                    var house=new CityLot();house.Buildings.Add(new CityBuilding{Footprint=quad,Centre=centre});
                    sheet.Lots.Add(house);
                }
            }
            sheet.FinishApproaches(district);
            Check((net.Degree(net.NodeAt(corner))==0)==(use=="empty"),
                $"former gate apron left a sharp return or lost access {use} {sign}");
            Check(net.Connected(net.NodeAt(at),net.NodeAt(end)),"ring road broken at a former gate");
            Check(sheet.FinishApproaches(district)==0,"historic junction drift on reprint");
        }
        // Two stores were served by an unfinished grid reservation drawn
        // as a full avenue to the shore. A local forecourt still needs a
        // turning head and access to the last frontage in either direction.
        foreach(int sign in new[]{-1,1})
        foreach(bool through in new[]{false,true})
        {
            var plain=new Coast {Left=82,Right=140,Sea=true};
            var newDistrict=new CityGrowth(new CitySite {HalfExtent=180,Terrain=plain}) {Era=5};
            var localGraph=newDistrict.Graph;
            localGraph.PlanEra=5;
            localGraph.Insert(new CityPoint(0,-100),new CityPoint(0,100),StreetClass.Arterial,2);
            var tip=new CityPoint(67,0);
            localGraph.Insert(sign>0?default:tip,sign>0?tip:default,StreetClass.Arterial,5);
            if(through)localGraph.Insert(new CityPoint(67,-90),new CityPoint(67,90),StreetClass.Arterial,5);
            var court=new CityLayout();
            foreach(int side in new[]{-1,1})
            {
                var centre=new CityPoint(side>0?42:24,side*19);
                var ground=CityGeometry.Quad(centre,new CityPoint(1,0),7,6);
                var parcel=new CityLot{Frontage=true,Outline=ground.ToList()};
                parcel.Buildings.Add(new CityBuilding{Centre=centre,Width=14,Depth=12,
                    Footprint=ground,Kind=CityBuildingKind.Market});
                court.Lots.Add(parcel);
            }
            court.FinishApproaches(newDistrict);
            var link=localGraph.Edges.Single(e=>e.Alive && Math.Abs(localGraph.PB(e).X-localGraph.PA(e).X)>1);
            var reach=Math.Max(localGraph.PA(link).X,localGraph.PB(link).X);
            Check(through?link.Class==StreetClass.Arterial && reach==67:
                link.Class==StreetClass.Street && reach>=49 && reach<60,
                $"same blind avenue or lost final stop, reach={reach:F2} class={link.Class}");
            Check(court.FinishApproaches(newDistrict)==0,"second finishing pass shortened a built shop frontage");
            Check(localGraph.Edges.Where(e=>e.Alive && e.Era<5).All(e=>e.Class==StreetClass.Arterial),
                "parent avenue lost priority");
        }
        // Widening the district changes the resolution budget, never parcel
        // geometry. Even a sub-four-pixel low roof must retain its own fill.
        {
            var sheet=new CityLayout();
            var location=new CityGrowth(new CitySite{HalfExtent=1600,Seed=391,Terrain=new Coast{Left=1900,Right=2000}}){Era=5};
            var axis=CityPoint.FromAngle(.34);
            for(int i=0;i<36;i++)
            {
                var at=new CityPoint((i%6-2.5)*26,(i/6-2.5)*26);
                var roof=CityGeometry.Quad(at,axis,5,4.5);
                var parcel=new CityLot{Outline=roof.ToList()};
                parcel.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Width=10,Depth=9,
                    Centre=at,Footprint=roof,Axis=axis,Storeys=2});
                sheet.Lots.Add(parcel);
            }
            var ink=CityMapRaster.BuildingColour(CityBuildingKind.House);
            foreach(var (extent,expected) in new[]{(460,512),(1040,1024),(1410,1280),(1600,1280)})
            {
                int width=CityMapRaster.FirstSheetSize(sheet,extent);
                Check(width==expected,"incorrect first-sheet sampling for a district "+extent);
                var printed=CityMapRaster.Render(location,sheet,width,extent,true);
                double mpp=2d*extent/width;
                foreach(var parcel in sheet.Lots)
                {
                    var home=parcel.Buildings[0];
                    int x=(int)Math.Floor(home.Centre.X/mpp+width*.5),y=(int)Math.Floor(home.Centre.Y/mpp+width*.5);
                    int k=(y*width+x)*4;
                    Check(printed[k]==ink.r && printed[k+1]==ink.g && printed[k+2]==ink.b && printed[k+3]==255 &&
                        home.Width==10 && home.Depth==9,"missing or enlarged first-sheet roof "+extent);
                }
            }
            sheet.Lots.RemoveRange(1,sheet.Lots.Count-1);
            Check(CityMapRaster.FirstSheetSize(sheet,1600)==512,"isolated houses inflated distant map budget");
        }
        // The map once tinted a nine-floor shop tower exactly like a
        // single-storey stall and left a luminous apron on the meadow.
        {
            var ground=new Coast{Left=90,Right=150,Sea=true};
            var ward=new CityGrowth(new CitySite{HalfExtent=160,Terrain=ground}){Era=5};
            ward.Graph.PlanEra=5;
            ward.Graph.Insert(new CityPoint(-45,-21),new CityPoint(45,-21),StreetClass.Street,5);
            var floor=CityGeometry.Quad(default,new CityPoint(1,0),7.5,7);
            var shop=new CityBuilding{Kind=CityBuildingKind.Market,Width=15,Depth=14,
                Storeys=1,Axis=new CityPoint(1,0),Footprint=floor};
            var area=new CityLayout();
            var retail=new CityLot{Frontage=true,Outline=CityGeometry.Quad(default,new CityPoint(1,0),9,12).ToList()};
            retail.Buildings.Add(shop);area.Lots.Add(retail);
            foreach(int width in new[]{96,288,640})
            {
                shop.Storeys=1;
                var stallColour=CityMapRaster.Render(ward,area,width,48,true);
                shop.Storeys=8;
                var tall=CityMapRaster.Render(ward,area,width,48,true);
                int changed=0,roof=0,arbitrary=0;
                for(int j=0;j<width;j++)
                for(int i=0;i<width;i++)
                {
                    int o=(j*width+i)*4;
                    var point=new CityPoint((i+.5)*96/width-48,(j+.5)*96/width-48);
                    bool inside=CityGeometry.Contains(floor,point);
                    if(inside)roof++;
                    if(stallColour[o]==tall[o] && stallColour[o+1]==tall[o+1] && stallColour[o+2]==tall[o+2] && stallColour[o+3]==tall[o+3])continue;
                    if(inside)changed++;
                    if(Math.Abs(point.X)>18 || Math.Abs(point.Y)>28)arbitrary++;
                }
                Console.WriteLine($"SHOPS {width} changed={changed}/{roof} fringe={arbitrary}");
                Check(changed>roof*.69 && arbitrary==0,"vertical shop indistinguishable from stall on the map at "+width);
                Check(tall.SequenceEqual(CityMapRaster.Render(ward,area,width,48,true)),"repaint changed a store roof");
            }
        }
        // The centreline itself must turn onto a bridge, including a
        // crossing interrupted by an old, submerged waypoint.
        foreach(double skew in new[]{.57,1.0,1.62,-1.25})
        {
            var plain=new Coast {Left=-10, Right=10};
            var local=new CitySite { HalfExtent=380, Terrain=plain, Seed=41 };
            local.Trunks.Add(new[]{new CityPoint(-89,-89*skew),new CityPoint(0,0),new CityPoint(89,89*skew)});
            var grown=new CityGrowth(local);
            var measured=CityBridgeSurvey.Build(grown.Graph,0);
            Check(measured.Count==1,"No continuous bridge across the bend");
            var span=measured[0];
            Console.WriteLine($"skew={skew} water={span.WaterLength:F2} axis={span.Axis}");
            Check(span.WaterLength<20.25 && Math.Abs(span.Axis.Y)<.08,"Long oblique deck across straight river");
            Check(!grown.Graph.Nodes.Any(n=>grown.Graph.Degree(n.Id)>0 && plain.IsWater(n.P.X,n.P.Y)),"wet junction");
            Check(grown.Graph.Edges.Count(e=>e.Alive && e.Bridge)==1,"detached deck");
            Check(grown.Graph.Encode().SequenceEqual(new CityGrowth(local).Graph.Encode()),"unstable river route");
        }
        // A fine shoreline can put the final two control points of a
        // founding trunk in the sea. Keep the dry approach at full width
        // and leave the proposal, rivers and existing dry terminals alone.
        foreach(string mode in new[]{"tidal","dry","river","no-room"})
        {
            var tide=new Coast{Left=mode=="dry"?155:mode=="no-room"?5:115,Right=200,Sea=mode!="river"};
            var founding=new Coarse{StreetGround=tide};
            var site=new CitySite{Seed=403,HalfExtent=280,Terrain=founding};
            var route=new CityPoint[]{default,new(118,0),new(130,0)};
            var original=route.ToArray();
            site.Trunks.Add(route);
            var streets=new CityGrowth(site).Graph;
            Check(original.SequenceEqual(route),"coastal retreat changed the stored proposal "+mode);
            if(mode=="no-room")
            {
                Check(!streets.Edges.Any(e=>e.Alive),"laid a trunk without a dry turning head");
                continue;
            }
            var tip=streets.Nodes.Where(n=>streets.Degree(n.Id)==1).OrderByDescending(n=>n.P.X).First().P;
            if(mode=="tidal")
            {
                Check(tip.X>103 && tip.X<=105 && tip.Y==0 &&
                    !streets.Nodes.Any(n=>tide.IsWater(n.P.X,n.P.Y)) &&
                    streets.Edges.Count(e=>e.Alive && !e.Bridge && e.Class==StreetClass.Trunk)==1,
                    "offshore trunk or unnecessary loss of dry frontage");
                Check(streets.Encode().SequenceEqual(new CityGrowth(site).Graph.Encode()),
                    "surveying the same fine coastline changed the road");
            }
            else Check(tip.Equals(route[^1]),"trimmed a dry end or river ford "+mode);
        }
        // A provisional coastal tip can back away from the water. There
        // is no permission to move an actual town, a dry control point in
        // the middle of a route, or build across a strait in the first era.
        {
            var bed=new Coast{Left=-67,Right=67};
            var founding=new Coarse{StreetGround=bed};
            var route=new List<CityPoint>{new(-171,-39),new(0,2),new(142,39)};
            var before=route.ToArray();
            var solved=CityRiverRoute.FitClippedTrunk(route,founding);
            Check(solved!=null && route.SequenceEqual(before) && solved[0].Equals(route[0]),
                "clipped founding road retained a wet junction or moved a permanent point");
            var graph=new CityStreetGraph{Survey=bed,Water=bed.IsWater};
            graph.InsertPolyline(solved,StreetClass.Trunk,0);
            var span=CityBridgeSurvey.Build(graph,5).Single();
            var edge=graph.Edges[span.Edge];
            Check(span.WaterLength<135 && graph.Degree(edge.A)==2 && graph.Degree(edge.B)==2 &&
                !graph.Nodes.Any(n=>bed.IsWater(n.P.X,n.P.Y)) &&
                CityBridgeSurvey.CanCross(graph,graph.PA(edge),graph.PB(edge),StreetClass.Expressway,5),
                "coastal ford has no full-width deck or dry approaches");
            Check(CityRiverRoute.FitClippedTrunk(before.Take(2).ToList(),founding)==null &&
                CityRiverRoute.FitClippedTrunk(new List<CityPoint>{before[0],new(-90,-20),before[2]},founding)==null,
                "moved a dry control point to create a bridge");
            bed.Sea=true;
            Check(CityRiverRoute.FitClippedTrunk(route,founding)==null,"coastal ford crosses an unapproved strait");
        }
        var river=new Meander();
        var way=new[]{new CityPoint(-109,-83),new CityPoint(109,83)};
        var fit=CityRiverRoute.Fit(way,river,2.4);
        Check(fit!=null && fit[0].Equals(way[0]) && fit[fit.Count-1].Equals(way[1]),"changed road terminals");
        var channel=new CityStreetGraph { Survey=river, Water=river.IsWater };
        channel.InsertPolyline(fit,StreetClass.Trunk,0);
        var narrows=CityBridgeSurvey.Build(channel,0).Single();
        Check(narrows.WaterLength<18 && narrows.Start.Y>12,"failed to use the nearby narrows");
        Console.WriteLine($"bending channel at {narrows.Start} to {narrows.End} length={narrows.WaterLength:F1}");
        river.Cliff=true;
        var detour=CityRiverRoute.Fit(way,river,2.4);
        Check(detour==null || detour.All(t=>!river.IsSteep(t.X,t.Y)),"reroute climbs a cliff");
        var a=new CityPoint(-95,0);
        var b=new CityPoint(49,0);
        var coast=new Coast();
        var g=new CityStreetGraph { Water=coast.IsWater, Survey=coast };
        g.Insert(a,b,StreetClass.Arterial,2);
        var spans=CityBridgeSurvey.Build(g,2);
        Check(spans.Count==1,"river away from midpoint is missing");
        var first=spans[0];
        Check(Math.Abs(first.WaterLength-30)<.12 && first.Start.X<0 && first.End.X>30 &&
            first.Start.X>-8 && first.End.X<38,"abutments must sit on the banks");
        Check(first.Kind==CityBridgeKind.StoneArch,"old stone crossing");
        Check(CityBridgeSurvey.Build(g,0)[0].Kind==CityBridgeKind.Timber,"timber era");
        Check(CityBridgeSurvey.Build(g,5)[0].Kind==CityBridgeKind.Girder,"short modern span");
        var raw=g.Encode();
        Check(CityBridgeSurvey.Build(g,2)[0].Start.Equals(first.Start) &&
            raw.SequenceEqual(g.Encode()),"presentation changes saved graph");

        // On an inherited road a junction can sit very close to just
        // one bank. Unequal modern aprons must not push the crown onto land.
        foreach(bool reverse in new[]{false,true})
        {
            var creek=new Coast{Right=2.4};
            var lane=new CityStreetGraph{Water=creek.IsWater,Survey=creek};
            var head=new CityPoint(-.42,0);var far=new CityPoint(15,0);
            lane.Insert(reverse?far:head,reverse?head:far,StreetClass.Lane,2);
            var rebuilt=CityBridgeSurvey.Build(lane,5).Single();
            var crown=(rebuilt.Start+rebuilt.End)*.5;
            Check(creek.IsWater(crown.X,crown.Y) && !creek.IsWater(rebuilt.Start.X,0) &&
                !creek.IsWater(rebuilt.End.X,0),"asymmetric dry approaches displaced the channel");
        }

        var split=new CityStreetGraph { Water=coast.IsWater, Survey=coast };
        split.Insert(a,new CityPoint(16,0),StreetClass.Arterial,2);
        split.Insert(b,new CityPoint(16,0),StreetClass.Arterial,2);
        var rejoined=CityBridgeSurvey.Build(split,3);
        Check(rejoined.Count==1 && Math.Abs(rejoined[0].WaterLength-30)<.12,"split at a river node");

        // Subdivision may add a junction on dry land and several nodes in
        // the channel, in either order. Only wet pieces belong to the span.
        var cut=new CityStreetGraph { Water=coast.IsWater,Survey=coast };
        int whole=cut.Insert(b,a,StreetClass.Arterial,2).Single();
        cut.Split(whole,new CityPoint(-44,0));
        foreach (double x in new[]{18d,8d,25d,40d})
        {
            int edge=cut.Edges.Single(e=>e.Alive && (cut.PA(e).X-x)*(cut.PB(e).X-x)<0).Id;
            cut.Split(edge,new CityPoint(x,0));
        }
        Check(cut.Edges.Count(e=>e.Alive && !e.Bridge)==2,"dry approaches retained bridge flags after subdivision");
        var run=CityBridgeSurvey.Build(cut,4);
        Check(run.Count==1 && Math.Abs(run[0].WaterLength-30)<.04,"bridge duplicated across consecutive water nodes");
        Check(cut.InsertBridge(new CityPoint(-57,-59),new CityPoint(87,59),StreetClass.Street,4).Count==0,
            "intersecting water decks without a land junction");
        var sea=new Coast { Sea=true, Right=148 };
        g=new CityStreetGraph { Water=sea.IsWater,Survey=sea };
        b=new CityPoint(187,0);
        Check(g.Insert(a,b,StreetClass.Trunk,5).Count==0,"ordinary street crossed the sea");
        Check(g.InsertBridge(a,b,StreetClass.Trunk,2).Count==0,"anachronistic sea bridge");
        Check(g.InsertBridge(a,new CityPoint(30,0),StreetClass.Trunk,5).Count==0,"ends in water");
        Check(g.InsertBridge(a,new CityPoint(198,680),StreetClass.Trunk,5).Count==0,"excessive skew");
        sea.Cliff=true;
        Check(g.InsertBridge(a,b,StreetClass.Trunk,5).Count==0,"abutment on cliff");
        sea.Cliff=false;
        Check(g.InsertBridge(a,b,StreetClass.Trunk,5).Count==1,"no crossing across a legal narrows");
        var bridge=CityBridgeSurvey.Build(g,5).Single();
        Check(bridge.Marine && bridge.Kind==CityBridgeKind.CableStayed,"long marine crossing requires high span");
        Check(bridge.Bays%2==1 && bridge.Bays>=3,"navigation bay");
        for(int i=1;i<bridge.Bays;i++)
            Check(Math.Abs(bridge.PierFraction(i)-.5)>.18,"pier in central fairway");
        Check(Math.Abs(bridge.Height(bridge.Start))<1e-6 && Math.Abs(bridge.Height(bridge.End))<1e-6,"ramp seam");
        double previous=0;
        for(int i=1;i<=80;i++)
        {
            double h=bridge.Height(CityPoint.Lerp(bridge.Start,bridge.End,i/80.0));
            Check(h>=0 && Math.Abs(h-previous)*80/bridge.Length<.081,"bridge profile");
            previous=h;
        }
        Check(bridge.Height((bridge.Start+bridge.End)*.5)>2,"no central clearance");
        sea.Right=600;
        var ocean=new CityStreetGraph { Water=sea.IsWater, Survey=sea };
        Check(ocean.InsertBridge(a,new CityPoint(650,0),StreetClass.Trunk,5).Count==0 &&
              ocean.Edges.Count==0 && ocean.Nodes.Count==0,"fabricated ocean motorway");
        sea.Island=true;
        sea.Right=99;
        Check(ocean.InsertBridge(a,new CityPoint(120,0),StreetClass.Arterial,5).Count==0,
            "two channels must not become a single bridge over an island");
        sea.Sea=false;
        ocean.Insert(a,new CityPoint(120,0),StreetClass.Arterial,4);
        var pair=CityBridgeSurvey.Build(ocean,4);
        Check(pair.Count==2 && pair[0].End.X<35 && pair[1].Start.X>42,"island lost between channels");
        Check(pair[1].Kind==CityBridgeKind.Truss,"industrial iron span");
        var lonely=new CityStreetGraph { Water=sea.IsWater, Survey=sea };
        lonely.Insert(a,new CityPoint(12,0),StreetClass.Street,3);
        Check(CityBridgeSurvey.Build(lonely,3).Count==0,"bridge missing the far bank");

        // The growth field can miss a channel that the bridge crew has
        // already measured. Both the map and yard baker use the latter.
        {
            var local=new CityGrowth(new CitySite{Terrain=new Coast{Left=260,Right=309},HalfExtent=220,Seed=49});
            var exact=new Coast{Left=-6,Right=6};
            local.Graph.Survey=exact;local.Graph.Water=exact.IsWater;
            var shore=new CityLayout();
            var shape=CityGeometry.Quad(new CityPoint(-10,0),new CityPoint(1,0),20,19).ToList();
            shore.Lots.Add(new CityLot{Outline=shape,Zone=CityZone.Park});
            var bay=CityMapRaster.Render(local,shore,256,64,true);
            Check(bay[4*(128*256+128)+3]==0 && bay[4*(128*256+94)+3]>225,
                "park or factory paving conceals the surveyed channel");
            foreach(var x in new[]{-25d,0d,26d})
            {
                var plaza=CityGeometry.Quad(new CityPoint(x,0),new CityPoint(1,0),7,12);
                Check(CityLayout.GroundOnBank(local,plaza)==(x!=0),"paving dry/river classification");
            }
            Check(!CityLayout.GroundOnBank(local,shape),"wet frontage was flagged as an all-dry parcel");
        }
        // A survey ray across a bay does not create demand on its
        // own. Both approaches need a street before a municipal sea
        // crossing can go ahead.
        {
            var gulf=new Coast {Left=0,Right=98,Sea=true};
            var z=new CityStreetGraph{Survey=gulf,Water=gulf.IsWater,PlanEra=5};
            z.Insert(new CityPoint(-28,-110),new CityPoint(-28,90),StreetClass.Arterial,3);
            var left=new CityPoint(0,0);
            var right=new CityPoint(98,9);
            bool TryLink()=>CityBridgeLandings.Connect(z,left,right,5,out _,out _);
            var before=z.Encode();
            Check(!TryLink() && z.Encode().SequenceEqual(before),"a blind bridge built itself across a strait");
            z.Insert(new CityPoint(121,-140),new CityPoint(121,107),StreetClass.Street,3);
            Check(TryLink(),"failed to join two served shores");
            var spans2=CityBridgeSurvey.Build(z,5);
            Check(spans2.Count==1 && spans2[0].WaterLength<99.7,"long diagonal instead of a short shore-normal span");
            var crossing=z.Edges[spans2[0].Edge];
            Check(z.Degree(crossing.A)==3 && z.Degree(crossing.B)==3,"detached landing or through stub");
            var after=z.Encode();
            Check(!TryLink() && z.Encode().SequenceEqual(after),"coincident second span");
        }
        // Actual city sheet: the river remains visible either side of the deck.
        var terrain=new Coast { Left=-9, Right=9 };
        var city=new CityGrowth(new CitySite { Terrain=terrain,HalfExtent=230,Seed=2044 });
        city.Graph.Insert(new CityPoint(-68,0),new CityPoint(68,0),StreetClass.Trunk,2);
        var layout=CityLayout.Build(city);
        Check(layout.Bridges.Count==1,"layout lacks bridge");
        var pixels=CityMapRaster.Render(city,layout,512,64,true);
        int Ink(double x,double y,int ch=3) => pixels[4*(256+(int)(4*x)+(256+(int)(4*y))*512)+ch];
        Check(Ink(0,0)>240 && Ink(0,14)==0 && Ink(0,-14)==0,"filled channel/vanished deck");
        int contrasts=0;
        for(int j=1;j<36;j++)
            if(Ink(0,j*.25)>170 && Math.Abs(Ink(0,j*.25,0)-Ink(-45,j*.25,0))>28)contrasts++;
        Check(contrasts>=3,"a yellow road without bridge casing");
        Console.WriteLine($"Bridge survey PASS: {tests} assertions, water {first.WaterLength:F2} m, marine {bridge.Length:F2} m, profile {bridge.Rise:F2} m, island {pair.Count} spans, map edges {contrasts}.");
    }
}
