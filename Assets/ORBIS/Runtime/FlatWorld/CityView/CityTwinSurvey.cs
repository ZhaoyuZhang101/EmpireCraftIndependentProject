using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityTwinSurvey
    {
        // Old campaigns can contain two tribal seats less than a street apart.
        // A hamlet, another realm and a pair separated by a river keep their
        // independent defensive lines. A later expansion replaces both fences.
        internal static void Bind(CitySite city,TownSite site,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            if(all==null || town==null || site?.City?.Realm==null || site.Village ||
                site.Scale<=0 || CityViewBuilder.EraOf(site)>1 || site.City.PioneerMotherRealmId>=0)return;
            double max=2*Math.Sqrt(CityGrowth.TargetArea(0,600)/Math.PI)+65;
            List<CityTwinJoin> joins=null;
            foreach(var other in all)
            {
                if(other==null || other.Key==site.Key || other.Village || other.Scale<=0 ||
                    other.City?.Realm!=site.City.Realm || other.City.PioneerMotherRealmId>=0)continue;
                double distance=site.LocalMetres(other.Location).magnitude;
                if(!(distance>=120 && distance<=max && CityViewBuilder.EraOf(other)<=1))continue;
                var seam=Survey(site,other,town,all);
                if(seam==null)continue;
                seam.Hamlets=VillageCharts(site,other,town,all);
                (joins??=new List<CityTwinJoin>()).Add(seam);
            }
            if(joins==null)return;
            joins.Sort((a,b)=>a.OtherKey.CompareTo(b.OtherKey));
            city.Twins=joins.ToArray();
        }

        static bool InsideJoint(TownSite first,TownSite third,Vector2 q) =>
            third.Village && third.Rural!=null && third.RuralStage>=0 && third.RuralStage<=2 &&
            first.City?.Realm!=null && third.City?.Realm==first.City.Realm &&
            Math.Abs(q.x)<51 && Math.Abs(q.y)>29 && Math.Abs(q.y)<118;

        static CityVillageChart[] VillageCharts(TownSite site,TownSite other,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            var first=site.Key<other.Key?site:other;
            var second=first==site?other:site;
            var axis=first.LocalMetres(second.Location);
            var normal=axis.normalized;var along=new Vector2(-normal.y,normal.x);
            List<CityVillageChart> charts=null;
            foreach(var third in all)
            {
                if(third==null || !third.Village || third.Scale<=0)continue;
                var d=first.LocalMetres(third.Location)-axis*.5f;
                if(!InsideJoint(first,third,new Vector2(Vector2.Dot(d,normal),Vector2.Dot(d,along))))continue;
                CityPoint Project(Vector2 p)
                {
                    var v=site.LocalMetres(third.Offset(p));
                    return new CityPoint(v.x,v.y);
                }
                var centre=Project(Vector2.zero);
                var east=(Project(new Vector2(48,0))-Project(new Vector2(-48,0)))*(1.0/96);
                var north=(Project(new Vector2(0,48))-Project(new Vector2(0,-48)))*(1.0/96);
                // Use the same census as CityMapLayer.Start. Rural plots are
                // assigned per household, not at the larger town growth steps.
                int population=Math.Max(0,third.Population);
                (charts??=new List<CityVillageChart>()).Add(new CityVillageChart(VillageSite(third,town,all),centre,east,north,population));
            }
            return charts?.ToArray()??Array.Empty<CityVillageChart>();
        }

        internal static CityTwinJoin Survey(TownSite site,TownSite other,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            // Both observers do their geometry in the same tangent plane.
            // Transport the actual three survey points back to each chart,
            // instead of guessing a compass bearing in the partner's plane.
            bool owner=site.Key<other.Key;
            var first=owner?site:other;var second=owner?other:site;
            var axis=first.LocalMetres(second.Location);
            var normal=axis.normalized;
            var along=new Vector2(-normal.y,normal.x);
            var mid=axis*.5f;
            var neighbours=new List<(Vector2 p,float radius)>();
            var hamlets=new List<Vector2>();
            foreach(var third in all)
            {
                if(third==null || third.Key==first.Key || third.Key==second.Key || third.Scale<=0)continue;
                var p=first.LocalMetres(third.Location);
                if((p-mid).sqrMagnitude>400*400)continue;
                float radius=Mathf.Min(p.magnitude,(p-axis).magnitude)*(third.Village?.38f:.5f)+5;
                var q=new Vector2(Vector2.Dot(p-mid,normal),Vector2.Dot(p-mid,along));
                if(InsideJoint(first,third,q))hamlets.Add(q);
                else neighbours.Add((p,radius));
            }
            bool Dry(Vector2 p)
            {
                foreach(var (at,r) in neighbours)if((p-at).sqrMagnitude<r*r)return false;
                if(town.TerrainProbeOverride!=null)
                {
                    var test=town.Site==null || town.Site==first ? p : town.Site.LocalMetres(first.Offset(p));
                    return town.TerrainProbeOverride(test)==UrbanTerrainKind.DryFlat;
                }
                return TownSettlement.SurveyTerrain(first,town.WorkWorld,p,true)==UrbanTerrainKind.DryFlat;
            }
            bool Drive(Vector2 a,Vector2 b)
            {
                int count=Mathf.CeilToInt(Vector2.Distance(a,b));
                var u=(b-a).normalized;var side=new Vector2(-u.y,u.x)*3.65f;
                for(int k=0;k<=count;k++)
                {
                    var p=Vector2.Lerp(a,b,(float)k/count);
                    if(!Dry(p) || !Dry(p-side) || !Dry(p+side))return false;
                }
                return true;
            }
            var limits=Envelope(first,second,all,normal,along,mid,Dry);
            // A hamlet against the old border remains a village inside the
            // common curtain. Carry the divider round its occupied centre
            // and continue the outer wall along the water's edge.
            Vector2 Hamlet(int side)
            {
                Vector2 best=default;
                foreach(var h in hamlets)
                    if(h.y*side>0 && (best==default || h.sqrMagnitude<best.sqrMagnitude))best=h;
                return best;
            }
            var leftHamlet=Hamlet(-1);var rightHamlet=Hamlet(1);
            if(leftHamlet!=default)limits.lo=Math.Min(limits.lo,Mathf.FloorToInt(leftHamlet.y-41));
            if(rightHamlet!=default)limits.hi=Math.Max(limits.hi,Mathf.CeilToInt(rightHamlet.y+41));
            // Reserve the shoulder of the last side lane as well as the
            // houses. Finish the S bend before the lane reaches the wall.
            // On a constrained bank keep the earlier, dry alignment.
            float Stop(Vector2 near)
            {
                float distance=Math.Abs(near.y);
                float old=Mathf.Max(32,distance-13);
                float wide=Mathf.Min(old,Mathf.Max(43,distance-23));
                if(wide>=old || Math.Abs(near.x)>=44)return old;
                for(int i=12;i<=old;i++)
                {
                    float y=Mathf.Sign(near.y)*i;
                    var p=mid+along*y;
                    bool Fits(float stop)
                    {
                        var at=p+normal*Offset(near,y,stop);
                        return Dry(at) && Dry(at-normal*2) && Dry(at+normal*2);
                    }
                    if(!Fits(wide) && Fits(old))return old;
                }
                return wide;
            }
            static float Offset(Vector2 near,float y,float stop)
            {
                if(near==default)return 0;
                float shift=-Mathf.Sign(near.x)*Mathf.Clamp(44-Math.Abs(near.x),0,25);
                return shift*Mathf.SmoothStep(0,1,Mathf.InverseLerp(11,stop,Math.Abs(y)));
            }
            float leftStop=Stop(leftHamlet),rightStop=Stop(rightHamlet);
            float Bend(float y)=>y<0?Offset(leftHamlet,y,leftStop):Offset(rightHamlet,y,rightStop);
            Vector2 DividerAt(float y)=>mid+along*y+normal*Bend(y);
            CityPoint Here(Vector2 p)
            {
                var v=owner?p:site.LocalMetres(first.Offset(p));
                return new CityPoint(v.x,v.y);
            }
            int left=limits.lo,best=0,lo=0,hi=0,atGate=0;
            for(int i=left;i<=limits.hi+1;i++)
            {
                var p=DividerAt(i);
                if(i<=limits.hi && Dry(p) && Dry(p+normal*2) && Dry(p-normal*2))continue;
                int right=i-1;
                if(right-left>=26)
                {
                    int door=Mathf.Clamp(0,left+12,right-12);
                    int score=right-left-2*Math.Abs(door);
                    var c=DividerAt(door);
                    var a=c-normal*12;var b=c+normal*12;
                    if(score>best && Drive(Vector2.zero,a) && Drive(a,b) && Drive(b,axis))
                    {
                        atGate=door;lo=left;hi=right;
                        best=score;
                    }
                }
                left=i+1;
            }
            if(best==0)return null;
            // Build the two copies from identical chord stations. Both
            // quarter points matter: a symmetric S curve crosses its chord
            // exactly at its midpoint. Keep the gate throat straight.
            var points=new List<CityPoint>{Here(DividerAt(lo))};
            void Arc(float from,float to)
            {
                float width=to-from;
                float x=Bend(from),z=Bend(to),half=(from+to)*.5f;
                if(width>.36f && (to<=atGate-8 || from>=atGate+8))
                {
                    float m=Bend(half);
                    float sag=Mathf.Max(Math.Abs(Bend((from+half)*.5f)-(3*x+z)*.25f),
                        Math.Abs(Bend((half+to)*.5f)-(x+3*z)*.25f));
                    float turn=Math.Abs(Mathf.Atan2(2*(m-x),width)-Mathf.Atan2(2*(z-m),width));
                    if(sag>.022f || turn>.042f)
                    {
                        Arc(from,half);
                        Arc(half,to);
                        return;
                    }
                }
                points.Add(Here(DividerAt(to)));
            }
            if(leftHamlet!=default || rightHamlet!=default)
            {
                var knots=new List<float>{atGate-8,atGate+8};
                if(leftHamlet!=default){knots.Add(-leftStop);knots.Add(-11);}
                if(rightHamlet!=default){knots.Add(11);knots.Add(rightStop);}
                knots.Sort();
                float last=lo;
                foreach(float y in knots)
                {
                    if(y<last+.3f || y>hi-.3f || Math.Abs(y-atGate)<8)continue;
                    Arc(last,y);
                    last=y;
                }
                Arc(last,hi);
            }
            else points.Add(Here(DividerAt(hi)));
            if(!owner)points.Reverse();
            var target=Here(DividerAt(atGate));
            double nearest=double.PositiveInfinity;
            CityPoint doorPoint=default,across=default;
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];
                double gap=CityGeometry.SegmentDistance(target,a,b,out double t);
                if(gap>=nearest)continue;
                nearest=gap;doorPoint=CityPoint.Lerp(a,b,t);across=(a-b).Normalized.Perp;
            }
            CityPoint[] Skirt(int end)
            {
                int side=Math.Sign(end);
                var h=side<0 ? leftHamlet : rightHamlet;
                int sign=owner?-1:1;
                float x=Bend(end);
                if(h==default || (h.x-x)*sign<1)return Array.Empty<CityPoint>();
                var path=new List<CityPoint>{Here(DividerAt(end))};
                int height=Math.Abs(end);
                int cap=Mathf.CeilToInt(Math.Abs(h.y)+44);
                int length=Mathf.RoundToInt(Mathf.Min(mid.magnitude*.68f,Math.Abs(h.x-x)+17));
                for(int step=4;step<=length;step+=4)
                {
                    var basePoint=mid+normal*(x+sign*step);
                    int next=Math.Min(cap,height+5);
                    while(next>height-7 && !Dry(basePoint+along*((next+2)*side)))next--;
                    if(next<=height-7 || next<=0)break;
                    var p=basePoint+along*(next*side);
                    if(!Dry(p))break;
                    path.Add(Here(p));height=next;
                }
                return path.ToArray();
            }
            return new CityTwinJoin{OtherKey=other.Key,Owner=owner,Start=points[0],End=points[points.Count-1],
                Centre=doorPoint,Across=across,Divider=points.ToArray(),
                StartBank=Skirt(owner?lo:hi),EndBank=Skirt(owner?hi:lo)};
        }
    }

    internal sealed partial class CityStreetAccess
    {
        internal readonly HashSet<int> TwinKeys = new();
        internal CityPoint[] TwinPerimeter { get; private set; } = Array.Empty<CityPoint>();
        internal CityTwinJoin[] TwinPorts { get; private set; } = Array.Empty<CityTwinJoin>();
        void CaptureTwinKeys(CityGrowth city)
        {
            foreach(var wall in city.Walls)
                if(!wall.Demolished && wall.Twins.Length!=0)
                {
                    TwinPerimeter=wall.Outline.ToArray();
                    TwinPorts=wall.Twins;
                    foreach(var twin in wall.Twins)TwinKeys.Add(twin.OtherKey);
                }
        }
    }
}
