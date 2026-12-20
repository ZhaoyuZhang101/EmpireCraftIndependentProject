using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal static partial class CityWatchArt
    {
        // 0 paper/oil, 1 town gas, 2 LED arterial, 3 warm old street.
        internal static Vector3 LampSocket(int type) => type switch
        {
            0=>new Vector3(0,2.62f,.54f),1=>new Vector3(0,3.45f,0),
            2=>new Vector3(0,7.02f,1.71f),_=>new Vector3(0,4.67f,.98f)
        };

        static void Lighting(CityStreetCraft b,WatchPiece piece,int type,Region region,bool close)
        {
            bool east=region is Region.East or Region.Japan;
            var bulb=LampSocket(type);
            const int post=0x364444, metal=0x69787d;
            switch(piece)
            {
                case WatchPiece.Pole:
                    // Keep the bolted modern foot within the measured outer
                    // strip, including the narrower position on a broad kerb.
                    b.Drum(0,0,0,type>=2?.18f:.28f,.18f,type>=2?.176f:.249f,0x80766b,8);
                    b.Drum(0,.18f,0,type>=2?.164f:.21f,.24f,.157f,type==0?Wood:post,8);
                    b.Drum(0,.41f,0,.128f,bulb.y-(type==1?.7f:type>=2?.39f:.12f),.061f,
                        type==0?Wood:type==2?metal:post,close?9:5);
                    if (type==0)
                    {
                        b.Box(0,2.99f,.305f,.135f,.129f,1.14f,Charred);
                        b.Beam(new Vector3(0,2.57f,0),new Vector3(0,3,.43f),.074f,.071f,Wood);
                        b.Drum(0,2.39f,bulb.z,.164f,.46f,.18f,0x8b6946,8);
                        b.Drum(0,2.84f,bulb.z,.28f,.115f,.14f,Charred,8);
                        b.Box(0,2.91f,bulb.z,.058f,.15f,.052f,Iron);
                        b.Drum(0,2.34f,bulb.z,.174f,.079f,.16f,Charred,8);
                        if(east)b.Drum(0,2.08f,bulb.z,.035f,.26f,.021f,0x9d452b,6);
                    }
                    else if(type==1)
                    {
                        b.Drum(0,.42f,0,.158f,.42f,.113f,post,9);
                        b.Drum(0,.79f,0,.17f,.073f,.159f,Bronze,9);
                        b.Drum(0,2.9f,0,.159f,.29f,.23f,post,8);
                        b.Drum(0,3.16f,0,.26f,.09f,.214f,Bronze,8);
                        b.Drum(0,3.24f,0,.163f,.51f,.233f,0x766d5c,6);
                        for(int i=0;i<6;i++)
                        {
                            float x=Mathf.Cos(i*Mathf.PI/3),z=Mathf.Sin(i*Mathf.PI/3);
                            b.Beam(new Vector3(x*.18f,3.21f,z*.18f),new Vector3(x*.275f,3.78f,z*.275f),.033f,.031f,post);
                        }
                        b.Drum(0,3.74f,0,.36f,.29f,.083f,post,8);
                        b.Drum(0,4.02f,0,.082f,.124f,.027f,Bronze,7);
                        b.Box(0,2.89f,0,.88f,.078f,.087f,post);
                        if(close)for(int sign=-1;sign<=1;sign+=2)
                            b.Beam(new Vector3(0,2.54f,0),new Vector3(.34f*sign,2.89f,0),.043f,.052f,post);
                    }
                    else
                    {
                        int alloy=type==2?metal:post;
                        float width=type==2?.528f:.404f,depth=type==2?1.052f:.802f;
                        var elbow=new Vector3(0,bulb.y+.087f,bulb.z*.417f);
                        b.Beam(new Vector3(0,bulb.y-.63f,0),elbow,.112f,.111f,alloy);
                        b.Beam(elbow,new Vector3(0,bulb.y+.093f,bulb.z),.115f,.127f,alloy);
                        b.Beam(new Vector3(0,bulb.y-.19f,0),new Vector3(0,bulb.y+.086f,bulb.z*.674f),.074f,.081f,alloy);
                        b.Box(0,bulb.y+.023f,bulb.z,width,.147f,depth,alloy,width*.78f,depth*.91f);
                        b.Box(0,bulb.y-.033f,bulb.z,width*.978f,.061f,depth*.981f,post);
                        b.Box(0,bulb.y-.059f,bulb.z,width*.824f,.049f,depth*.864f,type==2?0xb2bbba:0xaca182);
                        if (close)
                        {
                            for(int j=-2;j<=2;j++)
                                b.Box(0,bulb.y+.169f,bulb.z+j*depth*.137f,width*.659f,.034f,.044f,post);
                            for(int s=-1;s<=1;s+=2)
                                b.Drum(s*.133f,.174f,0,.029f,.053f,.029f,metal,5);
                            b.Box(0,1.1f,.119f,.126f,.34f,.034f,post);
                            b.Box(0,1.14f,.143f,.106f,.121f,.022f,0xcebc64);
                        }
                    }
                    break;
                case WatchPiece.Lamp:
                    if (type==0)b.Drum(0,2.43f,bulb.z,.178f,.41f,.191f,0xffbd61|LED,8,0xff9548|LED);
                    else if(type==1)b.Drum(0,3.25f,0,.177f,.49f,.248f,0xffce7c|LED,6,0xffb456|LED);
                    else
                    {
                        // Paired lenses share a single instanced night mesh.
                        float width=type==2?.528f:.404f,depth=type==2?1.052f:.802f;
                        for(int s=-1;s<=1;s+=2)
                            b.Box(s*width*.218f,bulb.y-.093f,bulb.z,width*.38f,.044f,depth*.85f,
                                (type==2?0xe4f0ff:0xffbe69)|LED);
                    }
                    break;
                case WatchPiece.Lantern:
                    b.Box(0,0,.149f,.034f,.032f,.42f,Charred);
                    b.Box(0,-.115f,.324f,.021f,.11f,.022f,Iron);
                    b.Drum(0,-.194f,.324f,.155f,.079f,.074f,Bronze,8);
                    b.Drum(0,-.458f,.324f,.098f,.26f,.129f,0xffb459|LED,8,0xff8228|LED);
                    b.Drum(0,-.495f,.324f,.107f,.041f,.094f,Wood,8);
                    b.Drum(0,-.612f,.324f,.024f,.117f,.014f,0x7d3428,6);
                    break;
                case WatchPiece.Clapper:
                    b.Box(0,0,.06f,.076f,.063f,.27f,Hide);
                    b.Beam(new Vector3(-.11f,.02f,.24f),new Vector3(.114f,.02f,.24f),.067f,.077f,Wood);
                    break;
                case WatchPiece.Lighter:
                    b.Beam(new Vector3(0,-.24f,0),new Vector3(0,2.4f,.54f),.049f,.046f,Hide);
                    b.Box(0,2.32f,.56f,.093f,.171f,.128f,Bronze);
                    b.Drum(0,2.49f,.56f,.057f,.17f,.013f,0xff8a28|CityStreetCraft.Light,6);
                    break;
                case WatchPiece.PatrolTrim:
                    // Fits the standard 3.9m chassis. Keep the suspension,
                    // wheel travel, route and collision envelope unchanged.
                    b.Box(0,1.423f,-.09f,1.14f,.082f,.278f,0x253849);
                    b.Box(0,1.501f,-.09f,.31f,.111f,.233f,0xdde3df);
                    for(int s=-1;s<=1;s+=2)
                    {
                        b.Box(.871f*s,.48f,0,.047f,.223f,2.42f,0x244774);
                        b.Box(.896f*s,.522f,0,.022f,.068f,1.82f,0x86cbe1);
                        b.Box(.902f*s,.463f,.318f,.023f,.238f,.247f,0xd5b363,.021f,.181f);
                        b.Box(.362f*s,1.5f,-.09f,.418f,.155f,.263f,s<0?0x993d44:0x315993);
                    }
                    b.Box(0,.864f,1.42f,.621f,.018f,.451f,0x294b76);
                    b.Box(0,.887f,1.42f,.179f,.017f,.206f,0xd9ae59);
                    break;
                case WatchPiece.Beacons:
                    b.Box(0,0,0,.436f,.176f,.276f,(type==0?0xfb3437:0x4787ff)|LED);
                    break;
                case WatchPiece.Headlamps:
                case WatchPiece.TailLamps:
                    bool bus=type==1,front=piece==WatchPiece.Headlamps;
                    for(int s=-1;s<=1;s+=2)
                    {
                        float x=bus?front?.784f:.857f:front?.614f:.592f;
                        float z=bus?front?3.187f:-3.172f:front?1.984f:-1.992f;
                        b.Box(x*s,bus?.806f:front?.581f:.598f,z,bus?.281f:.323f,.12f,.036f,
                            (front?0xffefce:0xff3324)|LED);
                    }
                    break;
                case WatchPiece.Neon:
                    int color=type==0 ? 0x45c5e9:type==1?0xf56c7c:0xffc972;
                    b.Box(0,0,0,1.82f,.51f,.126f,0x273842);
                    b.Box(0,.017f,-.082f,1.77f,.053f,.045f,color|LED);
                    b.Box(0,.438f,-.082f,1.77f,.053f,.045f,color|LED);
                    for(int i=0;i<5;i++)
                    {
                        float x=(i-2)*.325f;
                        b.Box(x,.156f,-.081f,.21f,.041f,.048f,color|LED);
                        b.Box(x+.056f,.14f,-.081f,.045f,.223f,.046f,color|LED);
                        b.Box(x,.319f,-.081f,.18f,.039f,.045f,color|LED);
                    }
                    break;
                case WatchPiece.Foundry:
                    b.Box(0,0,0,2.71f,.96f,.19f,0x512820);
                    for(int i=-3;i<=3;i++)b.Box(i*.36f,.07f,-.093f,.263f,.79f,.08f,0xef5e26|CityStreetCraft.Light);
                    break;
                case WatchPiece.RoofLight:
                    b.Drum(0,0,0,.085f,.74f,.065f,metal,6);
                    b.Drum(0,.735f,0,.147f,.26f,.133f,0xf42b28|LED,7);
                    break;
            }
        }
    }
}
