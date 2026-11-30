#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        // Invoked only by the dedicated D3D11 Editor run on the normal Orbis2DWorld scene.
        public IEnumerator VerifyAcademyMap(Action<bool,string> check, Action<string> capture)
        {
            void Require(bool ok, string message)
            {
                check(ok,message);
                if (!ok) throw new InvalidOperationException(message);
            }
            foreach (var config in new[] { (0,false),(0,true),(1,true),(2,true) })
            {
                var t = new TownSettlement("校区街道验收",Vector2.zero,config.Item2);
                t.RestoreLayout(config.Item2,(byte)config.Item1);
                var parcels = t.AcademyParcels;
                Require(parcels.Length == AW3SchoolRules.MaxAcademiesPerCity,
                    $"City layout {config} reserves {parcels.Length} distinct academy frontages");
                paths.BindTown(t);
                try
                {
                    paths.BeginResidentFrame(24);
                    for (int i = 0; i < parcels.Length; i++)
                    {
                        var p = parcels[i];
                        bool gates = Enumerable.Range(0,TownFortifications.Sides).All(side =>
                        {
                            var route = t.AcademyApproach(side,i);
                            return route.Length >= 3 && route[route.Length-1] == p.Door && route[route.Length-2] == p.Street;
                        });
                        Require(gates && t.DistrictAt(p.Center) == TownDistrict.Education &&
                            paths.TryFindLocal(t,p.Street,p.Door,out _),
                            $"Layout {config} academy {i+1} at {p.Center} connects four gates, public street and walkable door");
                    }
                }
                finally { paths.UnbindTown(t); }
            }
            var runner = EmpireCoreDriver.Instance.Runner;
            double origin = empire.Map.Day - runner.MapMonth(empire.Map.Day)*EmpireRunner.DaysPerMonth;
            void Clock(double fraction) => empire.Map.Day = origin + (empire.Month+fraction)*EmpireRunner.DaysPerMonth;
            void Daylight(PlanetLocation location)
            {
                double noon = .5-location.Longitude/PlanetCoordinateSystem.Tau;
                empire.Map.Day = Math.Floor(empire.Map.Day) + noon;
            }
            void Month()
            {
                empire.Month++;
                AW3Systems.Month(empire);
                if (empire.Month % 12 == 0) AW3Systems.Year(empire);
            }
            void At(int absoluteMonth, double fraction = .2)
            {
                while (empire.Month < absoluteMonth) Month();
                Clock(fraction);
            }
            VisualElement Shown(string name, object record = null) => hud.Root.Query<VisualElement>(name).ToList()
                .FirstOrDefault(e => e.resolvedStyle.display != DisplayStyle.None && e.visible &&
                    (record == null || ReferenceEquals(e.userData,record)));
            void Click(VisualElement element, string name)
            {
                Require(element != null && element.panel != null, name+" is attached to the live panel");
                Vector2 at = element.worldBound.center;
                var picked = element.panel.Pick(at);
                Require(picked != null && (picked == element || element.Contains(picked)),
                    $"{name} is the actual panel hit at {at}, hit={picked?.name}/{picked?.GetType().Name}");
                using var down = PointerDownEvent.GetPooled(new Event { type=EventType.MouseDown,mousePosition=at,button=0,clickCount=1 });
                down.target = picked; picked.SendEvent(down);
                using var up = PointerUpEvent.GetPooled(new Event { type=EventType.MouseUp,mousePosition=at,button=0,clickCount=1 });
                up.target = picked; picked.SendEvent(up);
            }

            var schools = empire.AW3.Schools;
            AW3SchoolDebateRecord debate = null;
            int lastMonth = empire.Month + 40*12;
            while (debate == null && empire.Month < lastMonth)
            {
                Month();
                if (empire.Month % 12 != 0) continue;
                debate = schools.Debates.LastOrDefault(d => d.Month == empire.Month && d.BothPresentVerified &&
                    byKey.ContainsKey(d.CityId) && AW3SchoolAdapter.GetActiveAcademyDebate(empire,d.CityId,d.AcademyId) == d);
            }
            Require(debate != null, $"Live school simulation held an in-academy debate; month={empire.Month}, schools={schools.Schools.Count}, debates={schools.Debates.Count}");
            Clock(.25);
            var town = states[debate.CityId];
            int parcelIndex = town.AcademyParcelIndex(debate.AcademyId);
            Require(parcelIndex >= 0, $"Debate {debate.DebateId} held at {debate.CityName} / {debate.AcademyName}, parcel {parcelIndex+1}");
            var venue = town.Site.Offset(town.AcademyParcels[parcelIndex].Center);
            Daylight(venue);
            float regionalPixels = Mathf.Clamp(nav.NativeMaximumPixelsPerTile,110,160);
            nav.BeginTownView(venue,regionalPixels,host.CalendarDay);
            for (int i=0; i<75 && Shown("town-academy-debate",debate)==null; i++) yield return null;
            for (int i=0;i<4;i++) yield return null;
            Require(detailed == null && nav.PixelsPerTile >= 96 && views.TryGetValue(debate.CityId,out var v) &&
                v.TryGetAcademyLocation(debate.AcademyId,out var building) && TownRoadNetwork.Separation(building,venue) < 1e-8,
                $"Ordinary unselected map shows the real academy model at its planned plot, zoom={nav.PixelsPerTile:F1} px/tile");
            var pin = Shown("town-academy-debate",debate);
            Require(pin != null && pin.Query<Label>().ToList().Any(l=>l.text.Contains(debate.TopicName)),
                "Roof bubble names the recorded current debate");
            Require(nav.TryProjectLocationToScreen(venue,out var roofScreen) &&
                Mathf.Abs(pin.worldBound.center.x/hud.Root.panel.visualTree.contentRect.width-roofScreen.x/Screen.width)<.025 &&
                pin.worldBound.yMax/hud.Root.panel.visualTree.contentRect.height < 1-roofScreen.y/Screen.height,
                "Roof bubble sits above and horizontally aligned with the actual academy in the rendered map");
            capture("01_regional_academy_roof.png");
            Click(pin,"Roof debate bubble");
            for (int i=0;i<6;i++) yield return null;
            var interior = host.Aw3InteriorWindow; var script = interior?.Script;
            Require(script != null && script.DebateId == debate.DebateId && script.AcademyId == debate.AcademyId &&
                script.FirstSpeakerId == debate.FirstSpeakerId && script.SecondSpeakerId == debate.SecondSpeakerId &&
                script.TopicId == debate.TopicId && script.Lines.Count >= 6,
                $"Real map click opened debate {script?.DebateId}, {script?.AcademyName}: {script?.FirstSpeakerName} / {script?.SecondSpeakerName}");
            capture("02_clicked_debate_interior.png");
            Click(interior.Root.Q(className:"ec-win-close"),"Interior close button");
            for (int i=0;i<4;i++) yield return null;
            Require(host.Aw3InteriorWindow == null && Shown("town-academy-debate",debate)!=null &&
                Mathf.Abs(nav.PixelsPerTile-regionalPixels)<2, "Closing returns to the same regional camera and current roof bubble");
            capture("03_closed_back_on_map.png");
            nav.BeginTownView(venue,980,host.CalendarDay);
            for(int i=0;i<12;i++) yield return null;
            Require(detailed?.Site.Key==debate.CityId && Shown("town-academy-debate",debate)!=null,
                "The same current event stays attached to its detailed academy when zooming from the map to the education quarter");
            capture("03b_academy_education_quarter.png");
            nav.BeginTownView(venue,regionalPixels,host.CalendarDay);
            At(empire.Month+1);
            for (int i=0;i<6;i++) yield return null;
            Require(Shown("town-academy-debate",debate)==null && AW3SchoolAdapter.GetAcademyLatestDebate(empire,debate.AcademyId)==debate,
                "Advancing a month retires the map bubble and retains the recorded debate");
            capture("04_next_month_roof.png");

            AW3ScholarJourneyRecord journey = null;
            lastMonth = empire.Month+40*12;
            while (journey == null && empire.Month < lastMonth)
            {
                journey = schools.Journeys.Where(j => j.Active && j.FromAcademyId>0 && j.TargetAcademyId>0 &&
                        empire.People[j.PersonId].Throne == null && byKey.ContainsKey(j.FromCityId) && byKey.ContainsKey(j.ToCityId) &&
                        empire.Month < (j.DepartureMonth/12+1)*12 && j.ArrivalMonth > (j.DepartureMonth/12+1)*12)
                    .OrderBy(j=>j.ArrivalMonth%12==0).ThenBy(j=>j.Distance).FirstOrDefault();
                if (journey == null) Month();
            }
            Require(journey!=null,$"School system dispatched a cross-year journey in the live world; month={empire.Month}, journeys={schools.Journeys.Count}");
            int boundary = (journey.DepartureMonth/12+1)*12;
            int before = boundary-1;
            At(before,.25);
            var from = states[journey.FromCityId]; var to = states[journey.ToCityId];
            nav.BeginTownView(from.Site.Location,regionalPixels,host.CalendarDay);
            PlanetLocation first=default, start=default, destination=default;
            float progress = journey.ProgressAt(runner.MapMonth(host.CalendarDay));
            for (int i=0; i<1200 && !roads.TryScholarPosition(journey.JourneyId,progress,out first); i++) yield return null;
            Require(roads.TryScholarPosition(journey.JourneyId,progress,out first) &&
                roads.TryScholarPosition(journey.JourneyId,0,out start) && roads.TryScholarPosition(journey.JourneyId,1,out destination),
                $"Computed continuous route for {journey.PersonName} / {journey.TransportMode}: {journey.FromCityName} to {journey.ToCityName}, months {journey.DepartureMonth}..{journey.ArrivalMonth}");
            int fromParcel = from.AcademyParcelIndex(journey.FromAcademyId), toParcel = to.AcademyParcelIndex(journey.TargetAcademyId);
            Require(fromParcel>=0 && toParcel>=0 &&
                (from.Site.LocalMetres(start)-from.AcademyParcels[fromParcel].Door).magnitude<.02f &&
                (to.Site.LocalMetres(destination)-to.AcademyParcels[toParcel].Door).magnitude<.02f,
                "Geographic route starts at the scholar's recorded academy door and terminates at the actual destination academy door");
            Daylight(first);
            roads.TryScholarPosition(journey.JourneyId,journey.ProgressAt(runner.MapMonth(host.CalendarDay)),out first);
            nav.BeginTownView(first,regionalPixels,host.CalendarDay);
            for (int i=0;i<14;i++) yield return null;
            var actor=roads.ScholarActor(journey.JourneyId);
            Require(actor && actor.gameObject.activeInHierarchy && actor.GetComponent<MeshFilter>().sharedMesh.vertexCount>10 &&
                detailed==null && Shown("town-scholar-journey",journey)!=null,
                $"Independent 3D transport and named label visible on ordinary map for {journey.PersonName}, {actor?.name}");
            Click(Shown("town-scholar-journey",journey),"Scholar transport label");
            for (int i=0;i<6;i++) yield return null;
            var card=Shown("town-scholar-details");
            Require(card!=null && card.Query<Label>().ToList().Any(l=>l.text==journey.PersonName) &&
                card.Query<Label>().ToList().Any(l=>l.text.Contains(journey.TargetAcademyName)),
                "Clicking the traveller opens this person's journey and destination academy");
            capture("05_clicked_scholar_on_regional_map.png");
            Clock(.75);
            for (int i=0;i<2;i++) yield return null;
            Require(roads.TryScholarPosition(journey.JourneyId,journey.ProgressAt(runner.MapMonth(host.CalendarDay)),out var later) &&
                TownRoadNetwork.Separation(first,later)>1e-6 && empire.Month==before,
                "A half-month advances the traveller within the same calendar month");
            At(boundary,.25);
            var member=schools.Memberships[journey.PersonId];
            Require(journey.Active && member.ActiveJourneyId==journey.JourneyId && member.CurrentAcademyId<0 &&
                member.ResidenceCityId==journey.FromCityId, "New year retains the same journey and the traveller has not checked in early");
            float across=journey.ProgressAt(runner.MapMonth(host.CalendarDay));
            Require(roads.TryScholarPosition(journey.JourneyId,across,out var next),"New-year route location is available");
            nav.BeginTownView(next,regionalPixels,host.CalendarDay);
            for (int i=0;i<7;i++) yield return null;
            capture("06_journey_new_year.png");
            At(journey.ArrivalMonth-1,.99999);
            nav.BeginTownView(destination,regionalPixels,host.CalendarDay);
            for (int i=0;i<9;i++) yield return null;
            actor=roads.ScholarActor(journey.JourneyId);
            Require(actor && actor.gameObject.activeInHierarchy,"Scholar is visible on the actual destination academy approach immediately before arrival");
            capture("07_destination_academy_approach.png");
            // Monthly arrivals run before the annual invitation round when both fall on the same boundary.
            empire.Month++; AW3Systems.Month(empire); Clock(.05);
            for (int i=0;i<7;i++) yield return null;
            Require(!journey.Active && !member.InTransit && member.ResidenceCityId==journey.ToCityId &&
                member.CurrentAcademyId==journey.TargetAcademyId && empire.People[journey.PersonId].City?.Id==journey.ToCityId &&
                !roads.ScholarActor(journey.JourneyId) && Shown("town-scholar-journey",journey)==null &&
                AW3SchoolAdapter.GetAcademyPresentScholars(empire,journey.TargetAcademyId).Any(m=>m.PersonId==journey.PersonId),
                $"Arrival removed the map transport and checked person {journey.PersonId} into {journey.TargetAcademyName}, city {journey.ToCityId}");
            capture("08_arrived_academy.png");
            if (empire.Month%12==0) AW3Systems.Year(empire);
        }
    }
}
#endif
