using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Style=Orbis.Flat.CityModernModels.ModernStyle;

namespace Orbis.Flat
{
    // One mesh per distinct lot design. Wall panes, planted terraces, parapets
    // and structural ribs share the street material and the same shadow pass.
    // Draft the nearest intersection at (+X,-Z), then reflect the entire
    // coordinate system (including normals and winding) to face the junction.
    internal sealed partial class CityLandmarkGeometry
    {
        sealed class Draft
        {
            internal readonly List<Vector3> points=new(4096), normals=new(4096);
            internal readonly List<Color32> colors=new(4096);
            internal readonly List<Vector2> uv=new(4096);
            internal readonly List<int> triangles=new(6144);
            internal void Clear()
            {
                points.Clear(); normals.Clear(); colors.Clear(); uv.Clear(); triangles.Clear();
            }
        }

        [ThreadStatic] static Draft scratch;
        readonly Draft art;
        readonly CityLandmarkSpec spec;
        readonly ResidentialStyle local;
        readonly float w,d,flipX,flipZ;
        readonly int variant,floors;
        // Five section profiles × four facade rhythms for the new families.
        // All LODs read the same pair, including cold skyline and portal jobs.
        float Profile=>variant<12?0:(variant-12)%5-2;
        float Rhythm=>variant<12?0:(variant-12)/5-1.5f;
        readonly bool medium,near,reverse;
        const int Cream=0xe3decd, Marble=0xf1ebdf, Coping=0xc1bcb0, Ash=0x8a9191,
            Granite=0x69737b, Slate=0x3b4d59, Ink=0x253643, Night=0x233a4b,
            Steel=0x758fa0, SteelLight=0xb0c3c7, Glass=0x568196, LightGlass=0x81b0bc,
            DeepGlass=0x355b73, Gold=0xc48f4d, Brass=0xe0bd73, Clay=0xa35943,
            Copper=0x52857d, Spruce=0x30674d, Lime=0x79a557, Moss=0x528448,
            Amber=0xf5b953, Ice=0xabdbeb, Vermilion=0xbc4d3e, Foam=0xf6f5e9;
        const float Tau=2*Mathf.PI;
        const int NightAccent=-192, DialFace=-212, MediaWall=-226;

        // A worker owns a reusable draft. Only numeric vertex data is produced
        // there; allocating and uploading the Unity Mesh stays on the main thread.
        internal sealed class Job
        {
            readonly Draft draft=new();
            internal CityLandmarkSpec Request { get; private set; }
            CityLandmarkGeometry ready;
            internal void Set(CityLandmarkSpec desc) => Request=desc;
            internal void Generate()
            {
                ready=new CityLandmarkGeometry(Request,draft);
                ready.Assemble();
            }
            internal Mesh Upload()=>ready.Upload(true);
        }

        internal CityLandmarkGeometry(CityLandmarkSpec s):this(s,scratch??=new Draft()){}
        CityLandmarkGeometry(CityLandmarkSpec s,Draft draft)
        {
            spec=s;
            local=ResidentialStyle.For(s.Family);
            art=draft;
            w=s.Width; d=s.Depth; floors=s.Floors; variant=s.Variant;
            medium=s.Level>0;
            near=s.Level>1;
            flipX=s.Corner is 2 or 3 ? -1:1;
            flipZ=s.Corner is 3 or 4 ? -1:1;
            reverse=flipX!=flipZ;
        }

        internal Mesh Build(bool discard=true)
        {
            Assemble();
            return Upload(discard);
        }

        void Assemble()
        {
            art.Clear();
            Box(0,0,0,w,.098f,d,spec.Industrial?0xbab3a7:0xc8c6bc);
            if(spec.Kind is CityBuildingKind.Rowhouse or CityBuildingKind.Market or CityBuildingKind.Store or CityBuildingKind.TradeMarket)
                ShopHouse();
            else switch(spec.Landmark)
            {
                case CityLandmarkKind.DecoTower: Deco();break;
                case CityLandmarkKind.HelixTower: Helix();break;
                case CityLandmarkKind.SkyBridge: Twins();break;
                case CityLandmarkKind.ForestTower: Forest();break;
                case CityLandmarkKind.OperaHouse: Opera();break;
                case CityLandmarkKind.Stadium: Arena();break;
                case CityLandmarkKind.Observatory: Observatory();break;
                case CityLandmarkKind.CornerScreen: Media();break;
                case CityLandmarkKind.RailHall: Terminal();break;
                default: Ordinary();break;
            }
        }
        Mesh Upload(bool discard)
        {
            var mesh=new Mesh {name=$"City {spec.Kind}/{spec.Landmark} {w}×{d} {floors}F {variant}:{spec.Corner} L{spec.Level}",
                hideFlags=HideFlags.DontSave};
            if(art.points.Count>65534)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(art.points);mesh.SetNormals(art.normals);
            mesh.SetColors(art.colors);mesh.SetUVs(0,art.uv);mesh.SetTriangles(art.triangles,0,true);
            if(discard)mesh.UploadMeshData(true);
            return mesh;
        }

        static int Fade(int rgb,float strength)
        {
            int Tone(int channel)=>Mathf.Clamp(Mathf.RoundToInt((channel&255)*strength),0,255);
            return Tone(rgb>>16)<<16|Tone(rgb>>8)<<8|Tone(rgb);
        }
        static int Pane(int k,bool shop=false)=>-(shop?512:256)-(k&247);

        void Vertex(Vector3 p,Vector3 n,Color32 color,float token,float u,float v)
        {
            art.points.Add(new Vector3(p.x*flipX,p.y,p.z*flipZ));
            art.normals.Add(n);
            art.colors.Add(color);
            art.uv.Add(token is MediaWall or DialFace?new Vector2(u,token+v):
                new Vector2(token==CityModernModels.RoofSurface?1:v,token));
        }

        // Wall: lower-left, upper-left, upper-right, lower-right. The facing
        // argument preserves correct solar normals even on a reflected shape.
        void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 e,int paint,Vector3 facing,
            int token=0,float u0=0,float u1=1)
        {
            Vector3 n=Vector3.Cross(b-a,c-a);
            if(n.sqrMagnitude<1e-8f)return;
            n=n.normalized;
            bool swap=Vector3.Dot(n,facing)<0;
            if(swap)n=-n;
            n=new Vector3(n.x*flipX,n.y,n.z*flipZ);
            if(token==0 && n.y>.3f && a.y>2.4f && b.y>2.4f && c.y>2.4f && e.y>2.4f)
                token=(int)CityModernModels.RoofSurface;
            int i=art.points.Count;
            // The glazing token is separate from the shop/office occupancy
            // index. It never changes the alpha encoded by the street pass.
            var rgba=new Color32((byte)(paint>>16),(byte)(paint>>8),(byte)paint,token<=-256?(byte)232:(byte)255);
            Vertex(a,n,rgba,token,u0,0);Vertex(b,n,rgba,token,u0,1);Vertex(c,n,rgba,token,u1,1);
            bool invert=reverse!=swap;
            art.triangles.Add(i);art.triangles.Add(i+(invert?2:1));art.triangles.Add(i+(invert?1:2));
            if(c==e || a==e)return;
            Vertex(e,n,rgba,token,u1,0);
            art.triangles.Add(i);art.triangles.Add(i+(invert?3:2));art.triangles.Add(i+(invert?2:3));
        }

        void Block(Vector3 centre,Vector3 x,Vector3 rise,Vector3 z,int paint,int top,int token=0)
        {
            Vector3 a=centre-x-z,b=centre+x-z,c=centre+x+z,e=centre-x+z;
            Panel(a,a+rise,b+rise,b,paint,-z,token);
            Panel(b,b+rise,c+rise,c,paint,x,token);
            Panel(c,c+rise,e+rise,e,paint,z,token);
            Panel(e,e+rise,a+rise,a,paint,-x,token);
            Panel(a+rise,b+rise,c+rise,e+rise,top,rise,token);
            if(centre.y>.011f)Panel(a,b,c,e,paint,-rise,token);
        }
        void Box(float x,float y,float z,float width,float height,float depth,int paint,int top=0,int token=0)
        {
            Block(new Vector3(x,y,z),Vector3.right*(width*.5f),Vector3.up*height,
                Vector3.forward*(depth*.5f),paint,top==0?paint:top,token);
        }

        void Beam(Vector3 a,Vector3 b,float thickness,int paint,int token=0)
        {
            Vector3 up=b-a;
            Vector3 axis=up.normalized;
            Vector3 tangent=Vector3.Cross(axis,Mathf.Abs(axis.y)>.98f?Vector3.forward:Vector3.up).normalized;
            var bitangent=Vector3.Cross(axis,tangent);
            float r=thickness*.5f;
            Block(a,tangent*r,up,bitangent*r,paint,paint,token);
        }
        void Band(Vector3 a,Vector3 b,float h,int paint,int token=0)
        {
            var lift=Vector3.up*h;
            Panel(a,a+lift,b+lift,b,paint,Vector3.Cross(lift,b-a),token);
        }
        static Vector3 Ring(float angle,float rx,float y,float rz)
            => new Vector3(Mathf.Cos(angle)*rx,y,Mathf.Sin(angle)*rz);

        void Drum(float x,float y,float z,float radius,float h,float end,int paint,
            int n=8,int token=0,float squeeze=1f)
        {
            var foot=new Vector3(x,y,z);
            var head=foot+Vector3.up*h;
            Vector3 a=foot+Vector3.right*radius,b=head+Vector3.right*end;
            for(int i=1;i<=n;i++)
            {
                float angle=i*Tau/n;
                Vector3 next=foot+Ring(angle,radius,0,radius*squeeze);
                Vector3 cap=head+Ring(angle,end,0,end*squeeze);
                Vector3 outwards=(a+next)*.5f-foot;
                if(end>.001f)
                {
                    Panel(a,b,cap,next,paint,outwards,token);
                    Panel(head,b,cap,cap,paint,Vector3.up,token);
                }
                else Panel(a,head,next,next,paint,outwards,token);
                if(y>.105f)Panel(foot,a,next,next,paint,Vector3.down,token);
                a=next;b=cap;
            }
        }
    }
}
