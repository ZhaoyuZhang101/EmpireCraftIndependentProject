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

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckPaidBridges()
        {
            app.SetFieldSaveTestPause(true);
            var map=app.World;
            var curves=map.Facts.RiverCurves;
            var nearby=new List<(TownSite site,CityStreetAccess access)>();
            float angle=Mathf.PI*2/map.Width;
            float width=.053f;
            var host=new GameObject("Temporary permit verification");
            host.SetActive(false);
            int tests=0,changed=0,partial=0;
            double before=0,after=0,worst=0;
            try
            {
                // Rotate the road approaches, not the terrain. The same real
                // banks used for the map and bridge deck are probed at 20 cm.
                for(int k=3;k<curves.SegmentCount && tests<24;k+=29)
                {
                    var s=curves.SegmentAt(k);
                    if(s.ShoreDefinesBanks || s.A.Radius<.025f || Math.Abs(s.A.Y/map.Height-.5)>.34)continue;
                    var origin=PlanetCoordinateSystem.FromMapUV(s.A.X/map.Width,s.A.Y/map.Height);
                    if(TownRoadNetwork.Separation(site.Location,origin)>.91)continue;
                    var axis=site.LocalMetres(origin);
                    var dir=(site.LocalMetres(PlanetCoordinateSystem.FromMapUV(s.B.X/map.Width,s.B.Y/map.Height))-axis).normalized;
                    if(dir.sqrMagnitude<.5)continue;
                    dir=(dir*.8f+new Vector2(-dir.y,dir.x)*.6f).normalized;
                    var cells=new List<int>();
                    for(int v=-64;v<=64;v++)
                    {
                        var loc=site.Offset(axis+dir*v);
                        int t=FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(loc)*map.Width,PlanetCoordinateSystem.MapV(loc)*map.Height,map.Width,map.Height);
                        if(cells.Count==0 || cells[cells.Count-1]!=t)cells.Add(t);
                    }
                    if(cells.Count<2)continue;
                    var permits=cells.ToArray();
                    var raw=new[]{site.Offset(axis-dir*64),site.Offset(axis+dir*64)};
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
                    if(!ReferenceEquals(raw,path))changed++;
                    tests++;before+=original;after+=now;
                    worst=Math.Max(worst,now-original);
                    Report($"BRIDGE reach={s.Reach} cells={permits.Length} length={original:F2}->{now:F2} waypoints={path.Length}");
                    if(tests%6==0)await Frames(1);
                }
                Report($"SURVEY changed={changed}/{tests} one-bank={partial} water={before:F1}->{after:F1}m max-growth={worst:F2}m");
                Check(tests==24 && changed>=4 && after<before*.95 && worst<=.25,"oblique roads still cross long stretches of river");
            }
            finally{UnityEngine.Object.Destroy(host);}
        }
    }
}
#endif
