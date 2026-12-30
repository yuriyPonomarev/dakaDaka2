#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>Content-addressed player cache. Test results are never cached.</summary>
    public static class EmberdelvePlayerBuildCache
    {
        const string Tag = "[Emberdelve][BuildCache] ";
        [Serializable] public sealed class Entry { public string path; public string hash; }
        [Serializable] public sealed class Manifest
        {
            public int schema = 1;
            public string key;
            public string payload;
            public Entry[] files;
        }

        static string Digest(Stream stream)
        {
            byte[] digest;
            if (Application.platform == RuntimePlatform.WindowsEditor) digest = WindowsSha256(stream);
            else using (var hash = SHA256.Create()) digest = hash.ComputeHash(stream);
            return BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
        }

        public static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            return Digest(stream);
        }

        static readonly HashSet<string> TextInputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".asset", ".meta", ".cs", ".json", ".unity", ".prefab", ".mat", ".controller", ".overrideController", ".anim", ".mask",
            ".asmdef", ".asmref", ".rsp", ".txt", ".shader", ".hlsl", ".cginc", ".shadergraph", ".shadersubgraph", ".uss", ".uxml",
            ".tss", ".inputactions", ".physicMaterial", ".lighting", ".playable", ".signal", ".spriteatlas", ".xml", ".yaml"
        };

        /// <summary>
        /// The hash of a build input. Text inputs hash with CRLF read as LF: the checkout holds Unity's YAML with CRLF
        /// (core.autocrlf) and Unity re-saves the URP and graphics settings with LF during a player build, so every build
        /// "changed" five inputs without changing them and was never stored (15 Dec 2026). Other files hash their exact bytes.
        /// </summary>
        public static string InputHash(string path)
        {
            if (!TextInputs.Contains(Path.GetExtension(path)) || new FileInfo(path).Length > 16 * 1024 * 1024) return HashFile(path);
            byte[] bytes = File.ReadAllBytes(path);
            int n = Array.IndexOf(bytes, (byte)'\r');
            if (n < 0) n = bytes.Length;
            else for (int i = n; i < bytes.Length; i++)
                if (bytes[i] != (byte)'\r' || i + 1 >= bytes.Length || bytes[i + 1] != (byte)'\n') bytes[n++] = bytes[i];
            using var stream = new MemoryStream(bytes, 0, n, false);
            return Digest(stream);
        }

        // Unity's Mono maps even SHA256Cng to managed SHA-256. Use Windows CNG directly
        // for streaming file hashes: identical SHA-256, without the managed multi-GB cost.
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr provider, string algorithm, string implementation, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCreateHash(IntPtr provider, out IntPtr hash, IntPtr buffer, uint bufferSize, IntPtr secret, uint secretSize, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptHashData(IntPtr hash, byte[] data, uint size, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptFinishHash(IntPtr hash, [Out] byte[] digest, uint size, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDestroyHash(IntPtr hash);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr provider, uint flags);

        static void CheckCrypto(int status)
        {
            if (status < 0) throw new CryptographicException("Windows SHA-256 failed: 0x" + status.ToString("X8"));
        }

        [ThreadStatic] static byte[] hashBuffer;

        static byte[] WindowsSha256(Stream stream)
        {
            IntPtr provider = IntPtr.Zero, hash = IntPtr.Zero;
            try
            {
                CheckCrypto(BCryptOpenAlgorithmProvider(out provider, "SHA256", null, 0));
                CheckCrypto(BCryptCreateHash(provider, out hash, IntPtr.Zero, 0, IntPtr.Zero, 0, 0));
                byte[] buffer = hashBuffer ??= new byte[128 * 1024];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                    CheckCrypto(BCryptHashData(hash, buffer, (uint)count, 0));
                byte[] digest = new byte[32];
                CheckCrypto(BCryptFinishHash(hash, digest, (uint)digest.Length, 0));
                return digest;
            }
            finally
            {
                if (hash != IntPtr.Zero) BCryptDestroyHash(hash);
                if (provider != IntPtr.Zero) BCryptCloseAlgorithmProvider(provider, 0);
            }
        }

        // Fail closed for links: don't silently omit external source or follow unbounded junctions.
        static IEnumerable<string> Files(string root)
        {
            foreach (string item in Directory.GetFileSystemEntries(root).OrderBy(x => x, StringComparer.Ordinal))
            {
                var attributes = File.GetAttributes(item);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked cache input/output: " + item);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (Path.GetFileName(item) == ".git") continue;
                    foreach (string child in Files(item)) yield return child;
                }
                else yield return item;
            }
        }

        public static string Fingerprint(string identity, IDictionary<string, string> roots) => Fingerprint(identity, Inventory(roots));

        /// <summary>Every input file as (root/relative path, content hash), in the fingerprint's order.</summary>
        public static List<KeyValuePair<string, string>> Inventory(IDictionary<string, string> roots)
        {
            var files = new List<KeyValuePair<string, string>>();
            foreach (var root in roots.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (!Directory.Exists(root.Value)) throw new DirectoryNotFoundException(root.Value);
                string full = Path.GetFullPath(root.Value).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (string file in Files(full))
                    files.Add(new KeyValuePair<string, string>(root.Key + "/" + file.Substring(full.Length).Replace('\\', '/'), InputHash(file)));
            }
            return files;
        }

        static string Fingerprint(string identity, List<KeyValuePair<string, string>> inventory)
        {
            var text = new StringBuilder(identity).Append('\n');
            foreach (var file in inventory) text.Append(file.Key).Append('\0').Append(file.Value).Append('\n');
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The inputs that differ between two inventories (added, removed or changed), at most eight named.</summary>
        static string Changes(List<KeyValuePair<string, string>> before, List<KeyValuePair<string, string>> after)
        {
            var old = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in before) old[file.Key] = file.Value;
            var changed = new List<string>();
            foreach (var file in after)
            {
                if (!old.TryGetValue(file.Key, out string hash)) changed.Add("+" + file.Key);
                else if (hash != file.Value) changed.Add("~" + file.Key);
                old.Remove(file.Key);
            }
            foreach (string gone in old.Keys) changed.Add("-" + gone);
            return " changed=" + changed.Count + (changed.Count > 0 ? " " + string.Join(" | ", changed.Take(8)) : "");
        }

        // Keep all input hashes in the lookup key. Only the comparison after a
        // successful build may accept these predictable writes on the disposable mirror.
        public sealed class BuildWrites
        {
            readonly string project;
            readonly Dictionary<string, string> originalHashes;
            readonly Dictionary<string, string> predicted = new Dictionary<string, string>(StringComparer.Ordinal);

            public BuildWrites(string project, List<KeyValuePair<string, string>> before)
            {
                this.project = project;
                originalHashes = before.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
                // URP ShaderBuildPreprocessor.UpdateShaderKeywordPrefiltering.
                Predict("Assets/Settings/PC/PC_High.asset", s => s
                    .Replace("\n  m_PrefilteringModeAdditionalLight: 4\n", "\n  m_PrefilteringModeAdditionalLight: 0\n")
                    .Replace("\n  m_PrefilteringModeForwardPlus: 1\n", "\n  m_PrefilteringModeForwardPlus: 2\n")
                    .Replace("\n  m_PrefilteringModeScreenSpaceOcclusion: 1\n", "\n  m_PrefilteringModeScreenSpaceOcclusion: 2\n"));
                Predict("Assets/Settings/PC/PC_Low.asset", s => s
                    .Replace("\n  m_PrefilteringModeDeferredRendering: 1\n", "\n  m_PrefilteringModeDeferredRendering: 2\n"));
                // Only the two input settings references at the end of preloadedAssets.
                Predict("ProjectSettings/ProjectSettings.asset", s => s.Replace(
                    "\n  - {fileID: 11400000, guid: 9e7be553448fa2546aea5752021cbcf7, type: 2}" +
                    "\n  - {fileID: -944628639613478452, guid: 60576623fb27a497f94096ae6ee59ff5, type: 3}\n  metroInputSource:",
                    "\n  - {fileID: 0}\n  - {fileID: 0}\n  metroInputSource:"));
            }

            static string TextDigest(string text)
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
                return Digest(stream);
            }

            void Predict(string path, Func<string, string> rewrite)
            {
                if (!originalHashes.TryGetValue(path, out string hash)) return;
                string original = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(project, path))).Replace("\r\n", "\n");
                if (TextDigest(original) == hash) predicted[path] = TextDigest(rewrite(original));
            }

            public bool Matches(List<KeyValuePair<string, string>> after)
            {
                var files = after.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
                foreach (var entry in originalHashes)
                {
                    if (!files.Remove(entry.Key, out string actual)) return false;
                    if (actual != entry.Value && (!predicted.TryGetValue(entry.Key, out string derived) || actual != derived))
                        return false;
                }

                // Entities SceneWithBuildConfigurationGUIDs creates a 48-byte descriptor
                // and matching DefaultImporter metadata. Existing descriptors stay pinned.
                const string folder = "Assets/SceneDependencyCache/";
                const string suffix = ".sceneWithBuildSettings";
                foreach (var path in files.Keys.Where(p => p.EndsWith(suffix, StringComparison.Ordinal)).ToArray())
                {
                    if (!path.StartsWith(folder, StringComparison.Ordinal) || path.Length != folder.Length + 32 + suffix.Length)
                        return false;
                    string guid = path.Substring(folder.Length, 32);
                    if (!Guid.TryParseExact(guid, "N", out _) || new FileInfo(Path.Combine(project, path)).Length != 48)
                        return false;
                    string meta = $"fileFormatVersion: 2\nguid: {guid}\nDefaultImporter:\n  externalObjects: {{}}\n" +
                        "  userData:\n  assetBundleName:\n  assetBundleVariant:\n";
                    if (!files.Remove(path + ".meta", out string digest) || digest != TextDigest(meta)) return false;
                    files.Remove(path);
                }
                return files.Count == 0;
            }
        }

        public static Manifest Describe(string key, string payload)
        {
            string root = Path.GetFullPath(payload).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return new Manifest { key = key, payload = Path.GetFileName(payload), files = Files(root)
                .Select(f => new Entry { path = f.Substring(root.Length).Replace('\\', '/'), hash = HashFile(f) }).ToArray() };
        }

        public static bool Valid(string key, string payload, Manifest manifest)
        {
            if (manifest == null || manifest.schema != 1 || manifest.key != key || manifest.files == null || manifest.files.Length == 0)
                return false;
            try
            {
                // Compare the complete inventory, including unexpected/removed files, not just the exe.
                var actual = Describe(key, payload).files;
                return actual.Length == manifest.files.Length && actual.Zip(manifest.files,
                    (a, b) => b != null && a.path == b.path && a.hash == b.hash).All(x => x);
            }
            catch (Exception) { return false; }
        }

        public static string TestPlayerPath(string requested, string profile)
        {
            if (!Application.isBatchMode) return requested;
            if (profile != "net-proof" && profile != "net-final") throw new ArgumentException("Unknown player profile");
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "HarnessPlayers", profile, Path.GetFileName(requested));
        }

        static bool StableDestination(string destination)
        {
            string root = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "HarnessPlayers");
            return new[] { "net-proof", "net-final" }.Any(profile =>
                string.Equals(Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar), Path.Combine(root, profile), StringComparison.OrdinalIgnoreCase));
        }

        static void RequirePlayerStopped(string exe)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            using (process)
            {
                try
                {
                    if (!process.HasExited && string.Equals(Path.GetFullPath(process.MainModule.FileName), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Player still running; refusing to replace " + exe);
                }
                catch (InvalidOperationException) { if (!process.HasExited) throw; }
            }
        }

        static void CopyPayload(string source, string destination, Manifest verified = null)
        {
            Directory.CreateDirectory(destination);
            // Stable paths prevent a new Windows Firewall application identity on every test run.
            // No overlay: unchanged payload stays in place; changed payload swaps whole directories.
            if (Directory.EnumerateFileSystemEntries(destination).Any())
            {
                if (!StableDestination(destination)) throw new IOException("Player output directory must be empty: " + destination);
                var contents = verified ?? Describe("copy", source);
                if (Valid(contents.key, destination, contents)) return;
                if ((File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked player output refused");
                foreach (string exe in Directory.GetFiles(destination, "*.exe")) RequirePlayerStopped(exe);
                string prepared = destination + ".next-" + Guid.NewGuid().ToString("N");
                string previous = destination + ".old-" + Guid.NewGuid().ToString("N");
                CopyPayload(source, prepared);
                MoveDirectoryWhenReleased(destination, previous);
                try { MoveDirectoryWhenReleased(prepared, destination); }
                catch (Exception publishError)
                {
                    try { MoveDirectoryWhenReleased(previous, destination); }
                    catch (Exception rollbackError)
                    { throw new AggregateException("Player publication and rollback both failed; prepared and prior payloads retained", publishError, rollbackError); }
                    throw;
                }
                // Retain the old generated payload for diagnosis; Tools/Clean-Artifacts.ps1 keeps only the newest one.
                return;
            }
            string root = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string file in Files(root))
            {
                string target = Path.Combine(destination, file.Substring(root.Length));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, false);
            }
        }

        static void MoveDirectoryWhenReleased(string source, string destination)
        {
            // Windows indexing/sync can briefly retain a just-copied or renamed directory.
            // Retry only the same rename, never delete/overlay either verified payload.
            for (int attempt = 0; ; attempt++)
            {
                try { Directory.Move(source, destination); return; }
                catch (IOException) when (attempt < 40)
                { System.Threading.Thread.Sleep(250); }
                catch (UnauthorizedAccessException) when (attempt < 40)
                { System.Threading.Thread.Sleep(250); }
            }
        }

        static string Identity(BuildPlayerOptions options, string profile)
        {
            return "player-cache-v2\n" + Application.unityVersion + "\n" + profile + "\n" + options.target + "\n" +
                options.options + "\n" + Path.GetFileName(options.locationPathName) + "\n" +
                string.Join("\n", options.extraScriptingDefines ?? Array.Empty<string>()) + "\n--scenes--\n" +
                string.Join("\n", options.scenes);
        }

        static Dictionary<string, string> Inputs(string project)
        {
            var roots = new Dictionary<string, string> {
                { "Assets", Path.Combine(project, "Assets") }, { "Packages", Path.Combine(project, "Packages") },
                { "ProjectSettings", Path.Combine(project, "ProjectSettings") }
            };
            // Registry/builtin packages are pinned by manifest/lock + Unity version. Mutable local/git
            // packages outside Packages also require a content hash, not just a package version string.
            foreach (var package in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
                if (package.source == UnityEditor.PackageManager.PackageSource.Local ||
                    package.source == UnityEditor.PackageManager.PackageSource.Git)
                    roots["resolved/" + package.name] = package.resolvedPath;
            return roots;
        }

        static bool PersistentAssetsDirty()
        {
            var dirty = Resources.FindObjectsOfTypeAll<UnityEngine.Object>()
                .Where(o => o != null && EditorUtility.IsPersistent(o) && EditorUtility.IsDirty(o) &&
                    // Imported shader/texture objects carry editor-side dirty flags even
                    // after SaveAssets. Their build inputs are source + importer metadata;
                    // native serialized resources and importer edits must still be clean.
                    (AssetDatabase.IsNativeAsset(o) || o is AssetImporter) &&
                    IsBuildInputPath(AssetDatabase.GetAssetPath(o)))
                .Select(o => o.GetType().Name + ":" + AssetDatabase.GetAssetPath(o)).Distinct().ToArray();
            if (dirty.Length > 0) Debug.Log(Tag + "DIRTY " + string.Join(" | ", dirty.Take(8)));
            return dirty.Length > 0;
        }

        public static bool IsBuildInputPath(string path) => path != null &&
            (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal) ||
             path.StartsWith("ProjectSettings/", StringComparison.Ordinal));

        public static bool Build(BuildPlayerOptions options, string profile, out string error)
        {
            error = null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (StableDestination(Path.GetDirectoryName(Path.GetFullPath(options.locationPathName)))) RequirePlayerStopped(options.locationPathName);
            bool enabled = Application.isBatchMode && Environment.GetEnvironmentVariable("EMBER_BUILD_CACHE") == "1";
            // The runner owns this disposable batch mirror. Persist builder-produced
            // resources before hashing so the snapshot describes the actual build state.
            // Never save the user's interactive Editor through this cache.
            if (enabled) AssetDatabase.SaveAssets();
            if (!enabled || PersistentAssetsDirty())
            {
                Debug.Log(Tag + "BYPASS profile=" + profile + " reason=" + (!enabled ? "disabled-or-interactive" : "dirty-persistent-assets"));
                return BuildFresh(options, out error);
            }
            try
            {
                string project = Directory.GetParent(Application.dataPath).FullName;
                var inputs = Inputs(project);
                string identity = Identity(options, profile);
                var inventory = Inventory(inputs);
                string key = Fingerprint(identity, inventory);
                string cache = Path.Combine(project, "Builds", "HarnessCache");
                Directory.CreateDirectory(cache);
                string record = Path.Combine(cache, key + ".json");
                Manifest manifest = null;
                try { if (File.Exists(record)) manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(record)); }
                catch (Exception) { /* corrupt/incomplete manifest is a miss */ }
                string payload = manifest != null && Guid.TryParseExact(manifest.payload, "N", out _) ? Path.Combine(cache, manifest.payload) : null;
                string destination = Path.GetDirectoryName(Path.GetFullPath(options.locationPathName));
                if (payload != null && Valid(key, payload, manifest) && File.Exists(Path.Combine(payload, Path.GetFileName(options.locationPathName))))
                {
                    CopyPayload(payload, destination, manifest);
                    if (key != Fingerprint(identity, inputs) || !Valid(key, destination, manifest))
                    { error = "Inputs or cached payload changed while copying"; return false; }
                    // The manifest's time is the entry's last use: Tools/Clean-Artifacts.ps1 keeps the most recently used.
                    try { File.SetLastWriteTimeUtc(record, DateTime.UtcNow); } catch (Exception) { }
                    Debug.Log(Tag + "HIT profile=" + profile + " key=" + key + " seconds=" + watch.Elapsed.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                    return true;
                }
                Debug.Log(Tag + "MISS profile=" + profile + " key=" + key);
                string fresh = Path.Combine(cache, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(fresh);
                var build = options;
                build.locationPathName = Path.Combine(fresh, Path.GetFileName(options.locationPathName));
                var writes = new BuildWrites(project, inventory);
                if (!BuildFresh(build, out error)) return false; // no manifest published on failure
                AssetDatabase.SaveAssets();
                var built = Inventory(inputs);
                bool changed = key != Fingerprint(identity, built);
                if ((changed && !writes.Matches(built)) || PersistentAssetsDirty())
                {
                    // A build hook can change source/settings. Deliver this successful fresh build,
                    // but never label it a reusable snapshot of the previous inputs.
                    CopyPayload(fresh, destination);
                    Debug.Log(Tag + "NOT_STORED profile=" + profile + " reason=inputs-changed-during-build" + Changes(inventory, built));
                    return true;
                }
                if (changed) Debug.Log(Tag + "DERIVED profile=" + profile + Changes(inventory, built));
                manifest = Describe(key, fresh);
                string temp = record + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(manifest, true));
                if (File.Exists(record)) File.Replace(temp, record, null); else File.Move(temp, record);
                CopyPayload(fresh, destination, manifest);
                Debug.Log(Tag + "STORED profile=" + profile + " key=" + key + " seconds=" + watch.Elapsed.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
            catch (Exception ex)
            {
                error = "build cache: " + ex.Message;
                return false; // never quietly run an unverifiable binary
            }
        }

        static bool BuildFresh(BuildPlayerOptions options, out string error)
        {
            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded && File.Exists(options.locationPathName);
            error = ok ? null : "build result=" + report.summary.result;
            return ok;
        }
    }
}
#endif
