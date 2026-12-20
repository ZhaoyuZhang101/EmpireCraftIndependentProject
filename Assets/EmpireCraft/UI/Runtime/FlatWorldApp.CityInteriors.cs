using EmpireCraft.Core;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // Connects the 3D Cutaway Building Interior window and CK3-Style 3D Royal Court window
    // into FlatWorldApp's HUD shell.
    public sealed partial class FlatWorldApp
    {
        AW3BuildingInteriorWindow buildingInteriorWindow;
        AW3RoyalCourtWindow royalCourtWindow;

        public AW3BuildingInteriorWindow BuildingInteriorWindow => buildingInteriorWindow;
        public AW3RoyalCourtWindow RoyalCourtWindow => royalCourtWindow;

        readonly System.Collections.Generic.List<TownSoldier> exteriorDetail=new(96);

        bool StationedOutside(TownSoldier person)
        {
            if(!townDemo)return false;
            if(townDemo.InStreets)return townDemo.Streets.PostedOutside(person);
            var view=townDemo.DetailView;
            if(view==null || !view.InDetail || view.Site.Tile!=person.Station)return false;
            int slots=view.Town.Represented(TownGuardRole.Infantry);
            if(slots==0)return false;
            TownWallDefense.PresentInfantry(view.Site.City,view.Site.Key,view.Site.Tile,exteriorDetail,slots);
            foreach(var post in exteriorDetail)if(person.Identity==post.Identity)return true;
            return false;
        }

        public void OpenBuildingInterior(BuildingInteriorSnapshot snapshot)
        {
            if (snapshot == null)
            {
                SetStatus("此建筑尚未完工，暂无室内场景。");
                return;
            }
            if (hudWindowKey == "aw3_building_interior" && buildingInteriorWindow != null && ReferenceEquals(hudWindow, buildingInteriorWindow))
            {
                if (buildingInteriorWindow.IsCollapsed) buildingInteriorWindow.SetCollapsed(false);
                buildingInteriorWindow.LoadSnapshot(snapshot);
                return;
            }
            DisposeCityInteriors();
            buildingInteriorWindow = new AW3BuildingInteriorWindow(
                () => { DisposeCityInteriors(); CloseHudWindow(); },
                personId =>
                {
                    var cw = CoreHere();
                    if (cw == null || personId < 0 || personId >= cw.People.Count) return;
                    var person = cw.People[personId];
                    if (person != null) OpenCoreClan(person.Clan, person);
                });
            buildingInteriorWindow.Stage.PostedOutside=StationedOutside;
            buildingInteriorWindow.LoadSnapshot(snapshot);
            OpenHudWindow("aw3_building_interior", buildingInteriorWindow, 0);
            SetStatus($"已进入 {snapshot.BuildingName} 内构（室内 {snapshot.Occupants.Count} 人）。");
        }

        public void OpenRoyalCourt(Realm realm, string architectureFamily = "Huaxia", string cultureFamily = "Huaxia")
        {
            var w = CoreHere();
            if (w == null || realm == null || !realm.Alive)
            {
                SetStatus("当前城池暂无可观摩的王宫朝会。");
                return;
            }
            var session = CK3CourtEventEngine.OpenSession(w, realm, architectureFamily, cultureFamily);
            if (session == null) return;

            if (hudWindowKey == "aw3_royal_court" && royalCourtWindow != null && ReferenceEquals(hudWindow, royalCourtWindow))
            {
                if (royalCourtWindow.IsCollapsed) royalCourtWindow.SetCollapsed(false);
                royalCourtWindow.LoadSession(session);
                return;
            }
            DisposeCityInteriors();
            royalCourtWindow = new AW3RoyalCourtWindow(
                CoreHere,
                () => { DisposeCityInteriors(); CloseHudWindow(); },
                personId =>
                {
                    var cw = CoreHere();
                    if (cw == null || personId < 0 || personId >= cw.People.Count) return;
                    var person = cw.People[personId];
                    if (person != null) OpenCoreClan(person.Clan, person);
                });
            royalCourtWindow.Stage.PostedOutside=StationedOutside;
            royalCourtWindow.LoadSession(session);
            OpenHudWindow("aw3_royal_court", royalCourtWindow, 0);
            SetStatus($"已进入 {realm.Name} 宫廷朝会：可亲自裁断御前事件，或开启自动观朝看领主施政。");
        }

        internal void TickCityInteriors(float dt)
        {
            if (buildingInteriorWindow != null)
            {
                if (!ReferenceEquals(hudWindow, buildingInteriorWindow))
                {
                    buildingInteriorWindow.Dispose();
                    buildingInteriorWindow = null;
                }
                else
                {
                    buildingInteriorWindow.Tick(dt);
                }
            }
            if (royalCourtWindow != null)
            {
                if (!ReferenceEquals(hudWindow, royalCourtWindow))
                {
                    royalCourtWindow.Dispose();
                    royalCourtWindow = null;
                }
                else
                {
                    royalCourtWindow.Tick(dt);
                }
            }
        }

        internal void DisposeCityInteriors()
        {
            if (buildingInteriorWindow != null)
            {
                buildingInteriorWindow.Dispose();
                buildingInteriorWindow = null;
            }
            if (royalCourtWindow != null)
            {
                royalCourtWindow.Dispose();
                royalCourtWindow = null;
            }
        }
    }
}
