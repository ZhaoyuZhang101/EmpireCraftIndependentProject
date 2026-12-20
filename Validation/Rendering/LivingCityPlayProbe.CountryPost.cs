#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int VerifyOutpost(long unit,int guards,int present)
        {
            var check=CheckDuty(unit);
            var crew=militaryFigures.Where(m=>m.post=="郊外哨所").ToArray();
            if(check.active!=present || crew.Length!=guards ||
                crew.Any(m=>m.soldier.Register!=EC.TownSoldier.Source.FieldArmy ||
                    m.soldier.Station!=site.Tile || m.soldier.RealmId!=site.City.Realm.Id ||
                    m.soldier.Present!=present || m.soldier.Attacking))
                throw new InvalidOperationException($"outpost roll {check.active}/{present} present {crew.Length}/{guards} posted");
            if(crew.Length==2 && (crew[0].feet-crew[1].feet).sqrMagnitude<.25f)
                throw new InvalidOperationException("outpost relief occupies the same step");
            if(check.picked!=guards)
                throw new InvalidOperationException($"unselectable post {check.picked}/{guards}");
            // A flag can swing right over the ridge. Even the wet, loose
            // lower seam must clear the roof through a complete turn.
            var post=plan.Layout.CountryPost;
            var centre=P(post.Centre);
            float roof=CountryLookout.Style(post.Era) switch {0=>3.74f,1=>3.56f,_=>2.69f};
            float deck=centre.y+(float)CountryLookout.Deck(post.Era);
            var flag=gateStandard.Cloth;
            var mast=centre+Alignment(post.Axis)*new Vector3(-2.28f,0,1.73f);
            if(!groups.TryGetValue(flag,out var draws) || !draws.Any(m=>
            {
                var offset=m.MultiplyPoint3x4(Vector3.zero)-mast;
                if(Math.Abs(offset.x)>.01f || Math.Abs(offset.z)>.01f)return false;
                return flag.vertices.All(v=>m.MultiplyPoint3x4(v).y>deck+roof);
            }))throw new InvalidOperationException("missing outpost flag or low cloth over the roof");
            return check.picked;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCountryPost()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var rural=catalogue.Sites.Where(t=>CountryPostSurvey.Stamp(t)!=0 && t.RuralStage<=2)
                .OrderByDescending(t=>t.Village).ThenByDescending(t=>t.Population)
                .Take(21).ToArray();
            Report($"COUNTRY search {rural.Length} candidates of {catalogue.Sites.Count}, "+
                $"natural provinces={app.World.NaturalProvinces?.Count} villages={catalogue.Sites.Count(t=>t.Village)}");
            var original=site;
            float angle=2*Mathf.PI/app.World.Width;
            var mat=nav.SurfaceMaterial;
            var sun=mat.GetVector("_FlatSun");
            int styles=0;
            try
            {
                foreach(int era in new[]{0,2,5})
                {
                    CityMapLayer.PreviewEra=era;
                    // Try the known populated fixture first, while allowing
                    // other histories or town layouts to select any valid site.
                    foreach(var candidate in rural.OrderByDescending(t=>t.Key==(era==2?11:68)))
                    {
                        site=candidate;
                        float unit=angle/site.Scale;
                        double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                        app.World.Day+=noon-Math.Floor(noon);
                        await CentreOn(site.Location,unit*5.3f);
                        bool Ready()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque &&
                            demo.Streets.Site.Key==candidate.Key && demo.Streets.Plan.Era>=era && demo.Streets.Town!=null;
                        for(int attempt=0;attempt<32 && !Ready();attempt++)await Frames(7);
                        if(!Ready()){Report($"    Skip {candidate.Key}, focus={demo.Streets?.Site?.Key}");continue;}
                        var layer=demo.Streets;
                        var plan=layer.Plan;
                        var post=plan.Layout.CountryPost;
                        Report($"    Place {candidate.Key} pop={site.Population} era={plan.Era} claim={plan.City.Site.CountryClaim?.Province} post={post?.Centre}");
                        if(post==null)continue;
                        var ground=plan.City.Site.Terrain;
                        Check(site.City.World.CityAt(post.Tile)==site.City && post.Realm==site.City.Realm.Id &&
                            app.World.NaturalProvinces.ProvinceAt(post.Tile)==post.Province,"outpost owner differs from the road");
                        Check(post.Footprint.All(p=>!ground.IsWater(p.X,p.Y) && !ground.IsSteep(p.X,p.Y)),"road post in water");
                        Check(plan.City.Graph.InPaving(post.Road,.01) && !plan.City.Graph.InPaving(post.Centre,3.5),"bad road connection");
                        var middle=site.Offset(new Vector2((float)post.Centre.X,(float)post.Centre.Y));
                        await CentreOn(middle,unit*54);
                        await Frames(16);
                        if(!Ready() || !layer.PostVisible)
                        {Report($"    Focus switched at {post.Centre} to {demo.Streets.Site.Key}");continue;}
                        var town=layer.Town;
                        double day=town.GameDay;
                        double offset=site.Location.Longitude/(2*Math.PI);
                        // This paused fixture loans a real formation to this site only.
                        // A nearby seat's virtual watch cannot man a village tower.
                        var city=site.City;
                        var units=EC.CorpsSystem.Of(city.Realm);
                        var old=units.ToArray();
                        var state=city.GetOrCreate().stability;
                        float guard=state?.virtual_garrison??0;
                        var unitData=new EC.CorpsData{id=city.World.NextRecordId,serial=57,kingdom_id=city.Realm.Id,
                            home_city_id=city.Id,zone_id=site.Tile,arm=(int)EC.CorpsArmSystem.Arm.Infantry,
                            task="reserve",strength=128,full=128,phantom=.25f};
                        try
                        {
                            units.Clear();
                            if(state!=null)state.virtual_garrison=0;
                            void Frame(double hour,bool night,string name,int guards)
                            {
                                var light=layer.Frame.Radial*(night?-1:1);
                                mat.SetVector("_FlatSun",light);
                                town.SampleNightWatch(Math.Floor(day)+1-offset+hour/24,light);
                                layer.Tick(nav,demo.CityMaps,site,angle,1,town,.08f);
                                Report($"    {name} h={hour:F3} shift={layer.PostShift} guards={layer.PostAttendants} lamp={layer.PostLampOn}"+
                                    $" owner={post.Realm} province={post.Province} tile={post.Tile} style={CountryLookout.Style(post.Era)}");
                                Shot($"post-{era}-{name}");
                                Check(layer.PostUniforms==(post.Era>=4?guards:0),"outpost uniform belongs to a different age");
                                Check(layer.PostVisible && layer.PostAttendants==guards && layer.PostLampOn==night &&
                                    layer.PostShift==CountryLookout.Shift(hour),"duty relief, shift or lamp mismatch");
                                int picked=layer.VerifyOutpost(unitData.id,guards,guards==0?0:96);
                                Report($"    post roll #{unitData.id} guards={guards} picked={picked}");
                                CheckFlagPixels(layer.ProbeStandard,city,$"outpost-{era}-{name}");
                            }
                            Frame(12.50,false,"empty",0);
                            units.Add(unitData);
                            Frame(12.50,false,"day",1);
                            Frame(17.91,false,"relief",2);
                            Frame(22.50,true,"night",1);
                            unitData.task="march";
                            Frame(12.50,false,"away",0);
                        }
                        finally
                        {
                            units.Clear();
                            units.AddRange(old);
                            if(state!=null)state.virtual_garrison=guard;
                            mat.SetVector("_FlatSun",sun);
                            town.SampleNightWatch(day,sun);
                        }
                        styles|=1<<CountryLookout.Style(post.Era);
                        await CentreOn(middle,unit*1.17f);
                        await Frames(36);
                        Shot($"post-{era}-map");
                        break;
                    }
                }
            }
            finally {CityMapLayer.PreviewEra=-1;site=original;mat.SetVector("_FlatSun",sun);}
            Report($"COUNTRY TOTAL styles={styles}");
            Check(styles==7,"outpost not observed in all three ages");
        }
    }
}
#endif
