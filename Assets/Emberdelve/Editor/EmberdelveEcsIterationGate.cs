#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Emberdelve.EditorTools
{
    // T4. Only in a disposable, synchronized test mirror. Never edit the original checkout.
    [InitializeOnLoad]
    public static class EmberdelveEcsIterationGate
    {
        private const string Source = "Assets/Emberdelve/ECS/Simulation/Combat/SliceCombatSystems.cs";
        private const string Key = "Emberdelve.EcsIteration.";
        private const int Passes = 7; // one discarded warm-up, then six timed passes
        private static int Pass => SessionState.GetInt(Key + "pass", -1);
        private static string Phase => SessionState.GetString(Key + "phase", "");
        private static string Output => SessionState.GetString(Key + "output", "");
        private static byte[] Original => Convert.FromBase64String(SessionState.GetString(Key + "original", ""));
        private static long Now => Stopwatch.GetTimestamp();

        static EmberdelveEcsIterationGate()
        {
            if (!Application.isBatchMode) return;
            CompilationPipeline.assemblyCompilationFinished += (path, _) =>
            {
                if (Phase == "compile" && Path.GetFileName(path) == "Emberdelve.Simulation.Combat.dll")
                    SessionState.SetBool(Key + "compiled", true);
            };
            EditorApplication.playModeStateChanged += OnPlayState;
            if (Phase == "compile") EditorApplication.delayCall += Reloaded;
        }

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-emberOut");
            if (!Application.isBatchMode || !EmberdelveGateSuite.Active || i < 0 || i + 1 >= args.Length)
                throw new InvalidOperationException("Run through Run-All -Set EcsIteration on a mirror.");
            var output = new DirectoryInfo(args[i + 1]);
            var checkout = output.Parent?.Parent?.Parent?.Parent;
            var mirror = Directory.GetParent(Application.dataPath);
            if (checkout == null || !Directory.Exists(Path.Combine(checkout.FullName, ".git")) ||
                Directory.Exists(Path.Combine(mirror.FullName, ".git")) || File.Exists(Path.Combine(mirror.FullName, ".git")) ||
                string.Equals(mirror.FullName, checkout.FullName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(mirror.FullName, Environment.CurrentDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected a disposable mirror and separate Run-All output.");
            for (var dir = new FileInfo(Source).Directory; dir != null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Linked mirror path refused.");
            var bytes = File.ReadAllBytes(Source);
            if ((File.GetAttributes(Source) & FileAttributes.ReparsePoint) != 0 ||
                !bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(checkout.FullName, Source))))
                throw new InvalidOperationException("Expected synchronized combat source.");
            EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Emberdelve_Level01.unity");
            SessionState.SetString(Key + "output", Path.Combine(output.FullName, "iteration.csv"));
            SessionState.SetString(Key + "original", Convert.ToBase64String(bytes));
            File.WriteAllText(Output, "pass,warmup,compile_reload_ms,enter_play_ms,total_ms\n");
            Edit(0);
        }

        private static byte[] Version(int pass) => pass < 0 || pass >= Passes ? Original :
            Original.Concat(Encoding.ASCII.GetBytes("\n// Temporary compile probe " + pass + "\n")).ToArray();

        private static void Edit(int pass)
        {
            try
            {
                if (!File.ReadAllBytes(Source).SequenceEqual(Version(pass - 1)))
                    throw new IOException("Unexpected source change during measurement.");
                SessionState.SetInt(Key + "pass", pass);
                SessionState.SetBool(Key + "compiled", false);
                SessionState.SetString(Key + "phase", "compile");
                File.WriteAllBytes(Source, Version(pass));
                SessionState.SetString(Key + "start", Now.ToString());
                AssetDatabase.ImportAsset(Source, ImportAssetOptions.ForceUpdate);
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Reloaded()
        {
            try
            {
                if (EditorApplication.isUpdating || EditorApplication.isCompiling)
                {
                    EditorApplication.delayCall += Reloaded;
                    return;
                }
                if (!SessionState.GetBool(Key + "compiled", false) || !File.ReadAllBytes(Source).SequenceEqual(Version(Pass)))
                    throw new InvalidDataException("Combat runtime compilation or source verification failed.");
                if (Pass == Passes)
                {
                    if (File.ReadAllLines(Output).Length != Passes + 1)
                        throw new InvalidDataException("Incomplete iteration timings.");
                    Clear();
                    Debug.Log("[Emberdelve][EcsIteration] PASS checks=7 failures=0");
                    EmberdelveGateExit.Exit(0);
                    return;
                }
                SessionState.SetString(Key + "phase", "play");
                SessionState.SetString(Key + "play", Now.ToString());
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e) { Fail(e); }
        }

        private static void OnPlayState(PlayModeStateChange state)
        {
            try
            {
                if (state == PlayModeStateChange.EnteredPlayMode && Phase == "play")
                {
                    long end = Now;
                    long start = long.Parse(SessionState.GetString(Key + "start", ""));
                    long play = long.Parse(SessionState.GetString(Key + "play", ""));
                    double scale = 1000.0 / Stopwatch.Frequency;
                    File.AppendAllText(Output, FormattableString.Invariant(
                        $"{Pass},{Pass == 0},{(play - start) * scale:F3},{(end - play) * scale:F3},{(end - start) * scale:F3}\n"));
                    SessionState.SetString(Key + "phase", "return");
                    EditorApplication.ExitPlaymode();
                }
                else if (state == PlayModeStateChange.EnteredEditMode && Phase == "return")
                    EditorApplication.delayCall += () => Edit(Pass + 1);
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Clear()
        {
            SessionState.EraseString(Key + "phase");
            SessionState.EraseString(Key + "original");
            SessionState.EraseInt(Key + "pass");
        }

        private static void Fail(Exception error)
        {
            try
            {
                if (Pass >= 0 && Pass < Passes && File.ReadAllBytes(Source).SequenceEqual(Version(Pass)))
                    File.WriteAllBytes(Source, Original);
            }
            finally
            {
                Clear();
                Debug.LogError("[Emberdelve][EcsIteration] FAIL checks=7 failures=1 " + error);
                EmberdelveGateExit.Exit(1);
            }
        }
    }
}
#endif
