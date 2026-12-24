using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    // Dimensions of the freestanding twelve-sided bin in RuralWork. The
    // approach stair and the roof overhang are not usable workplace area.
    internal static class GrainBin
    {
        internal const float Eave=1.96f, Radius=Eave*.78f, Dado=.649f, Step=.325f;
        internal const float SieveX=-.526f,SieveZ=.563f, DeskX=.486f,DeskZ=.641f;
        internal static Vector3 Corner(int corner,bool stilt=false)
        {
            if(stilt)
            {
                // The raised store has an octagonal outer wall. Split only
                // the two south edges at the jambs of its narrow entrance.
                if(corner==1 || corner==2)
                    return new Vector3(corner==1?-.39f:.39f,0,-1.6f+.39f*(Mathf.Sqrt(2)-1));
                int k=corner/3;
                float t=(2*k-1)*Mathf.PI*.25f;
                var left=new Vector3(Mathf.Sin(t),0,-Mathf.Cos(t))*1.6f;
                var axis=new Vector3(Mathf.Sin(t+Mathf.PI*.25f),0,-Mathf.Cos(t+Mathf.PI*.25f))*1.6f;
                return Vector3.Lerp(left,axis,(corner%3)*.5f);
            }
            float a=(corner-1.5f)*(Mathf.PI/6);
            return new Vector3(Mathf.Sin(a)*Radius,0,-Mathf.Cos(a)*Radius);
        }
    }

    internal sealed partial class CityInteriorArt
    {
        // Each corner belongs to just one arc. Dividing at the diagonals lets
        // either adjacent quarter sink without cutting away a rear window.
        void BinPanels(CityStreetCraft wall,int arc,float h,bool crown)
        {
            int board=modern?0x9ea7aa:era==0?0xb1834b:0xc3935b;
            int band=modern?Rail:Walnut;
            for(int k=0;k<3;k++)
            {
                var a=GrainBin.Corner(arc*3+k,sides==8);
                var b=GrainBin.Corner(arc*3+k+1,sides==8);
                bool door=arc==0 && k==1;
                var normal=(a+b).normalized*.026f;
                void Slat(float low,float high,int colour)
                {
                    var bottom=Vector3.up*low;
                    var top=Vector3.up*high;
                    wall.Face(a+normal+bottom,a+normal+top,b+normal+top,b+normal+bottom,colour);
                    wall.Face(a-normal+bottom,b-normal+bottom,b-normal+top,a-normal+top,colour);
                    wall.Face(a-normal+top,b-normal+top,b+normal+top,a+normal+top,band);
                }
                wall.Box(a.x,0,a.z,.078f,h,.078f,band);
                var cap=Vector3.up*(h-.044f);
                wall.Beam(a+cap,b+cap,.097f,.099f,band);
                if(door)
                {
                    if(crown)Slat(.996f,h-.048f,board);
                    continue;
                }
                if(!crown || k!=1)Slat(0,h-.044f,board);
                else
                {
                    Slat(0,.329f,board);
                    Slat(.894f,h-.044f,board);
                    for(int j=0;j<5;j++)
                    {
                        var p=Vector3.up*(.374f+j*.112f);
                        wall.Beam(a+p,b+p,.046f,.085f,modern?Steel:Oak);
                    }
                }
                if(!crown)wall.Beam(a+Vector3.up*.061f,b+Vector3.up*.061f,.104f,.108f,band);
            }
        }

        internal Mesh BinShell(int arc,float height)
        {
            var shell=new CityStreetCraft();
            BinPanels(shell,arc,height-GrainBin.Dado,true);
            return shell.Finish("City / ventilated grain bin · "+arc);
        }

        internal Mesh BinRoom(float rise)
        {
            int frame=modern?Rail:Walnut;
            if(sides==8)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    for(int j=-1;j<=1;j+=2)
                    {
                        Box(i*1.1f,-rise,j*1.1f,.25f,rise-.14f,.25f,Oak);
                        m.Drum(i*1.1f,-.44f,j*1.1f,.242f,.101f,.294f,Walnut,8);
                    }
                    Bar(i*.31f,-rise,-1.973f,i*.31f,.046f,-1.496f,.088f,Oak);
                    Bar(i*1.086f,-rise+.16f,-1.102f,i*1.086f,-.195f,1.102f,.117f,Walnut);
                }
                Box(0,-.212f,0,3.2f,.204f,3.2f,Oak);
                for(int j=1;j<=6;j++)Box(0,-rise+(rise-.085f)*j/6,-1.973f+j*.079f,.687f,.067f,.109f,Pine);
            }
            else if(modern)m.Drum(0,-rise,0,GrainBin.Eave*.91f,rise-.011f,GrainBin.Eave*.91f,0x978b80,12);
            else
            {
                for(int side=-1;side<=1;side+=2)
                for(int k=-1;k<=1;k++)
                {
                    float x=side*GrainBin.Eave*.5f,z=k*GrainBin.Eave*.53f;
                    Box(x,-rise,z,.24f,rise,.24f,Oak);
                    m.Drum(x,-rise*.35f,z,.306f,.113f,.281f,0x8c7968,8);
                }
                Box(0,-.211f,0,GrainBin.Eave*1.69f,.21f,GrainBin.Eave*1.74f,Oak);
                float edge=-GrainBin.Eave*.782f;
                for(int i=0;i<5;i++)
                    Box(0,-rise,edge-.91f+i*.19f,.98f,rise*(i+1)/5,.21f,i%2==0?Oak:Pine);
                for(int s=-1;s<=1;s+=2)
                    Bar(s*.52f,-rise*.81f,edge-.94f,s*.52f,.02f,edge-.1f,.085f,Walnut);
            }
            float radius=sides==8?1.6f:GrainBin.Radius;
            m.Drum(0,-.077f,0,radius,.08f,radius,modern?0xb4b2a8:0xaa8156,sides==8?8:12);
            for(int k=-6;k<=6;k++)
            {
                float z=k*.202f;
                float w=2*Mathf.Sqrt(2.073f-z*z);
                Box(0,.002f,z,w,.009f,.197f,k%2==0?floorA:floorB);
            }
            for(int i=0;i<4;i++)BinPanels(m,i,GrainBin.Dado,false);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*1.174f;
                for(int j=0;j<3;j++)Box(x,.083f+j*.412f,0,.391f,.038f,.834f,modern?Steel:Pine);
                for(int t=-1;t<=1;t+=2)
                    Post(x,t*.392f,.946f,frame,.056f);
            }
            const float sx=GrainBin.SieveX,sz=GrainBin.SieveZ;
            for(int s=-1;s<=1;s+=2)
            {
                Post(sx+s*.373f,sz-.21f,.842f,frame,.051f);
                Post(sx+s*.373f,sz+.21f,.842f,frame,.051f);
                Box(sx,.799f,sz+s*.155f,.834f,.043f,.067f,frame);
            }
            m.Box(sx,.435f,sz,.162f,.36f,.109f,modern?Steel:Oak,.683f,.391f);
            m.Drum(sx,.014f,sz,.201f,.106f,.201f,Oak);
            m.Rim(sx,.128f,sz,.21f,.023f,.066f,Pine);
            const float dx=GrainBin.DeskX,dz=GrainBin.DeskZ;
            Table(dx,dz,.833f,.512f);
            Stool(dx,.024f,1);
            Box(dx,.771f,dz,.482f,.023f,.274f,Cream);
            for(int i=0;i<5;i++)Box(dx-.156f+i*.078f,.795f,dz,.027f,.009f,.18f,Walnut);
            m.Drum(dx+.314f,.77f,dz+.092f,.063f,.097f,.066f,Teal);
            Bar(dx+.314f,.867f,dz+.092f,dx+.366f,1.073f,dz+.127f,.019f,Oak);
            return m.Finish("City / village grain bin");
        }
    }

    internal sealed partial class LivingCitySurface
    {
        bool roundBin,stiltBin;
        Vector3 binOrigin;
        float binDoor,binHeight;

        void BuildGrainBin(CityBuilding b)
        {
            var exterior=Model(b,0).bounds;
            roomRotation=Alignment(b.Axis);
            lotSize=new Vector3((float)b.Width,3.2f,(float)b.Depth);
            RoomScale=new Vector3(lotSize.x/exterior.size.x,1,lotSize.z/exterior.size.z);
            float vertical=Mathf.Min(RoomScale.x,RoomScale.z);
            int era=roomEra;
            float rise=(stiltBin?1.8f:era>=4?.28f:.97f)*vertical;
            binHeight=Mathf.Max(2.04f,(stiltBin?1.7f:era>=4?4.18f:2.32f)*vertical);
            binOrigin=new Vector3(-exterior.center.x*RoomScale.x,rise,
                ((stiltBin?0:GrainBin.Step)-exterior.center.z)*RoomScale.z);
            binDoor=interiorShift.Open?1:0;
            var art=new CityInteriorArt(interiorUse,era,interiorStyle,interiorKey,1,1,polygon:stiltBin?8:12);
            roomMesh=art.BinRoom(rise);
            for(int arc=0;arc<4;arc++)upperWalls[arc]=art.BinShell(arc,binHeight);
        }

        Chore BinTask(int slot)
        {
            if(slot>0)return new(GrainBin.DeskX,.024f,0,LabourCycle.SitWrite,"核对粮册");
            bool sift=interiorShift.Producing && interiorShift.Used>interiorShift.Made && BatchProgress<.782f;
            return new(GrainBin.SieveX,GrainBin.SieveZ-.594f/RoomScale.z,0,
                sift?LabourCycle.Sort:LabourCycle.Inspect,sift?"筛粮除糠":"验看筛网");
        }

        void DrawBinDoors(bool open,bool lamp)
        {
            binDoor=Mathf.MoveTowards(binDoor,open?1:0,streetDelta>0?streetDelta*2.4f:1);
            var leaf=new Vector3(.532f,1,.753f);
            for(int i=0;i<2;i++)
                Put(Piece.DoorLeaf,GrainBin.Corner(i+1,stiltBin)+Vector3.up*.022f,
                    Quaternion.Euler(0,i==0?binDoor*73:180-binDoor*73,0),leaf);
            Lamp(0,lamp,0,1.827f,.271f,2.79f);
        }

        void DrawBinGoods(bool active,float seconds)
        {
            for(int i=0;i<4;i++)
            {
                float y=.122f+i/2*.412f, z=(i%2-.5f)*.341f;
                Inbound(Piece.Bag,-1.174f,y,z,.696f);
                Outbound(Piece.Bag,1.174f,y,z,.696f);
            }
            const float x=GrainBin.SieveX,z0=GrainBin.SieveZ;
            bool moving=active && OnTask(0,LabourCycle.Sort);
            float shift=moving?.067f*Mathf.Sin(2*Mathf.PI*seconds/LabourPose.Period(LabourCycle.Sort)):0;
            var at=new Vector3(x+shift,.844f,z0);
            Put(Piece.GrainSieve,at,Quaternion.identity,new Vector3(.626f,.762f,.681f));
            if(interiorShift.Used<=interiorShift.Made)return;
            float clean=Ease(.238f,.788f,BatchProgress);
            if(clean<.999f)Put(Piece.SiftedGrain,at+Vector3.up*.049f,Quaternion.identity,
                new Vector3(.621f,1-clean,.684f));
            if(moving)Put(Piece.Grain,x,.209f+.017f*Mathf.Sin(seconds*21),z0,.402f);
            if(clean>.001f)Put(Piece.SiftedGrain,new Vector3(x,.122f,z0),Quaternion.identity,
                new Vector3(.381f,clean,.442f));
        }
    }
}
