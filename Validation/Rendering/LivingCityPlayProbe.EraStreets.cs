// -cityMode EraStreets. One real town through all levels of construction.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal System.Collections.Generic.IEnumerable<CityYard> EraCourtyards =>
            yards ?? Enumerable.Empty<CityYard>();

        internal Action SuppressEraYard(CityYard item)
        {
            int index=yards.IndexOf(item);
            var cells=yardGeo;
            var old=cells[index];
            cells[index].Blocked=true;
            return ()=>cells[index]=old;
        }

        internal Matrix4x4 EraPlacement;
        internal Mesh EraYardDrawn(CityYard item)
        {
            var key=TownArchitecture.YardKey(item.Kind,item.Variant,plan.Era,yardCraft,frame.PixelsPerMetre>=8);
            if(!yardModels.TryGetValue(key,out var mesh) || !mesh || !groups.TryGetValue(mesh,out var batch))return null;
            foreach(var matrix in batch)
            {
                var at=matrix.MultiplyPoint3x4(Vector3.zero);
                if(Math.Abs(at.x-item.Centre.X)<=item.Radius && Math.Abs(at.z-item.Centre.Y)<=item.Radius)
                { EraPlacement=matrix;return mesh; }
            }
            return null;
        }

        // Compare the real house picking depth against the three sightlines.
        // A facade behind the prop may cross the same part of the screen.
        internal int EraYardBlocked(CityYard item)
        {
            int blocked=0;
            for(int i=-1;i<=1;i++)
            {
                var at=P(item.Centre,.48f)+frame.Right*((float)item.Radius*.5f*i);
                var pixel=frame.Screen(at);
                var house=HouseAt(pixel,out float distance);
                if(house!=null && distance<Vector3.Distance(at,frame.Ground(pixel,1024)))blocked++;
            }
            return blocked;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // An unobstructed picking ray can still lie under a tree. Compare
        // the target's actual raster with exactly that instance withheld,
        // then restore it before recording the scene. Ignore moving pixels.
        static float EraYardVisibility(LivingCitySurface v,CityYard target,Mesh mesh)
        {
            float angle=Mathf.PI*2/app.World.Width;
            void Draw()=>v.Tick(nav,demo.CityMaps,site,angle,0,v.Town,0);
            Draw();
            var lit=Shot(null,true);
            Color32[] absent;
            var restore=v.SuppressEraYard(target);
            try
            {
                Draw();
                absent=Shot(null,true);
            }
            finally {restore();Draw();}
            var same=Shot(null,true);
            int w=cam.pixelWidth,h=cam.pixelHeight;
            var pixels=new bool[w*h];
            var axis=new Vector3((float)target.Axis.X,0,(float)target.Axis.Y);
            var forward=new Vector3(-axis.z,0,axis.x);
            var transform=v.EraPlacement;
            var screen=mesh.vertices.Select(p=>v.Frame.Screen(transform.MultiplyPoint3x4(p))).ToArray();
            var indices=mesh.triangles;
            int projected=0,visible=0;
            static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
            static int Diff(Color32 a,Color32 b)=>Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
            for(int i=0;i<indices.Length;i+=3)
            {
                var a=screen[indices[i]];var b=screen[indices[i+1]];var c=screen[indices[i+2]];
                float area=Cross(b-a,c-a);
                if(Math.Abs(area)<.01f)continue;
                int x0=Math.Max(0,Mathf.FloorToInt(Math.Min(a.x,Math.Min(b.x,c.x))));
                int x1=Math.Min(w-1,Mathf.CeilToInt(Math.Max(a.x,Math.Max(b.x,c.x))));
                int y0=Math.Max(0,Mathf.FloorToInt(Math.Min(a.y,Math.Min(b.y,c.y))));
                int y1=Math.Min(h-1,Mathf.CeilToInt(Math.Max(a.y,Math.Max(b.y,c.y))));
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    int p=x+w*y;
                    if(pixels[p])continue;
                    var q=new Vector2(x+.5f,y+.5f);
                    if(Cross(b-a,q-a)*area<0 || Cross(c-b,q-b)*area<0 || Cross(a-c,q-c)*area<0)continue;
                    pixels[p]=true;
                    projected++;
                    if(Diff(lit[p],same[p])<=5 && Diff(absent[p],same[p])>10)visible++;
                }
            }
            Report($"YARDPIXELS {site.Key} {mesh.name} {target.Centre} visible={visible}/{projected}");
            return visible/(float)Math.Max(1,projected);
        }

        // Observe the normal on-screen mesh and its production instance. The
        // survey can change with imported model dimensions or a working plot.
        static async Task<int> EraYardPortraits(TownSite town,int era,float span,string label,
            params (string file,CityYardKind kind,int dye)[] requests)
        {
            var v=demo.Streets;
            var craft=TownArchitecture.YardCraftOf(town.ArchitectureFamily??town.Family);
            var spots=v.EraCourtyards.Where(y=>y.Kind!=CityYardKind.Tree).ToArray();
            var occupied=CityParcelIndex.Paving(v.Plan.City,960);
            foreach(var lot in v.Plan.Layout.Lots)
                foreach(var building in lot.Buildings)occupied.Add(building.Footprint);
            int shots=0;
            foreach(var (file,kind,dye) in requests)
            {
                bool Fits(CityYard y)
                {
                    var key=TownArchitecture.YardKey(y.Kind,y.Variant,era,craft,true);
                    return key.kind==kind && (dye<0 || key.dye==dye);
                }
                var options=spots.Where(Fits).Where(y=>y.Centre.Length<155)
                    .OrderBy(y=>v.EraYardBlocked(y)*200+(v.EraYardDrawn(y)?0:100)+y.Centre.Length).Take(10).ToArray();
                bool captured=false;
                foreach(var target in options)
                {
                    var at=new Vector2((float)target.Centre.X,(float)target.Centre.Y);
                    await CentreOn(town.Offset(at),span*61);
                    await Frames(10);
                    if(!demo.InStreets || v.Site?.Key!=town.Key || v.Plan.Era!=era || !v.Paved)continue;
                    var mesh=v.EraYardDrawn(target);
                    if(!mesh)continue;
                    var actual=v.EraPlacement.MultiplyPoint3x4(Vector3.zero);
                    float size=v.EraPlacement.GetColumn(0).magnitude;
                    Check(Mathf.Abs(v.EraPlacement.GetColumn(1).magnitude-1)<.0001f,"scaled working height");
                    float shift=Vector2.Distance(at,new Vector2(actual.x,actual.z));
                    Check(shift+size*target.Radius<=target.Radius+.001,"prop left original reservation");
                    if(file=="reeds" && town.Key==5 && Vector2.Distance(at,new Vector2(45.05f,2.29f))<.2f)
                    {
                        float gap=Vector2.Distance(new Vector2(actual.x,actual.z),new Vector2(45.380745f,1.663563f));
                        Report($"PALM 65384/3 start={at} fitted={actual} size={size:F3} clearance={gap-target.Radius*size:F3}");
                        Check(gap>target.Radius*size+.42,"palm inside reed shelter");
                        Shot("palm-and-shelter");
                    }
                    if(EraYardVisibility(v,target,mesh)<.55f)continue;
                    float radius=mesh.vertices.Max(p=>Mathf.Sqrt(p.x*p.x+p.z*p.z));
                    Check(radius<=target.Radius+.001 && mesh.bounds.max.y<=2.6f &&
                        !occupied.Blocked(target.Centre,target.Centre,radius+.15),
                        "historical yard outside its reserved area "+mesh.name);
                    var pos=v.Frame.Screen(new Vector3(at.x,0,at.y));
                    Check(Vector2.Distance(pos,v.Frame.Viewport.center)<18,"off-centre courtyard "+file);
                    Report($"YARD {label} {file} at={at} model={mesh.name} radius={radius:F3}/{target.Radius:F3} "+
                        $"vertices={mesh.vertexCount} hits={v.EraYardBlocked(target)} yards={v.YardsDrawn} trees={v.YardTreesDrawn}");
                    Shot($"{label}-{file}");
                    shots++;captured=true;break;
                }
                if(!captured)Report($"YARD {label} {file} no clear submitted example among {options.Length} candidates");
            }
            return shots;
        }

        static async Task<int> EraHomeYards(TownSite town,int era,float span)
        {
            string name="era-"+era;
            switch(era)
            {
                case 0:return await EraYardPortraits(town,era,span,name,
                    ("drying",CityYardKind.Garden,-1),("jars",CityYardKind.Pots,-1),("quern",CityYardKind.Bench,-1));
                case 1:return await EraYardPortraits(town,era,span,name,
                    ("reeds",CityYardKind.Stall,-1),("loom",CityYardKind.Bench,1),("garden",CityYardKind.Garden,-1));
                case 2:return await EraYardPortraits(town,era,span,name,
                    ("well",CityYardKind.Well,-1),("shade",CityYardKind.Stall,-1));
                case 3:return await EraYardPortraits(town,era,span,name,
                    ("cart",CityYardKind.Stall,-1),("barrel",CityYardKind.Pots,0));
                case 4:return await EraYardPortraits(town,era,span,name,
                    ("bench",CityYardKind.Bench,-1),("cases",CityYardKind.Pots,0));
                default:return 0;
            }
        }

        static async Task EraNeighbourhoods()
        {
            var original=site;
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            try
            {
                // Opening spacing changes the number and ids of capitals.
                // Retain all four regional walks in four distinct traditions.
                var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach(var (preferred,era) in new[]{(4,2),(48,3),(33,2),(12,4)})
                {
                    site=catalogue.Sites.Where(s=>!s.Village && s.City?.Alive==true && s.Scale>0 &&
                        s.Key!=original.Key && CityViewBuilder.EraOf(s)<=era &&
                        !string.IsNullOrEmpty(s.ArchitectureFamily??s.Family) && !seen.Contains(s.ArchitectureFamily??s.Family))
                        .OrderByDescending(s=>s.Key==preferred).ThenByDescending(s=>s.Population).ThenBy(s=>s.Key).FirstOrDefault();
                    Check(site!=null,"four distinct regional building traditions are required");
                    int id=site.Key;
                    seen.Add(site.ArchitectureFamily??site.Family);
                    Report($"DISTRICT census preferred={preferred} selected={id} sample={seen.Count}/4");
                    CityMapLayer.PreviewEra=era;
                    string family=site.ArchitectureFamily??site.Family;
                    string label=$"era-{era}-{family.ToLowerInvariant()}";
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float span=Mathf.PI*2/app.World.Width/site.Scale;
                    await CentreOn(site.Location,span*7.4f);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==id && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==era,"regional street "+label,55);
                    app.SetFieldSaveTestPause(false);
                    await Frames(72);
                    app.SetFieldSaveTestPause(true);
                    var v=demo.Streets;
                    var sight=new CityPoint(v.Frame.Forward.x,v.Frame.Forward.z).Normalized;
                    var homes=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Construction==0 &&
                        b.Kind is CityBuildingKind.House or CityBuildingKind.Rowhouse or CityBuildingKind.Villa)
                        .OrderBy(b=>b.Centre.Length).Take(36).ToArray();
                    Check(homes.Length>0,"no regional homes "+label);
                    var graph=v.Plan.City.Graph;
                    var home=homes[0];
                    var focus=home.Centre;
                    double score=double.MaxValue;
                    foreach(var b in homes)
                    {
                        var front=b.Centre-b.Axis.Perp*(b.Depth*.5);
                        foreach(var e in graph.Edges)
                        {
                            if(!e.Alive || e.Class>=StreetClass.Expressway || e.Bridge)continue;
                            var a=graph.PA(e);var end=graph.PB(e);
                            double gap=CityGeometry.SegmentDistance(front,a,end,out double t);
                            var street=CityPoint.Lerp(a,end,t);
                            if(CityPoint.Dot(street-front,b.Axis.Perp)>0 || t<.1 || t>.9)continue;
                            double rank=Math.Abs(gap-graph.PavedHalfWidth(e.Class)-1.5)+
                                .046*b.Centre.Length-6*CityPoint.Dot(sight,b.Axis.Perp);
                            if(rank>=score)continue;
                            home=b;score=rank;focus=CityPoint.Lerp(front,street,.29);
                        }
                    }
                    var at=new Vector2((float)focus.X,(float)focus.Y);
                    await CentreOn(site.Offset(at),span*17);
                    await Frames(24);
                    Check(v.Site?.Key==id && v.Plan.Era==era && v.HousesDrawn>0,"regional road "+label);
                    Shot(label+"-street");
                    var detail=CityPoint.Lerp(focus,home.Centre,.51);
                    await CentreOn(site.Offset(new Vector2((float)detail.X,(float)detail.Y)),span*38);
                    await Frames(18);
                    Check(v.Site?.Key==id && v.Plan.Era==era && v.HousesDrawn>0,"regional home "+label);
                    Report($"DISTRICT {label} city={site.Key} family={family} home={home.Kind} plots={v.HousesDrawn} "+
                        $"yards={v.YardsDrawn} trees={v.YardTreesDrawn} batches={v.Batches} at={at}");
                    Shot(label+"-home");
                    await EraYardPortraits(site,era,span,label,
                        ("court",era==4 ? CityYardKind.Bench : CityYardKind.Stall,-1));
                }
            }
            finally
            {
                app.SetFieldSaveTestPause(true);
                CityMapLayer.PreviewEra=5;
                site=original;
            }
        }

        static async Task CheckEraStreets()
        {
            var town=site;
            app.SetFieldSaveTestPause(true);
            double midday=.5-town.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float span=Mathf.PI*2/app.World.Width/town.Scale;
            int faults=0;
            for(int era=0;era<=5;era++)
            {
                CityMapLayer.PreviewEra=era;
                await CentreOn(town.Location,span*7.4f);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==town.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==era,"street stage "+era,55);
                app.SetFieldSaveTestPause(false);
                await Frames(109);
                app.SetFieldSaveTestPause(true);
                var v=demo.Streets;
                var homes=v.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Construction==0).OrderBy(b=>b.Centre.Length).ToArray();
                int invalidAxes=0;
                foreach(var lot in v.Plan.Layout.Lots)
                foreach(var building in lot.Buildings)
                {
                    if(Math.Abs(building.Axis.Length-1)<.00001)continue;
                    if(++invalidAxes>8)continue;
                    Report($"INVALID AXIS city={v.Site.Key} era={era} kind={building.Kind} zone={lot.Zone} "+
                        $"centre={building.Centre} axis=({building.Axis.X:R},{building.Axis.Y:R}) "+
                        $"size={building.Width:F3}/{building.Depth:F3} storeys={building.Storeys} "+
                        $"facility={building.Facility!=null} infill={building.Infill} construction={building.Construction}");
                }
                Check(invalidAxes==0,$"{invalidAxes} buildings lack a unit frontage at era {era}");
                var homesOnly=homes.Where(b=>b.Kind is CityBuildingKind.House or CityBuildingKind.Hut or CityBuildingKind.Villa or CityBuildingKind.Rowhouse).ToArray();
                var guide=v.ValidationRoadSigns.FirstOrDefault(x=>x.Link!=null);
                int arms=v.StreetSignals?.Arms.Count??0;
                Report($"ERA {era} city={v.Site.Key} culture={v.Site.Family} houses={v.HousesDrawn} buildings={homes.Length} types={string.Join(" ",homes.GroupBy(b=>b.Kind).Select(g=>g.Key+"="+g.Count()))} signs={v.ValidationRoadSigns.Count} guide={guide.Text} arms={arms} riders={v.Riders.Count} batches={v.Batches}");
                if(homes.Length==0 || v.HousesDrawn==0 || era<5 && arms!=0 ||
                    era<4 && v.ValidationRoadSigns.Any(x=>x.Kind!=CityStreetSignArt.Kind.Destination))faults++;
                Shot($"era-{era}-town");
                var home=homesOnly.FirstOrDefault()??homes.FirstOrDefault();
                var c=home?.Centre??default;
                var at=new Vector2((float)c.X,(float)c.Y);
                await CentreOn(town.Offset(at),span*23.5f);
                await Frames(30);
                if(!demo.InStreets || v.Plan.Era!=era || v.Site.Key!=town.Key || v.HousesDrawn<1)faults++;
                Shot($"era-{era}-home");
                Report($"HOME {era} at={at} homes={v.HousesDrawn} batches={v.Batches}");
                if(guide.Link!=null)
                {
                    await CentreOn(town.Offset(new Vector2((float)guide.Point.X,(float)guide.Point.Y)),span*42);
                    await Frames(20);
                    if(demo.InStreets && v.Site?.Key==town.Key)
                    {
                        Shot($"era-{era}-way");
                        Report($"BOARD {era} {guide.Text} letters={v.ValidationCharacters(guide)}/{guide.Text.Length}");
                    }
                }
                if(era<5 && await EraHomeYards(town,era,span)==0)faults++;
            }
            await EraNeighbourhoods();
            Check(faults==0,"visible age or traffic mismatch");
        }
    }
}
#endif
