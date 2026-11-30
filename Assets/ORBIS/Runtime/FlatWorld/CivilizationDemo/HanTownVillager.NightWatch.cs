using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // Han RT bind joints and the original infantry staff grip.
        static readonly Vector3 WatchShoulder = new Vector3(.203f, 1.382f, -.014f);
        static readonly Vector3 WatchElbow = new Vector3(.237f, 1.088f, -.012f);
        static readonly Vector3 WatchPalm = new Vector3(.272f, .771f, .014f);
        static readonly Vector3 WatchGrip = new Vector3(.309f, .790f, -.014f);
        static readonly Vector3 RaisedElbow = WatchShoulder +
            new Vector3(.34f, -.76f, .55f).normalized * Vector3.Distance(WatchShoulder, WatchElbow);
        static readonly Vector3 RaisedPalm = RaisedElbow +
            new Vector3(.095f, .81f, .577f).normalized * Vector3.Distance(WatchElbow, WatchPalm);
        static readonly Quaternion HeldWrist = Quaternion.Euler(-16f, -4f, 8f);
        static readonly int nightWatchId = Shader.PropertyToID("_HanNightWatch");
        static readonly int watchUpperId = Shader.PropertyToID("_HanWatchUpper");
        static readonly int watchForeId = Shader.PropertyToID("_HanWatchFore");
        static readonly int watchHandId = Shader.PropertyToID("_HanWatchHand");

        GameObject watchTorch;
        Transform watchFlame;
        bool holdingWatchTorch;

        static Matrix4x4 WatchArm(Vector3 a, Vector3 b, Vector3 from, Vector3 to) =>
            Matrix4x4.TRS(from, Quaternion.FromToRotation(b - a, to - from), Vector3.one) * Matrix4x4.Translate(-a);
        static Matrix4x4 WatchHand => Matrix4x4.TRS(RaisedPalm, HeldWrist, Vector3.one) * Matrix4x4.Translate(-WatchPalm);

        internal void SetNightWatchTorch(bool held)
        {
            if (holdingWatchTorch == held) return;
            if (held && !watchTorch)
            {
                Shader.SetGlobalMatrix(watchUpperId, WatchArm(WatchShoulder, WatchElbow, WatchShoulder, RaisedElbow));
                Shader.SetGlobalMatrix(watchForeId, WatchArm(WatchElbow, WatchPalm, RaisedElbow, RaisedPalm));
                Shader.SetGlobalMatrix(watchHandId, WatchHand);
                watchTorch = assets.CreateWatchTorch(transform, out watchFlame);
                // Match the mesh's identity fit before mapping the authored grip through the raised hand.
                watchTorch.transform.localPosition = WatchHand.MultiplyPoint3x4(assets.FitWatchGrip(AppearanceIndex));
                watchTorch.transform.localRotation = HeldTorchRotation;
            }
            holdingWatchTorch = held;
            watchTorch.SetActive(held);
            properties.SetFloat(nightWatchId, held ? 1 : 0);
            body.SetPropertyBlock(properties);
            if (held)
            {
                var fit = bodyMesh.sharedMesh.bounds;
                fit.Encapsulate(RaisedPalm + new Vector3(.10f, .10f, .10f));
                body.localBounds = fit;
            }
            else if (!HasWallPose) body.ResetLocalBounds();
        }

        internal bool TryWatchFlame(out Vector3 flame)
        {
            flame = Vector3.zero;
            if (!holdingWatchTorch || !watchFlame.gameObject.activeInHierarchy) return false;
            flame = watchFlame.TransformPoint(Vector3.up * .07f);
            return true;
        }

        private sealed partial class SharedAssets
        {
            Mesh watchShaft, watchFire;
            Material watchFireMaterial;

            public Vector3 FitWatchGrip(int look)
            {
                if (look == 0) return WatchGrip;
                var point = new Vertex { Position = WatchGrip, Normal = Vector3.up };
                ShapeVertex(ref point, look);
                return point.Position;
            }

            public GameObject CreateWatchTorch(Transform parent, out Transform flame)
            {
                if (!watchShaft)
                {
                    watchShaft = TownArchitecture.WatchTorchMesh(false);
                    watchFire = TownArchitecture.WatchTorchMesh(true);
                    var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/WatchFlame");
                    watchFireMaterial = new Material(shader) { name = "Night watch flame", hideFlags = HideFlags.DontSave };
                }
                var shaft = TownArchitecture.WatchTorchHandle(parent, watchShaft);
                flame = TownDemoView.Child(shaft.transform, "火焰");
                flame.localPosition = Vector3.up * .38f;
                // The flame rises above the slightly tilted staff.
                flame.localRotation = Quaternion.Inverse(HeldTorchRotation);
                flame.gameObject.AddComponent<MeshFilter>().sharedMesh = watchFire;
                var renderer = flame.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = watchFireMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return shaft;
            }

            public void ReleaseWatchTorches()
            {
                Free(watchShaft);
                Free(watchFire);
                Free(watchFireMaterial);
            }
        }

        static readonly Quaternion HeldTorchRotation = HeldWrist * Quaternion.Euler(5.9f, 0, -.9f);
    }
}
