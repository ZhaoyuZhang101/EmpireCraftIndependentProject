using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal sealed class FieldHand
        {
            internal FarmPlot Plot;
            internal TownCrowdResident Person;
            internal CityStreetPaths.WorkRoute Route;
            internal CityStreetPaths Network;
            internal int Tree;
            internal Vector2 Aim,Stance;
            internal bool Direct;
        }
        readonly FieldHand[] fieldHands=new FieldHand[CityFarm.MaxCrew];
        internal int HandsDrawn {get;private set;}
        internal int FieldJourneys {get;private set;}
        internal int FieldAstar {get;private set;}

        void ReleaseFieldHands()
        {
            Array.Clear(fieldHands,0,fieldHands.Length);
            FieldJourneys=FieldAstar=HandsDrawn=0;
        }

        // Includes the two off-graph legs between a street node and a field
        // or a loading bay. No blanket river exemption for the nearest node.
        bool BlockedFieldLeg(CityPoint a,CityPoint b) =>
            SealedByWall(a,b) || !Town.IsPassableUrbanSegment(Plane(a),Plane(b),plan.Layout);

        void AimFieldShift(FieldHand hand,FarmPlot plot,CityFarm land)
        {
            bool atTree=plot.Task==FarmTask.Clear;
            bool atStone=plot.Task==FarmTask.GatherStone;
            var face=Plane(plot.Target);
            var dock=Plane(land.Depot);
            var line=(dock-face).normalized;
            if(atTree)
            {
                var fall=Plane(plot.Centre)-face;
                if(fall.sqrMagnitude>1.25f)line=-fall.normalized;
                if(line.sqrMagnitude<.25f)line=-SightAhead;
            }
            if(line==Vector2.zero)line=Plane(plot.Axis);
            hand.Aim=face;
            hand.Stance=atTree ? face+line*.97f : atStone ? face+line*.58f : face;
            hand.Network=routes;hand.Plot=plot;hand.Tree=plot.TreeKey;
            hand.Direct=false;hand.Route=null;
            if(routes==null)return;
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null)return;
            var leg=new CityStreetPaths.WorkRoute{Stance=hand.Stance,Resource=face};
            if(routes.WorkTo(access,leg,dock,plot.Worker,BlockedFieldLeg,true))
            {
                hand.Route=leg;FieldAstar++;
            }
            // Two doors sharing a yard can be closer to each other than to
            // the first graph node. Never cut through a building or a wall.
            hand.Direct=!access.Parcels.Blocked(OnLot(dock),OnLot(hand.Stance),.24) &&
                !SealedByWall(OnLot(dock),OnLot(hand.Stance)) && Town.IsUrbanDrySegment(dock,hand.Stance);
        }

        void DrawFieldHands()
        {
            HandsDrawn=0;
            foreach(var hand in fieldHands)if(hand?.Person!=null)hand.Person.Drawn=false;
            var land=Town?.Cropland;
            if(land==null || actors==null || Town.IsNight || Town.UnderSiegeBlockade ||
                frame.PixelsPerMetre<2.8f || routes==null || PlannedParcels==0 && !frame.Visible(P(land.Depot),240))return;
            for(int order=0;order<land.OrderCount;order++)
            {
                var plot=land.OrderAt(order);
                int id=plot.Worker;
                if(id<0 || id>=Town.FieldHands)continue;
                if(LabourersDrawn+WalkersDrawn+PortersDrawn+DriversDrawn>=actors.Limit)break;
                var grower=Town.FarmResident(id);
                if(grower==null)continue;
                var hand=fieldHands[id];
                if(hand==null || hand.Person.Person.Id!=grower.Index || hand.Person.Name!=grower.Name)
                {
                    var identity=new TownResidentIdentity(site.Key,grower.Index);
                    uint appearance=FMath.Hash(unchecked((uint)site.Key*0x9e3779b9u+(uint)grower.Index*0x6a09e667u));
                    hand=fieldHands[id]=new FieldHand{Person=new TownCrowdResident(grower,appearance,identity.Female)};
                }
                if(hand.Network!=routes || hand.Plot!=plot || hand.Tree!=plot.TreeKey ||
                    (hand.Aim-Plane(plot.Target)).sqrMagnitude>.01f)AimFieldShift(hand,plot,land);
                var person=hand.Person;
                person.Carrying=false;
                var feet=hand.Stance;
                var facing=hand.Aim-feet;
                float stage=(float)plot.Fraction;
                var action=LabourCycle.None;
                bool walk=false;
                switch(plot.Phase)
                {
                    case FarmPhase.Outbound:
                    case FarmPhase.Returning:
                    case FarmPhase.Unloading:
                        bool departing=plot.Phase==FarmPhase.Outbound;
                        float travel=departing?stage:plot.Phase==FarmPhase.Unloading?0:1-stage;
                        if(hand.Route?.Length>.05f)
                        {
                            feet=hand.Route.Sample(travel,out facing);
                            if(!departing)facing=-facing;
                        }
                        else if(hand.Route?.Complete!=false && hand.Direct)
                        {
                            var dock=Plane(land.Depot);
                            feet=Vector2.Lerp(dock,hand.Stance,travel);
                            facing=departing?hand.Stance-dock:dock-hand.Stance;
                        }
                        else continue;
                        walk=plot.Phase!=FarmPhase.Unloading;
                        if(!walk)action=LabourCycle.Hoist;
                        person.Carrying=!plot.Cargo.IsEmpty && (walk || stage<.7f);
                        break;
                    case FarmPhase.Lifting:action=LabourCycle.Hoist;break;
                    case FarmPhase.Picking:action=LabourCycle.Pick;break;
                    case FarmPhase.Felling:action=LabourCycle.Fell;break;
                    case FarmPhase.Grubbing:action=LabourCycle.Till;break;
                    case FarmPhase.Tilling:
                    case FarmPhase.Sowing:
                    case FarmPhase.Reaping:
                        bool reverse=plot.Phase==FarmPhase.Sowing;
                        feet=Plane(land.Pass(plot,reverse?1-stage:stage,out var bearing));
                        facing=Plane(bearing)*(reverse?-1:1);
                        action=plot.Phase==FarmPhase.Sowing?LabourCycle.Sow:
                            plot.Phase==FarmPhase.Reaping?LabourCycle.Reap:LabourCycle.Till;
                        break;
                    default:continue;
                }
                var leg=new Vector3(feet.x,.07f+(float)plan.Layout.BridgeHeight(OnLot(feet)),feet.y);
                if(!frame.Visible(leg,2.4f))continue;
                if(facing.sqrMagnitude<.0001f)facing=Vector2.up;
                var matrix=Matrix4x4.TRS(leg,Quaternion.LookRotation(new Vector3(facing.x,0,facing.y)),Vector3.one);
                person.Position=feet;
                person.Motion=walk?TownStreetMotion.Walk:TownStreetMotion.Work;
                person.Assignment=action;
                person.Drawn=true;person.Feet=leg;person.Head=leg+Vector3.up*1.7f;
                if(person.Carrying && plot.Cargo.Stone>0)
                {
                    person.Carrying=false;
                    float release=walk?0:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.21f,.7f,stage));
                    Enqueue(TownArchitecture.Plot(WorkPlot.OrePannier),matrix*Matrix4x4.Translate(
                        Vector3.Lerp(new Vector3(0,.865f,-.265f),new Vector3(.43f,.015f,.35f),release)));
                }
                if(person.Carrying && plot.Cargo.Wood>0)
                {
                    person.Carrying=false;
                    Enqueue(TownArchitecture.WorkMesh(TownWorkArt.TimberLoad),matrix);
                }
                if(plot.Phase==FarmPhase.Picking && stage>.35f ||
                    plot.Cargo.Fruit>0 && plot.Phase is FarmPhase.Felling or FarmPhase.Grubbing)
                    Enqueue(TownArchitecture.FieldMesh(FieldPiece.Basket),matrix*Matrix4x4.Translate(new Vector3(-.69f,0,.25f)));
                if(plot.Phase==FarmPhase.Unloading && stage>.67f && !plot.Cargo.IsEmpty)
                {
                    var baseMat=matrix*Matrix4x4.Translate(new Vector3(.43f,0,.35f));
                    if(plot.Cargo.Stone>0 && !walk && stage>=.7f)Enqueue(TownArchitecture.Plot(WorkPlot.OrePannier),baseMat);
                    if(plot.Cargo.Grain>0)Enqueue(TownArchitecture.FieldMesh(FieldPiece.Bundle),baseMat);
                    if(plot.Cargo.Wood>0)Enqueue(TownArchitecture.WorkMesh(TownWorkArt.Logs),baseMat);
                    if(plot.Cargo.Fruit>0)Enqueue(TownArchitecture.FieldMesh(FieldPiece.Basket),matrix*Matrix4x4.Translate(new Vector3(-.65f,0,.25f)));
                }
                // Sowing traverses the rows in reverse, but the worker faces
                // the return direction so distance still increases forwards.
                float run=plot.Phase is FarmPhase.Tilling or FarmPhase.Sowing or FarmPhase.Reaping
                    ? (float)(plot.Fraction*plot.RunLength) : -1f;
                actors.Add(person,id,matrix,streetTime+person.PoseOffset,action,furrowMetres:run);
                WorkSound(action,leg,streetTime+person.PoseOffset);
                if(plot.Phase is FarmPhase.Felling or FarmPhase.Grubbing)
                {
                    var soil=new Vector3(hand.Aim.x,.066f,hand.Aim.y);
                    Enqueue(TownArchitecture.Plot(WorkPlot.Chips),Matrix4x4.Translate(soil));
                    if(plot.Phase==FarmPhase.Grubbing && plot.Cargo.Wood>0)
                        Enqueue(TownArchitecture.WorkMesh(TownWorkArt.Logs),Matrix4x4.Translate(soil+Vector3.right*.39f));
                }
                if(walk)FieldJourneys++;
                HandsDrawn++;LabourersDrawn++;
            }
        }

        internal bool FieldLumberInMotion
        {
            get
            {
                if(Town?.Cropland==null || Town.IsNight || Town.UnderSiegeBlockade)return false;
                foreach(var h in fieldHands)
                    if(h?.Plot?.Phase==FarmPhase.Felling && h.Plot.Duration-h.Plot.Elapsed<1.56)return true;
                return false;
            }
        }

        internal Quaternion TipFieldTree(int key)
        {
            foreach(var h in fieldHands)
            {
                var work=h?.Plot;
                if(work==null || work.TreeKey!=key || work.Phase!=FarmPhase.Felling)continue;
                var away=(h.Aim-h.Stance).normalized;
                float s=Mathf.Clamp01(1-(float)(work.Duration-work.Elapsed)/1.5f);
                float roll=86*s*s;
                return Quaternion.AngleAxis(roll,new Vector3(away.y,0,-away.x));
            }
            return Quaternion.identity;
        }

        // A close worker can disappear under a canopy at high camera angles.
        // Fade only the overlying foliage at their silhouette. Preserve the
        // physical root, normal shadow, and neighbouring trees everywhere else.
        readonly Vector4[] handScreens=new Vector4[CityFarm.MaxCrew];
        internal void BindFieldSight(Material canopy)
        {
            int count=0;
            foreach(var h in fieldHands)
            {
                if(h?.Person?.Drawn!=true || h.Plot?.Phase is not (FarmPhase.Felling or FarmPhase.Picking or FarmPhase.Grubbing))continue;
                var a=frame.Screen(h.Person.Feet);
                var b=frame.Screen(h.Person.Head);
                handScreens[count++]=new Vector4(a.x,a.y,b.x,b.y);
            }
            canopy.SetInt("_FieldHands",count);
            if(count==0)return;
            canopy.SetVectorArray("_FieldStances",handScreens);
            canopy.SetFloat("_FieldReach",Mathf.Max(3.3f,frame.PixelsPerMetre*.91f));
        }

        internal bool FieldCamera(out Vector2 point,out bool onDuty)
        {
            point=default;onDuty=false;
            var farm=Town?.Cropland;
            if(!(farm?.Plots.Count>0))return false;
            int best=-1;
            for(int order=0;order<farm.OrderCount;order++)
            {
                var plot=farm.OrderAt(order);
                int slot=plot.Worker;
                bool active=slot>=0 && slot<Town.FieldHands && !Town.IsNight;
                int score=!active?(plot.Planted?1:0):plot.Phase switch{
                    FarmPhase.Felling or FarmPhase.Grubbing or FarmPhase.Picking=>5,
                    FarmPhase.Lifting=>5,
                    FarmPhase.Tilling or FarmPhase.Sowing or FarmPhase.Reaping=>4,
                    FarmPhase.Returning or FarmPhase.Unloading=>3,_=>2};
                if(score<=best)continue;
                best=score;
                point=Plane(plot.Centre);
                onDuty=active;
                if(!active)continue;
                var hand=fieldHands[slot];
                if(hand?.Person.Drawn==true && hand.Plot==plot){point=hand.Person.Position;continue;}
                float amount=(float)plot.Fraction;
                if(plot.Phase is FarmPhase.Tilling or FarmPhase.Sowing or FarmPhase.Reaping)
                    point=Plane(farm.Pass(plot,plot.Phase==FarmPhase.Sowing?1-amount:amount,out _));
                else if(plot.Phase is FarmPhase.Unloading)point=Plane(farm.Depot);
                else if(plot.Phase is FarmPhase.Outbound or FarmPhase.Returning)
                {
                    float u=plot.Phase==FarmPhase.Outbound?amount:1-amount;
                    point=hand?.Plot==plot && hand.Route?.Length>.1f ? hand.Route.Sample(u,out _):
                        Vector2.Lerp(Plane(farm.Depot),Plane(plot.Target),u);
                }
                else point=Plane(plot.Target);
            }
            return best>=0;
        }
        internal bool FieldWorkerAt(Vector2 screen,out string tip)
        {
            var hand=PickGrower(screen);
            tip=hand==null?null:hand.Person.Name+" · "+FieldActivity(hand.Plot);
            return hand!=null;
        }
        FieldHand PickGrower(Vector2 screen)
        {
            if(!Visible || HandsDrawn==0)return null;
            foreach(var hand in fieldHands)
            {
                if(hand?.Person?.Drawn!=true)continue;
                var p=hand.Person;
                var a=frame.Screen(p.Feet);
                var axis=frame.Screen(p.Head)-a;
                var q=screen-a;
                if((q-axis*Mathf.Clamp01(Vector2.Dot(q,axis)/Mathf.Max(.001f,axis.sqrMagnitude))).magnitude>
                    Mathf.Max(6,frame.PixelsPerMetre*.48f))continue;
                return hand;
            }
            return null;
        }
        internal string GrowerActivity(TownCrowdResident p)
        {
            foreach(var h in fieldHands)
                if(h?.Person==p && h.Person.Drawn)return FieldActivity(h.Plot);
            return null;
        }
        static string FieldActivity(FarmPlot order)
        {
            string action=order.Phase switch{
                    FarmPhase.Lifting=>"捡拾田石",FarmPhase.Picking=>"采收树上果实",FarmPhase.Felling=>"伐木清地",FarmPhase.Grubbing=>"清除树桩",
                    FarmPhase.Tilling=>"翻土整地",FarmPhase.Sowing=>"播种",FarmPhase.Reaping=>"收割",
                    FarmPhase.Returning=>order.Cargo.IsEmpty?"返回村仓":"搬运回仓",FarmPhase.Unloading=>"入仓交接",_=>"前往田地"};
                string tip=action;
                if(order.Cargo.Wood>0)tip+="  木材 "+order.Cargo.Wood;
                if(order.Cargo.Fruit>0)tip+="  果实 "+order.Cargo.Fruit;
                if(order.Cargo.Grain>0)tip+="  谷物 "+order.Cargo.Grain;
                return tip;
        }
    }
}
