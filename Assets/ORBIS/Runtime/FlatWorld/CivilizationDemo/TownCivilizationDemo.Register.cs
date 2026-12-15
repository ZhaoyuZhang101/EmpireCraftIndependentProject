using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        // A page in a register is not a physical selection. A dead parent or
        // distant spouse can be inspected without spawning them in this city.
        readonly List<int> backPages = new List<int>(8);
        EmpireWorld registerWorld;
        TownSite registerFrom, visitCity;
        int registerTab;
        Person visitPerson;
        TownCrowdResident framedResident;
        Vector2 visitCentre;
        float settleUntil;
        internal bool ReadingRegister => registerWorld != null && registerWorld == empire;
        internal bool HasRegisterParent => ReadingRegister && (backPages.Count != 0 || registerFrom != null);

        void ResetRegister()
        {
            CancelPersonVisit();
            backPages.Clear();
            registerWorld = null;
            registerFrom = null;
            registerTab = 4;
        }

        internal void InspectRecord(int id, bool fromRoster=false)
        {
            if (empire==null || (uint)id >= empire.People.Count || empire.People[id]==null) return;
            CancelPersonVisit();
            if (fromRoster)
            {
                ResetRegister();
                registerFrom = CityWindowSite;
                registerTab = hud?.ActiveCityWindowTab ?? 4;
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
            CancelPersonVisit();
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
            int tab=registerTab;
            ClosePerson();
            if (origin?.City?.Alive==true) OpenCityWindow(origin,tab);
        }

        internal bool FollowsRecord(int id)=>nav && id>=0 && (nav.MovingResident==id ||
            nav.MovingShipment>0 && empire.Lives.FreightDuty(empire.PersonByKey(id))?.Id==nav.MovingShipment);

        internal void LocateRecord()
        {
            CancelPersonVisit();
            if (!inspected.IsRecorded) return;
            if (FollowsRecord(inspected.Id))
            {
                nav.EndPartyTracking();
                hudIn=0;
                return;
            }
            var p=empire?.PersonByKey(inspected.Id);
            if (p?.City==null || !p.Alive) return;
            if (empire.Lives.FreightDuty(p) is OverlandDispatch trip)
            {
                registerWorld=empire;
                FindShipment(trip);
                hudIn=0;
                return;
            }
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

        internal bool MayVisitPerson(Person p, out bool palace)
        {
            palace=false;
            if (!MayVisitCity || p?.City==null || empire==null ||
                !empire.Lives.IsPresent(p,p.City) || empire.AgeOf(p)<4) return false;
            var site=FindSiteForCity(p.City.Id);
            if (site==null || site.City!=p.City || site.Village || site.Scale<=0 ||
                (states.TryGetValue(site.Key,out var state) && state.UsesPioneerCamp)) return false;
            palace=p.City.Realm?.Capital==p.City && p.City.Realm.Ruler==p;
            return true;
        }

        void CancelPersonVisit()
        {
            visitCity=null;
            visitPerson=null;
            framedResident=null;
            visitCentre=default;
        }

        // Keep the record open. No resident or job is created by a visit.
        internal void VisitPerson()
        {
            if (!inspected.IsRecorded) return;
            var p=empire?.PersonByKey(inspected.Id);
            if (!MayVisitPerson(p,out bool palace)) return;
            farmVisit=null;
            CloseCityWindow();
            nav.EndPartyTracking();
            registerWorld=empire;
            CancelPersonVisit();
            visitPerson=p;
            visitCity=FindSiteForCity(p.City.Id);
            visitTimeout=Time.unscaledTime+8;
            visitZoom=tileAngle/visitCity.Scale*6;
            if (!ReadyForPerson(palace))
            {
                if (nav.IsAtlas) nav.GoGlobe(host.CalendarDay);
                nav.BeginTownView(visitCity.Location,visitZoom,host.CalendarDay);
            }
            hudIn=refreshIn=0;
        }

        bool ReadyForPerson(bool palace)
        {
            if (!InStreets || streetView.Site.City!=visitPerson.City || streetView.Site.Key!=visitCity.Key ||
                streetView.Plan?.Layout==null || streetView.ResidentCount==0) return false;
            var target=visitCity;
            var p=visitPerson;
            if (!streetView.VisitPoint(p,palace,out var metres))
            {
                CancelPersonVisit();
                host.SetTownStatus(palace ? "本城暂无落成的王宫。" :
                    streetView.Town.IsNight ? "此人已经歇息，天亮后再来寻访。" : "此人目前没有出现在街上。");
                return true;
            }
            if(palace && streetView.InteriorMode==1)
                host.SetTownStatus("已抵达王宫。开启「半墙剖切」后，点选大殿查看朝会。");
            float zoom=palace ? 41 : 52;
            var view=streetView.Frame;
            var right=new Vector2(view.Right.x,view.Right.z);
            metres+=right*(hud.VisitShift(view.Viewport.width)/zoom);
            // Opening a new neighbour may finish the A* survey a few frames
            // after this zoom. Reframe only if the very same record receives
            // a replacement body. Do not follow ordinary walking or user input.
            visitZoom=tileAngle/target.Scale*zoom;
            visitCentre=metres*CityViewTerrain.TownMetresPerCityMetre;
            nav.BeginTownView(target.Offset(visitCentre),visitZoom,host.CalendarDay);
            if(palace || !streetView.FindResident(inspected,out var body) || body.Record!=p)CancelPersonVisit();
            else
            {
                if(framedResident==null)settleUntil=Time.unscaledTime+1.25f;
                framedResident=body;
            }
            hudIn=0;
            return true;
        }

        // During a cold survey a pan, another selection or a changed address
        // must cancel the request before it can take back the camera.
        void FinishPersonVisit()
        {
            if (visitPerson==null) return;
            if (!ReadingRegister || !inspected.IsRecorded || inspected.Id!=visitPerson.Id ||
                !MayVisitPerson(visitPerson,out bool palace) || visitCity.City!=visitPerson.City ||
                IsCityWindowOpen || !nav.IsFlat || nav.IsAtlas ||
                Mathf.Abs(nav.PixelsPerTile-visitZoom)>1.5f ||
                (visitCity.LocalMetres(nav.ChartCentre)-visitCentre).sqrMagnitude>(framedResident==null ? 9 : .0025f))
            { CancelPersonVisit(); return; }
            if(framedResident!=null)
            {
                if(Time.unscaledTime>settleUntil || palace || !InStreets || streetView.Site.Key!=visitCity.Key)
                { CancelPersonVisit(); return; }
                if(!streetView.FindResident(inspected,out var body) || body==framedResident || body.Record!=visitPerson)return;
                ReadyForPerson(false);
                return;
            }
            if (Time.unscaledTime>visitTimeout)
            {
                CancelPersonVisit();
                host.SetTownStatus("街区还未准备好，稍后可以再次寻访。");
                return;
            }
            ReadyForPerson(palace);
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
                empire.Lives.IsPresent(p,p.City) && StreetProfile(out result)) return true;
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
