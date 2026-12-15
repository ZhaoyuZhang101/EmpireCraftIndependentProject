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

    public static void Run(string[] args)
    {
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
        var index=new CityParcelIndex();
        index.Add(CityGeometry.Quad(to,new CityPoint(1,0),88,19));
        index.Add(CityGeometry.Quad(to*-.5,new CityPoint(0,1),77,98));
        int seen=0;index.VisitFootprints(_=>seen++);
        Expect(seen==2,"an adjacent building was lost or duplicated across bins");
        Console.WriteLine($"Stable district labels {stable}, additional water probes on traffic refresh {ground.Samples-inspected}");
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
