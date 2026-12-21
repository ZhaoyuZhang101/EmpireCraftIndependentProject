using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal int ParkConnections { get; private set; }
        internal int FrontPaths { get; private set; }
        internal int CommonLawns { get; private set; }

        // Count the extra surfaces before renting streams. A district just
        // over a List capacity can otherwise double four buffers and evict
        // its prepared pedestrian sheet from the bounded approach cache.
        static int FrontageVertices(CityLayout layout,CityPoint centre,double extent,bool low)
        {
            int count=0;
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(!b.FrontDoorReady || !FrontVisible(b,centre,extent))continue;
                count+=low?4:8;
                if(GardenStrip(b))count+=4;
            }
            foreach(var garden in layout.Commons)
                if(GardenVisible(garden,centre,extent))
                    count+=garden.Bound.Length*2+28+(garden.Circuit.Length-1)*(low?2:4)+
                        (garden.Pavilion!=null?4:0)+garden.Entrances.Length*24+8;
            return count;
        }

        static bool GardenVisible(CityCommon garden,CityPoint centre,double extent)
        {
            var v=garden.Centre-centre;
            return Math.Max(Math.Abs(v.X),Math.Abs(v.Y))<=extent+Math.Max(50,garden.Radius);
        }

        static bool FrontVisible(CityBuilding b,CityPoint centre,double extent)
        {
            var v=b.FrontStep-centre;
            return Math.Max(Math.Abs(v.X),Math.Abs(v.Y))<=extent+b.Width+7;
        }

        static bool GardenStrip(CityBuilding b)=>!CityAmenities.Is(b.Kind) && !CityAmenities.GroundShop(b);

        // Thresholds are short continuations of existing footways. They
        // share the street mesh and add no per-door draw or pathfinding nodes.
        void PaveFrontages(CityGrowth city,CityLayout layout,CityPoint centre,double extent)
        {
            bool modern=city.Era>=4;
            var stone=modern?C(218,212,192):C(201,178,144);
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(!b.FrontDoorReady)continue;
                var door=b.FrontStep;
                if(!FrontVisible(b,centre,extent))
                {WholePlan=false;continue;}
                var end=b.EntryKerb;
                var axis=b.Axis;
                double w=b.EntryHalfWidth;
                // Leave a paved shop apron, and garden strips on either
                // side of a residential front step. Stop at the pavement.
                if(GardenStrip(b))
                {
                    var grass=(CityAmenities.Facade(b.Centre)&1)==0?C(129,154,95):C(143,161,100);
                    Panel(door,end-axis*b.EntryShift+axis.Perp*(b.EntryRun>3?2.59:.51),axis,b.Width*.46,.038f,grass,Surface.Grass);
                }
                if(!lowDetail)Panel(door,end,axis,w+.13,.047f,C(144,133,112),Surface.Setts);
                Panel(door,end,axis,w,.055f,stone,modern?Surface.Flags:Surface.Setts);
                FrontPaths++;
            }
            foreach(var garden in layout.Commons)
            {
                var p=garden.Centre;
                if(!GardenVisible(garden,centre,extent))
                {WholePlan=false;continue;}
                var along=(p-garden.Kerb).Normalized;
                var lawn=new List<CityPoint>(garden.Bound);
                if(garden.LawnInset==null || garden.LawnInset.Length>0)
                {
                    Floor(lawn,.035f,C(114,132,81),Surface.Grass,along);
                    for(int i=0;i<lawn.Count;i++)
                        lawn[i]=garden.LawnInset==null?CityPoint.Lerp(lawn[i],p,.042):garden.LawnInset[i];
                }
                Floor(lawn,.041f,C(137,163,95),Surface.Grass,along);
                var landing=new List<CityPoint>(14);
                for(int i=0;i<14;i++)landing.Add(p+CityPoint.FromAngle(i*Math.PI/7,3.4));
                Floor(landing,.043f,C(167,151,119),Surface.Setts,along);
                for(int i=0;i<landing.Count;i++)landing[i]=CityPoint.Lerp(landing[i],p,.085);
                Floor(landing,.049f,stone,Surface.Flags,along);
                CommonLawns++;
            }

            void Panel(CityPoint a,CityPoint b,CityPoint u,double half,float y,Color32 colour,Surface finish)
            {
                int k=vertices.Count;
                var dx=u*half;
                Vertex(V(a-dx,y),Vector3.up,colour,UV(a-dx,u),finish,-10);
                Vertex(V(a+dx,y),Vector3.up,colour,UV(a+dx,u),finish,-10);
                Vertex(V(b+dx,y),Vector3.up,colour,UV(b+dx,u),finish,-10);
                Vertex(V(b-dx,y),Vector3.up,colour,UV(b-dx,u),finish,-10);
                Triangle(k,k+1,k+2);
                Triangle(k,k+2,k+3);
            }
        }

        // Join both sides of the walk at a bisected tangent. A strip
        // shares each section with the next to avoid cracks on the bends.
        void PaveCircuit(CityCommon garden,bool connected)
        {
            var ring=garden.Circuit;
            int count=ring.Length-1;
            if(count<3)return;
            var stone=C(220,205,176);
            var axis=garden.Axis;
            for(int pass=lowDetail?1:0;pass<2;pass++)
            {
                int start=vertices.Count;
                var finish=pass==0?Surface.Setts:Surface.Flags;
                var colour=pass==0?C(142,129,106):stone;
                double w=pass==0?1.02:.91;
                float y=pass==0?.044f:.050f;
                for(int i=0;i<count;i++)
                {
                    var p=ring[i];
                    var normal=(ring[(i+1)%count]-ring[(i+count-1)%count]).Perp.Normalized*w;
                    Vertex(V(p-normal,y),Vector3.up,colour,UV(p-normal,axis),finish,-10);
                    Vertex(V(p+normal,y),Vector3.up,colour,UV(p+normal,axis),finish,-10);
                }
                for(int i=0;i<count;i++)
                {
                    int k=start+2*i,next=start+2*((i+1)%count);
                    Triangle(k,k+1,next);
                    Triangle(k+1,next+1,next);
                    if(pass==1 && connected)Footways.Add((ring[i],ring[i+1],.83f));
                }
            }
            if(garden.Pavilion is CityPoint canopy)
            {
                var end=canopy-axis*3.65;
                var path=CityGeometry.Quad((garden.Centre+end)*.5,axis,(garden.Centre-end).Length*.5,.906);
                Floor(new List<CityPoint>(path),.051f,stone,Surface.Flags,axis);
                if(connected)Footways.Add((garden.Centre,end,.82f));
            }
        }

        // The shared node is a real point on the existing clipped sidewalk.
        // Leave both the traffic graph and the road paint untouched.
        void PaveGreenways(CityGrowth city,CityLayout layout,CityPoint centre,double extent)
        {
            PaveFrontages(city,layout,centre,extent);
            HashSet<CityCommon> connected=null;
            foreach(var spine in layout.Greenways)
            {
                if(spine.Length<2)continue;
                var a=spine[0];var exit=spine[1];
                var garden=layout.CommonFor(spine);
                if(Math.Max(Math.Abs(a.X-centre.X),Math.Abs(a.Y-centre.Y))>extent+170 &&
                    (garden==null || !GardenVisible(garden,centre,extent)))
                    {WholePlan=false;continue;}
                var u=(exit-a).Normalized;
                var end=a+u*Math.Min(25,(exit-a).Length);
                double best=double.PositiveInfinity;
                int first=-1;
                CityPoint start=default;
                for(int i=0;i<Footways.Count;i++)
                {
                    var (p,q,_)=Footways[i];
                    if(!CityGeometry.Intersect(a,end,p,q,out double t,out _) || t<.01 || t>=best)continue;
                    // Only the sidewalk on our side of the parent avenue.
                    if(Math.Abs(CityPoint.Dot(u,(q-p).Normalized))>.87)continue;
                    first=i;best=t;start=CityPoint.Lerp(a,end,t);
                }
                if(first>=0)
                {
                    Cut(first,start);
                    if(garden!=null)(connected??=new HashSet<CityCommon>()).Add(garden);
                    ParkConnections++;
                }
                else
                {
                    // On earlier streets everyone shares the road. Draw to
                    // its edge, without inventing a detached navigation lane.
                    double pad=0;
                    foreach(int id in city.Graph.EdgesNear(a,a,15))
                    {
                        var e=city.Graph.Edges[id];
                        if(e.Bridge || e.Class>StreetClass.Trunk ||
                           CityGeometry.SegmentDistance(a,city.Graph.PA(e),city.Graph.PB(e),out _)>.1)continue;
                        pad=Math.Max(pad,city.Graph.PavedHalfWidth(e.Class));
                    }
                    if(pad==0 || (exit-a).Length<pad+.1)continue;
                    // At a round road end the two corners of a straight
                    // ramp miss the curved kerb. Tuck the apron under the
                    // higher road surface without moving the A* junction.
                    start=a+u*(garden!=null?pad-2.05:pad);
                }
                var last=start;
                for(int k=1;k<spine.Length;k++)
                {
                    var p=spine[k];
                    var axis=(p-last).Normalized;double length=(p-last).Length;
                    if(length<.05)continue;
                    var mid=(p+last)*.5;
                    if(layout.IsResidentialWalk(spine))
                    {
                        var border=CityGeometry.Quad(mid,axis,length*.5,3.82);
                        Floor(new List<CityPoint>(border),.041f,C(121,151,89),Surface.Grass,axis);
                    }
                    var path=CityGeometry.Quad(mid,axis,length*.5+.08,1.29);
                    var curb=CityGeometry.Quad(mid,axis,length*.5+.08,1.45);
                    Floor(new List<CityPoint>(curb),.045f,C(132,124,102),Surface.Setts,axis);
                    Floor(new List<CityPoint>(path),.052f,C(221,207,176),Surface.Flags,axis);
                    if(first>=0 && (garden==null || k==1))Footways.Add((last,p,1.18f));
                    last=p;
                }
                // A rounded gravel landing, not a street with a painted
                // stop bar or a traffic light in front of a stand of trees.
                var cap=new List<CityPoint>(16);
                for(int i=0;i<16;i++)cap.Add(last+CityPoint.FromAngle(i*Math.PI/8,1.36));
                Floor(cap,.053f,C(218,204,174),Surface.Flags,u);
            }
            // A secondary gate can be the only one meeting a sidewalk.
            // Publish one ring after all street-side cuts have been made.
            foreach(var garden in layout.Commons)
            {
                if(!GardenVisible(garden,centre,extent))continue;
                bool linked=connected?.Contains(garden)==true;
                if(linked)Footways.Add((garden.Circuit[0],garden.Centre,1.18f));
                PaveCircuit(garden,linked);
            }
        }
    }
}
