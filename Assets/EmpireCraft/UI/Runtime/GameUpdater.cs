using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using EmpireCraft.Core.Patching;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace Orbis.Flat
{
    // 游戏增量更新(见 EmpireCraft.Core.Patching.GamePatch)：启动时静默查一次最新清单，有新版就在状态栏提示；
    // 「存档与高度图」页的「游戏更新」卡上下载、安装。只在发布版里生效(游戏目录里有 patch_manifest.json)。
    internal sealed class GameUpdater : MonoBehaviour
    {
        internal enum Phase { Off, Idle, Checking, UpToDate, Available, Downloading, Ready, Failed }

        internal static Phase State { get; private set; } = Phase.Idle;
        internal static string Message { get; private set; } = "";
        internal static float Progress { get; private set; }
        internal static PatchManifest Local { get; private set; }
        internal static PatchPlan Plan { get; private set; }
        internal static event Action Changed;

        private static GameUpdater runner;
        private static string Root => Path.GetDirectoryName(Application.dataPath);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Application.isEditor || Application.platform != RuntimePlatform.WindowsPlayer)
            {
                Set(Phase.Off, "编辑器和非 Windows 版不走补丁更新。");
                return;
            }
            Local = PatchManifest.ReadLocal(Root);
            if (Local == null)
            {
                Set(Phase.Off, "这份游戏不是从发布包装的(没有 " + PatchManifest.FileName + ")，无法补丁更新。");
                return;
            }
            Check();
        }

        private static GameUpdater Runner()
        {
            if (runner) return runner;
            var go = new GameObject("Game updater") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            return runner = go.AddComponent<GameUpdater>();
        }

        internal static string LocalVersion => Local == null ? "开发版" : $"{Local.Version}（第 {Local.Build} 版）";

        internal static void Check()
        {
            if (State == Phase.Off || State == Phase.Checking || State == Phase.Downloading) return;
            Runner().StartCoroutine(CheckRoutine());
        }

        internal static void Download()
        {
            if (State != Phase.Available || Plan == null) return;
            Runner().StartCoroutine(DownloadRoutine());
        }

        internal static void InstallAndRestart()
        {
            if (State != Phase.Ready || Plan == null) return;
            try
            {
                string exe = Process.GetCurrentProcess().MainModule?.FileName ?? Path.Combine(Root, Local.Exe);
                string script = GamePatch.WriteInstaller(Root, Plan, Process.GetCurrentProcess().Id, exe);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(script),
                });
                Application.Quit();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Set(Phase.Failed, "启动安装失败：" + e.Message);
            }
        }

        private static IEnumerator CheckRoutine()
        {
            Set(Phase.Checking, "正在检查更新…");
            string url = PatchManifest.UpdateUrl(Root);
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Set(Phase.Failed, "检查更新失败：" + req.error);
                    yield break;
                }
                PatchManifest remote = PatchManifest.Parse(req.downloadHandler.text);
                if (remote == null)
                {
                    Set(Phase.Failed, "更新清单读不懂，稍后再试。");
                    yield break;
                }
                if (remote.Build <= Local.Build)
                {
                    Set(Phase.UpToDate, "已是最新版。");
                    yield break;
                }
                Set(Phase.Checking, $"发现新版 {remote.Version}，正在比对本地文件…");
                string root = Root;
                PatchManifest local = Local;
                Task<PatchPlan> task = Task.Run(() => GamePatch.Plan(root, local, remote, (done, total) => Progress = (float)done / Math.Max(1, total)));
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted)
                {
                    Set(Phase.Failed, "比对本地文件失败：" + task.Exception?.GetBaseException().Message);
                    yield break;
                }
                Plan = task.Result;
                Set(Phase.Available, $"新版 {remote.Version}（第 {remote.Build} 版）：要下载 {Plan.Downloads.Count} 个文件，共 {Size(Plan.DownloadBytes)}。" +
                                     (string.IsNullOrWhiteSpace(remote.Notes) ? "" : "\n" + remote.Notes.Trim()));
                FindFirstObjectByType<FlatWorldApp>()?.NotifyUpdateAvailable($"发现新版 {remote.Version}。");
            }
        }

        private static IEnumerator DownloadRoutine()
        {
            PatchPlan plan = Plan;
            long total = Math.Max(1, plan.DownloadBytes), done = 0;
            for (int i = 0; i < plan.Downloads.Count; i++)
            {
                PatchFile f = plan.Downloads[i];
                string target = GamePatch.StagedPath(Root, plan.Remote.Build, f);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                // 上次下到一半的：已经是对的就不重下
                if (File.Exists(target) && new FileInfo(target).Length == f.Size)
                {
                    Task<string> old = Task.Run(() => GamePatch.Sha256Of(target));
                    while (!old.IsCompleted) yield return null;
                    if (!old.IsFaulted && string.Equals(old.Result, f.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        done += f.Size;
                        continue;
                    }
                }
                using (UnityWebRequest req = new UnityWebRequest(f.Url, UnityWebRequest.kHttpVerbGET))
                {
                    req.downloadHandler = new DownloadHandlerFile(target) { removeFileOnAbort = true };
                    UnityWebRequestAsyncOperation op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        Progress = (done + (long)(req.downloadProgress * f.Size)) / (float)total;
                        Set(Phase.Downloading, $"正在下载 {i + 1}/{plan.Downloads.Count}：{f.Path}（{Progress:P0}）", false);
                        yield return null;
                    }
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Set(Phase.Available, $"下载 {f.Path} 失败：{req.error}。可再点一次继续，已下好的不会重下。");
                        yield break;
                    }
                }
                Task<string> hash = Task.Run(() => GamePatch.Sha256Of(target));
                while (!hash.IsCompleted) yield return null;
                if (hash.IsFaulted || !string.Equals(hash.Result, f.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(target); } catch (Exception) { }
                    Set(Phase.Available, $"{f.Path} 校验不对，已丢弃。可再点一次重下。");
                    yield break;
                }
                done += f.Size;
            }
            Progress = 1;
            Set(Phase.Ready, $"新版 {plan.Remote.Version} 已下载好。安装时游戏会关闭，换好文件后自动重开；存档不受影响，请先存档。");
        }

        private static void Set(Phase phase, string message, bool notify = true)
        {
            bool changed = phase != State;
            State = phase;
            Message = message;
            if (notify || changed) Changed?.Invoke();
        }

        internal static string Size(long bytes)
        {
            if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.0} GB";
            if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.0} MB";
            return $"{Math.Max(1, bytes / 1024)} KB";
        }
    }
}
