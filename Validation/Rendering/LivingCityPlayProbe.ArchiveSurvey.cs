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
        internal void BindArchivedChannels(TownSettlement town)=>CaptureChannels(town);
    }

    internal sealed partial class CityMapLayer
    {
        // trainDelta27 wrote separate terrain, trunk and census inputs for
        // the preview and the live research run. Replaying those inputs at
        // 03f6228a supplied Graph.Encode() immediately before Railway() and
        // the public street, side, displacement and hall of its station.
        // No rails, reaches, tunnels, buildings or service results are saved.
        static Dictionary<(int town,bool live),byte[]> islandSurveys;

        internal static void LoadStationSurveys()
        {
            var records=new Dictionary<(int,bool),byte[]>();
            using var file=File.OpenRead(Path.Combine(Application.dataPath,"ORBIS","Editor","IslandRailSurveys.bytes"));
            using var zip=new GZipStream(file,CompressionMode.Decompress);
            using var bytes=new MemoryStream();
            zip.CopyTo(bytes);
            bytes.Position=0;
            using var reader=new BinaryReader(bytes);
            if(reader.ReadInt32()!=0x52534C31 || reader.ReadInt32()!=6)
                throw new InvalidDataException("island survey version");
            for(int i=0;i<6;i++)
            {
                int id=reader.ReadInt32();
                bool live=reader.ReadBoolean();
                long from=bytes.Position;
                for(int part=0;part<2;part++)
                {
                    int length=reader.ReadInt32();
                    if(length<1 || length>100000)throw new InvalidDataException("island survey section");
                    bytes.Position+=length;
                }
                long size=bytes.Position-from+5*sizeof(double)+1;
                bytes.Position=from;
                var record=reader.ReadBytes((int)size);
                if(record.Length!=size)throw new EndOfStreamException();
                records.Add((id,live),record);
            }
            if(bytes.Position!=bytes.Length)throw new InvalidDataException("island survey length");
            islandSurveys=records;
        }

        internal static void ReleaseStationSurveys()=>islandSurveys=null;

        static partial void ReadStationSurvey(TownSite site,TownSettlement town,CitySite plan,bool live)
        {
            if(islandSurveys==null || !TownSiteCatalog.HistoricalRailScale ||
                plan.PassengerCorridors==null || site.Key is not (5 or 28 or 53))return;
            if(site.District!=null)throw new InvalidOperationException("archived streets applied to a district");
            using var input=new BinaryReader(new MemoryStream(islandSurveys[(site.Key,live)],false));
            int terrain=input.ReadInt32();
            var source=CityViewTerrain.ReadCoastalSurvey(input,plan.Seed,plan.Form);
            int calls=input.ReadInt32();
            if(calls<1 || calls>256)throw new InvalidDataException("island census");
            // Keep the active campaign's own growth ledger and timetable.
            input.BaseStream.Position+=calls*8;
            int count=input.ReadInt32();
            if(count!=2 || count!=plan.PassengerCorridors.Length)
                throw new InvalidDataException("changed island timetable");
            CityPoint Point()=>new CityPoint(input.ReadDouble(),input.ReadDouble());
            for(int i=0;i<count;i++)
            {
                var approach=Point();
                if(!Array.Exists(plan.PassengerCorridors,p=>(p-approach).Length<.01))
                    throw new InvalidDataException("changed island approach "+site.Key);
            }
            if(input.BaseStream.Position!=terrain+4)throw new InvalidDataException("island terrain length");
            ((CityViewTerrain)source.Terrain).BindArchivedChannels(town);
            plan.Terrain=source.Terrain;
            plan.Trunks.Clear();plan.Trunks.AddRange(source.Trunks);
            var streets=input.ReadBytes(input.ReadInt32());
            plan.ArchivedRailPlot=(streets,Point(),Point(),input.ReadDouble(),input.ReadBoolean());
        }
    }
}
#endif
