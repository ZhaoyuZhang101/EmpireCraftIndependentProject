using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        long contactCursor, poseCursor;

        // Drop one representative at a time between formation tiers.
        // Contact targeting and placement must agree on which files exist.
        static int SurvivingModels(RegimentVisual group,RtsUnit unit,RtsFormationSpec layout)
        {
            int n=group.Soldiers?.Length??0;
            if(n==0 || !unit.IsAlive)return 0;
            int limit=unit.IsGunpowderUnit?RtsGunpowderFormationLayout.ModelCountFor(unit):layout.ModelCount;
            int share=Mathf.CeilToInt(n*(unit.SoldiersAlive/(float)Mathf.Max(1,unit.SoldiersMax)));
            return Mathf.Clamp(Mathf.Min(share,Mathf.Min(limit,unit.SoldiersAlive)),1,n);
        }

        // The battlefield anchor is a regiment centre in the strategic solver.
        // At contact it represents the edge of the front rank. Folding the rear
        // ranks behind that edge leaves the two sides room to swing and recoil.
        void PrepareFront(RegimentVisual rv,RtsUnit u,RtsFormationSpec layout,int count)
        {
            rv.ContactDepth=0;
            if (u.Arm==RtsArmType.Artillery || u.Action==RtsUnitAction.Routing || u.Domain!=EeDomain.Land ||
                !regiments.TryGetValue(u.TargetUnitId,out var opposing) || !opposing.Unit.IsAlive) return;
            var target=opposing.Unit;
            float x=target.X-u.X, z=target.Z-u.Z;
            float forward=x*u.FacingX+z*u.FacingZ;
            if (forward<.25f || forward*forward<(x*x+z*z)*.54f || x*x+z*z>24f) return;
            float k=Mathf.SmoothStep(0,1,Mathf.InverseLerp(4.85f,2.2f,Mathf.Sqrt(x*x+z*z)));
            if(k<=0) return;
            rv.FrontFiles=Mathf.Clamp(layout.Columns,1,count);
            rv.FileSpacing=u.Mounted?1.36f:1.05f;
            rv.ContactDepth=k;
            rv.ForwardGap=forward;
        }

        void AlignFront(RegimentVisual rv,RtsUnit u,int slot,Vector2 forward,Vector2 right,ref Vector2 place,ref float turn)
        {
            if (rv.ContactDepth<=0) return;
            // Give ground as a block on impact. Flattening the perimeter
            // into ranks would turn both side faces away from incoming horses.
            if (u.Formation==RtsFormation.Square)
            {
                float extent=RtsFormationSpec.SquareExtent(u.VisualModels);
                place-=forward*(rv.ContactDepth*Mathf.Max(0,extent+.74f-rv.ForwardGap*.5f));
                return;
            }
            int row=slot/rv.FrontFiles, col=slot%rv.FrontFiles;
            int width=Mathf.Min(rv.FrontFiles,u.VisualModels-row*rv.FrontFiles);
            float offset=(col-(width-1)*.5f)*rv.FileSpacing;
            float depth=Mathf.Min(.50f,rv.ForwardGap*.5f-(u.Mounted ? 1.03f : .74f));
            depth-=row*(u.Mounted ? 2.04f : 1.14f);
            float hit=Sim.Elapsed-u.LastStruckAt;
            float swing=Sim.Elapsed-u.LastStrikeAt;
            if(row==0)
            {
                if (slot==rv.HitSlot && hit<.32f)
                    depth-=Mathf.Sin(hit*9.82f)*(u.LastContact==BattleContactKind.GuardBreak?.40f:.17f);
                if (slot==rv.StrikeSlot && swing<.29f)
                    depth+=.10f*(1f-swing/.29f);
            }
            float breath=Mathf.Sin(Sim.Elapsed*2.8f+slot*4.21f+u.UnitId);
            depth+=.065f*breath;
            Vector2 aim=new Vector2(u.X,u.Z)+right*offset+forward*depth;
            place=Vector2.Lerp(place,aim,rv.ContactDepth);
            turn=Mathf.Lerp(turn,breath*4.5f,rv.ContactDepth);
        }

        // One pair per resolved blow. Opposing files are mirrored. Do not
        // advance the simulation RNG when a player opens or leaves this view.
        void AssignContactFiles()
        {
            while (Sim.ReadContact(ref poseCursor,out var ev))
            {
                if(!ev.IsMelee || ev.Source==null || ev.Target==null ||
                    !regiments.TryGetValue(ev.Source.UnitId,out var a) ||
                    !regiments.TryGetValue(ev.Target.UnitId,out var b)) continue;
                var from=RtsFormationSpec.ForRegiment(ev.Source.SoldiersAlive,ev.Source.Arm);
                var to=RtsFormationSpec.ForRegiment(ev.Target.SoldiersAlive,ev.Target.Arm);
                int left=Mathf.Min(from.Columns,SurvivingModels(a,ev.Source,from));
                int right=Mathf.Min(to.Columns,SurvivingModels(b,ev.Target,to));
                int width=Mathf.Min(left,right);
                if(width==0)continue;
                int slot=(ev.Source.StrikeNumber*7+ev.Source.UnitId)%width;
                a.StrikeSlot=(left-width)/2+slot;
                b.HitSlot=(right-width)/2+width-slot-1;
            }
        }
        float bladeLevel, gunLevel;
        TownBattleEmbers embers;
        TownBattleEmbers.Surface projectContact;
        FlatScrollNavigator contactNav;
        internal int ContactCount { get; private set; }
        internal int ContactEffects { get; private set; }
        internal int VisibleBursts => embers?.VisibleBursts ?? 0;

        bool AtContact(float x,float z,out Vector3 ground,out Quaternion rot) =>
            contactNav.TryTownSurface(OffsetMetres(x,z),out ground,out rot);

        static bool SiegeThrower(RtsUnit u) => u?.EeSpec?.Id is EeUnitId.TorsionCatapult or EeUnitId.CounterweightTrebuchet;
        internal static WorldCue FireCue(RtsUnit u,RtsProjectileKind shot)
        {
            if (SiegeThrower(u)) return WorldCue.Thrower;
            if (u?.EeSpec?.Id==EeUnitId.HeavyCrossbow) return WorldCue.Crossbow;
            if (u?.EeSpec?.Id==EeUnitId.StoneSlinger) return WorldCue.Sling;
            if (u?.Domain==EeDomain.Sea && shot is RtsProjectileKind.ArtilleryShell or RtsProjectileKind.Cannonball)
                return WorldCue.NavalGun;
            return shot switch
            {
                RtsProjectileKind.Torpedo => WorldCue.Torpedo,
                RtsProjectileKind.GuidedMissile or RtsProjectileKind.AirBomb => WorldCue.Launch,
                RtsProjectileKind.LaserPulse => WorldCue.Pulse,
                RtsProjectileKind.Arrow => WorldCue.Bow,
                RtsProjectileKind.HandgonneShot => WorldCue.Matchlock,
                RtsProjectileKind.PistolShot => WorldCue.Pistol,
                RtsProjectileKind.MusketBall => u?.Weapon switch
                {
                    RtsWeaponClass.MatchlockTercio or RtsWeaponClass.OrientalMatchlock => WorldCue.Matchlock,
                    RtsWeaponClass.RifleSkirmisher => WorldCue.Rifle,
                    _ => WorldCue.Volley
                },
                RtsProjectileKind.BulletVolley => u?.EeSpec?.Id switch
                {
                    EeUnitId.HandCannoneer or EeUnitId.MatchlockPike => WorldCue.Matchlock,
                    EeUnitId.LineMusketeer => WorldCue.Volley,
                    EeUnitId.BoltRifleman or EeUnitId.CuirassierDragoon => WorldCue.Rifle,
                    _ => WorldCue.Burst
                },
                _ => WorldCue.Cannon
            };
        }

        static WorldCue StrikeCue(in BattleContact c)
        {
            if (c.Source?.EeSpec?.Id is EeUnitId.BatteringRam or EeUnitId.RamGalley) return WorldCue.Ram;
            if (c.Kind==BattleContactKind.Parry) return WorldCue.Parry;
            if (c.Kind==BattleContactKind.GuardBreak || c.Source?.EeSpec?.Id is EeUnitId.Clubman or EeUnitId.CopperAxeman)
                return WorldCue.Shield;
            if (c.Source?.EeSpec?.Id is EeUnitId.BronzeSpearman or EeUnitId.SteelPikeman or EeUnitId.MatchlockPike)
                return WorldCue.PikeHit;
            if (c.Kind==BattleContactKind.Charge || c.Target?.Armor>12) return WorldCue.Armor;
            return c.Source?.StrikeNumber%2==1 ? WorldCue.Blade : WorldCue.Clash1;
        }

        Transform NearestFighter(RtsUnit unit,Vector3 point)
        {
            if (unit==null || !regiments.TryGetValue(unit.UnitId,out var group) || group.Soldiers==null) return null;
            int slot=group.HitSlot;
            int live=Mathf.Min(group.Soldiers.Length,unit.VisualModels);
            if (slot>=0 && slot<live && group.Soldiers[slot] && group.Soldiers[slot].gameObject.activeInHierarchy)
                return group.Soldiers[slot].transform;
            Transform closest=null;
            float best=float.MaxValue;
            for(int i=0;i<live;i++)
            {
                var actor=group.Soldiers[i];
                if (!actor || !actor.gameObject.activeInHierarchy) continue;
                float d=(actor.transform.position-point).sqrMagnitude;
                if (d>=best) continue;
                closest=actor.transform;
                best=d;
            }
            return closest;
        }

        void RenderBattleContacts(FlatScrollNavigator nav,Camera camera,float dt)
        {
            contactNav=nav;
            embers??=new TownBattleEmbers(root);
            projectContact??=AtContact;
            if (dt>0)
            {
                bladeLevel=Mathf.MoveTowards(bladeLevel,0,dt*.33f);
                gunLevel=Mathf.MoveTowards(gunLevel,0,dt*.26f);
                WorldSound mix=null;
                bool audible=camera && camera.TryGetComponent<WorldSound>(out mix) && mix.Audible;
                int impactBudget=5;
                while (Sim.ReadContact(ref contactCursor,out var ev))
                {
                    ContactCount++;
                    if (Sim.Elapsed-ev.Time>.30f || !AtContact(ev.X,ev.Z,out var ground,out var axes)) continue;
                    if (ev.IsMelee)
                    {
                        bool block=ev.Kind==BattleContactKind.Parry;
                        bool broken=ev.Kind==BattleContactKind.GuardBreak;
                        bool ram=ev.Source?.EeSpec?.Id==EeUnitId.BatteringRam;
                        bool horse=ev.Kind==BattleContactKind.Charge;
                        if(audible)
                        {
                            WorldSound.AtSurface(camera,StrikeCue(ev),ground,block?.49f:horse||ram?.48f:.405f);
                            // A single visible contact represents the front of a
                            // company. Its crowd bed must not depend on whether
                            // a simultaneous weapon voice got a free channel.
                            Vector3 onScreen=camera.WorldToViewportPoint(ground);
                            if(onScreen.z>0 && onScreen.x>=0 && onScreen.x<=1 && onScreen.y>=0 && onScreen.y<=1)
                            {
                                int strength=Mathf.Min(ev.Source?.SoldiersAlive??0,ev.Target?.SoldiersAlive??0);
                                bladeLevel=Mathf.Min(1,bladeLevel+Mathf.Lerp(.29f,.77f,Mathf.Clamp01(strength/85f)));
                            }
                        }
                        var feet=NearestFighter(ev.Target,ground) ?? NearestFighter(ev.Source,ground);
                        // The front can be several metres wide. Anchor chips and
                        // sparks to the struck file rather than the unit centre.
                        var offset=feet ? Quaternion.Inverse(axes)*(feet.position+feet.forward*(.43f*scale)-ground)/scale :
                            Vector3.zero;
                        if(offset.sqrMagnitude>36)offset=Vector3.zero;
                        embers.Add(ev.X+offset.x,ev.Z+offset.z,1.12f,ev.Time,block?.95f:horse||ram?1.05f:broken?.78f:.48f,false,true);
                        ContactEffects++;
                        // Routine cuts use the small steel glints. Reserve
                        // the drawn Han accent for a parry, shock or heavy hit.
                        if (impactBudget<=0 || !(block || broken || ram || horse || ev.Power>.84f)) continue;
                        if (!feet) continue;
                        var action=block ? TownHanImpactKind.Parry : broken ? TownHanImpactKind.GuardBreak :
                            horse || ram ? TownHanImpactKind.Slam : ev.Power>.84f ? TownHanImpactKind.Heavy : TownHanImpactKind.Hit;
                        var dir=feet.position-ground;
                        if (impacts.Play(action,feet,dir,camera,ev.Target?.UnitId ?? -1,sound:false))
                        { impactBudget--; ContactEffects++; }
                        continue;
                    }
                    if (ev.Kind==BattleContactKind.Shot)
                    {
                        WorldCue cue=FireCue(ev.Source,ev.Projectile);
                        float power=cue switch
                        {
                            WorldCue.Cannon=>.61f, WorldCue.NavalGun=>.55f, WorldCue.Pulse=>.26f, WorldCue.Burst=>.36f,
                            WorldCue.Bow or WorldCue.Crossbow=>.43f, WorldCue.Sling=>.46f, _=>.44f
                        };
                        if (audible && WorldSound.AtSurface(camera,cue,ground,power))
                        {
                            if (cue is WorldCue.Bow or WorldCue.Crossbow or WorldCue.Thrower or WorldCue.Sling)
                                bladeLevel=Mathf.Min(1,bladeLevel+.22f);
                            else gunLevel=Mathf.Min(1,gunLevel+.30f);
                        }
                        continue;
                    }
                    if (ev.Kind==BattleContactKind.Ricochet)
                    {
                        if (audible) WorldSound.AtSurface(camera,WorldCue.Ricochet,ground,.24f);
                        embers.Add(ev.X,ev.Z,.13f,ev.Time,.48f,false,true);
                        ContactEffects++;
                        continue;
                    }
                    if (ev.Kind==BattleContactKind.Flyby)
                    {
                        if (audible && !SiegeThrower(ev.Source) && ev.Source?.EeSpec?.Id!=EeUnitId.StoneSlinger)
                            WorldSound.AtSurface(camera,WorldCue.ArrowPass,ground,.125f);
                        continue;
                    }
                    if (ev.Kind!=BattleContactKind.Impact) continue;
                    bool water=IsOverWater(ev.X);
                    if(ev.Projectile==RtsProjectileKind.Arrow) LodgeArrows(ev);
                    bool heavy=ev.Projectile is RtsProjectileKind.Cannonball or RtsProjectileKind.ArtilleryShell or
                        RtsProjectileKind.ExplosiveShell or RtsProjectileKind.Torpedo or RtsProjectileKind.AirBomb or
                        RtsProjectileKind.GuidedMissile or RtsProjectileKind.CanisterShot;
                    if (heavy || SiegeThrower(ev.Source))
                    {
                        if(!water)
                        {
                            // Stone shot cuts a divot without burning the grass.
                            bool stone=SiegeThrower(ev.Source);
                            StampWear(new Vector2(ev.X,ev.Z),stone?1.52f:2.55f,220f,impact:true,scorch:!stone);
                        }
                        var cue=water ? WorldCue.WaterHit : SiegeThrower(ev.Source) ? WorldCue.StoneHit : WorldCue.Detonation;
                        if (audible) WorldSound.AtSurface(camera,cue,ground,water?.46f:.44f);
                        if (!SiegeThrower(ev.Source))
                        {
                            embers.Add(ev.X,ev.Z,.19f,ev.Time,ev.Hit?1f:.76f,water,false);
                            ContactEffects++;
                        }
                    }
                    else if (ev.Hit && ev.Projectile==RtsProjectileKind.Arrow)
                    {
                        if (audible) WorldSound.AtSurface(camera,
                            ev.Source?.EeSpec?.Id==EeUnitId.StoneSlinger ? WorldCue.Armor : WorldCue.ArrowHit,ground,.31f);
                    }
                    else if (ev.Hit && ev.Target?.Armor>=14f)
                    {
                        embers.Add(ev.X,ev.Z,.91f+ev.Target.Altitude,ev.Time,.51f,water,true);
                        ContactEffects++;
                    }
                }
                if (audible)
                {
                    foreach (var u in Sim.Units)
                    {
                        if (!u.IsAlive || !regiments.TryGetValue(u.UnitId,out var rv)) continue;
                        // Melee exchanges can be more than a second apart.
                        // Let the visible engaged front sustain the crowd bed
                        // between impacts, even for off-centre charges.
                        if(rv.ContactDepth>.45f && u.Action is RtsUnitAction.Melee or RtsUnitAction.Bracing
                            && u.TargetUnitId>=0 && AtContact(u.X,u.Z,out var front,out _))
                        {
                            Vector3 onScreen=camera.WorldToViewportPoint(front);
                            if(onScreen.z>0 && onScreen.x>=0 && onScreen.x<=1 && onScreen.y>=0 && onScreen.y<=1)
                                bladeLevel=Mathf.Max(bladeLevel,.74f*rv.ContactDepth);
                        }
                        bool gallop=u.Domain==EeDomain.Land && u.Mounted && u.Action is RtsUnitAction.Flanking or RtsUnitAction.Charging or RtsUnitAction.Pursuing;
                        bool cycle=u.Arm==RtsArmType.Artillery && u.Action==RtsUnitAction.Reloading && u.ReloadProgress>.06f &&
                            u.ReloadProgress<.82f && !SiegeThrower(u) && u.EeSpec?.Id!=EeUnitId.BatteringRam;
                        if (((gallop && !rv.Galloping) || (cycle && !rv.Loading)) && AtContact(u.X,u.Z,out var here,out _))
                            WorldSound.AtSurface(camera,gallop ? WorldCue.Hooves : WorldCue.Breech,here,gallop?.29f:.19f);
                        if (gallop && !rv.Galloping && AtContact(u.X,u.Z,out var horse,out _))
                            WorldSound.AtSurface(camera,WorldCue.Whinny,horse,.115f);

                        // Bases and aircraft on the far side of the arena should
                        // not play a flyby. Trigger once on a close moving pass.
                        bool pass=u.EeSpec?.Id is EeUnitId.BiplaneFighter or EeUnitId.PropFighter or EeUnitId.TacticalBomber
                            && u.HullSpeed>.8f && u.Action is RtsUnitAction.Marching or RtsUnitAction.Firing;
                        if (pass && AtContact(u.X,u.Z,out var air,out var up))
                        {
                            air+=up*Vector3.up*(u.Altitude*scale);
                            var pos=camera.WorldToViewportPoint(air);
                            pass=pos.z>0 && pos.x>.08f && pos.x<.92f && pos.y>.08f && pos.y<.92f;
                            if (pass && !rv.AircraftOnPass) WorldSound.AtSurface(camera,WorldCue.Propeller,air,.18f);
                        }
                        else pass=false;
                        rv.AircraftOnPass=pass;
                        if (u.EeSpec?.Id is EeUnitId.BattleTank or EeUnitId.ModernMbt &&
                            u.HullSpeed>.38f && Sim.Elapsed>=rv.NextTracksAt && AtContact(u.X,u.Z,out var track,out _))
                        {
                            WorldSound.AtSurface(camera,WorldCue.Tracks,track,.165f);
                            rv.NextTracksAt=Sim.Elapsed+4.35f;
                        }
                        rv.Galloping=gallop;
                        rv.Loading=cycle;
                    }
                    mix.BattleIntensity(bladeLevel,gunLevel);
                }
            }
            embers.Render(Sim.Elapsed,scale,camera,projectContact);
        }

        // Time the attack, recovery and guard clips to the last simulation contact.
        void CombatPose(HanTownVillager actor,RegimentVisual group,RtsUnit u,int index)
        {
            bool front=group.ContactDepth>.5f && index<group.FrontFiles;
            float stagger=index==group.HitSlot ? 0f : (index%5)*.032f;
            float sinceHit=Sim.Elapsed-u.LastStruckAt-stagger;
            if (index==group.HitSlot && sinceHit>=0 && sinceHit<.28f)
            {
                bool guarded=u.LastContact==BattleContactKind.Parry;
                bool staggered=u.LastContact==BattleContactKind.GuardBreak;
                float recoil=Mathf.Sin(sinceHit/.28f*Mathf.PI)*(guarded?.15f:staggered?.72f:.42f);
                actor.SetHanCombatPose(guarded?"block":staggered?"guardBreak":"hurt",sinceHit,
                    recoil,index%2==0 ? 1 : -1,new Vector2(.012f*recoil,-.04f*recoil));
                return;
            }
            float age=Sim.Elapsed-u.LastStrikeAt-(index==group.StrikeSlot?0f:stagger);
            if(!front || (index!=group.StrikeSlot && (index+u.StrikeNumber)%3!=0))
            {
                actor.SetHanCombatPose("guard",Sim.Elapsed*.78f+index*.093f);
                return;
            }
            if (age<0 || u.Action==RtsUnitAction.Bracing || age>.50f && u.AttackCooldown>.27f)
            {
                actor.SetHanCombatPose("guard",Sim.Elapsed+stagger);
                return;
            }
            string clip=((index+Mathf.RoundToInt(u.LastStrikeAt*3))%3) switch {0=>"atk1",1=>"atk2",_=>"atk3"};
            actor.SetHanCombatPose(clip,age>.5f?Mathf.Max(0,.27f-u.AttackCooldown):.27f+age);
        }
    }
}
