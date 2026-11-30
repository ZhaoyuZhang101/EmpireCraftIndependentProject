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
            internal GameObject Flash, Round;
            internal GameObject[] Puffs, Chips;
            internal Mesh[] Meshes;
            internal Material Glow;
            internal TownBuildingShadows.Caster CrewShadow;
            internal Vector2 Battery, Target;
            internal float Height, Age;
            internal int Section;
            internal bool OpensBreach;
        }
        Volley volley;
        TownVolleyCue volleyCue;
        TownSettlement.Resident observedResident;
        float previousVolleyClock;
        uint observedBreaches;
        internal HanTownVillager VolleyCrew => volley?.Crew;
        internal int VolleyCount { get; private set; }
        internal int VolleyPhase => volley == null ? 0 : TownVolleyCue.Phase(volley.Age);
        internal Vector3 VolleyImpactPoint { get; private set; }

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
            float now = Town.WallContactSeconds;
            float step = Town.WallContactActive ? Mathf.Clamp(now - previousVolleyClock, 0, .18f) :
                running ? Mathf.Min(Time.deltaTime,.18f) : 0;
            previousVolleyClock = now;
            if (Town.WallDrillActive) { EndVolley(); return -1; }
            if (newVolley && (uint)panel < TownFortifications.SectionCount)
            {
                EndVolley();
                BeginVolley(panel, (opened & 1u << panel) != 0);
                step = 0;
            }
            if (volley == null) return -1;
            volley.Age += step;
            if (volley.Age >= TownVolleyCue.End) { EndVolley(); return -1; }
            return volley.Age < TownVolleyCue.Impact ? volley.Section : -1;
        }

        void DrawVolley(FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (volley == null) return;
            var fire = volley;
            var wall = Town.FortificationLayout.Sections[fire.Section];
            var footing = Site.Offset(fire.Battery);
            if (!nav.TryTownSurface(footing, out var ground, out var survey) ||
                !fortifications.TryWallPoint(fire.Section, fire.Target, 0, out var abutment, out var wallFrame))
            {
                Show(fire.Root.gameObject,false);
                return;
            }
            Show(fire.Root.gameObject,true);
            // The ordinary raised-footing query rejects a collapsed walkway.
            // Its ground anchor still carries the rubble and impact dust.
            var impact = abutment + wallFrame*Vector3.up*(fire.Height*Site.Scale);
            VolleyImpactPoint = impact;
            var radial = GeographicUp(footing);
            var delta = fire.Target - fire.Battery;
            var heading = survey * Quaternion.Euler(0, Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg, 0);
            float age = fire.Age, flashAge = age-TownVolleyCue.Flash;
            float recoil = flashAge < 0 ? 0 : Mathf.Sin(Mathf.PI*Mathf.Clamp01(flashAge/.37f))*.14f;
            SetFooting(fire.Crew.transform, ground + (survey*Vector3.up*.025f - heading*Vector3.forward*recoil)*Site.Scale, heading);
            fire.Crew.SetMapFooting(radial, nav.IsAtlas ? survey*Vector3.forward : Vector3.zero);
            fire.Crew.SetArtilleryCue(age < TownVolleyCue.Flash ? Mathf.Lerp(.08f,.74f,Mathf.SmoothStep(0,1,age/TownVolleyCue.Flash)) :
                Mathf.Lerp(.74f,.98f,Mathf.Clamp01(flashAge/.58f)));
            shadows.DrawResident(ref fire.CrewShadow,fire.Crew,radial);

            // Authored socket on the existing solid ceremonial carriage prop.
            var muzzle = fire.Crew.transform.TransformPoint(new Vector3(.408f,.843f,1.502f));
            var up = wallFrame*Vector3.up;
            var right = wallFrame*new Vector3(wall.Tangent.x,0,wall.Tangent.y);
            var outward = wallFrame*new Vector3(-wall.Inward.x,0,-wall.Inward.y);
            float flight = Mathf.Clamp01(flashAge/(TownVolleyCue.Impact - TownVolleyCue.Flash));
            var launch = heading * Quaternion.Euler(-10,0,0);
            PlaceEffect(fire.Flash, flashAge >= 0 && flashAge < .14f, muzzle, launch,
                .65f+.47f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(flashAge/.14f)));
            // This curve connects two painted points over the short animation.
            var roundPoint = Vector3.Lerp(muzzle, impact, flight) + up*(4*flight*(1-flight)*1.05f*Site.Scale);
            PlaceEffect(fire.Round, flashAge > .035f && age < TownVolleyCue.Impact, roundPoint, heading, 1.18f);
            float impactAge = age-TownVolleyCue.Impact;
            for (int i = 0; i < fire.Puffs.Length; i++)
            {
                bool nearWall = i >= 2;
                int j = nearWall ? i-2 : i;
                float t = (nearWall ? impactAge : flashAge) - j*.085f;
                float life = nearWall ? .93f : .74f;
                float u = Mathf.Clamp01(t/life);
                var center = nearWall ? impact : muzzle;
                var drift = nearWall ? outward : launch*Vector3.forward;
                var at = center + (up*(.14f+.56f*u) + drift*(.17f+.56f*u) + right*((j==0 ? -.15f:.18f)*(.35f+u)))*Site.Scale;
                float size = Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*u)),.68f)*(nearWall ? .91f:.65f);
                PlaceEffect(fire.Puffs[i], t >= 0 && t < life, at, wallFrame*Quaternion.Euler(0,39*i,0), size);
            }
            for (int i = 0; i < fire.Chips.Length; i++)
            {
                float t = impactAge - i*.025f;
                float u = Mathf.Clamp01(t/.59f);
                var at = impact + (right*((i-1.5f)*.61f*u) + outward*((.56f+.11f*i)*u)
                    + up*(Mathf.Sin(Mathf.PI*u)*(.72f+.12f*i)-.62f*u))*Site.Scale;
                PlaceEffect(fire.Chips[i], t >= 0 && t < .59f, at, wallFrame*Quaternion.Euler(151*u,47*i,117*u), 1-.76f*u);
            }
        }

        void PlaceEffect(GameObject part, bool visible, Vector3 at, Quaternion turn, float size)
        {
            Show(part,visible);
            if (!visible) return;
            part.transform.SetPositionAndRotation(at,turn);
            part.transform.localScale = Vector3.one*(Site.Scale*size);
        }

        void BeginVolley(int panel, bool opensBreach)
        {
            var layout = Town.FortificationLayout;
            var wall = layout.Sections[panel];
            var aim = layout.BreachPoint(panel,-.17f);
            bool open = (Town.WallBreachMask & 1u << panel) != 0;
            if (open) aim += wall.Tangent*(layout.BreachClearHalfWidth(panel)+.22f);
            Vector2 battery = default;
            bool grounded = false;
            for (int i=0; i<7 && !grounded; i++)
            {
                float lateral = i==0 ? .48f : (i%2==0 ? -1:1)*(.65f+i*.30f);
                battery = aim - wall.Inward*(4.75f-.30f*i) + wall.Tangent*lateral;
                grounded = Town.DryWorkSegment(battery,battery+wall.Inward*1.50f);
            }
            if (!grounded) return;
            string family = Town.LastVolleyFamily ?? "Neutral";
            var root = Child(Root,"攻城火炮齐射");
            var fire = volley = new Volley { Root = root, Age = 0, Section = panel, OpensBreach = opensBreach, Battery = battery, Target = aim,
                Height = open ? .48f : TownWallWalk.DeckHeight(Town.Village)*.59f,
                Crew = HanTownVillager.Create(root,0,family,Site.Key ^ 7367),
                Meshes = new[] { TownArchitecture.VolleyFlash(),TownArchitecture.VolleyShot(),TownArchitecture.VolleySmoke(),
                    TownArchitecture.VolleyDebris(Town.Village || TownArchitecture.CampWallStyle(Site.ArchitectureFamily)) },
                Puffs = new GameObject[4], Chips = new GameObject[4] };
            fire.Crew.SetGuardRole(TownGuardRole.Artillery);
            fire.Crew.name = "攻城火炮兵 · " + fire.Crew.CultureFamily;
            var at = GeographicUp(Site.Offset(aim));
            var origin = GeographicUp(Site.Offset(battery));
            GameObject Part(string label, int mesh, Vector3 radial)
            {
                var part = TownArchitecture.FortModel(root,label,fire.Meshes[mesh]);
                TownArchitecture.SetBuildProgress(part,1,radial);
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                Show(part,false);
                return part;
            }
            fire.Flash = Part("炮口焰",0,origin);
            fire.Glow = new Material(Resources.Load<Shader>("ORBIS/CivilizationDemo/TownVolleyGlint")) { hideFlags = HideFlags.DontSave };
            fire.Flash.GetComponent<MeshRenderer>().sharedMaterial = fire.Glow;
            fire.Round = Part("弹丸",1,at);
            for (int i=0;i<fire.Puffs.Length;i++) fire.Puffs[i] = Part(i<2 ? "炮烟" : "墙体扬尘",2,i<2 ? origin:at);
            for (int i=0;i<fire.Chips.Length;i++) fire.Chips[i] = Part("墙体碎屑",3,at);
            VolleyCount++;
        }

        void EndVolley()
        {
            if (volley == null) return;
            Show(volley.Root.gameObject,false);
            Object.Destroy(volley.Root.gameObject);
            foreach (var mesh in volley.Meshes) Object.Destroy(mesh);
            Object.Destroy(volley.Glow);
            volley = null;
        }
    }
}
