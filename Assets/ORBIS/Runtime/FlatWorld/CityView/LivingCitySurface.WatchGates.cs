using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int LiftedGrilles { get; private set; }
        internal int Drawbridges { get; private set; }
        internal int WaterGates { get; private set; }
        internal int GateCourts { get; private set; }
        internal int KeepTowers { get; private set; }
        internal int BeaconFires { get; private set; }

        readonly struct GateWorks
        {
            public readonly bool Bridge,Water,Compact;
            public readonly float DeckStart,PoolScale,CourtLength;
            public bool Court => CourtLength>0;
            // Both fixed bays must fit entirely inside the surveyed apron.
            // They belong to the gate, even when the garrison has left.
            public bool Landings(float half)=>Bridge && !Court && !Compact && PoolScale*8.31f>=half+3.1f;
            public Vector3 Landing(int sign,float half)=>new(sign*(half+1.55f),0,-DeckStart-1.32f);
            public GateWorks(float court,bool bridge,bool water,bool compact,float start,float poolScale)
            { CourtLength=court;Bridge=bridge;Water=water;Compact=compact;DeckStart=start;PoolScale=poolScale; }
        }
        readonly struct GateCourt
        {
            public readonly CityStreetWallPlan Ring;
            public readonly CityStreetWallPlan.Portal Gate;
            readonly CityPoint left,right,west,east;
            public GateCourt(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate,float length)
            {
                Ring=ring; Gate=gate;
                var side=gate.Outside.Perp*(gate.Width*.5+1.45);
                left=gate.Centre-side;
                right=gate.Centre+side;
                west=left+gate.Outside*length;
                east=right+gate.Outside*length;
            }
            public bool Intersects(CityPoint a,CityPoint b,int closed)
            {
                if ((a.X<Gate.Centre.X-25 && b.X<Gate.Centre.X-25) || (a.X>Gate.Centre.X+25 && b.X>Gate.Centre.X+25) ||
                    (a.Y<Gate.Centre.Y-25 && b.Y<Gate.Centre.Y-25) || (a.Y>Gate.Centre.Y+25 && b.Y>Gate.Centre.Y+25))return false;
                return CityGeometry.Intersect(a,b,left,west,out _,out _) ||
                    CityGeometry.Intersect(a,b,right,east,out _,out _) ||
                    (closed&(1<<Gate.Face))!=0 && CityGeometry.Intersect(a,b,west,east,out _,out _);
            }
        }

        enum WallTower : byte { Standard, Bastion, Keep, Beacon }
        readonly Dictionary<CityPoint,GateWorks> surveyedGates=new();
        readonly Dictionary<CityPoint,WallTower> towerStyles=new();
        readonly Dictionary<CityPoint,bool> clearStairs=new();
        readonly List<GateCourt> courts=new(2);
        readonly struct GateCrossing
        {
            public readonly CityStreetWallPlan Ring;
            public readonly CityStreetWallPlan.Portal Gate;
            public readonly CityPoint Near, Far;
            readonly CityPoint across;
            readonly double half;
            public GateCrossing(CityStreetWallPlan ring,CityStreetWallPlan.Portal gate,double start)
            {
                Ring=ring; Gate=gate;
                Near=gate.Centre+gate.Outside*start;
                Far=Near+gate.Outside*6.2;
                half=gate.Width*.5;
                across=gate.Outside.Perp*half;
            }

            public bool Cuts(CityPoint a,CityPoint b)
            {
                if ((a.X<Near.X-14 && b.X<Near.X-14) || (a.X>Near.X+14 && b.X>Near.X+14) ||
                    (a.Y<Near.Y-14 && b.Y<Near.Y-14) || (a.Y>Near.Y+14 && b.Y>Near.Y+14))return false;
                return CityGeometry.Intersect(a,b,Near-across,Near+across,out _,out _) ||
                    CityGeometry.Intersect(a,b,Far-across,Far+across,out _,out _);
            }

            public float Blend(CityPoint at)
            {
                var d=at-Near;
                if(Math.Abs(d.X)>11 || Math.Abs(d.Y)>11 || Math.Abs(CityPoint.Cross(d,Gate.Outside))>half)return 0;
                float t=(float)CityPoint.Dot(d,Gate.Outside);
                return Mathf.Clamp01(Mathf.Min(t+.65f,6.85f-t)/.65f);
            }
        }
        readonly List<GateCrossing> decks=new(4);
        CityParcelIndex gateFootprints;

        // The street graph is fixed in city metres. This small height correction
        // puts feet and wheels onto its movable timber decking when lowered.
        float GateDeck(CityPoint at,float ground)
        {
            if(decks.Count==0 || ground>=.241f)return ground;
            foreach(var deck in decks)
            {
                float blend=deck.Blend(at);
                if(blend<=0 || !FortificationGateController.Cleared(openings[deck.Gate.Face]) ||
                    Fallen(deck.Ring) || deck.Ring.GateLost(deck.Gate,Damage(deck.Ring)))continue;
                return Mathf.Lerp(ground,.241f,blend);
            }
            return ground;
        }

        bool surveyedGateWorks;
        bool CrossesGateCourt(CityPoint a,CityPoint b,int mask)
        {
            foreach (var court in courts)
            {
                if (!Fallen(court.Ring) && !court.Ring.GateLost(court.Gate,Damage(court.Ring)) &&
                    court.Intersects(a,b,mask)) return true;
            }
            if(mask!=0)
                foreach (var deck in decks)
                    if ((mask&(1<<deck.Gate.Face))!=0 && deck.Cuts(a,b) && !Fallen(deck.Ring) &&
                        !deck.Ring.GateLost(deck.Gate,Damage(deck.Ring)))return true;
            return false;
        }

        bool ClearApron(CityPoint origin, CityPoint ahead, double width, double start, double end, bool keepStreet)
        {
            var access=(Roads??districtOwner?.Roads)?.StreetMaps?.Access(site.Key);
            if (access==null) return false;
            var terrain=plan.City.Site.Terrain;
            for(int sign=-1;sign<=1;sign++)
            {
                var centre=origin+ahead.Perp*(sign*width);
                var a=centre+ahead*start;
                var b=centre+ahead*end;
                double padding=sign==0?Math.Max(.55,width-1):1.18;
                if (access.Parcels.Blocked(a,b,padding) || gateFootprints?.Blocked(a,b,padding)==true)return false;
                for (int n=0;n<=4;n++)
                {
                    var p=CityPoint.Lerp(a,b,.25*n);
                    if (terrain!=null && (terrain.IsSteep(p.X,p.Y) || terrain.IsWater(p.X,p.Y))) return false;
                    if (keepStreet && sign!=0 && plan.City.Graph.InPaving(p,.38))return false;
                }
            }
            return true;
        }

        float MeasureOuterCourt(CityStreetWallPlan.Portal gate)
        {
            // The pier choice describes the inner wall only. A pair of narrow
            // piers can still have a very clear apron beyond its neighbours.
            var p=gate.Centre;
            var dir=gate.Outside;
            double side=gate.Width*.5+1.45;
            var graph=plan.City.Graph;
            if(!graph.InPaving(p,-.41))return 0;
            float available=0;
            for(int sample=0;sample<3;++sample)
            {
                float length=sample==0 ? 14 : sample==1 ? 11.27f : 8.72f;
                if (!graph.InPaving(p+dir*length,-.42))continue;
                if (ClearApron(p,dir,side,1.94,length+1.38,true))
                { available=length; break; }
            }
            if(available==0)return 0;
            // Survey the full 2.21 m cheeks, including any street joining
            // obliquely between the regular terrain samples.
            for(int n=1;n<=15;++n)
            {
                double distance=n+.82;
                if(distance>available+1.38)break;
                var station=p+dir*distance;
                if (!graph.InPaving(station+dir.Perp*side,1.21) &&
                    !graph.InPaving(station-dir.Perp*side,1.21))continue;
                if(distance>12.65 && graph.InPaving(p+dir*11.27,-.42)) return 11.27f;
                if(distance>10.1 && graph.InPaving(p+dir*8.72,-.42)) return 8.72f;
                return 0;
            }
            return available;
        }

        void PrepareGateWorks()
        {
            LiftedGrilles=Drawbridges=WaterGates=GateCourts=KeepTowers=BeaconFires=0;
            if(surveyedGateWorks)return;
            surveyedGateWorks=true;
            var terrain=plan.City.Site.Terrain;
            foreach (var ring in rings)
            foreach (var gate in ring.Portals)
            {
                bool compact=false;
                CompactGate(gate,ref compact);
                int tier=Tier(ring);
                var p=gate.Centre;
                var outwards=gate.Outside;
                bool river=terrain?.IsWater(p.X,p.Y)==true;
                bool elevated=plan.Layout.BridgeHeight(p)>.12;
                bool water=gate.WaterGate || river && !elevated && !plan.City.Graph.InPaving(p,.15);
                bool full=tier>=2 && ring.Rank==0 && !water && !elevated && plan.Era<4;
                // An older stone ring can acquire an outer court during the
                // medieval town's growth before a new outer wall is affordable.
                float courtLength=full && (tier==3 || plan.Era==3) && gate.Width<=12 && courts.Count<2 ?
                    MeasureOuterCourt(gate) : 0;
                bool court=courtLength>0;
                if (court) courts.Add(new GateCourt(ring,gate,courtLength));
                float start=court?courtLength+1.47f:(CityStreetRampartArt.Width(tier)+3f)*.5f+.21f;
                float half=(float)gate.Width*.5f;
                float margin=half+1.02f;
                bool movable=full && (court || !compact) && gate.Width<=12 && ClearApron(p,outwards,margin,start,start+6.36,false);
                float pool=0;
                if (movable)
                {
                    // Fit the stone caps as well as the lift itself. A wide
                    // portal should not proportionally flood its neighbours.
                    if(ClearApron(p,outwards,half+3.32,start,start+6.36,false))margin=half+3.32f;
                    pool=margin/8.31f;
                    decks.Add(new GateCrossing(ring,gate,start));
                }
                if(court || movable)
                {
                    var near=p+outwards*(court?1.2:start);
                    var far=p+outwards*(movable?start+6.36:start);
                    var side=outwards.Perp*Math.Max(margin,court?half+2.6f:0);
                    (gateFootprints??=new CityParcelIndex()).Add(new[]{near-side,near+side,far+side,far-side});
                }
                var works=new GateWorks(courtLength,movable,water,compact,start,pool);
                surveyedGates[p]=works;
                ReserveGatePosts(gate,works,plan.Layout.WallAt(p).TierOf(tier));
            }
            if (gateFootprints!=null)RootRevision++;
        }

        void ResetGateWorks()
        {
            ResetWaterLandings();
            surveyedGateWorks=false;
            if(gateFootprints!=null)RootRevision++;
            gateFootprints=null;
            decks.Clear();
            gatePosts.Clear();
            surveyedGates.Clear(); courts.Clear(); towerStyles.Clear(); clearStairs.Clear(); marketGates.Clear();
        }

        void Chain(Vector3 a,Vector3 b,bool close)
        {
            var span=b-a;
            if(span.sqrMagnitude<.001f)return;
            var basis=Quaternion.FromToRotation(Vector3.up,span.normalized);
            Enqueue(WatchModel(WatchPiece.Chain,0,close),Matrix4x4.TRS(a,basis,new Vector3(1,span.magnitude,1)));
        }

        void DrawGateGear(CityStreetWallPlan.Portal gate,Vector3 at,Quaternion rot,int tier,float k)
        {
            if (!surveyedGates.TryGetValue(gate.Centre,out var works))return;
            var phase=GateMotion(gate.Face);
            float h=CityStreetRampartArt.Height(tier);
            float d=CityStreetRampartArt.Width(tier);
            float half=(float)gate.Width*.5f;
            bool detail=frame.PixelsPerMetre>5.5f;
            Vector3 Pos(float x,float y,float z)=>at+rot*new Vector3(x,y,z);
            if (works.Water)
            {
                Enqueue(WatchModel(WatchPiece.WaterGate),Matrix4x4.TRS(Pos(0,phase.Grille*3.75f,0),rot,
                    new Vector3(k,1,1)));
                if(gate.WaterGate && !works.Bridge)DrawWaterLanding(gate);
                ++WaterGates;
                return;
            }
            DrawLeaves(gate,at,rot,tier,k,phase.Leaves);
            if(tier==1)return;
            var scale=new Vector3(k,1,1);
            if (works.Court)
            {
                float run=works.CourtLength-1.96f;
                for(int sign=-1;sign<=1;sign+=2)
                    Enqueue(WatchModel(WatchPiece.Passage,tier),
                        Matrix4x4.TRS(Pos(sign*(half+1.45f),0,-1.96f-run*.5f),rot,new Vector3(1,1,run/11.92f)));
                var arch=Pos(0,0,-works.CourtLength);
                Enqueue(WatchModel(WatchPiece.Arcade,tier),Matrix4x4.TRS(arch,rot,scale));
                DrawLeaves(gate,arch,rot,tier,k,phase.Leaves);
                GateCourts++;
            }

            // The main grille travels on its own runner behind the stone lip.
            // Its full rise precedes the timber wings and the bridge release.
            float top=h+.89f, track=-d*.5f+.09f;
            float travel=phase.Grille*top;
            if (phase.Grille<.995f)
                Enqueue(WatchModel(WatchPiece.Grille,0,detail),
                    Matrix4x4.TRS(Pos(0,travel+.08f,track),rot,new Vector3(k,top/5.4f,1)));
            ++LiftedGrilles;
            if (finest)
            {
                var wheel=Pos(0,h+1.8f,-d*.5f-.62f);
                Enqueue(WatchModel(WatchPiece.Windlass),
                    Matrix4x4.TRS(wheel,rot*Quaternion.Euler(phase.Drum*680,0,0),Vector3.one));
                for (int sign=-1;sign<=1;sign+=2)
                    Chain(wheel+rot*(Vector3.right*(sign*.88f)),Pos(sign*1.52f,travel+.46f,track-.17f),detail);
                var bell=Pos(works.Compact?0:half+2.39f,h+2.65f,works.Compact?-d*.5f-.83f:-d*.5f-1.99f);
                Enqueue(WatchModel(WatchPiece.Bell),Matrix4x4.TRS(bell,
                    rot*Quaternion.Euler(0,0,phase.Bell*43f),Vector3.one));
                if(phase.Bell>.04f)
                    WatchQuad(bell+Vector3.down*.6f,frame.Right*1.63f,frame.Up*1.63f,0xf4d388,phase.Bell*.39f,WatchEffect.Wave);
            }

            if (works.Bridge)
            {
                var hinge=Pos(0,.069f,-works.DeckStart);
                var spin=rot*Quaternion.Euler(77*(1-phase.Bridges),0,0);
                bool landings=works.Landings(half);
                Enqueue(WatchModel(WatchPiece.Moat,landings?1:0,detail),
                    Matrix4x4.TRS(Pos(0,0,-works.DeckStart-3.14f),rot,new Vector3(works.PoolScale,1,1)));
                Ripple(Pos(0,.156f,-works.DeckStart-3.14f),rot*(Vector3.right*(7.44f*works.PoolScale)),rot*(Vector3.forward*2.87f));
                Enqueue(WatchModel(WatchPiece.Bridge,0,detail),Matrix4x4.TRS(hinge,spin,scale));
                for(int sign=-1;sign<=1;sign+=2)
                {
                    if(landings)
                        Enqueue(WatchModel(WatchPiece.GuardLanding,0,detail),
                            Matrix4x4.TRS(at+rot*works.Landing(sign,half),rot,Vector3.one));
                    var link=hinge+spin*new Vector3(sign*3.82f*k,.33f,-5.88f);
                    Chain(Pos(sign*half,h-.16f,-works.DeckStart+.34f),link,detail);
                }
                ++Drawbridges;
            }

            if(Town?.IsNight==true && !works.Compact && finest && plan.Era<4)
                for(int sign=-1;sign<=1;sign+=2)
                {
                    // Stone corbels carry these torches above the moat.
                    var bowl=Pos(sign*(half+3.35f),h*.66f,-d*.5f-2.31f);
                    Enqueue(WatchModel(WatchPiece.Cresset),Matrix4x4.TRS(bowl,rot,Vector3.one));
                    WatchFire(bowl+Vector3.up*.96f,.72f,gate.Face+sign*.13f,false);
                }
        }

        WallTower SurveyTower(CityStreetWallPlan ring,CityStreetWallPlan.Span span,int tier)
        {
            if (tier<2 || ring.Rank<0 || plan.Era>=4) return WallTower.Standard;
            if (towerStyles.TryGetValue(span.Centre,out var style)) return style;
            var p=span.Centre;
            var terrain=plan.City.Site.Terrain;
            var beyond=p+span.Outside*13;
            bool ridge=terrain?.IsSteep(beyond.X,beyond.Y)==true;
            int id=Math.Abs((int)(p.X*.171+p.Y*.083));
            if (ridge || id%5==1) style=WallTower.Beacon;
            else if (id%4==2 && ClearApron(p,span.Outside,3.51,-3.3,3.5,true)) style=WallTower.Keep;
            else if (tier==3 && ClearApron(p,span.Outside,4.08,1,7.6,true)) style=WallTower.Bastion;
            else style=WallTower.Standard;
            return towerStyles[p]=style;
        }

        void DrawWatchTower(CityStreetWallPlan ring,CityStreetWallPlan.Span span,Vector3 at,Quaternion rot,int tier)
        {
            var style=SurveyTower(ring,span,tier);
            var matrix=Matrix4x4.TRS(at,rot,Vector3.one);
            if(style==WallTower.Keep)
            {
                Enqueue(WatchModel(WatchPiece.Keep,tier),matrix);
                ++KeepTowers;
            }
            else if(style==WallTower.Bastion)Enqueue(WatchModel(WatchPiece.Bastion,tier),matrix);
            else
            {
                Enqueue(style==WallTower.Beacon?WatchModel(WatchPiece.BeaconPlinth,tier):Part(WallPart.Tower,tier),matrix);
                if(style==WallTower.Beacon)
                {
                    var altar=at+Vector3.up*(CityStreetRampartArt.Height(tier)+1.27f);
                    Enqueue(WatchModel(WatchPiece.WatchFire),Matrix4x4.TRS(altar,rot,Vector3.one));
                    // A visual relay uses simulation seconds, not frame count.
                    float delay=((span.Section+20-Mathf.Max(0,contact.Section))%20)*.27f;
                    if (martialLaw && WatchTime-onset>=delay)
                    {
                        if(Town?.IsNight==true) WatchFire(altar+Vector3.up*2,1.63f,span.Section,true);
                        else Wreath(altar+Vector3.up*2,2.81f,span.Section,1);
                        BeaconFires++;
                    }
                }
            }
            if (!ring.Timber && finest && ClearStair(span))
                Enqueue(Part(WallPart.Steps,tier),Matrix4x4.TRS(at-P(span.Outside)*5.3f,rot,Vector3.one));
        }

        bool ClearStair(CityStreetWallPlan.Span span)
        {
            if(clearStairs.TryGetValue(span.Centre,out bool clear))return clear;
            var p=span.Centre-span.Outside*2; var q=span.Centre-span.Outside*9.15;
            var access=(Roads??districtOwner?.Roads)?.StreetMaps?.Access(site.Key);
            if(access==null)return false;
            return clearStairs[span.Centre]=!access.Parcels.Blocked(p,q,1.05) && !plan.City.Graph.InPaving(q,1);
        }
    }
}
