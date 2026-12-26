using System;
using System.Collections.Generic;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

namespace EmpireCraft.Core
{
    public enum SiegeOperation : byte { Blockade, Battery, Sally, Ladders, Storm, Entered }

    // One work face at a time. This state is carried by the actual wall post in
    // the city save. Scrolling or opening a view never advances the investment.
    public sealed class TownInvestment
    {
        public int month=-1, realm=-1, side=-1, entered=-1, pressure, ring;
        public int infantry, garrison, battery, loss, relief;
        public SiegeOperation action;
        public long company=-1;
        public string Label => action switch
        {
            SiegeOperation.Battery => "炮击城垣",
            SiegeOperation.Sally => "守军袭炮",
            SiegeOperation.Ladders => "架梯强攻",
            SiegeOperation.Storm => "突入缺口",
            SiegeOperation.Entered => "攻入外城",
            _ => "封锁围困"
        };
    }

    public static partial class TownWallDefense
    {
        public static TownInvestment Investment(City city,int key,int tile)
        {
            var post=PostAt(city,tile);
            var op=post?.operations;
            return op!=null && post.site_key==key && city.World.Month>=op.month && city.World.Month-op.month<=1 &&
                city.World.RealmByKey(op.realm) is Realm r && r.Alive && Hostile(r,city.Realm) ? op : null;
        }

        static void ConductSiege(City city,Cell site,CityExtension.TownWallPost post,List<CorpsData> attackers)
        {
            if(FrontSystem.Controller(site)!=city.Realm || post.operations?.month==city.World.Month) return;
            var current=post.operations;
            int month=city.World.Month, selected=-1, side=-1;
            double high=-1;
            // Prefer a practicable breach, then the best-supported face. Only
            // personnel that actually reached this settlement count.
            foreach (var c in attackers)
            {
                if(c==null || c.InContact || !Approach(city,site,c,out int face,out _) || face<0) continue;
                var army=city.World.RealmByKey(c.kingdom_id);
                if(army==null || !Hostile(army,city.Realm) || !CorpsSystem.Of(army).Contains(c)) continue;
                bool foot=AssaultInfantry(c);
                double score=EffectiveStrength(c)+(foot?1000000000d:0)+(foot && BreachOnFace(post.damage,face)?2000000000d:0);
                if(score<=high)continue;
                high=score;
                selected=army.Id;
                side=face;
            }
            if(selected<0)return;
            int infantry=0;
            CorpsData gun=null;
            double work=0;
            foreach(var c in attackers)
            {
                if(c==null || c.InContact || c.kingdom_id!=selected || !Approach(city,site,c,out int face,out _) ||
                    face!=side || !CorpsSystem.Of(city.World.RealmByKey(selected)).Contains(c))continue;
                if(AssaultInfantry(c))
                {
                    int n=EffectiveStrength(c);
                    infantry+=Math.Min(int.MaxValue-infantry,n);
                    work+=n*Math.Clamp(c.supply,0f,1f)*Math.Clamp(c.org*.01f,0f,1f);
                }
                else if(!c.militia && (Arm)c.arm is Arm.Artillery or Arm.HeavyArtillery &&
                    (gun==null || gun.strength<c.strength))gun=c;
            }
            int garrison=PresentInfantry(city,post.site_key,site.Index);
            int ring=RingAtFront(post);
            bool continuous=current!=null && current.month==month-1 && current.realm==selected &&
                current.side==side && current.ring==ring && current.entered!=current.month;
            var op=post.operations??=new TownInvestment();
            op.month=month; op.realm=selected; op.side=side; op.ring=ring;
            op.infantry=infantry; op.garrison=garrison;
            op.battery=EffectiveStrength(gun); op.company=gun?.id??-1; op.loss=op.relief=0;
            int resistance=30+post.tier*18;
            int effort=work<1 ? 0 : Math.Clamp((int)Math.Min(46,8+work*35/(resistance+garrison*.76)),8,46);
            op.pressure=Math.Clamp((continuous ? op.pressure : 0)+effort-(effort==0 ? 20 : 0),0,100);
            op.action=infantry>0 && BreachOnFace(post.damage,side) ? SiegeOperation.Storm :
                gun!=null ? SiegeOperation.Battery : infantry>0 ? SiegeOperation.Ladders : SiegeOperation.Blockade;

            // An exposed battery can be raided. Pay the costs once, from
            // the real companies, and never invent an extra garrison.
            if(gun==null || post.watch<1 || garrison<12 || infantry>=garrison*.36f || infantry>=op.battery*.55f ||
                BreachOnFace(post.damage,side) || gun.org<25 ||
                (month+Math.Abs(site.Index%3))%3!=1)return;
            CorpsData sortie=null;
            foreach(var c in CorpsSystem.Of(city.Realm))
            {
                if(c==null || c.InContact || !HoldsPost(c,city,site.Index) || !AssaultInfantry(c) ||
                    c.org<55 || c.supply<.4f || EffectiveStrength(c)<12)continue;
                if(sortie==null || c.strength>sortie.strength) sortie=c;
            }
            if(sortie==null)return;
            int party=Math.Min(EffectiveStrength(sortie)/5,Math.Min(48,post.watch*5));
            if(party<3)return;
            float before=gun.strength, defence=sortie.strength;
            CorpsSystem.Casualties(gun,Math.Min(before*.085f,Math.Max(1,party*.14f)));
            CorpsSystem.Casualties(sortie,Math.Min(party*.19f,Math.Max(1,op.battery*.04f)));
            op.action=SiegeOperation.Sally;
            op.loss=Math.Max(0,(int)before-(int)gun.strength);
            op.relief=Math.Max(0,(int)defence-(int)sortie.strength);
            gun.org=Math.Max(0,gun.org-10); sortie.org=Math.Max(0,sortie.org-5);
            op.pressure=Math.Max(0,op.pressure-14);
        }

        // One monthly grace period covers relief columns and rotating armies.
        // Ownership can return to real defenders. Breaches remain in the
        // reconstruction ledger and still consume labour and material.
        internal static void CloseAbandonedSieges(EmpireWorld world)
        {
            if (world==null || world!=EmpireWorld.Current) return;
            foreach(var city in world.Cities)
            {
                if(city?.Realm==null || !city.Alive ||
                    !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var data) ||
                    data.town_wall_posts==null)continue;
                foreach(var pair in data.town_wall_posts)
                {
                    var post=pair.Value;
                    var op=post?.operations;
                    if(op==null || world.Month-op.month<=1)continue;
                    var site=world.CellAt(pair.Key);
                    if(site==null || FrontSystem.Controller(site)!=city.Realm)continue;
                    var besieger=world.RealmByKey(op.realm);
                    bool occupied=false;
                    if(besieger!=null && besieger.Alive && Hostile(besieger,city.Realm))
                    {
                        foreach(var realm in world.LiveRealms)
                        {
                            if(realm!=besieger && !besieger.IsOnSameSide(realm))continue;
                            if(!ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm,out var roster)
                                || roster.corps==null)continue;
                            foreach(var unit in roster.corps)
                                if(unit!=null && Approach(city,site,unit,out _,out _))
                                { occupied=true; break; }
                            if(occupied)break;
                        }
                    }
                    if(occupied)continue;
                    if(post.captured_rings_mask!=0)
                    {
                        if(PresentInfantry(city,post.site_key,pair.Key)<1)continue;
                        ClearCapturedRings(city,pair.Key);
                        FrontSystem.MarkTerritoryChanged();
                    }
                    post.operations=null;
                }
            }
        }

        static bool CanEnter(City city,Realm occupier,Cell seat,CityExtension.TownWallPost post)
        {
            var op=post.operations;
            if (op?.entered==city.World.Month) return false;
            // Scripted transfers and an uncontested liberation are outside this
            // process. If a battle is underway, re-read the survivors *after*
            // the monthly casualty pass and before any ownership mutation.
            bool investing=op!=null && op.month>=city.World.Month-1;
            bool guarded=PresentInfantry(city,post.site_key,seat.Index)>0;
            foreach(var realm in city.World.LiveRealms)
            {
                if(realm!=occupier && !occupier.IsOnSameSide(realm)) continue;
                if(!Hostile(realm,city.Realm) ||
                    !ExtensionManager<Realm,KingdomExtension.KingdomExtraData>._table.TryGetValue(realm,out var record) ||
                    record.corps==null)continue;
                foreach(var c in record.corps)
                {
                    if(c==null || c.kingdom_id!=realm.Id || c.InContact || !Approach(city,seat,c,out int face,out _))continue;
                    investing=true;
                    if(!AssaultInfantry(c) || face<0)continue;
                    if(!guarded || BreachOnFace(post.damage,face))return true;
                    // Before artillery, organised infantry can win the parapet
                    // after sustained ladder work. A fresh inner wall starts over.
                    if(op!=null && op.realm==realm.Id && op.side==face && op.ring==RingAtFront(post) &&
                        op.month==city.World.Month && op.pressure>=100 && c.org>15 && c.supply>.18f) return true;
                }
            }
            return !investing && !guarded;
        }
    }
}
