using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // 城郭全景 (FlatWorld/CityView): what a city's street plan needs to be the same after a reload.
    // The plan is replayed from the city's seed, so only its growth history is kept, not the streets.
    public static partial class CityExtension
    {
        public partial class CityExtraData
        {
            // [1..5] population step at which the city entered each growth stage (village, walled town,
            // grown town, early modern, metropolis), [6] the highest step reached. Older saves omit the field.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public int[] city_growth_steps;
            // The street seed survives a map rename, a dynastic suffix and a reload.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public string street_survey_name;
            // Until the seat changes, the original and current ranks agree.
            // Older saves therefore need no migration or render-time writes.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public bool? street_survey_capital;
            // Accepted housing is separate from food production. Absent on
            // worlds that have never delivered an urban infill programme.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public HousingRegister infill_housing;
        }

        public sealed class HousingRegister
        {
            public long survey;
            public int addresses, residents;
        }

        static HousingRegister HousingOf(City city) =>
            city!=null && ExtensionManager<City, CityExtraData>._table.TryGetValue(city,out var data)
                ?data.infill_housing:null;

        public static int InfillResidents(this City city)=>System.Math.Max(0,HousingOf(city)?.residents??0);
        public static int InfillAddresses(this City city)=>System.Math.Max(0,HousingOf(city)?.addresses??0);
        public static bool HasHousingSurvey(this City city,long stamp)=>stamp!=0 && HousingOf(city)?.survey==stamp;

        // Replace, never accumulate. Processing the same chart after a load,
        // a change of camera or a delayed map upload cannot create more homes.
        public static void AcceptHousing(this City city,long stamp,int addresses,int residents)
        {
            if(city==null || !city.Alive)return;
            if(stamp==0 || addresses<0 || residents<0 || (addresses==0)!=(residents==0))
                throw new System.ArgumentOutOfRangeException(nameof(residents));
            city.GetOrCreate().infill_housing=new HousingRegister
                {survey=stamp,addresses=addresses,residents=residents};
        }

        public static bool HasCapitalFoundations(this City city) =>
            city?.GetOrCreate(true)?.street_survey_capital ?? (city?.IsCapital()==true);

        // Record this before detaching the old capital or promoting its
        // successor, even if the district has never been viewed on screen.
        internal static void PreserveFoundations(this City city)
        {
            if(city!=null)city.GetOrCreate().street_survey_capital??=city.IsCapital();
        }

        public static int[] GetGrowthSteps(this City city) =>
            city != null && ExtensionManager<City, CityExtraData>._table.TryGetValue(city, out var data) ? data.city_growth_steps : null;

        public static void SetGrowthSteps(this City city, int[] steps)
        {
            if (city != null) city.GetOrCreate().city_growth_steps = steps;
        }
    }
}
