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

        BuildingShift PrepareShift(CityBuilding lot,CityStreetAccess access)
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
                        => !access.Parcels.Blocked(OnLot(a),OnLot(b),margin) &&
                           !SealedByWall(OnLot(a),OnLot(b)) && DryBuilderStance(a,b);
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
                        var delivery=new CityStreetPaths.WorkRoute { Resource=bench, Stance=unload };
                        shift.AwaitRoute=routes==null || !routes.Ready;
                        if(!shift.AwaitRoute && routes.WorkTo(access,delivery,origin,lot.ContractIndex&7,SealedByWall))
                            shift.Delivery=delivery;
                        if(Clear(at,at-shoulder*1.031f,.34))shift.Hands=3;
                        break;
                    }
                    return shift;
                }
            }
            return null;
        }

        void AssignBuilders(CityBuilding repair=null,int hands=0)
        {
            var access=Roads?.StreetMaps?.Access(site.Key);
            if(access==null)return;
            // The register is bounded. Drawing a shift never spawns additional
            // population or advances a bill. Offscreen no routes are requested.
            int budget=repair!=null ? hands : Town.ConstructionShift(site.Population);
            int entries=repair!=null ? 1 : workOrders.Count;
            for (int j=0;j<entries;++j)
            {
                var lot=repair ?? workOrders[j];
                if(budget<=0)break;
                if(repair==null && lot.ContractIndex<0 && lot.Facility==null && !lot.DistrictWorks)continue;
                if(!frame.Visible(P(lot.Centre),Mathf.Max((float)lot.Width,(float)lot.Depth)+4f))continue;
                if(!construction.TryGetValue(lot,out var shift) || shift?.AwaitRoute==true && routes?.Ready==true)
                    construction[lot]=shift=PrepareShift(lot,access);
                if(shift==null && repair!=null && !currentRepair.District && masonryPlatform.HasValue)
                    construction[lot]=shift=RaisedMasonry();
                if(shift==null || shift.Deck>0 && !masonryPlatform.HasValue)continue;
                var bench=shift.Bench;
                if(repair!=null)bench*=Matrix4x4.Scale(new Vector3(1,.634f,1));
                if(shift.Deck<=0)Enqueue(TownArchitecture.Plot(WorkPlot.Hurdle),bench);
                int capacity=Mathf.Min(shift.Hands,budget);
                if(lot.Facility?.Workers>0)capacity=Mathf.Min(capacity,lot.Facility.Workers);
                for(int hand=0;hand<capacity;hand++)
                {
                    int slot=-1,score=-1;
                    for(int k=0;k<residents.Count;k++)
                    {
                        var r=residents[k];
                        if(r.AtWork!=null || r.AtCourt || r==RoomResident || r.Companion!=null ||
                           r.Record!=null || r.AgeClass!=0 || r.Age<18 || r.Age>64 || !r.RainGearPref.HandsFree)continue;
                        int rank=hand==1 && r.Profession==TownProfession.Porter?3:
                            r.Profession is TownProfession.Mason or TownProfession.Carpenter?2:
                            r.Profession is TownProfession.Smith or TownProfession.Commoner?1:0;
                        if(rank<=score)continue;
                        score=rank;slot=k;
                    }
                    if(slot<0)break;
                    var who=residents[slot];
                    who.AtWork=lot;
                    who.AtNight=who.InNightMarket=who.Carrying=who.Drawn=false;
                    who.Position=shift.Carpenter;
                    who.Motion=TownStreetMotion.Work;
                    var direction=shift.Towards;
                    var cycle=LabourCycle.Build;
                    if(hand==2)
                    {
                        who.Position-=shift.Shoulder*1.031f;
                        direction+=shift.Shoulder*.62f;
                        cycle=LabourCycle.Sort;
                    }
                    if(hand==1)
                    {
                        var approach=shift.Delivery;
                        who.Position+=shift.Shoulder*1.34f;
                        direction-=shift.Shoulder*.8f;
                        cycle=LabourCycle.Hoist;
                        if(approach!=null && approach.Length>2f)
                        {
                            float duration=approach.Length/1.28f;
                            float dwell=LabourPose.Period(LabourCycle.Hoist);
                            float t=Mathf.Repeat(streetTime+who.PoseOffset+duration*.6f,(duration+dwell)*2);
                            bool back=t>=duration+dwell;
                            if(back)t-=duration+dwell;
                            if(t<duration)
                            {
                                who.Position=approach.Sample(back?1-t/duration:t/duration,out direction);
                                if(back)direction=-direction;
                                who.Carrying=!back;
                                who.Motion=TownStreetMotion.Walk;
                                cycle=LabourCycle.None;
                            }
                            else if(back)who.Position=approach.Dock;
                        }
                    }
                    who.Assignment=cycle;
                    hadBuilders=true;
                    budget--;
                    float floor=shift.Deck>0?shift.Deck:.056f+(float)plan.Layout.BridgeHeight(OnLot(who.Position));
                    var feet=new Vector3(who.Position.x,floor,who.Position.y);
                    if(!frame.Visible(feet,2.4f) || WalkersDrawn+LabourersDrawn+PortersDrawn+DriversDrawn>=actors.Limit)continue;
                    var rot=Quaternion.LookRotation(new Vector3(direction.x,0,direction.y));
                    if(repair!=null && hand==0)rot*=Quaternion.Euler(0,14,0);
                    var matrix=Matrix4x4.TRS(feet,rot,Vector3.one);
                    actors.Add(who,slot,matrix,streetTime+who.PoseOffset,cycle);
                    if(repair!=null && hand==0)DrawRepairStroke(who,bench);
                    if(who.Carrying)Enqueue(repair!=null && MasonryShift ? WatchModel(WatchPiece.Hod) :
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
