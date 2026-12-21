// -cityMode GateFlags, GateAnnex or GateFilm in a disposable, paused play session.
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal CityGateStandard ProbeStandard => gateStandard;
        internal bool StandardGate(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate) =>
            !Fallen(ring) && !ring.GateLost(gate,Damage(ring)) && !SharedElsewhere(ring,gate.Centre) &&
            !plan.Layout.WallAt(gate.Centre).FramedGate;
        internal bool ProbeWaterPassage(CityPoint centre) => surveyedGates.TryGetValue(centre,out var gate) &&
            gate.Water && gate.Compact && !gate.Court && !gate.Bridge;
        internal int ProbeDistantGate(CityPoint centre)
        {
            if(finest || !frame.Visible(P(centre,8),30))return -1;
            foreach(var batch in groups)
            {
                if(!batch.Key || batch.Key!=gateStandard?.OverviewMesh)continue;
                foreach(var matrix in batch.Value)
                {
                    var pos=matrix.MultiplyPoint3x4(Vector3.zero);
                    if(Math.Abs(pos.x-centre.X)<.03 && Math.Abs(pos.z-centre.Y)<.03)return batch.Key.vertexCount;
                }
            }
            return 0;
        }
        internal Vector3 ProbeMast(CityPoint centre)
        {
            if(gateStandard!=null && groups.TryGetValue(gateStandard.Cloth,out var draws))
            foreach(var matrix in draws)
            {
                var point=matrix.MultiplyPoint3x4(Vector3.zero);
                if(Math.Abs(point.x-centre.X)<.03 && Math.Abs(point.z-centre.Y)<.03)return point;
            }
            throw new InvalidOperationException("No national standard submitted for gate "+centre);
        }
    }

#if UNITY_EDITOR
    public sealed partial class CityViewStage
    {
        internal CityGateStandard ProbeStandard => gateStandard;

        internal bool ProbeDistantStandard(CityPoint gate)
        {
            var bucket=BucketAt(gate);
            if((bucket.Centre-stageCam.transform.position).sqrMagnitude<DetailRange*DetailRange ||
                !GeometryUtility.TestPlanesAABB(planes,bucket.Survey))return false;
            bool mast=false,cloth=false;
            foreach(var (mesh,matrices,_,hero) in bucket.Draws)
            {
                if(!hero)continue;
                foreach(var matrix in matrices)
                {
                    var foot=matrix.MultiplyPoint3x4(Vector3.zero)-StageOrigin;
                    if(Math.Abs(foot.x-gate.X)>.04 || Math.Abs(foot.z-gate.Y)>.04)continue;
                    if(mesh==gateStandard.CloseMesh)cloth=true;
                    if(mesh.name.Contains("Standard"))mast=true;
                }
            }
            return mast && cloth && gateStandard.OverviewMesh && gateStandard.OverviewMesh.vertexCount is >0 and <=768;
        }
    }

#endif

    public static partial class LivingCityPlayProbe
    {
        static PolityFlags.Picture FlagSource(City city) =>
            PolityFlags.FlagOf(city.World,city.World.Chronicle.ActiveForRealm(city.Realm.Id).PolityId);

        static void CheckFlagPixels(CityGateStandard standard,City city,string label)
        {
            var face=FlagSource(city);
            var pattern=standard?.Pattern;
            Check(face!=null && pattern?.Source==face,label+" has a different flag from the nation panel");
            var colours=standard.Cloth.colors32;
            var material=standard.Cloth.uv;
            Check(material.Length==colours.Length && material.All(p=>p.x==0 && p.y==-74),
                label+" has no light-transmitting fabric");
            var pixels=new int[face.Width*face.Height];
            Check(colours.Length==pattern.Patches.Count*4 && colours.Length>0,label+" wrong cloth vertex count");
            for(int i=0;i<pattern.Patches.Count;i++)
            {
                var p=pattern.Patches[i];
                var c=colours[4*i];
                Check(c.a==255 && colours[4*i+1].Equals(c) && colours[4*i+2].Equals(c) &&
                    colours[4*i+3].Equals(c) && p.Left/CityGateFlagPattern.Fold==(p.Right-1)/CityGateFlagPattern.Fold,
                    label+" blended a colour or crossed a fold");
                for(int y=p.Top;y<p.Bottom;y++)
                for(int x=p.Left;x<p.Right;x++)
                {
                    int at=y*face.Width+x;
                    Check(pixels[at]==0,label+" overlapping flag colours");
                    pixels[at]=1+(c.r<<16 | c.g<<8 | c.b);
                }
            }
            var rgba=face.Rgba;
            for(int i=0;i<pixels.Length;i++)
            {
                int j=i*4;
                int wanted=rgba[j+3]<128 ? 0 : 1+(rgba[j]<<16 | rgba[j+1]<<8 | rgba[j+2]);
                Check(pixels[i]==wanted,label+" wrong texel "+i);
            }
            Report($"FLAG {label} realm={city.Realm.Id} pixels={pixels.Length} patches={pattern.Patches.Count} colours={pixels.Distinct().Count()}");
        }

#if UNITY_EDITOR
        static void CheckFlagSuccession(City city)
        {
            var world=city.World;
            var other=world.Cities.First(c=>c.Alive && c.Realm?.Alive==true && c.Realm!=city.Realm &&
                world.Chronicle.ActiveForRealm(c.Realm.Id) is { } p &&
                PolityFlags.SpecOf(world,p.PolityId)?.Realm==c.Realm.Id && FlagSource(c)!=null);
            var record=world.Chronicle.ActiveForRealm(other.Realm.Id);
            var original=record.RulingClanId;
            // A detached city tests transfer without changing a single owner
            // in the world. Restore the paused test chronicle before yielding.
            var test=new City {World=world,Realm=city.Realm};
            var flag=new CityGateStandard(false);
            try
            {
                flag.Fly(test,0,0,Vector3.right,0);
                var old=flag.Pattern.Source;
                var low=flag.Overview;
                var pixels=low.colors32;
                Check(low.vertexCount is >0 and <=768 && pixels.Distinct().Count()>1,"distant flag flat or too large");
                test.Realm=other.Realm;
                flag.Fly(test,.01f,0,Vector3.right,0);
                CheckFlagPixels(flag,test,"transfer");
                Check(old!=flag.Pattern.Source,"unchanged flag after transfer");
                Check(low==flag.Overview && !pixels.SequenceEqual(low.colors32),"overview did not follow transfer");
                old=flag.Pattern.Source;
                record.RulingClanId=Math.Max(0,original)+8192;
                flag.Fly(test,.5f,0,Vector3.right,0);
                CheckFlagPixels(flag,test,"succession");
                Check(old!=flag.Pattern.Source,"unchanged flag after succession");
                var first=flag.Cloth.vertices;
                flag.Fly(test,.6f,.12f,Vector3.right,0);
                Check(!flag.Cloth.vertices.SequenceEqual(first),"flag did not ripple");
                // A loading realm can temporarily have no valid current
                // entry. Check both the map worker and the two live meshes.
                var index=world.Chronicle.ActivePolityByRealmId;
                int who=test.Realm.Id,ended=record.EndedMonth;
                bool indexed=index.TryGetValue(who,out int active);
                void Missing(float at)
                {
                    Check(CityGateStandard.Survey(test)==null && flag.Fly(test,at,.12f,Vector3.right,0) &&
                        flag.Pattern.Source==null &&
                        flag.Pattern.Patches.All(p=>p.Rgb==(int)(test.Realm.Color&0xffffff)) &&
                        flag.Cloth.colors32.Distinct().Count()==1 && flag.Overview.colors32.Distinct().Count()==1,
                        "a ghost or unrelated crown supplied the town's banner");
                }
                try
                {
                    index[who]=world.Chronicle.ActiveForRealm(city.Realm.Id).PolityId;
                    Missing(1);
                    index.Remove(who);
                    record.EndedMonth=1;
                    Missing(1.5f);
                }
                finally
                {
                    record.EndedMonth=ended;
                    if(indexed)index[who]=active;
                    else index.Remove(who);
                }
                flag.Fly(test,2,.12f,Vector3.right,0);
                CheckFlagPixels(flag,test,"restored-chronicle");
                Check(low==flag.Overview && low.colors32.Distinct().Count()>1,"recovered banner missing from distant gate");
                test.Realm=null;
                Check(!flag.Fly(test,2.1f,.12f,Vector3.right,0) && flag.Cloth.vertexCount==0 &&
                    low.vertexCount==0,
                    "unowned city retained a flag");
            }
            finally
            {
                record.RulingClanId=original;
                UnityEngine.Object.Destroy(flag.CloseMesh);
                if(flag.OverviewMesh)UnityEngine.Object.Destroy(flag.OverviewMesh);
            }
        }

        // Hold the physical gate and camera fixed. Exercise the regular
        // street renderer for both owners before this paused QA world can
        // advance, then restore the site in the same call.
        static City CheckVisibleTransfer(LivingCitySurface view,CityPoint gate,Color32[] before)
        {
            var city=site.City;
            var world=city.World;
            var owner=city.Realm;
            var actual=FlagSource(city);
            var other=world.Cities.First(c=>c.Alive && c.Realm?.Alive==true && c.Realm!=owner &&
                world.Chronicle.ActiveForRealm(c.Realm.Id) is { } p &&
                PolityFlags.SpecOf(world,p.PolityId)?.Realm==c.Realm.Id && FlagSource(c) is { } flag && flag!=actual);
            var mast=view.ProbeMast(gate);
            var mesh=view.ProbeStandard.Cloth;
            void Redraw()=>view.Tick(nav,demo.CityMaps,site,Mathf.PI*2/app.World.Width,0,view.Town,0);
            try
            {
                city.Realm=other.Realm;
                Redraw();
                Check(view.ProbeMast(gate)==mast && view.ProbeStandard.Cloth==mesh,"transfer moved the mast or replaced the mesh");
                CheckFlagPixels(view.ProbeStandard,city,"live-owner");
                var after=Shot("gate-nation-transfer",true);
                int changed=0;
                var screen=view.Frame.Screen(mast+Vector3.up*2.35f);
                int x0=Math.Max(0,(int)screen.x-12),x1=Math.Min(cam.pixelWidth,(int)screen.x+168);
                int y0=Math.Max(0,(int)screen.y-70),y1=Math.Min(cam.pixelHeight,(int)screen.y+70);
                for(int y=y0;y<y1;y++)
                for(int x=x0;x<x1;x++)
                {
                    int i=y*cam.pixelWidth+x;
                    if(Math.Abs(before[i].r-after[i].r)+Math.Abs(before[i].g-after[i].g)+
                        Math.Abs(before[i].b-after[i].b)>60)changed++;
                }
                Report($"FLAG gate transfer {owner.Id} to {city.Realm.Id} changed={changed} same mast and mesh");
                Check(changed>500,"transfer absent from rendered street");
                WriteEnsign(FlagSource(city),"gate-nation-transfer-source");
            }
            finally
            {
                city.Realm=owner;
                Redraw();
            }
            Check(view.ProbeStandard.Pattern.Source==actual && view.ProbeMast(gate)==mast,"failed to restore owner");
            return other;
        }

        // Optional six-second, fixed-camera capture in the disposable play
        // world. Advance the street clock at 24 Hz, independently of the PNG
        // encoder's wall time. No field save or time-lapse interpolation.
        static async Task FilmGate(LivingCitySurface view,CityPoint gate,City other,float ppt)
        {
            const int rate=24,change=3*rate;
            var city=site.City;
            var owner=city.Realm;
            var mast=view.ProbeMast(gate);
            var cloth=view.ProbeStandard.Cloth;
            var ground=view.Frame.Ground(view.Frame.Screen(mast+Vector3.up*2.35f));
            await CentreOn(site.Offset(new Vector2(ground.x,ground.z)*CityViewTerrain.TownMetresPerCityMetre),ppt*68);
            var previous=cloth.vertices;
            int motion=0;
            var first=view.Plan;
            var last=first;
            for(int frame=0;frame<change*2;frame++)
            {
                await Frames(1);
                if(frame==change)WorldOps.TransferCity(city.World,city,other.Realm);
                if(view.Plan!=last)
                {
                    Report($"ANNEX published frame={frame} streets={LivingCitySurface.SameStreets(first,view.Plan)} active={demo.InStreets} paved={view.Paved}");
                    last=view.Plan;
                }
                Check(view.Site?.City==city && view.Paved && demo.InStreets,$"street disappeared at frame {frame}");
                view.Tick(nav,demo.CityMaps,view.Site,Mathf.PI*2/app.World.Width,0,view.Town,1f/rate);
                Check(view.ProbeMast(gate)==mast && view.ProbeStandard.Cloth==cloth &&
                    view.ProbeStandard.Pattern.Source==FlagSource(city),$"lost the national colours or mast at frame {frame}");
                var vertices=cloth.vertices;
                if(frame!=change && !previous.SequenceEqual(vertices))motion++;
                previous=vertices;
                Shot($"gate-film-{frame:D3}");
            }
            Check(motion>=change*2-2,"stationary cloth in the gate film");
            Report($"FLAG FILM frames={change*2} fps={rate} moving={motion} owner={owner.Id}->{city.Realm.Id} change={change}");
        }

        // Exercise the game's actual ownership transaction last. This probe
        // runs only in an isolated play world, which is discarded on exit.
        static async Task CheckGateAnnex(LivingCitySurface view,CityPoint gate,City other,float ppt)
        {
            var city=site.City;
            var previous=view.Plan;
            var owner=city.Realm;
            var old=FlagSource(city);
            var before=previous.City.Site.IsCapital;
            var capital=other.Realm.Capital;
            var originalKey=site.Key;
            CityPoint[] Gates()=>view.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>
                view.StandardGate(r,g)).Select(g=>g.Centre))
                .OrderBy(p=>CityPoint.Distance(p,gate)).ToArray();
            var was=Gates();
            var seat=previous.Layout.Lots.SelectMany(l=>l.Buildings).Single(b=>b.Kind==CityBuildingKind.Palace);
            var walls=previous.City.Walls.SelectMany(w=>w.Outline).ToArray();
            Report($"ANNEX before site={originalKey} capital={before} gates={string.Join(" ",was)}");
            app.World.Day-=.5;
            view.Column(Color.clear);
            view.ProbeWind=view.Frame.Right;
            await Wait(()=>view.StreetRainAmount<.01f,"dry annexed gate",12);
            if(Mode=="GateFilm")await FilmGate(view,gate,other,ppt);
            else WorldOps.TransferCity(city.World,city,other.Realm);
            Check(city.Realm==other.Realm && !owner.Cities.Contains(city) && city.Realm.Cities.Contains(city) &&
                city.Realm.Capital==capital && old!=FlagSource(city),"ownership did not transfer");
            await Frames(1);
            Check(demo.InStreets && view.ProbeStandard?.Pattern?.Source==FlagSource(city),"new flag missing after the transfer");
            Report($"ANNEX street active with new flag after {(Mode=="GateFilm"?"film":"one tick")}");
            await CentreOn(site.Location,ppt*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==originalKey && demo.Streets.Paved &&
                demo.Streets.Plan!=null && demo.Streets.Plan.City.Site.IsCapital==city.IsCapital() &&
                demo.Streets.Rings?.Count>0 && demo.CityMaps.HasNear(originalKey),"annexed gates and near map",50);
            site=demo.ChartSites.First(s=>s.Key==originalKey);
            view=demo.Streets;
            Check(site.City==city && view.Site.City==city && view.Plan.Era==2,"annex changed city identity or era");
            var now=Gates();
            Report($"ANNEX after realm={owner.Id}->{city.Realm.Id} capital={city.IsCapital()} rebuilt={view.Plan!=previous} gates={string.Join(" ",now)}");
            Check(now.Length>0,"annex removed all gates");
            var at=now[0];
            Report($"ANNEX nearest={CityPoint.Distance(at,gate):F3}m old={gate} new={at}");
            var halls=view.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.Hall).ToList();
            bool sameSeat=halls.Any(h=>h.Centre.Equals(seat.Centre) && h.Axis.Equals(seat.Axis) &&
                h.Footprint.SequenceEqual(seat.Footprint));
            bool sameWalls=walls.SequenceEqual(view.Plan.City.Walls.SelectMany(w=>w.Outline));
            Report($"ANNEX preserved walls={sameWalls} seat={sameSeat} scale={previous.City.Site.FoundingScale}->{view.Plan.City.Site.FoundingScale} form={previous.City.Site.Form}->{view.Plan.City.Site.Form}");
            Check(before && !city.IsCapital() && view.Plan!=previous && was.Length==now.Length &&
                was.All(p=>now.Contains(p)) && sameWalls && sameSeat,
                "a change of government moved the gates, curtain or civic address");
            var focus=site.Offset(new Vector2((float)at.X,(float)at.Y)*CityViewTerrain.TownMetresPerCityMetre);
            await CentreOn(focus,ppt*25);
            await Frames(15);
            var mast=view.ProbeMast(at);
            CheckFlagPixels(view.ProbeStandard,city,"annex-street");
            Shot("gate-annex-street");
            await CentreOn(focus,ppt*2.18f);
            await Frames(12);
            int vertices=view.ProbeDistantGate(at);
            Check(vertices is >0 and <=768 && view.ProbeStandard.Pattern.Source==FlagSource(city),
                "annex lost its distant flag");
            await CentreOn(focus,ppt*25);
            await Frames(12);
            Check(view.ProbeMast(at)==mast,"annexed gate moved on re-entry");
            CheckFlagPixels(view.ProbeStandard,city,"annex-return");
            Shot("gate-annex-return");
            Report($"ANNEX retained realm={city.Realm.Id} vertices={vertices} mast={mast}");
        }

#endif
        static void WriteEnsign(PolityFlags.Picture face,string name)
        {
            var texture=new Texture2D(face.Width,face.Height,TextureFormat.RGBA32,false,false);
            try
            {
                texture.LoadRawTextureData(face.Rgba);
                var source=texture.GetPixels32();
                for(int y=0;y<face.Height;y++)
                    texture.SetPixels32(0,face.Height-y-1,face.Width,1,source.Skip(y*face.Width).Take(face.Width).ToArray());
                texture.Apply();
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.Destroy(texture); }
        }

#if UNITY_EDITOR
        // The regional chart and the gate use the same river. Exercise the
        // published GPU field *before* waiting for optional background detail.
        // Raw signed distances isolate shoreline drift from waves and lighting.
        static void CheckLandingField(LivingCitySurface view,CityPoint gate)
        {
            var curves=app.World.Facts.RiverCurves;
            var ground=nav.SurfaceMaterial;
            var chart=ground.GetTexture("_RiverAtlas");
            var layout=ground.GetVector("_RiverAtlasLayout");
            var ready=ground.GetFloat("_RiverAtlasReady");
            var preview=ground.GetFloat("_RiverPreviewReady");
            Report($"RIVER first gate texture={chart?.width}x{chart?.height} pitch={layout.z} ready={ready} preview={preview}");
            Check(curves!=null && curves.SegmentCount>0 && chart && ready+preview>.5f,
                "no river field on first approach");
            const int columns=128,rows=32;
            var points=new Color[columns*rows];
            var expected=new float[points.Length];
            int count=0;
            void Add(float x,float y)
            {
                points[count]=new Color(x,y,0,0);
                expected[count++]=curves.SampleMap(x,y).Distance;
            }
            var state=view.ProbeWaterLanding(gate,out _,out var head);
            if(state=="drawn")
            {
                var loc=site.Offset(new Vector2((float)head.X,(float)head.Y)*CityViewTerrain.TownMetresPerCityMetre);
                Add((float)(Orbis.Planet.PlanetCoordinateSystem.MapU(loc)*app.World.Width),
                    (float)(Orbis.Planet.PlanetCoordinateSystem.MapV(loc)*app.World.Height));
            }
            // Include spots on both sides of channels, not just centre lines
            // and interpolation knots. Include corners and narrow tributaries.
            int samples=points.Length-count;
            for(int i=0;i<samples;i++)
            {
                var line=curves.SegmentAt((int)((long)i*curves.SegmentCount/samples));
                var a=line.A;var b=line.B;
                float x=Mathf.Lerp(a.X,b.X,.371f),y=Mathf.Lerp(a.Y,b.Y,.371f);
                switch(i%4)
                {
                    case 1:x+=.029f;break;
                    case 2:y-=.047f;break;
                    case 3:y+=.081f;break;
                }
                Add(Mathf.Repeat(x,curves.Width),Mathf.Clamp(y,.0001f,curves.Height-.0001f));
            }
            var mask=UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/ORBIS/Editor/RiverAtlasProbe.shader");
            Check(mask,"river field validation shader missing");
            var mat=new Material(mask);
            var cells=new Texture2D(columns,rows,TextureFormat.RGBAFloat,false,true){filterMode=FilterMode.Point};
            var target=RenderTexture.GetTemporary(columns,rows,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            var old=RenderTexture.active;
            bool asyncCompile=UnityEditor.ShaderUtil.allowAsyncCompilation;
            try
            {
                cells.SetPixels(points);cells.Apply(false);
                mat.SetTexture("_ProbeCells",cells);mat.SetFloat("_ProbePoints",1);
                mat.SetTexture("_RiverAtlas",chart);mat.SetVector("_RiverAtlasLayout",layout);
                mat.SetFloat("_RiverAtlasReady",ready);mat.SetFloat("_RiverPreviewReady",preview);
                mat.SetTexture("_VisualTex",ground.GetTexture("_VisualTex"));
                mat.SetVector("_MapSize",ground.GetVector("_MapSize"));
                UnityEditor.ShaderUtil.allowAsyncCompilation=false;
                UnityEditor.ShaderUtil.CompilePass(mat,0,true);
                Graphics.Blit(Texture2D.whiteTexture,target,mat);
                RenderTexture.active=target;
                cells.ReadPixels(new Rect(0,0,columns,rows),0,0);
                var field=cells.GetPixels();
                int flipped=0,wet=0,dry=0;
                float error=0;
                for(int i=0;i<count;i++)
                {
                    float actual=field[i].r,reference=expected[i];
                    Check(FMath.Finite(actual),"invalid river distance");
                    if(Mathf.Abs(reference)>.12f)continue;
                    error=Mathf.Max(error,Mathf.Abs(actual-reference));
                    if(Mathf.Abs(reference)<.0002f)continue;
                    if(reference<0)wet++;else dry++;
                    if((reference<0)!=(actual<0))flipped++;
                }
                if(state=="drawn")Report($"RIVER mooring field={field[0].r:F6} surveyed={expected[0]:F6}");
                Report($"RIVER banks sampled={count} wet={wet} dry={dry} changed={flipped} maximum={error:F7}");
                Check(wet>100 && dry>100 && flipped==0 && error<.0002f,
                    "street arrived before its river banks");
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation=asyncCompile;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(cells);
                UnityEngine.Object.Destroy(mat);
            }
        }

        static async Task CheckAllStandards(LivingCitySurface view,float ppt)
        {
            var city=view.Plan.City;
            var coast=(city.Site.Terrain as ICityRoadSurvey)?.StreetGround ?? city.Site.Terrain;
            var posts=view.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>view.StandardGate(r,g))).ToArray();
            int water=0,landings=0,slopes=0;
            foreach(var p in posts)
            {
                var centre=p.Centre;
                var location=site.Offset(new Vector2((float)centre.X,(float)centre.Y)*CityViewTerrain.TownMetresPerCityMetre);
                await CentreOn(location,ppt*25);
                await Frames(p.WaterGate?35:6);
                var mast=view.ProbeMast(centre);
                Check(view.ProbeStandard.Pattern.Source==FlagSource(site.City),"wrong colours at "+centre);
                int dry=0;
                for(;dry<=18;dry++)
                {
                    var sample=centre+p.Outside*dry;
                    if(coast.IsWater(sample.X,sample.Y) || coast.IsSteep(sample.X,sample.Y))break;
                }
                Report($"POST {centre} dry={dry}m water={p.WaterGate} compact={p.Compact} mast={mast}");
                if(p.WaterGate)
                {
                    Check(p.Compact && view.ProbeWaterPassage(centre),"coastal wicket has an overland gate mechanism");
                    var state=view.ProbeWaterLanding(centre,out var start,out var end);
                    Report($"BERTH gate={centre} {state} start={start} end={end}");
                    water++;
                    if(state=="slope" && slopes++==0)Shot("gate-nation-wicket");
                    if(state=="drawn")
                    {
                        landings++;
                        var street=city.Graph;
                        double error=Math.Abs(CityPoint.Dot(p.Along,(end-start).Normalized));
                        double offset=Math.Max(Math.Abs(CityPoint.Dot(start-centre,p.Along)),
                            Math.Abs(CityPoint.Dot(end-centre,p.Along)));
                        double entry=1;
                        foreach(int id in street.EdgesNear(centre,centre,2))
                        {
                            var lane=street.Edges[id];
                            if(!lane.Alive || lane.Bridge || lane.Class>=StreetClass.Expressway)continue;
                            var a=street.PA(lane);var b=street.PB(lane);
                            if(CityGeometry.SegmentDistance(centre,a,b,out _)>.015)continue;
                            entry=Math.Min(entry,Math.Abs(CityPoint.Dot(p.Along,(b-a).Normalized)));
                        }
                        Report($"AXIS gate={centre} stone={Math.Asin(entry)*180/Math.PI:F5}deg timber={Math.Asin(error)*180/Math.PI:F5}deg offset={offset:F5}m");
                        Check(entry<1e-5 && error<1e-6 && offset<.001 &&
                            CityPoint.Dot(start-centre,p.Outside)>=0 && street.InPaving(start,.01),
                            "stone street and landing must meet square on the gate centreline");
                        Check(coast.IsWater(end.X,end.Y) && !coast.IsSteep(end.X,end.Y) &&
                            CityPoint.Dot(end-start,p.Outside)>0 && CityPoint.Distance(centre,end)<28,
                            "mooring does not terminate in water beyond the gate");
                        foreach(var bridge in view.Plan.Layout.Bridges)
                            Check(!CityGeometry.Intersect(start,end,bridge.Start,bridge.End,out _,out _),
                                "mooring pier crossed a bridge");
                        var focus=(start+end)*.5;
                        await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)*CityViewTerrain.TownMetresPerCityMetre),ppt*25);
                        await Frames(35);
                    }
                    Shot($"gate-nation-shore-{water}");
                    if(state=="drawn")
                    {
                        var focus=CityPoint.Lerp(centre,end,.24);
                        await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)*CityViewTerrain.TownMetresPerCityMetre),ppt*17);
                        await Frames(28);
                        Shot($"gate-nation-pier-{water}");
                    }
                }
                // A dead end just outside the curtain may no longer have
                // the bridge that the early wall drawing was based on.
                var g=city.Graph;
                foreach(int id in g.EdgesNear(centre,centre,2))
                {
                    var edge=g.Edges[id];
                    if(edge.Bridge || edge.Class!=StreetClass.Trunk ||
                        CityGeometry.SegmentDistance(centre,g.PA(edge),g.PB(edge),out _)>.55)continue;
                    int tip=g.Degree(edge.A)==1?edge.A:g.Degree(edge.B)==1?edge.B:-1;
                    if(tip<0 || (g.P(tip)-centre).Length>=8 || CityPoint.Dot(g.P(tip)-centre,p.Outside)<=0)continue;
                    var u=(g.P(tip)-g.P(edge.A==tip?edge.B:edge.A)).Normalized;
                    for(int k=2;k<=18;k+=2)
                    {
                        var q=centre+u*k;
                        if(!coast.IsWater(q.X,q.Y) && !coast.IsSteep(q.X,q.Y))continue;
                        Check(p.WaterGate || view.Plan.Layout.Bridges.Any(b=>!b.Flyover &&
                            Math.Abs(CityPoint.Dot(b.Axis,u))>.96 && CityGeometry.SegmentDistance(q,b.Start,b.End,out _)<.45),
                            $"abandoned bridge at land gate {centre}, road {id}");
                    }
                }
            }
            Report($"POST checked={posts.Length} water={water} land={posts.Length-water} berths={landings} slopes={slopes}");
            Check(landings>=2 && slopes>0,"missing wet exits or dry escarpment control");
            Check(water>0 && water<posts.Length,"need both waterside and road gates");
        }

        static async Task CheckGateFlags()
        {
            app.SetFieldSaveTestPause(true);
            var era=CityMapLayer.PreviewEra;
            var day=app.World.Day;
            LivingCitySurface view=null;
            try
            {
                foreach(CityStreetHouses.Region region in Enum.GetValues(typeof(CityStreetHouses.Region)))
                for(int tier=1;tier<=3;tier++)
                {
                    var gateway=CityStreetRampartArt.Make(WallPart.Gate,tier,region,true);
                    float difference=gateway.bounds.max.y-CityGateStandard.Foot(tier,region);
                    UnityEngine.Object.Destroy(gateway);
                    Check(difference>=-.015f && difference<=.9f,$"detached mast in {region} T{tier}: {difference}");
                }
                CityMapLayer.PreviewEra=2;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,ppt*4.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 &&
                    demo.Streets.Paved && demo.Streets.Rings?.Count>0,"historic walls",65);
                view=demo.Streets;
                var forward=view.Frame.Forward;
                var gate=view.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>view.StandardGate(r,g)))
                    .OrderBy(g=>forward.x*g.Outside.X+forward.z*g.Outside.Y).First();
                var centre=new Vector2((float)gate.Centre.X,(float)gate.Centre.Y);
                if(Mode=="GateAnnex")await CheckAllStandards(view,ppt);
                await CentreOn(site.Offset(centre*CityViewTerrain.TownMetresPerCityMetre),ppt*2.18f);
                await Frames(16);
                int farVertices=view.ProbeDistantGate(gate.Centre);
                Report($"FLAG overview vertices={farVertices} ppm={view.Frame.PixelsPerMetre:F2}");
                Shot("gate-nation-overview");
                await CentreOn(site.Offset(centre*CityViewTerrain.TownMetresPerCityMetre),ppt*25);
                await Frames(10);
                var mast=view.ProbeMast(gate.Centre);
                CheckFlagPixels(view.ProbeStandard,site.City,"street");
                Report($"FLAG gate={gate.Centre} mast={mast} wind={view.StandardWind} rain={view.StreetRainAmount}");
                Shot("gate-nation-day");
                if(Mode=="GateFlags")CheckLandingField(view,gate.Centre);
                // Use a crosswind for the close image, then reverse that same
                // measured wind under a saturated precipitation column.
                view.SurveySquare=true;
                view.ProbeWind=view.Frame.Right;
                view.Column(Color.clear);
                var ground=view.Frame.Ground(view.Frame.Screen(mast+Vector3.up*2.35f));
                await CentreOn(site.Offset(new Vector2(ground.x,ground.z)*CityViewTerrain.TownMetresPerCityMetre),ppt*68);
                await Wait(()=>view.StreetRainAmount<.01f,"dry flag",12);
                await Frames(8);
                view.ProbeMast(gate.Centre);
                var original=Shot("gate-nation-detail",true);
                var neighbour=CheckVisibleTransfer(view,gate.Centre,original);
                var tip=view.ProbeStandard.Cloth.vertices.OrderByDescending(p=>Vector3.Dot(p,view.ProbeWind)).First();
                Check(Vector3.Dot(tip,view.ProbeWind)>1.75f,"cloth failed to follow crosswind");
                var savedTarget=RenderTexture.active;
                using(var stage=new CityViewStage(1600,900))
                {
                    stage.SetGateNation(site,demo);
                    stage.Load(view.Plan.City,view.Plan.Layout,site.ArchitectureFamily);
                    stage.FromPlan(gate.Centre,17);
                    stage.Orbit((float)Math.Atan2(-view.ProbeWind.z,view.ProbeWind.x)*Mathf.Rad2Deg,-29);
                    stage.Tick();
                    Check(RenderTexture.active==savedTarget,"gate preview leaked its draw target");
                    Check(stage.DetailedBuckets>0,"panorama missing detailed gate");
                    CheckFlagPixels(stage.ProbeStandard,site.City,"panorama");
                    ChronicleShot(stage,"gate-nation-panorama");
                    stage.Focus(gate.Centre,1200);
                    stage.Tick();
                    bool attached=stage.ProbeDistantStandard(gate.Centre);
                    Report($"FLAG panorama overview retained={attached} distance={stage.Distance:F1}");
                    Check(farVertices is >0 and <=768 && attached,"distant flag missing, detached or over budget");
                }
                Check(RenderTexture.active==savedTarget,"gate preview released the active target");
                WriteEnsign(FlagSource(site.City),"gate-nation-source");
                app.World.Day+=.5;
                view.ProbeWind=-view.ProbeWind;
                view.Column(new Color(1,.4f,0,.94f));
                await Wait(()=>view.StreetRainAmount>.9f,"gate rain",14);
                view.ProbeAdvanceFilm(5);
                await Frames(12);
                view.ProbeMast(gate.Centre);
                CheckFlagPixels(view.ProbeStandard,site.City,"rain-night");
                var wet=view.ProbeStandard.Cloth.vertices.OrderByDescending(p=>Vector3.Dot(p,view.ProbeWind)).First();
                Check(Vector3.Dot(wet,view.ProbeWind)>1.7f && Vector3.Dot(wet,view.ProbeWind)<tip.magnitude &&
                    Vector3.Dot(wet,view.ProbeWind)<Vector3.Dot(tip,-view.ProbeWind)-.05f,"rain or wind reversed incorrectly");
                Shot("gate-nation-rain-night");
                if(Mode=="GateAnnex" && view.ProbeWaterLanding(gate.Centre,out var near,out var far)=="drawn")
                {
                    var focus=(near+far)*.5;
                    await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)*CityViewTerrain.TownMetresPerCityMetre),ppt*25);
                    await Frames(35);
                    Check(view.StreetRainAmount>.9f && view.ProbeWaterLanding(gate.Centre,out _,out _)=="drawn",
                        "lost the waterside landing in rain");
                    Shot("gate-nation-rain-berth");
                    await CentreOn(site.Offset(new Vector2(ground.x,ground.z)*CityViewTerrain.TownMetresPerCityMetre),ppt*68);
                    await Frames(12);
                }
                CheckFlagSuccession(site.City);
                var closeMesh=view.ProbeStandard.CloseMesh;
                var distantMesh=view.ProbeStandard.OverviewMesh;
                var closeColours=closeMesh.colors32;
                for(int i=0;i<3;i++)
                {
                    await CentreOn(site.Offset(centre*CityViewTerrain.TownMetresPerCityMetre),ppt*2.18f);
                    await Frames(9);
                    Check(view.ProbeDistantGate(gate.Centre)==farVertices &&
                        view.ProbeStandard.OverviewMesh==distantMesh,"lost or rebuilt flag while pulling back");
                    await CentreOn(site.Offset(centre*CityViewTerrain.TownMetresPerCityMetre),ppt*25);
                    await Frames(9);
                    Check(view.ProbeMast(gate.Centre)==mast && view.ProbeStandard.Cloth==closeMesh &&
                        closeColours.SequenceEqual(closeMesh.colors32),"zoom moved the mast or changed its flag");
                }
                Report("FLAG three detail round trips kept both meshes, national ink and mast");
                if(Mode=="GateAnnex" || Mode=="GateFilm")await CheckGateAnnex(view,gate.Centre,neighbour,ppt);
            }
            finally
            {
                app.World.Day=day;
                CityMapLayer.PreviewEra=era;
                if(view!=null)
                {
                    view.SurveySquare=false;
                    if(view.WeatherFixture)UnityEngine.Object.Destroy(view.WeatherFixture);
                    view.WeatherFixture=null;
                }
            }
        }
#else
        // Exercise the actual Windows player. The benchmark does not supply a
        // flag path, substitute wind or call the standard renderer manually.
        static async Task CheckPlayerGate()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=2;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            var home=site.City;
            var world=home.World;
            float ppt=2*Mathf.PI/app.World.Width/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
            async Task Centre(Vector2 offset,float scale)
            {
                var where=site.Offset(offset*CityViewTerrain.TownMetresPerCityMetre);
                for(int i=0;i<8;i++)
                {
                    nav.BeginTownView(where,ppt*scale,app.CalendarDay);
                    await Frames(12);
                    if(Mathf.Abs(nav.PixelsPerTile-ppt*scale)<.25f)return;
                }
                throw new InvalidOperationException("gate camera did not settle");
            }
            Report($"FLAG startup path={PolityFlags.KitPath} realm={home.Realm?.Id}");
            await Centre(Vector2.zero,4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key &&
                demo.Streets.Rings?.Count>0 && demo.Streets.StreetOpacity>=.999f,"city gates",90);
            var street=demo.Streets;
            var forward=street.Frame.Forward;
            var gate=street.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>street.StandardGate(r,g)))
                .OrderBy(g=>forward.x*g.Outside.X+forward.z*g.Outside.Y).First().Centre;
            var centre=new Vector2((float)gate.X,(float)gate.Y);
            await Centre(centre,2.18f);
            int far=street.ProbeDistantGate(gate);
            Report($"FLAG player distant vertices={far} at={gate}");
            Check(far is >0 and <=768,"missing player overview flag");
            await Centre(centre,24);
            var mast=street.ProbeMast(gate);
            var foot=street.Frame.Ground(street.Frame.Screen(mast+Vector3.up*2.35f));
            await Centre(new Vector2(foot.x,foot.z),64);
            await Frames(24);
            var kit=Path.Combine(Application.streamingAssetsPath,"flagkit","FlagKit.bin");
            Report($"FLAG player bound path={PolityFlags.KitPath} wind={street.StandardWind} rain={street.StreetRainAmount:F2}");
            Check(File.Exists(kit) && !string.IsNullOrEmpty(PolityFlags.KitPath) &&
                string.Equals(Path.GetFullPath(kit),Path.GetFullPath(PolityFlags.KitPath),StringComparison.OrdinalIgnoreCase),
                "player did not use its packaged flag kit");
            Check(street.ProbeMast(gate)==mast,"street zoom moved the gate standard");
            CheckFlagPixels(street.ProbeStandard,home,"player");
            Shot("gate-owner");
            var owner=home.Realm;
            var old=FlagSource(home);
            WriteEnsign(old,"gate-owner-source");
            var other=world.Cities.First(c=>c.Alive && c.Realm?.Alive==true && c.Realm!=owner &&
                world.Chronicle.ActiveForRealm(c.Realm.Id) is { } p &&
                PolityFlags.SpecOf(world,p.PolityId)?.Realm==c.Realm.Id && FlagSource(c) is { } flag && flag!=old);
            WorldOps.TransferCity(world,home,other.Realm);
            await Frames(1);
            Check(home.Realm==other.Realm && !owner.Cities.Contains(home) && home.Realm.Cities.Contains(home) &&
                demo.InStreets && street.ProbeMast(gate)==mast && FlagSource(home)!=old,
                "the player's owner change did not keep the same city gate");
            CheckFlagPixels(street.ProbeStandard,home,"player-new-owner");
            await Frames(3);
            Shot("gate-transferred");
            WriteEnsign(FlagSource(home),"gate-transferred-source");
            Report($"FLAG player gate {owner.Id} -> {home.Realm.Id} mast={mast} age=1 tick");
        }
#endif
    }
}
#endif
