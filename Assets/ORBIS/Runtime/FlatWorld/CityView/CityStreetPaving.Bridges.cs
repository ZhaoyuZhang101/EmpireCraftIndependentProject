using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal int BuiltBridges { get; private set; }
        int bridgeStart, bridgeEnd, bridgeIndex, bridgeIndexEnd;

        // The small casting mesh omits all the terrain/street triangles. Avoid
        // rasterising the entire district a second time just for two towers.
        internal Mesh BridgeCasters()
        {
            if(BuiltBridges==0)return null;
            var cast=new Mesh { name="Street bridge casters",hideFlags=HideFlags.DontSave,
                indexFormat=bridgeEnd-bridgeStart>65535 ? UnityEngine.Rendering.IndexFormat.UInt32 :
                    UnityEngine.Rendering.IndexFormat.UInt16 };
            var indices=new int[bridgeIndexEnd-bridgeIndex];
            for(int i=0;i<indices.Length;i++)indices[i]=triangles[i+bridgeIndex]-bridgeStart;
            cast.SetVertices(vertices,bridgeStart,bridgeEnd-bridgeStart);
            cast.SetTriangles(indices,0,true);
            cast.UploadMeshData(true);
            return cast;
        }

        // Reuse the same spans and member proportions in the city panorama.
        internal static void PanoramaBridges(CityGrowth city,CityLayout layout,
            System.Collections.Generic.List<Vector3> points,System.Collections.Generic.List<int> faces,
            System.Collections.Generic.List<Color32> palette)
        {
            if(layout.Bridges.Count==0)return;
            var mesh=new CityStreetPaving(2048);
            foreach(var span in layout.Bridges)
            {
                var road=new Road(city.Graph,city.Graph.Edges[span.Edge],city.Era,C(184,169,136));
                mesh.CrossingDeck(span,road,city.Era,false);
            }
            int offset=points.Count;
            foreach(var p in mesh.vertices)points.Add(p+Vector3.up*1.05f);
            foreach(var item in mesh.ink)palette.Add(item.Colour);
            foreach(int t in mesh.triangles)faces.Add(offset+t);
        }

        // A closed beam between arbitrary endpoints. All members live in the
        // same static, worker-generated street mesh as the pavement: no objects,
        // colliders or per-frame updates for posts, ribs or cables.
        void Member(Vector3 a,Vector3 b,float width,float depth,Color32 face,Color32 top)
        {
            int begin=vertices.Count;
            var d=b-a;
            if(d.sqrMagnitude<.00001f)return;
            var axis=d.normalized;
            var side=Vector3.Cross(axis,Mathf.Abs(axis.y)>.999f ? Vector3.forward : Vector3.up).normalized;
            var up=Vector3.Cross(side,axis);
            var x=side*(width*.5f); var y=up*(depth*.5f);
            void Face(Vector3 p,Vector3 q,Vector3 r,Vector3 s,Vector3 n,Color32 colour)
            {
                int start=vertices.Count;
                Vertex(p,n,colour,default,Surface.Plain,0);
                Vertex(q,n,colour,default,Surface.Plain,0);
                Vertex(r,n,colour,default,Surface.Plain,0);
                Vertex(s,n,colour,default,Surface.Plain,0);
                Fan(start);
            }
            Face(a-x+y,b-x+y,b+x+y,a+x+y,up,top);
            Face(a-x-y,b-x-y,b+x-y,a+x-y,-up,face);
            Face(a+x-y,b+x-y,b+x+y,a+x+y,side,face);
            Face(a-x-y,b-x-y,b-x+y,a-x+y,-side,face);
            Face(a-x-y,a+x-y,a+x+y,a-x+y,-axis,face);
            Face(b-x-y,b+x-y,b+x+y,b-x+y,axis,face);
            // Preserve the axis of a thin rail/stay. Vertex shader widens only
            // its cross-section when the projected diameter falls below a pixel.
            if(width<=.18f && depth<=.18f)
            {
                markings ??= PaintStream();
                while(markings.Count<begin)markings.Add(default);
                for(int i=begin;i<vertices.Count;i++)
                {
                    var v=vertices[i]-a;
                    var radial=v-axis*Vector3.Dot(v,axis);
                    markings.Add(new Vector4(radial.x,radial.y,radial.z,-1));
                }
            }
        }

        static int BridgePanels(double length,bool coarse) =>
            Math.Clamp((int)Math.Ceiling(length/(coarse?8:3.6)),4,coarse?50:100);

        void CrossingDeck(CityBridge span,Road road,int era,bool receive=true)
        {
            BuiltBridges++;
            double length=span.Length, half=span.Half;
            if(receive)
            {
                int start=vertices.Count;
                double margin=Math.Min(75,9+length*.25);
                var centre=(span.Start+span.End)*.5;
                foreach(var p in CityGeometry.Quad(centre,span.Axis,length*.5+margin,half+margin))
                    Vertex(V(p,-.045f),Vector3.up,new Color32(0,0,0,0),default,Surface.Plain,0);
                Fan(start);
            }
            var dir=span.Axis; var across=dir.Perp;
            bool wood=span.Kind==CityBridgeKind.Timber, stone=span.Kind==CityBridgeKind.StoneArch;
            bool stayed=span.Kind==CityBridgeKind.CableStayed;
            var side=wood?C(109,71,43):stone?C(143,126,101):C(104,115,119);
            var cap=wood?C(197,155,102):stone?C(207,194,163):C(204,210,203);
            var steel=C(58,78,83); var enamel=C(116,155,157);
            var rail=wood || stone?side:steel;
            float slab=wood?.32f:stone?.65f:.58f;
            double walk=road.Rail || road.Tracks?0:road.Walk;
            double car=half-walk;
            int panels=BridgePanels(length,lowDetail);
            Vector3 At(double along,double lateral,double above)
            {
                var p=span.Start+dir*along+across*lateral;
                return V(p,(float)(span.Height(p)+above));
            }
            // Crown the actual carriageway and both walks, preserving their
            // painted median, paving material coordinates and walking clearance.
            void Band(double a,double b,double x,double z,float y,Surface kind,Color32 colour)
            {
                int start=vertices.Count;
                var normal=Vector3.Cross(At(b,0,y)-At(a,0,y),V(across,0)).normalized;
                if(normal.y<0)normal=-normal;
                bool painted=kind>=Surface.Asphalt && kind!=Surface.Ballast;
                bool guided=kind==Surface.Concrete && road.Guide && !wood;
                void Point(double d,double lateral)
                {
                    var p=At(d,lateral,y+.006);
                    var uv=UV(new CityPoint(p.x,p.z)-road.Mid,road.U);
                    Vertex(p,normal,colour,uv,kind,painted?(float)(road.Length*.5):
                        guided?(float)(Math.Abs(lateral)-car):-4);
                }
                Point(a,x); Point(b,x); Point(b,z); Point(a,z);
                Fan(start);
                if(!painted && !guided)return;
                markings ??= PaintStream();
                while(markings.Count<start)markings.Add(default);
                var mark=guided?WalkGuide(road,-1,-1):
                    new Vector4((float)car,-1,-1,span.Class==StreetClass.Street?1.25f:2.25f);
                for(int j=0;j<4;j++)markings.Add(mark);
            }
            var finish=road.Rail ? Surface.Ballast : wood ? Surface.Planks : road.Finish;
            var pavement=road.Rail ? C(110,102,95) : wood ? C(162,119,76) : road.Stone;
            for(int k=0;k<panels;k++)
            {
                double a=length*k/panels,b=length*(k+1)/panels;
                Band(a,b,-car,car,RoadY,finish,pavement);
                // The fascia closes the two exposed deck edges down to its soffit.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    if(walk>0) Band(a,b,car*sign,half*sign,WalkY,
                        era<=3?Surface.Flags:Surface.Concrete,stone?C(205,190,162):C(195,193,181));
                    double edge=(half-.16)*sign;
                    Member(At(a,edge,-.5*slab+.06),At(b,edge,-.5*slab+.06),.32f,slab,side,cap);
                    Member(At(a,edge,1.08),At(b,edge,1.08),stone?.26f:.13f,.13f,rail,cap);
                    if(stone || !lowDetail)
                        Member(At(a,edge,stone?.49:.55),At(b,edge,stone?.49:.55),stone?.3f:.085f,
                            stone?.86f:.085f,side,cap);
                    if(road.Rail)Member(At(a,.75*sign,.115),At(b,.75*sign,.115),.105f,.11f,steel,cap);
                    if(!stone || k%2==0)
                        Member(At(a,edge,.015),At(a,edge,1.13),.16f,.16f,rail,cap);
                    if(k==panels-1)Member(At(b,edge,.015),At(b,edge,1.13),.18f,.18f,rail,cap);
                }
            }

            // Bank seats with flared wing walls, then intermediate caps and pile
            // groups. An odd number of openings keeps the main channel unobstructed.
            for(int end=0;end<=1;end++)
            {
                double x=end*length;
                var p=span.Start+dir*x;
                Beam(p-dir*.58,dir,1.16,2*half+.38,-.32f,.023f,side,cap);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    double w=(half-.16)*sign;
                    // Tuck the returns inside the existing kerb where an approach
                    // meets a side street. Never extend a wing into a crosswalk.
                    var tail=At(x+(end==0?1:-1)*Math.Min(1.5,length*.18),w+sign*.12,.27);
                    Member(At(x,w,.61),tail,.32f,.37f,side,cap);
                    Member(At(x,w,.02),At(x,w,1.25),.42f,.42f,side,cap);
                }
            }
            for(int j=1;j<span.Bays;j++)
            {
                double d=length*span.PierFraction(j);
                var at=span.Start+dir*d;
                float y=(float)span.Height(at);
                float column=stayed?1.7f:wood?.33f:1.08f;
                float bearing=Mathf.Max(.07f,y-slab-.36f);
                Beam(at-dir*(column*.74),dir,column*1.48,half*1.64,-.18f,.1f,side,cap);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var foot=at+across*(half*sign*.62);
                    Beam(foot-dir*(column*.5),dir,column,column,.03f,bearing,side,cap);
                }
                if(y>slab)Beam(at-dir*(column*.58),dir,column*1.16,2*half-.1,bearing,y-slab+.11f,side,cap);
            }

            if(stayed)
            {
                float h=Mathf.Clamp((float)length*.157f,14,47);
                var porcelain=C(231,226,207);
                var cable=C(204,210,205);
                for(int tower=1;tower<=2;tower++)
                {
                    double d=length*span.PierFraction(tower);
                    double foot=half+.12, head=half*.76;
                    var foundation=At(d,0,0);foundation.y=.1f;
                    Member(foundation-V(across*(foot+.55),0),foundation+V(across*(foot+.55),0),2.7f,.4f,side,cap);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var bottom=At(d,sign*foot,-.4);
                        var top=At(d,sign*head,h);
                        var toe=bottom; toe.y=.15f;
                        Member(toe,bottom,1.65f,1.4f,side,cap);
                        Member(bottom,top,1.42f,1.08f,cap,porcelain);
                        Member(top,top+Vector3.up*.54f,1.46f,1.1f,C(164,62,39),C(237,117,60));
                        for(int cableSide=-1;cableSide<=1;cableSide+=2)
                        for(int i=1;i<=7;i+=lowDetail?3:1)
                        {
                            bool inside=tower==1?cableSide>0:cableSide<0;
                            double run=length*(inside?.247:.218)*i/7;
                            var anchor=At(d+cableSide*run,sign*(half-.15),.25);
                            var eye=Vector3.Lerp(bottom,top,.51f+i*.062f);
                            Member(eye,anchor,.116f,.116f,cap,cable);
                        }
                    }
                    Member(At(d,-head,h-1.8),At(d,head,h-1.8),1.22f,1.4f,cap,porcelain);
                }
            }
            else if(span.Kind==CityBridgeKind.Truss || stone)
            {
                for(int bay=0;bay<span.Bays;bay++)
                {
                    double a=span.PierFraction(bay)*length;
                    double run=length*(span.PierFraction(bay+1)-span.PierFraction(bay));
                    int parts=stone?(lowDetail?6:12):Math.Max(4,(int)Math.Ceiling(run/(lowDetail?8:4)));
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        double edge=(half-.12)*sign;
                        for(int k=0;k<parts;k++)
                        {
                            double u0=(double)k/parts,u1=(k+1.0)/parts;
                            double x0=a+u0*run,x1=a+u1*run;
                            if(stone)
                            {
                                double rise=Math.Min(span.Rise,run*.18);
                                double Arch(double u)=>-.16-rise*(1-Math.Sqrt(Math.Max(0,4*u*(1-u))));
                                Member(At(x0,edge,Arch(u0)),At(x1,edge,Arch(u1)),.46f,.37f,side,cap);
                            }
                            else
                            {
                                double h=Math.Clamp(run*.13,2.5,6.7);
                                Member(At(x0,edge,h),At(x1,edge,h),.28f,.28f,steel,enamel);
                                Member(At(x0,edge,k%2==0?.3:h),At(x1,edge,k%2==0?h:.3),.17f,.19f,steel,enamel);
                                if(k%2==0)Member(At(x0,edge,.1),At(x0,edge,h),.23f,.28f,steel,enamel);
                                if(k+1==parts)Member(At(x1,edge,.1),At(x1,edge,h),.25f,.3f,steel,enamel);
                            }
                        }
                    }
                }
            }
        }
    }
}
