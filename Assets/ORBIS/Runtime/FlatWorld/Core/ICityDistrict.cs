namespace Orbis.Flat
{
    // Engine-independent read-only view used by the background street planner.
    // Only street layouts attached to actual holdings supply a district.
    public interface ICityDistrict
    {
        bool Contains(double east,double north);
        bool ContainsDisc(double east,double north,double radius);
        double RadiusAt(int era);
    }
}
