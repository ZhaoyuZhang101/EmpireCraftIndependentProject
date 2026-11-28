using System;
using EmpireCraft.Core;
using EmpireCraft.UI;

namespace Orbis.Flat
{
    // Connects the Wikipedia-style 万国史馆 (NationWikiWindow) to FlatWorldApp's HUD shell,
    // allowing players to open either the World Index or any living/fallen realm's full encyclopedia
    // article from the 文明 rail, tile info card, or State archive window.
    public sealed partial class FlatWorldApp
    {
        NationWikiWindow nationWikiWindow;

        public void OpenNationWiki(int polityId = -1)
        {
            var w = CoreHere();
            if (w == null)
            {
                SetStatus("文明核心尚在初始化，请稍候打开万国史馆。");
                return;
            }
            ChronicleTracker.EnsureInitialized(w);
            if (hudWindowKey == "wiki" && nationWikiWindow != null && ReferenceEquals(hudWindow, nationWikiWindow))
            {
                if (nationWikiWindow.IsCollapsed) nationWikiWindow.SetCollapsed(false);
                if (polityId >= 0) nationWikiWindow.OpenArticle(polityId);
                else nationWikiWindow.Refresh();
                return;
            }
            nationWikiWindow?.Dispose();
            nationWikiWindow = new NationWikiWindow(
                CoreHere,
                () => { nationWikiWindow?.Dispose(); nationWikiWindow = null; CloseHudWindow(); },
                realmId =>
                {
                    var cw = CoreHere();
                    if (cw == null || realmId < 0 || realmId >= cw.Realms.Count) return;
                    var realm = cw.Realms[realmId];
                    if (realm != null && realm.Alive)
                    {
                        FocusCoreRealm(realm);
                        nationWikiWindow?.SetCollapsed(true);
                    }
                },
                personId =>
                {
                    var cw = CoreHere();
                    if (cw == null || personId < 0 || personId >= cw.People.Count) return;
                    var person = cw.People[personId];
                    if (person != null) OpenCoreClan(person.Clan, person);
                });
            OpenHudWindow("wiki", nationWikiWindow, polityId);
        }

        public void OpenNationWikiForRealm(Realm realm)
        {
            var w = CoreHere();
            if (w == null) { OpenNationWiki(-1); return; }
            ChronicleTracker.EnsureInitialized(w);
            int pid = realm != null ? w.Chronicle.PolityIdOfRealm(realm.Id) : -1;
            OpenNationWiki(pid);
        }
    }
}
