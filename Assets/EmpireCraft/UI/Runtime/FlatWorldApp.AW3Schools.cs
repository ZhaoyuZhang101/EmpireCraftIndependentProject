using System;
using EmpireCraft.Core;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // Connects the Lacquer 百家学派馆 (AW3SchoolsWindow) to FlatWorldApp's HUD shell,
    // accessible from 国务 -> 文明 and via scripted / validation triggers.
    public sealed partial class FlatWorldApp
    {
        AW3SchoolsWindow aw3SchoolsWindow;

        public AW3SchoolsWindow Aw3SchoolsWindow => aw3SchoolsWindow;

        public void OpenAW3SchoolsWindow(Realm focusRealm = null, int initialPage = 0)
        {
            var w = CoreHere();
            if (w == null)
            {
                SetStatus("文明核心尚在初始化，请稍候打开百家学派馆。");
                return;
            }
            int realmId = focusRealm != null && focusRealm.Alive ? focusRealm.Id : -1;
            if (hudWindowKey == "aw3_schools" && aw3SchoolsWindow != null && ReferenceEquals(hudWindow, aw3SchoolsWindow))
            {
                if (aw3SchoolsWindow.IsCollapsed) aw3SchoolsWindow.SetCollapsed(false);
                aw3SchoolsWindow.SetFocusRealm(realmId, preferRealmScope: realmId >= 0);
                aw3SchoolsWindow.Show(initialPage);
                return;
            }
            aw3SchoolsWindow = new AW3SchoolsWindow(
                CoreHere,
                () => { aw3SchoolsWindow = null; CloseHudWindow(); },
                rid =>
                {
                    var cw = CoreHere();
                    if (cw == null || rid < 0 || rid >= cw.Realms.Count) return;
                    var realm = cw.Realms[rid];
                    if (realm != null && realm.Alive)
                    {
                        FocusCoreRealm(realm);
                        aw3SchoolsWindow?.SetCollapsed(true);
                    }
                },
                tile =>
                {
                    if (tile >= 0)
                    {
                        FocusCoreTile(tile);
                        aw3SchoolsWindow?.SetCollapsed(true);
                    }
                },
                personId =>
                {
                    var cw = CoreHere();
                    if (cw == null || personId < 0 || personId >= cw.People.Count) return;
                    var person = cw.People[personId];
                    if (person != null) OpenCoreClan(person.Clan, person);
                });
            aw3SchoolsWindow.SetFocusRealm(realmId, preferRealmScope: realmId >= 0);
            OpenHudWindow("aw3_schools", aw3SchoolsWindow, initialPage);
        }
    }
}
