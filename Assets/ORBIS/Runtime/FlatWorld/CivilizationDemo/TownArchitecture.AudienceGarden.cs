using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Generated only while a palace is opened on the live street.
        // The lot constrains the number of bays and plants, not their stature.
        internal static Mesh AudienceGarden(AcademyStyle style,float width,float depth,float hallW,float hallD,float hallOffset)
        {
            var f=new Form(false);
            var p=AcademyPaletteFor(style);
            float x=width*.5f,z=depth*.5f,sideRoom=x-hallW*.5f,forecourt=z+hallOffset-hallD*.5f;
            f.Box(0,-.068f,0,width,.082f,depth,p.stone);
            if(forecourt>.22f)
            {
                float strip=Mathf.Min(3.2f,width*.32f),mid=-z+forecourt*.5f;
                f.Box(0,.018f,mid,strip,.033f,forecourt,Shade(p.stone,21));
                f.Box(0,.055f,mid,strip*.72f,.027f,forecourt,p.trim);
                f.Box(0,.083f,mid,strip*.66f,.015f,forecourt,style==AcademyStyle.Islamic?p.roof:RedCloth);
                if(forecourt>1.2f)f.Box(0,.098f,-z+forecourt-.19f,strip+.5f,.062f,.38f,p.stone);
            }
            for(int s=-1;s<=1;s+=2)
            {
                if(sideRoom>2.4f)
                {
                    float aisle=s*(x-1.075f),length=depth-.8f;
                    int count=Mathf.Max(2,Mathf.FloorToInt(length/3.1f));
                    f.Box(aisle,.016f,0,1.97f,.135f,length+.28f,Shade(p.stone,-16));
                    for(int j=0;j<=count;j++)
                    {
                        float v=-length*.5f+length*j/count;
                        f.Box(aisle,.152f,v,.55f,.20f,.54f,p.stone);
                        f.Round(aisle,.35f,v,.182f,.182f,2.51f,.78f,p.beam,8);
                        f.Box(aisle,2.82f,v,.5f,.17f,.48f,p.trim);
                        f.Box(aisle,2.98f,v,1.28f,.19f,.32f,p.beam);
                    }
                    f.Box(aisle,3.17f,0,1.76f,.17f,length+.44f,p.roof);
                    f.Box(aisle,3.34f,0,1.29f,.12f,length+.44f,Shade(p.roof,15));
                    f.Box(aisle,3.46f,0,.193f,.15f,length+.5f,p.trim);
                }
                if(sideRoom>4.55f)
                {
                    float bed=s*(x-sideRoom*.5f+1.02f);
                    float span=Mathf.Min(1.29f,sideRoom-3.3f);
                    float run=hallD-.52f;
                    f.Box(bed,.019f,hallOffset,span+.32f,.18f,run+.31f,Shade(p.stone,17));
                    f.Box(bed,.201f,hallOffset,span,.024f,run,0x3b8691u);
                    for(int j=-1;j<=1;j++)f.Box(bed,.23f,hallOffset+j*run*.27f,span*.61f,.01f,.07f,0x77b9b2u);
                }
                if(forecourt>=4.8f && x>=5.8f)
                {
                    float bed=s*Mathf.Min(x-3.15f,4.95f);
                    float begin=-z+1.33f, end=begin+forecourt-2.66f;
                    int plants=Mathf.Clamp((int)(forecourt/3.1f),2,6);
                    for(int j=0;j<plants;j++)
                    {
                        float v=Mathf.Lerp(begin,end,(float)j/(plants-1));
                        f.Round(bed,.021f,v,.38f,.38f,.54f,1.23f,p.beam,8);
                        f.Round(bed,.557f,v,.51f,.51f,.101f,1,p.trim,8);
                        f.Round(bed,.649f,v,.36f,.36f,.32f,1.72f,0x456434,9);
                        f.Round(bed,.969f,v,.627f,.627f,.42f,.69f,0x5e863e,9);
                        f.Round(bed,1.381f,v,.41f,.41f,.235f,.47f,0x83a453,9);
                    }
                }
            }
            var mesh=f.Finish("Court ambulatory");
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
