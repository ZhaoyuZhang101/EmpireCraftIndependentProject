using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Orbis.Flat;

// --wall-portals [number of generated towns]. The oracle uses the original
// street graph, not the list of openings reported by the renderer.
internal static class WallPortalRegression
{
    static int checks, failures, cities, walls, crossings, bridges, gates, splitNodes, shoulders;
    static long elapsed;

    static void Check(bool ok, string why)
    {
        checks++;
        if (ok) return;
        failures++;
        if (failures<=20) Console.WriteLine("FAIL "+why);
    }

    sealed class Channel : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x>51 && x<68;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    static CityWall Ring(CityGrowth city, double x, double width, byte era, bool reversed=false)
    {
        var outline=CityGeometry.Quad(new CityPoint(x,0),new CityPoint(1,0),width,42).ToList();
        if(reversed)outline.Reverse();
        var wall=new CityWall{Outline=outline,Era=era};
        city.Walls.Add(wall);
        return wall;
    }

    static void Twins(int era)
    {
        var city=new CityGrowth(new CitySite { HalfExtent=330, Terrain=new Channel() }){Era=era};
        var g=city.Graph;
        g.PlanEra=era;
        byte age=(byte)(era==1?0:era);
        var near=Ring(city,0,43,age);
        var far=Ring(city,119,43,age,true);
        if(era>=2)Ring(city,0,23,age,true);
        var left=new CityPoint(0,0);
        var right=new CityPoint(119,0);
        g.Insert(left,right,StreetClass.Trunk,age);
        near.Gates.Add(new CityPoint(37,0));
        if(era==3)
        {
            // A bridge split exactly at a junction on the opposite wall.
            g.Split(g.Edges.Single(e=>e.Alive).Id,new CityPoint(76,0));
            g.Insert(new CityPoint(76,0),new CityPoint(88,15),StreetClass.Lane,age);
        }
        Check(CityBridgeSurvey.Build(g,era).Count==1,"missing test bridge");
        var before=g.Encode();
        var rings=CityStreetWallPlan.Build(city);
        Check(rings.Count==city.Walls.Count,"wrong number of active bridge rings");
        foreach(var ring in rings)
        {
            string id=$"twin E{era} rank={ring.Rank}";
            Check(ring.Portals.Count==1,id+" expected one measured gate");
            double half=g.PavedHalfWidth(StreetClass.Trunk);
            foreach(double y in new[]{-.99*half,0,.99*half})
            {
                var shift=new CityPoint(0,y);
                Check(!ring.Blocks(left+shift,right+shift,0,null),id+" open crossing blocked at y="+y);
                Check(ring.Blocks(left+shift,right+shift,15,null),id+" closed crossing leaked at y="+y);
            }
        }
        Check(before.SequenceEqual(g.Encode()) && near.Gates.Count==1 && far.Gates.Count==0,
            "survey modified saved graph or author marks");
        Check(rings[0].Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),"outer survey differs");
    }

    // A neighbouring rural chart keeps its own graph. A wall added by the
    // town must not cut its market road or a field lane with a solid panel.
    static void VillageApproaches()
    {
        for(int k=0;k<18;k++)
        {
            var site=new CitySite{HalfExtent=330,Terrain=new Terrain(0),Seed=(ulong)(335+k),
                RuralStage=k%3,Trade=(CountryTrade)(k%5)};
            site.AddTrunks(.1,3.2);
            int occupants=new[]{48,315,600,1177,1812,3200}[k%6];
            var neighbour=new CityGrowth(site);
            neighbour.Grow(0,occupants);
            var parcels=CityLayout.Build(neighbour);
            parcels.FinishApproaches(neighbour);
            var published=new CityVillageChart(site,default,new CityPoint(1,0),new CityPoint(0,1),occupants).Roads();
            var lanes=neighbour.Graph.Edges.Where(e=>e.Alive && e.Class<StreetClass.Expressway).ToArray();
            Check(lanes.Length==published.Length && lanes.All(e=>published.Any(r=>
                (neighbour.Graph.PA(e)-r.A).Length<.01 && (neighbour.Graph.PB(e)-r.B).Length<.01)),
                $"ghost gate on a retired survey arm at village {site.Seed}");
        }
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite {HalfExtent=330,Terrain=new Terrain(0)}){Era=0};
            var ring=Ring(city,0,56,0,reverse);
            var village=new CitySite {HalfExtent=170,Terrain=new Terrain(0),RuralStage=0,Seed=224};
            village.Trunks.Add(new[]{new CityPoint(0,0),new CityPoint(121,0)});
            var chart=new CityVillageChart(village,new CityPoint(-4,-16),new CityPoint(.95,.18),new CityPoint(-.18,.95));
            ring.VillageRoads=chart.Roads();
            var roads=ring.VillageRoads;
            var neighbour=new CityGrowth(village);
            neighbour.Grow(0,600);
            var parcels=CityLayout.Build(neighbour);
            parcels.FinishApproaches(neighbour);
            var publicLanes=neighbour.Graph.Edges.Where(e=>e.Alive && e.Class<StreetClass.Expressway).ToArray();
            CityPoint Project(CityPoint p)=>new CityPoint(-4,-16)+new CityPoint(.95,.18)*p.X+new CityPoint(-.18,.95)*p.Y;
            Check(roads.Length==publicLanes.Length && publicLanes.All(e=>roads.Any(r=>
                (r.A-Project(neighbour.Graph.PA(e))).Length<.01 && (r.B-Project(neighbour.Graph.PB(e))).Length<.01)),
                "host wall opened a guest road outside the occupied village");
            var before=city.Graph.Encode();
            var measured=CityStreetWallPlan.Build(city).Single();
            Check(measured.Portals.Count>=2,"village lanes lack doors");
            foreach(var road in roads)
            {
                Check(!measured.Blocks(road.A,road.B,0,null),"daytime village route blocked");
                if(CityGeometry.Contains(ring.Outline,road.A)==CityGeometry.Contains(ring.Outline,road.B))continue;
                Check(measured.Blocks(road.A,road.B,15,null),"unwatchable village approach");
                var side=(road.B-road.A).Normalized.Perp*(road.HalfWidth*.95);
                Check(!measured.Blocks(road.A+side,road.B+side,0,null) &&
                    !measured.Blocks(road.A-side,road.B-side,0,null),"village gate clips shoulders");
            }
            Check(before.SequenceEqual(city.Graph.Encode()),"duplicated a neighbouring village road");
            Check(measured.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),"rural gate zoom mismatch");
        }
    }

    // A short return at the coast crosses the lane twice. The original
    // perpendicular door normal was lost when its two intervals overlapped.
    static void PairedVillageGates()
    {
        var city=new CityGrowth(new CitySite {HalfExtent=620,Terrain=new Terrain(0)}) {Era=2};
        var graph=city.Graph;
        graph.PlanEra=2;
        var wall=new CityWall {Era=2, Outline=new List<CityPoint>{
            new CityPoint(385,-85),new CityPoint(492,-85),new CityPoint(492,159),
            new CityPoint(470.6,104.87),new CityPoint(472.41,90.43),
            new CityPoint(461.67,79.97),new CityPoint(453.81,88.53),
            new CityPoint(453.71,100.02),new CityPoint(391,140)}};
        city.Walls.Add(wall);
        var a=new CityPoint(452.42,81.1);
        var b=new CityPoint(475.52,85);
        graph.Insert(a,b,StreetClass.Lane,2);
        // A nearby historical mark forbids erasing the return altogether.
        wall.Gates.Add(new CityPoint(462.71,86));
        wall.Gates.Add(new CityPoint(462.71,98));
        var measured=CityStreetWallPlan.Build(city).Single();
        var side=(b-a).Normalized.Perp*(graph.PavedHalfWidth(StreetClass.Lane)*.95);
        for(int i=-1;i<=1;i++)
        {
            Check(!measured.Blocks(a+side*i,b+side*i,0,null),"short return clips a lane");
            Check(measured.Blocks(a+side*i,b+side*i,15,null),"merged lane doors leave a gap");
        }
    }

    sealed class Bank : ICityGroundLimits {
        public double D, Angle;
        public bool IsSteep(double x,double y)=>Math.Abs(CityPoint.Dot(new CityPoint(x,y),CityPoint.FromAngle(Angle)))>D-2;
        public bool IsWater(double x,double y)=>CityPoint.Dot(new CityPoint(x,y),CityPoint.FromAngle(Angle).Perp)>54;
        public bool StopRoad(double x,double y)=>IsWater(x,y)||IsSteep(x,y);
    }

    // The headland is clear on the town boundary but the first few
    // metres of the tangent can still dip into a shallow inlet.
    sealed class CoastalInlet : ICityGroundLimits
    {
        public CityPoint Normal;
        public double Lip,Height;
        public bool IsWater(double x,double y)
        {
            var p=new CityPoint(x,y);
            double along=CityPoint.Dot(p,Normal);
            return along>5 && along<Lip && CityPoint.Dot(p,Normal.Perp)>Height;
        }
        public bool IsSteep(double x,double y)=>Math.Abs(CityPoint.Dot(new CityPoint(x,y),Normal))>99;
        public bool StopRoad(double x,double y)=>IsWater(x,y)||IsSteep(x,y);
    }

    static void InletStockades()
    {
        for(int i=0;i<8;i++)
        foreach(int lip in new[]{94,96,98})
        foreach(int height in new[]{115,118,121})
        {
            var n=CityPoint.FromAngle(.04+i*Math.PI/4);
            var bank=new CoastalInlet{Normal=n,Lip=lip,Height=height};
            var site=new CitySite{Terrain=bank,HalfExtent=320};
            var side=n.Perp;
            var q=n*102;
            var east=new CityTwinJoin{OtherKey=1,Owner=false,Across=n,Centre=q,
                Start=q-side*75,End=q+side*122};
            // The opposite bank flares round an existing hamlet. Leave
            // the 51 degree survey intact but require a tangent outer course.
            if(i%2!=0)
                east.StartBank=Enumerable.Range(0,7).Select(k=>east.Start-n*(4*k)-side*(5*k)).ToArray();
            var west=new CityTwinJoin{OtherKey=2,Owner=true,Across=n*(-1),Centre=q*(-1),
                Start=q*(-1)+side*55,End=q*(-1)-side*40};
            site.Twins=new[]{east,west};
            var city=new CityGrowth(site);
            city.Grow(0,600);
            var ring=CityStreetWallPlan.Build(city)[0];
            string id=$"inlet angle={i} lip={lip} height={height}";
            Check(ring.Wall.Twins.Length==2,id+" lost one neighbour");
            foreach(var join in new[]{east,west})
            {
                var at=join.Centre;
                var d=join.Across*5;
                Check(ring.Portals.Count(p=>(p.Centre-at).Length<.03)==1 &&
                    !ring.Blocks(at-d,at+d,0,null) && ring.Blocks(at-d,at+d,15,null),
                    id+" missing or blocked common door");
            }
            if(east.StartBank.Length>0)
            {
                int at=ring.Spans.FindIndex(s=>(s.A-east.Start).Length<.001);
                var direction=n*(-1);
                bool smooth=at>=0;
                for(int j=1;smooth && j<=ring.Spans.Count;j++)
                {
                    var span=ring.Spans[(at+ring.Spans.Count-j)%ring.Spans.Count];
                    var edge=(span.A-span.B).Normalized;
                    if(CityPoint.Dot(direction,edge)<Math.Cos((j==1?8:12)*Math.PI/180))smooth=false;
                    if((span.A-east.Start).Length>12)break;
                    direction=edge;
                }
                Check(smooth,id+" sharp turn in the outer wall at a shared divider");
                Check((east.StartBank[1]-east.Start+n*4+side*5).Length<.001,id+" modified neighbour survey");
            }
            bool Clear(CityPoint a,CityPoint b)
            {
                int steps=Math.Max(1,(int)Math.Ceiling((a-b).Length*10));
                for(int k=0;k<=steps;k++)
                {
                    var p=CityPoint.Lerp(a,b,(double)k/steps);
                    if(bank.IsWater(p.X,p.Y))return false;
                }
                return true;
            }
            var path=ring.Wall.Outline;
            Check(Enumerable.Range(0,path.Count).All(i=>Clear(path[i],path[(i+1)%path.Count])),
                id+" surveyed wall enters water");
            Check(ring.Spans.All(s=>Clear(s.A,s.B)),id+" rounded wall enters water");
        }
    }

    static void PairedStockades(){
        for(int i=0;i<84;i++){
            var a=i*.16; double r=88+i%43; double shift=-(i%3)*10;
            var site=new CitySite{Seed=(ulong)i, HalfExtent=450, Terrain=new Bank{D=r,Angle=a}};
            site.AddTrunks(a,a+Math.PI,a-1.58,a+1.5);
            CityTwinJoin Make(int dir){
                CityPoint axis=CityPoint.FromAngle(a)*dir;
                var q=axis*r+axis.Perp*(dir*shift);
                return new CityTwinJoin{OtherKey=dir,Owner=dir>0,Across=axis,Centre=q,Start=q-axis.Perp*31,End=q+axis.Perp*31};
            }
            site.Twins=new[]{Make(1),Make(-1)};
            var city=new CityGrowth(site);city.Grow(0,800);
            var ring=CityStreetWallPlan.Build(city)[0];
            var lots=CityLayout.Build(city);
            foreach(var twin in site.Twins){
                var p=twin.Centre;var id=$"{i}/{twin.OtherKey}";
                Check(ring.Wall.Twins.Contains(twin),"missing wall "+id);
                Check(ring.Portals.Count(x=>CityPoint.Distance(p,x.Centre)<.02)==1,"central door "+id);
                Check(city.Graph.FindNode(p,.03)>=0,"approach "+id);
                Check(!ring.Blocks(p-twin.Across*4,p+twin.Across*4,0,null),"day "+id);
                Check(ring.Blocks(p-twin.Across*4,p+twin.Across*4,15,null),"night "+id);
                foreach(var e in new[]{twin.Start,twin.End})
                {
                    int j=ring.Spans.FindIndex(s=>CityPoint.Distance(s.A,e)<.025);
                    Check(j>=0,"corner "+id);
                    if(j<0)continue;
                    var left=ring.Spans[(j+ring.Spans.Count-1)%ring.Spans.Count];var right=ring.Spans[j];
                    var face=twin.Across.Perp*(e.Equals(twin.Start)?-1:1);
                    var offset=twin.OnDivider(left.Centre)?right.StartOffset:left.EndOffset;
                    Check((offset-face).Length<.01,"mitre on a common curtain "+id);
                }
            }
            var houses=lots.Lots.SelectMany(l=>l.Buildings).ToArray();
            foreach(var span in ring.Spans)
            {
                if(span.Gate>=0)continue;
                foreach(var b in houses)
                {
                    var f=b.Footprint;
                    if(CityPoint.Distance(b.Centre,span.Centre)>17)continue;
                    for(int k=0;k<f.Length;k++)
                        Check(!CityGeometry.Intersect(span.A,span.B,f[k],f[(k+1)%f.Length],out _,out _),
                            "wall cuts roof "+i+" "+b.Centre);
                }
            }
        }
    }

    static void CountryPosts()
    {
        var village=new CitySite {HalfExtent=290,Terrain=new Terrain(0),RuralStage=1,Seed=74};
        village.Trunks.Add(new[]{new CityPoint(0,0),new CityPoint(150,0)});
        village.Trunks.Add(new[]{new CityPoint(0,0),new CityPoint(-150,0)});
        var city=new CityGrowth(village);
        city.Grow(0,215);
        var plan=CityLayout.Build(city);
        CountryPostClaim Claim(int residents,Func<CityPoint,int> tile) =>
            new CountryPostClaim(19,7,0x3f4e8f,residents,0,tile);
        plan.SurveyCountryPost(city,Claim(0,p=>19));
        Check(plan.CountryPost==null,"abandoned village staffed a road post");
        plan.SurveyCountryPost(city,Claim(215,p=>-1));
        Check(plan.CountryPost==null,"post landed in a different province");
        var permit=Claim(215,p=>p.X<=90 && p.X>=-90?19:-1);
        var before=city.Graph.Encode();
        plan.SurveyCountryPost(city,permit);
        var post=plan.CountryPost;
        Check(post!=null,"no country post on settled land");
        if(post==null)return;
        Check(post.Province==19 && post.Realm==7 && post.Tile==19,"wrong post owner");
        Check(post.Footprint.All(p=>p.X>=-90 && p.X<=90),"post straddles land boundary");
        Check(!city.Graph.InPaving(post.Centre,3.5) && city.Graph.InPaving(post.Road,.03),"post path is disconnected");
        foreach(var lot in plan.Lots)
        {
            if(lot.Zone==CityZone.Field)Check(!CityGeometry.ConvexOverlap(lot.Outline,post.Footprint),"post in wheat");
            foreach(var b in lot.Buildings)Check(!CityGeometry.ConvexOverlap(b.Footprint,post.Footprint),"post in a building");
        }
        plan.SurveyCountryPost(city,permit);
        Check(post.Centre.Equals(plan.CountryPost?.Centre??default) && before.SequenceEqual(city.Graph.Encode()),
            "survey is not replayable or changed the public graph");
        Check(CountryLookout.Shift(5.99)!=CountryLookout.Shift(6) &&
            CountryLookout.Shift(17.99)!=CountryLookout.Shift(18),"lookout failed to hand over");
        var isolated=new CityGrowth(new CitySite{HalfExtent=220,Terrain=new Terrain(0)});
        var empty=new CityLayout();
        empty.SurveyCountryPost(isolated,permit);
        Check(empty.CountryPost==null,"unserved land received an isolated post");
        isolated.Era=0;
        isolated.Graph.Insert(new CityPoint(-79,40),new CityPoint(82,40),StreetClass.Lane,0);
        empty.SurveyCountryPost(isolated,permit);
        Check(empty.CountryPost==null,"a detached road was mistaken for a village route");
        var beforeInk=CityMapRaster.Render(city,plan,448,193,true);
        plan.SurveyCountryPost(city,null);
        var without=CityMapRaster.Render(city,plan,448,193,true);
        Check(!beforeInk.SequenceEqual(without),"missing country post on the regional map");
    }

    static void Edges()
    {
        var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=2};
        var g=city.Graph;
        g.PlanEra=2;
        var wall=Ring(city,0,50,2);
        wall.Gates.Add(new CityPoint(46,0));
        wall.Gates.Add(new CityPoint(45,13));
        foreach(int y in new[]{0,13})
            g.Insert(new CityPoint(0,y),new CityPoint(99,y),StreetClass.Street,2);
        g.Insert(new CityPoint(-100,30),new CityPoint(-10,-30),StreetClass.Arterial,2);
        g.Insert(new CityPoint(0,0),new CityPoint(0,100),StreetClass.Rail,2);
        g.Insert(new CityPoint(0,0),new CityPoint(0,-100),StreetClass.Expressway,2);
        g.Insert(new CityPoint(16,0),new CityPoint(16,-100),StreetClass.Street,2);
        g.Kill(e=>e.Alive && g.PA(e).X==16 && g.PB(e).X==16);
        var ring=CityStreetWallPlan.Build(city).Single();
        Check(ring.Portals.Count==3,"separate nearby roads, exclude rail/expressway/dead edges");
        foreach(int y in new[]{0,13})
            Check(!ring.Blocks(new CityPoint(0,y),new CityPoint(99,y),0,null),"neighbouring portal suppressed");
        var a=new CityPoint(-100,30);
        var b=new CityPoint(-10,-30);
        foreach(int k in new[]{-1,0,1})
        {
            var offset=(b-a).Normalized.Perp*(g.PavedHalfWidth(StreetClass.Arterial)*k*.99);
            Check(!ring.Blocks(a+offset,b+offset,0,null),"oblique portal clips paving");
        }
        Check(ring.Blocks(default,new CityPoint(0,100),0,null),"rail cut a gate");
        Check(ring.Blocks(default,new CityPoint(0,-100),0,null),"expressway cut a gate");
        Check(ring.Blocks(new CityPoint(16,0),new CityPoint(16,-100),0,null),"dead edge cut a gate");
    }

    static void Seam()
    {
        var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=2};
        var g=city.Graph;
        g.PlanEra=2;
        var wall=Ring(city,0,42,2);
        var a=new CityPoint(-74,-74);
        var b=new CityPoint(0,0);
        g.Insert(a,b,StreetClass.Street,2);
        g.Split(g.Edges.Single().Id,wall.Outline[0]);
        g.Insert(new CityPoint(-42,2),new CityPoint(-42,21),StreetClass.Street,2);
        var ring=CityStreetWallPlan.Build(city).Single();
        Check(ring.Portals.Count==1,"vertex zero deduplication or parallel wall road");
        Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),"wrapped gate mismatch");
        Check(Math.Abs(ring.Spans.Sum(s=>s.Length)-ring.Length)<.0001,"wrapped intervals lost length");
    }

    // A narrow lane branches off the main road just inside a corner.
    // Fitting the throat only to the trunk clips the far side of the lane.
    static void ForkByStockade()
    {
        var city=new CityGrowth(new CitySite { HalfExtent=330, Terrain=new Terrain(0) }){Era=1};
        city.Walls.Add(new CityWall {Era=0,Outline=new List<CityPoint>{
            new CityPoint(-50.25,85.88),new CityPoint(-84.75,52.13),new CityPoint(-110,3.47),
            new CityPoint(85,-78),new CityPoint(81,75)}});
        var g=city.Graph;
        g.PlanEra=1;
        var fork=new CityPoint(-83.6,50.93);
        g.Insert(new CityPoint(-62.39,38),fork,StreetClass.Trunk,0);
        g.Insert(fork,new CityPoint(-108.37,66.01),StreetClass.Trunk,0);
        g.Insert(fork,new CityPoint(-59.91,86.65),StreetClass.Lane,1);
        var ring=CityStreetWallPlan.Build(city).Single();
        var gate=ring.Portals.Single();
        foreach(var edge in g.Edges)
        {
            var a=g.PA(edge); var b=g.PB(edge);
            if(CityGeometry.Contains(ring.Wall.Outline,a)==CityGeometry.Contains(ring.Wall.Outline,b))continue;
            var axis=(b-a).Normalized;
            double d=CityPoint.Dot(axis,gate.Outside);
            double travel=CityPoint.Dot(gate.Centre-a,gate.Outside)/d;
            var p=a+axis*travel;
            double remaining=gate.Width*.5-Math.Abs(CityPoint.Dot(p-gate.Centre,gate.Along));
            double clear=remaining*Math.Abs(d)-.94*Math.Abs(CityPoint.Dot(axis,gate.Along));
            Check(clear>=g.PavedHalfWidth(edge.Class),"Shared gate clips the "+edge.Class+" approach");
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),
                "Shared timber gate failed to open or close over "+edge.Class);
        }
    }

    // In the E2 river district a single lane turns just after entering a
    // projecting return. Its two distinct edges leave on opposite sides of
    // their shared vertex, so a chord along the lane cannot close either end.
    static void BentLane()
    {
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite { HalfExtent=260, Terrain=new Terrain(0) }){Era=2};
            CityPoint P(double x,double y)=>new CityPoint(x-441,y-91);
            var wall=new CityWall{Era=2,Outline=new List<CityPoint>{
                P(459.12,81.86),P(453.67,89.66),P(453.66,105.76),P(449.9,126.3),P(420,150),
                P(410,47),P(523,45),P(507,135),P(472.58,97.7),P(465.75,83.79),P(463.66,82.12)}};
            if(reverse)wall.Outline.Reverse();
            city.Walls.Add(wall);
            var graph=city.Graph;graph.PlanEra=2;
            var start=P(447.76,110.06); var elbow=P(454.06,97.74); var end=P(458.28,76.26);
            graph.Insert(start,elbow,StreetClass.Lane,2);
            graph.Insert(elbow,end,StreetClass.Lane,2);
            graph.Insert(P(448.24,86.95),P(447.23,92.55),StreetClass.Street,2);
            graph.Insert(P(447.23,92.55),P(446.99,103.66),StreetClass.Street,2);
            graph.Insert(P(446.99,103.66),P(444.27,116.97),StreetClass.Street,2);
            var before=graph.Encode();
            var ring=CityStreetWallPlan.Build(city).Single();
            Check(ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),"bent lane map and street disagree");
            Check(graph.Encode().SequenceEqual(before),"gate survey moved the lane");
            foreach(var e in graph.Edges.Where(r=>r.Alive))
            {
                var a=graph.PA(e);var b=graph.PB(e);
                var u=(b-a).Normalized;var verge=u.Perp*(graph.PavedHalfWidth(e.Class)*.95);
                Check(!ring.Blocks(a,b,0,null) && !ring.Blocks(a+verge,b+verge,0,null) &&
                    !ring.Blocks(a-verge,b-verge,0,null),"bent lane clips a verge "+e.Id);
                if(e.Class!=StreetClass.Lane)continue;
                Check(ring.Blocks(a,b,15,null),"bent lane misses a closed gate "+e.Id);
                Check(ring.Portals.Any(g=>CityGeometry.Intersect(a,b,g.Centre-g.Along*(g.Width*.5),
                    g.Centre+g.Along*(g.Width*.5),out _,out var f) &&
                    Math.Min(f,1-f)*g.Width*Math.Abs(CityPoint.Dot(u,g.Outside))>=graph.PavedHalfWidth(e.Class)),
                    "bent lane lost a shoulder "+e.Id);
            }
        }
    }

    static void Corners()
    {
        foreach(bool timber in new[]{false,true})
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{HalfExtent=330,Terrain=new Terrain(0)}){Era=timber?1:2};
            var wall=Ring(city,0,56,(byte)(timber?0:2),reverse);
            city.Graph.PlanEra=city.Era;
            city.Graph.Insert(default,new CityPoint(115,0),StreetClass.Trunk,1);
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            Check(CityPoint.Distance(gate.Centre,new CityPoint(56,0))<.001,"fairing moved a door");
            double outside=timber?1.30:2.30;
            foreach(var corner in wall.Outline)
                Check(ring.Spans.Min(s=>CityGeometry.SegmentDistance(corner,s.A,s.B,out _))>(timber?.52:1.05),
                    "uncut sharp corner at "+corner);
            for(int i=0;i<ring.Spans.Count;i++)
            {
                var a=ring.Spans[i];var b=ring.Spans[(i+1)%ring.Spans.Count];
                if(a.Gate>=0 || b.Gate>=0)continue;
                Check(CityPoint.Dot(a.Outside,b.Outside)>.88,"hard turn at "+a.B);
                foreach(double z in new[]{-outside,0,outside})
                {
                    var u=(a.Trace(1,z)-a.Trace(.999,z)).Normalized;
                    var v=(b.Trace(.001,z)-b.Trace(0,z)).Normalized;
                    Check(CityPoint.Dot(u,v)>.985,"crease on parapet at "+a.B);
                    double step=timber?.5:2;
                    double length=a.Course(z,step,out var offset,out var pitch);
                    b.Course(z,step,out var next,out var following);
                    Check(length>0 && Math.Abs(offset+length-next)<1e-6 &&
                        Math.Abs(pitch-following)<1e-6 && Math.Abs(pitch-step)<.03,"merlon pitch reset at "+a.B);
                }
            }
        }
    }

    sealed class Terrain : ICityGroundLimits
    {
        readonly int style;
        readonly double offset;
        public Terrain(int seed){style=seed%4;offset=seed%17-8;}
        public bool IsWater(double x,double y) => style switch
        {
            0=>false,
            1=>Math.Abs(y+55+offset+Math.Sin(x/26)*9)<4.2,
            2=>Math.Abs(y-.45*x)>79+Math.Sin(x/53)*12 || x>166,
            _=>Math.Abs(x-89+offset+Math.Sin(y/38)*7)<9 || y<-170
        };
        public bool IsSteep(double x,double y)=>style!=0 && (x<-227 || y>199+.35*x);
        public bool StopRoad(double x,double y)=>IsSteep(x,y) || style==2 && IsWater(x,y);
    }

    sealed class Headland : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x*x/(112*112)+(y+.32*x)*(y+.32*x)/(85*85)>1;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    static void Shoreline()
    {
        var site=new CitySite {Terrain=new Headland(),Seed=777,Form=CityForm.Organic,HalfExtent=810,FoundingScale=2.5};
        site.AddTrunks(.3,1.8,3.55,4.7);
        var city=new CityGrowth(site);
        city.Grow(0,550);
        city.Grow(1,1000);
        city.Grow(2,6000);
        var wall=city.Walls.First(w=>w.Era==2 && !w.Demolished);
        var p=wall.Outline;
        foreach(var at in wall.RingStreet)
        {
            double gap=double.MaxValue;
            for(int i=0;i<p.Count;i++)gap=Math.Min(gap,CityGeometry.SegmentDistance(at,p[i],p[(i+1)%p.Count],out _));
            Check(gap>city.Graph.PavedHalfWidth(StreetClass.Street)+1.9,"wall occupies coastal ring street at "+at);
        }
        for(int i=0;i<p.Count;i++)
        {
            var a=p[i];var b=p[(i+1)%p.Count];
            int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length));
            for(int j=0;j<steps;j++)
            {
                var q=CityPoint.Lerp(a,b,(double)j/steps);
                Check(!site.Terrain.IsWater(q.X,q.Y),"coast wall over water at "+q);
            }
        }
    }

    // Compare every rendered chord with the actual section on the inside,
    // centre and outside of the curve. Length alone misses short sharp turns.
    static void CurvedCourses(CityStreetWallPlan ring,string id)
    {
        double width=ring.Timber?1.30:2.30;
        foreach(bool detail in new[]{false,true})
        {
            double worst=0;
            int steps=0,straight=0;
            foreach(var span in ring.Spans)
            {
                if(span.Gate>=0)continue;
                int count=span.SurfaceSteps(width,detail);
                if(!span.Bends && count!=1)straight++;
                steps+=count;
                for(int j=-2;j<=2;j++)
                {
                    double z=j*.5*width;
                    var a=span.Trace(0,z);
                    for(int i=1;i<=count;i++)
                    {
                        var b=span.Trace((double)i/count,z);
                        for(int k=1;k<=3;k++)
                        {
                            var p=span.Trace((i-1+k*.25)/count,z);
                            worst=Math.Max(worst,CityPoint.Distance(p,CityPoint.Lerp(a,b,k*.25)));
                        }
                        a=b;
                    }
                }
            }
            Check(straight==0 && steps>0,id+" invalid steps on a straight wall");
            Check(worst<=(detail?.010:.030)+1e-7,$"{id} detail={detail} wall chord error={worst*1000:F2}mm");
        }
    }

    // Four-metre coastal samples and the grazing Street from the archived
    // radial district #66. The original wall is dry; a 23.95 m chord joining
    // its two openings crosses both isolated wet pixels in the creek.
    sealed class LegacyInlet : ICityGroundLimits
    {
        static readonly CityPoint[] water={new(-54,-126),new(-46,-122),new(-42,-118),
            new(-38,-114),new(-34,-110)};
        public bool IsWater(double x,double y)
        {
            double weight=0;
            foreach(var p in water)
                weight+=Math.Max(0,1-Math.Abs(x-p.X)/4)*Math.Max(0,1-Math.Abs(y-p.Y)/4);
            return weight>=.5;
        }
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    static void LegacyCurtain66()
    {
        foreach(bool reversed in new[]{false,true})
        {
            var land=new LegacyInlet();
            var city=new CityGrowth(new CitySite{Terrain=land,HalfExtent=360,Centre=new CityPoint(-60,-149)}){Era=2};
            var outline=new List<CityPoint>{new(-28.6,-112.06),new(-37.51,-121.58),new(-48.54,-129.84),
                new(-57.89,-129.18),new(-57.89,-123.57),new(-44.9,-114.9),new(-36.33,-102.49),
                new(-38,-86),new(-85,-84),new(-88,-167),new(16,-166),new(19,-81)};
            if(reversed)outline.Reverse();
            city.Walls.Add(new CityWall{Outline=outline,Era=2});
            var g=city.Graph;g.PlanEra=2;
            var a=new CityPoint(-57.79,-135.04);var b=new CityPoint(-29.09,-116.83);
            g.Insert(a,b,StreetClass.Street,2);
            var bytes=g.Encode();
            var ring=CityStreetWallPlan.Build(city).Single();
            Check(ring.Portals.Count==2 && ring.Portals.All(p=>p.Compact && p.Width>6 && p.Width<8),
                "legacy #66 merged a pair of waterfront gates");
            Check(ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)) &&
                bytes.SequenceEqual(g.Encode()),"coastal opening moved the road or map");
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),"legacy #66 open or closed gate");
            foreach(var span in ring.Spans)
            {
                int steps=(int)Math.Ceiling(span.Length*8);
                bool dry=true;
                for(int i=0;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(span.A,span.B,(double)i/steps);
                    if(land.IsWater(p.X,p.Y))dry=false;
                }
                Check(dry,$"legacy #66 submerged curtain {span.A} to {span.B}");
            }
        }
    }

    static void Sample(int seed)
    {
        int era=(seed/4)%4;
        var site=new CitySite{ Form=(CityForm)(seed%3), Seed=(ulong)seed, HalfExtent=620,
            Terrain=new Terrain(seed), IsCapital=seed%6==2, FoundingScale=seed%6==2?1.8:1 };
        double theta=seed*.73;
        site.AddTrunks(theta,theta+1.38,theta+2.87,theta+4.38);
        var city=new CityGrowth(site);
        city.Grow(0,600);
        if(era>=1)city.Grow(1,1500);
        if(era>=2)city.Grow(2,3214+seed%9*320);
        if(era>=3)city.Grow(3,16400);
        var g=city.Graph;
        var time=Stopwatch.GetTimestamp();
        var rings=CityStreetWallPlan.Build(city);
        elapsed+=Stopwatch.GetTimestamp()-time;
        cities++;
        foreach(var ring in rings)
        {
            walls++;
            var id=$"seed={seed} E{era} rank={ring.Rank}";
            gates+=ring.Portals.Count;
            if(seed<=96)CurvedCourses(ring,id);
            if(ring.Rank==0)
                Check(ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),id+" far/near discrepancy");
            Check(Math.Abs(ring.Spans.Sum(s=>s.Length)-ring.Length)<.0001,id+" perimeter");
            bool forward=true;
            for(int j=0;j<ring.Spans.Count;j++)
            {
                var span=ring.Spans[j];
                if(span.Gate>=0)continue;
                double z=ring.Timber?1.3:2.3;
                double a=span.Course(-z,2,out _,out var inner);
                double b=span.Course(z,2,out _,out var outer);
                if(!(a>0 && b>0 && inner>0 && outer>0 &&
                    CityPoint.Dot(span.StartOffset,span.Outside)>0 && CityPoint.Dot(span.EndOffset,span.Outside)>0))
                {forward=false;break;}
            }
            Check(forward,id+" inside of bend folded back");
            foreach(var gate in ring.Portals)
            {
                var start=gate.Centre-gate.Outside*.18;
                var end=gate.Centre+gate.Outside*.18;
                Check(gate.Width>1 && !ring.Blocks(start,end,0,null) && ring.Blocks(start,end,1<<gate.Face,null),
                    id+" invalid door "+gate.Centre);
                var half=gate.Along*(gate.Width*.5);
                foreach(int k in g.EdgesNear(gate.Centre-half,gate.Centre+half,.05))
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(!CityGeometry.Intersect(gate.Centre-half,gate.Centre+half,a,b,out _,out _))continue;
                    Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,1<<gate.Face,null),
                        id+" sidestreet obstructed by a jamb or missed a closed door at edge="+k);
                }
            }
            var outline=ring.Wall.Outline;
            for(int i=0;i<outline.Count;i++)
            {
                var p=outline[i];var q=outline[(i+1)%outline.Count];
                foreach(int k in g.EdgesNear(p,q,.05))
                {
                    var e=g.Edges[k];
                    if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(!CityGeometry.Intersect(a,b,p,q,out var t,out _))continue;
                    var at=CityPoint.Lerp(a,b,t);
                    var u=(b-a).Normalized;
                    // An independent side test excludes streets which merely
                    // meet the wall from the inside or follow its tangent.
                    if(CityGeometry.Contains(outline,at-u*.12)==CityGeometry.Contains(outline,at+u*.12))continue;
                    double length=CityPoint.Distance(a,b);
                    if(Math.Min(t,1-t)*length<.13)
                    {
                        int node=t<.5?e.A:e.B;
                        bool inner=false,outer=false;
                        foreach(int j in g.Nodes[node].Edges)
                        {
                            var other=g.Edges[j];
                            if(!other.Alive || other.Class>=StreetClass.Expressway)continue;
                            var next=g.P(other.A==node?other.B:other.A);
                            var s=at+(next-at).Normalized*.12;
                            if(CityGeometry.SegmentDistance(s,p,q,out _)<.001) continue;
                            if(CityGeometry.Contains(outline,s))inner=true;
                            else outer=true;
                        }
                        if(!(inner && outer))continue;
                        splitNodes++;
                    }
                    else
                    {
                        // The road turns at the next junction. Test only its
                        // actual paved reach through both sides of the portal.
                        var from=at-u*Math.Min(5,t*length);
                        var to=at+u*Math.Min(5,(1-t)*length);
                        var verge=u.Perp*(g.PavedHalfWidth(e.Class)*.95);
                        bool clear=!ring.Blocks(from+verge,to+verge,0,null) &&
                            !ring.Blocks(from-verge,to-verge,0,null);
                        Check(clear,$"{id} jamb clips paving {e.Class} edge={e.Id} at={at}");
                        shoulders++;
                    }
                    crossings++;
                    if(e.Bridge)bridges++;
                    Check(!ring.Blocks(a,b,0,null),$"{id} blocked {e.Class} edge={e.Id} at={at} bridge={e.Bridge}");
                }
            }
        }
    }

    // The last seven metres used to follow the diagonal lane even when a
    // continuous street inside the curtain could give the landing a square tee.
    // Exercise both windings, both directions of travel and a reserved plot.
    static void QuayApproach()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int side in new[]{-1,1})
        foreach(bool main in new[]{false,true})
        foreach(bool split in new[]{false,true})
        foreach(bool blocked in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,46,2,reverse);
            var centre=new CityPoint(46,0);
            var inside=new CityPoint(39,-5.7*side);
            var tip=CityPoint.Lerp(inside,centre,1.05);
            g.Insert(new CityPoint(39,-32),new CityPoint(39,32),main?StreetClass.Arterial:StreetClass.Street,2);
            g.Generation=7;
            g.Insert(reverse?tip:inside,reverse?inside:tip,StreetClass.Lane,1);
            if(split)
            {
                var arm=g.Edges.Single(e=>e.Alive && e.Class==StreetClass.Lane);
                g.Split(arm.Id,CityPoint.Lerp(inside,centre,.87));
            }
            g.Generation++;
            var layout=new CityLayout();
            if(blocked)
                layout.Facilities.Add(new CityBuilding{Kind=CityBuildingKind.Watchtower,
                    Footprint=CityGeometry.Quad(new CityPoint(42,1.65*side),new CityPoint(1,0),.47,.42)});
            var before=g.Encode();
            var first=CityStreetWallPlan.Build(city).Single().Portals.Single();
            Check(first.WaterGate && (first.Centre-centre).Length<.01,"wrong shoreline fixture");
            layout.FinishApproaches(city);
            if(blocked)
            {
                Check(g.Encode().SequenceEqual(before),"relocated a quay road through a reserved plot");
                continue;
            }
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            var last=g.Edges.SingleOrDefault(e=>e.Alive && e.Class==StreetClass.Lane && (g.Degree(e.A)==1 || g.Degree(e.B)==1));
            Check(last!=null && (!split || g.Edges.Count(e=>e.Alive && e.Class==StreetClass.Lane)==1),"split survey lane not aligned to the quay");
            if(last==null)continue;
            var a=g.PA(last);var b=g.PB(last);
            Check(gate.WaterGate && (gate.Centre-centre).Length<.01 &&
                Math.Abs(CityPoint.Dot(gate.Along,(b-a).Normalized))<1e-6 &&
                CityGeometry.SegmentDistance(gate.Centre,a,b,out _)<.01,
                $"diagonal stone threshold {a}..{b} at {gate.Centre}");
            int junction=g.FindNode(new CityPoint(39,0),.01);
            Check(last.Born==7 && last.Era==1 && junction>=0 && g.Degree(junction)==3,
                "lost the original street age or inner intersection");
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),"gate bypass at the quay");
            var delivered=g.Encode();
            Check(layout.FinishApproaches(city)==0 && delivered.SequenceEqual(g.Encode()),
                "shore road drifted on second print");
            foreach(bool detail in new[]{false,true})
                Check(CityStreetInk.Trace(g,detail,layout).Any(s=>s.Edge==last.Id)==(main || detail),
                    "quay should follow the visibility of the receiving street");
        }
    }

    static bool CanWalk(CityStreetGraph g,int start,CityPoint target)
    {
        int destination=g.FindNode(target,.01);
        if(start<0 || destination<0)return false;
        var seen=new bool[g.Nodes.Count];
        var visit=new Queue<int>();
        seen[start]=true;
        visit.Enqueue(start);
        while(visit.Count>0)
        {
            int node=visit.Dequeue();
            if(node==destination)return true;
            foreach(var k in g.Nodes[node].Edges)
            {
                var e=g.Edges[k];
                if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                int other=e.A==node?e.B:e.A;
                if(seen[other])continue;
                seen[other]=true;
                visit.Enqueue(other);
            }
        }
        return false;
    }

    // A junction opposite the wall can consist of several connected
    // fragments. The street behind it is still the same public frontage.
    static void InterruptedQuay()
    {
        foreach(int kind in new[]{0,1,2,3,4,5})
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,46,2,reverse);
            CityPoint P(double x,double y)=>new CityPoint(46+x,y*sign);
            void Road(CityPoint a,CityPoint b,StreetClass cls)
                =>g.Insert(reverse?b:a,reverse?a:b,cls,1);
            var centre=P(0,0);
            var source=P(-7,-10);
            var end=P(2,20d/7);
            var cls=StreetClass.Lane;
            if(kind==5)
            {
                var belt=new[]{P(-7,-30),P(-7,-5),P(-6.9,-2.8),P(-7,2.4),P(-7,30)};
                for(int i=1;i<belt.Length;i++)Road(belt[i-1],belt[i],StreetClass.Street);
            }
            else Road(P(-7,-30),P(-7,30),StreetClass.Street);
            switch(kind)
            {
                case 0: // A side alley splits the ring between the old tee and the perpendicular.
                    Road(P(-20,9),P(-7,-3.2),StreetClass.Lane);
                    break;
                case 1: // Staggered intersection with a second, sub-metre split.
                    source=P(-6.6,-5.6);
                    end=P(1.32,1.12);
                    cls=StreetClass.Trunk;
                    Road(P(-25,-24),source,cls);
                    Road(P(-7,-6.5),P(-7,-5.2),StreetClass.Street);
                    Road(P(-4,-25),source,StreetClass.Lane);
                    break;
                case 2: // The last fork ends only one metre behind the sill.
                    source=P(-1,1.1);
                    end=P(3,-3.3);
                    Road(P(-7,-1.6),source,StreetClass.Lane);
                    Road(P(-7,7.7),source,StreetClass.Lane);
                    break;
                case 3: // A nearly coincident old cut must not pull the sill sideways.
                    Road(P(-18,-.04),P(-7,-.04),StreetClass.Lane);
                    break;
                case 4: // A second junction before the turn is wider than the verge.
                    source=P(-8,6.2);
                    end=P(2,-1.55);
                    Road(P(-10,9),source,StreetClass.Lane);
                    Road(P(-7,5.3),source,StreetClass.Lane);
                    break;
                case 5: // A wide inner junction crowds the first fork position.
                    source=P(-3.45,1.21);
                    end=P(3,-3*1.21/3.45);
                    cls=StreetClass.Trunk;
                    Road(P(-7,-5),source,StreetClass.Street);
                    Road(P(-7,2.4),source,StreetClass.Trunk);
                    Road(P(-25,-37),P(-7,-5),StreetClass.Street);
                    break;
            }
            g.Generation=17;
            Road(source,end,cls);
            var layout=new CityLayout();
            var surveyed=CityStreetWallPlan.Build(city).Single();
            var printed=surveyed.Portals.Single();
            if(kind==3 || kind==5)
            {
                // Once the curtain is built, a later split or a new branch
                // must fit the original stonework, not rotate the arch.
                if(kind==5)
                {
                    var historic=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=2};
                    Ring(historic,0,46,2,reverse);
                    historic.Graph.PlanEra=2;
                    historic.Graph.Insert(P(-14,0),P(2,0),StreetClass.Trunk,0);
                    surveyed=CityStreetWallPlan.Build(historic).Single();
                }
                city.Walls[0].Streetside=surveyed;
                city.Walls[0].PublishedAt=g.Generation;
            }
            layout.FinishApproaches(city);
            var ring=CityStreetWallPlan.Build(city).Single();
            var door=ring.Portals.Single();
            var route=g.Edges.Where(e=>e.Alive && e.Born==17 &&
                CityGeometry.SegmentDistance(door.Centre,g.PA(e),g.PB(e),out _)<.001).ToArray();
            string label=$"quay junction {kind} reverse={reverse} side={sign}";
            Check(printed.WaterGate && door.WaterGate && route.Length==1 &&
                Math.Abs(CityPoint.Dot(door.Along,(g.PB(route[0])-g.PA(route[0])).Normalized))<1e-6,
                label+" skew approach");
            if(route.Length!=1)continue;
            var lane=route[0];var a=g.PA(lane);var b=g.PB(lane);
            int tip=g.Degree(lane.A)==1 ? lane.A:lane.B;
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null) &&
                lane.Class==cls && lane.Era==1 && g.Degree(tip)==1 &&
                CanWalk(g,tip,P(-7,-30)) && CanWalk(g,tip,P(-7,30)),
                label+" lost junction or gate");
            if(kind==3)Check(CanWalk(g,tip,P(-18,-.04)),label+" lost adjacent alley");
            var bytes=g.Encode();
            Check(layout.FinishApproaches(city)==0 && g.Encode().SequenceEqual(bytes),label+" unstable survey");
        }
    }

    static void QuayTail()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int side in new[]{-1,1})
        foreach(bool curve in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=220}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,46,2,reverse);
            CityPoint P(double x,double y)=>new CityPoint(46+x,side*y);
            var source=curve ? P(-10.8,-5.4) : P(-45,-38);
            var end=curve ? P(1.4,.7) : P(2,76d/45);
            if(curve)
            {
                var points=new[]{P(-19,-22),source,P(-7.3,1.6),P(-6.3,1.9),P(-6.4,2.4),P(-7.4,3.6),P(-15,12)};
                for(int i=1;i<points.Length;i++)
                    g.Insert(points[i-1],points[i],StreetClass.Street,1);
                g.Insert(P(-37,-18.5),source,StreetClass.Trunk,1);
            }
            else g.Insert(P(-45,-40),P(-45,0),StreetClass.Street,1);
            g.Generation=31;
            var cls=curve?StreetClass.Trunk:StreetClass.Lane;
            g.Insert(reverse?end:source,reverse?source:end,cls,1);
            var layout=new CityLayout();
            layout.FinishApproaches(city);
            var ring=CityStreetWallPlan.Build(city).Single();
            var door=ring.Portals.Single();
            string label=$"quay tail curve={curve} reverse={reverse} side={side}";
            var last=g.Edges.FirstOrDefault(e=>e.Alive && e.Born==31 &&
                (g.Degree(e.A)==1 || g.Degree(e.B)==1));
            Check(last!=null && door.WaterGate && last.Class==cls && last.Era==1 &&
                Math.Abs(CityPoint.Dot(door.Along,(g.PB(last)-g.PA(last)).Normalized))<1e-6 &&
                CityGeometry.SegmentDistance(door.Centre,g.PA(last),g.PB(last),out _)<.001,
                label+" road misses the perpendicular");
            if(!curve)Check(g.Edges.Any(e=>e.Alive && e.Born==31 &&
                CityGeometry.SegmentDistance(CityPoint.Lerp(source,end,.42),g.PA(e),g.PB(e),out _)<.001),
                label+" realigned an occupied block");
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && saved.SequenceEqual(g.Encode()),label+" unstable");
        }
    }

    // A later ring road can lie inside the original trunk's paving
    // for a whole block, then turn away a few metres before the gate.
    static void SharedQuay()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int side in new[]{-1,1})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=220}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,46,2,reverse);
            CityPoint P(double x,double y)=>new CityPoint(46+x,side*y);
            var origin=P(-39,36);
            var tip=P(2,-72d/39);
            g.Generation=2;
            g.Insert(reverse?tip:origin,reverse?origin:tip,StreetClass.Trunk,0);
            g.Insert(P(-44,38),origin,StreetClass.Street,1);
            g.Generation=5;
            var ring=new[]{origin,P(-40,34.5),P(-14,12.5),P(-10,7),P(-8,3.5),P(-7.5,1.1),P(-7,-3),P(-6,-27)};
            for(int j=1;j<ring.Length;j++)g.Insert(ring[j-1],ring[j],StreetClass.Street,2);
            var layout=new CityLayout();
            layout.FinishApproaches(city);
            var door=CityStreetWallPlan.Build(city).Single().Portals.Single();
            var exit=g.Edges.Single(e=>e.Alive && e.Born==2 && e.Class==StreetClass.Trunk &&
                (g.Degree(e.A)==1 || g.Degree(e.B)==1));
            Check(door.WaterGate && CityGeometry.SegmentDistance(door.Centre,g.PA(exit),g.PB(exit),out _)<.001 &&
                Math.Abs(CityPoint.Dot(door.Along,(g.PB(exit)-g.PA(exit)).Normalized))<1e-6,
                $"overlapping quay trunk reverse={reverse} side={side}");
            int start=g.FindNode(origin,.01);
            Check(start>=0 && g.Degree(start)>=2 && exit.Era==0 &&
                CanWalk(g,start,g.P(g.Degree(exit.A)==1?exit.A:exit.B)),"old quay connection lost");
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && g.Encode().SequenceEqual(saved),"shared quay not stable");
        }
    }

    // The last survey can either add a wicket at a corner, or combine
    // two neighbouring dead ends into a single broad gate. Publish that
    // masonry before fitting the streets. Reproduce both ring windings.
    static void QuayWickets()
    {
        foreach(bool pair in new[]{false,true})
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=3};
            var g=city.Graph;g.PlanEra=3;
            var wall=Ring(city,0,46,3,reverse);
            var plan=CityStreetWallPlan.Build(city,true).Single();
            plan.Portals.Clear();plan.Spans.Clear();
            CityPoint P(double x,double y)=>new CityPoint(46+x,sign*y);
            double w=pair?13.875:5.775;
            var points=new List<CityPoint>{P(0,-30)};
            if(!pair)points.AddRange(new[]{P(3.1,-6.8),P(1.7,-4.8)});
            points.AddRange(new[]{P(0,-w),P(0,w),P(0,30),P(-40,30),P(-40,-30)});
            if(reverse!=(sign<0))points.Reverse();
            for(int i=0;i<points.Count;i++)
            {
                var a=points[i];var b=points[(i+1)%points.Count];
                var along=(b-a).Normalized;
                var axis=along.Perp*(reverse?1:-1);
                bool door=((a+b)*.5-P(0,0)).Length<.001;
                const int section=0;
                if(door)plan.Portals.Add(new CityStreetWallPlan.Portal(P(0,0),along,axis,100,section,w*2,w,true,true));
                plan.Spans.Add(new CityStreetWallPlan.Span(a,b,axis,door?0:-1,section));
            }
            g.Insert(P(-7,-20),P(-7,20),StreetClass.Street,2);
            g.Generation=18;
            void Road(CityPoint a,CityPoint b)=>g.Insert(reverse?b:a,reverse?a:b,StreetClass.Trunk,1);
            if(pair)
            {
                Road(P(-7,-12),P(2,-5.9));
                Road(P(-7,-.8),P(2,8.9));
            }
            else
            {
                Road(P(-7,1.57),P(1.3,.26));
                plan.UnifyOpenings(g,city.Site.Terrain,new CityParcelIndex());
            }
            wall.Streetside=plan;wall.PublishedAt=g.Generation;
            var layout=new CityLayout();
            layout.FinishApproaches(city);
            var ring=CityStreetWallPlan.Build(city).Single();
            var entry=ring.Portals.Single(e=>e.WaterGate);
            string mode=$"wickets paired={pair} reverse={reverse} side={sign}";
            Check(ring.Portals.Count==(pair?1:2),mode+" wrong wicket count");
            var posts=new CityParcelIndex();
            CityStreetWallPlan.RoadFrontage(city,posts);
            int seen=0;
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Born!=18)continue;
                var a=g.PA(e);var b=g.PB(e);
                int tip=g.Degree(e.A)==1?e.A:e.B;
                double offset=CityPoint.Dot(g.P(tip)-entry.Centre,entry.Along);
                Check(e.Class==StreetClass.Trunk && e.Era==1 && g.Degree(tip)==1 &&
                    Math.Abs(CityPoint.Dot((b-a).Normalized,entry.Along))<1e-6 &&
                    Math.Abs(Math.Abs(offset)-(pair?w*.5:0))<.001 &&
                    !posts.Blocked(a,b,g.PavedHalfWidth(e.Class)) && ring.Blocks(a,b,15,null) && !ring.Blocks(a,b,0,null),
                    mode+$" not square or clipped post {a}..{b} door {entry.Centre}");
                Check(CanWalk(g,tip,P(-7,-20)) && CanWalk(g,tip,P(-7,20)),mode+" lost frontage");
                seen|=pair ? offset<0?1:2 : 1;
            }
            Check(seen==(pair?3:1),mode+" missing road");
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && saved.SequenceEqual(g.Encode()),mode+" changed on resurvey");
        }
    }

    // A later avenue sometimes runs up alongside an older approach and
    // ends in its paving. The two inbound arms must survive the common Y.
    static void ConvergingGateLanes()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        foreach(bool reserved in new[]{false,true})
        {
            CityPoint P(double x,double y)=>new CityPoint(46+x,y*sign);
            var historic=new CityGrowth(new CitySite{Terrain=new Terrain(0),HalfExtent=160}){Era=2};
            Ring(historic,0,46,2,reverse);
            historic.Graph.PlanEra=2;
            historic.Graph.Insert(P(-27,0),P(4,0),StreetClass.Trunk,0);
            var plan=CityStreetWallPlan.Build(historic,true).Single();
            var city=new CityGrowth(new CitySite{Terrain=new Terrain(0),HalfExtent=160}){Era=2};
            var wall=Ring(city,0,46,2,reverse);
            var g=city.Graph;g.PlanEra=2;
            var a=P(-7.84,1.77);var b=P(-8.7,-1.6);
            var lane=P(4.34,-.93);var side=P(-1.9,-3.2);
            g.Insert(P(-17,-34),b,StreetClass.Street,1);
            g.Insert(b,a,StreetClass.Street,1);
            g.Insert(a,P(-4.7,14.3),StreetClass.Street,1);
            g.Generation=12;
            g.Insert(reverse?lane:a,reverse?a:lane,StreetClass.Trunk,0);
            g.Generation=19;
            g.Insert(reverse?b:side,reverse?side:b,StreetClass.Arterial,2);
            wall.Streetside=plan;wall.PublishedAt=g.Generation;
            var feeder=g.Edges.Single(e=>e.Alive && e.Class==StreetClass.Arterial);
            if(reserved)g.GateApproaches=new HashSet<int>{feeder.Id};
            var layout=new CityLayout();
            layout.FinishApproaches(city);
            var ring=CityStreetWallPlan.Build(city).Single();
            var door=ring.Portals.Single();
            string label=$"paired throat reverse={reverse} side={sign}";
            if(reserved)
            {
                Check(feeder.Alive && g.Degree(g.FindNode(side,.01))==1,label+" moved a protected entrance");
                continue;
            }
            var last=g.Edges.Single(e=>e.Alive && e.Class==StreetClass.Trunk &&
                (g.Degree(e.A)==1 || g.Degree(e.B)==1));
            int tip=g.Degree(last.A)==1?last.A:last.B;
            int fork=last.A==tip?last.B:last.A;
            Check(last.Born==12 && last.Era==0 && g.Degree(fork)==3 &&
                Math.Abs(CityPoint.Dot((g.P(tip)-g.P(fork)).Normalized,door.Along))<1e-6 &&
                CityGeometry.SegmentDistance(door.Centre,g.P(tip),g.P(fork),out _)<.001 &&
                !ring.Blocks(g.P(tip),g.P(fork),0,null) && ring.Blocks(g.P(tip),g.P(fork),15,null),label+" skew");
            Check(g.Nodes[fork].Edges.Select(id=>g.Edges[id]).Any(e=>e.Alive &&
                e.Class==StreetClass.Arterial && e.Era==2 && e.Born==19) &&
                CanWalk(g,tip,a) && CanWalk(g,tip,b),label+" lost branch");
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && saved.SequenceEqual(g.Encode()),label+" unstable");
        }
    }

    // Through roads, including an immutable bridge deck, cannot move. The
    // measured opening can face the road while its two returns meet the ring.
    static void ThroughApproach()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        foreach(int angle in new[]{6,24,39,48,60,68})
        {
            var city=new CityGrowth(new CitySite{HalfExtent=250,Terrain=new Terrain(0)}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,52,2,reverse);
            var threshold=new CityPoint(52,0);
            var direction=CityPoint.FromAngle(sign*angle*Math.PI/180);
            var a=threshold-direction*39;
            var b=threshold+direction*42;
            g.Insert(reverse?b:a,reverse?a:b,StreetClass.Trunk,0);
            var before=g.Encode();
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            string label=$"angle={angle} winding={reverse} sign={sign}";
            Check(CityPoint.Dot(gate.Outside,direction)>.999999 && (gate.Centre-threshold).Length<.01,
                $"approach not square {label} axis={gate.Outside}");
            Check(g.Encode().SequenceEqual(before) && CityStreetWallPlan.OuterPortals(city).SequenceEqual(ring.Portals),
                "moved a crossing or changed the map "+label);
            foreach(int shoulder in new[]{-1,0,1})
            {
                var offset=direction.Perp*(shoulder*g.PavedHalfWidth(StreetClass.Trunk));
                Check(!ring.Blocks(a+offset,b+offset,0,null) && ring.Blocks(a+offset,b+offset,15,null),
                    "ordered gate does not cover both shoulders "+label);
            }
        }
    }

    // A projecting tower can make room for the belt street, but it must
    // not make a legal exit terminate over the lip of a ravine.
    sealed class Ravine : ICityGroundLimits
    {
        public CityPoint Line;
        public bool IsWater(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
        public bool IsSteep(double x,double y)
        {
            var d=new CityPoint(x-52,y);
            return CityPoint.Dot(d,Line)>19.7 && Math.Abs(CityPoint.Cross(d,Line))<2.6;
        }
    }

    static void ProjectingGate()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        foreach(int angle in new[]{31,42,55,64})
        {
            var v=CityPoint.FromAngle(sign*angle*Math.PI/180);
            var terrain=new Ravine{Line=v};
            var city=new CityGrowth(new CitySite{HalfExtent=250,Terrain=terrain}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,52,2,reverse);
            var centre=new CityPoint(52,0);
            var a=centre-v*36;var b=centre+v*35;
            g.Insert(new CityPoint(45,-31),new CityPoint(45,31),StreetClass.Street,1);
            g.Insert(reverse?b:a,reverse?a:b,StreetClass.Trunk,2);
            var before=g.Encode();
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            List<CityBridge> spans=null;
            Check(!gate.WaterGate && CityStreetWallPlan.LandExit(g,terrain,gate.Centre,v,gate.Outside,ref spans),
                $"gate projected into a ravine {angle} {gate.Centre}");
            Check(g.Encode().SequenceEqual(before) && !ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),
                $"invalid gate by a ravine {angle} {gate.Centre}");
        }
    }

    // A spur can leave a busy fork rather than a street parallel to
    // the curtain. Keep the junction, turning before the gate, not in it.
    static void ForkedQuay()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,46,2,reverse);
            var centre=new CityPoint(46,0);
            var origin=new CityPoint(35,-5.1*sign);
            var tip=CityPoint.Lerp(origin,centre,1.17);
            g.Insert(new CityPoint(-14,-22*sign),origin,StreetClass.Trunk,0);
            g.Insert(new CityPoint(12,23*sign),origin,StreetClass.Street,1);
            int fork=g.FindNode(origin,.01);
            g.Insert(reverse?tip:origin,reverse?origin:tip,StreetClass.Lane,1);
            var layout=new CityLayout();
            layout.FinishApproaches(city);
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            var e=g.Edges.Single(s=>s.Alive && s.Class==StreetClass.Lane && (g.Degree(s.A)==1 || g.Degree(s.B)==1));
            var a=g.PA(e);var b=g.PB(e);
            Check(fork>=0 && g.Degree(fork)==3 && gate.WaterGate &&
                Math.Abs(CityPoint.Dot((a-b).Normalized,gate.Along))<1e-6 &&
                CityGeometry.SegmentDistance(gate.Centre,a,b,out _)<.01,
                $"turn still in the door {gate.Centre} at {a}..{b}");
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && saved.SequenceEqual(g.Encode()),"fork changed on second finish");
            Check(!ring.Blocks(a,b,0,null) && ring.Blocks(a,b,15,null),"fork door lost collision");
        }
    }

    // A road parallel to the outside of the wall leaves no room for
    // an outward tower. Pull the gateway back on the same clear approach.
    static void GateBetweenStreets()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        foreach(int slope in new[]{25,39,52})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Terrain(0),HalfExtent=180}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,52,2,reverse);
            var centre=new CityPoint(52,0);
            var axis=CityPoint.FromAngle(sign*slope*Math.PI/180);
            var left=centre-axis*32;var right=centre+axis*31;
            g.Insert(new CityPoint(58,-35),new CityPoint(58,35),StreetClass.Street,2);
            g.Insert(new CityPoint(33,-35),new CityPoint(33,35),StreetClass.Street,2);
            g.Insert(reverse?right:left,reverse?left:right,StreetClass.Trunk,1);
            var saved=g.Encode();
            var ring=CityStreetWallPlan.Build(city).Single();
            var gate=ring.Portals.Single();
            string label=$"gateway at outer road slope={slope} side={sign} reverse={reverse}";
            Check(CityPoint.Dot(gate.Outside,axis)>.999999 && !gate.WaterGate &&
                CityGeometry.SegmentDistance(gate.Centre,left,right,out _)<.001,
                $"{label} misaligned {gate.Outside} at {gate.Centre}");
            Check(g.Encode().SequenceEqual(saved) && ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),
                label+" inconsistent survey");
            Check(!ring.Blocks(left,right,0,null) && ring.Blocks(left,right,15,null),label+" broken passage");
        }
    }

    // A receiving lane can meet the trunk immediately under the lintel.
    // Check the actual graph at the published arch, in both windings.
    static void SharedGateJunction()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{-1,1})
        for(int shape=0;shape<8;shape++)
        {
            var city=new CityGrowth(new CitySite{HalfExtent=200,Terrain=new Channel()}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            var wall=Ring(city,0,20,2,reverse);
            var plan=CityStreetWallPlan.Build(city,true).Single();
            plan.Portals.Clear();plan.Spans.Clear();
            CityPoint P(double x,double y)=>new CityPoint(20+y,sign*x);
            double w=shape==1?7.95:shape==7?5.6:13.4;
            var points=new List<CityPoint>{P(-40,0),P(-w,0),P(w,0),P(40,0),P(40,-40),P(-40,-40)};
            if(reverse!=(sign<0))points.Reverse();
            for(int i=0;i<points.Count;i++)
            {
                var a=points[i];var b=points[(i+1)%points.Count];
                var along=(b-a).Normalized;
                var axis=along.Perp*(reverse?1:-1);
                bool arch=((a+b)*.5-P(0,0)).Length<.001;
                if(arch)plan.Portals.Add(new CityStreetWallPlan.Portal(P(0,0),along,axis,100,0,2*w,w,true));
                plan.Spans.Add(new CityStreetWallPlan.Span(a,b,axis,arch?0:-1,0));
            }
            var inside=P(-18,-7);
            var outside=P(16,18);
            void Road(CityPoint a,CityPoint b,StreetClass kind=StreetClass.Street)=>
                g.Insert(reverse?b:a,reverse?a:b,kind,1);
            g.Generation=13;
            Road(inside,P(18,-7));
            Road(outside,P(22,24));
            Road(outside,P(16,29));
            g.Generation=20;
            switch(shape)
            {
                case 0:
                    Road(P(0,-7),P(-1.6,-2.2));
                    Road(P(-1.6,-2.2),outside);
                    Road(P(-1.6,-2.2),P(-7,5),StreetClass.Arterial);
                    break;
                case 1:
                    Road(P(-3,-7),P(-3.2,.5),StreetClass.Arterial);
                    Road(P(3.5,-7),P(4,11),StreetClass.Trunk);
                    Road(P(4,11),outside);
                    break;
                case 2:
                    Road(P(6,-7),outside);
                    Road(P(6,-7),P(-4,.8),StreetClass.Lane);
                    break;
                case 3:
                    Road(P(8,-7),P(9,-.5));
                    Road(P(9,-.5),outside);
                    Road(P(9,-.5),P(-19,12),StreetClass.Lane);
                    Road(P(-8,-7),P(-8.2,1),StreetClass.Arterial);
                    break;
                case 7:
                    Road(P(0,-7),P(-3,.5),StreetClass.Arterial);
                    Road(P(0,-7),outside);
                    break;
                default:
                    Road(P(-6,-7),outside,StreetClass.Lane);
                    break;
            }
            wall.Streetside=plan;wall.PublishedAt=g.Generation;
            var layout=new CityLayout();
            if(shape==5)
                layout.Facilities.Add(new CityBuilding{Kind=CityBuildingKind.TradeMarket,
                    Footprint=CityGeometry.Quad(P(0,0),new CityPoint(1,0),4,4)});
            if(shape==6)
                foreach(var e in g.Edges)
                    if(e.Alive && e.Born==20)e.Bridge=true;
            var original=g.Encode();
            layout.FinishApproaches(city);
            if(shape==5 || shape==6)
            {
                Check(original.SequenceEqual(g.Encode()),"occupied or bridged gate must stay put");
                continue;
            }
            var ring=CityStreetWallPlan.Build(city).Single();
            var entry=ring.Portals.Single();
            string label=$"shared gate shape={shape} reverse={reverse} sign={sign}";
            int seen=0;
            var posts=new CityParcelIndex();CityStreetWallPlan.RoadFrontage(city,posts);
            foreach(var road in g.Edges)
            {
                if(!road.Alive || !CityGeometry.Intersect(g.PA(road),g.PB(road),P(-w,0),P(w,0),out _,out _))continue;
                seen++;
                var a=g.PA(road);var b=g.PB(road);
                Check(Math.Abs(CityPoint.Dot((b-a).Normalized,entry.Along))<1e-6 &&
                    Math.Min(a.X,b.X)<18.2 && Math.Max(a.X,b.X)>20.1 &&
                    !posts.Blocked(a,b,g.PavedHalfWidth(road.Class)) && ring.Blocks(a,b,15,null) &&
                    !ring.Blocks(a,b,0,null) && road.Born==20 && road.Era==1,
                    label+$" crossing {a}..{b} not straight or not safe");
            }
            Check(seen>0 && seen<=2 && CanWalk(g,g.FindNode(inside,.01),outside),label+" severed through road");
            var ink=CityStreetInk.Trace(g,true,layout);
            int strokes=0;
            foreach(var road in ink)
            {
                if(!CityGeometry.Intersect(road.A,road.B,P(-w,0),P(w,0),out _,out _))continue;
                strokes++;
                Check(Math.Abs(CityPoint.Dot((road.B-road.A).Normalized,entry.Along))<1e-6,label+" map bend in opening");
            }
            Check(strokes==seen,label+" map does not match the open roads");
            if(shape==4)
            {
                var approach=CityWatchApproach.Measure(city,layout,new CityParcelIndex(),
                    new List<CityStreetWallPlan>{ring},entry,3.375);
                Check(approach.Available && approach.Carts==3 && approach.Inner>=5.4 &&
                    approach.Outer>=22.08-1e-6,label+" approach lost its three cart queue");
                Check((approach.Origin-entry.Centre).Length<1e-5 &&
                    (approach.Facing(0)-entry.Outside).Length<1e-5,label+" cart enters at an angle");
                var start=approach.Point(-approach.Inner);
                var bearing=approach.Facing(-approach.Inner);
                for(double s=-approach.Inner+.1;s<=approach.Outer;s+=.1)
                {
                    var at=approach.Point(s);
                    var along=approach.Facing(s);
                    Check(g.InPaving(at,-.8) && (at-start).Length<=.1001 &&
                        (at-start).Length>.097 && CityPoint.Dot(along,bearing)>.99 &&
                        !ring.Blocks(start,at,0,null),label+" unsafe driving arc at "+s);
                    start=at;bearing=along;
                }
                var blocked=new CityWatchApproach(approach.Point(11),entry.Along,3,3,0);
                var shorter=approach.BeforeJunction(blocked);
                Check(!shorter.Available || shorter.Outer<10,label+" overlaps a crossing cart");
                Check(!approach.BeforeJunction(approach).Available,label+" admits a second coincident queue");
            }
            var saved=g.Encode();
            Check(layout.FinishApproaches(city)==0 && saved.SequenceEqual(g.Encode()),label+" changed on resurvey");
        }
    }

    static void MarketGate()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(bool blocked in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Channel(),HalfExtent=200}){Era=2};
            var g=city.Graph;g.PlanEra=2;
            Ring(city,0,48,2,reverse);
            var lane=new CityPoint(-14,-42.8);
            var street=new CityPoint(16,-25);
            var tip=new CityPoint(16,-47.75);
            g.Insert(new CityPoint(-26,-15),lane,StreetClass.Lane,1);
            g.Insert(street,tip,StreetClass.Trunk,0);
            var layout=new CityLayout();
            if(blocked)
                layout.Facilities.Add(new CityBuilding{Kind=CityBuildingKind.TradeMarket,
                    Footprint=CityGeometry.Quad(new CityPoint(0,-50),new CityPoint(1,0),4,12)});
            var before=g.Encode();
            layout.FinishApproaches(city);
            int start=g.FindNode(lane,.01);
            if(blocked)
            {
                Check(g.Encode().SequenceEqual(before),"gate lane crossed a protected market");
                continue;
            }
            Check(g.Degree(start)==2,"dry wicket still ends under the gate");
            var reached=new HashSet<int>{start};
            var visit=new Queue<int>();visit.Enqueue(start);
            while(visit.TryDequeue(out int n))
            {
                foreach(int id in g.Nodes[n].Edges)
                {
                    var e=g.Edges[id];if(!e.Alive)continue;
                    int next=e.A==n?e.B:e.A;
                    if(reached.Add(next))visit.Enqueue(next);
                }
            }
            Check(reached.Contains(g.FindNode(street,.01)) && reached.Contains(g.FindNode(tip,.01)),
                "lane failed to join the exterior road");
            var laneEdges=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Lane && e.Era==2).ToArray();
            var barrier=new CityParcelIndex();CityStreetWallPlan.RoadFrontage(city,barrier);
            foreach(bool detail in new[]{false,true})
            {
                var strokes=CityStreetInk.Trace(g,detail,layout);
                Check(laneEdges.Length>0 && laneEdges.All(e=>strokes.Any(s=>s.Edge==e.Id) &&
                    !barrier.Blocked(g.PA(e),g.PB(e),g.PavedHalfWidth(e.Class))),
                    "gate court hidden or under a wall");
            }
            var delivered=g.Encode();
            Check(layout.FinishApproaches(city)==0 && g.Encode().SequenceEqual(delivered),
                "gate approach changed on second print");
        }
    }

    public static int Run(string[] args)
    {
        checks=failures=cities=walls=crossings=bridges=gates=splitNodes=shoulders=0;
        elapsed=0;
        for(int e=1;e<=3;e++)Twins(e);
        ThroughApproach();
        GateBetweenStreets();
        ProjectingGate();
        QuayApproach();
        InterruptedQuay();
        QuayTail();
        SharedQuay();
        QuayWickets();
        ConvergingGateLanes();
        ForkedQuay();
        MarketGate();
        SharedGateJunction();
        VillageApproaches();
        PairedVillageGates();
        PairedStockades();
        InletStockades();
        CountryPosts();
        Edges();
        Seam();
        ForkByStockade();
        BentLane();
        Corners();
        Shoreline();
        LegacyCurtain66();
        int count=args.Length>1 && int.TryParse(args[1],out int n)?Math.Max(0,n):128;
        // Include difficult cuts on short runs too. These appeared during
        // the 65,536-town sweep at headlands, parallel trunks and tight bends.
        foreach(int seed in new[]
        {
            13293,14393,20455,23974,26105,29641,32469,
            32901,32907,33417,33837,35597,35833,39126,
            39513,41751,43607,42918,43629,44299,48581,48733,
            51419,52077,52589,52873,53014,54653,61991,
        })if(seed>count)Sample(seed);
        for(int i=1;i<=count;i++) Sample(i);
        Console.WriteLine($"Wall portals towns={cities} walls={walls} gates={gates} crossings={crossings} " +
            $"bridge={bridges} junctions={splitNodes} shoulders={shoulders} checks={checks} failures={failures} " +
            $"survey={1000.0*elapsed/Stopwatch.Frequency/Math.Max(1,cities):F3} ms/town");
        return failures==0?0:1;
    }
}
