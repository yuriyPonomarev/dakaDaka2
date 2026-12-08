// Mirror-only review: the skeleton axeman in the low-poly crypt mini-map, recorded in Play.
// Copy into <review mirror>/Assets/Editor and launch that mirror with
//   Unity.exe -projectPath <mirror> -executeMethod AxemanPlayReview.Launch
// (EMBER_RAID_AI=on; the test kit stays on for its camera and god mode, its hint and toast are cleared). The Editor exits by itself when the review ends (exit code 1 on a failure).
// The axeman comes from the mini-map's own posts (MiniMapAssembler). The player is kept at full health (test kit god mode)
// and placed 5 m in front of it: it walks in and attacks until every one of its three attacks (cleave, sweep, rising sweep)
// has been seen; then it takes a light hit (flinch) and a lethal one (death). Video and log go to the primary checkout's
// Logs/acceptance/skeleton-axeman-play.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.TestKit;
using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Flow;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class AxemanPlayReview
{
    private const string Pending = "DakaDaka.AxemanPlayReview";
    public const string Finished = "DakaDaka.AxemanPlayReview.Finished";
    public const string Failed = "DakaDaka.AxemanPlayReview.Failed";
    private const string Exiting = "DakaDaka.AxemanPlayReview.Exiting";
    public const string Scene = "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";

    static AxemanPlayReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("AxemanPlayReview").AddComponent<AxemanPlayReviewRunner>();
        };
        EditorApplication.update += () =>
        {
            if (!SessionState.GetBool(Exiting, false) || !SessionState.GetBool(Finished, false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(Exiting, false);
            EditorApplication.Exit(SessionState.GetBool(Failed, false) ? 1 : 0);
        };
    }

    /// <summary>Entry for -executeMethod: runs the review and exits the Editor when it ends.</summary>
    public static void Launch()
    {
        SessionState.SetBool(Exiting, true);
        Run();
    }

    public static string Run()
    {
        if (Application.dataPath.Replace('\\', '/').IndexOf("/DakaDaka_clean_handoff/", StringComparison.OrdinalIgnoreCase) >= 0)
            throw new InvalidOperationException("Review runs only on a test mirror, never in the development checkout");
        SessionState.SetBool(Pending, true);
        SessionState.SetBool(Finished, false);
        SessionState.SetBool(Failed, false);
        EditorSceneManager.OpenScene(Scene);
        Application.runInBackground = true;
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true)).Show();
        EditorApplication.EnterPlaymode();
        return "entering Play";
    }
}

public sealed class AxemanPlayReviewRunner : MonoBehaviour
{
    private const string Output = "C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff/Logs/acceptance/skeleton-axeman-play";
    private static readonly string[] AttackNames = { "cleave", "sweep", "rising sweep" };
    private readonly List<string> log = new List<string>();
    private RecorderController recorder;
    private TestKit kit;
    private Vector3 camera;
    private int level;
    private Light fill;
    private Camera shot;
    // the player's body is drawn from outside: its head stays drawn, and its pose is traced each frame (trace.csv)
    private Component tracked;
    private readonly List<string> trace = new List<string> { "t,yaw,pitch,headX,headY,headZ" };
    // AXEMAN_AIM=eye aims from the camera (the posed head, as before); otherwise from a fixed point above the player's root
    private static readonly bool EyeAim = Environment.GetEnvironmentVariable("AXEMAN_AIM") == "eye";
    private static readonly string Tag = Environment.GetEnvironmentVariable("AXEMAN_TAG") ?? "";

    private IEnumerator Start()
    {
        IEnumerator review = Review();
        bool failed = false;
        while (true)
        {
            bool more;
            try { more = review.MoveNext(); }
            catch (Exception ex)
            {
                recorder?.StopRecording();
                failed = true;
                Note("FAIL " + ex);
                break;
            }
            if (!more) break;
            yield return review.Current;
        }
        Directory.CreateDirectory(Output);
        File.WriteAllLines(Path.Combine(Output, "play-log" + Tag + ".txt"), log);
        File.WriteAllLines(Path.Combine(Output, "trace" + Tag + ".csv"), trace);
        SessionState.SetBool(AxemanPlayReview.Failed, failed);
        SessionState.SetBool(AxemanPlayReview.Finished, true);
        EditorApplication.isPlaying = false;
    }

    private IEnumerator Review()
    {
        Directory.CreateDirectory(Output);
        level = LayerMask.GetMask(GameConfig.LevelLayerName);
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var bot in Object.FindObjectsByType<RoyaleBotController>(FindObjectsSortMode.None))
        { bot.gameObject.SetActive(false); Note("rival bot switched off: " + bot.name); }
        var agents = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
        var axemen = agents.Where(e => e.Data != null && e.Data.enemyId == Emberdelve.Data.EnemyData.SkeletonAxemanId).ToArray();
        Note($"monsters {agents.Length}; skeleton axemen {axemen.Length} ({string.Join(", ", axemen.Select(a => a.name))})");
        foreach (var e in axemen)
            Note($"  {e.name}: visual {VisualAnimator(e)?.runtimeAnimatorController?.name}, hp {e.Health?.CurrentHealth}, weapon {e.Data.attackWeapon?.weaponId}");
        EnemyAgent axeman = axemen.OrderByDescending(e => { OpenPointNear(e.transform.position, 5f, e.transform.forward, 0f, out bool ok); return ok ? 1 : 0; })
            .ThenByDescending(e => Openness(e.transform.position)).FirstOrDefault();
        if (axeman == null) throw new InvalidOperationException("no skeleton axeman in the raid");
        // the other monsters stay out of the shot
        foreach (var other in agents) if (other != axeman) other.gameObject.SetActive(false);
        Animator animator = VisualAnimator(axeman);
        if (animator == null) throw new InvalidOperationException("the axeman has no visual animator");

        var player = director.Player;
        var entity = player.GetComponent<ICombatEntity>();
        var look = player.GetComponent<Emberdelve.Movement.PlayerLook>();
        tracked = player;
        Note($"aim from {(EyeAim ? "the camera (eye)" : "a fixed point 1.6 m above the root")}");
        kit = TestKit.Instance;
        if (kit == null) throw new InvalidOperationException("test kit missing");
        kit.ToggleGod();
        for (int i = 0; i < 10; i++) yield return null;
        // the kit's start hint and toast stay out of the video (its god mode is needed)
        foreach (string field in new[] { "hintUntil", "toastUntil" })
            typeof(TestKit).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(kit, 0f);
        fill =new GameObject("ReviewFill").AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 14f; fill.intensity = 7f; fill.color = new Color(1f, .86f, .7f); fill.shadows = LightShadows.None;

        // camera's settings, drawn over it
        // camera's settings, drawn over it and recorded directly as the tagged main camera
        Camera game = Camera.main;
        if (game == null) throw new InvalidOperationException("no game camera");
        shot = new GameObject("AxemanReviewCamera").AddComponent<Camera>();
        shot.CopyFrom(game);
        // CopyFrom also copies an explicit view/projection matrix of the game camera; kept, it renders from that fixed place
        shot.ResetWorldToCameraMatrix();
        shot.ResetProjectionMatrix();
        shot.cullingMask = game.cullingMask != 0 ? game.cullingMask : ~0;
        shot.depth = game.depth + 50f;
        shot.fieldOfView = 55f;
        var fromData = game.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        var toData = shot.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (fromData != null) { toData.renderPostProcessing = fromData.renderPostProcessing; toData.antialiasing = fromData.antialiasing; toData.renderShadows = fromData.renderShadows; }
        // recorded through its own render texture, untagged (the review camera is the only one drawn into it)
        shot.tag = "Untagged";
        shot.targetTexture = new RenderTexture(1280, 720, 24) { name = "AxemanReview" };
        camera = axeman.transform.position + new Vector3(3f, 2f, -4f);
        Place(axeman.transform.position + Vector3.up, camera);
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Skeleton axeman in the raid"; movie.Enabled = true;
        movie.ImageInputSettings = new RenderTextureInputSettings { RenderTexture = shot.targetTexture, OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, "skeleton-axeman-play" + Tag).Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");

        // 1) The player appears 5 m in front of the axeman: it wakes, walks in and attacks.
        Vector3 near = OpenPointNear(axeman.transform.position, 5f, axeman.transform.forward, 0f, out bool roomy);
        Teleport(player, near);
        Note($"phase 1: player {Flat(near, axeman.transform.position):F1} m from {axeman.name} (clear line {roomy}, openness {Openness(axeman.transform.position):F1} m)");
        var playerHealth = player.GetComponent<Emberdelve.Combat.HealthComponent>();
        var seen = new int[3];
        var hits = new int[3];
        System.Action<DamageInfo> onHit = damage =>
        {
            if (damage.SourceCombatId != axeman.CombatId) return;
            int kind = Mathf.Clamp(axeman.AttackVariantIndex, 0, 2);
            hits[kind]++;
            Note($"  the player took {damage.Amount:F1} from the {AttackNames[kind]} ({Flat(axeman.transform.position, player.transform.position):F2} m apart, travel {axeman.AttackTravelled:F2})");
        };
        if (playerHealth != null) playerHealth.Damaged += onHit;
        int swings0 = axeman.SwingsBegun, lastSwings = swings0;
        string lastState = "", lastClip = "";
        float nextNote = 0f, idleFor = 0f;
        bool stepBack = false;
        // the three attacks start from different distance bands (cleave 2.0..3.4 m, sweep 1.8..3.2, rising sweep 1.2..2.6), so the
        // player steps back to a different distance each time
        float[] backTo = { 2.9f, 2.2f, 3.5f, 2.6f };
        int backs = 0;
        for (float until = Time.time + 60f; Time.time < until && (seen.Any(s => s < 1) || axeman.SwingsBegun - swings0 < 4) && axeman.SwingsBegun - swings0 < 10;)
        {
            if (axeman.SwingsBegun > lastSwings)
            {
                lastSwings = axeman.SwingsBegun;
                int kind = Mathf.Clamp(axeman.AttackVariantIndex, 0, 2);
                seen[kind]++;
                Note($"swing {axeman.SwingsBegun - swings0}: {AttackNames[kind]} (variant {axeman.AttackVariantIndex}), {Flat(axeman.transform.position, player.transform.position):F2} m apart");
                stepBack = true;
            }
            bool idle = !axeman.IsWindingUp && !axeman.IsSwinging && axeman.AttackPresentation.Phase == 0;
            bool ready = idle && ClipName(animator) == "Idle" && !animator.IsInTransition(0);
            idleFor = ready ? idleFor + Time.deltaTime : 0f;
            if (idle && !ready && stepBack && Time.time >= nextNote - .45f) Note($"  way back: {ClipName(animator)} at {animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F2}");
            // after an attack (once the body has played its way back to ready) the player steps back a little, so the walk-in and the
            // wind-up show again
            if (stepBack && idleFor > .4f)
            {
                stepBack = false;
                Vector3 back = player.transform.position - axeman.transform.position; back.y = 0f;
                float to = backTo[backs++ % backTo.Length];
                Teleport(player, OpenPointNear(axeman.transform.position, to, back.sqrMagnitude > .01f ? back.normalized : axeman.transform.forward, 0f, out _));
                Note($"player stepped back to {to:F1} m");
            }
            string state = $"variant {axeman.AttackVariantIndex} phase {axeman.AttackPresentation.Phase} winding {axeman.IsWindingUp} swinging {axeman.IsSwinging}";
            if (state != lastState) { Note($"  axeman {state}, travel {axeman.AttackTravelled:F2}, {Flat(axeman.transform.position, player.transform.position):F2} m apart"); lastState = state; }
            string clip = ClipName(animator);
            if (clip != lastClip) { Note($"  animator plays {clip}"); lastClip = clip; }
            Aim(look, player.transform, axeman.transform.position);
            Side(axeman.transform, player.transform);
            if (Time.time >= nextNote) { nextNote = Time.time + .5f; Report(axeman, player, entity); }
            yield return null;
        }
        for (float until = Time.time + 1.5f; Time.time < until;) { Side(axeman.transform, player.transform); yield return null; }
        if (playerHealth != null) playerHealth.Damaged -= onHit;
        Note($"attacks seen: {AttackNames[0]} {seen[0]} ({hits[0]} hits), {AttackNames[1]} {seen[1]} ({hits[1]} hits), {AttackNames[2]} {seen[2]} ({hits[2]} hits); swings {axeman.SwingsBegun - swings0}");
        if (seen.Any(s => s < 1)) Note("WARNING: not every attack was seen");

        // 2) A light hit from the player: the flinch.
        Hit(axeman, entity, 8f);
        for (float until = Time.time + 1.6f; Time.time < until;)
        {
            string clip = ClipName(animator);
            if (clip != lastClip) { Note($"  animator plays {clip}"); lastClip = clip; }
            Side(axeman.transform, player.transform); yield return null;
        }
        Note($"after the light hit: hp {axeman.Health?.CurrentHealth}");

        // 3) A lethal hit: the death, followed round.
        Hit(axeman, entity, (axeman.Health != null ? axeman.Health.CurrentHealth : 0f) + 50f);
        for (float until = Time.time + 4.5f; Time.time < until;)
        {
            string clip = ClipName(animator);
            if (clip != lastClip) { Note($"  animator plays {clip}"); lastClip = clip; }
            Follow(axeman.transform, 3.4f, 15f); yield return null;
        }
        Note($"axeman dead {axeman.IsDead}");

        recorder.StopRecording(); recorder = null;
    }

    private static Animator VisualAnimator(EnemyAgent e) => e.transform.Find("Visual")?.GetComponentInChildren<Animator>() ?? e.GetComponentInChildren<Animator>();

    private static string ClipName(Animator animator)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return "none";
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        return clips.Length > 0 ? clips[0].clip.name : "none";
    }

    private void Hit(EnemyAgent enemy, ICombatEntity player, float amount)
    {
        if (enemy.Health == null) { Note(enemy.name + " has no health"); return; }
        Vector3 at = enemy.transform.position + Vector3.up;
        enemy.Health.ApplyDamage(new DamageInfo(amount, at, enemy.transform.forward * -1f, at + enemy.transform.forward * 2f,
            player != null ? player.CombatId : 0, EntityKind.LocalPlayer, DamageType.Physical, false, false, 0f));
    }

    // ---------------------------------------------------------------- staging helpers (from CryptCastersPlayReview)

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

    private static void Aim(Emberdelve.Movement.PlayerLook look, Transform body, Vector3 target)
    {
        Vector3 from = EyeAim ? look.AimOrigin : body.position + Vector3.up * 1.6f;
        Vector3 to = target + Vector3.up * 1.2f - from;
        look.ApplyAimPose(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
    }

    private void Follow(Transform subject, float distance, float orbitSpeed)
    {
        Vector3 centre = subject.position + Vector3.up * .9f;
        Vector3 back = -subject.forward;
        back = Quaternion.Euler(0f, 35f + Mathf.Sin(Time.time * orbitSpeed * Mathf.Deg2Rad) * 25f, 0f) * back;
        Place(centre, centre + back * distance + Vector3.up * .9f);
    }

    private void Side(Transform enemy, Transform player)
    {
        Vector3 mid = (enemy.position + player.position) * .5f + Vector3.up * 1.1f;
        Vector3 across = Vector3.Cross(Vector3.up, (player.position - enemy.position).normalized);
        float span = Mathf.Max(3.8f, Flat(enemy.position, player.position) * .6f + 1.8f);
        if (Physics.Raycast(mid, across, span, level, QueryTriggerInteraction.Ignore) && !Physics.Raycast(mid, -across, span, level, QueryTriggerInteraction.Ignore))
            across = -across;
        Place(mid, mid + across * span + Vector3.up * 1.2f);
    }

    private float Openness(Vector3 at)
    {
        float sum = 0f;
        for (int i = 0; i < 12; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, 30f * i, 0f) * Vector3.forward;
            sum += Physics.Raycast(at + Vector3.up * 1.5f, dir, out RaycastHit hit, 12f, level, QueryTriggerInteraction.Ignore) ? hit.distance : 12f;
        }
        return sum / 12f;
    }

    private void Place(Vector3 centre, Vector3 wanted)
    {
        if (Physics.Linecast(centre, wanted, out RaycastHit wall, level, QueryTriggerInteraction.Ignore))
            wanted = wall.point + (centre - wall.point).normalized * .35f;
        float dt = Time.deltaTime;
        if (dt > 0f) camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-5f * dt));
        if (fill != null) fill.transform.position = camera + Vector3.up * .3f;
        Vector3 view = centre - camera;
        shot.transform.SetPositionAndRotation(camera, Quaternion.LookRotation(view.sqrMagnitude > 1e-6f ? view : Vector3.forward));
    }

    private void Report(EnemyAgent enemy, Component player, ICombatEntity entity)
    {
        Note($"{enemy.name} state {enemy.Brain.State} winding {enemy.IsWindingUp} target {(entity != null && enemy.CurrentTargetCombatId == entity.CombatId ? "player" : enemy.CurrentTargetCombatId.ToString())} " +
             $"d {Flat(enemy.transform.position, player.transform.position):F2} m swings {enemy.SwingsBegun} variant {enemy.AttackVariantIndex} travel {enemy.AttackTravelled:F2}; " +
             $"camera at {shot.transform.position}, enemy at {enemy.transform.position}; " +
             VisualReport(enemy));
    }

    private static string VisualReport(EnemyAgent enemy)
    {
        Transform hips = enemy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hips" || t.name == "pelvis" || t.name == "Pelvis");
        var skins = enemy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Animator a = VisualAnimator(enemy);
        string skin = string.Join(" | ", skins.Select(s => $"{s.name} on {s.enabled && s.gameObject.activeInHierarchy} visible {s.isVisible} bounds {s.bounds.center} size {s.bounds.size}"));
        return $"hips {(hips != null ? hips.position.ToString() : "none")}, animator at {a?.transform.position} root motion {a?.applyRootMotion}; {skin}";
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private void LateUpdate()
    {
        if (tracked == null) return;
        var view = tracked.GetComponent<Emberdelve.Player.BodyFirstPersonView>();
        if (view != null) view.KeepHead = true;
        var look = tracked.GetComponent<Emberdelve.Movement.PlayerLook>();
        Vector3 h = view != null && view.Head != null ? view.Head.position : Vector3.zero;
        trace.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F4},{1:F3},{2:F3},{3:F4},{4:F4},{5:F4}", Time.time, tracked.transform.eulerAngles.y, look != null ? look.Pitch : 0f, h.x, h.y, h.z));
    }

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[AxemanPlayReview] " + entry);
    }
}
