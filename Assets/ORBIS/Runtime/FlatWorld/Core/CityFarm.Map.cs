using System.Collections.Generic;

namespace Orbis.Flat
{
    public enum FarmCover:byte { Survey, Soil, Seed, Leaf, Ripe }

    // A raster worker may still be painting yesterday's map while the next
    // shift sows its fields. Only publish new, immutable parcel snapshots.
    public sealed class FarmSheet
    {
        readonly Dictionary<ulong,FarmCover> parcels;
        internal readonly CityPoint Depot;
        internal FarmSheet(IReadOnlyList<FarmPlot> plots,double day,CityPoint depot)
        {
            Depot=depot;
            parcels=new Dictionary<ulong,FarmCover>(plots.Count);
            foreach(var plot in plots)
                if(plot.Tilled)parcels.Add(plot.Key,Stage(plot,day));
        }
        internal static FarmCover Stage(FarmPlot p,double day)
        {
            if(!p.Tilled)return FarmCover.Survey;
            if(!p.Planted)return FarmCover.Soil;
            double growth=p.Maturity(day);
            return growth<.17?FarmCover.Seed:growth<.81?FarmCover.Leaf:FarmCover.Ripe;
        }
        internal bool Current(FarmPlot p,double day)=>parcels.TryGetValue(p.Key,out var stage) && stage==Stage(p,day);
        public FarmCover Get(CityLot lot)=>lot.Zone==CityZone.Field && lot.Outline.Count==4 &&
            parcels.TryGetValue(FarmPlot.KeyOf(lot.Outline),out var cover)?cover:FarmCover.Survey;

        public static (byte r,byte g,byte b) Colour(FarmCover stage,bool light)=>stage switch
        {
            FarmCover.Soil => light?((byte)184,(byte)147,(byte)108):((byte)169,(byte)136,(byte)100),
            FarmCover.Seed => light?((byte)172,(byte)175,(byte)115):((byte)155,(byte)159,(byte)106),
            FarmCover.Leaf => light?((byte)153,(byte)192,(byte)110):((byte)136,(byte)175,(byte)99),
            _ => light?((byte)224,(byte)199,(byte)124):((byte)209,(byte)183,(byte)108)
        };
    }

    public sealed partial class CityFarm
    {
        FarmSheet sheet;
        public FarmSheet Map(double day)
        {
            bool developed=false;
            foreach(var p in plots)
            {
                if(!p.Tilled)continue;
                developed=true;
                if(sheet==null || !sheet.Current(p,day))return sheet=new FarmSheet(plots,day,Depot);
            }
            return developed?sheet:null;
        }
    }
}
