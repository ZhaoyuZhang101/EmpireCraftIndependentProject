using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityModernModels
    {
        // Each shell fits a 12 x 10 m yard. LivingCitySurface places the
        // foundation and work deck with the actual surveyed lot transform.
        // Nine sections are shared by every lot, including demolition.
        static readonly Dictionary<(int levels,int section,int style,bool detail),Mesh> workShells=new();
        static readonly Mesh[] roadBeds=new Mesh[4];
        internal static int WorkLevels(CityBuildingKind kind,int storeys)
        {
            int count=storeys>0?storeys:kind switch {
                CityBuildingKind.Highrise=>14, CityBuildingKind.Midrise or CityBuildingKind.Slab=>5,
                CityBuildingKind.Rowhouse or CityBuildingKind.Villa or CityBuildingKind.Palace=>2,
                _=>1
            };
            return Mathf.Clamp(count,1,48);
        }

        static int FloorCount(int levels,int section)=>section<3?0:
            Mathf.Clamp(Mathf.CeilToInt(levels*(section-2)/6f),1,levels);

        // Floor elevations are also the collision-free work positions.
        // The front scaffold stays inboard of the parcel, outside the wall.
        internal static float SiteDeck(int levels,int section)
        {
            int count=FloorCount(levels,section);
            return .21f+3.12f*Mathf.Max(0,count-1);
        }

        internal static Mesh WorkShell(CityBuildingKind kind,int levels,int section,bool modern,bool detail)
        {
            bool workshop=kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse or CityBuildingKind.Workshop;
            int style=modern && (levels>=4 || workshop)?2:modern?1:0;
            var key=(levels,section,style,detail);
            if(workShells.TryGetValue(key,out var mesh) && mesh)return mesh;
            var b=new Builder();
            Color32 wall=style==2?Concrete:style==1?C(0xb67a54):C(0xcbab79);
            Color32 frame=style==2?Steel:YardTimber;
            Color32 edge=style==2?C(0xd5963b):CutWood;
            Color32 fill=style==2?C(0x73807d):YardClay;
            int count=FloorCount(levels,section);
            float deck=SiteDeck(levels,section);
            b.Box(0,0,0,12,.16f,10,Stone,section<3?YardClay:Stone);
            // The plinth is a real selectable slab, even before the first posts.
            b.Box(0,.16f,.36f,9.74f,.19f,7.02f,Stone,Concrete);
            float top=.35f;
            for(int floor=0;floor<count;floor++)
            {
                float at=.35f+3.12f*floor;
                bool open=floor==count-1 && section<8;
                bool infill=!open && (section>=7 || floor<count-2);
                float rise=open && section==3?1.72f:2.92f;
                if(infill)
                {
                    b.Box(0,at,.36f,9.11f,rise,6.38f,wall,Concrete);
                    if(detail || floor==count-1)
                    {
                        for(int side=-1;side<=1;side+=2)
                        for(int col=-2;col<=2;col++)
                        {
                            bool entrance=floor==0 && col==0 && side<0;
                            b.Box(col*1.76f,at+(entrance?0:.85f),.36f+side*3.203f,
                                entrance?1.47f:1.17f,entrance?2.28f:1.38f,.06f,entrance?Door:Glass,Steel);
                        }
                    }
                }
                else
                {
                    for(int i=-2;i<=2;i++)
                    for(int side=-1;side<=1;side+=2)
                        b.Box(i*2.20f,at,.36f+side*3.04f,.21f,rise,.21f,frame,edge);
                    if(section>=4)b.Box(-3.08f,at,.36f,2.49f,rise,3.03f,wall,Concrete);
                    if(section>=5)b.Box(1.31f,at,3.39f,6.21f,rise*.52f,.24f,wall,Concrete);
                }
                top=at+rise;
                if(!open || section>=5)
                {
                    b.Box(0,top,.36f,9.57f,.20f,6.89f,frame,Concrete);
                    top+=.20f;
                }
                else for(int i=-2;i<=2;i++)b.Box(i*2.20f,top,.36f,.21f,.16f,6.61f,frame,edge);
            }
            if(section==9)
            {
                if(style<2 && levels<4)
                {
                    b.RoofLine=top;
                    b.Gable(0,top,.36f,9.51f,6.64f,1.83f,true,style==0?Slate:Tile,wall,.23f);
                    b.RoofLine=float.PositiveInfinity;
                }
                else b.Box(-2.45f,top,.15f,3.11f,1.38f,3.55f,fill,RoofFlat);
            }
            // A planked landing and raised guard rail provide a real
            // alternative to a bench on the pavement in a dense block.
            float rail=deck+1.06f;
            b.Box(0,deck-.055f,-4.05f,10.42f,.055f,1.73f,frame,CutWood);
            for(int i=-2;i<=2;i++)
            {
                float x=2.48f*i;
                b.Box(x,.16f,-4.80f,.122f,rail-.08f,.122f,frame,edge);
                if(section==2)b.Box(x*.9f,.35f,3.40f,.15f,1.11f,.15f,frame,edge);
            }
            b.Box(0,rail,-4.80f,10.04f,.105f,.09f,edge,CutWood);
            if(detail)
            {
                b.Box(0,deck+.49f,-4.8f,10.04f,.08f,.08f,frame,edge);
                for(int k=1;k<count;k++)
                {
                    float y=.21f+(k-1)*3.12f;
                    b.Box(0,y,-4.80f,10.04f,.11f,.13f,frame,edge);
                    for(int i=-2;i<2;i++)
                    {
                        float left=i*2.48f, right=left+2.48f;
                        if((i&1)!=0)(left,right)=(right,left);
                        var a=new Vector3(left,y,-4.875f);
                        var c=new Vector3(right,y+3.12f,-4.875f);
                        b.Face(a,a+Vector3.up*.13f,c+Vector3.up*.13f,c,Vector3.back,edge);
                    }
                }
                // On-site stacks shrink as the roof closes.
                for(int i=0;i<10-section;i++)
                    b.Box(5.37f,.16f+i*.123f,1.87f,.66f,.107f,3.04f,frame,CutWood);
                for(int i=0;i<3;i++)
                    b.Box(-5.31f,.16f+i*.19f,-.3f,.74f,.177f,1.33f,wall,Stone);
                for(int i=0;i<3;i++)
                    b.Box(3.71f,deck+.11f*i,-3.95f,1.32f,.102f,.5f,frame,CutWood);
            }
            return workShells[key]=b.Build("Building site "+section+" / "+levels);
        }

        internal static Mesh RoadBed(int stage)
        {
            if(roadBeds[stage])return roadBeds[stage];
            var b=new Builder();
            // These are unmarked construction lifts. The transport plan
            // owns all working kerbs, turn arrows, stops and lane paint.
            if(stage==3)
            {
                // A narrow temporary truss instead of soil across a channel.
                b.Box(0,0,0,1,.006f,.55f,Iron,CutWood);
                for(int side=-1;side<=1;side+=2)
                    b.Box(0,.006f,side*.276f,1,.006f,.036f,Steel,Iron);
            }
            else b.Box(0,0,0,1,.008f,1,Stone,stage==0?C(0x947452):stage==1?C(0xb89f7d):C(0x78736a));
            return roadBeds[stage]=b.Build("Road grade "+stage);
        }
    }
}
