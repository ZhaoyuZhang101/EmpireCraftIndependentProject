using System;

namespace EmpireCraft.Core
{
    public enum BattleContactKind : byte
    {
        Strike, Parry, GuardBreak, Charge, Shot, Impact, Flyby, Rout, Rally, Ricochet
    }

    public readonly struct BattleContact
    {
        public readonly BattleContactKind Kind;
        public readonly RtsUnit Source, Target;
        public readonly RtsProjectileKind Projectile;
        public readonly float X,Z,Time,Power;
        public readonly bool Hit;
        public bool IsMelee => Kind<=BattleContactKind.Charge;

        internal BattleContact(BattleContactKind kind, RtsUnit source,RtsUnit target, float x,float z,float time,
            RtsProjectileKind projectile,float power,bool hit)
        {
            Kind=kind; Source=source; Target=target; X=x; Z=z; Time=time;
            Projectile=projectile; Power=power; Hit=hit;
        }
    }

    public sealed partial class RtsUnit
    {
        public BattleContactKind LastContact { get; internal set; }
        public float LastStruckAt { get; internal set; } = -100f;
        public float LastStrikeAt { get; internal set; } = -100f;
        public float LastSwingLength { get; internal set; } = 1f;
        public int StrikeNumber { get; internal set; }
        internal float GuardDelay, VelocityX, VelocityZ, OldX, OldZ;
        internal bool SampledPosition;
        public float HullSpeed => (float)Math.Sqrt(VelocityX*VelocityX+VelocityZ*VelocityZ);
        public float Endurance => MaxStamina>0 ? Clamp01(Stamina/MaxStamina) : 1;
        public bool Mounted => Arm==RtsArmType.Cavalry && (EeSpec==null || EeSpec.Id is
            EeUnitId.ScoutOutrider or EeUnitId.LightHorseman or EeUnitId.HeavyCataphract or EeUnitId.BronzeChariot or EeUnitId.CuirassierDragoon);

        internal void PrepareMotion(float dt)
        {
            if (SampledPosition)
            {
                float k=Math.Min(1f,dt*10f);
                VelocityX+=(Math.Clamp((X-OldX)/dt,-Speed,Speed)-VelocityX)*k;
                VelocityZ+=(Math.Clamp((Z-OldZ)/dt,-Speed,Speed)-VelocityZ)*k;
            }
            OldX=X; OldZ=Z; SampledPosition=true;
            GuardDelay=Math.Max(0f,GuardDelay-dt);
            if (Domain!=EeDomain.Land || Arm==RtsArmType.Artillery || Arm==RtsArmType.Cavalry && !Mounted) return;
            float change=Action switch
            {
                RtsUnitAction.Melee or RtsUnitAction.BayonetAssault => -1.5f,
                RtsUnitAction.Charging or RtsUnitAction.Pursuing => -5.4f,
                RtsUnitAction.Flanking or RtsUnitAction.Skirmishing => -2.8f,
                RtsUnitAction.Routing or RtsUnitAction.Disrupted => -.8f,
                RtsUnitAction.Marching => 1f,
                RtsUnitAction.Rallying or RtsUnitAction.SortieFallback => 9f,
                _ => 4f
            };
            Stamina=Math.Clamp(Stamina+change*dt,0f,MaxStamina);
        }
    }

    public sealed partial class RtsFieldBattleSim
    {
        // A camera is just a consumer. A slow renderer cannot stall AI, mutate RNG, or grow this queue.
        public const int EventCapacity=128;
        readonly BattleContact[] contacts=new BattleContact[EventCapacity];
        public long ContactSerial { get; private set; }
        public int Parries { get; private set; }
        public int GuardsBroken { get; private set; }
        public int PredictedShots { get; private set; }

        public bool ReadContact(ref long cursor,out BattleContact result)
        {
            if (cursor>=ContactSerial) { result=default; return false; }
            cursor=Math.Max(Math.Max(0,cursor),ContactSerial-EventCapacity);
            result=contacts[cursor++%EventCapacity];
            return true;
        }

        void Emit(BattleContactKind kind,RtsUnit source,RtsUnit target,float x,float z,
            RtsProjectileKind projectile=default,float power=1f,bool hit=true)
        {
            contacts[ContactSerial++%EventCapacity]=new BattleContact(kind,source,target,x,z,Elapsed,projectile,power,hit);
        }

        void Launch(RtsProjectile p)
        {
            var source=FindUnit(p.SourceUnitId);
            var target=FindUnit(p.TargetUnitId);
            if (p.BounceIndex==0)
            {
                if (target!=null && target.IsAlive && p.Duration>.12f && p.Kind!=RtsProjectileKind.GuidedMissile)
                {
                    // Estimate flight from measured movement, never from hidden future orders.
                    float lead=Math.Min(.68f,p.Duration)*.72f;
                    float x=target.VelocityX*lead,z=target.VelocityZ*lead;
                    if (x*x+z*z>.02f)
                    {
                        p.TargetX=ClampDomainX(target,p.TargetX+x);
                        p.TargetZ=ClampArenaZ(p.TargetZ+z);
                        PredictedShots++;
                    }
                }
                Emit(BattleContactKind.Shot,source,target,p.StartX,p.StartZ,p.Kind);
            }
            else Emit(BattleContactKind.Ricochet,source,target,p.StartX,p.StartZ,p.Kind);
            Projectiles.Add(p);
        }

        void AdvanceFlight(RtsProjectile p,float before,float dt)
        {
            if (p.Kind==RtsProjectileKind.GuidedMissile)
            {
                var target=FindUnit(p.TargetUnitId);
                if (target!=null && target.IsAlive)
                {
                    float k=Math.Min(1f,dt*9f);
                    p.TargetX+=(target.X-p.TargetX)*k;
                    p.TargetZ+=(target.Z-p.TargetZ)*k;
                    p.TargetY+=(target.Altitude+.55f-p.TargetY)*k;
                }
            }
            if (p.Kind==RtsProjectileKind.Arrow && before<.54f && p.Progress>=.54f)
                Emit(BattleContactKind.Flyby,FindUnit(p.SourceUnitId),FindUnit(p.TargetUnitId),
                    p.StartX+(p.TargetX-p.StartX)*.54f,p.StartZ+(p.TargetZ-p.StartZ)*.54f,p.Kind);
        }

        void Strike(RtsUnit source,RtsUnit target,float rawDamage,bool flanking,bool armorPiercing,
            float cohesionShock=0f,float extraMoraleShock=0f,bool rearAttack=false,float shockDirX=0f,float shockDirZ=0f,
            bool charge=false)
        {
            if (!source.IsAlive || !target.IsAlive) return;
            var kind=charge ? BattleContactKind.Charge : BattleContactKind.Strike;
            source.LastStrikeAt=Elapsed;
            source.LastSwingLength=Math.Max(.65f,source.AttackCooldown);
            source.StrikeNumber++;
            float weight=rawDamage*(.74f+.26f*source.Endurance);
            source.Stamina=Math.Max(0,source.Stamina-(charge ? 12f : 3.2f));
            bool braced=target.Action==RtsUnitAction.Bracing || target.Formation is RtsFormation.Square or RtsFormation.Tercio;
            bool front=!rearAttack && !flanking || braced && target.Formation==RtsFormation.Square;
            if (front && target.IsCombatCapable && target.Arm==RtsArmType.Infantry && target.GuardDelay<=0f &&
                target.Cohesion>32f && (braced || !charge && (source.StrikeNumber+target.UnitId)%3==0))
            {
                float cost=charge ? 19f : 8f;
                target.GuardDelay=braced ? .42f : .72f;
                if (target.Stamina<cost || target.Cohesion<40f)
                {
                    kind=BattleContactKind.GuardBreak;
                    GuardsBroken++;
                    cohesionShock+=13f;
                    extraMoraleShock+=6.5f;
                    weight*=1.14f;
                    target.GuardDelay=2f;
                }
                else
                {
                    kind=BattleContactKind.Parry;
                    Parries++;
                    weight*=braced ? .56f : .70f;
                    cohesionShock*=.45f;
                    extraMoraleShock*=.25f;
                }
                target.Stamina=Math.Max(0,target.Stamina-cost);
            }
            int before=target.SoldiersAlive;
            float damage=target.ApplyDamage(weight,flanking,armorPiercing,cohesionShock,extraMoraleShock,rearAttack,shockDirX,shockDirZ);
            source.Kills+=Math.Max(0,before-target.SoldiersAlive);
            target.LastContact=kind;
            target.LastStruckAt=Elapsed;
            Emit(kind,source,target,(source.X+target.X)*.5f,(source.Z+target.Z)*.5f,
                power:Math.Clamp(damage/Math.Max(1,rawDamage),.16f,1.5f));
            RecordCasualtiesIfAny(target);
        }

        void PayMissileLoss(RtsUnit source,RtsUnit target,RtsProjectile shot,int before)
        {
            shot.HitUnit=true;
            if (source!=null) source.Kills+=Math.Max(0,before-target.SoldiersAlive);
            target.LastContact=BattleContactKind.Impact;
            target.LastStruckAt=Elapsed;
            RecordCasualtiesIfAny(target);
        }
    }
}
