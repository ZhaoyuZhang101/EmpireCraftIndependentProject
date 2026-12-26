using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        const float ShipScale=.85f;
        // A regiment has one tactical position but displays a handful of hulls.
        // Separate their oriented footprints without moving the authoritative
        // target, changing weapon range or consuming simulation random numbers.
        sealed class ShipPlace
        {
            internal Vector2 Centre, Ahead, Beam;
            internal float Width, Length;
            internal bool Placed;
            internal float Extent(Vector2 axis) =>
                Mathf.Abs(Vector2.Dot(axis,Ahead))*Length + Mathf.Abs(Vector2.Dot(axis,Beam))*Width;
        }
        readonly List<ShipPlace> shipPlaces=new(32);
        float lastStationTime=-1;

        static int VisibleEquipment(RtsUnit unit,RegimentVisual group) => unit.IsAlive
            ? Mathf.Clamp(Mathf.CeilToInt(group.Vehicles.Length*unit.HpRatio),1,group.Vehicles.Length) : 0;

        void PrepareFleet()
        {
            if(ocean==null || lastStationTime==Sim.Elapsed)return;
            float dt=Mathf.Max(0,Sim.Elapsed-lastStationTime);
            lastStationTime=Sim.Elapsed;
            shipPlaces.Clear();
            foreach(var unit in Sim.Units)
            {
                if(!unit.IsAlive || unit.Domain!=EeDomain.Sea || !regiments.TryGetValue(unit.UnitId,out var group))continue;
                int count=VisibleEquipment(unit,group);
                var forward=new Vector2(unit.FacingX,unit.FacingZ);
                if(forward.sqrMagnitude<1e-4f)forward=unit.Side==0 ? Vector2.right : Vector2.left;
                forward.Normalize();
                var beam=new Vector2(-forward.y,forward.x);
                for(int i=0;i<count;i++)
                {
                    var station=group.Places[i]??=new ShipPlace();
                    var bounds=group.VehicleFilters[i].sharedMesh.bounds;
                    station.Ahead=forward;
                    station.Beam=beam;
                    station.Length=Mathf.Max(.6f,bounds.extents.z*ShipScale)+.21f;
                    station.Width=Mathf.Max(.45f,bounds.extents.x*ShipScale)+.20f;
                    int file=(i+1)/2;
                    float side=(i%2==1 ? -1:1)*file;
                    float lead=i==0 && count>2 ? .76f : -file*2.15f;
                    var position=new Vector2(unit.X,unit.Z)+beam*(side*2.65f)+forward*lead;
                    station.Centre=station.Placed
                        ? Vector2.MoveTowards(station.Centre,position,dt*(unit.Speed+1.6f)) : position;
                    station.Placed=true;
                    LimitToWater(station);
                    shipPlaces.Add(station);
                }
            }
            // Project hulls back into open water. Packed columns can take more
            // than eight passes during a turn. Exit immediately on a clean pass.
            for(int pass=0;pass<28;pass++)
            {
                bool moved=false;
                for(int a=0;a<shipPlaces.Count;a++)
                for(int b=0;b<a;b++)
                {
                    var left=shipPlaces[a];
                    var right=shipPlaces[b];
                    if(!Overlap(left,right,out var axis,out var depth))continue;
                    float shift=depth+.006f;
                    var correction=axis*(shift*.5f);
                    left.Centre+=correction;
                    right.Centre-=correction;
                    if(Sim.Theater==EeBattleTheater.Littoral)
                    {
                        // When the shore blocks part of a displacement, its
                        // partner can take the missing component out to sea.
                        float missingLeft=LimitToWater(left);
                        float missingRight=LimitToWater(right);
                        if(missingLeft*axis.x>0)right.Centre-=axis*(missingLeft*axis.x);
                        if(missingRight*axis.x<0)left.Centre-=axis*(missingRight*axis.x);
                    }
                    moved=true;
                }
                if(!moved)break;
            }
        }

        float LimitToWater(ShipPlace place)
        {
            if(Sim.Theater!=EeBattleTheater.Littoral)return 0;
            float desired=place.Centre.x;
            float shore=Mathf.Max(2.61f,place.Extent(Vector2.right)+.58f);
            place.Centre.x=Sim.SeaOnWestSide ? Mathf.Min(place.Centre.x,Sim.ShorelineX-shore)
                : Mathf.Max(place.Centre.x,Sim.ShorelineX+shore);
            return desired-place.Centre.x;
        }

        static bool Overlap(ShipPlace a,ShipPlace b,out Vector2 axis,out float depth)
        {
            axis=default;
            depth=float.MaxValue;
            var delta=a.Centre-b.Centre;
            float max=a.Width+b.Width+a.Length+b.Length;
            if(delta.sqrMagnitude>max*max)return false;
            for(int j=0;j<4;j++)
            {
                var normal=j switch {0=>a.Beam,1=>b.Beam,2=>a.Ahead,_=>b.Ahead};
                float along=Vector2.Dot(normal,delta);
                float overlap=a.Extent(normal)+b.Extent(normal)-Mathf.Abs(along);
                if(overlap<=0)return false;
                if(overlap<depth)
                {
                    depth=overlap;
                    axis=along<0 ? -normal : normal;
                }
            }
            return true;
        }
    }
}
