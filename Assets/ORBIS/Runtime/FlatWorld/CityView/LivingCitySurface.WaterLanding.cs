using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A wicket may also face a cliff. Only a real, unbridged street tip
        // with a clear run to open water gets a landing. This is scenery only.
        sealed class WaterLanding
        {
            internal CityPoint Start,End;
            internal string Rejected;
            internal Mesh Model;
            internal Matrix4x4 Pose;
#if UNITY_EDITOR
            internal int Drawn=-1;
#endif
        }

        const float WalkClearance=1.2f, HeadClearance=1.72f, HeadLength=2.2f;
        Dictionary<CityPoint,WaterLanding> waterLandings;
        CityViewTerrain.GroundRevision landingGround;
        CityStreetAccess landingAccess;
        int landingNeighbours;

        void ResetWaterLandings()
        {
            if(waterLandings==null)return;
            foreach(var entry in waterLandings.Values)ReleaseModel(entry.Model);
            waterLandings.Clear();
            landingAccess=null;
            landingGround=default;
        }

        void DrawWaterLanding(CityStreetWallPlan.Portal gate)
        {
            if(Town?.WorkWorld?.Facts==null || site==null || site.Scale<=0 ||
                plan.Layout.WallAt(gate.Centre).Unfinished)return;
            var access=(Roads??districtOwner?.Roads)?.StreetMaps?.Access(site.Key);
            if(access?.Curtains==null)return;
            int neighbours=WatchNeighbours();
            if(landingAccess!=access || landingNeighbours!=neighbours || !landingGround.Matches(Town))
            {
                ResetWaterLandings();
                waterLandings??=new();
                landingGround=new CityViewTerrain.GroundRevision(Town);
                landingAccess=access;
                landingNeighbours=neighbours;
            }
            if(!waterLandings.TryGetValue(gate.Centre,out var landing))
            {
                landing=new WaterLanding();
                landing.Rejected=SurveyWaterLanding(gate,landing);
                waterLandings.Add(gate.Centre,landing);
            }
            if(landing.Rejected!=null)return;
            // The moat can finish surveying after this portal first enters view.
            if(CityWatchPresentation.CanalBanks && CanalReady &&
                ditch.Mask.Blocked(landing.Start,landing.End,HeadClearance))return;
            if(!landing.Model)
            {
                var run=landing.End-landing.Start;
                landing.Pose=Matrix4x4.TRS(P(landing.Start),Quaternion.LookRotation(P(run)),Vector3.one);
                landing.Model=BuildWaterLanding((float)run.Length);
            }
            Enqueue(landing.Model,landing.Pose);
#if UNITY_EDITOR
            landing.Drawn=Time.frameCount;
#endif
        }

#if UNITY_EDITOR
        internal string ProbeWaterLanding(CityPoint centre,out CityPoint start,out CityPoint end)
        {
            start=end=default;
            if(waterLandings==null || !waterLandings.TryGetValue(centre,out var landing))return "absent";
            start=landing.Start;
            end=landing.End;
            return landing.Rejected??(landing.Drawn>=Time.frameCount-1 ? "drawn" : "hidden");
        }
#endif

        // Project the terminal road onto the actual gate chord. At a corner
        // its centre can be slightly behind the threshold, inside the round cap.
        int LandingStreet(CityStreetGraph g,CityStreetWallPlan.Portal gate,
            out CityPoint start,out CityPoint axis)
        {
            int found=-1;
            double best=double.MaxValue;
            start=axis=default;
            foreach(int id in g.EdgesNear(gate.Centre,gate.Centre,10))
            {
                var edge=g.Edges[id];
                if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Expressway)continue;
                var a=g.PA(edge);
                var b=g.PB(edge);
                bool forward=CityPoint.Dot(b-a,gate.Outside)>0;
                if(g.Degree(forward?edge.B:edge.A)!=1)continue;
                var tip=forward?b:a;
                var inner=forward?a:b;
                var u=(tip-inner).Normalized;
                double facing=CityPoint.Dot(u,gate.Outside);
                if(facing<.35 || CityPoint.Dot(inner-gate.Centre,gate.Outside)>.1)continue;
                double station=CityPoint.Dot(tip-gate.Centre,gate.Outside)/facing;
                double half=g.PavedHalfWidth(edge.Class);
                if(station< -half || station>8)continue;
                // The berth is always on the gate centreline. Clip that line
                // to the actual stone pavement, inset by both sleeper corners.
                // In particular a skew side street never steers the jetty.
                double lo=0,hi=12;
                bool Clip(CityPoint point,CityPoint normal)
                {
                    double room=CityPoint.Dot(point-gate.Centre,normal)-
                        1.12*Math.Abs(CityPoint.Dot(gate.Along,normal));
                    double dot=CityPoint.Dot(gate.Outside,normal);
                    if(Math.Abs(dot)<1e-9)return room>=0;
                    if(dot>0)hi=Math.Min(hi,room/dot);else lo=Math.Max(lo,room/dot);
                    return hi-lo>=.16;
                }
                var side=u.Perp;
                if(!Clip(inner,u*(-1)) || !Clip(tip+side*half,side) ||
                    !Clip(tip-side*half,side*(-1)))continue;
                var cap=plan.Era<=1?default:CityStreetPaving.InspectBend(g,edge,forward,half);
                bool seated=true;
                for(int n=0;n<cap.Count;n++)
                {
                    var p=cap.Offset(u,cap.Bearing(n))*half;
                    var q=cap.Offset(u,cap.Bearing(n+1))*half;
                    var normal=(q-p).Perp;
                    if(CityPoint.Dot(u,normal)<0)normal*= -1;
                    if(!Clip(tip+p,normal)){seated=false;break;}
                }
                if(!seated)continue;
                double offset=Math.Abs(CityPoint.Dot(tip-u*station-gate.Centre,gate.Along));
                if(offset+WalkClearance/facing>gate.Width*.5)continue;
                double score=offset+.1*Math.Abs(station);
                if(score>=best)continue;
                best=score;
                found=id;
                axis=gate.Outside;
                start=gate.Centre+axis*(hi-.16);
            }
            return found;
        }

        // The road survey stops at the first 8% of water tint. Require the
        // permanent bank AND the rendered surface at the mooring posts.
        bool LandingWater(ICityTerrain ground,CityPoint at)
        {
            if(!ground.IsWater(at.X,at.Y))return false;
            var world=Town.WorkWorld;
            var loc=site.Offset(Plane(at)*CityViewTerrain.TownMetresPerCityMetre);
            double u=PlanetCoordinateSystem.MapU(loc);
            float x=(float)((u-Math.Floor(u))*world.Width);
            float y=(float)Math.Clamp(PlanetCoordinateSystem.MapV(loc)*world.Height,0,world.Height-1e-6);
            if(FlatWaterGeometry.Coverage(world,x,y,out _)<.5f)return false;
            var river=world.Facts.RiverCurves;
            return FlatSurfaceSampling.SampleShore(world,x,y)>=0 ||
                river!=null && river.SegmentCount>0 && river.SampleMap(x,y).Distance<=0;
        }

        string SurveyWaterLanding(CityStreetWallPlan.Portal gate,WaterLanding landing)
        {
            var terrain=plan.City.Site.Terrain;
            var ground=(terrain as ICityRoadSurvey)?.StreetGround??terrain;
            if(ground==null || plan.Layout.BridgeHeight(gate.Centre)>.01)return "ground";
            var graph=plan.City.Graph;
            int road=LandingStreet(graph,gate,out var start,out var axis);
            if(road<0)return "no tip";
            landing.Start=start;
            var across=axis.Perp;
            bool Steep(CityPoint p)=>ground.IsSteep(p.X,p.Y) ||
                Town.SurveyTerrain(Plane(p),true)==UrbanTerrainKind.SteepSlope;
            bool ClearGrade(CityPoint p)=>!Steep(p) && !Steep(p-across*HeadClearance) && !Steep(p+across*HeadClearance);
            bool WetWidth(CityPoint p)=>LandingWater(ground,p-across*1.5) && LandingWater(ground,p+across*1.5);
            bool WithinView(CityPoint p)=>CityPoint.Distance(gate.Centre,p-across*HeadClearance)<28 &&
                CityPoint.Distance(gate.Centre,p+across*HeadClearance)<28;
            string Obstruction(CityPoint end)
            {
                var head=end-axis*HeadLength;
                return CheckLandingRun(start,head,WalkClearance,road) ??
                    CheckLandingRun(head,end,HeadClearance,road);
            }

            // Stop at the first continuous wet berth; never walk back onto
            // a bank to find a second channel or extend to the opposite shore.
            if(LandingWater(ground,start))return "wet approach";
            int wet=0;
            for(int step=0;step<=52;++step)
            {
                var p=start+axis*(step*.5);
                landing.End=p;
                if(!WithinView(p))break;
                if(!ClearGrade(p))return "slope";
                if(!LandingWater(ground,p))
                {
                    if(wet>0)return "narrow channel";
                    continue;
                }
                if(++wet<4 || step<8 || !WetWidth(p) || !WetWidth(p-axis*.5))continue;
                var blocked=Obstruction(p);
                if(blocked!=null)return blocked;
                // Carry the whole head beyond the wash where possible. Retain
                // the first safe berth if there is no room for another bay.
                var end=p;
                for(int i=1;i<=5;i++)
                {
                    var next=p+axis*(i*.5);
                    if(!WithinView(next) || !ClearGrade(next) ||
                        !LandingWater(ground,next) || !WetWidth(next))break;
                    end=next;
                }
                if(!end.Equals(p) && Obstruction(end)==null)landing.End=end;
                return null;
            }
            return "no berth";
        }

        string CheckLandingRun(CityPoint a,CityPoint b,float radius,int road)
        {
            if(landingAccess.BlocksApproach(a,b,radius))return "occupied";
            if(landingAccess.Curtains.Blocked(a,b,radius) || gateFootprints?.Blocked(a,b,radius)==true)
                return "wall";
            if(lightRail?.Occupied(a,b,radius)==true)return "rail";
            var axis=(b-a).Normalized;
            double length=(b-a).Length;
            var footprint=CityGeometry.Quad((a+b)*.5,axis,length*.5,radius);
            var graph=plan.City.Graph;
            foreach(int id in graph.EdgesNear(a,b,CityStreetGraph.HalfWidth(StreetClass.Expressway)+radius+.2))
            {
                var edge=graph.Edges[id];
                if(id==road || !edge.Alive)continue;
                if(CityGeometry.TouchesParcel(graph.PA(edge),graph.PB(edge),graph.PavedHalfWidth(edge.Class),footprint))
                    return "street";
            }
            foreach(var span in plan.Layout.Bridges)
                if(span.Edge==road || CityGeometry.TouchesParcel(span.Start,span.End,span.Half,footprint))return "bridge";
            foreach(var lot in plan.Layout.Lots)
                if(lot.Outline?.Count>=3 && CityGeometry.ConvexOverlap(footprint,lot.Outline,0))return "plot";
            int count=(int)Math.Ceiling(length);
            for(int i=0;i<=count;i++)
                if(WatchReserved(CityPoint.Lerp(a,b,(double)i/count),radius+.12f))return "reserved";
            return null;
        }

        Mesh BuildWaterLanding(float length)
        {
            BuiltModel();
            var craft=wallScratch??=new CityStreetCraft();
            craft.Clear();
            const int oak=0x765339, tar=0x513c30, rope=0xcfaa72, iron=0x433e38;
            float run=length-HeadLength;
            void Boards(float z,float span,float width)
            {
                int count=Mathf.RoundToInt(span/.29f);
                float pitch=span/count;
                craft.Box(0,.144f,z+span*.5f,width-.06f,.04f,span,tar);
                for(int i=0;i<count;i++)
                {
                    int col=((i*7+i/3)%5) switch {
                        0=>0xaa7950,1=>0x946442,2=>0xb5865a,3=>0xa77852,_=>0x9f714c };
                    craft.Box(0,.184f,z+(i+.5f)*pitch,width,.097f,pitch-.022f,col);
                }
            }
            Boards(0,run,2.22f);
            Boards(run,HeadLength,3.32f);
            craft.Box(0,.05f,.14f,2.24f,.096f,.28f,oak);
            int bays=Mathf.Max(1,Mathf.RoundToInt(run/2.9f));
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.88f;
                craft.Box(x,.026f,length*.5f,.22f,.12f,length,tar);
                for(int i=0;i<=bays;i++)
                {
                    float z=.36f+(run-.48f)*i/bays;
                    craft.Drum(x,-.24f,z,.12f,.59f,.115f,oak,8,tar);
                }
                x=side*1.4f;
                craft.Box(x,.026f,run+HeadLength*.5f,.22f,.12f,HeadLength,tar);
                float near=run+.29f,far=length-.31f;
                for(int i=0;i<2;i++)
                {
                    float z=i==0?near:far;
                    craft.Drum(x,-.27f,z,.17f,1.38f,.145f,oak,9,tar);
                    craft.Drum(x,1.01f,z,.16f,.075f,.16f,iron,9);
                    craft.Drum(x,1.11f,z,.137f,.01f,.137f,0xb48755,9);
                    for(int wrap=0;wrap<3;wrap++)
                        craft.Drum(x,.76f+wrap*.059f,z,.172f,.053f,.172f,rope,9);
                }
                Vector3 Knot(float t)=>new(x,.84f-.84f*t*(1-t),Mathf.Lerp(near,far,t));
                for(int k=0;k<6;k++)craft.Beam(Knot(k/6f),Knot((k+1)/6f),.054f,.054f,rope);
            }
            return craft.Finish("Town · waterside landing");
        }
    }
}
