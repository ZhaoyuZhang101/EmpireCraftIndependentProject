using System;
using static Orbis.Flat.NearSurfaceLod;

internal static class NearSurfaceLodAndDepthChecks
{
    static void Check(bool pass,string message)
    {
        if(!pass)throw new InvalidOperationException(message);
    }

    static void Main()
    {
        Check(!NeedsDepth(true,false) && NeedsDepth(false,false) && NeedsDepth(true,true),
            "only the unfolded local map can bypass the depth texture");
        Check(!LightDisc(false,false,400,true,false,false) && !LightDisc(true,true,400,true,false,false),
            "fold and atlas keep the full disc");
        Check(!LightDisc(true,false,159,false,false,false) && LightDisc(true,false,160,false,false,false) &&
            !LightDisc(true,false,610,false,false,true) && !LightDisc(true,false,610,true,true,false) &&
            LightDisc(true,false,100,true,false,false),"terrain LOD boundaries");
        Check(LightRings*LightSectors*2==16384 && FullRings*FullSectors*2==65536,
            "local lattice dimensions");
        Check(ShadowSize(9.99f)==1024 && ShadowSize(10)==2048 &&
            SceneSamples(1600,900,false)==1 && SceneSamples(1920,1080,true)==2 &&
            SceneSamples(2560,1440,true)==1,"render target tiers");
        Check(!RefreshShadow(true,true,.0014f*.0014f,.049) &&
            RefreshShadow(true,true,.0015f*.0015f,.01) && RefreshShadow(true,true,0,.05) &&
            RefreshShadow(false,true,0,0) && RefreshShadow(true,false,0,0),"shadow invalidation");
        Console.WriteLine("PASS near surface LOD and depth policy");
    }
}
