using UnityEngine;

namespace Orbis.Flat
{
    internal enum FieldPiece { Stake, Line, Bare, New, Green, Straw, Ditch, Seed, Stem, Ear, Bank, EarLow, StemLow, Bundle, Basket }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] fieldArt = new Mesh[(int)FieldPiece.Basket+1];
        internal static Mesh FieldMesh(FieldPiece part)
        {
            if(fieldArt[(int)part])return fieldArt[(int)part];
            var f=new Form(false);
            switch(part)
            {
                case FieldPiece.Stake:
                    f.Box(0,0,0,.095f,.76f,.088f,0x755133);
                    f.Box(0,.57f,0,.108f,.067f,.098f,0xdfae68);
                    f.Beam(P(0,.72f,0),P(.31f,.63f,.07f),.11f,.04f,0xc5572a);
                    f.Box(.244f,.55f,.05f,.098f,.139f,.041f,0xdb8b3e);
                    break;
                case FieldPiece.Line:
                    f.Beam(P(-.5f,.33f,0),P(-.18f,.232f,0),.03f,.035f,0xcfb57c);
                    f.Beam(P(-.18f,.232f,0),P(.18f,.226f,0),.03f,.035f,0xc0a06e);
                    f.Beam(P(.18f,.226f,0),P(.5f,.33f,0),.03f,.035f,0xcfb57c);
                    break;
                case FieldPiece.Ditch:
                    f.Box(0,0,0,1,.091f,.41f,0x6e5839);
                    f.Box(0,.091f,0,1,.025f,.27f,0x68887b);
                    for(int side=-1;side<=1;side+=2)
                        f.Box(0,.087f,.26f*side,1,.053f,.16f,0x968248);
                    break;
                case FieldPiece.Bank:
                    f.Beam(P(-.5f,.061f,0),P(.5f,.061f,0),.118f,.23f,0x775b36);
                    f.Beam(P(-.5f,.122f,0),P(.5f,.122f,0),.068f,.18f,0x918540);
                    break;
                case FieldPiece.Bundle:
                    // Sheaves in a stook, tied below the ears.
                    for(int n=0;n<7;n++)
                    {
                        float a=n*2.39996f;
                        var root=P(Mathf.Cos(a)*.265f,.045f,Mathf.Sin(a)*.265f);
                        var tip=P(Mathf.Cos(a)*.07f,.82f+.07f*Mathf.Cos(a*4),Mathf.Sin(a)*.07f);
                        var knot=Vector3.Lerp(root,tip,.63f);
                        f.Beam(root,knot,.175f,.192f,Shade(0xc39044,n*4-10));
                        f.Beam(knot,tip,.115f,.13f,Shade(0xe1b459,n*4-10));
                    }
                    f.Round(0,.494f,0,.247f,.247f,.058f,1,0x775131,12);
                    break;
                case FieldPiece.Basket:
                    f.Round(0,0,0,.28f,.28f,.33f,1.15f,0xa6733e,12);
                    for(int i=0;i<4;i++)f.Round(0,.083f*i+.069f,0,.285f+.01f*i,.285f+.01f*i,.024f,1,0x705033,12);
                    for(int i=0;i<14;i++)f.Round(.196f*Mathf.Sin(i*2.37f),.29f+.095f*(i%3)*.44f,
                        .196f*Mathf.Cos(i*2.37f),.083f,.079f,.125f,.8f,(i&1)==0?0xb45529u:0xd99337u,7);
                    break;
                case FieldPiece.Bare:
                case FieldPiece.New:
                case FieldPiece.Green:
                case FieldPiece.Straw:
                    // Unit square, stretched to the surveyed strip. The relief
                    // and individual stalks below stay in metres at every zoom.
                    uint soil=part switch{ FieldPiece.Bare=>0x916139u,FieldPiece.New=>0x857038u,
                        FieldPiece.Green=>0x78833du,_=>0xb79a4bu};
                    f.Box(0,0,0,1,.014f,1,soil);
                    break;
                default:
                    // Nominal 4.8 x 4.8m patch. Every row has a low earthen
                    // shoulder. Blades have thickness from all four directions.
                    bool ripe=part is FieldPiece.Ear or FieldPiece.EarLow;
                    bool low=part is FieldPiece.EarLow or FieldPiece.StemLow;
                    for(int z=0;z<6;z++)
                    {
                        float y=(z-2.5f)*.8f;
                        // A sloping, irregular crown catches lateral sunlight.
                        // Keep cut edges flush with the adjoining 4.8 metre band.
                        uint earth=Shade(part==FieldPiece.Seed?0x96643cu:ripe?0xb49751u:0x788a42u,z*2-5);
                        float row=y/4.8f;
                        int lumps=low?2:7;
                        for(int j=0;j<lumps;j++)
                        {
                            float a=(float)j/lumps-.5f,b=(float)(j+1)/lumps-.5f;
                            Vector3 Spine(int index,float at,float side)
                            {
                                float r=index==0 || index==lumps ? 0 : Mathf.Sin(index*53.7f+z*30.4f);
                                float h=low?.215f:.058f;
                                return P(at,h*(1+.235f*r),row+side*(low?.044f:.024f)+.007f*r);
                            }
                            var left=Spine(j,a,-1);var end=Spine(j+1,b,-1);
                            var right=Spine(j,a,1);var last=Spine(j+1,b,1);
                            uint furrow=Shade(earth,(int)(Mathf.Sin(13*j+7*z)*7));
                            f.Quad(P(a,.006f,row-.073f),P(b,.006f,row-.073f),end,left,Vector3.up,Shade(furrow,-12));
                            f.Quad(left,end,last,right,Vector3.up,Shade(furrow,6));
                            f.Quad(right,last,P(b,.006f,row+.073f),P(a,.006f,row+.073f),Vector3.up,Shade(furrow,-4));
                            if(low)
                            {
                                float top=.46f+.06f*Mathf.Sin(j*7.18f+z*25.28f);
                                f.Quad(left,end,P(b,top+.1f,row),P(a,top,row),Vector3.up,Shade(earth,21));
                                f.Quad(P(a,top,row),P(b,top+.1f,row),last,right,Vector3.up,Shade(earth,12));
                            }
                        }
                        if(part==FieldPiece.Seed || low)continue;
                        for(int i=0;i<13;i++)
                        {
                            float x=(i-6)*.36f;
                            float j=Mathf.Sin(172.4f*i+9.52f*z),k=Mathf.Cos(15.29f*i-z*23.8f);
                            var root=P((x+j*.058f)/4.8f,.064f,(y+.064f*k)/4.8f);
                            var tip=root+P(.016f*k,.52f+.092f*j,.014f*j);
                            uint color=Shade(ripe?0xd2b255u:0x7b9e39u,(int)(k*18));
                            // Crossed tapered blades and a heavy tip.
                            var a=P(.024f,0,0);var b=P(0,0,.018f);
                            f.Tri(root-a,root+a,tip,new Vector3(.03f,.67f,-.73f),color);
                            f.Tri(root+a,root-a,tip,new Vector3(-.03f,.67f,.73f),color);
                            f.Tri(root-b,root+b,tip+a*.56f,new Vector3(.71f,.70f,.02f),color);
                            f.Tri(root+b,root-b,tip+a*.56f,new Vector3(-.71f,.70f,.02f),color);
                            if(ripe)
                            {
                                var top=tip+P(.013f,.148f,.006f);
                                f.Tri(tip-a*.61f,top,tip+a*.61f,Vector3.up,0xe6c569);
                                f.Tri(tip+a*.61f,top,tip-a*.61f,Vector3.up,0xf2d87b);
                            }
                        }
                    }
                    break;
            }
            float tag=part switch
            {
                FieldPiece.Bare or FieldPiece.New or FieldPiece.Green or FieldPiece.Straw=>-146,
                FieldPiece.Seed or FieldPiece.Ditch or FieldPiece.Bank=>-148,
                FieldPiece.Stem or FieldPiece.StemLow or FieldPiece.Ear or FieldPiece.EarLow=>-147,
                _=>0
            };
            var mesh=f.Finish("农田 · "+part,tag);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return fieldArt[(int)part]=mesh;
        }
    }
}
