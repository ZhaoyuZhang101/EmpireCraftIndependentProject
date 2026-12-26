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
        internal readonly TownArchitecture.CultureStyle Family;
        internal readonly int Width,Depth,Floors,Variant,Corner,Level;
        internal readonly bool Industrial,Metro;
        internal readonly byte Line;
        internal readonly ulong Key;

        internal const int DesignCount=12+20;
        internal static int Design(int plan,uint address)
            => plan+6*(int)((address>>13)%(plan<2?6u:5u));

        internal CityLandmarkSpec(CityBuilding b,int variant,int corner,int detail,
            CityModernModels.ModernStyle style,bool industrial,bool metro=false,int line=0,
            TownArchitecture.CultureStyle family=TownArchitecture.CultureStyle.Neutral)
        {
            Kind=RedevelopedHome(b)?(b.Storeys>=22?CityBuildingKind.Highrise:
                b.Storeys>=10?CityBuildingKind.Slab:CityBuildingKind.Midrise):b.Kind;
            Landmark=b.Landmark;
            Style=style;
            // Only ordinary homes and mixed-use shop houses use the
            // regional envelope. Public venues still share their meshes.
            Family=Landmark==CityLandmarkKind.None ? family : TownArchitecture.CultureStyle.Neutral;
            Variant=Mathf.Clamp(variant,0,DesignCount-1);
            Corner=Mathf.Clamp(corner,0,4);
            Level=Mathf.Clamp(detail,0,2);
            Floors=Mathf.Clamp(b.Storeys,1,128);
            Industrial=industrial;
            Metro=metro && !industrial && Landmark==CityLandmarkKind.None;
            Line=Metro?(byte)Mathf.Clamp(line,0,255):(byte)0;
            Width=Mathf.Clamp(Mathf.RoundToInt((float)b.Width),6,420);
            Depth=Mathf.Clamp(Mathf.RoundToInt((float)b.Depth),6,420);
            // 9 + 9 + 8 + 5 design + 3 corner + 2 LOD + 7 building kind.
            // High 21 bits: 4 venue, 5 residential style, 2 climate band,
            // 1 industrial, 1 metro and 8 line. Lower() changes only LOD.
            Key=(ulong)(uint)Width | (ulong)(uint)Depth<<9 | (ulong)(uint)Floors<<18 |
                (ulong)(uint)Variant<<26 | (ulong)(uint)Corner<<31 | (ulong)(uint)Level<<34 |
                (ulong)Kind<<36 | (ulong)Landmark<<43 | (ulong)Family<<47 | (ulong)Style<<52 | (industrial?1ul<<54:0) |
                (Metro?1ul<<55:0) | (ulong)Line<<56;
        }

        CityLandmarkSpec(CityLandmarkSpec original,int detail)
        {
            this=original;
            Level=detail;
            Key=(original.Key & ~(3UL<<34)) | (ulong)(uint)detail<<34;
        }
        internal CityLandmarkSpec Lower(int detail)=>new(this,detail);

        internal static bool NeedsCorner(CityBuilding b)=>b.Landmark==CityLandmarkKind.CornerScreen ||
            b.Landmark==CityLandmarkKind.None && b.Kind!=CityBuildingKind.Highrise;

        static bool RedevelopedHome(CityBuilding b)=>b.Landmark==CityLandmarkKind.None && b.Storeys>=3 &&
            b.Kind is CityBuildingKind.House or CityBuildingKind.Villa;

        internal static int CornerIndex(CityBuilding b,CityStreetGraph graph)
        {
            int corner=0;
            double best=20;
            for(int i=1;i<=4;i++)
            {
                var p=b.Centre+b.Axis*(b.Width*.5*(i is 1 or 4?1:-1))+
                    b.Axis.Perp*(b.Depth*.5*(i<3?-1:1));
                int id=graph.FindNode(p,best);
                if(id<0 || graph.Degree(id)<3)continue;
                int walkable=0;
                foreach(var s in graph.Nodes[id].Edges)
                {
                    var e=graph.Edges[s];
                    if(e.Alive && e.Class is not (StreetClass.Rail or StreetClass.Expressway))walkable++;
                }
                if(walkable<3)continue;
                best=CityPoint.Distance(graph.P(id),p);
                corner=i;
            }
            return corner;
        }

        // A site too narrow for the public venue keeps its ordinary buildings.
        // The skyline never scales a stadium or glass tower down to a cottage.
        internal static bool Fits(CityBuilding b,int era)
        {
            if(era<4 || b.Facility!=null || b.Construction>0)return false;
            if(era>=5 && CityLandmarkPlanner.AdaptedShop(b))return b.Width>=6 && b.Depth>=6;
            if(b.Width<7 || b.Depth<7)return false;
            if (b.Landmark==CityLandmarkKind.None)
                return b.Kind is CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Highrise ||
                    era>=5 && RedevelopedHome(b);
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
