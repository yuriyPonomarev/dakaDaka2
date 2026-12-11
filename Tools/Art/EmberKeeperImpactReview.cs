// Mirror-only Game View review. Copy this file to Assets/Editor on the isolated review mirror.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DakaDaka.CryptDemo;
using Emberdelve.Art;
using Emberdelve.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class EmberKeeperImpactReview
{
    const string Pending = "EmberKeeperImpact.Pending", Done = "EmberKeeperImpact.Done", ExitCode = "EmberKeeperImpact.Exit";
    const string Scene = "Assets/Emberdelve/Scenes/Emberdelve_ModularCrypts.unity";

    static EmberKeeperImpactReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Pending, false))
            {
                SessionState.SetBool(Pending, false);
                new GameObject("Ember Keeper impact review").AddComponent<EmberKeeperImpactRunner>();
            }
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Done, false))
            {
                SessionState.SetBool(Done, false);
                EditorApplication.delayCall += () => EditorApplication.Exit(SessionState.GetInt(ExitCode, 1));
            }
        };
    }

    internal static string Arg(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, key);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    internal static string Output()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (!string.Equals(root.TrimEnd('/','\\'), Path.GetFullPath("D:/DakaDaka_mirrors/review"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the impact capture on the review mirror.");
        string profile = Arg("--ember-profile-dir");
        string acceptance = Path.GetFullPath(Path.Combine(root, "Logs/acceptance")) + Path.DirectorySeparatorChar;
        if (string.IsNullOrEmpty(profile)) throw new InvalidOperationException("Missing isolated profile argument.");
        string folder = Path.GetDirectoryName(Path.GetFullPath(profile));
        if (folder == null || !folder.StartsWith(acceptance, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The capture requires its own mirror Logs/acceptance run directory and profile.");
        return Path.Combine(folder, "ember-keeper-impact");
    }

    public static void Run()
    {
        string path = Output();
        if (Directory.Exists(path)) throw new IOException("Impact evidence already exists: " + path);
        Directory.CreateDirectory(path);
        var scene = EditorSceneManager.OpenScene(Scene);
        var map = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MiniMapAssembler>(true)).Single();
        map.seed = 11;
        var view = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true));
        view.Show(); view.Focus();
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    internal static void Finish(bool ok)
    {
        SessionState.SetInt(ExitCode, ok ? 0 : 1);
        SessionState.SetBool(Done, true);
        EditorApplication.ExitPlaymode();
    }
}

[DefaultExecutionOrder(32000)]
public sealed class EmberKeeperImpactRunner : MonoBehaviour
{
    static readonly Vector3 Stop = new(57.038f, 1.387f, 18.773f);
    static readonly Vector3 Feet = new(57.064f, .030f, 18.386f);
    const string Model = "Assets/Emberdelve/Art/Models/Original/EmberKeeper/EmberKeeperFireball.prefab";
    readonly List<string> report = new();
    readonly Dictionary<string, Color32[]> frames = new();
    Camera view;
    PlayerRig player;
    EmberKeeperFireball burst;
    Vector3 eye;
    Quaternion rotation;
    bool lockPose;
    string folder;

    IEnumerator Start()
    {
        folder = EmberKeeperImpactReview.Output();
        var run = Capture();
        Exception error = null;
        while (true)
        {
            bool more = false;
            try { more = run.MoveNext(); }
            catch (Exception e) { error = e; }
            if (!more || error != null) break;
            yield return run.Current;
        }
        lockPose = false;
        Time.timeScale = 1f;
        if (error != null) { Debug.LogException(error); report.Add(error.ToString()); }
        File.WriteAllLines(Path.Combine(folder, "result.txt"), report);
        EmberKeeperImpactReview.Finish(error == null);
    }

    void LateUpdate()
    {
        if (!lockPose) return;
        player.transform.SetPositionAndRotation(Feet, Quaternion.Euler(0, -134, 0));
        view.transform.SetPositionAndRotation(eye, rotation);
    }

    IEnumerator Capture()
    {
        float deadline = Time.realtimeSinceStartup + 40;
        MiniMapAssembler map;
        do
        {
            yield return null;
            map = Object.FindFirstObjectByType<MiniMapAssembler>();
            view = Camera.main;
            player = view ? view.GetComponentInParent<PlayerRig>() : null;
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("No assembled seed-11 raid with its local player camera.");
        } while (!player || map == null || map.Plan == null || !map.raidHosted);
        if (map.Plan.seed != 11) throw new InvalidOperationException("Unexpected seed " + map.Plan.seed);

        // These are the last server body position/yaw before serials 43, 47 and 49. The NetPlayer prefab supplies the
        // standing pivot. The original client did not record its eye position, bob or pitch for these frames.
        eye = Feet + Vector3.up * 1.66f;
        float pitch = float.Parse(EmberKeeperImpactReview.Arg("-impactPitch") ?? "0", CultureInfo.InvariantCulture);
        rotation = Quaternion.Euler(pitch, -134, 0);
        lockPose = true;
        LateUpdate();
        Physics.SyncTransforms();
        yield return null;
        string weapon = player.ActiveWeapon ? player.ActiveWeapon.weaponId : "(none)";
        report.Add($"seed=11 serials=43,47,49 feet={Feet:F3} eye={eye:F3} yaw=-134 pitch={pitch} stop={Stop:F3} distance={Vector3.Distance(eye, Stop):F3} m");
        report.Add($"camera={view.name} fov={view.fieldOfView} near={view.nearClipPlane} activeWeapon={weapon} GameView={Screen.width}x{Screen.height}. Standing eye and pitch are reconstructed.");
        if (Mathf.Abs(view.fieldOfView - 68) > .25f || Mathf.Abs(view.nearClipPlane - .05f) > .005f)
            throw new InvalidOperationException("Review camera optics differ from the recorded NetPlayer prefab.");

        Renderer[] body = player.GetComponentsInChildren<Renderer>(true);
        var instance = Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model), Stop, Quaternion.identity);
        burst = instance.GetComponent<EmberKeeperFireball>();
        ((Emberdelve.Combat.IProjectileBurst)burst).Burst(Stop, true);
        if (!burst.Bursting || burst.ContactOnGround) throw new InvalidOperationException("Expected full body-impact burst.");
        var opacity = instance.GetComponent<EmberKeeperImpactVisibility>();
        if (!opacity) throw new InvalidOperationException("Body impact did not enable the camera opacity adjustment.");
        var animator = burst.animator;
        var clip = animator.runtimeAnimatorController.animationClips.Distinct().Single(x => x.name.EndsWith("Explode", StringComparison.OrdinalIgnoreCase));
        var meshes = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var activeMeshes = meshes.Where(x => x.enabled && x.gameObject.activeInHierarchy).ToArray();
        if (activeMeshes.Length == 0 || !burst.glow || burst.groundOnly.Any(x => x && x.enabled))
            throw new InvalidOperationException("Unexpected body-impact renderer groups.");
        var bones = meshes.SelectMany(m => m.bones).Where(b => b).Distinct().ToArray();
        var chosen = bones.Where(b => new[] { "Flash", "Glare", "Blast", "Blaze" }.Contains(b.name)).ToArray();
        if (chosen.Length != 4) throw new InvalidOperationException("Fireball clip is missing one of its four named shell bones.");
        report.Add($"clip={clip.name} seconds={clip.length:F3}; visible fire meshes={string.Join(",", activeMeshes.Select(x => x.name))}; player renderers={body.Count(x=>x.enabled && !x.forceRenderingOff && x.gameObject.activeInHierarchy)}");
        animator.enabled = false;
        burst.enabled = false;
        Time.timeScale = 0f;
        var forced = body.Concat<Renderer>(meshes).Distinct().ToDictionary(r => r, r => r.forceRenderingOff);
        Camera observer = ObserverCamera();
        string[] closeGroups = { "normal", "repeat", "original-opacity", "no-projectile-mesh", "no-glow", "no-body-weapon", "no-flash-halo", "no-fire-shells", "no-flames", "no-projectile" };
        bool isolateBall = Environment.GetCommandLineArgs().Contains("-impactBall");
        bool allSlots = Environment.GetCommandLineArgs().Contains("-impactSlots");
        var originals = activeMeshes.ToDictionary(r => r, r => r.sharedMesh);
        var variants = new Dictionary<(SkinnedMeshRenderer, string), Mesh>();
        if (isolateBall || allSlots)
        {
            foreach (var renderer in activeMeshes)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i]) continue;
                    string slot = materials[i].name;
                    if (!allSlots && slot != "BallLightningCore" && slot != "BallLightningArcs") continue;
                    Mesh clone = Instantiate(renderer.sharedMesh);
                    var sub = clone.GetSubMesh(i);
                    report.Add($"isolated material {slot} renderer={renderer.name} slot={i} triangles={sub.indexCount / 3}");
                    sub.indexCount = 0;
                    clone.SetSubMesh(i, sub, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
                    variants.Add((renderer, slot), clone);
                }
            }
        }
        foreach (var sample in new[] { (.07f, false), (.22f, false), (.40f, false), (.75f, false), (1.30f, false), (.22f, true), (.40f, true) })
        {
            var (phase, outside) = sample;
            observer.enabled = outside;
            Camera activeCamera = outside ? observer : view;
            var groups = outside ? new[] { "normal", "repeat", "original-opacity", "no-projectile-mesh" } : closeGroups;
            if (isolateBall && Mathf.Approximately(phase, .22f))
                groups = groups.Concat(new[] { "no-ball-bone", "no-flight-core", "no-flight-arcs" }).ToArray();
            if (allSlots && Mathf.Approximately(phase, .22f))
                groups = groups.Concat(variants.Keys.Select(k => "omit-" + k.Item2).Distinct()).ToArray();
            string tag = (outside ? "observer-" : "") + Mathf.RoundToInt(phase * 1000).ToString("0000");
            clip.SampleAnimation(animator.gameObject, phase);
            burst.ApplyGlow();
            bool lightOn = burst.glow.enabled;
            var scales = bones.ToDictionary(b => b, b => b.localScale);
            string csv = Path.Combine(folder, tag + "-depth.csv");
            File.WriteAllText(csv, "group,renderer,min_eye_z_m,max_eye_z_m,nondegenerate_triangles,triangles_crossing_near\n");
            frames.Clear();
            foreach (string group in groups)
            {
                opacity.enabled = group != "original-opacity";
                foreach (var kv in forced) kv.Key.forceRenderingOff = kv.Value;
                foreach (var kv in scales) kv.Key.localScale = kv.Value;
                foreach (var entry in originals) entry.Key.sharedMesh = entry.Value;
                if (group == "no-ball-bone") bones.Single(b => b.name == "Ball").localScale = Vector3.zero;
                string materialSlot = group == "no-flight-core" ? "BallLightningCore" : group == "no-flight-arcs" ? "BallLightningArcs" : null;
                if (group.StartsWith("omit-", StringComparison.Ordinal)) materialSlot = group.Substring(5);
                if (materialSlot != null)
                {
                    if (!variants.Keys.Any(k => k.Item2 == materialSlot)) throw new InvalidOperationException("Missing flight slot " + materialSlot);
                    foreach (var entry in variants)
                        if (entry.Key.Item2 == materialSlot) entry.Key.Item1.sharedMesh = entry.Value;
                }
                burst.glow.enabled = lightOn && group != "no-glow" && group != "no-projectile";
                if (group == "no-body-weapon") foreach (Renderer r in body) r.forceRenderingOff = true;
                if (group == "no-projectile-mesh" || group == "no-projectile") foreach (Renderer r in meshes) r.forceRenderingOff = true;
                foreach (Transform b in bones)
                    if ((group == "no-flash-halo" && (b.name=="Flash" || b.name=="Glare")) ||
                        (group == "no-fire-shells" && (b.name=="Blast" || b.name=="Blaze")) ||
                        (group == "no-flames" && b.name.StartsWith("Flame_",StringComparison.Ordinal)))
                        b.localScale = Vector3.zero;
                if (group == "normal" && Mathf.Approximately(phase, .22f)
                    && Environment.GetCommandLineArgs().Contains("-impactFlightFloorControls"))
                    yield return CaptureCameraRestoration(activeMeshes, observer, outside);
                else
                {
                    yield return null;
                    yield return new WaitForEndOfFrame();
                }
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot == null || shot.width != Screen.width || shot.height != Screen.height)
                    throw new InvalidOperationException("Full Game View capture failed.");
                if (allSlots && !outside && Mathf.Approximately(phase, .22f) && group == "normal")
                    foreach (var skin in activeMeshes) ProbeFacetRay(skin, activeCamera);
                File.WriteAllBytes(Path.Combine(folder, tag+"-"+group+".png"), shot.EncodeToPNG());
                frames[group] = shot.GetPixels32();
                Destroy(shot);
                foreach (var skin in activeMeshes.Where(r => !r.forceRenderingOff)) AppendDepth(csv, group, skin, activeCamera);
            }
            var normal=frames["normal"]; var repeat=frames["repeat"];
            foreach (string group in groups.Skip(1))
            {
                var image = frames[group]; int count=0; long sum=0;
                for (int i=0;i<normal.Length;i++)
                {
                    int delta=Difference(normal[i],image[i]), noise=Difference(normal[i],repeat[i]);
                    if (delta>=12 && (group=="repeat" || delta>noise+3)) count++;
                    sum+=delta;
                }
                report.Add($"{tag} {group} changed={count}/{normal.Length} ({100d*count/normal.Length:F3}%) meanMaxRGB={sum/(double)normal.Length:F3}");
            }
            var bare = frames["no-projectile-mesh"];
            var original = frames["original-opacity"];
            long nowMesh = 0, oldMesh = 0, noiseSum = 0;
            int visibleNow = 0, visibleOld = 0;
            for (int i = 0; i < normal.Length; i++)
            {
                int noise = Difference(normal[i], repeat[i]);
                int now = Difference(normal[i], bare[i]), old = Difference(original[i], bare[i]);
                if (now >= 12 && now > noise + 3) visibleNow++;
                if (old >= 12 && old > noise + 3) visibleOld++;
                nowMesh += now; oldMesh += old; noiseSum += noise;
            }
            report.Add($"{tag} opaque-baseline/current vs mesh-off: pixels {visibleOld}/{visibleNow} of {normal.Length}, meanMaxRGB {oldMesh/(double)normal.Length:F3}/{nowMesh/(double)normal.Length:F3}, repeat noise {noiseSum/(double)normal.Length:F3}");
            if (outside && (visibleOld < 1000 || visibleNow < 1000))
                throw new InvalidOperationException("Observer does not resolve the burst in the mesh-off control.");
            foreach (var kv in scales) kv.Key.localScale=kv.Value;
            foreach (var kv in forced) kv.Key.forceRenderingOff=kv.Value;
            burst.glow.enabled=lightOn;
        }
        foreach (var entry in originals) entry.Key.sharedMesh = entry.Value;
        foreach (var clone in variants.Values) Destroy(clone);
        observer.enabled = false;
        Destroy(observer.gameObject);
        if (Environment.GetCommandLineArgs().Contains("-impactFlightFloorControls"))
        {
            Destroy(instance);
            yield return null;
            yield return CaptureFlightAndFloor();
        }
        report.Add("Depth is camera-space z of baked visual triangles, including back faces. Screen share comes from the full Game View A/B; its repeat frame estimates capture noise.");
    }

    IEnumerator CaptureCameraRestoration(SkinnedMeshRenderer[] meshes, Camera observer, bool outside)
    {
        var skin = meshes.Single(r => r.sharedMaterials.Any(m => m && m.name == "LiveCoal"));
        int slot = Array.FindIndex(skin.sharedMaterials, m => m && m.name == "LiveCoal");
        var original = skin.sharedMaterials[slot];
        int tint = Shader.PropertyToID("_BaseColor");
        var baseline = new MaterialPropertyBlock();
        var current = new MaterialPropertyBlock();
        skin.GetPropertyBlock(baseline, slot);
        bool beganNear = false, beganObserver = false, restorationOK = true;
        void Begin(UnityEngine.Rendering.ScriptableRenderContext context, Camera camera)
        {
            if (camera != view && camera != observer) return;
            bool native = skin.sharedMaterials[slot] == original;
            if (camera == view) beganNear |= !native;
            else { beganObserver = true; restorationOK &= native; }
        }
        void End(UnityEngine.Rendering.ScriptableRenderContext context, Camera camera)
        {
            if (camera != view && camera != observer) return;
            skin.GetPropertyBlock(current, slot);
            restorationOK &= skin.sharedMaterials[slot] == original && baseline.isEmpty == current.isEmpty
                && baseline.HasColor(tint) == current.HasColor(tint) && baseline.GetColor(tint) == current.GetColor(tint);
        }
        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Begin;
        UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += End;
        try
        {
            yield return null;
            yield return new WaitForEndOfFrame();
        }
        finally
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Begin;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= End;
        }
        report.Add($"0220 camera-restoration observer={outside} near-fade={beganNear} observer-rendered={beganObserver} restored={restorationOK}");
        if (!restorationOK || !beganNear || (outside && !beganObserver))
            throw new InvalidOperationException("LiveCoal camera scope could not be verified.");
    }

    IEnumerator CaptureFlightAndFloor()
    {
        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        Vector3 forward = rotation * Vector3.forward;
        Vector3 floor = default;
        bool found = false;
        for (float distance = 1.4f; distance <= 4.0f; distance += .35f)
        {
            Vector3 center = eye + forward * distance;
            if (!Physics.Raycast(center + Vector3.up * .5f, Vector3.down, out var down, 3f, level,
                    QueryTriggerInteraction.Ignore) || down.normal.y < .8f) continue;
            Vector3 direction = down.point + Vector3.up * .25f - eye;
            if (Physics.SphereCast(eye, .12f, direction.normalized, out _, direction.magnitude, level,
                    QueryTriggerInteraction.Ignore)) continue;
            floor = down.point + Vector3.up * .12f;
            found = true;
            break;
        }
        if (!found) throw new InvalidOperationException("No supported, visible floor for the fireball control.");
        var weapon = AssetDatabase.LoadAssetAtPath<Emberdelve.Data.WeaponData>(
            "Assets/Emberdelve/Resources/Emberdelve/NetWeapons/Weapon_EmberKeeperFireball.asset");
        var projectile = Emberdelve.Combat.ProjectileVisual.SpawnArrow(eye + .8f * forward, floor, weapon, authorityDriven: true);
        if (!projectile) throw new InvalidOperationException("The normal projectile presentation could not start.");
        var model = projectile.GetComponent<EmberKeeperFireball>();
        if (!model || model.GetComponent<EmberKeeperImpactVisibility>())
            throw new InvalidOperationException("Flight unexpectedly has a body-impact camera effect.");
        var clips = model.animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
        var flight = clips.Single(x => x.name.EndsWith("Flight", StringComparison.OrdinalIgnoreCase));
        var explode = clips.Single(x => x.name.EndsWith("Explode", StringComparison.OrdinalIgnoreCase));
        Quaternion raidRotation = rotation;
        var air = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Fireball | air");
        Mesh original = air.sharedMesh;
        Mesh noCore = Instantiate(original);
        var materials = air.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i].name != "BallLightningCore" && materials[i].name != "BallLightningArcs") continue;
            var sub = noCore.GetSubMesh(i);
            sub.indexCount = 0;
            noCore.SetSubMesh(i, sub, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        }
        projectile.MoveAuthoritative(eye + forward * 1.15f - Vector3.up * .12f, forward);
        flight.SampleAnimation(model.animator.gameObject, .10f);
        model.ApplyGlow();
        if (model.Bursting || !model.glow.enabled) throw new InvalidOperationException("The flight model has no normal glow.");
        yield return CaptureControl("flight", group => air.sharedMesh = group == 2 ? noCore : original);
        air.sharedMesh = original;
        Destroy(noCore);

        projectile.FinishAuthoritative(floor);
        if (!model.Bursting || !model.ContactOnGround || model.GetComponent<EmberKeeperImpactVisibility>()
            || !model.groundOnly.Any(r => r && r.enabled))
            throw new InvalidOperationException("The normal floor contact did not keep its ground-only burst.");
        rotation = Quaternion.LookRotation(floor - eye);
        explode.SampleAnimation(model.animator.gameObject, .22f);
        model.ApplyGlow();
        if (!model.glow.enabled) throw new InvalidOperationException("The floor burst has no normal glow.");
        var sparks = air.bones.Where(b => b && b.name.StartsWith("Spark_", StringComparison.Ordinal))
            .ToDictionary(b => b, b => b.localScale);
        if (sparks.Count == 0) throw new InvalidOperationException("No authored spark bones in the floor burst.");
        yield return CaptureControl("floor", group =>
        {
            foreach (var spark in sparks) spark.Key.localScale = group == 2 ? Vector3.zero : spark.Value;
        });
        rotation = raidRotation;
        report.Add("Controls render the real authority-driven projectile prefab, Flight core and arcs, and floor burst sparks. Combat authority is not simulated in this visual control.");
        Destroy(model.gameObject);
    }

    IEnumerator CaptureControl(string name, Action<int> setVariant)
    {
        var buffers = new Color32[3][];
        string[] labels = { "normal", "repeat", "omit-visible-feature" };
        for (int group = 0; group < labels.Length; group++)
        {
            setVariant(group);
            yield return null;
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            if (!shot || shot.width != Screen.width || shot.height != Screen.height)
                throw new InvalidOperationException("Expected a full-screen visual control.");
            File.WriteAllBytes(Path.Combine(folder, name + "-" + labels[group] + ".png"), shot.EncodeToPNG());
            buffers[group] = shot.GetPixels32();
            Destroy(shot);
        }
        setVariant(0);
        int visible = 0;
        for (int i = 0; i < buffers[0].Length; i++)
        {
            int signal = Difference(buffers[0][i], buffers[2][i]);
            if (signal >= 12 && signal > Difference(buffers[0][i], buffers[1][i]) + 3) visible++;
        }
        report.Add($"{name} visible feature={visible}/{buffers[0].Length} pixels (relative to a repeat and an omitted-feature capture)");
        if (visible == 0) throw new InvalidOperationException("The " + name + " capture did not resolve its intended feature.");
    }

    static int Difference(Color32 a, Color32 b)
        => Mathf.Max(Mathf.Abs(a.r-b.r), Mathf.Max(Mathf.Abs(a.g-b.g), Mathf.Abs(a.b-b.b)));

    Camera ObserverCamera()
    {
        int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
        if (level == 0) throw new InvalidOperationException("Missing level mask.");
        Vector3 heading = Vector3.ProjectOnPlane(eye - Stop, Vector3.up).normalized;
        for (int i = 0; i < 12; i++)
        {
            Vector3 offset = Quaternion.Euler(0, i * 30, 0) * heading * 3f + Vector3.up * .55f;
            Vector3 position = Stop + offset;
            if (Physics.SphereCast(Stop, .12f, offset.normalized, out _, offset.magnitude, level, QueryTriggerInteraction.Ignore)) continue;
            var cameraObject = new GameObject("Fireball exterior observer");
            var camera = cameraObject.AddComponent<Camera>();
            camera.CopyFrom(view);
            var pipelineData = view.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (pipelineData)
                EditorUtility.CopySerialized(pipelineData, cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>());
            camera.enabled = false;
            camera.depth = view.depth + 5f; // both cameras render this instance; the observer supplies the final full-frame view
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-offset));
            camera.ResetWorldToCameraMatrix();
            camera.ResetProjectionMatrix();
            report.Add($"observer eye={position:F3} looks at {Stop:F3}, distance={offset.magnitude:F3} m, depth order {view.depth}/{camera.depth}");
            return camera;
        }
        throw new InvalidOperationException("No exterior observer with an unobstructed view of the impact.");
    }

    void ProbeFacetRay(SkinnedMeshRenderer skin, Camera camera)
    {
        var baked = new Mesh();
        try
        {
            skin.BakeMesh(baked, false);
            var vertices = baked.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = skin.transform.TransformPoint(vertices[i]);
            var mats = skin.sharedMaterials;
            var weights = skin.sharedMesh.boneWeights;
            var bones = skin.bones;
            foreach (var pixel in new[] {new Vector2(1450,320), new Vector2(1490,365), new Vector2(1370,390)})
            {
                Ray ray = camera.ScreenPointToRay(new Vector3(pixel.x + .5f, Screen.height - pixel.y - .5f));
                var hits = new List<(float depth, string detail)>();
                for (int slot = 0; slot < baked.subMeshCount; slot++)
                {
                    var indices = baked.GetTriangles(slot);
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        int ia = indices[i], ib = indices[i+1], ic = indices[i+2];
                        Vector3 a = vertices[ia], ab = vertices[ib] - a, ac = vertices[ic] - a;
                        Vector3 h = Vector3.Cross(ray.direction, ac);
                        float det = Vector3.Dot(ab,h);
                        if (Mathf.Abs(det) < 1e-10f) continue;
                        Vector3 s = ray.origin-a;
                        float u = Vector3.Dot(s,h)/det;
                        Vector3 q = Vector3.Cross(s,ab);
                        float v = Vector3.Dot(ray.direction,q)/det, t = Vector3.Dot(ac,q)/det;
                        if (t <= 0f || u < 0f || v < 0f || u+v > 1f) continue;
                        var bone = bones[weights[ia].boneIndex0];
                        hits.Add((t,$"{mats[slot].name}/{i/3}/{bone.name} front={det>0f} t={t:F5}"));
                    }
                }
                report.Add($"facet ray {pixel} {skin.name}: " + string.Join(" | ", hits.OrderBy(v=>v.depth).Select(v=>v.detail)));
            }
        }
        finally { Destroy(baked); }
    }
    void AppendDepth(string file, string group, SkinnedMeshRenderer skin, Camera activeCamera)
    {
        var mesh = new Mesh();
        try
        {
            skin.BakeMesh(mesh, false);
            var vertices = mesh.vertices; var idx = mesh.triangles;
            var toCamera = activeCamera.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            for (int i=0;i<vertices.Length;i++) vertices[i]=toCamera.MultiplyPoint3x4(vertices[i]);
            float min=float.PositiveInfinity,max=float.NegativeInfinity; int tri=0,near=0;
            for (int k=0;k<idx.Length;k+=3)
            {
                Vector3 a=vertices[idx[k]],b=vertices[idx[k+1]],c=vertices[idx[k+2]];
                if (Vector3.Cross(b-a,c-a).sqrMagnitude<1e-14f) continue;
                float lo=Mathf.Min(a.z,Mathf.Min(b.z,c.z)), hi=Mathf.Max(a.z,Mathf.Max(b.z,c.z));
                min=Mathf.Min(min,lo);max=Mathf.Max(max,hi);tri++;
                if (lo<activeCamera.nearClipPlane && hi>=activeCamera.nearClipPlane) near++;
            }
            File.AppendAllText(file, FormattableString.Invariant($"{group},{skin.name},{min:F5},{max:F5},{tri},{near}\n"));
        }
        finally { Destroy(mesh); }
    }
}
