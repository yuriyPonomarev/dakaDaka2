// Mirror-only Play recording of the local player's body animation from outside (owner, 8 Dec 2026: "record the animations from the
// side, they seem broken"). Copy into a mirror's Assets/Editor, then launch Unity on that mirror with
//   -executeMethod BodySideVideoReview.Run --ember-profile-dir <mirror>/Logs/acceptance/body-side-video/profile
// and DAKADAKA_TESTKIT=off. The Editor exits when done (exit code 1 on a failure; the reason is in play-log.txt).
// On the mini map, monsters switched off: the archer with its bow (rest, walk, two draws and releases), the archer with its rapier
// (rest, the four-strike combo, the guard) and the warrior with the arming sword (rest, walk, the three-strike combo, the guard),
// each recorded at 30 Hz by two cameras that follow the body with its head drawn (from its right side, from in front at three
// quarters); then the same three again from the player's own camera at the body's eyes, the head folded (first person: only the
// camera differs). The bow is also filmed close up on its string hand (both views), and each of its frames is logged
// (bow-frames-<view>.csv): the string hand's finger bends (as Tools/DarkerReference/finger_keys.py measures the reference's), how
// far the drawn arrow's line passes from the centre of the player's view, the bow's shift onto the line of sight, and where the
// player's camera stands from the body's eyes. First person also looks down and up at rest and draws while looking down.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Emberdelve.AI;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.InputLayer;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class BodySideVideoReview
{
    private const string Pending = "DakaDaka.BodySideVideoReview.Pending", ExitCode = "DakaDaka.BodySideVideoReview.Exit";
    public const string Output = "Logs/acceptance/body-side-video-20261208-r7";

    static BodySideVideoReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
                File.AppendAllText(Path.Combine(Path.GetFullPath(Output), "play-exit.txt"), DateTime.Now + " leaving Play\n" + Environment.StackTrace + "\n");
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("BodySideVideoReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<BodySideVideoReviewRunner>();
        };
        EditorApplication.update += ExitWhenDone;
    }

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
        if (!mirror) throw new InvalidOperationException("Review runs only on a test mirror");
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

    internal static void Finish(bool ok)
    {
        if (Environment.GetCommandLineArgs().Contains("-executeMethod")) SessionState.SetInt(ExitCode, ok ? 0 : 1);
        EditorApplication.isPlaying = false;
    }
}

[DefaultExecutionOrder(32000)]
public sealed class BodySideVideoReviewRunner : MonoBehaviour
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static string Output => Path.GetFullPath(BodySideVideoReview.Output);
    private readonly List<string> log = new List<string>();
    private readonly List<RecorderController> recorders = new List<RecorderController>();
    private PlayerRig player;
    private RunDirector director;
    private Camera side, front, eyes, hand;
    private StreamWriter frames;
    // How far the player's camera stood from the body's eyes over the current phase (m; owner: the camera fixed to the eyes).
    private float cameraOff;
    private Camera[] recording = new Camera[0];
    private bool firstPerson;
    private PropertyInfo pressed, held, released, secondary, move;
    private float hideHudAt;
    private string phase = "";
    private string stillsFor;
    // How far the aim eye (the camera the body's keys are placed from) stood from the standing eye over the current phase (m).
    private float eyeDrift; private Vector3 eyeDriftAt;
    private int stillFrame;

    private IEnumerator Start()
    {
        var steps = new Stack<IEnumerator>();
        steps.Push(Review());
        while (steps.Count > 0)
        {
            bool more;
            try { more = steps.Peek().MoveNext(); }
            catch (Exception ex)
            {
                StopRecording();
                Note("FAIL " + ex);
                Directory.CreateDirectory(Output);
                File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
                BodySideVideoReview.Finish(false);
                yield break;
            }
            if (!more) { steps.Pop(); continue; }
            if (steps.Peek().Current is IEnumerator nested) { steps.Push(nested); continue; }
            yield return steps.Peek().Current;
        }
    }

    private IEnumerator Review()
    {
        Directory.CreateDirectory(Output);
        for (float until = Time.realtimeSinceStartup + 90; Time.realtimeSinceStartup < until;)
        {
            director = Object.FindFirstObjectByType<RunDirector>();
            if (director != null && director.Player != null && director.Player.IsInPlay) break;
            yield return null;
        }
        if (director == null || director.Player == null || !director.Player.IsInPlay) throw new InvalidOperationException("run did not start");
        player = director.Player;
        foreach (EnemyAgent each in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None)) each.gameObject.SetActive(false);
        Type input = typeof(EmberdelveInput);
        pressed = input.GetProperty("PrimaryPressedOverride", Any) ?? throw new InvalidOperationException("no primary pressed override");
        held = input.GetProperty("PrimaryHeldOverride", Any) ?? throw new InvalidOperationException("no primary held override");
        released = input.GetProperty("PrimaryReleasedOverride", Any) ?? throw new InvalidOperationException("no primary released override");
        secondary = input.GetProperty("SecondaryHeldOverride", Any) ?? throw new InvalidOperationException("no secondary held override");
        move = input.GetProperty("MoveOverride", Any) ?? throw new InvalidOperationException("no move override");
        side = MakeCamera("SideCamera");
        front = MakeCamera("FrontCamera");
        eyes = MakeCamera("EyesCamera");
        hand = MakeCamera("HandCamera");
        hand.fieldOfView = 30f; hand.nearClipPlane = .02f;
        HideHud();
        player.Look.ApplyPitch(0f);

        CharacterClassData archer = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset") ?? throw new InvalidOperationException("no archer");
        CharacterClassData warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset") ?? throw new InvalidOperationException("no warrior");
        // The archer's rapier (its class's second weapon) in the main hand.
        CharacterClassData fencer = Object.Instantiate(archer);
        fencer.primaryWeapon = archer.secondaryWeapon != null && !archer.secondaryWeapon.IsRanged ? archer.secondaryWeapon
            : AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberRapier.asset") ?? throw new InvalidOperationException("no rapier");

        foreach (bool own in new[] { false, true })
        {
            firstPerson = own;
            string view = own ? "-fp" : "";
            yield return AsClass(archer, "archer with the bow");
            yield return Wait(1f, "settle");
            StartRecording("archer-bow" + view, withHand: true);
            frames = new StreamWriter(Path.Combine(Output, "bow-frames" + (own ? "-fp" : "-tp") + ".csv"));
            frames.WriteLine("t,phase,state,charge,pitch,index1,index2,index3,middle1,middle2,middle3,ring1,ring2,ring3,little1,little2,little3,arrow_shown,arrow_miss_px,arrow_miss_deg,bow_shift_cm,camera_from_eyes_cm,head_wear_shadow_only,bow_cant_deg,left_hand_in_bow_x,left_hand_in_bow_y,left_hand_in_bow_z,right_hand_to_nock_cm,bow_push_cm,bow_arm_straight,left_elbow_bend_deg,left_shoulder_to_wrist_cm,left_arm_cm,right_wrist_to_eyes_cm");
            yield return Wait(2f, "archer rest");
            if (!own) { yield return Walk(1.5f, "archer walk"); yield return Wait(1f, "archer stop"); }
            else
            {
                // Looking down and up at rest (owner: "why does the camera fly out of the head when looking down?").
                yield return Look(70f, 1.5f, "archer look down");
                yield return Look(-50f, 1.2f, "archer look up");
                yield return Look(0f, .8f, "archer look level");
            }
            for (int i = 0; i < 2; i++)
            {
                yield return Press();
                yield return Wait(1.8f, "archer draw " + (i + 1));
                yield return Release();
                yield return Wait(1.6f, "archer after release " + (i + 1));
            }
            if (own)
            {
                player.Look.ApplyPitch(35f);
                yield return Press();
                yield return Wait(1.8f, "archer draw looking down");
                yield return Release();
                yield return Wait(1.6f, "archer after release looking down");
                player.Look.ApplyPitch(0f);
            }
            StopRecording();
            frames.Dispose(); frames = null;

            yield return AsClass(fencer, "archer with the rapier");
            yield return Wait(1f, "settle");
            StartRecording("archer-rapier" + view);
            yield return Melee("rapier", 3.5f);
            StopRecording();

            yield return AsClass(warrior, "warrior");
            yield return Wait(1f, "settle");
            StartRecording("warrior-arming-sword" + view);
            if (!own) { yield return Walk(1.5f, "warrior walk"); yield return Wait(1f, "warrior stop"); }
            yield return Melee("arming", 3.2f);
            StopRecording();
        }

        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        BodySideVideoReview.Finish(true);
    }

    // Rest, the whole combo with the attack held (each next strike starts as the last one's recovery ends, inside its combo
    // window), the guard raised and lowered.
    private IEnumerator Melee(string label, float holdSeconds)
    {
        yield return Wait(2f, label + " rest");
        yield return Press();
        yield return Wait(holdSeconds, label + " combo held");
        yield return Release();
        yield return Wait(1.5f, label + " after combo");
        SetSecondary(true);
        yield return Wait(2f, label + " guard");
        SetSecondary(false);
        yield return Wait(1.5f, label + " after guard");
    }

    // The view pitched (positive down) and held there.
    private IEnumerator Look(float pitch, float seconds, string label)
    {
        player.Look.ApplyPitch(pitch);
        yield return Wait(seconds, label);
    }

    private Camera MakeCamera(string name)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.fieldOfView = 40f; camera.nearClipPlane = .05f;
        camera.targetTexture = new RenderTexture(1280, 720, 24) { name = name };
        return camera;
    }

    // The follow cameras after everything has posed (the body's first-person view runs at 25000); outside, the head is drawn.
    // The eyes camera is the player's own camera as it renders (place, turn, field of view, near plane, layers).
    private void LateUpdate()
    {
        if (player == null) return;
        if (stillsFor != null && ++stillFrame % 10 == 0) StartCoroutine(Stills());
        var view = player.GetComponent<BodyFirstPersonView>();
        if (view != null) view.KeepHead = !firstPerson;
        float stand = player.Class != null ? player.Class.standEyeHeight : 1.68f;
        Vector3 drift = Quaternion.Inverse(player.transform.rotation) * (player.AimOrigin - (player.transform.position + Vector3.up * stand));
        if (drift.magnitude > eyeDrift) { eyeDrift = drift.magnitude; eyeDriftAt = drift; }
        Camera own = player.Look != null && player.Look.AimTransform != null ? player.Look.AimTransform.GetComponent<Camera>() : null;
        if (own != null && view != null && view.TryEye(out Vector3 seeing)) cameraOff = Mathf.Max(cameraOff, Vector3.Distance(own.transform.position, seeing));
        if (eyes != null && own != null)
        {
            eyes.transform.SetPositionAndRotation(own.transform.position, own.transform.rotation);
            eyes.fieldOfView = own.fieldOfView; eyes.nearClipPlane = own.nearClipPlane; eyes.farClipPlane = own.farClipPlane;
            eyes.cullingMask = own.cullingMask;
        }
        Transform body = player.transform;
        Vector3 chest = body.position + Vector3.up * 1.15f;
        if (side != null) side.transform.SetPositionAndRotation(chest + body.right * 3.2f + Vector3.up * .15f, Quaternion.LookRotation(-body.right));
        if (front != null)
        {
            Vector3 from = chest + body.forward * 2.8f - body.right * 1.4f + Vector3.up * .3f;
            front.transform.SetPositionAndRotation(from, Quaternion.LookRotation(chest - from));
        }
        Animator animator = BodyAnimator();
        Transform wrist = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (hand != null && wrist != null)
        {
            // The string hand from its right, a little ahead and above, 40 cm away (the same place from the body in both views).
            Vector3 at = wrist.position;
            Vector3 from = at + body.right * .32f + body.forward * .18f + Vector3.up * .12f;
            hand.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
        }
        if (frames != null) Frame(animator, own, view);
    }

    // One line of the bow's per-frame log (see the file's header).
    private void Frame(Animator animator, Camera own, BodyFirstPersonView view)
    {
        var body = player.GetComponentInChildren<RemoteWeaponPresentation>(true);
        var ranged = player.GetComponent<Emberdelve.Combat.RangedCombat>();
        string bends = string.Join(",", Enumerable.Repeat("", 12));
        if (animator != null && animator.isHuman) bends = string.Join(",", Bends(animator).Select(b => float.IsNaN(b) ? "" : b.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)));
        BowPresentation bow = TheBodysBow();
        bool shown = false; float missPx = float.NaN, missDeg = float.NaN;
        if (bow != null && own != null)
        {
            var arrow = bow.GetComponentsInChildren<Renderer>(false).FirstOrDefault(r => r.enabled && r.name.IndexOf("arrow", StringComparison.OrdinalIgnoreCase) >= 0);
            shown = bow.Draw > .01f;
            Vector3 nock = bow.transform.TransformPoint(bow.Nock), along = bow.ArrowOnStringRotation * Vector3.forward;
            // The arrow's line on the screen against the screen's centre (pixels of 1280 x 720, and the angle from the camera).
            Vector3 a = own.WorldToScreenPoint(nock), b = own.WorldToScreenPoint(nock + along * .7f);
            if (a.z > 0f && b.z > 0f)
            {
                float sx = 1280f / own.pixelWidth, sy = 720f / own.pixelHeight;
                Vector2 p = new Vector2(a.x * sx, a.y * sy), q = new Vector2(b.x * sx, b.y * sy), c = new Vector2(640f, 360f);
                Vector2 d = (q - p).normalized;
                missPx = Mathf.Abs(d.x * (c.y - p.y) - d.y * (c.x - p.x));
            }
            // Closest the arrow's line comes to the camera's line of sight, as an angle from the camera at that distance.
            Vector3 f = own.transform.forward, e = own.transform.position;
            Vector3 n = Vector3.Cross(along, f);
            if (n.sqrMagnitude > 1e-8f) { float gap = Mathf.Abs(Vector3.Dot(nock - e, n.normalized)); missDeg = Mathf.Atan2(gap, Mathf.Max(.05f, Vector3.Dot(nock - e, f))) * Mathf.Rad2Deg; }
            else missDeg = 0f;
        }
        // The bow's cant as the camera sees it (top to the left positive) and both hands against the bow: the bow hand in the bow's
        // own frame (cm; the same numbers canted or not mean the grip turned with the bow), the string hand from the nock (cm).
        float cantDeg = float.NaN, rightToNock = float.NaN; Vector3 leftInBow = new Vector3(float.NaN, float.NaN, float.NaN);
        if (bow != null && own != null)
        {
            Vector3 cf = own.transform.forward, bowUp = Vector3.ProjectOnPlane(bow.transform.up, cf);
            if (bowUp.sqrMagnitude > 1e-6f) cantDeg = Vector3.SignedAngle(Vector3.ProjectOnPlane(own.transform.up, cf), bowUp, cf);
            Transform lh = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null, rh = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (lh != null) leftInBow = bow.transform.InverseTransformPoint(lh.position) * 100f;
            if (rh != null) rightToNock = Vector3.Distance(rh.position, bow.transform.TransformPoint(bow.Nock)) * 100f;
        }
        // The bow arm (owner, 8 Dec: straight in the draw and the shot): the elbow's bend (0 straight), the shoulder to the wrist
        // against the arm's length (cm), and the string wrist from the eyes (cm; the anchor goes ahead with the bow).
        float elbowBend = float.NaN, shoulderToWrist = float.NaN, armLength = float.NaN, rightToEyes = float.NaN;
        if (animator != null && animator.isHuman)
        {
            Transform su = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), el = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), wr = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (su != null && el != null && wr != null)
            {
                elbowBend = 180f - Vector3.Angle(su.position - el.position, wr.position - el.position);
                shoulderToWrist = Vector3.Distance(su.position, wr.position) * 100f;
                armLength = (Vector3.Distance(su.position, el.position) + Vector3.Distance(el.position, wr.position)) * 100f;
            }
            Transform rw = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (rw != null && view != null && view.TryEye(out Vector3 eyesAt)) rightToEyes = Vector3.Distance(rw.position, eyesAt) * 100f;
        }
        float cam = own != null && view != null && view.TryEye(out Vector3 seeing) ? Vector3.Distance(own.transform.position, seeing) * 100f : float.NaN;
        int hoodShadow = 0;
        foreach (SkinnedMeshRenderer skin in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            if (skin.name.IndexOf("Hood", StringComparison.OrdinalIgnoreCase) >= 0 && skin.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) hoodShadow++;
        var ic = System.Globalization.CultureInfo.InvariantCulture;
        frames.WriteLine(string.Join(",", Time.time.ToString("F3", ic), phase.Replace(',', ';'), body != null ? body.RangedTracker.State : "", (ranged != null ? ranged.Charge : -1f).ToString("F2", ic),
            player.Look.Pitch.ToString("F1", ic), bends, shown ? 1 : 0, missPx.ToString("F1", ic), missDeg.ToString("F2", ic),
            (body != null ? body.ArrowShift * 100f : float.NaN).ToString("F2", ic), cam.ToString("F2", ic), hoodShadow,
            cantDeg.ToString("F2", ic), leftInBow.x.ToString("F2", ic), leftInBow.y.ToString("F2", ic), leftInBow.z.ToString("F2", ic), rightToNock.ToString("F2", ic),
            (body != null ? body.BowPush * 100f : float.NaN).ToString("F2", ic), (body != null ? body.BowArmStraight : float.NaN).ToString("F2", ic),
            elbowBend.ToString("F2", ic), shoulderToWrist.ToString("F2", ic), armLength.ToString("F2", ic), rightToEyes.ToString("F2", ic)));
    }

    // The body's own humanoid animator (not the hidden camera arms').
    private Animator BodyAnimator()
    {
        var loadout = player.Loadout;
        Transform skip1 = loadout != null && loadout.Visual != null ? loadout.Visual.transform : null, skip2 = loadout != null && loadout.Arms != null ? loadout.Arms.transform : null;
        Transform skip3 = player.Look != null ? player.Look.AimTransform : null;
        foreach (Animator a in player.GetComponentsInChildren<Animator>(true))
            if (a.isHuman && (skip1 == null || !a.transform.IsChildOf(skip1)) && (skip2 == null || !a.transform.IsChildOf(skip2)) && (skip3 == null || !a.transform.IsChildOf(skip3))) return a;
        return null;
    }

    // The bow the body holds (not the hidden camera weapon's).
    private BowPresentation TheBodysBow()
    {
        var loadout = player.Loadout;
        Transform skip1 = loadout != null && loadout.Visual != null ? loadout.Visual.transform : null, skip2 = loadout != null && loadout.Arms != null ? loadout.Arms.transform : null;
        foreach (BowPresentation bow in player.GetComponentsInChildren<BowPresentation>(false))
            if ((skip1 == null || !bow.transform.IsChildOf(skip1)) && (skip2 == null || !bow.transform.IsChildOf(skip2))) return bow;
        foreach (BowPresentation bow in Object.FindObjectsByType<BowPresentation>(FindObjectsSortMode.None))
            if (bow.isActiveAndEnabled && (skip1 == null || !bow.transform.IsChildOf(skip1)) && (skip2 == null || !bow.transform.IsChildOf(skip2))) return bow;
        return null;
    }

    // The right hand's finger bends as finger_keys.py measures the reference's: per finger the knuckle (wrist-to-knuckle line
    // against the first segment), middle and end joints, in the plane across the knuckle line, degrees towards the palm.
    private static float[] Bends(Animator animator)
    {
        var result = Enumerable.Repeat(float.NaN, 12).ToArray();
        Transform wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal), little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        if (wrist == null || index == null || little == null) return result;
        Vector3 k = (index.position - little.position).normalized;
        for (int finger = 0; finger < 4; finger++)
        {
            var bones = new Transform[4];
            for (int j = 0; j < 3; j++) bones[j] = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal + finger * 3 + j);
            if (bones[0] == null || bones[1] == null || bones[2] == null) continue;
            bones[3] = bones[2].childCount > 0 ? bones[2].GetChild(0) : null;
            Vector3 prev = bones[0].position - wrist.position;
            for (int j = 0; j < 3; j++)
            {
                // Our rig has no tip bone: the end segment is the middle one carried on by the distal bone's turn relative to it.
                Vector3 seg = bones[j + 1] != null ? bones[j + 1].position - bones[j].position
                    : j == 2 ? bones[2].rotation * (Quaternion.Inverse(bones[1].rotation) * (bones[2].position - bones[1].position)) : Vector3.zero;
                if (seg.sqrMagnitude < 1e-12f) break;
                Vector3 a = Vector3.ProjectOnPlane(prev, k).normalized, b = Vector3.ProjectOnPlane(seg, k);
                Vector3 palm = Vector3.Cross(a, k).normalized;
                result[finger * 3 + j] = Mathf.Atan2(Vector3.Dot(b, palm), Vector3.Dot(b, a)) * Mathf.Rad2Deg;
                prev = seg;
            }
        }
        return result;
    }

    // Every tenth frame, both follow views as stills (for frame-by-frame review without a video player).
    private IEnumerator Stills()
    {
        yield return new WaitForEndOfFrame();
        string folder = Path.Combine(Output, stillsFor);
        Directory.CreateDirectory(folder);
        foreach (Camera camera in recording)
        {
            string view = ViewName(camera);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = camera.targetTexture;
            var image = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, $"{stillFrame:D4}-{view}-{phase.Replace(' ', '_')}.png"), image.EncodeToJPG(80));
            Object.Destroy(image);
        }
    }

    private IEnumerator AsClass(CharacterClassData data, string label)
    {
        player.ApplyClass(data, director.Config);
        Note("class " + label + ", main hand " + (data.primaryWeapon != null ? data.primaryWeapon.weaponId : "none"));
        yield return null;
        yield return null;
        var view = player.GetComponent<BodyFirstPersonView>();
        if (view != null) Note("  first-person view bound: " + view.BindNote);
    }

    private IEnumerator Walk(float seconds, string label)
    {
        move.SetValue(player.Input, (Vector2?)new Vector2(0f, 1f));
        yield return Wait(seconds, label);
        move.SetValue(player.Input, null);
    }

    // The press edge for one frame (a bow's draw starts only on it), then held.
    private IEnumerator Press()
    {
        SetHeld(true);
        pressed.SetValue(player.Input, (bool?)true);
        yield return null;
        pressed.SetValue(player.Input, null);
    }

    // The release edge for one frame, then the real reading again.
    private IEnumerator Release()
    {
        SetHeld(false);
        released.SetValue(player.Input, (bool?)true);
        yield return null;
        released.SetValue(player.Input, null);
        held.SetValue(player.Input, null);
    }

    private void SetHeld(bool on) => held.SetValue(player.Input, on ? (bool?)true : (bool?)false);
    private void SetSecondary(bool on) => secondary.SetValue(player.Input, on ? (bool?)true : null);

    private IEnumerator Wait(float seconds, string label)
    {
        if (label != phase)
        {
            if (phase != "") Note($"  aim eye from the standing eye over '{phase}': most {eyeDrift * 100f:F1} cm (right, up, ahead {(eyeDriftAt * 100f).ToString("F1")}); camera from the body's eyes most {cameraOff * 100f:F2} cm");
            eyeDrift = 0f; eyeDriftAt = default; cameraOff = 0f;
            phase = label; Note(label);
        }
        float halfway = Time.time + seconds * .5f; bool noted = false;
        for (float until = Time.time + seconds; Time.time < until;)
        {
            if (!noted && Time.time >= halfway) { noted = true; State(label); }
            if (Time.unscaledTime >= hideHudAt) HideHud();
            yield return null;
        }
    }

    // What drives the body now: the held weapon, whether the reference sword table posed it, the bow's draw, where the body is.
    private void State(string label)
    {
        WeaponData weapon = player.ActiveWeapon;
        var body = player.GetComponentInChildren<RemoteWeaponPresentation>(true);
        var ranged = player.GetComponent<Emberdelve.Combat.RangedCombat>();
        string patterns = weapon != null && weapon.swingPatterns != null ? string.Join("/", weapon.swingPatterns.Where(x => x != null).Select(x => x.patternId)) : "";
        Note($"  state at {label}: weapon {(weapon != null ? weapon.weaponId : "none")} [{patterns}], sword table covers it {BodySwordMotion.Covers(weapon)}, "
             + $"posed from the table {(body != null && body.PosedFromTable)} ({(body != null ? body.SwordTracker.State : "")}), drawing {(ranged != null && ranged.IsDrawing)}, charge {(ranged != null ? ranged.Charge : -1f):F2}, "
             + $"position {player.transform.position.ToString("F2")}, primary held input {player.Input.PrimaryHeld}, move input {player.Input.Move}");
    }

    private void HideHud()
    {
        hideHudAt = Time.unscaledTime + 1f;
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.enabled) canvas.enabled = false;
    }

    private void StartRecording(string file, bool withHand = false)
    {
        recording = firstPerson ? new[] { eyes } : new[] { side, front };
        if (withHand) recording = recording.Concat(new[] { hand }).ToArray();
        foreach (Camera camera in recording)
        {
            string view = ViewName(camera);
            var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = file + " " + view; movie.Enabled = true;
            movie.ImageInputSettings = new RenderTextureInputSettings { RenderTexture = camera.targetTexture };
            movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
            movie.CaptureAudio = false; movie.OutputFile = Path.Combine(Output, file + "-" + view).Replace('\\', '/');
            config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
            var recorder = new RecorderController(config); recorder.PrepareRecording();
            if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");
            recorders.Add(recorder);
        }
        stillsFor = file; stillFrame = 0;
        Note("recording " + file);
    }

    private string ViewName(Camera camera) => camera == eyes ? "eyes" : camera == side ? "side" : camera == hand ? "hand" : "front";

    private void StopRecording()
    {
        stillsFor = null;
        foreach (RecorderController recorder in recorders) recorder.StopRecording();
        recorders.Clear();
    }

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[BodySideVideo] " + entry);
    }
}
