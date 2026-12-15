using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        // Match the 4 m inner sample grid exactly, including its half-cell
        // centres. The neighbouring settlement need not yet have a live view.
        internal CityViewTerrain(TownSite target,TownSettlement observing,IReadOnlyList<TownSite> all,int metres)
            : this(metres,target,all)
        {
            var band=new Band(metres,4);
            bands=new[]{band};
            rows=band.N;
            byte ReadAt(Vector2 v)
            {
                foreach(var border in borders)
                {
                    if(border.edge>Math.Abs(v.x)+Math.Abs(v.y))break;
                    if(Vector2.Dot(border.axis,v)>border.edge)return Occupied;
                }
                var kind=observing.TerrainProbeOverride==null ?
                    TownSettlement.SurveyTerrain(target,observing.WorkWorld,v,true) :
                    observing.SurveyTerrain(observing.Site?.LocalMetres(target.Offset(v))??v,true);
                return kind switch
                {
                    UrbanTerrainKind.River=>River, UrbanTerrainKind.SeaWater=>Sea,
                    UrbanTerrainKind.SteepSlope=>Slope, _=>Dry
                };
            }
            for(int j=0;j<band.N;j++)
                for(int i=0;i<band.N;i++)
                    band.Kind[j*band.N+i]=ReadAt(new Vector2(i*4+2-metres,j*4+2-metres));
        }
    }

    internal static partial class CityTwinSurvey
    {
        sealed class NeighbourSample
        {
            internal CityViewTerrain Ground;
            internal int Revision;
            internal WorldData World;
            internal ulong Signature;
            internal FlatTerrainFacts Facts;
            internal FlatGeographicSurface Shore;
            internal FlatRiverCurves Rivers;
        }

        // Creation happens on the main thread, before detached growth. All
        // later requests for the same seat use the same immutable survey.
        static readonly ConditionalWeakTable<TownSite,NeighbourSample> snapshots=new();
        internal static CitySite FoundingSite(TownSite site,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            var world=town.WorkWorld;
            int revision=world?.EffectiveTerrainRevision??0;
            ulong signature=1469598103934665603UL;
            foreach(var other in all)
                if(other!=null && other!=site && other.Scale>0 && site.LocalMetres(other.Location).sqrMagnitude<500*500)
                    signature=unchecked((signature^(uint)RuntimeHelpers.GetHashCode(other))*1099511628211UL);
            var sample=snapshots.GetValue(site,_=>new NeighbourSample());
            bool same=sample.Ground!=null && sample.World==world && sample.Revision==revision && sample.Signature==signature &&
                sample.Facts==world?.Facts && sample.Shore==world?.GeographicSurface && sample.Rivers==world?.Facts?.RiverCurves;
            if(!same || town.TerrainProbeOverride!=null)
            {
                if(town.TerrainProbeOverride!=null)sample=new NeighbourSample();
                sample.World=world;sample.Revision=revision;sample.Signature=signature;
                sample.Facts=world?.Facts;sample.Shore=world?.GeographicSurface;sample.Rivers=world?.Facts?.RiverCurves;
                sample.Ground=new CityViewTerrain(site,town,all,168);
            }
            return new CitySite{HalfExtent=170,Terrain=sample.Ground};
        }

        internal static CitySite VillageSite(TownSite site,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            var city=FoundingSite(site,town,all);
            city.RuralStage=site.RuralStage;
            if(site.Rural!=null)
            {
                city.Seed=CityRng.Hash(0xc81a359UL,site.Key,site.Rural.seed);
                city.Trade=(CountryTrade)EmpireCraft.Core.LivelihoodSystem.Of(site.Rural);
            }
            var near=new List<(float distance,double bearing)>();
            foreach(var other in all)
            {
                if(other==null || other==site || other.Village || other.Scale<=0)continue;
                var v=site.LocalMetres(other.Location);
                if(v.sqrMagnitude>1e-6f)near.Add((v.magnitude,Math.Atan2(v.y,v.x)));
            }
            near.Sort((a,b)=>a.distance.CompareTo(b.distance));
            double first=near.Count>0 ? near[0].bearing : (city.Seed%360)*Math.PI/180;
            double reverse=first+Math.PI+.12;
            foreach(var n in near)
                if(Math.Abs(Math.IEEERemainder(n.bearing-reverse,2*Math.PI))<.51)
                    {reverse=n.bearing;break;}
            // The second bearing must see the same RNG sequence as the live
            // map, including rejected turns far beyond this compact window.
            city.HalfExtent=CityViewTerrain.MapHalfExtent;
            city.AddTrunks(first,reverse);
            city.HalfExtent=170;
            return city;
        }
    }
}
