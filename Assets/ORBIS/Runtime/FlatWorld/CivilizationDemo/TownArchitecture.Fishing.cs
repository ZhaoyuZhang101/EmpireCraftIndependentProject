using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        static readonly Mesh[] boats = new Mesh[3];
        // Metres, +Z bow. A planked waterline, inboard ribs and raised gunwales
        // keep a full-size crew member on deck when the boat rolls.
        internal const float FishingDeck=.243f;
        internal static Mesh FishingHull(string family)
        {
            int style=family switch
            {
                "Huaxia" or "Yamato" or "Korea"=>0,
                "Arab" or "Persian" or "Egypt" or "India"=>1,
                _=>2
            };
            if(boats[style])return boats[style];
            var f=new Form(false);
            const uint keel=0x4e3325, cedar=0x955533, oak=0xba8455, trim=0xe4c08b;
            uint band=style==0?0xae3e30u:style==1?0x196768u:0x345174u;
            Vector3 Edge(int i,int side,int tier)
            {
                float t=(i-5)*.2f;
                float run=t*(t>0?2.57f:2.24f);
                float flare=Mathf.Pow(Mathf.Abs(t),2.45f);
                float w=.796f*(1-flare*(t>0?.972f:.691f));
                float shear=flare*(t>0?.334f:.15f);
                return tier switch
                {
                    0=>P(w*side*.20f,shear-.306f,run*.892f),
                    1=>P(w*side*.766f,shear-.029f,run*.958f),
                    2=>P(w*side*.923f,shear+.203f,run*.989f),
                    3=>P(w*side,shear+.459f,run),
                    _=>P(w*side*1.025f,shear+.542f,run)
                };
            }
            for(int i=0;i<10;i++)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    for(int k=0;k<4;k++)
                    {
                        var a=Edge(i,side,k); var b=Edge(i+1,side,k);
                        var c=Edge(i+1,side,k+1); var d=Edge(i,side,k+1);
                        var n=P(side,-.31f,0);
                        f.Quad(a,b,c,d,n,k==0?keel:k==3?band:Shade(cedar,4*(i%3)+k*9));
                        if(k>=2)f.Quad(a,b,c,d,-n,oak);
                    }
                    f.Beam(Edge(i,side,4),Edge(i+1,side,4),.081f,.056f,trim);
                    if(i%2==0)f.Beam(Edge(i,side,2),Edge(i,side,4),.068f,.064f,keel);
                }
                var a1=Edge(i,-1,2); var a2=Edge(i,1,2);
                var b1=Edge(i+1,-1,2); var b2=Edge(i+1,1,2);
                f.Quad(a1,a2,b2,b1,Vector3.up,Shade(oak,7*(i%3)));
                f.Beam(a1,a2,.035f,.052f,keel);
                f.Quad(Edge(i,-1,0),Edge(i,1,0),Edge(i+1,1,0),Edge(i+1,-1,0),Vector3.down,keel);
            }
            for(int end=0;end<=10;end+=10)
            for(int k=0;k<4;k++)
                f.Quad(Edge(end,1,k),Edge(end,-1,k),Edge(end,-1,k+1),Edge(end,1,k+1),
                    P(0,0,end==0?-1:1),k==3?band:cedar);
            // A low stern canopy leaves the skiff's forward casting platform clear.
            for(int s=-1;s<=1;s+=2)
            {
                f.Box(s*.54f,.334f,-.818f,.069f,1.04f,.07f,keel);
                f.Box(s*.411f,.395f,-1.633f,.066f,.951f,.077f,keel);
                f.Beam(P(s*.54f,.933f,-.81f),P(s*.412f,.603f,-1.676f),.043f,.034f,oak);
            }
            for(int i=0;i<9;i++)
            {
                float x=(i-4)*.147f;
                float y=1.552f-x*x*.566f;
                f.Beam(P(x,y,-.685f),P(.83f*x,y,-1.846f),.152f,.06f,i%3==0?band:trim);
            }
            f.Box(0,.394f,.132f,1.422f,.083f,.238f,oak);
            for(int s=-1;s<=1;s+=2)
                f.Beam(P(s*.5f,.195f,1.061f),P(0,.66f,2.172f),.055f,.065f,cedar);
            f.Box(0,.541f,1.589f,.79f,.106f,.298f,trim);
            // Floats and two coils of rope beside the fishing net.
            for(int i=0;i<6;i++) f.Round(-.605f,.502f,-.56f+i*.188f,.068f,.07f,.126f,.73f,i%2==0?trim:band,7);
            for(int i=0;i<12;i++)
            for(int ring=0;ring<2;ring++)
            {
                Vector3 Coil(int n)=>P(.25f+Mathf.Cos(n*.523599f)*.18f,.67f+.024f*ring,1.573f+Mathf.Sin(n*.523599f)*.124f);
                f.Beam(Coil(i),Coil(i+1),.023f,.029f,keel);
            }
            var mesh=f.Finish("Inshore fishing boat "+style);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return boats[style]=mesh;
        }
    }
}
