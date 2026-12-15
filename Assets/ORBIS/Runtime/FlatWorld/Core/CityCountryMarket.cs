using System;

namespace Orbis.Flat
{
    // A snapshot of the funded freight route and the share of surveyed
    // cropland already worked. No town, Unity objects or economy callbacks
    // are retained by a detached survey.
    public readonly struct CountryMarket
    {
        public readonly bool Measured;
        public readonly byte Steps, TilledQuarters;
        public CountryMarket(int steps,double cultivated)
        {
            Measured=true;
            Steps=(byte)Math.Clamp(steps,0,48);
            TilledQuarters=(byte)Math.Round(Math.Clamp(cultivated,0,1)*4);
        }
    }

    public sealed partial class ZoningAndLandValueEngine
    {
        // Small independent villages keep their plots, workplaces and
        // market lanes even when a neighbouring city changes zoning.
        void SurveyCountry(CityLayout layout,CountryMarket market)
        {
            var graph=city.Graph;
            var trade=city.Site.Trade;
            var depot=city.Site.Centre;
            bool staffed=false;
            double worked=market.TilledQuarters*.25;
            float stage=.5f+.25f*city.Site.RuralStage;
            float access=market.Steps<=0?0:1f/(1+market.Steps*.038f);
            for(int i=0;i<Parcels.Length;i++)
            {
                ref var p=ref Parcels[i];
                var lot=p.Lot=layout.Lots[i];
                p.Centre=CityGeometry.Centroid(lot.Outline);
                p.District=Districts.At(p.Centre);
                p.Use=Classify(city,lot,p.Centre,out _);
                if(trade==CountryTrade.Pasture && lot.Zone==CityZone.Park)p.Use=CivicUse.Farming;
                p.Era=(byte)city.Era;
                foreach(var b in lot.Buildings)
                {
                    p.Era=(byte)Math.Max(0,b.RuralEra);
                    if(b.VillageWork==CountryTrade.None)continue;
                    p.Use=b.VillageWork switch
                    {
                        CountryTrade.Grain or CountryTrade.Pasture=>CivicUse.Farming,
                        CountryTrade.Forest or CountryTrade.Mine=>CivicUse.Industry,
                        _=>CivicUse.Shops
                    };
                    depot=b.Centre;
                    staffed=b.Construction==0;
                    break;
                }
            }

            float Near(double d,float range)=>Sat(1-(float)d/range);
            int total=0;
            bool mine=trade==CountryTrade.Mine;
            bool timber=trade==CountryTrade.Forest;
            float cultivation=trade==CountryTrade.Grain?(float)worked:0;
            for(int i=0;i<Parcels.Length;i++)
            {
                ref var p=ref Parcels[i];
                var at=p.Centre;
                float supply=staffed?Near(CityPoint.Distance(depot,at),130):0;
                float main=0,lane=0;
                foreach(int id in graph.EdgesNear(at,at,72))
                {
                    var edge=graph.Edges[id];
                    if(!edge.Alive || edge.Class>=StreetClass.Expressway)continue;
                    double gap=CityGeometry.SegmentDistance(at,graph.PA(edge),graph.PB(edge),out _);
                    if(edge.Class==StreetClass.Trunk)main=Math.Max(main,Near(gap,72));
                    else lane=Math.Max(lane,Near(gap,40));
                }
                float green=0,shops=0;
                foreach(var other in Parcels)
                {
                    double gap=CityPoint.Distance(at,other.Centre);
                    if(other.Use is CivicUse.Shops or CivicUse.Commerce)
                        shops=Math.Max(shops,Near(gap,100));
                    // A field in the survey is not a fully planted park.
                    if(other.Lot.Zone is CityZone.Field or CityZone.Park)
                    {
                        float cover=other.Lot.Zone==CityZone.Field?.25f+.5f*cultivation:.68f;
                        green=Math.Max(green,cover*Near(gap,85));
                    }
                }
                bool preserve=p.District.Policy==DistrictPolicy.Historic && p.Use==CivicUse.Homes;
                if(preserve)p.Use=CivicUse.Heritage;
                float eco=p.District.Policy==DistrictPolicy.Eco?(float)p.District.Work/CityDistrictPlan.Complete:0;
                float shore=Near(city.Field.WaterDistanceAt(at),130);
                float planting=Sat(.17f+.75f*green+.18f*shore+.15f*eco+(timber?.21f:0));
                float cargo=access*(.43f+.31f*main+.26f*supply);
                float walk=Sat(.1f+.30f*main+.18f*lane+.18f*supply+.23f*cargo);
                float services=Sat(.1f*stage+.24f*supply+.18f*shops+.16f*cargo+.14f*cultivation);
                float localNoise=mine?.69f:timber?.48f:trade==CountryTrade.Pasture?.19f:.12f;
                float smoke=Sat((supply*(mine?.72f:timber?.24f:.05f)+.045f*cargo)*(1-.34f*planting));
                float noise=Sat((localNoise*supply+.17f*main+.085f*cargo)*(1-.46f*planting));
                float heritage=p.Use==CivicUse.Heritage?.78f:0;
                float safety=Sat(.13f+.19f*stage+.18f*services+.25f*walk-.14f*smoke);
                float value=.19f+.26f*walk+.19f*planting+.15f*services+.1f*shore+.10f*safety+
                    .13f*cargo+.09f*heritage-.18f*smoke-.09f*noise;
                p.Access=Score(walk);p.Green=Score(planting);p.Services=Score(services);p.Waterside=Score(shore);
                p.Heritage=Score(heritage);p.Noise=Score(noise);p.Pollution=Score(smoke);p.Safety=Score(safety);
                p.Value=Score(value);p.Freight=Score(cargo);total+=p.Value;
            }
            MeanValue=total/Math.Max(1,Parcels.Length);
            foreach(var edge in graph.Edges)
            {
                if(!edge.Alive || edge.Class>=StreetClass.Expressway)continue;
                float yard=Near(CityPoint.Distance((graph.PA(edge)+graph.PB(edge))*.5,depot),110);
                traffic[edge.Id]=Sat(.04f+.12f*stage+.10f*yard+.09f*cultivation*yard+
                    (edge.Class==StreetClass.Trunk?.28f:.08f)*access);
            }
        }
    }
}
