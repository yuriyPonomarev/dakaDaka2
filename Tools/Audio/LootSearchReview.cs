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
using Emberdelve.Items;
using ECS = Emberdelve.Components;
using Unity.Entities;
using Unity.Collections;
using Unity.Transforms;
using KinematicCharacterBody = Unity.CharacterController.KinematicCharacterBody;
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
        Emberdelve.EditorTools.EcsReviewPlayer player;
        float readyAt = Time.realtimeSinceStartup + 90;
        while ((player = Emberdelve.EditorTools.EcsReviewPlayer.Find()) == null)
        {
            if (Time.realtimeSinceStartup >= readyAt) throw new TimeoutException("No live local ECS character in the offline raid");
            yield return null;
        }
        for (int i = 0; i < 30; i++) yield return null;

        var game = Emberdelve.App.SliceLauncher.Presented;
        if (game.Launch.Mode != ECS.LaunchMode.Offline || game.FindLocalActor(out var actor) != 1)
            throw new InvalidOperationException("The loot review requires a single offline owner");
        var client = game.PresentedClient.EntityManager;
        var server = game.Server.EntityManager;
        int id = client.GetComponentData<ECS.PlayerIdentity>(actor).Value;
        Entity owner = Entity.Null;
        using (var people = server.CreateEntityQuery(typeof(ECS.PlayerIdentity),typeof(ECS.PlayerCommand)))
        using (var all = people.ToEntityArray(Allocator.Temp))
            foreach (var e in all)
                if (server.GetComponentData<ECS.PlayerIdentity>(e).Value == id) owner = e;
        Check(owner != Entity.Null, "server knows the local actor");
        var chests = new List<Entity>();
        using (var query = server.CreateEntityQuery(typeof(ECS.ContainerInfo),typeof(ECS.ChestState),
                   typeof(ECS.InventoryItem),typeof(LocalTransform)))
        using (var all = query.ToEntityArray(Allocator.Temp))
            foreach (var e in all)
                if (server.GetComponentData<ECS.ContainerInfo>(e).Kind == ECS.ContainerKind.Chest &&
                    !server.GetComponentData<ECS.ChestState>(e).Open && server.GetBuffer<ECS.InventoryItem>(e).Length > 0)
                    chests.Add(e);
        Check(chests.Count > 0, "offline floor has unopened ECS chests");
        int recorded = 0;
        foreach (var chest in chests.OrderBy(e => Vector3.Distance(player.Position,server.GetComponentData<LocalTransform>(e).Position)))
        {
            if (recorded >= 3) break;
            if (!server.Exists(chest) || server.GetComponentData<ECS.ChestState>(chest).Open) continue;
            uint number = server.GetComponentData<ECS.ContainerInfo>(chest).Number;
            Vector3 center = server.GetComponentData<LocalTransform>(chest).Position;
            // Pose only the offline owner. Ordinary targeting and hold completion remain mandatory.
            bool targeted = false;
            for (int side = 0; side < 4 && !targeted; ++side)
            {
                var approach = Quaternion.Euler(0,side*90,0)*Vector3.forward;
                var point = center - approach*1.25f;
                Place(server,owner,point);
                Place(client,actor,point);
                player.Aim(side*90,30);
                for (int frame = 0; frame < 12; ++frame) yield return null;
                targeted = server.GetComponentData<ECS.InteractionTarget>(owner).Value == chest;
            }
            if (!targeted) { _log.Add("skip chest " + number + " without a clear approach"); continue; }
            int expected = server.GetBuffer<ECS.InventoryItem>(chest).Length;
            if (expected == 0) continue;
            string file = "chest-" + (recorded + 1) + "-" + number;
            StartRecording(file);
            for (int i = 0; i < 10; i++) yield return null;
            var local = Object.FindFirstObjectByType<LocalGameAudio>();
            int playedBefore = local != null ? local.PlayedCount : 0;
            player.Input(interact:true);
            for (float end = Time.realtimeSinceStartup + 8; Time.realtimeSinceStartup < end;)
            {
                if (client.GetComponentData<ECS.ContainerAccess>(actor).Number == number) break;
                yield return null;
            }
            player.Input(interact:false);
            Check(client.GetComponentData<ECS.ContainerAccess>(actor).Number == number, "owner received chest access");
            // Automated movement suppresses automatic bag toggling. Open the real client panel.
            Bag(client,true);

            // Watch the items appear: count shown items over time, note the moments, stop 1.5 s after the last one.
            var shownAt = new List<string>();
            int lastShown = -1, firstShownCount = -1;
            float openedAt = Time.realtimeSinceStartup, quietSince = -1f;
            int total = 0;
            while (Time.realtimeSinceStartup - openedAt < 25f)
            {
                if (client.GetComponentData<ECS.ContainerAccess>(actor).Number != number)
                    throw new InvalidOperationException("Chest access lost while searching");
                int shown = client.GetBuffer<ECS.SearchProgress>(actor).Length;
                bool searching = shown < expected;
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
            Check(total == expected && shownAt.Count >= Math.Min(total, 2), file + ": the items appeared one after another (" + total + " items)");
            Check(played > total, file + ": the window and each find played a sound (" + played + " cues)");
            Check(File.Exists(Path.Combine(Output, file + ".mp4")), file + ": recording saved");
            Bag(client,false);
            for (int i = 0; i < 20; i++) yield return null;
            recorded++;
        }
        player.Release();
        Check(recorded > 0, "at least one chest was recorded (" + recorded + ")");
    }

    private static void Bag(EntityManager em, bool open)
    {
        using var query = em.CreateEntityQuery(typeof(ECS.SliceControl));
        var state = query.GetSingleton<ECS.SliceControl>();
        state.BagOpen = open;
        query.SetSingleton(state);
    }

    private static void Place(EntityManager em, Entity actor, Vector3 position)
    {
        var pose = em.GetComponentData<LocalTransform>(actor);
        pose.Position = position;
        em.SetComponentData(actor,pose);
        var body = em.GetComponentData<KinematicCharacterBody>(actor);
        body.RelativeVelocity = default;
        em.SetComponentData(actor,body);
        var motion = em.GetComponentData<ECS.MoveState>(actor);
        motion.Planar = motion.Drive = default;
        em.SetComponentData(actor,motion);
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

    private void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++; _log.Add("PASS " + message); Debug.Log("[LootSearch] PASS " + message);
    }

    private static void Click(string name) => Object.FindObjectsByType<Button>(FindObjectsInactive.Include,
        FindObjectsSortMode.None).Single(button => button.name == name).onClick.Invoke();
}
