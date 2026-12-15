using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal CityMapLayer StreetMaps;
        readonly List<CityStreetJoin> borderStreets=new();
        readonly List<CityStreetJoin> completedStreets=new();

        internal void StreetConnections(int key,List<CityStreetJoin> into)
        {
            into.Clear();
            if(StreetMaps==null)return;
            Append(completedStreets);
            Append(borderStreets);
            void Append(List<CityStreetJoin> joins)
            {
                foreach(var s in joins)
                {
                    if(s.A!=key && s.B!=key || StreetMaps.Access(s.A)!=s.Left || StreetMaps.Access(s.B)!=s.Right)continue;
                    if(StreetMaps.StreetPlan(s.Other(key))!=null)into.Add(s);
                }
            }
        }

        // Facing streets in a continuous built-up neighbourhood can share a
        // short apron. These are local intersections only, never trade links,
        // free bridges, border crossings or replacements for paid roadworks.
        sealed class Joint
        {
            internal CityStreetAccess Left, Right;
            internal TownMapRoad Paid;
            internal readonly List<TownMapRoad> Surfaces = new();
            internal void Dispose()
            {
                foreach (var road in Surfaces) road.Dispose();
                Surfaces.Clear();
            }
            internal int Seen;
        }
        readonly Dictionary<(int,int),Joint> junctions=new();
        readonly List<(int,int)> expired=new();
        internal int DistrictJoins { get; private set; }
        int stamp;

        internal void DrawDistrictJoins(FlatScrollNavigator nav,IReadOnlyList<TownSite> visible)
        {
            DistrictJoins=0;
            borderStreets.Clear();
            if(StreetMaps==null || nav.ParchmentSceneryWeight<=0)
            {
                ClearDistrictJoins();
                return;
            }
            stamp++;
            int budget=3;
            for(int i=0;i<visible.Count;i++)
            {
                var x=visible[i];
                var ax=StreetMaps.Access(x.Key);
                if(ax==null || ax.Era<4 || x.City?.Realm==null)continue;
                for(int j=i+1;j<visible.Count;j++)
                {
                    var y=visible[j];
                    if(x.City.Realm!=y.City?.Realm)continue;
                    var ay=StreetMaps.Access(y.Key);
                    if(ay==null || ay.Era<4)continue;
                    double reach=ax.Reach*x.Scale + ay.Reach*y.Scale + Math.Max(x.Scale,y.Scale)*42;
                    if(Separation(x.Location,y.Location)>reach)continue;
                    var link=FindLink(x.Key,y.Key);
                    if(link!=null && (!link.Open || link.Building))continue;
                    bool stable=x.Key<y.Key;
                    var left=stable?ax:ay;var right=stable?ay:ax;
                    var a=stable?x:y;var b=stable?y:x;
                    var key=(a.Key,b.Key);
                    if(!junctions.TryGetValue(key,out var joint) || joint.Left!=left || joint.Right!=right || joint.Paid!=link?.Road)
                    {
                        if(budget<=0)continue;
                        budget--;
                        joint?.Dispose();
                        joint=new Joint { Left=left,Right=right,Paid=link?.Road };
                        JoinCorners(a,b,joint);
                        junctions[key]=joint;
                    }
                    joint.Seen=stamp;
                    DistrictJoins+=joint.Surfaces.Count;
                    foreach (var surface in joint.Surfaces)
                    {
                        surface.SurveyStreet(StreetMaps,a,b,left,right,true,corridor);
                        if(surface.StreetJoin!=null)borderStreets.Add(surface.StreetJoin);
                        surface.Refresh(nav);
                    }
                }
            }
            expired.Clear();
            foreach(var pair in junctions)
                if(pair.Value.Seen!=stamp)
                {
                    pair.Value.Dispose();
                    expired.Add(pair.Key);
                }
            foreach(var k in expired)junctions.Remove(k);
        }

        void ClearDistrictJoins()
        {
            foreach(var joint in junctions.Values)joint.Dispose();
            junctions.Clear();
            borderStreets.Clear();
            completedStreets.Clear();
            DistrictJoins=0;
        }

        void JoinCorners(TownSite a,TownSite b,Joint joint)
        {
            var left=joint.Left; var right=joint.Right;
            var options=new List<(double score,CityStreetAccess.Entry l,CityStreetAccess.Entry r)>();
            void Try(TownSite from, TownSite into, CityStreetAccess here, CityStreetAccess there,bool reverse)
            {
                var centre=from.LocalMetres(into.Location);
                foreach(var p in here.Ends)
                {
                    var outward=centre-new Vector2((float)p.Point.X,(float)p.Point.Y);
                    if(outward.magnitude*from.Scale>there.Reach*into.Scale+42*from.Scale ||
                        outward.x*p.Out.X+outward.y*p.Out.Y<=0)continue;
                    var start=p.World(from);
                    if(!there.Join(into,start,out var q, 42*from.Scale/into.Scale))continue;
                    var end=q.World(into);
                    var dir=from.LocalMetres(end)-new Vector2((float)p.Point.X,(float)p.Point.Y);
                    float gap=dir.magnitude;
                    if(gap<.45 || gap>(p.Kind==StreetClass.Lane ? 16 : 42))continue;
                    double forward=(dir.x*p.Out.X+dir.y*p.Out.Y)/gap;
                    if(forward<.45)continue;
                    double score=gap+9*(1-forward);
                    if(!here.EmptyApron(from,p,end) || !there.EmptyApron(into,q,start))continue;
                    var town=SettlementOf?.Invoke(from);
                    bool blocked=town==null;
                    for(int step=0;!blocked && step<=gap;step+=2)
                    {
                        var at=new Vector2((float)p.Point.X,(float)p.Point.Y)+dir*(step/gap);
                        if(town.SampleUrbanTerrain(at)!=UrbanTerrainKind.DryFlat)blocked=true;
                    }
                    if(blocked)continue;
                    options.Add((score,reverse?q:p,reverse?p:q));
                }
            }
            Try(a,b,left,right,false);Try(b,a,right,left,true);
            // A long shared edge may have several approaches. Retain the
            // shortest non-crossing mouths first and avoid adjacent duplicates.
            options.Sort((x,y)=>x.score.CompareTo(y.score));
            var accepted=new List<(Vector2 start,Vector2 end)>();
            foreach (var (_,l,r) in options)
            {
                var p=a.LocalMetres(l.World(a)); var q=a.LocalMetres(r.World(b));
                bool duplicate=false;
                if (joint.Paid!=null)
                {
                    // A paid route may use one mouth. Do not overdraw it or
                    // block another connection along the same district border.
                    var x=a.LocalMetres(joint.Paid.At(0));
                    var y=a.LocalMetres(joint.Paid.At(1));
                    if (Mathf.Min((x-p).sqrMagnitude,(y-p).sqrMagnitude,(x-q).sqrMagnitude,(y-q).sqrMagnitude)<26*26)
                        continue;
                }
                foreach (var (start,end) in accepted)
                    if ((start-p).sqrMagnitude<26*26 || (end-q).sqrMagnitude<26*26 ||
                        CityGeometry.Intersect(new CityPoint(p.x,p.y),new CityPoint(q.x,q.y),
                            new CityPoint(start.x,start.y),new CityPoint(end.x,end.y),out _,out _))
                    { duplicate=true; break; }
                if (duplicate) continue;
                bool main=l.Kind>=StreetClass.Arterial && r.Kind>=StreetClass.Arterial;
                float width=(main ? 2.93f : 2.06f)*Mathf.Min(a.Scale,b.Scale)/angle;
                var pts=Fillet(a,l,b,r);
                // Only visual clearance. An apron owns no logical road or bridge tile.
                var road=new TownMapRoad(root,map,pts,angle,mapRenderer,Array.Empty<int>(),width);
                if(!road.HasContinuousGround() || road.CrossesParcels(a,left) || road.CrossesParcels(b,right))
                { road.Dispose();continue; }
                road.PrintAs(main?StreetClass.Trunk:StreetClass.Street);
                road.SetSurfaceStyle(Math.Min(left.Era,right.Era)>=5 ? TownMapRoad.SurfaceStyle.CityAsphalt :
                    TownMapRoad.SurfaceStyle.UrbanCollector);
                accepted.Add((p,q));
                joint.Surfaces.Add(road);
                if (joint.Surfaces.Count>=4) break;
            }
        }

        // Tangent handles are bounded by the gap. Keep short mouths straight,
        // and blend longer ones into both surveyed street directions.
        static PlanetLocation[] Fillet(TownSite a,CityStreetAccess.Entry l,TownSite b,CityStreetAccess.Entry r)
        {
            var left=l.World(a); var right=r.World(b);
            double d=Separation(left,right);
            if(d<6*Math.Max(a.Scale,b.Scale))return new[]{left,right};
            double handle=Math.Min(8,d*.28/Math.Max(a.Scale,b.Scale));
            var x=a.LocalMetres(left);
            var y=a.LocalMetres(l.World(a,handle));
            var z=a.LocalMetres(r.World(b,handle));
            var w=a.LocalMetres(right);
            var pts=new PlanetLocation[9];pts[0]=left;pts[8]=right;
            for(int i=1;i<8;i++)
            {
                float u=i/8f,v=1-u;
                pts[i]=a.Offset(x*(v*v*v)+y*(3*v*v*u)+z*(3*v*u*u)+w*(u*u*u));
            }
            return pts;
        }

        // The funded route, its construction ledger and its dispatches outlive
        // this presentation. Replace just the surveyed geometry at publication,
        // never at a wheel step or on a construction tick.
        void JoinPublishedStreets()
        {
            foreach(var link in links)
            {
                var kind=link.A.Village || link.B.Village ? StreetClass.Street : StreetClass.Trunk;
                link.Road.PrintAs(StreetMaps!=null ? kind : null);
                var a=StreetMaps?.Access(link.A.Key);
                var b=StreetMaps?.Access(link.B.Key);
                // A map can be evicted while a caravan is already en route.
                // Retain its compact frontage until the replacement is ready.
                if(StreetMaps!=null)
                {
                    a??=link.AccessA;
                    b??=link.AccessB;
                }
                int revision=StreetMaps?.StreetRevision ?? -1;
                bool same=a==link.AccessA && b==link.AccessB;
                if (revision==link.StreetRevision && (same ||
                    (a!=null || b!=null) && a==link.RejectedA && b==link.RejectedB)) continue;
                link.StreetRevision=revision;
                corridor.Clear();
                if (a!=null) corridor.Add((link.A,a));
                if (b!=null) corridor.Add((link.B,b));
                StreetMaps?.Surroundings(link.Road.At(.5f),link.Road.TotalLength*.5+angle,corridor);
                // A new third town can settle on an existing route. Only revisit
                // roads in its footprint, and only when a map actually changes.
                if (same && !CutsBuilding(link.Road)) continue;
                var tiles=link.Construction?.Tiles ?? link.Plan?.tiles.ToArray();
                if(tiles==null || tiles.Length<2)continue;
                var printed=StreetMaps!=null;
                var (pts,startCount,endCount)=printed ? Approach(link,tiles,a,b) : (GateRoad(link.A,link.B,tiles),1,1);
                float width=printed ? (kind==StreetClass.Trunk?.053f:.034f) : FlatPhysicalTrees.CartRoadHalfWidthInTiles;
                float End(TownSite site,CityStreetAccess access) =>
                    site.Scale<=0 || printed && access?.Pioneer!=true ? width : Mathf.Min(width,.63f*site.Scale/angle);
                float firstWidth=End(link.A,a), lastWidth=End(link.B,b);
                if (printed && corridor.Count>0)
                    FitToParcels(link,a,b,ref pts,ref width,ref firstWidth,ref lastWidth);
                var replacement = new TownMapRoad(root,map,pts,angle,mapRenderer,tiles,width,firstWidth,lastWidth,
                    link.Plan!=null,startCount,endCount);
                if (printed && (a?.Pioneer==true || b?.Pioneer==true))
                    replacement.WorksiteScale=(a?.Pioneer==true?link.A:link.B).Scale/angle;
                if(!replacement.HasPath || !replacement.HasContinuousGround() || CutsBuilding(replacement))
                {
                    replacement.Dispose();
                    // Do not accept or repeatedly rebuild a bad survey. Keep a paid
                    // bridge intact and put the old approach underneath the map.
                    link.RejectedA=a; link.RejectedB=b;
                    link.Road.SetRenderQueueOffset(-2);
                    continue;
                }
                link.RejectedA=link.RejectedB=null;
                link.AccessA=a;
                link.AccessB=b;
                link.BayA=link.BayB=null;
                link.SurveyA=a?.Bays.Count>0;
                link.SurveyB=b?.Bays.Count>0;
                link.DriveA=a?.Inward(link.A,replacement.At(0));
                link.DriveB=b?.Inward(link.B,replacement.At(1));
                replacement.PrintAs(printed ? kind : null);
                replacement.SetBuildProgress(link.Road.BuiltProgress);
                RemoveModern(link);
                link.Road.Dispose();
                link.Road=replacement;
                if(link.Plan!=null)
                {
                    ApplyEmpireSurface(link);
                    ownershipChanged=true;
                }
            }
        }

        FreightApproach approach;
        internal int FreightRoutes { get; private set; }

        void StepApproaches()
        {
            if(approach!=null)
            {
                if(!approach.Finished)return;
                if(approach.Accepted)FreightRoutes++;
                approach.Dispose();
                approach=null;
            }
            if(paths==null || !paths.Engine)return;
            foreach(var link in links)
            {
                if(!link.SurveyA && !link.SurveyB)continue;
                bool first=link.SurveyA;
                if(first)link.SurveyA=false; else link.SurveyB=false;
                approach=new FreightApproach(paths.Engine,link,first);
                break;
            }
        }

        (PlanetLocation[] Path,int Start,int End) Approach(Link link,int[] tiles,CityStreetAccess a,CityStreetAccess b)
        {
            var A=link.A; var B=link.B;
            CityStreetAccess.Entry left=default,right=default;
            bool leftSet=false,rightSet=false;
            int start=1,end=1;
            var way=new List<PlanetLocation>(tiles.Length+4){ A.Location };
            for(int i=1;i+1<tiles.Length;i++)
                way.Add(PlanetCoordinateSystem.FromMapUV((tiles[i]%map.Width+.5)/map.Width,(tiles[i]/map.Width+.5)/map.Height));
            way.Add(B.Location);
            // Start from the first terrain waypoint outside each town, then
            // project back to a real junction. On two adjoining street sheets
            // solve for both endpoints together instead of passing through either
            // centre. Interior waypoints on the original A* route are retained.
            void Meet(TownSite site,CityStreetAccess survey,bool first)
            {
                if(survey==null || !survey.HasStreets || site.Scale<=0)return;
                int last=way.Count-1;
                int index=first?0:last;
                int step=first?1:-1;
                int toward=index+step;
                if(!survey.Join(site,way[toward],out var gate))return;
                while(toward>0 && toward<last)
                {
                    Vector2 q=site.LocalMetres(way[toward]);
                    if(q.magnitude>gate.Point.Length+2 || q.magnitude>survey.Reach)break;
                    if(!survey.Join(site,way[toward+step],out var next))break;
                    toward+=step;
                    gate=next;
                }
                if(first){left=gate;leftSet=true;}else{right=gate;rightSet=true;}
                way[index]=gate.World(site);
                int n=Math.Abs(toward-index)-1;
                if(n>0)
                {
                    way.RemoveRange(first ? 1 : toward+1,n);
                    if(first)start+=n; else end+=n;
                }
            }
            Meet(A,a,true);
            Meet(B,b,false);
            if(way.Count==2 && a!=null && b!=null)
            {
                Meet(A,a,true);
                Meet(B,b,false);
                if(leftSet && rightSet && Separation(way[0],way[1])<angle*1.9 &&
                    !(a.StoneGates && b.StoneGates))
                    return (Fillet(A,left,B,right),start,end);
            }
            // Keep a short, straight threshold on the outside of a stone
            // gate. The approach may turn sharply onto a retained A* waypoint.
            // Subdivide the apron so corner smoothing cannot shave the doorway.
            void Threshold(TownSite site,CityStreetAccess.Entry gate,bool first)
            {
                int at=first?0:way.Count-1;
                double gap=Separation(way[at],way[at+(first?1:-1)])/site.Scale;
                if(gap<8 || gap>100)return;
                double reach=Math.Min(6,gap*.31);
                for(int j=1;j<=3;j++)
                    way.Insert(first?j:way.Count-j,gate.World(site,reach*j/3));
            }
            if(leftSet && a.StoneGates)Threshold(A,left,true);
            if(rightSet && b.StoneGates)Threshold(B,right,false);
            // The gateway has a short straight throat before the first bend.
            if (leftSet && a.Pioneer && Separation(way[0],way[1])>A.Scale*6)
                way.Insert(1,left.World(A,3));
            if (rightSet && b.Pioneer && Separation(way[way.Count-1],way[way.Count-2])>B.Scale*6)
                way.Insert(way.Count-1,right.World(B,3));
            return (way.ToArray(),start,end);
        }
    }
}
