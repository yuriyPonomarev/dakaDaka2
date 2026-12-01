// Mirror-only review: the Bell Keeper and the Saltmarsh Archer in the low-poly crypt mini-map, recorded in Play.
// Copy into DakaDaka_ci/Assets/Editor, open the mirror, then run RosterPlayReview.Run() by script eval.
// The monsters come from the mini-map's own posts (MiniMapAssembler: 2nd post of a room an archer, 3rd a Bell Keeper). The player is kept at full
// health (test kit god mode) and moved by the review: 1) the Bell Keeper walks calm; 2) the player comes close, it
// flees ringing and its module wakes; 3) the archer shoots, the player walks at it, it breaks away and shoots again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.TestKit;
using Emberdelve.AI;
using Emberdelve.Flow;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class RosterPlayReview
{
    private const string Pending = "DakaDaka.RosterPlayReview";
    public const string Scene = "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";

    static RosterPlayReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("RosterPlayReview").AddComponent<RosterPlayReviewRunner>();
        };
    }

    public static string Run()
    {
        if (!Application.dataPath.Replace('\\', '/').EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Review runs only on DakaDaka_ci");
        SessionState.SetBool(Pending, true);
        RosterPlayReviewRunner.Status = "starting";
        EditorSceneManager.OpenScene(Scene);
        Application.runInBackground = true;
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true)).Show();
        EditorApplication.EnterPlaymode();
        return "entering Play";
    }
}

public sealed class RosterPlayReviewRunner : MonoBehaviour
{
    public static string Status = "idle";
    private static string Output => Path.GetFullPath("Logs/acceptance/roster-play");
    private readonly List<string> log = new List<string>();
    private RecorderController recorder;
    private TestKit kit;
    private Vector3 camera;
    private int level;
    private Light fill;

    private IEnumerator Start()
    {
        IEnumerator review = Review();
        while (true)
        {
            bool more;
            try { more = review.MoveNext(); }
            catch (Exception ex)
            {
                recorder?.StopRecording();
                Status = "FAIL " + ex.Message;
                Note("FAIL " + ex);
                File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
                EditorApplication.isPlaying = false;
                yield break;
            }
            if (!more) break;
            yield return review.Current;
        }
        Status = "DONE";
    }

    private IEnumerator Review()
    {
        Directory.CreateDirectory(Output);
        level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        for (float until = Time.realtimeSinceStartup + 20; Time.realtimeSinceStartup < until;)
        {
            if (Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None).Any(e => e.IsAlarmRinger)) break;
            yield return null;
        }
        var agents = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
        foreach (var bot in Object.FindObjectsByType<Emberdelve.AI.RoyaleBotController>(FindObjectsSortMode.None))
        { bot.gameObject.SetActive(false); Note("rival bot switched off: " + bot.name); }
        EnemyAgent keeper = agents.Where(e => e.IsAlarmRinger && !e.IsDead).OrderByDescending(k => agents.Count(o => o != k && Flat(o.transform.position, k.transform.position) < 14f)).FirstOrDefault();
        // The archer filmed is the one farthest from the keeper, so the bell does not rouse it before its scene.
        EnemyAgent archer = agents.Where(e => e.IsArcher && !e.IsDead)
            .OrderByDescending(e => { OpenPointNear(e.transform.position, 10f, e.transform.forward, 7f, out bool ok); return ok ? 1 : 0; })
            .ThenByDescending(e => keeper != null ? Flat(e.transform.position, keeper.transform.position) : 0f).FirstOrDefault();
        Note($"monsters {agents.Length}; bell keepers {agents.Count(e => e.IsAlarmRinger)}; archers {agents.Count(e => e.IsArcher)}");
        if (keeper == null || archer == null) throw new InvalidOperationException("no bell keeper or archer in the raid");
        var player = director.Player;
        var look = player.GetComponent<Emberdelve.Movement.PlayerLook>();
        kit = TestKit.Instance;
        if (kit == null) throw new InvalidOperationException("test kit missing");
        kit.ToggleGod();
        for (int i = 0; i < 10; i++) yield return null;
        // A soft fill light on the review camera so the bodies read in the dark crypt (review only; the raid lighting is untouched).
        fill = new GameObject("ReviewFill").AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 14f; fill.intensity = 7f; fill.color = new Color(1f, .86f, .7f); fill.shadows = LightShadows.None;

        // Park the player far from both (perception is 18-22 m) while the calm keeper is filmed.
        Vector3 park = FarthestOpen(player.transform.position, keeper.transform.position, archer.transform.position);
        Teleport(player, park);
        camera = keeper.transform.position + new Vector3(3f, 2f, -4f);

        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Roster in the raid"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, "roster-play").Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");

        // 1) Calm keeper.
        Note($"phase 1: calm keeper at {keeper.transform.position:F1}, player {Flat(player.transform.position, keeper.transform.position):F1} m away");
        for (float until = Time.time + 8f; Time.time < until;) { Follow(keeper.transform, 3.2f, 30f); yield return null; }
        Note($"keeper ringing {keeper.IsRingingAlarm}, state {keeper.Brain.State}");

        // 2) The player comes close: it flees and rings, its module wakes.
        Vector3 near = OpenPointNear(keeper.transform.position, 6f);
        Teleport(player, near);
        Aim(look, keeper.transform.position);
        Note($"phase 2: player placed {Flat(near, keeper.transform.position):F1} m from the keeper");
        int calls0 = keeper.AlarmCalls;
        var roused = new HashSet<EnemyAgent>();
        for (float until = Time.time + 13f; Time.time < until && !keeper.IsDead;)
        {
            Follow(keeper.transform, 3.6f, 20f);
            Aim(look, keeper.transform.position);
            foreach (var e in agents) if (e != null && e != keeper && !e.IsDead && e.Brain != null && e.Brain.State == EnemyState.Chase) roused.Add(e);
            yield return null;
        }
        Note($"keeper alarm calls {keeper.AlarmCalls - calls0}, monsters roused (total) {keeper.MonstersRoused}, chasing now {roused.Count}; keeper ringing {keeper.IsRingingAlarm}; distance to player {Flat(player.transform.position, keeper.transform.position):F1} m");

        // 3) Archer: shoots from range, then the player walks at it; it breaks away and shoots again.
        Vector3 range = OpenPointNear(archer.transform.position, 10f, archer.transform.forward, 7f, out bool roomy);
        Note($"archer approach found {roomy}");
        Teleport(player, range);
        Note($"phase 3: player {Flat(range, archer.transform.position):F1} m from the archer");
        int arrows0 = archer.ArrowsLoosed;
        float nextNote = 0f;
        for (float until = Time.time + 9f; Time.time < until && archer.ArrowsLoosed == arrows0;)
        {
            Aim(look, archer.transform.position);
            Side(archer.transform, player.transform);
            if (Time.time >= nextNote) { nextNote = Time.time + .5f; Report(archer, player); }
            yield return null;
        }
        Note($"first arrow {archer.ArrowsLoosed > arrows0}");
        for (float until = Time.time + 1f; Time.time < until;) { Side(archer.transform, player.transform); yield return null; }
        int arrows1 = archer.ArrowsLoosed;
        float closest = 99f, farthest = 0f;
        bool reachedFive = false;
        for (float until = Time.time + 14f; Time.time < until && archer.ArrowsLoosed == arrows1;)
        {
            float d = Flat(player.transform.position, archer.transform.position);
            closest = Mathf.Min(closest, d);
            if (d < 3f) reachedFive = true;
            if (reachedFive) farthest = Mathf.Max(farthest, d);
            Aim(look, archer.transform.position);
            if (!reachedFive)
            {
                Vector3 to = archer.transform.position - player.transform.position; to.y = 0f;
                player.GetComponent<CharacterController>().Move(to.normalized * 4.2f * Time.deltaTime + Vector3.down * .2f * Time.deltaTime);
            }
            Side(archer.transform, player.transform);
            if (Time.time >= nextNote) { nextNote = Time.time + .5f; Report(archer, player); }
            yield return null;
        }
        Note($"player came to {closest:F1} m; archer then opened to {farthest:F1} m; second arrow {archer.ArrowsLoosed > arrows1}");
        for (float until = Time.time + 2.5f; Time.time < until;) { Side(archer.transform, player.transform); yield return null; }

        recorder.StopRecording(); recorder = null;
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        EditorApplication.isPlaying = false;
    }

    // ---------------------------------------------------------------- staging helpers

    private Vector3 FarthestOpen(Vector3 start, Vector3 a, Vector3 b)
    {
        Vector3 best = start;
        float score = Mathf.Min(Flat(start, a), Flat(start, b));
        foreach (EnemyAgent other in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
        {
            Vector3 p = other.transform.position;
            float s = Mathf.Min(Flat(p, a), Flat(p, b));
            if (s > score && s > 25f && !other.IsAlarmRinger && !other.IsArcher) { score = s; best = p + Vector3.right * .8f; }
        }
        return best;
    }

    private Vector3 OpenPointNear(Vector3 centre, float distance) => OpenPointNear(centre, distance, Vector3.forward, 0f, out _);

    /// <summary>
    /// A point <paramref name="distance"/> away on a clear, level line, trying directions nearest <paramref name="preferred"/> first;
    /// with <paramref name="backClear"/> the opposite side must also be clear and level that far (room to break away).
    /// </summary>
    private Vector3 OpenPointNear(Vector3 centre, float distance, Vector3 preferred, float backClear, out bool found)
    {
        float baseAngle = Mathf.Atan2(preferred.x, preferred.z);
        for (int i = 0; i < 16; i++)
        {
            int k = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
            float a = baseAngle + k * 22.5f * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            if (!ClearLine(centre, dir, distance)) continue;
            if (backClear > 0f && !ClearLine(centre, -dir, backClear)) continue;
            found = true;
            return centre + dir * distance;
        }
        found = false;
        return centre + Vector3.forward * distance;
    }

    private bool ClearLine(Vector3 centre, Vector3 dir, float distance)
    {
        if (Physics.Raycast(centre + Vector3.up * 1.2f, dir, distance + .8f, level, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.Raycast(centre + Vector3.up * .5f, dir, distance + .8f, level, QueryTriggerInteraction.Ignore)) return false;
        // level floor all the way (no pits or steps): the review walks the player along this line
        for (float t = 0f; t <= distance + .01f; t += .5f)
        {
            Vector3 q = centre + dir * t + Vector3.up * 1.2f;
            if (!Physics.Raycast(q, Vector3.down, out RaycastHit floor, 3f, level, QueryTriggerInteraction.Ignore) || Mathf.Abs(floor.point.y - centre.y) > .3f) return false;
        }
        return true;
    }

    private static void Teleport(Component player, Vector3 at)
    {
        var cc = player.GetComponent<CharacterController>();
        cc.enabled = false;
        player.transform.position = at + Vector3.up * .05f;
        cc.enabled = true;
        Physics.SyncTransforms();
    }

    private static void Aim(Emberdelve.Movement.PlayerLook look, Vector3 target)
    {
        Vector3 to = target + Vector3.up * 1.2f - look.AimOrigin;
        look.ApplyAimPose(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
    }

    /// <summary>Chase camera: behind and above the subject, kept in front of walls, eased.</summary>
    private void Follow(Transform subject, float distance, float orbitSpeed)
    {
        Vector3 centre = subject.position + Vector3.up * 1.2f;
        Vector3 back = -subject.forward;
        back = Quaternion.Euler(0f, 35f + Mathf.Sin(Time.time * orbitSpeed * Mathf.Deg2Rad) * 25f, 0f) * back;
        Place(centre, centre + back * distance + Vector3.up * .9f);
    }

    /// <summary>Side camera on the archer and the player, framing both.</summary>
    private void Side(Transform archer, Transform player)
    {
        Vector3 mid = (archer.position + player.position) * .5f + Vector3.up * 1.1f;
        Vector3 across = Vector3.Cross(Vector3.up, (player.position - archer.position).normalized);
        float span = Mathf.Max(3.5f, Flat(archer.position, player.position) * .6f + 1.5f);
        Place(mid, mid + across * span + Vector3.up * 1.6f);
    }

    private void Place(Vector3 centre, Vector3 wanted)
    {
        if (Physics.Linecast(centre, wanted, out RaycastHit wall, level, QueryTriggerInteraction.Ignore))
            wanted = wall.point + (centre - wall.point).normalized * .35f;
        camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-5f * Time.deltaTime));
        if (fill != null) fill.transform.position = camera + Vector3.up * .3f;
        Vector3 view = centre - camera;
        kit.Cameras.PlaceFreeCamera(camera, Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg,
            -Mathf.Atan2(view.y, new Vector2(view.x, view.z).magnitude) * Mathf.Rad2Deg);
    }

    private void Report(EnemyAgent archer, Component player)
    {
        var entity = player.GetComponent<Emberdelve.Core.ICombatEntity>();
        Note($"archer state {archer.Brain.State} winding {archer.IsWindingUp} target {(entity != null && archer.CurrentTargetCombatId == entity.CombatId ? "player" : archer.CurrentTargetCombatId.ToString())} " +
             $"d {Flat(archer.transform.position, player.transform.position):F1} m arrows {archer.ArrowsLoosed} reject '{archer.LastShotRejectReason}'" +
             (entity != null ? $" | y {archer.transform.position.y:F2}/{player.transform.position.y:F2} los {Emberdelve.Combat.HitScanner.HasLineOfSight(archer.transform.position + Vector3.up * 1.35f, entity.CombatCenter, level, .3f)} " +
              $"angle {Vector3.Angle(Vector3.ProjectOnPlane(archer.transform.forward, Vector3.up), Vector3.ProjectOnPlane(entity.CombatCenter - archer.transform.position, Vector3.up)):F0}" : ""));
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[RosterReview] " + entry);
    }

    private static void SetInput(object input, string name, object value) => input.GetType().GetProperty(name,
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(input, value);
}
