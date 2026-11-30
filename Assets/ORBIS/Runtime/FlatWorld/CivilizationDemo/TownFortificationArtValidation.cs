#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orbis.Flat;
using UnityEditor;
using UnityEngine;

namespace Orbis.Editor
{
    // Orthographic views of the actual vertex-coloured game geometry. Works with a null graphics device.
    public static partial class TownFortificationArtValidation
    {
        const string Output = "ValidationOutput/TownFortifications";
        const int Label = 113, W = 238, H = 132, Header = 32;
        static readonly Color32 paper = new Color32(34, 39, 40, 255), ink = new Color32(232, 226, 208, 255);

        [MenuItem("Tools/ORBIS/Civilization/Validate fortification tiers and render comparison")]
        public static void Run()
        {
            var registered = Directory.GetDirectories("Assets/EmpireCraft/Data/Locales/Cultures", "Culture_*")
                .Where(d => File.Exists(Path.Combine(d, "CultureRule.jsonc"))).Select(d => Path.GetFileName(d).Substring(8))
                .OrderBy(d => d, StringComparer.Ordinal).ToArray();
            if (registered.Length < 27) throw new InvalidDataException("Missing registered culture rules");
            var families = registered.Concat(new[] { "nomad_winter", "Neutral" }).ToArray();
            Directory.CreateDirectory(Output);
            CheckBreachBarriers();
            int width = Label + W * 3, height = Header + H * families.Length;
            for (int lod = 0; lod < 2; lod++)
            {
                bool regional = lod == 1;
                var pixels = new Color32[width * height];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = paper;
                Font(pixels,width,8,height-20,"CULTURE");
                for (int t = 0; t < 3; t++) Font(pixels,width,Label+t*W+6,height-20,"LEVEL "+(t+1));
                var gates = new HashSet<ulong>(); var curtains = new HashSet<ulong>();
                foreach (bool village in new[]{false,true})
                for (int tier=1; tier<=3; tier++)
                {
                    var staging = TownArchitecture.FortMesh(null,village,TownArchitecture.FortPart.GateScaffold,
                        2*TownFortifications.GateHalf,regional,tier);
                    if (ObstructsPassage(staging.vertices,staging.triangles,Matrix4x4.identity))
                        throw new InvalidDataException($"Construction obstructs the mounted passage. Tier {tier}, village={village}, regional={regional}");
                }
                for (int row = 0; row < families.Length; row++)
                {
                    string family = families[row];
                    int bottom = (families.Length - 1 - row) * H;
                    Font(pixels,width,7,bottom+H/2-4,family);
                    for (int tier = 1; tier <= 3; tier++)
                    {
                        var pieces = Example(family, false, tier, regional, .45f);
                        var gate = TownArchitecture.FortMesh(family,false,TownArchitecture.FortPart.Gatehouse,
                            2*TownFortifications.GateHalf,regional,tier);
                        var curtain = TownArchitecture.FortMesh(family,false,TownArchitecture.FortPart.Curtain,5f,regional,tier);
                        if (!gates.Add(Geometry(gate)) || !curtains.Add(Geometry(curtain)))
                            throw new InvalidDataException($"Undifferentiated wall or gate geometry: {family}, tier {tier}, regional={regional}");
                        ValidateGate(family,false,tier,regional);
                        ValidateGate(family,true,tier,regional);
                        TownWallWalkRegression.Geometry(family,false,tier,regional);
                        TownWallWalkRegression.Geometry(family,true,tier,regional);
                        CheckWallDamage(family,false,tier,regional,row);
                        CheckWallDamage(family,true,tier,regional,row);
                        var raster = new Card(W-3,H-3,15.9f);
                        foreach (var piece in pieces) raster.Draw(piece.mesh,piece.pose);
                        raster.Copy(pixels,width,Label+(tier-1)*W+1,bottom+1);
                    }
                }
                Save(regional?"fortifications-regional.png":"fortifications.png",width,height,pixels);
            }
            string[] examples = { "Huaxia", "Frankish", "Corporate" };
            var motions = new Color32[(Label+3*W)*(Header+3*H)];
            for(int i=0;i<motions.Length;i++) motions[i]=paper;
            int motionWidth=Label+3*W, motionHeight=Header+3*H;
            string[] headings={"CLOSED","HALFWAY","OPEN"};
            for(int stage=0;stage<3;stage++) Font(motions,motionWidth,Label+stage*W+6,motionHeight-20,headings[stage]);
            for(int i=0;i<examples.Length;i++)
            {
                int y=(2-i)*H;
                Font(motions,motionWidth,7,y+H/2-4,examples[i]);
                for(int stage=0;stage<3;stage++)
                {
                    var raster=new Card(W-3,H-3,15.9f);
                    foreach(var piece in Example(examples[i],false,3,false,stage*.5f)) raster.Draw(piece.mesh,piece.pose);
                    raster.Copy(motions,motionWidth,Label+stage*W+1,y+1);
                }
            }
            Save("gate-motion.png",motionWidth,motionHeight,motions);
            CheckDamagedRegionalSide();
            DrawWallDamage();
            Debug.Log($"Fortification art PASS | {registered.Length} registered cultures x 3 tiers, plus winter camp and fallback; near/regional, settlements/villages, intact gates, tiered fractures, traversable breaches, blocked remnants | {Path.GetFullPath(Output)}");
        }

        static IEnumerable<(Mesh mesh, Matrix4x4 pose)> Example(string family, bool village, int tier, bool regional, float opening)
        {
            var layout = TownFortifications.For(village);
            if (regional) yield return (TownArchitecture.FortSideMesh(family,village,0,tier),Matrix4x4.identity);
            else for(int i=0;i<TownFortifications.SectionsPerSide;i++)
            {
                var s=layout.Sections[i];
                yield return (TownArchitecture.FortSectionMesh(family,village,0,i,false,tier),Matrix4x4.Translate(Vector3.right*s.Center.x));
            }
            var leaf=TownArchitecture.FortMesh(family,village,TownArchitecture.FortPart.Leaf,0,regional,tier);
            for(int i=0;i<2;i++)
            {
                TownArchitecture.FortLeafPose(family,tier,i==0,opening,out var pos,out var rot);
                yield return (leaf, Matrix4x4.TRS(pos,rot,Vector3.one));
            }
        }

        static ulong Geometry(Mesh mesh)
        {
            // Exclude vertex colours and names: identical solids with different paint must fail.
            ulong h=14695981039346656037UL;
            foreach(var p in mesh.vertices)
            {
                h=(h^(uint)Mathf.RoundToInt(p.x*10000))*1099511628211UL;
                h=(h^(uint)Mathf.RoundToInt(p.y*10000))*1099511628211UL;
                h=(h^(uint)Mathf.RoundToInt(p.z*10000))*1099511628211UL;
            }
            return h;
        }

        static void ValidateGate(string family, bool village, int tier, bool regional)
        {
            Mesh door=TownArchitecture.FortMesh(family,village,TownArchitecture.FortPart.Leaf,0,regional,tier);
            var verts=door.vertices; var tris=door.triangles;
            Mesh frame=regional?TownArchitecture.FortSideMesh(family,village,1,tier):
                TownArchitecture.FortMesh(family,village,TownArchitecture.FortPart.Gatehouse,2*TownFortifications.GateHalf,false,tier);
            var frameV=frame.vertices; var frameT=frame.triangles;
            string name=family+" "+tier+(village?" rural":" urban")+(regional?" regional":" near");
            if (ObstructsPassage(frameV,frameT,Matrix4x4.identity))
                throw new InvalidDataException("Gatehouse intrudes into mounted clearance "+name);
            for(int sign=-1;sign<=1;sign+=2)
            {
                bool left=sign<0;
                Matrix4x4 Pose(float progress)
                {
                    TownArchitecture.FortLeafPose(family,tier,left,progress,out var p,out var q);
                    return Matrix4x4.TRS(p,q,Vector3.one);
                }
                var closed=Pose(0); var half=Pose(.5f); var open=Pose(1);
                if (ObstructsPassage(verts,tris,open))
                    throw new InvalidDataException("Open leaf intrudes into mounted clearance "+name);
                Vector3 tip=Vector3.right*TownFortifications.PortalHalf;
                float a=(half.MultiplyPoint3x4(tip)-closed.MultiplyPoint3x4(tip)).magnitude;
                float b=(open.MultiplyPoint3x4(tip)-half.MultiplyPoint3x4(tip)).magnitude;
                if(a<.30f||b<.30f) throw new InvalidDataException("Missing travel at mid-stroke "+name);
                for(float offset=.16f;offset<1.22f;offset+=.23f)
                {
                    float x=offset*sign;
                    if(Covers(frameV,frameT,Matrix4x4.identity,x)||!Covers(verts,tris,closed,x)||Covers(verts,tris,open,x))
                        throw new InvalidDataException("Blocked arch or invalid gate stop "+name+" x="+x);
                }
            }
            if(!regional) return;
            foreach(bool open in new[]{false,true})
            {
                var end=TownArchitecture.RegionalGateDoors(family,village,tier,open);
                if(Covers(end.vertices,end.triangles,Matrix4x4.identity,.59f)==open)
                    throw new InvalidDataException("Regional endpoint disagrees with live gates: "+name);
                if (open && ObstructsPassage(end.vertices,end.triangles,Matrix4x4.identity))
                    throw new InvalidDataException("Merged open leaves intrude into mounted clearance "+name);
            }
        }

        // Sweep the entire mounted rider and artillery cross section through the gate, including thin underside faces.
        internal static bool ObstructsPassage(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> indices, Matrix4x4 pose,
            float halfWidth = .86f)
        {
            const float bottom = .01f, top = 2.45f;
            const float middle = (top + bottom) * .5f, halfHeight = (top - bottom) * .5f;
            for (int i = 0; i < indices.Count; i += 3)
            {
                Vector2 a = pose.MultiplyPoint3x4(vertices[indices[i]]);
                Vector2 b = pose.MultiplyPoint3x4(vertices[indices[i + 1]]);
                Vector2 c = pose.MultiplyPoint3x4(vertices[indices[i + 2]]);
                if (Mathf.Max(a.x,Mathf.Max(b.x,c.x)) < -halfWidth || Mathf.Min(a.x,Mathf.Min(b.x,c.x)) > halfWidth ||
                    Mathf.Max(a.y,Mathf.Max(b.y,c.y)) < bottom || Mathf.Min(a.y,Mathf.Min(b.y,c.y)) > top) continue;
                a.y -= middle; b.y -= middle; c.y -= middle;
                bool Separated(Vector2 edge)
                {
                    Vector2 axis = new Vector2(-edge.y,edge.x);
                    float radius = halfWidth*Mathf.Abs(axis.x) + halfHeight*Mathf.Abs(axis.y);
                    float da = Vector2.Dot(axis,a), db = Vector2.Dot(axis,b), dc = Vector2.Dot(axis,c);
                    return Mathf.Min(da,Mathf.Min(db,dc)) > radius || Mathf.Max(da,Mathf.Max(db,dc)) < -radius;
                }
                if (!Separated(b-a) && !Separated(c-b) && !Separated(a-c)) return true;
            }
            return false;
        }

        static bool Covers(Vector3[] vertices,int[] indices,Matrix4x4 pose,float x)
        {
            Vector2 p=new Vector2(x,.86f);
            for(int i=0;i<indices.Length;i+=3)
            {
                Vector2 a=pose.MultiplyPoint3x4(vertices[indices[i]]);
                Vector2 b=(Vector2)pose.MultiplyPoint3x4(vertices[indices[i+1]])-a;
                Vector2 c=(Vector2)pose.MultiplyPoint3x4(vertices[indices[i+2]])-a;
                float det=b.x*c.y-b.y*c.x;
                if(Mathf.Abs(det)<.000001f)continue;
                var d=p-a;float u=(d.x*c.y-d.y*c.x)/det,v=(b.x*d.y-b.y*d.x)/det;
                if(u>=0&&v>=0&&u+v<=1)return true;
            }
            return false;
        }

        sealed class Card
        {
            readonly int w,h; readonly float scale;
            readonly Color32[] pixels; readonly float[] depth;
            static readonly Vector3 eye=new Vector3(.28f,.39f,-.88f).normalized;
            static readonly Vector3 right=Vector3.Cross(Vector3.up,-eye).normalized,up=Vector3.Cross(right,eye).normalized;
            static readonly Vector3 sun=new Vector3(-.40f,.8f,-.55f).normalized;
            internal Card(int width,int height,float pixelsPerMetre)
            {
                w=width;h=height;scale=pixelsPerMetre;
                pixels=new Color32[w*h];depth=new float[w*h];
                for(int i=0;i<pixels.Length;i++){pixels[i]=new Color32(48,55,54,255);depth[i]=float.NegativeInfinity;}
            }
            internal void Draw(Mesh mesh,Matrix4x4 matrix)
            {
                var v=mesh.vertices;var normals=mesh.normals;var colors=mesh.colors32;var t=mesh.triangles;
                for(int i=0;i<v.Length;i++)
                {
                    Vector3 p=matrix.MultiplyPoint3x4(v[i]);
                    v[i]=new Vector3(w*.5f+Vector3.Dot(p,right)*scale,h*.16f+Vector3.Dot(p,up)*scale,Vector3.Dot(p,eye));
                }
                for(int i=0;i<t.Length;i+=3)
                {
                    int n=t[i];var normal=matrix.MultiplyVector(normals[n]).normalized;
                    if(Vector3.Dot(eye,normal)<.0001f)continue;
                    var a=v[n];var b=v[t[i+1]];var c=v[t[i+2]];
                    int xmin=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
                    int xmax=Mathf.Min(w-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
                    int ymin=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
                    int ymax=Mathf.Min(h-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
                    b-=a;c-=a;float det=b.x*c.y-b.y*c.x;if(Mathf.Abs(det)<.000001f)continue;
                    float light=.55f+.45f*Mathf.Max(0,Vector3.Dot(normal,sun));var col=colors[n];
                    var painted=new Color32((byte)(col.r*light),(byte)(col.g*light),(byte)(col.b*light),255);
                    for(int y=ymin;y<=ymax;y++)for(int x=xmin;x<=xmax;x++)
                    {
                        float px=x+.5f-a.x,py=y+.5f-a.y,u=(px*c.y-py*c.x)/det,q=(b.x*py-b.y*px)/det;
                        if(u<0||q<0||u+q>1)continue;
                        int at=y*w+x;float z=a.z+u*b.z+q*c.z;
                        if(z<=depth[at])continue;depth[at]=z;pixels[at]=painted;
                    }
                }
            }
            internal void Copy(Color32[] dst,int stride,int x,int y)
            {
                for(int j=0;j<h;j++)Array.Copy(pixels,j*w,dst,(j+y)*stride+x,w);
            }
        }

        static readonly string[] glyphs={
            "0E11111F111111","1E11111E11111E","0E11101010110E","1E11111111111E","1F10101E10101F","1F10101E101010",
            "0E11101711110F","1111111F111111","0E04040404040E","0702020212120C","11121418141211","1010101010101F",
            "111B1515111111","11191915131311","0E11111111110E","1E11111E101010","0E11111115120D","1E11111E141211",
            "0F10100E01011E","1F040404040404","1111111111110E","11111111110A04","11111115151B11","11110A040A1111",
            "11110A04040404","1F01020408101F","040C040404040E","0E11010204081F","1E01010E01011E"};
        static void Font(Color32[] pixels,int stride,int x,int y,string label)
        {
            foreach(char ch in label.ToUpperInvariant())
            {
                int id=ch>='A'&&ch<='Z'?ch-'A':ch>='1'&&ch<='3'?26+ch-'1':-1;
                for(int j=0;j<7;j++)
                {
                    int row=id>=0?Convert.ToInt32(glyphs[id].Substring(j*2,2),16):ch=='_'&&j==6?31:0;
                    for(int i=0;i<5;i++)if((row&(16>>i))!=0)pixels[(y+6-j)*stride+x+i]=ink;
                }
                x+=6;
            }
        }
        static void Save(string file,int w,int h,Color32[] p)
        {
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
            try { tex.SetPixels32(p);tex.Apply();File.WriteAllBytes(Path.Combine(Output,file),tex.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }
    }
}
#endif
