using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        FlatScrollNavigator coverageNav;
        RenderTexture streetShadow;
        static readonly int sunId=Shader.PropertyToID("_FlatSun");
        static readonly int dayId=Shader.PropertyToID("_FlatDayNight");
        bool shadowPending,shadowCurrent;
        Vector3 shadowSun;
        float shadowDay;
        Vector4 shadowGrid;
        int shadowTreeRevision,shadowYards,shadowDistricts;
        double shadowTime;
        internal int ShadowDraws {get;private set;}

        void PrepareSunTarget(bool fine)
        {
            bool enabled=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf);
#if UNITY_EDITOR
            enabled &= !SkipShadows;
#endif
            int size=fine ? 2048 : NearSurfaceLod.ShadowSize(frame.PixelsPerMetre);
            if(enabled && streetShadow && streetShadow.IsCreated() && streetShadow.width==size)return;
            ReleaseSunTarget();
            if(!enabled)return;
            streetShadow=new RenderTexture(size,size,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear)
            {
                name="ORBIS / Street shadow heights",hideFlags=HideFlags.HideAndDontSave,
                filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp
            };
            if(!streetShadow.Create()) { ReleaseSunTarget(); return; }
            useStreetShadows=true;
            ShadowResolution=size;
        }

        void ReleaseSunTarget()
        {
            useStreetShadows=shadowCurrent=shadowPending=false;
            ShadowResolution=0;
            if(!streetShadow)return;
            streetShadow.Release();
            Object.Destroy(streetShadow);
            streetShadow=null;
        }

        // A scheduled draw is not yet a valid cache entry. The owning camera
        // may be disabled or skip a frame while a plan is being installed.
        void ConfirmShadow(Camera rendered)
        {
            if(rendered!=camera || !shadowPending)return;
            shadowCurrent=true;
            shadowPending=false;
        }

        bool ShadowNeedsDraw(Vector4 grid)
        {
            var sun=((Vector3)surface.GetVector(sunId)).normalized;
            float day=surface.GetFloat(dayId);
            int treeRevision=trees?.StreetTreeRevision ?? 0;
            bool stable=shadowCurrent && !layoutChanged && shadowDay==day &&
                shadowTreeRevision==treeRevision && shadowYards==YardTreesDrawn && shadowDistricts==AdjacentSites;
            if(stable)
                foreach(var batch in groups.Values)
                    if(batch.Changed){stable=false;break;}
            double now=Time.realtimeSinceStartupAsDouble;
            if(!NearSurfaceLod.RefreshShadow(grid.Equals(shadowGrid),stable,
                (sun-shadowSun).sqrMagnitude,now-shadowTime))return false;
            shadowGrid=grid;
            shadowSun=sun;
            shadowDay=day;
            shadowTreeRevision=treeRevision;
            shadowYards=YardTreesDrawn;
            shadowDistricts=AdjacentSites;
            shadowTime=now;
            shadowCurrent=false;
            shadowPending=true;
            return true;
        }
    }
}
