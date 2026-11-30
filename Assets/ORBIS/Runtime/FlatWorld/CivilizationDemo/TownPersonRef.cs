using System;

namespace Orbis.Flat
{
    // A local number is scoped to the selected settlement. Empire records use global person IDs.
    internal readonly struct TownPersonRef : IEquatable<TownPersonRef>
    {
        readonly byte source;
        public int Id { get; }
        public bool IsRecorded => source == 2;
        public bool IsValid => source != 0;
        TownPersonRef(int id, byte source)
        {
            if (id < 0) throw new ArgumentOutOfRangeException(nameof(id));
            Id = id;
            this.source = source;
        }
        public static TownPersonRef Local(int stableIndex) => new TownPersonRef(stableIndex, 1);
        public static TownPersonRef Recorded(int empirePersonId) => new TownPersonRef(empirePersonId, 2);
        public bool Equals(TownPersonRef other) => source == other.source && Id == other.Id;
        public override bool Equals(object other) => other is TownPersonRef person && Equals(person);
        public override int GetHashCode() => unchecked(Id * 397 ^ source);
        public static bool operator ==(TownPersonRef a, TownPersonRef b) => a.Equals(b);
        public static bool operator !=(TownPersonRef a, TownPersonRef b) => !a.Equals(b);
    }
}
