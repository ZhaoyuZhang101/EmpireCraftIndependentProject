using System;
using System.Collections.Generic;
using System.IO;

namespace Orbis.Flat
{
    // Local loose rock, not a mine. A handful of chips decorates the ground.
    // Larger deposits can be gathered once, even if the field is abandoned.
    public readonly struct SurfaceStone
    {
        public readonly int Key,Form;
        public int Tile=>Key/16;
        public readonly double Longitude,Latitude;
        public readonly float Scale,Turn,Tint;
        public int Units=>Scale>=.93f?2:Scale>=.68f?1:0;
        internal SurfaceStone(int key,double longitude,double latitude,float scale,int form,float turn,float tint)
        {
            Key=key;Longitude=longitude;Latitude=latitude;Scale=scale;
            Form=form;Turn=turn;Tint=tint;
        }
    }

    public static partial class FlatPhysicalTrees
    {
        // A fixed, sparse address per jittered cell lets the map and the crew
        // query the same rock. Zoom, rain and animation never enter this hash.
        static bool LocateStone(WorldData w,State s,int key,out SurfaceStone stone)
        {
            stone=default;
            if(key<0 || key/16>=w.Count || s.Collected?.Contains(key)==true)return false;
            int tile=key/16;
            var f=w.Facts;
            if(f.Vegetation[tile]==VegetationCover.Ice || FlatTerrainAnalysis.AreaWater(w.Water[tile]))return false;
            uint seed=FMath.Hash(s.Seed^unchecked((uint)key*0x9e3779b9u)^0x99723731u);
            float density=f.Materials[tile] switch
            {
                GroundMaterial.Gravel=>.34f,GroundMaterial.Rock=>.29f,GroundMaterial.Sand=>.055f,
                GroundMaterial.Snow=>.045f,GroundMaterial.Silt=>.068f,_=>.106f
            };
            var cover=f.Vegetation[tile];
            if(cover>=VegetationCover.SeasonalForest && cover<=VegetationCover.TropicalRainforest)density*=.46f;
            if(cover==VegetationCover.Marsh)density*=.18f;
            float roll=FMath.Unit(seed);
            if(roll>=density)return false;
            double x=tile%w.Width+((key&3)+.13+.74*FMath.Unit(seed^0x4a2bf991u))*.25;
            double y=tile/w.Width+((key>>2&3)+.13+.74*FMath.Unit(seed^0xf7033a35u))*.25;
            double lon=(x/w.Width-.5)*Tau,lat=(y/w.Height-.5)*Math.PI;
            if(roll>density*Math.Cos(lat))return false;
            float weight=FMath.Unit(seed^0xb9e5a733u);
            float scale=.29f+weight*weight*.83f;
            if(!AllowsUnderstorey(w,lon,lat,.016f*scale,.014f*scale))return false;
            if(s.Fields.TryGetValue(tile,out var farmland))
                foreach(var plot in farmland)if(plot.Cleared && plot.Covers(lon,lat))return false;
            int form=(int)(FMath.Hash(seed^0x315a3cbdu)&3);
            float tint=FMath.Unit(seed^0x35e742abu)*.55f+(f.Materials[tile] switch {
                GroundMaterial.Sand or GroundMaterial.Silt=>.45f,GroundMaterial.Rock=>.04f,_=>.25f});
            stone=new SurfaceStone(key,lon,lat,scale,form,(float)Tau*FMath.Unit(seed^0x2daa406fu),tint);
            return true;
        }

        public static void CollectStones(WorldData w,double lon,double lat,double radius,List<SurfaceStone> result)
        {
            result.Clear();
            if(w?.Facts==null || !Valid(lon,lat) || !Finite(radius) || radius<=0)return;
            var s=Of(w);
            double angle=Math.Min(Math.PI,radius),cap=Math.Cos(angle);
            lock(s)
            {
                VisitTiles(w,lon,lat,angle,tile=>{
                    if(FlatTerrainAnalysis.AreaWater(w.Water[tile]))return;
                    for(int i=0;i<16;i++)
                        if(LocateStone(w,s,tile*16+i,out var p) && CosDistance(lon,lat,p.Longitude,p.Latitude)+1e-15>=cap)
                            result.Add(p);
                });
            }
        }
        public static bool TryStone(WorldData w,int key,out SurfaceStone stone)
        {
            if(w?.Facts==null){stone=default;return false;}
            var s=Of(w);
            lock(s)return LocateStone(w,s,key,out stone);
        }
        internal static bool TakeStone(WorldData w,int key,out int pieces)
        {
            pieces=0;
            if(w?.Facts==null)return false;
            var s=Of(w);
            lock(s)
            {
                if(!LocateStone(w,s,key,out var rock) || rock.Units==0)return false;
                (s.Collected??=new HashSet<int>()).Add(key);
                s.Revision++;pieces=rock.Units;
                return true;
            }
        }
        internal static int[] CollectedStones(WorldData w)
        {
            if(!Worlds.TryGetValue(w,out var s))return Array.Empty<int>();
            lock(s)
            {
                if(s.Collected==null || s.Collected.Count==0)return Array.Empty<int>();
                var list=new int[s.Collected.Count];s.Collected.CopyTo(list);Array.Sort(list);
                return list;
            }
        }
        internal static void RestoreStones(WorldData w,BinaryReader r)
        {
            int n=r.ReadInt32();
            if(n<=0 || n>(long)w.Count*16 || n>(r.BaseStream.Length-r.BaseStream.Position)/4)
                throw new InvalidDataException("Invalid loose rock count");
            var extracted=new HashSet<int>();
            int prev=-1;
            for(int i=0;i<n;i++)
            {
                int k=r.ReadInt32();
                if(k<=prev || k/16>=w.Count)throw new InvalidDataException("Invalid loose rock address");
                extracted.Add(k);prev=k;
            }
            var s=Of(w);lock(s){s.Collected=extracted;s.Revision++;}
        }
    }
}
