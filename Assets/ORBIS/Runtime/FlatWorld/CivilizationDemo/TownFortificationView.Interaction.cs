using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownFortificationView
    {
        List<Vector3> hitVertices;
        List<int> hitTriangles;

        internal bool TryWallPoint(int index, Vector2 chart, float elevation, out Vector3 world, out Quaternion frame)
        {
            world = default; frame = Quaternion.identity;
            if ((uint)index >= sections.Length) return false;
            var anchor = sections[index];
            if (anchor == null || !anchor.Placed || !anchor.Root.gameObject.activeInHierarchy) return false;
            var section = town.FortificationLayout.Sections[index];
            Vector2 delta = chart - section.Center;
            world = anchor.Root.TransformPoint(new Vector3(Vector2.Dot(delta, section.Tangent), elevation, Vector2.Dot(delta, section.Inward)));
            frame = anchor.Root.rotation * Quaternion.Inverse(anchor.Yaw);
            return true;
        }

        internal bool HitWall(Camera camera, Vector2 screen, out int index)
        {
            index = -1;
            if (!camera || !local || !local.gameObject.activeInHierarchy) return false;
            var ray = camera.ScreenPointToRay(screen);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < sections.Length; i++)
            {
                var anchor = sections[i];
                if (anchor == null || !anchor.Placed || !anchor.Body || !anchor.Body.activeInHierarchy ||
                    town.FortificationSectionTier(i) == 0 || (camera.cullingMask & 1 << anchor.Body.layer) == 0) continue;
                var t = anchor.Body.transform;
                var mesh = anchor.Body.GetComponent<MeshFilter>().sharedMesh;
                var localRay = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformVector(ray.direction).normalized);
                if (!mesh.bounds.IntersectRay(localRay)) continue;
                hitVertices ??= new List<Vector3>();
                hitTriangles ??= new List<int>();
                mesh.GetVertices(hitVertices);
                mesh.GetTriangles(hitTriangles, 0);
                for (int triangle = 0; triangle < hitTriangles.Count; triangle += 3)
                {
                    var a = hitVertices[hitTriangles[triangle]];
                    var ab = hitVertices[hitTriangles[triangle + 1]] - a;
                    var ac = hitVertices[hitTriangles[triangle + 2]] - a;
                    var cross = Vector3.Cross(localRay.direction, ac);
                    float determinant = Vector3.Dot(ab, cross);
                    if (Mathf.Abs(determinant) < 1e-8f) continue;
                    var offset = localRay.origin - a;
                    float u = Vector3.Dot(offset, cross) / determinant;
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(offset, ab);
                    float v = Vector3.Dot(localRay.direction, q) / determinant;
                    if (v < 0 || u + v > 1) continue;
                    float distance = Vector3.Dot(ac, q) / determinant;
                    if (distance < 0) continue;
                    var hit = t.TransformPoint(localRay.GetPoint(distance));
                    float depth = Vector3.Dot(hit - camera.transform.position, camera.transform.forward);
                    if (depth < camera.nearClipPlane || depth > camera.farClipPlane || depth >= nearest) continue;
                    nearest = depth;
                    index = i;
                }
            }
            return index >= 0;
        }
    }
}
