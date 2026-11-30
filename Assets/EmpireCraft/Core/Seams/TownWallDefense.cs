using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    public readonly struct TownWallContact
    {
        // South, east, north, west in the settlement's surveyed ground frame.
        // A force first recorded on the seat itself may have no known approach (-1).
        public readonly int Side, RealmId;
        public readonly long CorpsId;
        internal TownWallContact(int side, int realmId, long corpsId)
        { Side = side; RealmId = realmId; CorpsId = corpsId; }
    }

    public static partial class CorpsArmSystem
    {
        // Looking at a legacy formation must not assign its arm or issue equipment.
        internal static bool RecordedAircraft(int arm) => Specs.TryGetValue((Arm)arm, out var spec) && spec.Flies;
    }

    public static partial class CityExtension
    {
        public sealed class TownWallPost
        {
            public int site_key, tier, watch;
        }

        public partial class CityExtraData
        {
            // Tile -> local fortification and its assigned watch. Older saves omit the field.
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public Dictionary<int,TownWallPost> town_wall_posts;
        }

        public static Realm GetTileZoneOccupier(this City city, Cell tileZone)
        {
            var world = EmpireWorld.Current;
            if (tileZone == null || tileZone.World != world || city == null || city.World != world ||
                !ExtensionManager<City,CityExtraData>._table.TryGetValue(city, out var data)) return null;
            var owners = data.OccupiedZoneOwners;
            if (owners != null && owners.Count > 0)
                return owners.TryGetValue(tileZone.Index, out long key) ? world.RealmByKey(key) : null;
            // Earlier saves can have the occupation lists without their reverse index.
            if (data.OccupiedStatus != null)
                foreach (var occupied in data.OccupiedStatus)
                    if (occupied.Value != null && occupied.Value.Contains(tileZone.Index)) return world.RealmByKey(occupied.Key);
            return null;
        }
    }

    public static class TownWallDefense
    {
        static bool IsSite(EmpireWorld world, City city, int key, int tile)
        {
            if (world == null || world.PendingPortedState != null || city == null || !city.Alive ||
                world.CityByKey(city.Id) != city || (uint)tile >= world.Map.Count || world.TileCity[tile] != city.Id)
                return false;
            if (key >= 0) return key == city.Id && tile == city.Tile;
            var rural = key == int.MinValue ? null : RuralSettlementSystem.ById(-key);
            return rural != null && !rural.fort && rural.ruined_at < 0 && tile != city.Tile &&
                   rural.x == tile % world.Width && rural.y == tile / world.Width;
        }

        public static void Sync(City city, int siteKey, int tile, int completedTier, int infantry)
        {
            if (!IsSite(EmpireWorld.Current, city, siteKey, tile)) return;
            var data = ExtensionManager<City,CityExtension.CityExtraData>.GetOrCreate(city, true);
            int tier = Math.Max(0, Math.Min(3, completedTier)), watch = Math.Max(0, Math.Min(12, infantry));
            if (tier == 0 || watch == 0)
            {
                if (data?.town_wall_posts?.Remove(tile) == true && data.town_wall_posts.Count == 0) data.town_wall_posts = null;
                return;
            }
            data ??= city.GetOrCreate();
            var posts = data.town_wall_posts ??= new Dictionary<int,CityExtension.TownWallPost>();
            if (!posts.TryGetValue(tile, out var post) || post == null) posts[tile] = post = new CityExtension.TownWallPost();
            post.site_key = siteKey; post.tier = tier; post.watch = watch;
        }

        public static bool TryGetContact(City city, int siteKey, int tile, out TownWallContact contact)
        {
            contact = default;
            var world = EmpireWorld.Current;
            if (!IsSite(world, city, siteKey, tile) || world.LiveWars.Count == 0) return false;
            var site = world.CellAt(tile);
            var controller = FrontSystem.Controller(site);
            if (controller == null) return false;
            int nearest = int.MaxValue;
            float strongest = 0;
            foreach (var realm in world.LiveRealms)
            {
                if (realm == controller || !realm.Alive ||
                    !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm, out var record) ||
                    record.corps == null) continue;
                foreach (var corps in record.corps)
                {
                    // A sector may cover a capital and multiple villages. A marching
                    // counter or an order elsewhere in that sector isn't an assault on this site.
                    if (corps == null || corps.id < 0 || corps.kingdom_id != realm.Id || corps.task != "attack" || corps.sector_city_id != city.Id ||
                        corps.target_zone_id != tile || corps.embarked || !(corps.strength >= 1) || !(corps.org > 0) ||
                        (uint)corps.zone_id >= world.Map.Count || CorpsArmSystem.RecordedAircraft(corps.arm)) continue;
                    var at = world.CellAt(corps.zone_id);
                    // The campaign can advance only ground with a spearhead on it or beside it.
                    int distance = (int)CorpsSystem.ZoneDistance(at, site);
                    if (distance > 1 || distance > nearest || at.IsWater || !Hostile(realm,controller)) continue;
                    if (distance == nearest && (corps.strength < strongest ||
                        corps.strength == strongest && corps.id >= contact.CorpsId)) continue;
                    nearest = distance; strongest = corps.strength;
                    var from = distance != 0 ? at : world.CellAt(corps.previous_zone_id);
                    contact = new TownWallContact(Gate(site, from), realm.Id, corps.id);
                }
            }
            return nearest != int.MaxValue;
        }

        static bool Hostile(Realm a, Realm b)
        {
            if (a.IsAtWarWith(b)) return true;
            // GetEmpireID() normally opens the realm's accounts. A sighting reads the
            // same political affiliation without opening an account or creating a record.
            Realm Side(Realm realm)
            {
                if (AncientWarfareCompatibility.Owns(realm) ||
                    !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm,out var record)) return realm;
                var core = EmpireWorld.Current.Empires.Get(record.EmpireID)?.CoreKingdom;
                return core != null && core.Alive && !AncientWarfareCompatibility.Owns(core) ? core : realm;
            }
            Realm sa = Side(a), sb = Side(b);
            return sa != sb && (sa.IsAtWarWith(sb) || a.IsAtWarWith(sb) || sa.IsAtWarWith(b));
        }

        static int Gate(Cell site, Cell from)
        {
            if (from == null || from == site) return -1;
            int dx = from.X - site.X, dy = from.Y - site.Y, width = site.World.Width;
            if (dx > width / 2) dx -= width;
            if (dx < -width / 2) dx += width;
            if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1) return -1;
            return Math.Abs(dx) > Math.Abs(dy) ? (dx > 0 ? 1 : 3) : (dy > 0 ? 2 : 0);
        }

        internal static float BattleFactor(City city, Cell target)
        {
            if (city == null || target == null ||
                !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city, out var data) ||
                data.town_wall_posts == null || !data.town_wall_posts.TryGetValue(target.Index, out var post) || post == null ||
                post.tier <= 0 || post.watch <= 0 || FrontSystem.Controller(target) != city.Realm ||
                !TryGetContact(city, post.site_key, target.Index, out _)) return 1f;
            // Post assignments improve the real defending force (or existing militia).
            // Six guards exhaust the bonus; the front handles breaching and casualties once.
            return 1f + Math.Min(6, post.watch) * (.015f + .005f * Math.Min(3,post.tier));
        }
    }

    public static partial class RuralSettlementSystem
    {
        public static float FortFactor(City city, Cell zone)
        {
            float factor = TownWallDefense.BattleFactor(city,zone);
            if (All.Count == 0 || city?.Zones == null || zone == null) return factor;
            int best = 0;
            foreach (Cell part in CityDistricts.ZonesOf(city, zone))
                foreach (RuralSettlement settlement in InZone(part))
                    if (settlement.fort && settlement.ruined_at < 0d) best = Math.Max(best, Math.Max(1, Math.Min(3, settlement.size)));
            return Math.Max(factor, 1f + .3f * best);
        }
    }
}
