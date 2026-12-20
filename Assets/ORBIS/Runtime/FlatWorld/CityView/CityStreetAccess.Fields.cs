namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        // Field footprints remain the property of the farm. A route may
        // turn along the verge but must not cut through crops or a mill.
        internal CityParcelIndex Crops;
        void ReserveFields(CityLayout layout)
        {
            foreach(var lot in layout.Lots)
                if(lot.Zone==CityZone.Field && lot.Outline.Count>=3)
                    (Crops??=new CityParcelIndex()).Add(lot.Outline.ToArray());
        }

        // Allow for the boundary posts, a planted strip and the rounded
        // corners of the verge even when the project itself is very narrow.
        internal bool BlocksApproach(CityPoint a,CityPoint b,double radius) =>
            Parcels.BlocksApproach(a,b,radius) || Crops?.BlocksApproach(a,b,radius+CityLayout.FieldVerge)==true;

        internal CityPoint[] RoadObstacle(CityPoint a,CityPoint b,double radius) =>
            Parcels.FirstHit(a,b,radius) ?? Crops?.FirstHit(a,b,radius+CityLayout.FieldVerge);
    }
}
