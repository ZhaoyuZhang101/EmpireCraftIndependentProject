// -cityMode StreetBends. Inspect the baked triangles and actual street lighting.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        sealed class BendGround : ICityTerrain
        {
            public bool IsWater(double x,double y)=>false;
            public bool IsSteep(double x,double y)=>false;
        }

        // Sample the very same UV streams sent to D3D, independently of the
        // generating road and its clip planes. The right and left road arms
        // may have opposing local coordinate systems.
        (float lateral,float dash,float a,float b) BendSample(CityPoint point)
        {
            static float Area(Vector3 a,Vector3 b,Vector3 p) =>
                (b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);
            var v=V(point,0);
            for(int i=0;i<bridgeIndex;i+=3)
            {
                int ia=triangles[i],ib=triangles[i+1],ic=triangles[i+2];
                if(ink[ia].Data.x<11 || ink[ia].Data.x>13)continue;
                var a=vertices[ia];var b=vertices[ib];var c=vertices[ic];
                float area=Area(a,b,c);
                if(Math.Abs(area)<1e-7f)continue;
                float x=Area(b,c,v)/area,y=Area(c,a,v)/area,z=1-x-y;
                if(x<-.00002f || y<-.00002f || z<-.00002f)continue;
                var m=markings[ia]*x+markings[ib]*y+markings[ic]*z;
                var tex=ink[ia].UV*x+ink[ib].UV*y+ink[ic].UV*z;
                if(m.w<.5f)throw new InvalidOperationException("unpainted seam "+point);
                float phase=m.w-MathF.Floor(m.w);
                float dash=tex.x+(phase>.001f && phase<.10f?phase*1024f-32f:0f);
                return(Math.Abs(tex.y),Math.Abs((float)Math.IEEERemainder(dash,6.4)),m.y,m.z);
            }
            throw new InvalidOperationException("asphalt hole "+point);
        }

        internal static string ValidateBendSurvey()
        {
            int cases=0,walks=0,skins=0,shortLinks=0,loops=0;
            double laneError=0,phaseError=0,projectionError=0;
            int projected=0;
            void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
            var mid=new CityPoint(16,-22);
            foreach(var kind in new[]{StreetClass.Arterial,StreetClass.Trunk,StreetClass.Expressway,StreetClass.Street})
            foreach(int degree in new[]{0,4,16,25,40,56,76,90,102})
            foreach(int sign in new[]{-1,1})
            foreach(bool reverse in new[]{true,false})
            {
                var city=new CityGrowth(new CitySite{HalfExtent=240,Seed=43,Terrain=new BendGround()}){Era=5};
                var graph=city.Graph;
                var left=CityPoint.FromAngle(.349,1);
                double turn=sign*degree*Math.PI/180;
                var right=CityPoint.FromAngle(.349+turn,1);
                var a=mid-left*59.7;var b=mid+right*71.3;
                graph.Insert(a,mid,kind,5);
                if(reverse)graph.Insert(b,mid,kind,5);else graph.Insert(mid,b,kind,5);
                var mesh=Bake(city,new CityLayout(),mid,122);
                string sample=$"{kind} {degree} turn={sign} reverse={reverse}";
                Check(mesh.Crossings.Count==0,"phantom crossing "+sample);
                double half=graph.PavedHalfWidth(kind),width=.32+.163*half,drive=half-width;
                if(kind!=StreetClass.Expressway)
                {
                    // Compare the actual cutting plane at the centre of a
                    // sidewalk, not only the outer visible arc. Replacing
                    // a shallow through bend with a generic cap once left a
                    // 61.766 mm gap between adjoining districts.
                    var access=new CityStreetAccess(city,new CityLayout(),240);
                    var there=new CityPoint(-201.2,73.1);
                    var move=new CityStreetJoin.Transform(a,mid,there,
                        there+CityPoint.FromAngle(.73+sign*1.8,reverse?68.7:43.8));
                    int record=0;
                    foreach(var e in graph.Edges)
                    {
                        if(!e.Alive)continue;
                        var f=access.PublicRoads[record++];
                        var source=new Road(graph,e,city.Era,default);
                        var arm=ProjectArm(e.Id,f,city.Era,default,move,f.A,f.B,half*move.Scale);
                        Check(source.Sectors==arm.Sectors,"clipped turn lost facets "+sample);
                        for(int q=0;q<source.Sectors;q++)
                        {
                            var level=source.Planes[q];
                            var point=(source.Rim[q]+source.Rim[(q+1)%source.Sectors])*.5;
                            point-=level.N*(.49/CityPoint.Dot(level.N,level.N));
                            double drift=Math.Abs(arm.Planes[q].At(move.Apply(point))+.49)*arm.Walk;
                            projectionError=Math.Max(projectionError,drift);
                            Check(drift<1e-7,"clipped turn distance "+sample+" "+drift);
                            projected++;
                        }
                    }
                }
                for(int k=0;k<=20;k++)
                {
                    var outward=CityPoint.FromAngle(.349+turn*k/20,1).Perp*(-sign);
                    var mark=mesh.BendSample(mid+outward*(drive-.23));
                    laneError=Math.Max(laneError,Math.Abs(mark.lateral-drive+.23));
                    Check(laneError<.112,"edge stripe "+sample+" off by "+laneError);
                    Check(mark.a<-.95f || mark.b<-.95f,"mistaken junction "+sample);
                    Check(mesh.ValidationRoad(mid+outward*(half-.12))==2,"missing sidewalk "+sample);
                    Check(mesh.ValidationRoad(mid+outward*(drive-.118))==1,"kerb intrusion "+sample);
                    skins+=2;
                }
                foreach(int side in new[]{-1,1})
                {
                    double r=drive*.54;
                    var across=CityPoint.FromAngle(.349+turn*.5,1).Perp*side;
                    var point=mid+across*(side==sign?r/Math.Cos(turn*.5):r);
                    var before=mesh.BendSample(point-left*.002);
                    var after=mesh.BendSample(point+right*.002);
                    phaseError=Math.Max(phaseError,Math.Abs(before.dash-after.dash));
                    Check(phaseError<.036,"stripe phase "+sample+" off by "+phaseError);
                    if(kind==StreetClass.Expressway)continue;
                    var p=mid-left*41+left.Perp*((half-width*.49)*side);
                    var q=mid+right*44+right.Perp*((half-width*.49)*side);
                    Check(Joined(mesh,p,q,mid),"lost footway "+sample);
                    walks++;
                }
                cases++;
            }
            foreach(bool closed in new[]{true,false})
            {
                var city=new CityGrowth(new CitySite{HalfExtent=275,Seed=3,Terrain=new BendGround()}){Era=5};
                var g=city.Graph;
                var points=new List<CityPoint>();
                for(int i=0;i<112;i++)points.Add(mid+CityPoint.FromAngle(i*Math.PI/56,55));
                g.InsertPolyline(points,StreetClass.Arterial,5,closed);
                var layout=new CityLayout();
                var all=Bake(city,layout,mid,115);
                for(int i=closed?0:2;i<(closed?points.Count:points.Count-2);i++)
                {
                    var p=points[i];
                    var previous=points[(i+points.Count-1)%points.Count];
                    var next=points[(i+1)%points.Count];
                    var a=CityPoint.Lerp(p,previous,.001);
                    var b=CityPoint.Lerp(p,next,.001);
                    var before=all.BendSample(a);
                    var after=all.BendSample(b);
                    Check(before.b<-.95f && after.a<-.95f,"short link hidden "+i);
                    Check(Math.Abs(before.dash-after.dash)<.03,"short link pitch "+i);
                    if(i%5==0)
                    {
                        var cropped=Bake(city,layout,p,12);
                        Check(Math.Abs(cropped.BendSample(b).dash-after.dash)<.005,"pan changed pitch "+i);
                        loops++;
                    }
                    shortLinks++;
                }
            }
            var cross=new CityGrowth(new CitySite{HalfExtent=240,Seed=29,Terrain=new BendGround()}){Era=5};
            cross.Graph.Insert(new CityPoint(-60,0),new CityPoint(60,0),StreetClass.Arterial,5);
            cross.Graph.Insert(new CityPoint(0,-60),new CityPoint(0,60),StreetClass.Street,5);
            var junction=Bake(cross,new CityLayout(),default,130);
            void CheckCross(CityStreetPaving mesh,string label)
            {
                Check(mesh.Crossings.Count==2 && mesh.Crossings.Count(pair=>Math.Abs(pair.a.X-pair.b.X)<.001)==1,
                    label+" needs one spaced crossing in each direction, found "+mesh.Crossings.Count);
                foreach(var (a,b) in mesh.Crossings)
                {
                    var paint=mesh.BendSample((a+b)*.5);
                    Check(paint.a>0 || paint.b>0,label+" lost zebra station");
                }
                var routes=new CityWalkComponents(mesh.Footways,mesh.Crossings);
                int first=-1;
                foreach(int i in Enumerable.Range(0,mesh.Footways.Count))
                {
                    var (a,b,_)=mesh.Footways[i];
                    if((b-a).Length<4)continue;
                    if(first<0)first=i;
                    Check(routes.Joined(first,i),label+" disconnected sidewalk "+a+" to "+b);
                }
                Check(first>=0,label+" lost all kerbs");
            }
            CheckCross(junction,"four-arm crossing");
            Check(junction.Signals==null,"blind 60 m arms received traffic signals");
            // A harmless split sixteen metres before the junction used to
            // remove both zebras on the avenue by treating its own end caps
            // as cross traffic. Both street mouths must remain reachable.
            var splitCity=new CityGrowth(new CitySite{HalfExtent=220,Seed=77,Terrain=new BendGround()}){Era=5};
            splitCity.Graph.InsertPolyline(new[]{-64,-16,0,16,64}.Select(x=>new CityPoint(x,0)).ToArray(),
                StreetClass.Arterial,5);
            splitCity.Graph.Insert(new CityPoint(0,-58),new CityPoint(0,58),StreetClass.Street,5);
            var split=Bake(splitCity,new CityLayout(),default,120);
            CheckCross(split,"split avenue");
            foreach(var (u,v) in split.Crossings)
            {
                var axis=(u-v).Normalized.Perp;
                foreach(var point in new[]{u,v})
                {
                    Check(split.Footways.Any(f=>CityPoint.Distance(f.a,point)<.0001 ||
                        CityPoint.Distance(f.b,point)<.0001),"zebra missing an A* endpoint");
                    Check(split.ValidationRoad(point+axis*1.45)==2 && split.ValidationRoad(point-axis*1.45)==2,
                        "warning stripe beyond the corner");
                }
            }
            int railArms=0;
            foreach(int degree in new[]{45,65,90,115,135})
            foreach(bool reverse in new[]{false,true})
            {
                var city=new CityGrowth(new CitySite{HalfExtent=240,Seed=71,Terrain=new BendGround()}){Era=5};
                var u=CityPoint.FromAngle(.27);
                var t=CityPoint.FromAngle(.27+degree*Math.PI/180);
                city.Graph.Insert(u*(reverse?65:-65),u*(reverse?-65:65),StreetClass.Arterial,5);
                city.Graph.Insert(t*-65,t*65,StreetClass.Rail,4);
                var sheet=Bake(city,new CityLayout(),default,120);
                Check(sheet.Crossings.Count==0 && sheet.Signals==null,"false pedestrian/signal arm at a rail crossing");
                foreach(int side in new[]{-1,1})
                {
                    int bars=0,letters=0;
                    for(int i=0;i<sheet.vertices.Count;i++)
                    {
                        var v=sheet.vertices[i];
                        if(sheet.ink[i].Colour.r!=242 || sheet.normals[i].y<.99f)continue;
                        var q=new CityPoint(v.x,v.z);
                        if(CityPoint.Dot(q,u)*side<=0)continue;
                        Check(CityPoint.Dot(q,u.Perp)*side>.05,"rail mark is in the outbound lane");
                        Check(Math.Abs(CityPoint.Cross(q,t))>CityStreetRail.StopLine,"rail mark inside barrier");
                        if(Math.Abs(v.y-RoadY-.015)<.0001)bars++;
                        if(Math.Abs(v.y-RoadY-.014)<.0001)letters++;
                    }
                    Check(bars==4 && letters==16,"missing stop bar or pair of rail warning crosses");
                    railArms++;
                }
            }
            int cornerSamples=0;
            foreach(var kind in new[]{StreetClass.Street,StreetClass.Trunk,StreetClass.Arterial})
            {
                var grid=new CityGrowth(new CitySite{HalfExtent=240,Seed=71,Terrain=new BendGround()}){Era=5};
                grid.Graph.Insert(new CityPoint(-60,0),new CityPoint(60,0),StreetClass.Arterial,5);
                grid.Graph.Insert(new CityPoint(0,-60),new CityPoint(0,60),kind,5);
                var corner=Bake(grid,new CityLayout(),default,116);
                double hx=grid.Graph.PavedHalfWidth(kind),hy=grid.Graph.PavedHalfWidth(StreetClass.Arterial);
                double wx=.32+.163*hx,wy=.32+.163*hy;
                foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})
                {
                    for(int i=0;i<=18;i++)
                    {
                        double t=i*Math.PI/36;
                        var outside=new CityPoint(x*Math.Cos(t),y*Math.Sin(t));
                        var lip=new CityPoint(x*(hx-wx+.86*wx*(1-Math.Cos(t))),
                            y*(hy-wy+.86*wy*(1-Math.Sin(t))));
                        Check(corner.ValidationRoad(lip+outside*.10)==2,"missing rounded kerb "+kind+" "+i);
                        Check(corner.ValidationRoad(lip-outside*.10)==1,"pavement over lane "+kind+" "+i);
                        cornerSamples+=2;
                    }
                    Check(Joined(corner,new CityPoint(45*x,(hy-.49*wy)*y),new CityPoint((hx-.49*wx)*x,45*y),default),
                        "footway lost at corner "+kind);
                }
            }
            int localArcs=0;
            foreach(int era in new[]{3,4,5})
            foreach(var one in new[]{StreetClass.Lane,StreetClass.Street})
            foreach(var two in new[]{StreetClass.Lane,StreetClass.Street})
            foreach(int degrees in new[]{45,72,90,108,135})
            foreach(bool low in new[]{true,false})
            {
                var city=new CityGrowth(new CitySite{HalfExtent=240,Seed=49,Terrain=new BendGround()}){Era=era};
                var g=city.Graph;
                var u=CityPoint.FromAngle(.33);var v=u.Rotate(degrees*Math.PI/180);
                g.Insert(u*-67,u*67,one,(byte)era);
                g.Insert(v*67,v*-67,two,(byte)era);
                var mesh=Bake(city,new CityLayout(),default,145,lowDetail:low);
                string scenario=$"E{era} {one} {two} {degrees} low={low}";
                bool lane=one==StreetClass.Lane || two==StreetClass.Lane;
                if(era<(lane?4:5))
                {
                    Check(mesh.Clearances==null,"anachronistic round corner "+scenario);
                    continue;
                }
                double radius=lane?.95:degrees==45?1.6:1.9;
                double a=g.PavedHalfWidth(one),b=g.PavedHalfWidth(two);
                double wa=.32+.163*a,wb=.32+.163*b;
                var n=u.Perp;var m=v.Perp*-1;
                var start=n*(a-wa);
                var foot=start+u*((b-wb-CityPoint.Dot(m,start))/CityPoint.Dot(m,u));
                var centre=foot+(n+m)*(radius/(1+CityPoint.Dot(n,m)));
                for(int i=0;i<=16;i++)
                {
                    var normal=CityPoint.Lerp(n,m,i/16.0).Normalized;
                    var at=centre-normal*radius;
                    Check(mesh.ValidationRoad(at+normal*.075)==2,"lost curved sidewalk "+scenario+" arc="+i);
                    Check(mesh.ValidationRoad(at-normal*.075)==1,"kerb spills into lane "+scenario+" arc="+i);
                }
                var tangent=centre-n*radius;
                Check(mesh.Clearances!=null && mesh.Clearances.Count==8 &&
                    mesh.Clearances.Blocked(tangent+u*1.49,tangent+u*1.49,0) &&
                    !mesh.Clearances.Blocked(tangent+u*1.51,tangent+u*1.51,0),"lamp clearance "+scenario);
                Check(Joined(mesh,u*45+n*(a-.49*wa),v*45+m*(b-.49*wb),default),
                    "local kerb severs footway "+scenario);
                localArcs++;
            }
            int sideStreets=0;
            foreach(int side in new[]{-1,1})foreach(int skew in new[]{-8,0,8})
            foreach(bool shortLink in new[]{false,true})
            {
                var spur=new CityGrowth(new CitySite{HalfExtent=240,Seed=29,Terrain=new BendGround()}){Era=5};
                var stations=shortLink?new[]{-50,-7,0,7,50}:new[]{-95,0,95};
                spur.Graph.InsertPolyline(stations.Select(x=>new CityPoint(x,0)).ToArray(),StreetClass.Arterial,5);
                spur.Graph.Insert(default,new CityPoint(skew,side*36),StreetClass.Lane,5);
                var street=Bake(spur,new CityLayout(),default,120);
                Check(street.Crossings.Count==1 && (street.Crossings[0].a-street.Crossings[0].b).Length<6,
                    "single lane needs a threshold, no full-width zebra");
                var west=street.BendSample(new CityPoint(-.002,.12));
                var east=street.BendSample(new CityPoint(.002,.12));
                Check(Math.Abs(west.dash-east.dash)<.025,"side street broke lane pitch");
                foreach(float mouth in new[]{west.b,east.a})
                {
                    Check(mouth< -1.001 && mouth> -1.50 && (mouth< -1.25)==(side>0),
                        "driveway interrupts both kerbs "+mouth);
                    sideStreets++;
                }
            }
            // Captured gate and facing alley geometry of the coastal #9
            // district. Both sides must be reachable through marked links.
            foreach(bool reverse in new[]{true,false})
            {
                var block9=new CityGrowth(new CitySite{HalfExtent=300,Seed=9,Terrain=new BendGround()}){Era=5};
                var roads=block9.Graph;
                var gate=new CityPoint(67.857285414,-165.076348839);
                var landing=new CityPoint(88.392998295,-163.266559151);
                void Add(CityPoint a,CityPoint b,StreetClass kind,byte era)=>
                    roads.Insert(reverse?b:a,reverse?a:b,kind,era);
                Add(gate,new CityPoint(68.617824535,-174.221572941),StreetClass.Arterial,2);
                Add(new CityPoint(67.969237644,-138.107131236),gate,StreetClass.Arterial,2);
                Add(new CityPoint(91.730056838,-192.207184953),landing,StreetClass.Lane,2);
                Add(landing,new CityPoint(85.500410366,-138.180602835),StreetClass.Lane,2);
                Add(landing,gate,StreetClass.Lane,3);
                var sheet=Bake(block9,new CityLayout(),gate,76);
                var links=new CityWalkComponents(sheet.Footways,sheet.Crossings);
                int PointAt(CityPoint p)=>Enumerable.Range(0,sheet.Footways.Count)
                    .OrderBy(i=>CityGeometry.SegmentDistance(p,sheet.Footways[i].a,sheet.Footways[i].b,out _)).First();
                int entrance=PointAt(new CityPoint(78.01,-161.87));
                int farKerb=PointAt(new CityPoint(90.69,-163.00));
                Check(sheet.Crossings.Count==2 && entrance!=farKerb && links.Joined(entrance,farKerb),
                    "coastal alley loses the far sidewalk at a T");
            }
            // On the later coastal #8 plan the lane from the avenue runs
            // straight through a T. The turn isolates the kerb beyond it.
            // The onward arm may be longer or shorter than the approach.
            foreach(bool reverse in new[]{true,false})
            foreach(int reach in new[]{18,26})
            {
                var block8=new CityGrowth(new CitySite{HalfExtent=240,Seed=8,Terrain=new BendGround()}){Era=5};
                var gate=new CityPoint(0,0);var landing=new CityPoint(0,22);
                void Add(CityPoint a,CityPoint b,StreetClass kind)=>
                    block8.Graph.Insert(reverse?b:a,reverse?a:b,kind,2);
                Add(new CityPoint(-48,0),gate,StreetClass.Arterial);
                Add(gate,new CityPoint(48,0),StreetClass.Arterial);
                Add(gate,landing,StreetClass.Lane);
                Add(landing,new CityPoint(0,22+reach),StreetClass.Lane);
                Add(landing,new CityPoint(-30,22),StreetClass.Lane);
                var sheet=Bake(block8,new CityLayout(),gate,76);
                var links=new CityWalkComponents(sheet.Footways,sheet.Crossings);
                int PointAt(CityPoint p)=>Enumerable.Range(0,sheet.Footways.Count)
                    .OrderBy(i=>CityGeometry.SegmentDistance(p,sheet.Footways[i].a,sheet.Footways[i].b,out _)).First();
                int entrance=PointAt(new CityPoint(2.31,17));
                int farKerb=PointAt(new CityPoint(-2.31,30));
                Check(sheet.Crossings.Count==2 && sheet.Crossings.Count(z=>z.a.X*z.b.X<0 &&
                    z.a.Y>landing.Y && z.b.Y>landing.Y)==1 && entrance!=farKerb && links.Joined(entrance,farKerb),
                    $"through alley loses its far kerb, reverse={reverse} continuation={reach}");
            }
            var waterfront=new CityGrowth(new CitySite{HalfExtent=300,Seed=28,Terrain=new BendGround()}){Era=5};
            var graphWater=waterfront.Graph;
            graphWater.Insert(new CityPoint(-135,0),new CityPoint(135,0),StreetClass.Arterial,5);
            graphWater.Insert(default,new CityPoint(0,-110),StreetClass.Street,5);
            var empty=Bake(waterfront,new CityLayout(),default,180);
            Check(empty.Crossings.All(z=>(z.a-z.b).Length<11),"zebra to empty riverbank");
            double limit=graphWater.PavedHalfWidth(StreetClass.Arterial)*.45;
            Check(empty.vertices.Max(v=>v.x)<=135+limit+.001,"inflated avenue end cap");
            var served=new CityLayout();
            var block=new CityLot();served.Lots.Add(block);
            block.Buildings.Add(new CityBuilding{Centre=new CityPoint(5,19),
                Footprint=CityGeometry.Quad(new CityPoint(5,19),new CityPoint(1,0),4,4)});
            var town=Bake(waterfront,served,default,180);
            Check(town.Crossings.Count(z=>(z.a-z.b).Length>=11)==1,"lost riverbank residence");
            Check(town.Signals?.Arms.Count==3,"valid three-way lost stop-only phase");
            graphWater.Insert(default,new CityPoint(0,105),StreetClass.Street,5);
            var full=Bake(waterfront,served,default,180);
            Check(full.Signals?.Arms.Count==4 && full.Signals.Arms.Count(a=>a.HasCrossing)==2,
                "four-way should retain two stop bars and two zebras");
            foreach(int x in new[]{-84,-42,42,84})
                graphWater.Insert(new CityPoint(x,-96),new CityPoint(x,96),StreetClass.Street,5);
            var dense=Bake(waterfront,served,default,180);
            var marks=dense.Crossings.Where(z=>(z.a-z.b).Length>=11).Select(z=>(z.a.X+z.b.X)*.5).OrderBy(x=>x).ToArray();
            Check(marks.Length>=2,"dense avenue lost all but one crossing");
            for(int k=1;k<marks.Length;k++)Check(marks[k]-marks[k-1]>=59.999,"duplicate arterial zebras");
            return $"BENDS cases={cases} kerbSamples={skins} cornerTests={cornerSamples} localArcs={localArcs} railArms={railArms} sideMouths={sideStreets} connectedWalks={walks} shortLinks={shortLinks} pan={loops} worstStripe={laneError:F3}m worstPhase={phaseError:F3}m crossings={junction.Crossings.Count} projected={projected} drift={projectionError:E2}m denseZebras={marks.Length} cap={limit:F2}m";

            static bool Joined(CityStreetPaving mesh,CityPoint p,CityPoint q,CityPoint centre)
            {
                var seen=new HashSet<int>();
                var queue=new Queue<int>();
                for(int i=0;i<mesh.Footways.Count;i++)
                {
                    var f=mesh.Footways[i];
                    if(CityGeometry.SegmentDistance(p,f.a,f.b,out _)<.0001)
                    {queue.Enqueue(i);seen.Add(i);}
                }
                while(queue.Count>0)
                {
                    var f=mesh.Footways[queue.Dequeue()];
                    if(CityGeometry.SegmentDistance(q,f.a,f.b,out _)<.0001)return true;
                    for(int i=0;i<mesh.Footways.Count;i++)
                    {
                        if(seen.Contains(i))continue;
                        var g=mesh.Footways[i];
                        // A valid walk crosses through this junction, not
                        // all the way around a distant cul-de-sac.
                        bool Connects(CityPoint u)=>CityPoint.Distance(u,centre)<51 &&
                            CityGeometry.SegmentDistance(u,g.a,g.b,out _)<=.0001;
                        if(!Connects(f.a) && !Connects(f.b))continue;
                        seen.Add(i);queue.Enqueue(i);
                    }
                }
                return false;
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal (Vector3,int)[] KerbsideInventory()=>visibleLights.Select(p=>(p.Pole,-1))
            .Concat(visibleVerge.Select(p=>(p.at,(int)p.item))).ToArray();

        internal (int count,int inFrame,double closest) CheckLampClearance()
        {
            var g=plan.City.Graph;
            double minimum=100;
            int drawn=0;
            foreach(var lamp in visibleLights)
            {
                if(frame.Visible(lamp.Pole,1))drawn++;
                var p=new CityPoint(lamp.Pole.x,lamp.Pole.z);
                if(furnitureClearance?.Blocked(p,p,0)==true)
                    throw new InvalidOperationException("streetlamp at a rounded kerb "+p);
                foreach(int id in g.EdgesNear(p,p,18))
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail)continue;
                    double half=g.PavedHalfWidth(e.Class);
                    double drive=half-(.32+half*.163);
                    double clear=CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)-drive;
                    minimum=Math.Min(minimum,clear);
                    if(clear<.12)throw new InvalidOperationException($"lamp on roadway {p} edge {e.Id} clearance={clear:F2}");
                }
                foreach(var link in surveyed)
                {
                    var line=link.Path(site.Key);
                    double half=link.A==site.Key?link.HalfA:link.HalfB;
                    for(int i=1;i<line.Length;i++)
                        if(CityGeometry.SegmentDistance(p,line[i-1],line[i],out _)<half+.12)
                            throw new InvalidOperationException("lamp on intercity drive "+p);
                }
            }
            return(visibleLights.Count,drawn,minimum);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStreetBends()
        {
            Report(CityStreetPaving.ValidateBendSurvey());
            int preview=CityMapLayer.PreviewEra;
            var calendar=app.World.Day;
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            int shots=0,lights=0;
            try
            {
                foreach(var target in catalog.Sites.Where(t=>!t.Village && t.Scale>0)
                    .OrderByDescending(t=>t.Population).ThenByDescending(t=>t.RiverScore).ThenBy(t=>t.Key))
                {
                    site=target;
                    int key=site.Key;
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    await CentreOn(site.Location,93);
                    await Wait(()=>demo.CityMaps?.StreetPlan(key)!=null && demo.CityMaps.ShownEra(key)==5,
                        "modern bend planning "+key,90);
                    var district=demo.CityMaps.StreetPlan(key);
                    var graph=district.City.Graph;
                    CityPoint at=default;
                    double best=0;
                    foreach(var node in graph.Nodes)
                    {
                        if(graph.Degree(node.Id)!=2 || node.P.Length>demo.CityMaps.StreetRadius(key)*.87)continue;
                        var edges=node.Edges.Select(i=>graph.Edges[i]).Where(e=>e.Alive).ToArray();
                        if(edges.Any(e=>e.Bridge || e.Class!=StreetClass.Arterial))continue;
                        CityPoint Out(StreetEdge e)=>graph.P(e.A==node.Id?e.B:e.A)-node.P;
                        var a=Out(edges[0]);var b=Out(edges[1]);
                        double degrees=Math.Acos(Math.Clamp(-CityPoint.Dot(a.Normalized,b.Normalized),-1,1))*180/Math.PI;
                        if(degrees<2 || degrees>108)continue;
                        double score=Math.Min(degrees,56)+Math.Min(14,Math.Min(a.Length,b.Length));
                        if(score>best){best=score;at=node.P;}
                    }
                    if(best==0)continue;
                    WriteCase(site,district);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,$"street-bend-graph-{key}.bin"),graph.Encode());
                    int surveyNode=graph.FindNode(at,.005);
                    var stems=graph.Nodes[surveyNode].Edges.Select(i=>graph.Edges[i]).Where(e=>e.Alive).ToArray();
                    var near=graph.P(stems[0].A==surveyNode?stems[0].B:stems[0].A);
                    var far=graph.P(stems[1].A==surveyNode?stems[1].B:stems[1].A);
                    Report($"BEND geometry #{key} edges={stems[0].Id}/{stems[1].Id} eras={stems[0].Era}/{stems[1].Era} "+
                        $"path={near} {at} {far} radius={graph.BendRadius(surveyNode,stems[0],stems[1]):F3}m");
                    Report(await Task.Run(()=>CityStreetPaving.CheckPublishedCrossings(district.City,district.Layout,key)));
                    float angle=Mathf.PI*2/app.World.Width;
                    var spot=site.Offset(new Vector2((float)at.X,(float)at.Y));
                    await CentreOn(spot,angle/site.Scale*8);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Plan?.Era==5 &&
                        demo.Streets.Paved && demo.Streets.StreetsOpaque && demo.Streets.Town!=null &&
                        demo.Streets.LampSurveyReady,"completed lamp survey "+key,90);
                    await Frames(38);
                    var layer=demo.Streets;
                    if(layer.Site?.Key!=key || !layer.LampSurveyReady)continue;
                    var poles=layer.CheckLampClearance();
                    var town=layer.Town;
                    var daylight=layer.KerbsideInventory();
                    int dayFittings=layer.LampFittings,dayMask=layer.BlockMask;
                    Report($"BEND street {key} at={at} lamps={poles.count} inFrame={poles.inFrame} minGap={poles.closest:F3}m");
                    if(poles.inFrame==0)continue;
                    Shot("street-bend-day-"+key);
                    var mat=nav.SurfaceMaterial;
                    Vector4 sun=mat.GetVector("_FlatSun");
                    double previous=town.GameDay;
                    int stage=town.NightStageOverride;
                    try
                    {
                        town.WatchClockPreview=true;town.NightStageOverride=0;
                        var dark=-layer.Frame.Radial;
                        mat.SetVector("_FlatSun",dark);
                        town.SampleNightWatch(Math.Floor(previous)+2-site.Location.Longitude/(2*Math.PI)+23d/24,dark);
                        layer.Tick(nav,demo.CityMaps,site,angle,1,town,.08f);
                        var nightPoles=layer.CheckLampClearance();
                        Report($"LAMP night #{key} poles={nightPoles.inFrame}/{nightPoles.count} lit={layer.LampsOn}/{layer.LampFittings} "+
                            $"closures={dayMask}->{layer.BlockMask} survey={layer.LampSurveyReady} fittings={daylight.Length}");
                        Check(layer.LampSurveyReady && layer.LampFittings==dayFittings &&
                            daylight.SequenceEqual(layer.KerbsideInventory()),"street furniture shifted at curfew "+key);
                        Check(layer.LampsOn>=poles.inFrame && layer.LampsOn==layer.LampFittings,
                            "unlit street at 23:00 "+key);
                        lights+=layer.LampsOn;
                        Shot("street-bend-night-"+key);
                    }
                    finally
                    {
                        town.WatchClockPreview=false;town.NightStageOverride=stage;
                        mat.SetVector("_FlatSun",sun);
                        town.SampleNightWatch(previous,sun);
                    }
                    if(++shots==3)break;
                }
                Check(shots>=2 && lights>0,"not enough lit district bends");
                Report($"BENDS real cities={shots} lit={lights}");
            }
            finally{CityMapLayer.PreviewEra=preview;app.World.Day=calendar;}
        }
    }
}
#endif
