// -cityMode GateFlags in a disposable, paused play session.
#if UNITY_EDITOR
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
                test.Realm=null;
                Check(!flag.Fly(test,.7f,.12f,Vector3.right,0) && flag.Cloth.vertexCount==0 &&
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
        static void CheckVisibleTransfer(LivingCitySurface view,CityPoint gate,Color32[] before)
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
        }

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
                var gate=view.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>view.DutyGate(r,g) &&
                    !view.Plan.Layout.WallAt(g.Centre).FramedGate)).OrderBy(g=>forward.x*g.Outside.X+forward.z*g.Outside.Y).First();
                var centre=new Vector2((float)gate.Centre.X,(float)gate.Centre.Y);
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
                CheckVisibleTransfer(view,gate.Centre,original);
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
    }
}
#endif
