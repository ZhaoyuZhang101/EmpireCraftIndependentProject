using UnityEngine;

namespace Orbis.Flat
{
    // Large venues keep a metre-scale activity area inside the actual floor
    // envelope. Stretching every seat and every piece of equipment to the
    // size of the arena would disconnect the performers from their props.
    internal readonly struct CityInteriorDeck
    {
        internal readonly CityLandmarkKind Kind;
        internal readonly int Sides;
        internal readonly float Rx,Rz;
        readonly float phase,rise;

        internal CityInteriorDeck(CityLandmarkKind kind,float width,float depth,int level,int floors,int variant)
        {
            Kind=kind;
            rise=(level-2f)/Mathf.Max(1,floors-1);
            phase=0;
            if(kind==CityLandmarkKind.Stadium)
            {
                Sides=48;
                Rx=width*.449f*.943f;Rz=depth*.429f*.943f;
            }
            else if(kind==CityLandmarkKind.HelixTower)
            {
                Sides=24;
                Rx=Rz=Mathf.Min(width,depth)*.436f;
                phase=rise*CityLandmarkGeometry.HelixSweep(variant);
            }
            else
            {
                Sides=32;
                Rx=Rz=Mathf.Min(width,depth)*.435f*.942f;
            }
        }

        internal Vector3 At(int i)
        {
            float a=(i%Sides)*(2*Mathf.PI/Sides);
            float k=Kind==CityLandmarkKind.HelixTower ? CityLandmarkGeometry.HelixRadius(1,rise,a):1;
            return new Vector3(Mathf.Cos(a+phase)*Rx*k,0,Mathf.Sin(a+phase)*Rz*k);
        }
    }

    internal sealed partial class CityInteriorArt
    {
        readonly CityInteriorDeck deck;

        void GalleryFloor()
        {
            bool arena=deck.Kind==CityLandmarkKind.Stadium;
            for(int i=0;i<sides;i++)
            {
                var a=deck.At(i);var b=deck.At(i+1);
                var up=Vector3.up;
                m.Face(Vector3.zero,b,a,a,arena?0x608a66:0xb0bab9);
                m.Face(a-.176f*up,a,b,b-.176f*up,Rail);
                m.Face(a*.866f+.003f*up,b*.866f+.003f*up,b+.003f*up,a+.003f*up,i%2==0?0x9badae:0xa2b1af);
                m.Beam(a+.044f*up,b+.044f*up,.119f,.119f,Rail);
                m.Beam(a+RoundSill*up,b+RoundSill*up,.094f,.094f,arena?Steel:Bronze);
                m.Box(a.x,0,a.z,.118f,RoundSill,.118f,InkBlue);
                if(arena)
                {
                    for(int tier=0;tier<4;tier++)
                    {
                        float r=.62f+tier*.049f;
                        var v=up*(.19f+tier*.166f);
                        int c=i%6==0?0xaca497:(i/6+tier)%3==0?0xb56647:0x446582;
                        m.Face(a*r+v,b*r+v,b*(r+.049f)+v,a*(r+.049f)+v,c);
                        m.Face(a*r,b*r,b*r+v,a*r+v,InkBlue);
                    }
                }
                else if(i%4==0)
                {
                    var p=a*.844f;
                    Plant(p.x,0,p.z,.278f);
                    var q=Vector3.Lerp(a,b,.6f)*.861f;
                    m.Box(q.x,0,q.z,.253f,1.128f,.253f,Rail);
                    m.Box(q.x,1.128f,q.z,.291f,.069f,.291f,Bronze);
                }
            }
        }

        Mesh GalleryWall(int group,bool solid=false)
        {
            var wall=new CityStreetCraft();
            var up=Vector3.up;
            for(int i=0;i<sides;i++)
            {
                var a=deck.At(i);var b=deck.At(i+1);
                var mid=(a+b)*.5f;
                int side=Mathf.Abs(mid.x)/deck.Rx>Mathf.Abs(mid.z)/deck.Rz ? mid.x>0?1:3 : mid.z>0?2:0;
                if(!solid && group!=side)continue;
                float h=solid?2.96f:2.21f;
                var v=up*h;
                int pane=(i%3)==0?0x547985:0x648994;
                wall.Face(a,a+v,b+v,b,pane);
                wall.Face(a,b,b+v,a+v,0x8cabb5);
                wall.Beam(a,a+v,.123f,.121f,Steel);
                wall.Beam(a+v,b+v,.165f,.165f,InkBlue);
                if(solid)wall.Beam(a+up*.371f,b+up*.371f,.188f,.188f,Rail);
                if(deck.Kind==CityLandmarkKind.HelixTower && i%2==0)
                    wall.Beam(a,b+v,.102f,.102f,Porcelain);
            }
            return wall.Finish("City / "+deck.Kind+" curtain wall");
        }
    }
}
