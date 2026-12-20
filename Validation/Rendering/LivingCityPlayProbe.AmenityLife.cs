#if UNITY_EDITOR
using System;
using UnityEngine;
using Kind=Orbis.Flat.CityBuildingKind;
using PlazaPart=Orbis.Flat.CityPlazaPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Read the actual geometry submitted at one surveyed address. A
        // neighbouring public fountain or workshop cannot satisfy the test.
        internal (int pieces,float reach) ReadAmenityMotion(CityBuilding b,bool ice=false)
        {
            int variant=CityAmenities.Variant(b);
            var size=CityAmenityArt.Size(b.Kind);
            var basis=Matrix4x4.TRS(P(b.Centre,.10f),Alignment(b.Axis),
                new Vector3((float)b.Width/size.width,1,(float)b.Depth/size.depth));
            int pieces=0;
            float reach=0;
            if(b.Kind==Kind.Eatery)
            {
                if(watchBatch==null)return default;
                var mouth=basis.MultiplyPoint3x4(new Vector3(variant==0?-3.5f:3.5f,5.35f,2.7f));
                var along=P(b.Axis.Perp);
                for(int i=0;i<watchBatch.Vertices.Count;i+=4)
                {
                    if(watchBatch.Coordinates[i].z!=(int)WatchEffect.Smoke)continue;
                    var tint=watchBatch.Colours[i];
                    if(tint.r!=244 || tint.g!=242 || tint.b!=231)continue;
                    var delta=(watchBatch.Vertices[i]+watchBatch.Vertices[i+2])*.5f-mouth;
                    if(delta.y<0 || delta.y>3 || delta.sqrMagnitude>17)continue;
                    pieces++;
                    reach+=Vector3.Dot(delta,along);
                }
                return (pieces,reach);
            }
            if(b.Kind==Kind.PocketPark)
            {
                var source=basis.MultiplyPoint3x4(new Vector3(0,ice?.129f:.52f,.4f));
                foreach(var pair in plazaModels)
                {
                    if(pair.Key.Item1!=(ice?PlazaPart.Ice:PlazaPart.Jets) ||
                        !groups.TryGetValue(pair.Value,out var batch))continue;
                    for(int i=0;i<batch.Count;i++)
                    {
                        var m=batch.Matrices[i];
                        if((m.MultiplyPoint3x4(Vector3.zero)-source).sqrMagnitude>.00001f)continue;
                        pieces++;
                        reach=m.MultiplyVector(Vector3.up).magnitude;
                    }
                }
                return (pieces,reach);
            }
            foreach(var pair in groups)
            {
                if(pair.Value.Count==0 || pair.Key!=honeySwing && pair.Key!=redSwing)continue;
                for(int side=-1;side<=1;side+=2)
                {
                    var pin=basis.MultiplyPoint3x4(new Vector3(4.212f+side*.955f,3.086f,1.208f));
                    for(int i=0;i<pair.Value.Count;i++)
                    {
                        var m=pair.Value.Matrices[i];
                        if((m.MultiplyPoint3x4(Vector3.zero)-pin).sqrMagnitude>.00001f)continue;
                        var seat=new Vector3(0,-2.569f,side*.19f);
                        var at=m.MultiplyPoint3x4(seat);
                        if(at.y<.48f || at.y>.86f)throw new InvalidOperationException("swing seat height");
                        reach+=Vector3.Dot(at-(pin+basis.MultiplyVector(seat)),P(b.Axis.Perp));
                        pieces++;
                    }
                }
            }
            return (pieces,reach);
        }

        internal void SetAmenityClock(CityPlazaClock clock)=>plaza=clock;
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckAmenityLife(LivingCitySurface view,CityBuilding b,float angle)
        {
            int variant=CityAmenities.Variant(b);
            bool water=b.Kind==Kind.PocketPark && variant==0;
            bool swings=b.Kind==Kind.Recreation && variant==1;
            if(!water && !swings && b.Kind!=Kind.Eatery)return;
            string label=water?"park":swings?"playground":variant==0?"kitchen":"cafe";
            Check(view.InteriorMode==1 && view.OpenRoom==null && view.InteriorReveal==0,
                "amenity motion needs a closed exterior "+label);
            var wind=new Vector3((float)b.Axis.Perp.X,0,(float)b.Axis.Perp.Y)*1.13f;
            var previous=(view.SurveySquare,view.InteriorMinuteOverride,view.ProbeSnow,view.ProbeHeat,view.ProbeWind);
            var clock=view.SquareClock;
            void Draw(float dt=0)=>view.Tick(nav,demo.CityMaps,site,angle,dt,view.Town,dt);
            view.ClearCartWeather(nav.SurfaceMaterial,()=>Draw(),()=>
            {
                try
                {
                    view.SurveySquare=true;
                    view.InteriorMinuteOverride=720;
                    view.ProbeHeat=18;
                    view.ProbeSnow=0;
                    view.ProbeWind=wind;
                    view.SetAmenityClock(default);
                    Draw();
                    var a=view.ReadAmenityMotion(b);
                    Draw();
                    Check(a==view.ReadAmenityMotion(b),"paused motion changed "+label);
                    Check(a.pieces>0,"missing live amenity "+label);
                    Shot("life-"+label);
                    float delta=0;
                    for(int i=0;i<8;i++)
                    {
                        Draw(.12f);
                        var moved=view.ReadAmenityMotion(b);
                        Check(moved.pieces>0,"amenity vanished "+label);
                        delta=Mathf.Max(delta,Mathf.Abs(a.reach-moved.reach));
                    }
                    if(water)
                    {
                        Check(a.pieces==1 && delta>.04f,"stationary park jets or double fountain");
                        view.ProbeHeat=-4;
                        view.ProbeSnow=.38f;
                        Draw();
                        Check(view.ReadAmenityMotion(b).pieces==0 && view.ReadAmenityMotion(b,true).pieces==1,
                            "park fountain did not freeze");
                        // Also allow any adjacent market bowl to finish
                        // draining before exposing the winter comparison.
                        for(int i=0;i<10;i++)Draw(.16f);
                        Check(view.PlazaJets==0 && view.ReadAmenityMotion(b,true).pieces==1,
                            "frozen plaza kept running jets");
                        Shot("life-park-ice");
                        view.ProbeHeat=16;
                        view.ProbeSnow=0;
                        view.ProbeWind=wind*1.5f;
                        view.SetAmenityClock(default);
                        Draw();
                        Check(view.ReadAmenityMotion(b).pieces==0 && view.ReadAmenityMotion(b,true).pieces==0,
                            "storm left active jets");
                    }
                    else if(swings)
                    {
                        Check(a.pieces==2 && delta>.012f,"missing, doubled or motionless swing");
                        view.ProbeWind=Vector3.zero;
                        Draw();
                        var calm=view.ReadAmenityMotion(b);
                        Check(calm.pieces==2 && Mathf.Abs(calm.reach)<.0002f,"windless swing pivot drift");
                        Shot("life-playground-calm");
                    }
                    else
                    {
                        view.ProbeWind=-wind;
                        Draw();
                        var back=view.ReadAmenityMotion(b);
                        Check(a.reach>.1f && back.reach<-.1f,"steam missed the wind "+label);
                        Shot("life-"+label+"-reverse");
                        int mode=view.InteriorMode;
                        try
                        {
                            view.SetInteriorMode(2);
                            if(view.OpenRoom!=b)view.ToggleRoom(b);
                            for(int i=0;i<3;i++)
                            {
                                Draw(.1f);
                                Check(view.OpenRoom==b && view.ReadAmenityMotion(b).pieces==0,
                                    "cutaway retained chimney "+label);
                            }
                            view.CloseRoom();
                            Draw(.1f);
                            Check(view.InteriorReveal>0 && view.ReadAmenityMotion(b).pieces==0,
                                "steam appeared through returning roof "+label);
                        }
                        finally
                        {
                            view.CloseRoom();
                            view.SetInteriorMode(mode);
                            for(int i=0;i<3;i++)Draw(.1f);
                        }
                        Check(view.InteriorMode==mode && view.OpenRoom==null && view.InteriorReveal==0 &&
                            view.ReadAmenityMotion(b).pieces>0,"closed roof lost kitchen "+label);
                        Report($"AMENITY CUTAWAY {label} opening=off closing=off restored=on");
                    }
                    if(!swings)
                    {
                        view.ProbeWind=wind;
                        view.SetAmenityClock(default);
                        view.InteriorMinuteOverride=90;
                        Draw();
                        Check(view.ReadAmenityMotion(b).pieces==0,"closed amenity still active "+label);
                    }
                    Report($"AMENITY LIFE {label} count={a.pieces} reach={a.reach:F4} change={delta:F4} paused=stable");
                }
                finally
                {
                    (view.SurveySquare,view.InteriorMinuteOverride,view.ProbeSnow,view.ProbeHeat,view.ProbeWind)=previous;
                    view.SetAmenityClock(clock);
                }
            });
        }
    }
}
#endif
