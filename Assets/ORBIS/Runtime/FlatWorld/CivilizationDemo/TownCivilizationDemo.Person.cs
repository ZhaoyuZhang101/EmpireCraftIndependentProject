using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal struct TownPersonProfile
    {
        internal string Name, Role, Activity, Family;
        internal int Age, Health, Satiety;
        internal bool Female, MayReadGenealogy, CanOpenRoyalCourt;
        internal Person Record;
        internal TownPersonRef Spouse;
    }

    public sealed partial class TownCivilizationDemo
    {
        TownPersonRef inspected;
        bool palaceAudience;
        internal TownPersonRef Inspected => inspected;

#if UNITY_EDITOR
        internal void SubmitPeopleForCapture() => detailed?.Refresh(nav, true, false, buildingShadows, cameraView, remainder, 0);
#endif

        void OpenPerson(TownPersonRef identity, bool atPalace = false)
        {
            ResetRegister();
            inspected = identity;
            palaceAudience = atPalace;
            person = detailed != null && !identity.IsRecorded && identity.Id < detailed.Town.People.Length ? identity.Id : -1;
            showStore = false;
            hudIn = 0;
        }

        internal void ClosePerson()
        {
            ResetRegister();
            inspected = default;
            palaceAudience = false;
            person = -1;
            hudIn = 0;
            hud?.HideProfile();
        }

        internal bool TryReadPerson(out TownPersonProfile profile)
        {
            profile = default;
            if (!inspected.IsValid) return false;
            if (ReadingRegister) return RegisterProfile(out profile);
            if (detailed == null) return InStreets && StreetProfile(out profile);
            var town = detailed.Town;
            if (palaceAudience)
            {
                var monarch = detailed.PalaceRuler;
                if (monarch == null) { ClosePerson(); return false; }
                inspected = TownPersonRef.Recorded(monarch.Id);
            }
            if (inspected.IsRecorded)
            {
                if ((uint)inspected.Id >= empire.People.Count) return false;
                var p = empire.People[inspected.Id];
                bool isNotable = detailed.TryFindNotableMember(p.Id, out var vipGroup, out var vipMember);
                if (!empire.Lives.IsPresent(p, detailed.Site.City) || (!palaceAudience && !isNotable && p.IsRuler())) return false;
                if (!palaceAudience && !isNotable && empire.AW3?.Schools?.Memberships?.TryGetValue(p.Id, out var member) == true &&
                    member != null && member.Active && member.InTransit) return false;
                string activity = palaceAudience ? "在王宫前庭接见来访者"
                    : isNotable && vipMember != null ? $"{vipGroup.HouseholdTitle} · {vipMember.OutdoorActivity}"
                    : "在街上行走";
                if (!palaceAudience && !isNotable && detailed.TryGetPedestrian(inspected, out var resident)) activity = resident.Activity;
                string standing = PersonHousehold.Standing(empire, p, out bool canRead);
                if (isNotable && vipMember != null && !string.IsNullOrEmpty(vipMember.KinshipTitle))
                    standing = $"{vipGroup.HouseholdTitle} · {vipMember.KinshipTitle}";
                bool canCourt = detailed.IsCapitalSeat && (palaceAudience || p.IsRuler() ||
                    (isNotable && vipGroup?.Standing == NotableStandingKind.Royal));
                profile = new TownPersonProfile { Name = p.Name, Age = empire.AgeOf(p), Female = p.Sex == Sex.Female,
                    Health = p.Health, Satiety = p.Nutrition, Role = standing, Activity = activity,
                    Family = PersonHousehold.Immediate(empire, p), MayReadGenealogy = canRead,
                    CanOpenRoyalCourt = canCourt, Record = p };
                return true;
            }
            if (town.LocalRecord(inspected.Id) is TownSettlement.Resident pLocal)
            {
                var p = pLocal;
                var spouse = town.LocalRecord(p.SpouseIndex);
                profile = new TownPersonProfile { Name = p.Name, Age = p.Age,
                    Female = new TownResidentIdentity(detailed.Site.Key, p.Index).Female, Health = p.Health,
                    Satiety = p.Satiety, Role = p.GuardRole == TownGuardRole.Civilian ? p.Trade : TownSettlement.RoleName(p.GuardRole),
                    Activity = town.Describe(p), Family = spouse == null ? "暂无亲属登记" : "配偶　" + spouse.Name,
                    Spouse = spouse == null ? default : TownPersonRef.Local(spouse.Index) };
                if (!p.Carrying.IsEmpty) profile.Activity += "　携带 " + TownSettlement.CargoLabel(p.Carrying);
                if (!string.IsNullOrEmpty(p.WallOrderFeedback)) profile.Activity += "　" + p.WallOrderFeedback;
                return true;
            }
            var entry = town.StreetRecord(inspected.Id);
            if (entry == null) return false;
            var partner = town.StreetRecord(entry.SpouseIndex);
            string whereabouts = detailed.TryGetPedestrian(inspected, out var street) ? street.Activity : "现居" + detailed.Site.Name;
            profile = new TownPersonProfile { Name = entry.Name, Age = entry.Age, Female = entry.Female,
                Health = entry.Health, Satiety = entry.Satiety, Role = entry.Trade, Activity = whereabouts,
                Family = partner == null ? "暂无亲属登记" : "配偶　" + partner.Name,
                Spouse = partner == null ? default : TownPersonRef.Local(partner.Id) };
            return true;
        }

        bool StreetProfile(out TownPersonProfile profile)
        {
            profile = default;
            var st = streetView;
            if (st?.Town == null || st.Site == null) return false;
            bool found = st.FindResident(inspected,out var r);
            string activity = found && r.Drawn ? st.Activity(r) : st.Town.IsNight ? "已回家休息" : "现居" + st.Site.Name;
            if (inspected.IsRecorded)
            {
                // Route windows and wardrobe batches are transient. An open card
                // belongs to the citizen, even when their route is being rebuilt.
                if ((uint)inspected.Id >= empire.People.Count) return false;
                var p = empire.People[inspected.Id];
                if (!empire.Lives.IsPresent(p,st.Site.City)) return false;
                var role = PersonHousehold.Standing(empire,p,out bool allowed);
                profile = new TownPersonProfile { Name=p.FullName(), Age=empire.AgeOf(p), Female=p.Sex==Sex.Female,
                    Health=p.Health, Satiety=p.Nutrition, Role=role, Activity=activity, Record=p,
                    Family=PersonHousehold.Immediate(empire,p), MayReadGenealogy=allowed };
                return true;
            }
            if(st.Town.LocalRecord(inspected.Id) is TownSettlement.Resident crew)
            {
                var partner=st.Town.LocalRecord(crew.SpouseIndex);
                string task=found && r.Drawn?st.GrowerActivity(r):null;
                profile=new TownPersonProfile{Name=crew.Name,Age=crew.Age,
                    Female=new TownResidentIdentity(st.Site.Key,crew.Index).Female,
                    Health=crew.Health,Satiety=crew.Satiety,Role=task!=null?"农人":crew.Trade,
                    Activity=task??activity,
                    Family=partner==null?"暂无亲属登记":"配偶　"+partner.Name,
                    Spouse=partner==null?default:TownPersonRef.Local(partner.Index)};
                return true;
            }
            var local = st.Town.StreetRecord(inspected.Id);
            if (local == null) return false;
            var spouse = st.Town.StreetRecord(local.SpouseIndex);
            profile = new TownPersonProfile { Name=local.Name, Age=local.Age, Female=local.Female,
                Health=local.Health, Satiety=local.Satiety, Role=found && r==st.Keeper?"牧人":local.Trade, Activity=activity,
                Family=spouse==null ? "暂无亲属登记" : "配偶　"+spouse.Name,
                Spouse=spouse==null ? default : TownPersonRef.Local(spouse.Id) };
            return true;
        }

        internal void InspectSpouse()
        {
            if (TryReadPerson(out var profile) && profile.Spouse.IsValid) OpenPerson(profile.Spouse);
        }
    }
}
