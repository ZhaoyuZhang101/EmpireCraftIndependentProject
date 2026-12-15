using UnityEngine;

namespace Orbis.Flat
{
    // Meter dimensions are the finished legal lot, including balconies and
    // the outermost shade fins. Instanced lots with the same section share
    // geometry. Their plan transforms supply the last fractions of a metre.
    internal readonly struct CityLandmarkSpec
    {
        internal readonly CityBuildingKind Kind;
        internal readonly CityLandmarkKind Landmark;
        internal readonly CityModernModels.ModernStyle Style;
        internal readonly int Width,Depth,Floors,Variant,Corner,Level;
        internal readonly bool Industrial,Metro;
        internal readonly byte Line;
        internal readonly ulong Key;

        internal CityLandmarkSpec(CityBuilding b,int variant,int corner,int detail,
            CityModernModels.ModernStyle style,bool industrial,bool metro=false,int line=0)
        {
            Kind=b.Kind;
            Landmark=b.Landmark;
            Style=style;
            Variant=Mathf.Clamp(variant,0,11);
            Corner=Mathf.Clamp(corner,0,4);
            Level=Mathf.Clamp(detail,0,2);
            Floors=Mathf.Clamp(b.Storeys,1,128);
            Industrial=industrial;
            Metro=metro && !industrial && Landmark==CityLandmarkKind.None;
            Line=Metro?(byte)Mathf.Clamp(line,0,255):(byte)0;
            Width=Mathf.Clamp(Mathf.RoundToInt((float)b.Width),6,420);
            Depth=Mathf.Clamp(Mathf.RoundToInt((float)b.Depth),6,420);
            Key=(ulong)(uint)Width | (ulong)(uint)Depth<<9 | (ulong)(uint)Floors<<18 |
                (ulong)(uint)Variant<<26 | (ulong)(uint)Corner<<30 | (ulong)(uint)Level<<33 |
                (ulong)Kind<<35 | (ulong)Landmark<<43 | (ulong)Style<<51 | (industrial?1ul<<54:0) |
                (Metro?1ul<<55:0) | (ulong)Line<<56;
        }

        CityLandmarkSpec(CityLandmarkSpec original,int detail)
        {
            this=original;
            Level=detail;
            Key=(original.Key & ~(3UL<<33)) | (ulong)(uint)detail<<33;
        }
        internal CityLandmarkSpec Lower(int detail)=>new(this,detail);

        // A site too narrow for the public venue keeps its ordinary buildings.
        // The skyline never scales a stadium or glass tower down to a cottage.
        internal static bool Fits(CityBuilding b,int era)
        {
            if(era<4 || b.Facility!=null || b.Construction>0)return false;
            if(era>=5 && CityLandmarkPlanner.AdaptedShop(b))return b.Width>=6 && b.Depth>=6;
            if(b.Width<7 || b.Depth<7)return false;
            if (b.Landmark==CityLandmarkKind.None)
                return b.Kind is CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Highrise;
            if(era<5 && b.Landmark is not (CityLandmarkKind.DecoTower or CityLandmarkKind.OperaHouse))return false;
            var (width,depth,levels)=CityLandmarkPlanner.Minimum(b.Landmark);
            return width>0 && b.Width>=width && b.Depth>=depth && b.Storeys>=levels;
        }

        internal static float HeightBound(CityLandmarkKind role,int floors) => role switch
        {
            CityLandmarkKind.DecoTower=>floors*3.8f+23f,
            CityLandmarkKind.HelixTower=>floors*4.05f+9f,
            CityLandmarkKind.SkyBridge=>floors*3.95f+7f,
            CityLandmarkKind.ForestTower=>floors*3.62f+6.4f,
            CityLandmarkKind.OperaHouse=>floors*4.5f+15.2f,
            CityLandmarkKind.Stadium=>floors*4.2f+15.2f,
            CityLandmarkKind.Observatory=>144,
            CityLandmarkKind.CornerScreen=>floors*4.4f+5.2f,
            CityLandmarkKind.RailHall=>floors*5.4f+13.8f,
            _=>floors*3.9f+11.3f
        };
        internal float MaxHeight=>HeightBound(Landmark,Floors);
    }
}
