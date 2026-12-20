using System;
using EmpireCraft.Core;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // Connects the Lacquer 朝堂官署录 (AW3CourtWindow) to FlatWorldApp's HUD shell,
    // accessible from 国务 -> 世系 and via scripted / validation triggers.
    public sealed partial class FlatWorldApp
    {
        AW3CourtWindow aw3CourtWindow;

        public AW3CourtWindow Aw3CourtWindow => aw3CourtWindow;

        public void OpenAW3CourtWindow(Realm focusRealm = null, int initialPage = 0)
        {
            var w = CoreHere();
            if (w == null)
            {
                SetStatus("文明核心尚在初始化，请稍候打开朝堂官署录。");
                return;
            }
            int realmId = focusRealm != null && focusRealm.Alive ? focusRealm.Id : -1;
            if (hudWindowKey == "aw3_court" && aw3CourtWindow != null && ReferenceEquals(hudWindow, aw3CourtWindow))
            {
                if (aw3CourtWindow.IsCollapsed) aw3CourtWindow.SetCollapsed(false);
                aw3CourtWindow.SetFocusRealm(realmId, preferRealmScope: realmId >= 0);
                aw3CourtWindow.Show(initialPage);
                return;
            }
            aw3CourtWindow = new AW3CourtWindow(
                CoreHere,
                () => { aw3CourtWindow = null; CloseHudWindow(); },
                rid =>
                {
                    var cw = CoreHere();
                    if (cw == null || rid < 0 || rid >= cw.Realms.Count) return;
                    var realm = cw.Realms[rid];
                    if (realm != null && realm.Alive)
                    {
                        FocusCoreRealm(realm);
                        aw3CourtWindow?.SetCollapsed(true);
                    }
                },
                tile =>
                {
                    if (tile >= 0)
                    {
                        FocusCoreTile(tile);
                        aw3CourtWindow?.SetCollapsed(true);
                    }
                },
                personId =>
                {
                    var cw = CoreHere();
                    if (cw == null || personId < 0 || personId >= cw.People.Count) return;
                    var person = cw.People[personId];
                    if (person != null) OpenCoreClan(person.Clan, person);
                });
            aw3CourtWindow.SetFocusRealm(realmId, preferRealmScope: realmId >= 0);
            OpenHudWindow("aw3_court", aw3CourtWindow, initialPage);
        }

        // The same window, opened on the tree of suzerain, vassals and allies.
        void OpenAW3VassalTree(Realm realm)
        {
            OpenAW3CourtWindow(realm, 0);
            aw3CourtWindow?.ShowVassalTree();
        }
    }
}
