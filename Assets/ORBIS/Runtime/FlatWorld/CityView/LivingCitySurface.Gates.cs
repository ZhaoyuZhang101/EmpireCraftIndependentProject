using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly float[] openings=new float[4];
        readonly Vector4[] lanterns=new Vector4[8];
        readonly Vector4[] lanternTints=new Vector4[8];
        readonly float[] lightPriority=new float[8];
        static readonly int LanternsId=Shader.PropertyToID("_CityLanterns");
        static readonly int LanternTintId=Shader.PropertyToID("_CityLanternTint");
        static readonly int LightCountId=Shader.PropertyToID("_CityLightCount");
        static readonly int ClockId=Shader.PropertyToID("_CityClock");
        int lanternCount, requestedClosed, watchBudget;
        bool gateInitialised, martialLaw, signalGates;
        internal int LitTorches => lanternCount;
        internal int WatchDrawn { get; private set; }
        internal FortificationGateController.Motion GateMotion(int face) => FortificationGateController.Sample(openings[face]);
        internal float Opening(int face) => GateMotion(face).Leaves;
        internal int BlockMask => closedSides;

        void UpdateGates(float dt)
        {
            bool curfew=Town?.StreetCurfew==true;
            martialLaw=marks?.UnderAttack==true || Engaged || Town?.UnderSiegeBlockade==true;
            requestedClosed=martialLaw ? 15 : Town?.StreetOrders(curfew)??0;
            float schedule=curfew ? Town.GateSchedule : 1;
            closedSides=0;
            signalGates=false;
            for (int side=0;side<4;side++)
            {
                int bit=1<<side;
                bool shut=(requestedClosed&bit)!=0;
                float end=FortificationGateController.Target(schedule,shut,curfew && Town.ScheduledGate(side),martialLaw);
                float before=openings[side];
                openings[side]=gateInitialised ? Mathf.MoveTowards(before,end,dt/TownFortifications.GateTravelSeconds) : end;
                signalGates|=gateInitialised && FortificationGateController.DepartedStop(before,openings[side]);
                // Closing reservations begin immediately. Pedestrians may cross an
                // opening only after both leaves have cleared the whole portal again.
                if (shut || !FortificationGateController.Cleared(openings[side])) closedSides|=bit;
            }
            gateInitialised=true;
            WatchDrawn=0;
            watchBudget=0;
            if (Town==null || rings.Count==0 || frame.PixelsPerMetre<2.8f) return;
            int assigned=0;
            foreach (var r in Town.People)
                if (r.GuardRole==TownGuardRole.Infantry && (r.NightShift==Town.IsNight || martialLaw)) assigned++;
            int garrison=Town.Recruited(TownGuardRole.Infantry);
            // A village without a paid garrison draws night watchmen from the
            // households. They are visual watch shifts, never additional combat power.
            int watch = !martialLaw && Town.IsNight ? Mathf.Min(16,site.Population/70) : 0;
            watchBudget=Mathf.Clamp(Mathf.Max(assigned+garrison,watch),0,48);
        }

        void DrawWatch(CityStreetWallPlan.Portal gate,Vector3 at,Quaternion rot,int tier)
        {
            if (watchBudget<=0 || Town==null || actors==null || Town.WallsAreCeremonial) return;
            surveyedGates.TryGetValue(gate.Centre,out var works);
            if(works.Water)return;
            // A court wall or raised deck takes up the tower apron. Move the
            // sentries to the two dry reveals between the grille and the hinge.
            bool sheltered=works.Court || works.Bridge || works.Compact;
            float offset=(float)gate.Width*.5f+(sheltered?-.68f:tier==1?1.1f:2.24f);
            float reach=CityStreetRampartArt.Width(tier)*.5f+
                (sheltered?.84f:tier==1?.59f:2.34f);
            for (int side=-1;side<=1 && watchBudget>0;side+=2)
            {
                var pos=at+rot*new Vector3(side*offset,.082f,-reach);
                if (!frame.Visible(pos,4)) continue;
                watchBudget--;
                WatchDrawn++;
                bool lit=Town.IsNight;
                var facing=rot*Quaternion.Euler(0,180+side*19,0);
                var model=Matrix4x4.TRS(pos,facing,Vector3.one);
                actors.Soldier(model,null,lit,null,streetTime+side*.32f,side>0?1:0);
                actors.SentryRain(model,lit,gate.Section*2+(side>0?1:0));
                if (lit)
                {
                    var flame=actors.HoldTorch(model,Enqueue);
                    AddLantern(flame,4.7f);
                    WatchGlow(flame,.94f,0xffa237,.78f);
                }
            }
        }
        void AddLantern(Vector3 pos,float radius)
        {
            float phase=pos.x*.071f+pos.z*.124f;
            float flame=.93f+.07f*Mathf.Sin(streetTime*9+phase*2)+.03f*Mathf.Sin(streetTime*17+phase);
            AddRadiance(pos,radius,new Vector4(1,.39f,.11f,flame*1.56f));
        }

        // Keep a bounded number of local sources. The visible lamp/torch and
        // its ground glow are independent of this additional lighting budget.
        void AddRadiance(Vector3 pos,float radius,Vector4 tint)
        {
            if (radius<=0 || tint.w<=0) return;
            float inv=1/(radius*radius);
            float score=((pos-frame.Centre).sqrMagnitude+1)*inv;
            int at=lanternCount;
            if(at==lanterns.Length)
            {
                at=0;
                for(int i=1;i<lightPriority.Length;++i)
                    if (lightPriority[i]>lightPriority[at])at=i;
                if(score>=lightPriority[at])return;
            }
            else ++lanternCount;
            lightPriority[at]=score;
            lanterns[at]=new Vector4(pos.x,pos.y,pos.z,inv);
            lanternTints[at]=tint;
        }
        static readonly int WindowLightId=Shader.PropertyToID("_CityWindowLight");
#if UNITY_EDITOR
        internal bool SkipWindowLight;
#endif
        Vector4 WindowLight()
        {
#if UNITY_EDITOR
            if (SkipWindowLight) return Vector4.zero;
#endif
            if (Town==null || !Town.IsNight || site.Population<=0) return Vector4.zero;
            double day=Town.GameDay+site.Location.Longitude/(2*System.Math.PI);
            float hour=24f*(float)(day-System.Math.Floor(day));
            var stage=Town.NightLifeStage;
            float late=Mathf.SmoothStep(0,1,Mathf.InverseLerp(20,25.5f,hour<12?hour+24:hour));
            float electric=stage==TownNightStage.ElectricNight?1:0;
            float evening=stage switch
            {
                TownNightStage.ElectricNight=>.69f,
                TownNightStage.NightMarket=>.46f,
                TownNightStage.OilLamps=>.34f,
                _=>.235f
            };
            float awake=Mathf.Lerp(evening,.055f+.115f*electric,late);
            float shop=Town.HasNightMarket?Mathf.Lerp(.91f,.23f,late):awake*.5f;
            if (Town.UnderSiegeBlockade) { awake*=.28f; shop=0; }
            return new Vector4(awake,shop,electric,.178f+.094f*electric);
        }

        void BindLanterns()
        {
            surface.SetVector(WindowLightId,WindowLight());
            Set(surface);
            if (paving) Set(paving);
            if (actors!=null) Set(actors.StreetMaterial);
            void Set(Material m)
            {
                m.SetInt(LightCountId,lanternCount);
                m.SetFloat(ClockId,streetTime);
                if (lanternCount>0)
                {
                    m.SetVectorArray(LanternsId,lanterns);
                    m.SetVectorArray(LanternTintId,lanternTints);
                }
            }
        }

        internal bool GateAt(Vector2 screen,out int side) =>
            HitGate(screen,out side,out float d) && (HouseAt(screen,out var roof)==null || d<roof);

        bool HitGate(Vector2 screen,out int side,out float nearest)
        {
            side=-1;
            nearest=float.MaxValue;
            if (rings==null || !Visible || frame.PixelsPerMetre < 1.2f) return false;
            var ray=new Ray(frame.Ground(screen,1024),frame.Forward);
            foreach (var ring in rings)
            {
                if (Fallen(ring)) continue;
                float h=CityStreetRampartArt.Height(Tier(ring))+(ring.Timber ? 2.4f : 5.55f);
                foreach (var gate in ring.Portals)
                {
                    if (ring.GateLost(gate,Damage(ring))) continue;
                    var rot=Quaternion.Inverse(Quaternion.LookRotation(-P(gate.Outside),Vector3.up));
                    var at=P(gate.Centre,(float)plan.Layout.BridgeHeight(gate.Centre));
                    var test=new Ray(rot*(ray.origin-at),rot*ray.direction);
                    var box=new Bounds(Vector3.up*(h*.5f),new Vector3((float)gate.Width+(ring.Timber?1.8f:8.8f),h,ring.Timber?3:6));
                    if (!box.IntersectRay(test,out float d) || d>=nearest) continue;
                    nearest=d;
                    side=gate.Face;
                }
            }
            return side>=0;
        }
        internal string GateTip(int side)
        {
            var caption=TownFortifications.GateNames[side];
            if (Town?.WallsAreCeremonial==true) return caption+" · 遗址常开";
            if (martialLaw) return caption+" · 围城戒严";
            return caption+((requestedClosed&(1<<side))==0 ? " · 点击关闭同向城门" : " · 点击开启同向城门");
        }
        internal bool ToggleGate(int side)
        {
            if (martialLaw || Town==null || (uint)side>=4) return false;
            bool shut=(requestedClosed & (1<<side))==0;
            if (!Town.SetStreetOrder(side,shut)) return false;
            requestedClosed^=1<<side;
            return true;
        }
    }
}
