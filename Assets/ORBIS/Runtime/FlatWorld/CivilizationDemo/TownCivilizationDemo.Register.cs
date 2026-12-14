using System.Collections.Generic;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        // A page in a register is not a physical selection. A dead parent or
        // distant spouse can be inspected without spawning them in this city.
        readonly List<int> backPages = new List<int>(8);
        EmpireWorld registerWorld;
        TownSite registerFrom;
        internal bool ReadingRegister => registerWorld != null && registerWorld == empire;
        internal bool HasRegisterParent => ReadingRegister && (backPages.Count != 0 || registerFrom != null);

        void ResetRegister()
        {
            backPages.Clear();
            registerWorld = null;
            registerFrom = null;
        }

        internal void InspectRecord(int id, bool fromRoster=false)
        {
            if (empire==null || (uint)id >= empire.People.Count || empire.People[id]==null) return;
            if (fromRoster)
            {
                ResetRegister();
                registerFrom = CityWindowSite;
                CloseCityWindow();
            }
            else if (inspected.IsRecorded && inspected.Id!=id)
            {
                if (backPages.Count==32) backPages.RemoveAt(0);
                backPages.Add(inspected.Id);
            }
            inspected=TownPersonRef.Recorded(id);
            registerWorld=empire;
            person=-1;
            palaceAudience=showStore=false;
            hudIn=0;
        }

        internal void BackInRegister()
        {
            if (!ReadingRegister) return;
            if (backPages.Count>0)
            {
                int last=backPages.Count-1;
                inspected=TownPersonRef.Recorded(backPages[last]);
                backPages.RemoveAt(last);
                hudIn=0;
                return;
            }
            var origin=registerFrom;
            ClosePerson();
            if (origin?.City?.Alive==true) OpenCityWindow(origin,4);
        }

        internal bool FollowsRecord(int id)=>nav && id>=0 && nav.MovingResident==id;

        internal void LocateRecord()
        {
            if (!inspected.IsRecorded) return;
            if (FollowsRecord(inspected.Id))
            {
                nav.EndPartyTracking();
                hudIn=0;
                return;
            }
            var p=empire?.PersonByKey(inspected.Id);
            if (p?.City==null || !p.Alive) return;
            if (LocateHousehold(p,out var position))
            {
                CloseCityWindow();
                // Keep the dossier open and the individual selected, even
                // when the selected traveller is a dependent, not the guide.
                registerWorld=empire;
                nav.TrackResident(p.Id,position,UnityEngine.Mathf.Clamp(nav.PixelsPerTile,80,145),host.CalendarDay);
                refreshIn=0;
                return;
            }
            if (!empire.Lives.IsPresent(p,p.City)) return;
            var destination=FindSiteForCity(p.City.Id);
            if (destination==null) return;
            ClosePerson();
            FocusSite(destination);
        }

        bool LocateHousehold(Person person,out Orbis.Planet.PlanetLocation position)
        {
            position=default;
            if (person==null || !person.Alive || roads==null) return false;
            var life=empire.Lives.For(person);
            if (life?.OnRoad!=true || life.Guide<0) return false;
            double now=roads.CurrentMapMonth(empire,host.CalendarDay);
            float t=(float)((now-life.Departure)/System.Math.Max(1,life.Arrival-life.Departure));
            return roads.TryJourney(life.Guide,t,out position);
        }

        void UpdateTrackedResident()
        {
            var p=empire.PersonByKey(nav.MovingResident);
            if (LocateHousehold(p,out var position))
            {
                nav.MoveResident(position);
                return;
            }
            nav.EndPartyTracking();
            // A recall, death or arrival changes the authoritative address.
            // Only focus a real, living resident at the resulting destination.
            if (p?.City!=null && empire.Lives.IsPresent(p,p.City))
            {
                var destination=FindSiteForCity(p.City.Id);
                if (destination!=null) nav.FocusTownView(destination.Location,
                    UnityEngine.Mathf.Clamp(nav.PixelsPerTile,80,145),host.CalendarDay);
            }
            hudIn=0;
        }

        bool RegisterProfile(out TownPersonProfile result)
        {
            result=default;
            if (!inspected.IsRecorded || (uint)inspected.Id>=empire.People.Count) return false;
            var p=empire.People[inspected.Id];
            if (p==null) return false;
            var role=PersonHousehold.Standing(empire,p,out bool tree);
            if (p.Alive && streetView?.Visible==true && streetView.Site.City==p.City &&
                empire.Lives.IsPresent(p,p.City))
                return StreetProfile(out result);
            result=new TownPersonProfile
            {
                Name=p.Name, Role=role, Female=p.Sex==Sex.Female, Age=empire.AgeOf(p),
                Activity=PersonRegister.Where(empire,p), Record=p, Health=p.Health,
                Satiety=p.Nutrition, Family=PersonHousehold.Immediate(empire,p),MayReadGenealogy=tree
            };
            return true;
        }
    }
}
