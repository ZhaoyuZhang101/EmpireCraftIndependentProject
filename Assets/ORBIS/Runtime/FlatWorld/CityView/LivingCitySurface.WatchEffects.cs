using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        enum WatchEffect : byte { Flame, Smoke, Glow, Wave, Streak, Spark, Ripple, Ash }
        static readonly int WatchCurrentId=Shader.PropertyToID("_WatchCurrent");
        bool waterInView;
        sealed class WatchBatch
        {
            internal readonly Mesh Mesh;
            internal readonly Material Material;
            internal readonly List<Vector3> Vertices=new(512);
            internal readonly List<Vector4> Coordinates=new(512);
            internal readonly List<Color32> Colours=new(512);
            internal readonly List<int> Indices=new(768);
            internal WatchBatch()
            {
                Mesh=new Mesh { name="City · Watch and reconstruction",hideFlags=HideFlags.DontSave };
                Mesh.MarkDynamic();
                Material=MakeMaterial("CityWatchEffects",false);
            }
            internal void Begin()
            {
                Vertices.Clear(); Coordinates.Clear(); Colours.Clear(); Indices.Clear();
            }

            internal void Quad(Vector3 at,Vector3 x,Vector3 y,int rgb,float alpha,WatchEffect effect,float phase)
            {
                int offset=Vertices.Count;
                // Bounded even with many simultaneous neighbourhood incidents.
                if (offset>=4096 || alpha<.004f) return;
                var tint=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,(byte)Mathf.Min(255,alpha*255));
                Vertices.Add(at-x-y); Vertices.Add(at+x-y); Vertices.Add(at+x+y); Vertices.Add(at-x+y);
                Coordinates.Add(new Vector4(-1,-1,(int)effect,phase));
                Coordinates.Add(new Vector4( 1,-1,(int)effect,phase));
                Coordinates.Add(new Vector4( 1, 1,(int)effect,phase));
                Coordinates.Add(new Vector4(-1, 1,(int)effect,phase));
                Colours.Add(tint); Colours.Add(tint); Colours.Add(tint); Colours.Add(tint);
                Indices.Add(offset); Indices.Add(offset+1); Indices.Add(offset+2);
                Indices.Add(offset); Indices.Add(offset+2); Indices.Add(offset+3);
            }
        }
        WatchBatch watchBatch;
        internal int SmokePlumes { get; private set; }
        internal int VisibleFires { get; private set; }
        internal int WatchEffectQuads => (watchBatch?.Vertices.Count ?? 0)/4;

        void BeginWatchEffects()
        {
            SmokePlumes=VisibleFires=0;
            waterInView=false;
            watchBatch?.Begin();
        }

        void WatchQuad(Vector3 p,Vector3 x,Vector3 y,int rgb,float a,WatchEffect mode,float phase=0)
        {
            if (districtOwner!=null)
            {
                districtOwner.WatchQuad(placement.MultiplyPoint3x4(p),placement.MultiplyVector(x),
                    placement.MultiplyVector(y),rgb,a,mode,phase);
                return;
            }
            (watchBatch ??= new WatchBatch()).Quad(p,x,y,rgb,a,mode,phase);
        }

        void WatchGlow(Vector3 p,float radius,int rgb,float intensity)
        {
            WatchQuad(p-frame.Forward*.14f,frame.Right*radius,frame.Up*radius,rgb,intensity,WatchEffect.Glow);
        }

        void SubmitWatchEffects()
        {
            var batch=watchBatch;
            if (batch==null || !batch.Material || batch.Vertices.Count==0) return;
            var mesh=batch.Mesh;
            mesh.Clear();
            mesh.SetVertices(batch.Vertices);
            mesh.SetColors(batch.Colours);
            mesh.SetUVs(0,batch.Coordinates);
            mesh.SetTriangles(batch.Indices,0,true);
            batch.Material.SetMatrix(ClipId,frame.Clip);
            if(waterInView)
            {
                var wind=SmokeWind(WatchTime);
                batch.Material.SetVector(WatchCurrentId,new Vector4(wind.x,wind.z,WatchRain,0));
            }
            commands.DrawMesh(mesh,Matrix4x4.identity,batch.Material,0,0);
            Batches++;
        }

        void ReleaseWatchEffects()
        {
            windAtDay=double.NaN;
            if (watchBatch==null) return;
            ReleaseModel(watchBatch.Mesh);
            if(watchBatch.Material)UnityEngine.Object.Destroy(watchBatch.Material);
            watchBatch=null;
        }

        float WatchTime => districtOwner!=null ? districtOwner.streetTime : streetTime;
        float WatchRain => districtOwner!=null ? districtOwner.StreetRainAmount : StreetRainAmount;
        void Ripple(Vector3 centre,Vector3 along,Vector3 across)
        {
            if (districtOwner!=null || frame.PixelsPerMetre<=3 || !frame.Visible(centre,along.magnitude+3))return;
            float visible=Mathf.InverseLerp(3,8,frame.PixelsPerMetre);
            waterInView=true;
            float amount=(Town?.IsNight==true?.018f:.167f)*visible;
            WatchQuad(centre,along,across,0xbfe9d8,amount,WatchEffect.Ripple,WatchTime*.68f);
        }

        Vector3 plumeWind;
        double windAtDay=double.NaN;
        float windAtSecond;

        Vector3 SmokeWind(float time)
        {
            var world=site?.City?.World?.Map;
            if(world==null)return Vector3.zero;
            // Smoke and tree gusts use the same east/north convention. The
            // climate cache belongs to the world, never to a particular zoom.
            if(windAtDay==world.Day || time>=windAtSecond && time<windAtSecond+.18f &&
                System.Math.Abs(windAtDay-world.Day)<.002)return plumeWind;
            windAtDay=world.Day;
            windAtSecond=time;
            return plumeWind=RegionalWind(site,world);
        }

        internal static Vector3 RegionalWind(TownSite site,WorldData world)
        {
            float u=(float)PlanetCoordinateSystem.MapU(site.Location);
            float v=(float)PlanetCoordinateSystem.MapV(site.Location);
            var air=world.Moisture;
            var wind=Vector3.zero;
            if(air!=null)
            {
                var season=new FlatMonthlyForcing(world.Day);
                wind.x=season.Sample(air,air.East,u,v);
                wind.z=season.Sample(air,air.North,u,v);
            }
            if(world.Cyclones!=null)
            {
                var storm=world.Cyclones.SampleSurfaceWind(u,v,world.Day);
                if(storm.Active)wind+=new Vector3(storm.EastMs,0,storm.NorthMs)*.072f;
            }
            return Vector3.ClampMagnitude(wind*1.42f,1.85f);
        }

        // Draw rags of smoke above the fire, so the camera's ordinary street
        // depth test can hide them behind an intact roof or wall. The incident
        // age comes from the game ledger and survives camera changes and saves.
        void Wreath(Vector3 root,float size,float seed,float density,bool dark=true)
        {
            if (density<.01f || size<.02f || !frame.Visible(root+Vector3.up*size*3,6*size)) return;
            SmokePlumes++;
            float t=WatchTime;
            int count=frame.PixelsPerMetre>5 ? 8 : 4;
            var wind=SmokeWind(t);
            float sway=Mathf.Sin(t*.36f+seed*.2f)*.106f;
            wind+=new Vector3(-wind.z,0,wind.x)*sway;
            for (int i=count-1;i>=0;--i)
            {
                float life=Mathf.Repeat((float)i/count+t*.194f+seed,1);
                float cycle=life*life;
                float radius=(.52f+life*1.35f)*size;
                var p=root+Vector3.up*((.64f+6.6f*life)*size)+
                    wind*(4.16f*cycle*size)+frame.Right*(Mathf.Sin(t*.91f+life*7.9f+seed)*.41f*life*size);
                float a=Mathf.SmoothStep(0,1,Mathf.Clamp01((1-life)*2.44f))*density;
                a*=Mathf.SmoothStep(0,1,life*16);
                int color=dark ? ((53+(int)(69*life))<<16)|((43+(int)(75*life))<<8)|(37+(int)(74*life)) : 0xddd6c3;
                WatchQuad(p,frame.Right*radius,frame.Up*radius*1.18f,color,a*.58f,WatchEffect.Smoke,t+seed+i*2.3f);
            }
        }

        // Burn-down keeps one wind field, seed and source point even when
        // the last flame dies. No sudden restart of a cold smoke emitter.
        void IncidentEffects(Vector3 p,float size,float seed,float heat,float smoke)
        {
            Wreath(p,size,seed,Mathf.Max(heat,smoke));
            if(heat>.02f)WatchFire(p,size,seed,false,heat,false);
        }

        void WatchFire(Vector3 basePoint,float size,float seed,bool smoke,float amount=1,bool brazier=true)
        {
            float time=WatchTime;
            if (smoke) Wreath(basePoint,size,seed,amount);
            if (amount<.02f || !frame.Visible(basePoint,3*size)) return;
            VisibleFires++;
            float heat=size*amount*(.92f+.053f*Mathf.Sin(time*8.2f+seed)+.026f*Mathf.Cos(time*11.9f+seed*2.8f));
            if (brazier && frame.PixelsPerMetre>=3.6f)
                Enqueue(WatchModel(WatchPiece.Hearth),Matrix4x4.TRS(basePoint,Quaternion.identity,Vector3.one*heat));
            var hot=basePoint+Vector3.up*(.67f*heat);
            WatchGlow(hot,1.72f*heat,0xff6e22,.67f*amount);
            if (districtOwner==null)
            {
                if(brazier)AddLantern(hot,Mathf.Max(1.7f,heat*3.35f));
                else AddRadiance(hot,heat*3.35f,new Vector4(1,.32f,.064f,heat/size*1.68f));
            }
            int tongues=frame.PixelsPerMetre>3 ? 4:2;
            var air=SmokeWind(time);
            float drift=Vector3.Dot(frame.Right,air)*.103f;
            for(int i=0;i<tongues;++i)
            {
                float phase=time*(.93f+i*.048f)+seed+i*1.79f;
                float side=i-(tongues-1)*.5f;
                float h=heat*(.95f-.19f*Mathf.Abs(side)+.24f*Mathf.Cos(phase*6.72f));
                float sway=h*(drift+.076f*Mathf.Sin(phase*3.7f));
                var at=basePoint+Vector3.up*(.68f*h)+frame.Right*(side*.286f*heat+sway);
                float width=heat*(.43f+.09f*Mathf.Sin(phase*4.3f));
                WatchQuad(at,frame.Right*width,frame.Up*h+frame.Right*sway,
                    i==1?0xff9719:0xff4908,amount,WatchEffect.Flame,phase);
            }
            if (frame.PixelsPerMetre<5.5f) return;
            for (int i=0;i<6;++i)
            {
                float k=Mathf.Repeat(time*(.71f+.18f*(i%3))+seed+i*.373f,1);
                var at=basePoint+Vector3.up*(heat*(.64f+k*(2.6f-i*.115f)))+
                    frame.Right*(Mathf.Sin(i*7.1f+time*2.74f)*.39f*heat)+air*(k*k*heat*.78f);
                WatchQuad(at,frame.Right*(.037f*heat),frame.Up*(.10f*heat),0xffbc47,(1-k)*amount,WatchEffect.Spark);
            }
        }
    }
}
