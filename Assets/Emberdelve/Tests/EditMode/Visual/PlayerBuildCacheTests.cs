using System;
using System.Collections.Generic;
using System.IO;
using Emberdelve.EditorTools;
using NUnit.Framework;

namespace Emberdelve.Tests.Harness
{
    public sealed class PlayerBuildCacheTests
    {
        string root;
        [SetUp] public void Setup()
        {
            root = Path.Combine(Path.GetTempPath(), "DakaCacheTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }
        [TearDown] public void Cleanup() { if (Directory.Exists(root)) Directory.Delete(root, true); }

        [Test] public void FingerprintTracksBytesNamesDeletionsAndProfileNotTimestamps()
        {
            string file = Path.Combine(root, "input.cs");
            File.WriteAllText(file, "aaaa");
            var inputs = new Dictionary<string, string> { { "Assets", root } };
            string initial = EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs);
            var time = File.GetLastWriteTimeUtc(file);
            File.SetLastWriteTimeUtc(file, time.AddSeconds(5));
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.EqualTo(initial));
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-final", inputs), Is.Not.EqualTo(initial));
            File.WriteAllText(file, "bbbb");
            File.SetLastWriteTimeUtc(file, time);
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(initial));
            File.WriteAllText(file, "aaaa");
            File.Move(file, file + ".renamed");
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(initial));
            File.Delete(file + ".renamed");
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(initial));
        }

        [Test] public void TextInputsIgnoreLineEndingsButNotContent()
        {
            // Unity re-saves the URP settings with LF during a build while the checkout holds CRLF (15 Dec 2026).
            string asset = Path.Combine(root, "PC_High.asset");
            File.WriteAllText(asset, "%YAML 1.1\r\nm_Name: PC_High\r\n");
            var inputs = new Dictionary<string, string> { { "Assets", root } };
            string crlf = EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs);
            File.WriteAllText(asset, "%YAML 1.1\nm_Name: PC_High\n");
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.EqualTo(crlf));
            File.WriteAllText(asset, "%YAML 1.1\nm_Name: PC_Low\n");
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(crlf));
            // A lone CR is content, and a binary input keeps its exact bytes.
            File.WriteAllText(asset, "%YAML 1.1\rm_Name: PC_High\r");
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(crlf));
            File.Delete(asset);
            string binary = Path.Combine(root, "image.png");
            File.WriteAllBytes(binary, new byte[] { 1, 13, 10, 2 });
            string exact = EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs);
            File.WriteAllBytes(binary, new byte[] { 1, 10, 2 });
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(exact));
        }

        [Test] public void AcceptOnlyPredictedBuildWritesAndKeepOriginalLookupKeysDistinct()
        {
            var assets = Directory.CreateDirectory(Path.Combine(root, "Assets")).FullName;
            var settings = Directory.CreateDirectory(Path.Combine(root, "ProjectSettings")).FullName;
            var pc = Directory.CreateDirectory(Path.Combine(assets, "Settings", "PC")).FullName;
            string high = Path.Combine(pc, "PC_High.asset");
            string low = Path.Combine(pc, "PC_Low.asset");
            string player = Path.Combine(settings, "ProjectSettings.asset");
            var inputs = new Dictionary<string, string> { { "Assets", assets }, { "ProjectSettings", settings } };
            File.WriteAllText(high, "URP:\r\n  m_PrefilteringModeForwardPlus: 1\r\n  m_RenderScale: 1\r\n");
            File.WriteAllText(low, "URP:\n  m_PrefilteringModeDeferredRendering: 1\n");
            File.WriteAllText(player, "  preloadedAssets:\n" +
                "  - {fileID: 11400000, guid: 9e7be553448fa2546aea5752021cbcf7, type: 2}\n" +
                "  - {fileID: -944628639613478452, guid: 60576623fb27a497f94096ae6ee59ff5, type: 3}\n  metroInputSource: 0\n");
            var writes = new EmberdelvePlayerBuildCache.BuildWrites(root, EmberdelvePlayerBuildCache.Inventory(inputs));
            string key = EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs);
            File.WriteAllText(high, "URP:\n  m_PrefilteringModeForwardPlus: 2\n  m_RenderScale: 1\n");
            Assert.That(writes.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.True);
            Assert.That(EmberdelvePlayerBuildCache.Fingerprint("net-proof", inputs), Is.Not.EqualTo(key));
            File.WriteAllText(low, "URP:\n  m_PrefilteringModeDeferredRendering: 2\n");
            File.WriteAllText(player, "  preloadedAssets:\n  - {fileID: 0}\n  - {fileID: 0}\n  metroInputSource: 0\n");
            Assert.That(writes.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.True);
            File.WriteAllText(high, "URP:\n  m_PrefilteringModeForwardPlus: 2\n  m_RenderScale: 0.75\n");
            Assert.That(writes.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
            File.WriteAllText(high, "URP:\n  m_PrefilteringModeForwardPlus: 2\n  m_RenderScale: 1\n");
            File.AppendAllText(player, "  companyName: Changed\n");
            Assert.That(writes.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
        }

        [Test] public void OnlyNewPairedEntitySceneDescriptorsAreBuildOutputs()
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "Assets", "SceneDependencyCache")).FullName;
            var inputs = new Dictionary<string, string> { { "Assets", Path.Combine(root, "Assets") } };
            var empty = new EmberdelvePlayerBuildCache.BuildWrites(root, EmberdelvePlayerBuildCache.Inventory(inputs));
            string guid = Guid.NewGuid().ToString("N");
            string scene = Path.Combine(dir, guid + ".sceneWithBuildSettings");
            File.WriteAllBytes(scene, new byte[48]);
            Assert.That(empty.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
            File.WriteAllText(scene + ".meta", "fileFormatVersion: 2\nguid: " + guid +
                "\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n");
            Assert.That(empty.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.True);
            var prior = new EmberdelvePlayerBuildCache.BuildWrites(root, EmberdelvePlayerBuildCache.Inventory(inputs));
            File.WriteAllBytes(scene, new byte[47]);
            Assert.That(prior.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
            Assert.That(empty.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
            File.WriteAllBytes(scene, new byte[48]);
            File.WriteAllText(Path.Combine(dir, "unrelated.asset"), "changed");
            Assert.That(empty.Matches(EmberdelvePlayerBuildCache.Inventory(inputs)), Is.False);
        }

        [TestCase(0)][TestCase(3)][TestCase(400001)]
        public void FileHashMatchesStandardSha256AcrossStreamingChunks(int length)
        {
            byte[] bytes = new byte[length];
            new Random(42).NextBytes(bytes);
            string file = Path.Combine(root, "hash-input");
            File.WriteAllBytes(file, bytes);
            using (var standard = System.Security.Cryptography.SHA256.Create())
            {
                string expected = BitConverter.ToString(standard.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                Assert.That(EmberdelvePlayerBuildCache.HashFile(file), Is.EqualTo(expected));
            }
        }

        [TestCase("modified")][TestCase("missing")][TestCase("extra")]
        public void OutputManifestRejectsAnyPayloadDrift(string change)
        {
            string file = Path.Combine(root, "player.exe");
            File.WriteAllText(file, "exe");
            Directory.CreateDirectory(Path.Combine(root, "player_Data"));
            string data = Path.Combine(root, "player_Data", "data");
            File.WriteAllText(data, "content");
            var manifest = EmberdelvePlayerBuildCache.Describe("key", root);
            Assert.That(EmberdelvePlayerBuildCache.Valid("key", root, manifest), Is.True);
            Assert.That(EmberdelvePlayerBuildCache.Valid("wrong", root, manifest), Is.False);
            if (change == "modified") File.WriteAllText(data, "changed");
            if (change == "missing") File.Delete(data);
            if (change == "extra") File.WriteAllText(Path.Combine(root, "stale.dll"), "extra");
            Assert.That(EmberdelvePlayerBuildCache.Valid("key", root, manifest), Is.False);
        }

        [Test] public void MissingOrIncompleteManifestNeverPasses()
        {
            Assert.That(EmberdelvePlayerBuildCache.Valid("key", root, null), Is.False);
            Assert.That(EmberdelvePlayerBuildCache.Valid("key", root, new EmberdelvePlayerBuildCache.Manifest { key = "key" }), Is.False);
            Assert.Throws<DirectoryNotFoundException>(() => EmberdelvePlayerBuildCache.Fingerprint("test",
                new Dictionary<string, string> { { "Packages", Path.Combine(root, "missing") } }));
        }

        [TestCase("Assets/Data/item.asset", true)]
        [TestCase("Packages/local/data.asset", true)]
        [TestCase("ProjectSettings/ProjectSettings.asset", true)]
        [TestCase("Library/unity default resources", false)]
        [TestCase("", false)]
        public void DirtyEditorWindowStateIsNotAnAuthoredBuildInput(string path, bool expected)
        {
            Assert.That(EmberdelvePlayerBuildCache.IsBuildInputPath(path), Is.EqualTo(expected));
        }
    }
}
