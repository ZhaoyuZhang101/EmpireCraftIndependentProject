using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly FlatTreePresenter trees;
        internal bool StreetsOpaque => fade >= .9999f;

        // Use the exact survey origin and up-axis of buildings. A terrain
        // normal on a steep riverbank must not tip a tree through a facade.
        internal Vector3 TreeRoot(PlanetLocation location)
        {
            var xy=site.LocalMetres(location)/CityViewTerrain.TownMetresPerCityMetre;
            return new Vector3(xy.x,.035f,xy.y);
        }

        internal bool CanRoot(PlanetLocation location,Vector3 position,float radius,float height)
        {
            if (Occupied(position,radius)) return false;
            var point=new Vector2(position.x,position.z);
            if (InFold(point,radius) || rail?.TreeConflict(point,height)==true) return false;
            foreach (var bed in plots)
                if(bed!=null && bed.Located && (point-bed.Middle).sqrMagnitude<(radius+bed.Radius)*(radius+bed.Radius)) return false;
            foreach(var n in adjoining)
                if (n.drawing && n.Occupied(n.TreeRoot(location),radius*frame.PixelsPerMetre/n.frame.PixelsPerMetre))
                    return false;
            return true;
        }

        // Ground plans stay immutable while the wheel changes. Retain the
        // street/parcel answer for a trunk at the same physical radius, even
        // when another district enters the camera. Farms and trains are
        // tested outside this table and never inherit stale plot clearance.
        readonly Dictionary<(float,float,float),bool> occupiedGround=new();
        bool Occupied(Vector3 position,float radius)
        {
            if(rail?.InStation(new Vector2(position.x,position.z),radius)==true)return true;
            var key=(position.x,position.z,radius);
            if(occupiedGround.TryGetValue(key,out bool occupied))return occupied;
            occupied=SurveyGround(position,radius);
            if(occupiedGround.Count>=8192)occupiedGround.Clear();
            occupiedGround.Add(key,occupied);
            return occupied;
        }

        bool SurveyGround(Vector3 position,float radius)
        {
            var at=new CityPoint(position.x,position.z);
            if (plan.City.Graph.InPaving(at,radius)) return true;
            foreach (var wall in plan.City.Walls)
            {
                if (wall.Demolished || wall.Outline==null) continue;
                var loop=wall.Outline;
                for(int i=0;i<loop.Count;i++)
                    if (CityGeometry.SegmentDistance(at,loop[i],loop[(i+1)%loop.Count],out _) <
                        CityLayout.WallClearance(wall)+radius) return true;
            }
            int cx=Block(position.x),cy=Block(position.z);
            for (int j=cy-1;j<=cy+1;j++)
            for (int i=cx-1;i<=cx+1;i++)
            {
                if (!blocks.TryGetValue(new Vector2Int(i,j),out var buildings)) continue;
                foreach (var b in buildings)
                {
                    var delta=at-b.Centre;
                    if (Math.Abs(CityPoint.Dot(delta,b.Axis)) < b.Width*.5+radius &&
                        Math.Abs(CityPoint.Cross(delta,b.Axis)) < b.Depth*.5+radius) return true;
                }
            }
            return false;
        }
    }
}
