using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Placed houses and charter cottages use the pre-surveyed council
        // yards, not the larger generated street plots. The same address
        // picks the principal room, detached wing and its furnishing.
        static readonly Dictionary<(CultureStyle family,int design,bool simple),Mesh> homesteads=new();

        internal static Mesh Homestead(string family,int design,bool simple)
        {
            var style=StyleOf(family);
            var key=(style,design,simple);
            if(homesteads.TryGetValue(key,out var result) && result)return result;
            var main=StreetMesh(family,TownBuildingKind.Cottage,design%3,simple);
            var art=new Form(simple);
            SideCourt(art,style,design,main.bounds);
            var wing=art.FinishBuilding("City / working court");
            try
            {
                result=new Mesh{name=$"{style} / homestead {design} {(simple?"district":"street")}",
                    hideFlags=HideFlags.DontSave};
                result.CombineMeshes(new[]{new CombineInstance{mesh=main},new CombineInstance{mesh=wing}},true,false);
                return homesteads[key]=result;
            }
            finally {CityViewStage.Free(wing);}
        }

        internal static Mesh HomesteadYard(string family,int design)
        {
            var style=StyleOf(family);
            var a=new Form(false);
            int layout=design%3;
            CottageYard(a,style,layout);
            SideCourt(a,style,design,StreetMesh(family,TownBuildingKind.Cottage,layout,false).bounds);
            return a.FinishBuilding("City / working court and threshold");
        }

        static void SideCourt(Form a,CultureStyle s,int design,Bounds box)
        {
            var local=ResidentialStyle.For(s);
            var p=local.Paint;
            int use=design%5,course=design/5;
            float span=.604f+.13f*local.Overhang+.046f*course;
            float x=box.min.x-span*.5f-.061f;
            float depth=Mathf.Min(2.26f,box.size.z*.82f);
            float z=box.center.z;
            float front=z-depth*.5f;
            float h=.823f+.076f*course;
            var roof=Shade(p.roof,course*12-14);
            a.Box(x+.056f,0,z,span+.187f,.064f,depth,p.baseStone);
            a.Box(x,.063f,z,span,.042f,depth-.059f,p.wall);
            if(use==0)
            {
                // Outdoor hearth, stone chimney and wood stacked on a sill.
                float centre=z+.177f*depth;
                a.Box(x,.1f,centre,span*.873f,.4f,depth*.446f,p.baseStone);
                a.Box(x,.5f,centre,span*.812f,.144f,depth*.398f,roof);
                a.Box(x,.638f,centre+.118f,span*.394f,h-.227f,.266f,p.beam);
                a.Box(x,h+.406f,centre+.118f,span*.532f,.115f,.334f,p.trim);
                a.Box(x,.184f,centre-depth*.227f,span*.542f,.229f,.066f,0x493c36);
                if(!a.simple)
                    for(int j=0;j<4;j++)a.Box(x,.103f+j*.092f,front+.174f,
                        span*(.873f-.039f*j),.087f,.248f,Shade(p.beam,j*12));
            }
            else if(use==1)
            {
                // Rainwater cistern and covered storage jars.
                a.Round(x,.105f,z+.131f*depth,span*.434f,span*.454f,.447f,1,p.baseStone);
                a.Round(x,.55f,z+.131f*depth,span*.456f,span*.478f,.102f,1,p.trim);
                a.Round(x,.645f,z+.131f*depth,span*.348f,span*.361f,.023f,1,0x588893);
                Vessel(a,x,.1f,front+.265f,span*.286f,.475f,p.beam);
                if(!a.simple)Vessel(a,x,.1f,front+.691f,span*.195f,.279f,p.trim);
            }
            else
            {
                // Open gallery for cloth, grain or handcraft. All posts
                // stand clear of the surveyed wall and the main threshold.
                float length=depth*(use==2?.897f:use==3?.628f:.763f);
                float mid=z+(use==2?0:.103f)*depth;
                for(int i=-1;i<=1;i+=2)
                for(int j=-1;j<=1;j+=2)
                    a.Box(x+i*span*.383f,.1f,mid+j*length*.427f,.065f,h,.067f,p.beam);
                a.Box(x,h+.072f,mid,span,.073f,length,p.beam);
                if(use!=4)
                {
                    if(TerracedDwelling(s) && !CampDwelling(s))
                        a.Box(x,h+.137f,mid,span+.087f,.152f,length+.103f,roof);
                    else Pitched(a,Dwelling(x,.104f,mid,span,length,h),span+.081f,length+.093f,
                        h+.12f,.264f*local.Pitch,.854f,roof,p.beam,true);
                }
                else
                    for(int j=0;j<local.Divisions;j++)
                        a.Box(x,h+.141f,mid+length*((j+.5f)/local.Divisions-.5f),
                            span+.071f,.066f,length*.671f/local.Divisions,p.trim);
                if(use==2)
                {
                    for(int j=-1;j<=1;j++)
                        a.Box(x-span*.317f,h*.396f,mid+j*.25f*length,.027f,h*.605f,
                            length*.236f,j==0?p.wall:p.trim);
                }
                else if(use==3)
                {
                    a.Box(x,.105f,mid,span*.682f,.552f,length*.782f,p.wall);
                    a.Box(x,.638f,mid,span*.734f,.103f,length*.802f,p.trim);
                    if(!a.simple)Vessel(a,x,.1f,front+.297f,.156f,.381f,p.beam);
                }
                else
                {
                    a.Box(x,.11f,mid,span*.663f,.242f,length*.762f,p.baseStone);
                    a.Box(x,.351f,mid,span*.703f,.087f,length*.785f,p.beam);
                    if(!a.simple)
                        for(int j=0;j<=course;j++)Vessel(a,x,.437f,
                            mid+length*(j/(course+1f)-.416f)*.623f,.083f,.163f,p.trim);
                }
            }
        }
    }
}
