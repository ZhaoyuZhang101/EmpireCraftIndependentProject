using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orbis;
using Orbis.Flat;

// Street-network city growth (docs/superpowers/specs/2026-12-02-city-street-growth-design.md).
// Synthetic site: a river south of the crossroads and a mountain to the north-east, five trunk roads.
// --city-growth [outDir] also writes one Google-Maps-style picture per era.
internal static class CityGrowthRegression
{
    sealed class Terrain : ICityTerrain
    {
        public static double RiverY(double x) => 1495 + 90 * Math.Sin(x / 380.0 - 3.16) + 40 * Math.Sin(x / 150.0 + 1);
        public bool IsWater(double x, double y) => Math.Abs(y - RiverY(x)) < 42;
        public bool IsSteep(double x, double y) { double dx = (x - 1950) / 330, dy = (y - 560) / 260; return dx * dx + dy * dy < 1; }
    }

    static readonly int[] Population = { 400, 1500, 16000, 60000, 160000, 420000 };

    static readonly List<string> failures = new List<string>();
    static void Check(bool ok, string label) { if (!ok) { failures.Add(label); Console.WriteLine("FAIL " + label); } }

    static CityGrowth NewCity(ulong seed, CityForm form = CityForm.Grid)
    {
        var site = new CitySite { Centre = new CityPoint(1200, 1200), Seed = seed, Form = form, HalfExtent = 3600, Terrain = new Terrain() };
        site.AddTrunks(-Math.PI / 2, Math.PI / 2, Math.PI, 0, Math.PI * .75);
        return new CityGrowth(site);
    }

    // Narrow, oblique headland with a widening landward end and a ridge. The size
    // of people and houses is fixed, so the perimeter and road plan have to yield.
    sealed class Headland : ICityTerrain
    {
        public bool IsWater(double x, double y) => x+.5*y > 320 || Math.Abs(y-.5*x) > 74 - .062*(x+.5*y);
        public bool IsSteep(double x, double y) => x+.5*y < -350;
    }
    // A port on a very small spit has no vacant hinterland. Street clearances and
    // houses are still measured in metres when the city advances into later ages.
    sealed class Harbour : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x*x/(112*112)+(y+.32*x)*(y+.32*x)/(85*85)>1;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    // Two converging streets cross a third a few centimetres apart.
    // NodeAt snaps the cuts to the same point, so the two split halves
    // must not create a second, zero-angle street on that common chord.
    static void CheckCoincidentSplits()
    {
        foreach(bool olderFirst in new[]{false,true})
        foreach(bool reverse in new[]{false,true})
        {
            var g=new CityStreetGraph();
            var origin=default(CityPoint);
            var a=new CityPoint(110,0);var b=new CityPoint(110,8);
            void Set(bool old)
            {
                g.Generation=old?1:4;
                var end=old?a:b;
                g.Insert(reverse?end:origin,reverse?origin:end,
                    old?StreetClass.Trunk:StreetClass.Arterial,(byte)(old?0:5));
            }
            Set(olderFirst);Set(!olderFirst);
            g.Generation=5;
            g.Insert(new CityPoint(.11,-48),new CityPoint(.11,49),StreetClass.Street,5);
            int head=g.FindNode(origin,.02),cut=g.FindNode(new CityPoint(.11,0),.02);
            var common=g.Nodes[head].Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive).ToList();
            Check(common.Count==1 && common[0].Era==0 && common[0].Class==StreetClass.Trunk &&
                common[0].Born==1 && g.Degree(cut)==5 && g.Connected(head,cut) &&
                g.Connected(cut,g.FindNode(a,.01)) && g.Connected(cut,g.FindNode(b,.01)),
                $"duplicate or lost frontage at a shared split, oldFirst={olderFirst} reverse={reverse}");
            var bytes=g.Encode();
            Check(bytes.SequenceEqual(CityStreetGraph.Decode(bytes).Encode()),"shared split V1 replay");
        }
    }

    sealed class StreetHolding : ICityGroundLimits, ICityDistrict
    {
        internal string obstacle;
        public bool Contains(double x,double y)=>ContainsDisc(x,y,0);
        public bool ContainsDisc(double x,double y,double radius)=>
            Math.Max(Math.Abs(x),Math.Abs(y))+radius<500 &&
            (obstacle!="border" || Math.Abs(x-216)>radius+1 || y-radius>=88);
        public double RadiusAt(int era)=>460;
        public bool IsWater(double x,double y)=>Math.Abs(x-216)<2 && y>94 &&
            (obstacle=="coast" || obstacle=="water" && y<98);
        public bool IsSteep(double x,double y)=>obstacle=="slope" && Math.Abs(x-216)<2 && y>82 && y<86;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }

    // Two addressed streets from consecutive surveys end forty metres apart.
    // A short public link must preserve both original termini and shoulders.
    static void CheckFrontageGaps()
    {
        foreach(string mode in new[]{"clear","local","short","field","yard","rail","water","coast","slope",
            "border","reserved","detached","early","bridge","station","outlet","legacy","remote"})
        {
            var ground=new StreetHolding();
            var site=new CitySite {Terrain=ground,District=ground,Seed=45,HalfExtent=540};
            var city=new CityGrowth(site) {Era=mode=="early"?4:5};
            var g=city.Graph;
            var layout=new CityLayout();
            var p=new CityPoint(196,90);
            var q=new CityPoint(mode=="remote"?265:236,90);
            // Keep the coastal feeder beyond the independent 128 m rule
            // for retiring or narrowing a dead-end shoreline driveway.
            var start=p-new CityPoint(mode=="coast"?145:57,0);
            var finish=q+new CityPoint(57,0);
            double bottom=mode=="short"?68:-148;
            var kind=mode=="local"?StreetClass.Street:StreetClass.Arterial;
            int first=g.Insert(start,p,kind,(byte)(mode=="legacy"?1:mode=="local"?4:5)).Single();
            g.Insert(q,finish,StreetClass.Street,4);
            g.Insert(start,new CityPoint(start.X,bottom),StreetClass.Street,4);
            g.Insert(finish,new CityPoint(finish.X,bottom),StreetClass.Street,4);
            if(mode!="detached")g.Insert(new CityPoint(start.X,bottom),new CityPoint(finish.X,bottom),StreetClass.Street,4);
            foreach(var at in new[]{p+new CityPoint(-20,17),q+new CityPoint(20,17)})
            {
                var roof=CityGeometry.Quad(at,new CityPoint(1,0),4,4);
                var lot=new CityLot {Outline=new List<CityPoint>(roof),Zone=CityZone.Grid};
                lot.Buildings.Add(new CityBuilding {Centre=at,Axis=new CityPoint(1,0),Width=8,Depth=8,Footprint=roof});
                layout.Lots.Add(lot);
            }
            if(mode is "field" or "yard")
                layout.Lots.Add(new CityLot {Zone=mode=="field"?CityZone.Field:CityZone.Grid,
                    Outline=new List<CityPoint>(CityGeometry.Quad(new CityPoint(216,99),new CityPoint(1,0),5,4))});
            if(mode=="rail")g.Insert(new CityPoint(216,63),new CityPoint(216,116),StreetClass.Rail,4);
            if(mode=="bridge")g.Edges[first].Bridge=true;
            if(mode=="station")city.Station=new CityPoint(216,117);
            if(mode=="outlet")site.Trunks.Add(new[]{start,p});
            if(mode=="reserved")site.ReserveRightOfWay(new CityPoint(216,42),new CityPoint(216,130),3);
            ground.obstacle=mode;
            int a=g.FindNode(p,.01),b=g.FindNode(q,.01);
            var original=g.Encode();
            int nodes=g.Nodes.Count,edges=g.Edges.Count;
            layout.FinishApproaches(city);
            bool link=mode is "clear" or "local";
            if(g.Connected(a,b)!=link || g.Nodes.Count!=nodes || g.Edges.Count!=edges+(link?1:0) ||
               link && (g.Edges[edges].Class!=StreetClass.Street || g.Edges[edges].Era!=5 || g.Edges[edges].Bridge) ||
               !link && !original.SequenceEqual(g.Encode()))
                throw new Exception($"Street infill {mode}: connected={g.Connected(a,b)} edges={edges}->{g.Edges.Count} first={g.Edges[first].Class}");
            var written=g.Encode();
            if(layout.FinishApproaches(city)!=0 || !written.SequenceEqual(g.Encode()) ||
                !written.SequenceEqual(CityStreetGraph.Decode(written).Encode()))
                throw new Exception("Street infill changed on reopen "+mode);
        }
        Console.WriteLine("PASS occupied street gaps, road and rail clearances, repeat survey and replay");
    }

    static void CheckEdgeWindows()
    {
        var g=new CityStreetGraph();
        for(int i=-5;i<=5;i++)
        {
            double a=i*64;
            g.Insert(new CityPoint(-320,a),new CityPoint(320,a),StreetClass.Street,4);
        }
        g.Insert(new CityPoint(-160,-320),new CityPoint(160,320),StreetClass.Arterial,4);
        g.Insert(new CityPoint(0,-320),new CityPoint(0,320),StreetClass.Trunk,4);
        g.Kill(e=>e.Id%7==5);
        var bytes=g.Encode();
        var restored=CityStreetGraph.Decode(bytes);
        int Bin(double x)=>(int)Math.Floor(x/CityStreetGraph.Cell);
        foreach(var graph in new[]{g,restored})
        {
            // Reference order: increasing bins, insertion order within each,
            // first occurrence of every living piece. Include exact seams.
            foreach(double x in new[]{-320d,-256,-64.01,-64,0,64,207})
            foreach(double y in new[]{-256d,-64,0,64,192})
            foreach(double pad in new[]{0d,1,64})
            {
                var a=new CityPoint(x,y);
                var b=new CityPoint(-y,x);
                var expected=new List<int>();
                for(int i=Bin(Math.Min(a.X,b.X)-pad);i<=Bin(Math.Max(a.X,b.X)+pad);i++)
                for(int j=Bin(Math.Min(a.Y,b.Y)-pad);j<=Bin(Math.Max(a.Y,b.Y)+pad);j++)
                foreach(var edge in graph.Edges)
                {
                    if(!edge.Alive)continue;
                    var u=graph.PA(edge);var v=graph.PB(edge);
                    if(i<Bin(Math.Min(u.X,v.X)) || i>Bin(Math.Max(u.X,v.X)) ||
                       j<Bin(Math.Min(u.Y,v.Y)) || j>Bin(Math.Max(u.Y,v.Y)))continue;
                    if(!expected.Contains(edge.Id))expected.Add(edge.Id);
                }
                Check(graph.EdgesNear(a,b,pad).SequenceEqual(expected),"edge window order at "+x+","+y);
                // A caller can look for the opposite bank while iterating a
                // crossing. The inner query must not advance the outer one.
                int index=0;
                foreach(int id in graph.Nearby(a,b,pad))
                {
                    if(index==0)
                    {
                        int nested=0;
                        foreach(int other in graph.Nearby(b,a,pad))Check(expected[nested++]==other,"nested road order");
                        Check(nested==expected.Count,"nested road count");
                    }
                    Check(expected[index++]==id,"growth road order");
                }
                Check(index==expected.Count,"growth road count");
            }
        }
        long begin=GC.GetAllocatedBytesForCurrentThread();
        int hits=0;
        for(int i=0;i<256;i++)foreach(int id in g.EdgesNear(default,default,512))hits++;
        long allocated=GC.GetAllocatedBytesForCurrentThread()-begin;
        Check(hits==256*g.Edges.Count(e=>e.Alive) && allocated<512*256,
            "edge lookup allocates per edge: "+allocated+" bytes for "+hits+" results");
        Check(restored.Encode().SequenceEqual(bytes),"window query changed serialized graph");
        begin=GC.GetAllocatedBytesForCurrentThread();
        int visits=0;
        for(int i=0;i<256;i++)foreach(int id in g.Nearby(default,default,512))visits++;
        long scratch=GC.GetAllocatedBytesForCurrentThread()-begin;
        Check(visits==hits && scratch==0,$"growth lookup {visits}/{hits} results, allocated {scratch} bytes");
        Console.WriteLine($"Street index 210 ordered windows, {hits} edge visits, {allocated} bytes, growth scans {scratch} bytes");
    }

    static void CheckRepeatedStamps()
    {
        var field=new CityField(default,90,10,new Terrain());
        var a=new CityPoint(-85,-15);var b=new CityPoint(75,35);
        field.StampSegment(CityField.Urban,a,b,40);
        field.StampSegment(CityField.Urban|CityField.Grid,a,b,45);
        field.Clear(CityField.Urban);
        field.StampSegment(CityField.Urban,a,b,40);
        for(int i=0;i<field.Flags.Length;i++)
        {
            double d=CityGeometry.SegmentDistance(field.CentreOf(i),a,b,out _);
            int expected=(d<=45?CityField.Grid:0)|(d<=40?CityField.Urban:0);
            Check(field.Flags[i]==expected,"repeated or combined street mask at "+i);
        }
    }

    static void CheckArterialSpacing()
    {
        CityPoint P(double x,double y=0)=>new CityPoint(x,y);
        CityStreetGraph Avenue()
        {
            var g=new CityStreetGraph();
            g.Insert(P(-180),P(180),StreetClass.Arterial,4);
            g.Insert(P(0),P(0,-90),StreetClass.Street,4);
            return g;
        }
        int Road(CityStreetGraph g,CityPoint p)=>g.Edges.First(e=>e.Alive && e.Class==StreetClass.Arterial &&
            CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _) < .001).Id;
        int tests=0;
        void Try(CityStreetGraph g,CityPoint a,int node,int host,CityPoint b,bool allowed,string label,
            StreetClass cls=StreetClass.Lane,byte era=4)
        {
            var before=g.Encode();
            int end=g.Grow(a,node,host,b-a,(b-a).Length,cls,era,out _);
            Check((end>=0)==allowed,label+" accepted="+(end>=0));
            if(!allowed)Check(before.SequenceEqual(g.Encode()),label+" split a rejected road");
            tests++;
        }
        foreach(double x in new[]{-52d,-51.99,51.99,52})
        {
            var g=Avenue();var a=P(x);
            Try(g,a,-1,Road(g,a),P(x,64),Math.Abs(x)>=52,"arterial takeoff "+x);
            g=Avenue();
            var origin=P(x,65);
            g.Insert(P(x-80,65),P(x+80,65),StreetClass.Street,4);
            Try(g,origin,-1,g.Edges.Last().Id,a,Math.Abs(x)>=52,"arterial landing "+x);
        }
        foreach(double x in new[]{49d,55})
        {
            var g=Avenue();int original=Road(g,P(x));
            int sample=g.Split(original,P(x));
            Try(g,P(x),sample,-1,P(x,70),x>=52,"sampled arterial takeoff "+x);
            g=Avenue();g.Split(Road(g,P(x)),P(x));
            double probe=x==49?54:50;
            g.Insert(P(probe,65),P(probe,120),StreetClass.Street,4);
            Try(g,P(probe,65),g.FindNode(P(probe,65),.1),-1,P(probe),x>=52,
                "eight metre snap uses final station "+x);
        }
        {
            var g=Avenue();
            int original=Road(g,P(40));g.Split(original,P(95));
            Try(g,P(40),-1,original,P(40,70),false,"stale arterial seed");
            Try(g,P(0),g.FindNode(P(0),.1),-1,P(0,70),false,"existing arterial T");
            Try(g,P(35),-1,original,P(35,75),true,"ordinary street",StreetClass.Street);
        }
        {
            var g=Avenue();
            Try(g,P(40),-1,Road(g,P(40)),P(40,70),true,"retained ancient lane",era:2);
            g=Avenue();g.Split(Road(g,P(43)),P(43));
            g.Insert(P(48,80),P(48,120),StreetClass.Street,4);
            Try(g,P(48,80),g.FindNode(P(48,80),.1),-1,P(48,22),false,"explicit nearest-node snap");
        }
        {
            var g=new CityStreetGraph();
            g.Insert(P(-90),P(30),StreetClass.Arterial,4);
            g.Insert(P(0),P(0,-85),StreetClass.Street,4);
            g.Insert(P(30),P(30,120),StreetClass.Arterial,4);
            Try(g,P(30,22),-1,Road(g,P(30,22)),P(100,22),true,"chainage through a bend");
            g=Avenue();g.Split(Road(g,P(30)),P(30));
            Try(g,P(49),-1,Road(g,P(49)),P(49,70),false,"junction beyond degree-two sample");
        }
        Console.WriteLine($"Arterial lane approaches checked {tests} cases, including snapped and split endpoints");
    }

    static void CheckCollectors()
    {
        CityPoint P(double x,double y)=>new CityPoint(x,y);
        int cases=0;
        void Survey(double metres,double[] lanes,int expected,string label,Action<CityGrowth> alter=null)
        {
            var city=new CityGrowth(new CitySite { Terrain=new Terrain(), HalfExtent=450 }){Era=4};
            var g=city.Graph;
            city.Core=new List<CityPoint>{P(-320,-300),P(320,-300),P(320,metres),P(-320,metres)};
            city.Walls.Add(new CityWall {RingStreet=city.Core,Era=2,Demolished=true});
            g.InsertPolyline(city.Core,StreetClass.Arterial,2,true);
            g.Insert(P(-230,0),P(230,0),StreetClass.Street,1);
            g.Insert(P(-220,80),P(220,80),StreetClass.Street,2);
            foreach(double x in lanes)g.Insert(P(x,0),P(x,metres),StreetClass.Lane,2);
            alter?.Invoke(city);
            var bytes=g.Encode();
            var old=CityStreetGraph.Decode(bytes);
            int count=city.PromoteCollectors();
            Check(count==expected,label+" old streets promoted "+count+" expected "+expected);
            Check(g.Nodes.Count==old.Nodes.Count && g.Edges.Count==old.Edges.Count,label+" changed geometry");
            int widened=0;
            foreach(var e in g.Edges)
            {
                var before=old.Edges[e.Id];
                if(before.Class==e.Class)continue;
                Check(e.Alive && !e.Bridge && before.Class==StreetClass.Lane && e.Class==StreetClass.Street,
                    label+" invalid promotion");
                before.Class=e.Class;
                widened++;
            }
            Check(widened==2*expected && g.Encode().SequenceEqual(old.Encode()),label+" incomplete route or rewritten trace");
            cases++;
        }
        Survey(139.99,new[]{0d},0,"short lane");
        Survey(140,new[]{0d},1,"threshold inclusive");
        Survey(180,new[]{0d,-57.5,57.5},2,"keep an available pair");
        foreach(double spacing in new[]{94.99,95,115,135})
            Survey(180,new[]{-spacing*.5,spacing*.5},spacing<95?1:2,"ring stationing "+spacing);
        Survey(170,new[]{0d},0,"gate reservation",c=>
            (c.Graph.Reserves=new CityParcelIndex()).Add(CityGeometry.Quad(P(4.8,62),P(1,0),1,3)));
        Survey(170,new[]{0d},0,"bridge",c=>c.Graph.Edges.Last(e=>e.Alive&&e.Class==StreetClass.Lane).Bridge=true);
        Survey(170,new[]{0d},0,"missing ring landing",c=>c.Graph.Kill(e=>e.Class==StreetClass.Arterial));
        Survey(170,new[]{0d},0,"empty end at the centre",c=>c.Graph.Kill(e=>e.Era==1));
        Survey(170,new[]{0d},0,"broken lane",c=>c.Graph.Kill(e=>e.Class==StreetClass.Lane &&
            Math.Min(c.Graph.PA(e).Y,c.Graph.PB(e).Y)<10));
        Survey(170,new[]{0d},0,"new lane",c=>c.Graph.Edges.Last(e=>e.Alive&&e.Class==StreetClass.Lane).Era=4);
        Survey(170,new[]{180d},0,"no market or station");
        Survey(170,new[]{180d},1,"passenger crossing",c=>
            c.Graph.PassengerTerminal=new CityRailTerminal(P(180,0),P(1,0),27,false));
        Survey(170,new[]{180d},0,"unconnected station",c=>
            c.Graph.PassengerTerminal=new CityRailTerminal(P(185,10),P(1,0),27,false));
        Console.WriteLine($"Old market and station lanes checked {cases} promotion, spacing and preservation cases");
    }

    static void CheckPavingClearance()
    {
        var g=new CityStreetGraph();
        var x=new CityPoint(1,0);
        var parcels=new CityParcelIndex();
        var centre=new CityPoint(-61,75);
        var u=CityPoint.FromAngle(.61);
        var house=CityGeometry.Quad(centre,u,12.3,5.8);
        parcels.Add(house);
        for(int step=0;step<2000;step++)
        {
            var a=centre+CityPoint.FromAngle(step*.351,24);
            var b=centre+CityPoint.FromAngle(step*.152,20);
            double radius=.2+(step%20)*.25;
            bool hit=CityGeometry.TouchesParcel(a,b,radius,house);
            Check(parcels.Blocked(a,b,radius)==hit,"regional parcel sweep disagrees with surveyed edge "+step);
            var root=centre+CityPoint.FromAngle(step*.277,(step%97)*.22);
            double width=step%11==0 ? 0 : radius*.18;
            Check(parcels.Blocked(root,root,width)==CityGeometry.TouchesParcel(root,root,width,house),
                "vegetation exclusion changed at "+step);
        }
        // Keep the old ordered search as the reference. Use roofs spanning
        // multiple bins, clipped off-grid endpoints and approaches in both
        // directions, including exact cell corners and empty diagonal gaps.
        var town=new CityParcelIndex();
        for(int i=0;i<320;i++)
        {
            var pivot=CityPoint.FromAngle(i*2.399963,50+(i*53)%640);
            town.Add(CityGeometry.Quad(pivot,CityPoint.FromAngle(i*.73),i%25==0?52:6,8));
        }
        int hits=0,queries=0;
        for(int i=0;i<2048;i++)
        {
            var a=CityPoint.FromAngle(i*.413,190+i%917);
            var b=CityPoint.FromAngle(i*.566,70+(i*47)%3211);
            if(i%4==0)a=new CityPoint(36*(i%43-21),36*((i*11)%43-21));
            if(i%5==0)b=new CityPoint(-a.Y,-a.X);
            if(i%7==0)b=a+x*190;
            if(i%11==0)b=a;
            double radius=i%3==0?0:i%13==0?38:.25*(1+i%25);
            for(int j=0;j<2;j++)
            {
                var roof=town.FirstHit(a,b,radius);
                bool blocked=town.BlocksApproach(a,b,radius);
                Check(blocked==(roof!=null) && ReferenceEquals(roof,town.FirstHit(a,b,radius)),
                    "district approach changed parcel result "+i+"/"+j);
                if(blocked)hits++;
                queries++;
                (a,b)=(b,a);
            }
        }
        Check(hits>0 && hits<queries,"district approach lacks a positive or negative control");
        Console.WriteLine($"District approach clearance {queries} ordered comparisons, {hits} hits");
        // The first witness follows bin order, even on the return journey.
        // Skipping that entire roof must expose the next witness when the
        // first spans several adjacent bins.
        for(int sign=-1;sign<=1;sign+=2)
        {
            var diag=new CityPoint(1,sign).Normalized;
            var span=new CityParcelIndex();
            var west=CityGeometry.Quad(diag*(-91),diag,53,2);
            var east=CityGeometry.Quad(diag*87,diag,18,2);
            span.Add(CityGeometry.Quad(diag.Perp*20,diag,12,2));
            span.Add(east);
            span.Add(west);
            foreach(int from in new[]{-1,1})
            {
                var a=diag*(from*240);
                var b=a*(-1);
                Check(ReferenceEquals(span.FirstHit(a,b,.92),west) &&
                      ReferenceEquals(span.FirstHitExcept(a,b,.92,west),east),"diagonal changed first parcel");
                foreach(double y in new[]{2.919999,2.920001})
                {
                    var delta=diag.Perp*y;
                    Check(span.Blocked(a+delta,b+delta,.92)==(y<2.92) &&
                          span.BlocksApproach(a+delta,b+delta,.92)==(y<2.92),"diagonal verge clearance");
                }
            }
        }
        Check(parcels.Blocked(centre,centre,0),"parcel point at house");
        Check(!parcels.Blocked(centre+u*14,centre+u*22,1.5),"unrelated parcel in same cell");
        foreach(var cls in new[]{StreetClass.Street,StreetClass.Lane,StreetClass.Rail,StreetClass.Trunk})
        {
            g=new CityStreetGraph();
            g.Insert(new CityPoint(-20,0),new CityPoint(0,0),cls,5);
            double h=g.PavedHalfWidth(cls);
            Check(CityLayout.OnRoad(g,CityGeometry.Quad(new CityPoint(h+1.92,0),x,2,10)),cls+" cap through a long facade");
            Check(CityLayout.OnRoad(g,CityGeometry.Quad(new CityPoint(-11,h+1.92),x,4,2)),cls+" clips eaves parallel to the road");
            Check(!CityLayout.OnRoad(g,CityGeometry.Quad(new CityPoint(-11,h+3),x,4,2)),cls+" lost an unrelated lot");
        }
    }

    static void CheckPioneerBlocks()
    {
        var kinds = new[]{CityBuildingKind.House,CityBuildingKind.Granary,CityBuildingKind.House,CityBuildingKind.Workshop,
            CityBuildingKind.Hall,CityBuildingKind.Market,CityBuildingKind.House,CityBuildingKind.Watchtower};
        foreach (var form in new[]{CityForm.Grid,CityForm.Organic,CityForm.Radial})
        foreach (bool shore in new[]{false,true})
        {
            var site=new CitySite { Seed=42, Form=form, HalfExtent=650, Terrain=shore ? new Harbour() : new Terrain() };
            site.AddTrunks(.34,2.4,4.24);
            CityBuilding[] old=Array.Empty<CityBuilding>();
            // A neighbouring crew may run out of timber while a later order is
            // already active. A reserved site is not a free house or new road.
            var gap=Enumerable.Range(0,35).Select(i=>new CityContract(i<8?kinds[i]:
                i==32?CityBuildingKind.Market:CityBuildingKind.House,0,i==32 || i==34)).ToArray();
            var pending=new CityConstructionBook(gap,1600,1);
            var district=CityGrowth.FromContracts(site,pending,2);
            Check(pending.Count==33 && pending.Finished==33 && pending.Active==0 && pending.ParcelCount==34 &&
                district.Frontages.Count==33 && !district.Frontages.Any(b=>b.FrontageSlot==32),"unpaid building materialized");
            var neighbour=district.Frontages.Single(b=>b.FrontageSlot==33);
            gap[32]=new CityContract(CityBuildingKind.Market,1);
            var market=new CityConstructionBook(gap,1600,1);
            var filled=CityGrowth.FromContracts(site,market,2);
            var standing=filled.Frontages.Single(b=>b.FrontageSlot==33);
            Check(market.Count==34 && market.Active==1 && pending.Signature!=market.Signature &&
                standing.Centre.Equals(neighbour.Centre) && standing.Axis.Equals(neighbour.Axis) &&
                filled.Frontages.Single(b=>b.FrontageSlot==32).Construction==1,
                "an earlier contract displaced a later roof");
            foreach(var count in new[]{1,2,3,4,6,7,8,18,34,72})
            {
                var ledger=new CityContract[count];
                for(int i=0;i<count;i++)
                    ledger[i]=new CityContract(i<kinds.Length?kinds[i]:CityBuildingKind.House,
                        i==count-1 && count==2 ? 2 : 0);
                var book=new CityConstructionBook(ledger,180, count>=8 ? 1 : 0);
                var city=CityGrowth.FromContracts(site,book,2);
                var layout=CityLayout.Build(city,null,new[]{new CityFacility(CityBuildingKind.Academy)});
                var bodies=layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                var paid=bodies.Where(b=>b.ContractIndex>=0).OrderBy(b=>b.ContractIndex).ToArray();
                string t=$"{form}, shore={shore}, paid={count}";
                Check(city.Population==180 && city.Stockade==null && city.Hamlets.Count==0,t+": generated speculative town");
                Check(paid.Length==count && bodies.Length==count+1,t+": lost paid works or duplicated a facility, found "+paid.Length+"/"+bodies.Length);
                for(int i=0;i<paid.Length;i++)
                {
                    var b=paid[i];
                    Check(b.Kind==ledger[i].Kind && b.Construction==ledger[i].Construction,t+": changed commission");
                    Check(CityLayout.OnLand(city,b.Centre,b.Footprint) && !CityLayout.OnRoad(city.Graph,b.Footprint) &&
                        !CityLayout.OnWall(city,b.Footprint),t+": invalid frontage "+i);
                    for(int j=0;j<i;j++) Check(!CityGeometry.ConvexOverlap(b.Footprint,paid[j].Footprint),t+": overlap");
                    if(i<old.Length) Check(b.Centre.Equals(old[i].Centre) && b.Axis.Equals(old[i].Axis),t+": house moved "+i);
                }
                if(count==1) Check(city.Graph.Edges.Count(e=>e.Alive)<=3 && city.Walls.Count==0,t+": prebuilt streets");
                if(count>=6) Check(city.Graph.Edges.Count(e=>e.Alive)>=6 && layout.Blocks.Count>0,t+": no connected street block");
                if(!shore && count>=8) Check(city.Walls.Count==1 && city.Walls[0].Gates.Count>=3,t+": missing completed defences");
                var g=city.Graph;
                var seen=new HashSet<int>{g.FindNode(site.Centre,.1)};
                var next=new Queue<int>(seen);
                while(next.Count>0)
                {
                    int n=next.Dequeue();
                    foreach(int index in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[index]; if(!e.Alive) continue;
                        int other=e.A==n?e.B:e.A;
                        if(seen.Add(other)) next.Enqueue(other);
                    }
                }
                Check(g.Edges.All(e=>!e.Alive || seen.Contains(e.A)&&seen.Contains(e.B)),t+": isolated street");
                if(count==7 || count==72)
                {
                    var again=CityGrowth.FromContracts(site,book,2);
                    Check(g.Encode().SequenceEqual(again.Graph.Encode()),t+": reload moved roads");
                    Check(CityMapRaster.Extent(city)<400,t+": hidden trunks stretched the regional map");
                    Console.WriteLine($"paid {t}: {layout.Blocks.Count} blocks, {g.Edges.Count(e=>e.Alive)} visible streets, {city.Walls.Count} walls");
                }
                old=paid;
            }
        }
    }

    static void CheckRoadCanopy()
    {
        const int width=2048;
        const double angle=Math.PI*2/width;
        var cover=new CityRoadCover(width);
        foreach(double lat in new[]{0,1.15,-1.45})
        {
            double dl=angle*.08/Math.Cos(lat);
            var a=new Orbis.Planet.PlanetLocation(Math.PI-dl,lat);
            var b=new Orbis.Planet.PlanetLocation(-Math.PI+dl,lat);
            var middle=new Orbis.Planet.PlanetLocation(Math.PI,lat);
            var fringe=new Orbis.Planet.PlanetLocation(-Math.PI,lat+angle*.076);
            var r1=new object();var r2=new object();
            cover.Change(r1,8,a,b,.053f,true);
            Check(cover.Covers(a,0) && cover.Covers(b,0) && cover.Covers(middle,0),"date-line road missing");
            Check(!cover.Covers(fringe,0) && cover.Covers(fringe,.03f),"crown reach or road width inaccurate");
            cover.Change(r2,8,a,b,.053f,true);
            cover.Change(r1,8,a,b,.053f,false);
            Check(cover.Covers(middle,0),"overlapping route lost clearance");
            cover.Change(r2,8,a,b,.053f,false);
            Check(!cover.Covers(middle,.08f) && cover.CellCount==0,"discarded road still hiding woodland");
            var lots=new CityParcelIndex();
            var streets=new CityParcelIndex();
            lots.Add(CityGeometry.Quad(new CityPoint(0,0),new CityPoint(1,0),6,4));
            streets.Add(CityGeometry.Quad(new CityPoint(-14,0),new CityPoint(0,1),25,2.5));
            var left=new Orbis.Planet.PlanetLocation(Math.PI-.14*angle/Math.Cos(lat),lat);
            cover.AddDistrict(r1,middle,.01*angle,lots,streets);
            Check(cover.Covers(middle,0) && cover.Covers(left,0),"missing roof or side street clearance");
            Check(!cover.Covers(fringe,0) && cover.Covers(fringe,.04),"open garden or canopy margin lost");
            cover.RemoveDistrict(r1);
            Check(!cover.Covers(middle,.08),"hidden city erases natural trees");
        }
    }

    static void VerifyHarbour()
    {
        var site=new CitySite { Terrain=new Harbour(), Seed=777, Form=CityForm.Organic, HalfExtent=810, FoundingScale=2.5 };
        site.AddTrunks(.3,1.8,3.55,4.7);
        var city=new CityGrowth(site);
        for(int era=0;era<=5;era++)
        {
            city.Grow(era,era==0?550:era==1?1000:era==2?6000:era==3?15000:era==4?32000:62000);
            var layout=CityLayout.Build(city);
            var b=layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            double coverage=b.Sum(x=>x.Width*x.Depth);
            var terrain=(ICityGroundLimits)site.Terrain;
            int lost=0;
            foreach(var e in city.Graph.Edges.Where(e=>e.Alive))
            {
                var a=city.Graph.PA(e);var z=city.Graph.PB(e);
                int steps=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,z)/1.5));
                for(int k=0;k<=steps;k++)
                {
                    var c=CityPoint.Lerp(a,z,(double)k/steps);
                    if(terrain.StopRoad(c.X,c.Y)){ lost++;break; }
                }
            }
            Check(lost==0,$"harbour {era}: {lost} streets over sea");
            Check(!city.Station.HasValue || !terrain.StopRoad(city.Station.Value.X,city.Station.Value.Y), $"harbour {era}: no station at sea");
            if(era>=4)
            {
                // A road map is narrower than the full kerb-to-kerb pavement. Check
                // actual ink over water, including the floating station and end caps.
                int size=480; double half=240;
                var img=CityMapRaster.Render(city,layout,size,half,true);
                int stray=0;
                for(int j=0;j<size;j++)for(int i=0;i<size;i++)
                {
                    int addr=4*(j*size+i);
                    if(img[addr+3]>128 && terrain.StopRoad(i+.5-half,j+.5-half))stray++;
                }
                Console.WriteLine($"harbour {era} wet ground strokes={stray}, invalid spans={lost}");
                Check(stray==0,$"harbour {era} painted {stray} marine pixels");
            }
            var gardens=CityStreetYards.Survey(city,layout,new CityPoint(0,0),310);
            var inner=CityStreetYards.Survey(city,layout,new CityPoint(9,-7),50);
            int pierced=0;
            foreach (var spot in gardens)
            {
                var q=CityGeometry.Quad(spot.Centre,spot.Axis,spot.Radius,spot.Radius);
                if(!CityLayout.OnLand(city,spot.Centre,q) || CityLayout.OnWall(city,q) ||
                    CityLayout.OnRoad(city.Graph,q) || b.Any(h=>CityGeometry.ConvexOverlap(h.Footprint,q)))pierced++;
            }
            Check(pierced==0,$"harbour {era} misplaced {pierced} yard details");
            Check(inner.All(s=>gardens.Any(p=>p.Centre.Equals(s.Centre) && p.Kind==s.Kind)),"garden moved when panning");
            Check(gardens.Count>18 && gardens.Any(p=>p.Kind==CityYardKind.Tree), $"harbour {era}: no shaded courtyard");
            Console.WriteLine($"yards {era}: {gardens.Count} objects, {gardens.Count(s=>s.Kind==CityYardKind.Tree)} trees, {pierced} invasions");
            foreach (var edge in city.Graph.Edges.Where(e=>e.Alive))
            {
                var mid=CityPoint.Lerp(city.Graph.PA(edge),city.Graph.PB(edge),.5);
                Check(city.Graph.InPaving(mid,.45),$"tree in {edge.Class} median");
                var side=(city.Graph.PB(edge)-city.Graph.PA(edge)).Normalized.Perp;
                var kerb=mid+side*(city.Graph.PavedHalfWidth(edge.Class)+.3);
                Check(city.Graph.InPaving(kerb,.45),$"trunk pierces {edge.Class} kerb");
            }
            Check(!city.Graph.InPaving(new CityPoint(235,-311),.8),"distant canopy cleared");
            int clashes=0, invalid=0;
            for(int i=0;i<b.Length;i++)
            {
                var block=b[i];
                if(!CityLayout.OnLand(city,block.Centre,block.Footprint) || CityLayout.OnWall(city,block.Footprint)
                    || CityLayout.OnRoad(city.Graph,block.Footprint))invalid++;
                for(int j=0;j<i;j++)if(CityGeometry.ConvexOverlap(block.Footprint,b[j].Footprint))clashes++;
            }
            Console.WriteLine($"harbour era {era}: buildings={b.Length} footprint={coverage:F0} m2, conflicts={clashes}, invalid={invalid}");
            Check(clashes==0 && invalid==0,$"harbour era {era} collision");
            Check(era<2 || (b.Length>=90 && coverage>6150),$"harbour {era} lost its buildings over the age transition");
            Check(b.All(x=>x.Kind!=CityBuildingKind.House || (x.Width>=5 && x.Depth>=5)),"people must still fit inside narrow houses");
        }
    }

    static void VerifyHeadland()
    {
        foreach (var form in new[]{CityForm.Grid, CityForm.Organic, CityForm.Radial})
        {
            var terrain = new Headland();
            var site = new CitySite { Terrain=terrain, Form=form, Seed=443, HalfExtent=1000 };
            site.AddTrunks(.48, 1.7, 3.6, 4.8);
            var city=new CityGrowth(site);
            foreach(int era in new[]{0,2,3})
            {
                city.Grow(era,era==0?600:era==2?4300:9300);
                var wall=city.Walls.Last(w=>!w.Demolished);
                bool Dry(CityPoint p) => !terrain.IsWater(p.X,p.Y) && !terrain.IsSteep(p.X,p.Y);
                var p=wall.Outline;
                int wet=0;
                for (int i=0;i<p.Count;i++)
                    for(int j=0;j<20;j++)
                        if (!Dry(CityPoint.Lerp(p[i],p[(i+1)%p.Count],j*.05))) wet++;
                var b=CityLayout.Build(city).Lots.SelectMany(l=>l.Buildings).ToArray();
                int flooded=b.Count(x=>!Dry(x.Centre)||x.Footprint.Any(f=>!Dry(f)));
                double length=p.Max(q=>q.X+q.Y*.5)-p.Min(q=>q.X+q.Y*.5);
                double width=p.Max(q=>q.Y-q.X*.5)-p.Min(q=>q.Y-q.X*.5);
                Console.WriteLine($"headland {form} era {era}: aspect={length/width:F2} wall invalid={wet} lots={b.Length} invalid={flooded}");
                Check(wet==0 && flooded==0,$"headland {form} {era}: invaded water or ridge");
                Check(era==0 || length>width*2.5,$"headland {form} {era}: did not follow the headland");
                Check(b.Length>=10 && wall.Gates.Count>0,$"headland {form} {era}: empty city or no gate");
            }
        }
    }

    // Thin inlets between dry samples and an occupied border close to the
    // seat once caused the fallback circle to cross most of a neighbouring town.
    sealed class Delta : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>Math.Abs(y+44+Math.Sin(x/16)*8)<2.3 || x < -93 + Math.Sin(y/9)*8;
        public bool IsSteep(double x,double y)=>y>84-.17*x || x>120;
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || x< -93 + Math.Sin(y/9)*8;
    }

    static void VerifySeats()
    {
        foreach(var form in new[]{CityForm.Grid,CityForm.Radial,CityForm.Organic})
        foreach(bool capital in new[]{true,false})
        {
            var t = new Delta();
            var site = new CitySite { Form=form, Seed=716, HalfExtent=810, Terrain=t, IsCapital=capital, FoundingScale=capital?2.5:1 };
            site.AddTrunks(0,1.4,2.9,4.1);
            var city=new CityGrowth(site);
            city.Grow(2,3214);
            var ring=CityStreetWallPlan.Build(city).First(r=>r.Rank==0);
            int bad=0;
            foreach(var s in ring.Spans)
            {
                for(int step=0;step<=12;step++)
                {
                    var q=CityPoint.Lerp(s.A,s.B,step/12.0);
                    if (t.IsWater(q.X,q.Y) || t.IsSteep(q.X,q.Y)) bad++;
                }
                if (CityStreetWallPlan.HasDryApproach(s,t))
                    Check(CityStreetWallPlan.HasDryApproach(ring.HitSpan(s.Section),t),"missed a walkable wall sector");
            }
            var b=CityLayout.Build(city).Lots.SelectMany(l=>l.Buildings).ToArray();
            var seats=b.Where(v=>v.Kind==CityBuildingKind.Palace).ToArray();
            string id=$"delta {form} capital={capital}";
            Console.WriteLine($"{id} wet/blocked={bad}, houses={b.Length}, royal residences={seats.Length}");
            Check(bad==0,id+" returned to a wet circular plan");
            Check(b.Length>=28,id+" too few inhabited lots");
            Check(seats.Length==(capital?1:0),id+" incorrect number of royal residences");
            foreach(var v in seats)
                Check(CityLayout.OnLand(city,v.Centre,v.Footprint) && !CityLayout.OnRoad(city.Graph,v.Footprint) &&
                    !CityLayout.OnWall(city,v.Footprint),id+" unusable palace");
        }
    }

    static void VerifyStreetWalls()
    {
        int gates=0, walls=0, spans=0;
        foreach (var form in new[]{CityForm.Grid,CityForm.Organic,CityForm.Radial})
        {
            var town = NewCity(7,form);
            for (int e=0;e<=5;e++)
            {
                town.Grow(e,Population[e]);
                var rings = CityStreetWallPlan.Build(town);
                Check(rings.Count == town.Walls.Count(w=>!w.Demolished && w.Outline != null), "only standing walls in the city pass");
                foreach (var ring in rings)
                {
                    walls++;
                    Check(ring.Spans.Count > 0, "standing perimeter has wall segments");
                    double length=0;
                    foreach (var s in ring.Spans)
                    {
                        spans++;
                        length+=s.Length;
                        Check(s.Length>0 && s.Length<=12.001,"positive bounded wall piece");
                        Check(s.Section>=0 && s.Section<20,"street wall maps to a campaign sector");
                        if (s.Gate>=0) continue;
                        Check(ring.Blocks(s.Centre-s.Outside*2,s.Centre+s.Outside*2,0,null),"intact curtain blocks passage");
                        var marks = new CitySiegeMarks{Damage=3UL<<(2*s.Section)};
                        var struck = ring.HitSpan(s.Section);
                        Check(struck.Length>0 && struck.Gate<0 && struck.Section==s.Section,"impact must land on actual masonry");
                        Check(ring.Blocks(s.Centre-s.Outside*.1,s.Centre+s.Outside*.1,15,marks)
                            != struck.Centre.Equals(s.Centre),"only the real opening admits a crossing");
                        Check(ring.SpanStage(s,marks)==3 == struck.Centre.Equals(s.Centre),"same physical and depicted opening");
                        Check(ring.Blocks(s.Centre-s.Outside*2,s.Centre+s.Outside*2,0,
                            new CitySiegeMarks{Damage=2UL<<(2*s.Section)}),"damaged wall still blocks passage");
                    }
                    Check(Math.Abs(length-ring.Length)<1e-4,"complete perimeter including gate cutouts");
                    foreach (var gate in ring.Portals)
                    {
                        gates++;
                        var a = gate.Centre-gate.Outside*.6;
                        var b = gate.Centre+gate.Outside*.6;
                        Check(!ring.Blocks(a,b,0,null),"open gate crosses wall");
                        Check(ring.Blocks(a,b,1<<gate.Face,null),"closed gate rejects path");
                        Check(Math.Abs(gate.Outside.Length-1)<1e-6 && Math.Abs(CityPoint.Dot(gate.Along,gate.Outside))<1e-6,"orthogonal gate basis");
                    }
                    Check(ring.Wall.Gates.Count==0 || ring.Portals.Count>0,"missing gatehouse");
                }
            }
        }
        Check(gates>0 && spans>0,"no active ramparts");
        Console.WriteLine($"Street defences {walls} rings {gates} portals {spans} pieces · six eras, three city forms");
    }

    // A stepped district edge leaves less than a wall's width between
    // the main approach and a service road. Link the cross streets without
    // squeezing stone between the carriageways or consuming the next province.
    sealed class SteppedVerge : ICityTerrain
    {
        public bool IsSteep(double x,double y)=>x<(y>23?-29.9:-9.9);
        public bool IsWater(double x,double y)=>false;
    }
    static void ParallelGateRoads()
    {
        foreach(bool reverse in new[]{false,true})
        {
            var land=new SteppedVerge();
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=260,Centre=new CityPoint(80,0)}){Era=3};
            var g=city.Graph;
            g.PlanEra=3;
            var outline=new List<CityPoint>{new(-15,78),new(-12.7,58.5),new(-7.54,28.62),
                new(-3.92,24),new(-4.75,19),new(-3,-11.36),new(-.91,-42.87),new(3.68,-73.92),
                new(9.42,-90.12),new(12.51,-95.58),new(21.98,-106.97),new(120,-108),new(124,80)};
            if(reverse)outline.Reverse();
            city.Walls.Add(new CityWall{Era=3,Outline=outline});
            void Route(StreetClass kind,params CityPoint[] path)
            {
                for(int i=1;i<path.Length;i++)g.Insert(path[i-1],path[i],kind,3);
            }
            var hub=new CityPoint(-4.64,.18);
            var service=new CityPoint(3.12,4.02);
            var fork=new CityPoint(-1.18,32.85);
            var corner=new CityPoint(14.74,-84.24);
            var last=new CityPoint(5.38,-88.79);
            Route(StreetClass.Trunk,new(-10.25,50.04),new(-8.53,34.77),hub,last);
            Route(StreetClass.Street,new(-5.76,59.57),fork,new(-.46,30.48),new(.86,28.31),new(2.36,25.69),
                new(2.61,23.24),new(2.24,19.21),service,new(3.98,-10.92),new(6.05,-42.12),
                new(9.93,-68.43),new(10.72,-72.39),new(11.89,-76.25),corner,new(19,-92));
            Route(StreetClass.Street,new(-8.53,34.77),fork,new(23,26.56));
            Route(StreetClass.Lane,hub,service,new(39.7,22.17));
            Route(StreetClass.Lane,last,corner,new(25.46,-79.03));
            var before=g.Encode();
            city.Origins=new CityFoundations(city,new CityLayout());
            city.SurveyStandingWalls();
            var ring=CityStreetWallPlan.Build(city).Single();
            Check(ring.Portals.Count>0 && ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)) &&
                g.Encode().SequenceEqual(before),"resolving parallel approaches changed the roads or disagreed with the map");
            foreach(var span in ring.Spans)
                Check(!land.IsSteep(span.Centre.X,span.Centre.Y),"masonry left the surveyed province at "+span.Centre);
            int through=0;
            foreach(var door in ring.Portals)
            {
                var jamb=door.Along*(door.Width*.5);
                foreach(int id in g.EdgesNear(door.Centre-jamb,door.Centre+jamb,.1))
                {
                    var edge=g.Edges[id];
                    if(!edge.Alive || !CityGeometry.Intersect(g.PA(edge),g.PB(edge),door.Centre-jamb,
                        door.Centre+jamb,out _,out _))continue;
                    through++;
                    Check(ring.Blocks(g.PA(edge),g.PB(edge),1<<door.Face,null),"open service road during curfew");
                }
            }
            Check(through>=2,"lost the two cross streets while setting the wall back");
            foreach(var edge in g.Edges.Where(e=>e.Alive))
            {
                var a=g.PA(edge);var b=g.PB(edge);
                var verge=(b-a).Normalized.Perp*g.PavedHalfWidth(edge.Class);
                for(int side=-1;side<=1;side++)
                    Check(!ring.Blocks(a+verge*side,b+verge*side,0,null),
                        $"parallel gate road {edge.Id} side={side} blocked {a}->{b}");
            }
        }
    }

    sealed class GateCoast : ICityGroundLimits
    {
        public bool cliff,channel;
        public bool IsWater(double x,double y)=>!cliff && x>=53 && (!channel || x<68);
        public bool IsSteep(double x,double y)=>cliff && x>=53;
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || !channel && IsWater(x,y);
    }

    static void GateRunout()
    {
        foreach(string specimen in new[]{"sea","cliff","bridge","mark"})
        foreach(bool reverse in new[]{false,true})
        {
            var terrain=new GateCoast{cliff=specimen=="cliff",channel=specimen=="bridge"};
            var city=new CityGrowth(new CitySite{Terrain=terrain,HalfExtent=260}){Era=2};
            city.Graph.PlanEra=2;
            var u=new CityPoint(1,0);
            var wall=new CityWall{Era=2,Outline=CityGeometry.Quad(default,u,40,55).ToList()};
            if(reverse)wall.Outline.Reverse();
            wall.Gates.Add(u*40);
            city.Walls.Add(wall);
            if(specimen!="mark")
            {
                var end=u*(terrain.channel?96:50);
                city.Graph.Insert(reverse?end:default,reverse?default:end,StreetClass.Street,2);
            }
            var before=city.Graph.Encode();
            var gates=CityStreetWallPlan.Build(city).Single().Portals;
            Check(gates.SequenceEqual(CityStreetWallPlan.OuterPortals(city)) &&
                city.Graph.Encode().SequenceEqual(before),"coastal gate survey modified its street");
            if(specimen=="mark")Check(gates.Count==0,"unserved gate faces the sea");
            else Check(gates.Count==1 && gates[0].WaterGate!=terrain.channel &&
                (terrain.channel || gates[0].Compact),"invalid coastal gate "+specimen);
        }
        // The standing wall is surveyed before unused trunk ends are
        // retired. An unoccupied bank can lose a whole bridge in that pass.
        foreach(bool inhabited in new[]{false,true})
        foreach(bool reversed in new[]{false,true})
        {
            var site=new CitySite{Terrain=new GateCoast{channel=true},HalfExtent=260};
            var city=new CityGrowth(site){Era=2};
            var g=city.Graph;
            g.PlanEra=2;
            var u=new CityPoint(1,0);
            var wall=new CityWall{Era=2,Outline=CityGeometry.Quad(default,u,40,55).ToList()};
            if(reversed)wall.Outline.Reverse();
            wall.Gates.Add(u*40);
            city.Walls.Add(wall);
            g.Insert(default,u*46,StreetClass.Trunk,2);
            g.Insert(u*46,u*98,StreetClass.Trunk,2);
            var layout=new CityLayout();
            layout.Bridges.AddRange(CityBridgeSurvey.Build(g,city.Era));
            city.Origins=new CityFoundations(city,layout);
            city.SurveyStandingWalls();
            var before=CityStreetWallPlan.OuterPortals(city).Single();
            Check(!before.WaterGate && layout.Bridges.Count==1,"the bridge must initially serve the gate");
            if(inhabited)
            {
                var lot=new CityLot{Zone=CityZone.Old};
                lot.Buildings.Add(new CityBuilding{Kind=CityBuildingKind.House,Centre=new CityPoint(87,10),
                    Width=8,Depth=8,Footprint=CityGeometry.Quad(new CityPoint(87,10),u,4,4)});
                layout.Lots.Add(lot);
            }
            layout.FinishApproaches(city);
            var after=CityStreetWallPlan.Build(city).Single().Portals.Single();
            Check(layout.Bridges.Count==(inhabited?1:0),"a gate must keep the crossing that serves the opposite house");
            Check(after.Centre.Equals(before.Centre) && after.WaterGate!=inhabited && (inhabited || after.Compact) &&
                after.Equals(CityStreetWallPlan.OuterPortals(city).Single()),"stale land gate after trimming its only bridge");
            var final=g.Encode();
            layout.FinishApproaches(city);
            Check(final.SequenceEqual(g.Encode()) && after.Equals(CityStreetWallPlan.OuterPortals(city).Single()),
                "a second district survey changed the landing");
        }
    }

    // The clipped closing edge of this era-4 parcel is only two ULPs
    // high. Treating that edge as an axis made both halves of every
    // subdivision repeat the entire block and collapsed the house corners.
    static void CheckClippedParcel()
    {
        var plot = new[]
        {
            new CityPoint(-13.15970162237014, -30.807320558653082),
            new CityPoint(-67.20396317495322, -35.94519359415056),
            new CityPoint(-99.64095420959259, -39.971196950947665),
            new CityPoint(-97.05827395829843, -58.16632108209053),
            new CityPoint(-93.36841860055809, -84.16155460989785),
            new CityPoint(-87.92658181217378, -96.82080687460694),
            new CityPoint(-22.01656410458861, -90.55488163073102),
            new CityPoint(-13.15970162237014, -30.80732055865309)
        };
        CityGeometry.OrientedBox(plot, out var origin, out var axis, out var side, out double width, out double depth);
        Check(Math.Abs(axis.Length - 1) < 1e-9 && Math.Abs(side.Length - 1) < 1e-9 &&
            Math.Abs(CityPoint.Dot(axis, side)) < 1e-9 &&
            Math.Abs(width - 86.960357) < 1e-5 && Math.Abs(depth - 58.641158) < 1e-5,
            "a clipped corner collapsed the oriented parcel bounds");
        var cut = origin + axis * (width * .5);
        double area = Math.Abs(CityGeometry.SignedArea(plot));
        double a = Math.Abs(CityGeometry.SignedArea(CityGeometry.ClipHalfPlane(plot, cut, axis)));
        double b = Math.Abs(CityGeometry.SignedArea(CityGeometry.ClipHalfPlane(plot, cut, axis * -1)));
        Check(a > 0 && b > 0 && a < area && b < area && Math.Abs(a + b - area) < 1e-6,
            "parcel split duplicated or lost land");
        var roof = CityGeometry.Quad(CityGeometry.Centroid(plot), axis, 4.7, 4.8);
        Check(CityGeometry.ContainsQuad(plot, roof) && Math.Abs(CityGeometry.SignedArea(roof) - 9.4 * 9.6) < 1e-6,
            "a clipped parcel lost its house footprint");
    }

    public static void Run(string outDir)
    {
        var started = DateTime.UtcNow;
        CheckClippedParcel();
        CheckFrontageGaps();
        CityBoulevardRegression.StreetSafety();
        GateRunout();
        ParallelGateRoads();
        VerifyHeadland();
        CheckRoadCanopy();
        CheckPavingClearance();
        CheckArterialSpacing();
        CheckCollectors();
        CheckEdgeWindows();
        CheckRepeatedStamps();
        CheckCoincidentSplits();
        CheckPioneerBlocks();
        VerifyHarbour();
        VerifySeats();
        VerifyStreetWalls();
        CheckGateRebuilding();
        var city = NewCity(7);
        var snapshots = new List<(int era, byte[] graph, CityLayout layout)>();
        List<(CityPoint a, CityPoint b)> planned = null, grown = null;
        double lastArea = 0;
        for (int era = 0; era <= 5; era++)
        {
            city.Grow(era, Population[era]);
            var layout = CityLayout.Build(city);
            snapshots.Add((era, city.Graph.Encode(), layout));
            var m = CityMetrics.Measure(city.Graph);
            int houses = layout.Lots.Sum(l => l.Buildings.Count);
            Console.WriteLine($"era {era}: urban {city.UrbanArea / 1e4:0} ha, edges {city.Graph.Edges.Count(e => e.Alive)}, lots {layout.Lots.Count}, buildings {houses}, walls {city.Walls.Count(w => !w.Demolished)}, {m}");
            Check(city.UrbanArea >= lastArea, $"era {era}: the built-up area never shrinks");
            lastArea = city.UrbanArea;
            CheckPlanar(city.Graph, era);
            CheckDry(city, layout, era);
            CheckNoClipping(city, layout, era);
            CheckFlatMap(city, layout, era, outDir);
            if (era == 0)
            {
                Check(city.Stockade != null && city.Walls.Count >= 1 && city.Walls[0].Gates.Count >= 2, "era 0: a stockade with gates where the tracks pass");
                var tribe = layout.Lots.SelectMany(l => l.Buildings).ToList();
                Check(tribe.Count(b => b.Kind == CityBuildingKind.Hut) >= 30 && tribe.Count(b => b.Kind == CityBuildingKind.Longhouse) == 1, $"era 0: huts round a great house ({tribe.Count(b => b.Kind == CityBuildingKind.Hut)} huts)");
                Check(tribe.All(b => b.Kind >= CityBuildingKind.Hut) && layout.Lots.Any(l => l.Zone == CityZone.Field), "era 0: nothing but the tribe's own buildings, plots outside the fence");
            }
            if (era == 0)
            {
                // a large tribe founds daughter hamlets, each with its own fence and a path to the tracks
                var big = NewCity(7); big.Grow(0, 600); big.Grow(0, 5200);
                var bigLayout = CityLayout.Build(big);
                Check(big.Hamlets.Count >= 3 && big.Walls.Count == big.Hamlets.Count + 1, $"era 0: a tribe of 5200 lives in several hamlets ({big.Hamlets.Count} daughters)");
                Check(bigLayout.Lots.SelectMany(l => l.Buildings).Count(b => b.Kind == CityBuildingKind.Hut) > layout.Lots.SelectMany(l => l.Buildings).Count(b => b.Kind == CityBuildingKind.Hut) + 20, "era 0: more people, more huts");
                foreach(var hut in bigLayout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.Hut))
                {
                    var centre=big.Site.Centre;
                    foreach(var h in big.Hamlets)
                        if((hut.Centre-h.Centre).Length<h.Radius){centre=h.Centre;break;}
                    Check(CityPoint.Dot((hut.Centre-centre).Normalized,hut.Axis.Perp)>.999,"a ring dwelling faces away from its green");
                }
                CheckPlanar(big.Graph, 0); CheckDry(big, bigLayout, 0); CheckNoClipping(big, bigLayout, 0);
                if (outDir != null) { Directory.CreateDirectory(outDir); Render(big, bigLayout, Path.Combine(outDir, "city-era0-large.png")); }
            }
            if (era == 1) Check(city.Stockade != null && layout.Lots.Any(l => l.Buildings.Any(b => b.Kind == CityBuildingKind.House)) && layout.Lots.Any(l => l.Buildings.Any(b => b.Kind == CityBuildingKind.Hut)), "era 1: houses along the tracks outside the old stockade");
            if (era == 2) Check(city.Stockade == null && city.Walls.Count(w => !w.Demolished) == 1, "era 2: the town replaces the stockade");
            if (era == 2) planned = Segments(city.Graph, e => e.Era == 2 && e.Class <= StreetClass.Arterial);
            if (era == 3)
            {
                grown = Segments(city.Graph, e => e.Era == 3 && e.Class <= StreetClass.Street);
                var standing = city.Walls.Where(w => w.Era >= 2).ToList();
                Check(standing.Count >= 2 && standing.Count <= 3 && standing.All(w => w.Gates.Count >= 3), $"era 3: outer walls enclose the suburbs and have gates ({standing.Count} rings)");
                var core = CityMetrics.Measure(city.Graph, p => city.Field.Has(p, CityField.Core));
                var organic = CityMetrics.Measure(city.Graph, p => city.Field.Has(p, CityField.Outer) && !city.Field.Has(p, CityField.Core));
                Console.WriteLine($"   planned core: {core}\n   organic town: {organic}");
                Check(core.OrientationEntropy < 1.8 && organic.OrientationEntropy > core.OrientationEntropy + .8, "era 3: planned wards are a grid, the suburbs are organic");
                Check(core.DeadEndShare < .1, "era 3: ward lanes and grid streets reach the streets they join (no stubs in the planned town)");
            }
            if (era == 4)
            {
                Check(city.Walls.All(w => w.Demolished), "era 4: the walls come down");
                Check(city.Station.HasValue && city.Graph.Edges.Any(e => e.Alive && e.Class == StreetClass.Rail), "era 4: a railway with a station");
                Check(city.Field.Count(CityField.Grid) > 0, "era 4: a planned grid district");
                Check(layout.Lots.Any(l => l.Zone == CityZone.Industry), "era 4: industry by the railway or river");
            }
            if (era == 5)
            {
                Console.WriteLine("   zones: " + string.Join(", ", layout.Lots.GroupBy(l => l.Zone).Select(x => $"{x.Key} {x.Count()}")));
                Console.WriteLine($"   era-5 edges outside the ring: {city.Graph.Edges.Count(e => e.Alive && e.Era == 5 && e.Class <= StreetClass.Street && !city.Field.Has(CityPoint.Lerp(city.Graph.PA(e), city.Graph.PB(e), .5), CityField.Ring))}, enclosed area {Math.Abs(CityGeometry.SignedArea(city.Ring))/10000:0.0} ha");
                Check(city.Graph.Edges.Any(e => e.Alive && e.Class == StreetClass.Expressway && e.Era == 5), "era 5: an expressway ring");
                foreach (var z in new[] { CityZone.Slab, CityZone.Cbd, CityZone.Suburb, CityZone.Park, CityZone.Old })
                    Check(layout.Lots.Any(l => l.Zone == z), $"era 5: zone {z} present");
                var whole = CityMetrics.Measure(city.Graph);
                Check(whole.DeadEndShare < .45, "era 5: dead ends stay a minority of junctions");
            }
        }
        // old streets never move: every planned (era 2) and grown (era 3) street is still there in the metropolis
        CheckStillThere(city.Graph, planned, "era 2 streets");
        CheckStillThere(city.Graph, grown, "era 3 streets");
        // every block and footprint triangulates to its own area (what the 3D city view draws)
        {
            var last = snapshots[snapshots.Count - 1].layout; int bad = 0, total = 0;
            IEnumerable<IReadOnlyList<CityPoint>> shapes = last.Blocks.Cast<IReadOnlyList<CityPoint>>().Concat(last.Lots.SelectMany(l => l.Buildings).Select(b => (IReadOnlyList<CityPoint>)b.Footprint));
            foreach (var shape in shapes)
            {
                total++;
                var tris = CityGeometry.Triangulate(shape); double sum = 0;
                for (int i = 0; i < tris.Count; i += 3) sum += Math.Abs(CityGeometry.SignedArea(new[] { shape[tris[i]], shape[tris[i + 1]], shape[tris[i + 2]] }));
                double area = Math.Abs(CityGeometry.SignedArea(shape));
                if (Math.Abs(sum - area) > Math.Max(1, area * .02)) bad++;
            }
            Check(bad <= total / 200, $"triangulation: {bad} of {total} shapes lose or gain area");
        }
        // deterministic and saveable
        var again = NewCity(7);
        for (int era = 0; era <= 5; era++) again.Grow(era, Population[era]);
        Check(again.Graph.Encode().SequenceEqual(city.Graph.Encode()), "same seed, same city");
        var other = NewCity(8);
        for (int era = 1; era <= 3; era++) other.Grow(era, Population[era]);
        Check(!other.Graph.Encode().SequenceEqual(snapshots[2].graph), "another seed, another city");
        Check(CityStreetGraph.Decode(city.Graph.Encode()).Encode().SequenceEqual(city.Graph.Encode()), "graph round trip");
        // growing in small population steps (how the game replays a city): a later, larger city keeps every street of the earlier one
        {
            Func<int, int> at = k => (int)Math.Round(600 * Math.Pow(1.2, k));
            int[] enter = { 0, 0, 5, 17, 25, 30 };   // step at which each stage begins
            CityGrowth Replay(int upTo)
            {
                var c = NewCity(21);
                for (int e = 1; e <= 5; e++)
                {
                    int to = e < 5 ? Math.Min(upTo, enter[e + 1]) : upTo;
                    for (int k = enter[e]; k <= to; k++) c.Grow(e, at(k));
                    if (upTo < (e < 5 ? enter[e + 1] : int.MaxValue)) break;
                }
                return c;
            }
            var clock = DateTime.UtcNow;
            foreach (var (early, late) in new[] { (12, 15), (20, 23), (27, 33) })
            {
                var a = Replay(early); var b = Replay(late);
                CheckStillThere(b.Graph, Segments(a.Graph, e => e.Class <= StreetClass.Street && e.Era >= 2), $"population steps {early}->{late}");
                Check(b.UrbanArea >= a.UrbanArea, $"population steps {early}->{late}: the city does not shrink");
            }
            Console.WriteLine($"stepwise replay: 6 cities in {(DateTime.UtcNow - clock).TotalSeconds:0.0}s");
        }
        // other cultures' first towns
        foreach (var form in new[] { CityForm.Radial, CityForm.Organic })
        {
            var c = NewCity(11, form);
            for (int era = 1; era <= 3; era++) c.Grow(era, Population[era]);
            CheckPlanar(c.Graph, 3);
            Console.WriteLine($"{form}: urban {c.UrbanArea / 1e4:0} ha, walls {c.Walls.Count}, {CityMetrics.Measure(c.Graph)}");
            Check(c.Walls.Count >= 1, $"{form}: walled town");
            if (outDir != null) Render(c, CityLayout.Build(c), Path.Combine(outDir, $"city-{form.ToString().ToLowerInvariant()}-era3.png"));
        }
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            var replay = NewCity(7);
            for (int era = 0; era <= 5; era++) { replay.Grow(era, Population[era]); Render(replay, CityLayout.Build(replay), Path.Combine(outDir, $"city-era{era}.png")); }
        }
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));
        Console.WriteLine($"City growth regression passed in {(DateTime.UtcNow - started).TotalSeconds:0.0}s");
    }

    static List<(CityPoint, CityPoint)> Segments(CityStreetGraph g, Func<StreetEdge, bool> pick) =>
        g.Edges.Where(e => e.Alive && pick(e)).Select(e => (g.PA(e), g.PB(e))).ToList();

    static void CheckStillThere(CityStreetGraph g, List<(CityPoint a, CityPoint b)> old, string label)
    {
        int missing = 0;
        foreach (var (a, b) in old)
        {
            var m = CityPoint.Lerp(a, b, .5);
            if (!g.EdgesNear(m, m, 1).Any(id => CityGeometry.SegmentDistance(m, g.PA(g.Edges[id]), g.PB(g.Edges[id]), out _) < .01)) missing++;
        }
        Check(old.Count > 0 && missing == 0, $"{label}: {missing} of {old.Count} moved or vanished");
    }

    static void CheckPlanar(CityStreetGraph g, int era)
    {
        foreach (var e in g.Edges)
        {
            if (!e.Alive) continue;
            foreach (int id in g.EdgesNear(g.PA(e), g.PB(e), 1))
            {
                if (id <= e.Id) continue;
                var f = g.Edges[id];
                if (f.A == e.A || f.A == e.B || f.B == e.A || f.B == e.B) continue;
                if (CityGeometry.Intersect(g.PA(e), g.PB(e), g.PA(f), g.PB(f), out double t, out double u) && t > 1e-6 && t < 1 - 1e-6 && u > 1e-6 && u < 1 - 1e-6)
                    throw new InvalidOperationException($"era {era}: edges {e.Id} ({e.Class}) and {f.Id} ({f.Class}) cross without a junction at {CityPoint.Lerp(g.PA(e), g.PB(e), t)}");
            }
        }
    }

    // The flat street map laid on the world map: something painted, nothing painted on water, the near level
    // shows the houses the far one leaves out.
    static void CheckMasonrySheet(CityGrowth c,CityLayout layout,int era,string outDir)
    {
        var ring=CityStreetWallPlan.Build(c,false).First(r=>r.Rank==0);
        var focus=Enumerable.Range(0,20).Select(ring.HitSpan).OrderByDescending(p=>p.Length).First();
        Check(focus.Length>0,"missing wall for damage map inspection");
        CheckRuinSheet(c,layout,era,focus.Section,outDir);
        const int size=320;
        foreach(bool detail in new[]{true,false})
        {
            byte[] Print(int loss,bool funded=false,float work=0,bool alert=false)
            {
                ulong bits=(ulong)loss<<(2*focus.Section);
                var marks=new CitySiegeMarks {Damage=bits,Remaining=1,UnderAttack=alert,
                    Reconstruction=new CityDamageSurvey(1,bits,0,0,0,0,0,1,focus.Section,false,funded,work)};
                return CityMapRaster.Render(c,layout,size,detail?32:158,detail,marks,windowCentre:focus.Centre);
            }
            var clear=Print(0);
            int touched=0,overflow=0,alarm=0,warning=0;
            foreach(bool fighting in new[]{false,true})
            {
                var baseSheet=fighting?Print(0,alert:true):clear;
                for(int level=1;level<=3;level++)
                {
                    var scar=Print(level,alert:fighting);
                    for(int i=0;i<scar.Length;i+=4)
                    {
                        if(baseSheet[i]==scar[i] && baseSheet[i+1]==scar[i+1] && baseSheet[i+2]==scar[i+2] && baseSheet[i+3]==scar[i+3])continue;
                        touched++;
                        if(clear[i]!=(ring.Timber?110:150) || clear[i+1]!=(ring.Timber?84:118) ||
                            clear[i+2]!=(ring.Timber?60:98))overflow++;
                        if(scar[i]>180 && scar[i+1]<110 && scar[i+2]<100)
                        {
                            if(fighting)warning++;else alarm++;
                        }
                    }
                }
            }
            Check(touched>4 && overflow==0 && alarm==0 && warning>0,
                $"wall overprint era={era} detail={detail} changed={touched} overflow={overflow} alarm={alarm} warning={warning}");
            if(!detail)continue;
            var first=Print(3,true); var masonry=Print(3,true,.76f);
            Check(!first.SequenceEqual(masonry) && clear.SequenceEqual(Print(0)),"post-siege stone courses or clean restoration missing");
            var gap=Print(3);
            int worked=0,blocked=0,spilled=0;
            foreach(var paid in new[]{first,masonry})
            for(int i=0;i<gap.Length;i+=4)
            {
                if(gap.AsSpan(i,4).SequenceEqual(paid.AsSpan(i,4)))continue;
                worked++;
                var offset=new CityPoint((i/4%size+.5)*64/size-32,(i/4/size+.5)*64/size-32);
                if(Math.Abs(CityPoint.Dot(offset,focus.Outside.Perp))<focus.Length*.17 &&
                    Math.Abs(CityPoint.Dot(offset,focus.Outside))<.56)blocked++;
                if(clear[i]!=(ring.Timber?110:150) || clear[i+1]!=(ring.Timber?84:118) ||
                    clear[i+2]!=(ring.Timber?60:98))spilled++;
            }
            Check(worked>8 && blocked==0 && spilled==0,
                $"wall works era={era} changed={worked} crossing={blocked} outside={spilled}");
            if(outDir!=null)
            {
                Directory.CreateDirectory(outDir);
                File.WriteAllBytes(Path.Combine(outDir,$"era{era}-wall-masonry.png"),OrbisRasterCodec.RGBA8(size,size,masonry));
            }
            Console.WriteLine($"Wall works era={era} changed={touched} outside={overflow} false alarm={alarm} "+
                $"paid={worked} crossing={blocked} spill={spilled}");
        }
    }

    // On a compact fort an entire survey sector may consist of a gateway.
    // Its paid materials belong on one post, never over a crossing street.
    static void CheckGateRebuilding()
    {
        const int size=160;
        int inspected=0;
        foreach(byte era in new byte[]{0,2})
        {
            var c=new CityGrowth(new CitySite{HalfExtent=340,Terrain=new Terrain(),Seed=7}){Era=era};
            c.Graph.PlanEra=era;
            var wall=new CityWall {Outline=CityGeometry.Quad(default,new CityPoint(1,0),16,16).ToList(),Era=era};
            c.Walls.Add(wall);
            foreach(var p in new[]{new CityPoint(1,0),new CityPoint(0,1),new CityPoint(-1,0),new CityPoint(0,-1)})
            {
                c.Graph.Insert(default,p*118,StreetClass.Trunk,era);
                wall.Gates.Add(p*16);
            }
            var layout=CityLayout.Build(c);
            var ring=CityStreetWallPlan.Build(c,false).First(r=>r.Rank==0);
            foreach(var portal in ring.Portals)
            {
                var site=new CityWatchDamageSite(ring,portal.Section);
                if(!site.Portal)continue;
                ++inspected;
                byte[] Sheet(ulong bits,bool paid)=>CityMapRaster.Render(c,layout,size,13,true,
                    new CitySiegeMarks {Remaining=1,Damage=bits,Reconstruction=new CityDamageSurvey(
                        1,bits,0,0,0,0,0,1,portal.Section,false,paid,.8f)},windowCentre:site.Centre);
                ulong damage=3UL<<(2*portal.Section);
                var intact=Sheet(0,false);var gap=Sheet(damage,false);var paid=Sheet(damage,true);
                int marked=0,blocked=0;
                for(int i=0;i<paid.Length;i+=4)
                {
                    if(gap.AsSpan(i,4).SequenceEqual(paid.AsSpan(i,4)))continue;
                    ++marked;
                    if(intact[i]!=(ring.Timber?95:120) || intact[i+1]!=(ring.Timber?70:87) ||
                        intact[i+2]!=(ring.Timber?46:67))++blocked;
                }
                Check(marked>2 && blocked==0,$"gate work crossed street era={era} marked={marked} outside={blocked}");
            }
        }
        Check(inspected>=8,"missing compact gate work samples");
        Console.WriteLine($"Gate rebuilding checked {inspected} compact openings");
    }

    static void CheckRuinSheet(CityGrowth city,CityLayout layout,int era,int sector,string outDir)
    {
        var walls=CityStreetWallPlan.Build(city,false);
        CityDamageSurvey Damage(int level,bool paid=false,float progress=0)=>new(1,0,0,0,
            (ulong)level<<(sector*2),0,0,1,sector,true,paid,progress);
        var homes=Damage(3,true).Losses(city,layout,walls,out var primary);
        Check(primary!=null && homes!=null && homes.Count>0,"missing residential recovery survey");
        if(primary==null || homes==null || homes.Count==0)return;
        var centre=primary.Centre;
        Check(homes[primary].Mirrored==CityDamageSurvey.MirrorFirst(city,primary) &&
            (homes.Count==1 || homes.Values.Select(x=>x.Mirrored).Distinct().Count()==2),
            "neighbouring roof bearings lost their alternating sides");
        const int size=240;
        int touched=0,overflow=0;
        foreach(double half in new[]{20d,64d,156d})
        {
            byte[] Print(CityDamageSurvey loss)=>CityMapRaster.Render(city,layout,size,half,true,
                new CitySiegeMarks {Remaining=1,Reconstruction=loss},windowCentre:centre);
            var clear=Print(Damage(0));
            var prior=clear;
            double mpp=2*half/size;
            foreach(var state in new[]{Damage(1),Damage(2),Damage(3),Damage(3,true),Damage(3,true,.84f)})
            {
                var after=Print(state);
                if(half<64)Check(!after.SequenceEqual(prior),"missing roof or paid course transition");
                prior=after;
                for(int i=0;i<after.Length;i+=4)
                {
                    if(clear.AsSpan(i,4).SequenceEqual(after.AsSpan(i,4)))continue;
                    touched++;
                    var p=centre+new CityPoint((i/4%size+.5)*mpp-half,(i/4/size+.5)*mpp-half);
                    bool inside=false;
                    foreach(var b in homes.Keys)
                    {
                        var offset=p-b.Centre;
                        if(Math.Abs(CityPoint.Dot(offset,b.Axis))>b.Width*.5+.001 ||
                            Math.Abs(CityPoint.Dot(offset,b.Axis.Perp))>b.Depth*.5+.001)continue;
                        inside=true;
                        break;
                    }
                    if(!inside)overflow++;
                }
            }
            if(outDir!=null && half<64)
            {
                Directory.CreateDirectory(outDir);
                File.WriteAllBytes(Path.Combine(outDir,$"era{era}-broken-roofs.png"),OrbisRasterCodec.RGBA8(size,size,prior));
            }
        }
        Check(touched>80 && overflow==0,$"residential damage era={era} changed={touched} outside={overflow}");
        Console.WriteLine($"Roof works era={era} changed={touched} outside={overflow}");
    }

    static void CheckFlatMap(CityGrowth c, CityLayout layout, int era, string outDir)
    {
        if(era==0 || era==3)CheckMasonrySheet(c,layout,era,outDir);
        double half = CityMapRaster.Extent(c);
        const int size = 512;
        var far = CityMapRaster.Render(c, layout, size, half, false);
        var near = CityMapRaster.Render(c, layout, size, half, true);
        int farPainted = 0, nearPainted = 0, differ = 0;
        for (int k = 0; k < far.Length; k += 4)
        {
            if (far[k + 3] > 0) farPainted++;
            if (near[k + 3] > 0) nearPainted++;
            if (far[k] != near[k] || far[k + 1] != near[k + 1] || far[k + 2] != near[k + 2]) differ++;
        }
        Check(farPainted > 200 && nearPainted >= farPainted * .97 && differ > 100, $"era {era}: flat map painted (far {farPainted}, near {nearPainted} pixels, {differ} differ), extent {half:0} m");
        if (era == 5)
        {
            // Finished strips return their RGBA arrays to the next worker. Repainting
            // a different image must also clear dry pixels, water and uncovered margins.
            var farBuffer = (byte[])near.Clone();
            var nearBuffer = (byte[])far.Clone();
            var left = System.Threading.Tasks.Task.Run(() => CityMapRaster.Render(c, layout, size, half, false, reuse: farBuffer));
            var right = CityMapRaster.Render(c, layout, size, half, true, reuse: nearBuffer);
            Check(ReferenceEquals(left.GetAwaiter().GetResult(), farBuffer) && ReferenceEquals(right, nearBuffer)
                && far.SequenceEqual(farBuffer) && near.SequenceEqual(nearBuffer), "concurrent reused city sheets changed pixels");

            // Offset crops should sample identical streets and buildings at the same
            // world points. The irregular faded land margin can differ at the crop edge.
            var focus=c.Site.Centre+new CityPoint(half*.125,-half*.125);
            var crop=CityMapRaster.Render(c,layout,256,half*.5,true,windowCentre:focus);
            int exact=0,compared=0;
            for(int y=32;y<224;y++)
            for(int x=32;x<224;x++)
            {
                int a=(x+y*256)*4, b=(x+160+(y+96)*512)*4;
                if(near[b+3]!=255)continue;
                compared++;
                if(crop[a]==near[b] && crop[a+1]==near[b+1] && crop[a+2]==near[b+2]) exact++;
            }
            Check(compared>120 && exact>.98*compared,$"magnified city window: {exact}/{compared} stable pixels");
        }
        if (era == 3)
        {
            // a siege: the outer wall fallen, the north face of the inner wall battered and breached
            CitySiegeMarks.Locate(0, 0, 300, 200, new CityPoint(0, 200), out int northFace, out int gateStretch);
            CitySiegeMarks.Locate(0, 0, 300, 200, new CityPoint(300, -190), out int eastFace, out int firstStretch);
            CitySiegeMarks.Locate(0, 0, 300, 200, new CityPoint(-290, -200), out int southFace, out int westEnd);
            CitySiegeMarks.Locate(0, 0, 300, 200, new CityPoint(-300, 90), out int westFace, out int upper);
            Check(northFace == 2 && eastFace == 1 && southFace == 0 && westFace == 3 && gateStretch == 2 && firstStretch == 0 && westEnd == 0 && upper == 3,
                $"siege faces and stretches: N{northFace}/{gateStretch} E{eastFace}/{firstStretch} S{southFace}/{westEnd} W{westFace}/{upper}");
            var marks = new CitySiegeMarks { FallenWalls = 1, Remaining = 1, UnderAttack = true };
            marks.Damage |= 3UL << ((2 * 5 + 2) * 2); marks.Damage |= 2UL << ((2 * 5 + 1) * 2); marks.Damage |= 1UL << ((2 * 5 + 3) * 2); marks.Damage |= 1UL << ((1 * 5 + 0) * 2);
            Check(marks.Stage(2, 2) == 3 && marks.Worst(2) == 3 && marks.Worst(0) == 0, "siege marks read back their stages");
            var besieged = CityMapRaster.Render(c, layout, 1400, half, true, marks);
            var peace = CityMapRaster.Render(c, layout, 1400, half, true);
            int red = 0, changed = 0;
            for (int k = 0; k < besieged.Length; k += 4)
            {
                if (besieged[k] > 180 && besieged[k + 1] < 110 && besieged[k + 2] < 100) red++;
                if (besieged[k] != peace[k] || besieged[k + 1] != peace[k + 1] || besieged[k + 2] != peace[k + 2] || besieged[k + 3] != peace[k + 3]) changed++;
            }
            Check(red > 20 && changed > red + 200, $"siege drawn on the flat map: {red} breach pixels, {changed} pixels differ from peace");
            if (outDir != null)
            {
                var png = new byte[1400 * 1400 * 4];
                for (int y = 0; y < 1400; y++)
                    for (int x = 0; x < 1400; x++)
                    {
                        int src = ((1399 - y) * 1400 + x) * 4, dst = (y * 1400 + x) * 4; int a = besieged[src + 3];
                        png[dst] = (byte)((besieged[src] * a + 214 * (255 - a)) / 255); png[dst + 1] = (byte)((besieged[src + 1] * a + 222 * (255 - a)) / 255);
                        png[dst + 2] = (byte)((besieged[src + 2] * a + 190 * (255 - a)) / 255); png[dst + 3] = 255;
                    }
                Directory.CreateDirectory(outDir);
                File.WriteAllBytes(Path.Combine(outDir, "flat-era3-siege.png"), OrbisRasterCodec.RGBA8(1400, 1400, png));
            }
        }
        if (outDir == null) return;
        Directory.CreateDirectory(outDir);
        foreach (var (name, data) in new[] { ("far", far), ("near", CityMapRaster.Render(c, layout, 1400, half, true)) })
        {
            int n = name == "far" ? size : 1400;
            var png = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int src = ((n - 1 - y) * n + x) * 4, dst = (y * n + x) * 4; int a = data[src + 3];
                    // over the colour of open country, as it will sit on the terrain
                    png[dst] = (byte)((data[src] * a + 214 * (255 - a)) / 255); png[dst + 1] = (byte)((data[src + 1] * a + 222 * (255 - a)) / 255);
                    png[dst + 2] = (byte)((data[src + 2] * a + 190 * (255 - a)) / 255); png[dst + 3] = 255;
                }
            File.WriteAllBytes(Path.Combine(outDir, $"flat-era{era}-{name}.png"), OrbisRasterCodec.RGBA8(n, n, png));
        }
    }

    // No building stands in another or in a wall: the real footprints (the models' own sizes) are compared.
    static void CheckNoClipping(CityGrowth c, CityLayout layout, int era)
    {
        var all = new List<(CityBuilding b, int lot)>();
        for (int l = 0; l < layout.Lots.Count; l++) foreach (var b in layout.Lots[l].Buildings) all.Add((b, l));
        var grid = new Dictionary<long, List<int>>();
        for (int i = 0; i < all.Count; i++)
        {
            long key = ((long)(int)Math.Floor(all[i].b.Centre.X / 90) << 32) ^ (uint)(int)Math.Floor(all[i].b.Centre.Y / 90);
            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
            list.Add(i);
        }
        int clashes = 0, inWall = 0; string first = null;
        for (int i = 0; i < all.Count; i++)
        {
            var (b, lot) = all[i];
            if (CityLayout.OnWall(c, b.Footprint)) { inWall++; first ??= $"{b.Kind} in a wall at {b.Centre}"; }
            int ci = (int)Math.Floor(b.Centre.X / 90), cj = (int)Math.Floor(b.Centre.Y / 90);
            for (int x = ci - 1; x <= ci + 1; x++)
                for (int y = cj - 1; y <= cj + 1; y++)
                    if (grid.TryGetValue(((long)x << 32) ^ (uint)y, out var list))
                        foreach (int j in list)
                        {
                            if (j <= i) continue;
                            var (o, otherLot) = all[j];
                            // terraced houses of one lot are joined on purpose
                            if (otherLot == lot && b.Kind == CityBuildingKind.Rowhouse && o.Kind == CityBuildingKind.Rowhouse) continue;
                            if (CityGeometry.ConvexOverlap(b.Footprint, o.Footprint)) { clashes++; first ??= $"{b.Kind} and {o.Kind} overlap at {b.Centre}"; }
                        }
        }
        Check(clashes == 0 && inWall == 0, $"era {era}: {clashes} pairs of buildings overlap, {inWall} stand in a wall" + (first == null ? "" : " (" + first + ")"));
    }

    static void CheckDry(CityGrowth c, CityLayout layout, int era)
    {
        foreach (var e in c.Graph.Edges)
            if (e.Alive && e.Class <= StreetClass.Street && !e.Bridge && c.Field.IsWater(CityPoint.Lerp(c.Graph.PA(e), c.Graph.PB(e), .5)))
                throw new InvalidOperationException($"era {era}: street {e.Id} ({e.Class}, era {e.Era}) runs through water at {CityPoint.Lerp(c.Graph.PA(e), c.Graph.PB(e), .5)}");
        int wet = 0, total = 0, onRoad = 0;
        foreach (var lot in layout.Lots)
            foreach (var b in lot.Buildings)
            {
                total++;
                var centre = CityGeometry.Centroid(b.Footprint);
                if (c.Field.IsBlocked(centre)) wet++;
                foreach (var p in b.Footprint)
                    foreach (int id in c.Graph.EdgesNear(p, p, 1))
                    {
                        var e = c.Graph.Edges[id];
                        if (e.Class == StreetClass.Rail) continue;
                        if (CityGeometry.SegmentDistance(p, c.Graph.PA(e), c.Graph.PB(e), out _) < c.Graph.RoadHalfWidth(e.Class) - .5) { onRoad++; goto next; }
                    }
                next:;
            }
        Check(total > 0 && wet <= total / 200, $"era {era}: {wet} of {total} buildings stand in water or on cliffs");
        Check(onRoad <= total / 100, $"era {era}: {onRoad} of {total} buildings stand on a road");
    }

    // ------------------------------------------------------------------ picture

    static void Render(CityGrowth c, CityLayout layout, string file)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var e in c.Graph.Edges)
        {
            if (!e.Alive || e.Class == StreetClass.Rail || e.Class == StreetClass.Trunk || e.Class == StreetClass.Expressway && e.Era < 5) continue;
            foreach (var p in new[] { c.Graph.PA(e), c.Graph.PB(e) })
            { if (CityPoint.Distance(p, c.Site.Centre) > c.Site.HalfExtent * .9) continue; minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
        }
        double side = Math.Max(Math.Max(maxX - minX, maxY - minY) + 600, 1600), cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
        int size = 1600; double mpp = side / size, ox = cx - side / 2, oy = cy - side / 2;
        var img = new byte[size * size * 4];
        void Px(int x, int y, (byte r, byte g, byte b) col) { if (x < 0 || y < 0 || x >= size || y >= size) return; int k = (y * size + x) * 4; img[k] = col.r; img[k + 1] = col.g; img[k + 2] = col.b; img[k + 3] = 255; }
        (byte, byte, byte) land = (245, 244, 240), urban = (238, 235, 229), water = (170, 211, 245), mount = (205, 228, 196), park = (197, 231, 201);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new CityPoint(ox + (x + .5) * mpp, oy + (y + .5) * mpp);
                int k = c.Field.Index(p);
                var col = land;
                if (k >= 0 && c.Field.Steep[k]) col = mount;
                Px(x, y, col);
            }
        void Fill(IReadOnlyList<CityPoint> poly, (byte, byte, byte) col)
        {
            double y0 = double.MaxValue, y1 = double.MinValue; foreach (var p in poly) { y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); }
            int j0 = Math.Max(0, (int)((y0 - oy) / mpp)), j1 = Math.Min(size - 1, (int)((y1 - oy) / mpp) + 1);
            var xs = new List<double>();
            for (int j = j0; j <= j1; j++)
            {
                double y = oy + (j + .5) * mpp; xs.Clear();
                for (int a = 0, b = poly.Count - 1; a < poly.Count; b = a++)
                { var p = poly[a]; var q = poly[b]; if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (y - p.Y) * (q.X - p.X) / (q.Y - p.Y)); }
                xs.Sort();
                for (int n = 0; n + 1 < xs.Count; n += 2)
                    for (int i = Math.Max(0, (int)Math.Ceiling((xs[n] - ox) / mpp - .5)); i <= Math.Min(size - 1, (int)Math.Floor((xs[n + 1] - ox) / mpp - .5)); i++) Px(i, j, col);
            }
        }
        void Line(CityPoint a, CityPoint b, double halfMetres, (byte, byte, byte) col, double minPx = .6)
        {
            double r = Math.Max(minPx, halfMetres / mpp);
            double ax = (a.X - ox) / mpp, ay = (a.Y - oy) / mpp, bx = (b.X - ox) / mpp, by = (b.Y - oy) / mpp;
            int i0 = (int)Math.Floor(Math.Min(ax, bx) - r), i1 = (int)Math.Ceiling(Math.Max(ax, bx) + r), j0 = (int)Math.Floor(Math.Min(ay, by) - r), j1 = (int)Math.Ceiling(Math.Max(ay, by) + r);
            var pa = new CityPoint(ax, ay); var pb = new CityPoint(bx, by);
            for (int j = Math.Max(0, j0); j <= Math.Min(size - 1, j1); j++)
                for (int i = Math.Max(0, i0); i <= Math.Min(size - 1, i1); i++)
                    if (CityGeometry.SegmentDistance(new CityPoint(i + .5, j + .5), pa, pb, out _) <= r) Px(i, j, col);
        }
        foreach (var block in layout.Blocks) Fill(block, urban);
        foreach (var lot in layout.Lots)
        {
            if (lot.Zone == CityZone.Park) { Fill(lot.Outline, park); continue; }
            if (lot.Frontage) Fill(lot.Outline, urban);
            (byte, byte, byte) col = lot.Zone switch
            {
                CityZone.Old or CityZone.Palace => (225, 214, 199), CityZone.Slab => (206, 205, 218), CityZone.Cbd => (176, 172, 194),
                CityZone.Industry => (226, 218, 232), CityZone.Suburb => (222, 217, 208), _ => (222, 217, 208)
            };
            foreach (var b in lot.Buildings)
            {
                if (lot.Zone == CityZone.Cbd) Fill(b.Footprint.Select(p => p + new CityPoint(7, 7)).ToList(), (190, 186, 196));
                Fill(b.Footprint, col);
            }
        }
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new CityPoint(ox + (x + .5) * mpp, oy + (y + .5) * mpp);
                int k = c.Field.Index(p);
                if (k >= 0 && c.Field.Water[k]) Px(x, y, water);
            }
        var order = new[] { StreetClass.Lane, StreetClass.Street, StreetClass.Trunk, StreetClass.Arterial, StreetClass.Expressway };
        (byte, byte, byte) Casing(StreetClass s) => s == StreetClass.Expressway ? ((byte)226, (byte)150, (byte)74) : s >= StreetClass.Arterial ? ((byte)236, (byte)198, (byte)110) : ((byte)214, (byte)214, (byte)214);
        (byte, byte, byte) Body(StreetClass s) => s == StreetClass.Expressway ? ((byte)251, (byte)191, (byte)119) : s >= StreetClass.Arterial ? ((byte)255, (byte)236, (byte)168) : ((byte)255, (byte)255, (byte)255);
        foreach (var cls in order)
            foreach (var e in c.Graph.Edges)
                if (e.Alive && e.Class == cls && cls != StreetClass.Lane) Line(c.Graph.PA(e), c.Graph.PB(e), c.Graph.RoadHalfWidth(cls) + 2.5, Casing(cls), 1.1);
        foreach (var cls in order)
            foreach (var e in c.Graph.Edges)
                if (e.Alive && e.Class == cls) Line(c.Graph.PA(e), c.Graph.PB(e), c.Graph.RoadHalfWidth(cls), Body(cls), cls == StreetClass.Lane ? .55 : .8);
        foreach (var e in c.Graph.Edges)
            if (e.Alive && e.Class == StreetClass.Rail) Line(c.Graph.PA(e), c.Graph.PB(e), 2, (150, 150, 150), .9);
        foreach (var w in c.Walls)
            if (!w.Demolished) for (int i = 0; i < w.Outline.Count; i++) Line(w.Outline[i], w.Outline[(i + 1) % w.Outline.Count], 5, (150, 118, 98), 1.2);
        if (c.Station.HasValue) Fill(CityGeometry.Quad(c.Station.Value, new CityPoint(1, 0), 60, 25), (218, 220, 224));
        // 500 m scale bar
        for (int x = 30; x < 30 + (int)(500 / mpp); x++) for (int y = size - 40; y < size - 34; y++) Px(x, y, (95, 99, 104));
        File.WriteAllBytes(file, OrbisRasterCodec.RGBA8(size, size, img));
    }
}
