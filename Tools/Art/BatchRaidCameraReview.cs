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
using Emberdelve.Player;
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
    internal const string RaidScene = "Assets/Emberdelve/Scenes/Emberdelve_ModularCrypts.unity";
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
        if (!NetRole.IsOffline || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Expected an offline raid with a graphics device.");
        string classId = BatchRaidCameraReview.Arg(args, BatchRaidCameraReview.ClassArg);
        string requestedSeed = BatchRaidCameraReview.Arg(args, RunContext.RaidSeedArgument, false);

        yield return null;
        Click("ModeSolo");
        Click("Card_" + classId);
        Click("DescendButton");
        yield return null;
        Click("EnterRaid");

        RunDirector director;
        DungeonModuleSceneAssembler assembler;
        PlayerRig player;
        Camera camera;
        Scene scene;
        double deadline = Time.realtimeSinceStartupAsDouble + 90;
        while (true)
        {
            scene = SceneManager.GetActiveScene();
            director = Object.FindFirstObjectByType<RunDirector>();
            assembler = Object.FindFirstObjectByType<DungeonModuleSceneAssembler>();
            player = director != null ? director.LocalSession?.Rig : null;
            camera = Camera.main;
            bool mapReady = assembler != null && assembler.RuntimeMapValidationComplete;
            bool runReady = director != null && director.IsStarted && director.State == RunState.Running
                && director.RuntimeLayoutInstallationComplete;
            bool playerReady = player != null && player.IsInPlay && player.IsLocallyControlled;
            bool cameraReady = playerReady && camera != null && camera.isActiveAndEnabled
                && player.Look != null && player.Look.AimTransform == camera.transform;
            if (scene.path == BatchRaidCameraReview.RaidScene && mapReady && runReady && playerReady && cameraReady) break;
            if (Time.realtimeSinceStartupAsDouble >= deadline)
                throw new TimeoutException($"Raid boot timed out: scene={scene.path}, map={mapReady}, " +
                    $"run={runReady}, local={playerReady}, camera={cameraReady}, profileRaid={OfflineProfileSession.HasRaid}.");
            yield return null;
        }

        var plan = assembler.CopyAppliedPlan();
        var session = director.Session;
        if (!OfflineProfileSession.HasRaid || OfflineProfileSession.Current?.ClassId != classId)
            throw new InvalidOperationException("The isolated profile does not have the requested prepared raid.");
        if (RunContext.SelectedRoyaleMode != RoyalePartyMode.Solo || player.Class?.classId != classId)
            throw new InvalidOperationException($"Unexpected admitted class={player.Class?.classId}, mode={RunContext.SelectedRoyaleMode}.");
        if (plan == null || plan.LayoutHash != DungeonModulePlanSession.Current?.LayoutHash ||
            assembler.RuntimeLayout != director.Layout || session == null)
            throw new InvalidOperationException($"Generated map differs from the active run: applied={plan?.LayoutHash}, " +
                $"planned={DungeonModulePlanSession.Current?.LayoutHash}, hasRaidSession={session != null}.");
        if (requestedSeed != null && (!ulong.TryParse(requestedSeed, out ulong seed) || session.RaidSeed != seed))
            throw new InvalidOperationException("The admitted raid used a different seed than requested.");

        var evidence = new ReviewEvidence
        {
            entry = "Offline lobby button callbacks: ModeSolo, Card_" + classId + ", DescendButton, EnterRaid",
            scene = scene.path,
            playerClass = classId,
            playerId = player.PlayerId,
            camera = camera.name,
            unityVersion = Application.unityVersion,
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
            graphicsDevice = SystemInfo.graphicsDeviceName,
            graphicsDeviceVersion = SystemInfo.graphicsDeviceVersion,
            audioArgument = args.Single(arg => arg == BatchRaidCameraReview.DisableAudioArg),
            audioDspTimeAtAdmission = AudioSettings.dspTime,
            requestedSeed = requestedSeed ?? "entropy",
            raidSeed = session.RaidSeed.ToString(CultureInfo.InvariantCulture),
            raidSeedSource = session.SeedSource,
            mapSeed = plan.Seed,
            mapHash = plan.LayoutHash,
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

            float initialYaw = player.transform.eulerAngles.y;
            float[] yawOffsets = { 0, -28, 28 };
            float[] pitches = { player.Look.Pitch, 10, 4 };
            Color32[] lastPixels = null;
            FrameEvidence previous = null;
            for (int i = 0; i < evidence.frames.Length; i++)
            {
                player.Look.ApplyAimPose(initialYaw + yawOffsets[i], pitches[i]);
                int aimedAt = Time.frameCount;
                yield return new WaitForSecondsRealtime(0.2f);
                while (Time.frameCount < aimedAt + 2) yield return null;
                if (!player.IsInPlay || !camera.isActiveAndEnabled || Camera.main != camera)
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
            $"map={plan.Seed}/{plan.LayoutHash} device={evidence.graphicsApi} frames={evidence.frames.Length} size={Width}x{Height}";
        File.WriteAllText(Path.Combine(output, "result.txt"), result + Environment.NewLine);
        Debug.Log("[BatchRaidCameraReview] " + result);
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
