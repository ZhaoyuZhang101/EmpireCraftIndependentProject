using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Bodies in metres. Wheel axles and the two door leaves use separate
        // instance transforms so stationary traffic has a genuinely still pose.
        static readonly Mesh[] streetCars=new Mesh[9];
        internal static Mesh RoadVehicle(int model)
        {
            if(streetCars[model])return streetCars[model];
            var f=new Form(false);
            const uint tyre=0x273136,frame=0x31424c,trim=0xc4cace,glazing=0x294858,sky=0x668c98,
                cream=0xeee8d2,teal=0x1d7378,gold=0xffb933,red=0xc73828,black=0x1d303a;
            void Box(float x,float y,float z,float w,float h,float d,uint c)=>f.Box(x,y,z,w,h,d,c);
            switch(model)
            {
                case 8: // Pole, route flag, high-contrast bus glyph and timetable.
                    f.Round(0,0,0,.115f,.068f,.31f,1,frame,8);
                    f.Round(0,.2f,0,.048f,.048f,2.54f,1,trim,8);
                    Box(0,1.1f,0,.14f,.71f,.39f,teal);
                    Box(-.073f,1.17f,0,.03f,.55f,.31f,cream);
                    for(int i=0;i<4;i++) Box(-.092f,1.52f-i*.086f,-.015f,.016f,.024f,.214f,frame);
                    Box(0,2.23f,0,.12f,.64f,.6f,teal);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*.067f,2.41f,0,.046f,.31f,.39f,cream);
                        Box(s*.098f,2.53f,0,.025f,.13f,.306f,frame);
                        foreach(int j in new[]{-1,1}) Box(s*.073f,2.36f,j*.124f,.052f,.077f,.075f,gold);
                    }
                    break;
                case 6:
                    Box(0,.375f,0,.034f,1.99f,.475f,black);
                    Box(.018f,.488f,0,.034f,1.746f,.398f,glazing);
                    Box(.039f,.811f,0,.02f,.056f,.408f,gold);
                    Box(.039f,1.83f,0,.02f,.143f,.402f,sky);
                    break;
                case 0:
                    Box(0,.313f,0,1.81f,.452f,6.09f,tyre);
                    Box(0,.362f,-.632f,2.05f,.858f,4.954f,teal);
                    Box(-.316f,.405f,2.487f,1.162f,.747f,1.281f,glazing);
                    Box(0,.41f,2.376f,2.05f,.074f,1.161f,trim);
                    Box(.97f,.434f,2.98f,.1f,.73f,.301f,teal);
                    Box(-.931f,.43f,2.4f,.153f,.794f,1.417f,teal);
                    // Cut the boarding vestibule out of the body. The pair of
                    // moving leaves is the only surface across the entrance.
                    Box(0,1.146f,-.631f,2.02f,1.356f,4.938f,black);
                    Box(-.365f,1.146f,2.469f,1.29f,1.356f,1.262f,black);
                    Box(.648f,1.146f,3.009f,.721f,1.356f,.188f,black);
                    Box(.625f,2.406f,2.376f,.794f,.096f,1.083f,teal);
                    Box(.714f,.428f,2.369f,.603f,.041f,1.082f,tyre);
                    Box(.988f,.448f,2.369f,.073f,.026f,1.082f,gold);
                    Box(.281f,.443f,2.371f,.044f,1.816f,1.026f,glazing);
                    for(int j=-1;j<=1;j+=2)Box(.798f,.446f,2.375f+j*.488f,.047f,1.914f,.047f,gold);
                    Box(0,1.181f,3.111f,1.876f,1.023f,.055f,glazing);
                    Box(0,1.89f,3.149f,1.824f,.121f,.034f,sky);
                    Box(0,2.49f,0,2.086f,.164f,6.203f,cream);
                    Box(0,2.65f,-.333f,1.29f,.168f,3.045f,trim);
                    for(int i=0;i<9;i++) Box(0,2.815f,.81f-.183f*i,.84f,.024f,.076f,frame);
                    Box(0,2.264f,3.133f,1.183f,.104f,.039f,gold);
                    Box(0,.516f,3.109f,2.02f,.182f,.134f,cream);
                    Box(0,.692f,3.122f,.968f,.31f,.09f,frame);
                    Box(0,.61f,-3.113f,2.046f,.204f,.086f,cream);
                    Box(0,1.4f,-3.094f,1.81f,.74f,.09f,glazing);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(side*1.023f,1.021f,-.63f,.046f,.135f,4.896f,cream);
                        Box(side*1.027f,.894f,-.63f,.048f,.076f,4.89f,gold);
                        for(int i=0;i<6;i++)
                        {
                            float z=-2.57f+i*.959f;
                            if(side==1 && i==5)break;
                            Box(side*1.012f,1.284f,z,.048f,.96f,.868f,glazing);
                            Box(side*1.035f,1.956f,z,.02f,.224f,.844f,sky);
                            Box(side*1.048f,1.84f,z,.017f,.033f,.87f,black);
                        }
                        Box(side*.784f,.806f,3.13f,.346f,.15f,.128f,cream);
                        Box(side*.857f,.806f,-3.116f,.196f,.296f,.105f,red);
                        Box(side*1.07f,2.083f,2.959f,.218f,.055f,.065f,frame);
                        Box(side*1.164f,1.798f,2.946f,.122f,.326f,.15f,frame);
                    }
                    break;
                default:
                    uint paint=model switch {1=>0xda9d23,2=>0xb74335,3=>0xe1e2db,4=>0x466e82,_=>0x74827a};
                    Box(0,.212f,0,1.53f,.571f,3.851f,tyre);
                    Box(0,.323f,0,1.717f,.464f,3.894f,paint);
                    Box(0,.747f,-.103f,1.656f,.127f,3.471f,paint);
                    Box(0,.405f,1.915f,1.626f,.1f,.142f,trim);
                    Box(0,.492f,1.962f,.746f,.172f,.058f,frame);
                    Box(0,.34f,-1.957f,1.603f,.123f,.066f,trim);
                    f.Quad(P(-.82f,.84f,1.12f),P(.82f,.84f,1.12f),P(.659f,1.374f,.548f),P(-.659f,1.374f,.548f),Vector3.forward,sky);
                    f.Quad(P(-.82f,.84f,-1.482f),P(.82f,.84f,-1.482f),P(.659f,1.374f,-.895f),P(-.659f,1.374f,-.895f),Vector3.back,glazing);
                    Box(0,1.344f,-.172f,1.379f,.084f,1.5f,paint);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var a=P(side*.821f,.844f,-1.482f);var b=P(side*.821f,.844f,1.12f);
                        var c=P(side*.66f,1.377f,.548f);var d=P(side*.66f,1.377f,-.895f);
                        f.Quad(a,b,c,d,Vector3.right*side,glazing);
                        f.Beam(a,d,.091f,.088f,paint); f.Beam(b,c,.069f,.083f,paint);
                        f.Beam(P(side*.826f,.83f,-.191f),P(side*.672f,1.389f,-.202f),.061f,.088f,frame);
                        Box(side*.855f,.763f,-.153f,.037f,.063f,2.673f,trim);
                        Box(side*.867f,.787f,.762f,.192f,.118f,.154f,paint);
                        Box(side*.614f,.581f,1.944f,.367f,.142f,.068f,cream);
                        Box(side*.592f,.598f,-1.943f,.417f,.144f,.08f,red);
                        if(model==1)Box(side*.86f,.55f,0,.026f,.127f,1.796f,black);
                    }
                    if(model==1) { Box(0,1.413f,0,.57f,.14f,.226f,black); Box(0,1.535f,0,.547f,.068f,.205f,gold); }
                    break;
            }
            // The second UV channel component identifies painted bodywork and
            // glazing in the shared street material. Wheels and stops stay matte.
            var mesh=f.Finish("Street transport · "+model,model<=6 ? -4f : 0f);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return streetCars[model]=mesh;
        }
    }
}
