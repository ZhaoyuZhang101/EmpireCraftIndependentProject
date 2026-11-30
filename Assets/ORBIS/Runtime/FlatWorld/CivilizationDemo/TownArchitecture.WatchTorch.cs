using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static GameObject WatchTorchHandle(Transform parent, Mesh mesh)
        {
            var torch = Instance(parent, "巡夜火把", mesh);
            torch.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return torch;
        }

        internal static Mesh WatchTorchMesh(bool flame)
        {
            var form = new Form(false);
            if (!flame)
            {
                form.Round(0, -.22f, 0, .023f, .021f, .57f, .76f, Timber, 7);
                form.Round(0, .27f, 0, .023f, .026f, .11f, 1.65f, 0x3d2921, 7);
                form.Round(0, .292f, 0, .033f, .033f, .016f, 1.1f, 0x866442, 7);
                form.Round(0, .332f, 0, .038f, .037f, .015f, 1.1f, 0x765432, 7);
                form.Round(0, .372f, 0, .041f, .038f, .022f, .83f, 0x662d1d, 7);
                return form.Finish("Watch torch wood and cloth");
            }

            const int sides = 7;
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2 * Mathf.PI / sides), b = (i + 1) * (2 * Mathf.PI / sides);
                var da = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var db = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                var side = da + db;
                var x = da * .058f + Vector3.up * .075f;
                var y = db * .058f + Vector3.up * .075f;
                form.Quad(da * .031f, db * .031f, y, x, side, 0xff8632);
                var crest = P(.028f, .238f, .008f);
                var midA = Vector3.Lerp(x, crest, .53f) + Vector3.up * (i % 2 == 0 ? .016f : 0);
                var midB = Vector3.Lerp(y, crest, .53f) + Vector3.up * ((i + 1) % 2 == 0 ? .016f : 0);
                form.Quad(x, y, midB, midA, side, i % 3 == 0 ? 0xffd982u : 0xffbc54u);
                form.Tri(midA, midB, crest, side, 0xffab3f);
            }
            return form.Finish("Faceted watch flame");
        }
    }
}
