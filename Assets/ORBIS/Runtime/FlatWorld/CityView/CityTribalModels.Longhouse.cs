using UnityEngine;
using Finish=Orbis.Flat.ResidentialStyle.Finish;

namespace Orbis.Flat
{
    internal static partial class CityModernModels
    {
        // Shared hearth houses keep a 16 x 8 metre rectangular occupied bay.
        // Both levels of detail use the same eaves, door, smoke holes and roof
        // profile. The optional fixtures never extend beyond those eaves.
        internal static Mesh Longhouse(string family,uint key,bool fine)
        {
            var region=ResidentialStyle.For(family);
            int index=ResidentialStyle.Interior(key,1);
            int id=2000+(int)region.Family*ResidentialStyle.RoomCount+index;
            return Tribal(fine?id:-id,$"{region.Family} clan hall {index} {(fine?"street":"district")}",
                b=>ClanRoof(b,region,index,fine));
        }

        static void ClanRoof(Builder b,ResidentialStyle region,int index,bool fine)
        {
            int frame=index%5, vent=index/5;
            bool clay=region.Rooms is Finish.Inlay or Finish.Stone;
            bool bark=region.Rooms is Finish.Weave or Finish.Felt;
            float eave=1.984f+region.Overhang*.215f+.071f*(frame%3);
            float height=(clay?2.63f:bark?3.93f:4.04f)+1.87f*(region.Pitch-.9f)+.217f*frame;
            float hip=frame switch {1=>2.38f,2=>3.87f,3=>1.54f,_=>0};
            float curve=frame switch {3=>-.217f,4=>.231f,_=>bark?.131f:.013f};
            var wall=Color32.Lerp(clay?Mud:Wattle,C((int)region.Paint.wall),.427f);
            var beam=Color32.Lerp(Timber,C((int)region.Paint.beam),.57f);
            var straw=Color32.Lerp(clay?Clay:Thatch,C((int)region.Paint.roof),.286f);
            var band=Color32.Lerp(Ochre,C((int)region.Paint.trim),.68f);
            b.Box(0,0,0,16,eave,8,wall,wall);
            b.Panel(0,0,-4,2,1.8f,true,Soot);
            if(fine)EntryFrame(b,-4.09f,2,1.74f);
            float Ridge(float t)=>eave+height*(t+curve*4*t*(1-t));
            // Sheaves sit over the previous course. Cover the gable end
            // from the exact same set of rafters, including hipped roofs.
            int courses=fine?region.Divisions+3:4;
            int struts=region.Divisions;
            // Use exactly the same rafter coordinates on the long faces,
            // gable infill and hip. Interpolating from the wall's footprint
            // instead leaves a wedge of daylight all the way up both hips.
            Vector3 Rafter(float u,float t,float side)=>new(u*(9.1f-hip*t),Ridge(t),side*5.1f*(1-t));
            b.RoofLine=eave;
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 Roof(float u,float t)=>Rafter(u,t,side);
                Vector3 normal=new Vector3(0,1,side);
                var e0=Roof(-1,0);var e1=Roof(1,0);
                b.Face(e0,e1,new Vector3(8,eave,side*4),new Vector3(-8,eave,side*4),Vector3.down,beam);
                b.Face(Rafter(side,0,-1),Rafter(side,0,1),
                    new Vector3(side*8,eave,4),new Vector3(side*8,eave,-4),Vector3.down,beam);
                for(int j=0;j<courses;j++)
                {
                    float t=j/(float)courses,next=(j+1f)/courses;
                    var a=Roof(-1,t);var d=Roof(1,t);
                    var u=Roof(-1,next);var v=Roof(1,next);
                    b.Face(a,d,v,u,normal,Dim(straw,(j&1)==0?.914f:1.042f),!clay);
                    if(fine)
                    {
                        b.Face(a,d,d-Vector3.up*.064f,a-Vector3.up*.064f,normal,Dim(straw,.729f));
                        for(int k=-struts;k<=struts;k++)
                        {
                            float x=k/(struts+.36f);
                            var pad=Vector3.up*.041f;
                            b.Face(Roof(x-.008f,t)+pad,Roof(x+.008f,t)+pad,
                                Roof(x+.008f,next)+pad,Roof(x-.008f,next)+pad,normal,
                                frame is 0 or 3?beam:Dim(straw,.71f));
                        }
                    }
                    // A sloping hip seals the end from the wall to the ridge.
                    // The end-cap triangles terminate in a single crest point.
                    Vector3 At(float f)=>Rafter(side,f,1);
                    var g=At(t);var h=At(next);var n=Vector3.right*side;
                    if(j+1==courses)b.Tri(g,new Vector3(g.x,g.y,-g.z),h,n,hip>0?straw:wall,hip>0 && !clay);
                    else b.Face(g,new Vector3(g.x,g.y,-g.z),new Vector3(h.x,h.y,-h.z),h,n,
                        hip>0?straw:wall,hip>0 && !clay);
                    if(fine && hip==0)
                    {
                        // Bargeboards follow the curved pitch, down to the fascia.
                        var offset=n*.003f;
                        for(int s=-1;s<=1;s+=2)
                        {
                            var a0=Rafter(side,t,s)+offset;
                            var a1=Rafter(side,next,s)+offset;
                            b.Face(a0,a1,a1-Vector3.up*.134f,a0-Vector3.up*.134f,n,beam);
                        }
                    }
                }
                float crest=Ridge(1);
                float beamX=(9.1f-hip)*side;
                // A finial is supported by the ridge instead of a pole
                // through the overhanging eaves.
                b.Box(beamX*.946f,crest-.203f,0,.329f,.61f+vent*.098f,.32f,beam,band);
                if(frame!=2)b.Box(beamX*.946f,crest+.249f,0,.236f,.121f,1.217f,band,band);
                if(!fine)continue;
                int nBay=2+((region.Divisions+frame)%3);
                for(int i=0;i<nBay;i++)
                {
                    float x=side*Mathf.Lerp(1.67f,7.613f,i/(float)(nBay-1));
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        b.Box(x,0,sign*4.017f,.218f,eave+.113f,.191f,beam,beam);
                        b.Box(x,eave-.44f,sign*4.029f,.233f,.178f,.204f,band,band);
                    }
                    if(i+1<nBay)
                    {
                        float opening=x+side*(2.97f/(nBay-1));
                        b.Panel(opening,1.137f,-4,.948f,.495f,true,Soot);
                        b.Box(opening,1.646f,-4.063f,1.084f,.088f,.23f,beam,beam);
                        if(!clay)for(int r=-1;r<=1;r++)
                            b.Box(opening+.234f*r,1.147f,-4.062f,.055f,.526f,.072f,beam,beam);
                    }
                }
            }
            float ridge=Ridge(1);
            b.Box(0,ridge-.092f,0,18.2f-hip*2,.255f,.315f,beam,Dim(beam,1.19f));
            if(vent==0)return;
            int monitors=vent==3?3:vent;
            float w=vent==1?4.07f:vent==2?2.346f:1.512f;
            for(int i=0;i<monitors;i++)
            {
                float x=(i-(monitors-1)*.5f)*3.671f;
                b.Box(x,ridge-.502f,0,w,.791f,.963f,Dim(beam,.547f),Soot);
                if(fine)for(int s=-1;s<=1;s+=2)
                    for(int j=0;j<=region.Divisions;j++)
                        b.Box(x+w*(j/(float)region.Divisions-.5f),ridge-.453f,s*.493f,.081f,.774f,.073f,beam,band);
                if(clay || vent==3)b.Box(x,ridge+.281f,0,w+.336f,.168f,1.391f,band,wall);
                else b.Gable(x,ridge+.28f,0,w,.984f,.34f,true,straw,beam,.19f);
            }
        }
    }
}
