using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        sealed class BuildingShift
        {
            public Vector2 Carpenter, Shoulder, Towards;
            public Matrix4x4 Bench;
            public CityStreetPaths.WorkRoute Delivery;
            public int Hands;
            public bool AwaitRoute;
            public float Deck;
            public float DockedAt=float.NaN;
            public CityStreetPaths.WorkRoute Stack;
            public CityStreetPaths.WorkRoute Trip=>Delivery?.Length>.65f?Delivery:
                Delivery==null || Delivery.Complete?Stack:null;
            public int Section,Required;
        }

        readonly List<CityBuilding> workOrders=new();
        readonly Dictionary<CityBuilding,BuildingShift> construction=new();
        internal int BuildersDrawn {get;private set;}
        bool hadBuilders;

        static Vector2 Plane(CityPoint at)=>new((float)at.X,(float)at.Y);
        static CityPoint OnLot(Vector2 at)=>new(at.x,at.y);

        // The street plan uses the surveyed river channel. The old broad
        // strategic river tile can include a whole dry block beside the bank.
        bool DryBuilderStance(Vector2 from,Vector2 to)
        {
            int count=Mathf.Max(1,Mathf.CeilToInt((to-from).magnitude/.83f));
            for(int i=0;i<=count;++i)
                if(Town.SurveyTerrain(Vector2.Lerp(from,to,i/(float)count),true)!=UrbanTerrainKind.DryFlat)
                    return false;
            return true;
        }

        // Where a bank or an adjoining house precludes a ground bench the
        // mason works from the upper deck. The timber and posts are part of
        // the same scaffold drawn at the paid site, including a narrow jamb.
        BuildingShift RaisedMasonry()
        {
            if(masonryPlatform is not Matrix4x4 deck)return null;
            var point=deck.MultiplyPoint3x4(new Vector3(-1.075f,3.70f,.61f));
            var centre=new CityPoint(point.x,point.z);
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null || access.Parcels.Blocked(centre,centre,.26))return null;
            var facing=-deck.MultiplyVector(Vector3.forward).normalized;
            return new BuildingShift {
                Carpenter=new Vector2(point.x,point.z), Towards=new Vector2(facing.x,facing.z),
                Hands=1, Deck=point.y,
                Bench=Matrix4x4.TRS(point+facing*.47f,Quaternion.LookRotation(facing),Vector3.one)
            };
        }

        BuildingShift PrepareShift(CityBuilding lot,CityStreetAccess access,long job,int required,bool repair)
        {
            var origin=Plane(lot.Centre);
            // Put the bench at a clear front of the scaffold, oriented to its
            // framing. Reserve an inboard stance before considering a helper.
            for(int n=0;n<4;n++)
            {
                var outward=Plane(n<2?lot.Axis.Perp:lot.Axis)*(n%2==0?-1:1);
                var side=new Vector2(outward.y,-outward.x);
                float extent=(float)(n<2?lot.Depth:lot.Width)*.5f;
                for(int i=0;i<3;i++)
                {
                    var at=origin+outward*(extent+1.43f)+side*(i==0?0:i==1?1.92f:-1.92f);
                    var bench=at-outward*.678f;
                    bool Clear(Vector2 a,Vector2 b,double margin)
                        => repair ? !access.Parcels.Blocked(OnLot(a),OnLot(b),margin) &&
                           !SealedByWall(OnLot(a),OnLot(b)) && DryBuilderStance(a,b) :
                           OpenWorkStance(access,a,b,margin);
                    if(!Clear(at,bench,.31) || !Clear(bench-side*.82f,bench+side*.82f,.27))continue;
                    var shift=new BuildingShift{
                        Carpenter=at,Shoulder=side,Towards=-outward,Hands=1,
                        Bench=Matrix4x4.TRS(new Vector3(bench.x,.053f,bench.y),
                            Quaternion.LookRotation(new Vector3(-outward.x,0,-outward.y)),Vector3.one)};
                    for(int sign=1;sign>=-1;sign-=2)
                    {
                        var shoulder=side*sign;
                        var unload=at+shoulder*1.34f;
                        if(!Clear(at,unload,.34))continue;
                        shift.Hands=2;shift.Shoulder=shoulder;
                        if(Clear(at,at-shoulder*1.031f,.34))shift.Hands=3;
                        break;
                    }
                    if(!repair && shift.Hands<required)continue;
                    if(shift.Hands>=2 && required>=2)RequestSupply(shift,access,lot,bench,job,repair);
                    return shift;
                }
            }
            return null;
        }

        partial void OmitBuilderForProbe(TownCrowdResident resident,ref bool hidden);

        void AssignBuilders(CityBuilding repair=null,int hands=0)
        {
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null)return;
            staffedSites.Clear();
            countedJobs.Clear();
            if(repair!=null)
                staffedSites.Add(new SiteOrder(repair,repair.ContractIndex,hands,repair.Kind,1,0){Seats=hands});
            else PlanCrews(access);
            foreach(var order in staffedSites)
            {
                var lot=order.Lot;
                int capacity=Mathf.Min(3,order.Seats);
                if(capacity==0)continue;
                float height=order.Road?0:CityModernModels.SiteDeck(order.Target,order.Levels,order.Section);
                bool visible=frame.Visible(P(lot.Centre,height*.5f),
                    Mathf.Max((float)lot.Width,(float)lot.Depth)+4f+height*.5f);
                BuildingShift shift=null;
                Matrix4x4 bench=default;
                if(visible || repair==null && construction.TryGetValue(lot,out shift) && shift?.Trip!=null)
                {
                    if(!construction.TryGetValue(lot,out shift) ||
                       shift!=null && (shift.AwaitRoute && routes?.Ready==true ||
                           shift.Deck>0 && shift.Section!=order.Section || shift.Required!=capacity))
                    {
                        if(order.Road)
                        {
                            shift??=RoadShift(order,access);
                            if(shift!=null && capacity>=2 && shift.Delivery==null)
                                RequestSupply(shift,access,lot,shift.Carpenter+shift.Towards*.68f,order.Job);
                        }
                        else if(repair==null && CityModernModels.QuayWorks(order.Target))
                            shift=InboardShift(order);
                        else shift=PrepareShift(lot,access,order.Job,capacity,repair!=null);
                        if(shift==null && repair==null && !order.Road)shift=InboardShift(order);
                        if(shift!=null){shift.Required=capacity;shift.Section=order.Section;}
                        construction[lot]=shift;
                    }
                    if(shift==null && repair!=null && !currentRepair.District && masonryPlatform.HasValue)
                    {
                        construction[lot]=shift=RaisedMasonry();
                        if(shift!=null)shift.Required=capacity;
                    }
                    if(shift==null || repair!=null && shift.Deck>0 && !masonryPlatform.HasValue)continue;
                    shift.Section=order.Section;
                    if(repair==null)capacity=Mathf.Min(capacity,shift.Hands);
                    bench=shift.Bench;
                    if(repair!=null)bench*=Matrix4x4.Scale(new Vector3(1,.634f,1));
                    if(visible && (shift.Deck<=0 || repair==null))Enqueue(TownArchitecture.Plot(WorkPlot.Hurdle),bench);
                }
                else if(repair!=null)continue;
                for(int hand=0;hand<capacity;hand++)
                {
                    int slot=HireBuilder(order.Job,hand,repair!=null);
                    if(slot<0)break;
                    var who=residents[slot];
                    who.AtWork=lot;
                    if(repair==null)activeShifts[order.Job]=hand+1;
                    hadBuilders=true;
                    who.AtNight=who.InNightMarket=who.Carrying=who.Drawn=false;
                    if(shift==null || hand>=shift.Hands || !visible && hand!=1)continue;
                    who.Position=shift.Carpenter;
                    who.Motion=TownStreetMotion.Work;
                    var direction=shift.Towards;
                    bool grading=order.Road && order.Target!=CityBuildingKind.Watchtower;
                    var cycle=grading || CityModernModels.MineralWorks(order.Target) && order.Section<5
                        ? LabourCycle.Quarry : LabourCycle.Build;
                    if(hand==2)
                    {
                        who.Position-=shift.Shoulder*1.031f;
                        direction+=shift.Shoulder*.62f;
                        cycle=grading?LabourCycle.Survey:
                            order.Section>=7 && !lot.Demolishing?LabourCycle.Plane:LabourCycle.Sort;
                    }
                    if(hand==1)
                    {
                        var approach=shift.Trip;
                        who.Position+=shift.Shoulder*1.34f;
                        direction-=shift.Shoulder*.8f;
                        cycle=LabourCycle.Hoist;
                        if(approach!=null && approach.Length>.65f)
                        {
                            float duration=approach.Length/1.28f;
                            float dwell=LabourPose.Period(LabourCycle.Hoist);
                            // Start on the apron, leave empty-handed and
                            // bring the load back along the same verified route.
                            if(float.IsNaN(shift.DockedAt))shift.DockedAt=streetTime;
                            float t=Mathf.Repeat(streetTime-shift.DockedAt+duration,(duration+dwell)*2);
                            bool back=t>=duration+dwell;
                            if(back)t-=duration+dwell;
                            if(t<duration)
                            {
                                who.Position=approach.Sample(back?1-t/duration:t/duration,out direction);
                                if(back)direction=-direction;
                                who.Carrying=lot.Demolishing?back:!back;
                                who.Motion=TownStreetMotion.Walk;
                                cycle=LabourCycle.None;
                            }
                            else if(back)who.Position=approach.Dock;
                        }
                    }
                    who.Assignment=cycle;
                    float floor=shift.Deck>0?shift.Deck:.056f+(float)plan.Layout.BridgeHeight(OnLot(who.Position));
                    var feet=new Vector3(who.Position.x,floor,who.Position.y);
                    if(!frame.Visible(feet,2.4f) || WalkersDrawn+LabourersDrawn+PortersDrawn+DriversDrawn>=actors.Limit)continue;
                    var rot=Quaternion.LookRotation(new Vector3(direction.x,0,direction.y));
                    if(repair!=null && hand==0)rot*=Quaternion.Euler(0,14,0);
                    var matrix=Matrix4x4.TRS(feet,rot,Vector3.one);
                    bool hidden=false;
                    OmitBuilderForProbe(who,ref hidden);
                    if(!hidden)actors.Add(who,slot,matrix,streetTime+who.PoseOffset,cycle);
                    if(!hidden)WorkSound(cycle,feet,streetTime+who.PoseOffset);
                    if(hand==0 && cycle==LabourCycle.Build)DrawRepairStroke(who,bench);
                    if(who.Carrying)Enqueue(order.Road || lot.Demolishing || repair!=null && MasonryShift ? WatchModel(WatchPiece.Hod) :
                        TownArchitecture.WorkMesh(TownWorkArt.TimberLoad),matrix);
                    who.Feet=feet;who.Head=feet+Vector3.up*1.68f;
                    who.Drawn=true;
                    WalkersDrawn++;
                    BuildersDrawn++;
                }
            }
        }

        void DrawRepairStroke(TownCrowdResident hand,Matrix4x4 bench)
        {
            if(frame.PixelsPerMetre<8)return;
            float phase=Mathf.Repeat((streetTime+hand.PoseOffset)/LabourPose.Period(LabourCycle.Build),1);
            if(phase<.58f || phase>.934f)return;
            float age=(phase-.58f)/.354f;
            var root=bench.MultiplyPoint3x4(new Vector3(.352f,1.054f,.006f));
            for(int i=-1;i<=1;i++)
            {
                var at=root+frame.Right*(age*i*.235f)+Vector3.up*(age*(1-age)*(.64f+.17f*i));
                WatchQuad(at,frame.Right*.043f,frame.Up*.044f,i==0?0xc79557:0xf3d299,
                    .8f*(1-age),WatchEffect.Spark);
            }
        }
    }
}
