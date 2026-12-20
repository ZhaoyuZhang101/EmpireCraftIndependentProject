using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A minor arc is dispensable only when the other side of the
        // *same face* remains a continuous primary road between its two
        // ends. Reject stubs inside the face, exits along the arc, slip
        // lanes and occupied sites before touching any of its edges.
        internal int PruneEmptyRimLoops(CityStreetGraph graph,CityField field,
            CityParcelIndex property=null,CityParcelIndex heritage=null,CityLayout layout=null)
        {
            if(Era<4 || Site.Twins.Length!=0 || Contracts!=null)return 0;
            bool published=property!=null;
            bool fresh=false;
            if(!published)
            {
                if(Ring==null)return 0;
                foreach(var e in graph.Edges)
                    if(e.Alive && e.Born==graph.Generation && e.Era==5 && e.Class<=StreetClass.Arterial &&
                       !field.Has(graph.PA(e),CityField.Ring)){fresh=true;break;}
                if(!fresh)return 0;
            }
            int retired=0;
            var poly=new List<CityPoint>();
            foreach(var (raw,loop) in CityLayout.Faces(graph))
            {
                int n=loop.Count;
                if(n<3 || n>120 || raw.Count!=n)continue;
                bool clear=true;
                StreetClass main=StreetClass.Lane;
                foreach(var (node,id) in loop)
                {
                    var e=graph.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail || e.Class==StreetClass.Trunk)
                    {clear=false;break;}
                    if(e.Class>main)main=e.Class;
                }
                if(!clear || main<StreetClass.Arterial)continue;
                int start=-1;
                for(int i=0;i<n;i++)
                {
                    if(graph.Edges[loop[i].edge].Class==main ||
                       graph.Edges[loop[(i+n-1)%n].edge].Class!=main)continue;
                    if(start>=0){clear=false;break;}
                    start=i;
                }
                if(!clear || start<0)continue;
                poly.Clear();
                int outside=0;
                bool inherited=false;
                for(int i=0;i<n;i++)
                {
                    var (node,id)=loop[(start+i)%n];
                    var e=graph.Edges[id];
                    poly.Add(graph.P(node));
                    if(e.Class!=main)
                    {
                        if(i>0 && graph.Degree(node)!=2 || e.Era is 2 or 3 ||
                           !published && (e.Era<4 || e.Born!=graph.Generation))
                        {clear=false;break;}
                        inherited|=e.Era<2;
                        outside++;
                    }
                    foreach(int k in graph.Nodes[node].Edges)
                    {
                        var f=graph.Edges[k];
                        if(f.Alive && (f.Bridge || f.Class==StreetClass.Rail || graph.IsSlipArm(f,node)))
                        {clear=false;break;}
                    }
                    if(!clear)break;
                }
                if(!clear || outside<2 || outside>=n || graph.Degree(loop[start].node)<3 ||
                   graph.Degree(loop[(start+outside)%n].node)<3)continue;
                double area=CityGeometry.SignedArea(poly);
                if(area<=0 || CityGeometry.Contains(poly,C))continue;
                var p=poly[0];var q=poly[outside];var axis=(q-p).Normalized;
                // CCW face: along the outer path the enclosed sliver is
                // on the left. The district must be on that side too.
                if(CityPoint.Cross(axis,C-p)<=0)continue;
                double depth=0,usable=0;
                var tip=p;
                for(int i=1;i<outside;i++)
                {
                    double d=-CityPoint.Cross(axis,poly[i]-p);
                    if(d<-.25){clear=false;break;}
                    if(d>depth){depth=d;tip=poly[i];}
                    double distance=double.PositiveInfinity;
                    for(int j=outside;j<n;j++)
                        distance=Math.Min(distance,CityGeometry.SegmentDistance(poly[i],poly[j],poly[(j+1)%n],out _));
                    usable=Math.Max(usable,distance-graph.PavedHalfWidth(main)-
                        graph.PavedHalfWidth(graph.Edges[loop[(start+i)%n].edge].Class));
                }
                if(!clear || depth<.25 || area>=2400 && usable>=28)continue;
                bool belt=Ring!=null && !field.Has(tip,CityField.Ring) &&
                    field.Has((p+q)*.5+axis.Perp*12,CityField.Ring);
                bool curtain=published && FormerRing(p,q) && !field.Has(tip,CityField.Core|CityField.Outer);
                if(!(belt || curtain) || inherited && !curtain)continue;
                if(Station.HasValue && CityGeometry.Contains(poly,Station.Value))continue;
                for(int i=0;i<outside;i++)
                {
                    var e=graph.Edges[loop[(start+i)%n].edge];
                    double guard=graph.PavedHalfWidth(e.Class)+11;
                    if(RimReserved(poly[i],poly[i+1],guard,property,heritage,layout))
                    {clear=false;break;}
                }
                // A courtyard and its station or protected garden may be
                // set well back from the kerb. Sweep the interior as well.
                for(int i=1;clear && i<outside;i++)
                    if(RimReserved(poly[i],CityPoint.Lerp(p,q,
                        Math.Clamp(CityPoint.Dot(poly[i]-p,axis)/(q-p).Length,0,1)),5,property,heritage,layout))
                        clear=false;
                if(!clear || graph.Reserves?.Occupies(poly)==true || heritage?.Occupies(poly)==true ||
                   property?.Occupies(poly)==true || layout?.OccupiedRim(poly)==true)continue;
                for(int i=0;i<outside;i++)
                {
                    graph.Edges[loop[(start+i)%n].edge].Alive=false;
                    retired++;
                }
                layout?.RetireRimGround(poly);
            }
            return retired;
        }

        // A sharp return or a quay can force a local cross section.
        // Between two such returns, count the entire intervening avenue,
        // including the splits left by frontages and gates. A stretch
        // shorter than one crossing interval cannot regain four lanes.
        internal int ConsolidateRingWidths()
        {
            if(Era<4 || Walls.Count==0 || Site.Twins.Length!=0)return 0;
            var g=Graph;
            int changes=0;
            var run=new List<int>();
            foreach(var edge in g.Edges)
            {
                if(!edge.Alive || edge.Bridge || edge.Class!=StreetClass.Arterial ||
                   edge.Era is not (2 or 3))continue;
                if(!TryFrom(edge,edge.A))TryFrom(edge,edge.B);
            }
            return changes;

            StreetEdge Continue(StreetEdge previous,int node)
            {
                var dir=(g.P(node)-g.P(previous.A==node?previous.B:previous.A)).Normalized;
                StreetEdge next=null;
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e==previous || e.Class==StreetClass.Lane)continue;
                    if(e.Bridge || e.Class>=StreetClass.Trunk || g.IsSlipArm(e,node))return null;
                    var arm=g.P(e.A==node?e.B:e.A)-g.P(node);
                    if(e.Era==previous.Era && CityPoint.Dot(dir,arm.Normalized)>.70)
                    {
                        if(next!=null)return null;
                        next=e;
                    }
                    else if(e.Class==StreetClass.Arterial)return null;
                }
                return next;
            }
            bool TryFrom(StreetEdge first,int start)
            {
                var before=Continue(first,start);
                if(before?.Class!=StreetClass.Street)return false;
                run.Clear();
                double length=0;
                int at=start;
                var arm=first;
                while(arm!=null && arm.Class==StreetClass.Arterial)
                {
                    run.Add(arm.Id);
                    length+=(g.PA(arm)-g.PB(arm)).Length;
                    if(length>=60)return false;
                    at=arm.A==at?arm.B:arm.A;
                    if(at==start)return false;
                    arm=Continue(arm,at);
                }
                if(arm?.Class!=StreetClass.Street ||
                   !FormerRing(g.P(before.A==start?before.B:before.A),g.P(arm.A==at?arm.B:arm.A)))return false;
                foreach(int id in run)
                {
                    var e=g.Edges[id];
                    if(!FormerRing(g.PA(e),g.PB(e)))return false;
                }
                foreach(int id in run)g.Edges[id].Class=StreetClass.Street;
                changes+=run.Count;
                return true;
            }
        }

        internal bool FormerRing(CityPoint p,CityPoint q)
        {
            foreach(var wall in Walls)
                if(wall.Demolished && OnPolyline(wall.RingStreet,p) && OnPolyline(wall.RingStreet,q))return true;
            return false;
        }

        internal bool RimReserved(CityPoint a,CityPoint b,double width,CityParcelIndex property,
            CityParcelIndex heritage,CityLayout layout)
        {
            bool Near(CityPoint p,double radius)=>CityGeometry.SegmentDistance(p,a,b,out _)<radius;
            if(property?.Blocked(a,b,width)==true || heritage?.Blocked(a,b,width)==true ||
               Graph.Reserves?.Blocked(a,b,width)==true ||
               Station.HasValue && Near(Station.Value,48) ||
               Graph.PassengerTerminal!=null && Near(Graph.PassengerTerminal.Entrance,42))return true;
            if(layout!=null)
                foreach(var gate in layout.PreservedGates)
                    if(Near(gate.Origin,22) || Near(gate.Position,22))return true;
            foreach(var wall in Walls)
            {
                if(!wall.Demolished)foreach(var gate in wall.Gates)if(Near(gate,22))return true;
                foreach(var lane in wall.VillageRoads)
                    if(Near(lane.A,width+lane.HalfWidth) || Near(lane.B,width+lane.HalfWidth) ||
                       CityGeometry.Intersect(a,b,lane.A,lane.B,out _,out _))return true;
            }
            foreach(var path in Site.Trunks)
                if(path.Length>0 && Near(path[path.Length-1],22))return true;
            if(Site.PassengerCorridors!=null)
                foreach(var stop in Site.PassengerCorridors)if(Near(stop,25))return true;
            return false;
        }

        // Once the address book is final, an inherited seaward spoke
        // ending just beyond a demolished wall can be retired. Its inland
        // continuation and both directions around the ring stay in place.
        internal int RetireShoreTips(CityLayout layout,CityParcelIndex plots,CityParcelIndex heritage)
        {
            if(Site.Twins.Length!=0 || Walls.Count==0 || Graph.Survey is not ICityCoastalGround)return 0;
            int retired=0;
            var g=Graph;
            var chain=new List<int>();
            foreach(var tip in g.Nodes)
            {
                if(g.Degree(tip.Id)!=1 || Field.Has(tip.P,CityField.Core|CityField.Outer) ||
                   Field.WaterDistanceAt(tip.P)>80)continue;
                StreetEdge stem=null;
                foreach(int id in tip.Edges)if(g.Edges[id].Alive){stem=g.Edges[id];break;}
                if(stem==null || stem.Era>1 || stem.Class>StreetClass.Street || stem.Bridge)continue;
                chain.Clear();
                double length=g.ReachLength(stem,tip.Id,out int hub,chain);
                if(length>45 || g.StreetDegree(hub)<3)continue;
                int through=0;
                bool safe=true,link=false;
                foreach(int id in g.Nodes[hub].Edges)
                {
                    var e=g.Edges[id];if(!e.Alive)continue;
                    if(e.Bridge || e.Class>=StreetClass.Trunk || g.IsSlipArm(e,hub))safe=false;
                    if(e.Class==StreetClass.Arterial && e.Era is 2 or 3)through++;
                    if(stem.Era==1 && e.Era>=4 && e.Class==StreetClass.Lane &&
                       (g.PA(e)-g.PB(e)).Length<=20)
                    {
                        var foot=g.P(e.A==hub?e.B:e.A);
                        link=FormerRing(foot,foot);
                    }
                }
                bool radial=through==2 && FormerRing(g.P(hub),g.P(hub));
                // A village quay can run along the outside of the wall.
                // Keep the cross street to the ring, and the entire served
                // quay beyond it. Only its empty overrun is expendable.
                bool overrun=link && g.StreetDegree(hub)==3 && g.AlongStreet(g.Edges[chain[chain.Count-1]],hub)!=null;
                if(!safe || !radial && !overrun)continue;
                foreach(int id in chain)
                {
                    var edge=g.Edges[id];
                    if(edge.Era>1 || g.Degree(edge.A)!=g.StreetDegree(edge.A) ||
                       g.Degree(edge.B)!=g.StreetDegree(edge.B) ||
                       RimReserved(g.PA(edge),g.PB(edge),g.PavedHalfWidth(edge.Class)+11,plots,heritage,layout))
                    {safe=false;break;}
                }
                if(!safe)continue;
                foreach(int id in chain){g.Edges[id].Alive=false;retired++;}
            }
            return retired;
        }
    }

    public sealed partial class CityLayout
    {
        internal bool OccupiedRim(List<CityPoint> poly)
        {
            foreach(var lot in Lots)
            {
                foreach(var b in lot.Buildings)if(CityGeometry.Contains(poly,b.Centre))return true;
                if(lot.Zone is CityZone.Field or CityZone.Palace && lot.Outline!=null &&
                   CityGeometry.Contains(poly,CityGeometry.Centroid(lot.Outline)))return true;
            }
            foreach(var b in Facilities)if(CityGeometry.Contains(poly,b.Centre))return true;
            return false;
        }

        internal void RetireRimGround(List<CityPoint> poly)
        {
            Ground.RemoveAll(face=>face.Count==poly.Count && face.TrueForAll(poly.Contains));
            Blocks.RemoveAll(block=>block.Count>=3 && CityGeometry.Contains(poly,CityGeometry.Centroid(block)));
            Lots.RemoveAll(lot=>lot.Buildings.Count==0 && lot.Outline?.Count>=3 &&
                CityGeometry.Contains(poly,CityGeometry.Centroid(lot.Outline)));
        }
    }
}
