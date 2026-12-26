using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        void Media()
        {
            float width=w*.861f,depth=d*.837f;
            float bevel=Mathf.Min(width,depth)*(.283f+Profile*.039f);
            Plaza(width,depth);
            float rise=4.193f+Rhythm*.108f,y=.397f;
            Wing(0,y,0,width,depth,1,rise,Granite,Glass,false,true,bevel);
            Porch(-width*.175f,y,-depth*.5f,5.71f,1.53f,Slate);
            y+=rise;
            Wing(0,y,0,width,depth,floors-1,rise,SteelLight,DeepGlass,true,false,bevel);
            float crown=y+(floors-1)*rise;
            float start=y+.361f;
            float height=rise*Mathf.Min(floors-2,3)-.138f;
            // The three screen segments have one continuous image coordinate.
            // Two planar walls and the bevel therefore share a single horizon.
            var a=new Vector3(-.16f*width,start,-depth*.5f-.195f);
            var b=new Vector3(width*.5f-bevel+.071f,start,a.z);
            var c=new Vector3(width*.5f+.195f,start,-depth*.5f+bevel-.071f);
            var e=new Vector3(c.x,start,depth*.259f);
            float ab=Vector3.Distance(a,b),bc=Vector3.Distance(b,c),ce=Vector3.Distance(c,e);
            float all=ab+bc+ce;
            void Billboard(Vector3 p,Vector3 q,float from,float to)
            {
                var v=Vector3.up*height;
                var outward=Vector3.Cross(Vector3.up,q-p).normalized;
                Panel(p,p+v,q+v,q,0x356b82,outward,MediaWall,from,to);
                Beam(p,q,.24f,Night);
                Beam(p+v,q+v,.24f,Night);
                if(medium)
                {
                    var bar=-outward*.082f-Vector3.up*.287f;
                    Beam(p+bar,q+bar,.283f,Granite);
                    var trim=outward*.089f-Vector3.up*.231f;
                    Beam(p+trim,q+trim,.081f,Ice,NightAccent);
                }
            }
            Billboard(a,b,0,ab/all);
            Billboard(b,c,ab/all,(ab+bc)/all);
            Billboard(c,e,(ab+bc)/all,1);
            Beam(a,a+Vector3.up*height,.241f,Night);
            Beam(e,e+Vector3.up*height,.241f,Night);
            Machinery(-.183f*width,crown,depth*.102f,width*.364f,depth*.394f,2.634f,Coping);
            for(int j=0;j<4;j++)
            {
                float x=width*(.033f+j*.094f);
                Planter(x,crown,depth*.236f,.721f,1.609f,j);
            }
            // A sheltered roof terrace and discrete lift shaft.
            Box(.196f*width,crown+.021f,-depth*.053f,width*.236f,.146f,depth*.251f,0x936549);
            for(int side=-1;side<=1;side+=2)
            for(int j=-1;j<=1;j+=2)
                Box((.196f+side*.109f)*width,crown,(-.053f+j*.111f)*depth,.19f,2.514f,.192f,Slate);
            for(int j=0;j<(medium?9:1);j++)
            {
                float x=medium?(.075f+j*.03f)*width:.196f*width;
                Box(x,crown+2.506f,-depth*.053f,medium?.019f*width:.258f*width,.167f,depth*.271f,Gold);
            }
            if(near)for(int j=0;j<3;j++)
            {
                Box(-width*.41f,.177f,(j-1)*2f,.182f,2.799f,.178f,Slate);
                Box(-width*.41f,2.321f,(j-1)*2f,.23f,.703f,.5f,Amber,0,NightAccent);
            }
        }

        void Terminal()
        {
            float width=w*.888f,depth=d*.718f;
            Plaza(width,depth);
            int levels=Mathf.Max(1,floors-1);
            float height=levels*4.259f+.397f;
            Wing(0,.397f,0,width,depth,levels,4.259f,Slate,DeepGlass,true,true);
            // Two passenger halls meet at a clerestory. The metal ribs pass
            // through deck columns, creating real attachment points for signs.
            int parts=medium?14:8;
            int bays=Mathf.Clamp(Mathf.FloorToInt(width/(medium?4.516f:8)),5,23);
            float vault=Mathf.Min(8.271f,depth*.37f)*(1+Profile*.087f);
            Vector3 Roof(float x,float t)
            {
                float a=t*Mathf.PI;
                float k=.94f-(.164f+Rhythm*.09f)*Mathf.Cos(x/width*Mathf.PI*2);
                return new Vector3(x,height+1.261f+vault*Mathf.Sin(a)*k,-Mathf.Cos(a)*depth*.607f);
            }
            for(int i=0;i<=bays;i++)
            {
                float x=width*((float)i/bays-.5f);
                for(int j=0;j<parts;j++)
                {
                    float s=(float)j/parts,t=(float)(j+1)/parts;
                    var a=Roof(x,s);var b=Roof(x,t);
                    if(i<bays)
                    {
                        var e=Roof(x+width/bays,s);var c=Roof(x+width/bays,t);
                        bool glass=Mathf.Abs((s+t)*.5f-.5f)<.135f || i%4==1;
                        int paint=glass?LightGlass:j%2==0?SteelLight:Marble;
                        Panel(a,b,c,e,paint,Vector3.up,glass?Pane(23+i*37+j,true):0);
                        if(medium && j%2==0)Beam(a,e,.113f,Foam);
                    }
                    if(medium || i==0 || i==bays)Beam(a,b,.218f,Marble);
                    if(i!=0 && i!=bays)continue;
                    var l=new Vector3(x,height,a.z);var r=new Vector3(x,height,b.z);
                    Panel(l,a,b,r,Glass,i==0?Vector3.left:Vector3.right,Pane(41+j,true));
                    if(medium)Beam(l,a,.145f,SteelLight);
                }
                for(int end=0;end<=1;end++)
                {
                    var a=Roof(x,end);
                    var p=new Vector3(x,.135f,a.z*.883f);
                    Beam(p,a,.315f,SteelLight);
                    if(i==bays)continue;
                    var b=Roof(x+width/bays,end);
                    Beam(a,b,.426f,Granite);
                    if(near)Beam(a-Vector3.up*.249f,b-Vector3.up*.249f,.091f,Ice,NightAccent);
                    var l=new Vector3(a.x,height,a.z);var r=new Vector3(b.x,height,b.z);
                    Panel(l,a,b,r,Glass,end==0?Vector3.back:Vector3.forward,Pane(i,true));
                }
            }
            float face=-depth*.5f;
            for(int j=-1;j<=1;j++)
            {
                float x=j*width*.262f;
                Porch(x,.397f,face,5.793f,2.148f,Copper);
                Box(x,3.376f,face-.56f,4.474f,.735f,.151f,Night);
                if(medium)
                {
                    // A platform number and illuminated bars above each bay.
                    for(int k=0;k<=j+1;k++)
                        Box(x-1.663f+k*.22f,3.479f,face-.642f,.109f,.473f,.031f,Amber,0,NightAccent);
                    for(int k=0;k<3;k++)
                        Box(x+.354f,3.514f+k*.151f,face-.642f,2.743f,.073f,.032f,Ice,0,NightAccent);
                }
            }
            // Suspended station clock, mounted just below the front roof truss.
            Vector3 centre=new Vector3(0,height+.377f,-depth*.61f-.387f);
            float clock=1.166f;
            for(int i=0;i<12;i++)
            {
                Vector3 Dial(int k,float r)=>new Vector3(Mathf.Cos(Tau*k/12)*r,Mathf.Sin(Tau*k/12)*r,0);
                var a=centre+Dial(i,clock);var b=centre+Dial(i+1,clock);
                Panel(centre,a,b,b,Marble,Vector3.back,NightAccent);
                Beam(a,b,.169f,Slate);
                if(near)Beam(centre+Dial(i,clock*.726f)+Vector3.back*.031f,
                    centre+Dial(i,clock*.914f)+Vector3.back*.031f,.079f,Granite);
            }
            var dial=centre+Vector3.back*.021f;
            var u=Vector3.right*.724f;var v=Vector3.up*.724f;
            Panel(dial-u-v,dial-u+v,dial+u+v,dial+u-v,Marble,Vector3.back,DialFace);
        }
    }
}
