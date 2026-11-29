#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // Play Mode can use Unity's shipped D3D11 bytecode just like a Windows Player.
    // A source edit or different graphics configuration always uses the imported shader.
    internal static class FlatEditorSurfaceCache
    {
        const string Resource = "ORBIS/FlatWorld/LocalSurface";
        const string Asset = "Assets/ORBIS/Resources/" + Resource + ".shader";
        const string BundleName = "local-surface";
        const string CacheDir = "Tools/RenderingCache";
        const string BundlePath = CacheDir + "/LocalSurface.d3d11.bundle";
        const string StampPath = CacheDir + "/LocalSurface.d3d11.json";
        static readonly Regex Includes = new Regex(@"^[ \t]*#[ \t]*include(?:_with_pragmas)?[ \t]*[""<]([^"">]+)["">]", RegexOptions.Multiline);

        [Serializable]
        sealed class Stamp
        {
            public string unity, colorSpace, graphicsTier, sourceHash, bundleHash;
        }

        static bool dirty = true;
        static ulong artifactVersion;
        static GraphicsTier activeTier;
        static Shader selected, bundled;
        static AssetBundle bundle;
        static string loadedHash;

        static FlatEditorSurfaceCache()
        {
            AssemblyReloadEvents.beforeAssemblyReload += () => Release(false);
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) Release(true);
            };
        }

        static bool Compatible => EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64 &&
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11;

        internal static Shader Resolve()
        {
            if (!Application.isPlaying) return Resources.Load<Shader>(Resource);
            // Import callbacks also run for nested includes. Recheck their contents once after a refresh,
            // including when the editor is configured to enter Play Mode without reloading the domain.
            var version = AssetDatabase.GlobalArtifactDependencyVersion;
            var tier = Graphics.activeTier;
            if (!dirty && selected && version == artifactVersion && tier == activeTier) return selected;
            dirty = false;
            artifactVersion = version;
            activeTier = tier;
            selected = null;
            if (Compatible && File.Exists(StampPath) && File.Exists(BundlePath))
            {
                try
                {
                    var stamp = JsonUtility.FromJson<Stamp>(File.ReadAllText(StampPath));
                    if (stamp != null && stamp.unity == Application.unityVersion &&
                        stamp.colorSpace == QualitySettings.activeColorSpace.ToString() &&
                        stamp.graphicsTier == Graphics.activeTier.ToString() && stamp.sourceHash == SourceHash())
                    {
                        if (!bundle)
                        {
                            byte[] bytes = File.ReadAllBytes(BundlePath);
                            if (Digest(bytes) == stamp.bundleHash)
                            {
                                bundle = AssetBundle.LoadFromMemory(bytes);
                                bundled = bundle ? bundle.LoadAsset<Shader>(BundleName) : null;
                                loadedHash = stamp.bundleHash;
                            }
                        }
                        if (bundled && bundled.isSupported && loadedHash == stamp.bundleHash) selected = bundled;
                    }
                }
                catch (IOException) { /* The cache can be replaced during an editor session. */ }
                catch (UnauthorizedAccessException) { /* The source asset is still available. */ }
                catch (ArgumentException) { /* Invalid or incomplete stamp. */ }
            }
            if (!selected) selected = Resources.Load<Shader>(Resource);
            return selected;
        }

        static void Release(bool unloadShader)
        {
            selected = null;
            bundled = null;
            if (bundle) bundle.Unload(unloadShader);
            bundle = null;
            loadedHash = null;
            dirty = true;
        }

        // GetDependencies only returns the .shader for this importer. Follow nested includes
        // (including UnityCG), using the same order on all checkouts regardless of CRLF/LF.
        static string SourceHash()
        {
            var text = new StringBuilder();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var headers = Path.Combine(EditorApplication.applicationContentsPath, "CGIncludes");
            void AppendFile(string path)
            {
                path = Path.GetFullPath(path);
                if (!seen.Add(path)) return;
                string source = File.ReadAllText(path).Replace("\r\n", "\n");
                text.Append(source).Append('\0');
                foreach (Match match in Includes.Matches(source))
                {
                    string name = match.Groups[1].Value;
                    string include = Path.Combine(Path.GetDirectoryName(path), name);
                    if (!File.Exists(include)) include = File.Exists(name) ? name : Path.Combine(headers, name);
                    AppendFile(include);
                }
            }
            AppendFile(Asset);
            AppendFile("ProjectSettings/GraphicsSettings.asset");
            return Digest(Encoding.UTF8.GetBytes(text.ToString()));
        }

        static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        [MenuItem("ORBIS/Rendering/Rebuild Windows terrain shader cache", true)]
        static bool CanRebuild() => !EditorApplication.isPlayingOrWillChangePlaymode && Compatible;

        [MenuItem("ORBIS/Rendering/Rebuild Windows terrain shader cache")]
        public static void Rebuild()
        {
            if (!CanRebuild()) throw new InvalidOperationException("Use Windows x64 and D3D11 in Edit Mode.");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            string inputs = SourceHash();
            const string output = "Library/OrbisTerrainShaderBuild";
            Directory.CreateDirectory(output);
            var entry = new AssetBundleBuild
            {
                assetBundleName = BundleName, assetNames = new[] { Asset }, addressableNames = new[] { BundleName }
            };
            var options = BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle;
            if (!BuildPipeline.BuildAssetBundles(output, new[] { entry }, options, BuildTarget.StandaloneWindows64))
                throw new InvalidOperationException("Unity failed to compile the terrain shader bundle.");
            byte[] bytes = File.ReadAllBytes(Path.Combine(output, BundleName));
            if (inputs != SourceHash()) throw new IOException("Terrain shader inputs changed during the build.");
            var stamp = new Stamp
            {
                unity = Application.unityVersion, colorSpace = QualitySettings.activeColorSpace.ToString(),
                graphicsTier = Graphics.activeTier.ToString(), sourceHash = inputs, bundleHash = Digest(bytes)
            };
            Directory.CreateDirectory(CacheDir);
            File.WriteAllBytes(BundlePath, bytes);
            File.WriteAllText(StampPath, JsonUtility.ToJson(stamp, true) + "\n");
            dirty = true;
        }
    }
}
#endif
