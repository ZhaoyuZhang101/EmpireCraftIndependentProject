using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        AW3ScholarJourneyRecord selectedJourney;
        VisualElement scholarCard;
        Label scholarName, scholarPurpose, scholarRoute, scholarTime;
        bool scholarOnScreen;

        void InitializeScholarCard()
        {
            scholarCard = Box(Root, "town-profile");
            scholarCard.name = "town-scholar-details";
            var head = Box(scholarCard, "town-row");
            scholarName = Text(head, "town-actor-title");
            Action(head, "关闭", () => SelectScholar(null));
            scholarPurpose = Text(scholarCard, "town-context");
            scholarRoute = Text(scholarCard, "town-profile-note");
            scholarTime = Text(scholarCard, "town-secondary");
            Visible(scholarCard, false);
        }

        void BindScholarLabel(Label label)
        {
            label.RegisterCallback<PointerDownEvent>(e => { if (label.userData != null) e.StopPropagation(); });
            label.AddManipulator(new Clickable(() =>
            {
                if (label.userData is AW3ScholarJourneyRecord j && j.Active) SelectScholar(j);
                else if (label.userData is NotableLife life && life.OnRoad)
                {
                    SelectScholar(null);
                    profileOwner.CloseCityWindow();
                    profileOwner.InspectRecord(life.PersonId);
                }
            }));
        }

        internal void SelectScholar(AW3ScholarJourneyRecord journey)
        {
            selectedJourney = journey;
            if (journey == null) { scholarOnScreen = false; Visible(scholarCard, false); }
        }

        internal void PinScholar(AW3ScholarJourneyRecord journey, string caption, string destination, Vector2 screen, EmpireWorld world, double month)
        {
            Pin(false, caption, screen, 9, journey);
            if (selectedJourney != journey) return;
            scholarOnScreen = true;
            string Date(int value) => (world.StartYear + value / 12) + "年" + (value % 12 + 1) + "月";
            scholarName.text = journey.PersonName;
            var school = AW3SchoolCatalog.FindSchool(journey.SchoolId);
            scholarPurpose.text = (school?.Name ?? journey.SchoolId) + " · " + AW3SchoolCatalog.TravelPurposeName(journey.Purpose);
            scholarRoute.text = journey.FromCityName + " → " + journey.ToCityName +
                (destination != null ? "\n目的学院　" + destination : "");
            scholarTime.text = Date(journey.DepartureMonth) + " 出发\n" + Date(journey.ArrivalMonth) +
                " 预计抵达　" + Mathf.FloorToInt(100 * journey.ProgressAt(month)) + "%";
        }
    }
}
