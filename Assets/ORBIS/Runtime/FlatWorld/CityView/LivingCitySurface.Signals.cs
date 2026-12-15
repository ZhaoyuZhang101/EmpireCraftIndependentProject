using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Mesh[] signalModels;
        Mesh SignalModel(SignalArt.Part part,bool detail)
        {
            signalModels??=new Mesh[(int)SignalArt.Part.Count*2];
            int index=(int)part+(detail?(int)SignalArt.Part.Count:0);
            if(!signalModels[index])
            {
                BuiltModel();
                signalModels[index]=SignalArt.Make(part,detail);
            }
            return signalModels[index];
        }

        void ReleaseSignals()
        {
            ReleaseLightRail();
            ReleasePlatforms();
            if(signalModels!=null)foreach(var m in signalModels)
            {
                if(!m)continue;
                groups.Remove(m);
                ReleaseModel(m);
            }
            signalModels=null;
            StreetSignals=null;
        }

        void DrawSignals()
        {
            if(StreetSignals==null || frame.PixelsPerMetre<2.8f)return;
            bool detail=frame.PixelsPerMetre>=13;
            var arms=StreetSignals.Arms;
            for(int i=0;i<arms.Count;i++)
            {
                var a=arms[i];
                var position=new Vector3(a.Pole.x,2.9f,a.Pole.y);
                var opposite=new Vector3(a.OppositePole.x,1.4f,a.OppositePole.y);
                bool main=frame.Visible(position,5.5f),far=a.HasCrossing && frame.Visible(opposite,1.7f);
                if(!main && !far)continue;
                var axis=new Vector3(a.Inbound.x,0,a.Inbound.y);
                var walk=a.Walk(streetTime);
                var ped=!a.HasCrossing || walk==CityStreetSignals.Pedestrian.Flashing && Mathf.Repeat(streetTime,.8f)>.44f ? null :
                    SignalModel(walk==CityStreetSignals.Pedestrian.Red?SignalArt.Part.Stand:SignalArt.Part.Walk,detail);
                if(main)
                {
                    position.y=0;
                    var post=Matrix4x4.TRS(position,Quaternion.LookRotation(axis),Vector3.one);
                    Enqueue(SignalModel(a.HasCrossing?SignalArt.Part.Mast:SignalArt.Part.MotorOnly,detail),post);
                    var light=(SignalArt.Part)((int)SignalArt.Part.Red+(int)a.Light(streetTime));
                    Enqueue(SignalModel(light,detail),post);
                    if(ped)Enqueue(ped,post);
                }
                if(far)
                {
                    opposite.y=0;
                    var post=Matrix4x4.TRS(opposite,Quaternion.LookRotation(-axis),Vector3.one);
                    Enqueue(SignalModel(SignalArt.Part.Post,detail),post);
                    if(ped)Enqueue(ped,post);
                }
            }
        }

        internal CityStreetSignals StreetSignals { get; private set; }
        internal bool SignalStopsWalker(Vector2 kerb,Vector2 across)
        {
            if(HasSurfaceTram && TramCrossing(kerb,across))return true;
            var arm=StreetSignals?.FindWalk(kerb,across);
            return arm!=null && arm.Walk(streetTime)!=CityStreetSignals.Pedestrian.Green;
        }

        internal bool SignalPostNear(CityPoint point,double radius)
        {
            if(StreetSignals==null)return false;
            var p=new Vector2((float)point.X,(float)point.Y);
            for(int i=0;i<StreetSignals.Arms.Count;i++)
            {
                var arm=StreetSignals.Arms[i];
                if((arm.Pole-p).sqrMagnitude<=radius*radius || arm.HasCrossing && (arm.OppositePole-p).sqrMagnitude<=radius*radius)
                    return true;
            }
            return false;
        }
    }
}
