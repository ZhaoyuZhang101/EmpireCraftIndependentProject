using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        int priorRailState,priorLine;
        MetroCall concourse;
        bool InConcourse=>OpenRoom!=null && interiorUse is CityInteriorUse.Station or CityInteriorUse.Metro;
        bool ViewingRail=>InConcourse && (interiorUse==CityInteriorUse.Station || metro==null);

        Chore DockDuty()
        {
            float time=DispatchRun;
            var landing=new CityInteriorMotion.Landing(time);
            float progress=landing.Carry-landing.Empty;
            float x=Mathf.Lerp(1.011f,-2.958f,progress);
            float z=Mathf.Lerp(.105f,-.975f+.543f/RoomScale.z,progress);
            if(time>.81f)return new(x,z,landing.Heading,LabourCycle.None,"返回泊位",walking:true);
            return new(x,z,landing.Heading,LabourCycle.PushStep,time<.355f?"等候靠岸":
                time<.512f?"接收渔获":time<.731f?"搬运鱼筐":"交接分拣",following:true);
        }

        void DrawHarbour(bool active,float seconds)
        {
            StorageRack(true,2.772f,-2.887f,2);
            float u=active?DispatchRun:.46f;
            var job=new CityInteriorMotion.Landing(u);
            float dock=job.Moored;
            var ferry=new Vector3(Mathf.Lerp(-2.628f,-.517f,dock),.116f+.03f*Mathf.Sin(seconds*2.36f),
                2.577f-.493f*dock);
            var tilt=Quaternion.Euler(1.687f*Mathf.Sin(seconds*2.061f),0,.912f*Mathf.Cos(seconds*1.849f));
            Put(Piece.Ferry,ferry,tilt,Vector3.one);
            if(active)
            {
                // The wake trails each strake and slackens at the berth.
                for(int n=0;n<3;n++)
                {
                    float time=Mathf.Repeat(seconds*.547f+n*.333f,1);
                    float span=(.163f+.662f*(1-dock))*Mathf.Sin(Mathf.PI*time);
                    if(span<.036f)continue;
                    float x=ferry.x+(u>.638f?1:-1)*(1.261f+time*.219f);
                    var where=new Vector3(x,.053f,ferry.z+.694f+.246f*time);
                    Put(Piece.Wake,where,Quaternion.Euler(0,u>.638f?180:0,0),
                        new Vector3(span,1,.51f*span));
                }
            }
            float tied=CityInteriorMotion.Ease(.307f,.349f,u)-CityInteriorMotion.Ease(.589f,.633f,u);
            if(tied>.01f)
            {
                var post=new Vector3(-1.783f,.502f,1.173f);
                var cleat=ferry+tilt*new Vector3(-1.289f,.602f,-.654f);
                Link(Piece.Hawser,post,Vector3.Lerp(post,cleat,tied));
            }
            if(!active)return;
            var aboard=ferry+tilt*new Vector3(1.529f,.537f,-.204f);
            var table=new Vector3(-2.959f,.773f,-.976f);
            var basket=aboard;
            var turn=tilt;
            if(u<.81f && OnTask(0,LabourCycle.Push))
            {
                ref var carrier=ref staff[0];
                var facing=Quaternion.Euler(0,carrier.Yaw,0);
                LabourPose.Grip(carrier.Task,LabourPose.Playback(carrier.Task,carrier.Stride),out var grip,out _);
                var palm=facing*grip;
                var centre=carrier.At+new Vector3(palm.x/RoomScale.x,palm.y-.148f,palm.z/RoomScale.z);
                basket=Vector3.Lerp(aboard,centre,job.Reach)+Vector3.up*(.936f*job.Reach*(1-job.Reach));
                basket=Vector3.Lerp(basket,table,job.Pass);
                turn=Quaternion.Slerp(tilt,facing,job.Reach);
            }
            else if(u>=.81f)
            {
                float remaining=1-Ease(.846f,.943f,u);
                if(remaining<=.01f)return;
                basket=table+Vector3.down*(.231f*(1-remaining));
                turn=Quaternion.Euler(0,180,0);
            }
            Put(Piece.FishBasket,basket,turn,Vector3.one);
        }

        void AdvanceConcourse(int people)
        {
            InteriorFlour=default;
            bool intercity=ViewingRail && MainlineDwell;
            bool open=people>0 && (intercity || InteriorMinute>=interiorRecipe.Open && InteriorMinute<interiorRecipe.Close);
            concourse=interiorUse==CityInteriorUse.Metro?MetroAt(OpenRoom):default;
            // A closed subway still has an assigned line. Fall back to a
            // railway only in a city without a surveyed underground route.
            if(!concourse.Linked && ViewingRail && ServingRail)
                concourse=new MetroCall(0,0,open,rail.Passengers,rail.Departures,
                    rail.Centre-rail.Platform,rail.Doors?rail.Pause:0);
            int state=!concourse.Linked?0:!open || !concourse.Active?1:concourse.Doors?3:2;
            int count=state<2?0:concourse.Passengers,departures=concourse.Departures;
            int call=intercity?System.HashCode.Combine(mainline.Run.From,mainline.Run.To,mainline.Run.DepartureDay):-1;
            if(lastMinute==InteriorMinute && lastCall==call && priorRailState==state && priorLine==concourse.Line &&
                lastInput==count && lastMade==departures)return;
            lastMinute=InteriorMinute;priorRailState=state;lastInput=count;lastMade=departures;
            priorLine=concourse.Line;lastCall=call;
            string time=$"{InteriorMinute/60:00}:{InteriorMinute%60:00}";
            string task=state switch
            {
                0=>"线路未开通",1=>"已收班",2=>"检票候车",
                _=>(intercity?StationBoarding:(departures&1)==0)?"检票上车":"引导换乘"
            };
            interiorStatus=time+" · "+interiorRecipe.Job+" · "+task;
            // Read the already running train. A concourse or a ticket
            // gallery must not count a second fictional hourly timetable.
            interiorShift=new CityInteriorShift(count,0,departures,departures,state>=2,state>=2,0);
            if(intercity){interiorProcess=MainlineSummary();return;}
            string line=concourse.Line==0?"市郊铁路":concourse.Line+" 号线 · 第 "+(concourse.Station+1)+" 站";
            interiorProcess=!concourse.Linked?"等待线路连通":line+" · 车上 "+count+" 人 · 本站已发 "+departures+" 班";
        }

        Chore ConcourseTask(int i)
        {
            bool boarding=ViewingRail && MainlineDwell?StationBoarding:(concourse.Departures&1)==0;
            float elapsed=concourse.Doors?CityStreetRail.StationDwell-concourse.Pause:0;
            var p=new CityInteriorMotion.Passenger(i-1,elapsed,boarding);
            // On the ticket gallery passengers head into the stair portal,
            // while the train and actual coach doors remain on the platform.
            float y=roomLevel==1?p.Height:.017f+.485f*Mathf.InverseLerp(1.258f,2.293f,p.Z);
            return new(p.X,p.Z,p.Turn,LabourCycle.None,
                p.Walking ? boarding?"过闸乘车":"到站换乘":"排队候车",y,p.Walking,p.Inside,true);
        }

        void DrawConcourse()
        {
            if(roomLevel!=1 || !interiorShift.Open || !concourse.Active || concourse.Travel>=CityStreetRail.HalfTrain)return;
            float offset=9.155f*concourse.Offset/CityStreetRail.HalfTrain;
            const float centre=1.879f;
            float gap=concourse.Doors?CityInteriorMotion.Doorway(CityStreetRail.StationDwell-concourse.Pause):0;
            void Span(Piece piece,float x,float width,bool leaf=false)
            {
                // Clip the leading and trailing slice only. The windows,
                // vehicle and door pair move together during approach.
                float a=Mathf.Max(-4.697f,offset+x-width*.5f);
                float b=Mathf.Min(4.697f,offset+x+width*.5f);
                if(b-a<.004f)return;
                var at=new Vector3((a+b)*.5f,leaf?.307f:.137f,leaf?1.792f:2.674f);
                Put(piece,at,Quaternion.identity,new Vector3(b-a,1,1));
            }
            Span(Piece.Carriage,0,.893f);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Span(Piece.Carriage,sign*.8965f,.9f);
                Span(Piece.CarVestibule,sign*centre,1.065f);
                Span(Piece.Carriage,sign*2.787f,.751f);
                Span(Piece.Carriage,sign*3.538f,.751f);
                Span(Piece.CarCab,sign*4.185f,.543f);
                for(int half=-1;half<=1;half+=2)
                    Span(Piece.SlidingDoor,sign*centre+half*(.26625f+.531f*gap),.5325f,true);
            }
        }
    }
}
