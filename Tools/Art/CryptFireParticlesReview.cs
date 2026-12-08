// Mirror-only verification helper. Copy into the mirror's Assets/Editor before launching Unity.
// Enters Play in a low-poly crypt scene, places the player in front of a brazier, a wall torch and a cold brazier,
// and records the Game view (with game audio) at 30 Hz while the view sweeps slowly across each fire.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.CryptDemo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class CryptFireParticlesReview
{
    private const string Pending = "DakaDaka.CryptFireParticlesReview";
    static CryptFireParticlesReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("CryptFireParticlesReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<CryptFireParticlesReviewRunner>();
        };
    }

    public static void Run()
    {
        if (!Application.dataPath.Replace('\\', '/').EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Review runs only on DakaDaka_ci");
        string[] args = Environment.GetCommandLineArgs();
        int profile = Array.IndexOf(args, "--ember-profile-dir");
        string evidenceRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/acceptance")) + Path.DirectorySeparatorChar;
        if (profile < 0 || profile + 1 >= args.Length ||
            !Path.GetFullPath(args[profile + 1]).StartsWith(evidenceRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Live review requires an isolated --ember-profile-dir under mirror Logs/acceptance.");
        int sceneArg = Array.IndexOf(args, "-cryptFireScene");
        string scene = sceneArg >= 0 ? args[sceneArg + 1] : "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene(scene);
        Application.runInBackground = true;
        var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        view.Show(); view.Focus();
        EditorApplication.EnterPlaymode();
    }
}

public sealed class CryptFireParticlesReviewRunner : MonoBehaviour
{
    private RecorderController recorder;
    private readonly List<string> log = new List<string>();
    private int errors;
    private string output;

    private IEnumerator Start()
    {
        Application.logMessageReceived += (message, stack, type) =>
        {
            if ((type == LogType.Error || type == LogType.Exception) && !message.Contains("NoSubscription")) { errors++; log.Add("CONSOLE " + type + ": " + message); }
        };
        var stack = new Stack<IEnumerator>(); stack.Push(Review());
        while (stack.Count > 0)
        {
            var current = stack.Peek(); bool more;
            try { more = current.MoveNext(); }
            catch (Exception ex)
            {
                recorder?.StopRecording();
                Debug.LogError("[CryptFireReview] FAIL " + ex);
                if (output != null) File.WriteAllLines(Path.Combine(output, "result.txt"), log.Concat(new[] { "FAIL " + ex.Message }));
                EditorApplication.Exit(1); yield break;
            }
            if (!more) { stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) stack.Push(nested); else yield return current.Current;
        }
        EditorApplication.Exit(0);
    }

    private IEnumerator Review()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        output = Path.GetFullPath("Logs/acceptance/crypt-fire-particles-20261130/" + scene);
        Directory.CreateDirectory(output);
        Emberdelve.Player.PlayerRig player = null;
        for (float end = Time.realtimeSinceStartup + 60; Time.realtimeSinceStartup < end && player == null;)
        {
            player = Object.FindObjectsByType<Emberdelve.Player.PlayerRig>(FindObjectsSortMode.None).FirstOrDefault(p => p.IsInPlay);
            yield return null;
        }
        if (player == null) throw new Exception("No living player in " + scene);
        for (int i = 0; i < 20; i++) yield return null;

        var fire = Object.FindFirstObjectByType<CryptFireParticles>();
        Check(fire != null, "fire particles attached to the scene's lamps");
        int lit = fire.flames.Count(f => f.kind != CryptFireParticles.FireKind.Candle);
        Check(lit > 0, "fires found: " + fire.flames.Count + " flames, " + lit + " with particles");
        Check(fire.dust != null && fire.dust.particleCount > 1500, "dust motes alive (" + (fire.dust != null ? fire.dust.particleCount : 0) + ")");

        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Crypt fire particles"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(output, "crypt-fire-particles").Replace('\\', '/');
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>(); config.AddRecorderSettings(movie);
        config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new Exception("Recorder failed");

        var stops = new (string label, Func<CryptFireParticles.Flame, bool> match, float distance)[]
        {
            ("brazier", f => f.kind == CryptFireParticles.FireKind.Brazier && !f.cold, 2.4f),
            ("torch", f => f.kind == CryptFireParticles.FireKind.Torch && !f.cold, 1.8f),
            ("cold-brazier", f => f.kind == CryptFireParticles.FireKind.Brazier && f.cold, 2.4f),
        };
        int visited = 0;
        foreach (var stop in stops)
        {
            var candidates = fire.flames.Where(stop.match).Where(f => !f.owner.IsChildOf(player.transform) && !f.owner.IsChildOf(Camera.main.transform)).OrderBy(f => (f.owner.TransformPoint(f.localBase) - player.transform.position).sqrMagnitude).Take(15).ToArray();
            bool placed = false;
            foreach (var flame in candidates)
            {
                Vector3 b = flame.owner.TransformPoint(flame.localBase);
                if (!TryStand(b, flame.height, stop.distance, out var stand)) continue;
                player.Movement.TeleportTo(stand);
                placed = true;
                yield return new WaitForSecondsRealtime(.6f); // distance switch updates every .25 s
                Vector3 look = b + Vector3.up * flame.height * .8f - Camera.main.transform.position;
                float yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                float pitch = -Mathf.Atan2(look.y, new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg;
                for (int frame = 0; frame < 100; frame++)
                {
                    player.Look.ApplyAimPose(yaw + 10f * Mathf.Sin(frame * Mathf.PI * 2f / 100f), pitch);
                    if (frame == 50)
                    {
                        // Checked while the fire is in view: systems out of view pause (PauseAndCatchup).
                        var near = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(p => p.name == "Flame_Shards" && (p.transform.position - b).sqrMagnitude < 1.5f).OrderBy(p => (p.transform.position - b).sqrMagnitude).ToArray();
                        Check(near.Length > 0 && near[0].gameObject.activeInHierarchy && near[0].isPlaying && near[0].particleCount > 0, stop.label + " shards play near the camera (" + (near.Length > 0 ? near[0].particleCount : 0) + " live)");
                        ScreenCapture.CaptureScreenshot(Path.Combine(output, (++visited) + "-" + stop.label + ".png"));
                    }
                    yield return null;
                }
                log.Add(stop.label + " at " + b + " stand " + stand);
                break;
            }
            if (!placed) log.Add(stop.label + ": no clear standing point found");
        }
        // The held torch: look along the room at eye height; its sparks must be alive and in view.
        var heldFlame = fire.flames.FirstOrDefault(f => f.held);
        Check(heldFlame.owner != null, "held torch flame found");
        player.Look.ApplyAimPose(player.transform.eulerAngles.y + 40f, 5f);
        for (int frame = 0; frame < 100; frame++)
        {
            player.Look.ApplyAimPose(player.transform.eulerAngles.y + .4f, 5f);
            if (frame == 60)
            {
                var held = heldFlame.owner.GetComponentsInChildren<ParticleSystem>().Where(p => p.name == "Flame_Shards" || p.name == "Flame_Embers").ToArray();
                Check(held.Length == 2 && held.Sum(p => p.particleCount) > 0, "held torch throws sparks (" + held.Sum(p => p.particleCount) + " live)");
                ScreenCapture.CaptureScreenshot(Path.Combine(output, (++visited) + "-held-torch.png"));
            }
            yield return null;
        }
        int far = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(t => t.name.StartsWith("Fire_") && !t.gameObject.activeSelf);
        log.Add("fires switched off beyond " + CryptFireParticles.ActiveDistance + " m: " + far);
        recorder.StopRecording(); recorder = null;
        Check(visited >= 2, "visited " + visited + " fire kinds");
        Check(errors == 0, "no console errors");
        string file = Path.Combine(output, "crypt-fire-particles.mp4");
        Check(File.Exists(file) && new FileInfo(file).Length > 100000, "recorded MP4 exists");
        log.Add("viewport " + Screen.width + "x" + Screen.height);
        File.WriteAllLines(Path.Combine(output, "result.txt"), new[] { "PASS" }.Concat(log));
        Debug.Log("[CryptFireReview] PASS");
    }

    private static bool TryStand(Vector3 fireBase, float height, float distance, out Vector3 stand)
    {
        stand = default;
        Vector3 from = fireBase + Vector3.up * Mathf.Max(.3f, height * .5f);
        for (int a = 0; a < 16; a++)
        {
            Vector3 dir = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
            Vector3 probe = from + dir * distance;
            if (Physics.Linecast(from + dir * .3f, probe, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!Physics.Raycast(probe + Vector3.up * .3f, Vector3.down, out var floor, 3.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.CheckCapsule(floor.point + Vector3.up * .45f, floor.point + Vector3.up * 1.6f, .3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            stand = floor.point + Vector3.up * .05f;
            return true;
        }
        return false;
    }

    private void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        log.Add("PASS " + message); Debug.Log("[CryptFireReview] PASS " + message);
    }
}
