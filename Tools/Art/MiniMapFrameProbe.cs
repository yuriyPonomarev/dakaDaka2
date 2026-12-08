// Mirror-only review helper. Copy into the mirror's Assets/Editor, open that mirror, then call MiniMapFrameProbe.Run()
// by script eval (arguments through MiniMapFrameProbe.Seeds / Label before the call) and poll MiniMapFrameProbe.Status.
// Plays the crypt mini-map once per seed (the assembler's own seed, so the same map every time), freezes game time so
// monsters, physics and particles do not move, and puts a free camera with the player's torch at two diagonal views
// of every placed module (eye 1.7 m). At each view it waits 20 frames, then samples 60: CPU main-thread time, GPU frame
// time (FrameTimingManager), real frame time with vsync and the frame cap off, and the triangles the renderer drew.
// Results go to <mirror>/Logs/acceptance/minimap-masonry/frame-<Label>.txt. Scenes and assets are not changed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class MiniMapFrameProbe
{
    private const string Queue = "DakaDaka.MiniMapFrameProbe.Queue", Pending = "DakaDaka.MiniMapFrameProbe.Pending",
        Advance = "DakaDaka.MiniMapFrameProbe.Advance", LabelKey = "DakaDaka.MiniMapFrameProbe.Label", StatusKey = "DakaDaka.MiniMapFrameProbe.Status";
    public const string Scene = "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";
    public static string Seeds = "11;23;37", Label = "probe";
    public static string Status => SessionState.GetString(StatusKey, "IDLE");

    static MiniMapFrameProbe()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Pending, false))
            {
                SessionState.SetBool(Pending, false);
                var root = new GameObject("MiniMapFrameProbe");
                Object.DontDestroyOnLoad(root);
                root.AddComponent<MiniMapFrameProbeRunner>();
            }
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Advance, false))
            {
                SessionState.SetBool(Advance, false);
                EditorApplication.delayCall += Next;
            }
        };
    }

    public static string Output => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/acceptance/minimap-masonry"));

    public static string Run()
    {
        string data = Application.dataPath.Replace('\\', '/');
        if (!data.EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) && !data.StartsWith("D:/DakaDaka_mirrors/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The probe runs only on a test mirror");
        Directory.CreateDirectory(Output);
        PlayerSettings.enableFrameTimingStats = true;   // GPU times; the mirror's settings are overwritten by the next sync
        SessionState.SetString(Queue, Seeds);
        SessionState.SetString(LabelKey, Label);
        SessionState.SetString(StatusKey, "RUNNING");
        File.WriteAllText(Path.Combine(Output, "frame-" + Label + ".txt"), "label " + Label + ", seeds " + Seeds + "\n");
        Next();
        return "started " + Label;
    }

    private static void Next()
    {
        var left = SessionState.GetString(Queue, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (left.Count == 0) { SessionState.SetString(StatusKey, "DONE"); return; }
        SessionState.SetString(Queue, string.Join(";", left.Skip(1)));
        var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        foreach (var r in scene.GetRootGameObjects())
            foreach (var asm in r.GetComponentsInChildren<DakaDaka.CryptDemo.MiniMapAssembler>(true))
                asm.seed = int.Parse(left[0]);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    public static void Finish(string text)
    {
        File.AppendAllText(Path.Combine(Output, "frame-" + SessionState.GetString(LabelKey, "probe") + ".txt"), text);
        SessionState.SetBool(Advance, true);
        EditorApplication.ExitPlaymode();
    }
}

public sealed class MiniMapFrameProbeRunner : MonoBehaviour
{
    private readonly List<double> cpu = new List<double>(), gpu = new List<double>(), real = new List<double>(), tris = new List<double>();
    private readonly System.Text.StringBuilder log = new System.Text.StringBuilder();

    private void Start() { StartCoroutine(Probe()); }

    private IEnumerator Probe()
    {
        for (float end = Time.realtimeSinceStartup + 6f; Time.realtimeSinceStartup < end;) yield return null;
        var asm = Object.FindFirstObjectByType<DakaDaka.CryptDemo.MiniMapAssembler>();
        if (asm == null || asm.Plan == null) { MiniMapFrameProbe.Finish("no assembled map\n"); yield break; }
        Time.timeScale = 0f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Camera main = Camera.main;
        var go = new GameObject("Probe camera");
        Camera cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        cam.targetTexture = null;
        foreach (var light in main.GetComponentsInChildren<Light>(true))
            if (light.gameObject != main.gameObject) light.transform.SetParent(go.transform, true);
        main.enabled = false; main.tag = "Untagged"; go.tag = "MainCamera";
        // the player's own body, hands and held items: the highest ancestor of the camera that is still person-sized
        Transform rig = main.transform;
        for (Transform t = main.transform.parent; t != null; t = t.parent)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                if (b.size.x > 4f || b.size.z > 4f || b.size.y > 4f) break;
            }
            rig = t;
        }
        foreach (var r in rig.GetComponentsInChildren<Renderer>(true)) r.enabled = false;

        using var mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 4);
        using var triRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 4);
        var plan = asm.Plan;
        log.Append("seed " + asm.seed + "\n");
        var timings = new FrameTiming[1];
        for (int c = 0; c < plan.cellModule.Length; c++)
        {
            if (plan.cellModule[c] < 0) continue;
            string id = asm.modules[plan.cellModule[c]].moduleId;
            Vector3 centre = plan.CellCentre(c);
            var offs = new[] { new Vector3(-9f, 1.7f, -9f), new Vector3(9f, 1.7f, 9f) };
            var yaws = new[] { 45f, 225f };
            for (int v = 0; v < 2; v++)
            {
                go.transform.SetPositionAndRotation(centre + offs[v], Quaternion.Euler(5f, yaws[v], 0f));
                for (int i = 0; i < 20; i++) yield return null;
                var vc = new List<double>(); var vg = new List<double>(); var vr = new List<double>(); var vt = new List<double>();
                double last = Time.realtimeSinceStartupAsDouble;
                for (int i = 0; i < 60; i++)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    vr.Add((now - last) * 1000.0); last = now;
                    vc.Add(mainRec.LastValue * 1e-6);
                    vt.Add(triRec.LastValue);
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) vg.Add(timings[0].gpuFrameTime);
                }
                cpu.AddRange(vc); gpu.AddRange(vg); real.AddRange(vr); tris.AddRange(vt);
                log.Append(string.Format("  {0,-10} view {1}: cpu {2:0.00} ms, gpu {3} ms, real {4:0.00} ms, drawn {5:0} tris\n", id, v + 1,
                    vc.Average(), vg.Count > 0 ? vg.Average().ToString("0.00") : "n/a", vr.Average(), vt.Average()));
            }
        }
        string P95(List<double> x) { if (x.Count == 0) return "n/a"; var s = x.OrderBy(a => a).ToList(); return s[(int)(s.Count * 0.95)].ToString("0.00"); }
        log.Append(string.Format("  ALL: cpu mean {0:0.00} p95 {1} ms; gpu mean {2} p95 {3} ms; real mean {4:0.00} p95 {5} ms; drawn mean {6:0} max {7:0} tris\n",
            cpu.Average(), P95(cpu), gpu.Count > 0 ? gpu.Average().ToString("0.00") : "n/a", P95(gpu), real.Average(), P95(real), tris.Average(), tris.Max()));
        Time.timeScale = 1f;
        MiniMapFrameProbe.Finish(log.ToString());
    }
}
