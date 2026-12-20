namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain : ICitySurveyMargin
    {
        bool ICitySurveyMargin.Excluded(double x,double y) => Ground(x,y)==Occupied && !StreetGround.IsWater(x,y);
    }
}
