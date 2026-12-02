using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Battle terrain, effects and the selection of rigged or hard-surface unit art.</summary>
    internal static class EeBattlefieldModels
    {
        static Mesh _bulletMesh, _missileMesh, _torpedoMesh, _laserMesh, _waterSplashMesh, _wakeMesh;

        public static RtsArmType ArmFor(EeUnitSpec spec) => spec.Line switch
        {
            EeUnitLine.RangedAntiArmor => RtsArmType.Archer,
            EeUnitLine.CavalryArmor => RtsArmType.Cavalry,
            EeUnitLine.SiegeArtillery or EeUnitLine.NavalCapital => RtsArmType.Artillery,
            _ => RtsArmType.Infantry
        };

        public static bool UsesVehicleOrShipMesh(EeUnitSpec spec)
        {
            if (spec == null) return false;
            if (spec.Domain == EeDomain.Sea || spec.Domain == EeDomain.Air || spec.Line == EeUnitLine.SiegeArtillery) return true;
            return spec.Archetype is EeVisualArchetype.WarChariot
                or EeVisualArchetype.ArmoredCarApc
                or EeVisualArchetype.MainBattleTank
                or EeVisualArchetype.HoverWarMech
                or EeVisualArchetype.CyberMechInfantry;
        }

        public static Mesh BulletMesh => _bulletMesh ? _bulletMesh : (_bulletMesh = BuildSimpleProjectile(0.05f, 0.05f, 0.55f, new Color32(255, 232, 132, 255), "EE_BulletTracer"));
        public static Mesh MissileMesh => _missileMesh ? _missileMesh : (_missileMesh = BuildMissile());
        public static Mesh TorpedoMesh => _torpedoMesh ? _torpedoMesh : (_torpedoMesh = BuildTorpedo());
        public static Mesh LaserMesh => _laserMesh ? _laserMesh : (_laserMesh = BuildSimpleProjectile(0.07f, 0.07f, 1.35f, new Color32(96, 238, 255, 255), "EE_LaserBeam"));
        public static Mesh WaterSplashMesh => _waterSplashMesh ? _waterSplashMesh : (_waterSplashMesh = BuildFoam(true));
        public static Mesh WakeMesh => _wakeMesh ? _wakeMesh : (_wakeMesh = BuildFoam(false));

        static Color32 Tint(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));

        static Mesh BuildSimpleProjectile(float w, float h, float len, Color32 c, string name)
        {
            var b = new Builder();
            b.Box(0f, 0f, 0f, w, h, len, c);
            return b.ToMesh(name);
        }

        static Mesh BuildMissile()
        {
            var b = new Builder();
            b.Box(0f, 0f, 0.12f, 0.12f, 0.12f, 0.72f, new Color32(238, 240, 244, 255));
            b.Box(0f, 0f, 0.52f, 0.10f, 0.10f, 0.20f, new Color32(216, 68, 52, 255));
            b.Box(0f, 0f, -0.36f, 0.18f, 0.18f, 0.38f, new Color32(255, 178, 64, 245));
            return b.ToMesh("EE_GuidedMissile");
        }

        static Mesh BuildTorpedo()
        {
            var b = new Builder();
            b.Box(0f, 0.04f, 0.15f, 0.16f, 0.10f, 0.85f, new Color32(62, 74, 86, 255));
            return b.ToMesh("EE_Torpedo");
        }

        static Mesh BuildFoam(bool impact)
        {
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var shapes = new List<Vector2>();
            var faces = new List<int>();
            void Sheet(Vector3 start, Vector3 right, Vector3 length, int kind)
            {
                int a = points.Count;
                points.Add(start-right); points.Add(start+right);
                points.Add(start-right+length); points.Add(start+right+length);
                uv.Add(new Vector2(-1,0)); uv.Add(new Vector2(1,0));
                uv.Add(new Vector2(-1,1)); uv.Add(new Vector2(1,1));
                for (int i=0; i<4; i++) shapes.Add(new Vector2(kind,0));
                faces.AddRange(new[]{a,a+2,a+1,a+1,a+2,a+3});
            }
            if (impact)
            {
                Sheet(Vector3.zero,Vector3.right*.74f,Vector3.up*1.6f,1);
                Sheet(Vector3.zero,Vector3.forward*.74f,Vector3.up*1.45f,1);
                Sheet(Vector3.back*1.25f,Vector3.right*1.25f,Vector3.forward*2.5f,2);
            }
            else Sheet(Vector3.zero,Vector3.right*1.25f,Vector3.back*4.4f,3);
            var mesh=new Mesh { name=impact ? "Water impact spray" : "Hull wake", hideFlags=HideFlags.DontSave };
            mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetUVs(1,shapes); mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
            return mesh;
        }

        sealed class Builder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Color32> cols = new List<Color32>();
            readonly List<int> tris = new List<int>();

            public void Box(float cx, float cy, float cz, float sx, float sy, float sz, Color32 c)
            {
                float hx = sx * 0.5f, hy = sy * 0.5f, hz = sz * 0.5f;
                Color32 top = Tint(c, new Color32(255, 255, 255, c.a), 0.14f);
                Color32 side = c;
                Color32 shade = Tint(c, new Color32(18, 20, 24, c.a), 0.24f);

                // Top (+Y)
                AddQuad(new Vector3(cx - hx, cy + hy, cz - hz), new Vector3(cx - hx, cy + hy, cz + hz),
                        new Vector3(cx + hx, cy + hy, cz + hz), new Vector3(cx + hx, cy + hy, cz - hz), top);
                // Front (+Z)
                AddQuad(new Vector3(cx + hx, cy - hy, cz + hz), new Vector3(cx + hx, cy + hy, cz + hz),
                        new Vector3(cx - hx, cy + hy, cz + hz), new Vector3(cx - hx, cy - hy, cz + hz), side);
                // Back (-Z)
                AddQuad(new Vector3(cx - hx, cy - hy, cz - hz), new Vector3(cx - hx, cy + hy, cz - hz),
                        new Vector3(cx + hx, cy + hy, cz - hz), new Vector3(cx + hx, cy - hy, cz - hz), shade);
                // Left (-X)
                AddQuad(new Vector3(cx - hx, cy - hy, cz + hz), new Vector3(cx - hx, cy + hy, cz + hz),
                        new Vector3(cx - hx, cy + hy, cz - hz), new Vector3(cx - hx, cy - hy, cz - hz), shade);
                // Right (+X)
                AddQuad(new Vector3(cx + hx, cy - hy, cz - hz), new Vector3(cx + hx, cy + hy, cz - hz),
                        new Vector3(cx + hx, cy + hy, cz + hz), new Vector3(cx + hx, cy - hy, cz + hz), side);
            }

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                m.SetVertices(verts);
                m.SetColors(cols);
                m.SetTriangles(tris, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
