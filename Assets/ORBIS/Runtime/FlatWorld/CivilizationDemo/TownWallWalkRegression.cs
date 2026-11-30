#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownWallWalkRegression
    {
        // Independent vertical ray / triangle test on the actual rendered mesh.
        static void StandingSurface(Vector3[] v,int[] triangles,Vector3 point,string where,bool clearance=true)
        {
            bool supported=false;
            for (int i=0;i<triangles.Length;i+=3)
            {
                var a=v[triangles[i]]; var b=v[triangles[i+1]]-a; var c=v[triangles[i+2]]-a;
                float det=b.x*c.z-b.z*c.x;
                if (Mathf.Abs(det)<1e-7f) continue;
                float x=point.x-a.x,z=point.z-a.z;
                float u=(x*c.z-z*c.x)/det, w=(b.x*z-b.z*x)/det;
                if (u<-.0001f || w<-.0001f || u+w>1.0001f) continue;
                float y=a.y+u*b.y+w*c.y, gap=y-point.y;
                if (det<0 && Mathf.Abs(gap)<.015f) supported=true;
                if (clearance && gap>.08f && gap<1.70f)
                    throw new InvalidOperationException($"Occupied wall route {where} at {point} by y={y:F3}");
            }
            if (!supported) throw new InvalidOperationException($"Missing wall surface {where} at {point}");
        }

        internal static void Geometry(string family,bool village,int tier,bool simple)
        {
            var layout=TownFortifications.For(village);
            for(int side=0;side<TownFortifications.Sides;side++)
            {
                var gate=layout.Sections[TownFortifications.GateSection(side)];
                for(int slot=0;slot<TownWallWalk.SlotsPerSide;slot++)
                {
                    int index=TownWallWalk.PostSection(side,slot);
                    var section=layout.Sections[index];
                    var mesh=TownArchitecture.FortSectionMesh(family,village,side,index%5,simple,tier);
                    var vertices=mesh.vertices; var indices=mesh.triangles;
                    string where=$"{family}/{village}/{tier}/{simple}/side{side}/slot{slot}";
                    Vector3 Local(Vector3 point) {
                        var offset=new Vector2(point.x,point.z)-section.Center;
                        return new Vector3(Vector2.Dot(offset,section.Tangent),point.y,Vector2.Dot(offset,section.Inward));
                    }
                    var post=Local(TownWallWalk.Post(village,side,slot,tier));
                    var lip=Local(TownWallWalk.Lip(village,side,slot));
                    for(int i=0;i<=5;i++) StandingSurface(vertices,indices,Vector3.Lerp(lip,post,i/5f),where);
                    if(slot>=2) continue;
                    var top=Local(TownWallWalk.StairTop(village,side,slot,tier));
                    var low=Local(TownWallWalk.StairFoot(village,side,slot)); low.z=TownWallWalk.StairDepth;
                    for(int i=1;i<=11;i++) StandingSurface(vertices,indices,Vector3.Lerp(low,top,i/11f),where);
                    for(int i=0;i<=4;i++) StandingSurface(vertices,indices,
                        Vector3.Lerp(top,new Vector3(top.x,top.y,TownWallWalk.DeckDepth),i/4f),where);
                }
                if(!TownWallWalk.HasGateBridge(village,0,side)) continue;
                var span=TownArchitecture.FortSectionMesh(family,true,side,2,simple,tier,0);
                var sv=span.vertices; var st=span.triangles;
                float h=TownWallWalk.DeckHeight(true);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var end=new Vector3(sign*TownWallWalk.BridgeEnd,h,TownWallWalk.DeckDepth);
                    var turn=new Vector3(end.x,h,1.26f); var bend=new Vector3(sign*TownWallWalk.BridgeBend,h,TownWallWalk.BridgeDepth);
                    for(int i=0;i<=4;i++)
                    {
                        StandingSurface(sv,st,Vector3.Lerp(end,turn,i/4f),family+" bridge end");
                        StandingSurface(sv,st,Vector3.Lerp(turn,bend,i/4f),family+" bridge turn");
                        StandingSurface(sv,st,Vector3.Lerp(bend,new Vector3(0,h,bend.z),i/4f),family+" bridge");
                    }
                }
            }
        }

        public static void Run()
        {
            var root=new GameObject("Wall stair access checks");
            try
            {
                using var paths=new TownAstarNavigation(root.transform);
                foreach(bool village in new[]{false,true})
                for(byte plan=0;plan<3;plan++)
                foreach(bool established in new[]{false,true})
                {
                    var town=new TownSettlement("墙廊",Vector2.zero,established,village);
                    town.RestoreLayout(established,plan);
                    if(TownWallWalk.TryRoute(town,0,0,out _)) throw new InvalidOperationException("An unfinished wall accepted a guard");
                    paths.BindTown(town);
                    try
                    {
                        foreach(byte gates in new byte[]{0,15})
                        {
                            town.RestoreFortifications(true,TownFortifications.TotalWork,gates);
                            town.RestoreFortificationTiers(2,TownFortifications.TierTwoWork*.42f);
                            paths.BeginResidentFrame(int.MaxValue);
                            if (village && plan==0 && gates==15)
                            {
                                // These four curtains share the alley between the historic granary and the north gate.
                                for (int panel=8;panel<=11;panel++)
                                {
                                    var footing=town.FortificationLayout.BreachPoint(panel,.74f);
                                    if (!paths.TryFindLocal(town,town.WarehouseDoor(0),footing,out _))
                                        throw new InvalidOperationException("Closed gates isolated the inner face of village wall "+panel);
                                }
                            }
                            if (village && plan==2 && gates==15)
                            {
                                var northFurrow=(town.Beds[0].Position+town.Beds[1].Position)*.5f+Vector2.up*.10f;
                                if (!paths.TryFindLocal(town,town.WarehouseDoor(0),northFurrow,out _))
                                    throw new InvalidOperationException("The north field path isolated a breach station");
                            }
                            for(int side=0;side<4;side++)
                            for(int slot=0;slot<4;slot++)
                            {
                                if(!TownWallWalk.TryRoute(town,side,slot,out var route)) throw new InvalidOperationException("Missing finished wall route");
                                var from=route[0];
                                if (!paths.TryFindLocal(town,town.WarehouseDoor(0),new Vector2(from.x,from.z),out _))
                                    throw new InvalidOperationException($"Unreachable wall stair {village}/{plan}/{established}, gates={gates}, side={side}, slot={slot}, foot={from}");
                            }
                        }
                    }
                    finally { paths.UnbindTown(town); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Town wall access PASS | city and village, all historic and current plans, open/shut gates and mixed-tier adjacent sections");
        }
    }
}
#endif
