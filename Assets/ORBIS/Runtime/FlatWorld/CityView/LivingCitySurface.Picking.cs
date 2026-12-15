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
            internal readonly CityBuilding Building;
            internal LotHit(CityBuilding building,Vector3 at,Quaternion rotation,Vector3 size)
            {
                Building = building;
                inverse = Quaternion.Inverse(rotation);
                box = new Bounds(size.y*.5f*Vector3.up,size);
                anchor = at;
            }
            internal bool Hit(Ray ray,out float depth) =>
                box.IntersectRay(new Ray(inverse*(ray.origin-anchor),inverse*ray.direction),out depth);
        }
        readonly List<LotHit> lotsInFront = new List<LotHit>();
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
