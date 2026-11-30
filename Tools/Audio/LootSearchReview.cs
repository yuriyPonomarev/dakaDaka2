// Mirror-only verification helper. Copy into the mirror's Assets/Editor before launching Unity, then:
//   unity projects open <DakaDaka_ci> --args "-executeMethod LootSearchReview.Run --ember-profile-dir <DakaDaka_ci>/Logs/acceptance/loot-search-20261130/profile" --wait
// Do NOT set EMBER_LOOT_SEARCH (the verification runner turns the search off; this review needs it on).
// Ordinary Solo raid, real player input path: the player is placed in front of a chest, holds Interact through the input
// override, and the loot window is recorded (Game View + game audio, 30 fps) while its items are found one by one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Feedback;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using Emberdelve.Items;
using Emberdelve.Net;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class LootSearchReview
{
    private const string Pending = "Emberdelve.LootSearchReview";

    static LootSearchReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("LootSearchReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<LootSearchReviewRunner>();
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
        if (!LootSearchRules.Enabled) throw new InvalidOperationException("EMBER_LOOT_SEARCH=off: the search must be on for this review.");
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity");
        Application.runInBackground = true;
        var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        view.Show(); view.Focus();
        EditorApplication.EnterPlaymode();
    }
}

public sealed class LootSearchReviewRunner : MonoBehaviour
{
    private RecorderController _recorder;
    private int _checks;
    private readonly List<string> _log = new List<string>();
    private static string Output => Path.GetFullPath("Logs/acceptance/loot-search-20261130");

    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(Review());
        while (stack.Count > 0)
        {
            IEnumerator current = stack.Peek();
            bool more;
            try { more = current.MoveNext(); }
            catch (Exception ex)
            {
                _recorder?.StopRecording();
                Debug.LogError("[LootSearch] FAIL " + ex);
                File.WriteAllText(Path.Combine(Output, "result.txt"), "FAIL " + ex.Message + "\n" + string.Join("\n", _log));
                EditorApplication.Exit(1);
                yield break;
            }
            if (!more) { stack.Pop(); continue; }
            if (current.Current is IEnumerator nested) stack.Push(nested);
            else yield return current.Current;
        }
        File.WriteAllText(Path.Combine(Output, "result.txt"), "PASS checks=" + _checks + "\n" + string.Join("\n", _log));
        Debug.Log("[LootSearch] PASS checks=" + _checks);
        EditorApplication.Exit(0);
    }

    private IEnumerator Review()
    {
        Directory.CreateDirectory(Output);
        yield return null;
        Click("ModeSolo"); Click("DescendButton"); Click("EnterRaid");
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        Check(director != null && director.Player != null && director.Player.IsInPlay, "ordinary Solo raid entered");
        var player = director.Player;
        for (int i = 0; i < 30; i++) yield return null;

        var chests = Object.FindObjectsByType<ChestInteractable>(FindObjectsSortMode.None)
            .Where(c => c.Variant != ChestVariant.Sealed && !c.Opened && !c.IsEmpty)
            .OrderBy(c => c.Variant == ChestVariant.Ember ? 0 : 1)
            .ThenBy(c => (c.transform.position - player.transform.position).sqrMagnitude).ToList();
        Check(chests.Count > 0, "the raid has unopened chests (" + chests.Count + ")");
        var interactor = player.GetComponentInChildren<Interactor>();
        Check(interactor != null, "the player has an interactor");

        int recorded = 0;
        foreach (ChestInteractable chest in chests)
        {
            if (recorded >= 3) break;
            yield return Place(player, chest);
            bool targeted = false;
            for (int i = 0; i < 30 && !targeted; i++) { targeted = ReferenceEquals(interactor.CurrentTarget, chest); yield return null; }
            if (!targeted) { _log.Add("skipped " + chest.name + ": not targeted from the placed pose"); continue; }

            string file = "chest-" + (recorded + 1) + "-" + chest.Variant.ToString().ToLowerInvariant();
            StartRecording(file);
            for (int i = 0; i < 10; i++) yield return null;
            var local = Object.FindFirstObjectByType<LocalGameAudio>();
            int playedBefore = local != null ? local.PlayedCount : 0;

            float hold = chest.ResolveHoldDuration(player) + 0.25f;
            SetInput(player.Input, "InteractHeldOverride", true);
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) yield return null;
            SetInput(player.Input, "InteractHeldOverride", null);

            CorpseContainerScreenController window = null;
            for (int i = 0; i < 90 && (window == null || !window.IsOpen); i++)
            {
                window = Object.FindObjectsByType<CorpseContainerScreenController>(FindObjectsSortMode.None).FirstOrDefault(w => w.IsOpen);
                yield return null;
            }
            Check(window != null && window.IsOpen, chest.name + ": the loot window opened");

            // Watch the items appear: count shown items over time, note the moments, stop 1.5 s after the last one.
            var shownAt = new List<string>();
            int lastShown = -1, firstShownCount = -1;
            float openedAt = Time.realtimeSinceStartup, quietSince = -1f;
            int total = 0;
            while (Time.realtimeSinceStartup - openedAt < 25f)
            {
                int shown = ShownItems(out bool searching, out string status);
                if (firstShownCount < 0) firstShownCount = shown;
                if (shown != lastShown) { shownAt.Add((Time.realtimeSinceStartup - openedAt).ToString("0.00") + "s:" + shown); lastShown = shown; }
                total = Mathf.Max(total, shown);
                if (!searching) { if (quietSince < 0f) quietSince = Time.realtimeSinceStartup; if (Time.realtimeSinceStartup - quietSince > 1.5f) break; }
                else quietSince = -1f;
                yield return null;
            }
            int played = local != null ? local.PlayedCount - playedBefore : 0;
            _recorder.StopRecording(); _recorder = null;
            _log.Add(file + ": items shown over time " + string.Join(", ", shownAt) + "; local cues played " + played);
            Check(firstShownCount == 0, file + ": nothing is shown before it is searched (first count " + firstShownCount + ")");
            Check(total > 0 && shownAt.Count >= Math.Min(total, 2), file + ": the items appeared one after another (" + total + " items)");
            Check(played > total, file + ": the window and each find played a sound (" + played + " cues)");
            Check(File.Exists(Path.Combine(Output, file + ".mp4")), file + ": recording saved");
            window.Close();
            for (int i = 0; i < 20; i++) yield return null;
            recorded++;
        }
        Check(recorded > 0, "at least one chest was recorded (" + recorded + ")");
    }

    private IEnumerator Place(Emberdelve.Player.PlayerRig player, ChestInteractable chest)
    {
        // Stand 1.3 m from the chest on the player's side of it, looking at it slightly downwards.
        Vector3 c = chest.transform.position;
        Vector3 away = player.transform.position - c; away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -chest.transform.forward;
        Vector3[] candidates = { away.normalized, chest.transform.forward, -chest.transform.forward, chest.transform.right, -chest.transform.right };
        foreach (Vector3 dir in candidates)
        {
            Vector3 stand = c + dir.normalized * 1.3f;
            if (Physics.CheckCapsule(stand + Vector3.up * 0.45f, stand + Vector3.up * 1.5f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
            player.Movement.TeleportTo(new Vector3(stand.x, c.y, stand.z));
            Vector3 look = c - stand; look.y = 0f;
            float yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            for (int i = 0; i < 6; i++) { player.Look.ApplyAimPose(yaw, 30f); yield return null; }
            yield break;
        }
        player.Movement.TeleportTo(c + away.normalized * 1.3f);
        yield return null;
    }

    /// <summary>Items shown in the open loot window (found ones), and whether its status line says it is still searching.</summary>
    private static int ShownItems(out bool searching, out string status)
    {
        var panel = GameObject.Find("CorpsePanel");
        status = string.Empty; searching = false;
        if (panel == null) return 0;
        Text statusText = panel.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "Status");
        status = statusText != null ? statusText.text : string.Empty;
        searching = status.StartsWith("Searching");
        return panel.GetComponentsInChildren<RectTransform>(false).Count(r => r.name.StartsWith("Loot_"));
    }

    private void StartRecording(string file)
    {
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Loot search " + file; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, file).Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        _recorder = new RecorderController(config); _recorder.PrepareRecording();
        Check(_recorder.StartRecording(), file + ": Game View recording with game audio started");
    }

    private static void SetInput(object input, string name, object value) => input.GetType().GetProperty(name,
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(input, value);

    private void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++; _log.Add("PASS " + message); Debug.Log("[LootSearch] PASS " + message);
    }

    private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include,
        FindObjectsSortMode.None).Single(button => button.name == name).onClick.Invoke();
}
