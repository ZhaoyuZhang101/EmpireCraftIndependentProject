using UnityEngine;
using Kind=Orbis.Flat.CityBuildingKind;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        Mesh honeySwing,redSwing;

        // Read the active prefix of the actual exterior batch. Its matrix
        // includes the final lot stretch and the neighbour's chart transform.
        // Work, rubble and folded roofs have their own meshes and never enter.
        StreetBatch AmenityBatch(LivingCitySurface district,Kind kind,int variant)
        {
            if(!district.finest || district.activeArt==null)return null;
            var key=(kind,CityAmenityArt.Style(district.plan.Era),variant,true);
            return district.activeArt.Amenities.TryGetValue(key,out var mesh) &&
                groups.TryGetValue(mesh,out var batch) && batch.Count!=0?batch:null;
        }

        void DrawAmenityLife()
        {
            // The two seats are part of every near playground. Even when
            // motion is too small to see they must stay attached to the rack.
            DrawSwings(this);
            foreach(var district in adjoining)
                if(district.drawing)DrawSwings(district);
            if(frame.PixelsPerMetre<7 || Town==null || martialLaw || Town.UnderSiegeBlockade ||
                OpenRoom!=null || closingRoom!=null)return;
            var gardens=AmenityBatch(this,Kind.PocketPark,0);
            if(gardens!=null)DrawParkWater(gardens);
            if(frame.PixelsPerMetre<10)return;
            for(int variant=0;variant<2;variant++)
            {
                var dining=AmenityBatch(this,Kind.Eatery,variant);
                if(dining!=null)DrawKitchenSteam(dining,variant==1);
            }
        }

        void ReleaseSwings()
        {
            ReleaseModel(honeySwing);
            ReleaseModel(redSwing);
            honeySwing=redSwing=null;
        }

        void DrawSwings(LivingCitySurface district)
        {
            var racks=AmenityBatch(district,Kind.Recreation,1);
            if(racks==null)return;
            if(!honeySwing)honeySwing=CityAmenityArt.SwingMesh(-1);
            if(!redSwing)redSwing=CityAmenityArt.SwingMesh(1);
            float zoom=CityPlazaClock.Smooth((district.frame.PixelsPerMetre-6)/6);
            for(int i=0;i<racks.Count;i++)
            {
                var m=racks.Matrices[i];
                float gust=0;
                if(zoom>0 && OpenRoom==null && closingRoom==null)
                    gust=zoom*Vector3.Dot(squareWind,m.MultiplyVector(Vector3.forward).normalized);
                float t=streetTime+m.m03*.065f+m.m23*.083f;
                // A 2.50 m pendulum has a natural angular velocity of 1.98
                // radians/s. Wind across the beam carries each seat downwind.
                for(int side=-1;side<=1;side+=2)
                {
                    var pin=CityAmenityArt.SwingPin(side);
                    var hinge=Matrix4x4.Translate(pin);
                    if(Mathf.Abs(gust)>.002f)
                    {
                        float pulse=.66f+.34f*Mathf.Sin(.57f*t+side*.34f);
                        float pitch=-gust*(1.2f+3.54f*pulse*Mathf.Sin(1.98f*t+side*.89f));
                        hinge*=Matrix4x4.Rotate(Quaternion.AngleAxis(pitch,Vector3.right));
                    }
                    Enqueue(side<0?honeySwing:redSwing,m*hinge);
                }
            }
        }

        void DrawParkWater(StreetBatch gardens)
        {
            // The park closes before the market square. The same weather
            // latch prevents brief thaws or intermittent showers restarting it.
            float power=plaza.Exposed ? plaza.Fountain*CityPlazaClock.Jet(plazaMoment)*
                CityPlazaClock.Smooth((1170-plazaMoment)/20f):0;
            if(!plaza.Frozen && power<=.015f)return;
            for(int i=0;i<gardens.Count;i++)
            {
                var lot=gardens.Matrices[i];
                var basin=lot*Matrix4x4.Translate(new Vector3(0,.52f,.4f));
                if(!frame.Visible(basin.MultiplyPoint3x4(Vector3.up),2.6f))continue;
                if(plaza.Frozen)
                {
                    // The shared ice disk was authored over a .391 m pool.
                    var sheet=Matrix4x4.TRS(Vector3.down*.391f,Quaternion.identity,new Vector3(2.11f,1,2.11f));
                    Enqueue(PlazaModel(PlazaPart.Ice),basin*sheet);
                    continue;
                }
                float phase=streetTime*3.18f+lot.m03*.19f+lot.m23*.28f;
                float high=power*(1.63f+.132f*Mathf.Sin(phase));
                float span=1.88f+.21f*power;
                var jets=basin*Matrix4x4.Scale(new Vector3(span,high,span));
                bool close=frame.PixelsPerMetre>=13;
                var mesh=PlazaModel(PlazaPart.Jets,0,0,close);
                Enqueue(mesh,jets);
                // The far jet has four arcs. Wait for the promoted six-arc
                // mesh before adding the six corresponding landing rings.
                if(!close || !plazaModels.TryGetValue((PlazaPart.Jets,0,0,true),out var fine) || mesh!=fine)continue;
                float reach=span*(1+.045f*Mathf.Sin(phase*2.37f));
                var mist=Matrix4x4.Scale(new Vector3(1,1+.064f*Mathf.Sin(phase*2.89f),1));
                Enqueue(PlazaModel(PlazaPart.Spray),jets*mist);
                Enqueue(PlazaModel(PlazaPart.Wake),basin*Matrix4x4.Scale(new Vector3(reach,1,reach)));
            }
        }

        void DrawKitchenSteam(StreetBatch kitchens,bool cafe)
        {
            var use=!cafe?CityInteriorUse.Restaurant:plan.Era>=4?CityInteriorUse.Coffee:CityInteriorUse.TeaHouse;
            var shift=CityInteriorProgram.Describe(use);
            if(solarMinute<shift.Open || solarMinute>=shift.Close)return;
            // The same three sittings as the outdoor seats. Between meals
            // the tea or coffee boiler keeps a lower head of steam.
            float strength=solarMinute is >=390 and <570 or >=645 and <855 or >=1005 and <1275 ?
                1:cafe?.48f:0;
            strength*=CityPlazaClock.Smooth(Mathf.Min(plazaMoment-shift.Open,shift.Close-plazaMoment)/8);
            if(strength<.02f)return;
            int count=frame.PixelsPerMetre>=18?5:3;
            var vent=new Vector3(cafe?3.5f:-3.5f,5.35f,2.7f);
            for(int i=0;i<kitchens.Count;i++)
            {
                var mouth=kitchens.Matrices[i].MultiplyPoint3x4(vent);
                if(!frame.Visible(mouth+Vector3.up,2.8f))continue;
                float phase=mouth.x*.21f+mouth.z*.17f;
                for(int k=0;k<count;k++)
                {
                    float life=Mathf.Repeat(streetTime*.45f+phase+(float)k/count,1);
                    float expansion=life*life;
                    float radius=(cafe?.17f:.21f)+life*.48f;
                    float opacity=CityPlazaClock.Smooth(life*8)*CityPlazaClock.Smooth((1-life)*1.68f);
                    var at=mouth+Vector3.up*(.057f+life*(cafe?1.82f:2.34f))+
                        squareWind*(1.42f*expansion)+frame.Right*(.117f*life*Mathf.Sin(phase+life*6+streetTime*1.97f));
                    WatchQuad(at,frame.Right*radius,frame.Up*(radius*1.23f),0xf4f2e7,.68f*opacity*strength,
                        WatchEffect.Smoke,phase+streetTime*1.2f+k*2.51f);
                }
            }
        }
    }
}
