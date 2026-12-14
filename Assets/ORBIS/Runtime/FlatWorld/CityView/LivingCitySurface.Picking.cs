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
            foreach (var r in residents)
            {
                if (r.Person != who) continue;
                result=r;
                return true;
            }
            result=null;
            return false;
        }

        // Test the projected body segment, accounting for the tilt, then reject people
        // hidden by a nearer roof. A pointer in the UI does not enter this path.
        internal bool PersonAt(Vector2 pixel,out TownCrowdResident result)
        {
            result = null;
            if (!Visible || WalkersDrawn == 0 || !frame.Viewport.Contains(pixel)) return false;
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
            if (HouseAt(pixel,out float roof)!=null && roof < front-.2f)
            {
                result=null;
                return false;
            }
            return true;
        }
    }
}
