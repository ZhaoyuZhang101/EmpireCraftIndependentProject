using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Kind=Orbis.Flat.CityBuildingKind;

namespace Orbis.Flat
{
    // Compound buildings keep their shared cultural shell. Dress the approved
    // loading pad, garden bed or roof ridge instead of copying the whole yard.
    // Coordinates are in the authored model, before lot scaling and reflection.
    internal static class CityBuildingDetails
    {
        internal enum Part { Lantern, Turret, Vent, Rack, Stores, Clay, Beds, Carving, Reeds }
        internal const int Designs=20;
        internal readonly struct Seat
        {
            internal readonly Part Type;
            internal readonly Vector3 Point;
            internal readonly float Width;
            internal Seat(Part type,float x,float y,float z,float width)
            {Type=type;Point=new Vector3(x,y,z);Width=width;}
        }

        // Only shared roof models take this path. Inspect each one once on the
        // main thread. A small upper envelope ignores empty air between wings
        // and narrow poles/chimneys. Never retain the source model or the city.
        sealed class Ridge
        {
            static readonly List<Vector3> vertices=new(3072);
            static readonly List<int> triangles=new(4608);
            const int N=13;
            static readonly float[] top=new float[N*N];
            internal readonly Vector3 Point;
            internal readonly float Width;

            internal Ridge(Mesh mesh)
            {
                if(!mesh.isReadable || mesh.subMeshCount==0)return;
                mesh.GetVertices(vertices);
                mesh.GetTriangles(triangles,0);
                var bounds=mesh.bounds;
                float dx=bounds.size.x/(N+1),dz=bounds.size.z/(N+1);
                if(dx<.01f||dz<.01f)return;
                float ox=bounds.min.x+dx,oz=bounds.min.z+dz;
                Array.Fill(top,float.NegativeInfinity);
                for(int t=0;t<triangles.Count;t+=3)
                {
                    var a=vertices[triangles[t]];
                    var b=vertices[triangles[t+1]];
                    var c=vertices[triangles[t+2]];
                    var u=b-a;var v=c-a;
                    float area=u.x*v.z-v.x*u.z;
                    if(Mathf.Abs(area)<1e-6f)continue;
                    int l=Mathf.Max(0,Mathf.CeilToInt((Mathf.Min(a.x,Mathf.Min(b.x,c.x))-ox)/dx));
                    int r=Mathf.Min(N-1,Mathf.FloorToInt((Mathf.Max(a.x,Mathf.Max(b.x,c.x))-ox)/dx));
                    int f=Mathf.Max(0,Mathf.CeilToInt((Mathf.Min(a.z,Mathf.Min(b.z,c.z))-oz)/dz));
                    int g=Mathf.Min(N-1,Mathf.FloorToInt((Mathf.Max(a.z,Mathf.Max(b.z,c.z))-oz)/dz));
                    for(int z=f;z<=g;z++)
                    for(int x=l;x<=r;x++)
                    {
                        float mx=ox+dx*x-a.x,mz=oz+dz*z-a.z;
                        float j=(mx*v.z-mz*v.x)/area,k=(u.x*mz-u.z*mx)/area;
                        if(j<-.0001f || k<-.0001f || j+k>1.0001f)continue;
                        int i=z*N+x;
                        top[i]=Mathf.Max(top[i],a.y+u.y*j+v.y*k);
                    }
                }
                vertices.Clear();triangles.Clear();
                float best=float.NegativeInfinity;
                float step=Mathf.Min(dx,dz);
                for(int z=1;z<N-1;z++)
                for(int x=1;x<N-1;x++)
                {
                    int i=z*N+x;
                    float y=top[i];
                    if(y<=bounds.min.y+.14f*bounds.size.y)continue;
                    float left=top[i-1],right=top[i+1],front=top[i-N],back=top[i+N];
                    float high=Mathf.Max(Mathf.Max(left,right),Mathf.Max(front,back));
                    float low=Mathf.Min(Mathf.Min(left,right),Mathf.Min(front,back));
                    if(high>y+.24f*step || !float.IsFinite(low))continue;
                    float slope=Mathf.Max((y-Mathf.Min(left,right))/dx,(y-Mathf.Min(front,back))/dz);
                    float score=y-step*(.9f*slope+.037f*(Mathf.Abs(6-x)+Mathf.Abs(6-z)));
                    if(score<=best)continue;
                    best=score;
                    Point=new Vector3(ox+x*dx,y,oz+z*dz);
                    Width=Mathf.Min(2.74f,step*Mathf.Clamp(2.85f-slope,1.25f,2.85f));
                }
            }
        }

        static readonly ConditionalWeakTable<Mesh,Ridge> ridges=new();
        internal static Seat Locate(CityBuilding b,Mesh model,int era,bool camp)
        {
            if(b.VillageWork==CountryTrade.None)
            {
                switch(b.Kind)
                {
                    case Kind.Hut when !camp:return default;
                    case Kind.Factory:case Kind.Warehouse:return default;
                    case Kind.Longhouse:return new(Part.Reeds,0,7.3f,0,4.14f);
                    case Kind.Store:return new(Part.Reeds,0,5.6f,0,.94f);
                    case Kind.Totem:return new(Part.Carving,0,5.64f,-.182f,2.28f);
                    case Kind.Pen:return new(Part.Reeds,5.9f,2.2f,4.3f,2.24f);
                    case Kind.Hearth:return new(Part.Clay,2.696f,0,0,1.114f);
                    case Kind.Kiln:return new(Part.Clay,2.293f,.9f,.392f,1.17f);
                    case Kind.PocketPark:return new(Part.Beds,3.703f,.056f,-6.72f,2.24f);
                    case Kind.Recreation:return new(Part.Beds,9.212f,.042f,-6.882f,1.21f);
                    case Kind.Eatery:return new(Part.Beds,-5.412f,.042f,2.689f,1.014f);
                    case Kind.PublicToilet:return new(Part.Beds,-3.579f,.042f,.837f,.774f);
                    case Kind.Barracks:return new(Part.Rack,11,.41f,-10.627f,3.72f);
                    case Kind.ArcheryRange:return new(Part.Rack,-2.771f,.41f,-8.91f,3.95f);
                    case Kind.StableFactory:return new(Part.Stores,12.41f,.41f,5.174f,3.442f);
                    case Kind.SiegeFoundry:return new(Part.Rack,10,.41f,-7.113f,4.168f);
                    case Kind.NavalDockyard:case Kind.FishingDock:
                        var (w,d)=CityFacility.Size(b.Kind);
                        // Stow between the driven pile at -.22d and the cross
                        // beam at -.36d. Narrow wharves have less usable deck.
                        float deck=(float)d-1;
                        return new(Part.Stores,-.34f*((float)w-1),1.27f,-.29f*deck,
                            Mathf.Min(((float)w-1)*.116f,.18f*deck-1.45f));
                    case Kind.Airbase:return new(Part.Stores,18.236f,.41f,9.41f,3.478f);
                    case Kind.FarmGranary:return new(Part.Stores,3.45f,.41f,-8.996f,3.389f);
                    case Kind.TradeMarket:return new(Part.Clay,7,1.8f,-5,2.633f);
                    case Kind.TimberYard:return new(Part.Stores,1,.41f,-7,3.652f);
                    case Kind.Quarry:return new(Part.Stores,-5.78f,.41f,-8,4.383f);
                    case Kind.GoldMine:case Kind.IronMine:return new(Part.Rack,8.312f,.41f,3.4f,3.71f);
                    case Kind.FishingBoat:return new(Part.Stores,-1.357f,.75f,.809f,1.442f);
                }
            }
            if(!ridges.TryGetValue(model,out var ridge))
                ridges.Add(model,ridge=new Ridge(model));
            var type=b.Kind switch
            {
                Kind.Hall or Kind.Palace or Kind.Academy or Kind.TownCentre=>Part.Lantern,
                Kind.Watchtower=>Part.Turret,
                Kind.Hut or Kind.House=>Part.Reeds,
                _=>era>=4?Part.Vent:Part.Reeds
            };
            return new(type,ridge.Point.x,ridge.Point.y,ridge.Point.z,ridge.Width);
        }

        const int Timber=0x654635,Oak=0xa46f43,Bronze=0xb58145,Ink=0x33474d,Iron=0x4b5155,
            Canvas=0xf2dfb6,Reed=0xb3945a,Shade=0x493529,Clay=0xaf5539,Stone=0xbfae98;
        internal static CityStreetCraft Prepare(Part part,int version,bool modern)
        {
            var p=new CityStreetCraft();
            int profile=version%5,rhythm=version/5;
            int frame=modern?Iron:Timber;
            int accent=profile switch {0=>Clay,1=>0x557361,2=>0x4c6277,3=>0xb68038,_=>0x784337};
            float height=.254f+.06f*profile;
            switch(part)
            {
                case Part.Lantern:case Part.Turret:case Part.Vent:case Part.Reeds:
                {
                    // A narrow saddle extends into the pitch. The stem carries
                    // the projecting cap and its sides stop above the roof.
                    bool woven=part==Part.Reeds,tower=part is Part.Lantern or Part.Turret;
                    int cover=woven?Reed:part==Part.Vent?0x889496:Ink;
                    int core=woven?Oak:tower?0x825539:Iron;
                    float h=tower?height+.209f:woven?height*.46f:height;
                    float radius=tower?.288f:.399f;
                    p.Box(0,-.23f,0,radius*1.51f,.327f,.292f,frame,radius*1.86f,.457f);
                    p.Box(0,.093f,0,radius*2,.051f,.50f,cover);
                    p.Box(0,.14f,0,radius*1.79f,h,.379f,core);
                    for(int s=-1;s<=1;s+=2)
                    {
                        int count=2+rhythm;
                        float spacing=radius*1.585f/count;
                        for(int i=0;i<count;i++)
                        {
                            float x=(i-(count-1)*.5f)*spacing;
                            p.Box(x,.166f,s*.195f,spacing*.793f,h*.747f,.025f,
                                part==Part.Lantern?CityStreetCraft.Light|0xffc66e:Shade);
                            if(rhythm>=2)p.Box(x,.148f+h*.489f,s*.219f,spacing*.838f,.018f,.03f,frame);
                        }
                    }
                    p.Box(0,.135f+h,0,.991f,.056f,.612f,frame);
                    p.Box(0,.189f+h,0,.978f,.092f+.042f*rhythm,.60f,cover,
                        rhythm%2==0?.223f:.742f,.052f);
                    if(tower)
                    {
                        p.Drum(0,h+.27f+.042f*rhythm,0,.096f,.118f,.067f,accent,6);
                        p.Drum(0,h+.387f+.042f*rhythm,0,.084f,.147f,0,Bronze,6);
                    }
                    break;
                }
                case Part.Rack:
                {
                    for(int s=-1;s<=1;s+=2)
                    {
                        p.Box(s*.411f,0,0,.091f,.071f,.563f,frame);
                        p.Box(s*.411f,.066f,0,.051f,.752f,.052f,frame);
                    }
                    p.Box(0,.313f,0,.889f,.058f,.067f,Oak);
                    p.Box(0,.813f,0,.976f,.117f,.654f,accent,.961f,.043f);
                    int pieces=4+rhythm;
                    for(int i=0;i<pieces;i++)
                    {
                        float x=.67f*(i/(float)(pieces-1)-.5f);
                        float h=.526f+.047f*((i+profile)%5);
                        p.Beam(new Vector3(x,.018f,-.148f),new Vector3(x,h,.014f),.036f,.032f,Oak);
                        p.Drum(x,h,.014f,.05f,.077f,.008f,Iron,5);
                    }
                    break;
                }
                case Part.Stores:
                {
                    // Different piles of tied bales on a pallet.
                    int columns=2+rhythm;
                    float pitch=.923f/columns;
                    p.Box(0,0,0,.997f,.049f,.611f,frame);
                    for(int i=0;i<columns;i++)
                    {
                        int levels=1+(profile+i)%3;
                        float h=.133f+.014f*profile;
                        for(int j=0;j<levels;j++)
                        {
                            float x=(i-(columns-1)*.5f)*pitch;
                            p.Box(x,.047f+j*h,0,pitch*.924f,h-.003f,.512f,(i+j)%2==0?Oak:Reed);
                            for(int k=-1;k<=1;k+=2)
                                p.Box(x+k*pitch*.276f,.046f+j*h,0,.026f,h+.004f,.521f,frame);
                        }
                    }
                    break;
                }
                case Part.Beds:
                {
                    p.Box(0,0,0,.934f,.167f,.457f,Clay,.996f,.517f);
                    p.Box(0,.154f,0,.996f,.047f,.529f,Stone);
                    p.Box(0,.20f,0,.944f,.024f,.461f,Shade);
                    int count=2+rhythm;
                    for(int j=0;j<count;j++)
                    {
                        float x=(j-(count-1)*.5f)*.913f/count;
                        float h=.18f+.049f*((j+profile)%5);
                        p.Drum(x,.219f,0,.068f,h,.435f/count,CityStreetCraft.Leaves|0x51783c,6);
                        p.Drum(x,h+.212f,0,.429f/count,h*.49f,.035f,CityStreetCraft.Leaves|0x82a844,6);
                        p.Drum(x,h*1.49f+.203f,0,.071f,.082f,.056f,j%2==0?0xf0b94d:0xf2d4a1,6);
                    }
                    break;
                }
                case Part.Clay:
                {
                    int count=2+rhythm;
                    for(int i=0;i<count;i++)
                    {
                        float x=(i-(count-1)*.5f)*.936f/count;
                        float r=.442f/count,h=(.121f+.042f*((i+profile)%5))*2/count;
                        p.Drum(x,0,0,r*.567f,h,r,Clay,8);
                        p.Drum(x,h,0,r,h*.47f,r*.421f,Oak,8);
                        p.Drum(x,h*1.47f,0,r*.477f,.049f,r*.554f,Canvas,8);
                        p.Drum(x,h*1.47f+.048f,0,r*.411f,.004f,r*.409f,Shade,8);
                    }
                    break;
                }
                case Part.Carving:
                {
                    for(int side=-1;side<=1;side+=2)
                    for(int i=0;i<=rhythm+1;i++)
                    {
                        float x=side*(.432f-i*.085f);
                        float length=.126f+height*(1-i*.161f);
                        p.Box(x,-length,-.013f,.026f,length,.063f,i%2==0?Clay:Reed,.077f,.066f);
                        p.Box(x,-length*.48f,-.047f,.037f,.044f,.014f,Canvas);
                    }
                    break;
                }
            }
            return p;
        }
    }

    internal sealed partial class LivingCitySurface
    {
        void DrawLotDetails(CityBuilding b,Mesh exterior,Vector3 origin,Quaternion turn,Vector3 stretch)
        {
            if(IsSiteWork(b) || StreetHouse(b) || IsSkyline(b))return;
            var seat=CityBuildingDetails.Locate(b,exterior,plan.Era,
                b.Kind==Kind.Hut && TownArchitecture.CampWallStyle(family) && !TownArchitecture.LodgeStyle(family));
            if(seat.Width<=0)return;
            var point=origin+turn*Vector3.Scale(seat.Point,stretch);
            stretch.x=Mathf.Abs(stretch.x);
            stretch*=seat.Width;
            if(!frame.Visible(point,Mathf.Max(Mathf.Max(stretch.x,stretch.y),stretch.z)*1.5f))return;
            bool iron=BuildingEra(b)>=4;
            int design=(int)(RoomKey(b)%CityBuildingDetails.Designs);
            var bank=(districtOwner??this).activeArt??activeArt;
            var key=(seat.Type,design,iron);
            if(!bank.Details.TryGetValue(key,out var part) || !part)
            {
                var draft=CityBuildingDetails.Prepare(seat.Type,design,iron);
                bank.Details[key]=part=draft.Finish($"City / {seat.Type} {design}");
            }
            PlaceStructure(part,point,turn,stretch);
        }
    }
}
