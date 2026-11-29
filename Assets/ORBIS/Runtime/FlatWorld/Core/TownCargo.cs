namespace Orbis.Flat
{
    public struct TownCargo
    {
        public int Wood, Grain, Fruit, Meat, Pelts;
        public bool IsEmpty => Wood == 0 && Grain == 0 && Fruit == 0 && Meat == 0 && Pelts == 0;
    }
}
