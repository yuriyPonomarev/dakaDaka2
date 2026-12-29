// Imported into the isolated mirror by RunBatchRaidCameraReview.ps1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Emberdelve.Core;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Level;
using Emberdelve.App;
using ECS = Emberdelve.Components;
using Unity.Entities;
using Emberdelve.Rules;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class BatchRaidCameraReview
{
    private const string Pending = "Emberdelve.BatchRaidCameraReview";
    internal const string OutputArg = "-emberBatchRaidReviewOutput";
    internal const string ClassArg = "-emberBatchRaidReviewClass";
    internal const string RaidScene = NetLobbyBridge.NetworkFloorPath;
    internal const string DisableAudioArg = "-disableaudio";

    static BatchRaidCameraReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.EraseBool(Pending);
            var runner = new GameObject("BatchRaidCameraReview");
            Object.DontDestroyOnLoad(runner);
            runner.AddComponent<BatchRaidCameraReviewRunner>();
        };
    }

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        if (!Application.isBatchMode || args.Contains("-nographics", StringComparer.OrdinalIgnoreCase) ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("This capture requires batch mode with an active graphics device.");
        if (!args.Contains(DisableAudioArg, StringComparer.Ordinal))
            throw new InvalidOperationException("This capture requires the Unity no-sound output flag " + DisableAudioArg + ".");

        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string requestedMirror = Arg(args, "-emberBatchRaidReviewMirror");
        string git = Path.Combine(project, ".git");
        if (!Path.IsPathRooted(requestedMirror) ||
            !string.Equals(Path.GetFullPath(requestedMirror), project, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(git) || File.Exists(git))
            throw new InvalidOperationException("The capture requires the explicitly selected disposable review mirror.");

        string output = Path.GetFullPath(Arg(args, OutputArg));
        string evidenceRoot = Path.Combine(project, "Logs", "acceptance", "batch-raid-camera");
        string profile = Path.GetFullPath(Arg(args, "--ember-profile-dir"));
        if (!string.Equals(Path.GetDirectoryName(output), evidenceRoot, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(profile, Path.Combine(output, "profile"), StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(profile) || Directory.EnumerateFileSystemEntries(profile).Any() ||
            File.Exists(Path.Combine(output, "result.txt")))
            throw new InvalidOperationException("The capture requires a new run directory and an empty isolated profile.");

        EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity");
        Application.runInBackground = true;
        Debug.Log("[BatchRaidCameraReview] Process command line confirms " + DisableAudioArg + " before entering Play.");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    internal static string Arg(string[] args, string name, bool required = true)
    {
        int index = Array.IndexOf(args, name);
        if (index >= 0 && index + 1 < args.Length && Array.LastIndexOf(args, name) == index) return args[index + 1];
        if (!required && index < 0) return null;
        throw new ArgumentException("Expected one value for " + name);
    }
}

public sealed class BatchRaidCameraReviewRunner : MonoBehaviour
{
    private const int Width = 960;
    private const int Height = 540;
    private const int MinimumChangedPixels = Width * Height / 100;
    private const int ColorThreshold = 8;

    [Serializable]
    private sealed class FrameEvidence
    {
        public string file;
        public int tick;
        public double gameSeconds;
        public double realtimeSeconds;
        public Vector3 cameraPosition;
        public Vector3 cameraForward;
        public float viewChangeDegrees;
        public int nonuniformPixels;
        public int changedPixels;
        public string pngSha256;
    }

    [Serializable]
    private sealed class ReviewEvidence
    {
        public string entry;
        public string scene;
        public string playerClass;
        public int playerId;
        public string camera;
        public string unityVersion;
        public string graphicsApi;
        public string graphicsDevice;
        public string graphicsDeviceVersion;
        public string audioArgument;
        public double audioDspTimeAtAdmission;
        public string requestedSeed;
        public string raidSeed;
        public string raidSeedSource;
        public int mapSeed;
        public string mapHash;
        public int width = Width;
        public int height = Height;
        public FrameEvidence[] frames;
    }

    private IEnumerator Start()
    {
        var args = Environment.GetCommandLineArgs();
        string output = BatchRaidCameraReview.Arg(args, BatchRaidCameraReview.OutputArg);
        using (var review = Review(args, output))
        {
            while (true)
            {
                bool more;
                try { more = review.MoveNext(); }
                catch (Exception error)
                {
                    Debug.LogError("[BatchRaidCameraReview] FAIL " + error);
                    File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + error + Environment.NewLine);
                    EditorApplication.Exit(1);
                    yield break;
                }

                if (!more) break;
                yield return review.Current;
            }
        }

        EditorApplication.Exit(0);
    }

    private IEnumerator<object> Review(string[] args, string output)
    {
        if (!NetLobbyBridge.AllowsOfflineTools || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Expected an offline raid with a graphics device.");
        string classId = BatchRaidCameraReview.Arg(args, BatchRaidCameraReview.ClassArg);
        string requestedSeed = BatchRaidCameraReview.Arg(args, RunContext.RaidSeedArgument, false);

        yield return null;
        Click("ModeSolo");
        Click("Card_" + classId);
        Click("DescendButton");
        yield return null;
        Click("EnterRaid");

        SliceLauncher game;
        Entity player = Entity.Null;
        Camera camera;
        Scene scene;
        ECS.FloorPlanMessage plan = default;
        double deadline = Time.realtimeSinceStartupAsDouble + 90;
        while (true)
        {
            scene = SceneManager.GetActiveScene();
            game = SliceLauncher.Presented;
            camera = game ? game.Camera : null;
            if (scene.path == BatchRaidCameraReview.RaidScene && game && game.Launch.Mode == ECS.LaunchMode.Offline &&
                camera && camera.isActiveAndEnabled && game.FindLocalActor(out player) == 1 &&
                TryReady(game.PresentedClient.EntityManager,player,out plan)) break;
            if (Time.realtimeSinceStartupAsDouble >= deadline)
                throw new TimeoutException($"Raid boot timed out in {scene.path}, profile={OfflineProfileSession.HasRaid}.");
            yield return null;
        }
        var em = game.PresentedClient.EntityManager;
        if (!OfflineProfileSession.HasRaid || OfflineProfileSession.Current?.ClassId != classId ||
            RunContext.SelectedRoyaleMode != RoyalePartyMode.Solo ||
            game.LocalKit.ToString().ToLowerInvariant() != classId)
            throw new InvalidOperationException("The prepared profile and admitted class differ.");
        if (requestedSeed != null && (!ulong.TryParse(requestedSeed,out ulong seed) ||
            game.Launch.Seed != unchecked((uint)seed)))
            throw new InvalidOperationException("Unexpected launch seed.");

        var evidence = new ReviewEvidence
        {
            entry = "Offline lobby button callbacks: ModeSolo, Card_" + classId + ", DescendButton, EnterRaid",
            scene = scene.path,
            playerClass = classId,
            playerId = em.GetComponentData<ECS.PlayerIdentity>(player).Value,
            camera = camera.name,
            unityVersion = Application.unityVersion,
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
            graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsDeviceVersion = SystemInfo.graphicsDeviceVersion,
            audioArgument = args.Single(arg => arg == BatchRaidCameraReview.DisableAudioArg),
            audioDspTimeAtAdmission = AudioSettings.dspTime,
            requestedSeed = requestedSeed ?? "entropy",
            raidSeed = game.Launch.Seed.ToString(CultureInfo.InvariantCulture),
            raidSeedSource = requestedSeed == null ? "entropy" : "command",
            mapSeed = plan.Seed,
            mapHash = plan.Layout.ToString("X8"),
            frames = new FrameEvidence[3],
        };
        var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
        var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        try
        {
            if (!target.Create()) throw new InvalidOperationException("Could not create the camera render texture.");
            var request = new RenderPipeline.StandardRequest { destination = target };
            deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (!RenderPipeline.SupportsRenderRequest(camera, request))
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException("The current render pipeline did not accept a standard camera render request.");
                yield return null;
            }

            var initial = em.GetComponentData<ECS.LookAngles>(player).Degrees;
            float initialYaw = initial.x;
            float[] yawOffsets = { 0, -28, 28 };
            float[] pitches = { initial.y, 10, 4 };
            Color32[] lastPixels = null;
            FrameEvidence previous = null;
            for (int i = 0; i < evidence.frames.Length; i++)
            {
                using (var focus = em.CreateEntityQuery(typeof(ECS.SliceControl)))
                {
                    var input = focus.GetSingleton<ECS.SliceControl>();
                    input.Automated = true;
                    input.Next.Aim = new Unity.Mathematics.float2(initialYaw + yawOffsets[i], pitches[i]);
                    focus.SetSingleton(input);
                }
                int aimedAt = Time.frameCount;
                yield return new WaitForSecondsRealtime(0.2f);
                while (Time.frameCount < aimedAt + 2) yield return null;
                if (!game || game.PresentedClient == null || !TryReady(em,player,out _) || !camera.isActiveAndEnabled || game.Camera != camera)
                    throw new InvalidOperationException("The live player camera became unavailable before capture.");

                RenderTexture active = RenderTexture.active;
                try
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                }
                finally { RenderTexture.active = active; }

                var pixels = image.GetPixels32();
                var frame = new FrameEvidence
                {
                    file = $"player-camera-{i + 1:00}.png",
                    tick = Time.frameCount,
                    gameSeconds = Time.timeAsDouble,
                    realtimeSeconds = Time.realtimeSinceStartupAsDouble,
                    cameraPosition = camera.transform.position,
                    cameraForward = camera.transform.forward,
                };
                for (int pixel = 0; pixel < pixels.Length; pixel++)
                {
                    if (ColorDiffers(pixels[0], pixels[pixel])) frame.nonuniformPixels++;
                    if (lastPixels != null && ColorDiffers(lastPixels[pixel], pixels[pixel])) frame.changedPixels++;
                }
                byte[] png = image.EncodeToPNG();
                using (var sha = SHA256.Create())
                    frame.pngSha256 = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").ToLowerInvariant();
                if (previous != null) frame.viewChangeDegrees = Vector3.Angle(previous.cameraForward, frame.cameraForward);
                File.WriteAllBytes(Path.Combine(output, frame.file), png);
                evidence.frames[i] = frame;
                File.WriteAllText(Path.Combine(output, "frames.json"), JsonUtility.ToJson(evidence, true));

                if (frame.nonuniformPixels < MinimumChangedPixels ||
                    (previous != null && (frame.tick <= previous.tick || frame.gameSeconds <= previous.gameSeconds ||
                        frame.viewChangeDegrees < 5f || frame.changedPixels < MinimumChangedPixels ||
                        frame.pngSha256 == previous.pngSha256)))
                    throw new InvalidOperationException($"{frame.file} lacks distinct live camera evidence. See frames.json.");
                lastPixels = pixels;
                previous = frame;
            }
        }
        finally
        {
            target.Release();
            Destroy(target);
            Destroy(image);
        }

        string result = $"PASS scene={scene.name} class={classId} raidSeed={evidence.raidSeed} " +
            $"map={plan.Seed}/{plan.Layout.ToString("X8")} device={evidence.graphicsApi} frames={evidence.frames.Length} size={Width}x{Height}";
        File.WriteAllText(Path.Combine(output, "result.txt"), result + Environment.NewLine);
        Debug.Log("[BatchRaidCameraReview] " + result);
    }

    private static bool TryReady(EntityManager em, Entity actor, out ECS.FloorPlanMessage plan)
    {
        plan = default;
        using var maps = em.CreateEntityQuery(typeof(ECS.FloorMap));
        using var geometry = em.CreateEntityQuery(typeof(ECS.FloorBuilt));
        if (!em.Exists(actor) || !em.HasComponent<ECS.RaidSnapshot>(actor) || !em.HasComponent<ECS.ViewId>(actor) ||
            em.GetComponentData<ECS.Health>(actor).Value <= 0 ||
            !maps.TryGetSingleton<ECS.FloorMap>(out var map) || !map.Plan.IsCreated ||
            !geometry.TryGetSingleton<ECS.FloorBuilt>(out var ready)) return false;
        plan = map.Plan.Value.Message;
        var state = em.GetComponentData<ECS.RaidSnapshot>(actor);
        return state.Phase == ECS.RaidPhase.Running && state.Floor == plan.Floor &&
            ready.Fingerprint == ECS.FloorPlanCodec.Fingerprint(plan);
    }

    private static void Click(string name)
    {
        Button button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).SingleOrDefault(item => item.name == name);
        if (button == null || !button.isActiveAndEnabled || !button.IsInteractable())
            throw new InvalidOperationException("The offline entry control is unavailable: " + name);
        button.onClick.Invoke();
    }

    private static bool ColorDiffers(Color32 a, Color32 b) =>
        Math.Abs(a.r - b.r) >= ColorThreshold || Math.Abs(a.g - b.g) >= ColorThreshold || Math.Abs(a.b - b.b) >= ColorThreshold;
}
