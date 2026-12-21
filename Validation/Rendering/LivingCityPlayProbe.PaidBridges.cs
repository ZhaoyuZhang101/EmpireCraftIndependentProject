#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal bool WetEnd()
        {
            GroundAt(At(0),-1,true,out bool a);
            GroundAt(At(1),-1,true,out bool b);
            return a || b;
        }
        internal string DeckDetails=>$"wetEnd={WetEnd()} spans={crossings.Count} shader={material.GetFloat(HasBanksId):F0} uv={mesh.uv3.Length}/{mesh.vertexCount}";
        internal bool NoDeckBound()=>crossings.Count==0 && material.GetFloat(HasBanksId)==0 && mesh.uv3.Length==0;

        internal bool DeckBound()
        {
            if(!HasContinuousGround() || crossings.Count==0 || !material || material.GetFloat(HasBanksId)<.5f)return false;
            var distances=mesh.uv3;
            // A short span can fall completely between two rows, so validate
            // the interpolated bank interval as well as full deck vertices.
            if(distances.Length!=mesh.vertexCount || distances.Length<6)return false;
            for(int row=1;row<distances.Length;row+=3)
            {
                Vector2 bank=distances[row];
                if(bank.x>0 && bank.y>0)return true;
                if(row<4)continue;
                var prev=distances[row-3];
                var lo=0f;var hi=1f;
                for(int k=0;k<2;k++)
                {
                    if(prev[k]<=0 && bank[k]<=0){hi=-1;break;}
                    if(prev[k]<=0)lo=Mathf.Max(lo,-prev[k]/(bank[k]-prev[k]));
                    else if(bank[k]<=0)hi=Mathf.Min(hi,prev[k]/(prev[k]-bank[k]));
                }
                if(lo<hi)return true;
            }
            return false;
        }

        internal int CheckPaidSurvey(double scale)
        {
            var curves=world.Facts.RiverCurves;
            var chart=new ChannelSurvey(this,At(.5f),scale);
            int count=(int)Math.Ceiling(length/(scale*.20)),tested=0;
            for(int i=0;i<=count;i++)
            {
                var loc=At((float)i/count);
                if(WaterAt(loc)==WaterKind.Lake)continue;
                float x=(float)(PlanetCoordinateSystem.MapU(loc)*world.Width);
                float y=(float)(PlanetCoordinateSystem.MapV(loc)*world.Height);
                // Recreate visible coverage independently of the runtime's
                // inverse threshold and the clipped bank-query fast path.
                float d=curves.SampleMap(x,y).Distance;
                float amount=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.025f,.025f,-d));
                bool expected=amount>.08f;
                var p=chart.Point(loc);
                if(!GroundAt(loc,-1,true,out bool deck) || deck!=expected || chart.IsWater(p.X,p.Y)!=expected)
                    throw new InvalidOperationException($"different paid bridge banks at {x},{y} distance={d} coverage={amount}");
                tested++;
            }
            return tested;
        }

        internal double MeasuredWetLength(double scale,out int spans,out bool allowed)
        {
            spans=0;allowed=true;
            int count=Math.Max(2,(int)Math.Ceiling(length/(scale*.20)));
            bool before=false;
            double wet=0;
            for(int i=0;i<=count;i++)
            {
                var loc=At((float)i/count);
                if(!GroundAt(loc,-1,true,out bool hit))allowed=false;
                if(hit && !before)spans++;
                if(hit && (empireTiles==null || !empireTiles.Contains(TileAt(loc))))allowed=false;
                if(hit)wet+=length/count/scale;
                before=hit;
            }
            return wet;
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        // Use the same regional cross section as the actual campaign.
        internal float PaidRoadWidth(TownSite a,TownSite b)=>RegionalHalfWidth(a,b,true);

        // A detached, straight specimen makes the three physical strip
        // measurements independent of bends, the camera and map ink.
        internal string VerifyHighwayScale()
        {
            bool district=map.NaturalProvinces!=null;
            double unit=district?EmpireCraft.Core.DistrictFootprint.TilesPerMetre(map):EmpireCraft.Core.SettlementGround.MetreInTiles;
            double metre=unit*angle;
            TownSite End(int key)=>new TownSite(key,0,"Test","",false,1,default,
                unsurveyed:new PlanetLocation(key*angle*2,0));
            var a=End(-1);var b=End(1);
            using var local=new TownMapRoad(root,map,new[]{a.Location,b.Location},angle,
                (float)(unit*1.9),startHalfWidthInTiles:(float)(unit*1.5));
            var link=new Link{A=a,B=b,Road=local};
            var built=modernLinks[link]=new ModernLink();
            BuildHighway(link,built,false);
            var hw=built.Highway;
            if(hw==null || !hw.HasPath)throw new InvalidOperationException("empty control highway");
            double Half(int row)
            {
                var q=hw.StripAt(row);
                return Separation(q.left,q.right)/2/metre;
            }
            double first=Half(0),last=Half(hw.SurveyRows-1),body=Half(hw.SurveyRows/2);
            double lane=DispatchLaneOffsetRadians(link)/metre;
            double reference=EmpireCraft.Core.SettlementGround.MetreInTiles;
            if(Math.Abs(body-.072/reference)>.001 || Math.Abs(first-.070/reference)>.001 ||
                Math.Abs(last-first)>.001 || Math.Abs(lane-.48*(district?first:body))>.001)
                throw new InvalidOperationException($"wrong highway metre {first}/{body}/{last}, dispatch={lane}");
            if(built.HighwayTraffic.Select(t=>t.dir).Distinct().Count()!=2 ||
                built.HighwayTraffic.Select(t=>t.dir*t.laneBias).Distinct().Count()!=4)
                throw new InvalidOperationException("missing highway direction or lane");
            double collector=local.CollectorTrafficRadius/metre;
            if(Math.Abs(collector-(district?1.5:.022/reference))>.001)
                throw new InvalidOperationException("missing-sheet collector offset "+collector);
            return $"district={district} half={first:F3}/{body:F3}/{last:F3}m dispatch={lane:F3}m collector={collector:F3}m cars={built.HighwayTraffic.Count}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckPaidBridges()
        {
            app.SetFieldSaveTestPause(true);
            var map=app.World;
            var curves=map.Facts.RiverCurves;
            var nearby=new List<(TownSite site,CityStreetAccess access)>();
            float angle=Mathf.PI*2/map.Width;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var peer=catalogue.Sites.First(t=>t.Key!=site.Key && !t.Village && t.Scale>0);
            var host=new GameObject("Temporary permit verification");
            host.SetActive(false);
            int tests=0,changed=0,partial=0,samples=0,rejected=0;
            double before=0,after=0,worst=0;
            try
            {
                float width;
                using(var streets=new TownRoadNetwork(host.transform,map,null,null))
                {
                    width=streets.PaidRoadWidth(site,peer);
                    Report("HIGHWAY "+streets.VerifyHighwayScale());
                }
                using(var legacy=new TownRoadNetwork(host.transform,new WorldData(64,32,"legacy",default),null,null))
                    Report("HIGHWAY "+legacy.VerifyHighwayScale());
                Report($"PERMIT half={width*angle/site.Scale:F3}m");
                // Rotate the road approaches, not the terrain. The same real
                // banks used for the map and bridge deck are probed at 20 cm.
                // The old minimum radius was 1.47 m. At the district
                // scale a fixed .025 tile radius, bank allowance and the
                // oblique approach alone would already exceed 63 m.
                double minRadius=.025f*TownMapRoad.TilesPerRoadMetre(map)/EmpireCraft.Core.SettlementGround.MetreInTiles;
                // A 128 m strip now spans less than 1/5 cell. Preserve the
                // two-cell permit requirement and visit the remaining offsets
                // if a single stride of the drainage graph is insufficient.
                for(int offset=0;offset<29 && tests<24;offset++)
                for(int k=(3+offset)%29;k<curves.SegmentCount && tests<24;k+=29)
                {
                    var s=curves.SegmentAt(k);
                    if(s.ShoreDefinesBanks || s.A.Radius<minRadius || Math.Abs(s.A.Y/map.Height-.5)>.34)continue;
                    var origin=PlanetCoordinateSystem.FromMapUV(s.A.X/map.Width,s.A.Y/map.Height);
                    // Survey at the actual crossing, even when the capital
                    // is on another continent. A distant city chart distorts
                    // both the 128 m length and the angle of incidence.
                    var chart=new PlanetLocalProjection(origin);
                    var nextPoint=PlanetCoordinateSystem.FromMapUV(s.B.X/map.Width,s.B.Y/map.Height);
                    var tangent=chart.Log(PlanetCoordinateSystem.SurfaceNormal(nextPoint));
                    var axis=new CityPoint(tangent.X,tangent.Y).Normalized;
                    if(axis.Length<.5)continue;
                    // Keep the old 53-degree skew and cover less oblique
                    // 44- and 37-degree approaches on the same river network.
                    double across=map.NaturalProvinces==null?.60:(k%3) switch {0=>.60,1=>.72,_=>.80};
                    var dir=axis*Math.Sqrt(1-across*across)+axis.Perp*across;
                    PlanetLocation Point(int v)=>PlanetCoordinateSystem.FromWorld(
                        chart.Exp(dir.X*v*site.Scale,dir.Y*v*site.Scale),default,1);
                    var cells=new List<int>();
                    for(int v=-64;v<=64;v++)
                    {
                        var loc=Point(v);
                        int t=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(loc)*map.Width,PlanetCoordinateSystem.MapV(loc)*map.Height,map.Width,map.Height);
                        if(cells.Count==0 || cells[cells.Count-1]!=t)cells.Add(t);
                    }
                    if(cells.Count<2)continue;
                    var permits=cells.ToArray();
                    var raw=new[]{Point(-64),Point(64)};
                    Check(Math.Abs(TownRoadNetwork.Separation(raw[0],raw[1])/site.Scale-128)<.01,"wrong permit ruler");
                    var path=raw;
                    using var old=new TownMapRoad(host.transform,map,raw,angle,null,permits,width,null,null,true);
                    if(!old.HasContinuousGround())continue;
                    double original=old.MeasuredWetLength(site.Scale,out int n,out bool ok);
                    if(!ok || n!=1 || original<5 || original>63)continue;
                    var stamp=permits.ToArray();
                    path=old.FitRiverSites(raw,width,width,width,nearby);
                    using var fair=new TownMapRoad(host.transform,map,path,angle,null,permits,width,null,null,true);
                    double now=fair.MeasuredWetLength(site.Scale,out int next,out bool safe);
                    Check(safe && n==next && fair.HasContinuousGround() && stamp.SequenceEqual(permits),
                        "crossing opened a different channel, used an unowned cell, or changed the bill");
                    Check(TownRoadNetwork.Separation(raw[0],fair.At(0))<site.Scale*.01 &&
                          TownRoadNetwork.Separation(raw[1],fair.At(1))<site.Scale*.01,"approach changed its public endpoints");
                    fair.PrintAs(StreetClass.Trunk);
                    if(old.WetEnd() || fair.WetEnd())
                    {
                        // The fixed 128 m test segment may stop inside an
                        // estuary. It has one abutment, not a full crossing.
                        // Require zero false deck ink, then continue until we
                        // additionally have 24 complete two-bank specimens.
                        Report($"OPEN reach={s.Reach} {fair.DeckDetails}");
                        Check(old.WetEnd() && fair.WetEnd() && n==1 && old.NoDeckBound() && fair.NoDeckBound(),
                            "a one-bank approach acquired a floating bridge");
                        partial++;
                        continue;
                    }
                    Check(fair.DeckBound(),$"bridge {s.Reach} lost a bank or material binding {fair.DeckDetails}");
                    samples+=old.CheckPaidSurvey(site.Scale)+fair.CheckPaidSurvey(site.Scale);
                    if(permits.All(cell=>map.Buildings[cell]!=Structure.Bridge))
                    {
                        using var denied=new TownMapRoad(host.transform,map,raw,angle,width);
                        Check(!denied.HasContinuousGround() && denied.NoDeckBound(),
                            "the same river could be crossed without bridge permission");
                        rejected++;
                    }
                    if(!ReferenceEquals(raw,path))changed++;
                    tests++;before+=original;after+=now;
                    worst=Math.Max(worst,now-original);
                    Report($"BRIDGE reach={s.Reach} cells={permits.Length} across={across:F2} length={original:F2}->{now:F2} waypoints={path.Length}");
                    if(tests%6==0)await Frames(1);
                }
                Report($"SURVEY changed={changed}/{tests} one-bank={partial} water={before:F1}->{after:F1}m max-growth={worst:F2}m");
                Report($"MEAN-STAGE checked={samples} unpermitted crossings rejected={rejected}");
                Check(samples>=24000 && rejected>0,"missing surveyed strip or negative control");
                Check(tests==24 && changed>=4 && after<before*.95 && worst<=.25,"oblique roads still cross long stretches of river");
            }
            finally{UnityEngine.Object.Destroy(host);}
        }
    }
}
#endif
