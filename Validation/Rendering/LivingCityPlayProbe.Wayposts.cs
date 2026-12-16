// -cityMode Wayposts. Exercise real completed approaches and both sign faces at street scale.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal MeshRenderer ValidationMapInk=>renderer;

        internal string ValidateStoneConnection(TownRoadNetwork.Link link,CityMapLayer maps)
        {
            var a=link.A; var b=link.B;
            var l=link.AccessA; var r=link.AccessB;
            bool GateOrLane(CityStreetAccess access,TownSite town,Orbis.Planet.PlanetLocation point)
            {
                if(access.StoneGates)return access.StoneMouth(town,point,out _,out _);
                if(!town.Village || !access.OpenVillage || a.City!=b.City ||
                    !access.VillageMouth(town,point,out _,out _))return false;
                var q=Local(town,point);
                var city=maps.StreetPlan(town.Key).City;
                return city.Walls.Count==0 && city.Graph.Edges.Any(e=>e.Alive && !e.Bridge && e.Class<StreetClass.Expressway &&
                    CityGeometry.SegmentDistance(q,city.Graph.PA(e),city.Graph.PB(e),out _)<.03);
            }
            if(!link.Open || link.Building || link.RejectedA!=null || link.RejectedB!=null ||
                !HasPath || !IsPrinted || builtProgress<.99999f || StreetJoin==null ||
                StreetJoin.Left!=l || StreetJoin.Right!=r || l!=maps.Access(a.Key) || r!=maps.Access(b.Key) ||
                !l.StoneGates && !r.StoneGates || !GateOrLane(l,a,first) || !GateOrLane(r,b,At(1)) || checkedShared)
                throw new InvalidOperationException("unpaid or obsolete stone connection");
            var nearby=new List<(TownSite site,CityStreetAccess access)>{(a,l),(b,r)};
            maps.Surroundings(At(.5f),length*.5+tileAngle,nearby);
            if(!DryStreet(rows,nearby))throw new InvalidOperationException("stone street crossed water or a building");

            string Inspect(TownSite town,bool start)
            {
                // Rebuild independently of the live renderer. Check the strip that
                // was actually accepted and the simplified arc used for paving.
                var city=maps.StreetPlan(town.Key).City;
                var walls=CityStreetWallPlan.Build(city);
                if(walls.Count==0 && town.Village && (start?l:r).OpenVillage)
                    return $"{town.Key} open village, verified street";
                var outer=walls.First(x=>x.Rank==0);
                if(!outer.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)))
                    throw new InvalidOperationException($"outer survey disagrees with rendered wall {town.Key}");
                var path=StreetJoin.Path(town.Key);
                if(!ThroughGates(rows,walls,town,start))
                    throw new InvalidOperationException($"street cuts wall {town.Key}");
                foreach(var ring in walls)
                    for(int i=1;i<path.Length;i++)
                        if(ring.Blocks(path[i-1],path[i],0,null))
                            throw new InvalidOperationException($"simplified arc cuts wall {town.Key}");
                var from=Local(town,At(start?0:1));
                float t=Mathf.Min(.06f,(float)(3.5*town.Scale/length));
                var direction=(Local(town,At(start?t:1-t))-from).Normalized;
                foreach(var ring in walls)
                {
                    if(ring.Rank!=0)continue;
                    foreach(var gate in ring.Portals)
                    {
                        double distance=CityPoint.Distance(from,gate.Centre);
                        if(distance>1.35)continue;
                        double dot=CityPoint.Dot(direction,gate.Outside);
                        if(dot<.95)throw new InvalidOperationException($"oblique departure {town.Key}: {dot:F3}");
                        return $"{town.Key} delta={distance:F2}m dot={dot:F3}";
                    }
                }
                throw new InvalidOperationException($"missing portal {town.Key}");
            }
            return $"STONE GATES {Inspect(a,true)} / {Inspect(b,false)} rows={rows.Length} half={StreetJoin.HalfA:F2}";
        }
    }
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
        internal bool ValidationPrimed=>boardWarmup==3;
        internal RoadSign[] ValidationSignDraft=>pendingSigns==null ? null : signPlan.ToArray();
        internal int FreshBoards,ReusedBoards;
        partial void PublishedBoards(bool reused)
        {
            if(reused)ReusedBoards++;
            else FreshBoards++;
        }

        // A same-count road change, a seven metre pan or a siege between
        // approach and street view must not consume the old proposal.
        internal void CheckSignInvalidation(RoadSign guide)
        {
            var hub=new CityPoint(frame.Centre.x,frame.Centre.z);
            int hits=ReusedBoards;
            void Draft()
            {
                preparedSignBed=null;
                PrepareBoards();
                if(pendingSigns==null || !signPlan.Exists(s=>s.Link==guide.Link))
                    throw new InvalidOperationException("no guide in the live proposal");
            }
            void Reject(CityPoint at)
            {
                if(!UpdateBoards(at) || pendingSigns!=null || ReusedBoards!=hits)
                    throw new InvalidOperationException("used a stale guide proposal");
            }
            Draft();
            Reject(hub+new CityPoint(7,0));
            Draft();
            var link=guide.Link;
            var old=link.Road;
            try
            {
                link.Road=null;
                Reject(hub);
                if(roadSigns.Exists(x=>x.Link==link))throw new InvalidOperationException("guide to withdrawn road");
            }
            finally {link.Road=old;}
            Draft();
            long state=Town.ProbeBlockade(126);
            try
            {
                Reject(hub);
                if(roadSigns.Exists(x=>x.Link!=null))throw new InvalidOperationException("destination in blockade");
            }
            finally { Town.ProbeBlockade(state); }
            UpdateBoards(hub);
            if(!roadSigns.Exists(x=>x.Link==link))throw new InvalidOperationException("missing guide after reopening");
        }
        internal void CheckTimberGuide(RoadSign sign)
        {
            var link=sign.Link;
            var join=link.Road.StreetJoin;
            bool first=link.A.Key==site.Key;
            if(join==null || !surveyed.Contains(join) || (first?link.B:link.A).Name!=sign.Text ||
                NearGateHouse(sign.Point,CityStreetSignArt.Width(sign.Kind,sign.Text)*.5+.08))
                throw new InvalidOperationException("timber guide detached from its street or inside a tower");
            var line=join.Path(site.Key);
            double half=first?join.HalfA:join.HalfB;
            for(int i=1;i<line.Length;i++)
            {
                double distance=CityGeometry.SegmentDistance(sign.Point,line[i-1],line[i],out _);
                var dir=(line[i]-line[i-1]).Normalized*(first?1:-1);
                if(distance>=half+.14 && distance<=half+2 && CityPoint.Dot(dir,sign.Along)>.90)return;
            }
            throw new InvalidOperationException("timber guide does not follow its local bend");
        }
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
            await CentreOn(site.Location,ppm*2.35f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==5 &&
                demo.Streets.Paved,"guide survey",55);
            await Frames(48);
            var starting=demo.Streets;
            var proposal=starting.ValidationSignDraft;
            int revision=starting.SignRevision, reused=starting.ReusedBoards;
            Check(starting.ValidationPrimed && proposal?.Length>0 && starting.ValidationPostsDrawn==0 &&
                starting.ValidationRoadSigns.Count==0 && !starting.SignAt(cam.pixelRect.center,out _),
                "street approach did not prepare a hidden sign survey");
            await Frames(3);
            Check(starting.SignRevision==revision,"hidden signs changed planting or shelter clearance");
            await CentreOn(site.Location,ppm*4.5f);
            Report($"GUIDE PLAN pending={proposal.Length} reused={starting.ReusedBoards-reused} live={starting.ValidationRoadSigns.Count} fresh={starting.FreshBoards}");
            Check(starting==demo.Streets && starting.ReusedBoards==reused+1 &&
                starting.ValidationSignDraft==null && starting.ValidationRoadSigns.SequenceEqual(proposal),
                "approach guide placements changed or resurveyed at activation");
            app.SetFieldSaveTestPause(false);
            await Frames(340);
            app.SetFieldSaveTestPause(true);
            int Funded()=>demo.Roads.Links.Count(l=>(l.A.Key==site.Key || l.B.Key==site.Key) &&
                l.Open && !l.Building && l.Road!=null && l.Road.IsPrinted && l.Road.BuiltProgress>=.99999f);
            void Inventory()
            {
                Report($"POSTS site={site.Key} era={demo.Streets.Plan.Era} funded={Funded()} signed={demo.Streets.ValidationRoadSigns.Count(x=>x.Link!=null)}");
                foreach(var l in demo.Roads.Links.Where(l=>l.A.Key==site.Key || l.B.Key==site.Key))
                    Report($"ROAD {l.A.Key}->{l.B.Key} open={l.Open} building={l.Building} ready={l.Road?.BuiltProgress} printed={l.Road?.IsPrinted} join={l.Road?.StreetJoin!=null} access={l.AccessA?.Era}/{l.AccessB?.Era} reject={l.RejectedA!=null}/{l.RejectedB!=null}");
            }
            Inventory();
            // New, more widely spaced towns can have no funded neighbour on
            // day one. Keep that case and also test a real paid delta road.
            if(Funded()==0)Check(starting.ValidationRoadSigns.All(x=>x.Link==null),"guide to an unfunded neighbour");
            string slot=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            if(!string.IsNullOrWhiteSpace(slot))
            {
                await RestoreCampaign(slot);
                site=demo.FindSiteForCity(55);
                ppm=Mathf.PI*2/app.World.Width/site.Scale;
                CityMapLayer.PreviewEra=5;
                app.SetFieldSaveTestPause(false);
                await CentreOn(site.Location,72);
                await Wait(()=>demo.Roads.Links.Any(l=>l.Open && !l.Building &&
                    (l.A.Key==55 && l.B.Key==-11 || l.A.Key==-11 && l.B.Key==55)),"funded guide project",65);
                await CentreOn(site.Location,ppm*5.2f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.Paved && Funded()>0,"paid modern approaches",60);
                await Frames(86);
                app.SetFieldSaveTestPause(true);
                Inventory();
            }
            else if(Funded()==0)
            {
                app.SetFieldSaveTestPause(false);
                await Wait(()=>Funded()>0,"first paid neighbourhood link",90);
                app.SetFieldSaveTestPause(true);
            }
            var view=demo.Streets;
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
                    now.CheckSignInvalidation(s);
                    Report("GUIDE pan/withdraw/blockade/closure/reopen verified");
                }
            }
            Check(roads>=1 && streets>=1 && crossings>=1 && obstacles==0 && roads+streets+crossings<=72,"missing or unsafe sign at a developed junction");
            await CentreOn(site.Location,ppm*2.6f);
            await Frames(12);
            Check(view.ValidationPostsDrawn==0 && view.ValidationRoadSigns.Count==0,"roadside signs remained after stepping back");
            Check(view.ValidationPrimed,"shared signs missed their warmup");
            Report($"PRIME cached={view.ValidationSignCount} posts={view.ValidationPostsDrawn} surveyed={view.ValidationRoadSigns.Count}");
            await CheckStoneWaypost(ppm,2);
            await CheckStoneWaypost(ppm,3);
        }

        static async Task CheckStoneWaypost(float ppm,int era)
        {
            CityMapLayer.PreviewEra=era;
            string suffix=era==2?"":"-e"+era;
            await CentreOn(site.Location,ppm*5);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==era && demo.Streets.Paved,"early survey "+era,55);
            await Frames(68);
            var view=demo.Streets;
            foreach(var join in view.ValidationMouths)
                Check(demo.Roads.Links.Any(x=>x.Open && !x.Building && x.Road.StreetJoin==join),
                    "unfunded stone street appeared between districts");
            var old=view.ValidationRoadSigns.ToArray();
            Report($"TIMBER era={era} site={site.Key} arrows={old.Length} cache={view.ValidationSignCount} signals={view.StreetSignals?.Arms.Count??0}");
            Check(old.Length>0 && old.All(x=>x.Kind==CityStreetSignArt.Kind.Destination && x.Link.Open && !x.Link.Building) &&
                  (view.StreetSignals?.Arms.Count??0)==0 && view.ValidationSignCount<=old.Length,"modern signs survived historic era");
            foreach(var arrow in old.Take(1))
            {
                await CentreOn(site.Offset(new Vector2((float)arrow.Point.X,(float)arrow.Point.Y)),ppm*54);
                await Frames(22);
                Shot("post-timber"+suffix);
                view.CheckTimberGuide(arrow);
                Report(arrow.Link.Road.ValidateStoneConnection(arrow.Link,demo.CityMaps));
                float close=view.BoardExtent(arrow,true);
                int letters=0;
                for(int i=0;i<arrow.Text.Length;i++)
                {
                    var bb=CityStreetSignArt.Board(arrow.Kind,era,arrow.Text);
                    Vector3 point=bb.center+Vector3.right*((i+.5f)/arrow.Text.Length-.5f)*(bb.size.x-.86f)-Vector3.right*.284f;
                    var screen=view.Frame.Screen(arrow.Matrix.MultiplyPoint3x4(point));
                    if(view.SignAt(screen,out var caption) && caption.Contains(arrow.Text))letters++;
                }
                Report($"GATE VIEW clear={letters}/{arrow.Text.Length}");
                await CentreOn(site.Offset(new Vector2((float)arrow.Point.X,(float)arrow.Point.Y)),ppm*16);
                await Frames(16);
                var pavedShot=Shot("post-gate-wide"+suffix,true);
                var road=arrow.Link.Road;
                var surface=road.ValidationMapInk;
                Check(surface && surface.enabled,"map underlay was already hidden before comparison");
                bool draw=surface.enabled;
                Color32[] bare;
                try { surface.enabled=false;bare=Shot("post-gate-bare"+suffix,true); }
                finally {surface.enabled=draw;}
                int covered=0, gaps=0;
                for(int i=1;i<80;i++)
                {
                    Vector2 Foot(float u)
                    {
                        var p=site.LocalMetres(road.At(u));
                        return view.Frame.Screen(new Vector3(p.x,0,p.y));
                    }
                    float t=i/80f;
                    var q=Foot(t);
                    var d=Foot(t+.002f)-Foot(t-.002f);
                    var offset=new Vector2(d.y,-d.x).normalized;
                    for(int j=-6;j<=6;j++)
                    {
                        var at=q+offset*j;
                        if(!view.Frame.Viewport.Contains(at))continue;
                        int index=(int)at.x+(int)at.y*UnityEngine.Screen.width;
                        var x=pavedShot[index]; var y=bare[index];
                        if(Math.Abs(x.r-y.r)+Math.Abs(x.g-y.g)+Math.Abs(x.b-y.b)>20)gaps++;
                        covered++;
                    }
                }
                Report($"STONE masked={gaps}/{covered} joined={road.StreetJoin!=null} spans={view.JoinedSpans}");
                Check(covered>850 && gaps<covered/100 && road.StreetJoin!=null && view.JoinedSpans>0,"packed earth interrupts the stone street between two gates");
                Check(letters==arrow.Text.Length,"town gate masks part of the timber board");
                Check(view.ValidationCharacters(arrow)==arrow.Text.Length,"historic lettering missing");
                Check(close>0 && Math.Abs(close-view.BoardExtent(arrow,false))<.01f,"timber board resized across detail levels");
                view.CheckRoadState(arrow);
                Report("TIMBER blockade/closure/reopen verified");
                // The 16 px/m comparison resolves the paving at the gate.
                // Step back afterwards to include the approach to the village.
                await CentreOn(site.Offset(new Vector2((float)arrow.Point.X,(float)arrow.Point.Y)),ppm*9.6f);
                await Frames(16);
                Check(demo.InStreets && view.Site.Key==site.Key && view.Plan.Era==era && view.JoinedSpans>0,
                    "stone connection missing from the settlement overview");
                Shot("post-gate-pair"+suffix);
            }
        }
    }
}
#endif
