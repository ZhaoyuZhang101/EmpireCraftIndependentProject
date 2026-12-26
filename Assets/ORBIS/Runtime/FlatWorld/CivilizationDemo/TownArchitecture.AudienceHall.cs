using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Only the inspected room owns a mesh. A court's floor plan does
        // not belong in the reusable portrait/background cache.
        internal static Mesh CityRoyalHallMesh(AcademyStyle style,string family,uint key)
        {
            var region=ResidentialStyle.For(family);
            int layout=ResidentialStyle.Interior(key,1);
            var a=new Form(false);
            BuildRoyalCourtGeometry(a,style,true,region,layout);
            return a.Finish($"{region.Family} · court {layout+1:00}");
        }

        static uint AudienceCloth(ResidentialStyle r,int layout)=>(layout%5) switch
        {
            0=>0x982e31u,1=>0x304964u,2=>0x26716bu,3=>Shade(r.Paint.roof,-21),_=>0x70405bu
        };

        // Leave the floor in front of the dais clear. The crown, plaque
        // supports, scrollwork and fan screens all sit behind the audience.
        static void CourtCanopy(Form a,ResidentialStyle r,int layout,uint cloth)
        {
            const float y=4.13f, z=3.542f;
            uint frame=r.Paint.beam, trim=r.Paint.trim;
            float rise=.61f+.34f*r.Pitch;
            float width=1.48f+r.Overhang*.47f;
            void Rib(float u,float h,float v,float endY,float depth,uint color)=>
                a.Beam(new Vector3(u,y+h,z+depth),new Vector3(v,y+endY,z+depth),.099f,.114f,color);
            for(int s=-1;s<=1;s+=2)
            {
                a.Box(s*.879f,y-.029f,z-.29f,.098f,.267f,.133f,frame);
                float bx=s*(2.894f+.215f*r.Opening);
                // Two folding screens flank the chair, clear of the dais steps.
                float h=1.419f+.327f*(layout/5)+.24f*r.Pitch;
                a.Box(bx,.654f,4.153f,1.219f,.152f,.435f,frame);
                a.Box(bx,.794f,4.153f,1.104f,h,.119f,cloth);
                for(int i=0;i<=r.Divisions;i++)
                    a.Box(bx+1.134f*((float)i/r.Divisions-.5f),.768f,4.078f,.047f,h+.136f,.076f,
                        i%2==0?Gold:trim);
                a.Box(bx,.762f+h,4.14f,1.207f,.136f,.257f,frame);
            }
            switch(layout%5)
            {
                case 0: // Raised ridge on paired stepped brackets.
                    for(int i=0;i<3;i++)
                    {
                        float w=2*width-i*.366f;
                        a.Box(0,y+i*.188f,z+.196f,w,.186f,1.113f-i*.145f,i==1?Gold:r.Paint.roof);
                    }
                    a.Box(0,y+.558f,z+.196f,width*1.485f,.181f,.235f,trim);
                    break;
                case 1: // Twin sloping gables.
                    for(int s=-1;s<=1;s+=2)
                    {
                        Rib(s*width,0,0,rise,.014f,Gold);
                        Rib(s*width,0,0,rise,.689f,frame);
                    }
                    a.Box(0,y+rise-.049f,z+.353f,.165f,.132f,1.036f,trim);
                    break;
                case 2: // Scalloped arched canopy.
                    int n=6+r.Divisions;
                    Vector3 last=new(-width,y,z+.148f);
                    for(int i=1;i<=n;i++)
                    {
                        float t=i*Mathf.PI/n;
                        var end=new Vector3(-width*Mathf.Cos(t),y+rise*Mathf.Sin(t),z+.148f);
                        a.Beam(last,end,.119f,.517f,(i&1)==0?Gold:r.Paint.roof);
                        last=end;
                    }
                    break;
                case 3: // A pierced timber parapet.
                    a.Box(0,y,z+.273f,width*2,.126f,1.049f,frame);
                    for(int i=-3;i<=3;i++)
                    {
                        float h=.416f+rise*.491f-Mathf.Abs(i)*.09f;
                        a.Box(i*width*.281f,y+.121f,z+.15f,width*.192f,h,.349f,cloth);
                        a.Box(i*width*.281f,y+.121f+h,z+.15f,width*.202f,.127f,.423f,Gold);
                    }
                    break;
                default: // Conical lantern roof on a shallow drum.
                    a.Round(0,y,z+.173f,width*.796f,.725f,.262f,1,trim,12);
                    a.Round(0,y+.261f,z+.173f,width*.86f,.748f,rise*.608f,.18f,r.Paint.roof,12);
                    a.Round(0,y+.26f+rise*.608f,z+.173f,.173f,.147f,.185f,.49f,Gold,8);
                    break;
            }
        }

        static void AudienceCapital(Form a,ResidentialStyle r,int layout,float x,float z,float wall)
        {
            float spread=.553f+.213f*r.Overhang;
            float neck=wall-.921f-.15f*r.Opening;
            a.Round(x,neck,z,.268f,.268f,.132f,1.1f,Gold,10);
            if(r.Windows is ResidentialStyle.Screen.Arch or ResidentialStyle.Screen.Carved)
                a.Round(x,neck+.132f,z,.292f,.292f,wall-.652f-neck,1.447f,r.Paint.trim,8);
            else
            {
                for(int i=0;i<2;i++)
                    a.Box(x,wall-.827f+i*.147f,z,spread+.143f*i,.159f,spread+.103f*i,
                        i==0?r.Paint.trim:r.Paint.beam);
            }
            if(layout%5 is 0 or 1 or 4)
                for(int s=-1;s<=1;s+=2)
                    a.Beam(new Vector3(x,neck,z+s*.155f),
                        new Vector3(x,wall-.432f,z+s*.736f),.129f,.14f,r.Paint.beam);
        }
    }
}
