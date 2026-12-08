// Mirror-only Play review of first person as the body seen from its eyes (owner rule, 7 Dec 2026: "the only difference between
// first and third person is the camera's position"). Copy into a mirror's Assets/Editor, then launch Unity on that mirror with
//   -executeMethod BodyFirstPersonReview.Run --ember-profile-dir <mirror>/Logs/acceptance/body-first-person/profile
// and DAKADAKA_TESTKIT=off. The Editor exits when done (exit code 1 on a failure; the reason is in play-log.txt).
// On the default map, monsters switched off, the local player as archer (rest, full draw, release, looking down) and as warrior
// (rest, a strike, the guard): the game camera is recorded at 30 Hz, and at each pose a still is taken from the game camera and
// from two cameras outside (beside and in front of the body), so both views of the same moment sit side by side.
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
public static class BodyFirstPersonReview
{
    private const string Pending = "DakaDaka.BodyFirstPersonReview.Pending", ExitCode = "DakaDaka.BodyFirstPersonReview.Exit";
    public const string Output = "Logs/acceptance/body-first-person-20261207";

    static BodyFirstPersonReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            var root = new GameObject("BodyFirstPersonReview");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<BodyFirstPersonReviewRunner>();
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
public sealed class BodyFirstPersonReviewRunner : MonoBehaviour
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static string Output => Path.GetFullPath(BodyFirstPersonReview.Output);
    private readonly List<string> log = new List<string>();
    private RecorderController recorder;
    private PlayerRig player;
    private RunDirector director;
    private Camera outside;
    private RenderTexture target;
    private PropertyInfo held, secondary;
    private float hideHudAt;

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
                recorder?.StopRecording();
                Note("FAIL " + ex);
                Directory.CreateDirectory(Output);
                File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
                BodyFirstPersonReview.Finish(false);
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
        held = typeof(EmberdelveInput).GetProperty("PrimaryHeldOverride", Any) ?? throw new InvalidOperationException("no primary held override");
        secondary = typeof(EmberdelveInput).GetProperty("SecondaryHeldOverride", Any) ?? throw new InvalidOperationException("no secondary held override");
        target = new RenderTexture(960, 960, 24);
        outside = new GameObject("OutsideCamera").AddComponent<Camera>();
        outside.enabled = false; outside.fieldOfView = 30f; outside.nearClipPlane = .05f; outside.targetTexture = target;
        HideHud();
        Note("body view enabled: " + BodyFirstPersonView.Enabled + ", class " + (player.Class != null ? player.Class.classId : "none"));

        StartRecording("body-first-person");
        yield return AsClass("Assets/Emberdelve/Data/Class_Archer.asset", "archer");
        yield return Wait(1.5f);
        player.Look.ApplyPitch(0f);
        yield return Wait(.5f);
        yield return Stills("archer-rest");
        SetHeld(true);
        yield return Wait(1.8f);
        yield return Stills("archer-draw");
        yield return Release();
        yield return Wait(1.0f);
        player.Look.ApplyPitch(45f);
        yield return Wait(.6f);
        yield return Stills("archer-look-down");
        player.Look.ApplyPitch(0f);

        yield return AsClass("Assets/Emberdelve/Data/Class_Warrior.asset", "warrior");
        yield return Wait(1.5f);
        yield return Stills("warrior-rest");
        SetHeld(true);
        yield return Wait(.35f);
        yield return Stills("warrior-strike");
        yield return Release();
        yield return Wait(1.2f);
        SetSecondary(true);
        yield return Wait(.8f);
        yield return Stills("warrior-guard");
        SetSecondary(false);
        yield return Wait(1f);

        recorder.StopRecording(); recorder = null;
        File.WriteAllLines(Path.Combine(Output, "play-log.txt"), log);
        BodyFirstPersonReview.Finish(true);
    }

    private IEnumerator AsClass(string path, string label)
    {
        var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(path) ?? throw new InvalidOperationException("no class " + path);
        player.ApplyClass(data, director.Config);
        Note("class " + label);
        yield return null;
    }

    // The release edge for one frame, then the real reading again.
    private IEnumerator Release()
    {
        PropertyInfo released = typeof(EmberdelveInput).GetProperty("PrimaryReleasedOverride", Any);
        SetHeld(false);
        released?.SetValue(player.Input, (bool?)true);
        yield return null;
        released?.SetValue(player.Input, null);
        held.SetValue(player.Input, null);
    }

    private void SetHeld(bool on) => held.SetValue(player.Input, on ? (bool?)true : (bool?)false);
    private void SetSecondary(bool on) => secondary.SetValue(player.Input, on ? (bool?)true : null);

    private IEnumerator Wait(float seconds)
    {
        for (float until = Time.time + seconds; Time.time < until;)
        {
            if (Time.unscaledTime >= hideHudAt) HideHud();
            yield return null;
        }
    }

    // The game camera's frame (with the body view's eye) and the body from beside and from in front, at the same moment.
    private IEnumerator Stills(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(Output, name + "-game.png"));
        // The outside views in the next frame, with the head drawn (the skin follows its bone only in a frame's own update).
        var keep = player.GetComponent<BodyFirstPersonView>();
        if (keep != null) keep.KeepHead = true;
        float wasScale = Time.timeScale; Time.timeScale = 0f;
        yield return null;
        yield return new WaitForEndOfFrame();
        Transform body = player.transform;
        Vector3 chest = body.position + Vector3.up * 1.35f;
        Shoot(name + "-side", chest + body.right * -2.0f + body.forward * .4f + Vector3.up * .15f, chest + body.forward * .3f);
        Shoot(name + "-front", chest + body.forward * 2.2f + body.right * .5f + Vector3.up * .2f, chest);
        var view = player.GetComponent<BodyFirstPersonView>();
        Camera camera = player.Look.AimTransform.GetComponent<Camera>();
        var eyeView = camera != null ? camera.GetComponent<CombatEyeView>() : null;
        Planes(name, camera, eyeView);
        if (keep != null) keep.KeepHead = false;
        Time.timeScale = wasScale;
        string eye = view != null && view.TryEye(out Vector3 e) ? (e - body.position).ToString("F3") : "none";
        Note(name + ": body eye from feet " + eye + ", camera from feet " + (camera != null ? (camera.transform.position - body.position).ToString("F3") : "none")
             + ", eye offset " + (eyeView != null ? eyeView.Offset.ToString("F3") : "none")
             + ", camera-rig renderers hidden this frame " + (view != null ? view.Hidden : -1) + ", still drawn " + (view != null ? view.StillDrawn() : -1)
             + ", camera parent " + (camera != null && camera.transform.parent != null ? camera.transform.parent.name : "none")
             + ", arms under " + (player.Loadout != null && player.Loadout.Arms != null && player.Loadout.Arms.transform.parent != null ? player.Loadout.Arms.transform.parent.name : "none"));
        yield return null;
    }

    // The head drawn again and the camera marked, seen square from the front, the side and above (orthographic): red is the
    // rendered eye (camera plus the body view's offset), blue the camera transform, yellow the view direction from the eye.
    private void Planes(string name, Camera camera, CombatEyeView eyeView)
    {
        if (camera == null) return;
        var view = player.GetComponent<BodyFirstPersonView>();
        Transform head = view != null ? view.Head : null;
        Vector3 folded = head != null ? head.localScale : Vector3.one;
        int headRenderers = 0, headDrawn = 0;
        if (head != null)
            foreach (SkinnedMeshRenderer skin in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (Array.IndexOf(skin.bones, head) >= 0) { headRenderers++; if (skin.enabled && skin.gameObject.activeInHierarchy && skin.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) headDrawn++; }
        Note(name + ": head scale folded " + folded.ToString("F4") + " unfolded " + (head != null ? head.localScale.ToString("F4") : "none")
             + ", renderers skinned to the head " + headRenderers + ", drawn " + headDrawn);
        Vector3 eye = camera.transform.position + camera.transform.rotation * (eyeView != null ? eyeView.Offset : Vector3.zero);
        var marks = new List<GameObject>
        {
            Mark(PrimitiveType.Sphere, eye, Quaternion.identity, Vector3.one * .03f, Color.red),
            Mark(PrimitiveType.Sphere, camera.transform.position, Quaternion.identity, Vector3.one * .03f, Color.blue),
            Mark(PrimitiveType.Cube, eye + camera.transform.forward * .2f, camera.transform.rotation, new Vector3(.006f, .006f, .4f), Color.yellow),
        };
        Transform body = player.transform;
        bool wasOrtho = outside.orthographic; float wasSize = outside.orthographicSize;
        outside.orthographic = true;
        foreach (var (label, size, centre) in new[] { ("head", .32f, eye + Vector3.down * .08f), ("body", 1.05f, body.position + Vector3.up * .95f) })
        {
            outside.orthographicSize = size;
            Shoot(name + "-" + label + "-front", centre + body.forward * 3f, centre);
            Shoot(name + "-" + label + "-left", centre - body.right * 3f, centre);
            Shoot(name + "-" + label + "-top", centre + Vector3.up * 3f, centre, body.forward);
        }
        outside.orthographic = wasOrtho; outside.orthographicSize = wasSize;
        foreach (GameObject mark in marks) Object.DestroyImmediate(mark);
        Vector3 headTop = head != null ? head.position - body.position : Vector3.zero;
        Note(name + ": head bone from feet " + headTop.ToString("F3") + ", rendered eye from feet " + (eye - body.position).ToString("F3")
             + ", eye in head-bone frame " + (head != null ? head.InverseTransformPoint(eye).ToString("F3") : "none")
             + ", head lossy scale " + (head != null ? head.lossyScale.y.ToString("F3") : "none") + ", bind: " + (view != null ? view.BindNote : ""));
    }

    private static GameObject Mark(PrimitiveType type, Vector3 at, Quaternion turn, Vector3 size, Color colour)
    {
        GameObject mark = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(mark.GetComponent<Collider>());
        mark.transform.SetPositionAndRotation(at, turn);
        mark.transform.localScale = size;
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = colour };
        material.SetColor("_BaseColor", colour);
        mark.GetComponent<Renderer>().sharedMaterial = material;
        return mark;
    }

    private void Shoot(string name, Vector3 from, Vector3 at, Vector3? up = null)
    {
        outside.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, up ?? Vector3.up));
        outside.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(Output, name + ".png"), image.EncodeToPNG());
        Object.Destroy(image);
    }

    private void HideHud()
    {
        hideHudAt = Time.unscaledTime + 1f;
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.enabled) canvas.enabled = false;
    }

    private void StartRecording(string file)
    {
        var config = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Body first person"; movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = false; movie.OutputFile = Path.Combine(Output, file).Replace('\\', '/');
        config.AddRecorderSettings(movie); config.SetRecordModeToManual(); config.FrameRate = 30; config.CapFrameRate = true;
        recorder = new RecorderController(config); recorder.PrepareRecording();
        if (!recorder.StartRecording()) throw new InvalidOperationException("recorder did not start");
        Note("recording");
    }

    private void Note(string line)
    {
        string entry = $"{Time.time:F2} {line}";
        log.Add(entry);
        Debug.Log("[BodyFPReview] " + entry);
    }
}
