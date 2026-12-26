using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

namespace EmpireCraft.Core
{
    public readonly struct TownWallContact
    {
        // South, east, north, west in the settlement's surveyed ground frame.
        // A force first recorded on the seat itself may have no known approach (-1).
        public readonly int Side, RealmId;
        public readonly long CorpsId;
        public readonly bool HasAssaultInfantry;
        internal TownWallContact(int side, int realmId, long corpsId, bool hasAssaultInfantry)
        { Side = side; RealmId = realmId; CorpsId = corpsId; HasAssaultInfantry = hasAssaultInfantry; }
    }

    public readonly struct TownWallVolley
    {
        public readonly int Month, Section, RealmId;
        public readonly long Company;
        internal TownWallVolley(int month, int section, int realmId, long company)
        { Month = month; Section = section; RealmId = realmId; Company=company; }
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
            public ulong damage;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public TownReconstruction recovery;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public TownInvestment operations;
            public int last_volley_month = -1, last_volley_section = -1, last_volley_realm = -1;
            public long last_volley_company = -1;
            // Multi-ring progressive siege (多层城墙逐重攻克):
            // standing_rings_mask: bit 0 = Era 1 inner wall, bit 1 = Era 2 middle wall, bit 2 = Era 3 outer wall.
            // captured_rings_mask: outer rings already breached & entered by besieger_realm.
            public int standing_rings_mask;
            public int captured_rings_mask;
            public long besieger_realm = -1;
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

    public static partial class TownWallDefense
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

        public static void Sync(City city, int siteKey, int tile, int completedTier, int infantry, int standingRingsMask = 0)
        {
            if (!IsSite(EmpireWorld.Current, city, siteKey, tile)) return;
            var data = ExtensionManager<City,CityExtension.CityExtraData>.GetOrCreate(city, true);
            int mask = standingRingsMask & 7;
            if (mask == 0 && completedTier > 0) mask = 1;
            int tier = Math.Max(0, Math.Min(3, completedTier > 0 ? completedTier : mask != 0 ? 1 : 0));
            int watch = Math.Max(0, Math.Min(12, infantry));
            if (tier == 0 && mask == 0)
            {
                if (data?.town_wall_posts == null || !data.town_wall_posts.TryGetValue(tile, out var removed)) return;
                if (removed != null && removed.site_key == siteKey)
                {
                    AdoptLoss(removed);
                    removed.recovery?.Decommission(0);
                }
                if (removed != null && removed.site_key == siteKey &&
                    (removed.last_volley_month == city.World.Month || removed.recovery?.HasLoss==true))
                {
                    // A rebuild starts intact but the campaign has already spent this month's volley here.
                    removed.tier = 0; removed.watch = 0; removed.damage = 0; removed.operations = null;
                    removed.standing_rings_mask = 0; removed.captured_rings_mask = 0; removed.besieger_realm = -1;
                }
                else if (data.town_wall_posts.Remove(tile) && data.town_wall_posts.Count == 0) data.town_wall_posts = null;
                return;
            }
            data ??= city.GetOrCreate();
            var posts = data.town_wall_posts ??= new Dictionary<int,CityExtension.TownWallPost>();
            if (!posts.TryGetValue(tile, out var post) || post == null || post.site_key != siteKey)
                posts[tile] = post = new CityExtension.TownWallPost { site_key = siteKey };
            if (mask!=post.standing_rings_mask)
            {
                post.operations=null;
                AdoptLoss(post);
                post.recovery?.Decommission(mask);
            }
            post.tier = tier; post.watch = watch;
            post.standing_rings_mask = mask;
            post.captured_rings_mask &= mask;
            if (post.captured_rings_mask == 0) post.besieger_realm = -1;
            ResumeStandingWall(post);
        }

        static int EffectiveStandingMask(CityExtension.TownWallPost post)
        {
            if (post == null) return 0;
            int mask = post.standing_rings_mask & 7;
            return mask != 0 ? mask : (post.tier > 0 ? 1 : 0);
        }

        static int CountRingBits(int mask) => (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1);

        static void ValidateBesieger(City city, CityExtension.TownWallPost post)
        {
            if (post == null || post.captured_rings_mask == 0) return;
            var world = city?.World;
            if (world == null || post.besieger_realm < 0)
            {
                AdoptLoss(post);
                post.captured_rings_mask = 0;
                post.besieger_realm = -1;
                ResumeStandingWall(post);
                return;
            }
            var besieger = world.RealmByKey(post.besieger_realm);
            var controller = city.SeatCell()?.Zone is Cell seat ? FrontSystem.Controller(seat) : city.Realm;
            if (besieger == null || !besieger.Alive || controller == null || !Hostile(besieger, controller))
            {
                AdoptLoss(post);
                post.captured_rings_mask = 0;
                post.besieger_realm = -1;
                ResumeStandingWall(post);
            }
        }

        public static int StandingRingsMask(City city, int siteKey, int tile)
        {
            var post = PostAt(city, tile);
            return post != null && post.site_key == siteKey ? EffectiveStandingMask(post) : 0;
        }

        public static int CapturedRingsMask(City city, int siteKey, int tile)
        {
            var post = PostAt(city, tile);
            if (post == null || post.site_key != siteKey) return 0;
            ValidateBesieger(city, post);
            return post.captured_rings_mask & EffectiveStandingMask(post);
        }

        public static long ActiveBesiegerRealm(City city, int siteKey, int tile)
        {
            var post = PostAt(city, tile);
            if (post == null || post.site_key != siteKey) return -1;
            ValidateBesieger(city, post);
            return post.captured_rings_mask != 0 ? post.besieger_realm : -1;
        }

        // Returns the outermost standing wall era (3, 2, or 1) still holding against besiegers, or 0 if none remain.
        public static int ActiveDefenseRingEra(City city, int siteKey, int tile)
        {
            var post = PostAt(city, tile);
            if (post == null || post.site_key != siteKey) return 0;
            ValidateBesieger(city, post);
            int remaining = EffectiveStandingMask(post) & ~post.captured_rings_mask;
            if ((remaining & 4) != 0) return 3;
            if ((remaining & 2) != 0) return 2;
            if ((remaining & 1) != 0) return 1;
            return 0;
        }

        public static int RemainingRingCount(City city, int siteKey, int tile)
        {
            var post = PostAt(city, tile);
            if (post == null || post.site_key != siteKey) return 0;
            ValidateBesieger(city, post);
            return CountRingBits(EffectiveStandingMask(post) & ~post.captured_rings_mask);
        }

        public static string RingEraName(int era) => era switch
        {
            3 => "三期外郭城墙",
            2 => "二期中城墙",
            1 => "一期古垣内城",
            _ => "城垣"
        };

        public static void OnCityTransferred(City city)
        {
            if (city == null || !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city, out var data) ||
                data.town_wall_posts == null) return;
            foreach (var post in data.town_wall_posts.Values)
            {
                if (post == null) continue;
                post.operations=null;
                AdoptLoss(post);
                post.captured_rings_mask = 0;
                post.besieger_realm = -1;
                ResumeStandingWall(post);
            }
        }

        public static void ClearCapturedRings(City city, int tile)
        {
            var post = PostAt(city, tile);
            if (post == null) return;
            AdoptLoss(post);
            post.captured_rings_mask = 0;
            post.besieger_realm = -1;
            ResumeStandingWall(post);
        }

        static CityExtension.TownWallPost PostAt(City city, int tile)
        {
            if (city == null || !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city, out var data) ||
                data.town_wall_posts == null || !data.town_wall_posts.TryGetValue(tile,out var post) || post == null ||
                post.tier <= 0 || !IsSite(EmpireWorld.Current,city,post.site_key,tile)) return null;
            return post;
        }

        public static ulong DamageStages(City city, int siteKey, int tile)
        {
            var post = PostAt(city,tile);
            return post != null && post.site_key == siteKey ? post.damage : 0;
        }

        static int Stage(ulong damage, int section) => (int)((damage >> (section * 2)) & 3);

        public static int DamageStage(City city, int siteKey, int tile, int section) =>
            (uint)section < 20 ? Stage(DamageStages(city,siteKey,tile),section) : 0;

        public static bool TryGetLastVolley(City city, int siteKey, int tile, out TownWallVolley volley)
        {
            var post = PostAt(city,tile);
            if (post != null && post.site_key == siteKey && post.last_volley_month >= 0)
            {
                volley = new TownWallVolley(post.last_volley_month,post.last_volley_section,post.last_volley_realm,post.last_volley_company);
                return true;
            }
            volley = default;
            return false;
        }

        public static bool TryGetContact(City city, int siteKey, int tile, out TownWallContact contact)
        {
            contact = default;
            var world = EmpireWorld.Current;
            if (!IsSite(world, city, siteKey, tile) || world.LiveWars.Count == 0) return false;
            var site = world.CellAt(tile);
            return FindContact(city,site,DamageStages(city,siteKey,tile),out contact,out _);
        }

        static bool FindContact(City city, Cell site, ulong damage, out TownWallContact contact, out int approachedFaces)
        {
            var controller = FrontSystem.Controller(site);
            contact = default;
            approachedFaces = 0;
            if (controller == null || city.World.LiveWars.Count == 0) return false;
            int nearest = int.MaxValue;
            CorpsData best = null;
            int bestSide = -1;
            bool bestAtBreach = false;
            foreach (var realm in city.World.LiveRealms)
            {
                if (realm == controller || !realm.Alive ||
                    !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm, out var record) ||
                    record.corps == null || !Hostile(realm,controller)) continue;
                int infantryFaces = 0;
                foreach (var corps in record.corps)
                {
                    if (corps == null || corps.kingdom_id != realm.Id || !Approach(city,site,corps,out int side,out int distance)) continue;
                    bool atBreach = false;
                    if (side >= 0)
                    {
                        approachedFaces |= 1 << side;
                        if (AssaultInfantry(corps))
                        {
                            infantryFaces |= 1 << side;
                            atBreach = BreachOnFace(damage,side);
                        }
                    }
                    // The campaign lets these infantry enter from their own face even
                    // when a larger battery is firing at a different wall.
                    if (bestAtBreach && !atBreach) continue;
                    if (atBreach == bestAtBreach && !Preferred(corps,distance,best,nearest)) continue;
                    best = corps; nearest = distance; bestSide = side; bestAtBreach = atBreach;
                }
                if (best != null && best.kingdom_id == realm.Id)
                    contact = new TownWallContact(bestSide,realm.Id,best.id,bestSide >= 0 && (infantryFaces & (1 << bestSide)) != 0);
            }
            return best != null;
        }

        static bool Preferred(CorpsData corps, int distance, CorpsData best, int nearest) => best == null || distance < nearest ||
            distance == nearest && (corps.strength > best.strength || corps.strength == best.strength && corps.id < best.id);

        static bool AssaultInfantry(CorpsData corps) => !corps.militia &&
            (corps.arm == -1 || (Arm)corps.arm is Arm.Infantry or Arm.Musket or Arm.Rifle);

        static bool Approach(City city, Cell site, CorpsData corps, out int side, out int distance)
        {
            side = -1; distance = int.MaxValue;
            if (corps.InContact || corps.task != "attack" || corps.sector_city_id != city.Id || corps.target_zone_id != site.Index ||
                EffectiveStrength(corps) == 0 || CorpsArmSystem.RecordedAircraft(corps.arm)) return false;
            var at = city.World.CellAt(corps.zone_id);
            if (at == null || at.IsWater || CorpsSystem.ZoneDistance(at,site) > 1) return false;
            distance = at == site ? 0 : 1;
            side = Gate(site,distance == 0 ? city.World.CellAt(corps.previous_zone_id) : at);
            return true;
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
            var post = target == null ? null : PostAt(city,target.Index);
            if (post == null || target.World != city.World || post.watch <= 0 || FrontSystem.Controller(target) != city.Realm ||
                !FindContact(city,target,post.damage,out _,out int faces)) return 1f;
            for (int side = 0; side < 4; side++)
                if ((faces & (1 << side)) != 0 && BreachOnFace(post.damage,side)) return 1f;
            // Post assignments improve the real defending force (or existing militia).
            // Six guards exhaust the bonus; multi-ring concentric walls grant extra layered defense.
            ValidateBesieger(city, post);
            int extraRings = Math.Max(0, CountRingBits(EffectiveStandingMask(post) & ~post.captured_rings_mask) - 1);
            int present = Math.Min(post.watch,PresentInfantry(city,post.site_key,target.Index));
            if (present == 0) return 1f;
            return 1f + Math.Min(6, present) * (.015f + .005f * Math.Min(3,post.tier)) + extraRings * .06f;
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
