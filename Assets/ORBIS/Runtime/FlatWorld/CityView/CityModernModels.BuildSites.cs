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

        internal static bool QuayWorks(CityBuildingKind kind)=>
            kind is CityBuildingKind.FishingDock or CityBuildingKind.NavalDockyard;
        internal static bool MineralWorks(CityBuildingKind kind)=>
            kind is CityBuildingKind.Quarry or CityBuildingKind.GoldMine or CityBuildingKind.IronMine;
        internal static float SiteDeck(CityBuildingKind kind,int levels,int section)=>
            QuayWorks(kind) ? 2.2f : MineralWorks(kind) ? .21f : SiteDeck(levels,section);

        internal static Mesh WorkShell(CityBuildingKind kind,int levels,int section,bool modern,bool detail)
        {
            bool workshop=kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse or CityBuildingKind.Workshop;
            bool special=QuayWorks(kind) || MineralWorks(kind);
            int style=special?(int)kind:modern && (levels>=4 || workshop)?2:modern?1:0;
            if(special)levels=1;
            var key=(levels,section,style,detail);
            if(workShells.TryGetValue(key,out var mesh) && mesh)return mesh;
            var b=new Builder();
            if(special)
            {
                if(QuayWorks(kind))BuildQuay(b,section,kind==CityBuildingKind.NavalDockyard,detail);
                else BuildExtraction(b,kind,section,detail);
                return workShells[key]=b.Build(kind+" works "+section);
            }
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

        // The berth direction is -Z. Keep a dry loading platform on the
        // bank while paired rows of piles and planks extend over the water.
        static void BuildQuay(Builder b,int section,bool naval,bool detail)
        {
            const float deck=2.2f;
            b.Box(0,deck-.32f,3.60f,12,.32f,2.80f,YardTimber,CutWood);
            for(int j=-2;j<=2;j++)
            {
                float x=j*2.76f;
                b.Box(x,0,4.71f,.35f,deck+1.1f,.35f,YardTimber,CutWood);
                b.Box(x,0,2.48f,.35f,deck,.35f,YardTimber,CutWood);
            }
            b.Box(0,deck+.97f,4.71f,11.33f,.13f,.11f,CutWood,Chalk);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*4.10f;
                for(int j=0;j<5;j++)
                {
                    float z=1.49f-j*1.56f;
                    bool driven=section>=j+2;
                    for(int s=-1;s<=1;s+=2)
                        b.Box(x+s*.71f,0,z,.38f,driven?deck+.18f:.71f,.50f,YardTimber,CutWood);
                    if(!driven)continue;
                    b.Box(x,deck-.47f,z,2.15f,.25f,.35f,YardTimber,CutWood);
                    if(section<j+3)continue;
                    float length=j==4?.96f:1.56f;
                    float start=2.20f-j*1.56f;
                    b.Box(x,deck-.22f,start-length*.5f,2.25f,.22f,length,YardTimber,CutWood);
                    if(detail)
                        for(int p=1;p<5;p++)
                            b.Box(x,deck,start-length*p/5f,2.25f,.014f,.025f,YardTimber,YardTimber);
                }
            }
            for(int i=0;i<10-section;i++)
                b.Box(3.93f,deck+i*.105f,3.96f,1.10f,.1f,.57f,CutWood,YardTimber);
            if(section<5)return;
            float rise=section==5?1.4f:2.9f;
            for(int i=-1;i<=1;i+=2)
            {
                b.Box(-1.67f+2.14f*i,deck,2.52f,.18f,rise,.19f,YardTimber,CutWood);
                b.Box(-1.67f+2.14f*i,deck,3.42f,.18f,rise,.19f,YardTimber,CutWood);
            }
            if(section>=6)b.Box(-1.67f,deck+rise,2.97f,4.61f,.17f,1.28f,YardTimber,CutWood);
            if(section>=7)
            {
                b.Box(-1.67f,deck,2.97f,4.24f,rise,.84f,YardClay,YardTimber);
                b.Panel(-1.81f,deck,3.39f,.93f,2.21f,false,Door);
                b.Gable(-1.67f,deck+rise+.17f,2.97f,4.46f,1.24f,1.10f,true,Slate,CutWood,.14f);
            }
            if(section>=8)
            {
                float h=naval?8.7f:4.7f;
                for(int i=-1;i<=1;i+=2)b.Box(4.1f+i*.57f,deck,-.63f,.3f,h,.37f,YardTimber,CutWood);
                if(section==9)
                {
                    b.Box(2.77f,deck+h,-.63f,4.59f,.42f,.44f,CutWood,Chalk);
                    b.Box(.77f,deck+.78f,-.63f,.12f,h-.78f,.12f,Iron,Iron);
                    b.Box(.77f,deck+.57f,-.63f,.64f,.26f,.27f,Iron,Steel);
                }
            }
        }

        // Stepped stone faces remain exposed. Ore workings instead cut
        // a portal, lay rails and assemble the headframe and mine cart.
        static void BuildExtraction(Builder b,CityBuildingKind kind,int section,bool detail)
        {
            bool stone=kind==CityBuildingKind.Quarry;
            var ore=stone?Stone:kind==CityBuildingKind.GoldMine?C(0xd5a748):C(0x94624f);
            b.Box(0,0,0,12,.16f,10,Stone,YardClay);
            b.Box(0,.16f,-4.05f,10.42f,.05f,1.73f,YardTimber,CutWood);
            for(int i=-2;i<=2;i++)
                b.Box(2.48f*i,.16f,-4.8f,.122f,1.16f,.122f,YardTimber,CutWood);
            b.Box(0,1.27f,-4.8f,10.04f,.105f,.09f,CutWood,Chalk);
            b.Box(-1.57f,.16f,1.18f,7.1f,.42f,6.49f,Slate,Stone);
            if(section>=2)b.Box(-1.67f,.58f,1.52f,6.61f,stone?.84f:1.8f,5.77f,Stone,Concrete);
            if(section>=3)b.Box(-2.11f,stone?1.42f:2.38f,1.91f,5.51f,stone?1.04f:1.76f,4.51f,Slate,Stone);
            if(section>=4)
            {
                if(stone)b.Box(-2.65f,2.46f,2.31f,4.32f,.83f,3.48f,Stone,Concrete);
                else
                {
                    b.Box(-1.95f,.58f,-.85f,3.37f,3.05f,1.03f,Slate,Stone);
                    b.Panel(-1.95f,.58f,-1.365f,2.19f,2.61f,true,Door);
                    for(int side=-1;side<=1;side+=2)
                        b.Box(-1.95f+side*1.23f,.58f,-1.53f,.27f,2.74f,.29f,YardTimber,CutWood);
                    b.Box(-1.95f,3.31f,-1.53f,2.92f,.28f,.30f,CutWood,Chalk);
                }
            }
            if(section>=5)
            {
                b.Box(-1.95f,.16f,-2.57f,1.66f,.05f,1.02f,Stone,Stone);
                for(int side=-1;side<=1;side+=2)
                    b.Box(-1.95f+side*.58f,.21f,-2.57f,.12f,.12f,1.02f,Iron,Steel);
                b.Box(3.10f,.16f,.88f,3.64f,.32f,2.85f,Stone,Concrete);
            }
            if(section>=6)
            {
                float height=section==6?3.95f:stone?6f:8f;
                for(int side=-1;side<=1;side+=2)
                    b.Box(3.10f+side*.82f,.48f,.94f,.37f,height,.52f,YardTimber,CutWood);
                if(section>=7)b.Box(1.68f,height+.48f,.94f,5.78f,.48f,.65f,CutWood,Chalk);
                if(section>=8)
                {
                    b.Box(-.83f,height-.90f,.94f,.14f,1.38f,.14f,Iron,Iron);
                    b.Box(-1.95f,.33f,-2.61f,1.68f,.72f,.85f,YardTimber,CutWood);
                }
                if(section==9)b.Cone(-1.95f,1.05f,-2.61f,.47f,.49f,6,ore);
            }
            if(detail)for(int i=0;i<10-section;i++)
                b.Box(4.67f,.16f+.13f*i,-1.90f,.73f,.12f,2.11f,YardTimber,CutWood);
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
