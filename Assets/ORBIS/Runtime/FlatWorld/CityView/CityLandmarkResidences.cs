using UnityEngine;
using Style=Orbis.Flat.CityModernModels.ModernStyle;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        internal static (Color32 wall,Color32 roof) Silhouette(CityBuilding b,int variant,uint key,bool industrial)
        {
            int v=CityLandmarkSpec.Design(variant,key);
            bool tower=b.Kind==CityBuildingKind.Highrise || b.Storeys>=22;
            int body=industrial?brick[v%6]:tower?glazing[(v+1)%6]:wallTones[v%6];
            int roof=industrial?Granite:tower?Steel:v%2==0?Coping:0x9baba4;
            return (CityStreetCraft.Ink(body),CityStreetCraft.Ink(roof));
        }

        // A common ground-floor hall can serve several cores. Split it on its
        // longest frontage, step terraces in the direction of the courtyard
        // and leave a planted deck between the wings. Nothing projects beyond
        // the parcel. Even the lowest LOD keeps its gaps and differing roofs.
        bool ResidentialCourt(float width,float depth,float y,float rise,int body,int glass,int trim)
        {
            if(spec.Industrial || spec.Corner!=0 || floors<4 || width<17 || depth<8.5f ||
                variant%4==3 && spec.Kind!=CityBuildingKind.Slab)return false;
            int bays=width>35 && variant%2==0?3:2;
            float alley=Mathf.Min(Mathf.Max(2.31f,width*.104f),4.57f);
            float span=(width-(bays-1)*alley)/bays;
            float step=span+alley;
            int garden=spec.Style switch {Style.East=>Spruce,Style.Earth=>0x879544,
                Style.South=>0x698864,_=>Moss};
            int jamb=spec.Style switch {Style.East=>Slate,Style.South=>Copper,
                Style.Earth=>Clay,_=>variant%2==1?brick[variant%6]:Granite};
            int skin=spec.Style switch {Style.East=>0xe8e4d7,Style.South=>0xe7cfa7,
                Style.Earth=>0xcf9d69,_=>variant%2==0?0xc89068:0xd2d3cb};
            bool sheltered=spec.Style==Style.South || spec.Style==Style.Earth;
            Box(0,y-.081f,0,width+.18f,.137f,depth+.168f,trim,garden);
            y+=.06f;
            for(int i=0;i<bays;i++)
            {
                int h=(i+variant)%bays;
                int levels=floors-1-(h==0?0:Mathf.Min(floors-3,1+(h+variant)%3));
                float x=(i-(bays-1)*.5f)*step;
                float offset=h==0?0:depth*(variant%2==0?.078f:.118f);
                float z=offset*.5f;
                float len=depth-offset;
                float front=z-len*.5f;
                int tone=h==0?body:skin;
                int frame=h==0?jamb:trim;
                float top=y+levels*rise;
                bool terrace=levels>3 && (i+variant)%2==0;
                int regular=levels-(terrace?1:0);
                Wing(x,y,z,span,len,regular,rise,tone,glass);
                float railHeight=y+regular*rise;
                if(terrace)
                {
                    Wing(x,railHeight,z+.071f*len,span*.835f,len*.722f,1,rise,
                        Fade(tone,1.061f),glazing[(variant+2)%6]);
                    Box(x,railHeight-.04f,front,span,.262f,.125f,Coping);
                    if(medium)for(int k=-1;k<=1;k++)
                        Planter(x+k*span*.326f,railHeight,front+.513f,.27f,.92f,k+i+3);
                }
                float end=span*.5f-.28f;
                Box(x-end, y,front-.07f,.328f,regular*rise,.213f,frame);
                Box(x+end, y,front-.07f,.328f,regular*rise,.213f,frame);
                int band=spec.Style==Style.East?4:3;
                for(int k=0;k<regular;k++)
                {
                    float at=y+k*rise;
                    bool longRail=sheltered || (k+h)%band==0;
                    if(!medium && !longRail)continue;
                    float size=longRail?span-.8f:Mathf.Min(3.51f,span*.55f);
                    float cx=x+(longRail?0:(span-size-.9f)*(k%2==0?.49f:-.49f));
                    if(medium)
                    {
                        Balcony(cx,at,front,size,-1,trim,k+h+variant);
                        if(longRail && (k+h)%3==0 && spec.Kind==CityBuildingKind.Slab)
                            Balcony(x,at,depth*.5f,span-.83f,1,trim,variant+k);
                    }
                    else Box(cx,at-.095f,front-.431f,size,.205f,.888f,trim);
                    if(!near)continue;
                    if(sheltered)
                        for(int l=0;l<3;l++)
                            Box(cx,at+2.24f+l*.183f,front-.734f,size,.055f,.398f,frame);
                    else if((i+k)%5==0 && spec.Style==Style.East)
                        Box(cx,at+2.421f,front-.583f,size,.18f,1.072f,Slate,Steel);
                }
                float aw=span*(terrace?.835f:1),ad=len*(terrace?.722f:1);
                float az=z+(terrace?.071f*len:0);
                Box(x,top-.072f,az,aw+.294f,.246f,ad+.31f,
                    spec.Style==Style.East?Steel:trim,(variant+i)%3==0?garden:Coping);
                Machinery(x,top+.174f,az+ad*.141f,aw*.398f,ad*.34f,.984f,Granite);
                if(medium)
                {
                    if(spec.Style==Style.West && h==0)
                    {
                        Box(x,top+.178f,az-.227f*ad,aw*.722f,.154f,.92f,DeepGlass);
                        if(near)for(int k=-2;k<=2;k++)
                            Box(x+k*.151f*aw,top+.333f,az-.227f*ad,.076f,.093f,.93f,SteelLight);
                    }
                    else
                        for(int k=-1;k<=1;k+=2)
                            Planter(x+k*aw*.319f,top+.174f,az-.263f*ad,.44f,1.075f,k+3+h);
                }
                if(i==0)continue;
                float walk=x-step*.5f;
                // Glazed stairwell on the rear half, communal court in front.
                int shared=Mathf.Max(1,Mathf.Min(levels,floors-3));
                Wing(walk,y,.21f*depth,alley-.048f,depth*.495f,shared,rise,frame,DeepGlass,true);
                Box(walk,y+.064f,-.21f*depth,alley-.15f,.103f,.411f*depth,Granite,0xdbc7a0);
                Planter(walk,y+.169f,-.314f*depth,Mathf.Min(.81f,alley*.31f),2.422f,i+variant);
                if(medium)
                {
                    Box(walk,y+.179f,-.116f*depth,alley*.68f,.355f,.36f,Granite,Clay);
                    Box(walk,y+shared*rise,.21f*depth,alley,.152f,.492f*depth,frame);
                }
            }
            return true;
        }

        // Different structural rhythms read even from the panorama. The
        // small louvres and rooftop solar shades are added by the street LOD.
        void TowerEnvelope(float width,float depth,float y,float rise,int levels,int wall)
        {
            if(levels<5 || spec.Industrial)return;
            int mode=variant%4;
            float height=levels*rise;
            int frame=spec.Style switch {Style.East=>SteelLight,Style.South=>Brass,
                Style.Earth=>Clay,_=>variant%2==0?Cream:Steel};
            int strip=spec.Style==Style.East?Copper:Fade(wall,.769f);
            int gap=mode==0?7:mode==1?5:mode==2?9:6;
            if(mode is 0 or 2)
            {
                int fins=Mathf.Clamp(Mathf.RoundToInt(width/4.2f),2,9);
                for(int i=0;i<fins;i++)
                {
                    float x=((i+.5f)/fins-.5f)*width;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        Box(x,y,sign*(depth*.5f+.082f),.234f,height,.343f,frame);
                        if(near && mode==2)
                            Box(x+.15f,y,sign*(depth*.5f+.14f),.124f,height,.463f,strip);
                    }
                }
            }
            for(int floor=gap-1;floor<levels;floor+=gap)
            {
                float at=y+floor*rise;
                Box(0,at-.159f,0,width+.698f,.297f,depth+.693f,frame);
                Box(0,at+.144f,0,width+.28f,rise*.309f,depth+.268f,strip);
                if(mode!=1)continue;
                for(int i=-1;i<=1;i+=2)
                {
                    float z=i*(depth*.5f+.397f);
                    Box(0,at-.131f,z,width*.746f,.187f,.744f,frame);
                    Box(0,at+.04f,z+i*.205f,width*.735f,.551f,.201f,Spruce);
                    if(medium)for(int j=-2;j<=2;j++)
                        Planter(width*j*.131f,at+.052f,z-.012f,.244f,1.384f,j+floor);
                }
            }
            if(mode==3)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float x=(.5f*width+.161f)*sign;
                    float z=depth*.367f;
                    for(int floor=0;floor<levels;floor+=gap)
                    {
                        int last=Mathf.Min(floor+gap,levels);
                        float a=y+floor*rise,b=y+last*rise;
                        var p=new Vector3(x,a,z);
                        var q=new Vector3(x,b,-z);
                        Beam(p,q,.308f,frame);
                        Beam(new Vector3(x,a,-z),new Vector3(x,b,z),.307f,frame);
                        if(medium)Box(x,b-.133f,0,.29f,.27f,depth*.78f,strip);
                    }
                }
            }
        }
    }
}
