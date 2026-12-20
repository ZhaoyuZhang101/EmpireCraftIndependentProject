using System;
using static Orbis.Flat.NearSurfaceLod;

internal static class NearSurfaceLodAndDepthChecks
{
    static void Check(bool pass,string message)
    {
        if(!pass)throw new InvalidOperationException(message);
    }

    static void CheckWildlifeBuckets()
    {
        var index=new Orbis.Flat.WildlifeVisibilityIndex();
        var random=new Random(173);
        const int width=513,height=257;
        var herd=new (double u,double v)[511];
        for(int i=0;i<herd.Length;i++)herd[i]=(random.NextDouble(),random.NextDouble());
        herd[0]=(.999999,.5);
        herd[1]=(.000001,.5);
        herd[2]=(.8,.00003);
        for(int pass=0;pass<2;pass++)
        {
            index.Reset(width,height,herd.Length);
            for(int i=0;i<herd.Length;i++)
                index.Add(i,herd[i].u*width,herd[i].v*height);
            foreach(var point in new[]{(0d,.5d),(.9999,.49),(.3,.00001),(.9,.9999),(.5,.5)})
            foreach(double radius in new[]{.005,.15,.4,1.2,Math.PI})
            {
                var actual=index.Query(point.Item1,point.Item2,radius);
                if(radius==.005)Check(actual.Count<herd.Length/4,"no wildlife pruning");
                for(int i=1;i<actual.Count;i++)Check(actual[i]>actual[i-1],"duplicate or reordered actor");
                for(int i=0;i<herd.Length;i++)
                {
                    double a=(point.Item2-.5)*Math.PI,b=(herd[i].v-.5)*Math.PI;
                    double dot=Math.Sin(a)*Math.Sin(b)+Math.Cos(a)*Math.Cos(b)*
                        Math.Cos((herd[i].u-point.Item1)*2*Math.PI);
                    if(dot>=Math.Cos(radius))Check(actual.BinarySearch(i)>=0,"missed actor in spherical cap");
                }
            }
            Array.Reverse(herd);
        }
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
        Check(MaxFill==5 && !DetailedTree(true,false,99) && !DetailedTree(true,true,185) &&
            !DetailedTree(false,false,43.99f) && DetailedTree(false,false,44) &&
            DetailedTree(false,true,38) && !DetailedTree(false,true,37.99f),"understorey and crown hysteresis");
        CheckWildlifeBuckets();
        Console.WriteLine("PASS near surface LOD, depth and wildlife visibility");
    }
}
