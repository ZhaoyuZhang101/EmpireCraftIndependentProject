namespace Orbis.Flat
{
    // Decisions shared by the local renderer and the headless boundary checks.
    // A strategic atlas is orthographic too, but owns a separate weather path.
    internal static class NearSurfaceLod
    {
        internal const int FullRings=128, FullSectors=256;
        internal const int LightRings=64, LightSectors=128;
        internal static bool NeedsDepth(bool flat,bool atlas) => !flat || atlas;

        internal static bool LightDisc(bool flat,bool atlas,float pixels,bool streetPlane,
            bool editing,bool rough) => !NeedsDepth(flat,atlas) && !editing &&
                (streetPlane || pixels>=160 && !rough);

        internal const int MaxFill=5;
        internal const float PromoteTree=44,RetainTree=38;
        internal static bool DetailedTree(bool fill,bool previouslyDetailed,float heightInPixels)
            => !fill && heightInPixels >= (previouslyDetailed ? RetainTree : PromoteTree);

        internal static int ShadowSize(float ppm) => ppm>=10 ? 2048 : 1024;
        internal static int SceneSamples(int width,int height,bool highQuality)
            => highQuality && (long)width*height<=1920*1080 ? 2 : 1;
        // Squared chord for an angular separation of 0.0015 rad on the unit sphere.
        internal static bool RefreshShadow(bool sameGrid,bool sameLayout,float sunDeltaSquared,double age)
            => !sameGrid || !sameLayout || sunDeltaSquared>=.0015f*.0015f || age<0 || age>=1.0/20;
    }
}
