using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace Orbis.Flat
{
    // Plate-tectonic bed (FlatTectonics), fluvial erosion (FlatErosion), then water, climate and facts.
    public static class FlatGenerator
    {
        public static IReadOnlyList<TerrainPreset> ProceduralPresets { get; } = Array.AsReadOnly(new[] {
            TerrainPreset.Continents, TerrainPreset.Archipelago, TerrainPreset.GreatContinent, TerrainPreset.InlandSea
        });
        static float Smooth(float x){x=FMath.Clamp(x,0,1);return x*x*(3-2*x);}
        // Depth is a genuine sea-bed elevation source. Continental shelves slope
        // into basins; independent coherent ridge/trench fields add local relief.
        public static float OceanDepth(float continent,float ridge,float trench)
        {
            float offshore=Math.Max(0,-continent);
            float shelf=18+240*Smooth(offshore/.055f);
            float basin=2700*Smooth((offshore-.04f)/.22f);
            float deep=Smooth((offshore-.04f)/.13f);
            return FMath.Clamp(shelf+basin-650*deep*FMath.Clamp(ridge,0,1)+620*deep*FMath.Clamp(trench,0,1),15,3900);
        }
        public static WorldData Generate(int width,int height,string seed,TerrainPreset preset,CancellationToken cancel)
            => Generate(width,height,seed,preset,cancel,null);

        public static WorldData Generate(int width,int height,string seed,TerrainPreset preset,CancellationToken cancel,byte[] earthHeights)
            => Generate(width,height,seed,preset,cancel,earthHeights,null);

        public static WorldData Generate(int width,int height,string seed,TerrainPreset preset,CancellationToken cancel,byte[] earthHeights,byte[] geographicWater,byte[] geographicRivers=null)
            => Generate(width,height,seed,preset,cancel,earthHeights,geographicWater,geographicRivers,null);

        public static WorldData Generate(int width,int height,string seed,TerrainPreset preset,CancellationToken cancel,byte[] earthHeights,byte[] geographicWater,byte[] geographicRivers,ExoPlaSimPlanetConfig planetClimate)
        {
            cancel.ThrowIfCancellationRequested();
            if(preset == TerrainPreset.Earth && (earthHeights == null || earthHeights.LongLength != (long)width*height*sizeof(short)))
                throw new ArgumentException("地球高程数据缺失或与地图大小不符。", nameof(earthHeights));
            var w=new WorldData(width,height,seed,preset);
            var parallel=FlatWorkerPolicy.GenerationOptions(cancel);
            if(preset == TerrainPreset.Earth)
            {
                FlatGenerationProgress.Report(0.08f,"读取地球全球高程、海湖与河道基准资料…");
                if(geographicWater!=null)
                {
                    w.WaterReference=FlatWaterReference.Read(width,earthHeights,geographicWater);
                    w.UsesSurveyedLakeBeds=w.WaterReference.UsesSurveyedLakeBeds;
                    w.UsesSurveyedStraits=w.WaterReference.UsesSurveyedStraits;
                    w.UsesGlobalStraits=w.WaterReference.UsesGlobalStraits;
                }
                if(geographicRivers!=null)w.RiverReference=FlatEarthRiverReference.Read(geographicRivers);
                FlatGenerationProgress.Report(0.24f,"多线程解码地球陆地与海床高程网格…");
                bool usesSurveyedLakes=w.UsesSurveyedLakeBeds;
                var waterRef=w.WaterReference;
                int outOfRange=0;
                Parallel.For(0,height,parallel,y=>
                {
                    int source=(height-1-y)*width*2;
                    for(int x=0;x<width;x++,source+=2)
                    {
                        short metres=unchecked((short)(earthHeights[source] | earthHeights[source+1]<<8));
                        if(metres < HeightBands.MinimumBed || metres > HeightBands.MaximumBed)
                        {
                            Interlocked.Exchange(ref outOfRange,1);
                            return;
                        }
                        int tile=y*width+x;
                        w.Elevation[tile]=usesSurveyedLakes?waterRef.OriginalBed(tile):metres;
                    }
                });
                if(outOfRange!=0)throw new ArgumentException("地球高程超过游戏支持的范围。", nameof(earthHeights));
            }
            else
            {
                FlatGenerationProgress.Report(0.06f,"多线程合成构造板块、微陆块与海沟造山带…");
                w.Tectonics=FlatTectonics.Build(w,cancel);
                FlatGenerationProgress.Report(0.22f,"多线程演化河流下切、裂谷盆地与山坡扩散…");
                FlatErosion.Apply(w,cancel);
                FlatGenerationProgress.Report(0.45f,"多线程雕琢冰川峡湾、冰蚀湖群与热带珊瑚礁…");
                GlebaPlanetGeomorphology.Apply(w,cancel);
            }
            w.PlanetClimate=planetClimate;
            Rebuild(w,cancel);return w;
        }
        public static void Rebuild(WorldData w,CancellationToken cancel)
        {
            FlatGenerationProgress.Report(0.50f,"识别全球大洋盆地与海岸距离场…");
            DetectWater(w,cancel);
            // An unchanged surveyed bed resolves lake stages from the survey and spill heights.
            // Only modelled basins need provisional rainfall before their evaporating area is known.
            bool modelLakeSupply=FlatBasinStorage.NeedsWaterBalance(w,cancel);
            if(modelLakeSupply)
            {
                FlatGenerationProgress.Report(0.54f,"多线程计算全球海洋环流、风带与十二月气候…");
                FlatClimate.Build(w,cancel);
            }
            FlatGenerationProgress.Report(modelLakeSupply?0.66f:0.52f,"求解全球汇水网络、内流湖泊与溢流通道…");
            bool lakesChanged=FlatHydrology.BuildDrainage(w,cancel,modelLakeSupply);
            if(!modelLakeSupply||lakesChanged)
            {
                FlatGenerationProgress.Report(modelLakeSupply?0.71f:0.54f,"按湖盆蒸发面积求解全球气候与水汽输送…");
                FlatClimate.Build(w,cancel);
            }
            FlatGenerationProgress.Report(0.76f,"汇算全球逐月河道流量与入海径流…");
            var discharge=FlatHydrology.RouteRainfall(w,cancel);
            FlatGenerationProgress.Report(0.80f,"多线程合成生态群系、土壤基岩与河曲岸线…");
            FlatTerrainAnalysis.Build(w,cancel,true,riverDischarge:discharge);
            FlatGenerationProgress.Report(0.86f,"沿海岸、山脊与流域划分自然省份…");
            if(w.NaturalProvinces==null)w.NaturalProvinces=NaturalProvinceMap.Build(w,cancel);
            else
            {
                w.NaturalProvinces.ReconcileAfterRebuild(w,cancel);
                // Explicit recomputation can follow edits to the bed or climate inputs.
                // Commit the existing IDs even when no boundary moved during the solve.
                w.LegacyProvinceRevision=null;
            }
            FlatGenerationProgress.Report(0.88f,"校验聚落适居地与地形修订…");
            ReconcileSettlements(w);
            w.TerrainRevision++;w.MarkAllDirty();
        }
        static void DetectWater(WorldData w,CancellationToken cancel)
        {
            var ocean=FlatOcean.Find(w,cancel);var q=new Queue<int>();
            for(int i=0;i<w.Count;i++)
            {
                if((i&4095)==0)cancel.ThrowIfCancellationRequested();
                w.Water[i]=WaterKind.Land;w.WaterLevel[i]=w.Elevation[i];w.CoastDistance[i]=ushort.MaxValue;
                if(ocean[i]){w.Water[i]=HeightBands.Ocean(w.Elevation[i]);w.WaterLevel[i]=0;w.CoastDistance[i]=0;q.Enqueue(i);}
                else if(w.WaterReference!=null)
                {
                    short stage=w.WaterReference.At(i);
                    if(stage>=w.Elevation[i]){w.Water[i]=WaterKind.Lake;w.WaterLevel[i]=stage;}
                }
            }
            while(q.Count>0)
            {
                int i=q.Dequeue();int dist=Math.Min(65534,w.CoastDistance[i]+1);
                for(int d=0;d<4;d++){int n=w.SphereNeighbor(i,d);if(n>=0&&w.CoastDistance[n]>dist){w.CoastDistance[n]=(ushort)dist;q.Enqueue(n);}}
            }
        }
        static void ReconcileSettlements(WorldData w)
        {
            // A terrain edit must not delete people silently or allow cities under the sea.
            for(int i=0;i<w.Count;i++)
            {
                if(w.Buildings[i]==Structure.Bridge&&((w.Water[i]!=WaterKind.River&&w.Water[i]!=WaterKind.Lake)||w.WaterLevel[i]-w.Elevation[i]>100))
                    w.Buildings[i]=Structure.None;
            }
            for(int i=0;i<w.Count;i++)if(!w.Habitable(i))
            {
                if(w.Owner[i]>=0&&w.Owner[i]<w.Nations.Count)w.Nations[w.Owner[i]].Refuges+=w.Population[i];
                w.Population[i]=0;
                if(w.Buildings[i]!=Structure.Bridge)w.Buildings[i]=Structure.None;
            }
            // Use the same membership changes as a brush stroke. Unaffected old coastal
            // holdings remain in place, and displaced populations have been evacuated above.
            FlatSimulation.ReconcileProvinceOwnership(w,w.NaturalProvinces.LastChangedTiles);
            for(int n=0;n<w.Nations.Count;n++)
            {
                var civ=w.Nations[n];int best=civ.Capital;
                if(!w.Habitable(best)||w.Owner[best]!=n)
                {
                    best=-1;
                    for(int i=0;i<w.Count;i++)if(w.Owner[i]==n&&w.Habitable(i)&&(best<0||w.Population[i]>w.Population[best]))best=i;
                }
                civ.Capital=best;
                if(best>=0){w.Population[best]+=(float)civ.Refuges;civ.Refuges=0;w.Buildings[best]=Structure.Settlement;}
            }
        }
    }
}
