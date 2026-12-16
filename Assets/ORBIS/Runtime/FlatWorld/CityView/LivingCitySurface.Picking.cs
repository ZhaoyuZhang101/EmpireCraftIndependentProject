using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Bounds are in the same local coordinate system as the depth pass. There is
        // deliberately no hidden collection of physics objects attached to map tiles.
        readonly struct LotHit
        {
            readonly Quaternion inverse;
            readonly Bounds box;
            readonly Vector3 anchor;
            readonly byte roofFacets;
            internal readonly CityBuilding Building;
            internal LotHit(CityBuilding building,Vector3 at,Quaternion rotation,Vector3 size,byte roofFacets=0)
            {
                Building = building;
                inverse = Quaternion.Inverse(rotation);
                box = new Bounds(size.y*.5f*Vector3.up,size);
                anchor = at;
                this.roofFacets=roofFacets;
            }
            internal bool Hit(Ray ray,out float depth)
            {
                var local=new Ray(inverse*(ray.origin-anchor),inverse*ray.direction);
                if(!box.IntersectRay(local,out depth))return false;
                if(roofFacets==0)return true;
                // Clip the broad hit against the same convex half-ellipse
                // facets as the barrel roof, including non-uniform lot scale.
                var p=local.GetPoint(depth);
                var v=local.direction;
                var e=box.extents;
                var u=new Vector2(p.x/e.x,p.y/(2*e.y));
                var du=new Vector2(v.x/e.x,v.y/(2*e.y));
                float start=0,end=float.PositiveInfinity;
                foreach(var n in roofFacets==4 ? coarseVault : fineVault)
                {
                    float gap=1-Vector2.Dot(n,u),rate=Vector2.Dot(n,du);
                    if(Mathf.Abs(rate)<1e-7f)
                    {
                        if(gap<-.0001f)return false;
                        continue;
                    }
                    if(rate<0)start=Mathf.Max(start,gap/rate);
                    else end=Mathf.Min(end,gap/rate);
                    if(start>end+.0001f)return false;
                }
                p+=v*start;
                if(Mathf.Abs(p.z)>e.z+.0001f || p.y<-.0001f)return false;
                depth+=start;
                return true;
            }

            static readonly Vector2[] coarseVault=Vault(4),fineVault=Vault(8);
            static Vector2[] Vault(int facets)
            {
                var normals=new Vector2[facets];
                float step=Mathf.PI/facets;
                float apothem=Mathf.Cos(.5f*step);
                for(int i=0;i<facets;i++)
                {
                    float a=(i+.5f)*step;
                    normals[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a))/apothem;
                }
                return normals;
            }
        }
        readonly List<LotHit> lotsInFront = new List<LotHit>();

        // A construction lot has open frames, a low plinth and an apron.
        // Only its visible surfaces can obscure a worker. Keep this exceptional
        // geometry out of the ordinary per-house array. Mesh buffers are read
        // only when a pointer actually crosses the bounds of an active site.
        readonly List<(CityBuilding site,Mesh frame,Matrix4x4 inverse)> scaffoldHits=new();
        List<Vector3> frameVertices;
        List<int> frameTriangles;

        void CheckScaffolds(Ray ray,ref CityBuilding nearestSite,ref float nearest)
        {
            foreach(var (building,mesh,inverse) in scaffoldHits)
            {
                var direction=inverse.MultiplyVector(ray.direction);
                float rate=direction.magnitude;
                if(rate<1e-6f)continue;
                var local=new Ray(inverse.MultiplyPoint3x4(ray.origin),direction);
                if(!mesh.bounds.IntersectRay(local,out float start) || start/rate>=nearest)continue;
                mesh.GetVertices(frameVertices??=new List<Vector3>());
                mesh.GetTriangles(frameTriangles??=new List<int>(),0);
                for(int i=0;i<frameTriangles.Count;i+=3)
                {
                    if(!FlatGlobeGeometry.IntersectTriangle(local,frameVertices[frameTriangles[i]],
                        frameVertices[frameTriangles[i+1]],frameVertices[frameTriangles[i+2]],out _,out float d))continue;
                    // Unity normalizes the transformed ray. Compare in street metres.
                    if(d/rate>=nearest)continue;
                    nearest=d/rate;
                    nearestSite=building;
                }
            }
        }

        // LogisticsDepot has a shallow parked van and an open loading apron
        // in front of the hall. A single mesh AABB made that air a solid wall.
        void DepotHits(CityBuilding building,Vector3 anchor,Quaternion rotation,Vector3 scale)
        {
            void Add(float x,float y,float z,float w,float h,float d,byte facets=0)
            {
                var at=anchor+rotation*Vector3.Scale(new Vector3(x,y,z),scale);
                lotsInFront.Add(new LotHit(building,at,rotation,Vector3.Scale(new Vector3(w,h,d),scale),facets));
            }
            Add(0,0,.14f,3.36f,2.05f,2.086f);
            Add(0,2.05f,.14f,3.4f,finest?.542f:.55f,2.12f,finest?(byte)8:(byte)4);
            if(finest)Add(0,1.487f,-1.013f,3.252f,.068f,.277f);
            Add(.68f,0,-1.43f,.9f,.52f,.42f);
            Add(.16f,0,-1.43f,.26f,.4f,.42f);
        }
        internal CityBuilding HouseAt(Vector2 pixel,out float nearest)
        {
            var ray = new Ray(frame.Ground(pixel,1024),frame.Forward);
            CityBuilding item = null;
            nearest = float.MaxValue;
            foreach (var lot in lotsInFront)
            {
                if (lot.Hit(ray,out float d) && d < nearest)
                {
                    nearest = d;
                    item = lot.Building;
                }
            }
            if(scaffoldHits.Count>0)CheckScaffolds(ray,ref item,ref nearest);
            return item;
        }

        internal bool FindResident(TownPersonRef who,out TownCrowdResident result)
        {
            foreach(var hand in fieldHands)
                if(hand?.Person.Drawn==true && hand.Person.Person==who){result=hand.Person;return true;}
            if (RoomResident!=null && RoomResident.Person==who) {result=RoomResident;return true;}
            foreach (var r in residents)
            {
                if (r.Person != who) continue;
                result=r;
                return true;
            }
            result=null;
            return false;
        }

        // Resolve against the same roster and buildings used for rendering and picking.
        internal bool VisitPoint(EmpireCraft.Core.Person person,bool palace,out Vector2 metres)
        {
            metres=default;
            if (palace)
            {
                foreach (var lot in plan.Layout.Lots)
                foreach (var b in lot.Buildings)
                {
                    if (b.Kind!=CityBuildingKind.Palace || b.Construction!=0 || b.Facility?.Construction>0) continue;
                    if (InteriorMode==1)
                    {
                        metres=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
                        return true;
                    }
                    if (OpenRoom!=b) ToggleRoom(b);
                    var hall=roomRotation*(Vector3.forward*hallOffset);
                    metres=new Vector2((float)b.Centre.X+hall.x,(float)b.Centre.Y+hall.z);
                    return true;
                }
                return false;
            }
            if (!FindResident(TownPersonRef.Recorded(person.Id),out var r) || r.Record!=person) return false;
            if (r.Drawn) metres=new Vector2(r.Feet.x,r.Feet.z);
            else if (OpenRoom!=null && (r==RoomResident || r.AtCourt))
                metres=new Vector2((float)OpenRoom.Centre.X,(float)OpenRoom.Centre.Y);
            else if (!Town.IsNight) metres=r.Position;
            else return false;
            return true;
        }

        // Test the projected body segment, accounting for the tilt, then reject people
        // hidden by a nearer roof. A pointer in the UI does not enter this path.
        internal bool PersonAt(Vector2 pixel,out TownCrowdResident result)
        {
            result = null;
            if (!Visible || !frame.Viewport.Contains(pixel)) return false;
            if (RoomResident!=null && RoomResident.Drawn)
            {
                var feet=frame.Screen(RoomResident.Feet);
                var span=frame.Screen(RoomResident.Head)-feet;
                var to=pixel-feet;
                float a=Mathf.Clamp01(Vector2.Dot(to,span)/Mathf.Max(.01f,span.sqrMagnitude));
                if ((to-span*a).magnitude<=Mathf.Max(5,frame.PixelsPerMetre*.4f) && HouseAt(pixel,out _) == OpenRoom)
                {
                    result=RoomResident;
                    return true;
                }
            }
            var grower=PickGrower(pixel);
            if(grower!=null){result=grower.Person;return true;}
            // A quiet square or an open classroom can have no through-traffic
            // at all. These real residents still own a pickable Han pose.
            if(WalkersDrawn==0 && Indoors==0 && InteriorCommuters==0 && PatronsDrawn==0 &&
                LabourersDrawn==0 && Keeper?.Drawn!=true)return false;
            float max = Mathf.Max(5,frame.PixelsPerMetre*.40f);
            float best = max*max;
            float front = float.MaxValue;
            foreach (var r in residents)
            {
                if (!r.Drawn) continue;
                var delta = frame.Screen(r.Head)-frame.Screen(r.Feet);
                var cursor = pixel-frame.Screen(r.Feet);
                float t = Mathf.Clamp01(Vector2.Dot(delta,cursor)/Mathf.Max(.01f,delta.sqrMagnitude));
                float d = (cursor-t*delta).sqrMagnitude;
                if (d>best+.01f) continue;
                var p = Vector3.Lerp(r.Feet,r.Head,t);
                float depth = Vector3.Dot(p-frame.Ground(pixel,1024),frame.Forward);
                if (d>=best && depth>=front) continue;
                front=depth;
                best=d;
                result=r;
            }
            if (result == null) return false;
            var facade=HouseAt(pixel,out float roof);
            if (facade!=null && !(result.AtCourt && facade==OpenRoom) && roof < front-.2f)
            {
                result=null;
                return false;
            }
            return true;
        }
    }
}
