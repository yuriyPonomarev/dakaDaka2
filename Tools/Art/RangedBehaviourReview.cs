// Mirror-only review of the ranged monsters' behaviour (owner design, 1 Dec 2026), recorded in Play on the default map at 30 Hz.
// Copy into a mirror's Assets/Editor, then launch Unity on that mirror with
//   -executeMethod RangedBehaviourReview.Run --ember-profile-dir <mirror>/Logs/acceptance/ranged-behaviour-20261201/profile
// The Editor exits when the video is written (exit code 1 on a failure, the reason is in play-log.txt beside the video).
// For the skeleton archer and then the fire mage, each at its own post on the default map (the post with the most open, straight
// approaches that leave it room to back off):
// 1. the player is parked far away and a fixed camera beside the post follows the monster's patrol, until the monster faces an
//    open approach;
// 2. the player shows up on that approach, inside its sight cone and past its shooting range: it closes in and shoots standing;
// 3. the player walks up close: it turns away and runs or walks off, then turns back and shoots from where it stopped;
// 4. the player backs out of its range: it follows and shoots again.
// From step 2 a side camera keeps the game's own player body and the monster in frame. The player walks through the game's input
// path, always looks at the monster and is kept at full health; the HUD and the test kit's text are hidden; a caption names each
// step. Scenes, prefabs and data are not changed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DakaDaka.TestKit;
using Emberdelve.AI;
using Emberdelve.Flow;
using Emberdelve.InputLayer;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class RangedBehaviourReview
{
    private const string Pending = "DakaDaka.RangedBehaviourReview.Pending", ExitCode = "DakaDaka.RangedBehaviourReview.Exit";
    /// <summary>`--cloth-close`: the same run filmed 3 m beside the monster at hip height, for its cloth.</summary>
    public static bool ClothClose => Environment.GetCommandLineArgs().Contains("--cloth-close");
    public static string Output => ClothClose ? "Logs/acceptance/cloth-loose-20261201" : "Logs/acceptance/ranged-behaviour-20261201";

    static RangedBehaviourReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("RangedBehaviourReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<RangedBehaviourReviewRunner>();
        };
        EditorApplication.update += ExitWhenDone;
    }

    /// <summary>Once Play has ended after <see cref="Finish"/>, the Editor launched with -executeMethod exits.</summary>
    private static void ExitWhenDone()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        int code = SessionState.GetInt(ExitCode, -1);
        if (code < 0) return;
        SessionState.EraseInt(ExitCode);
        EditorApplication.Exit(code);
    }

    public static void Run()
    {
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
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene("Assets/DakaDakaCryptDemo/CryptMiniMap.unity");
        Application.runInBackground = true;
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true)).Show();
        EditorApplication.EnterPlaymode();
    }

    /// <summary>Leaves Play; launched with -executeMethod, the Editor then exits with 0 (done) or 1 (failed).</summary>
    internal static void Finish(bool ok)
    {
        if (Environment.GetCommandLineArgs().Contains("-executeMethod")) SessionState.SetInt(ExitCode, ok ? 0 : 1);
        EditorApplication.isPlaying = false;
    }
}

[DefaultExecutionOrder(32000)]
public sealed class RangedBehaviourReviewRunner : MonoBehaviour
{
    public static string Status = "starting";
    private static string Output => Path.GetFullPath(RangedBehaviourReview.Output);
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly float[] Turns = { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f, 75f, -75f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };

    private readonly List<string> log = new List<string>();
    private RecorderController recorder;
    private TestKit kit;
    private Camera view;
    private PlayerRig player;
    private CharacterController cc;
    private PropertyInfo moveOverride;
    private int level;
    private int stills;

    private EnemyAgent focus;          // the monster the camera and the player's eyes follow
    private Vector2 move;              // walking input fed to the player: x to the right, y forward
    private bool patrolView;           // fixed camera beside the post instead of the side camera
    private Vector3 patrolEye;
    private Vector3 camPos, camLook;
    private float camFov = 50f, camSide = 1f;
    private float aimYaw, aimPitch;
    private bool snapAim, snapCamera;
    private Canvas captionCanvas;
    private Text caption;
    private float hideHudAt;

    private IEnumerator Start()
    {
        // Nested steps run here too, so an exception in any of them fails the review instead of ending only that step.
        var steps = new Stack<IEnumerator>();
        steps.Push(Review());
        while (steps.Count > 0)
        {
            bool more;
            try { more = steps.Peek().MoveNext(); }
            catch (Exception ex)
            {
                recorder?.StopRecording();
                Status = "FAIL " + ex.Message;
                Note("FAIL " + ex);
                Directory.CreateDirectory(Output);
                File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
                RangedBehaviourReview.Finish(false);
                yield break;
            }
            if (!more) { steps.Pop(); continue; }
            if (steps.Peek().Current is IEnumerator nested) { steps.Push(nested); continue; }
            yield return steps.Peek().Current;
        }
        Status = "DONE";
    }

    private IEnumerator Review()
    {
        Directory.CreateDirectory(Output);
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        player = director.Player;
        cc = player.GetComponent<CharacterController>();
        level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        moveOverride = typeof(EmberdelveInput).GetProperty("MoveOverride", Any) ?? throw new InvalidOperationException("no move override on the input");

        // The kit binds the local player on its own. Its free camera (which also draws the player's body from outside) is used
        // throughout; then the kit is switched off so its text is not recorded, and this runner drives that camera.
        kit = TestKit.Instance ?? throw new InvalidOperationException("test kit missing: launch without DAKADAKA_TESTKIT=off");
        FieldInfo boundRig = typeof(TestKitCameras).GetField("rig", Any);
        for (float until = Time.realtimeSinceStartup + 20; Time.realtimeSinceStartup < until && boundRig.GetValue(kit.Cameras) as PlayerRig != player;)
            yield return null;
        if (boundRig.GetValue(kit.Cameras) as PlayerRig != player) throw new InvalidOperationException("the test kit did not bind the player");
        kit.SetDamageNumbersOnly(true);      // no attack lines drawn over the monsters
        kit.Cameras.Set(TestKitView.FreeCamera);
        player.Input.SetGameplayInputEnabled(true);   // the free camera pauses the player's input; the walk below goes through it
        view = typeof(TestKitCameras).GetField("viewCamera", Any).GetValue(kit.Cameras) as Camera
            ?? throw new InvalidOperationException("the test kit has no view camera");
        kit.enabled = false;
        MakeCaption();
        HideHud();

        var all = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
        Note("enemies: " + string.Join(", ", all.GroupBy(e => e.Data.name).Select(g => g.Key + " x" + g.Count())));
        Vector3[] posts = all.Select(e => e.transform.position).ToArray();
        EnemyAgent archer = Pick(all.Where(e => e.IsArcher && e.Data.name.Contains("Bowman")));
        EnemyAgent mage = Pick(all.Where(e => e.IsArcher && !e.Data.name.Contains("Bowman")));
        foreach (EnemyAgent each in all) each.gameObject.SetActive(false);
        // Spawns differ from run to run; a monster whose own post has no usable approach is moved to the best post on the map.
        Vector3[] floors = posts.Select(p => Floor(p + Vector3.up, level)).Where(f => f != null).Select(f => f.Value).ToArray();
        if (archer != null) Restage(archer, floors, null);
        if (mage != null) Restage(mage, floors, archer != null ? archer.transform.position : (Vector3?)null);

        StartRecording("ranged-behaviour");
        if (archer != null) yield return Act(archer, "Скелет-лучник", "лучник", posts);
        if (mage != null) yield return Act(mage, "Скелет-маг (Хранитель углей)", "маг", posts);
        recorder.StopRecording(); recorder = null;
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        RangedBehaviourReview.Finish(true);
    }

    private static float RangeOf(EnemyAgent monster) => Mathf.Max(monster.Data.rangedMinDistance + 1f, monster.Data.rangedMaxDistance);
    private static float ShowUpDistance(EnemyAgent monster) => Mathf.Min(RangeOf(monster) + 3.5f, monster.Data.sightRange - 1.5f);
    /// <summary>How close the player walks in: well inside the distance the monster runs from.</summary>
    private static float StopAt(EnemyAgent monster) => Mathf.Max(1.8f, monster.Data.rangedFleeDistance - 1f);
    /// <summary>Open floor wanted behind the monster, so it can back off to its preferred distance from a player at <see cref="StopAt"/>.</summary>
    private static float BreakawayRoom(EnemyAgent monster) => monster.Data.rangedMinDistance - StopAt(monster) + 1f;

    /// <summary>The monster of this kind whose post has the most straight, open approaches with room behind it to back off.</summary>
    private EnemyAgent Pick(IEnumerable<EnemyAgent> candidates)
    {
        EnemyAgent best = null; int bestScore = -1;
        foreach (EnemyAgent each in candidates)
        {
            float reach = RangeOf(each) + 0.8f, room = BreakawayRoom(each);
            Vector3 home = each.transform.position;
            int full = 0, part = 0;
            for (int k = 0; k < 24; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward;
                if (Approach(home, dir, reach, room) != null) full++;
                else if (Approach(home, dir, reach, room * 0.6f) != null) part++;
            }
            int score = full * 100 + part;
            Note($"candidate '{each.name}' ({each.Data.name}) at {home}: {full} of 24 approaches of {reach:F1} m with {room:F1} m behind, {part} more with less");
            if (score > bestScore) { best = each; bestScore = score; }
        }
        if (best != null) Note($"picked '{best.name}'");
        return best;
    }

    /// <summary>How many of 24 directions from <paramref name="at"/> are straight open approaches with room behind to back off.</summary>
    private int OpenApproaches(EnemyAgent monster, Vector3 at)
    {
        float reach = RangeOf(monster) + 0.8f, room = BreakawayRoom(monster);
        int open = 0;
        for (int k = 0; k < 24; k++)
            if (Approach(at, Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward, reach, room) != null) open++;
        return open;
    }

    /// <summary>
    /// Leaves the monster at its post when the post has an open approach; otherwise moves it to the post with the most (preferring
    /// one away from <paramref name="avoid"/>) and makes that its home, so it patrols there.
    /// </summary>
    private void Restage(EnemyAgent monster, Vector3[] floors, Vector3? avoid)
    {
        if (OpenApproaches(monster, monster.transform.position) > 0) return;
        Vector3 best = monster.transform.position; int bestOpen = 0; float bestApart = -1f;
        foreach (Vector3 post in floors)
        {
            int open = OpenApproaches(monster, post);
            float apart = avoid.HasValue ? Flat(post, avoid.Value) : 0f;
            if (open < bestOpen || open == bestOpen && (open == 0 || apart <= bestApart)) continue;
            best = post; bestOpen = open; bestApart = apart;
        }
        if (bestOpen == 0) { Note($"'{monster.name}': no post on the map has an open approach"); return; }
        Vector3 from = monster.transform.position;
        monster.transform.position = best;
        Physics.SyncTransforms();
        Type brain = typeof(EnemyBrain);
        brain.GetField("_home", Any).SetValue(monster.Brain, best);
        brain.GetField("_lastKnownPosition", Any).SetValue(monster.Brain, best);
        brain.GetMethod("BuildPatrolPoints", Any).Invoke(monster.Brain, null);
        Note($"'{monster.name}' moved from its post at {from} to the post at {best} ({bestOpen} open approaches): its own has none");
    }

    /// <summary>An open approach within <paramref name="maxTurn"/> of the monster's front, as far out as one exists but past its range.</summary>
    private (Vector3? spot, string how) ShowUpSpot(EnemyAgent monster, float maxTurn)
    {
        Vector3 at = monster.transform.position, front = Vector3.ProjectOnPlane(monster.transform.forward, Vector3.up).normalized;
        float range = RangeOf(monster), room = BreakawayRoom(monster);
        foreach (float need in new[] { room, room * 0.6f })
            for (float reach = ShowUpDistance(monster); reach >= range + 0.8f; reach -= 1f)
                foreach (float turn in Turns)
                {
                    if (Mathf.Abs(turn) > maxTurn) continue;
                    Vector3? spot = Approach(at, Quaternion.Euler(0f, turn, 0f) * front, reach, need);
                    if (spot != null) return (spot, $"player shows up {turn:F0} deg off its front, {reach:F1} m away, {need:F1} m of open floor behind it");
                }
        return (null, null);
    }

    private IEnumerator Act(EnemyAgent monster, string title, string who, Vector3[] posts)
    {
        var data = monster.Data;
        float range = RangeOf(monster);
        Note($"== {title} '{monster.name}': flee {data.rangedFleeDistance}, min {data.rangedMinDistance}, range {range}, " +
             $"sight {data.sightRange} m / {data.sightCone} deg, patrol {data.patrolSpeed} m/s, chase {data.chaseSpeed} m/s");

        // 1. Patrol. The player waits at the post farthest from it, out of sight; a fixed camera beside its post follows it.
        Vector3 home = monster.transform.position;
        Vector3 parking = posts.Where(p => Floor(p + Vector3.up, level) != null).OrderByDescending(p => Flat(p, home)).First();
        Teleport(Floor(parking + Vector3.up, level).Value, home);
        move = Vector2.zero;
        focus = monster;
        patrolView = true; snapCamera = true;
        patrolEye = PatrolEye(home);
        monster.gameObject.SetActive(true);
        caption.text = title;
        for (float until = Time.time + 8f; Time.time < until && monster.Brain.State != EnemyState.Patrol;) yield return null;
        caption.text = $"{title}: патрулирует участок";
        yield return Watch("patrol", monster, 6f, null);
        // It keeps patrolling until it faces a straight, open approach the player can show up on (inside its sight cone).
        (Vector3? spot, string how) found = (null, null);
        float nextTry = 0f;
        yield return Watch("patrol until it faces an open approach", monster, 20f, () =>
        {
            if (Time.time < nextTry) return false;
            nextTry = Time.time + 0.25f;
            found = ShowUpSpot(monster, 45f);
            return found.spot != null;
        });
        if (found.spot == null) found = ShowUpSpot(monster, 180f);
        if (found.spot == null) { Note("no open approach to show up on, skipped"); monster.gameObject.SetActive(false); yield break; }
        Note(found.how);

        // 2. The player shows up in front of it past its range: it closes in and shoots standing.
        Teleport(found.spot.Value, monster.transform.position);
        patrolView = false; snapCamera = true;
        caption.text = "Заметил игрока: подходит на дистанцию выстрела";
        yield return Watch("noticed", monster, 16f, () => monster.Brain.IsWindingUp);
        caption.text = "Стреляет стоя, между выстрелами не двигается";
        yield return Watch("standing shots", monster, data.chaseSpeed < 1f ? 9f : 7f, null);

        // 3. The player walks up close: it turns away and walks or runs off, then turns back and shoots.
        caption.text = $"Игрок подходит вплотную: {who} отворачивается и уходит";
        float stopAt = StopAt(monster);
        move = new Vector2(0f, 1f);
        yield return Watch("player walks in", monster, 8f, () => Flat(player.transform.position, monster.transform.position) <= stopAt);
        move = Vector2.zero;
        yield return Watch("breaks away", monster, 14f, FreshDraw(monster));
        float drawnAt = Flat(player.transform.position, monster.transform.position);
        caption.text = drawnAt >= data.rangedFleeDistance + 0.5f
            ? $"Разорвал дистанцию ({drawnAt:F0} м): разворачивается и стреляет с места"
            : $"Оторваться не удалось ({drawnAt:F1} м): стреляет с места";
        yield return Watch("shoots after the breakaway", monster, 4.5f, null);

        // 4. The player backs out of its range: it follows, stops inside its range and shoots again.
        caption.text = $"Игрок вышел из зоны поражения: {who} идёт следом";
        move = new Vector2(0f, -1f);
        float last = Flat(player.transform.position, monster.transform.position), progressAt = Time.time;
        yield return Watch("player backs off", monster, 9f, () =>
        {
            float now = Flat(player.transform.position, monster.transform.position);
            if (now > last + 0.2f) { last = now; progressAt = Time.time; }
            return now >= range + 2.5f || Time.time - progressAt > 1.2f;
        });
        move = Vector2.zero;
        yield return Watch("follows", monster, 16f, FreshDraw(monster));
        caption.text = "Снова на дистанции: стреляет стоя";
        yield return Watch("shoots again", monster, 4.5f, null);
        monster.gameObject.SetActive(false);
    }

    /// <summary>True once the monster starts a new draw (one under way when the step began does not count).</summary>
    private static Func<bool> FreshDraw(EnemyAgent monster)
    {
        bool rested = false;
        return () =>
        {
            if (!monster.Brain.IsWindingUp) rested = true;
            return rested && monster.Brain.IsWindingUp;
        };
    }

    /// <summary>Logs the monster four times a second until <paramref name="done"/> holds or the time runs out.</summary>
    private IEnumerator Watch(string label, EnemyAgent monster, float seconds, Func<bool> done)
    {
        Note("-- " + label);
        var animator = monster.GetComponentInChildren<Animator>();
        var driver = monster.GetComponentInChildren<EnemyVisualDriver>();
        Vector3 lastPos = monster.transform.position; float moved = 0f, next = 0f;
        float start = Time.time;
        while (Time.time - start < seconds)
        {
            yield return null;
            Vector3 p = monster.transform.position;
            moved += Flat(p, lastPos); lastPos = p;
            bool finished = done != null && done();
            if (Time.time - start < next && !finished) continue;
            next += .25f;
            var info = animator.GetCurrentAnimatorStateInfo(0);
            string anim = new[] { "Idle", "Walk", "Run", "Attack", "Hit", "Death", "Cast" }.FirstOrDefault(info.IsName) ?? "#" + info.shortNameHash;
            Note($"{Time.time - start,5:F2} | dist {Flat(player.transform.position, p),5:F2} | speed {driver.MeasuredSpeed,4:F2} | {monster.Brain.State,-11} | {anim,-6} | " +
                 $"drawing {monster.Brain.IsWindingUp} | cornered {monster.Brain.IsCornered} | move {move}");
            if (finished) break;
        }
        Note($"   {label}: moved {moved:F2} m in {Time.time - start:F2} s");
        // A still of the step's last frame, for checking the video without a player.
        ScreenCapture.CaptureScreenshot(Path.Combine(Output, $"still-{++stills:00}-{label.Replace(' ', '-')}.png"));
    }

    private void Update()
    {
        if (player == null) return;
        if (player.Health != null && !player.Health.IsDead && player.Health.CurrentHealth < player.Health.MaxHealth)
            player.Health.SetHealth(player.Health.MaxHealth);
        moveOverride.SetValue(player.Input, (Vector2?)move);
        if (focus == null) return;
        // The player looks at the monster, so walking forward goes toward it and walking back goes away from it.
        Vector3 to = focus.transform.position + Vector3.up * 1.1f - player.Look.AimOrigin;
        float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
        float dt = Time.deltaTime;
        if (snapAim || dt <= 0f) { aimYaw = yaw; aimPitch = pitch; snapAim = false; }
        else
        {
            float ease = 1f - Mathf.Exp(-5f * dt);
            aimYaw = Mathf.LerpAngle(aimYaw, yaw, ease);
            aimPitch = Mathf.Lerp(aimPitch, pitch, ease);
        }
        player.Look.ApplyAimPose(aimYaw, aimPitch);
    }

    private void LateUpdate()
    {
        if (kit == null || player == null || view == null) return;
        if (focus != null)
        {
            Vector3 m = focus.transform.position, eye, look; float fov;
            if (RangedBehaviourReview.ClothClose) CloseFrame(m, out eye, out look, out fov);
            else if (patrolView) { eye = patrolEye; look = m + Vector3.up * 0.9f; fov = 50f; }
            else Frame(m, player.transform.position, out eye, out look, out fov);
            float dt = Time.deltaTime;
            if (snapCamera || dt <= 0f) { camPos = eye; camLook = look; camFov = fov; snapCamera = false; }
            else
            {
                camPos = Vector3.Lerp(camPos, eye, 1f - Mathf.Exp(-2.5f * dt));
                camLook = Vector3.Lerp(camLook, look, 1f - Mathf.Exp(-4f * dt));
                camFov = Mathf.Lerp(camFov, fov, 1f - Mathf.Exp(-2.5f * dt));
            }
            Vector3 dir = camLook - camPos;
            kit.Cameras.PlaceFreeCamera(camPos, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg);
        }
        kit.Cameras.LateTick();
        view.fieldOfView = camFov;
        if (Time.unscaledTime >= hideHudAt) HideHud();
    }

    /// <summary>
    /// Side camera on the player and the monster: beside the line between them, far enough out to show both, raised a little; it
    /// keeps its side unless the other one is clearly more open, is pulled in before walls, and narrows its view to fit both.
    /// </summary>
    private void Frame(Vector3 monster, Vector3 playerAt, out Vector3 eye, out Vector3 look, out float fov)
    {
        Vector3 line = Vector3.ProjectOnPlane(playerAt - monster, Vector3.up);
        float separation = line.magnitude;
        Vector3 along = separation > 0.3f ? line / separation : Vector3.ProjectOnPlane(focus.transform.forward, Vector3.up).normalized;
        Vector3 mid = (monster + playerAt) * 0.5f + Vector3.up * 1.1f;
        Vector3 side = Vector3.Cross(Vector3.up, along);
        float back = Mathf.Clamp(separation * 0.55f + 2.5f, 4.5f, 10f);
        float rise = 1.2f + back * 0.18f;
        float bestScore = float.MinValue, chosen = camSide;
        eye = mid + Vector3.up * rise;
        foreach (float s in new[] { camSide, -camSide })
        {
            Vector3 wanted = mid + side * (s * back) + Vector3.up * rise;
            Vector3 toward = wanted - mid;
            float reach = Physics.SphereCast(mid, 0.25f, toward.normalized, out RaycastHit wall, toward.magnitude, level, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0.6f, wall.distance - 0.2f) : toward.magnitude;
            float score = reach + (s == camSide ? 1.5f : 0f);
            if (score <= bestScore) continue;
            bestScore = score; chosen = s;
            eye = mid + toward.normalized * reach;
        }
        camSide = chosen;
        look = Vector3.Lerp(mid, monster + Vector3.up * 1f, 0.15f);
        // Narrowest view that holds both bodies with a margin (Unity's field of view is vertical).
        Vector3 forward = (look - eye).normalized;
        float half = Mathf.Max(Vector3.Angle(forward, monster + Vector3.up - eye), Vector3.Angle(forward, playerAt + Vector3.up - eye)) + 9f;
        float aspect = view.aspect > 0.1f ? view.aspect : 16f / 9f;
        fov = Mathf.Clamp(2f * Mathf.Atan(Mathf.Tan(half * Mathf.Deg2Rad) / aspect) * Mathf.Rad2Deg, 30f, 72f);
    }

    /// <summary>
    /// Close look at the monster's cloth: 3 m off its front three-quarter at hip height, on the side it already holds unless the
    /// other is clearly more open, pulled in before walls.
    /// </summary>
    private void CloseFrame(Vector3 monster, out Vector3 eye, out Vector3 look, out float fov)
    {
        Vector3 facing = Vector3.ProjectOnPlane(focus.transform.forward, Vector3.up).normalized;
        Vector3 centre = monster + Vector3.up * 1.0f;
        float bestScore = float.MinValue, chosen = camSide;
        eye = centre;
        foreach (float s in new[] { camSide, -camSide })
        {
            Vector3 toward = Quaternion.Euler(0f, 65f * s, 0f) * facing * 3f + Vector3.up * 0.3f;
            float reach = Physics.SphereCast(centre, 0.25f, toward.normalized, out RaycastHit wall, toward.magnitude, level, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0.8f, wall.distance - 0.2f) : toward.magnitude;
            float score = reach + (s == camSide ? 1f : 0f);
            if (score <= bestScore) continue;
            bestScore = score; chosen = s;
            eye = centre + toward.normalized * reach;
        }
        camSide = chosen;
        look = monster + Vector3.up * 0.85f;
        fov = 50f;
    }

    /// <summary>A straight open floor from 1 m out to <paramref name="reach"/> along <paramref name="direction"/> with no steps or
    /// obstacles, a clear sight line from the monster's eyes to its end, and <paramref name="room"/> of the same floor behind the
    /// monster; returns the end, or null.</summary>
    private Vector3? Approach(Vector3 from, Vector3 direction, float reach, float room)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        float lastY = from.y;
        Vector3 end = from;
        for (float d = 1f; d <= reach + 0.01f; d += 0.5f)
        {
            Vector3? floor = Floor(from + direction * d + Vector3.up * 1.2f, level);
            if (floor == null || Mathf.Abs(floor.Value.y - lastY) > 0.35f) return null;
            lastY = floor.Value.y; end = floor.Value;
        }
        if (Physics.Linecast(from + Vector3.up * 1.35f, end + Vector3.up * 1.2f, level, QueryTriggerInteraction.Ignore)) return null;
        lastY = from.y;
        for (float d = 0.5f; d <= room + 0.01f; d += 0.5f)
        {
            Vector3? floor = Floor(from - direction * d + Vector3.up * 1.2f, level);
            if (floor == null || Mathf.Abs(floor.Value.y - lastY) > 0.35f) return null;
            lastY = floor.Value.y;
        }
        return end;
    }

    /// <summary>A camera spot about 6.5 m from the post and 2.6 m up with a clear line to the post, as far out as the room allows.</summary>
    private Vector3 PatrolEye(Vector3 post)
    {
        Vector3 centre = post + Vector3.up * 1.2f, best = centre + Vector3.up * 1.4f;
        float bestReach = 0f;
        for (int k = 0; k < 16; k++)
        {
            Vector3 dir = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
            Vector3 eye = post + dir * 6.5f + Vector3.up * 2.6f;
            float reach = Physics.Linecast(centre, eye, out RaycastHit hit, level, QueryTriggerInteraction.Ignore) ? hit.distance - 0.4f : Vector3.Distance(centre, eye);
            if (reach <= bestReach) continue;
            bestReach = reach;
            best = centre + (eye - centre).normalized * reach;
        }
        Note($"patrol camera {bestReach:F1} m from the post");
        return best;
    }

    private void Teleport(Vector3 at, Vector3 lookAt)
    {
        Vector3 flat = Vector3.ProjectOnPlane(lookAt - at, Vector3.up);
        cc.enabled = false;
        player.transform.SetPositionAndRotation(at + Vector3.up * .05f, flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat) : player.transform.rotation);
        cc.enabled = true;
        Physics.SyncTransforms();
        snapAim = true;
    }

    private void MakeCaption()
    {
        var host = new GameObject("RangedReviewCaption");
        Object.DontDestroyOnLoad(host);
        captionCanvas = host.AddComponent<Canvas>();
        captionCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        captionCanvas.sortingOrder = 999;
        caption = new GameObject("Caption").AddComponent<Text>();
        caption.transform.SetParent(host.transform, false);
        caption.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        caption.fontSize = 30;
        caption.alignment = TextAnchor.LowerCenter;
        caption.color = new Color(1f, .93f, .8f);
        caption.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
        var rect = caption.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f); rect.anchorMax = new Vector2(1f, 0f); rect.pivot = new Vector2(.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 24f); rect.sizeDelta = new Vector2(0f, 60f);
    }

    private void HideHud()
    {
        hideHudAt = Time.unscaledTime + 1f;
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.enabled && canvas != captionCanvas) canvas.enabled = false;
    }

    private void StartRecording(string file)
    {
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Ranged behaviour"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = RangedBehaviourReview.ClothClose ? CoreEncoderSettings.VideoEncodingQuality.Medium : CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, file).Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");
        Note("recording");
    }

    private static Vector3? Floor(Vector3 above, int level)
    {
        if (!Physics.Raycast(above, Vector3.down, out RaycastHit hit, 4f, level, QueryTriggerInteraction.Ignore)) return null;
        if (Physics.CheckCapsule(hit.point + Vector3.up * .5f, hit.point + Vector3.up * 1.6f, .32f, level, QueryTriggerInteraction.Ignore)) return null;
        return hit.point;
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[RangedReview] " + entry);
        Status = line;
    }
}
