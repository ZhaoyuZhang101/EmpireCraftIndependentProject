using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal CityStreetJoin StreetJoin { get; private set; }
        // Only an existing, surveyed village project can publish a walk
        // longer than the free aprons between adjoining city blocks.
        internal const double ApronLimit=94, CollectorLimit=175;
        internal bool PaidVillageStreet;
        // A short neighbourhood walk borrows the adjacent public kerbs.
        // Never promote it to a wider arterial when both ends face ring roads.
        internal double NeighbourRadius;
        Row[] approachRows;
        Vector4 approachShape;
        int checkedStreets=-1, checkedTerrain, checkedTiles;
        bool checkedShared;
        CityStreetAccess checkedLeft,checkedRight;

        static readonly int MarketInkId=Shader.PropertyToID("_MarketInk");
        static readonly int MarketClassId=Shader.PropertyToID("_MarketClass");
        static readonly int MarketFillId=Shader.PropertyToID("_MarketFill");
        static readonly int MarketRimId=Shader.PropertyToID("_MarketRim");
        static readonly int StreetEndsId=Shader.PropertyToID("_CityStreetEnds");
        Vector4 previousStreetEnds;
        CityStreetAccess inkLeft,inkRight;
        float collectorRadius;
        internal static double TilesPerRoadMetre(WorldData map)=>map.NaturalProvinces!=null
            ? EmpireCraft.Core.DistrictFootprint.TilesPerMetre : EmpireCraft.Core.SettlementGround.MetreInTiles;

        // The surveyed end widths can be narrower than the middle, even
        // before both street sheets arrive. A mitred row or an enlarged map
        // symbol would overstate the room available to an actual vehicle.
        float sectionRadius;
        internal float TrafficRadius
        {
            get
            {
                if(sectionRadius>0)return sectionRadius;
                if(!material)return 0;
                var shape=material.GetVector(ShapeId);
                return sectionRadius=(float)(tileAngle*Math.Min(shape.w,Math.Min(shape.y,shape.z)));
            }
        }
        internal float CollectorTrafficRadius
        {
            get
            {
                if(world.NaturalProvinces==null)return collectorRadius>0?collectorRadius:(float)(tileAngle*.022);
                float middle=collectorRadius>0?collectorRadius:(float)(tileAngle*TilesPerRoadMetre(world)*1.92);
                return Math.Min(middle,TrafficRadius);
            }
        }

        // The camera can see more settlements than the street cache holds.
        // Fade each dry approach into the sheet actually drawn at that end.
        // This also runs on a cached survey while a neighbour's mesh uploads.
        internal void BindStreetEnds(CityMapLayer maps,TownSite a,TownSite b,
            CityStreetAccess left,CityStreetAccess right)
        {
            if(!HasPath)return;
            var ends=Vector4.zero;
            if(maps!=null && mapClass is (StreetClass.Lane or StreetClass.Street or StreetClass.Trunk or StreetClass.Arterial) &&
                Style is not (SurfaceStyle.Expressway or SurfaceStyle.Railway or SurfaceStyle.LightRail) &&
                WorksiteScale<=0 && builtProgress>=.99999f)
            {
                float firstFade=maps.StreetFade(a.Key,left),lastFade=maps.StreetFade(b.Key,right);
                if(firstFade>=0 || lastFade>=0)
                    ends=new Vector4(firstFade,lastFade,(float)(Math.Min(length,20*Math.Min(a.Scale,b.Scale))/tileAngle),0);
            }
            if(previousStreetEnds.Equals(ends))return;
            previousStreetEnds=ends;
            material.SetVector(StreetEndsId,ends);
        }

        // Print the actual frontage on the village sheet and let the shorter
        // lane blend into the regional collector. These are cartographic
        // widths only. They cannot move a freight stop or widen a clearance.
        void SurveyMarketInk(TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right)
        {
            if(inkLeft==left && inkRight==right)return;
            inkLeft=left;inkRight=right;
            collectorRadius=0;
            if(left==null || right==null || !left.Mouth(a,first,out var l,out var x) ||
                !right.Mouth(b,At(1),out var r,out var y))
            {
                material.SetVector(MarketInkId,Vector4.zero);
                material.SetVector(MarketClassId,Vector4.zero);
                return;
            }
            // Mouth returns the paved half width including a 0.18 m curb.
            // The street atlas measures its ink from the carriageway.
            double start=CityStreetInk.Radius(l,left.Era>=2?x-.18:x)*a.Scale;
            double finish=CityStreetInk.Radius(r,right.Era>=2?y-.18:y)*b.Scale;
            double unit=Math.Min(a.Scale,b.Scale);
            double middle=Math.Min(1.92*unit,Math.Min(x*a.Scale,y*b.Scale));
            double taper=Math.Min(length*.43,Math.Max(16*unit,Math.Min(29*unit,length*.28)));
            material.SetVector(MarketInkId,new Vector4((float)(start/tileAngle),(float)(finish/tileAngle),
                (float)(middle/tileAngle),(float)(taper/tileAngle)));
            float begin=l>=StreetClass.Arterial?1:0,end=r>=StreetClass.Arterial?1:0;
            // Sign identifies the actual village lane. Other roads retain
            // their existing regional stroke at either end of the survey.
            float lane=l==StreetClass.Lane && left.VillageLaneEnd(a,first,out _)?-1:
                r==StreetClass.Lane && right.VillageLaneEnd(b,At(1),out _)?1:0;
            material.SetVector(MarketClassId,new Vector4(begin,end,.72f*Math.Max(begin,end),lane));
            Vector4 Colour(bool rim)
            {
                var c=CityStreetInk.Colour(StreetClass.Arterial,rim);
                return new Vector4(c.r/255f,c.g/255f,c.b/255f,1);
            }
            material.SetVector(MarketFillId,Colour(false));
            material.SetVector(MarketRimId,Colour(true));
            collectorRadius=(float)Math.Min(Math.Min(start,finish),middle);
        }

        // Keep the approved centreline, length, build progress and cargo stationing.
        // Only the cross section is resurveyed. A failed widening falls back to
        // the original surveyed strip, including its bridge and construction masks.
        internal void SurveyStreet(CityMapLayer maps, TownSite a, TownSite b,
            CityStreetAccess left, CityStreetAccess right, bool open,
            List<(TownSite site,CityStreetAccess access)> nearby,LivingCitySurface view=null)
        {
            // A new approach can be drawn for many frames before either map
            // is published. Keep the normal reset path for a withdrawn map.
            if(left==null && right==null && inkLeft==null && inkRight==null && checkedLeft==null &&
                FarmMouth==null && StreetJoin==null && previousStreetEnds.Equals(Vector4.zero))return;
            SurveyStreetEnds(maps,a,b,left,right,open,nearby,view);
        }

        void SurveyStreetEnds(CityMapLayer maps,TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right,
            bool open,List<(TownSite site,CityStreetAccess access)> nearby,LivingCitySurface view)
        {
            BindStreetEnds(maps,a,b,left,right);
            bool branch=a.Village!=b.Village && a.City!=null && mapClass==StreetClass.Street &&
                (a.City==b.City || NeighbourRadius>0 && a.City.Realm!=null && a.City.Realm==b.City?.Realm);
            if(branch && rowCentres!=null)SurveyMarketInk(a,b,left,right);
            if(FarmMouth!=null)
            {
                StreetJoin=open && IsPrinted && builtProgress>=.99999f &&
                    left==FarmMouth.Left && right==FarmMouth.Right ? FarmMouth : null;
                return;
            }
            double unit=Math.Min(a.Scale,b.Scale);
            bool localMarket=branch && left?.RoadEra>=4 && right?.RoadEra>=4;
            bool village=branch && a.City==b.City && NeighbourRadius<=0 && empireTiles==null &&
                (a.Village && left?.OpenVillage==true && right?.StoneGates==true ||
                 b.Village && right?.OpenVillage==true && left?.StoneGates==true);
            if(!open || !HasPath || !IsPrinted || builtProgress<.99999f || maps==null ||
                left==null || right==null || !localMarket && !village && (left.Era<2 || right.Era<2) ||
                unit<=0 || length>unit*(PaidVillageStreet?CollectorLimit:ApronLimit) || length<unit*.4)
            {
                if(checkedLeft!=null)
                {
                    checkedLeft=checkedRight=null;
                    RestoreApproach();
                }
                return;
            }
            bool stone=!localMarket && (left.Era<4 || right.Era<4);
            IReadOnlyList<CityStreetWallPlan> wallsA=null,wallsB=null;
            if(stone)
            {
                if((left.StoneGates && right.StoneGates || village) && view?.Visible==true &&
                    maps.Access(a.Key)==left && maps.Access(b.Key)==right)
                {
                    if(left.StoneGates)wallsA=view.StreetWalls(a.Key,maps.StreetPlan(a.Key));
                    if(right.StoneGates)wallsB=view.StreetWalls(b.Key,maps.StreetPlan(b.Key));
                }
                if((wallsA==null && !(village && left.OpenVillage)) ||
                    (wallsB==null && !(village && right.OpenVillage)))
                {
                    if(checkedLeft!=null){checkedLeft=checkedRight=null;RestoreApproach();}
                    return;
                }
            }
            bool shared=sharedSpansHidden!=null && Array.IndexOf(sharedSpansHidden,true)>=0;
            if(checkedLeft==left && checkedRight==right && checkedShared==shared &&
                checkedStreets==maps.StreetRevision && checkedTerrain==world.EffectiveTerrainRevision &&
                checkedTiles==world.TileRevision && groundSurvey==world.GeographicSurface && groundFacts==world.Facts)return;
            checkedStreets=maps.StreetRevision;
            checkedTerrain=world.EffectiveTerrainRevision; checkedTiles=world.TileRevision;
            checkedLeft=left;checkedRight=right;checkedShared=shared;
            bool Mouth(CityStreetAccess map,TownSite site,PlanetLocation p,out StreetClass kind,out double half) =>
                !stone ? map.Mouth(site,p,out kind,out half) :
                village && map.OpenVillage ? map.VillageMouth(site,p,out kind,out half) :
                map.StoneMouth(site,p,out kind,out half);
            if(shared || !Mouth(left,a,first,out var l,out var x) || !Mouth(right,b,At(1),out var r,out var y))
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
            if(NeighbourRadius>0)wanted=Math.Min(wanted,NeighbourRadius);
            // Recheck each side and the *rounded* strip. No water shortcut
            // through a paid bridge cell and no new third-town facade cuts.
            double minimum=Math.Min(wanted,1.7*unit);
            var kind=NeighbourRadius>0?StreetClass.Lane:(StreetClass)Math.Min((int)l,(int)r);
            for(double width=wanted;;width=Math.Max(minimum,width*.84))
            {
                double halfTiles=width/tileAngle;
                var candidate=BuildRows(legs,tileAngle,halfTiles,halfTiles,halfTiles);
                if(candidate.Length==rows.Length && DryStreet(candidate,nearby) &&
                    (!stone || (wallsA==null || ThroughGates(candidate,wallsA,a,true)) &&
                               (wallsB==null || ThroughGates(candidate,wallsB,b,false))))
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
                    StreetJoin=new CityStreetJoin(a,b,left,right,kind,width,survey,firstB,lastB,neighbourhood:NeighbourRadius>0);
                    SetSection(candidate,new Vector4(approachShape.x,radius,radius,radius));
                    return;
                }
                if(width<=minimum)break;
            }
            RestoreApproach();
        }

        // Both edges and the centre must pass through the actual portal.
        // Gate leaves remain in charge of traffic and can close over the paving.
        static bool ThroughGates(Row[] section,IReadOnlyList<CityStreetWallPlan> walls,TownSite site,bool start)
        {
            if(walls.Count==0 || section.Length<2)return false;
            bool Clear(CityPoint u,CityPoint v)
            {
                for(int i=0;i<walls.Count;i++)
                    if(walls[i].Blocks(u,v,0,null))return false;
                return true;
            }

            // A road can end just outside a wall without intersecting it.
            // Project both shoulders onto the real door plane and require an
            // outward departure. Test through the threshold on its inside too.
            int index=start?0:section.Length-1;
            var mouth=section[index];
            var centre=Local(site,mouth.Center);
            var outward=(Local(site,section[index+(start?1:-1)].Center)-centre).Normalized;
            bool fits=false;
            for(int i=0;i<walls.Count && !fits;i++)
            {
                var ring=walls[i];
                if(ring.Rank!=0)continue;
                foreach(var portal in ring.Portals)
                {
                    double dot=CityPoint.Dot(outward,portal.Outside);
                    if(dot<.95 || CityPoint.Distance(centre,portal.Centre)>1.35)continue;
                    bool Inside(CityPoint p)
                    {
                        double along=CityPoint.Dot(portal.Centre-p,portal.Outside)/dot;
                        var at=p+outward*along;
                        return Math.Abs(CityPoint.Dot(at-portal.Centre,portal.Along))<portal.Width*.5 &&
                            Clear(at-outward*1.5,at+outward*1.5);
                    }
                    fits=Inside(centre) && Inside(Local(site,mouth.LeftEdge)) && Inside(Local(site,mouth.RightEdge));
                    if(fits)break;
                }
            }
            if(!fits)return false;
            var middle=Local(site,section[0].Center);
            var left=Local(site,section[0].LeftEdge);
            var right=Local(site,section[0].RightEdge);
            for(int i=1;i<section.Length;i++)
            {
                var row=section[i];
                var c=Local(site,row.Center);
                var l=Local(site,row.LeftEdge);
                var r=Local(site,row.RightEdge);
                if(!Clear(middle,c) || !Clear(left,l) || !Clear(right,r) || !Clear(l,r))return false;
                middle=c; left=l; right=r;
            }
            return true;
        }

        void SetSection(Row[] section,Vector4 shape)
        {
            // Withdraw the old footprint before advertising the new one.
            SetRoadSymbolCoverage(false);
            Array.Copy(section,rows,rows.Length);
            material.SetVector(ShapeId,shape);
            sectionRadius=0;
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
