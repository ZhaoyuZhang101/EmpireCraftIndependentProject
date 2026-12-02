namespace Orbis.Flat
{
    public enum GatheringKind : byte { Fish, Stone, Gold, Iron }

    // Exact quantities taken from this physical deposit during the current work month.
    public sealed class GatheringShift
    {
        public int Month, Fish, Stone, Gold, Iron;
    }

    // Cargo is owned by the boat until its return to the dry-side store at the dock.
    public sealed class FishingFleet
    {
        public int DockTile, WaterTile, Cargo;
        public bool HasBoat;
        public double LastDay, VoyageDays;
    }

    // A work crew's outstanding trip. The source is charged once at FetchDay and
    // cargo remains here until ReturnDay, independent of camera and save slots.
    public sealed class GatheringTrip
    {
        public int Month = -1, SourceTile = -1, Target, Count;
        public double Started, WorkDay, FetchDay, ReturnDay, HomeLon, HomeLat, SourceLon, SourceLat;
        public int[] Road = System.Array.Empty<int>();
        public bool Fetched;
        public TownCargo Cargo;
    }

    public sealed class GatheringFarm
    {
        public readonly double[] Sown = { double.NaN, double.NaN, double.NaN };
    }

    public struct TownCargo
    {
        public int Wood, Grain, Fruit, Meat, Pelts, Fish, Stone, Gold, Iron;
        public bool IsEmpty => Wood == 0 && Grain == 0 && Fruit == 0 && Meat == 0 && Pelts == 0 && Fish == 0 && Stone == 0 && Gold == 0 && Iron == 0;
    }
}
