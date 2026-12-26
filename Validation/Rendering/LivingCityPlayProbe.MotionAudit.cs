// Standalone player check. No scripts, shortcuts or clocks in ordinary builds.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Threading.Tasks;
using Pathfinding;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckMotionAudit()
        {
            // The native walk clip has 20 samples in one second. A crossing
            // pause, a turn or a cull must not plant the next clip's first key.
            var last=TownCrowdResident.SampleClip(new Vector4(48,20,1,.975f),true);
            Check(last.x==67 && last.y==48 && Mathf.Abs(last.z-.5f)<.001f,"walking atlas wrap");
            var distant=TownCrowdResident.SampleClip(new Vector4(48,20,1,.975f),false);
            Check(distant.x==distant.y,"extra distant taps");
            var walker=new TownCrowdResident("步态",3,TownProfession.Farmer,false){Motion=TownStreetMotion.Walk};
            float start=walker.AnimationTime(1,Vector2.zero,true);
            walker.BlendPose(last,1);
            float advance=walker.AnimationTime(1.1f,new Vector2(.116f,0),true);
            float still=walker.AnimationTime(1.3f,new Vector2(.116f,0),true);
            float resumed=walker.AnimationTime(1.4f,new Vector2(.116f,.058f),true);
            Check(Mathf.Abs(advance-start-.1f)<.0001f && still==advance &&
                  Mathf.Abs(resumed-still-.05f)<.0001f,"unladen stride disagrees with the road");
            // Match the lower-body decode in HanTownPose. A seam or loss of
            // phase precision here would drag the feet under a working torso.
            Check(LabourPose.Frames==24,"field stride shader frame count");
            for(int i=0;i<=192;i++)
            {
                float cycles=i/96f;
                float key=-LabourPose.FurrowGait(cycles*LabourPose.StepMetres)-2;
                float delta=Mathf.DeltaAngle(cycles*360f,Mathf.Repeat(key,1)*360f);
                Check(Mathf.FloorToInt(key)==LabourPose.Index(LabourCycle.CarryStep,0) &&
                      Mathf.Abs(delta)<.05f,"field stride pack "+i);
            }
            Report("FURROW distance phases=193 stride=0.864m");
            int count=0,contacts=0;
            float maxGap=0,maxJump=0;
            foreach(LabourCycle cycle in Enum.GetValues(typeof(LabourCycle)))
            {
                if(cycle==LabourCycle.None)continue;
                float floor=100;
                for(int k=0;k<LabourPose.Frames;k++)
                {
                    var p=LabourPose.At(cycle,k);
                    var next=LabourPose.At(cycle,(k+1)%LabourPose.Frames);
                    Check((p.Motor(27).MultiplyPoint3x4(LabourPose.LeftBind)-p.Left).sqrMagnitude<.000001f &&
                        (p.Motor(32).MultiplyPoint3x4(LabourPose.RightBind)-p.Right).sqrMagnitude<.000001f,"hand socket "+cycle);
                    float shift=Vector3.Distance(p.Right,next.Right);
                    maxJump=Mathf.Max(maxJump,shift);
                    Check(shift<.43f && Mathf.Abs((p.Left-p.LeftElbow).magnitude-.32f)<.012f &&
                        Mathf.Abs((p.Right-p.RightElbow).magnitude-.32f)<.012f,"arm reach "+cycle+" frame "+k);
                    if(!LabourPose.Travelling(cycle))
                        Check(p.Motor(7)==Matrix4x4.identity && p.Motor(16)==Matrix4x4.identity,"sliding work shoes "+cycle);
                    else
                    {
                        int support=k<LabourPose.Frames/2?7:16;
                        var at=p.Motor(support).MultiplyPoint3x4(Vector3.zero);
                        var to=next.Motor(support).MultiplyPoint3x4(Vector3.zero);
                        Check(Mathf.Abs(at.y)+Mathf.Abs(to.y)<.0002f &&
                            Mathf.Abs(to.z-at.z+LabourPose.StepMetres/LabourPose.Frames)<.0001f,"sliding loaded step "+cycle);
                    }
                    count++;
                    // Mid-key interpolation is also used by the original GPU
                    // skinning pass. Measure the actual tool shaft against it.
                    Vector3 socket=cycle switch
                    {
                        LabourCycle.Till=>Vector3.back*.225f,
                        LabourCycle.Quarry=>Vector3.back*.214f,
                        LabourCycle.Fell=>Vector3.back*.218f,
                        LabourCycle.Net=>Vector3.back*.211f,
                        LabourCycle.Row=>new Vector3(-.364f,.243f,-.0145f),
                        LabourCycle.Pan=>Vector3.left*.192f,
                        _=>Vector3.zero
                    };
                    for(int q=0;q<4;q++)
                    {
                        float f=q*.25f;
                        var pair=new Vector4(LabourPose.Index(cycle,k),LabourPose.Index(cycle,(k+1)%LabourPose.Frames),f,0);
                        LabourPose.Grip(cycle,pair,out var grip,out var rotation);
                        if(socket!=Vector3.zero)
                        {
                            var palm=Vector3.Lerp(p.Left,next.Left,f);
                            float gap=(grip+rotation*socket-palm).magnitude;
                            maxGap=Mathf.Max(maxGap,gap);
                            Check(gap<.012f,$"loose second grip {cycle} {k} gap {gap}");
                            contacts++;
                        }
                        Vector3 tip=cycle switch
                        {
                            LabourCycle.Till=>new Vector3(0,-.167f,1.0125f),
                            LabourCycle.Quarry=>new Vector3(0,-.0535f,1.026f),
                            LabourCycle.Build or LabourCycle.DressStone or LabourCycle.ForgeHammer=>new Vector3(0,-.111f,.348f),
                            _=>default
                        };
                        if(tip!=default)floor=Mathf.Min(floor,(grip+rotation*tip).y);
                    }
                }
                if(floor>99)continue;
                float top=cycle switch
                {
                    LabourCycle.DressStone=>.518f+.596f*.246f-.012f,
                    LabourCycle.ForgeHammer=>1.066f+.051f*.81f-.012f,
                    LabourCycle.Build=>1.035f-.003f,
                    _=>0
                };
                Check(floor>=top-.003f && floor<=top+.019f,$"contact {cycle} tip {floor} surface {top}");
                Report($"CONTACT {cycle} tip={floor:F4}m surface={top:F4}m");
            }
            Report($"MOTION keys={count} grip_checks={contacts} max_gap={maxGap:F4}m max_key_travel={maxJump:F4}m");
            await CheckRoomAisles();
        }

        static async Task CheckRoomAisles()
        {
            var engine=AstarPath.active;
            Check(engine,"no shared A* for the inspected room");
            int routes=0,points=0;
            for(int era=0;era<=5;era++)
            for(int variant=0;variant<20;variant++)
            {
                float entry=variant%5==4?(variant%10==9?-2.9f:2.9f):0;
                int level=era>1 && variant%2==0 && entry==0?2:1;
                string family=variant switch {0=>"Huaxia",6=>"Japan",12=>"Arab",18=>"Viking",9=>"Zulu",14=>"Roma",
                    _=>TownArchitecture.SectionFamilies()[(variant+era*3)%TownArchitecture.SectionFamilies().Length]};
                var art=new CityInteriorArt(CityInteriorUse.Residence,era,TownArchitecture.ResolveAcademyStyle(family),
                    (uint)(1360+variant-(level-1)*7),level,era>1?2:1,false,era==0 && entry==0?16:0,entry,family:family);
                Check(ResidentialStyle.Interior((uint)(1360+variant-(level-1)*7),level)==variant,"interior design drift");
                Check(entry==0 || !art.Plan.FlipFront,"offset door reflection");
                var scale=era==0?new Vector3(.68f,1,.84f):new Vector3(.88f+era*.06f,1,.94f);
                var mesh=art.Furnish(scale.x,scale.z);
                using var floor=art.Survey(engine,scale);
                UnityEngine.Object.Destroy(mesh);
                var start=era==0?new Vector3(-.1f,.012f,1.4f):new Vector3(-1.6f,.012f,2.2f);
                var end=era==0?new Vector3(-2.7f,.012f,1.4f):new Vector3(1.3f,.012f,.8f);
                start=art.Plan.Point(start);
                end=art.Plan.Point(end);
                foreach(bool back in new[]{false,true})
                {
                    var route=floor.Start(back?end:start,back?start:end);
                    Check(route!=null,$"missing furniture obstacle E{era} {family} {variant}");
                    await Wait(()=>route.Steps!=null,"indoor A* E"+era,5);
                    Check(route.Steps.Length>=3,"no furniture detour E"+era);
                    var a=back?end:start;
                    foreach(var b in route.Steps)
                    {
                        for(int i=0;i<=40;i++)
                        {
                            var p=Vector3.Lerp(a,b,i/40f);
                            if(era==0)
                                Check(new Vector2(art.Plan.Point(p).x-HearthPlan.PotX,p.z-HearthPlan.PotZ).magnitude>.72f,
                                    "path through hearth");
                            else Check(Mathf.Abs(Mathf.Abs(p.x)-.762f)>.155f || p.z<1.104f,
                                $"path through a divider E{era} {p}");
                        }
                        a=b;
                        points++;
                    }
                    Check((a-(back?start:end)).magnitude<.38f,"route could not reach the next station E"+era);
                    routes++;
                }
            }
            Report($"AISLES A* return trips E0..5 routes={routes} points={points} same-storey furniture detours");
        }
    }
}
#endif
