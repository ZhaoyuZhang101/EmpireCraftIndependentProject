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

        internal bool StoneObstructed(PlanetLocation location,float radius)
        {
            var root=TreeRoot(location);
            if(!CanRoot(location,root,radius,0))return true;
            if(Town?.Cropland!=null)
                foreach(var plot in Town.Cropland.Plots)
                    if(plot.Cleared && plot.Contains(new CityPoint(root.x,root.z),radius))return true;
            return false;
        }

        internal bool CanRoot(PlanetLocation location,Vector3 position,float radius,float height)
        {
            if (WatchGround(new CityPoint(position.x,position.z),radius)) return false;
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

        // Signal heads and name boards occupy more than their posts. Keep
        // their clearance in city metres, shared by real and courtyard trees.
        // Street views tilt from overhead to 45 degrees along this bearing.
        static readonly Vector2 SightAhead=new(-.3746066f,.92718385f);
        static readonly Vector2 SightAcross=new(.92718385f,.3746066f);
        readonly struct TreeSight
        {
            internal readonly Vector2 At,Along;
            internal readonly float Half,Low,Approach,Across,Depth;

            internal TreeSight(Vector2 at,Vector2 along,float half,float low,float approach=0)
            {
                At=at; Along=along; Half=half; Low=low; Approach=approach;
                float x=Mathf.Abs(Vector2.Dot(along,SightAcross)),y=Mathf.Abs(Vector2.Dot(along,SightAhead));
                Across=half*x+.34f*y+.12f;
                Depth=half*y+.34f*x+.12f;
            }
        }
        const float SightCell=32;
        Dictionary<(int,int),List<TreeSight>> treeSights;
        CityStreetSignals treeSignals;
        int treeSigns,treeSightRevision;

        internal int RefreshTreeSights()
        {
            if(treeSignals==StreetSignals && treeSigns==SignRevision)return treeSightRevision;
            treeSignals=StreetSignals;
            treeSigns=SignRevision;
            treeSights?.Clear();
            void Add(TreeSight item)
            {
                treeSights??=new();
                var cell=(Mathf.FloorToInt(item.At.x/SightCell),Mathf.FloorToInt(item.At.y/SightCell));
                if(!treeSights.TryGetValue(cell,out var list))treeSights[cell]=list=new();
                list.Add(item);
            }
            if(treeSignals!=null)
                for(int i=0;i<treeSignals.Arms.Count;i++)
                {
                    var a=treeSignals.Arms[i];
                    Add(new TreeSight(a.Pole-a.Right*SignalArt.Reach,a.Right,.84f,SignalArt.Height-.37f,5f));
                    if(!a.HasCrossing)continue;
                    Add(new TreeSight(a.Pole-a.Right*.22f,a.Inbound,.25f,1.82f,-1));
                    Add(new TreeSight(a.OppositePole+a.Right*.22f,a.Inbound,.25f,1.82f,-1));
                }
            foreach(var sign in roadSigns)
                Add(new TreeSight(new Vector2((float)sign.Point.X,(float)sign.Point.Y),
                    new Vector2((float)sign.Along.X,(float)sign.Along.Y),
                    .5f*CityStreetSignArt.Width(sign.Kind,sign.Text),1.79f));
            return ++treeSightRevision;
        }

        // Convert the nearest boundary of each protected rectangle to the
        // same three local half-planes as the eaves. Keep the fourth and
        // further constraints as the existing conservative radial limit.
        internal bool FitStreetSight(Vector3 root,float height,float reach,float yaw,ref Vector4 a,ref Vector4 b)
        {
            if(treeSights==null || treeSights.Count==0)return false;
            float top=root.y+height*1.22f, span=reach+top+5.5f;
            bool changed=false;
            Vector2 p=new(root.x,root.z);
            Vector2 first=new(a.x,a.y),second=new(a.z,a.w),third=new(b.x,b.y);
            float extra=b.z*b.z;
            void Include(Vector2 offset)
            {
                float d2=offset.sqrMagnitude;
                // The trunk is a fixed resource. A plane through it cannot
                // separate the crown from a coincident ground projection.
                if(d2<.0001f || d2>=reach*reach)return;
                var local=new CityPoint(offset.x,offset.y).Rotate(yaw)*(height/d2);
                var q=new Vector2((float)local.X,(float)local.Y);
                if(q.sqrMagnitude>first.sqrMagnitude)(first,q)=(q,first);
                if(q.sqrMagnitude>second.sqrMagnitude)(second,q)=(q,second);
                if(q.sqrMagnitude>third.sqrMagnitude)(third,q)=(q,third);
                extra=Mathf.Max(extra,q.sqrMagnitude);
                changed=true;
            }
            for(int y=Mathf.FloorToInt((p.y-span)/SightCell);y<=Mathf.FloorToInt((p.y+span)/SightCell);y++)
            for(int x=Mathf.FloorToInt((p.x-span)/SightCell);x<=Mathf.FloorToInt((p.x+span)/SightCell);x++)
            {
                if(!treeSights.TryGetValue((x,y),out var cells))continue;
                foreach(var s in cells)
                {
                    var delta=p-s.At;
                    if(top<s.Low || delta.sqrMagnitude>span*span)continue;
                    // Union of the head's overhead and oblique projections.
                    // Only a tip above the bottom of the head can hide it.
                    float u=Vector2.Dot(delta,SightAcross),v=Vector2.Dot(delta,SightAhead);
                    // Opposite pedestrian repeaters stand below a mature
                    // crown. Reserve their bodies without projecting a second
                    // car-height sightline through the far side of the tree.
                    float lift=s.Approach<0 ? 0 : top-s.Low;
                    var view=SightAcross*(Mathf.Clamp(u,-s.Across,s.Across)-u)+
                        SightAhead*(Mathf.Clamp(v,-lift-s.Depth,s.Depth)-v);
                    Include(view);
                    if(s.Approach<=0)continue;
                    // Vehicles approach along the perpendicular to the bar.
                    var inbound=new Vector2(-s.Along.y,s.Along.x);
                    u=Vector2.Dot(delta,s.Along);v=Vector2.Dot(delta,inbound);
                    var lane=s.Along*(Mathf.Clamp(u,-s.Half,s.Half)-u)+
                        inbound*(Mathf.Clamp(v,-s.Approach,.34f)-v);
                    Include(lane);
                }
            }
            if(!changed)return false;
            a=new Vector4(first.x,first.y,second.x,second.y);
            b=new Vector4(third.x,third.y,Mathf.Sqrt(extra),1);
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
            if(plan.Layout.HeritageObstructs(at,radius) || plan.Layout.InCourtyard(at,radius))return true;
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
