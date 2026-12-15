using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal CityStreetJoin StreetJoin { get; private set; }
        Row[] approachRows;
        Vector4 approachShape;
        int checkedStreets=-1, checkedTerrain, checkedTiles;
        bool checkedShared;
        CityStreetAccess checkedLeft,checkedRight;

        // Keep the approved centreline, length, build progress and cargo stationing.
        // Only the cross section is resurveyed. A failed widening falls back to
        // the original surveyed strip, including its bridge and construction masks.
        internal void SurveyStreet(CityMapLayer maps, TownSite a, TownSite b,
            CityStreetAccess left, CityStreetAccess right, bool open,
            List<(TownSite site,CityStreetAccess access)> nearby)
        {
            double unit=Math.Min(a.Scale,b.Scale);
            if(!open || !HasPath || !IsPrinted || builtProgress<.99999f || maps==null ||
                left==null || right==null || left.Era<4 || right.Era<4 ||
                unit<=0 || length>unit*94 || length<unit*.4)
            {
                if(checkedLeft!=null)
                {
                    checkedLeft=checkedRight=null;
                    RestoreApproach();
                }
                return;
            }
            bool shared=sharedSpansHidden!=null && Array.IndexOf(sharedSpansHidden,true)>=0;
            if(checkedLeft==left && checkedRight==right && checkedShared==shared &&
                checkedStreets==maps.StreetRevision && checkedTerrain==world.EffectiveTerrainRevision &&
                checkedTiles==world.TileRevision && groundSurvey==world.GeographicSurface && groundFacts==world.Facts)return;
            checkedStreets=maps.StreetRevision;
            checkedTerrain=world.EffectiveTerrainRevision; checkedTiles=world.TileRevision;
            checkedLeft=left;checkedRight=right;checkedShared=shared;
            if(shared || !left.Mouth(a,first,out var l,out var x) || !right.Mouth(b,At(1),out var r,out var y))
            { RestoreApproach(); return; }

            var firstB=Local(b,first);
            var lastB=Local(b,At(1));
            if(CityPoint.Distance(firstB,lastB)<.35 ||
               CityPoint.Distance(Local(a,first),Local(a,At(1)))<.35)
            { RestoreApproach();return; }

            nearby.Clear();
            nearby.Add((a,left));nearby.Add((b,right));
            maps.Surroundings(At(.5f),length*.5+tileAngle,nearby);
            double wanted=Math.Min(x*a.Scale,y*b.Scale);
            // Recheck each side and the *rounded* strip. No water shortcut
            // through a paid bridge cell and no new third-town facade cuts.
            double minimum=Math.Min(wanted,1.7*unit);
            var kind=(StreetClass)Math.Min((int)l,(int)r);
            for(double width=wanted;;width=Math.Max(minimum,width*.84))
            {
                double halfTiles=width/tileAngle;
                var candidate=BuildRows(legs,tileAngle,halfTiles,halfTiles,halfTiles);
                if(candidate.Length==rows.Length && DryStreet(candidate,nearby))
                {
                    if(StreetJoin!=null && StreetJoin.Left==left && StreetJoin.Right==right &&
                        Math.Abs(StreetJoin.HalfA*a.Scale-width)<1e-10)return;
                    var survey=SimplifiedArc(a,candidate);
                    if(survey.Length<2)break;
                    if(approachRows==null)
                    {
                        approachRows=(Row[])rows.Clone();
                        approachShape=material.GetVector(ShapeId);
                    }
                    float radius=(float)halfTiles;
                    StreetJoin=new CityStreetJoin(a,b,left,right,kind,width,survey,firstB,lastB);
                    SetSection(candidate,new Vector4(approachShape.x,radius,radius,radius));
                    return;
                }
                if(width<=minimum)break;
            }
            RestoreApproach();
        }

        void SetSection(Row[] section,Vector4 shape)
        {
            // Withdraw the old footprint before advertising the new one.
            SetRoadSymbolCoverage(false);
            Array.Copy(section,rows,rows.Length);
            material.SetVector(ShapeId,shape);
            sampledLand=false;
            projectedChart=null;
        }

        void RestoreApproach()
        {
            if(StreetJoin==null)return;
            SetSection(approachRows,approachShape);
            StreetJoin=null;
            approachRows=null;
        }

        bool DryStreet(Row[] section,List<(TownSite site,CityStreetAccess access)> neighbours)
        {
            foreach(var (site,access) in neighbours)
                if(CrossesParcels(section,site,access))return false;

            bool Dry(PlanetLocation p)=>GroundAt(p,-1,true,out bool wet) && !wet;
            for(int i=1;i<section.Length;i++)
            {
                var a=section[i-1]; var b=section[i];
                var mid=new Leg(a.Center,b.Center,0);
                var l=new Leg(a.LeftEdge,b.LeftEdge,0);
                var r=new Leg(a.RightEdge,b.RightEdge,0);
                int steps=Math.Max(1,(int)Math.Ceiling(Math.Max(mid.Angle,Math.Max(l.Angle,r.Angle))/(tileAngle*GroundProbeStep)));
                for(int j=i==1?0:1;j<=steps;j++)
                {
                    double t=(double)j/steps;
                    if(!Dry(mid.At(t)) || !Dry(l.At(t)) || !Dry(r.At(t)))return false;
                }
            }
            return true;
        }

        static CityPoint Local(TownSite site,PlanetLocation p)
        {
            var q=site.LocalMetres(p);
            return new CityPoint(q.x,q.y);
        }

        // Smooth route rows can be millimetres apart. Keep their actual bends
        // within four centimetres while avoiding coincident capsule caps.
        static CityPoint[] SimplifiedArc(TownSite site,Row[] section)
        {
            var points=new CityPoint[section.Length];
            for(int i=0;i<points.Length;i++)points[i]=Local(site,section[i].Center);
            var path=new List<CityPoint>(10){points[0]};
            void Add(int lo,int hi)
            {
                int split=-1;
                double error=.04;
                for(int i=lo+1;i<hi;i++)
                {
                    double d=CityGeometry.SegmentDistance(points[i],points[lo],points[hi],out _);
                    if(d<=error)continue;
                    error=d;split=i;
                }
                if(split<0)path.Add(points[hi]);
                else { Add(lo,split); Add(split,hi); }
            }
            Add(0,points.Length-1);
            return path.ToArray();
        }
    }
}
