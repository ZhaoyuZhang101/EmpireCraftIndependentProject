using UnityEngine;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        void DrawShopfront(CityBuilding b,Vector3 pos,Quaternion rotation,float width,float depth,float height,
            Mesh mesh,Vector3 anchor,Vector3 scale)
        {
            if (b.Landmark!=CityLandmarkKind.None || IsSiteWork(b) || width<3.4f || depth<3.3f || height<2.2f)return;
            bool kiln=b.Kind is CityBuildingKind.Kiln or CityBuildingKind.Workshop;
            bool dwelling=StreetHouse(b);
            if(!dwelling && !kiln)return;
            var owner=districtOwner??this;
            int minute=owner.solarMinute;
            uint k=RoomKey(b);
            int dye=(int)(k>>9)%4;
            var wind=owner.squareWind;
            float t=owner.streetTime,phase=(k&255)*.086f;
            var baseFrame=Matrix4x4.TRS(anchor,rotation,scale);
            if(dwelling && CityStreetHouses.TryFittings(mesh,out var rig))
            {
                if(rig.ShadeWidth>0)
                {
                    float fraction=owner.StallOpening(k)*owner.plaza.Canopy;
                    var at=baseFrame.MultiplyPoint3x4(rig.Shade);
                    if(frame.Visible(at,rig.ShadeWidth*.68f))
                    {
                        var rail=baseFrame*Matrix4x4.TRS(rig.Shade,Quaternion.Euler(0,180,0),
                            new Vector3(rig.ShadeWidth/2.664f,1,1));
                        float span=.096f+.864f*fraction;
                        var stretch=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(24.13f,0,0),
                            new Vector3(1,1,1.096f*span));
                        Enqueue(PlazaModel(PlazaPart.Canvas,2,dye),rail*stretch);
                        float flutter=Vector3.Dot(wind,rotation*Vector3.forward)*Mathf.Sin(t*2.6f+phase)*8;
                        var lip=Matrix4x4.TRS(new Vector3(0,-span*.448f,span),Quaternion.Euler(flutter,0,0),Vector3.one);
                        Enqueue(PlazaModel(PlazaPart.Valance,2,dye),rail*lip);
                        owner.ShopAwnings++;
#if UNITY_EDITOR
                        if(owner==this)StreetLifePoint(PlazaPart.Canvas,at,rotation,k,fraction);
#endif
                    }
                }
                if (frame.PixelsPerMetre<6)return;
                if(rig.Shop && frame.Visible(pos,10))
                    CornerShop(b,rig,baseFrame,rotation,k,dye,owner);
                if(rig.Span>0 && (k&3)==0)
                    WashingLine(rig,baseFrame,rotation,k,dye,owner,phase,t,wind);
            }
            bool cooking=dwelling && k%9==0 && plan.Era<4 &&
                CityInteriorProgram.Day(minute,k)==CityInteriorRoutine.Cook;
            if(!(kiln && minute>=360 && minute<1080 || cooking) || frame.PixelsPerMetre<10)return;
            var root=b.Kind==CityBuildingKind.Workshop && TownArchitecture.IsBrickLoft(mesh,!finest)
                ? baseFrame.MultiplyPoint3x4(TownArchitecture.BrickLoftFlue)
                : pos+rotation*new Vector3(width*.184f,height-.098f,depth*.046f);
            if(!frame.Visible(root,2.84f))return;
            // Use the same prevailing wind as the patrol fires and hanging textiles.
            for(int j=0;j<3;j++)
            {
                float age=Mathf.Repeat(t*.3f+phase+j/3f,1f);
                var puff=root+wind*(age*age*1.289f)+new Vector3(.084f*Mathf.Sin(t+phase+age),age*1.854f,.076f*age);
                var size=Vector3.one*(Mathf.Sin(age*Mathf.PI)*.967f+.052f);
                Enqueue(owner.InteriorProp(CityInteriorPart.Steam),Matrix4x4.TRS(puff,Quaternion.Euler(0,age*129,-age*32),size));
            }
            owner.KitchenPlumes++;
        }

        void WashingLine(CityStreetHouses.Fittings rig,Matrix4x4 wall,Quaternion rot,uint key,int dye,
            LivingCitySurface owner,float phase,float t,Vector3 wind)
        {
            var anchor=rig.Cloth-Vector3.forward*rig.Projection;
            var at=wall.MultiplyPoint3x4(anchor);
            if(!frame.Visible(at,2.3f))return;
            var beam=wall*Matrix4x4.TRS(anchor,Quaternion.identity,
                new Vector3(rig.Span/3f,1,rig.Projection));
            int era=plan.Era>=4?4:1;
            Enqueue(PlazaModel(PlazaPart.Rail,era),beam);
            owner.ClothLines++;
            float amount=CityPlazaClock.Washing(owner.plazaMoment,key)*owner.plaza.Laundry;
#if UNITY_EDITOR
            if(owner==this)StreetLifePoint(PlazaPart.Rail,at,rot,key,amount);
#endif
            if(amount<.016f)return;
            float cross=Vector3.Dot(wind,rot*Vector3.right);
            float outflow=Vector3.Dot(wind,rot*Vector3.back);
            for(int s=-1;s<=1;s+=2)
            {
                float gust=1+.34f*Mathf.Sin(t*2.51f+phase+.41f*s);
                float pitch=Mathf.Clamp(3+outflow*gust*15+Mathf.Sin(t*1.72f+phase+s)*2.45f,-17,35);
                float roll=Mathf.Clamp(cross*gust*5.6f,-10,10);
                var hanger=Matrix4x4.TRS(anchor+Vector3.right*(s*rig.Span*.239f),
                    Quaternion.Euler(pitch,0,roll),new Vector3(rig.Span/3f,amount,1));
                var piece=s>0?PlazaPart.Laundry:PlazaPart.LaundryEnd;
                Enqueue(PlazaModel(piece,era,dye,frame.PixelsPerMetre>=15),wall*hanger);
            }
            owner.HangingLaundry++;
        }

        void CornerShop(CityBuilding b,CityStreetHouses.Fittings rig,Matrix4x4 wall,Quaternion rotation,
            uint key,int dye,LivingCitySurface owner)
        {
            int corner=FrontCorner(b);
            if(corner<1)return;
            bool rear=corner>=3;
            int side=corner is 1 or 4 ? 1:-1;
            // Mount the blade just inboard of the actual joining walls. No
            // billboard is placed at the intersection or on the crossing.
            var socket=new Vector3(side*(rig.HalfWidth-.235f),3.067f,.16f+(rear?1:-1)*rig.HalfDepth);
            var point=wall.MultiplyPoint3x4(socket);
            if(!frame.Visible(point,1.58f))return;
            int minute=owner.solarMinute;
            bool lit=plan.Era>=4 && (minute<412 || minute>=1080) && owner.StallOpening(key)>.63f;
            var sign=lit?PlazaPart.CornerLamp:PlazaPart.CornerSign;
            var hanging=Quaternion.Euler(Mathf.Sin(owner.streetTime*1.7f+(key&31))*owner.squareWind.magnitude*1.38f,
                rear?180:0,0);
            int style=plan.Era>=4 && ProgramOf(b,1) is CityInteriorUse.Coffee or CityInteriorUse.Bakery
                or CityInteriorUse.Restaurant ? 4:1;
            Enqueue(PlazaModel(sign,style,dye),wall*Matrix4x4.TRS(socket,hanging,Vector3.one));
            owner.StreetSigns++;
#if UNITY_EDITOR
            if(owner==this)StreetLifePoint(sign,point,rotation*hanging,key,lit?1:0);
#endif
        }
    }
}
