using UnityEngine;
using Screen=Orbis.Flat.ResidentialStyle.Screen;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        int WingPlan=>variant<12?variant%5:(variant-12)%5;
        int CrownPlan=>variant<12?variant/3:(variant-12)/5;

        // Street-facing half is usable by residents. HVAC stays behind it,
        // with an access strip in between. Keep the upper silhouette at L0.
        void CommunalRoof(float x,float y,float z,float width,float depth,int frame,int plan)
        {
            float span=width*.78f;
            float mid=z-depth*.23f;
            float run=depth*.326f;
            float top=y+1.832f+local.Overhang*.62f;
            int shade=Tint(Slate,local.Paint.roof,169);
            int timber=Tint(Granite,local.Paint.beam,147);
            Machinery(x,y,z+depth*.225f,width*(plan==1?.605f:.401f),depth*.278f,
                plan==2?1.556f:.922f,frame);
            if(plan==0)
            {
                // Raised planters and an accessible green roof.
                Box(x,y,mid,span,.294f,run,Coping,Spruce);
                int clumps=medium?3:2;
                for(int j=0;j<clumps;j++)
                    Planter(x+span*((j+.5f)/clumps-.5f),y+.294f,mid,
                        Mathf.Min(.795f,span/(clumps*2.83f)),1.24f+.49f*((j+variant)%3),j+variant);
                return;
            }
            if(plan==1)
            {
                // Sloping collector bank on a ballast rack.
                float left=x-span*.5f,front=mid-run*.5f;
                var a=new Vector3(left,y+.302f,front);
                var b=a+Vector3.right*span;
                var tilt=new Vector3(0,.414f*run,run);
                Panel(a,a+tilt,b+tilt,b,DeepGlass,Vector3.up);
                for(int j=0;j<=2;j++)
                {
                    var start=Vector3.Lerp(a,b,.113f+j*.387f);
                    Box(start.x,y,start.z,.121f,.313f,.183f,frame);
                    Box(start.x,y,start.z+run,.121f,.316f+tilt.y,.183f,frame);
                }
                Beam(a,b,.095f,SteelLight);
                Beam(a+tilt,b+tilt,.095f,SteelLight);
                if(medium)for(int j=0;j<=local.Divisions;j++)
                {
                    var basePoint=Vector3.Lerp(a,b,(float)j/local.Divisions);
                    Beam(basePoint,basePoint+tilt,.057f,SteelLight);
                }
                return;
            }
            if(plan==2)
            {
                // Clerestory over the common stair landing.
                float h=1.324f;
                Box(x,y,mid,span*.87f,h,run*.82f,frame);
                Box(x,y+.39f,mid,span*.88f,.749f,run*.841f,Glass,0,Pane(116));
                var a=new Vector3(x-span*.5f,y+h,mid-run*.5f);
                var b=a+Vector3.right*span;
                var tilt=new Vector3(0,local.Pitch*.892f,run*.5f);
                var across=Vector3.forward*run;
                Panel(a,a+tilt,b+tilt,b,shade,Vector3.up);
                Panel(b+across,b+tilt,a+tilt,a+across,shade,Vector3.up);
                Panel(a,a+across,a+tilt,a+tilt,frame,Vector3.left);
                Panel(b,b+tilt,b+across,b+across,frame,Vector3.right);
                if(medium)Beam(a+tilt,b+tilt,.137f,frame);
                return;
            }
            // Shade garden. Posts stay inside the opening, even on the
            // smallest buildable split wing.
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
                Box(x+i*span*.437f,y,mid+j*run*.398f,.158f,top-y,.158f,timber);
            for(int j=-1;j<=1;j+=2)
                Box(x,top-.141f,mid+j*run*.398f,span,.188f,.172f,timber);
            if(medium)
            {
                int n=local.Divisions+1;
                for(int k=0;k<=n;k++)
                    Box(x+span*(.93f*k/n-.465f),top,mid,.165f,.151f,run,frame);
                for(int s=-1;s<=1;s+=2)
                    Planter(x+s*span*.299f,y,mid,.383f,1.34f,variant+s+1);
            }
            else Box(x,top,mid,span,.124f,run,shade);
        }

        static int Tint(int color,uint pigment,int weight)
        {
            int Blend(int shift)=>(((color>>shift)&255)*(256-weight)+
                ((int)(pigment>>shift)&255)*weight+128)>>8;
            return (Blend(16)<<16)|(Blend(8)<<8)|Blend(0);
        }

        // Shared core of the stair hall on the exposed flank. The shaft,
        // its cap and reveals stay in the same place in all three meshes.
        // Reuse the dwelling's shutters, sun screens and timber rhythms as
        // a contemporary second skin. No panels on the ground floor, across
        // a transit entrance, on the corner return, or spanning an alley.
        void StairHall(float edge,int side,float y,float z,float depth,int levels,float rise,int frame)
        {
            if(levels<1 || depth<2.5f)return;
            float width=Mathf.Min(depth*.38f,(2.43f+.225f*local.Divisions)*local.Opening);
            float height=levels*rise;
            float mid=z+(.018f*Profile+.024f)*depth;
            float reach=.152f+.177f*local.Overhang;
            float x=edge+side*reach;
            float half=width*.5f-.065f;
            int metal=Tint(frame,local.Paint.beam,132);
            int face=Tint(spec.Industrial?Clay:SteelLight,local.Paint.trim,109);
            float post=.123f+.043f*local.Pitch;
            Box(edge+side*.072f,y,mid,.133f,height,width,DeepGlass,Steel,Pane(103));
            for(int s=-1;s<=1;s+=2)
                Box(edge+side*reach*.54f,y,mid+s*half,reach*1.08f,height,post,metal);
            Box(edge+side*reach*.56f,y+height-.20f,mid,reach*1.12f,.201f,width+.22f,face);
            if(!medium)return;

            int count=Mathf.Clamp(local.Divisions,3,7);
            var pattern=local.Windows;
            bool vertical=pattern is Screen.Lattice or Screen.Slat or Screen.Chequer or Screen.Glazing;
            if(vertical)
                for(int i=1;i<count;i++)
                {
                    float dz=half*(2f*i/count-1);
                    Box(x,y,mid+dz,pattern==Screen.Slat?.127f:.076f,height,.062f,
                        i%2==0?metal:face);
                }
            // Grouped bays keep the screen cost bounded on 128-floor towers.
            int stride=Mathf.Max(1,(levels+6)/7);
            for(int i=0;i<levels;i+=stride)
            {
                float bottom=y+i*rise;
                float h=rise*Mathf.Min(stride,levels-i);
                Box(edge+side*reach*.52f,bottom,mid,reach*1.08f,.187f,width,frame);
                if(!near)continue;
                float span=half-.057f;
                var a=new Vector3(x,bottom+.104f,mid-span);
                var b=new Vector3(x,bottom+.104f,mid+span);
                var up=Vector3.up*(h-.266f);
                var middle=(a+b)*.5f;
                if(pattern==Screen.Arch)
                {
                    float lift=Mathf.Min(h*.39f,span*local.Pitch);
                    Vector3 left=a+up-Vector3.up*lift;
                    for(int k=1;k<=6;k++)
                    {
                        float angle=k*Mathf.PI/6;
                        var point=middle+up-new Vector3(0,lift*(1-Mathf.Sin(angle)),span*Mathf.Cos(angle));
                        Beam(left,point,.129f,face);
                        left=point;
                    }
                }
                else if(pattern==Screen.Mat || pattern==Screen.Carved)
                {
                    for(int s=-1;s<=1;s+=2)
                    {
                        var tip=middle+up*.50f+Vector3.forward*span*s;
                        Beam(middle,tip,.113f,face);
                        Beam(tip,middle+up,.113f,face);
                    }
                }
                else if(pattern==Screen.Beam)
                    Beam(i/stride%2==0?a:b,(i/stride%2==0?b:a)+up,.163f,metal);
                else if(pattern!=Screen.Glazing && pattern!=Screen.Slat)
                {
                    int blades=pattern==Screen.Shutter?5:pattern==Screen.Chequer?2:3;
                    for(int j=1;j<=blades;j++)
                    {
                        float at=pattern==Screen.Shutter?1-j*.123f:j/(blades+1f);
                        Box(x+side*.024f,bottom+h*at,mid,pattern==Screen.Shutter?.168f:.069f,
                            .065f,width,face);
                    }
                }
            }
        }
    }
}
