using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // What the mod reads off WorldBox's kingdom data for a realm's past (the history entry, NationWiki): its rulers in
    // order and its former names. Here the rulers come from the world's annals (founding, accession, new dynasty);
    // a realm that broke away is written down by its city, so its founder is not known when someone followed him.
    // Former names are not kept here: none.
    public sealed partial class Realm
    {
        public List<LeaderEntry> past_rulers
        {
            get
            {
                var result = new List<LeaderEntry>();
                if (World == null) return result;
                foreach (AnnalEntry entry in World.Annals.Entries)
                {
                    if (entry.A != Id) continue;
                    bool founding = entry.Kind == AnnalKind.RealmFounded;
                    if (!founding && entry.Kind != AnnalKind.Accession && entry.Kind != AnnalKind.NewDynasty) continue;
                    if (result.Count > 0) result[result.Count - 1].timestamp_end = entry.Month;
                    Person person = entry.B >= 0 && entry.B < World.People.Count ? World.People[entry.B] : null;
                    result.Add(new LeaderEntry { id = person?.Id ?? -1, name = person?.FullName() ?? "", color_id = ColorId, timestamp_ago = entry.Month });
                }
                return result;
            }
        }

        // Rulers in all: those in the annals, and the founder of a realm that broke away when someone followed him.
        public int total_kings
        {
            get
            {
                if (World == null) return 0;
                int count = 0;
                bool founded = false;
                foreach (AnnalEntry entry in World.Annals.Entries)
                {
                    if (entry.A != Id) continue;
                    if (entry.Kind == AnnalKind.RealmFounded) founded = true;
                    if (entry.Kind == AnnalKind.RealmFounded || entry.Kind == AnnalKind.Accession || entry.Kind == AnnalKind.NewDynasty) count++;
                }
                return founded || count == 0 ? count : count + 1;
            }
        }

        public List<NameEntry> past_names => null;

        // When the present ruler took the throne (the base game's timestamp_king_rule): the latest founding, accession or
        // new dynasty in the annals; -1 when the annals have none.
        public double timestamp_king_rule
        {
            get
            {
                if (World == null) return -1d;
                double since = -1d;
                foreach (AnnalEntry entry in World.Annals.Entries)
                    if (entry.A == Id && (entry.Kind == AnnalKind.RealmFounded || entry.Kind == AnnalKind.Accession || entry.Kind == AnnalKind.NewDynasty))
                        since = entry.Month;
                return since;
            }
        }
    }

    // One ruler of a realm, as WorldBox keeps them on the kingdom: when he came to the throne and when it passed on.
    public sealed class LeaderEntry
    {
        public long id;
        public int color_id;
        public string name;
        public double timestamp_ago;
        public double timestamp_end;
    }

    // A former name, as WorldBox keeps them.
    public readonly struct NameEntry
    {
        public readonly string name;
        public readonly double timestamp;
        public NameEntry(string name, double timestamp) { this.name = name; this.timestamp = timestamp; }
    }
}
