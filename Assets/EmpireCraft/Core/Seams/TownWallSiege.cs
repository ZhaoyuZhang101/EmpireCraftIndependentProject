using System;
using System.Collections.Generic;
using System.Linq;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

namespace EmpireCraft.Core
{
    public static partial class TownWallDefense
    {
        // Start with the two wall sections flanking a gate, then the outer two.
        static readonly int[] WallOffsets = { 1, 3, 0, 4 };

        static bool BreachOnFace(ulong damage, int side)
        {
            if (damage == 0 || (uint)side >= 4) return false;
            foreach (int offset in WallOffsets)
                if (Stage(damage,side*5 + offset) == 3) return true;
            return false;
        }

        static int NextSection(ulong damage, int side)
        {
            if ((uint)side >= 4) return -1;
            foreach (int offset in WallOffsets)
            {
                int section = side*5 + offset;
                if (Stage(damage,section) < 3) return section;
            }
            return -1;
        }

        // FrontZone runs only when ResolveCity has committed to a battle, after surrender,
        // arrival, landing and massing checks, before defense, losses or occupation.
        internal static void ResolveVolleys(City city, List<CorpsData> spearheads)
        {
            if (!ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var data) ||
                data.town_wall_posts == null) return;
            foreach (var pair in data.town_wall_posts)
            {
                var post = pair.Value;
                var world = city.World;
                if (post == null || post.tier <= 0 || post.last_volley_month >= world.Month ||
                    !IsSite(world,city,post.site_key,pair.Key)) continue;
                var site = world.CellAt(pair.Key);
                var controller = FrontSystem.Controller(site);
                if (controller == null) continue;
                CorpsData best = null;
                int nearest = int.MaxValue, section = -1;
                void Consider(CorpsData corps, Realm roster = null)
                {
                    if (corps == null || corps.militia || (Arm)corps.arm is not (Arm.Artillery or Arm.HeavyArtillery) ||
                        !Approach(city,site,corps,out int face,out int distance) || !Preferred(corps,distance,best,nearest)) return;
                    var realm = roster ?? world.RealmByKey(corps.kingdom_id);
                    if (realm == null || realm.Id != corps.kingdom_id || !Hostile(realm,controller)) return;
                    if (roster == null && (!ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm,out var record) ||
                        record.corps == null || !record.corps.Contains(corps))) return;
                    int next = NextSection(post.damage,face);
                    if (next < 0) return;
                    best = corps; nearest = distance; section = next;
                }

                foreach (var corps in spearheads) Consider(corps);
                // A homeland battery attacking an occupied settlement participates on the
                // holder side. ResolveCity reaches this point only when the enemy contests the sector.
                if (controller != city.Realm)
                    foreach (var entry in CorpsSystem.All())
                        if (entry.corps.task == "attack" && entry.corps.target_zone_id == site.Index &&
                            FrontSystem.Friendly(entry.kingdom,city.Realm)) Consider(entry.corps,entry.kingdom);

                if (best == null)
                {
                    ConductSiege(city,site,post,spearheads);
                    continue;
                }
                AdoptLoss(post);
                post.damage += 1UL << (section * 2);
                RecordLoss(post,section);
                post.last_volley_section = section;
                post.last_volley_month = world.Month;
                post.last_volley_realm = (int)best.kingdom_id;
                post.last_volley_company = best.id;
                ConductSiege(city,site,post,spearheads);
            }
        }

        // From the front's already reachable targets, pick only openings with foot soldiers
        // actually assaulting that site from its breached face. A battery alone can fire.
        internal static List<Cell> BreachTargets(City city, Realm attacking, List<Cell> targets, IEnumerable<CorpsData> troops)
        {
            if (troops == null || !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var data) ||
                data.town_wall_posts == null) return null;
            List<Cell> openings = null;
            foreach (var corps in troops)
            {
                if (corps == null || corps.kingdom_id != attacking.Id || corps.sector_city_id != city.Id || !AssaultInfantry(corps) ||
                    !data.town_wall_posts.TryGetValue(corps.target_zone_id,out var post) || post == null || post.damage == 0 ||
                    post.tier <= 0 || !IsSite(city.World,city,post.site_key,corps.target_zone_id)) continue;
                var site = city.World.CellAt(corps.target_zone_id);
                if (!Approach(city,site,corps,out int face,out _) || !BreachOnFace(post.damage,face) ||
                    !targets.Contains(site) || openings != null && openings.Contains(site)) continue;
                var controller = FrontSystem.Controller(site);
                if (controller != null && Hostile(attacking,controller)) (openings ??= new List<Cell>()).Add(site);
            }
            return openings;
        }
        // Multi-ring progressive siege capture gate (多层城墙逐重攻克 · 逐一进入方能全部占领):
        // When a city has >= 2 uncaptured standing wall rings (e.g. Era 3 -> Era 2 -> Era 1),
        // taking the city seat breaches & enters ONLY the outermost remaining wall ring instead of
        // flipping the entire city at once. The attacker must storm each inner ring one-by-one until
        // the innermost standing citadel falls!
        public static bool LastInterceptedRingCapture { get; private set; }

        public static bool TryInterceptRingCapture(City city, Realm occupier, Cell tileZone, out int enteredEra, out int nextEra)
        {
            enteredEra = 0;
            nextEra = 0;
            LastInterceptedRingCapture = false;
            if (city == null || occupier == null || tileZone == null || city.Realm == null || !Hostile(occupier, city.Realm))
                return false;
            var seat = city.SeatCell()?.Zone;
            if (seat == null) return false;
            bool isSeatDistrict = tileZone == seat || CityDistricts.SameDistrict(city, tileZone, seat);
            if (!isSeatDistrict) return false;

            var post = PostAt(city, seat.Index);
            if (post == null) return false;
            int standing = EffectiveStandingMask(post);
            if (standing==0) return false;
            ValidateBesieger(city, post);
            if (!CanEnter(city,occupier,seat,post))
            {
                LastInterceptedRingCapture=true;
                return true;
            }
            if (CountRingBits(standing) <= 1) return false;

            AdoptLoss(post);
            // If a different enemy faction takes over the assault, it must start from the outermost wall.
            if (post.besieger_realm != occupier.Id &&
                (post.besieger_realm < 0 || !occupier.IsOnSameSide(city.World?.RealmByKey(post.besieger_realm))))
            {
                post.captured_rings_mask = 0;
                post.besieger_realm = occupier.Id;
                ResumeStandingWall(post);
            }
            else if (post.besieger_realm < 0)
            {
                post.besieger_realm = occupier.Id;
            }

            int remaining = standing & ~post.captured_rings_mask;
            int remainCount = CountRingBits(remaining);
            if (remainCount <= 1)
            {
                // Final innermost ring falls -> allow full city occupation & surrender!
                post.captured_rings_mask = standing;
                return false;
            }

            // Capture ONLY the outermost remaining ring and halt full city surrender!
            enteredEra = (remaining & 4) != 0 ? 3 : (remaining & 2) != 0 ? 2 : 1;
            post.captured_rings_mask |= 1 << (enteredEra - 1);
            var op=post.operations??=new TownInvestment {realm=occupier.Id};
            op.entered=op.month=city.World.Month;
            op.pressure=0;
            op.action=SiegeOperation.Entered;
            // A new inner ring starts intact; a previously damaged one retains
            // its own scars. The outer neighbourhood still needs rebuilding.
            post.damage = post.recovery?.Wall(RingAtFront(post)) ?? 0;

            int afterRemaining = standing & ~post.captured_rings_mask;
            nextEra = (afterRemaining & 4) != 0 ? 3 : (afterRemaining & 2) != 0 ? 2 : 1;
            int leftCount = CountRingBits(afterRemaining);
            LastInterceptedRingCapture = true;
            FrontSystem.MarkTerritoryChanged();

            LogService.LogInfo(
                $"[EmpireCraft][逐层攻城] {occupier.GetKingdomName()} 攻破「{city.GetCityName()}」{RingEraName(enteredEra)}并攻入该重城区！" +
                $"尚余 {leftCount} 道城墙（下一道：{RingEraName(nextEra)}），须逐一攻克方能全面占领。");
            return true;
        }
    }

    public static partial class FrontSystem
    {
        internal static bool IsSurrendering => _surrendering;
        internal static void MarkTerritoryChanged() => TerritoryStamp++;
        private static Cell FrontZone(City city, Realm attacker, List<CorpsData> spearheads)
        {
            TownWallDefense.ResolveVolleys(city,spearheads);
            List<Cell> targets = AttackZones(attacker,city,spearheads);
            targets = TownWallDefense.BreachTargets(city,attacker,targets,spearheads) ?? targets;
            Cell center = city.SeatCell()?.Zone;
            return targets.OrderBy(candidate => spearheads == null || Beside(spearheads,candidate) ? 0 : 1)
                .ThenBy(candidate => candidate == center ? 1 : 0)
                .ThenBy(candidate => WallBetween(attacker,candidate,spearheads) ? 1 : 0)
                .ThenByDescending(FlankOrder)
                .ThenByDescending(candidate => (candidate.Neighbours ?? Array.Empty<Cell>())
                    .Count(neighbour => Friendly(attacker,Controller(neighbour)))).FirstOrDefault() ?? center;
        }

        private static List<Cell> Outskirts(City city, Realm attacker, List<Cell> targets, Cell center, bool defended)
        {
            // Advance and SmoothAdvance have both restricted these candidates to ground the
            // force can actually take and preserved the final district of a standing garrison.
            if (ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(attacker,out var record))
            {
                var openings = TownWallDefense.BreachTargets(city,attacker,targets,record.corps);
                if (openings != null) return openings;
            }
            if (!defended || center == null) return targets;
            bool outsideLeft = city.Zones.Any(zone => zone != null && !Friendly(attacker,Controller(zone)) &&
                    !TerrainSystem.Impassable(zone) && !CityDistricts.SameDistrict(city,zone,center));
            return outsideLeft ? targets.Where(zone => !CityDistricts.SameDistrict(city,zone,center)).ToList() : targets;
        }
    }
}
