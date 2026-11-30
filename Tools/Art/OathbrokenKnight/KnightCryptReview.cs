// Mirror-only review: the Oathbroken Knight in the low-poly crypt demo, recorded in Play.
// Copy into DakaDaka_ci/Assets/Editor, open the mirror, then run KnightCryptReview.Run() by script eval.
// The knight wakes, advances and attacks a player kept at full health (test kit god mode); then the player
// closes in and strikes with the real input path, aiming at the head, the body and the legs in turn.
// Combat mode of the test kit draws the knight's committed attack arc and his damage zones.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.TestKit;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Flow;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class KnightCryptReview
{
    private const string Pending = "DakaDaka.KnightCryptReview";

    static KnightCryptReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("KnightCryptReview");
            root.AddComponent<KnightCryptReviewRunner>();
        };
    }

    private const string SpinKey = "DakaDaka.KnightCryptReview.Spin";
    public static bool SpinOnly => SessionState.GetBool(SpinKey, false);
    private const string FirstPersonKey = "DakaDaka.KnightCryptReview.FirstPerson";
    /// <summary>Record through the player's own game camera instead of the test kit's free camera.</summary>
    public static bool FirstPerson => SessionState.GetBool(FirstPersonKey, false);
    private const string AllMovesKey = "DakaDaka.KnightCryptReview.AllMoves";
    /// <summary>Every animation in turn: the other monsters off, attacks cycled Heavy, Attack, Spin twice,
    /// then the player fights him to show the hit reaction and death. Damage numbers only.</summary>
    public static bool AllMoves => SessionState.GetBool(AllMovesKey, false);

    /// <param name="spinOnly">Showcase: the other monsters are switched off, the knight only uses the High Spin attack
    /// (EnemyAttackChoice.Override, the gate seam) and the player only watches, kept at full health.</param>
    public static string Run(bool spinOnly = false, bool firstPerson = false, bool allMoves = false)
    {
        SessionState.SetBool(SpinKey, spinOnly);
        SessionState.SetBool(AllMovesKey, allMoves);
        SessionState.SetBool(FirstPersonKey, firstPerson);
        if (!Application.dataPath.Replace('\\', '/').EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Review runs only on DakaDaka_ci");
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene("Assets/DakaDakaCryptDemo/CryptDemo.unity");
        Application.runInBackground = true;
        var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        view.Show();
        EditorApplication.EnterPlaymode();
        return "entering Play";
    }
}

public sealed class KnightCryptReviewRunner : MonoBehaviour
{
    public static string Status = "starting";
    private static string Output => Path.GetFullPath(KnightCryptReview.AllMoves ? "Logs/acceptance/oathbroken-armor-fp"
        : KnightCryptReview.SpinOnly
        ? (KnightCryptReview.FirstPerson ? "Logs/acceptance/oathbroken-crypt-spin-fp" : "Logs/acceptance/oathbroken-crypt-spin")
        : "Logs/acceptance/oathbroken-crypt-demo");
    private static readonly int[] Cycle = { 2, 0, 1, 2, 0, 1 };
    private RecorderController recorder;
    private readonly List<string> log = new List<string>();
    private readonly HashSet<int> variants = new HashSet<int>();
    private readonly List<string> statesSeen = new List<string>();
    private Transform playerBody;
    private float sweepStart;
    private int knightHits, playerHits, shots;
    private string lastReject = "";
    private readonly Dictionary<string, int> locations = new Dictionary<string, int>();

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
                Debug.LogError("[KnightReview] FAIL " + ex);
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
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 60; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        var player = director.Player;
        playerBody = player.transform;
        EnemyAgent knight = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None).Single(e => e.name == "Knight_Nave");
        var authority = Object.FindFirstObjectByType<LocalCombatAuthority>();
        authority.HitResolved += report =>
        {
            if (report.AttackerId == knight.CombatId && report.TargetId == player.CombatId)
            {
                knightHits++;
                Note($"knight hit player: {report.Amount:F1} {report.Location}{(report.Blocked ? " blocked" : "")} variant {knight.AttackVariantIndex}, {Time.time - sweepStart:F2} s into the sweep");
            }
            else if (report.AttackerId == player.CombatId && report.TargetId == knight.CombatId)
            {
                playerHits++;
                string where = report.Location.ToString();
                locations[where] = locations.TryGetValue(where, out int n) ? n + 1 : 1;
                Note($"player hit knight: {report.Amount:F1} {where} x{report.LocationMultiplier:F2}{(report.Killed ? " KILLED" : "")}");
            }
        };

        for (int i = 0; i < 10; i++) yield return null;
        var kit = TestKit.Instance;
        if (kit == null) throw new InvalidOperationException("test kit missing");
        kit.SetCombat(true);
        bool allMoves = KnightCryptReview.AllMoves;
        kit.SetDamageNumbersOnly(KnightCryptReview.SpinOnly || allMoves);
        kit.ToggleGod();

        bool spinOnly = KnightCryptReview.SpinOnly;
        if (spinOnly || allMoves)
        {
            foreach (EnemyAgent other in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
                if (other != knight) { other.gameObject.SetActive(false); Note("switched off " + other.name); }
            if (spinOnly)
            {
                Pin(knight, 1);
                Note("attack choice pinned to variant 1 (High Spin); god mode on; damage numbers only, no lines");
            }
            else
            {
                Pin(knight, Cycle[0]);
                Note("attacks cycled " + string.Join(",", Cycle) + "; god mode on; damage numbers only, no lines");
            }
        }
        Vector3 home = knight.transform.position;
        var cc = player.GetComponent<CharacterController>();
        cc.enabled = false;
        player.transform.SetPositionAndRotation(home + new Vector3(0f, .05f, -4.6f), Quaternion.identity);
        cc.enabled = true;
        Physics.SyncTransforms();
        var look = player.GetComponent<Emberdelve.Movement.PlayerLook>();
        look.ApplyAimPose(0f, 0f);
        // Behind and to the right of the player, pulled in front of any wall between it and the fight.
        Vector3 fight = home + new Vector3(0f, 1.1f, -2.2f);
        Vector3 desired = home + (spinOnly ? new Vector3(3.6f, 1.9f, -3.4f) : new Vector3(2.2f, 2.3f, -6.4f));
        if (Physics.Linecast(fight, desired, out RaycastHit wall, ~0, QueryTriggerInteraction.Ignore))
            desired = wall.point + (fight - wall.point).normalized * .35f;
        Vector3 lookAt = fight - desired;
        kit.Cameras.PlaceFreeCamera(desired, Mathf.Atan2(lookAt.x, lookAt.z) * Mathf.Rad2Deg,
            -Mathf.Atan2(lookAt.y, new Vector2(lookAt.x, lookAt.z).magnitude) * Mathf.Rad2Deg);
        Note("camera at " + desired.ToString("F2"));
        if (KnightCryptReview.FirstPerson) { kit.SetView(TestKitView.FirstPerson); Note("first-person game camera"); }
        player.Input.SetGameplayInputEnabled(true);
        for (int i = 0; i < 5; i++) yield return null;

        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Knight in the crypt"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, "knight-crypt-play").Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");
        Note("recording; knight at " + home.ToString("F2") + ", player 4.6 m in front");

        // Phase 1: the knight wakes, advances and attacks. The player only watches him.
        float start = Time.time;
        bool wasSwinging = false;
        string lastState = null;
        var visual = knight.GetComponentInChildren<OathbrokenKnightVisual>();
        int spins = 0, sweeps = 0;
        Vector3 camera = desired;
        float orbit = -60f;
        while (spinOnly ? spins < 4 && Time.time - start < 45f
               : allMoves ? sweeps < Cycle.Length && Time.time - start < 70f
               : Time.time - start < 26f || (variants.Count < 3 && Time.time - start < 50f))
        {
            Aim(look, player.transform.position, knight, 1.45f);
            if (spinOnly && !KnightCryptReview.FirstPerson) Orbit(kit, ref camera, ref orbit, knight.transform.position);
            bool before = wasSwinging;
            Track(knight, authority, visual, ref wasSwinging, ref lastState);
            if (!before && wasSwinging) spins++;
            if (allMoves && before && !wasSwinging && ++sweeps < Cycle.Length)
            {
                Pin(knight, Cycle[sweeps]);
                if (sweeps == Cycle.Length - 1)
                {
                    // The last spin is pinned with the player standing right in front of the knight: too near for
                    // the spin, he makes another attack instead of stepping back.
                    Vector3 ahead = knight.transform.position + knight.transform.forward * 1.4f;
                    cc.enabled = false;
                    player.transform.position = new Vector3(ahead.x, player.transform.position.y, ahead.z);
                    cc.enabled = true;
                    Physics.SyncTransforms();
                    Note("player placed 1.40 m in front of the knight before the last spin");
                }
            }
            yield return null;
        }
        if (allMoves)
        {
            EnemyAttackChoice.Override = -1;
            for (float until = Time.time + 2f; Time.time < until;)
            {
                Aim(look, player.transform.position, knight, 1.45f);
                Track(knight, authority, visual, ref wasSwinging, ref lastState);
                yield return null;
            }
        }
        if (spinOnly)
        {
            for (float until = Time.time + 2.5f; Time.time < until;)
            {
                if (!KnightCryptReview.FirstPerson) Orbit(kit, ref camera, ref orbit, knight.transform.position);
                Aim(look, player.transform.position, knight, 1.45f);
                Track(knight, authority, visual, ref wasSwinging, ref lastState);
                yield return null;
            }
            EnemyAttackChoice.Override = -1;
            kit.SetDamageNumbersOnly(false);
            recorder.StopRecording(); recorder = null;
            Note($"spins {spins}; knight hits on player {knightHits}");
            File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
            EditorApplication.isPlaying = false;
            yield break;
        }

        // Phase 2: the player closes in and strikes at the head, the body and the legs.
        Note("player attacks");
        float[] heights = { 1.72f, 1.25f, .6f, 1.72f, 1.25f, .6f, 1.25f, 1.72f };
        for (int swing = 0; swing < heights.Length && !knight.IsDead; swing++)
        {
            for (int frame = 0; frame < 48 && !knight.IsDead; frame++)
            {
                float distance = Vector3.ProjectOnPlane(knight.transform.position - player.transform.position, Vector3.up).magnitude;
                SetInput(player.Input, "MoveOverride", distance > 1.75f ? new Vector2(0f, 1f) : distance < 1.2f ? new Vector2(0f, -1f) : Vector2.zero);
                Aim(look, player.transform.position, knight, heights[swing]);
                SetInput(player.Input, "PrimaryPressedOverride", frame == 6);
                SetInput(player.Input, "PrimaryHeldOverride", frame >= 6 && frame < 20);
                SetInput(player.Input, "PrimaryReleasedOverride", frame == 20);
                Track(knight, authority, visual, ref wasSwinging, ref lastState);
                yield return null;
            }
        }
        foreach (string name in new[] { "MoveOverride", "PrimaryPressedOverride", "PrimaryHeldOverride", "PrimaryReleasedOverride" })
            SetInput(player.Input, name, null);
        for (float until = Time.time + 2.5f; Time.time < until;) { Track(knight, authority, visual, ref wasSwinging, ref lastState); yield return null; }
        recorder.StopRecording(); recorder = null;

        Note($"variants seen: {string.Join(",", variants.OrderBy(v => v))}; knight hits on player {knightHits}; player hits on knight {playerHits}");
        Note("knight hit locations: " + string.Join(", ", locations.Select(kv => kv.Key + " " + kv.Value)));
        Note($"knight health {knight.GetComponent<HealthComponent>()?.CurrentHealth:F0}, dead {knight.IsDead}");
        Note("states seen: " + string.Join(",", statesSeen.Distinct()));
        EnemyAttackChoice.Override = -1;
        kit.SetDamageNumbersOnly(false);
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        EditorApplication.isPlaying = false;
    }

    private void Track(EnemyAgent knight, LocalCombatAuthority authority, OathbrokenKnightVisual visual, ref bool wasSwinging, ref string lastState)
    {
        string state = visual != null ? visual.PresentedState : "?";
        if (state != lastState) { Note("knight state " + state); lastState = state; statesSeen.Add(state); }
        if (!string.IsNullOrEmpty(authority.LastAttackRejectReason) && authority.LastAttackRejectReason != lastReject)
        {
            lastReject = authority.LastAttackRejectReason;
            Note("authority refused an attack: " + lastReject);
        }
        bool swinging = authority.IsSwingInProgress(knight.CombatId);
        if (swinging && !wasSwinging)
        {
            variants.Add(knight.AttackVariantIndex);
            sweepStart = Time.time;
            float apart = playerBody != null ? Vector3.ProjectOnPlane(playerBody.position - knight.transform.position, Vector3.up).magnitude : -1f;
            Note($"knight sweep starts, variant {knight.AttackVariantIndex} {OathbrokenKnightVisual.AttackState(knight.AttackVariantIndex)}, player {apart:F2} m away");
        }
        if (swinging && shots < 12 && Time.frameCount % 6 == 0)
            ScreenCapture.CaptureScreenshot(Path.Combine(Output, $"play-{++shots:00}-{OathbrokenKnightVisual.AttackState(knight.AttackVariantIndex)}.png"));
        wasSwinging = swinging;
    }

    /// <summary>A walk round the knight: the camera circles him at 3.8 m and 1.8 m high, one turn in 14 s, looking
    /// at his chest; pulled in front of any wall and eased so a pull does not jump.</summary>
    private static void Orbit(TestKit kit, ref Vector3 camera, ref float angle, Vector3 knight)
    {
        angle += 360f / 14f * Time.deltaTime;
        Vector3 centre = knight + Vector3.up * 1.15f;
        float radians = angle * Mathf.Deg2Rad;
        Vector3 wanted = knight + new Vector3(Mathf.Sin(radians) * 3.8f, 1.8f, Mathf.Cos(radians) * 3.8f);
        // Only the level stops the camera (bodies would pull it into the fight); where a wall is nearer than
        // 1.8 m the camera rises instead of closing in.
        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        if (Physics.Linecast(centre, wanted, out RaycastHit wall, level, QueryTriggerInteraction.Ignore))
        {
            Vector3 flat = Vector3.ProjectOnPlane(wall.point - centre, Vector3.up);
            float reach = Mathf.Max(1.8f, flat.magnitude - .3f);
            wanted = centre + flat.normalized * reach + Vector3.up * (.65f + Mathf.Max(0f, 3.8f - reach) * .45f);
        }
        camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-6f * Time.deltaTime));
        Vector3 look = centre - camera;
        kit.Cameras.PlaceFreeCamera(camera, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg,
            -Mathf.Atan2(look.y, new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg);
    }

    private static void Pin(EnemyAgent knight, int variant)
    {
        EnemyAttackChoice.Override = variant;
        typeof(EnemyAgent).GetField("_pendingVariant", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(knight, variant);
    }

    private static void Aim(Emberdelve.Movement.PlayerLook look, Vector3 from, EnemyAgent knight, float height)
    {
        Vector3 eye = look.AimOrigin;
        Vector3 to = knight.transform.position + Vector3.up * height - eye;
        float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
        look.ApplyAimPose(yaw, pitch);
    }

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[KnightReview] " + entry);
    }

    private static void SetInput(object input, string name, object value) => input.GetType().GetProperty(name,
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(input, value);
}
