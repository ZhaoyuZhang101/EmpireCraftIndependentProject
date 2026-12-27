using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Real damage was already applied by the front. The presentation uses
        // one flight per recorded shot, never a wall-clock damage tick.
        Mesh siegeThrower,siegeLever,siegeCannon,siegeBall,siegeStone;
        int batteryMonth=-1, batterySection=-1, batteryRealm=-1;
        bool powder, batterySited;
        Vector3 firingPoint, batteryTarget;
        string artilleryFamily;
        long company=-1;
        internal int BatteryCrewCount { get; private set; }
        internal int StreetRetreats { get; private set; }
        float shotStart=-100, nextSiegeRead;
        internal int SiegeShots { get; private set; }
        internal int SiegeStrikes { get; private set; }
        internal int SiegeBreaches { get; private set; }
        internal bool IncomingShot { get; private set; }

        void DisposeBattery()
        {
            if(siegeThrower) ReleaseModel(siegeThrower);
            if(siegeLever) ReleaseModel(siegeLever);
            if(siegeCannon) ReleaseModel(siegeCannon);
            if(siegeBall) ReleaseModel(siegeBall);
            if(siegeStone) ReleaseModel(siegeStone);
            siegeThrower=siegeLever=siegeCannon=siegeBall=siegeStone=null;
            shotStart=-100;
            batteryMonth=batterySection=batteryRealm=-1;
            nextSiegeRead=0;
            IncomingShot=batterySited=false;
            company=-1;
            operators.Clear();
            BatteryCrewCount=0;
        }

        // Survey the ground once per wall position. If no battery can stand
        // on dry, unbuilt land we show the impact alone, not guns on water.
        bool Emplacement(Vector3 hit,Vector3 outward,Vector3 across)
        {
            if(batterySited && hit==batteryTarget)return true;
            var ground=plan.City.Site.Terrain;
            for(int step=0;step<12;step++)
            {
                var p=hit+outward*(17f-3f*(step/3))+across*(step%3==0?3.5f:step%3==1?-3.5f:0f);
                bool clear=true;
                for(int x=-1;x<=1 && clear;x++)
                for(int y=-1;y<=1;y++)
                {
                    var pt=p+(across*x+outward*y)*2.15f;
                    if(ground!=null && (ground.IsWater(pt.x,pt.z)||ground.IsSteep(pt.x,pt.z)))
                    { clear=false;break; }
                }
                if(!clear)continue;
                var point=new CityPoint(p.x,p.z);
                foreach(var lot in plan.Layout.Lots)
                {
                    foreach(var b in lot.Buildings)
                    {
                        var d=point-b.Centre;
                        if(System.Math.Abs(d.X*b.Axis.X+d.Y*b.Axis.Y)<b.Width*.5+2.2 &&
                            System.Math.Abs(d.X*b.Axis.Y-d.Y*b.Axis.X)<b.Depth*.5+2.2)
                        { clear=false;break; }
                    }
                    if(!clear)break;
                }
                if(!clear)continue;
                batteryTarget=hit;firingPoint=p;batterySited=true;
                return true;
            }
            return false;
        }

        void ServeBattery(Vector3 at,Quaternion heading,float t)
        {
            if(actors==null)return;
            for(int i=0;i<operators.Count;i++)
            {
                var who=operators[i];
                float side=i==0?-1:1;
                // Rammer at the breech, second man works the windlass.
                // Both withdraw from recoil and lean in to reset the weapon.
                float phase=Mathf.Repeat(t+.24f*i+12,2f)/2f;
                float load=Mathf.Sin(Mathf.PI*Mathf.Clamp01((phase-.26f)/.70f));
                var feet=at+heading*new Vector3(side*(1.66f-.34f*load),.045f,i==0?-.72f:.28f);
                var facing=heading*Quaternion.Euler(0,-side*(66+12*i),0);
                var watch=WatchTrack(who,WatchDuty.Battery,at);
                var model=PlaceWatch(who,ref watch,feet,facing*Vector3.forward,1.2f,13*load);
                militaryFigures.Add((who,watch.Feet,Exercising?"操机演练":powder?"火炮装填":"投石机绞盘"));
                actors.Soldier(model,who.Attacking?artilleryFamily:null,false,load>.02f?"atk1":"guard",
                    Mathf.Clamp01((phase-.26f)/.70f),Uniform(who),true);
                BatteryCrewCount++;
            }
        }

        bool CombatZone(out Vector2 origin,out Vector2 end)
        {
            bool assault=Engaged && contact.Length>0;
            bool battery=batterySited && operators.Count!=0 && streetTime-shotStart<12f;
            if(!assault && !battery) {origin=end=default;return false;}
            var p=assault?P(contact.Centre):batteryTarget;
            origin=new Vector2(p.x,p.z);
            end=battery && (p-batteryTarget).sqrMagnitude<64 ?
                new Vector2(firingPoint.x,firingPoint.z):origin;
            return true;
        }

        readonly CitySiegeMarks beforeHit=new();
        readonly System.Collections.Generic.HashSet<(int key,int realm,int section,long unit)> witnessed=new();
        EmpireWorld batteryWorld;
        int witnessedMonth=-1;

        internal CityStreetWallPlan.Span SiegeTarget()
        {
            if(rings==null || site?.City==null)return default;
            if(!Exercising && TownWallDefense.TryGetLastVolley(site.City,site.Key,site.Tile,out var shot) &&
                shot.Month==site.City.World.Month && (uint)shot.Section<20 &&
                TownWallDefense.DamageStage(site.City,site.Key,site.Tile,shot.Section)>0)
            {
                // The map layer checks on a slower cadence than the game
                // clock. Never focus a neighbouring intact segment meanwhile.
                if(CityStreetWallPlan.Stage(marks,shot.Section)==0)return default;
                foreach(var ring in rings)if(ring.Rank==taken)return ring.HitSpan(shot.Section);
            }
            return contact;
        }

        void ReadBattery()
        {
            if(Exercising || districtOwner!=null || site.City==null)return;
            float now=streetTime;
            if(now<nextSiegeRead)
            {
                // Shots may be polled. Live crew must leave immediately if
                // their company is destroyed, withdrawn or no longer hostile.
                if(operators.Count>0 && batterySection>=0 && now-shotStart<13f)
                    TownWallDefense.BatteryRoll(site.City,site.Key,site.Tile,batteryRealm,batterySection/5,
                        operators,2,company);
                return;
            }
            nextSiegeRead=now+.24f;
            var world=site.City.World;
            if(world!=batteryWorld || witnessedMonth!=world.Month)
            {
                batteryWorld=world;
                witnessedMonth=world.Month;
                witnessed.Clear();
            }
            if(marks==null || world.LiveWars.Count==0 ||
                !TownWallDefense.TryGetLastVolley(site.City,site.Key,site.Tile,out var volley) ||
                world.Month!=volley.Month || (uint)volley.Section>=20 || CityStreetWallPlan.Stage(marks,volley.Section)==0 ||
                TownWallDefense.BatteryRoll(site.City,site.Key,site.Tile,volley.RealmId,volley.Section/5,
                    operators,2,volley.Company)==0)
            { operators.Clear();return; }
            if(batteryMonth==volley.Month && batterySection==volley.Section && batteryRealm==volley.RealmId &&
                company==volley.Company)return;
            var edge=SiegeTarget();
            if(edge.Length<=0 || frame.PixelsPerMetre<2.8f || !frame.Visible(P(edge.Centre),12) ||
                !witnessed.Add((site.Key,volley.RealmId,volley.Section,volley.Company)))
            { operators.Clear();return; }
            batteryMonth=volley.Month; batterySection=volley.Section; batteryRealm=volley.RealmId;
            company=volley.Company;
            var invader=world.RealmByKey(batteryRealm);
            artilleryFamily=Names.PeopleOf(invader)??"Neutral";
            powder=EeUnitCatalog.CultureEpochTier(TechnologySystem.GetCultureOf(invader)??"")>=5;
            shotStart=now+.82f;
        }

        // Delay just the street representation until projectile contact. The
        // campaign, saved loss and the reconstruction ledger are never edited.
        CitySiegeMarks VisibleDamage(CityStreetWallPlan ring)
        {
            var actual=DamageFor(ring);
            if(actual==null || Exercising || ring.Rank!=taken || batterySection<0 || operators.Count==0 ||
                streetTime>=shotStart+FlightDuration || CityStreetWallPlan.Stage(actual,batterySection)==0)return actual;
            beforeHit.Damage=actual.Damage-(1UL<<(2*batterySection));
            beforeHit.FallenWalls=actual.FallenWalls;
            beforeHit.Remaining=actual.Remaining;
            beforeHit.UnderAttack=actual.UnderAttack;
            beforeHit.Reconstruction=actual.Reconstruction;
            return beforeHit;
        }

        void DrawBombardment()
        {
            IncomingShot=false;
            BatteryCrewCount=0;
            if(districtOwner!=null || site.City==null || rings==null || frame.PixelsPerMetre<2.8f)return;
            var wall=front;
            var edge=contact;
            float now=streetTime;
            int stage=lastStage;
            if(Exercising)
            {
                // Drills have an explicit timeline and a private training wall.
                if(wall==null || edge.Length<=0 || operators.Count==0)return;
                powder=wall.Wall.Era>=4;
                float elapsed=now-onset;
                shotStart=onset+(elapsed<9.61f?9:elapsed<11.61f?11:13)-FlightDuration;
                batterySection=edge.Section;
            }
            else
            {
                if(batteryMonth<0 || batterySection<0 || operators.Count==0 || now-shotStart>13f || marks==null)return;
                wall=null;
                foreach(var ring in rings)
                    if(ring.Rank==taken) {wall=ring;break;}
                if(wall==null)return;
                edge=wall.HitSpan(batterySection);
                stage=wall.SpanStage(edge,DamageFor(wall));
                if(edge.Length<=0 || stage<=0)return;
            }

            float t=now-shotStart;
            var impact=P(edge.Centre);
            if(t< -4.5f || t>12f || !frame.Visible(impact,32))return;
            var outward=P(edge.Outside);
            var across=P((edge.B-edge.A).Normalized);
            float h=CityStreetRampartArt.Height(Tier(wall));
            Vector3 target=impact+Vector3.up*(h*.66f);
            bool sited=Emplacement(impact,outward,across);
            var basePoint=sited?firingPoint:impact+outward*32f;
            var look=Quaternion.LookRotation(impact-basePoint,Vector3.up);
            float flight=FlightDuration;
            Vector3 muzzle=basePoint+look*(powder?new Vector3(0,.78f,1.56f):new Vector3(0,4.05f,.78f));
            if(sited && frame.Visible(basePoint,5))
            {
                ServeBattery(basePoint,look,t);
                if(powder)
                {
                    if(!siegeCannon)siegeCannon=TownArchitecture.FieldCannonMesh();
                    float recoil=t>=0 && t<.65f?.36f*Mathf.Sin(t*Mathf.PI/.65f):0;
                    Enqueue(siegeCannon,Matrix4x4.TRS(basePoint+outward*recoil,look,Vector3.one));
                }
                else
                {
                    if(!siegeThrower)siegeThrower=TownArchitecture.SiegeFrame();
                    if(!siegeLever)siegeLever=TownArchitecture.SiegeArm();
                    Enqueue(siegeThrower,Matrix4x4.TRS(basePoint,look,Vector3.one));
                    float angle=Mathf.Lerp(-81,19,Mathf.SmoothStep(0,1,(t+.46f)/.46f));
                    angle+=Mathf.Sin(Mathf.Max(t,0)*17)*Mathf.Exp(-Mathf.Max(t,0)*5)*7;
                    angle=Mathf.Lerp(angle,-81,Mathf.SmoothStep(0,1,(t-.62f)/.79f));
                    var pivot=basePoint+Vector3.up*1.98f;
                    var lever=look*Quaternion.Euler(angle,0,0);
                    Enqueue(siegeLever,Matrix4x4.TRS(pivot,lever,Vector3.one));
                    if(t<0)
                    {
                        if(!siegeBall)siegeBall=TownArchitecture.VolleyShot();
                        Enqueue(siegeBall,Matrix4x4.TRS(pivot+lever*(Vector3.up*2.18f),lever,Vector3.one*1.7f));
                    }
                }
            }
            if(t>=0 && t<streetDelta)
            {
                SiegeShots++;
                Hear(powder?WorldCue.Cannon:WorldCue.Thrower,muzzle,210,.64f);
            }
            if(sited && powder && t>=0 && t<1.6f)
            {
                if(t<.16f)WatchGlow(muzzle,2.1f,0xff9d32,(1-t/.16f)*1.4f);
                Wreath(muzzle,.76f,17,.65f*(1-t/1.6f),false);
            }
            if(t>=0 && t<flight && (sited || t>flight*.64f))
            {
                IncomingShot=true;
                if(!siegeBall)siegeBall=TownArchitecture.VolleyShot();
                float a=t/flight;
                var p=Vector3.Lerp(muzzle,target,a)+Vector3.up*((powder?2.2f:20f)*a*(1-a));
                Enqueue(siegeBall,Matrix4x4.TRS(p,look*Quaternion.Euler(t*260,0,0),Vector3.one*(powder?1.24f:1.7f)));
            }
            float elapsedHit=t-flight;
            if(elapsedHit<0)return;
            bool gap=stage==3;
            if(elapsedHit<streetDelta)
            {
                SiegeStrikes++;
                if(gap)SiegeBreaches++;
                Hear(powder?WorldCue.Detonation:WorldCue.StoneHit,target,145,.61f);
                if(gap)Hear(WorldCue.Breach,target,135,.59f);
            }
            if(elapsedHit<1.8f)
            {
                if(!siegeStone)siegeStone=TownArchitecture.VolleyDebris(wall.Timber);
                if(elapsedHit<.23f)WatchGlow(target,2.2f,0xffbd61,(1-elapsedHit/.23f)*(powder?1.6f:.52f));
                int count=gap?18:9;
                for(int i=0;i<count;i++)
                {
                    float spin=i*2.39996f+batterySection;
                    float life=elapsedHit-.018f*(i%4);
                    if(life<0)continue;
                    float y=target.y+(2.3f+Mathf.Sin(spin)*1.6f)*life-5.9f*life*life;
                    if(y<.07f)continue;
                    Vector3 off=across*(Mathf.Cos(spin)*2.9f)+outward*(1+Mathf.Sin(spin*7)*2.4f);
                    var piece=impact+off*life+Vector3.up*y;
                    Enqueue(siegeStone,Matrix4x4.TRS(piece,Quaternion.Euler(i*71+life*265,spin*61,life*136),
                        Vector3.one*(.51f+.21f*(i%4))));
                }
                for(int i=0;i<7;i++)
                {
                    float radius=(.58f+elapsedHit*1.38f)*(1+.1f*(i%3));
                    Vector3 plume=target+across*(Mathf.Sin(i*2.4f)*(.42f+elapsedHit*1.85f))+
                        Vector3.up*(elapsedHit*(.75f+.38f*i)) +outward*(.35f+elapsedHit*.9f);
                    WatchQuad(plume,frame.Right*radius,frame.Up*radius,0xb49c7e,
                        (1-elapsedHit/1.8f)*.75f,WatchEffect.Smoke,elapsedHit+i);
                }
            }
            if(gap && elapsedHit<10)
            {
                float burn=Mathf.Clamp01((10-elapsedHit)*.26f)*(1-WatchRain*.8f);
                var seat=impact+across*Mathf.Min(2.4f,(float)edge.Length*.36f)+outward*.65f;
                IncidentEffects(seat,1.36f,batterySection,burn,burn*.75f);
                Hear(WorldCue.Burning,seat,70,.40f*burn);
            }
        }

        float FlightDuration=>powder?.56f:1.14f;
    }

    public static partial class TownArchitecture
    {
        internal static Mesh SiegeFrame()
        {
            var a=new Form(false);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.74f;
                a.Box(x,.08f,0,.21f,.20f,3.64f,Timber);
                for(int end=-1;end<=1;end+=2)
                {
                    a.Beam(P(x,.17f,end*1.48f),P(x,1.98f,0),.15f,.17f,LightWood);
                    a.Box(0,.19f,end*1.46f,1.72f,.17f,.21f,DarkWood);
                    a.Box(x,.22f,end*1.42f,.23f,.18f,.26f,Ink);
                }
                a.Box(x,.92f,0,.19f,.17f,1.87f,Timber);
            }
            a.Box(0,1.91f,0,1.98f,.15f,.16f,DarkWood);
            return a.Finish("抛石机斜撑与绞轴");
        }

        internal static Mesh SiegeArm()
        {
            var a=new Form(false);
            a.Beam(P(0,-.85f,0),P(0,2.2f,0),.16f,.16f,Timber);
            a.Box(0,-.91f,0,.86f,.60f,.55f,DarkWood);
            for(int i=-1;i<=1;i+=2)
                a.Box(i*.30f,-.92f,0,.073f,.64f,.59f,Slate);
            a.Round(0,2.08f,0,.34f,.34f,.10f,1.3f,LightWood,10);
            return a.Finish("抛石机配重与投臂");
        }
    }
}
