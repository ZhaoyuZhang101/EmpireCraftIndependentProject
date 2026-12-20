using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Stage is the one-based chapter of the city's history. The renderer and
    // the save still use the original six technical eras, including the
    // boundary at which two consecutive chapters share a kit of buildings.
    public sealed class CityChronicle
    {
        static readonly string[] Stages =
        {
            "水源营地", "渡口集市", "筑城立坊", "城外关厢", "商港工坊",
            "铁路与环路", "轨交商务区", "多核都会"
        };
        static readonly string[] Styles =
        {
            "因地制宜", "长安／北京", "伦敦／巴黎", "江户／东京", "新阿姆斯特丹／纽约"
        };
        // Same 20% census intervals as the live city survey. Each later
        // preview extends the exact previous sequence of Grow calls, including
        // the first survey in a new era at the preceding chapter's census.
        static readonly int[] EndStep = { 2, 5, 17, 21, 25, 30, 33, 36 };
        static readonly int[] Eras = { 0, 1, 2, 3, 3, 4, 5, 5 };
        public const int StageCount = 8;
        public static string StageName(int stage) => Stages[Math.Clamp(stage,1,StageCount)-1];
        public static string StyleName(MetropolitanStyle style) => Styles[(byte)style<Styles.Length ? (int)style : 0];
        public static int EraFor(int stage) => Eras[Math.Clamp(stage,1,StageCount)-1];
        public static int StageFor(int era,int population) => era switch
        {
            <=0 => 1, 1 => 2, 2 => 3, 3 => population<30000 ? 4 : 5,
            4 => 6, _ => population<270000 ? 7 : 8
        };

        public static List<(int era,int population)> Plan(int stage)
        {
            stage=Math.Clamp(stage,1,StageCount);
            int final=EndStep[stage-1];
            var plan=new List<(int era,int population)>(final+6);
            for(int i=0;i<stage;i++)
            {
                int first=i==0 ? 0 : EndStep[i-1]+(Eras[i]==Eras[i-1]?1:0);
                for(int k=first;k<=EndStep[i];k++)
                    plan.Add((Eras[i],(int)Math.Round(600*Math.Pow(1.2,k))));
            }
            return plan;
        }

        // Preview never edits the settlement, growth ledger, survey or paid
        // contracts. In particular it must not call the live population setter.
        public static CitySite Preview(CitySite source, MetropolitanStyle style) => Copy(source,style,true);

        internal static CitySite Copy(CitySite source,MetropolitanStyle style,bool preview)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            if((byte)style>=Styles.Length)style=MetropolitanStyle.Auto;
            var site=new CitySite
            {
                Centre=source.Centre, Seed=source.Seed, Terrain=source.Terrain, Soil=source.Soil,
                FoundingSizes=preview?null:source.FoundingSizes,
                HalfExtent=source.HalfExtent, FoundingScale=source.FoundingScale, IsCapital=source.IsCapital, CapitalPlot=source.CapitalPlot,
                RuralStage=preview?-1:source.RuralStage, Trade=preview?CountryTrade.None:source.Trade,
                Twins=preview ? Array.Empty<CityTwinJoin>() : source.Twins,
                PassengerCorridors=preview?null:source.PassengerCorridors,
                Style=style, Form=style switch
                {
                    MetropolitanStyle.Imperial=>CityForm.Grid,
                    MetropolitanStyle.Boulevards=>CityForm.Radial,
                    MetropolitanStyle.CastleRail or MetropolitanStyle.Manhattan=>CityForm.Organic,
                    _=>source.Form
                }
            };
            foreach(var trunk in source.Trunks)
                site.Trunks.Add(preview?(CityPoint[])trunk.Clone():trunk);
            return site;
        }

        readonly CityGrowth city;
        internal CityChronicle(CityGrowth city) { this.city=city; }
        public int Stage => StageFor(city.Era,city.Population);
        public MetropolitanStyle Style => city.Site.Style;
        public CityPoint Axis { get; internal set; } = new CityPoint(0,1);
        public CityPoint? Port { get; internal set; }
        internal CityPoint Bank;
        // Chosen once against the original streets, including clearance for
        // the future road widths, before growth moves to the outer suburbs.
        public CityPoint? Seat { get; internal set; }
        internal CityPoint SeatAxis;
        internal double SeatWidth,SeatDepth;
        public readonly List<CityPoint> Heritage = new List<CityPoint>();
        public readonly List<CityStreetWallPlan.Portal> Relics = new List<CityStreetWallPlan.Portal>();
        internal readonly List<CityPreservedGate> ReservedGates = new List<CityPreservedGate>();
        public readonly List<CityPoint> Centres = new List<CityPoint>();
        public readonly List<CityPoint> Stops = new List<CityPoint>();
        public readonly List<CityPoint> Park = new List<CityPoint>();
        public readonly List<List<CityPoint>> RingRoads = new List<List<CityPoint>>();
        public readonly List<List<CityPoint>> Transit = new List<List<CityPoint>>();
    }

    public sealed partial class CityGrowth
    {
        CityChronicle chronicle;
        public CityChronicle Chronicle => chronicle ??= new CityChronicle(this);
        bool Themed => Site.Style!=MetropolitanStyle.Auto && !Site.UnwalledVillage && Contracts==null;

        public bool IsHistoric(CityPoint p)
        {
            if(!Themed)return false;
            if(Palace!=null && CityGeometry.Contains(Palace,p))return true;
            if(Chronicle.Seat is CityPoint seat && CityPoint.Distance(p,seat)<32)return true;
            foreach(var gate in Chronicle.Heritage)
                if(CityPoint.Distance(p,gate)<42)return true;
            return false;
        }

        public bool IsBusinessCentre(CityPoint p)
        {
            if(!Themed || Era<5 || Field.Has(p,CityField.Core|CityField.Park) || IsHistoric(p))return false;
            for(int i=0;i<Chronicle.Centres.Count;i++)
                if(CityPoint.Distance(Chronicle.Centres[i],p)<CbdRadius*(i==0?1:.68))return true;
            return false;
        }
    }
}
