using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly float[] openings=new float[4];
        readonly Vector4[] lanterns=new Vector4[8];
        static readonly int LanternsId=Shader.PropertyToID("_CityLanterns");
        static readonly int LightCountId=Shader.PropertyToID("_CityLightCount");
        static readonly int ClockId=Shader.PropertyToID("_CityClock");
        int lanternCount, requestedClosed, watchBudget;
        bool gateInitialised, martialLaw;
        internal int LitTorches => lanternCount;
        internal int WatchDrawn { get; private set; }
        internal float Opening(int face) => Mathf.SmoothStep(0,1,openings[face]);
        internal int BlockMask => closedSides;

        void UpdateGates(float dt)
        {
            bool curfew = Town != null && Town.IsNight && Town.NightLifeStage<=TownNightStage.OilLamps;
            martialLaw=marks?.UnderAttack==true || Engaged;
            requestedClosed=martialLaw ? 15 : Town?.StreetOrders(curfew)??0;
            closedSides=0;
            for (int side=0;side<4;side++)
            {
                int bit=1<<side;
                bool shut=(requestedClosed&bit)!=0;
                float end=shut?0:1;
                openings[side]=gateInitialised ? Mathf.MoveTowards(openings[side],end,dt/TownFortifications.GateTravelSeconds) : end;
                // Closing reservations begin immediately. Pedestrians may cross an
                // opening only after both leaves have cleared the whole portal again.
                if (shut || openings[side]<.999f) closedSides|=bit;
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
            if (watchBudget<=0 || Town==null) return;
            for (int side=-1;side<=1 && watchBudget>0;side+=2)
            {
                var pos=at+rot*new Vector3(side*((float)gate.Width*.5f+(tier==1?1.1f:2.24f)),.082f,tier==1?-1.28f:-4.29f);
                if (!frame.Visible(pos,4)) continue;
                watchBudget--;
                WatchDrawn++;
                bool lit=Town.IsNight;
                var facing=rot*Quaternion.Euler(0,180+side*19,0);
                var model=Matrix4x4.TRS(pos,facing,Vector3.one);
                actors.Soldier(model,null,lit,null,streetTime+side*.32f,side>0?1:0);
                if (lit) AddLantern(actors.HoldTorch(model,Enqueue),4.7f);
            }
        }
        void AddLantern(Vector3 pos,float radius)
        {
            if (lanternCount<lanterns.Length) lanterns[lanternCount++]=new Vector4(pos.x,pos.y,pos.z,1/(radius*radius));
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
                if (lanternCount>0) m.SetVectorArray(LanternsId,lanterns);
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
                    var test=new Ray(rot*(ray.origin-P(gate.Centre)),rot*ray.direction);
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
