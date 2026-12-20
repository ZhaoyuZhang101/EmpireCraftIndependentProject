#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        // The old census used coarse terrain bands. Its bridge survey was
        // sampled separately at metre intervals around the harbour.
        sealed class OffshoreBanks : ICityCoastalGround
        {
            readonly CityViewTerrain terrain;
            readonly int half;
            readonly byte[] map;
            internal OffshoreBanks(CityViewTerrain source,BinaryReader stream)
            {
                terrain=source;
                half=stream.ReadInt32();
                if(half!=874)throw new InvalidDataException("archived harbour extent");
                int size=(2*half+1)*(2*half+1);
                map=stream.ReadBytes(size);
                if(map.Length!=size || stream.BaseStream.ReadByte()!=-1)
                    throw new InvalidDataException("archived harbour survey");
            }
            byte At(double x,double y)
            {
                int i=(int)Math.Round(x)+half,j=(int)Math.Round(y)+half;
                return (uint)i>2*half || (uint)j>2*half?terrain.Ground(x,y):map[j*(2*half+1)+i];
            }
            public bool IsWater(double x,double y)=>At(x,y) is Sea or River;
            public bool IsSea(double x,double y)=>At(x,y)==Sea;
            public bool IsSteep(double x,double y)=>terrain.IsSteep(x,y);
            public bool StopRoad(double x,double y)=>IsSea(x,y) || IsSteep(x,y);
        }

        internal void LoadOffshoreBanks(BinaryReader stream)=>streetGround=new OffshoreBanks(this,stream);
    }

    public static partial class LivingCityPlayProbe
    {
        // Captured by WriteCase and CheckCoastalCaps in capitalPlantD. The
        // editor-only fixture is gzip(terrain-15.bin || coast-15.bin).
        // It contains no streets, buildings or precomputed test outcomes.
        static CityViewResult ReplayOffshoreDistrict()=>ReplayHarbour(false);

        // The earlier allRail01 #42 chart is a second, independent survey
        // with a populated island beyond bridge range. Only terrain bands,
        // transport bearings and the original population ledger are stored.
        static CityViewResult ReplayHarbour(bool island)
        {
            ulong seed=island?2011291310396317478UL:9550447476060373300UL;
            string folder=Environment.GetEnvironmentVariable(island?"ORBIS_QA_ISLAND_DIR":"ORBIS_QA_OFFSHORE_DIR");
            int key=island?42:15;
            bool archived=string.IsNullOrWhiteSpace(folder);
            using var source=File.OpenRead(archived?Path.Combine(Application.dataPath,"ORBIS","Editor",$"CoastalDistrict{key}.bytes"):
                Path.Combine(folder,$"terrain-{key}.bin"));
            using var packed=archived?new GZipStream(source,CompressionMode.Decompress):null;
            using var input=new BinaryReader((Stream)packed??source);
            var site=CityViewTerrain.ReadCoastalSurvey(input,seed,island?CityForm.Grid:CityForm.Radial);
            int count=input.ReadInt32();
            if(count!=41)throw new InvalidDataException("harbour growth history");
            var plan=new List<(int era,int population)>(count);
            for(int i=0;i<count;i++)plan.Add((input.ReadInt32(),input.ReadInt32()));
            int lines=input.ReadInt32();
            if(lines< -1 || lines>256 || plan[count-1].era!=5)throw new InvalidDataException("harbour corridors");
            if(lines>=0)
            {
                site.PassengerCorridors=new CityPoint[lines];
                for(int i=0;i<lines;i++)site.PassengerCorridors[i]=new CityPoint(input.ReadDouble(),input.ReadDouble());
            }
            if(island)
            {
                if(input.BaseStream.ReadByte()!=-1)throw new InvalidDataException("island chart length");
            }
            else
            {
                using var separate=archived?null:new BinaryReader(File.OpenRead(Path.Combine(folder,"coast-15.bin")));
                ((CityViewTerrain)site.Terrain).LoadOffshoreBanks(separate??input);
            }
            var result=CityViewBuilder.Grow(site,"Offshore "+key,plan);
            if(result.Error!=null)throw new InvalidDataException("archived harbour replay failed",result.Error);
            return result;
        }
    }
}
#endif
