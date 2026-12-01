// Measures how far each monster's simulated cloth moves away from its modelled drape while the monster idles, walks, turns,
// stops and runs (Edit Mode, the same solver step as Play, fixed frame time). Mirror-only: copy into the mirror's Assets/Editor
// and run `Unity.exe -batchmode -projectPath <mirror> -executeMethod ClothSwingProbe.Run -quit`.
// Writes Logs/acceptance/cloth-swing-probe/probe.txt in the mirror. Optional `--cloth-follow-scale 1,0.5,0.25` tries softer
// pulls back to the drape (rows below the first free row are scaled) without changing any asset.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Emberdelve.AI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ClothSwingProbe
{
    private static List<string> lines;
    private sealed class Subject
    {
        public string name, prefab;
        public float patrol, chase;
        public bool knight;
    }

    private static readonly Subject[] Subjects =
    {
        new Subject { name = "Archer", prefab = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_Archer.prefab", patrol = 1f, chase = 2.4f },
        new Subject { name = "BellKeeper", prefab = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_BellKeeper.prefab", patrol = .88f, chase = 3.1f },
        new Subject { name = "EmberKeeper", prefab = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_EmberKeeper.prefab", patrol = .45f, chase = .6f },
        new Subject { name = "TempleWidow", prefab = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_TempleWidow.prefab", patrol = 2f, chase = 4f },
        new Subject { name = "Knight (approved)", prefab = "Assets/Emberdelve/Art/Models/Original/OathbrokenKnight/OathbrokenKnight-AnimationStudy.prefab", patrol = 1.23f, chase = 1.23f, knight = true },
    };

    private static readonly (string phase, float seconds, int speed, float turn)[] Script =
    {
        ("idle", 1.5f, 0, 0f), ("walk", 3f, 1, 0f), ("turn", .8f, 1, 120f), ("walk on", 1.5f, 1, 0f), ("stop", 1.5f, 0, 0f),
        ("run", 2.5f, 2, 0f), ("run turn", .6f, 2, -90f), ("stop after run", 2f, 0, 0f),
    };

    public static void Run()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (!root.Replace('\\', '/').Contains("DakaDaka_mirrors") && !root.Replace('\\', '/').EndsWith("DakaDaka_ci"))
            throw new InvalidOperationException("the probe runs only on a mirror");
        string output = Path.Combine(root, "Logs", "acceptance", "cloth-swing-probe");
        Directory.CreateDirectory(output);
        float[] scales = { 1f };
        float[] rates = { 30f };
        bool gravityToo = false;
        string only = null;
        string[] args = Environment.GetCommandLineArgs();
        gravityToo = args.Contains("--cloth-gravity-too");
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--cloth-follow-scale") scales = args[i + 1].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            if (args[i] == "--cloth-subjects") only = "," + args[i + 1] + ",";
            if (args[i] == "--cloth-hz") rates = args[i + 1].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        }
        lines = new List<string> { "Cloth swing probe " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) };
        lines.Add("hem = lowest point of every column; numbers are cm from the modelled drape (per-frame largest hem offset: mean / max over the phase)");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        foreach (var subject in Subjects.Where(s => only == null || only.Contains("," + s.name.Split(' ')[0] + ",")))
            foreach (float hz in rates)
                foreach (float scale in scales)
                    foreach (var line in Probe(subject, 1f / hz, scale, gravityToo).ToList()) lines.Add(line);
        File.WriteAllLines(Path.Combine(output, "probe.txt"), lines);
        foreach (var line in lines) Debug.Log("[ClothProbe] " + line);
    }

    private static IEnumerable<string> Probe(Subject subject, float dt, float followScale, bool gravityToo)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(subject.prefab);
        if (prefab == null) { yield return subject.name + ": prefab missing"; yield break; }
        var body = (GameObject)Object.Instantiate(prefab);
        try
        {
            var animator = body.GetComponentInChildren<Animator>();
            var cloths = body.GetComponentsInChildren<MobClothSimulation>();
            var strides = body.GetComponentInChildren<LocomotionStrides>();
            var states = new HashSet<string>(((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states.Select(s => s.state.name));
            string[] commandLineArgs = Environment.GetCommandLineArgs();
            int onlyAt = Array.IndexOf(commandLineArgs, "--cloth-only");
            string[] onlyGrids = onlyAt >= 0 ? commandLineArgs[onlyAt + 1].Split(',') : null;
            foreach (var cloth in cloths)
            {
                if (onlyGrids != null && !onlyGrids.Any(g => cloth.Anchor.name.Contains(g))) { cloth.ResetToRest(); cloth.Simulate(0f); continue; }
                var so = new SerializedObject(cloth);
                var follow = so.FindProperty("followRate");
                float share = followScale;
                int gridScaleAt = Array.IndexOf(commandLineArgs, "--cloth-grid-scale");
                if (gridScaleAt >= 0)
                    foreach (string pair in commandLineArgs[gridScaleAt + 1].Split(','))
                    {
                        string[] kv = pair.Split('=');
                        if (cloth.Anchor.name.Contains(kv[0])) share = float.Parse(kv[1], CultureInfo.InvariantCulture);
                    }
                for (int row = 2; row < follow.arraySize; row++) follow.GetArrayElementAtIndex(row).floatValue *= share;
                if (gravityToo) so.FindProperty("gravityScale").floatValue *= share;
                string[] commandLine = Environment.GetCommandLineArgs();
                int trouser = Array.IndexOf(commandLine, "--cloth-trouser-radius");
                if (trouser >= 0 && cloth.Anchor.name.Contains("Trouser"))
                {
                    var capsules = so.FindProperty("capsules");
                    for (int index = 0; index < capsules.arraySize; index++)
                        capsules.GetArrayElementAtIndex(index).FindPropertyRelative("radius").floatValue = float.Parse(commandLine[trouser + 1], CultureInfo.InvariantCulture);
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                cloth.ResetToRest();
                cloth.Simulate(0f);
            }
            animator.Rebind();
            animator.Update(0f);
            string head = $"{subject.name} at {1f / dt:F0} Hz, follow below row 1" + (gravityToo ? " and gravity" : "") + $" x{followScale:0.##}: ";
            var report = new List<string>();
            var clothMove = new Dictionary<MobClothSimulation, float>();
            float settled = 0f;
            foreach (var (phase, seconds, speed, turn) in Script)
            {
                float metresPerSecond = speed == 0 ? 0f : speed == 1 ? subject.patrol : subject.chase;
                if (subject.knight) animator.CrossFadeInFixedTime(speed == 0 ? "Idle" : "Advance", .1f, 0);
                else
                {
                    if (states.Contains("Walk")) animator.SetFloat(EnemyVisualDriver.SpeedParameter, metresPerSecond);
                    bool running = metresPerSecond > LocomotionGait.RunFrom;
                    LocomotionGait.Resolve(body.transform.forward * metresPerSecond, body.transform.forward,
                        strides != null ? strides.StrideFor(running) : 1f, 1f, out float rate, out _);
                    animator.SetFloat(LocomotionGait.ScaleParameter, rate);
                }
                float sum = 0f, max = 0f, deepest = 0f; int frames = 0;
                for (float time = 0f; time < seconds - 1e-4f; time += dt)
                {
                    body.transform.rotation = Quaternion.Euler(0f, turn / seconds * dt, 0f) * body.transform.rotation;
                    body.transform.position += body.transform.forward * metresPerSecond * dt;
                    animator.Update(dt);
                    float hem = 0f;
                    settled = 0f;
                    foreach (var cloth in cloths)
                    {
                        cloth.Simulate(dt);
                        var lowest = new Dictionary<int, int>();
                        for (int slot = 0; slot < cloth.PointCount; slot++)
                        {
                            int column = cloth.GridIndex(slot) % cloth.Columns;
                            if (!lowest.TryGetValue(column, out int was) || cloth.GridIndex(slot) > cloth.GridIndex(was)) lowest[column] = slot;
                            Vector3 point = cloth.Point(slot);
                            settled = Mathf.Max(settled, Vector3.Distance(point, cloth.RestPoint(slot)));
                            if (cloth.GridIndex(slot) < cloth.Columns) continue;
                            for (int capsule = 0; capsule < cloth.CapsuleCount; capsule++)
                            {
                                cloth.CapsuleNow(capsule, out Vector3 a, out Vector3 b, out float radius);
                                deepest = Mathf.Max(deepest, radius - DistanceToSegment(point, a, b));
                            }
                        }
                        float own = 0f;
                        foreach (int slot in lowest.Values) own = Mathf.Max(own, Vector3.Distance(cloth.Point(slot), cloth.RestPoint(slot)));
                        hem = Mathf.Max(hem, own);
                        if (speed > 0) { clothMove.TryGetValue(cloth, out float was2); clothMove[cloth] = Mathf.Max(was2, own); }
                    }
                    sum += hem; max = Mathf.Max(max, hem); frames++;
                }
                report.Add($"{phase} {sum / Math.Max(1, frames) * 100f:F1}/{max * 100f:F1}" + (deepest > .002f ? $" (into body {deepest * 100f:F1})" : ""));
            }
            if (Environment.GetCommandLineArgs().Contains("--cloth-diagnose"))
                foreach (var c in cloths)
                    for (int slot = 0; slot < c.PointCount; slot++)
                    {
                        Vector3 point = c.Point(slot), target = c.RestPoint(slot);
                        float off = Vector3.Distance(point, target);
                        if (off < .05f) continue;
                        string near = "";
                        for (int capsule = 0; capsule < c.CapsuleCount; capsule++)
                        {
                            c.CapsuleNow(capsule, out Vector3 a, out Vector3 b, out float radius);
                            Vector3 ab = b - a;
                            Vector3 Axis(Vector3 q) => a + ab * Mathf.Clamp01(Vector3.Dot(q - a, ab) / ab.sqrMagnitude);
                            Vector3 rp = point - Axis(point), rt = target - Axis(target);
                            near += $" capsule{capsule} r={radius * 100f:F1} point at {rp.magnitude * 100f:F1} target at {rt.magnitude * 100f:F1} sides {Vector3.Dot(rp.normalized, rt.normalized):F2};";
                        }
                        Vector3 pin = c.Point(c.GridIndex(slot) % c.Columns == c.GridIndex(0) % c.Columns ? 0 : 0);
                        lines.Add($"   {c.Anchor.name} point {c.GridIndex(slot) % c.Columns}/{c.GridIndex(slot) / c.Columns} off {off * 100f:F1} cm, point y {point.y * 100f:F1} target y {target.y * 100f:F1} root y {body.transform.position.y * 100f:F1}, point-target {point - target}" + near);
                    }
            var each = cloths.Select(c =>
            {
                float off = 0f;
                for (int slot = 0; slot < c.PointCount; slot++) off = Mathf.Max(off, Vector3.Distance(c.Point(slot), c.RestPoint(slot)));
                clothMove.TryGetValue(c, out float moved);
                return c.Anchor.name.Replace("MobClothGrid", "grid") + " " + (off * 100f).ToString("F1", CultureInfo.InvariantCulture) + " (moving max " + (moved * 100f).ToString("F0", CultureInfo.InvariantCulture) + ")";
            });
            yield return head + string.Join(", ", report) + $"; left {settled * 100f:F1} cm off the drape at the end (" + string.Join(", ", each) + ")";
        }
        finally { Object.DestroyImmediate(body); }
    }

    private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(p, a + ab * t);
    }
}
