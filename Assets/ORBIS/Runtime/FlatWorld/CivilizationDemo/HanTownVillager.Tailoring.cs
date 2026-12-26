using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // Twenty cuts per sex, trade and period. The appearance ticket survives
        // census ordering, migration, zoom, rain and the choice of activity.
        internal const int TailoringCount=20;

        internal static int TailoringFor(uint appearance)=>
            (int)(TownCrowdResident.Hash(appearance^0x837ac52bu)%TailoringCount);

        // The existing civilian palette has 187 rows. Keep its address in the
        // low byte. All 24 bits are exact in the existing instanced float and
        // require no new texture or per-resident buffers in the shadow passes.
        // Codes in HanTailoring.cginc use 5 bits for the pattern (zero is the
        // legacy outfit), 3 for period, 4 for trade and the four fitting flags.
        internal static float TailoringTicket(float dye,TownCrowdResident r,int era,
            bool covered=false,bool overcoat=false,bool seated=false)=>
            TailoringTicket(dye,r.Appearance,r.Profession,r.Female,era,covered,overcoat,seated);

        static float TailoringTicket(float dye,uint seed,TownProfession trade,bool female,int era,
            bool covered,bool overcoat=false,bool seated=false)
        {
            int ticket=(1+TailoringFor(seed)) | (Mathf.Clamp(era,0,5)<<5) |
                ((int)trade<<8) | (female?4096:0) | (covered?8192:0) |
                (overcoat?16384:0) | (seated?32768:0);
            return ((int)dye&255) | (ticket<<8);
        }

        private sealed partial class SharedAssets
        {
            // All the new tailoring travels in the original six close meshes.
            // Each row defines an elliptical ring in the same bind pose as
            // its neighbours. The shader cuts it to length before posing it.
            // Only the low-detail wardrobe used to have a basket, forcing a
            // porter to swap body shape, hair and clothes on each pickup.
            const int TrimPoints=12*4 + 12*4 + 8*3*2 + 10*4 + 10*4 + 6*3*2;
            const int TrimIndices=6*(12*3 + 12*3 + 8*2*2 + 10*3 + 10*3 + 6*2*2);

            void AddTailoring(int shape,Vector3[] points,Vector3[] normals,List<Vector4> parts,
                List<Vector4> fabric,int[] triangles,int index)
            {
                int first=parts.Count;
                void Ring(int bone,int kind,int tone,int n,float level,float x,float y,float z,
                    float width,float depth,float slope=0)
                {
                    int start=parts.Count;
                    for(int i=0;i<n;i++)
                    {
                        float a=i*(2*Mathf.PI/n),s=Mathf.Sin(a),c=Mathf.Cos(a);
                        var v=new Vertex
                        {
                            Position=new Vector3(x+s*width,y,z+c*depth),
                            Normal=new Vector3(s,slope,c).normalized
                        };
                        if(shape!=0)ShapeVertex(ref v,shape);
                        int j=start+i;
                        points[j]=v.Position;
                        normals[j]=v.Normal;
                        parts.Add(new Vector4(bone,tone,tone,kind));
                        fabric.Add(new Vector4(s,c,level,bone==26?-1:1));
                        if(level==0)continue;
                        int k=start+(i+1)%n;
                        triangles[index++]=j-n; triangles[index++]=k-n; triangles[index++]=k;
                        triangles[index++]=j-n; triangles[index++]=k; triangles[index++]=j;
                    }
                }

                // Turned edge, panel, raised neck and lining.
                Ring(18,20,6,12,0,.026f,1.292f,-.005f,.203f,.159f,.65f);
                Ring(18,20,6,12,.15f,.026f,1.308f,-.005f,.207f,.161f,.65f);
                Ring(18,20,6,12,.86f,.026f,1.409f,-.005f,.094f,.099f,.9f);
                Ring(18,20,6,12,1,.026f,1.421f,-.005f,.068f,.074f,.9f);

                // Broad woven sash or leather belt. Close the upper edge into
                // the waist instead of leaving an open tube in overhead views.
                Ring(19,21,13,12,0,.026f,.987f,0,.177f,.148f);
                Ring(19,21,13,12,.25f,.026f,.998f,0,.184f,.154f);
                Ring(19,21,13,12,.82f,.026f,1.042f,0,.181f,.152f);
                Ring(19,21,13,12,1,.026f,1.052f,0,.141f,.102f,.85f);
                for(int side=-1;side<=1;side+=2)
                {
                    int arm=side<0?26:31;
                    float x=side<0?-.202f:.264f;
                    Ring(arm,22,7,8,0,x,.823f,.004f,.058f,.061f);
                    Ring(arm,22,7,8,.68f,x-side*.005f,.881f,.001f,.064f,.066f);
                    Ring(arm,22,7,8,1,x-side*.009f,.899f,0,.047f,.053f,.7f);
                }

                // Hair is on the head transform, including the knot/parting.
                // The open underside lies inside the authored skull.
                Ring(242,23,5,10,0,.029f,1.599f,-.024f,.079f,.092f);
                Ring(242,23,5,10,.38f,.029f,1.646f,-.024f,.106f,.113f,.18f);
                Ring(242,23,5,10,.78f,.029f,1.684f,-.024f,.072f,.083f,.58f);
                Ring(242,23,5,10,1,.029f,1.701f,-.024f,0,0,1.3f);

                // The basket, rim and bail share the right-hand transform.
                Ring(32,19,10,10,0,.344f,.471f,.025f,0,0,-1);
                Ring(32,19,10,10,.14f,.344f,.476f,.025f,.088f,.083f);
                Ring(32,19,10,10,.88f,.344f,.637f,.025f,.126f,.109f);
                Ring(32,19,10,10,1,.344f,.661f,.025f,.129f,.111f);
                for(int side=-1;side<=1;side+=2)
                {
                    Ring(32,19,13,6,0,.344f,.647f,.025f+side*.10f,.013f,.013f);
                    Ring(32,19,13,6,.5f,.318f,.745f,.019f+side*.081f,.012f,.012f);
                    Ring(32,19,13,6,1,.273f,.770f,.014f,.012f,.012f);
                }
                if(first+TrimPoints!=parts.Count || triangles.Length!=index)
                    throw new InvalidOperationException("Invalid resident tailoring topology.");
            }
        }
    }
}
