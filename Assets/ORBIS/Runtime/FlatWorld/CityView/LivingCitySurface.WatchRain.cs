using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            // Duty uniforms use the same rain latch and cultural fabric as
            // the street population. A guard's hands are reserved for watch.
            internal void SentryRain(Matrix4x4 model,bool lit,int uniform)
            {
                if(!RainActive || GearQueue==null)return;
                var batch=soldiers[lit?1:0];
                if(batch==null || batch.Count==0)return;
                var pose=batch.Poses[batch.Count-1];
                var cloth=TownArchitecture.RainFabric(wardrobeFamily,RainEra);
                int tone=RainEra<2?0:RainEra>=5?6+(uniform&1):uniform&3;
                var head=model*assets.SocketPose(Socket.Head,pose)*Matrix4x4.Translate(new Vector3(.027f,1.6f,.005f));
                var chest=model*assets.SocketPose(Socket.Chest,pose)*Matrix4x4.Translate(new Vector3(.026f,1.307f,-.014f));
                GearQueue(RainMesh(RainPiece.Hat,cloth,tone),head);
                GearQueue(RainMesh(RainPiece.Mantle,cloth,tone),chest);
            }

            internal Matrix4x4 WatchGripAt(Matrix4x4 body,TownCrowdResident resident,bool left,bool gesture)
            {
                var bind=left ? new Vector3(-.211f,.771f,.012f) : new Vector3(.272f,.771f,.014f);
                var hand=body*assets.SocketPose(left?Socket.Left:Socket.Right,resident.Pose,gesture);
                // A hanging lantern keeps vertical under gravity even as the
                // wrist swings. Its anchor, however, follows the rig every frame.
                var pivot=hand.MultiplyPoint3x4(bind);
                return Matrix4x4.TRS(pivot,body.rotation,Vector3.one);
            }
        }
    }
}
