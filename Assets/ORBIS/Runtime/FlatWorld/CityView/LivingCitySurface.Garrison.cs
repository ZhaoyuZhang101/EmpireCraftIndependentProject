using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A single allocation order for the whole site. Reserve the assault,
        // then every intact portal in ring order, before any camera culling.
        // Patrols and the country post can use only the remaining slots.
        readonly List<TownSoldier> currentGarrison=new(96),duty=new(48),besiegers=new(4);
        readonly List<TownSoldier> operators=new(2);
        readonly List<(TownSoldier soldier,Vector3 feet,string post)> militaryFigures=new(52);
        int effectiveGuard,assignedGateSlots,wallDefenders,wallAttackers,nextGuard;
        int AssaultWidth=>Mathf.Clamp(Mathf.FloorToInt((float)contact.Length/1.85f),1,4);

        void ClearGarrison()
        {
            currentGarrison.Clear();duty.Clear();besiegers.Clear();militaryFigures.Clear();
            effectiveGuard=assignedGateSlots=wallDefenders=wallAttackers=nextGuard=0;
        }

        void PrepareGarrison()
        {
            ClearGarrison();
            BeginWatchFrame();
            if(districtOwner!=null || Town==null || actors==null || frame.PixelsPerMetre<2.8f ||
                (rings.Count==0 && plan.Layout.CountryPost==null && !Town.IsNight))return;
            effectiveGuard=TownWallDefense.PresentInfantry(site.City,site.Key,site.Tile,currentGarrison,96);
            // Named assignments own the first places in the same roll. The
            // rest alternate shifts, without multiplying the number present.
            int slot=0;
            foreach(var person in Town.People)
            {
                if(slot>=currentGarrison.Count || duty.Count==48)break;
                if(person.GuardRole!=TownGuardRole.Infantry)continue;
                if(martialLaw || person.NightShift==Town.IsNight)duty.Add(currentGarrison[slot]);
                slot++;
            }
            for(;slot<currentGarrison.Count && duty.Count<48;slot++)
                if(martialLaw || currentGarrison.Count==1 || (slot%2==1)==Town.IsNight)duty.Add(currentGarrison[slot]);

            if(!Engaged || front==null || contact.Length<=0)return;
            if(Exercising)
            {
                int reserves=duty.Count>=4?2:duty.Count>=3?1:0;
                wallDefenders=wallAttackers=Mathf.Min(AssaultWidth,(duty.Count-reserves)/2);
                for(int i=0;i<wallDefenders;i++)ClaimWatch(WatchDuty.Wall,contact.Centre,i);
                for(int i=0;i<wallAttackers;i++)besiegers.Add(ClaimWatch(WatchDuty.Storm,contact.Centre,i));
                operators.Clear();
                while(nextGuard<duty.Count && operators.Count<2)operators.Add(ClaimWatch(WatchDuty.Battery,contact.Centre,operators.Count));
            }
            else
            {
                TownWallDefense.AssaultRoll(site.City,site.Key,site.Tile,realm,contactSide,besiegers);
                wallAttackers=Mathf.Min(AssaultWidth,besiegers.Count);
                wallDefenders=Mathf.Min(AssaultWidth,duty.Count);
                for(int i=0;i<wallDefenders;i++)ClaimWatch(WatchDuty.Wall,contact.Centre,i);
            }
        }

        int AssignGate(CityStreetWallPlan.Portal gate)
        {
            if(nextGuard>=duty.Count || Town.WallsAreCeremonial || gate.WaterGate ||
                surveyedGates.TryGetValue(gate.Centre,out var works) && works.Water)return -1;
            int first=nextGuard;
            ClaimWatch(WatchDuty.Gate,gate.Centre,0);
            if(nextGuard<duty.Count)ClaimWatch(WatchDuty.Gate,gate.Centre,1);
            assignedGateSlots+=nextGuard-first;
            return first;
        }

        static int Uniform(TownSoldier member)=>member.Uniform;

        internal bool PostedOutside(TownSoldier person)
        {
            if(!Visible || site.Tile!=person.Station)return false;
            for(int i=0;i<nextGuard;i++)
                if(duty[i].Identity==person.Identity)return true;
            foreach(var entry in militaryFigures)
                if(entry.soldier.Identity==person.Identity)return true;
            return false;
        }

        void Soldier(TownSoldier member,Matrix4x4 model,string post,bool lit,string action,float phase)
        {
            militaryFigures.Add((member,model.MultiplyPoint3x4(Vector3.zero),post));
            actors.Soldier(model,member.Attacking ? enemy : null,lit,action,phase,Uniform(member));
        }

        internal bool SoldierAt(Vector2 pixel,out string text)
        {
            text=null;
            if(!Visible || militaryFigures.Count==0 || !frame.Viewport.Contains(pixel))return false;
            float radius=Mathf.Max(4f,frame.PixelsPerMetre*.4f);
            float best=radius*radius,nearest=float.MaxValue;
            int match=-1;
            for(int i=0;i<militaryFigures.Count;i++)
            {
                var feet=militaryFigures[i].feet;
                var span=frame.Screen(feet+Vector3.up*1.78f)-frame.Screen(feet);
                var cursor=pixel-frame.Screen(feet);
                float t=Mathf.Clamp01(Vector2.Dot(span,cursor)/Mathf.Max(.01f,span.sqrMagnitude));
                float d=(cursor-span*t).sqrMagnitude;
                if(d>best)continue;
                float z=Vector3.Dot(feet+Vector3.up*(1.78f*t)-frame.Ground(pixel,1024),frame.Forward);
                if(match>=0 && d==best && z>=nearest)continue;
                match=i;best=d;nearest=z;
            }
            if(match<0 || HouseAt(pixel,out float roof)!=null && roof<nearest-.2f)return false;
            var item=militaryFigures[match];
            var who=item.soldier;
            string nation=site.City.World.RealmByKey(who.RealmId)?.Name;
            text=$"{nation} · {who.FormationName} · {who.BranchName} {who.Slot+1} 号 · 实兵 {who.Present} 人 · {site.Name} {item.post}";
            return true;
        }
    }
}
