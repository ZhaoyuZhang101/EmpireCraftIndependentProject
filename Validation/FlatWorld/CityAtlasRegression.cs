using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Orbis;
using Orbis.Flat;

internal static class CityAtlasRegression
{
    sealed class Bend:ICityGroundLimits
    {
        internal int Samples;
        public bool IsWater(double x,double y)
        {
            Samples++;
            return Math.Abs(y-344-66*Math.Sin(x/202))<47;
        }
        public bool IsSteep(double x,double y)=>x< -900 && y>258;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }

    static int tests;
    static void Expect(bool ok,string name)
    {
        if(!ok)throw new InvalidOperationException(name);
        tests++;
    }

    static void SurveyedExits()
    {
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{HalfExtent=800,Terrain=new Bend()}){Era=5};
            var g=city.Graph;
            int Road(CityPoint a,CityPoint b,StreetClass kind)=>
                g.Insert(reverse?b:a,reverse?a:b,kind,5).Single();
            var east=new CityPoint(1,0);var north=east.Perp;
            Road(north*(-110),north*110,StreetClass.Street);
            Road(east*200-north*75,east*200+north*75,StreetClass.Street);
            Road(east*200,east*270,StreetClass.Street);
            int a=Road(default,east*91,StreetClass.Lane);
            int b=Road(east*91,east*200,StreetClass.Lane);
            Road(east*91,east*91+north*76,StreetClass.Lane);
            Road(east*91+north*76,east*111+north*76,StreetClass.Lane);
            Road(east*310,east*355,StreetClass.Lane);
            var bytes=g.Encode();
            Expect(CityStreetInk.ConnectingLanes(g)?.SetEquals(new[]{a,b})==true,
                "local alleys or a lost low-zoom connection");
            var map=new GoogleMaps2DRenderer(city,new CityLayout(),null);
            var view=new CityMapViewport(east*100,240,160,.09);
            var linked=map.Draw(view,CityTheme.Streets);
            Road(north*(-75),east*200-north*75,StreetClass.Street);
            Expect(CityStreetInk.ConnectingLanes(g)==null,"retained alley after a through street opened");
            var ordinary=new GoogleMaps2DRenderer(city,new CityLayout(),null).Draw(view,CityTheme.Streets);
            bool Visible()
            {
                for(int y=78;y<=81;y++)for(int x=115;x<=125;x++)
                {
                    int i=4*(x+view.Width*y);
                    if(linked.Pixels[i]!=ordinary.Pixels[i])return true;
                }
                return false;
            }
            Expect(Visible() && CityStreetInk.ConnectingLanes(CityStreetGraph.Decode(bytes))?.Count==2,
                "the only ward connection is invisible on the overview");
        }
        foreach(bool reverse in new[]{false,true})
        {
            var site=new CitySite{Terrain=new Bend(),HalfExtent=450,RuralStage=1,Trade=CountryTrade.Grain};
            var city=new CityGrowth(site){Era=5};
            var g=city.Graph;
            var east=new CityPoint(1,0);
            int Route(CityPoint tip)=>g.Insert(reverse?tip:default,reverse?default:tip,StreetClass.Trunk,0).Single();
            int west=Route(east*(-230)),eastId=Route(east*230);
            g.Insert(default,east.Perp*38,StreetClass.Lane,0);
            var fields=new CityLayout();
            var centre=new CityPoint(63,14);
            var grant=new CityLot{Zone=CityZone.Tribe,Outline=CityGeometry.Quad(centre,east,8,7).ToList()};
            grant.Buildings.Add(new CityBuilding{Centre=centre,Axis=east,Width=10,Depth=9,
                Footprint=CityGeometry.Quad(centre,east,5,4.5)});
            fields.Lots.Add(grant);
            fields.Lots.Add(new CityLot{Zone=CityZone.Field,
                Outline=CityGeometry.Quad(new CityPoint(124,24),east,13,8).ToList()});
            fields.FinishApproaches(city);
            var before=g.Encode();
            foreach(int id in new[]{west,eastId})
            {
                var edge=g.Edges[id];
                Expect(edge.Alive && fields.OutletSegment(id,g.PA(edge),g.PB(edge),out _,out _,out _),
                    "market route lost its reserved end");
            }
            var trace=CityStreetInk.Trace(g,true,fields);
            Expect(trace.Any(s=>s.Edge==eastId && !s.Reserved && CityGeometry.SegmentDistance(centre,s.A,s.B,out _)<14.1) &&
                trace.Any(s=>s.Edge==west && s.Reserved && (s.B-s.A).Length>200),"field road lost its last doorstep");
            var paid=new[]{east*230};
            var farm=trace.Single(s=>s.Edge==eastId && s.Field);
            Expect(!farm.Reserved && Math.Abs(farm.A.X-71.5)<.001 && farm.B.X>110 && farm.B.X<150 &&
                !trace.Any(s=>s.Edge==west && s.Field),"field access does not start at the final home");
            Expect(fields.PrintedOutlet(eastId,east*105,east*75,out var section) &&
                section.Door.Equals(east*75) && section.Field.Equals(east*105) &&
                !fields.PrintedOutlet(eastId,east*5,east*46,out _),"cropped sheet moved the farm entrance");
            byte[] Map(CityPoint[] opened)=>CityMapRaster.Render(city,fields,256,256,true,openOutlets:opened);
            var closedMap=Map(null);var paidMap=Map(paid);
            bool Diff(int x)
            {
                int i=4*(128*256+128+x/2);
                return closedMap[i]!=paidMap[i] || closedMap[i+1]!=paidMap[i+1];
            }
            Expect(!Diff(-182) && !Diff(60) && Diff(96) && Diff(182) && Map(null).SequenceEqual(closedMap),
                "paid approach switched the opposite door or left a stray branch");
            Expect(g.Connected(g.FindNode(default,.01),g.FindNode(east*230,.01)) &&
                g.Connected(g.FindNode(default,.01),g.FindNode(east*(-230),.01)) &&
                before.SequenceEqual(g.Encode()),"the paid market route was cut out of the graph");
        }
        foreach(bool reverse in new[]{false,true})
        {
            var city=new CityGrowth(new CitySite{Terrain=new Bend(),HalfExtent=480}){Era=5};
            var g=city.Graph;
            var axis=new CityPoint(1,0);
            g.Insert(axis.Perp*(-140),axis.Perp*140,StreetClass.Street,3);
            var points=new[]{0,52,202,352};
            for(int i=1;i<points.Length;i++)
                g.Insert(axis*points[reverse?i:i-1],axis*points[reverse?i-1:i],StreetClass.Expressway,0);
            var plots=new CityParcelIndex();
            plots.Add(CityGeometry.Quad(new CityPoint(29,24),axis,5,5));
            var layout=new CityLayout();
            Expect(layout.FinishOutlets(city,plots)==3,"long split reservation");
            var branch=g.Edges.Where(e=>e.Alive && e.Era==0).ToArray();
            Expect(branch.Length==3 && branch[0].Class==StreetClass.Street &&
                !layout.SurveyedOutlet(branch[0].Id,out _) &&
                branch.Skip(1).All(e=>e.Class==StreetClass.Trunk && layout.SurveyedOutlet(e.Id,out var p) &&
                    p.Equals(axis*352)),"one doorway paved the entire country road");
            var paid=new[]{axis*352};
            foreach(double mpp in new[]{1.0,3.0})
            {
                const int n=256;
                byte[] Raster(CityPoint[] active)=>CityMapRaster.Render(city,layout,n,n*mpp*.5,true,
                    windowCentre:axis*128,openOutlets:active);
                var closed=Raster(null);
                var open=Raster(paid);
                Expect(closed.SequenceEqual(Raster(null)),"regional road survived closure");
                int changed=0,marks=0;
                for(int i=0;i<n;i++)
                {
                    double x=128+(i+.5-n*.5)*mpp;
                    int index=4*(n/2*n+i);
                    bool different=closed[index]!=open[index] || closed[index+1]!=open[index+1];
                    if(x>5 && x<40)Expect(!different,"access to a front door disappeared");
                    if(x<80 || x>235)continue;
                    if(different)changed++;
                    if(closed[index]==145 && closed[index+1]==118 && closed[index+2]==86)marks++;
                }
                Expect(changed>115/mpp,"regional map did not restore the through road");
                Expect(mpp==1?marks>30 && marks<125:marks==0,"wrong regional survey zoom");
            }
        }
        foreach(bool reverse in new[]{false,true})
        foreach(bool resident in new[]{false,true})
        {
            var site=new CitySite{Terrain=new Bend(),HalfExtent=470};
            var city=new CityGrowth(site){Era=5};
            var graph=city.Graph;
            var axis=new CityPoint(1,0);
            graph.Insert(axis.Perp*(-140),axis.Perp*140,StreetClass.Street,3);
            foreach(int k in new[]{0,1})
            {
                int start=reverse?k+1:k,end=reverse?k:k+1;
                graph.Insert(axis*(115*start),axis*(115*end),StreetClass.Expressway,0);
            }
            var layout=new CityLayout();
            var plots=new CityParcelIndex();
            if(resident)plots.Add(CityGeometry.Quad(new CityPoint(170,18),axis,5,5));
            Expect(layout.FinishOutlets(city,plots)==2,"trunk lost a piece at the ring");
            var tip=axis*230;
            foreach(var e in graph.Edges.Where(e=>e.Alive && e.Era==0))
            {
                Expect(e.Class==StreetClass.Trunk,"founding road kept a blind expressway");
                Expect(layout.SurveyedOutlet(e.Id,out var end)==!resident &&
                    (resident || end.Equals(tip)),"reserved parcel or occupied frontage");
            }
            var bytes=graph.Encode();
            Expect(layout.FinishOutlets(city,plots)==0 && bytes.SequenceEqual(graph.Encode()) &&
                CityStreetGraph.Decode(bytes).Encode().SequenceEqual(bytes),"unstable approach");
            var paper=new GoogleMaps2DRenderer(city,layout,null);
            var region=new CityAtlasRegion();
            var offset=new CityPoint(0,-84);
            region.Streets.Add(new CityAtlasRegion.Street(offset,offset+tip,StreetClass.Trunk));
            region.OutletTips.Add(0,tip+offset);
            var view=new CityMapViewport(axis*120+offset*.5,410,200,1.4);
            var closed=paper.WithRegion(region).Draw(view,CityTheme.Streets);
            var open=new CityAtlasRegion();
            open.Streets.AddRange(region.Streets);open.OutletTips.Add(0,tip+offset);
            open.OpenEnds.Add(axis*184);open.OpenEnds.Add(tip+offset);
            var inUse=paper.WithRegion(open).Draw(view,CityTheme.Streets);
            var retired=paper.WithRegion(region).Draw(view,CityTheme.Streets);
            Expect(closed.Pixels.SequenceEqual(retired.Pixels),"closed road retained its previous traffic");
            int Difference(CityPoint centre)
            {
                var p=view.Pixel(centre);
                int count=0;
                for(int y=(int)p.Y-4;y<=(int)p.Y+4;y++)
                for(int x=(int)p.X-42;x<=(int)p.X+42;x++)
                {
                    int i=4*((view.Height-1-y)*view.Width+x);
                    if(closed.Pixels[i]!=inUse.Pixels[i] || closed.Pixels[i+1]!=inUse.Pixels[i+1])count++;
                }
                return count;
            }
            Expect(Difference(axis*55+offset)>100,"neighbour route did not follow paid connection");
            Expect(resident?Difference(axis*55)==0:Difference(axis*55)>100,"occupied or split outlet changed visibility");
        }
    }

    static void SurveyWorks()
    {
        var site=new CitySite{HalfExtent=800,Terrain=new Bend(),Seed=19};
        var city=new CityGrowth(site){Era=3};
        var old=new CityLayout();
        var view=new CityMapViewport(default,370,190,2);
        var axis=new CityPoint(1,0);
        string Hash(CityMapSheet paper)=>Convert.ToHexString(SHA256.HashData(paper.Pixels));
        var next=new CityGrowth(site){Era=3};
        next.Graph.Insert(axis*(-65),axis*65,StreetClass.Street,3);
        var fresh=new CityLayout();
        var live=city.Graph.Encode();
        var target=next.Graph.Encode();
        var road=new HashSet<string>();
        var clear=Hash(new GoogleMaps2DRenderer(city,old,null).Draw(view,CityTheme.Streets));
        var open=Hash(new GoogleMaps2DRenderer(next,fresh,null).Draw(view,CityTheme.Streets));
        for(int step=1;step<CityLayout.OpenUpgradeRoads;step++)
        {
            var staged=CityLayout.StageUpgrade(city,old,next,fresh,step,CityUpgradeSchedule.Steps);
            if(staged.layout.UpgradeRoads.Count==0)continue;
            var sheet=new GoogleMaps2DRenderer(staged.city,staged.layout,null).Draw(view,CityTheme.Streets);
            var hash=Hash(sheet);
            Expect(hash!=clear && hash!=open,"invisible or already open roadworks");
            Expect(!sheet.Labels.Any(l=>l.Role==AtlasSymbol.Street),"street name before acceptance");
            road.Add(hash);
        }
        Expect(road.Count>=3,"missing phases of street compaction");
        var building=new CityBuilding{Kind=CityBuildingKind.Academy,Width=28,Depth=22,Axis=axis,
            Storeys=7,Footprint=CityGeometry.Quad(default,axis,14,11)};
        var lot=new CityLot{Zone=CityZone.Old,Outline=building.Footprint.ToList()};
        lot.Buildings.Add(building);old.Lots.Add(lot);old.Facilities.Add(building);
        var stages=new HashSet<string>();
        for(int phase=0;phase<=3;phase++)
        {
            building.Facility=new CityFacility(building.Kind,1,phase);
            var sheet=new GoogleMaps2DRenderer(city,old,null).Draw(view,CityTheme.Streets);
            Expect(sheet.Labels.Any(l=>l.Role==AtlasSymbol.Education)==(phase==0),"education POI during construction");
            Expect(stages.Add(Hash(sheet)),"facility frame is indistinguishable from finished roof");
        }
        building.Facility=null;
        old.Facilities.Clear();
        for(int i=0;i<2;i++)
        for(int phase=1;phase<=3;phase++)
        {
            building.Kind=CityBuildingKind.Midrise;
            building.Demolishing=i==1;building.Construction=phase;
            var sheet=new GoogleMaps2DRenderer(city,old,null).Draw(view,CityTheme.Streets);
            string id=Hash(sheet)+(i==0?"raise":"remove");
            Expect(stages.Add(id),"ordinary lot lacks distinct scaffold stages");
            if(i==1)Expect(!stages.Contains(Hash(sheet)+"raise"),"dismantling is indistinguishable from erection");
        }
        Expect(live.SequenceEqual(city.Graph.Encode()) && target.SequenceEqual(next.Graph.Encode()),"atlas changed road access");
        Console.WriteLine($"Atlas works {road.Count} grades, 3+3 house steps and all 4 academy stages");
    }

    public static void Run(string[] args)
    {
        SurveyedExits();
        SurveyWorks();
        var outDir=args.Length>1?args[1]:null;
        if(outDir!=null)Directory.CreateDirectory(outDir);
        var ground=new Bend();
        var site=new CitySite{Terrain=ground,HalfExtent=3400,Seed=8521,Form=CityForm.Grid};
        site.AddTrunks(-.37,.88,2.6,-1.55);
        var city=new CityGrowth(CityChronicle.Preview(site,MetropolitanStyle.CastleRail));
        foreach(var (e,n) in CityChronicle.Plan(7))city.Grow(e,n);
        var layout=CityLayout.Build(city);
        var assessment=ZoningAndLandValueEngine.Survey(city,layout);
        var geometry=city.Graph.Encode();
        var map=new GoogleMaps2DRenderer(city,layout,assessment);
        var hashes=new HashSet<string>();
        var focus=city.Station??site.Centre;
        int anyPoi=0,roads=0,districts=0;
        var view=new CityMapViewport(focus,1104,654,1.09);
        var at=view.Ground(371.2,128.5);
        Expect((view.Pixel(at)-new CityPoint(371.2,128.5)).Length<1e-8,"map projection drift");
        Expect((view.ZoomAt(371.2,128.5,1.5).Ground(371.2,128.5)-at).Length<1e-8,"lost cursor on zoom");
        Expect((view.Panned(90,-32).Ground(461.2,96.5)-at).Length<1e-8,"pan did not preserve place");
        var minutes=Stopwatch.StartNew();
        string Print(CityTheme theme,CityMapViewport area,string name,double hour)
        {
            var paper=map.Draw(area,theme,hour);
            Expect(paper.Pixels.Length==area.Width*area.Height*4,"truncated texture");
            for(int i=3;i<paper.Pixels.Length;i+=4)if(paper.Pixels[i]!=255)throw new Exception("a basemap pixel is transparent");
            for(int i=0;i<paper.Labels.Count;i++)
            {
                var pin=paper.Labels[i];
                Expect(pin.X>=pin.Width*.5 && pin.X+pin.Width*.5<=area.Width && pin.Y>=pin.Height*.5 &&
                    pin.Y+pin.Height*.5<=area.Height,"caption clipped by view");
                if(pin.Role==AtlasSymbol.Street)roads++;
                else if(pin.Role==AtlasSymbol.District)districts++;
                else anyPoi++;
                for(int j=0;j<i;j++)Expect(!pin.Overlaps(paper.Labels[j]),"overlapping labels");
            }
            if(theme==CityTheme.Streets && name=="street" && city.Station.HasValue)
                Expect(paper.Labels.Any(label=>label.Role==AtlasSymbol.Rail && (label.Point-focus).Length<.05),
                    "station must sit on its surveyed platform");
            if(outDir!=null)
            {
                var pixels=new byte[paper.Pixels.Length];
                for(int j=0;j<area.Height;j++)Buffer.BlockCopy(paper.Pixels,(area.Height-1-j)*area.Width*4,pixels,j*area.Width*4,area.Width*4);
                File.WriteAllBytes(Path.Combine(outDir,name+".png"),OrbisRasterCodec.RGBA8(area.Width,area.Height,pixels));
            }
            return Convert.ToHexString(SHA256.HashData(paper.Pixels));
        }

        var origin=Print(CityTheme.Streets,view,"street",8.25);
        int samples=ground.Samples;
        Expect(origin==Print(CityTheme.Streets,view,"repeat",19),"paper changed when daylight moved");
        Expect(ground.Samples==samples,"a theme repaint repeated the shore survey");
        // Edge labels must be attached to land. A visible subset is not a
        // new neighbourhood when the player pans across the same blocks.
        var first=map.Draw(view,CityTheme.Streets);
        var panned=map.Draw(view.Panned(57,-39),CityTheme.Streets);
        int stable=0;
        foreach(var label in first.Labels.Where(x=>x.Role==AtlasSymbol.District))
        {
            var same=panned.Labels.FirstOrDefault(x=>x.Text==label.Text);
            if(same.Text==null)continue;
            Expect((label.Point-same.Point).Length<.001,"district drifted with the cursor");
            Expect(map.ParcelAt(same.Point)>=0,"district floats between blocks");
            stable++;
        }
        Expect(stable>0,"no comparable district anchors");
        Expect(ground.Samples>samples,"old water stretched instead of sampling the panned view");
        var region=new CityMapViewport(new CityPoint(0,174),1104,654,.405);
        foreach(CityTheme theme in Enum.GetValues<CityTheme>())
            Expect(hashes.Add(Print(theme,region,"theme-"+theme,8.25)),"identical analytical layers "+theme);
        int inspected=ground.Samples;
        Expect(!hashes.Contains(Print(CityTheme.Traffic,region,"quiet",2)),"night traffic forecast ignored");
        Expect(ground.Samples==inspected,"commute updates repainted the coast");
        int observed=ground.Samples-inspected;
        var extra=new CityAtlasRegion();
        var to=region.Ground(824,192);
        extra.Towns.Add(new CityAtlasRegion.Town("松桥",to,to,new CityPoint(0,1),false));
        extra.Rails.Add(new CityAtlasRail(new[]{to-new CityPoint(0,180),to,to+new CityPoint(0,70)},false));
        var changed=map.WithRegion(extra);
        var stationPlate=changed.Draw(region,CityTheme.Streets);
        Expect(ground.Samples==inspected,"regional station trigger repeated shore survey");
        var foundStop=stationPlate.Labels.FirstOrDefault(x=>x.Text=="松桥站");
        Expect(foundStop.Text!=null && (foundStop.Point-to).Length<.001,"new stop misplaced");
        Expect(Math.Abs(foundStop.X-824)>foundStop.Width*.5,"station caption covered its own line");
        Expect(!map.Draw(region,CityTheme.Streets).Labels.Any(x=>x.Text=="松桥站"),"late publication changed the previous plate");
        // The north island station is surrounded by a tunnel approach.
        // A long name must clear both rails without losing its stop.
        var constrained=new CityAtlasRegion();
        var junction=region.Ground(821,208);
        CityPoint Route(double x,double y)=>region.Ground(821+x,208+y);
        constrained.Towns.Add(new CityAtlasRegion.Town("北港大马士革新城",junction,junction,new CityPoint(1,0),false,5));
        constrained.Rails.Add(new CityAtlasRail(new[]{Route(-146,-32),Route(-43,-32),Route(-12,-7),junction,Route(68,39),Route(60,85)},false));
        constrained.Rails.Add(new CityAtlasRail(new[]{Route(-132,71),Route(-18,71),Route(17,56),Route(17,-24),
            Route(-4,-24),Route(-21,-14),junction},true));
        constrained.Rails.Add(new CityAtlasRail(new[]{Route(-145,21),Route(130,21)},true));
        var loop=map.WithRegion(constrained).Draw(region,CityTheme.Streets);
        var sign=loop.Labels.SingleOrDefault(x=>x.Text=="北港大马士革新城站");
        Expect(sign.Text!=null && (sign.Point-junction).Length<.001,"long caption lost in station throat");
        Expect(sign.StationKey==5 && loop.Stations.Count(s=>s.Key==5)==1,"platform key missing from chart");
        var tiny=map.WithRegion(constrained).Draw(new CityMapViewport(junction,78,73,.3),CityTheme.Streets);
        Expect(tiny.Stations.Any(s=>s.Key==5 && (s.Point-junction).Length<.001) &&
            !tiny.Labels.Any(l=>l.StationKey==5),"unnamed station lost its hit target");
        foreach(var line in constrained.Rails)
            for(int k=1;k<line.Points.Length;k++)
                for(int s=0;s<=180;s++)
                {
                    var pt=region.Pixel(line.Points[k-1]+(line.Points[k]-line.Points[k-1])*(s/180.0));
                    Expect(Math.Abs(pt.X-sign.X)>sign.Width*.5+2 || Math.Abs(pt.Y-sign.Y)>sign.Height*.5+2,
                        "caption masked part of the continuous rail route");
                }
        var index=new CityParcelIndex();
        index.Add(CityGeometry.Quad(to,new CityPoint(1,0),88,19));
        index.Add(CityGeometry.Quad(to*-.5,new CityPoint(0,1),77,98));
        int seen=0;index.VisitFootprints(_=>seen++);
        Expect(seen==2,"an adjacent building was lost or duplicated across bins");
        Console.WriteLine($"Stable district labels {stable}, additional water probes on traffic refresh {observed}");
        Expect(anyPoi>0 && districts>0 && roads>0,"not all semantic levels are represented");
        Expect(city.Graph.Encode().SequenceEqual(geometry),"map display mutated street simulation");
        Expect(map.ParcelAt(new CityPoint(-9000,7000))<0,"query snapped a void to a lot");
        int found=0;
        for(int i=0;i<assessment.Parcels.Length;i+=31)
        {
            var lot=assessment.Parcels[i];
            if(!CityGeometry.Contains(lot.Lot.Outline,lot.Centre))continue;
            int result=map.ParcelAt(lot.Centre);
            Expect(result>=0 && CityGeometry.Contains(assessment.Parcels[result].Lot.Outline,lot.Centre),"wrong parcel hit");
            found++;
        }
        Expect(found>10,"empty survey");
        Console.WriteLine($"Atlas themes={hashes.Count} buildings={layout.Lots.Sum(x=>x.Buildings.Count)} hitTests={found} POI={anyPoi} streets={roads} districts={districts} checks={tests} elapsed={minutes.ElapsedMilliseconds}ms");
    }
}
