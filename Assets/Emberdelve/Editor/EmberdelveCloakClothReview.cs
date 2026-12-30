#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Emberdelve.AI;
using Emberdelve.Items;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Motion review of the flowing cloaks without Play mode: the Warrior body is animated and moved along a scripted path
    /// (stand, run, turn, sprint, stop, snap turn, walk, guard) while <see cref="WornClothSimulation.Simulate"/> is stepped,
    /// exactly as its LateUpdate would. <see cref="Record"/> writes 30 fps frames (back three-quarter and side view side by
    /// side) for Tools/Art/assemble_cloak_video.py; <see cref="Measure"/> runs the same path at several frame rates and
    /// reports stretch, speed, body penetration, trail angles and step cost.
    /// </summary>
    public static class EmberdelveCloakClothReview
    {
        public const int Revision = 6;
        public const string Folder = "Logs/acceptance/cloak-cloth-20261126";
        public const float Duration = 14.5f;
        const string WarriorPath = "Assets/Emberdelve/Resources/Emberdelve/PlayerVisuals/Warrior.prefab";
        /// <summary>Matches the allowance the builder adds to every capsule; without it a capsule is the bare body.</summary>
        const float ArmourAllowance = .022f;

        /// <summary>Scripted wearer: ground speed (m/s), turn rate (deg/s) and guard at a time.</summary>
        static void Script(float t, out float speed, out float turn, out bool guard)
        {
            speed = 0f; turn = 0f; guard = false;
            if (t < 1f) return;
            if (t < 3.5f) { speed = 3.6f; return; }
            if (t < 5f) { speed = 3.6f; turn = 120f; return; }
            if (t < 6.5f) { speed = 5.4f; return; }
            if (t < 9f) return;
            if (t < 9.25f) { turn = 720f; return; }
            if (t < 11f) return;
            if (t < 13f) { speed = 1.5f; return; }
            guard = true;
        }

        sealed class Runner : IDisposable
        {
            public readonly PreviewRenderUtility Preview = new PreviewRenderUtility();
            public readonly GameObject Model;
            public readonly Animator Animator;
            public readonly EquippedArmorView View;
            public WornClothSimulation Cloth;
            public float Time, Speed, Yaw;
            public long Ticks; public int Steps;
            readonly int armLayer;
            string state, armState;
            float armWeight;

            public Runner(string cloakId, string[] outfit, float rigScale = 1f)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WarriorPath);
                Model = Object.Instantiate(prefab);
                Preview.AddSingleGO(Model);
                Model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Model.transform.localScale = Vector3.one * rigScale;
                View = Model.AddComponent<EquippedArmorView>();
                View.BindVisualIds(outfit != null ? outfit[0] : null, outfit != null ? outfit[1] : null, outfit != null ? outfit[2] : null,
                    outfit != null ? "graspwrap_gloves" : null, outfit != null ? "footpad_boots" : null, cloakId);
                Animator = Model.GetComponentInChildren<Animator>();
                Animator.Rebind();
                armLayer = Animator.GetLayerIndex(AvatarArms.Layer);
                Animator.Play("Idle", 0, 0f); Animator.Update(0f);
                Cloth = Model.GetComponentInChildren<WornClothSimulation>(true);
                if (Cloth == null) throw new InvalidOperationException("No cloth simulation was attached for " + cloakId);
                Cloth.Simulate(0f);
            }

            public void Advance(float dt)
            {
                Script(Time, out float wantSpeed, out float turn, out bool guard);
                Speed = Mathf.MoveTowards(Speed, wantSpeed, 24f * dt);
                Yaw += turn * dt;
                Model.transform.rotation = Quaternion.Euler(0f, Yaw, 0f);
                Model.transform.position += Model.transform.forward * (Speed * dt);
                string next = Speed > LocomotionGait.RunFrom ? "Run" : Speed > LocomotionGait.StandBelow ? "Walk" : "Idle";
                if (next != state) { state = next; Animator.CrossFadeInFixedTime(next, .15f); }
                if (armLayer >= 0)
                {
                    string arms = guard ? AvatarArms.Guard : AvatarArms.Free;
                    if (arms != armState) { armState = arms; Animator.CrossFadeInFixedTime(arms, AvatarArms.Fade, armLayer); }
                    armWeight = Mathf.MoveTowards(armWeight, guard ? 1f : 0f, dt * AvatarArms.WeightRate);
                    Animator.SetLayerWeight(armLayer, armWeight);
                }
                Animator.speed = state == "Run" ? Mathf.Clamp(Speed / 3.6f, .8f, 1.5f) : 1f;
                Animator.Update(dt);
                long before = Stopwatch.GetTimestamp();
                Cloth.Simulate(dt);
                Ticks += Stopwatch.GetTimestamp() - before; Steps++;
                Time += dt;
            }

            public void Dispose() { Preview.Cleanup(); }
        }

        // ------------------------------------------------------------------ video frames

        /// <summary>Writes Folder/frames/&lt;id&gt;/f0000.png ... at 30 fps (simulation stepped at 60 Hz).</summary>
        public static string Record(string cloakId, string[] outfit = null, string label = null, int width = 640, int height = 720)
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Leave Play mode first");
            string folder = Folder + "/frames/" + (label ?? cloakId);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Texture2D sheet = null;
            GameObject floor = null; Material floorMaterial = null; Texture2D checker = null;
            using (var run = new Runner(cloakId, outfit))
            {
                try
                {
                    floor = Floor(out floorMaterial, out checker);
                    run.Preview.AddSingleGO(floor);
                    var camera = run.Preview.camera;
                    camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f, .13f, .15f, 1f);
                    camera.orthographic = false; camera.fieldOfView = 30f; camera.nearClipPlane = .1f; camera.farClipPlane = 80f;
                    run.Preview.lights[0].intensity = 2.3f; run.Preview.lights[0].color = new Color(1f, .93f, .84f);
                    run.Preview.lights[1].intensity = 1.0f; run.Preview.lights[1].color = new Color(.75f, .82f, 1f);
                    run.Preview.ambientColor = new Color(.36f, .36f, .38f);
                    float cameraYaw = 0f;
                    int frame = 0, tick = 0;
                    const float dt = 1f / 60f;
                    while (run.Time < Duration - 1e-4f)
                    {
                        run.Advance(dt);
                        // The camera follows the wearer's heading with a lag, so a turn is seen from outside before it catches up.
                        cameraYaw = Mathf.LerpAngle(cameraYaw, run.Yaw, 1f - Mathf.Exp(-2.2f * dt));
                        if (tick++ % 2 != 0) continue;
                        Vector3 focus = run.Model.transform.position + Vector3.up * .95f;
                        for (int view = 0; view < 2; view++)
                        {
                            float around = view == 0 ? 180f - 38f : 90f;
                            Vector3 direction = Quaternion.Euler(0f, cameraYaw + around, 0f) * new Vector3(0f, .16f, 1f);
                            camera.transform.position = focus + direction.normalized * 4.3f;
                            camera.transform.LookAt(focus);
                            run.Preview.lights[0].transform.rotation = Quaternion.Euler(38f, cameraYaw + around + 180f - 35f, 0f);
                            run.Preview.lights[1].transform.rotation = Quaternion.Euler(10f, cameraYaw + around + 180f + 120f, 0f);
                            run.Preview.BeginStaticPreview(new Rect(0, 0, width, height));
                            run.Preview.Render(true);
                            var shot = run.Preview.EndStaticPreview();
                            if (sheet == null) sheet = new Texture2D(shot.width * 2, shot.height, TextureFormat.RGB24, false);
                            sheet.SetPixels(view * shot.width, 0, shot.width, shot.height, shot.GetPixels());
                            Object.DestroyImmediate(shot);
                        }
                        sheet.Apply(false);
                        File.WriteAllBytes(folder + "/f" + frame.ToString("0000") + ".png", sheet.EncodeToPNG());
                        frame++;
                    }
                    File.WriteAllText(folder + "/info.json", "{\"cloak\":\"" + cloakId + "\",\"fps\":30,\"frames\":" + frame + ",\"views\":[\"back three-quarter\",\"side\"]," +
                        "\"script\":\"0-1 stand, 1-3.5 run 3.6 m/s, 3.5-5 run turning 120 deg/s, 5-6.5 sprint 5.4 m/s, 6.5-9 stop and stand, 9-9.25 snap turn 180, 9.25-11 stand, 11-13 walk 1.5 m/s, 13-14.5 guard\"}");
                    return folder + " frames=" + frame;
                }
                finally
                {
                    if (sheet != null) Object.DestroyImmediate(sheet);
                    if (floorMaterial != null) Object.DestroyImmediate(floorMaterial);
                    if (checker != null) Object.DestroyImmediate(checker);
                }
            }
        }

        static GameObject Floor(out Material material, out Texture2D checker)
        {
            checker = new Texture2D(64, 64, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                bool dark = (x < 32) ^ (y < 32);
                bool line = x % 32 == 0 || y % 32 == 0;
                float v = line ? .10f : dark ? .20f : .27f;
                pixels[y * 64 + x] = new Color(v, v * .97f, v * .92f);
            }
            checker.SetPixels(pixels); checker.Apply(true);
            material = new Material(Shader.Find("Emberdelve/Lit Speckle")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetTexture("_BaseMap", checker); material.SetColor("_BaseColor", Color.white);
            material.SetTextureScale("_BaseMap", new Vector2(60f, 60f)); material.SetFloat("_Smoothness", .05f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.localScale = new Vector3(12f, 1f, 12f); // 120 m, one tile pair per 2 m
            floor.GetComponent<Renderer>().sharedMaterial = material;
            return floor;
        }

        // ------------------------------------------------------------------ numbers

        /// <summary>The scripted path at several frame rates, without rendering. Returns one report line per case.</summary>
        public static string Measure(string cloakId)
        {
            var report = new StringBuilder();
            var cases = new (string name, Func<System.Random, float> dt)[]
            {
                ("30fps", _ => 1f / 30f), ("60fps", _ => 1f / 60f), ("144fps", _ => 1f / 144f),
                ("jitter 20-144fps", r => Mathf.Lerp(1f / 144f, 1f / 20f, (float)r.NextDouble())),
                ("10fps hitches", r => r.NextDouble() < .1 ? .1f : 1f / 60f),
            };
            foreach (var test in cases) report.AppendLine(cloakId + " " + test.name + ": " + Run(cloakId, test.dt, 1f));
            // Time scale: the game hands the simulation scaled delta time, so slow motion is small steps of the same path.
            report.AppendLine(cloakId + " timeScale 0.25 @60fps: " + Run(cloakId, _ => 1f / 240f, 1f));
            report.AppendLine(cloakId + " rig scale 1.3 @60fps: " + Run(cloakId, _ => 1f / 60f, 1.3f));
            return report.ToString();
        }

        static string Run(string cloakId, Func<System.Random, float> step, float rigScale)
        {
            var random = new System.Random(12345);
            using (var run = new Runner(cloakId, null, rigScale))
            {
                var catalog = ItemVisualCatalog.Load();
                catalog.TryGet(cloakId, out var entry);
                var cloth = entry.cloth;
                var baked = new Mesh(); var vertices = new List<Vector3>();
                var weights = cloth.mesh.boneWeights;
                float maxStretch = 0f, maxSpeed = 0f, maxDepth = 0f, maxSolver = 0f, trailRun = 0f, trailSprint = 0f, restSpeed = 0f;
                int frames = 0, deepFrames = 0, runSamples = 0, sprintSamples = 0; float restAngle = 0f; bool broken = false;
                var before = new Vector3[run.Cloth.PointCount];
                int columns = cloth.columns, rows = cloth.rows;
                while (run.Time < Duration - 1e-4f)
                {
                    float dt = step(random);
                    for (int i = 0; i < before.Length; i++) before[i] = run.Cloth.Point(i);
                    float timeBefore = run.Time;
                    run.Advance(dt);
                    frames++;
                    float rms = 0f;
                    for (int i = 0; i < before.Length; i++)
                    {
                        Vector3 p = run.Cloth.Point(i);
                        if (float.IsNaN(p.x) || float.IsInfinity(p.x)) broken = true;
                        if (i >= columns)
                        {
                            float rest = (cloth.rest[i] - cloth.rest[i - columns]).magnitude * rigScale;
                            maxStretch = Mathf.Max(maxStretch, (p - run.Cloth.Point(i - columns)).magnitude / rest);
                            // Speed relative to the wearer, so it reads as cloth motion rather than travel.
                            float speed = ((p - before[i]) / dt - run.Model.transform.forward * run.Speed).magnitude;
                            if (run.Time > 9.3f || run.Time < 9f) maxSpeed = Mathf.Max(maxSpeed, speed);
                            rms += speed * speed;
                        }
                    }
                    rms = Mathf.Sqrt(rms / (before.Length - columns));
                    if (timeBefore < 8.9f && run.Time >= 8.9f) restSpeed = rms;
// Trail: mean angle of the centre line from vertical over the last half second of the run and of the sprint.
                    Vector3 hang = run.Cloth.Point((rows - 1) * columns + columns / 2) - run.Cloth.Point(columns / 2);
                    float angle = Vector3.Angle(Vector3.down, hang);
                    if (run.Time > 3f && run.Time <= 3.5f) { trailRun += angle; runSamples++; }
                    if (run.Time > 6f && run.Time <= 6.5f) { trailSprint += angle; sprintSamples++; }
                    if (timeBefore < 8.9f && run.Time >= 8.9f) restAngle = angle;

                    // Rendered sheet vertices against the bare body (capsules without the armour allowance).
                    run.Cloth.Renderer.BakeMesh(baked, true);
                    baked.GetVertices(vertices);
                    var matrix = run.Cloth.Renderer.transform.localToWorldMatrix;
                    float frameDepth = 0f;
                    for (int v = 0; v < vertices.Count; v++)
                    {
                        if (weights[v].boneIndex0 == 0 && weights[v].weight0 > .99f) continue; // rigid capelet and clasp lie on the shoulders by design
                        // Rows held to the modelled drape sit under the capelet; judge the free sheet.
                        if (weights[v].boneIndex0 <= 2 * columns) continue;
                        Vector3 world = matrix.MultiplyPoint3x4(vertices[v]);
                        for (int c = 0; c < run.Cloth.CapsuleCount; c++)
                        {
                            run.Cloth.Capsule(c, out Vector3 a, out Vector3 b, out float radius);
                            Vector3 axis = b - a; float along = axis.sqrMagnitude;
                            float t = along > 1e-8f ? Mathf.Clamp01(Vector3.Dot(world - a, axis) / along) : 0f;
                            float depth = radius - ArmourAllowance * rigScale - (world - (a + axis * t)).magnitude;
                            if (depth > frameDepth) frameDepth = depth;
                        }
                    }
                    if (frameDepth > .005f * rigScale) deepFrames++;
                    maxDepth = Mathf.Max(maxDepth, frameDepth);
                    for (int i = columns; i < before.Length; i++)
                        for (int c = 0; c < run.Cloth.CapsuleCount; c++)
                        {
                            run.Cloth.Capsule(c, out Vector3 a, out Vector3 b, out float radius);
                            Vector3 axis = b - a; float along = axis.sqrMagnitude;
                            Vector3 p = run.Cloth.Point(i);
                            float t = along > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, axis) / along) : 0f;
                            maxSolver = Mathf.Max(maxSolver, radius - (p - (a + axis * t)).magnitude);
                        }
                }
                Object.DestroyImmediate(baked);
                double micro = run.Ticks * 1e6 / Stopwatch.Frequency / Math.Max(1, run.Steps);
                return string.Format(CultureInfo.InvariantCulture,
                    "frames={0} broken={1} maxStretch={2:F3} maxClothSpeed={3:F1}m/s trailRun3.6={4:F0}deg trailSprint5.4={5:F0}deg restRmsSpeed@8.9s={6:F3}m/s restAngle={11:F0}deg " +
                    "pointInsideCapsule={7:F1}mm sheetInsideBareBody max={8:F1}mm framesOver5mm={9} cpuPerFrame={10:F0}us",
                    frames, broken, maxStretch, maxSpeed, trailRun / Math.Max(1, runSamples), trailSprint / Math.Max(1, sprintSamples), restSpeed, maxSolver * 1000f / rigScale, maxDepth * 1000f / rigScale, deepFrames, micro, restAngle);
            }
        }

        /// <summary>Equip, unequip and swap the cloak repeatedly; returns the leftover object counts (all must be zero).</summary>
        public static string RefreshLeakCheck()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WarriorPath);
            var preview = new PreviewRenderUtility();
            try
            {
                var model = Object.Instantiate(prefab); preview.AddSingleGO(model);
                int baseline = model.GetComponentsInChildren<Transform>(true).Length;
                var view = model.AddComponent<EquippedArmorView>();
                int withCloak = 0, simulations = 0;
                for (int i = 0; i < 20; i++)
                {
                    view.BindVisualIds(null, null, null, null, null, i % 2 == 0 ? "ashen_cloak" : "emberthread_mantle");
                    withCloak = model.GetComponentsInChildren<Transform>(true).Length;
                    simulations = model.GetComponentsInChildren<WornClothSimulation>(true).Length;
                    foreach (var cloth in model.GetComponentsInChildren<WornClothSimulation>(true)) cloth.Simulate(1f / 60f);
                    if (i % 3 == 2) view.BindVisualIds(null, null, null, null, null, null);
                }
                view.BindVisualIds(null, null, null, null, null, null);
                int after = model.GetComponentsInChildren<Transform>(true).Length;
                return "transforms baseline=" + baseline + " withCloak=" + withCloak + " simulations=" + simulations + " afterUnequip=" + after +
                    " leftoverSimulations=" + model.GetComponentsInChildren<WornClothSimulation>(true).Length;
            }
            finally { preview.Cleanup(); }
        }
    }
}
#endif
