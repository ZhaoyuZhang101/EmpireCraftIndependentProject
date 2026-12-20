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
        }

        public static int[] GetGrowthSteps(this City city) =>
            city != null && ExtensionManager<City, CityExtraData>._table.TryGetValue(city, out var data) ? data.city_growth_steps : null;

        public static void SetGrowthSteps(this City city, int[] steps)
        {
            if (city != null) city.GetOrCreate().city_growth_steps = steps;
        }
    }
}
