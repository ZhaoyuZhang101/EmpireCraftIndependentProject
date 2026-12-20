using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Mesh[] postModels=new Mesh[2];
        readonly TownCrowdResident[] postOfficers=new TownCrowdResident[4];
        internal int PostUniforms {get;private set;}
        Mesh postLantern;
        internal int PostAttendants {get;private set;}
        internal bool PostLampOn {get;private set;}
        internal int PostShift {get;private set;}
        internal bool PostVisible {get;private set;}

        void ReleaseCountryPost()
        {
            for(int i=0;i<postModels.Length;i++){ReleaseModel(postModels[i]);postModels[i]=null;}
            Array.Clear(postOfficers,0,postOfficers.Length);
            ReleaseModel(postLantern);postLantern=null;
            PostAttendants=0;
            PostVisible=PostLampOn=false;
        }

        void DrawCountryPost()
        {
            PostAttendants=PostUniforms=0;
            PostVisible=PostLampOn=false;
            var post=plan.Layout.CountryPost;
            if(post==null)return;
            var city=site.City;
            if(city==null || !city.Alive || city.Realm?.Id!=post.Realm ||
                city.World?.Map?.NaturalProvinces?.ProvinceAt(post.Tile)!=post.Province ||
                city.World.CityAt(post.Tile)!=city)return;
            var centre=P(post.Centre);
            if(!frame.Visible(centre+Vector3.up*3,12))return;
            PostVisible=true;
            var rot=Alignment(post.Axis);
            var transform=Matrix4x4.TRS(centre,rot,Vector3.one);
            bool near=frame.PixelsPerMetre>=7;
            int level=near?1:0;
            if(!postModels[level])
            {
                BuiltModel();
                postModels[level]=CityCountryPostArt.Build(post,region,near);
            }
            Enqueue(postModels[level],transform);
            float h=(float)CountryLookout.Deck(post.Era);
            float t=(districtOwner??this).streetTime;
            if(NationalColours())
            {
                const float size=CityCountryPostArt.PennantScale;
                float baseY=h+CityCountryPostArt.PoleHeight(post.Era)-.04f-size*3.17f;
                var mast=transform.MultiplyPoint3x4(new Vector3(-2.28f,baseY,1.73f));
                Enqueue(finest ? gateStandard.Cloth : gateStandard.Overview,
                    Matrix4x4.TRS(mast,Quaternion.identity,Vector3.one*size));
            }

            var local=Town??districtOwner?.Town;
            if(local==null)return;
            double clock=(local.GameDay+site.Location.Longitude/(2*Math.PI))*24;
            double hour=clock-Math.Floor(clock/24)*24;
            bool dark=local.IsNight;
            PostShift=CountryLookout.Shift(hour);
            bool electric=post.Era>=4;
            if(dark)
            {
                if(!postLantern)postLantern=CityCountryPostArt.Lantern(electric);
                var light=transform.MultiplyPoint3x4(new Vector3(1.28f,h+1.91f,-.155f));
                Enqueue(postLantern,Matrix4x4.TRS(light,rot,Vector3.one));
                PostLampOn=true;
                if(districtOwner==null)
                {
                    if(electric)AddRadiance(light,5,new Vector4(1,.79f,.56f,1.27f));
                    else AddLantern(light,4.5f);
                    WatchGlow(light,.76f,electric?0xf4dcb1:0xffa537,.54f);
                }
            }
            if(districtOwner!=null || actors==null || frame.PixelsPerMetre<3.05f)return;
            // Only the currently observed district animates the resident
            // shift. One approaches on the path before handover, the other
            // leaves down the same stair after it. No persistent extra unit.
            double age=hour-Math.Floor(hour/6)*6;
            int posts=Mathf.Min(4,duty.Count-nextGuard);
            if(posts==0)return;
            void Guard(int shift,float travel,bool departing)
            {
                // A relief needs its own recorded soldier. A lone guard
                // cannot meet another copy of himself on the stairs.
                if(shift!=PostShift && (shift%posts)==(PostShift%posts))return;
                var member=duty[nextGuard+shift%posts];
                const float climb=.84f;
                var a=new Vector3(-.97f,.069f,-9.56f);
                var b=new Vector3(-1.38f,.16f,-2.62f);
                var c=new Vector3(1.38f,h*.5f,-2.62f);
                var d=new Vector3(1.38f,h*.5f,-1.64f);
                var e=new Vector3(-1.38f,h+.035f,-1.64f);
                // Stand in the outer gallery. Leave free clearance under
                // the eave rather than putting a face inside the downlight.
                var f=new Vector3(1.95f,h+.038f,-.83f);
                Vector3 pos,dir;
                if(travel<.38f){pos=Vector3.Lerp(a,b,travel/.38f);dir=b-a;}
                else if(travel<.58f){pos=Vector3.Lerp(b,c,(travel-.38f)*5);dir=c-b;}
                else if(travel<.64f){pos=Vector3.Lerp(c,d,(travel-.58f)/.06f);dir=d-c;}
                else if(travel<climb){pos=Vector3.Lerp(d,e,(travel-.64f)*5);dir=e-d;}
                else {pos=Vector3.Lerp(e,f,(travel-climb)/(1-climb));dir=f-e;}
                if(departing && travel>climb)
                    pos.z+=.78f*Mathf.Sin(Mathf.PI*(travel-climb)/(1-climb));
                bool moving=travel<.9999f;
                dir.y=0;
                var facing=moving?Quaternion.LookRotation(departing?-dir:dir):
                    Quaternion.Euler(0,176+Mathf.Sin(t*.61f+shift)*28,0);
                var model=transform*Matrix4x4.TRS(pos,facing,Vector3.one);
                bool torch=dark && !electric;
                if(electric)
                {
                    uint id=TownCrowdResident.Hash((uint)Uniform(member));
                    if(postOfficers[shift]?.Appearance!=id)
                        postOfficers[shift]=new TownCrowdResident("巡查员",id,TownProfession.Scholar,false,true);
                    var officer=postOfficers[shift];
                    militaryFigures.Add((member,model.MultiplyPoint3x4(Vector3.zero),"郊外哨所"));
                    officer.Motion=moving?TownStreetMotion.Walk:TownStreetMotion.Idle;
                    officer.AtNight=dark;
                    actors.Add(officer,940+shift,model,t,uniform:5);
                    PostUniforms++;
                }
                else
                {
                    Soldier(member,model,"郊外哨所",torch,moving?"walk":null,t+shift*.73f);
                    actors.SentryRain(model,torch,site.Key*4+shift);
                }
                if(torch)
                {
                    var flame=actors.HoldTorch(model,Enqueue);
                    AddLantern(flame,3.93f);
                    WatchGlow(flame,.86f,0xffa237,.73f);
                }
                PostAttendants++;
            }
            const double period=.25;
            // During the brief overlap the old watch yields the landing to
            // the new one instead of placing both figures on the same spot.
            Guard(PostShift,age<period*.18f?.87f+.13f*(float)(age/(period*.18)):1,false);
            if(age<period)Guard((PostShift+3)&3,1-(float)(age/period),true);
            else if(age>6-period)Guard((PostShift+1)&3,.87f*(float)((age+period-6)/period),false);
        }
    }
}
