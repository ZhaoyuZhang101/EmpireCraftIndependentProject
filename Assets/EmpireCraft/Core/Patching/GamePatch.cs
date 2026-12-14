using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace EmpireCraft.Core.Patching
{
    // 补丁升级(用户 2026-12-10 "我希望最好还能有补丁升级"，选的是游戏增量更新)：
    // 每次发版由 Tools/Patch/make_patch.py 给整个游戏目录列一份清单(每个文件的路径、大小、SHA-256、下载地址)，
    // 只把这一版新出现的文件内容按 SHA-256 命名传到 GitHub Release；没变的文件沿用旧版的下载地址。
    // 游戏里拿最新清单和本地文件逐个比对，只下不一样的，暂存到 _update 下，退出后由一个小脚本换上再重开。
    // 存档在 persistentDataPath，不在游戏目录里，补丁碰不到；删文件也只删旧清单里有、新清单里没有的。
    public sealed class PatchFile
    {
        [JsonProperty("path")] public string Path = "";
        [JsonProperty("size")] public long Size;
        [JsonProperty("sha256")] public string Sha256 = "";
        [JsonProperty("url")] public string Url = "";
    }

    public sealed class PatchManifest
    {
        public const string FileName = "patch_manifest.json";
        public const string DefaultUrl =
            "https://github.com/ZhaoyuZhang101/EmpireCraftIndependentProject/releases/latest/download/" + FileName;

        [JsonProperty("build")] public int Build;
        [JsonProperty("version")] public string Version = "";
        [JsonProperty("exe")] public string Exe = "";
        [JsonProperty("notes")] public string Notes = "";
        [JsonProperty("files")] public List<PatchFile> Files = new();

        public static PatchManifest Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                PatchManifest m = JsonConvert.DeserializeObject<PatchManifest>(json);
                if (m?.Files == null) return null;
                return m.Files.All(f => GamePatch.SafePath(f.Path) && !string.IsNullOrEmpty(f.Sha256)) ? m : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public static PatchManifest ReadLocal(string root)
        {
            string path = System.IO.Path.Combine(root, FileName);
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
        }

        public static string UpdateUrl(string root)
        {
            // 游戏目录里放一个 update_url.txt 可改清单地址(测试、镜像用)
            string custom = System.IO.Path.Combine(root, "update_url.txt");
            if (File.Exists(custom))
            {
                string url = File.ReadAllText(custom).Trim();
                if (url.Length > 0) return url;
            }
            return DefaultUrl;
        }
    }

    public sealed class PatchPlan
    {
        public PatchManifest Remote;
        public readonly List<PatchFile> Downloads = new();
        public readonly List<string> Deletions = new();
        public long DownloadBytes => Downloads.Sum(f => f.Size);
        public bool Empty => Downloads.Count == 0 && Deletions.Count == 0;
    }

    public static class GamePatch
    {
        public const string StagingFolder = "_update";

        // 清单里的路径只许是游戏目录下的相对路径
        public static bool SafePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (path.IndexOf(':') >= 0 || path.StartsWith("/") || path.StartsWith("\\")) return false;
            string[] parts = path.Replace('\\', '/').Split('/');
            if (parts.Any(p => p.Length == 0 || p == "." || p == "..")) return false;
            return !parts[0].Equals(StagingFolder, StringComparison.OrdinalIgnoreCase);
        }

        public static string Sha256Of(string file)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(file);
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder sb = new(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        // 和最新清单逐个比对：大小不同直接算要下，大小相同再算 SHA-256。
        // progress(已核对文件数, 总数)，在后台线程上跑
        public static PatchPlan Plan(string root, PatchManifest local, PatchManifest remote, Action<int, int> progress = null)
        {
            PatchPlan plan = new() { Remote = remote };
            int done = 0;
            foreach (PatchFile f in remote.Files)
            {
                string path = Path.Combine(root, f.Path);
                bool same = File.Exists(path) && new FileInfo(path).Length == f.Size &&
                            string.Equals(Sha256Of(path), f.Sha256, StringComparison.OrdinalIgnoreCase);
                if (!same) plan.Downloads.Add(f);
                progress?.Invoke(++done, remote.Files.Count);
            }
            if (local != null)
            {
                HashSet<string> keep = new(remote.Files.Select(f => Norm(f.Path)), StringComparer.OrdinalIgnoreCase);
                foreach (PatchFile f in local.Files)
                    if (!keep.Contains(Norm(f.Path)) && File.Exists(Path.Combine(root, f.Path)))
                        plan.Deletions.Add(f.Path);
            }
            return plan;
        }

        private static string Norm(string path) => path.Replace('\\', '/');

        public static string StagingRoot(string root, int build) => Path.Combine(root, StagingFolder, build.ToString());

        public static string StagedPath(string root, int build, PatchFile f) =>
            Path.Combine(StagingRoot(root, build), "files", f.Path);

        // 写安装脚本：等游戏进程退出，把暂存的文件换上(文件被占用就重试)，删掉新版不要的文件，
        // 最后换上新清单、清掉暂存、重开游戏。清单最后换，中途断了下次启动会重新比对补齐
        public static string WriteInstaller(string root, PatchPlan plan, int processId, string exePath)
        {
            int build = plan.Remote.Build;
            string stage = StagingRoot(root, build);
            Directory.CreateDirectory(stage);
            File.WriteAllText(Path.Combine(stage, PatchManifest.FileName), plan.Remote.ToJson(), new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(stage, "copy.txt"), plan.Downloads.Select(f => f.Path), new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(stage, "delete.txt"), plan.Deletions, new UTF8Encoding(false));

            string script = Path.Combine(stage, "apply.ps1");
            string ps = $@"$ErrorActionPreference = 'Stop'
$root = {Quote(root)}
$stage = {Quote(stage)}
$exe = {Quote(exePath)}
$log = Join-Path $stage 'apply.log'
function Note($m) {{ Add-Content -LiteralPath $log -Value ((Get-Date -Format s) + ' ' + $m) -Encoding UTF8 }}
function Retry($action) {{
    for ($i = 0; $i -lt 40; $i++) {{
        try {{ & $action; return }} catch {{ Start-Sleep -Milliseconds 250 }}
    }}
    & $action
}}
try {{
    Wait-Process -Id {processId} -Timeout 120 -ErrorAction SilentlyContinue
    Note 'game closed, applying build {build}'
    foreach ($rel in [IO.File]::ReadAllLines((Join-Path $stage 'copy.txt'))) {{
        if ($rel -eq '') {{ continue }}
        $src = Join-Path (Join-Path $stage 'files') $rel
        $dst = Join-Path $root $rel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Retry {{ Copy-Item -LiteralPath $src -Destination $dst -Force }}
    }}
    foreach ($rel in [IO.File]::ReadAllLines((Join-Path $stage 'delete.txt'))) {{
        if ($rel -eq '') {{ continue }}
        $dst = Join-Path $root $rel
        if (Test-Path -LiteralPath $dst) {{ Retry {{ Remove-Item -LiteralPath $dst -Force }} }}
    }}
    Copy-Item -LiteralPath (Join-Path $stage '{PatchManifest.FileName}') -Destination (Join-Path $root '{PatchManifest.FileName}') -Force
    Note 'done'
    Set-Location -LiteralPath $root
    Remove-Item -LiteralPath (Join-Path $root '{StagingFolder}') -Recurse -Force -ErrorAction SilentlyContinue
}} catch {{
    Note ('failed: ' + $_)
}}
Start-Process -FilePath $exe -WorkingDirectory $root
";
            // Windows PowerShell 5.1 要带 BOM 才按 UTF-8 读中文路径
            File.WriteAllText(script, ps, new UTF8Encoding(true));
            return script;
        }

        private static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
    }
}
