using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Byte layout shared with FlatParchmentStatus.cginc.
    [Flags]
    public enum ParchmentBorderState : byte
    {
        None = 0, Fealty = 1, Ally = 2, Enemy = 4, Disaster = 8, Plague = 16
    }

    public sealed class ParchmentBorderStates
    {
        // One byte per visible political entity. Region zero is always unclaimed.
        public byte[] Entries { get; private set; } = Array.Empty<byte>();
        public ParchmentBorderState Present { get; private set; }
        public ParchmentPoliticalMap Source { get; private set; }
        ParchmentPoliticalMap.Region lastSelection;
        float nextCheck;
        byte[] next = Array.Empty<byte>();
        readonly HashSet<Realm> selectedRealms = new();
        readonly Dictionary<long, long> parents = new();

        public bool Poll(ParchmentPoliticalMap map, ParchmentPoliticalMap.Region selection,
            float now, bool navigating, out bool changed)
        {
            changed = false;
            if (Source == map && lastSelection == selection && (map == null || navigating || now < nextCheck)) return false;
            // The simulation may republish a new index during a wheel gesture. Treat it as the same
            // selection, but do not apply the previous table of ink IDs to the new index.
            if (navigating && Source != null && map != null && lastSelection?.Entity == selection?.Entity &&
                Source.World == map.World && Source.Level == map.Level && Source.Hierarchy?.FocusRealmId == map.Hierarchy?.FocusRealmId)
                return false;
            Source = map;
            lastSelection = selection;
            nextCheck = now + 1f;
            changed = Refresh(map, selection);
            return true;
        }

        internal bool Refresh(ParchmentPoliticalMap map, ParchmentPoliticalMap.Region selection)
        {
            var seat = selection?.Entity as City;
            var realm = selection?.Entity as Realm ?? seat?.Realm;
            if (map == null || realm?.Alive != true || realm.World != map.World ||
                (map.Level == ParchmentLevel.Cities
                    ? seat?.Alive != true || map.ForCity(seat.Id) != selection
                    : (map.Level != ParchmentLevel.Domains && map.Level != ParchmentLevel.Realms) || map.ForRealm(realm) != selection))
            {
                selectedRealms.Clear();
                parents.Clear();
                if (Present == 0) return false;
                Present = 0;
                Array.Clear(Entries, 0, Entries.Length);
                return true;
            }
            int count = map.RegionCount + 1;
            if (next.Length != count) next = new byte[count];
            else Array.Clear(next, 0, count);
            var world = map.World;
            selectedRealms.Clear();
            selectedRealms.Add(realm);
            if (map.Hierarchy != null)
                foreach (long member in map.Hierarchy.GetRepresentativeMembers(realm.Key))
                    if (world.RealmByKey(member) is Realm live) selectedRealms.Add(live);

            foreach (var war in world.LiveWars)
            {
                if (war?.Alive != true) continue;
                if (ContainsSelection(war.Attackers)) MarkRealms(war.Defenders, ParchmentBorderState.Enemy);
                if (ContainsSelection(war.Defenders)) MarkRealms(war.Attackers, ParchmentBorderState.Enemy);
            }
            foreach (var alliance in world.LiveAlliances)
                if (alliance?.Alive == true && ContainsSelection(alliance.Members))
                    MarkRealms(alliance.Members, ParchmentBorderState.Ally);
            if (map.Hierarchy == null) AW3VassalMapResolver.ReadSuzerains(world, parents);
            foreach (var subject in world.LiveRealms)
            {
                if (subject?.Alive != true) continue;
                long parent = map.Hierarchy != null ? map.ParentOf(subject.Key) :
                    parents.TryGetValue(subject.Key, out long key) ? key : -1;
                var lord = world.RealmByKey(parent);
                if (lord == null) continue;
                if (selectedRealms.Contains(lord)) MarkRealm(subject, ParchmentBorderState.Fealty);
                if (selectedRealms.Contains(subject)) MarkRealm(lord, ParchmentBorderState.Fealty);
            }
            foreach (var city in world.Cities)
            {
                if (city?.Alive != true) continue;
                var record = city.GetOrCreate(true);
                if (record == null || record.disaster_level < DisasterSystem.Minor || record.disaster_level > DisasterSystem.Major ||
                    !(world.Month < record.disaster_until)) continue;
                MarkCity(city, record.disaster_kind == "pestilence" ? ParchmentBorderState.Plague : ParchmentBorderState.Disaster);
            }
            // City.People itself filters the same living-person list. Visit it once for every city combined.
            foreach (var resident in world.Living)
                if (resident?.Alive == true && resident.City?.Alive == true && resident.HasTrait("plague"))
                    MarkCity(resident.City, ParchmentBorderState.Plague);

            bool changed = Entries.Length != count;
            Present = 0;
            for (int i = 1; i < count; i++)
            {
                var state = (ParchmentBorderState)next[i];
                // An aggregated domain can contain allies and enemies. War takes the diplomatic stroke;
                // separate inner lines preserve simultaneous disaster and plague reports.
                if ((state & ParchmentBorderState.Enemy) != 0) state &= ~(ParchmentBorderState.Ally | ParchmentBorderState.Fealty);
                else if ((state & ParchmentBorderState.Ally) != 0) state &= ~ParchmentBorderState.Fealty;
                next[i] = (byte)state;
                Present |= state;
                if (!changed && Entries[i] != next[i]) changed = true;
            }
            if (changed) (Entries, next) = (next, Entries);
            return changed;

            void MarkRealms(List<Realm> members, ParchmentBorderState state)
            {
                foreach (var member in members) MarkRealm(member, state);
            }
            void MarkRealm(Realm target, ParchmentBorderState state)
            {
                if (target?.Alive != true || selectedRealms.Contains(target)) return;
                if (map.Level == ParchmentLevel.Cities)
                {
                    foreach (var city in target.Cities)
                        if (city?.Alive == true) Mark(map.ForCity(city.Id), state);
                }
                else Mark(map.ForRealm(target), state);
            }
            void MarkCity(City city, ParchmentBorderState state) => Mark(map.ForCityTile(city.Tile, city.Id), state);
            void Mark(ParchmentPoliticalMap.Region area, ParchmentBorderState state)
            {
                if (area != null) next[area.Ink] |= (byte)state;
            }
        }

        bool ContainsSelection(List<Realm> side)
        {
            foreach (var member in side)
                if (selectedRealms.Contains(member)) return true;
            return false;
        }
    }
}
