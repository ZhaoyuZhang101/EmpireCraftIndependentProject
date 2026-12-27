using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        sealed class Volley
        {
            internal Transform Root;
            internal HanTownVillager Crew;
            internal HanTownVillager LoaderLeft, LoaderRight;
            internal GameObject Flash, Round;
            internal GameObject[] Puffs, Chips;
            internal Mesh[] Meshes;
            internal Material Glow;
            internal TownBuildingShadows.Caster CrewShadow, LoaderLeftShadow, LoaderRightShadow;
            internal Vector2 Battery, Target;
            internal float Height, Age;
            internal float Heading, Step;
            internal GuardStep Left, Right;
            internal int Section;
            internal bool OpensBreach;
            internal bool PersistentBattery;
            internal float PreviousFlash=-1,PreviousImpact=-1;
        }
        Volley volley;
        TownVolleyCue volleyCue;
        TownSettlement.Resident observedResident;
        float previousVolleyClock;
        uint observedBreaches;
        internal HanTownVillager VolleyCrew => volley?.Crew;
        internal int VolleyCount { get; private set; }
        internal int VolleyPhase => volley == null ? 0
            : volley.PersistentBattery && siegeSim?.SiegeBattery != null
                ? (siegeSim.SiegeBattery.Unit.Action == RtsUnitAction.Firing ? 3
                    : siegeSim.SiegeBattery.Unit.Action == RtsUnitAction.Aiming ? 2
                    : siegeSim.SiegeBattery.Unit.Action == RtsUnitAction.Reloading ? 1 : 4)
                : TownVolleyCue.Phase(volley.Age);
        internal Vector3 VolleyImpactPoint { get; private set; }
        internal bool HasPersistentSiegeBattery => volley != null && volley.Root && volley.Crew && volley.Crew.gameObject.activeInHierarchy;
        internal Vector2 SiegeBatteryChart => volley != null ? volley.Battery : default;
        internal Vector2 SiegeTargetChart => volley != null ? volley.Target : default;
        internal int SiegeBatterySection => volley != null ? volley.Section : -1;

        int PrepareVolley(bool running)
        {
            var first = Town.People.Length > 0 ? Town.People[0] : null;
            if (first != observedResident)
            {
                // Censuses keep resident identities; a restored slot replaces them.
                EndVolley(); volleyCue.Reset(); observedResident = first;
            }
            int panel = Town.LastVolleySection;
            bool newVolley = volleyCue.Observe(Town.LastVolleyMonth);
            uint opened = Town.WallBreachMask & ~observedBreaches;
            observedBreaches = Town.WallBreachMask;
            float now = combatClock;
            if (siegeSim != null && Town.WallContactActive &&
                (now < previousVolleyClock || Town.WallContactSide >= 0 && Town.WallContactSide != siegeGateSide))
            {
                EndVolley();
                ReleaseSiegeSortie();
            }
            float step = Town.WallContactActive ? Mathf.Clamp(now - previousVolleyClock, 0, .18f) :
                running ? Mathf.Min(Time.deltaTime, .18f) : 0;
            previousVolleyClock = now;
            if (Town.WallDrillActive) { EndVolley(); return -1; }

            // Determine whether an active siege bombardment/contact keeps a persistent siege battery deployed!
            bool siegeActive = Town.WallContactActive && !Town.WallDrillActive;
            int activePanel = (uint)panel < TownFortifications.SectionCount && (!siegeActive || Town.WallContactSide < 0 ||
                panel / TownFortifications.SectionsPerSide == Town.WallContactSide) ? panel
                : (siegeActive && Town.WallContactSide >= 0 ? Town.WallContactSide * TownFortifications.SectionsPerSide + 1 : -1);

            // A surviving assault can outlast its artillery. Do not rebuild a
            // dead battery every frame or reset the returning troops' clock.
            if (siegeSim != null && !siegeSim.SiegeBattery.Unit.IsAlive)
            {
                EndVolley();
                if (siegeActive) TickSiegeSimOnce(step, false);
                return -1;
            }

            if (newVolley && (uint)activePanel < TownFortifications.SectionCount)
            {
                if (volley == null)
                {
                    BeginVolley(activePanel, (opened & 1u << activePanel) != 0, persistent: true);
                }
                else
                {
                    // Re-aim in place. Moving the crew to each new panel left
                    // the sortie attacking the previous, now empty gun site.
                    if (volley.Section != activePanel)
                    {
                        volley.Section = activePanel;
                        volley.Target = Town.FortificationLayout.BreachPoint(activePanel, -.17f);
                        if (siegeSim != null)
                        {
                            siegeSim.WallTargetX = volley.Target.x;
                            siegeSim.WallTargetZ = volley.Target.y;
                            var aim = (volley.Target - volley.Battery).normalized;
                            siegeSim.SiegeBattery.Unit.FacingX = aim.x;
                            siegeSim.SiegeBattery.Unit.FacingZ = aim.y;
                        }
                    }
                    volley.OpensBreach = (opened & 1u << activePanel) != 0;
                    volley.Age = 0f;
                    siegeSim?.SiegeBattery?.TriggerImmediateSalvo();
                    VolleyCount++;
                }
                step = 0f;
            }
            else if (volley == null && siegeActive && (uint)activePanel < TownFortifications.SectionCount)
            {
                // Deploy persistent siege artillery battery for any active siege so crew & gun stay visible!
                BeginVolley(activePanel, opensBreach: false, persistent: true);
                step = 0f;
            }

            if (volley == null) return -1;
            volley.Step = step;
            volley.Age += step;

            // Keep siege battery persistently deployed & visibly reloading (NEVER vanish between shots!).
            // Only retire when siege & bombardment have genuinely ended or the battery was destroyed by a garrison sortie!
            if (volley.PersistentBattery)
            {
                EnsureSiegeSim();
                if (siegeSim != null)
                {
                    TickSiegeSimOnce(step, siegeActive || (uint)panel < TownFortifications.SectionCount);
                    var fsm = siegeSim.SiegeBattery;
                    if (step > 0 && fsm != null && fsm.JustFiredThisTick) VolleyCount++;
                    if (fsm != null && !fsm.Unit.IsAlive)
                    {
                        // Destroyed by garrison sortie!
                        EndVolley();
                        return -1;
                    }
                    if (!siegeActive && (uint)panel >= TownFortifications.SectionCount && (fsm == null || fsm.FlashAge > 2.5f))
                    {
                        EndVolley();
                        return -1;
                    }
                    return fsm != null && fsm.FlightProgress >= 0f && fsm.FlightProgress < 1f ? volley.Section : -1;
                }
            }

            if (volley.Age >= TownVolleyCue.End) { EndVolley(); return -1; }
            return volley.Age < TownVolleyCue.Impact ? volley.Section : -1;
        }

        void DrawVolley(FlatScrollNavigator nav, TownBuildingShadows shadows, Camera camera)
        {
            if (volley == null) return;
            var fire = volley;
            var wall = Town.FortificationLayout.Sections[fire.Section];
            var footing = Site.Offset(fire.Battery);
            if (!nav.TryTownSurface(footing, out var ground, out var survey))
            {
                Show(fire.Root.gameObject, false);
                return;
            }
            if (!fortifications.TryWallPoint(fire.Section, fire.Target, 0, out var abutment, out var wallFrame))
            {
                if (!nav.TryTownSurface(Site.Offset(fire.Target), out abutment, out wallFrame))
                {
                    abutment = ground;
                    wallFrame = survey;
                }
            }
            Show(fire.Root.gameObject, true);
            var impact = abutment + wallFrame * Vector3.up * (fire.Height * Site.Scale);
            VolleyImpactPoint = impact;
            var radial = GeographicUp(footing);
            fire.Heading = Mathf.MoveTowardsAngle(fire.Heading, Bearing(fire.Target - fire.Battery), fire.Step * 95);
            var heading = survey * Quaternion.Euler(0, fire.Heading, 0);
            var delta = new Vector2(Mathf.Sin(fire.Heading * Mathf.Deg2Rad), Mathf.Cos(fire.Heading * Mathf.Deg2Rad));

            // Drive continuous persistent RTS artillery animation (Reload -> Aim -> Fire -> Recover -> Reload, or Disrupted!)
            float flashAge, impactAge, flight, cuePose;
            bool inFlight;
            var fsm = fire.PersistentBattery ? siegeSim?.SiegeBattery : null;
            if (fsm != null)
            {
                flashAge = fsm.FlashAge;
                impactAge = fsm.ImpactAge;
                flight = Mathf.Clamp01(fsm.FlightProgress);
                inFlight = fsm.FlightProgress > 0.02f && fsm.FlightProgress < 1f;
                cuePose = fsm.CrewAnimationCue();
            }
            else
            {
                float age = fire.Age;
                flashAge = age - TownVolleyCue.Flash;
                impactAge = age - TownVolleyCue.Impact;
                flight = Mathf.Clamp01(flashAge / (TownVolleyCue.Impact - TownVolleyCue.Flash));
                inFlight = flashAge > .035f && age < TownVolleyCue.Impact;
                cuePose = age < TownVolleyCue.Flash
                    ? Mathf.Lerp(.08f, .74f, Mathf.SmoothStep(0, 1, age / TownVolleyCue.Flash))
                    : Mathf.Lerp(.74f, .98f, Mathf.Clamp01(flashAge / .58f));
            }

            if(flashAge>=0 && flashAge<.31f && (fire.PreviousFlash<0 || flashAge<fire.PreviousFlash))
                WorldSound.AtSurface(camera,WorldCue.Cannon,ground,.68f);
            if(impactAge>=0 && impactAge<.31f && (fire.PreviousImpact<0 || impactAge<fire.PreviousImpact))
                WorldSound.AtSurface(camera,WorldCue.Rubble,impact,fire.OpensBreach?.54f:.31f);
            fire.PreviousFlash=flashAge;
            fire.PreviousImpact=impactAge;
            float recoil = flashAge < 0f || flashAge > 0.45f ? 0f : Mathf.Sin(Mathf.PI * Mathf.Clamp01(flashAge / .37f)) * .16f;
            SetFooting(fire.Crew.transform, ground + (survey * Vector3.up * .025f - heading * Vector3.forward * recoil) * Site.Scale, heading);
            fire.Crew.SetMapFooting(radial, nav.IsAtlas ? survey * Vector3.forward : Vector3.zero);
            fire.Crew.SetArtilleryCue(cuePose);
            shadows.DrawResident(ref fire.CrewShadow, fire.Crew, radial);

            // Persistent flanking artillery loaders/escorts stay visibly working beside the gun during reload!
            bool disrupted = fsm != null && fsm.Unit.Action == RtsUnitAction.Disrupted;
            PlaceCrewHelper(fire.LoaderLeft, ref fire.LoaderLeftShadow, ref fire.Left, nav, shadows, delta, -1.05f, -0.35f, disrupted);
            PlaceCrewHelper(fire.LoaderRight, ref fire.LoaderRightShadow, ref fire.Right, nav, shadows, delta, +1.15f, -0.55f, disrupted);

            // Authored socket on the existing solid ceremonial carriage prop.
            var muzzle = fire.Crew.transform.TransformPoint(new Vector3(.408f, .843f, 1.502f));
            var up = wallFrame * Vector3.up;
            var right = wallFrame * new Vector3(wall.Tangent.x, 0, wall.Tangent.y);
            var outward = wallFrame * new Vector3(-wall.Inward.x, 0, -wall.Inward.y);
            var launch = heading * Quaternion.Euler(-10, 0, 0);
            PlaceEffect(fire.Flash, flashAge >= 0f && flashAge < .16f, muzzle, launch,
                .65f + .52f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(flashAge / .16f)));
            var roundPoint = Vector3.Lerp(muzzle, impact, flight) + up * (4f * flight * (1f - flight) * 1.15f * Site.Scale);
            PlaceEffect(fire.Round, inFlight, roundPoint, heading, 1.24f);

            for (int i = 0; i < fire.Puffs.Length; i++)
            {
                bool nearWall = i >= 2;
                int j = nearWall ? i - 2 : i;
                float t = (nearWall ? impactAge : flashAge) - j * .085f;
                float life = nearWall ? .95f : .78f;
                float u = Mathf.Clamp01(t / life);
                var center = nearWall ? impact : muzzle;
                var drift = nearWall ? outward : launch * Vector3.forward;
                var at = center + (up * (.14f + .58f * u) + drift * (.17f + .58f * u) + right * ((j == 0 ? -.15f : .18f) * (.35f + u))) * Site.Scale;
                float size = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * u)), .68f) * (nearWall ? .94f : .68f);
                PlaceEffect(fire.Puffs[i], t >= 0f && t < life, at, wallFrame * Quaternion.Euler(0, 39 * i, 0), size);
            }
            for (int i = 0; i < fire.Chips.Length; i++)
            {
                float t = impactAge - i * .025f;
                float u = Mathf.Clamp01(t / .62f);
                var at = impact + (right * ((i - 1.5f) * .61f * u) + outward * ((.56f + .11f * i) * u)
                    + up * (Mathf.Sin(Mathf.PI * u) * (.72f + .12f * i) - .62f * u)) * Site.Scale;
                PlaceEffect(fire.Chips[i], t >= 0f && t < .62f, at, wallFrame * Quaternion.Euler(151 * u, 47 * i, 117 * u), 1 - .76f * u);
            }
        }

        void PlaceCrewHelper(HanTownVillager helper, ref TownBuildingShadows.Caster shadow, ref GuardStep step,
            FlatScrollNavigator nav, TownBuildingShadows shadows, Vector2 fwd, float lateral, float back, bool disrupted)
        {
            if (!helper) return;
            Vector2 side = new Vector2(-fwd.y, fwd.x);
            Vector2 pos = volley.Battery + side * lateral + fwd * back;
            var loc = Site.Offset(pos);
            if (!Place(helper.transform, nav, loc, Site.Scale)) return;
            var north = helper.transform.forward;
            Vector2 face = disrupted ? -fwd : (volley.Battery - pos);
            step.Sample(default, face, volley.Step, 0);
            helper.transform.rotation *= Quaternion.Euler(0f, step.Yaw, 0f);
            if (disrupted) helper.SetHanCombatPose("guard", siegeSim.SiegeBattery.Unit.StateAge);
            else helper.SetMarch(0, siegeSim?.SiegeElapsed ?? volley.Age);
            var radial = GeographicUp(loc);
            helper.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
            shadows.DrawResident(ref shadow, helper, radial);
        }

        void PlaceEffect(GameObject part, bool visible, Vector3 at, Quaternion turn, float size)
        {
            Show(part, visible);
            if (!visible) return;
            part.transform.SetPositionAndRotation(at, turn);
            part.transform.localScale = Vector3.one * (Site.Scale * size);
        }

        void BeginVolley(int panel, bool opensBreach, bool persistent = true)
        {
            var layout = Town.FortificationLayout;
            var wall = layout.Sections[panel];
            var aim = layout.BreachPoint(panel, -.17f);
            bool open = (Town.WallBreachMask & 1u << panel) != 0;
            if (open) aim += wall.Tangent * (layout.BreachClearHalfWidth(panel) + .22f);
            Vector2 battery = default;
            bool grounded = false;
            for (int i = 0; i < 7 && !grounded; i++)
            {
                float lateral = i == 0 ? .48f : (i % 2 == 0 ? -1 : 1) * (.65f + i * .30f);
                battery = aim - wall.Inward * (4.75f - .30f * i) + wall.Tangent * lateral;
                grounded = Town.DryWorkSegment(battery, battery + wall.Inward * 1.50f);
            }
            if (!grounded) battery = aim - wall.Inward * 4.5f;
            string family = Town.LastVolleyFamily ?? Town.WallEnemyFamily ?? "Neutral";
            var root = Child(Root, "攻城火炮阵地");
            var fire = volley = new Volley
            {
                Root = root,
                Age = 0,
                Section = panel,
                OpensBreach = opensBreach,
                PersistentBattery = persistent,
                Battery = battery,
                Target = aim,
                Heading = Bearing(aim - battery),
                Height = open ? .48f : TownWallWalk.DeckHeight(Town.Village) * .59f,
                Crew = HanTownVillager.Create(root, 0, family, Site.Key ^ 7367),
                LoaderLeft = HanTownVillager.Create(root, 1, family, Site.Key ^ 7371),
                LoaderRight = HanTownVillager.Create(root, 2, family, Site.Key ^ 7379),
                Meshes = new[] { TownArchitecture.VolleyFlash(), TownArchitecture.VolleyShot(), TownArchitecture.VolleySmoke(),
                    TownArchitecture.VolleyDebris(Town.Village || TownArchitecture.CampWallStyle(Site.ArchitectureFamily)) },
                Puffs = new GameObject[4],
                Chips = new GameObject[4]
            };
            fire.Crew.SetGuardRole(TownGuardRole.Artillery);
            fire.Crew.name = "攻城火炮主炮 · " + fire.Crew.CultureFamily;
            fire.LoaderLeft.SetGuardRole(TownGuardRole.Infantry);
            fire.LoaderLeft.name = "炮兵装填手 · 左";
            fire.LoaderRight.SetGuardRole(TownGuardRole.Infantry);
            fire.LoaderRight.name = "炮兵护卫 · 右";

            var at = GeographicUp(Site.Offset(aim));
            var origin = GeographicUp(Site.Offset(battery));
            GameObject Part(string label, int mesh, Vector3 radial)
            {
                var part = TownArchitecture.FortModel(root, label, fire.Meshes[mesh]);
                TownArchitecture.SetBuildProgress(part, 1, radial);
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                Show(part, false);
                return part;
            }
            fire.Flash = Part("炮口焰", 0, origin);
            fire.Glow = new Material(Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint")) { hideFlags = HideFlags.DontSave };
            fire.Flash.GetComponent<MeshRenderer>().sharedMaterial = fire.Glow;
            fire.Round = Part("弹丸", 1, at);
            for (int i = 0; i < fire.Puffs.Length; i++) fire.Puffs[i] = Part(i < 2 ? "炮烟" : "墙体扬尘", 2, i < 2 ? origin : at);
            for (int i = 0; i < fire.Chips.Length; i++) fire.Chips[i] = Part("墙体碎屑", 3, at);
            VolleyCount++;
        }

        void EndVolley()
        {
            if (volley == null) return;
            Show(volley.Root.gameObject, false);
            Object.Destroy(volley.Root.gameObject);
            foreach (var mesh in volley.Meshes) Object.Destroy(mesh);
            Object.Destroy(volley.Glow);
            volley = null;
        }
    }
}
