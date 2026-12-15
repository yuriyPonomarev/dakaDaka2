// Copied into the review mirror's Assets/Editor by RunPixelFxReview.ps1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DakaDaka.LowPolyTest;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Player;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class PixelFxPlayReview
{
    private const string Pending = "Pixelfx.Review.Pending";
    private const string ExitCode = "Pixelfx.Review.ExitCode";
    private const string ScenePath = "Assets/Emberdelve/Scenes/PixelfxPreview.unity";
    private const string LowPolyScene = "Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity";
    internal static readonly Vector3 LowPolyLook = new Vector3(2.58f, .57f, 8.15f);
    internal static bool IsVoxel => Environment.GetCommandLineArgs().Contains("-pixelFxVoxel");
    internal static bool IsThirdPerson => Environment.GetCommandLineArgs().Contains("-pixelFxThirdPerson");
    internal static bool IsTorchAccents => Environment.GetCommandLineArgs().Contains("-pixelFxTorchAccents");
    internal static bool IsTorch => Environment.GetCommandLineArgs().Contains("-pixelFxTorch");
    internal static bool IsLowPoly => Environment.GetCommandLineArgs().Contains("-pixelFxLowPoly");

    static PixelFxPlayReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.EraseBool(Pending);
            new GameObject("Pixelfx recording").AddComponent<PixelFxPlayReviewRunner>();
        };
        EditorApplication.update += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            int code = SessionState.GetInt(ExitCode, -1);
            if (code < 0) return;
            SessionState.EraseInt(ExitCode);
            EditorApplication.Exit(code);
        };
    }

    public static void Run()
    {
        Require(Application.dataPath.Replace('\\', '/').Equals("D:/DakaDaka_mirrors/review/Assets", StringComparison.OrdinalIgnoreCase),
            "Pixelfx Play Mode recording requires the designated review mirror.");
        _ = Output;
        SessionState.SetBool(Pending, true);
        Application.runInBackground = true;
        if (IsLowPoly || IsTorch || IsThirdPerson || IsTorchAccents)
            StageLowPoly();
        else
            EditorSceneManager.OpenScene(ScenePath);
        var gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        gameView.Show();
        gameView.Focus();
        EditorApplication.EnterPlaymode();
    }

    private static void StageLowPoly()
    {
        Scene crypt = EditorSceneManager.OpenScene(LowPolyScene);
        var walker = Object.FindFirstObjectByType<LowPolyWalker>();
        Require(walker != null && walker.eyes != null, "Missing the LowPolyCrypt first-person rig.");
        Physics.SyncTransforms();
        walker.enabled = false;
        walker.transform.position = Floor(crypt, 2.60f, 5.6f) + Vector3.up * .03f;
        walker.eyes.LookAt(LowPolyLook);
        if (!IsTorchAccents) walker.hands.Find("PixelFx_TorchAccents")?.gameObject.SetActive(false);
        if (IsTorch || IsThirdPerson || IsTorchAccents) return;

        Scene props = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        var roots = props.GetRootGameObjects().ToDictionary(root => root.name);
        Vector3 water = Floor(crypt, 1.43f, 8.04f);
        Vector3 loot = Floor(crypt, 2.58f, 7.72f);
        Vector3 stone = Floor(crypt, 3.73f, 7.96f);
        var placements = new (string Name, Vector3 Position)[]
        {
            ("Shallow puddle", water + Vector3.up * .012f),
            ("Ember coin (preview prop)", loot + Vector3.up * .055f),
            ("PixelFx_Splash", water + Vector3.up * .033f),
            ("PixelFx_PickupFlash", loot + Vector3.up * .48f),
            ("PixelFx_DustCloud", stone + Vector3.up * .045f),
            ("Pixel effects playback", Vector3.zero)
        };
        foreach (var (name, position) in placements)
        {
            GameObject root = roots[name];
            SceneManager.MoveGameObjectToScene(root, crypt);
            root.transform.position = position;
        }
        EditorSceneManager.CloseScene(props, true);
        SceneManager.SetActiveScene(crypt);
    }

    internal static Vector3 Floor(Scene destination, float x, float z)
    {
        Vector3 above = new Vector3(x, .35f, z);
        var hits = Physics.RaycastAll(above, Vector3.down, .6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits.OrderBy(hit => hit.distance))
            if (hit.collider.gameObject.scene == destination && hit.normal.y > .85f)
                return hit.point;
        throw new InvalidOperationException($"No level floor at {x}, {z} in LowPolyCrypt.");
    }

    internal static string Output
    {
        get
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--ember-profile-dir");
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/acceptance")) + Path.DirectorySeparatorChar;
            Require(index >= 0 && index + 1 < args.Length, "Missing isolated profile argument.");
            string profile = Path.GetFullPath(args[index + 1]);
            Require(profile.StartsWith(root, StringComparison.OrdinalIgnoreCase), "Profile must be under the mirror's acceptance Logs.");
            return Path.GetDirectoryName(profile);
        }
    }

    internal static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    internal static void Finish(int code)
    {
        SessionState.SetInt(ExitCode, code);
        EditorApplication.ExitPlaymode();
    }
}

public sealed class PixelFxPlayReviewRunner : MonoBehaviour
{
    private const float TorchPixelsPerMetre = 61f;
    private RecorderController _recorder;
    private string _output;

    private IEnumerator Start()
    {
        _output = PixelFxPlayReview.Output;
        IEnumerator scenario = PixelFxPlayReview.IsThirdPerson ? RecordThirdPersonTorch()
            : PixelFxPlayReview.IsTorchAccents ? RecordTorchAccents()
            : PixelFxPlayReview.IsTorch ? RecordTorch() : Record();
        while (true)
        {
            try
            {
                if (!scenario.MoveNext()) break;
            }
            catch (Exception exception)
            {
                _recorder?.StopRecording();
                File.AppendAllText(Path.Combine(_output, "result.txt"), $"FAIL {exception}\n");
                PixelFxPlayReview.Finish(1);
                yield break;
            }
            yield return scenario.Current;
        }
        PixelFxPlayReview.Finish(0);
    }

    private IEnumerator Record()
    {
        bool lowPoly = PixelFxPlayReview.IsLowPoly;
        if (lowPoly)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        var camera = Camera.main;
        var players = Object.FindObjectsByType<PixelFxPlayer>(FindObjectsSortMode.None).OrderBy(effect => effect.transform.position.x).ToArray();
        PixelFxPlayReview.Require(players.Length == 3 && camera != null && Mathf.Approximately(camera.fieldOfView, 68f), "Expected three effects and the gameplay FOV.");
        var renderers = players.Select(p => p.GetComponent<SpriteRenderer>()).ToArray();
        foreach (var renderer in renderers)
        {
            PixelFxPlayReview.Require(renderer.sprite.texture.filterMode == FilterMode.Point, "Expected a Point atlas.");
            PixelFxPlayReview.Require(renderer.sharedMaterial.shader.isSupported && renderer.sharedMaterial.renderQueue == (int)RenderQueue.Transparent,
                "Expected a supported transparent sprite shader.");
        }

        StartRecording("pixelfx-preview");
        yield return new WaitForSeconds(.32f);
        LogView(camera);

        Vector3 home = camera.transform.position;
        Quaternion homeRotation = camera.transform.rotation;
        ScreenCapture.CaptureScreenshot(Path.Combine(_output, "normal-idle.png"));
        for (int pass = 0; pass < (lowPoly ? 2 : 3); pass++)
        {
            if (pass == 1)
            {
                camera.transform.position = home + (lowPoly ? new Vector3(.38f, 0, -.55f) : new Vector3(.35f, 0, -2f));
                camera.transform.LookAt(lowPoly ? PixelFxPlayReview.LowPolyLook : new Vector3(0, .47f, 3.1f));
            }
            if (pass == 2)
            {
                camera.transform.SetPositionAndRotation(home, homeRotation);
                var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blocker.name = "Opaque depth-test block";
                blocker.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Generated/DungeonSurfaces/World_Stone_Wall.mat");
                blocker.transform.position = Vector3.Lerp(home, players[1].transform.position, .65f);
                blocker.transform.rotation = homeRotation;
                blocker.transform.localScale = new Vector3(.58f, .52f, .14f);
            }

            float stop = Time.time + 4f;
            while (!renderers.All(renderer => renderer.enabled) && Time.time < stop)
                yield return null;
            PixelFxPlayReview.Require(renderers.All(renderer => renderer.enabled), "Three effects did not start together.");
            PixelFxPlayReview.Require(Quaternion.Angle(players[1].transform.rotation, camera.transform.rotation) < .1f,
                "Pickup flash did not face the camera.");
            Log($"pass {pass + 1} at {Time.time:F2}s distances: " + string.Join(", ", players.Select(p => $"{p.name}={Vector3.Distance(p.transform.position, camera.transform.position):F2}m")));
            string label = pass == 0 ? "normal" : pass == 1 ? (lowPoly ? "second-angle" : "far") : "occluded";
            yield return new WaitForSeconds(.07f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, label + "-flash.png"));
            yield return new WaitForSeconds(.21f);
            ScreenCapture.CaptureScreenshot(Path.Combine(_output, label + "-impact.png"));
            Log(string.Join(", ", renderers.Select(renderer => renderer.sprite.name)));
            yield return new WaitForSeconds(2.42f);
            PixelFxPlayReview.Require(renderers.All(renderer => !renderer.enabled), "An effect remained visible after its last frame.");
        }
        _recorder.StopRecording();
        Log("PASS viewport, play/stop, material, texture filtering, billboard, recording completed.");
    }

    private IEnumerator RecordTorchAccents()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var camera = Camera.main;
        var torch = camera.GetComponentsInChildren<LowPolyFlicker>().Single(flicker => flicker.tongues.Length > 0);
        var accents = torch.transform.parent.Find("PixelFx_TorchAccents");
        PixelFxPlayReview.Require(accents != null && accents.TryGetComponent<VoxelTorchLoop>(out _),
            "The saved LowPolyCrypt torch has no accents prefab instance.");
        var mesh = accents.GetComponent<MeshFilter>();
        var nativeFlame = torch.tongues.SelectMany(tongue => tongue.GetComponentsInChildren<MeshRenderer>()).ToArray();
        PixelFxPlayReview.Require(nativeFlame.Length >= 8 && torch.fire.enabled, "The native low-poly flame or light is missing.");
        accents.gameObject.SetActive(false);
        StartRecording("lowpoly-torch-accents");
        yield return new WaitForSeconds(.65f);
        LogView(camera);
        ScreenCapture.CaptureScreenshot(Path.Combine(_output, "original-lowpoly-torch.png"));
        yield return new WaitForSeconds(1.05f);
        accents.gameObject.SetActive(true);
        Vector3 home = camera.transform.position;
        Vector3 baseScale = torch.tongues[0].localScale;
        float switchedAt = Time.time;
        float maxScaleChange = 0f;
        var frames = new HashSet<Mesh>();
        bool captured = false;
        while (Time.time - switchedAt < 6.6f)
        {
            float elapsed = Time.time - switchedAt;
            frames.Add(mesh.sharedMesh);
            maxScaleChange = Mathf.Max(maxScaleChange, Vector3.Distance(baseScale, torch.tongues[0].localScale));
            PixelFxPlayReview.Require(torch.fire.enabled && nativeFlame.All(flame => flame.enabled && flame.gameObject.activeInHierarchy),
                "A native flame or its light was disabled by the accents.");
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 5f, elapsed));
            camera.transform.position = home + new Vector3(.66f, 0, .35f) * turn;
            camera.transform.LookAt(PixelFxPlayReview.LowPolyLook + new Vector3(.55f, .66f, .35f) * turn);
            if (!captured && elapsed >= 1.15f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "lowpoly-torch-accents.png"));
                captured = true;
            }
            yield return null;
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(_output, "lowpoly-torch-accents-second-angle.png"));
        yield return new WaitForEndOfFrame();
        _recorder.StopRecording();
        PixelFxPlayReview.Require(frames.Count >= 30 && maxScaleChange > .01f && captured,
            "The accent loop or original low-poly flicker was not visible.");
        Log($"PASS {nativeFlame.Length} native flame renderers and original torch light active, {frames.Count} distinct accent meshes, original flame scale change {maxScaleChange:F3}.");
    }

    private IEnumerator RecordTorch()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var camera = Camera.main;
        var torch = camera.GetComponentsInChildren<LowPolyFlicker>().Single(flicker => flicker.tongues.Length > 0);
        var head = torch.tongues[0];
        var renderer = new GameObject("Pixelfx flame on the 3D torch").AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(head.parent, false);
        renderer.transform.SetLocalPositionAndRotation(head.localPosition, Quaternion.Euler(0, 0, -7));
        var (sprites, frameEnds) = LoadTorchFrames(renderer);
        int duration = frameEnds[^1];
        PixelFxPlayReview.Require(sprites.Length == 60 && torch.fire.enabled, "Expected the 60-frame torch loop and the original Unity light.");
        renderer.enabled = false;
        StartRecording("pixelfx-torch-3d");
        yield return new WaitForSeconds(.65f);
        LogView(camera);
        ScreenCapture.CaptureScreenshot(Path.Combine(_output, "original-torch.png"));
        yield return new WaitForSeconds(1.45f);
        foreach (var tongue in torch.tongues)
            tongue.gameObject.SetActive(false);
        renderer.enabled = true;

        Vector3 home = camera.transform.position;
        float switchedAt = Time.time;
        bool captured = false;
        while (Time.time - switchedAt < 6.2f)
        {
            float elapsed = Time.time - switchedAt;
            renderer.sprite = TorchFrameAt(elapsed, sprites, frameEnds);
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 5f, elapsed));
            camera.transform.position = home + new Vector3(.66f, 0, .35f) * turn;
            camera.transform.LookAt(PixelFxPlayReview.LowPolyLook + new Vector3(.55f, .66f, .35f) * turn);
            if (!captured && elapsed >= .92f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "pixelfx-torch.png"));
                captured = true;
            }
            yield return null;
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(_output, "pixelfx-torch-second-angle.png"));
        yield return new WaitForEndOfFrame();
        _recorder.StopRecording();
        Log($"PASS {sprites.Length} Point-filtered frames, {duration} ms loop at {TorchPixelsPerMetre} px/m, attached to torch head, original flickering light active.");
    }

    private IEnumerator RecordThirdPersonTorch()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var camera = Camera.main;
        var walker = Object.FindFirstObjectByType<LowPolyWalker>();
        walker.hands.gameObject.SetActive(false);
        var cls = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
        var torchData = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_PitchTorch.asset");
        PixelFxPlayReview.Require(cls != null && cls.characterVisual != null && torchData != null, "Missing Warrior or equipped torch data.");
        Vector3 floor = PixelFxPlayReview.Floor(SceneManager.GetActiveScene(), 2.64f, 6.66f);
        var warrior = new GameObject("Warrior for third-person torch review");
        warrior.transform.position = floor;
        GameObject model = Instantiate(cls.characterVisual, warrior.transform);
        var animator = model.GetComponentInChildren<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Play("Idle", 0, 0f);
        animator.Update(0f);
        var body = warrior.AddComponent<RemoteWeaponPresentation>();
        body.BindBody(warrior.transform, model);
        var eye = floor + Vector3.up * cls.standEyeHeight;
        body.Present(torchData.weaponId, null, null, false, false, 0, default, new SwingFrame(eye, warrior.transform.rotation));
        body.PoseNow();
        var torch = warrior.GetComponentInChildren<HandheldTorchVisual>();
        PixelFxPlayReview.Require(torch != null && torch.flame != null && torch.source.enabled, "The Warrior did not equip the lit gameplay torch.");

        var flame = new GameObject("Pixelfx flame on the Warrior's torch").AddComponent<SpriteRenderer>();
        flame.transform.SetParent(torch.transform, false);
        var socket = torch.flame.localPosition;
        flame.transform.localPosition = socket;
        var (sprites, frameEnds) = LoadTorchFrames(flame);
        foreach (var renderer in torch.flame.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        foreach (var particles in torch.flame.GetComponentsInChildren<ParticleSystem>(true))
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        VoxelTorchLoop volume = null;
        MeshFilter volumeMesh = null;
        if (PixelFxPlayReview.IsVoxel)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Prefabs/VFX/Pixelfx/PixelFx_VoxelTorch.prefab");
            PixelFxPlayReview.Require(prefab != null, "Missing the volumetric torch prefab.");
            volume = Instantiate(prefab, torch.transform).GetComponent<VoxelTorchLoop>();
            volume.transform.localPosition = socket;
            volumeMesh = volume.GetComponent<MeshFilter>();
            PixelFxPlayReview.Require(volumeMesh.sharedMesh != null && volumeMesh.sharedMesh.bounds.size.z > .1f &&
                volume.GetComponent<MeshRenderer>().sharedMaterials.All(material => material.shader.isSupported),
                "Expected a supported URP mesh with depth.");
            volume.gameObject.SetActive(false);
        }

        const float rearYaw = 144f, frontYaw = 38f, radius = 2.28f;
        Vector3 target = floor + new Vector3(.10f, 1.03f, 0f);
        float started = Time.time;
        bool rear = false, side = false, front = false, overhead = false;
        var rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        float gripError = 0f, socketError = 0f;
        var seenVolumeFrames = new HashSet<Mesh>();
        float spriteSeconds = volume != null ? 1.7f : 0f;
        StartRecording(volume != null ? "pixelfx-voxel-torch" : "pixelfx-torch-third-person");
        while (Time.time - started < (volume != null ? 11.1f : 8f) + spriteSeconds)
        {
            float elapsed = Time.time - started;
            float orbitTime = elapsed - spriteSeconds;
            float orbit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.1f, 6.7f, orbitTime));
            float yaw = Mathf.Lerp(rearYaw, frontYaw, orbit) * Mathf.Deg2Rad;
            body.PoseNow(Time.deltaTime);
            Vector3 position = floor + new Vector3(radius * Mathf.Sin(yaw), 1.49f, radius * Mathf.Cos(yaw));
            var look = target;
            if (volume != null && orbitTime >= 7.8f)
            {
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7.8f, 10.1f, orbitTime));
                Vector3 flameHead = volume.transform.position;
                position = Vector3.Lerp(position, flameHead + new Vector3(.23f, 1.12f, .20f), rise);
                look = Vector3.Lerp(look, flameHead + Vector3.up * .15f, rise);
            }
            camera.transform.position = position;
            camera.transform.LookAt(look);
            bool showVolume = volume != null && orbitTime >= 0f;
            if (showVolume)
            {
                if (!volume.gameObject.activeSelf)
                {
                    flame.enabled = false;
                    volume.gameObject.SetActive(true);
                }
                seenVolumeFrames.Add(volumeMesh.sharedMesh);
            }
            else
            {
                Vector3 view = flame.transform.position - camera.transform.position;
                view.y = 0f;
                flame.transform.rotation = Quaternion.LookRotation(view, Vector3.up);
                flame.sprite = TorchFrameAt(elapsed, sprites, frameEnds);
            }
            gripError = Mathf.Max(gripError, Vector3.Distance(torch.transform.position, rightHand.position));
            Transform activeEffect = showVolume ? volume.transform : flame.transform;
            socketError = Mathf.Max(socketError, Vector3.Distance(activeEffect.position, torch.transform.TransformPoint(socket)));
            if (!rear && orbitTime >= .7f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "third-person-rear.png"));
                rear = true;
                LogView(camera);
            }
            if (!side && orbitTime >= 3.9f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "third-person-side.png"));
                side = true;
            }
            if (!front && orbitTime >= 7.15f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "third-person-front.png"));
                front = true;
            }
            if (volume != null && !overhead && orbitTime >= 10.2f)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_output, "flame-overhead.png"));
                overhead = true;
            }
            yield return null;
        }
        _recorder.StopRecording();
        PixelFxPlayReview.Require(gripError < .003f && socketError < .001f && rear && side && front && torch.source.enabled,
            "The third-person grip, flame socket, lighting or recording could not be verified.");
        if (volume != null)
        {
            PixelFxPlayReview.Require(seenVolumeFrames.Count >= 30 && !flame.enabled && overhead,
                "The 3D flame animation or overhead recording was incomplete.");
            ValidateRoundFlame(seenVolumeFrames);
            Log($"Volume displayed {seenVolumeFrames.Count} distinct meshes; max mesh depth {seenVolumeFrames.Max(mesh => mesh.bounds.size.z):F3} m; sprite preview {spriteSeconds:F1} s.");
        }
        Log($"PASS Warrior idle with the gameplay Pitch Torch; {sprites.Length} frames at {TorchPixelsPerMetre} px/m; orbit {rearYaw} to {frontYaw} degrees; max grip error {gripError * 1000f:F2} mm, max flame socket error {socketError * 1000f:F2} mm.");
    }

    private void ValidateRoundFlame(HashSet<Mesh> frames)
    {
        // The builder emits the connected flame first as bands of 24 sides with four vertices per side.
        const int sides = 24, bandSize = sides * 4;
        var points = new List<Vector3>();
        int checkedSections = 0;
        float maxDiameterDifference = 0f, maxRadiusDifference = 0f;
        foreach (var mesh in frames)
        {
            mesh.GetVertices(points);
            int frameSections = 0;
            float previousY = points[0].y;
            for (int band = 0; band + bandSize <= points.Count && Mathf.Approximately(previousY, points[band].y); band += bandSize)
            {
                float y = points[band + 1].y;
                if (y <= previousY) break;
                var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                var high = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                for (int side = 0; side < sides; side++)
                {
                    Vector3 vertex = points[band + side * 4 + 1];
                    PixelFxPlayReview.Require(Mathf.Abs(vertex.y - y) < .00001f, "The flame cross-section is not horizontal.");
                    var at = new Vector2(vertex.x, vertex.z);
                    low = Vector2.Min(low, at);
                    high = Vector2.Max(high, at);
                }
                Vector2 diameter = high - low;
                if (diameter.sqrMagnitude < .000001f) break;
                Vector2 centre = (low + high) * .5f;
                float radius = diameter.x * .5f;
                maxDiameterDifference = Mathf.Max(maxDiameterDifference, Mathf.Abs(diameter.x - diameter.y));
                for (int side = 0; side < sides; side++)
                {
                    Vector3 vertex = points[band + side * 4 + 1];
                    maxRadiusDifference = Mathf.Max(maxRadiusDifference, Mathf.Abs(Vector2.Distance(new Vector2(vertex.x, vertex.z), centre) - radius));
                }
                frameSections++;
                previousY = y;
            }
            PixelFxPlayReview.Require(frameSections >= 15, "Too few circular cross-sections in the connected flame.");
            checkedSections += frameSections;
        }
        PixelFxPlayReview.Require(maxDiameterDifference < .0001f && maxRadiusDifference < .0001f,
            "The flame is not circular in cross-section.");
        Log($"Circular flame: {checkedSections} horizontal sections over {frames.Count} frames; " +
            $"max X/Z diameter difference {maxDiameterDifference * 1000f:F3} mm; max radius difference {maxRadiusDifference * 1000f:F3} mm.");
    }

    private (Sprite[] Sprites, int[] FrameEnds) LoadTorchFrames(SpriteRenderer renderer)
    {
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Generated/Pixelfx/PixelfxSprite.mat");
        PixelFxPlayReview.Require(renderer.sharedMaterial != null && renderer.sharedMaterial.shader.isSupported, "URP sprite material is unavailable.");

        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        PixelFxPlayReview.Require(atlas.LoadImage(File.ReadAllBytes(Path.Combine(_output, "torch-flame.png"))), "Could not decode the torch atlas.");
        atlas.filterMode = FilterMode.Point;
        atlas.wrapMode = TextureWrapMode.Clamp;
        var metadata = JObject.Parse(File.ReadAllText(Path.Combine(_output, "torch-flame.json")));
        var pivot = metadata["meta"]["pixelfx"]["pivot"].Values<float>().ToArray();
        var jsonFrames = metadata["frames"].ToArray();
        var sprites = new Sprite[jsonFrames.Length];
        var frameEnds = new int[sprites.Length];
        int duration = 0;
        for (int i = 0; i < sprites.Length; i++)
        {
            var box = jsonFrames[i]["frame"];
            int w = box.Value<int>("w"), h = box.Value<int>("h");
            var rect = new Rect(box.Value<int>("x"), atlas.height - box.Value<int>("y") - h, w, h);
            sprites[i] = Sprite.Create(atlas, rect, new Vector2(pivot[0] / w, 1f - pivot[1] / h), TorchPixelsPerMetre, 0, SpriteMeshType.FullRect);
            duration += jsonFrames[i].Value<int>("duration");
            frameEnds[i] = duration;
        }
        PixelFxPlayReview.Require(sprites.Length == 60 && duration > 0, "Expected the 60-frame torch loop.");
        return (sprites, frameEnds);
    }

    private static Sprite TorchFrameAt(float elapsed, Sprite[] sprites, int[] frameEnds)
    {
        int phase = Mathf.FloorToInt(elapsed * 1000f) % frameEnds[^1];
        int frame = Array.BinarySearch(frameEnds, phase);
        return sprites[frame < 0 ? ~frame : frame + 1];
    }

    private void StartRecording(string filename)
    {
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = filename;
        movie.Enabled = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
        movie.EncoderSettings = new CoreEncoderSettings { Codec = CoreEncoderSettings.OutputCodec.MP4, EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High };
        movie.CaptureAudio = true;
        movie.OutputFile = Path.Combine(_output, filename).Replace('\\', '/');
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRate = 30;
        settings.CapFrameRate = true;
        _recorder = new RecorderController(settings);
        _recorder.PrepareRecording();
        PixelFxPlayReview.Require(_recorder.StartRecording(), "Recorder failed to start.");
    }

    private void LogView(Camera camera)
    {
        Log($"Scene {SceneManager.GetActiveScene().path}, Unity {Application.unityVersion}, {Application.platform}, target {EditorUserBuildSettings.activeBuildTarget}, GPU {SystemInfo.graphicsDeviceType}, pipeline {GraphicsSettings.currentRenderPipeline.name}, viewport {Screen.width}x{Screen.height}, FOV {camera.fieldOfView}");
    }

    private void Log(string message) => File.AppendAllText(Path.Combine(_output, "result.txt"), message + Environment.NewLine);
}
