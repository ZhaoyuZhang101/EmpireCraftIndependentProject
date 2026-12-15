// -cityMode Delta66: repeat the user-reported camera exactly, even when
// the worst scored corner has moved to a different part of the map.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        internal void WriteChart(BinaryWriter writer)
        {
            writer.Write(bands.Length);
            foreach(var band in bands)
            {
                writer.Write(band.N);writer.Write(band.Half);
                writer.Write(band.Pitch);writer.Write(band.Kind);
            }
        }
    }
    public static partial class LivingCityPlayProbe
    {
        static void WriteCase(TownSite owner,CityViewResult view,string folder=null)
        {
            var config=view.City.Site;
            if(!(config.Terrain is CityViewTerrain chart))return;
            using var writer=new BinaryWriter(File.Create(Path.Combine(folder??Folder,"terrain-"+owner.Key+".bin")));
            writer.Write(0x43525631);
            writer.Write(config.Seed);writer.Write(config.HalfExtent);
            writer.Write(config.FoundingScale);writer.Write(config.IsCapital);
            writer.Write((byte)config.Form);writer.Write(config.RuralStage);writer.Write((int)config.Trade);
            chart.WriteChart(writer);
            writer.Write(config.Trunks.Count);
            foreach(var trunk in config.Trunks)
            {
                writer.Write(trunk.Length);
                foreach(var p in trunk){writer.Write(p.X);writer.Write(p.Y);}
            }
            var era=CityViewBuilder.EraOf(owner);
            var plan=config.UnwalledVillage
                ? new List<(int era,int population)>{(view.Era,view.Population)}
                : CityViewBuilder.Plan(CityViewBuilder.History(owner,era),era,view.Era);
            writer.Write(plan.Count);
            foreach(var (n,pop) in plan){writer.Write(n);writer.Write(pop);}
            writer.Write(config.PassengerCorridors?.Length??-1);
            if(config.PassengerCorridors!=null)
                foreach(var p in config.PassengerCorridors){writer.Write(p.X);writer.Write(p.Y);}
        }

        // Freeze the pre-expansion world as an optional compatibility fixture.
        // Never write into the player's campaign directory.
        static async Task ArchiveOpening()
        {
            app.SetFieldSaveTestPause(true);
            var original=app.World;
            var cat=new TownSiteCatalog(demo.Empire);cat.Refresh();
            var expected=cat.Sites.OrderBy(s=>s.Key).Select(s=>(s.Key,s.Tile)).ToArray();
            string path=app.FieldCheckpoint(Path.Combine(Folder,"slot"));
            await Wait(()=>!app.Busy && app.World!=original,"read archived founding map",200);
            await Wait(()=>(demo=app.GetComponentsInChildren<TownCivilizationDemo>()
                .FirstOrDefault(d=>d.Empire?.Map==app.World))!=null && demo.MayVisitCity,"load archived sites",100);
            var after=new TownSiteCatalog(demo.Empire);after.Refresh();
            Check(expected.SequenceEqual(after.Sites.OrderBy(s=>s.Key).Select(s=>(s.Key,s.Tile))),"seat moved on archive");
            Report($"Archive {path} {expected.Length} town centres stable");
        }
        static async Task CheckDeltaRoads()
        {
            string archived=Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT");
            if(!string.IsNullOrWhiteSpace(archived))await RestoreCampaign(archived,false);
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            site=catalog.Sites.First(s=>s.Key==66);
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*4);
            await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==5,"district 66",90);
            var city=site;
            var focus=new CityPoint(30.24,715.28);
            var spot=site.Offset(new Vector2((float)focus.X,(float)focus.Y));
            var overview=site.Offset(new Vector2(325.62f,-596.10f));
            await CentreOn(spot,ppt*5);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"66 bridge",90);
            await Frames(150);
            var sectors=demo.Streets.PortalDistricts().ToArray();
            Report($"FOCUS {demo.Streets.Site.Key}, neighbours={string.Join(",",sectors.Select(z=>z.Site.Key))}");
            int cut=0,wet=0,branches=0,total=0;
            foreach(var s in sectors)
            {
                WriteCase(s.Site,s.Plan);
                var g=s.Plan.City.Graph;
                if(s.Site.Key==66)
                {
                    using var chart=new BinaryWriter(File.Create(Path.Combine(Folder,"banks-66.bin")));
                    int missed=0,phantom=0,river=0;
                    const int extent=250;
                    for(int y=-extent;y<=extent;y++)
                    for(int x=-extent;x<=extent;x++)
                    {
                        var q=focus+new CityPoint(x,y);
                        var sample=TownSettlement.SurveyTerrain(s.Site,app.World,new Vector2((float)q.X,(float)q.Y),true);
                        bool measured=sample==UrbanTerrainKind.River;
                        bool wasWet=g.Water(q.X,q.Y);
                        if(measured)river++;
                        if(!wasWet && measured)missed++;
                        if(wasWet && sample==UrbanTerrainKind.DryFlat)phantom++;
                        chart.Write((byte)(measured?3:sample==UrbanTerrainKind.SeaWater?1:sample==UrbanTerrainKind.SteepSlope?2:0));
                    }
                    Report($"SURVEY pitched 1m river={river} missed={missed} phantom={phantom} scale={s.Site.Scale:R}");
                    Check(river>2000 && missed==0 && phantom==0,"road survey diverges from published bank/onshore samples");
                }
                CityPoint Local(CityPoint p)=>PortalLocal(city,s.Site.Offset(new Vector2((float)p.X,(float)p.Y)))-focus;
                var centre=Local(default);
                var orient=Local(new CityPoint(1,0))-centre;
                Report($"DISTRICT {s.Site.Key} at={centre} axis={orient} count={g.Edges.Count} spans={s.Plan.Layout.Bridges.Count}");
                using var log=new StreamWriter(Path.Combine(Folder,"streets-"+s.Site.Key+".txt"));
                foreach(var edge in g.Edges)
                {
                    if(!edge.Alive)continue;
                    var a=Local(g.PA(edge));var b=Local(g.PB(edge));
                    if(CityGeometry.SegmentDistance(default,a,b,out _)>235)continue;
                    total++;
                    int ca=g.Degree(edge.A),cb=g.Degree(edge.B);
                    string description=$"#{s.Site.Key}:{edge.Id} {edge.Class} age={edge.Era} {a} -> {b} [{ca}/{cb}] deck={edge.Bridge}";
                    log.WriteLine(description);
                    if(edge.Class==StreetClass.Rail)continue;
                    if(ca==1 || cb==1)
                    {
                        var end=ca==1?a:b;
                        if(Math.Abs(end.Y)<102 && Math.Abs(end.X)<177)
                        {
                            if(edge.Class>=StreetClass.Arterial)cut++;else branches++;
                            Report("END "+description);
                        }
                    }
                    for(double q=0;q<(b-a).Length;q+=.75)
                    {
                        var pt=CityPoint.Lerp(g.PA(edge),g.PB(edge),q/(b-a).Length);
                        if(!g.Water(pt.X,pt.Y) || s.Plan.Layout.BridgeHeight(pt)>0)continue;
                        Report("UNSUPPORTED "+description);
                        wet++;break;
                    }
                }
            }
            Report($"DELTA ends={cut} branches={branches} wet={wet} edges={total}");
            // Keep immutable planning data, not a pooled surface. The
            // next camera move can unload an adjoining street sheet.
            var ownerPlan=sectors.First(s=>s.Site.Key==city.Key).Plan;
            Shot("delta-66");
            await CentreOn(spot,ppt*10);await Frames(75);Shot("bridge-66");
            await CentreOn(spot,ppt*2.15f);await Frames(85);Shot("delta-66-map");
            await CentreOn(overview,ppt*5);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"66 point",60);
            await Frames(120);Shot("peninsula-66");
            Check(total>10 && cut==0 && wet==0,"unconnected river avenue or deck missing");
            var waterfront=ownerPlan.Layout;
            Report($"RIVERSIDE walks={waterfront.Greenways.Count} trees={waterfront.GardenParts.Count}");
            var testBake=CityStreetPaving.Bake(ownerPlan.City,waterfront,focus,300);
            Report($"Walks connected to A* pavements={testBake.ParkConnections}");
            int crossings=0;
            foreach(var deck in ownerPlan.Layout.Bridges)
            {
                if(deck.Class!=StreetClass.Arterial || ((deck.Start+deck.End)*.5-focus).Length>175)continue;
                var g=ownerPlan.City.Graph;
                var edge=g.Edges[deck.Edge];
                Report($"DECK {deck.Edge} span={deck.Length:F1}m channel={deck.WaterLength:F1}m from={deck.Start-focus} to={deck.End-focus}");
                Check(!g.Water(deck.Start.X,deck.Start.Y) && !g.Water(deck.End.X,deck.End.Y) &&
                    g.Degree(edge.A)>1 && g.Degree(edge.B)>1,"dry bridge approaches required at both ends");
                crossings++;
            }
            Check(crossings>=2,"missing industrial spur or belt-road crossing");
        }
    }
}
#endif
