// Mirror-only review helper. Copy into the mirror's Assets/Editor before launching Unity.
// Plays each early low-poly scene in turn and records a slow camera walk through it (Game view and game audio,
// 30 Hz) so the owner can judge the models. A free camera replaces the player's view: hands, HUD and the player's own
// body are hidden, enemies are held still, and lights carried by the player's camera (the held torch) move with the
// review camera. Eye height follows the floor below. Scenes, prefabs and data are not changed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class LowPolyWalkthroughReview
{
    private const string Queue = "DakaDaka.LowPolyWalk.Queue", Pending = "DakaDaka.LowPolyWalk.Pending",
        Advance = "DakaDaka.LowPolyWalk.Advance", Failed = "DakaDaka.LowPolyWalk.Failed";
    /// <summary>Route of another scene to walk instead of the scene's own (-walkRoute): a before/after pair on one path.</summary>
    public const string RouteOverride = "DakaDaka.LowPolyWalk.Route";
    public const string MiniScene = "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";
    private const string MiniSeed = "DakaDaka.LowPolyWalk.MiniSeed";
    public const string Output = "Logs/acceptance/lowpoly-walkthrough-20261201/";

    static LowPolyWalkthroughReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Pending, false))
            {
                SessionState.SetBool(Pending, false);
                var root = new GameObject("LowPolyWalkthroughReview");
                Object.DontDestroyOnLoad(root);
                root.AddComponent<LowPolyWalkthroughRunner>();
            }
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Advance, false))
            {
                SessionState.SetBool(Advance, false);
                EditorApplication.delayCall += Next;
            }
        };
    }

    public static void Run()
    {
        if (Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-executeMethod") >= 0)
            throw new InvalidOperationException("Interactive GameView recording deferred. Use RunBatchRaidCameraReview.ps1 for background camera frames.");
        if (EditorWindow.focusedWindow == null || EditorWindow.focusedWindow.GetType().FullName != "UnityEditor.GameView")
            throw new InvalidOperationException("Interactive recording requires an already active GameView.");
        string data = Application.dataPath.Replace('\\', '/');
        bool mirror = data.EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) ||
                      data.StartsWith("D:/DakaDaka_mirrors/", StringComparison.OrdinalIgnoreCase);
        if (!mirror) throw new InvalidOperationException("Review runs only on a test mirror (DakaDaka_ci or the D:/DakaDaka_mirrors pool)");
        string[] args = Environment.GetCommandLineArgs();
        int profile = Array.IndexOf(args, "--ember-profile-dir");
        string evidenceRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/acceptance")) + Path.DirectorySeparatorChar;
        if (profile < 0 || profile + 1 >= args.Length ||
            !Path.GetFullPath(args[profile + 1]).StartsWith(evidenceRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Live review requires an isolated --ember-profile-dir under mirror Logs/acceptance.");
        int list = Array.IndexOf(args, "-walkScenes");
        string scenes = list >= 0 ? args[list + 1] : string.Join(";", LowPolyRoutes.All.Keys);
        SessionState.SetString(Queue, scenes);
        SessionState.SetBool(Failed, false);
        int route = Array.IndexOf(args, "-walkRoute");
        SessionState.SetString(RouteOverride, route >= 0 ? args[route + 1] : "");
        Application.runInBackground = true;
        int seedArg = Array.IndexOf(args, "-walkSeed");
        SessionState.SetInt(MiniSeed, seedArg >= 0 ? int.Parse(args[seedArg + 1]) : 11);
        int mini = Array.IndexOf(args, "-buildMiniMap");
        if (mini >= 0)
        {
            // mirror review build of the mini-map with the given lamp levels: warmGain,warmReach,coolGain,highGain,highReach
            var k = args[mini + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.MiniWarmGain = k[0];
            DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.MiniWarmReach = k[1];
            DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.MiniCoolGain = k[2];
            DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.MiniHighGain = k[3];
            DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.MiniHighReach = k[4];
            EditorSceneManager.OpenScene("Assets/DakaDakaCryptDemo/CryptDemo.unity");
            string built = DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.BuildMiniMap(false);
            Debug.Log("[LowPolyWalk] " + built);
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "minimap-build.txt"), "levels " + args[mini + 1] + "\n" + built);
        }
        if (Array.IndexOf(args, "-buildMasonry") >= 0)
        {
            // review build on the mirror only; the scene that is kept is built in the development checkout.
            // The builder adds its scene beside the open one, which cannot be the unsaved untitled start-up scene.
            EditorSceneManager.OpenScene("Assets/DakaDakaCryptDemo/CryptDemo.unity");
            string built = DakaDaka.CryptDemo.EditorTools.CryptDemoBuilder.Build(false, false, false, true);
            Debug.Log("[LowPolyWalk] " + built);
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "masonry-build.txt"), built);
        }
        Next();
    }

    private static void Next()
    {
        var left = SessionState.GetString(Queue, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (left.Count == 0) { EditorApplication.Exit(SessionState.GetBool(Failed, false) ? 1 : 0); return; }
        string scene = left[0];
        SessionState.SetString(Queue, string.Join(";", left.Skip(1)));
        var opened = EditorSceneManager.OpenScene(scene);
        // the mini-map is random per run: walk one fixed map
        foreach (var r in opened.GetRootGameObjects())
            foreach (var asm in r.GetComponentsInChildren<DakaDaka.CryptDemo.MiniMapAssembler>(true))
                asm.seed = SessionState.GetInt(MiniSeed, 11);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    public static void Finish(bool ok)
    {
        if (!ok) SessionState.SetBool(Failed, true);
        SessionState.SetBool(Advance, true);
        EditorApplication.ExitPlaymode();
    }
}

/// <summary>One stop of a walk: walk to (x, z) on the floor under the current eye, then look and dwell.</summary>
public readonly struct WalkStop
{
    public readonly Vector3 at; public readonly Vector3? look; public readonly float wait, pan; public readonly string label;
    public WalkStop(float x, float z, float wait = 0f, float pan = 0f, Vector3? look = null, string label = null)
    { at = new Vector3(x, 0f, z); this.look = look; this.wait = wait; this.pan = pan; this.label = label; }
}

public static class LowPolyRoutes
{
    private static Vector3 P(float x, float y, float z) { return new Vector3(x, y, z); }

    // Plans from the builders: CryptDemoBuilder.Architecture / Courtyard, LowPolyCryptBuilder.Architecture and the
    // object positions saved in ProcessionalCrypt.unity.
    public static readonly Dictionary<string, (float eye, WalkStop[] stops)> All = new Dictionary<string, (float, WalkStop[])>
    {
        // the crypt mini-map's start module (the cemetery hall), module-local: the runner turns it to the placed module
        [LowPolyWalkthroughReview.MiniScene] = (1.6f, new[]
        {
            // clear of the north-west gallery's piers (z 11.75), the west heap (x -12..-10) and the column ring (8 m)
            new WalkStop(-9.3f, -11f, 3f, 90f, P(0f, 1.5f, 0f), "south-west"),
            new WalkStop(-9.3f, 10f, 3f, 90f, P(0f, 1.5f, 0f), "north-west"),
            new WalkStop(11f, 10f, 3f, 90f, P(0f, 1.5f, 0f), "north-east"),
            new WalkStop(11f, -11f, 3f, 90f, P(0f, 1.5f, 0f), "south-east"),
            new WalkStop(0f, -11f, 3.5f, 120f, P(0f, 5f, 0f), "roof-holes"),
        }),
        // same plan as CryptDemo, built with the masonry rules (CryptDemoMasonry.cs)
        ["Assets/DakaDakaCryptDemo/CryptDemoMasonry.unity"] = (1.6f, new[]
        {
            new WalkStop(0f, -4.6f, 2.5f, 90f, P(0f, 2f, 4f), "vestibule"),
            new WalkStop(0f, -1f),
            new WalkStop(-1.2f, 1.6f, 2.5f, 80f, P(-3.3f, 0.6f, 0.8f), "fallen-stones"),
            new WalkStop(0f, 3f, 3f, 150f, P(0f, 4.5f, 8f), "nave-galleries"),
            new WalkStop(1.6f, 3.5f, 3f, 70f, P(3.3f, 0.7f, 3.5f), "tomb"),
            new WalkStop(-3f, 3.5f),
            new WalkStop(-5.8f, 3.5f, 1f, 0f, P(-5.8f, 1.5f, 7f)),
            new WalkStop(-5.8f, 6.4f, 3f, 120f, P(-5.8f, 1.2f, 2.5f), "undercroft"),
            new WalkStop(-5.8f, 3.5f),
            new WalkStop(-3f, 3.5f),
            new WalkStop(0f, 6.6f, 2f, 90f, P(0f, 2.5f, 13f), "stair-foot"),
            new WalkStop(-2.3f, 7.6f),
            new WalkStop(-2.3f, 9.4f),
            new WalkStop(0f, 10.2f),
            new WalkStop(0f, 15.2f),
            new WalkStop(0f, 15.6f, 3f, 70f, P(0f, 2.4f, 3f), "stair-top-nave"),
            new WalkStop(0f, 17.6f, 3.5f, 200f, P(6f, 4.4f, 17.6f), "cross-hall"),
            new WalkStop(5.5f, 17.6f),
            new WalkStop(5.5f, 10.6f),
            new WalkStop(5.2f, 9.2f, 3f, 80f, P(4.1f, 4.6f, 8f), "gallery-column"),
            new WalkStop(4.8f, 10f, 3f, 100f, P(0f, 2.6f, 10f), "right-gallery"),
            new WalkStop(5.4f, 3f, 2.5f, 90f, P(-4.8f, 4.4f, 6f), "right-gallery-front"),
            new WalkStop(5.5f, 17.6f),
            new WalkStop(-5.5f, 17.6f),
            new WalkStop(-5.5f, 10.2f),
            new WalkStop(-4.8f, 9.5f, 3.5f, 140f, P(0f, 2.6f, 9.5f), "left-gallery"),
        }),
        ["Assets/DakaDakaCryptStudy/ProcessionalCrypt.unity"] = (1.6f, new[]
        {
            new WalkStop(0f, 0f, 2.5f, 90f, P(0f, 1.8f, 8f), "start-nave"),
            new WalkStop(0.5f, 2.2f, 2.5f, 110f, P(1.65f, 0.6f, 3.1f), "coffer-standard"),
            new WalkStop(0.5f, 4.6f, 3f, 140f, P(-1.6f, 1.2f, 5.05f), "sentry-archer-delver"),
            new WalkStop(0.5f, 7.2f, 2.5f, 100f, P(-0.85f, 0.6f, 8.42f), "sarcophagi"),
            new WalkStop(1.4f, 9.6f, 1.5f, 40f, P(2.2f, 1.6f, 15f), "stair-foot"),
            new WalkStop(2.2f, 10.4f),
            new WalkStop(2.2f, 15.2f, 3f, 120f, P(0f, 1.2f, 4f), "stair-top-back"),
        }),
        ["Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity"] = (1.65f, new[]
        {
            new WalkStop(-0.3f, 0f, 2.5f, 120f, P(0.1f, 1.8f, 6f), "entry-chamber"),
            new WalkStop(0.1f, 2.6f, 1.5f, 60f, P(1.5f, 3.6f, 3.9f), "broken-arch-pier"),
            new WalkStop(0.1f, 5.3f),
            new WalkStop(-1.5f, 7f, 3f, 150f, P(1.5f, 1f, 9f), "hall-tombs"),
            new WalkStop(-1.5f, 10.2f, 1.5f, 60f, P(-1.5f, 2.6f, 11f), "first-arcade"),
            new WalkStop(-1.5f, 13f, 2.5f, 140f, P(0f, 2.5f, 15f), "between-arcades"),
            new WalkStop(-1.5f, 16.6f, 2.5f, 90f, P(1.6f, 1.2f, 17.5f), "stair"),
            new WalkStop(-1.5f, 13.6f),
            new WalkStop(-4.5f, 13f),
            new WalkStop(-4.5f, 8f, 3f, 120f, P(0f, 2.5f, 11f), "arcade-from-side"),
            new WalkStop(-0.3f, 5f, 2f, 90f, P(0.1f, 2.5f, 0f), "back-to-door"),
        }),
        ["Assets/DakaDakaCryptDemo/CryptDemo.unity"] = (1.6f, new[]
        {
            new WalkStop(0f, -4.6f, 2.5f, 90f, P(0f, 2f, 4f), "vestibule"),
            new WalkStop(0f, -1f),
            new WalkStop(0f, 3f, 3f, 150f, P(0f, 4.5f, 8f), "nave-galleries"),
            new WalkStop(-3f, 3.5f),
            new WalkStop(-5.8f, 3.5f, 1f, 0f, P(-5.8f, 1.5f, 7f)),
            new WalkStop(-5.8f, 6.4f, 3f, 120f, P(-5.8f, 1.2f, 2.5f), "undercroft"),
            new WalkStop(-5.8f, 3.5f),
            new WalkStop(-3f, 3.5f),
            new WalkStop(0f, 6.6f, 2f, 90f, P(0f, 2.5f, 13f), "stair-foot"),
            new WalkStop(-2.3f, 7.6f),
            new WalkStop(-2.3f, 9.4f),
            new WalkStop(0f, 10.2f),
            new WalkStop(0f, 15.6f, 3f, 70f, P(0f, 2.4f, 3f), "stair-top-nave"),
            new WalkStop(0f, 17.6f, 3.5f, 200f, P(6f, 4.4f, 17.6f), "cross-hall"),
            new WalkStop(5.5f, 17.6f),
            new WalkStop(5.5f, 10.6f),
            new WalkStop(4.8f, 10f, 3f, 100f, P(0f, 2.6f, 10f), "right-gallery"),
            new WalkStop(5.4f, 3f, 2.5f, 90f, P(-4.8f, 4.4f, 6f), "right-gallery-front"),
            new WalkStop(5.5f, 17.6f),
            new WalkStop(-5.5f, 17.6f),
            new WalkStop(-5.5f, 8.6f),
            new WalkStop(-4.8f, 8f, 3.5f, 140f, P(0f, 2.6f, 8f), "left-gallery"),
        }),
        ["Assets/DakaDakaCryptDemo/CryptDemoCourtyard.unity"] = (1.6f, new[]
        {
            new WalkStop(0f, -5.9f, 2f, 80f, P(0f, 2f, 2f), "vestibule"),
            new WalkStop(0f, -2.2f),
            new WalkStop(0f, 0.6f, 3f, 150f, P(0f, 3f, 8f), "south-walk"),
            new WalkStop(7.4f, 0.6f),
            new WalkStop(7.4f, 8f, 3f, 120f, P(5.5f, 2.6f, 8f), "east-walk-arcade"),
            new WalkStop(7.4f, 15.4f),
            new WalkStop(-7.4f, 15.4f, 1.5f, 60f, P(-7.4f, 2f, 8f), "north-walk"),
            new WalkStop(-7.4f, 0.6f),
            new WalkStop(0f, 0.6f),
            new WalkStop(0f, 3.9f, 2.5f, 90f, P(0f, 1.2f, 8f), "garth-fountain"),
            new WalkStop(0f, 3.9f, 3f, 50f, P(0f, 5f, 13.5f), "gargoyles-north"),
            new WalkStop(-0.8f, 4.4f, 3f, 60f, P(-5.5f, 5f, 9.5f), "gargoyles-west"),
            new WalkStop(0.8f, 4.4f, 3f, 60f, P(5.5f, 5f, 9.5f), "gargoyles-east"),
            new WalkStop(3f, 6.2f),
            new WalkStop(3f, 10.4f, 3f, 110f, P(0f, 1f, 8f), "fountain-close"),
        }),
    };
}

[DefaultExecutionOrder(32000)]
public sealed class LowPolyWalkthroughRunner : MonoBehaviour
{
    private const float Speed = 1.35f;
    private RecorderController recorder;
    private readonly List<string> log = new List<string>();
    private int errors, insideFrames;
    // real time per frame while recording (render plus the recorder's encoding): compares two scenes on one route
    private readonly List<double> frameMs = new List<double>();
    private double lastReal = -1;
    private bool timing;

    private void Update()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (timing && lastReal >= 0) frameMs.Add((now - lastReal) * 1000.0);
        lastReal = now;
    }
    private string output;
    private Camera cam;
    private Transform playerRoot;
    private float eye, eyeVel, yaw, yawVel, pitch, pitchVel, targetYaw, targetPitch;
    private Vector3 flat;

    private IEnumerator Start()
    {
        Application.logMessageReceived += (message, stack, type) =>
        {
            if ((type == LogType.Error || type == LogType.Exception) && !message.Contains("NoSubscription")) { errors++; log.Add("CONSOLE " + type + ": " + message); }
        };
        bool ok = true;
        var stack = new Stack<IEnumerator>(); stack.Push(Review());
        while (stack.Count > 0)
        {
            var current = stack.Peek(); bool more;
            try { more = current.MoveNext(); }
            catch (Exception ex)
            {
                recorder?.StopRecording(); recorder = null;
                Debug.LogError("[LowPolyWalk] FAIL " + ex);
                log.Add("FAIL " + ex.Message);
                ok = false; break;
            }
            if (!more) { stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) stack.Push(nested); else yield return current.Current;
        }
        restore?.Invoke(); restore = null;
        string status = ok ? (Environment.GetCommandLineArgs().Contains("-cryptJoins") ? "RECORDED: inspect the saved views" : "PASS") : "FAIL";
        if (output != null) File.WriteAllLines(Path.Combine(output, "result.txt"), new[] { status }.Concat(log));
        LowPolyWalkthroughReview.Finish(ok);
    }

    private Action restore;

    /// <summary>
    /// The study's own shader has no DepthOnly pass, so with the renderer's forced depth priming its geometry fails the
    /// depth test and the scene draws as background only. For its walk only, priming is switched off in memory and
    /// switched back before Play ends; the renderer asset on disk is not changed.
    /// </summary>
    private void DisableDepthPriming()
    {
        var pipeline = UniversalRenderPipeline.asset;
        var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var list = field?.GetValue(pipeline) as ScriptableRendererData[];
        if (list == null) { log.Add("depth priming: renderer list not found"); return; }
        var changed = new List<(UniversalRendererData data, DepthPrimingMode mode)>();
        foreach (var data in list.OfType<UniversalRendererData>())
            if (data.depthPrimingMode != DepthPrimingMode.Disabled) { changed.Add((data, data.depthPrimingMode)); data.depthPrimingMode = DepthPrimingMode.Disabled; }
        log.Add("depth priming switched off for this walk on " + string.Join(", ", changed.Select(c => c.data.name + " (was " + c.mode + ")")) + " of pipeline " + pipeline.name);
        restore = () => { foreach (var c in changed) c.data.depthPrimingMode = c.mode; };
    }

    private IEnumerator Review()
    {
        var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        string scenePath = active.path;
        string routeOf = SessionState.GetString(LowPolyWalkthroughReview.RouteOverride, "");
        if (routeOf.Length == 0) routeOf = scenePath;
        if (!LowPolyRoutes.All.TryGetValue(routeOf, out var route)) throw new Exception("No route for " + routeOf);
        string folder = active.name + (routeOf == scenePath ? "" : "-route-" + Path.GetFileNameWithoutExtension(routeOf));
        bool joins = Environment.GetCommandLineArgs().Contains("-cryptJoins");
        bool wetOnly = joins && Environment.GetCommandLineArgs().Contains("-wetOnly");
        if (joins)
        {
            string[] args = Environment.GetCommandLineArgs();
            string profile = args[Array.IndexOf(args, "--ember-profile-dir") + 1];
            output = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(profile)), "crypt-joins");
            if (Directory.Exists(output)) throw new IOException("Crypt join evidence directory already exists.");
        }
        else output = Path.GetFullPath(LowPolyWalkthroughReview.Output + folder);
        Directory.CreateDirectory(output);

        // let the scene start its own systems (player spawn, lamps, particles)
        for (float end = Time.realtimeSinceStartup + 4f; Time.realtimeSinceStartup < end;) yield return null;
        Camera main = Camera.main;
        if (main == null) throw new Exception("No main camera in " + active.name);
        // the player's own rig: the highest ancestor of the camera that is still person-sized
        playerRoot = main.transform;
        for (Transform t = main.transform.parent; t != null; t = t.parent)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                if (b.size.x > 4f || b.size.z > 4f || b.size.y > 4f) break;
            }
            playerRoot = t;
        }
        log.Add("player camera " + main.name + " under " + playerRoot.name + ", fov " + main.fieldOfView);
        log.Add("route of " + routeOf);
        if (routeOf == LowPolyWalkthroughReview.MiniScene)
        {
            // module-local route: place it in the start module as assembled for this run's seed
            var asm = Object.FindFirstObjectByType<DakaDaka.CryptDemo.MiniMapAssembler>();
            var plan = asm.Plan;
            Quaternion rot = Quaternion.Euler(0f, 90f * plan.cellTurns[plan.startCell], 0f);
            Vector3 centre = plan.CellCentre(plan.startCell);
            route = (route.eye, route.stops.Select(st => new WalkStop((centre + rot * st.at).x, (centre + rot * st.at).z, st.wait, st.pan,
                st.look.HasValue ? centre + rot * st.look.Value : (Vector3?)null, st.label)).ToArray());
            log.Add("mini-map seed " + plan.seed + ", start module at cell " + plan.startCell + ", turn " + plan.cellTurns[plan.startCell]);
        }

        // hold enemies still and hide every HUD
        int held = 0;
        foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (b != null && (b.GetType().Name == "EnemyAgent" || b.GetType().Name == "CryptSentry")) { b.enabled = false; held++; }
        log.Add("enemies held still: " + held);
        HideHud();
        if (Time.timeScale != 1f) { log.Add("time scale was " + Time.timeScale + ", set to 1"); Time.timeScale = 1f; }

        // review camera: copy of the player's, carrying the player's camera lights
        ScreenCapture.CaptureScreenshot(Path.Combine(output, "00-player-view.png"));
        yield return null;
        if (scenePath.EndsWith("ProcessionalCrypt.unity")) DisableDepthPriming();
        var go = new GameObject("Walkthrough camera");
        cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        cam.targetTexture = null;
        log.Add("player camera culling mask " + main.cullingMask + ", depth " + main.depth + ", clear " + main.clearFlags);
        if (cam.cullingMask == 0) { cam.cullingMask = ~0; log.Add("culling mask was empty (a test view had masked it): drawing everything"); }
        var src = main.GetUniversalAdditionalCameraData(); var dst = cam.GetUniversalAdditionalCameraData();
        dst.renderPostProcessing = src.renderPostProcessing; dst.antialiasing = src.antialiasing;
        dst.volumeLayerMask = src.volumeLayerMask; dst.renderShadows = src.renderShadows;
        go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
        foreach (var light in main.GetComponentsInChildren<Light>(true))
        {
            if (light.gameObject == main.gameObject) { log.Add("light on the camera itself left in place: " + light.name); continue; }
            Vector3 lp = main.transform.InverseTransformPoint(light.transform.position);
            Quaternion lr = Quaternion.Inverse(main.transform.rotation) * light.transform.rotation;
            light.transform.SetParent(go.transform, false);
            light.transform.SetLocalPositionAndRotation(lp, lr);
            log.Add("carried light " + light.name);
        }
        var listener = main.GetComponent<AudioListener>();
        if (listener != null) listener.enabled = false;
        go.AddComponent<AudioListener>();
        main.enabled = false; main.tag = "Untagged"; go.tag = "MainCamera";
        int hidden = 0;
        foreach (var r in playerRoot.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
        log.Add("player renderers hidden: " + hidden);

        var stops = route.stops;
        flat = stops[0].at;
        eye = Floor(flat, main.transform.position.y + 0.3f, out float f0) ? f0 + route.eye : main.transform.position.y;
        yaw = main.transform.eulerAngles.y; pitch = 0f;
        Place();
        for (int i = 0; i < 10; i++) yield return null;

        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Low-poly walkthrough"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(output, active.name + "-walkthrough").Replace('\\', '/');
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>(); config.AddRecorderSettings(movie);
        config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new Exception("Recorder failed");
        float startTime = Time.time;
        timing = true;

        int still = 0;
        if (joins) yield return ReviewCryptJoins();
        for (int s = 0; !joins && s < stops.Length; s++)
        {
            var stop = stops[s];
            // walk
            Vector3 from = flat, to = stop.at; float length = Vector3.Distance(from, to);
            if (length > 0.01f)
            {
                bool easeIn = s == 0 || stops[s - 1].wait > 0f, easeOut = stop.wait > 0f;
                float duration = length / Speed + (easeIn ? .5f : 0f) + (easeOut ? .5f : 0f);
                Vector3 dir = (to - from).normalized;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float u = Mathf.Clamp01(t / duration);
                    float k = easeIn && easeOut ? Mathf.SmoothStep(0f, 1f, u)
                            : easeIn ? Mathf.Pow(u, 1.6f)
                            : easeOut ? 1f - Mathf.Pow(1f - u, 1.6f) : u;
                    flat = Vector3.Lerp(from, to, k);
                    // look along the walk; in the last 2.5 m turn towards the stop's subject
                    Vector3 lookDir = dir;
                    float remaining = Vector3.Distance(flat, to);
                    if (stop.look.HasValue && remaining < 2.5f)
                    {
                        Vector3 toSubject = stop.look.Value - new Vector3(flat.x, eye, flat.z);
                        lookDir = Vector3.Slerp(toSubject.normalized, dir, remaining / 2.5f);
                    }
                    Aim(lookDir, stop.look.HasValue && remaining < 2.5f);
                    Step(route.eye, 0f);
                    yield return null;
                }
                flat = to;
            }
            // dwell and sweep
            if (stop.wait > 0f)
            {
                Vector3 baseDir = stop.look.HasValue ? stop.look.Value - new Vector3(flat.x, eye, flat.z) : cam.transform.forward;
                float baseYaw = Mathf.Atan2(baseDir.x, baseDir.z) * Mathf.Rad2Deg;
                float basePitch = -Mathf.Atan2(baseDir.y, new Vector2(baseDir.x, baseDir.z).magnitude) * Mathf.Rad2Deg;
                bool shot = false;
                for (float t = 0f; t < stop.wait; t += Time.deltaTime)
                {
                    targetYaw = baseYaw + stop.pan * .5f * Mathf.Sin(t / stop.wait * Mathf.PI * 2f);
                    targetPitch = Mathf.Clamp(basePitch, -50f, 50f);
                    Step(route.eye, .45f);
                    if (!shot && t > .35f && stop.label != null)
                    {
                        shot = true;
                        ScreenCapture.CaptureScreenshot(Path.Combine(output, (++still).ToString("00") + "-" + stop.label + ".png"));
                        log.Add("stop " + stop.label + " at t=" + (Time.time - startTime).ToString("0.0") + " s, eye " + new Vector3(flat.x, eye, flat.z));
                    }
                    yield return null;
                }
            }
        }
        for (int i = 0; i < 20; i++) { if (!wetOnly) Step(route.eye, .45f); yield return null; }
        float seconds = Time.time - startTime;
        timing = false;
        recorder.StopRecording(); recorder = null;
        if (frameMs.Count > 30)
        {
            var sorted = frameMs.Skip(30).OrderBy(x => x).ToList();
            log.Add("real frame time while recording: mean " + sorted.Average().ToString("0.0") + " ms, p95 " + sorted[(int)(sorted.Count * 0.95)].ToString("0.0") + " ms over " + sorted.Count + " frames");
        }
        for (int i = 0; i < 10; i++) yield return null;
        string file = Path.Combine(output, active.name + "-walkthrough.mp4");
        log.Add("recorded " + seconds.ToString("0.0") + " s, viewport " + Screen.width + "x" + Screen.height);
        log.Add("frames with the camera inside geometry: " + insideFrames);
        if (!File.Exists(file) || new FileInfo(file).Length < 100000) throw new Exception("recorded MP4 missing: " + file);
        if (errors > 0) log.Add("console errors: " + errors);
    }

    private IEnumerator ReviewCryptJoins()
    {
        var map = Object.FindFirstObjectByType<DakaDaka.CryptDemo.MiniMapAssembler>();
        var plan = map != null ? map.Plan : null;
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-walkSeed");
        bool demo = args.Contains("-wetDemo") && args.Contains("-wetOnly") && UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == LowPolyWalkthroughReview.MiniScene;
        if (plan == null || map.raidHosted == demo || at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out int requested) || requested != plan.seed)
            throw new InvalidOperationException("The assembled raid plan must match the requested seed.");
        int cell = Array.FindIndex(plan.cellModule, i => i >= 0 && map.modules[i].moduleId.Equals("Cemetery", StringComparison.OrdinalIgnoreCase));
        if (cell < 0) throw new InvalidOperationException("No Cemetery on the assembled floor.");
        Quaternion rotation = Quaternion.Euler(0, 90 * plan.cellTurns[cell], 0);
        Vector3 Local(float x, float y, float z) => plan.CellCentre(cell) + rotation * new Vector3(x, y, z);
        var views = new List<(string name, Vector3 eye, Vector3 target)>();
        Vector3 seam = Local(4.75f, -.019f, 8.5f);
        views.Add(("cemetery-floor-ne", Local(11, 1.6f, 10), seam));
        views.Add(("cemetery-floor-near", Local(6, .65f, 9.1f), seam));
        views.Add(("cemetery-floor-reverse", Local(3.2f, .8f, 7.8f), seam));
        views.Add(("cemetery-west-aperture", Local(11, 1.6f, 10), Local(-16, 1.4f, 8)));
        views.Add(("cemetery-shaft-oblique", Local(7.7f, 1.6f, 7.8f), Local(11, 3.2f, -1.25f)));
        views.Add(("cemetery-shaft-reverse", Local(12.4f, 1.6f, -8), Local(11, 3.2f, -1.25f)));
        int vault = Array.FindIndex(plan.cellModule, i => i >= 0 && map.modules[i].moduleId.Equals("Vault", StringComparison.OrdinalIgnoreCase));
        if (vault >= 0)
        {
            Quaternion turn = Quaternion.Euler(0, 90 * plan.cellTurns[vault], 0);
            Vector3 center = plan.CellCentre(vault);
            views.Add(("vault-floor", center + turn * new Vector3(8, 1.6f, 9), center + turn * new Vector3(5, 0, 5)));
        }
        // The socket views first exposed these floor seams. Keep the same module-local
        // samples across rotations so the two layouts exercise the same authored faces.
        void AddFloorViews(string module, Vector3 target, Vector3 offset)
        {
            int index = Array.FindIndex(plan.cellModule, i => i >= 0 &&
                string.Equals(map.modules[i].moduleId, module, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return;
            Quaternion turn = Quaternion.Euler(0, 90 * plan.cellTurns[index], 0);
            Vector3 point = plan.CellCentre(index) + turn * target;
            string label = module.ToLowerInvariant() + "-paving";
            views.Add((label + "-near", point + turn * offset, point));
            views.Add((label + "-reverse", point + turn * new Vector3(-offset.x, 1.65f, -offset.z), point));
        }
        AddFloorViews("Chapel", new Vector3(-7.27f, 0, -12.72f), new Vector3(1.3f, .8f, 1.5f));
        AddFloorViews("Corridors", new Vector3(8.9f, 0, 13.47f), new Vector3(-.6f, .85f, 1.3f));
        AddFloorViews("Pyramid", new Vector3(-14.27f, 0, 7.12f), new Vector3(.9f, .85f, 1.45f));
        AddFloorViews("Library", new Vector3(7.35f, 0, 10.79f), new Vector3(1.2f, .85f, 1.45f));
        AddFloorViews("Urns", new Vector3(0, 0, -8), new Vector3(1.2f, .85f, 1.2f));
        foreach (var fill in new[] { DakaDaka.CryptDemo.SocketFill.Rubble, DakaDaka.CryptDemo.SocketFill.Wall,
                                      DakaDaka.CryptDemo.SocketFill.Open, DakaDaka.CryptDemo.SocketFill.Door })
        {
            var sockets = plan.sockets.Where(s => s.fill == fill).OrderByDescending(s => s.cellB >= 0).ToArray();
            if (sockets.Length == 0) { log.Add("no socket of type " + fill); continue; }
            var socket = sockets[0];
            log.Add($"socket {fill}: cells {socket.cellA}/{socket.cellB}, intoA {socket.intoA:F3}, position {socket.position:F3}");
            foreach (int side in socket.cellB >= 0 ? new[] { 1, -1 } : new[] { 1 })
            {
                Vector3 target = socket.position + Vector3.up * 1.2f;
                Vector3 normal = socket.intoA * side;
                views.Add(($"socket-{fill}-{(side == 1 ? "A" : "B")}", target + normal * 3.2f + Vector3.up * .4f, target));
            }
        }
        log.Add($"actual seed {plan.seed}, Cemetery index {cell} turn {plan.cellTurns[cell]}, Vault index {vault}; world-space views {views.Count}");
        Color background = cam.backgroundColor;
        bool wetOnly = args.Contains("-wetOnly");
        bool wetControl = wetOnly || args.Contains("-wetControl");
        if (wetOnly)
        {
            views.RemoveAll(v => !v.name.StartsWith("corridors-paving-", StringComparison.Ordinal));
            if (views.Count != 2) throw new InvalidOperationException("The wet review needs both sides of Corridors.");
        }
        CameraClearFlags clear = cam.clearFlags;
        var shafts = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.enabled && r.sharedMaterial != null && r.sharedMaterial.shader.name == "Emberdelve/Dungeon Light Shaft").ToArray();
        log.Add($"enabled shaft renderers {shafts.Length}; camera clear {clear} background {background}");
        bool Occupied(Vector3 position) => Physics.OverlapSphere(position, .08f, ~0, QueryTriggerInteraction.Ignore)
            .Any(c => !(c is CharacterController) && !c.transform.IsChildOf(playerRoot));
        try
        {
            foreach (var view in views)
            {
                Vector3 cameraEye = view.eye;
                if (Occupied(cameraEye))
                {
                    bool found = false;
                    foreach (var offset in new[] { Vector3.up * .4f, Vector3.left * .6f, Vector3.right * .6f, Vector3.forward * .6f, Vector3.back * .6f })
                        if (!Occupied(cameraEye + offset)) { cameraEye += offset; found = true; break; }
                    if (!found) { log.Add("occluded camera, skipped " + view.name); continue; }
                }
                Vector3 tangent = Vector3.Cross(Vector3.up, (view.target - cameraEye).normalized).normalized;
                for (int frame = 0; frame < 42; frame++)
                {
                    if (frame % 6 == 0) HideHud();
                    float t = frame / 41f;
                    Vector3 from = cameraEye + tangent * (.35f * Mathf.Sin(t * 2f * Mathf.PI));
                    if (Occupied(from)) from = cameraEye;
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(view.target - from));
                    yield return null;
                }
                cam.transform.SetPositionAndRotation(cameraEye, Quaternion.LookRotation(view.target - cameraEye));
                log.Add(view.name + " eye " + cameraEye.ToString("F4") + " subject " + view.target.ToString("F4") + " frame " + Time.frameCount);
                yield return CaptureCryptFrame(view.name + "-normal");
                if (wetControl && view.name.StartsWith("corridors-paving-", StringComparison.Ordinal))
                    CaptureWetControl(view.name);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.magenta;
                yield return CaptureCryptFrame(view.name + "-background");
                cam.clearFlags = clear; cam.backgroundColor = background;
                if (view.name.StartsWith("cemetery-shaft-", StringComparison.Ordinal))
                {
                    var blocks = new MaterialPropertyBlock[shafts.Length];
                    for (int i = 0; i < shafts.Length; i++)
                    {
                        blocks[i] = new MaterialPropertyBlock();
                        shafts[i].GetPropertyBlock(blocks[i]);
                        var test = new MaterialPropertyBlock();
                        shafts[i].GetPropertyBlock(test);
                        test.SetFloat("_RimPower", 4f);
                        shafts[i].SetPropertyBlock(test);
                    }
                    yield return CaptureCryptFrame(view.name + "-rim4");
                    for (int i = 0; i < shafts.Length; i++) shafts[i].SetPropertyBlock(blocks[i]);
                    foreach (var renderer in shafts) renderer.enabled = false;
                    yield return CaptureCryptFrame(view.name + "-shafts-off");
                    foreach (var renderer in shafts) renderer.enabled = true;
                }
            }
        }
        finally
        {
            cam.clearFlags = clear; cam.backgroundColor = background;
            foreach (var renderer in shafts) if (renderer != null) renderer.enabled = true;
        }
    }

    // Submit the same raid camera several times in one frame. Torch flicker, the pose and the effect clocks
    // are identical. A black/white material swap on the selected triangles measures actual visibility through depth.
    private void CaptureWetControl(string label)
    {
        Vector3 centre = new Vector3(8.8f, 0f, 12.8f);
        var filter = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
            .Where(f => f.sharedMesh && f.sharedMesh.name == "CryptMiniMap_Corridors" && f.GetComponent<MeshRenderer>().enabled)
            .OrderBy(f => Vector3.Distance(f.transform.TransformPoint(centre), cam.transform.position)).FirstOrDefault();
        if (!filter || Vector3.Distance(filter.transform.TransformPoint(centre), cam.transform.position) > 5f)
            throw new InvalidOperationException("No visible Corridors mesh at the wet-control camera.");
        var renderer = filter.GetComponent<MeshRenderer>();
        var original = filter.sharedMesh;
        bool demo = Environment.GetCommandLineArgs().Contains("-wetDemo");
        string container = "Assets/DakaDakaCryptDemo/" + (demo ? "CryptMiniMap_Generated.asset" : "CryptMiniMap_RaidLook_Generated.asset");
        if (AssetDatabase.GetAssetPath(original) != container)
            throw new InvalidOperationException("The selected Corridors mesh belongs to a different map variant.");
        var materials = renderer.sharedMaterials;
        if (!original.isReadable || renderer.isPartOfStaticBatch)
            throw new InvalidOperationException($"Wet receiver cannot be swapped independently: {original.name}, readable={original.isReadable}, static batch={renderer.isPartOfStaticBatch}");
        Mesh dry = null, witness = null;
        Material debug = null;
        RenderTexture target = null;
        Texture2D readback = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            var colors = original.colors32;
            var uv = original.uv;
            var vertices = original.vertices;
            var normals = original.normals;
            var tagged = new bool[vertices.Length];
            int points = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (colors[i].a != 1 || (uv[i] - Vector2.one * 16).sqrMagnitude > 36f) continue;
                var p = vertices[i] - centre;
                var expected = new Vector2(16f + p.x / .6f, 16f + p.z / .5f);
                // The study pavers have bevels up to 16.3 mm high; the raid receiver is flat.
                bool onStone = demo ? p.y >= -.0001f && p.y <= .0164f && normals[i].y >= .8f : Mathf.Abs(p.y) <= .001f;
                if (!onStone || (expected - uv[i]).sqrMagnitude > 1e-6f)
                    throw new InvalidOperationException("Tagged local coordinates differ from the projected wet footprint.");
                tagged[i] = true; points++;
                colors[i].a = 0;
            }
            if (points == 0) throw new InvalidOperationException("Corridors receiver has no wet vertex markers.");
            dry = Instantiate(original);
            dry.colors32 = colors;
            witness = Instantiate(original);
            int slots = original.subMeshCount;
            witness.subMeshCount = slots + 1;
            var faces = new List<int>();
            for (int sub = 0; sub < slots; sub++)
            {
                var indices = original.GetTriangles(sub);
                var other = new List<int>(indices.Length);
                int start = faces.Count;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    bool wet = tagged[indices[i]];
                    if (tagged[indices[i+1]] != wet || tagged[indices[i+2]] != wet)
                        throw new InvalidOperationException("Wet tags cross a triangle edge.");
                    var list = wet ? faces : other;
                    list.Add(indices[i]); list.Add(indices[i+1]); list.Add(indices[i+2]);
                }
                if (faces.Count == start) continue;
                witness.SetTriangles(other, sub, false);
                Material mat = materials[sub];
                log.Add($"{label} WET submesh={sub} receiver faces={(faces.Count-start)/3}, material={mat.name}, shader={mat.shader.name}, asset={AssetDatabase.GetAssetPath(mat)}");
            }
            if (faces.Count == 0) throw new InvalidOperationException("Wet vertices are not drawn by this mesh.");
            witness.SetTriangles(faces, slots, false);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("Missing URP/Unlit diagnostic material.");
            debug = new Material(shader);
            var maskMaterials = materials.Concat(new[] { debug }).ToArray();
            Vector3 screen = cam.WorldToScreenPoint(filter.transform.TransformPoint(centre));
            log.Add($"{label} WET frame={Time.frameCount} t={Time.time:F4} eye={cam.transform.position:F4} forward={cam.transform.forward:F4}, renderer={renderer.name} id={renderer.GetInstanceID()}, mesh={original.name} asset={AssetDatabase.GetAssetPath(original)}, marked vertices={points}, faces={faces.Count/3}, centre local={centre:F3} world={filter.transform.TransformPoint(centre):F3} pixel(top-left)=({screen.x:F1},{Screen.height-screen.y:F1})");
            target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            readback = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request))
                throw new InvalidOperationException("URP single-camera render unavailable.");
            Color32[] Shot(string variant)
            {
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                readback.Apply();
                File.WriteAllBytes(Path.Combine(output, label + "-control-" + variant + ".png"), readback.EncodeToPNG());
                RenderTexture.active = previous;
                return readback.GetPixels32();
            }
            var wetImage = Shot("wet");
            filter.sharedMesh = dry;
            var dryImage = Shot("dry");
            filter.sharedMesh = original;
            var repeat = Shot("wet-repeat");
            filter.sharedMesh = witness;
            renderer.sharedMaterials = maskMaterials;
            debug.SetColor("_BaseColor", Color.black);
            var black = Shot("id-black");
            debug.SetColor("_BaseColor", Color.white);
            var white = Shot("id-white");

            // In these two views the masked pavers are level. Use their verified UV0 mapping and project once
            // per pixel; show only samples whose black/white substitutions survived real depth and occlusion.
            var bands = new[] { "centre-r0-.4", "rim-r.65-.9", "dry-r1.05-1.25" };
            for (int band = 0; band < bands.Length; band++)
            {
                var delta = new List<float>(); var noise = new List<float>(); var absolute = new List<float>();
                var samples = new HashSet<int>();
                for (int iz = -64; iz <= 64; iz++)
                for (int ix = -64; ix <= 64; ix++)
                {
                    float x = ix / 50f, z = iz / 50f, r = Mathf.Sqrt(x*x+z*z);
                    if (!(band == 0 ? r <= .4f : band == 1 ? r >= .65f && r <= .9f : r >= 1.05f && r <= 1.25f)) continue;
                    Vector3 pixel = cam.WorldToViewportPoint(filter.transform.TransformPoint(centre + new Vector3(.6f*x, 0f, .5f*z)));
                    if (pixel.z <= 0 || pixel.x < 0 || pixel.x >= 1 || pixel.y < 0 || pixel.y >= 1) continue;
                    int i = Mathf.FloorToInt(pixel.x*target.width) + target.width*Mathf.FloorToInt(pixel.y*target.height);
                    if (!samples.Add(i) || Mathf.Max(white[i].r-black[i].r, white[i].g-black[i].g, white[i].b-black[i].b) < 32) continue;
                    float Y(Color32 c) => .2126f*c.r + .7152f*c.g + .0722f*c.b;
                    float diff = Y(wetImage[i])-Y(dryImage[i]);
                    delta.Add(diff); absolute.Add(Mathf.Abs(diff)); noise.Add(Mathf.Abs(Y(wetImage[i])-Y(repeat[i])));
                }
                float Median(List<float> a) { if (a.Count==0) return float.NaN; a.Sort(); return a[a.Count/2]; }
                log.Add($"{label} WET {bands[band]} visible samples={delta.Count}/{samples.Count}, median wet-dry luma={Median(delta):F2}, median abs={Median(absolute):F2}, repeat abs={Median(noise):F2} (8-bit output)");
                if (band == 0 && delta.Count == 0) throw new InvalidOperationException("No depth-visible fragments at the projected wet centre.");
            }
        }
        finally
        {
            filter.sharedMesh = original;
            renderer.sharedMaterials = materials;
            RenderTexture.active = previous;
            if (readback) Destroy(readback);
            if (target) RenderTexture.ReleaseTemporary(target);
            if (debug) Destroy(debug);
            if (witness) Destroy(witness);
            if (dry) Destroy(dry);
        }
    }

    private IEnumerator CaptureCryptFrame(string label)
    {
        // Hide presentation overlays rebuilt when the real raid resolves while the observer moves.
        HideHud();
        yield return null;
        yield return new WaitForEndOfFrame();
        Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(output, label + ".png"), pixels.EncodeToPNG()); }
        finally { Destroy(pixels); }
    }

    private void Aim(Vector3 dir, bool withPitch)
    {
        targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        targetPitch = withPitch ? Mathf.Clamp(-Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg, -50f, 50f) : 0f;
    }

    private void Step(float eyeHeight, float turnTime)
    {
        // Mathf.SmoothDamp divides by the frame time when it lands on the target: a zero step (the frame the
        // recorder starts) turns the velocity into NaN for good, so such frames skip the smoothing.
        float dt = Time.deltaTime;
        if (dt > 1e-5f)
        {
            if (Floor(flat, eye - eyeHeight + 0.75f, out float floor)) eye = Mathf.SmoothDamp(eye, floor + eyeHeight, ref eyeVel, .22f, Mathf.Infinity, dt);
            float smooth = turnTime > 0f ? turnTime : .55f;
            yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVel, smooth, Mathf.Infinity, dt);
            pitch = Mathf.SmoothDampAngle(pitch, targetPitch, ref pitchVel, smooth, Mathf.Infinity, dt);
        }
        if (float.IsNaN(yaw) || float.IsNaN(pitch) || float.IsNaN(eye)) throw new Exception("camera state became NaN");
        Place();
        bool inside = Physics.OverlapSphere(cam.transform.position, .12f, ~0, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(playerRoot) && !(c is CharacterController));
        if (inside && insideFrames++ % 15 == 0) log.Add("camera inside a collider at " + cam.transform.position.ToString("0.00"));
        if (Time.frameCount % 30 == 0) HideHud();
    }

    private void Place()
    {
        cam.transform.SetPositionAndRotation(new Vector3(flat.x, eye, flat.z), Quaternion.Euler(pitch, yaw, 0f));
    }

    /// <summary>Highest walkable surface below <paramref name="fromY"/> at (x, z), ignoring the player and characters.</summary>
    private bool Floor(Vector3 at, float fromY, out float y)
    {
        y = 0f;
        var hits = Physics.RaycastAll(new Vector3(at.x, fromY, at.z), Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits.OrderBy(h => h.distance))
        {
            if (h.collider is CharacterController || (playerRoot != null && h.transform.IsChildOf(playerRoot))) continue;
            if (h.collider.GetComponentInParent<Animator>() != null) continue;
            if (h.normal.y < .55f) continue;
            y = h.point.y; return true;
        }
        return false;
    }

    private static void HideHud()
    {
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) c.enabled = false;
        foreach (var d in Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) d.enabled = false;
    }
}
