using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum StreetGear { Diadem, Pendant, Tiara, Cap, Satchel, Book, Pack, Order, Sash, Collar }

    public sealed partial class HanTownVillager
    {
        internal static int ResidentSkin(string culture,int style)
        {
            if (assets==null) return -1;
            assets.Model(culture,style,false,out _,out var pigment,out _);
            return (int)pigment.x;
        }

        internal enum Socket { Head, Chest, Waist, Left, Right }

        private sealed partial class SharedAssets
        {
            // Retain five transforms of the original Han RT civilian pose atlas,
            // 31 KiB total. Props use the same cross-fade as the GPU body.
            static readonly int[] SocketControls={242,18,22,27,32};
            Matrix4x4[] sockets;
            void ReadSockets(ReadOnlySpan<byte> bytes,int controls,int frames)
            {
                sockets=new Matrix4x4[frames*SocketControls.Length];
                for (int i=0;i<sockets.Length;i++)
                {
                    int bind=SocketControls[i%SocketControls.Length];
                    if (bind>=controls) throw new System.IO.InvalidDataException("Han RT attachment handle missing.");
                    int offset=(i/SocketControls.Length*controls+bind)*48;
                    Matrix4x4 m=Matrix4x4.identity;
                    for (int r=0;r<3;r++)
                        for (int c=0;c<4;c++) m[r,c]=BitConverter.ToSingle(bytes.Slice(offset+r*16+c*4,4));
                    sockets[i]=m;
                }
            }

            public Matrix4x4 SocketPose(Socket key,Vector4 pose,bool gestures=false)
            {
                if(gestures)return LabourPose.Attachment(pose,SocketControls[(int)key]);
                int i=(int)pose.y*SocketControls.Length+(int)key;
                if ((uint)i>=sockets.Length) return Matrix4x4.identity;
                var m=sockets[i];
                if (pose.x!=pose.y && pose.z<1f)
                {
                    int j=(int)pose.x*SocketControls.Length+(int)key;
                    if ((uint)j<sockets.Length)
                        for(int r=0;r<3;r++)m.SetRow(r,Vector4.LerpUnclamped(sockets[j].GetRow(r),m.GetRow(r),pose.z));
                }
                return m;
            }

            public Vector3 FitSocket(Vector3 point,int look)
            {
                if (look==0 || bodyShapes==null) return point;
                var vertex=new Vertex { Position=point, Normal=Vector3.up };
                ShapeVertex(ref vertex,look);
                return vertex.Position;
            }
        }

        internal sealed partial class StreetArt
        {
            readonly Dictionary<(StreetGear,bool),Mesh> gear=new Dictionary<(StreetGear,bool),Mesh>();
            internal Action<Mesh,Matrix4x4> GearQueue;
            internal int GearPieces;
            internal Vector3 CrownPosition;

            void ReleaseGear()
            {
                foreach(var mesh in gear.Values)RetireOutfit(mesh);
                gear.Clear();
                GearQueue=null;
            }

            void Dress(TownCrowdResident p,Matrix4x4 model,int fit,bool gestures,bool rain,bool mantle)
            {
                // A hood and cape occupy the head and shoulder sockets. An
                // umbrella leaves the chest free but owns the right hand.
                if(mantle)return;
                bool reigns=(p.Roles&LifeRole.Ruler)!=0;
                if (p.IsRoyal)
                {
                    if (!Modern) Wear(reigns?StreetGear.Diadem:StreetGear.Tiara,Socket.Head,new Vector3(.028f,1.608f,.012f));
                    Wear(Modern ? StreetGear.Sash : StreetGear.Collar,Socket.Chest,new Vector3(.027f,1.306f,-.005f));
                    if (reigns && !Modern && !rain && !gestures)
                        Wear(StreetGear.Order,Socket.Right,new Vector3(.284f,.788f,.025f));
                }
                else if (p.IsOfficial)
                {
                    if (!Modern) Wear(StreetGear.Cap,Socket.Head,new Vector3(.028f,1.606f,.008f));
                    Wear(StreetGear.Pendant,Socket.Chest,new Vector3(.124f,1.243f,.108f));
                }
                else if (p.IsScholar)
                {
                    if(!gestures)Wear(StreetGear.Book,Socket.Left,new Vector3(-.220f,.78f,.021f));
                    Wear(StreetGear.Satchel,Socket.Waist,new Vector3(.198f,.993f,-.041f));
                }
                else if(p.Roaming) Wear(StreetGear.Pack,Socket.Chest,new Vector3(.027f,1.08f,-.14f));

                void Wear(StreetGear kind,Socket bone,Vector3 bind)
                {
                    var key=(kind,Modern);
                    if (!gear.TryGetValue(key,out var piece))
                    {
                        piece=TownArchitecture.Wearable(kind,wardrobeFamily,Modern);
                        if (piece.isReadable)piece.UploadMeshData(true);
                        gear.Add(key,piece);
                    }
                    var point=assets.FitSocket(bind,fit);
                    var mat=model*assets.SocketPose(bone,p.Pose,gestures)*Matrix4x4.Translate(point);
                    if(kind==StreetGear.Diadem) CrownPosition=mat.GetColumn(3);
                    GearQueue(piece,mat);
                    GearPieces++;
                }
            }
        }
    }
}
