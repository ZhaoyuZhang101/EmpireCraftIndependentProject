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
            internal float Progress = -1, Opening = -1;
            internal int Tier, Rebuilt, LeafTier, PairTier;
            internal bool PairOpen;
            internal Vector3 LeafScale;
            internal TownBuildingShadows.Caster BodyShadow, LeftShadow, RightShadow, PairShadow;
        }

        readonly Transform parent;
        readonly TownSettlement town;
        TownSite site;
        Transform root, local, regional;
        readonly Anchor[] sections = new Anchor[TownFortifications.SectionCount], sides = new Anchor[TownFortifications.Sides];
        sealed class WorkFrame
        {
            internal GameObject Object;
            internal TownBuildingShadows.Caster Shadow;
            internal int Section = -1, Tier = -1;
            internal float Progress = -1;
        }
        readonly WorkFrame localFrame = new WorkFrame(), regionalFrame = new WorkFrame();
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
            town.SampleGateMotion();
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
            int current = town.FortificationBuildingSection;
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
                int tier = Mathf.Max(1, town.FortificationSectionTier(i));
                if (anchor == null)
                    anchor = sections[i] = NewAnchor(local, section, section.Gate ? TownFortifications.GateNames[section.Side] : "墙段");
                if (anchor.Tier != tier)
                {
                    var part = section.Gate ? TownArchitecture.FortPart.Gatehouse : TownArchitecture.FortPart.Curtain;
                    Replace(ref anchor.Body, ref anchor.BodyShadow, anchor.Root, section.Gate ? "门楼" : "墙身",
                        TownArchitecture.FortMesh(site.ArchitectureFamily, town.Village, part, section.Length, false, tier));
                    anchor.Tier = tier;
                }
                if (!Place(anchor, nav)) continue;
                ApplyProgress(anchor, progress);
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1);
                if (section.Gate) DrawLeaves(anchor, section.Side, town.GatePresentationTier(section.Side), false, Vector3.one, shadows);
                if (i != current) continue;
                scaffoldVisible = true;
                DrawWork(localFrame, anchor, i, Vector3.zero, false, shadows);
            }
            if (localFrame.Object) Show(localFrame.Object, scaffoldVisible);
        }

        void DrawWork(WorkFrame frame, Anchor anchor, int i, Vector3 position, bool simple, TownBuildingShadows shadows)
        {
            var section = town.FortificationLayout.Sections[i];
            int tier = town.FortificationTargetTier;
            if (frame.Section != i || frame.Tier != tier || !frame.Object)
            {
                var part = section.Gate ? TownArchitecture.FortPart.GateScaffold : TownArchitecture.FortPart.Scaffold;
                var mesh = TownArchitecture.FortMesh(null, town.Village, part, section.Length, simple, tier);
                Replace(ref frame.Object, ref frame.Shadow, anchor.Root, "城墙脚手架", mesh);
                frame.Object.transform.SetParent(anchor.Root, false);
                frame.Object.transform.localPosition = position;
                frame.Section = i; frame.Tier = tier; frame.Progress = -1;
            }
            float stage = Mathf.Clamp01(town.FortificationSectionWork - i);
            float reveal = tier == 1 ? 1 : .51f + .49f * stage;
            if (frame.Progress != reveal)
            {
                TownArchitecture.SetBuildProgress(frame.Object, reveal, anchor.Radial);
                frame.Progress = reveal;
            }
            shadows?.Draw(ref frame.Shadow, frame.Object, anchor.Radial, reveal, 1);
        }

        static void Replace(ref GameObject obj, ref TownBuildingShadows.Caster caster, Transform root, string label, Mesh mesh)
        {
            if (!obj) obj = TownArchitecture.FortModel(root, label, mesh);
            else obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            caster.Source = null;
        }

        void DrawLeaves(Anchor anchor, int side, int tier, bool simple, Vector3 scale, TownBuildingShadows shadows)
        {
            bool built = town.GateBuilt(side);
            float opening = town.GateOpening(side);
            bool pair = simple && built && (opening == 0 || opening == 1);
            if (pair)
            {
                bool open = opening == 1;
                if (!anchor.Shut || anchor.PairTier != tier || anchor.PairOpen != open)
                {
                    Replace(ref anchor.Shut, ref anchor.PairShadow, anchor.Root, "城门",
                        TownArchitecture.RegionalGateDoors(site.ArchitectureFamily, town.Village, tier, open));
                    TownArchitecture.SetBuildProgress(anchor.Shut, 1, anchor.Radial);
                    anchor.PairTier = tier; anchor.PairOpen = open;
                }
                if (anchor.Shut.transform.localScale != scale) anchor.Shut.transform.localScale = scale;
                shadows?.Draw(ref anchor.PairShadow, anchor.Shut, anchor.Radial, 1, 1);
            }
            if (anchor.Shut) Show(anchor.Shut, pair);
            bool dynamic = built && !pair;
            if (dynamic && (!anchor.Left || anchor.LeafTier != tier))
            {
                var mesh = TownArchitecture.FortMesh(site.ArchitectureFamily, town.Village, TownArchitecture.FortPart.Leaf, 0, simple, tier);
                var left = anchor.Left ? anchor.Left.gameObject : null; var right = anchor.Right ? anchor.Right.gameObject : null;
                Replace(ref left, ref anchor.LeftShadow, anchor.Root, "左门扇", mesh);
                Replace(ref right, ref anchor.RightShadow, anchor.Root, "右门扇", mesh);
                anchor.Left = left.transform; anchor.Right = right.transform;
                TownArchitecture.SetBuildProgress(anchor.Left.gameObject, 1, anchor.Radial);
                TownArchitecture.SetBuildProgress(anchor.Right.gameObject, 1, anchor.Radial);
                anchor.LeafTier = tier; anchor.Opening = -1;
            }
            if (!anchor.Left) return;
            Show(anchor.Left.gameObject, dynamic); Show(anchor.Right.gameObject, dynamic);
            if (!dynamic) { anchor.Opening = -1; return; }
            if (opening != anchor.Opening || anchor.LeafScale != scale)
            {
                anchor.Opening = opening; anchor.LeafScale = scale;
                Pose(anchor.Left,true); Pose(anchor.Right,false);
                void Pose(Transform t, bool left)
                {
                    TownArchitecture.FortLeafPose(site.ArchitectureFamily,tier,left,opening,out var p,out var q);
                    t.localPosition = Vector3.Scale(p,scale); t.localRotation = q; t.localScale = scale;
                }
            }
            shadows?.Draw(ref anchor.LeftShadow, anchor.Left.gameObject, anchor.Radial, 1, 1);
            shadows?.Draw(ref anchor.RightShadow, anchor.Right.gameObject, anchor.Radial, 1, 1);
        }

        void DrawSides(FlatScrollNavigator nav, TownBuildingShadows shadows)
        {
            if (!regional) regional = TownDemoView.Child(root, "区域城垣");
            float pixels = town.WorkWorld == null ? 1 : site.Scale * town.WorkWorld.Width * nav.PixelsPerTile / (2 * Mathf.PI);
            float width = Mathf.Clamp(1.2f / Mathf.Max(.001f, pixels), 1, 3.5f);
            int current = town.FortificationBuildingSection;
            bool scaffoldVisible = false;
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
                var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                int first = side * TownFortifications.SectionsPerSide;
                int tier = Mathf.Max(1, town.FortificationSectionTier(first)), rebuilt = TownFortifications.SectionsPerSide;
                if (tier > 1)
                {
                    rebuilt = 0;
                    while (rebuilt < TownFortifications.SectionsPerSide && town.FortificationSectionTier(first + rebuilt) == tier) rebuilt++;
                }
                if (anchor == null)
                    anchor = sides[side] = NewAnchor(regional, gate, TownFortifications.GateNames[side]);
                if (anchor.Tier != tier || anchor.Rebuilt != rebuilt)
                {
                    Replace(ref anchor.Body, ref anchor.BodyShadow, anchor.Root, "城垣",
                        TownArchitecture.FortSideMesh(site.ArchitectureFamily, town.Village, side, tier, rebuilt));
                    anchor.Tier = tier; anchor.Rebuilt = rebuilt;
                }
                if (!Place(anchor, nav)) continue;
                // Preserve all four surveyed portals and the perimeter while keeping sub-pixel walls legible.
                var scale = new Vector3(1, Mathf.Min(1.8f, width), width);
                if (anchor.Body.transform.localScale != scale) anchor.Body.transform.localScale = scale;
                ApplyProgress(anchor, progress);
                shadows?.Draw(ref anchor.BodyShadow, anchor.Body, anchor.Radial, progress, 1);
                DrawLeaves(anchor, side, town.GatePresentationTier(side), true, scale, shadows);
                if (current >= first && current < first + TownFortifications.SectionsPerSide)
                {
                    var section = town.FortificationLayout.Sections[current];
                    DrawWork(regionalFrame, anchor, current, Vector3.right * Vector2.Dot(section.Center - gate.Center,gate.Tangent), true, shadows);
                    scaffoldVisible = true;
                }
            }
            if (regionalFrame.Object) Show(regionalFrame.Object, scaffoldVisible);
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
            root = local = regional = null;
            localFrame.Object = regionalFrame.Object = null;
            localFrame.Section = regionalFrame.Section = -1;
            Array.Clear(sections, 0, sections.Length); Array.Clear(sides, 0, sides.Length);
        }
    }
}
