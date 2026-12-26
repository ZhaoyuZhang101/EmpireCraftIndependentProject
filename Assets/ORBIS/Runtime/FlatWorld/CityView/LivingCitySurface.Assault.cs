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
            int pairs=Mathf.Max(wallAttackers,watches);
            if(pairs==0)return;
            float after=streetTime-breachedAt;
            for(int i=0;i<pairs;i++)
            {
                float elapsed=TownWallEncounter.LocalSeconds(age,i);
                var along=edge*((i-(pairs-1)*.5f)*1.42f);
                var pos=at+along;
                if (lastStage<3)
                {
                    // The stairs terminate on the actual wall walk. Height, width
                    // and both landings follow the measured curtain.
                    var inside=pos-outwards*(width*.5f+3.3f);
                    float arrive=Mathf.Clamp01((elapsed+.2f)/3.2f);
                    var guard=Vector3.Lerp(inside,pos-outwards*.27f,arrive);
                    guard.y=height*arrive+.07f;
                    if(i<watches)
                    {
                        Enqueue(Part(WallPart.Steps,tier),Matrix4x4.TRS(
                            pos-outwards*(width*.5f+3.12f),Quaternion.LookRotation(-outwards,Vector3.up),
                            new Vector3(.72f,course.Height,.92f)));
                        bool atTop=TownWallEncounter.AtParapet(age,i);
                        if(atTop && i<wallAttackers && Mathf.Repeat(TownWallEncounter.StrikePhase(age,i)-.42f,1)
                            *TownWallEncounter.ExchangeSeconds<streetDelta){
                            Hear(i%2==1?WorldCue.Parry:WorldCue.Blade,guard,53,.31f);
                            WatchGlow(guard+Vector3.up*1.08f,.46f,0xffd080,.78f);
                        }
                        Soldier(duty[i],Matrix4x4.TRS(guard,facing,Vector3.one),Exercising?"演练守城":"城墙防守",false,
                            arrive<1?"walk":atTop?"atk1":"guard",
                            arrive<1?elapsed:TownWallEncounter.StrikePhase(age,i));
                        WallGuardCount++;
                    }
                    if(i>=wallAttackers || elapsed<0)continue;
                    if(!ladder) ladder=TownArchitecture.WallEncounterLadder();
                    var start=pos+outwards*(width*.5f+1.35f);
                    var end=pos+outwards*(width*.5f+.14f)+Vector3.up*(height+1.2f);
                    var shaft=end-start;
                    var rotation=Quaternion.FromToRotation(Vector3.up,shaft.normalized)*facing;
                    Enqueue(ladder,Matrix4x4.TRS(start,rotation,new Vector3(1,shaft.magnitude/TownArchitecture.LadderLength,1)));
                    float t=Mathf.Clamp01((elapsed-TownWallEncounter.ApproachSeconds)/TownWallEncounter.ClimbSeconds);
                    var other=Vector3.Lerp(start,end,t*.91f)+outwards*(.22f+1.8f*Mathf.Clamp01(1-elapsed/TownWallEncounter.ApproachSeconds));
                    Soldier(besiegers[i],Matrix4x4.TRS(other,Quaternion.LookRotation(-outwards,Vector3.up),Vector3.one),
                        Exercising?"演练攻城":"登城",false,t<1?t==0?"walk":"climb":"atk1",
                        t<1?t:Mathf.Repeat(TownWallEncounter.StrikePhase(age,i)+.5f,1));
                    WallOpponents++;
                }
                else
                {
                    // Defenders fall back from the damaged walk first, then hold
                    // just inside the hole. An attacker needs a complete A* path.
                    float approach=Mathf.Clamp01(after*.48f);
                    if(i<watches)
                    {
                        var guard=pos-outwards*(2.5f+4*(1-approach));
                        guard.y=.08f;
                        Soldier(duty[i],Matrix4x4.TRS(guard,facing,Vector3.one),Exercising?"演练守缺口":"守缺口",false,
                            approach<1?"walk":after>4.6f?"atk1":"guard",Mathf.Repeat(after*.65f+i*.12f,1));
                        WallGuardCount++;
                    }
                    if(i>=wallAttackers || !HasPassage || after<i*.5f)continue;
                    float travel=Mathf.Min(passage.Length,Mathf.Max(0,after-i*.5f)*2.45f);
                    // A courtyard can shorten only the inside leg of the path.
                    // Stop at the measured threshold, not a fraction of the route.
                    if(watches>0) travel=Mathf.Min(travel,passage.Threshold+1.22f-i*.24f);
                    var other=passage.Position(travel,out var forward,out float side);
                    // The centre lane is always clear. A second file needs a wide aperture.
                    if(contact.Length>4) other+=edge*((i%2==0?1:-1)*.38f);
                    if(side<-.2f) InsideCount++;
                    bool engaged=side<0 && watches>0;
                    if(engaged && after>4.6f && Mathf.Repeat(after*.65f+i*.12f-.42f,1)<streetDelta*.65f)
                        {
                            Hear(i%2==1?WorldCue.Shield:WorldCue.Clash1,other,53,.30f);
                            WatchGlow(other+Vector3.up*1.04f,.51f,0xffd080,.73f);
                        }
                    Soldier(besiegers[i],Matrix4x4.TRS(other+Vector3.up*.08f,Quaternion.LookRotation(forward,Vector3.up),Vector3.one),
                        Exercising?"演练突入":"攻入缺口",false,engaged?"atk1":travel>=passage.Length?"guard":"walk",
                        Mathf.Repeat(after*.65f+i*.12f+.5f,1));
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
