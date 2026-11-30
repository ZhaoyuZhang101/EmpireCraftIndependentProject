using System;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed class TownFortificationView : IDisposable
    {
        sealed class Anchor
        {
            internal Transform Root, Left, Right;
            internal GameObject Body, Shut;
            internal PlanetLocation Location;
            internal Vector3 Radial;
            internal Quaternion Yaw;
            internal FlatScrollNavigator Chart;
            internal int Revision;
            internal bool Placed;
            internal float Progress = -1, DoorAngle = -1;
            internal TownBuildingShadows.Caster BodyShadow, LeftShadow, RightShadow;
        }

        readonly Transform parent;
        readonly TownSettlement town;
        TownSite site;
        Transform root, local, regional;
        readonly Anchor[] sections = new Anchor[TownFortifications.SectionCount], sides = new Anchor[TownFortifications.Sides];
        GameObject scaffold;
        TownBuildingShadows.Caster scaffoldShadow;
        int scaffoldSection = -1;
        Matrix4x4 parentFrame;

        internal TownFortificationView(Transform parent, TownSettlement town, TownSite site)
        {
            this.parent = parent; this.town = town; this.site = site;
        }

        internal void Rebind(TownSite next)
        {
            if (site.ArchitectureFamily != next.ArchitectureFamily) Dispose();
            site = next;
        }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows = null)
        {
            if (!town.FortificationsStarted)
            {
                if (root) Show(root.gameObject, false);
                return;
            }
            if (!root) root = TownDemoView.Child(parent, town.Village ? "寨墙" : "城墙");
            Show(root.gameObject, true);
            var frame = parent.localToWorldMatrix;
            if (!frame.Equals(parentFrame))
            {
                foreach (var anchor in sections) if (anchor != null) anchor.Chart = null;
                foreach (var anchor in sides) if (anchor != null) anchor.Chart = null;
                parentFrame = frame;
            }
            if (local) Show(local.gameObject, detailed);
            if (regional) Show(regional.gameObject, !detailed);
            if (detailed) DrawSections(nav, shadows);
            else DrawSides(nav, shadows);
        }

        void DrawSections(FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (!local) local = TownDemoView.Child(root, "分段营建");
            int current = Mathf.FloorToInt(town.FortificationWork / TownFortifications.SecondsPerSection);
            bool scaffoldVisible = false;
            for (int i = 0; i < sections.Length; i++)
            {
                float progress = TownFortifications.Progress(town.FortificationWork, i);
                var anchor = sections[i];
                if (progress <= 0 && i != current)
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                var section = town.FortificationLayout.Sections[i];
                if (anchor == null)
                {
                    anchor = sections[i] = NewAnchor(local, section, section.Gate ? TownFortifications.GateNames[section.Side] : "墙段");
                    var part = section.Gate ? TownArchitecture.FortPart.Gatehouse : TownArchitecture.FortPart.Curtain;
                    anchor.Body = TownArchitecture.FortModel(anchor.Root, section.Gate ? "门楼" : "墙身",
                        TownArchitecture.FortMesh(site.ArchitectureFamily, town.Village, part, section.Length, false));
                }
                if (!Place(anchor, nav)) continue;
                ApplyProgress(anchor, progress);
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1);
                if (section.Gate) DrawLeaves(anchor, section.Side, shadows);
                if (i != current) continue;
                if (scaffoldSection != i)
                {
                    var mesh = TownArchitecture.FortMesh(null, town.Village, TownArchitecture.FortPart.Scaffold, section.Length, false);
                    if (!scaffold) scaffold = TownArchitecture.FortModel(anchor.Root, "城墙脚手架", mesh);
                    else
                    {
                        scaffold.transform.SetParent(anchor.Root, false);
                        scaffold.GetComponent<MeshFilter>().sharedMesh = mesh;
                    }
                    TownArchitecture.SetBuildProgress(scaffold, 1, anchor.Radial);
                    scaffoldShadow.Source = null;
                    scaffoldSection = i;
                }
                scaffoldVisible = true;
                shadows?.Draw(ref scaffoldShadow, scaffold, anchor.Radial, 1, 1);
            }
            if (scaffold) Show(scaffold, scaffoldVisible);
        }

        void DrawLeaves(Anchor anchor, int side, TownBuildingShadows shadows)
        {
            bool built = town.GateBuilt(side);
            if (built && !anchor.Left)
            {
                var mesh = TownArchitecture.FortMesh(site.ArchitectureFamily, town.Village, TownArchitecture.FortPart.Leaf, 0, false);
                anchor.Left = TownArchitecture.FortModel(anchor.Root, "左门扇", mesh).transform;
                anchor.Right = TownArchitecture.FortModel(anchor.Root, "右门扇", mesh).transform;
                anchor.Left.localPosition = Vector3.left * TownFortifications.PortalHalf;
                anchor.Right.localPosition = Vector3.right * TownFortifications.PortalHalf;
                TownArchitecture.SetBuildProgress(anchor.Left.gameObject, 1, anchor.Radial);
                TownArchitecture.SetBuildProgress(anchor.Right.gameObject, 1, anchor.Radial);
            }
            if (!anchor.Left) return;
            Show(anchor.Left.gameObject, built); Show(anchor.Right.gameObject, built);
            if (!built) { anchor.DoorAngle = -1; return; }
            float target = town.GateClosed(side) ? 0 : 90;
            float angle = anchor.DoorAngle < 0 ? target : Mathf.MoveTowards(anchor.DoorAngle, target, 275 * Time.unscaledDeltaTime);
            if (angle != anchor.DoorAngle)
            {
                anchor.DoorAngle = angle;
                anchor.Left.localRotation = Quaternion.Euler(0, -angle, 0);
                anchor.Right.localRotation = Quaternion.Euler(0, 180 + angle, 0);
            }
            shadows?.Draw(ref anchor.LeftShadow, anchor.Left.gameObject, anchor.Radial, 1, 1);
            shadows?.Draw(ref anchor.RightShadow, anchor.Right.gameObject, anchor.Radial, 1, 1);
        }

        void DrawSides(FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (!regional) regional = TownDemoView.Child(root, "区域城垣");
            float pixels = town.WorkWorld == null ? 1 : site.Scale * town.WorkWorld.Width * nav.PixelsPerTile / (2 * Mathf.PI);
            float width = Mathf.Clamp(1.2f / Mathf.Max(.001f, pixels), 1, 3.5f);
            for (int side = 0; side < sides.Length; side++)
            {
                float progress = Mathf.Clamp01((town.FortificationWork / TownFortifications.SecondsPerSection
                    - side * TownFortifications.SectionsPerSide) / TownFortifications.SectionsPerSide);
                var anchor = sides[side];
                if (progress <= 0)
                {
                    if (anchor != null) Show(anchor.Root.gameObject, false);
                    continue;
                }
                if (anchor == null)
                {
                    var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                    anchor = sides[side] = NewAnchor(regional, gate, TownFortifications.GateNames[side]);
                    anchor.Body = TownArchitecture.FortModel(anchor.Root, "城垣",
                        TownArchitecture.FortSideMesh(site.ArchitectureFamily, town.Village, side));
                }
                if (!Place(anchor, nav)) continue;
                // Preserve all four surveyed portals and the perimeter while keeping sub-pixel walls legible.
                var scale = new Vector3(1, Mathf.Min(1.8f, width), width);
                if (anchor.Body.transform.localScale != scale) anchor.Body.transform.localScale = scale;
                ApplyProgress(anchor, progress);
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1);
                bool closed = town.GateClosed(side);
                if (closed && !anchor.Shut)
                {
                    anchor.Shut = TownArchitecture.FortModel(anchor.Root, "闭合的城门",
                        TownArchitecture.FortMesh(site.ArchitectureFamily, town.Village, TownArchitecture.FortPart.ShutGate, 0, true));
                    TownArchitecture.SetBuildProgress(anchor.Shut, 1, anchor.Radial);
                }
                if (anchor.Shut)
                {
                    Show(anchor.Shut, closed);
                    if (closed && anchor.Shut.transform.localScale != scale) anchor.Shut.transform.localScale = scale;
                    if (closed) shadows?.Draw(ref anchor.LeftShadow, anchor.Shut, anchor.Radial, 1, 1);
                }
            }
        }

        Anchor NewAnchor(Transform holder, TownFortifications.Section section, string name)
        {
            var loc = site.Offset(section.Center);
            var radial = PlanetCoordinateSystem.SurfaceNormal(loc);
            return new Anchor { Root = TownDemoView.Child(holder, name), Location = loc,
                Radial = new Vector3((float)radial.X, (float)radial.Y, (float)radial.Z), Yaw = Quaternion.Euler(0, section.Yaw, 0) };
        }

        bool Place(Anchor anchor, FlatScrollNavigator nav)
        {
            if (anchor.Chart != nav || nav.IsAtlas || anchor.Revision != nav.TownSurfaceRevision)
            {
                anchor.Chart = nav.IsAtlas ? null : nav;
                anchor.Revision = nav.TownSurfaceRevision;
                anchor.Placed = TownDemoView.Place(anchor.Root, nav, anchor.Location, site.Scale);
                if (anchor.Placed) anchor.Root.rotation *= anchor.Yaw;
            }
            Show(anchor.Root.gameObject, anchor.Placed);
            return anchor.Placed;
        }

        static void ApplyProgress(Anchor anchor, float progress)
        {
            if (progress == anchor.Progress) return;
            TownArchitecture.SetBuildProgress(anchor.Body, progress, anchor.Radial);
            anchor.Progress = progress;
        }

        static void Show(GameObject obj, bool visible)
        {
            if (obj.activeSelf != visible) obj.SetActive(visible);
        }

        public void Dispose()
        {
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = local = regional = null; scaffold = null; scaffoldSection = -1;
            Array.Clear(sections, 0, sections.Length); Array.Clear(sides, 0, sides.Length);
        }
    }
}
