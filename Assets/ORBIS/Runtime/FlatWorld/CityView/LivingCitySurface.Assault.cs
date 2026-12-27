using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Real sieges are read-only here. The campaign decides who is present,
        // whether a section has fallen and when the next ring becomes the front.
        readonly CitySiegeMarks exerciseMarks=new CitySiegeMarks { UnderAttack=true, Remaining=1 };
        CityStreetWallPlan front;
        CityStreetWallPlan.Span contact;
        CityStreetBreach passage;
        Mesh ladder;
        int exerciseSection=-1, contactSide=-1, exerciseStage=-1, lastStage;
        int realm=-1;
        long force=-1;
        bool infantry;
        string enemy;
        float onset, impactAt, breachedAt, poll;
        internal bool Exercising => exerciseSection>=0;
        internal int WallGuardCount { get; private set; }
        internal int WallOpponents { get; private set; }
        internal int InsideCount { get; private set; }
        internal bool HasPassage => passage?.Path!=null;
        internal bool PassagePending => passage?.Pending==true;
        internal int ContactStage => lastStage;
        internal bool Engaged => Exercising || infantry;
        internal CityStreetWallPlan.Span Contact => contact;

        void ClearAssault()
        {
            exerciseSection=exerciseStage=contactSide=realm=-1;
            front=null; contact=default;
            enemy=null; infantry=false; lastStage=0;
            force=-1; onset=poll=0;
            impactAt=breachedAt=-100;
            passage?.Dispose(); passage=null;
            if(ladder) ReleaseModel(ladder);
            WallGuardCount=WallOpponents=InsideCount=0;
        }

        internal bool CanPractice(CityStreetWallPlan.Span span) =>
            CityStreetWallPlan.HasDryApproach(span,plan.City.Site.Terrain);

        internal bool WallAt(Vector2 screen,out int section)
        {
            section=-1;
            if(!Visible || rings==null || frame.PixelsPerMetre<3.2f || !frame.Viewport.Contains(screen)) return false;
            var ray=new Ray(frame.Ground(screen,1024),frame.Forward);
            float nearest=float.MaxValue;
            foreach(var ring in rings)
            {
                if(ring.Rank!=taken) continue;
                int rated=Tier(ring);
                foreach(var part in ring.Spans)
                {
                    if(part.Gate>=0 || !frame.Visible(P(part.Centre),18)) continue;
                    var course=ring.SpanStage(part,Damage(ring))==0 ? plan.Layout.WallAt(part.Centre) : default;
                    int tier=course.TierOf(rated);
                    float height=CityStreetRampartArt.Height(tier)*course.Height,w=CityStreetRampartArt.Width(tier);
                    var local=Quaternion.Inverse(Quaternion.LookRotation(-P(part.Outside),Vector3.up));
                    var at=new Ray(local*(ray.origin-P(part.Centre)),local*ray.direction);
                    var bounds=new Bounds(Vector3.up*(height*.5f),new Vector3((float)part.Length,height+1.5f,w+.6f));
                    if(!bounds.IntersectRay(at,out float d) || d>=nearest) continue;
                    nearest=d; section=part.Section;
                }
            }
            return section>=0 && (HouseAt(screen,out float roof)==null || nearest<roof);
        }

        internal string WallTip(int section)
        {
            if(Exercising) return "城防演练 · 点击任意城墙结束演练";
            int stage=CityStreetWallPlan.Stage(marks,section);
            string part=stage switch { 3=>"缺口",2=>"重损",1=>"受损",_=>"完好" };
            if(marks!=null || infantry) return "城墙 · "+part;
            return effectiveGuard<2 ? "城墙 · "+part+" · 演练需至少两名驻军" :
                "城墙 · "+part+" · 点击演练登城与破口防守";
        }
        internal bool ToggleExercise(int section)
        {
            if(Exercising) { ClearAssault(); DisposeBattery(); return true; }
            if(marks!=null || infantry || rings==null || Town==null || Town.UnderSiegeBlockade ||
                TownWallDefense.PresentInfantry(site.City,site.Key,site.Tile)<2)return false;
            foreach(var ring in rings)
            {
                if(ring.Rank!=taken) continue;
                var edge=ring.HitSpan(section);
                if(!CanPractice(edge)) return false;
                front=ring;
                contact=edge;
                exerciseSection=section;
                enemy=family;
                onset=streetTime;
                lastStage=0;
                return true;
            }
            return false;
        }

        CitySiegeMarks ReadAssault(CitySiegeMarks active,float dt)
        {
            WallOpponents=InsideCount=WallGuardCount=0;
            if(districtOwner!=null || Town==null) return active;
            if(Exercising)
            {
                // Pencil marks for this view only. Do not touch the campaign post,
                // the shared paper plan, inventories, unit orders or casualty counts.
                float age=streetTime-onset;
                if(active!=null || Town.UnderSiegeBlockade || age>=24 ||
                    TownWallDefense.PresentInfantry(site.City,site.Key,site.Tile)<2) { ClearAssault(); DisposeBattery(); }
                else
                {
                    // With only a pair of guards the drill is ladder-only.
                    if(operators.Count!=0)exerciseStage=age>=13 ? 3 : age>=11 ? 2 : age>=9 ? 1 : 0;
                    else exerciseStage=Math.Max(0,exerciseStage);
                    exerciseMarks.Damage=(ulong)exerciseStage<<(2*exerciseSection);
                    return exerciseMarks;
                }
            }
            poll-=dt;
            if(poll<=0)
            {
                poll=.35f;
                var city=site.City;
                bool has=city!=null && !site.Village && city.World.LiveWars.Count>0;
                if(has && TownWallDefense.TryGetContact(city,site.Key,site.Tile,out var incident) &&
                    incident.Side>=0 && incident.HasAssaultInfantry)
                {
                    if(force!=incident.CorpsId || realm!=incident.RealmId || contactSide!=incident.Side)
                    {
                        force=incident.CorpsId; realm=incident.RealmId;
                        enemy=Names.PeopleOf(city.World.RealmByKey(realm))??"Neutral";
                        contactSide=incident.Side; onset=streetTime;
                        infantry=true;
                    }
                }
                else if(infantry) ClearAssault();
            }
            return active;
        }

        void AlignAssault()
        {
            if (districtOwner!=null || !Engaged) return;
            if (!Exercising)
            {
                CityStreetWallPlan selected=null;
                foreach(var ring in rings) if(ring.Rank==taken) {selected=ring;break;}
                var best=default(CityStreetWallPlan.Span);
                double score=double.NegativeInfinity;
                if(selected!=null)
                for(int k=contactSide*5;k<contactSide*5+5;k++)
                {
                    var edge=selected.HitSpan(k);
                    if(edge.Length<1)continue;
                    int stage=CityStreetWallPlan.Stage(marks,k);
                    if(stage<3 && !CanPractice(edge))continue;
                    double value=stage*100+edge.Length-Math.Abs(k%5-2);
                    if(value>score){best=edge;score=value;}
                }
                if(front!=selected || !best.Centre.Equals(contact.Centre))
                {
                    front=selected; contact=best; onset=streetTime;
                    passage?.Dispose(); passage=null;
                    lastStage=0;
                }
            }
            if(front==null || contact.Length<=0) return;
            int damage=front.SpanStage(contact,Damage(front));
            if(lastStage!=damage)
            {
                if(damage>lastStage)
                {
                    impactAt=streetTime;
                    var point=P(contact.Centre);
                    if(streetTime>onset && frame.Visible(point,23))
                        Hear(WorldCue.Rubble,point,105,damage==3?.59f:.30f);
                }
                if(damage==3) breachedAt=streetTime;
                else { passage?.Dispose(); passage=null; }
                lastStage=damage;
            }
            if (damage==3 && passage==null && frame.PixelsPerMetre>=2.8f &&
                !SealedByWall(contact.Centre+contact.Outside*2,contact.Centre-contact.Outside*2))
                passage=new CityStreetBreach(navigation.Engine,plan,contact,SealedByWall);
        }

        void DrawAssault()
        {
            if(!Engaged || front==null || contact.Length<=0 || actors==null ||
                frame.PixelsPerMetre<2.8f || !frame.Visible(P(contact.Centre),23))return;
            // A reinforcing crew can leave the parapet at the old height
            // while the next course goes up. Keep the steps and both files
            // on the same masonry that DrawWalls presented this frame.
            var course=lastStage==0 ? plan.Layout.WallAt(contact.Centre) : default;
            int tier=course.TierOf(Tier(front));
            float height=CityStreetRampartArt.Height(tier)*course.Height,width=CityStreetRampartArt.Width(tier);
            var outwards=P(contact.Outside);
            var edge=P((contact.B-contact.A).Normalized);
            var at=P(contact.Centre);
            var facing=Quaternion.LookRotation(outwards,Vector3.up);
            float age=streetTime-onset;
            int watches=wallDefenders;
            if(wallAttackers==0 && watches==0)return;
            MatchWallFiles(duty,watches,WatchDuty.Wall,at,stairFiles,AssaultWidth);
            MatchWallFiles(besiegers,wallAttackers,WatchDuty.Storm,at,ladderFiles,AssaultWidth);
            float after=streetTime-breachedAt;
            // Match WallPart.Steps (14 treads at .49 m, scaled to .92).
            // The final stretch on the wall walk must be level. The old
            // diagonal from ground to parapet cut through the masonry.
            float footDepth=width*.5f+3.12f+(3.51f+.245f)*.92f;
            float stairRun=14*.49f*.92f;
            float stairLength=Mathf.Sqrt(stairRun*stairRun+height*height);
            float landing=footDepth-stairRun-.27f;
            float ascent=stairLength+landing;
            float climbHeight=(height+1.2f)*.91f;
            float climbTime=Mathf.Max(TownWallEncounter.ClimbSeconds,climbHeight/3.1f);
            float entry=HasPassage?passage.OutsideDistance(width*.5f+1):0;
            const float stairSpeed=3.1f,rushSpeed=2.45f,withdrawSpeed=3.9f;
            Vector3 Stairs(Vector3 pos,float step)
            {
                Enqueue(Part(WallPart.Steps,tier),Matrix4x4.TRS(
                    pos-outwards*(width*.5f+3.12f),Quaternion.LookRotation(-outwards,Vector3.up),
                    new Vector3(.72f,course.Height,.92f)));
                float rise=Mathf.Min(1,step/stairLength);
                float depth=footDepth-stairRun*rise-Mathf.Max(0,step-stairLength);
                return pos-outwards*depth+Vector3.up*(height*rise+.07f);
            }
            Vector3 Ladder(Vector3 pos,float fraction)
            {
                if(!ladder)ladder=TownArchitecture.WallEncounterLadder();
                var start=pos+outwards*(width*.5f+1.35f);
                var end=pos+outwards*(width*.5f+.14f)+Vector3.up*(height+1.2f);
                var shaft=end-start;
                var rotation=Quaternion.FromToRotation(Vector3.up,shaft.normalized)*facing;
                Enqueue(ladder,Matrix4x4.TRS(start,rotation,new Vector3(1,shaft.magnitude/TownArchitecture.LadderLength,1)));
                return Vector3.Lerp(start,end,fraction*.91f)+outwards*.22f;
            }
            for(int i=0;i<AssaultWidth;i++)
            {
                int defender=stairFiles[i],attacker=ladderFiles[i];
                if(defender<0 && attacker<0)continue;
                float elapsed=TownWallEncounter.LocalSeconds(age,i);
                // Centre-out files keep surviving ladders fixed after losses.
                float file=(AssaultWidth&1)==0 ? i/2+.5f : (i+1)/2;
                if((i&1)==0)file=-file;
                var pos=at+edge*(file*1.42f);
                if (lastStage<3)
                {
                    float step=Mathf.Clamp((elapsed+.2f)*stairSpeed,0,ascent);
                    float t=Mathf.Clamp01((elapsed-TownWallEncounter.ApproachSeconds)/climbTime);
                    bool exchange=step>=ascent && t>=1 && attacker>=0 && defender>=0;
                    if(defender>=0)
                    {
                        var member=duty[defender];
                        var watch=WatchTrack(member,WatchDuty.Wall,at);
                        watch.File=i;
                        if(watch.Placed)step=Mathf.Clamp(step,watch.Travel,watch.Travel+streetDelta*stairSpeed);
                        watch.Travel=step;
                        var guard=Stairs(pos,step);
                        var model=PlaceWatch(member,ref watch,guard,outwards,stairSpeed);
                        bool arrived=step>=ascent && (watch.Feet-guard).sqrMagnitude<.0001f;
                        if(arrived && exchange && Mathf.Repeat(TownWallEncounter.StrikePhase(age,i)-.42f,1)
                            *TownWallEncounter.ExchangeSeconds<streetDelta)
                        {
                            Hear(i%2==1?WorldCue.Parry:WorldCue.Blade,watch.Feet,53,.31f);
                            WatchGlow(watch.Feet+Vector3.up*1.08f,.46f,0xffd080,.78f);
                        }
                        bool walking=!arrived && watch.Moving;
                        Soldier(member,model,Exercising?"演练守城":"城墙防守",false,
                            walking?"walk":arrived && exchange?"atk1":"guard",
                            walking?watch.Walk:TownWallEncounter.StrikePhase(age,i));
                        WallGuardCount++;
                    }
                    if(attacker<0)continue;
                    var who=besiegers[attacker];
                    var climb=WatchTrack(who,WatchDuty.Storm,at);
                    climb.File=i;
                    if(!climb.Placed && elapsed<0)continue;
                    if(climb.Placed)elapsed=Mathf.Clamp(elapsed,climb.Travel,climb.Travel+streetDelta);
                    climb.Travel=elapsed;
                    t=Mathf.Clamp01((elapsed-TownWallEncounter.ApproachSeconds)/climbTime);
                    var other=Ladder(pos,t)+outwards*(1.8f*Mathf.Clamp01(1-elapsed/TownWallEncounter.ApproachSeconds));
                    var body=PlaceWatch(who,ref climb,other,-outwards,3.3f);
                    bool top=t>=1 && (climb.Feet-other).sqrMagnitude<.0001f;
                    bool approaching=elapsed<TownWallEncounter.ApproachSeconds;
                    Soldier(who,body,Exercising?"演练攻城":"登城",false,
                        approaching?"walk":!top?"climb":exchange?"atk1":"guard",
                        approaching?climb.Walk:!top?Mathf.Clamp01(climb.Feet.y/climbHeight):
                        Mathf.Repeat(TownWallEncounter.StrikePhase(age,i)+.5f,1));
                    WallOpponents++;
                }
                else
                {
                    // Keep the same individuals through the collapse. Retreat
                    // from the walk and dismount on opposite sides of the gap.
                    if(defender>=0)
                    {
                        var member=duty[defender];
                        var watch=WatchTrack(member,WatchDuty.Wall,at);
                        watch.File=i;
                        bool descending=watch.Travel>0;
                        watch.Travel=Mathf.Max(0,watch.Travel-withdrawSpeed*streetDelta);
                        float depth=2.5f+4*(1-Mathf.Clamp01(after*.48f));
                        var guard=descending?Stairs(pos,watch.Travel):pos-outwards*depth+Vector3.up*.08f;
                        var model=PlaceWatch(member,ref watch,guard,descending?-outwards:outwards,
                            descending?withdrawSpeed:rushSpeed);
                        bool walking=watch.Moving;
                        Soldier(member,model,Exercising?"演练守缺口":"守缺口",false,
                            walking?"walk":after>4.6f?"atk1":"guard",
                            walking?watch.Walk:Mathf.Repeat(after*.65f+i*.12f,1));
                        WallGuardCount++;
                    }
                    if(attacker<0)continue;
                    var who=besiegers[attacker];
                    var rush=WatchTrack(who,WatchDuty.Storm,at);
                    rush.File=i;
                    float delay=i*.5f;
                    if(!rush.Placed && after<delay)continue;
                    if(rush.Placed && !rush.InPassage && rush.Feet.y>.12f)
                    {
                        var foot=Ladder(pos,0);
                        var retreat=PlaceWatch(who,ref rush,foot,-outwards,withdrawSpeed);
                        Soldier(who,retreat,Exercising?"演练攻城":"登城",false,"climb",
                            Mathf.Clamp01(rush.Feet.y/climbHeight));
                        WallOpponents++;
                        continue;
                    }
                    var lane=contact.Length>4 ? edge*((i%2==0?-1:1)*.38f) : Vector3.zero;
                    var other=pos+outwards*(width*.5f+1)+Vector3.up*.08f;
                    var forward=-outwards;
                    if(HasPassage)
                    {
                        float stop=watches>0?Mathf.Min(passage.Length,passage.Threshold+1.22f-i*.24f):passage.Length;
                        if(!rush.Placed)
                        {
                            // First observation of an already open breach.
                            rush.Travel=Mathf.Min(stop,Mathf.Max(0,after-delay)*rushSpeed);
                            rush.InPassage=true;
                        }
                        if(!rush.InPassage)
                        {
                            other=passage.Position(entry,out _,out _)+lane+Vector3.up*.08f;
                            if((other-rush.Feet).sqrMagnitude<.00001f)
                            {
                                rush.Travel=entry;
                                rush.InPassage=true;
                            }
                        }
                        if(rush.InPassage)
                        {
                            if(after>=delay)rush.Travel=Mathf.MoveTowards(rush.Travel,stop,rushSpeed*streetDelta);
                            other=passage.Position(rush.Travel,out forward,out _)+lane+Vector3.up*.08f;
                        }
                    }
                    var body=PlaceWatch(who,ref rush,other,forward,rushSpeed);
                    float side=Vector3.Dot(rush.Feet-at,outwards);
                    if(rush.InPassage && side<-.2f)InsideCount++;
                    bool engaged=rush.InPassage && side<0 && watches>0 && !rush.Moving;
                    if(engaged && after>4.6f && Mathf.Repeat(after*.65f+i*.12f-.42f,1)<streetDelta*.65f)
                    {
                        Hear(i%2==1?WorldCue.Shield:WorldCue.Clash1,rush.Feet,53,.30f);
                        WatchGlow(rush.Feet+Vector3.up*1.04f,.51f,0xffd080,.73f);
                    }
                    bool onFoot=rush.Moving && rush.Feet.y<.22f;
                    Soldier(who,body,Exercising?"演练突入":"攻入缺口",false,
                        onFoot?"walk":engaged?"atk1":"guard",
                        onFoot?rush.Walk:Mathf.Repeat(after*.65f+i*.12f+.5f,1));
                    WallOpponents++;
                }
            }
            float hit=streetTime-impactAt;
            if(hit>=0 && hit<.68f)
            {
                float t=hit/.68f;
                var debris=Part(WallPart.Rubble,tier);
                Enqueue(debris,Matrix4x4.TRS(at+Vector3.up*(height*.52f*(1-t))+outwards*(1+2*t),facing,
                    Vector3.one*(.36f+.31f*t)));
            }
        }
    }
}
