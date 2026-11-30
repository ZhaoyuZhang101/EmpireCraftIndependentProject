using System;

namespace EmpireCraft.Core
{
    // Single bridge funneling major AncientWarfare 3.0 fusion events (Hundred Schools debates,
    // guest ministers, civil exams, great uprisings, restorations, amnesty/guiyi, spy coups,
    // separate peaces) directly into NationChronicle (万国史馆) and the live HUD news feed.
    public static class AW3ChronicleBridge
    {
        public static void RecordRealmEvent(
            EmpireWorld w,
            Realm realm,
            PolityEventCategory category,
            string text,
            bool postToNews = true,
            int targetPolityId = -1,
            int targetPersonId = -1,
            int targetCityId = -1,
            int warId = -1)
        {
            if (w == null || realm == null || string.IsNullOrWhiteSpace(text)) return;
            string clean = text.Trim();
            ChronicleTracker.EnsureInitialized(w);
            var polity = w.Chronicle.ActiveForRealm(realm.Id);
            if (polity != null)
            {
                polity.Events.Add(new PolityEventEntry
                {
                    Month = w.Month,
                    Category = category,
                    Text = clean,
                    TargetPolityId = targetPolityId,
                    TargetPersonId = targetPersonId,
                    TargetCityId = targetCityId,
                    WarId = warId
                });
                w.AW3.BridgedEventCounts.TryGetValue(polity.PolityId, out int count);
                w.AW3.BridgedEventCounts[polity.PolityId] = count + 1;
            }
            if (postToNews)
            {
                w.News.Push(new NewsItem
                {
                    Month = w.Month,
                    KindId = "aw3_" + category.ToString().ToLowerInvariant(),
                    Group = "aw3",
                    Text = clean,
                    Level = NewsLevel.History,
                    RealmId = realm.Id,
                    Public = true,
                    OnScreen = true
                });
            }
        }
    }
}
