// -cityMode Boulevards / BoulevardLegacy. Measure actual modern arterials
// where old walled streets round the head of a narrow creek.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        // Read the same locally recorded bands as WriteCase. Loading a
        // later campaign cannot restore an older assignment of town keys.
        internal static CitySite ReadCoastalSurvey(BinaryReader input,ulong expectedSeed,CityForm form=CityForm.Radial)
        {
            if(input.ReadInt32()!=0x43525631)throw new InvalidDataException("coastal survey format");
            var site=new CitySite{Seed=input.ReadUInt64(),HalfExtent=input.ReadDouble(),
                FoundingScale=input.ReadDouble(),IsCapital=input.ReadBoolean(),Form=(CityForm)input.ReadByte(),
                RuralStage=input.ReadInt32(),Trade=(CountryTrade)input.ReadInt32()};
            if(site.Seed!=expectedSeed || site.Form!=form || site.HalfExtent!=3600)
                throw new InvalidDataException("expected the original coast survey "+expectedSeed);
            var chart=new CityViewTerrain(site.HalfExtent,null,null);
            if(input.ReadInt32()!=chart.bands.Length)throw new InvalidDataException("coastal survey bands");
            foreach(var band in chart.bands)
            {
                if(input.ReadInt32()!=band.N || input.ReadDouble()!=band.Half || input.ReadDouble()!=band.Pitch ||
                    input.Read(band.Kind,0,band.Kind.Length)!=band.Kind.Length)
                    throw new InvalidDataException("coastal survey scale");
            }
            site.Terrain=chart;
            int trunks=input.ReadInt32();
            if(trunks<1 || trunks>256)throw new InvalidDataException("coastal survey trunks");
            for(int i=0;i<trunks;i++)
            {
                int n=input.ReadInt32();
                if(n<1 || n>2000)throw new InvalidDataException("coastal survey road count");
                var line=new CityPoint[n];
                for(int j=0;j<n;j++)line[j]=new CityPoint(input.ReadDouble(),input.ReadDouble());
                site.Trunks.Add(line);
            }
            return site;
        }

        internal static CityGrowth ReadCurtain66(string path)
        {
            using var input=new BinaryReader(File.OpenRead(path));
            var city=new CityGrowth(ReadCoastalSurvey(input,15487681753899510473UL));
            int calls=input.ReadInt32();
            if(calls<1 || calls>256)throw new InvalidDataException("coastal survey stages");
            for(int i=0;i<calls;i++)
            {
                int era=input.ReadInt32(),population=input.ReadInt32();
                if(era>2)break;
                city.Grow(era,population);
            }
            if(city.Era!=2)throw new InvalidDataException("missing coastal walled stage");
            return city;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Preserve the exact pre-expansion coastal district even when a
        // new campaign assigns the same key to an inland settlement.
        static async Task CheckCurtain66()
        {
            string chart=Environment.GetEnvironmentVariable("ORBIS_QA_TERRAIN66");
            if(!string.IsNullOrWhiteSpace(chart))
            {
                var city=CityViewTerrain.ReadCurtain66(chart);
                var layout=CityLayout.Build(city);layout.FinishApproaches(city);
                var ring=CityStreetWallPlan.Build(city).Single(r=>r.Rank==0);
                Check(ring.Portals.Any(p=>(p.Centre-new CityPoint(255.85,-453.04)).Length<1) &&
                    city.Core.Count>120 && ring.Spans.Count>120,"changed coastal district in archived chart");
                int samples=0,wet=0;
                var ground=city.Site.Terrain;
                foreach(var s in ring.Spans)
                {
                    int count=2*Math.Max(1,(int)Math.Ceiling(s.Length*4));
                    for(int i=0;i<=count;i++)
                    {
                        var p=CityPoint.Lerp(s.A,s.B,(double)i/count);
                        samples++;
                        if(ground.IsWater(p.X,p.Y) || ground.IsSteep(p.X,p.Y))wet++;
                    }
                }
                Report($"CURTAIN66 archived chart seed={city.Site.Seed} core={city.Core.Count} spans={ring.Spans.Count} portals={ring.Portals.Count} samples={samples} obstructed={wet}");
                const int size=960;
                var map=CityMapRaster.Render(city,layout,size,48,true,windowCentre:new CityPoint(-46.75,-123.96));
                var image=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
                try
                {
                    image.LoadRawTextureData(map);image.Apply();
                    File.WriteAllBytes(Path.Combine(Folder,"legacy-curtain-66-map.png"),image.EncodeToPNG());
                }
                finally{UnityEngine.Object.Destroy(image);}
                Check(wet==0,"the recorded crest clips the original #66 inlet");
                return;
            }
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"),false);
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            site=catalog.Sites.Single(s=>s.Key==66);
            int old=CityMapLayer.PreviewEra;
            CityMapLayer.PreviewEra=2;
            try
            {
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==2 &&
                    demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Rings?.Count>0,"legacy curtain",90);
                var plan=demo.CityMaps.StreetPlan(site.Key);
                WriteCase(site,plan);
                var city=plan.City;var ground=city.Site.Terrain;
                var ring=demo.Streets.Rings.Single(r=>r.Rank==0);
                Check(city.Site.Form==CityForm.Radial && city.Core?.Count>120 && ring.Spans.Count>120 &&
                    ring.Portals.Count>0,"different town loaded at legacy coastal #66");
                int samples=0,wet=0;
                CityPoint focus=ring.Portals[0].Centre;
                foreach(var s in ring.Spans)
                {
                    int count=2*Math.Max(1,(int)Math.Ceiling(s.Length*2));
                    for(int i=0;i<=count;i++)
                    {
                        var at=CityPoint.Lerp(s.A,s.B,(double)i/count);
                        samples++;
                        if(!ground.IsWater(at.X,at.Y) && !ground.IsSteep(at.X,at.Y))continue;
                        if(wet++>=12)continue;
                        focus=at;
                        Report($"CURTAIN66 shore at={at} from={s.A} to={s.B} gate={s.Gate} section={s.Section} wet={ground.IsWater(at.X,at.Y)}");
                    }
                }
                Report($"CURTAIN66 core={city.Core.Count} spans={ring.Spans.Count} portals={ring.Portals.Count} samples={samples} obstructed={wet}");
                await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)),ppt*12);
                await Frames(24);
                Shot("legacy-curtain-66");
                Check(wet==0,"legacy #66 curtain crosses water or an occupied hillside");
            }
            finally{CityMapLayer.PreviewEra=old;}
        }

        static async Task CheckBoulevards(bool legacy)
        {
            if(legacy) await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            int old=CityMapLayer.PreviewEra;
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            try
            {
                int straight=0,sharp=0,measured=0,narrow=0,photos=0;
                var candidates=new List<(int key,CityPoint at,double score)>();
                var keys=legacy?new[]{4,5,27,53,28,66,51,38,15,25,55,16,12,70,6,33}:
                    catalog.Sites.Where(t=>!t.Village && t.Scale>0).OrderByDescending(t=>t.RiverScore)
                        .ThenByDescending(t=>t.Population).ThenBy(t=>t.Key).Take(16).Select(t=>t.Key).ToArray();
                int avenues=0,belts=0,substandard=0;
                foreach(int key in keys)
                {
                    site=catalog.Sites.FirstOrDefault(s=>s.Key==key);
                    if(site==null)continue;
                    await CentreOn(site.Location,legacy?93:Mathf.PI*2/app.World.Width/site.Scale*1.25f);
                    await Wait(()=>demo.CityMaps?.StreetPlan(key)!=null && demo.CityMaps.ShownEra(key)==5,"boulevard "+site.Name,75);
                    var plan=demo.CityMaps.StreetPlan(key);
                    WriteCase(site,plan);
                    var graph=plan.City.Graph;
                    int count=0,hard=0,hairpins=0,shortTips=0;
                    double maxAngle=0,maxScore=-1;
                    CityPoint at=default;
                    // A corner on a historical plan can be too tight to
                    // widen. Measure the actual classes after all street
                    // splits, excluding bridge decks and intersections.
                    foreach(var node in graph.Nodes)
                    {
                        var arms=node.Edges.Select(id=>graph.Edges[id])
                            .Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
                        if(arms.Length!=2 || arms[0].Class!=arms[1].Class || arms.Any(e=>e.Bridge))continue;
                        var kind=arms[0].Class;
                        if(kind!=StreetClass.Arterial && kind!=StreetClass.Expressway)continue;
                        if(kind==StreetClass.Expressway)belts++;else avenues++;
                        double radius=graph.BendRadius(node.Id,arms[0],arms[1]);
                        if(radius+.0001>=(kind==StreetClass.Expressway?85:40))continue;
                        Report($"BEND RADIUS city={key} class={kind} at={node.P} measured={radius:F3}");
                        substandard++;
                    }
                    foreach(var wall in plan.City.Walls)
                    {
                        var loop=wall.RingStreet;
                        if(loop==null || loop.Count<3)continue;
                        double half=graph.PavedHalfWidth(StreetClass.Arterial);
                        for(int i=0;i<loop.Count;i++)
                        {
                            var a=loop[(i+loop.Count-1)%loop.Count];
                            var b=loop[i];var c=loop[(i+1)%loop.Count];
                            var d=b-a;var e=c-b;
                            if(d.Length<.12 || e.Length<.12)continue;
                            double rad=Math.Acos(Math.Clamp(CityPoint.Dot(d.Normalized,e.Normalized),-1,1));
                            double angle=rad*180/Math.PI;
                            double radius=(d.Length+e.Length)/(4*Math.Max(.0001,Math.Sin(.5*rad)));
                            double score=angle+Math.Min(2,half/radius)*35;
                            if(b.Length<demo.CityMaps.StreetRadius(key)*.9 && score>maxScore)
                            {maxScore=score;at=b;}
                            maxAngle=Math.Max(maxAngle,angle);
                            if(angle>32)hard++;
                            if(angle>25 && radius<half*1.35)hairpins++;
                            if(angle<12)straight++;
                            count++;
                        }
                    }
                    foreach(var e in graph.Edges)
                        if(e.Alive && e.Class>=StreetClass.Arterial && e.Class<StreetClass.Rail && !e.Bridge &&
                           (graph.Degree(e.A)==1 || graph.Degree(e.B)==1) &&
                           (graph.PB(e)-graph.PA(e)).Length<graph.PavedHalfWidth(e.Class)*1.52)shortTips++;
                    Report($"AVENUE {key} walls={plan.City.Walls.Count} vertices={count} gt32={hard} pinch={hairpins} max={maxAngle:F1} tips={shortTips} at={at} half={graph.PavedHalfWidth(StreetClass.Arterial):F2}");
                    sharp+=hard;narrow+=hairpins;measured+=count;
                    if(maxScore>0)candidates.Add((key,at,maxScore));
                }
                foreach(var sample in candidates.OrderByDescending(x=>x.score).Take(6))
                {
                    site=catalog.Sites.First(s=>s.Key==sample.key);
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                    var spot=site.Offset(new Vector2((float)sample.at.X,(float)sample.at.Y));
                    await CentreOn(spot,ppt*5);
                    await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==5 &&
                        demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"street view",90);
                    await Frames(82);
                    Shot("avenue-"+site.Key);
                    await CentreOn(spot,ppt*10);
                    await Frames(38);
                    Shot("bend-"+site.Key);photos++;
                }
                Report($"RINGS corners={measured} shallow={straight} gt32={sharp} tight={narrow} cameras={photos}");
                Report($"PAVED BENDS avenues={avenues} beltways={belts} underRadius={substandard}");
                Check(avenues>0 && substandard==0,"published roadway below its design radius");
                Check(measured>100 && photos>=3,"no modern waterfront avenues surveyed");
                Check(sharp<measured*.065 && narrow<measured*.023,
                    "real waterfront districts still exhibit clipped ends or acute bends");
            }
            finally{CityMapLayer.PreviewEra=old;}
        }
    }
}
#endif
