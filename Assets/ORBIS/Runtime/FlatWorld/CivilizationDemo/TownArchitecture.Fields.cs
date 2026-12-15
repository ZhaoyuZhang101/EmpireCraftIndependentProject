using UnityEngine;

namespace Orbis.Flat
{
    internal enum FieldPiece { Stake, Line, Bare, New, Green, Straw, Ditch, Seed, Stem, Ear }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] fieldArt = new Mesh[(int)FieldPiece.Ear+1];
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
                    bool ripe=part==FieldPiece.Ear;
                    for(int z=0;z<6;z++)
                    {
                        float y=(z-2.5f)*.8f;
                        f.Box(0,0,y/4.8f,1,.047f,.093f,Shade(part==FieldPiece.Seed?0x956c42u:
                            ripe?0xc9ad57u:0x849747u,z*2-5));
                        if(part==FieldPiece.Seed)continue;
                        for(int i=0;i<13;i++)
                        {
                            float x=(i-6)*.36f;
                            float j=Mathf.Sin(172.4f*i+9.52f*z),k=Mathf.Cos(15.29f*i-z*23.8f);
                            var root=P((x+j*.058f)/4.8f,.041f,(y+.064f*k)/4.8f);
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
            var mesh=f.Finish("农田 · "+part);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return fieldArt[(int)part]=mesh;
        }
    }
}
