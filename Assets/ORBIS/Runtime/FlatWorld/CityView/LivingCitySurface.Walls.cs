using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Dictionary<int,Mesh> wallArt = new Dictionary<int,Mesh>();
        List<CityStreetWallPlan> rings;
        CitySiegeMarks marks;
        int taken;
        int closedSides;
        long wallSignature;
        internal int CurtainsDrawn { get; private set; }
        internal int PortalsDrawn { get; private set; }
        internal IReadOnlyList<CityStreetWallPlan> Rings => rings;

        Mesh WallMesh(WallPart part,int tier,bool detail)
        {
            var cache=districtOwner!=null && districtOwner.region==region ? districtOwner.wallArt : wallArt;
            int key=((int)part*8+tier)*2+(detail?1:0);
            if (cache.TryGetValue(key,out var model)) return model;
            BuiltModel();
            return cache[key]=CityStreetRampartArt.Make(part,tier,region,detail);
        }

        Mesh Part(WallPart part,int tier)
        {
            // Rubble and wooden towers/gates have no extra close-up geometry.
            bool changes=part!=WallPart.Rubble && !(tier==1 && part is WallPart.Tower or WallPart.Gate);
            var model=WallMesh(part,tier,finest && changes);
            if (primeDetail && changes)
            {
                WallMesh(part,tier,true);
                if (primeDetail && tier>1 && part==WallPart.Tower) WallMesh(WallPart.Steps,tier,true);
                if (primeDetail && tier>1 && part==WallPart.Gate) WallMesh(WallPart.Standard,tier,true);
            }
            return model;
        }
        int Tier(CityStreetWallPlan ring) => ring.Timber ? 1 :
            ring.Wall.Era>=3 || (Town?.CompletedFortificationTier??0)>=3 ? 3 : 2;
        bool Fallen(CityStreetWallPlan ring) => ring.Rank>=0 && ring.Rank<taken;
        CitySiegeMarks Damage(CityStreetWallPlan ring) => ring.Rank==taken ? marks : null;
        bool SealedByWall(CityPoint a,CityPoint b)
        {
            foreach (var ring in rings)
                if (!Fallen(ring) && ring.Blocks(a,b,closedSides,Damage(ring))) return true;
            return false;
        }
        void DrawWalls(CitySiegeMarks active,float dt)
        {
            rings ??= CityStreetWallPlan.Build(plan.City);
            marks=ReadAssault(active,dt);
            bool changed=wallSignature!=(marks?.Signature??0);
            wallSignature=marks?.Signature??0;
            int count=0;
            foreach (var r in rings) if (r.Rank>=0) count++;
            taken=marks==null ? 0 : Math.Min(marks.FallenWalls,
                marks.Remaining>0 || marks.FallenWalls==0 ? Math.Max(0,count-1) : count);
            CurtainsDrawn=PortalsDrawn=0;
            int previous=closedSides;
            UpdateGates(dt);
            if (previous!=closedSides || changed) { ReleaseRoutes(); ClearTransit(); }
            AlignAssault();
            foreach (var ring in rings)
            {
                int tier=Tier(ring);
                float height=CityStreetRampartArt.Height(tier);
                bool fallen=Fallen(ring);
                var attacks=Damage(ring);
                double watch=0;
                foreach (var span in ring.Spans)
                {
                    watch+=span.Length;
                    if (span.Gate>=0) { watch=0; continue; }
                    bool tower=watch>(ring.Timber?69:84);
                    if (tower) watch=0;
                    var at=P(span.Centre);
                    if(!frame.Visible(at+Vector3.up*(height*.5f),18)) continue;
                    int stage=fallen?3:ring.SpanStage(span,attacks);
                    var part=stage switch { 3=>WallPart.Rubble, 2=>WallPart.Ruined, 1=>WallPart.Chipped, _=>WallPart.Curtain };
                    var rot=Quaternion.LookRotation(P(span.Outside)*-1,Vector3.up);
                    float w=(float)span.Length;
                    Enqueue(Part(part,tier),Matrix4x4.TRS(at,rot,new Vector3(w*.1f,1,1)));
                    CurtainsDrawn++;
                    if (!tower || stage>=2 || w<4.5f || (Engaged && ring==front && contact.Centre.Equals(span.Centre))) continue;
                    bool nearGate=false;
                    foreach (var gate in ring.Portals)
                        if (CityPoint.Distance(gate.Centre,span.Centre)<13) { nearGate=true; break; }
                    if (!nearGate)
                    {
                        Enqueue(Part(WallPart.Tower,tier),Matrix4x4.TRS(at,rot,Vector3.one));
                        if (!ring.Timber && finest)
                            Enqueue(Part(WallPart.Steps,tier),Matrix4x4.TRS(at-P(span.Outside)*5.3f,rot,Vector3.one));
                    }
                }
                foreach (var gate in ring.Portals)
                {
                    var at=P(gate.Centre);
                    if(!frame.Visible(at+Vector3.up*height,20)) continue;
                    var rot=Quaternion.LookRotation(-P(gate.Outside),Vector3.up);
                    bool broken=fallen || ring.GateLost(gate,attacks);
                    float k=(float)gate.Width/(ring.Timber?5.5f:8.4f);
                    Enqueue(Part(broken?WallPart.Rubble:WallPart.Gate,tier),Matrix4x4.TRS(at,rot,new Vector3(k,1,1)));
                    if (broken) continue;
                    PortalsDrawn++;
                    if (finest && !ring.Timber)
                        Enqueue(Part(WallPart.Standard,tier),Matrix4x4.TRS(at+Vector3.up*(height+5.6f),rot,Vector3.one));
                    DrawLeaves(gate,at,rot,tier,k,Opening(gate.Face));
                    DrawWatch(gate,at,rot,tier);
                }
            }
            DrawAssault();
        }

        void DrawLeaves(CityStreetWallPlan.Portal gate,Vector3 at,Quaternion rot,int tier,float scale,float t)
        {
            for (int sign=-1;sign<=1;sign+=2)
            {
                float half=(float)gate.Width*.5f;
                var hinge=at+rot*(Vector3.right*(sign*half));
                var spin=rot*Quaternion.Euler(0,sign*89*t,0);
                var centre=hinge-spin*(Vector3.right*(sign*half*.50f));
                Enqueue(Part(WallPart.Leaf,tier),Matrix4x4.TRS(centre,spin,new Vector3(scale,1,1)));
            }
        }
        void ReleaseWalls()
        {
            foreach (var mesh in wallArt.Values) ReleaseModel(mesh);
            wallArt.Clear();
            ClearAssault();
            wallSignature=0;
            rings=null;
            marks=null;
            CurtainsDrawn=PortalsDrawn=closedSides=0;
            gateInitialised=false;
            lanternCount=WatchDrawn=0;
        }
    }
}
