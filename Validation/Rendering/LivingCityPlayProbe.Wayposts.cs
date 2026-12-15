// -cityMode Wayposts. Exercise real completed approaches and both sign faces at street scale.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.UI;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal long ProbeBlockade(long corps)
        {
            long before=contactCorps;
            contactCorps=corps;
            return before;
        }
    }
    internal sealed partial class LivingCitySurface
    {
        internal IEnumerable<CityStreetJoin> ValidationMouths=>surveyed;
        internal IReadOnlyList<RoadSign> ValidationRoadSigns=>roadSigns;
        internal int ValidationPostsDrawn=>signsDrawn;
        internal int ValidationCharacters(RoadSign s)=>signArt.TryGetValue((s.Kind,s.Text,true,CityStreetSignArt.Width(s.Kind,s.Text)),out var a)?a.letters:-1;
        internal int ValidationSignCount=>signArt.Count;
        internal float BoardExtent(RoadSign sign,bool detail)
        {
            foreach(var pair in signArt)
                if(pair.Key.kind==sign.Kind && pair.Key.detail==detail &&
                    groups.TryGetValue(pair.Value.mesh,out var g) && g.Contains(sign.Matrix))
                    return pair.Value.mesh.bounds.size.x;
            return -1;
        }
        internal void CheckRoadState(RoadSign sign)
        {
            var link=sign.Link;
            var construction=link.Construction;
            int grade=link.EmpireRoad?.grade??0;
            long before=Town.ProbeBlockade(126);
            bool Count() => roadSigns.Exists(x=>x.Link==link);
            try
            {
                DrawRoadSigns();
                if(Count())throw new InvalidOperationException("besieged road still signed");
            }
            finally { Town.ProbeBlockade(before); }
            DrawRoadSigns();
            if(!Count())throw new InvalidOperationException("no reopening after blockade");
            try
            {
                if(link.Plan!=null)link.EmpireRoad.grade=0;
                else link.Construction=new EmpireCraft.Core.RoadConstructionProject();
                DrawRoadSigns();
                if(Count())throw new InvalidOperationException("unsigned works still give directions");
            }
            finally
            {
                if(link.Plan!=null)link.EmpireRoad.grade=grade;
                else link.Construction=construction;
            }
            DrawRoadSigns();
            if(!Count())throw new InvalidOperationException("no directions when works finished");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckWayposts()
        {
            CityMapLayer.PreviewEra=5;
            app.SetFieldSaveTestPause(true);
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            float ppm=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppm*4.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==5 &&
                demo.Streets.Paved,"guide survey",55);
            app.SetFieldSaveTestPause(false);
            await Frames(340);
            app.SetFieldSaveTestPause(true);
            var view=demo.Streets;
            var font=PixelFont.Definition?.fontAsset;
            if(font)
            {
                font.TryAddCharacters(site.Name,false);
                foreach(var c in site.Name)
                {
                    if(!font.characterLookupTable.TryGetValue(c,out var ch))continue;
                    var tex=font.atlasTextures[ch.glyph.atlasIndex];
                    var r=ch.glyph.glyphRect;
                    Report($"FONT {c} {tex.format} readable={tex.isReadable} size={r.width}x{r.height} metric={ch.glyph.metrics.horizontalAdvance} page={ch.glyph.atlasIndex}");
                }
            }
            foreach(var l in demo.Roads.Links)
            {
                bool a=l.A.Key==site.Key;
                if(!a && l.B.Key!=site.Key)continue;
                var at=site.LocalMetres(l.Road.At(a?0:1));
                var outwards=site.LocalMetres(l.Road.At(a?.04f:.96f))-at;
                Report($"ROAD {(a?l.B:l.A).Name} open={l.Open} building={l.Building} printed={l.Road.IsPrinted} joined={l.Road.StreetJoin!=null} at={at} outward={outwards} length={l.Road.TotalLength/site.Scale:F2}");
            }
            foreach(var link in view.ValidationMouths)
            {
                var line=link.Path(site.Key);
                int i=link.A==site.Key ? 0 : line.Length-1;
                var end=line[i];
                var dir=line[i+(i==0?1:-1)]-end;
                Report($"MOUTH {link.Other(site.Key)} era={link.Era} type={link.Kind} at={end.X:F2},{end.Y:F2} dir={dir.X:F2},{dir.Y:F2} half={(i==0?link.HalfA:link.HalfB):F2}");
            }
            await CentreOn(site.Location,ppm*16);
            await Frames(32);
            Shot("street-signs");
            var signs=view.ValidationRoadSigns.ToArray();
            int roads=0,streets=0,crossings=0,obstacles=0;
            var access=demo.CityMaps.Access(site.Key);
            foreach(var s in signs)
            {
                if(s.Kind==CityStreetSignArt.Kind.Destination)roads++;
                if(s.Kind==CityStreetSignArt.Kind.Street)streets++;
                if(s.Kind==CityStreetSignArt.Kind.Crossing)crossings++;
                var p=s.Point;
                if(view.Plan.City.Graph.InPaving(p,.14) || access.Parcels.Blocked(p,p,.2) || view.SignalPostNear(p,1.8))obstacles++;
                Report($"POST {s.Kind} {s.Text} at={p.X:F2},{p.Y:F2} axis={s.Along.X:F3},{s.Along.Y:F3}");
                if(s.Link!=null)
                {
                    bool a=s.Link.A.Key==site.Key;
                    var outwards=site.LocalMetres(s.Link.Road.At(a?.04f:.96f))-site.LocalMetres(s.Link.Road.At(a?0:1));
                    Check(s.Link.Open && !s.Link.Building && (a?s.Link.B:s.Link.A).Name==s.Text &&
                          Vector2.Dot(outwards.normalized,new Vector2((float)s.Along.X,(float)s.Along.Y))>.78f,
                          "lettered arrow points away from the signed departure");
                }
            }
            Report($"GUIDES signs={roads} street={streets} crossings={crossings} conflicts={obstacles} drawn={view.ValidationPostsDrawn}");
            foreach(var family in new[]{CityStreetSignArt.Kind.Street,CityStreetSignArt.Kind.Crossing,CityStreetSignArt.Kind.Destination})
            {
                var matching=signs.Where(x=>x.Kind==family).OrderBy(x=>x.Point.Length).ToArray();
                if(matching.Length==0)continue;
                var s=matching[0];
                var local=new Vector2((float)s.Point.X,(float)s.Point.Y);
                await CentreOn(site.Offset(local),ppm*11);
                await Frames(14);
                float far=demo.Streets.BoardExtent(s,false);
                await CentreOn(site.Offset(local),ppm*60);
                await Frames(24);
                var now=demo.Streets;
                int letters=now.ValidationCharacters(s);
                Report($"DETAIL {s.Kind} {s.Text} letters={letters}/{s.Text.Length} owner={now.Site.Key} drawn={now.ValidationPostsDrawn} cache={now.ValidationSignCount}");
                Shot("post-"+family.ToString().ToLowerInvariant());
                float near=now.BoardExtent(s,true);
                Report($"EXTENT {s.Kind} low={far:F3} close={near:F3}");
                Check(now.ValidationPostsDrawn>0 && letters==s.Text.Length,"missing letters on a visible approach");
                Check(far>0 && Math.Abs(near-far)<.01f,"board resized when its letters became visible");
                var centre=now.Frame.Screen(s.Matrix.MultiplyPoint3x4(CityStreetSignArt.Board(s.Kind,now.Plan.Era,s.Text).center));
                bool pick=now.SignAt(centre,out string tip);
                bool away=now.SignAt(centre+Vector2.up*90,out _);
                Report($"SIGN PICK {s.Kind} hit={pick} text={tip} away={away}");
                Check(pick && !string.IsNullOrEmpty(tip) && tip.Contains(s.Text) && !away,"bad street sign hover");
                if(s.Link!=null)
                {
                    now.CheckRoadState(s);
                    Report("GUIDE blockade/closure/reopen verified");
                }
            }
            Check(roads>=1 && streets>=1 && crossings>=1 && obstacles==0 && roads+streets+crossings<=72,"missing or unsafe sign at a developed junction");
            await CentreOn(site.Location,ppm*2.6f);
            await Frames(12);
            Check(view.ValidationPostsDrawn==0 && view.ValidationRoadSigns.Count==0,"roadside signs remained after stepping back");
            CityMapLayer.PreviewEra=2;
            await CentreOn(site.Location,ppm*5);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 && demo.Streets.Paved,"early survey",55);
            await Frames(68);
            view=demo.Streets;
            var old=view.ValidationRoadSigns.ToArray();
            Report($"TIMBER site={site.Key} arrows={old.Length} cache={view.ValidationSignCount} signals={view.StreetSignals?.Arms.Count??0}");
            Check(old.All(x=>x.Kind==CityStreetSignArt.Kind.Destination && x.Link.Open) &&
                  (view.StreetSignals?.Arms.Count??0)==0 && view.ValidationSignCount<=old.Length,"modern signs survived historic era");
            foreach(var arrow in old.Take(1))
            {
                await CentreOn(site.Offset(new Vector2((float)arrow.Point.X,(float)arrow.Point.Y)),ppm*54);
                await Frames(22);
                Shot("post-timber");
                Check(view.ValidationCharacters(arrow)==arrow.Text.Length,"historic lettering missing");
            }
        }
    }
}
#endif
