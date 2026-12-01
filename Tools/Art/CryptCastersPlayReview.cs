// Mirror-only review: the Ember Keeper (skeleton mage) and the Temple Widow (dagger skeleton) in the low-poly crypt
// mini-map, recorded in Play. Copy into <test mirror>/Assets/Editor, open that mirror, then run CryptCastersPlayReview.Run()
// by script eval and poll CryptCastersPlayReviewRunner.Status until it reads DONE or FAIL.
// The monsters come from the mini-map's own posts (MiniMapAssembler: the keeper on the 2nd post of rooms 1, 5, 9, the widow
// on the 1st post of rooms 3, 7). The player is kept at full health (test kit god mode) and placed by the review:
// 1) the keeper throws fireballs at the player from range (arc, burst, splash); 2) the widow sprints in and strikes;
// 3) both are killed so their deaths and cloth on the floor show. Video and log go to the primary checkout's
// Logs/acceptance/crypt-casters-play.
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
public static class CryptCastersPlayReview
{
    private const string Pending = "DakaDaka.CryptCastersPlayReview";
    public const string Scene = "Assets/DakaDakaCryptDemo/CryptMiniMap.unity";

    static CryptCastersPlayReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("CryptCastersPlayReview").AddComponent<CryptCastersPlayReviewRunner>();
        };
    }

    public static string Run()
    {
        if (Application.dataPath.Replace('\\', '/').IndexOf("/DakaDaka_clean_handoff/", StringComparison.OrdinalIgnoreCase) >= 0)
            throw new InvalidOperationException("Review runs only on a test mirror, never in the development checkout");
        SessionState.SetBool(Pending, true);
        CryptCastersPlayReviewRunner.Status = "starting";
        EditorSceneManager.OpenScene(Scene);
        Application.runInBackground = true;
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true)).Show();
        EditorApplication.EnterPlaymode();
        return "entering Play";
    }
}

public sealed class CryptCastersPlayReviewRunner : MonoBehaviour
{
    public static string Status = "idle";
    private const string Output = "C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff/Logs/acceptance/crypt-casters-play";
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
        var agents = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
        foreach (var bot in Object.FindObjectsByType<RoyaleBotController>(FindObjectsSortMode.None))
        { bot.gameObject.SetActive(false); Note("rival bot switched off: " + bot.name); }
        var keepers = agents.Where(e => e.Data != null && e.Data.enemyId == Emberdelve.Data.EnemyData.EmberKeeperId).ToArray();
        var widows = agents.Where(e => e.Data != null && e.Data.enemyId == Emberdelve.Data.EnemyData.TempleWidowId).ToArray();
        Note($"monsters {agents.Length}; ember keepers {keepers.Length} ({string.Join(", ", keepers.Select(k => k.name))}); temple widows {widows.Length} ({string.Join(", ", widows.Select(w => w.name))})");
        foreach (var e in keepers.Concat(widows))
            Note($"  {e.name}: visual {e.transform.Find("Visual")?.GetComponentInChildren<Animator>()?.runtimeAnimatorController?.name}, cloth {e.GetComponentsInChildren<MobClothSimulation>(true).Length}, hp {e.Health?.CurrentHealth}");
        // the keeper filmed is the one in the most open room, so a side camera has room to frame the whole arc
        EnemyAgent keeper = keepers.OrderByDescending(e => { OpenPointNear(e.transform.position, 8f, e.transform.forward, 0f, out bool ok); return ok ? 1 : 0; })
            .ThenByDescending(e => Openness(e.transform.position)).FirstOrDefault();
        EnemyAgent widow = widows.OrderByDescending(e => { OpenPointNear(e.transform.position, 9f, e.transform.forward, 0f, out bool ok); return ok ? 1 : 0; })
            .ThenByDescending(e => Openness(e.transform.position)).FirstOrDefault();
        if (keeper == null || widow == null) throw new InvalidOperationException("no ember keeper or temple widow in the raid");
        var player = director.Player;
        var entity = player.GetComponent<ICombatEntity>();
        var look = player.GetComponent<Emberdelve.Movement.PlayerLook>();
        kit = TestKit.Instance;
        if (kit == null) throw new InvalidOperationException("test kit missing");
        kit.ToggleGod();
        for (int i = 0; i < 10; i++) yield return null;
        fill = new GameObject("ReviewFill").AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 14f; fill.intensity = 7f; fill.color = new Color(1f, .86f, .7f); fill.shadows = LightShadows.None;
        var authority = Object.FindFirstObjectByType<Emberdelve.Combat.LocalCombatAuthority>();

        camera = keeper.transform.position + new Vector3(3f, 2f, -4f);
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Crypt casters in the raid"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, "crypt-casters-play").Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");

        // 1) The keeper: the player stands 9 m away in clear sight and moves a little from side to side.
        Vector3 range = OpenPointNear(keeper.transform.position, 8f, keeper.transform.forward, 0f, out bool roomy);   // inside its 9 m hearing: it wakes from any side
        Teleport(player, range);
        Note($"phase 1: player {Flat(range, keeper.transform.position):F1} m from {keeper.name} (clear line {roomy})");
        int balls0 = keeper.ArrowsLoosed;
        float nextNote = 0f;
        int splashes = 0;
        int seen = balls0, overhand = 0, underhand = 0;
        for (float until = Time.time + 40f; Time.time < until && (overhand < 1 || underhand < 1) && keeper.ArrowsLoosed < balls0 + 7;)
        {
            if (keeper.ArrowsLoosed > seen)
            {
                seen = keeper.ArrowsLoosed;
                if (keeper.CastVariant == 1) underhand++; else overhand++;
                Note($"throw {seen - balls0}: {(keeper.CastVariant == 1 ? "underhand" : "overhand")}");
            }
            Aim(look, keeper.transform.position);
            Side(keeper.transform, player.transform, 2.8f);
            if (authority != null && authority.LastSplashTargets > 0) splashes = Mathf.Max(splashes, authority.LastSplashTargets);
            if (Time.time >= nextNote) { nextNote = Time.time + .25f; Report(keeper, player, entity); }
            yield return null;
        }
        for (float until = Time.time + 2.5f; Time.time < until;) { Side(keeper.transform, player.transform, 2.8f); yield return null; }
        Note($"fireballs thrown {keeper.ArrowsLoosed - balls0} ({overhand} overhand, {underhand} underhand), last reject '{keeper.LastShotRejectReason}', splash bodies seen {splashes}");

        // The keeper dies (a lethal hit from the player), so its death, the brazier going out and the robe on the floor show.
        Kill(keeper, entity);
        for (float until = Time.time + 4f; Time.time < until;) { Follow(keeper.transform, 3.4f, 15f); yield return null; }
        Note($"keeper dead {keeper.IsDead}");

        // 2) The widow: the player appears 9 m away; she sprints in and strikes.
        Vector3 near = OpenPointNear(widow.transform.position, 9f, widow.transform.forward, 0f, out roomy);
        Teleport(player, near);
        Note($"phase 2: player {Flat(near, widow.transform.position):F1} m from {widow.name} (clear line {roomy}, heights {widow.transform.position.y:F2} / {player.transform.position.y:F2}, openness {Openness(widow.transform.position):F1} m)");
        int swings0 = widow.SwingsBegun, leaps = 0, lastSwings = widow.SwingsBegun;
        float carried = 0f;
        int carriedVariant = -1, leapsOnly = 0, spins = 0, spinHits = 0, leapHits = 0;
        string lastState = "";
        Vector3 travelFrom = widow.transform.position;
        bool stepBack = false, shotLocked = false;
        Vector3 shotCentre = Vector3.zero, shotEye = Vector3.zero, traceFrom = Vector3.zero, traceDir = Vector3.forward;
        Transform hipsBone = null;
        Light shotLight = null;
        var trace = new List<string>();
        float idleFor = 0f;
        // blows that reach the player while the widow is carried by an attack (her spinning blades, the leap's stab)
        var playerHealth = player.GetComponent<Emberdelve.Combat.HealthComponent>();
        System.Action<DamageInfo> onHit = damage =>
        {
            if (damage.SourceCombatId != widow.CombatId) return;
            int kind = widow.AttackVariantIndex;
            var phase = widow.AttackPresentation;
            string name = kind == 2 ? "spinning leap" : kind == 1 ? "leap" : "hook";
            bool carriedBlow = kind != 0 && phase.Phase == 2;
            if (carriedBlow && kind == 2) spinHits++; else if (carriedBlow) leapHits++;
            Note($"  the player took {damage.Amount:F0} from the {name} (phase {phase.Phase}, {widow.AttackTravelled:F2} m carried, {Flat(widow.transform.position, player.transform.position):F1} m apart)");
        };
        if (playerHealth != null) playerHealth.Damaged += onHit;
        for (float until = Time.time + 40f; Time.time < until && (leapsOnly < 1 || spins < 1 || leaps < 3) && leaps < 6;)
        {
            // once she is free again after a carried attack (and its chained hook), the player steps back, so she can close the gap again
            bool idle = !widow.IsWindingUp && !widow.IsSwinging && widow.AttackPresentation.Phase == 0;
            idleFor = idle ? idleFor + Time.deltaTime : 0f;
            if (widow.SwingsBegun > lastSwings && idle) { lastSwings = widow.SwingsBegun; stepBack = true; }
            if (stepBack && idleFor > .3f)
            {
                stepBack = false;
                Vector3 back = player.transform.position - widow.transform.position; back.y = 0f;
                Teleport(player, OpenPointNear(widow.transform.position, 8.5f, back.sqrMagnitude > .01f ? back.normalized : widow.transform.forward, 0f, out _));
                Note("player stepped back to 8.5 m");
                shotLocked = false;
                if (shotLight != null) shotLight.enabled = false;
            }
            {
                string state = $"variant {widow.AttackVariantIndex} phase {widow.AttackPresentation.Phase} swinging {widow.IsSwinging}";
                if (state != lastState) { Note($"  widow {state}, travel {widow.AttackTravelled:F2}, {Flat(widow.transform.position, player.transform.position):F1} m apart"); lastState = state; }
            }
            if (widow.AttackTravelled > 0f && carried <= 0f) travelFrom = widow.transform.position;
            if (widow.AttackTravelled > carried) { carried = widow.AttackTravelled; carriedVariant = widow.AttackVariantIndex; }
            else if (carried > 0f && widow.AttackTravelled <= 0f)
            {
                leaps++;
                if (carriedVariant == 2) spins++; else leapsOnly++;
                Vector3 toPlayer = player.transform.position - travelFrom, past = widow.transform.position - player.transform.position;
                toPlayer.y = past.y = 0f;
                bool behind = Vector3.Dot(toPlayer, past) > 0f;
                Note($"{(carriedVariant == 2 ? "spinning leap" : "leap")} {leaps}: flew {Flat(travelFrom, widow.transform.position):F2} m, now {Flat(widow.transform.position, player.transform.position):F1} m from the player, {(behind ? "behind them" : "in front of them")}; follow-ups armed {widow.FollowUpsArmed}");
                carried = 0f;
                stepBack = true;
            }
            Aim(look, widow.transform.position);
            // a carried attack is filmed from one fixed wide side view across its whole path (start, player, landing), held through the
            // chained hook: a camera that follows the pair flips round when she flies through the player
            if (!shotLocked && widow.AttackVariantIndex != 0 && widow.AttackPresentation.Phase != 0)
            {
                shotLocked = true;
                Vector3 from = widow.transform.position, dir = player.transform.position - from; dir.y = 0f; dir.Normalize();
                Vector3 centre = from + dir * 3.2f + Vector3.up * 1.1f;
                Vector3 across = Vector3.Cross(Vector3.up, dir);
                if (Physics.Raycast(centre, across, 7f, level, QueryTriggerInteraction.Ignore) && !Physics.Raycast(centre, -across, 7f, level, QueryTriggerInteraction.Ignore))
                    across = -across;
                shotCentre = centre;
                shotEye = centre + across * 4.6f + Vector3.up * 1.0f;
                if (shotLight == null)
                {
                    shotLight = new GameObject("ReviewShotLight").AddComponent<Light>();
                    shotLight.type = LightType.Point; shotLight.shadows = LightShadows.None; shotLight.color = new Color(1f, .9f, .78f);
                }
                shotLight.transform.position = centre + Vector3.up * 2.2f + across * 1.5f;
                shotLight.range = 11f; shotLight.intensity = 9f; shotLight.enabled = true;
                hipsBone = widow.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Hips");
                traceFrom = from; traceDir = dir;
                Note($"  shot locked for the {(widow.AttackVariantIndex == 2 ? "spinning leap" : "leap")}");
            }
            if (shotLocked)
            {
                Place(shotCentre, shotEye);
                if (hipsBone != null && widow.AttackTravelled > 0f)
                {
                    Vector3 at = widow.transform.position - traceFrom;
                    trace.Add($"{Time.time:F3} along {Vector3.Dot(at, traceDir):F2} side {Vector3.Dot(at, Vector3.Cross(Vector3.up, traceDir)):F2} hips {hipsBone.position.y:F2} phase {widow.AttackPresentation.Phase} travel {widow.AttackTravelled:F2}");
                }
            }
            else Side(widow.transform, player.transform);
            if (Time.time >= nextNote) { nextNote = Time.time + .5f; Report(widow, player, entity); }
            yield return null;
        }
        for (float until = Time.time + 1.5f; Time.time < until;) { Side(widow.transform, player.transform); yield return null; }
        if (playerHealth != null) playerHealth.Damaged -= onHit;
        File.WriteAllLines(Path.Combine(Output, "carried-trace.txt"), trace);
        Note($"widow swings {widow.SwingsBegun - swings0}, carried attacks {leaps} ({leapsOnly} leaps with {leapHits} hits, {spins} spinning leaps with {spinHits} hits), gap-closer rolls {widow.GapCloserRolls}, chosen {widow.GapClosersChosen}");
        Kill(widow, entity);
        for (float until = Time.time + 3.5f; Time.time < until;) { Follow(widow.transform, 3.2f, 15f); yield return null; }
        Note($"widow dead {widow.IsDead}");

        recorder.StopRecording(); recorder = null;
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        EditorApplication.isPlaying = false;
    }

    private void Kill(EnemyAgent enemy, ICombatEntity player)
    {
        if (enemy.Health == null) { Note(enemy.name + " has no health"); return; }
        Vector3 at = enemy.transform.position + Vector3.up;
        enemy.Health.ApplyDamage(new DamageInfo(enemy.Health.CurrentHealth + 50f, at, enemy.transform.forward * -1f, at + enemy.transform.forward * 2f,
            player != null ? player.CombatId : 0, EntityKind.LocalPlayer, DamageType.Physical, false, false, 0f));
    }

    // ---------------------------------------------------------------- staging helpers (from RosterPlayReview)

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

    private static void Aim(Emberdelve.Movement.PlayerLook look, Vector3 target)
    {
        Vector3 to = target + Vector3.up * 1.2f - look.AimOrigin;
        look.ApplyAimPose(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
    }

    private void Follow(Transform subject, float distance, float orbitSpeed)
    {
        Vector3 centre = subject.position + Vector3.up * .9f;
        Vector3 back = -subject.forward;
        back = Quaternion.Euler(0f, 35f + Mathf.Sin(Time.time * orbitSpeed * Mathf.Deg2Rad) * 25f, 0f) * back;
        Place(centre, centre + back * distance + Vector3.up * .9f);
    }

    private void Side(Transform enemy, Transform player, float lift = 1.6f)
    {
        Vector3 mid = (enemy.position + player.position) * .5f + Vector3.up * (lift > 2f ? 1.8f : 1.1f);
        Vector3 across = Vector3.Cross(Vector3.up, (player.position - enemy.position).normalized);
        float span = Mathf.Max(3.5f, Flat(enemy.position, player.position) * (lift > 2f ? .85f : .6f) + 1.5f);
        // the side with more room
        if (Physics.Raycast(mid, across, span, level, QueryTriggerInteraction.Ignore) && !Physics.Raycast(mid, -across, span, level, QueryTriggerInteraction.Ignore))
            across = -across;
        Place(mid, mid + across * span + Vector3.up * lift);
    }

    /// <summary>Mean free distance (capped at 12 m) round a point at chest height, in 12 directions.</summary>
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
        camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-5f * Time.deltaTime));
        if (fill != null) fill.transform.position = camera + Vector3.up * .3f;
        Vector3 view = centre - camera;
        kit.Cameras.PlaceFreeCamera(camera, Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg,
            -Mathf.Atan2(view.y, new Vector2(view.x, view.z).magnitude) * Mathf.Rad2Deg);
    }

    private void Report(EnemyAgent enemy, Component player, ICombatEntity entity)
    {
        Note($"{enemy.name} state {enemy.Brain.State} winding {enemy.IsWindingUp} target {(entity != null && enemy.CurrentTargetCombatId == entity.CombatId ? "player" : enemy.CurrentTargetCombatId.ToString())} " +
             $"d {Flat(enemy.transform.position, player.transform.position):F1} m shots {enemy.ArrowsLoosed} swings {enemy.SwingsBegun} variant {enemy.AttackVariantIndex} travel {enemy.AttackTravelled:F2} reject '{enemy.LastShotRejectReason}'");
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[CryptCastersReview] " + entry);
    }
}
