// Mirror-only review of the Oathbroken Knight's tabard cloth and its cost, recorded in Play.
// Copy into DakaDaka_ci/Assets/Editor, rebuild the crypt demo there (its scene keeps its own copy of the knight visual),
// open the mirror, then run KnightClothReview.Run() by script eval; poll KnightClothReviewRunner.Status.
// 1. Crowd: twenty knights (the nave knight and nineteen visual-only copies 3-25 m from the camera) walk and attack in
//    place while the cloth budget runs at High, then Low, then Off; the per-frame cloth time and tier counts are logged.
// 2. Close: the crowd is removed; the camera circles the nave knight while he wakes, advances on the player (god mode)
//    and attacks, so the tabard is seen moving through the real game path at 30 fps.
// KnightClothReview.RunMiniMap() instead opens the default map (CryptMiniMap), which spawns the knight from his prefab at
// run start (no rebuild needed), and records only the close look at its boss knight.
// KnightClothReview.RunShowcaseAndExit() records every monster cloth in turn on the default map from a batch launch on any
// test mirror (`Unity.exe -projectPath <mirror> -executeMethod KnightClothReview.RunShowcaseAndExit --ember-profile-dir
// <mirror>/Logs/acceptance/<run>/profile`) and exits when done.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.TestKit;
using Emberdelve.AI;
using Emberdelve.Flow;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class KnightClothReview
{
    private const string Pending = "DakaDaka.KnightClothReview";
    public const string KnightPrefab = "Assets/Emberdelve/Art/Models/Original/OathbrokenKnight/OathbrokenKnight-AnimationStudy.prefab";

    private const string ExitCode = "DakaDaka.KnightClothReview.Exit";

    static KnightClothReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("KnightClothReview").AddComponent<KnightClothReviewRunner>();
        };
        EditorApplication.update += ExitWhenDone;
    }

    /// <summary>Launched with -executeMethod, the Editor exits once the review has left Play.</summary>
    private static void ExitWhenDone()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !SessionState.GetBool(ExitCode, false)) return;
        if (KnightClothReviewRunner.Status == "starting") return;
        SessionState.EraseBool(ExitCode);
        EditorApplication.Exit(KnightClothReviewRunner.Status == "DONE" ? 0 : 1);
    }

    /// <summary>The showcase of every monster cloth from a batch launch: exits when done.</summary>
    public static void RunShowcaseAndExit()
    {
        SessionState.SetBool(ExitCode, true);
        RunShowcase();
    }

    public const string MiniMapKey = "DakaDaka.KnightClothReview.MiniMap";
    public static bool MiniMap => SessionState.GetBool(MiniMapKey, false);

    public const string CloseUpKey = "DakaDaka.KnightClothReview.CloseUp";
    /// <summary>No crowd: the camera stays beside the crypt demo knight at hip height while he fights, HUD hidden.</summary>
    public static bool CloseUp => SessionState.GetBool(CloseUpKey, false);

    public const string TargetKey = "DakaDaka.KnightClothReview.Target";
    /// <summary>Grid name suffix of the roster monster to record on the default map instead of the knight ("_Skirt" the
    /// skeleton archer, "_Cape" the Bell Keeper); empty for the knight. Close-up camera, HUD hidden.</summary>
    public static string Target => SessionState.GetString(TargetKey, "");
    public static bool Archer => Target.Length > 0;

    public static string RunMiniMap() { SessionState.SetString(TargetKey, ""); return Run(true, false); }

    public static string RunArcher() { SessionState.SetString(TargetKey, "_Skirt"); return Run(true, false); }

    public static string RunBellKeeper() { SessionState.SetString(TargetKey, "_Cape"); return Run(true, false); }

    /// <summary>Default map, one recording: the skeleton archer, the Bell Keeper and the knight in turn, close-up camera,
    /// HUD hidden, a caption naming each.</summary>
    public static string RunShowcase() { SessionState.SetString(TargetKey, "showcase"); return Run(true, false); }

    public static string RunCloseUp() { SessionState.SetString(TargetKey, ""); return Run(false, true); }

    public static string Run() { SessionState.SetString(TargetKey, ""); return Run(false, false); }

    private static string Run(bool miniMap, bool closeUp)
    {
        string data = Application.dataPath.Replace('\\', '/');
        if (!data.EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) && !data.StartsWith("D:/DakaDaka_mirrors/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Review runs only on a test mirror (DakaDaka_ci or the D:/DakaDaka_mirrors pool)");
        KnightClothReviewRunner.Status = "starting";
        KnightClothReviewRunner.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KnightPrefab);
        SessionState.SetString("DakaDaka.KnightClothReview.Optimization", CompilationPipeline.codeOptimization.ToString());
        SessionState.SetBool(MiniMapKey, miniMap);
        SessionState.SetBool(CloseUpKey, closeUp);
        SessionState.SetBool(Pending, true);
        EditorSceneManager.OpenScene(miniMap ? "Assets/DakaDakaCryptDemo/CryptMiniMap.unity" : "Assets/DakaDakaCryptDemo/CryptDemo.unity");
        Application.runInBackground = true;
        var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        view.Show();
        EditorApplication.EnterPlaymode();
        return "entering Play";
    }
}

public sealed class KnightClothReviewRunner : MonoBehaviour
{
    public static string Status = "starting";
    public static GameObject Prefab;
    private static string Output => Path.GetFullPath("Logs/acceptance/mob-cloth-pilot");
    private static readonly string[] Moves = { "Advance", "Attack", "Advance", "Spin", "Advance", "Heavy", "Idle" };
    private RecorderController recorder;
    private readonly List<string> log = new List<string>();
    private readonly List<GameObject> crowd = new List<GameObject>();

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
                Debug.LogError("[ClothReview] FAIL " + ex);
                File.WriteAllLines(Path.Combine(Output, KnightClothReview.MiniMap ? "play-log-minimap.txt" : KnightClothReview.CloseUp ? "play-log-closeup.txt" : "play-log.txt"), log);
                EditorApplication.isPlaying = false;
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
        if (Prefab == null) Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KnightClothReview.KnightPrefab);
        RunDirector director = null;
        for (float until = Time.realtimeSinceStartup + 60; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        var player = director.Player;
        if (KnightClothReview.MiniMap && KnightClothReview.Target == "showcase")
        {
            yield return Showcase(player);
            yield break;
        }
        if (KnightClothReview.MiniMap)
        {
            yield return MiniMapLook(player);
            yield break;
        }
        EnemyAgent knight = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None).Single(e => e.name == "Knight_Nave");
        if (knight.GetComponentInChildren<MobClothSimulation>() == null)
            throw new InvalidOperationException("the crypt demo knight has no cloth: rebuild the crypt demo on the mirror first");
        Note("code optimization " + SessionState.GetString("DakaDaka.KnightClothReview.Optimization", "?") + ", quality " + ClothBudget.Quality + ", can simulate " + ClothBudget.CanSimulate);

        for (int i = 0; i < 10; i++) yield return null;
        var kit = TestKit.Instance ?? throw new InvalidOperationException("test kit missing");
        kit.SetDamageNumbersOnly(true);
        kit.ToggleGod();
        foreach (EnemyAgent other in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
            if (other != knight) other.gameObject.SetActive(false);

        // The player waits out of the knight's wake range while the crowd runs.
        Vector3 home = knight.transform.position;
        var cc = player.GetComponent<CharacterController>();
        cc.enabled = false;
        player.transform.SetPositionAndRotation(home + new Vector3(0f, .05f, -14f), Quaternion.identity);
        cc.enabled = true;
        Physics.SyncTransforms();

        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        if (KnightClothReview.CloseUp)
        {
            // No crowd: the player walks into wake range at once; the camera stays beside the knight at hip height.
            cc.enabled = false;
            player.transform.SetPositionAndRotation(home + new Vector3(0f, .05f, -4.6f), Quaternion.identity);
            cc.enabled = true;
            Physics.SyncTransforms();
            int hidden = 0;
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.enabled) { canvas.enabled = false; hidden++; }
            Note($"close-up: {hidden} screen canvases hidden");
            StartRecording("knight-cloth-closeup");
            yield return CloseLook(kit, player, knight, home + new Vector3(2.4f, 1.2f, 0f), 0f, level, 30f, true);
            recorder.StopRecording(); recorder = null;
            kit.SetDamageNumbersOnly(false);
            File.WriteAllLines(Path.Combine(Output, "play-log-closeup.txt"), log);
            EditorApplication.isPlaying = false;
            yield break;
        }

        // Camera behind the player's side of the nave, looking down it at the knight.
        Vector3 eye = home + new Vector3(1.2f, 2.4f, -7.5f);
        Vector3 aim = home + new Vector3(0f, 1.1f, 6f);
        Vector3 forward = Vector3.ProjectOnPlane(aim - eye, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Place(kit, eye, aim);

        // Nineteen visual-only copies (no agent, so no AI or hits) spread 3-30 m from the camera along the nave.
        for (float along = 3f; along < 30f && crowd.Count < 19; along += .75f)
        {
            float side = (crowd.Count % 2 == 0 ? 1f : -1f) * (.6f + (crowd.Count % 3) * .5f);
            Vector3 spot = Floor(eye + forward * along + right * side, level) ?? Floor(eye + forward * along - right * side, level)
                ?? Floor(eye + forward * along, level) ?? Vector3.positiveInfinity;
            if (float.IsInfinity(spot.x) || crowd.Any(c => Vector3.Distance(c.transform.position, spot) < .9f)) continue;
            if (Vector3.Distance(spot, home) < 1.2f) continue;
            var copy = Object.Instantiate(Prefab, spot, Quaternion.LookRotation(-forward));
            copy.name = "ClothCrowd_" + crowd.Count;
            var animator = copy.GetComponent<Animator>();
            animator.Play(Moves[crowd.Count % Moves.Length], 0, (crowd.Count * .37f) % 1f);
            crowd.Add(copy);
        }
        Note($"crowd of {crowd.Count} copies placed; registered cloths {ClothBudget.Registered}");
        StartRecording();

        yield return Measure("High", ClothQuality.High, 10f);
        yield return Measure("Low", ClothQuality.Low, 6f);
        yield return Measure("Off", ClothQuality.Off, 6f);
        ClothBudget.Quality = ClothQuality.High;
        foreach (var copy in crowd) Destroy(copy);
        crowd.Clear();

        // Close look: the player walks into wake range; the camera circles the knight at 3.8 m.
        cc.enabled = false;
        player.transform.SetPositionAndRotation(home + new Vector3(0f, .05f, -4.6f), Quaternion.identity);
        cc.enabled = true;
        Physics.SyncTransforms();
        yield return CloseLook(kit, player, knight, knight.transform.position + new Vector3(3f, 1.8f, -2f), -70f, level, 28f);
        recorder.StopRecording(); recorder = null;
        kit.SetDamageNumbersOnly(false);
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        EditorApplication.isPlaying = false;
    }

    /// <summary>The camera circles the knight while the player stands in front of him; logs his states, the cloth tier,
    /// how far the cloth points move from the modelled drape and what the cloth costs.</summary>
    private IEnumerator CloseLook(TestKit kit, PlayerRig player, EnemyAgent knight, Vector3 camera, float angle, int level, float seconds, bool beside = false)
    {
        var look = player.GetComponent<Emberdelve.Movement.PlayerLook>();
        var visual = knight.GetComponentInChildren<OathbrokenKnightVisual>();
        var cloths = knight.GetComponentsInChildren<MobClothSimulation>();
        var cloth = cloths[0];
        string lastState = null; int full = 0, frames = 0;
        float stateSwing = 0f, maxSwing = 0f, costSum = 0f, costMax = 0f;
        for (float start = Time.time; Time.time - start < seconds;)
        {
            Vector3 to = knight.transform.position + Vector3.up * 1.4f - look.AimOrigin;
            look.ApplyAimPose(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
            if (beside) Beside(kit, ref camera, knight.transform, level, Time.time);
            else Orbit(kit, ref camera, ref angle, knight.transform.position, level);
            if (visual != null && visual.PresentedState != lastState)
            {
                if (lastState != null) Note($"  cloth moved up to {stateSwing * 100f:F1} cm from the drape in {lastState}");
                lastState = visual.PresentedState; stateSwing = 0f;
                Note("knight " + lastState + ", cloth " + cloth.Tier);
            }
            yield return null;
            frames++; if (cloth.Tier == ClothTier.Full) full++;
            costSum += ClothBudget.LastMilliseconds; costMax = Mathf.Max(costMax, ClothBudget.LastMilliseconds);
            foreach (var each in cloths)
                for (int slot = 0; slot < each.PointCount; slot++)
                {
                    float off = Vector3.Distance(each.Point(slot), each.RestPoint(slot));
                    stateSwing = Mathf.Max(stateSwing, off); maxSwing = Mathf.Max(maxSwing, off);
                }
        }
        if (lastState != null) Note($"  cloth moved up to {stateSwing * 100f:F1} cm from the drape in {lastState}");
        Note($"close look: cloth full tier in {full} of {frames} frames, largest offset from the drape {maxSwing * 100f:F1} cm, " +
             $"cloth cost {costSum / Math.Max(1, frames):F3} ms mean, {costMax:F3} ms max per frame ({cloths.Length} cloths on him, {ClothBudget.Registered} registered)");
    }

    /// <summary>Default map: the boss knight is spawned from his prefab by the map assembler; the player is put in front of
    /// him and the camera circles him while he fights a player kept at full health.</summary>
    private IEnumerator MiniMapLook(PlayerRig player)
    {
        EnemyAgent knight = null;
        for (float until = Time.realtimeSinceStartup + 30; Time.realtimeSinceStartup < until && knight == null;)
        {
            knight = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None).FirstOrDefault(e =>
                e.GetComponentsInChildren<MobClothSimulation>().Any(c => KnightClothReview.Archer ? c.Anchor.name.EndsWith(KnightClothReview.Target) : c.Anchor.name == "MobClothGrid"));
            if (knight == null) yield return null;
        }
        if (knight == null) throw new InvalidOperationException("no monster with cloth on the mini-map");
        Note($"mini-map knight '{knight.name}' at {knight.transform.position}; code optimization " +
             SessionState.GetString("DakaDaka.KnightClothReview.Optimization", "?") + ", quality " + ClothBudget.Quality + ", can simulate " + ClothBudget.CanSimulate);
        for (int i = 0; i < 10; i++) yield return null;
        var kit = TestKit.Instance ?? throw new InvalidOperationException("test kit missing");
        kit.SetDamageNumbersOnly(true);
        kit.ToggleGod();
        foreach (EnemyAgent other in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
            if (other != knight) other.gameObject.SetActive(false);

        // The player stands 4.6 m from the knight on open floor he can see, as near his front as the room allows.
        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        Vector3 home = knight.transform.position;
        Vector3? spot = null;
        foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f })
        {
            Vector3 along = Quaternion.Euler(0f, turn, 0f) * Vector3.ProjectOnPlane(knight.transform.forward, Vector3.up).normalized;
            Vector3? floor = Floor(home + along * 4.6f + Vector3.up * .8f, level);
            if (floor == null || Physics.Linecast(home + Vector3.up * 1.2f, floor.Value + Vector3.up * 1.2f, level, QueryTriggerInteraction.Ignore)) continue;
            spot = floor; Note($"player placed {turn:F0} deg off the knight's front"); break;
        }
        if (spot == null) throw new InvalidOperationException("no open floor 4.6 m from the knight");
        var cc = player.GetComponent<CharacterController>();
        cc.enabled = false;
        player.transform.SetPositionAndRotation(spot.Value + Vector3.up * .05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(home - spot.Value, Vector3.up)));
        cc.enabled = true;
        Physics.SyncTransforms();

        Vector3 offset = Vector3.ProjectOnPlane(spot.Value - home, Vector3.up).normalized;
        if (KnightClothReview.Archer)
        {
            // The archer shoots at a player 4.6 m away, the Bell Keeper rings; halfway through the player steps in to 2.5 m,
            // so either turns and runs.
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.enabled) canvas.enabled = false;
            string stem = KnightClothReview.Target == "_Cape" ? "bellkeeper" : "archer";
            StartRecording(stem + "-cloth-minimap");
            yield return CloseLook(kit, player, knight, home + Quaternion.Euler(0f, 70f, 0f) * offset * 2.3f + Vector3.up * 1.15f, 0f, level, 12f, true);
            Vector3 now = knight.transform.position;
            Vector3 to = Vector3.ProjectOnPlane(player.transform.position - now, Vector3.up).normalized;
            Vector3? near = Floor(now + to * 2.5f + Vector3.up * .8f, level);
            if (near != null)
            {
                cc.enabled = false;
                player.transform.position = near.Value + Vector3.up * .05f;
                cc.enabled = true;
                Physics.SyncTransforms();
                Note("player stepped in to 2.5 m");
            }
            yield return CloseLook(kit, player, knight, knight.transform.position + Quaternion.Euler(0f, 70f, 0f) * to * 2.3f + Vector3.up * 1.15f, 0f, level, 14f, true);
            recorder.StopRecording(); recorder = null;
            kit.SetDamageNumbersOnly(false);
            File.WriteAllLines(Path.Combine(Output, "play-log-" + stem + ".txt"), log);
            EditorApplication.isPlaying = false;
            yield break;
        }
        StartRecording("knight-cloth-minimap");
        float angle = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg + 50f;
        Vector3 camera = home + Quaternion.Euler(0f, 50f, 0f) * offset * 3.8f + Vector3.up * 1.6f;
        yield return CloseLook(kit, player, knight, camera, angle, level, 24f);
        recorder.StopRecording(); recorder = null;
        kit.SetDamageNumbersOnly(false);
        File.WriteAllLines(Path.Combine(Output, "play-log-minimap.txt"), log);
        EditorApplication.isPlaying = false;
    }

    /// <summary>
    /// The three cloth monsters of the default map in one recording, all in the knight's lit vault: the archer and then the
    /// Bell Keeper are moved onto the knight's post while he is switched off, the knight takes his own turn last. Each is
    /// approached from 4.6 m (the archer shoots, the Bell Keeper rings, the knight attacks); then the player steps in to 2.5 m
    /// (the archer and Bell Keeper turn and run). Only the monster on stage is switched on.
    /// </summary>
    private IEnumerator Showcase(PlayerRig player)
    {
        bool Has(EnemyAgent e, Func<string, bool> grid) => e.GetComponentsInChildren<MobClothSimulation>().Any(c => grid(c.Anchor.name));
        EnemyAgent archer = null, keeper = null, knight = null, mage = null, widow = null;
        for (float until = Time.realtimeSinceStartup + 30; Time.realtimeSinceStartup < until && (archer == null || keeper == null || knight == null || mage == null || widow == null);)
        {
            var all = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
            archer = all.FirstOrDefault(e => Has(e, n => n.EndsWith("_Skirt")));
            keeper = all.FirstOrDefault(e => Has(e, n => n.EndsWith("_Cape")));
            knight = all.FirstOrDefault(e => Has(e, n => n == "MobClothGrid"));
            mage = all.FirstOrDefault(e => Has(e, n => n.EndsWith("_Robe")));
            widow = all.FirstOrDefault(e => Has(e, n => n.Contains("_Trouser")));
            yield return null;
        }
        Note($"archer {archer?.name}, bell keeper {keeper?.name}, knight {knight?.name}, mage {mage?.name}, widow {widow?.name}; " +
             $"quality {ClothBudget.Quality}, can simulate {ClothBudget.CanSimulate}");
        for (int i = 0; i < 10; i++) yield return null;
        var kit = TestKit.Instance ?? throw new InvalidOperationException("test kit missing");
        kit.SetDamageNumbersOnly(true);
        kit.ToggleGod();
        var cast = new[] { (archer, "Скелет-лучник: юбка и накидка на одно плечо"), (mage, "Скелет-маг (Хранитель углей): длинная ряса"),
                (keeper, "Звонарь: накидка и стола"), (widow, "Храмовая вдова: накидка и штанины"), (knight, "Рыцарь с двуручником: табард") }
            .Where(t => t.Item1 != null).ToArray();
        // The vault is lit and open: every monster plays on the knight's post, one at a time.
        Vector3 stage = knight != null ? knight.transform.position : cast[0].Item1.transform.position;
        Quaternion facing = knight != null ? knight.transform.rotation : cast[0].Item1.transform.rotation;
        foreach (EnemyAgent other in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
            other.gameObject.SetActive(false);
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.enabled) canvas.enabled = false;
        var captionHost = new GameObject("ClothShowcaseCaption");
        var captionCanvas = captionHost.AddComponent<Canvas>();
        captionCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        captionCanvas.sortingOrder = 999;
        var caption = new GameObject("Caption").AddComponent<UnityEngine.UI.Text>();
        caption.transform.SetParent(captionHost.transform, false);
        caption.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        caption.fontSize = 30;
        caption.alignment = TextAnchor.LowerCenter;
        caption.color = new Color(1f, .93f, .8f);
        caption.gameObject.AddComponent<UnityEngine.UI.Shadow>().effectDistance = new Vector2(2f, -2f);
        var rect = caption.rectTransform;
        rect.anchorMin = new Vector2(0f, 0f); rect.anchorMax = new Vector2(1f, 0f); rect.pivot = new Vector2(.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 24f); rect.sizeDelta = new Vector2(0f, 60f);

        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        var cc = player.GetComponent<CharacterController>();
        StartRecording("cloth-showcase-loose");
        foreach (var (monster, title) in cast)
        {
            monster.transform.SetPositionAndRotation(stage, facing);
            monster.gameObject.SetActive(true);
            Physics.SyncTransforms();
            caption.text = title;
            Note("== " + title + " (" + monster.name + ")");
            for (int i = 0; i < 3; i++) yield return null;
            Vector3 home = monster.transform.position;
            Vector3? spot = null;
            foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f })
            {
                Vector3 along = Quaternion.Euler(0f, turn, 0f) * Vector3.ProjectOnPlane(monster.transform.forward, Vector3.up).normalized;
                Vector3? floor = Floor(home + along * 4.6f + Vector3.up * .8f, level);
                if (floor == null || Physics.Linecast(home + Vector3.up * 1.2f, floor.Value + Vector3.up * 1.2f, level, QueryTriggerInteraction.Ignore)) continue;
                spot = floor; break;
            }
            if (spot == null) { Note("  no open floor 4.6 m away, skipped"); continue; }
            cc.enabled = false;
            player.transform.SetPositionAndRotation(spot.Value + Vector3.up * .05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(home - spot.Value, Vector3.up)));
            cc.enabled = true;
            Physics.SyncTransforms();
            Vector3 offset = Vector3.ProjectOnPlane(spot.Value - home, Vector3.up).normalized;
            yield return CloseLook(kit, player, monster, home + Quaternion.Euler(0f, 70f, 0f) * offset * 2.3f + Vector3.up * 1.15f, 0f, level, 13f, true);
            Vector3 now = monster.transform.position;
            Vector3 to = Vector3.ProjectOnPlane(player.transform.position - now, Vector3.up).normalized;
            Vector3? near = Floor(now + to * 2.5f + Vector3.up * .8f, level);
            if (near != null)
            {
                cc.enabled = false;
                player.transform.position = near.Value + Vector3.up * .05f;
                cc.enabled = true;
                Physics.SyncTransforms();
                Note("  player stepped in to 2.5 m");
            }
            yield return CloseLook(kit, player, monster, monster.transform.position + Quaternion.Euler(0f, 70f, 0f) * to * 2.3f + Vector3.up * 1.15f, 0f, level, 9f, true);
            monster.gameObject.SetActive(false);
        }
        recorder.StopRecording(); recorder = null;
        Object.Destroy(captionHost);
        kit.SetDamageNumbersOnly(false);
        File.WriteAllLines(Path.Combine(Output, "play-log-showcase-loose.txt"), log);
        EditorApplication.isPlaying = false;
    }

    private IEnumerator Measure(string label, ClothQuality quality, float seconds)
    {
        ClothBudget.Quality = quality;
        // Let the budget settle (fades, cost limit) before measuring.
        float settle = Time.time + 1.5f;
        float nextMove = Time.time + 2.5f; int move = 0;
        var cloth = new List<float>(); var frame = new List<float>();
        int fullSum = 0, reducedSum = 0, samples = 0, capMin = int.MaxValue;
        for (float until = Time.time + seconds; Time.time < until;)
        {
            if (Time.time >= nextMove)
            {
                nextMove = Time.time + 2.5f; move++;
                for (int i = 0; i < crowd.Count; i++) crowd[i].GetComponent<Animator>().CrossFadeInFixedTime(Moves[(i + move) % Moves.Length], .1f, 0);
            }
            yield return null;
            if (Time.time < settle) continue;
            cloth.Add(ClothBudget.LastMilliseconds);
            frame.Add(Time.unscaledDeltaTime * 1000f);
            fullSum += ClothBudget.LastFull; reducedSum += ClothBudget.LastReduced; samples++;
            capMin = Math.Min(capMin, ClothBudget.FullCap);
        }
        cloth.Sort(); frame.Sort();
        float P(List<float> list, float q) => list.Count == 0 ? 0f : list[Mathf.Clamp(Mathf.RoundToInt(q * (list.Count - 1)), 0, list.Count - 1)];
        Note($"{label}: cloth {cloth.Average():F3} ms mean, {P(cloth, .5f):F3} median, {P(cloth, .95f):F3} p95, {cloth.Max():F3} max per frame; " +
             $"full {(float)fullSum / Math.Max(1, samples):F1}, reduced {(float)reducedSum / Math.Max(1, samples):F1} cloths a frame (cap low {capMin}); " +
             $"frame {frame.Average():F1} ms mean over {samples} frames (recorder caps at 30 fps); registered {ClothBudget.Registered}");
    }

    private void StartRecording(string file = "knight-cloth-play")
    {
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Knight cloth"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true; movie.OutputFile = Path.Combine(Output, file).Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");
        Note("recording");
    }

    private static Vector3? Floor(Vector3 above, int level)
    {
        Vector3 from = new Vector3(above.x, above.y + .5f, above.z);
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 6f, level, QueryTriggerInteraction.Ignore)) return null;
        if (Physics.CheckCapsule(hit.point + Vector3.up * .5f, hit.point + Vector3.up * 1.6f, .35f, level, QueryTriggerInteraction.Ignore)) return null;
        return hit.point;
    }

    private static void Place(TestKit kit, Vector3 eye, Vector3 target)
    {
        Vector3 look = target - eye;
        kit.Cameras.PlaceFreeCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Atan2(look.y, new Vector2(look.x, look.z).magnitude) * Mathf.Rad2Deg);
    }

    /// <summary>The camera circles the knight at 3.8 m and 1.6 m high, one turn in 16 s, looking at his hips; pulled
    /// in front of walls and eased so a pull does not jump.</summary>
    private static void Orbit(TestKit kit, ref Vector3 camera, ref float angle, Vector3 knight, int level)
    {
        angle += 360f / 16f * Time.deltaTime;
        Vector3 centre = knight + Vector3.up * 1f;
        float radians = angle * Mathf.Deg2Rad;
        Vector3 wanted = knight + new Vector3(Mathf.Sin(radians) * 3.8f, 1.6f, Mathf.Cos(radians) * 3.8f);
        if (Physics.Linecast(centre, wanted, out RaycastHit wall, level, QueryTriggerInteraction.Ignore))
        {
            Vector3 flat = Vector3.ProjectOnPlane(wall.point - centre, Vector3.up);
            float reach = Mathf.Max(1.8f, flat.magnitude - .3f);
            wanted = centre + flat.normalized * reach + Vector3.up * (.6f + Mathf.Max(0f, 3.8f - reach) * .45f);
        }
        camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-6f * Time.deltaTime));
        Place(kit, camera, centre);
    }

    /// <summary>
    /// Close-up for reading the tabard: 2.3 m from the knight's hips at 1.15 m, swinging slowly between his side and a
    /// three-quarter front view (12 s a cycle), on whichever side has open floor; pulled in before walls and eased.
    /// </summary>
    private static void Beside(TestKit kit, ref Vector3 camera, Transform knight, int level, float time)
    {
        Vector3 hips = knight.position + Vector3.up * .85f;
        Vector3 front = Vector3.ProjectOnPlane(knight.forward, Vector3.up).normalized;
        float sweep = 55f + 35f * Mathf.Sin(time * Mathf.PI * 2f / 12f); // 20..90 degrees off his front
        Vector3 wanted = hips;
        float best = -1f;
        foreach (float side in new[] { 1f, -1f })
        {
            Vector3 dir = Quaternion.Euler(0f, side * sweep, 0f) * front;
            Vector3 eye = hips + dir * 2.3f + Vector3.up * .3f;
            float reach = 2.3f;
            if (Physics.Linecast(hips, eye, out RaycastHit wall, level, QueryTriggerInteraction.Ignore)) reach = Mathf.Max(.9f, wall.distance - .35f);
            if (reach <= best) continue;
            best = reach;
            wanted = hips + dir * reach + Vector3.up * .3f;
            if (reach >= 2.29f) break; // the near side is clear: keep it, so the camera does not hop between sides
        }
        camera = Vector3.Lerp(camera, wanted, 1f - Mathf.Exp(-4f * Time.deltaTime));
        Place(kit, camera, hips + Vector3.up * .05f);
    }

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[ClothReview] " + entry);
    }
}
