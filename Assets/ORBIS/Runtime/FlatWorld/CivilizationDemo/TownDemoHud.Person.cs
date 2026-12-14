using EmpireCraft.Core;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        TownCivilizationDemo profileOwner;
        VisualElement profileWindow, healthBar, satietyBar;
        Label profileTitle, profileRole, profileActivity, healthText, satietyText, familyText, treeText;
        Button genealogyButton, spouseButton, courtButton;
        ScrollView profileScroll;
        TownPersonRef displayedPerson;
        bool showingTree;
        VisualElement treePages;
        Button prevPage, nextPage;
        int treePage, treeMonth, treePeople;
        Label monarchPin, streetPersonPin;
        bool monarchPinned, streetPersonPinned;

        void InitializeProfile(TownCivilizationDemo owner)
        {
            profileOwner = owner;
            monarchPin = Text(Root, "town-monarch-pin");
            Visible(monarchPin, false);
            streetPersonPin = Text(Root, "town-person-pin");
            Visible(streetPersonPin, false);
            profileWindow = Box(Root, "town-profile");
            profileWindow.name = "townPersonWindow";
            profileWindow.pickingMode = PickingMode.Position;
            var heading = Box(profileWindow, "town-row");
            profileTitle = Text(heading, "town-actor-title"); profileTitle.name = "townPersonName";
            Action(heading, "关闭", owner.ClosePerson).name = "townPersonClose";
            profileRole = Text(profileWindow, "town-context");
            profileScroll = new ScrollView(ScrollViewMode.Vertical);
            profileScroll.AddToClassList("town-profile-scroll");
            profileWindow.Add(profileScroll);
            var body = profileScroll.contentContainer;
            healthText = Text(body, "town-summary"); healthText.name = "townPersonHealth";
            healthBar = Box(Box(body, "town-vital-track"), "town-health-fill");
            satietyText = Text(body, "town-summary"); satietyText.name = "townPersonSatiety";
            satietyBar = Box(Box(body, "town-vital-track"), "town-satiety-fill");
            profileActivity = Text(body, "town-profile-note");
            Text(body, "town-profile-label").text = "家庭成员";
            familyText = Text(body, "town-profile-note"); familyText.name = "townPersonFamily";
            spouseButton = Action(body, "", owner.InspectSpouse); spouseButton.name = "townPersonSpouse";
            courtButton = Action(body, "入殿观朝（宫廷朝会）", owner.OpenRoyalCourtForDetailed); courtButton.name = "townOpenRoyalCourt";
            genealogyButton = Action(body, "查看族谱", ToggleGenealogy); genealogyButton.name = "townPersonGenealogy";
            treeText = Text(body, "town-profile-note"); treeText.name = "townPersonTree";
            treePages = Box(body, "town-controls");
            prevPage = Action(treePages, "上一页", () => { if (treePage > 0) { treePage--; ReadTree(); } });
            nextPage = Action(treePages, "下一页", () => { treePage++; ReadTree(); });
            body.Add(guardControls);
            profileWindow.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            profileWindow.RegisterCallback<PointerUpEvent>(e => e.StopPropagation());
            profileWindow.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            HideProfile();
        }

        internal void HideProfile()
        {
            if (profileWindow == null) return;
            Visible(profileWindow, false);
            displayedPerson = default;
            showingTree = false;
            treePage = 0;
            treeText.text = "";
            Visible(treeText, false);
            Visible(treePages, false);
        }

        void RefreshProfile(TownDemoView view)
        {
            if ((view == null && !profileOwner.InStreets) || !profileOwner.Inspected.IsValid)
            {
                if (displayedPerson.IsValid) HideProfile();
                return;
            }
            if (!profileOwner.TryReadPerson(out var profile)) { profileOwner.ClosePerson(); return; }
            if (displayedPerson != profileOwner.Inspected)
            {
                showingTree = false;
                treePage = 0;
                profileScroll.scrollOffset = UnityEngine.Vector2.zero;
                treeText.text = "";
                displayedPerson = profileOwner.Inspected;
            }
            Visible(profileWindow, true);
            profileTitle.text = profile.Name;
            profileRole.text = $"{profile.Role}　·　{(profile.Female ? "女" : "男")}　·　{profile.Age} 岁";
            healthText.text = $"健康　{profile.Health} / 100";
            satietyText.text = $"饱食　{profile.Satiety} / 100";
            healthBar.style.width = Length.Percent(profile.Health);
            satietyBar.style.width = Length.Percent(profile.Satiety);
            profileActivity.text = profile.Activity;
            familyText.text = profile.Family;
            Visible(familyText, !profile.Spouse.IsValid);
            Visible(spouseButton, profile.Spouse.IsValid);
            if (profile.Spouse.IsValid) spouseButton.text = profile.Family;
            Visible(courtButton, profile.CanOpenRoyalCourt);
            if (!profile.MayReadGenealogy) showingTree = false;
            Visible(genealogyButton, profile.MayReadGenealogy);
            Visible(treeText, showingTree);
            if (!showingTree) Visible(treePages, false);
            else if (treeMonth != profileOwner.Empire.Month || treePeople != profileOwner.Empire.People.Count) ReadTree();
            genealogyButton.text = showingTree ? "收起族谱" : "查看族谱";
        }

        void ToggleGenealogy()
        {
            if (!profileOwner.TryReadPerson(out var profile) || !profile.MayReadGenealogy) return;
            showingTree = !showingTree;
            treePage = 0;
            if (showingTree) ReadTree();
            RefreshProfile(profileOwner.DetailView);
        }

        void ReadTree()
        {
            if (!showingTree || !profileOwner.TryReadPerson(out var profile) || !profile.MayReadGenealogy) return;
            var world = profileOwner.Empire;
            treeText.text = PersonHousehold.GenealogyPage(world, profile.Record, treePage, out bool more);
            treeMonth = world.Month; treePeople = world.People.Count;
            Visible(treePages, treePage > 0 || more);
            prevPage.SetEnabled(treePage > 0); nextPage.SetEnabled(more);
        }

        internal void PinMonarch(TownDemoView view, UnityEngine.Camera camera)
        {
            var actor = view.MonarchActor;
            var monarch = view.PalaceRuler;
            if (!actor || monarch == null || !actor.gameObject.activeInHierarchy) return;
            var bounds = actor.LocalModelBounds;
            var point = camera.WorldToScreenPoint(actor.transform.TransformPoint(bounds.center + UnityEngine.Vector3.up * bounds.extents.y));
            if (point.z <= 0 || !camera.pixelRect.Contains(point)) return;
            var local = Local(point);
            monarchPinned = true;
            monarchPin.text = "君主 · " + monarch.Name;
            monarchPin.style.left = local.x;
            monarchPin.style.top = local.y - 3;
            Visible(monarchPin, true);
        }

        internal void PinStreetPerson(LivingCitySurface layer, TownPersonRef selection)
        {
            if (!selection.IsValid || !layer.FindResident(selection,out var p) || !p.Drawn) return;
            var local = Local(layer.Frame.Screen(p.Head));
            if (!Root.contentRect.Contains(local)) return;
            streetPersonPinned = true;
            streetPersonPin.text = p.Name;
            streetPersonPin.style.left = local.x;
            streetPersonPin.style.top = local.y - 2;
            Visible(streetPersonPin,true);
        }

        internal void PinStreetPerson(TownDemoView view, TownPersonRef selection)
        {
            if (!selection.IsValid || !view.TryGetPedestrian(selection, out var p) || !p.Drawn) return;
            var local = Local(p.Head);
            if (!Root.contentRect.Contains(local)) return;
            streetPersonPinned = true;
            streetPersonPin.text = p.Name;
            streetPersonPin.style.left = local.x;
            streetPersonPin.style.top = local.y - 2;
            Visible(streetPersonPin, true);
        }
    }
}
