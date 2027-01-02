#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>Puts new code into a Development client that is there already. Scenes, assets and shaders stay as they were built.
    /// Tools/Showcase/Build-Client.ps1 decides when that is enough and starts it.</summary>
    internal static class ShowcaseBuild
    {
        private const string Output = "--ember-build-output";

        public static void BuildScripts()
        {
            bool done = false;
            try
            {
                var args = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(args, Output);
                string player = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
                if (!File.Exists(player)) throw new InvalidOperationException("No client to update at " + player);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { EmberdelvePaths.LobbyScenePath, EmberdelveEcsSliceBuilder.FloorScene },
                    locationPathName = player,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development | BuildOptions.BuildScriptsOnly
                });
                done = report.summary.result == BuildResult.Succeeded;
                Debug.Log($"[ShowcaseBuild] scripts only: {report.summary.result} seconds={report.summary.totalTime.TotalSeconds:F0}");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            EmberdelveGateExit.Exit(done ? 0 : 1);
        }
    }
}
#endif
