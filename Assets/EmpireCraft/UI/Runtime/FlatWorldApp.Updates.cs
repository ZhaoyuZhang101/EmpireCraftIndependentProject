using EmpireCraft.UI;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // 「存档与高度图」页的「游戏更新」卡(见 GameUpdater)
    public sealed partial class FlatWorldApp
    {
        internal void NotifyUpdateAvailable(string message) => SetStatus(message + "　可在「存档与高度图」页更新。");

        VisualElement BuildUpdateCard()
        {
            var card = Hud.Card("游戏更新", "iconHistory", "当前 " + GameUpdater.LocalVersion);
            Label text = Hud.Text(GameUpdater.Message, "ec-text");
            card.Add(text);
            var btns = new VisualElement(); btns.AddToClassList("ec-btns");
            VisualElement check = Hud.Button("ec-btn", null, "检查更新", GameUpdater.Check);
            VisualElement download = Hud.Button("ec-btn", null, "下载更新", GameUpdater.Download);
            VisualElement install = Hud.Button("ec-btn", null, "安装并重启", GameUpdater.InstallAndRestart);
            btns.Add(check); btns.Add(download); btns.Add(install);
            card.Add(btns);

            void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            void Sync()
            {
                var state = GameUpdater.State;
                text.text = GameUpdater.Message;
                Show(check, state == GameUpdater.Phase.Idle || state == GameUpdater.Phase.UpToDate || state == GameUpdater.Phase.Failed);
                Show(download, state == GameUpdater.Phase.Available);
                Show(install, state == GameUpdater.Phase.Ready);
                Show(btns, state != GameUpdater.Phase.Off);
            }
            Sync();
            card.schedule.Execute(Sync).Every(250);
            return card;
        }
    }
}
