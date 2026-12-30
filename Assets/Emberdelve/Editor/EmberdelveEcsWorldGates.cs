#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using Emberdelve.App;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Emberdelve.EditorTools
{
    public static class EmberdelveEcsLocalWorldGate
    {
        public static void Run() => EcsProbeGates.Begin(false);
    }

    public static class EmberdelveNetEcsWorldGate
    {
        public static void Run() => EcsProbeGates.Begin(true);
    }

    [InitializeOnLoad]
    internal static class EcsProbeGates
    {
        private const string Pending = "Emberdelve.EcsProbe.Pending";
        static EcsProbeGates()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending, false))
                EditorApplication.update += Poll;
        }

        internal static void RequireBatch()
        {
            if (!Application.isBatchMode || !EmberdelveGateSuite.Active)
                throw new InvalidOperationException("Run the ECS probes through Tools/Run-All.ps1 on a test mirror.");
        }

        internal static string Expected(bool loopback) => loopback
            ? "PASS local=0 server=1 client=1 scenes=2 requests=2 drivers=2 "
            : "PASS local=1 server=0 client=0 scenes=1 requests=1 drivers=0 ";

        internal static void Begin(bool loopback)
        {
            RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsProbeBuilder.MainScene);
            SessionState.SetBool(GameBootstrap.EditorProbeKey, loopback);
            SessionState.SetBool(Pending, true);
            EditorApplication.update += Poll;
            try { EditorApplication.EnterPlaymode(); }
            catch { Clear(); throw; }
        }

        private static void Clear()
        {
            EditorApplication.update -= Poll;
            SessionState.EraseBool(Pending);
            SessionState.EraseBool(GameBootstrap.EditorProbeKey);
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || EcsWorldProbe.Result == null) return;
            bool loopback = SessionState.GetBool(GameBootstrap.EditorProbeKey, false);
            Clear();
            bool pass = EcsWorldProbe.Result.StartsWith(Expected(loopback), StringComparison.Ordinal);
            Report(loopback ? "NetEcsWorld" : "EcsLocalWorld", pass, 1);
        }

        internal static void Report(string name, bool pass, int checks)
        {
            Debug.Log($"[Emberdelve][{name}] {(pass ? "PASS" : "FAIL")} checks={checks} failures={(pass ? 0 : 1)}");
            EmberdelveGateExit.Exit(pass ? 0 : 1);
        }
    }

    public static class EmberdelveNetEcsPlayerGate
    {
        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            int checks = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-emberOut");
                if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Missing -emberOut");
                string output = Path.GetFullPath(args[index + 1]);
                string exe = EmberdelvePlayerBuildCache.TestPlayerPath("EmberdelveNet.exe", "net-proof");
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { EmberdelveEcsProbeBuilder.MainScene },
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };
                if (!EmberdelvePlayerBuildCache.Build(options, "net-proof", out string error))
                    throw new InvalidOperationException(error);
                checks++;
                Verify(exe, Path.Combine(output, "ecs-local.log"), false);
                checks++;
                Verify(exe, Path.Combine(output, "ecs-loopback.log"), true);
                checks++;
            }
            catch (Exception error) { Debug.LogError("[Emberdelve][NetEcsPlayer] " + error); }
            EcsProbeGates.Report("NetEcsPlayer", checks == 3, Math.Min(checks + 1, 3));
        }

        private static void Verify(string exe, string log, bool loopback)
        {
            string flags = "-ember-ecs-proof" + (loopback ? " " + GameBootstrap.LoopbackFlag : "");
            using var child = Process.Start(VerificationPlayerLaunch.CreateStartInfo(exe, log, flags));
            if (child == null) throw new InvalidOperationException("Failed to launch " + exe);
            if (!child.WaitForExit(150000))
            {
                child.Kill();
                child.WaitForExit(10000);
                throw new TimeoutException(log);
            }
            string expected = "[EcsWorldProbe] " + EcsProbeGates.Expected(loopback);
            if (child.ExitCode != 0 || !File.ReadAllText(log).Contains(expected))
                throw new InvalidDataException($"exit={child.ExitCode} expected {expected} in {log}");
        }
    }
}
#endif
