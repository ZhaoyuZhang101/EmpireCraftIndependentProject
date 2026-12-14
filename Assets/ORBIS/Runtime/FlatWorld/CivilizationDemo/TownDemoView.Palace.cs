using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        GameObject palaceCourt;
        HanTownVillager royalActor;
        Person royalOccupant;
        float royalWalk;
        Vector2 royalLocalPos;
        bool royalLocalActive;
        TownBuildingShadows.Caster courtShadow, royalShadow;

        internal bool IsCapitalSeat => !Site.Village && Site.City?.Realm is Realm realm && realm.Alive &&
            Site.City.Alive && ReferenceEquals(realm.Capital, Site.City);
        internal Person PalaceRuler
        {
            get
            {
                var ruler = IsCapitalSeat ? Site.City.Realm.Ruler : null;
                return ruler != null && Site.City.World.Lives.IsPresent(ruler,Site.City) ? ruler : null;
            }
        }
        internal bool PalaceVisible => palaceCourt && palaceCourt.activeInHierarchy;
        internal HanTownVillager MonarchActor => royalActor;

        void RefreshPalace(FlatScrollNavigator nav, bool running, TownBuildingShadows shadows)
        {
            royalLocalActive = false;
            if (!InDetail || !IsCapitalSeat || !Town.HasCompletedTownHall)
            {
                if (palaceCourt || royalActor) ReleasePalace();
                return;
            }
            var hall = plots[Town.HallLotIndex];
            if (!palaceCourt)
            {
                palaceCourt = TownArchitecture.PalaceCourt(hall.Root, Site.ArchitectureFamily);
                TownArchitecture.SetBuildProgress(palaceCourt, 1, hall.Radial);
            }
            shadows.Draw(ref courtShadow, palaceCourt, hall.Radial, 1, 1);
            var occupant = PalaceRuler;
            if (!ReferenceEquals(royalOccupant, occupant))
            {
                ReleaseMonarch();
                royalOccupant = occupant;
                if (occupant != null)
                {
                    int look = unchecked((occupant.Id & 0x3fffffff) * 2 + (occupant.Sex == Sex.Female ? 1 : 0));
                    royalActor = HanTownVillager.Create(people, look, Site.Family, Site.Key);
                    royalActor.name = "宫中 · " + occupant.Name;
                }
            }
            if (!royalActor) return;
            int wantOutfit = builtModern ? 1 : 0;
            if (royalActor.ModernOutfit != wantOutfit) royalActor.SetModernOutfit(wantOutfit);
            if (running) royalWalk = Mathf.Repeat(royalWalk + Time.deltaTime, 14);
            // Receive visitors outside the gate, crossing the forecourt between audiences.
            float turn = royalWalk < 7 ? Mathf.InverseLerp(3, 6, royalWalk) : 1 - Mathf.InverseLerp(10, 13, royalWalk);
            royalLocalPos = Town.Lots[Town.HallLotIndex].Position + new Vector2(Mathf.Lerp(2.74f, 3.86f, turn), builtModern ? -3.20f : -4.60f);
            royalLocalActive = true;
            var location = Site.Offset(royalLocalPos);
            if (!Place(royalActor.transform, nav, location, Site.Scale)) { royalLocalActive = false; return; }
            bool walking = royalWalk > 3 && royalWalk < 6 || royalWalk > 10 && royalWalk < 13;
            var north = royalActor.transform.forward;
            royalActor.transform.rotation *= Quaternion.Euler(0, walking ? royalWalk < 7 ? 90 : -90 : 180, 0);
            royalActor.SetMotion(running && walking ? .7f : 0, false);
            var radial = GeographicUp(location);
            royalActor.SetMapFooting(nav.IsAtlas ? radial : Vector3.zero, nav.IsAtlas ? north : Vector3.zero);
            shadows.DrawResident(ref royalShadow, royalActor, radial);
        }

        internal bool TryGetMonarchScreen(Camera camera, out Vector2 screen)
        {
            screen = default;
            if (!camera || !royalActor || !royalActor.gameObject.activeInHierarchy) return false;
            Vector3 point = camera.WorldToScreenPoint(royalActor.transform.TransformPoint(royalActor.LocalModelBounds.center));
            screen = point;
            return point.z > 0 && camera.pixelRect.Contains(screen);
        }

        internal bool HitMonarch(Camera camera, Vector2 screen)
        {
            if (!TryGetMonarchScreen(camera, out var center) || !ReferenceEquals(royalOccupant, PalaceRuler)) return false;
            var t = royalActor.transform;
            var ray = camera.ScreenPointToRay(screen);
            var local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformVector(ray.direction).normalized);
            return royalActor.LocalModelBounds.IntersectRay(local) || (screen - center).sqrMagnitude <= 25;
        }

        internal bool HitPalace(Camera camera, Vector2 screen)
        {
            if (!PalaceVisible || PalaceRuler == null) return false;
            var ray = camera.ScreenPointToRay(screen);
            var root = palaceCourt.transform;
            var local = new Ray(root.InverseTransformPoint(ray.origin), root.InverseTransformVector(ray.direction).normalized);
            return palaceCourt.GetComponent<MeshFilter>().sharedMesh.bounds.IntersectRay(local);
        }

        void ReleaseMonarch()
        {
            if (royalActor) { royalActor.gameObject.SetActive(false); Object.Destroy(royalActor.gameObject); }
            royalActor = null; royalOccupant = null; royalShadow = default; royalWalk = 0;
        }
        void ReleasePalace()
        {
            ReleaseMonarch();
            if (palaceCourt) { palaceCourt.SetActive(false); Object.Destroy(palaceCourt); }
            palaceCourt = null; courtShadow = default;
        }
    }
}
