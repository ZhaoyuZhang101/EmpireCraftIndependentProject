using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // Small reusable, metre-authored pieces for the town. Only the completed mesh
    // goes to the GPU. There is no separate renderer or object per timber or tile.
    internal sealed class CityStreetCraft
    {
        readonly List<Vector3> vertices = new List<Vector3>(512);
        readonly List<Vector3> normals = new List<Vector3>(512);
        readonly List<Color32> colors = new List<Color32>(512);
        readonly List<int> indices = new List<int>(768);
        internal const int Masonry=1<<24, Light=2<<24, Leaves=3<<24, Water=4<<24, Grass=5<<24, LED=6<<24;
        internal static Color32 Ink(int c)
        {
            byte tag = (c >> 24) switch { 1 => 220, 2 => 160, 3 => 120, 4 => 80, 5 => 40, 6 => 16, _ => 255 };
            return new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,tag);
        }

        // Finish uploads independent GPU buffers. A caller building many
        // consecutive batches can retain just one set of managed arrays.
        internal int VertexCapacity=>vertices.Capacity;
        internal int IndexCount=>indices.Count;
        internal CityInteriorAisles SurveyRoom(AstarPath engine,Vector3 scale,int sides,int first)=>
            new(engine,scale,sides,vertices,indices,first);
        internal void Clear()
        {
            vertices.Clear();
            normals.Clear();
            colors.Clear();
            indices.Clear();
        }

        internal Mesh Finish(string name,bool discard=true)
        {
            var m = new Mesh { name=name, hideFlags=HideFlags.DontSave };
            if (vertices.Count > 65534) m.indexFormat=IndexFormat.UInt32;
            m.SetVertices(vertices); m.SetNormals(normals); m.SetColors(colors);
            m.SetTriangles(indices,0,true);
            if(discard)m.UploadMeshData(true);
            return m;
        }

        // Bake handed variants before uploading. A negative instance scale
        // would reverse the visible faces under the street material's culling.
        internal void MirrorLocalX(int firstIndex=0)
        {
            // Face writes its own vertices. A recorded triangle boundary
            // therefore also marks the start of a separately handed room.
            if(firstIndex==indices.Count)return;
            for(int i=indices[firstIndex];i<vertices.Count;i++)
            {
                var p=vertices[i];p.x=-p.x;vertices[i]=p;
                var n=normals[i];n.x=-n.x;normals[i]=n;
            }
            for(int i=firstIndex;i<indices.Count;i+=3)
            {
                int other=indices[i+1];
                indices[i+1]=indices[i+2];indices[i+2]=other;
            }
        }

        internal void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int color)
        {
            int k=vertices.Count;
            var n=Vector3.Cross(b-a,c-a).normalized;
            var col=Ink(color);
            if (n.sqrMagnitude < .01f) return;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            colors.Add(col); colors.Add(col); colors.Add(col);
            normals.Add(n); normals.Add(n); normals.Add(n);
            indices.Add(k); indices.Add(k+1); indices.Add(k+2);
            if (c==d || d==a) return;
            vertices.Add(d); colors.Add(col); normals.Add(n);
            indices.Add(k); indices.Add(k+2); indices.Add(k+3);
        }

        // x,z centre, y at the foot. The sides stay planar under a taper.
        internal void Box(float x,float y,float z,float w,float h,float d,int col,
            float widthAtTop=-1,float depthAtTop=-1)
        {
            var o=new Vector3(x,y,z);
            Solid(o,o+Vector3.up*h,
                Vector3.right*(w*.5f),Vector3.forward*(d*.5f),
                Vector3.right*((widthAtTop<0?w:widthAtTop)*.5f),
                Vector3.forward*((depthAtTop<0?d:depthAtTop)*.5f),col);
        }

        internal void Beam(Vector3 start,Vector3 end,float w,float d,int col)
        {
            var dir=(end-start).normalized;
            if (dir.sqrMagnitude<.5f) return;
            var x=Vector3.Cross(dir,Mathf.Abs(dir.z)<.96f?Vector3.forward:Vector3.up).normalized;
            var z=Vector3.Cross(x,dir)*(.5f*d);
            x*=.5f*w;
            Solid(start,end,x,z,x,z,col);
        }

        void Solid(Vector3 lo,Vector3 hi,Vector3 x,Vector3 z,Vector3 u,Vector3 v,int col)
        {
            var a=lo-x-z; var b=lo+x-z; var c=lo+x+z; var d=lo-x+z;
            var A=hi-u-v; var B=hi+u-v; var C=hi+u+v; var D=hi-u+v;
            Face(a,A,B,b,col); Face(b,B,C,c,col); Face(c,C,D,d,col); Face(d,D,A,a,col);
            Face(A,D,C,B,col); Face(a,b,c,d,col);
        }

        internal void Drum(float x,float y,float z,float r,float h,float cap,int col,int sides=8,int alt=0)
        {
            var o=new Vector3(x,y,z);
            var t=o+Vector3.up*h;
            var v=Vector3.right;
            for (int i=1;i<=sides;i++)
            {
                float angle=i*(2*Mathf.PI/sides);
                var u=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                var a=o+v*r; var b=o+u*r; var A=t+v*cap; var B=t+u*cap;
                int c=alt!=0 && i%2==0 ? alt : col;
                if (cap>0)
                {
                    Face(a,A,B,b,c);
                    Face(t,B,A,A,col);
                }
                else Face(a,t,b,b,c);
                v=u;
            }
        }
        internal void Rim(float x,float y,float z,float r,float width,float height,int col,int sides=12)
        {
            var last=new Vector3(x+r,y,z);
            for (int i=1;i<=sides;i++)
            {
                float a=i*(2*Mathf.PI/sides);
                var next=new Vector3(x+r*Mathf.Cos(a),y,z+r*Mathf.Sin(a));
                var u=(next-last).normalized;
                var right=Vector3.Cross(Vector3.up,u)*(.5f*width);
                var v=Vector3.up*(.5f*height);
                Solid(last-u*(width*.16f),next+u*(width*.16f),right,-v,right,-v,col);
                last=next;
            }
        }
    }
}
