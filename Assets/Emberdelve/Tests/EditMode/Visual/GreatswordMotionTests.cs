using System.Collections.Generic;
using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class GreatswordMotionTests
    {
        internal static void VerifyArmor(GameObject root, Animator animator, System.Action<System.Action<int>> sequence)
        {
            var helmet = new List<int>();
            var head = new List<int>();
            var right = new List<int>();
            var left = new List<int>();
            var indices = new List<int>();
            var skins = new List<SkinnedMeshRenderer>();
            var vertices = new List<Vector3>();
            var skull = animator.GetBoneTransform(HumanBodyBones.Head);
            var upperL = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var upperR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            int total = 0;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name != "GreatHelm" && skin.name != "Body" && skin.name != "GauntletPlates" &&
                    skin.name != "CuirassMailPlate" && skin.name != "ShoulderPauldrons") continue;
                var bones = skin.bones;
                var groups = System.Array.ConvertAll(skin.sharedMesh.boneWeights, weight =>
                {
                    Transform bone = bones[weight.boneIndex0];
                    return skin.name == "GreatHelm" ? helmet : bone.IsChildOf(skull) ? head :
                        bone.IsChildOf(upperR) ? right : bone.IsChildOf(upperL) ? left : null;
                });
                int[] triangles = skin.sharedMesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = groups[triangles[i]];
                    var b = groups[triangles[i + 1]];
                    var c = groups[triangles[i + 2]];
                    (b == c ? b : a)?.Add(indices.Count + i);
                }
                foreach (int index in triangles) indices.Add(index + total);
                total += skin.sharedMesh.vertexCount;
                skins.Add(skin);
            }
            Assert.IsNotEmpty(head);
            Assert.IsNotEmpty(helmet);
            Assert.IsNotEmpty(right);
            Assert.IsNotEmpty(left);
            var mesh = new Mesh();
            var positions = new Vector3[total];
            var faces = indices.ToArray();
            var failures = new List<string>();
            try
            {
                sequence(tick =>
                {
                    int at = 0;
                    foreach (var skin in skins)
                    {
                        skin.BakeMesh(mesh);
                        mesh.GetVertices(vertices);
                        foreach (Vector3 v in vertices) positions[at++] = skin.transform.TransformPoint(v);
                    }
                    if (Crossed(positions, faces, left, right, out _)) failures.Add($"arms {tick}");
                    foreach (var arm in new[] { left, right })
                    {
                        string side = arm == right ? "R" : "L";
                        if (Crossed(positions, faces, arm, helmet, out _)) failures.Add($"{side} helmet {tick}");
                        if (Crossed(positions, faces, arm, head, out _)) failures.Add($"{side} face {tick}");
                    }
                });
                Assert.IsEmpty(failures, string.Join(", ", failures));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // The elbow can clear the other wrist while the sleeve goes through the
        // face. Use the actual skinned helmet, including the return from a stop.
        [TestCase(30, false)]
        [TestCase(60, false)]
        [TestCase(30, true)]
        [TestCase(60, true)]
        public void HighTransferClearsFaceAndHelmet(int hz, bool stop)
        {
            var root = new GameObject("High transfer");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
                var first = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                var second = sword.swingPatterns[sword.comboSteps[1].patternIndex];
                var third = sword.swingPatterns[sword.comboSteps[2].patternIndex];
                var eye = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                float dt = 1f / hz;
                int transfer = Mathf.CeilToInt(first.Timing.Total / dt) + 1;
                // The input in Solo arrives after two frames at 30 Hz in the follow-through.
                int next = transfer + Mathf.CeilToInt(second.Timing.Total / dt) + 2 * (hz / 30);
                const float contact = .5f;
                float at = second.Timing.Windup + second.Timing.Active * contact;
                int last = stop ? transfer + Mathf.CeilToInt((at + second.Timing.WallRecoil) * hz) : next + hz / 2;
                VerifyArmor(root, animator, check =>
                {
                    for (int tick = -12; tick <= last; tick++)
                    {
                        restore.Invoke(view, null);
                        animator.Update(dt);
                        int current = !stop && tick >= next ? next : tick >= transfer ? transfer : 0;
                        float t = (tick - current) * dt;
                        var attack = current == next ? third : current == transfer ? second : first;
                        bool recoil = stop && current == transfer && t >= at;
                        bool active = t >= 0f && t < attack.Timing.Total && !recoil;
                        view.Present(sword.weaponId, "", active || recoil ? attack.patternId : "", false, active,
                            Mathf.Max(t, 0f), active || recoil ? attack.Timing : default, eye, recoil, contact,
                            recoil ? Mathf.Clamp01((t - at) / attack.Timing.WallRecoil) : 0f);
                        view.PoseNow(dt);
                        if (tick >= transfer + .6f * hz) check(tick);
                    }
                });
            }
            finally { Object.DestroyImmediate(root); }
        }

        // A closed hand on each contact is not sufficient. The leading cuff can still
        // pass through the other glove. Check the actual skinned plates on both sides.
        [TestCase("ready", 30)]
        [TestCase("second", 30)]
        [TestCase("guard", 30)]
        [TestCase("second", 60)]
        [TestCase("ready", 60)]
        [TestCase("third", 30)]
        [TestCase("third", 60)]
        public void GauntletsClearEachOtherThroughThrustAndTransfer(string exit, int hz)
        {
            var root = new GameObject("Warrior gauntlets");
            var baked = new Mesh();
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
                var thrust = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                var second = sword.swingPatterns[sword.comboSteps[1].patternIndex];
                var eye = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                var third = sword.swingPatterns[sword.comboSteps[2].patternIndex];
                var plates = System.Array.Find(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "GauntletPlates");
                Assert.IsNotNull(plates);
                var right = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                var left = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var bones = plates.bones;
                var side = System.Array.ConvertAll(plates.sharedMesh.boneWeights, weight =>
                {
                    Transform bone = bones[weight.boneIndex0];
                    return bone.IsChildOf(right) ? 1 : bone.IsChildOf(left) ? -1 : 0;
                });
                int[] faces = plates.sharedMesh.triangles;
                var lhs = new System.Collections.Generic.List<int>();
                var rhs = new System.Collections.Generic.List<int>();
                for (int i = 0; i < faces.Length; i += 3)
                {
                    int s = side[faces[i]] + side[faces[i + 1]] + side[faces[i + 2]];
                    if (s > 0) rhs.Add(i);
                    if (s < 0) lhs.Add(i);
                }
                Assert.Greater(lhs.Count, 0);
                Assert.Greater(rhs.Count, 0);
                var failures = new System.Collections.Generic.List<string>();
                float dt = 1f / hz;
                int stride = hz / 30;
                int transfer = Mathf.CeilToInt(thrust.Timing.Total / dt) + 1;
                int next = transfer + Mathf.CeilToInt(second.Timing.Total / dt) + 1;
                // After a two-action chain, the same character can start again from ready.
                // Keep the arm history across the idle interval to catch a trapped elbow.
                int restart = transfer + 84 * stride;
                int last = exit == "second" ? restart + transfer : transfer + 45 * stride;
                var shoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                for (int tick = -12; tick <= last; tick++)
                {
                    restore.Invoke(view, null);
                    animator.Update(dt);
                    bool follow = tick >= transfer;
                    bool finisher = exit == "third" && tick >= next;
                    bool repeat = exit == "second" && tick >= restart;
                    float elapsed = (repeat ? tick - restart : finisher ? tick - next : follow ? tick - transfer : Mathf.Max(tick, 0)) * dt;
                    var attack = !follow || repeat ? (tick >= 0 && elapsed < thrust.Timing.Total ? thrust : null) :
                        finisher ? third : (exit == "second" || exit == "third") && elapsed < second.Timing.Total ? second : null;
                    view.Present(sword.weaponId, "", attack ? attack.patternId : "", follow && exit == "guard",
                        attack != null, elapsed, attack ? attack.Timing : default, eye);
                    view.PoseNow(dt);
                    if (tick < 0 || (!follow && exit != "ready")) continue;
                    if (exit == "second" && tick == restart - 1)
                        Assert.Less(right.position.y, shoulder.position.y, "Lead elbow stuck above the shoulder after the second cut.");
                    plates.BakeMesh(baked);
                    Vector3[] v = baked.vertices;
                    if (Crossed(v, faces, lhs, rhs, out string pair))
                    {
                        failures.Add($"{tick} t={elapsed:F3} ({pair})");
                    }
                }
                Assert.IsEmpty(failures, $"Gauntlet faces crossed on {exit} at {hz} Hz, ticks {string.Join(", ", failures)}");
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(root);
            }
        }

        private static bool Crossed(Vector3[] v, int[] faces, System.Collections.Generic.List<int> lhs,
            System.Collections.Generic.List<int> rhs, out string pair)
        {
            // Search only triangles whose bounding boxes share a spatial cell.
            var cells = new System.Collections.Generic.Dictionary<Vector3Int, System.Collections.Generic.List<int>>();
            foreach (var list in new[] { rhs, lhs })
            foreach (int i in list)
            {
                Vector3 a = v[faces[i]], b = v[faces[i + 1]], c = v[faces[i + 2]];
                Vector3Int lo = Vector3Int.FloorToInt(Vector3.Min(a, Vector3.Min(b, c)) * 80f);
                Vector3Int hi = Vector3Int.FloorToInt(Vector3.Max(a, Vector3.Max(b, c)) * 80f);
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var cell = new Vector3Int(x, y, z);
                    if (!cells.TryGetValue(cell, out var candidates))
                    {
                        if (list == lhs) continue;
                        cells[cell] = candidates = new System.Collections.Generic.List<int>();
                    }
                    if (list == rhs) { candidates.Add(i); continue; }
                    foreach (int j in candidates)
                    {
                        if (!EmberdelveBodyContacts.TrianglesCross(a, b, c, v[faces[j]], v[faces[j + 1]], v[faces[j + 2]])) continue;
                        pair = $"{i / 3} / {j / 3}";
                        return true;
                    }
                }
            }
            pair = "";
            return false;
        }

        // The same stop sample can reach presentation one tick later in Solo.
        // Measure the placed bones through the whole return, including the first
        // unsupported frames after the weight transfer has finished.
        [TestCase(31)]
        [TestCase(32)]
        public void ForearmsAndHandsStayOnTheGripThroughThrustRecoil(int stopTick)
        {
            var root = new GameObject("Warrior recoil");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var body = HumanJointRanges.Body.From(animator);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
                var pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>("Assets/Emberdelve/Data/Pattern_GreatThrust.asset");
                var eye = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                var values = new float[HumanJointRanges.MotionCount * 2];
                const float dt = 1f / 30f, sample = 70f / 170f;
                float stopTime = pattern.Timing.Windup + pattern.Timing.Active * sample;
                for (int tick = -10; tick * dt < stopTime + pattern.Timing.WallRecoil; tick++)
                {
                    restore.Invoke(view, null);
                    animator.Update(dt);
                    bool recoil = tick >= stopTick;
                    view.Present(sword.weaponId, "", pattern.patternId, false, tick >= 0 && !recoil, tick * dt,
                        pattern.Timing, eye, recoil, sample, Mathf.Clamp01((tick * dt - stopTime) / pattern.Timing.WallRecoil));
                    view.PoseNow(dt);
                    if (!recoil) continue;
                    Assert.IsTrue(view.PosedFromTable);
                    var hilt = root.transform.Find("RemoteMainHand");
                    HumanJointRanges.Measure(body, values);
                    for (int side = 0; side < 2; side++)
                    {
                        string where = $"tick {tick}, arm {side}";
                        float turn = values[HumanJointRanges.Slot(HumanJointRanges.Motion.Forearm, side)];
                        // The anatomy audit defines twist only when the elbow plane is observable.
                        if (values[HumanJointRanges.Slot(HumanJointRanges.Motion.Elbow, side)] >= HumanJointRanges.BentEnough)
                            Assert.LessOrEqual(Mathf.Abs(turn), RemoteWeaponPresentation.ForearmTwist, where);
                        var contact = hilt.position - hilt.up * (side * RemoteWeaponPresentation.SecondHandBelow);
                        Assert.Less(Vector3.Distance(contact, body.Hand[side].position), .10f, where);
                        Assert.Greater(Vector3.Dot(body.Index[side].position - body.Little[side].position, hilt.up), 0f, where);
                    }
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Solo grants this reply during the heavy reaction. A settled guard
        // does not exercise the turn of the forearm from the lower contact.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void WarriorRaisesTheLeadElbowAfterAHeavyBlock(int hz)
        {
            var root = new GameObject("Warrior heavy block reply");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
                Assert.IsTrue(sword.TryResolveRiposteStrike(0, out _, out var reply));
                var eye = new SwingFrame(Vector3.up * 1.66f, Quaternion.identity);
                const CombatReactionKind kind = CombatReactionKind.BlockHeavy;
                float duration = CombatReactionRules.BlockSeconds(kind, CombatFlowTuning.Default);
                float dt = 1f / hz;
                int stride = hz / 30;
                Vector3 Joint(HumanBodyBones id) => animator.GetBoneTransform(id).position;

                // Start the reply 0.5 s after contact, keeping the guard up until that tick.
                for (int tick = -hz * 2; tick <= 18 * stride; tick++)
                {
                    bool swing = tick >= 0;
                    bool guard = tick >= -39 * stride && !swing;
                    float sinceContact = tick * dt + .5f;
                    restore.Invoke(view, null);
                    animator.Update(dt);
                    view.Present(sword.weaponId, "", swing ? reply.patternId : "", guard, swing, Mathf.Max(0, tick) * dt,
                        swing ? reply.Timing : default, eye);
                    view.PresentReaction(sinceContact < 0f ? default : new CombatReactionState(kind, duration - sinceContact, duration));
                    view.PoseNow(dt);
                    if (tick == -1)
                    {
                        Assert.AreEqual(kind.ToString(), view.SwordTracker.State);
                        Assert.Less(Joint(HumanBodyBones.RightHand).y, 1.38f, "Expected a low contact before the reply.");
                    }
                    if (tick < 10 * stride) continue;
                    Vector3 elbow = Joint(HumanBodyBones.RightLowerArm);
                    Vector3 upper = elbow - Joint(HumanBodyBones.RightUpperArm);
                    Assert.Greater(upper.y, .06f, $"Leading elbow dropped at {tick * dt:F3}s");
                    if (tick != 12 * stride) continue;
                    Assert.That(upper.y, Is.EqualTo(.136f).Within(.01f), "Elbow above the shoulder at 0.4 s");
                    Assert.Less(Joint(HumanBodyBones.Head).y - elbow.y, .065f, "Lead arm fell below the head");
                    Assert.That(Vector3.Angle(upper, Joint(HumanBodyBones.RightHand) - elbow),
                        Is.EqualTo(24.67f).Within(4f), "Elbow flexion at 0.4 s");
                    Assert.Greater(Joint(HumanBodyBones.LeftLowerArm).y - Joint(HumanBodyBones.LeftUpperArm).y, .045f);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WarriorJointAudit()
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
            var run = EmberdelveAnatomyAudit.AuditBody(data.characterVisual, "Class_Warrior", weapon, meshes: false);
            var faults = EmberdelveAnatomyAudit.JointFaults(run);
            Assert.Greater(run.Frames, 1000);
            Assert.AreEqual(0, run.StretchFrames);
            Assert.That(faults, Is.Empty, string.Join("\n", faults));
        }

        [Test]
        public void WarriorCarriesTheHiltThroughTheChainAndRaisesItToTheLeft()
        {
            var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
            var root = new GameObject("Warrior sword posture");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var eye = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                const float dt = 1f / 60f;
                string worst = "";
                float at = 0;
                void Step(bool guard, SwingPatternData attack = null, float elapsed = 0f)
                {
                    at = elapsed;
                    restore.Invoke(view, null);
                    animator.Update(dt);
                    view.Present(sword.weaponId, "", attack ? attack.patternId : "", guard, attack != null, elapsed,
                        attack ? attack.Timing : default, eye, bot: true);
                    view.PoseNow(dt);
                    Assert.IsTrue(view.PosedFromTable);
                }

                for (int i = 0; i < 50; i++) Step(false);
                var hilt = root.transform.Find("RemoteMainHand");
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var support = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                var ready = hilt.position;
                Assert.Greater(ready.y, 1.25f);
                float turn = 0, distance = 0, maxError = 0, maxAxisError = 0;
                Vector3 Joint(HumanBodyBones bone) => animator.GetBoneTransform(bone).position;
                void CheckSupport()
                {
                    Vector3 second = hilt.position - hilt.up * RemoteWeaponPresentation.SecondHandBelow;
                    distance = Mathf.Max(distance, Vector3.Distance(support.position, second));
                    Vector3 middle = Joint(HumanBodyBones.LeftMiddleProximal) - support.position;
                    Vector3 axis = (Joint(HumanBodyBones.LeftIndexProximal) - Joint(HumanBodyBones.LeftLittleProximal)).normalized;
                    // Contact alone permits the prop to rotate through a closed hand.
                    // Measure the signed direction of both knuckle rows, never abs(dot).
                    Vector3 other = Joint(HumanBodyBones.RightIndexProximal) - Joint(HumanBodyBones.RightLittleProximal);
                    float lhs = Vector3.Angle(hilt.up, axis), rhs = Vector3.Angle(hilt.up, other);
                    if (Mathf.Max(lhs, rhs) > maxAxisError) worst = $"{view.SwordTracker.State} t={at:F3} left={lhs:F1} right={rhs:F1}";
                    maxAxisError = Mathf.Max(maxAxisError, Mathf.Max(lhs, rhs));
                    Vector3 fingers = Vector3.ProjectOnPlane(middle, axis).normalized;
                    Vector3 centre = support.position + fingers * (.8f * middle.magnitude) - Vector3.Cross(fingers, axis) * .025f;
                    maxError = Mathf.Max(maxError, Vector3.Distance(centre, second));
                }
                CheckSupport();
                void CheckHighCut(string action)
                {
                    // Relative to each shoulder so a taller stance cannot mask a dropped elbow.
                    Vector3 left = Joint(HumanBodyBones.LeftLowerArm) - Joint(HumanBodyBones.LeftUpperArm);
                    Vector3 right = Joint(HumanBodyBones.RightLowerArm) - Joint(HumanBodyBones.RightUpperArm);
                    Assert.Greater(left.y, .02f, action + " support elbow dropped");
                    Assert.Greater(right.y, .06f, action + " leading elbow dropped");
                    float bend = Vector3.Angle(right, Joint(HumanBodyBones.RightHand) - Joint(HumanBodyBones.RightLowerArm));
                    Assert.That(bend, Is.InRange(12f, 60f), action + " leading arm lost its bend");
                    if (action == "great_riposte_cut")
                    {
                        // At 0.4 s the reference leads with the right elbow
                        // 13.6 cm above the shoulder, 24.7 degrees from straight.
                        Assert.That(right.y, Is.EqualTo(.136f).Within(.01f), "Riposte elbow height");
                        Assert.That(bend, Is.EqualTo(24.67f).Within(4f), "Riposte elbow flexion");
                    }
                }
                // Check the placed prop, after guard blending, reach limits and both hand solves.
                // A reversed cut can hit the same high-elbow sample and pass a joint-only check.
                void Arc(float yaw, float pitch, string point)
                {
                    Vector3 direction = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                    Assert.Less(Vector3.Angle(hilt.up, direction), 22f, point);
                }
                void CheckElbowsSettled()
                {
                    Assert.Less(Joint(HumanBodyBones.RightLowerArm).y, Joint(HumanBodyBones.RightUpperArm).y,
                        "The lead elbow stayed high when the hands returned to ready.");
                }
                Quaternion initial = hips.rotation;
                for (int step = 0; step < sword.ComboLength; step++)
                {
                    var attack = sword.swingPatterns[sword.comboSteps[step].patternIndex];
                    for (int frame = 0; frame * dt < attack.Timing.Total; frame++)
                    {
                        Step(false, attack, frame * dt);
                        if (step == 0 && frame == 56)
                        {
                            Arc(-8f, 9f, "Thrust preparation");
                            Assert.Less(hilt.position.z, -.08f, "The grip never withdrew behind the right side.");
                        }
                        if (step == 0 && frame == 69)
                        {
                            Arc(-7f, 6f, "Thrust extension");
                            Assert.Greater(hilt.position.z, .52f);
                        }
                        if (step == 1 && frame == 36) Arc(-177f, 8f, "Second cut behind");
                        if (step == 1 && frame == 41) Arc(-72f, 10f, "Second cut from left");
                        if (step == 1 && frame == 50) Arc(11f, -7f, "Second cut to right");
                        if (step == 2 && frame == 45)
                        {
                            Assert.AreEqual("great_cut_3", attack.patternId);
                            Arc(160f, 18f, "Finisher overhead");
                        }
                        if (step == 2 && frame == 60)
                        {
                            Arc(-57f, -28f, "Finisher descending left");
                            Assert.Less(hilt.position.x, -.25f);
                            Assert.Less(hilt.position.y, 1.30f);
                        }
                        if (step == 1 && frame == Mathf.RoundToInt(.8f / dt))
                        {
                            Assert.AreEqual("great_slash_lr", attack.patternId);
                            CheckHighCut(attack.patternId);
                        }
                        turn = Mathf.Max(turn, Quaternion.Angle(initial, hips.rotation));
                        CheckSupport();
                    }
                    Assert.Greater(hilt.position.y, 1.15f, "Hilt dropped to the hip after " + attack.patternId);
                }
                Assert.Greater(turn, 20f, "The pelvis stayed on idle through the attack chain.");

                for (int i = 0; i < 60; i++) { Step(false); CheckSupport(); }
                Assert.Less(Vector3.Distance(ready, hilt.position), .025f);
                CheckElbowsSettled();
                for (int i = 0; i < 60; i++) { Step(true); CheckSupport(); }
                Assert.Less(hilt.position.x, -.10f);
                Assert.Greater(hilt.position.y, 1.5f);
                Assert.Greater(hilt.up.x, 0f, "Blade should descend to the right in guard.");
                Assert.Less(hilt.up.y, 0f);
                for (int i = 0; i < 60; i++) { Step(false); CheckSupport(); }
                Assert.Less(Vector3.Distance(ready, hilt.position), .025f);
                Assert.IsTrue(sword.TryResolveRiposteStrike(0, out _, out var reply));
                for (int i = 0; i < 40; i++) Step(true);
                for (int frame = 0; frame * dt < reply.Timing.Total; frame++)
                {
                    Step(false, reply, frame * dt);
                    CheckSupport();
                    if (frame == 8) Arc(101f, -7f, "Reply right");
                    if (frame == 16) Arc(170f, 10f, "Reply behind");
                    if (frame == 20) Arc(-99f, 13f, "Reply from left");
                    if (frame == 30) Arc(12f, -6f, "Reply to right");
                    if (frame == 44)
                    {
                        Assert.Greater(hilt.position.x, .1f, "The reply must finish on the right.");
                        Assert.Greater(hilt.position.y, 1.6f);
                    }
                    if (frame == Mathf.RoundToInt(.4f / dt)) CheckHighCut(reply.patternId);
                    if (frame >= Mathf.RoundToInt(.4f / dt) && frame <= Mathf.RoundToInt(.567f / dt))
                    {
                        // Dropping the shoulder alone can fake the desired elbow height.
                        float belowHead = Joint(HumanBodyBones.Head).y - Joint(HumanBodyBones.RightLowerArm).y;
                        Assert.Less(belowHead, .065f, $"Riposte fell to the chest at {frame * dt:F3}s");
                    }
                    if (frame == Mathf.RoundToInt(.733f / dt))
                    {
                        float left = Joint(HumanBodyBones.LeftLowerArm).y - Joint(HumanBodyBones.LeftUpperArm).y;
                        float right = Joint(HumanBodyBones.RightLowerArm).y - Joint(HumanBodyBones.RightUpperArm).y;
                        Assert.That(left, Is.EqualTo(.084f).Within(.025f), "Support elbow returned early.");
                        Assert.That(right, Is.EqualTo(.119f).Within(.025f), "Lead elbow returned early.");
                    }
                    if (frame == Mathf.RoundToInt(.567f / dt))
                    {
                        float elbow = Joint(HumanBodyBones.LeftLowerArm).y;
                        Assert.That(elbow - Joint(HumanBodyBones.LeftUpperArm).y, Is.EqualTo(.08f).Within(.025f),
                            "Support elbow lost the high follow-through.");
                        Assert.Less(Joint(HumanBodyBones.Head).y - elbow, .125f,
                            "Support elbow fell below the chest line.");
                    }
                }
                float lowElbow = float.PositiveInfinity;
                for (int i = 0; i < 60; i++)
                {
                    Step(false);
                    CheckSupport();
                    float lead = Joint(HumanBodyBones.RightLowerArm).y;
                    if (i == 12)
                    {
                        Assert.That(lead - Joint(HumanBodyBones.RightUpperArm).y, Is.EqualTo(.058f).Within(.04f),
                            "The lead elbow descended ahead of the wrist.");
                        Vector3 elbow = Joint(HumanBodyBones.RightLowerArm);
                        float bend = Vector3.Angle(elbow - Joint(HumanBodyBones.RightUpperArm),
                            Joint(HumanBodyBones.RightHand) - elbow);
                        Assert.That(bend, Is.InRange(48f, 76f), "The lead arm straightened in the return.");
                    }
                    if (i >= 24 && i <= 42)
                    {
                        lowElbow = Mathf.Min(lowElbow, lead);
                        Assert.Less(lead - lowElbow, .03f, "The elbow bounced back up on a settled wrist.");
                    }
                    // The hand-off at .833 s is interruptible. Without input the
                    // same high pose must still be moving through the return.
                    if (i == 3)
                    {
                        Assert.AreEqual("great_riposte_cut back to ready", view.SwordTracker.State);
                        CheckHighCut(reply.patternId + " return");
                    }
                }
                CheckElbowsSettled();
                // The ready position alone can hide a reversed grip until the next windup.
                var next = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                for (int frame = 0; frame * dt < next.Timing.Total; frame++)
                {
                    Step(false, next, frame * dt);
                    CheckSupport();
                }
                for (int i = 0; i < 60; i++) { Step(false); CheckSupport(); }
                // Interrupt on the first frame after recovery. The table must
                // switch now, without snapping the hands to the next start key.
                for (int i = 0; i < 40; i++) Step(true);
                for (int frame = 0; frame * dt < reply.Timing.Total; frame++)
                    Step(false, reply, frame * dt);
                Vector3 outgoing = hilt.position;
                for (int frame = 0; frame * dt < next.Timing.Total; frame++)
                {
                    Vector3 grip = hilt.position, wrist = support.position;
                    Quaternion orientation = hilt.rotation;
                    Step(false, next, frame * dt);
                    CheckSupport();
                    if (frame * dt < .30f)
                    {
                        Assert.AreEqual(next.patternId, view.SwordTracker.State);
                        Assert.Less(Vector3.Distance(grip, hilt.position), .10f, $"Grip jump after input at {frame}");
                        Assert.Less(Vector3.Distance(wrist, support.position), .10f, $"Wrist jump after input at {frame}");
                        Assert.Less(Quaternion.Angle(orientation, hilt.rotation), 35f, $"Grip flip after input at {frame}");
                    }
                    if (frame == 12) Assert.Greater(Vector3.Distance(outgoing, hilt.position), .08f, "Frozen hand-off.");
                }
                for (int i = 0; i < 60; i++) { Step(false); CheckSupport(); }
                // Interrupt guard, put the item away and equip it again. A new grip cannot
                // start by lowering the old guard or finishing the previous model's swing.
                for (int i = 0; i < 40; i++) Step(true);
                restore.Invoke(view, null);
                view.Present("", "", "", false, false, 0f, default, eye, bot: true);
                view.PoseNow(dt);
                Step(false);
                Assert.AreEqual("ready", view.SwordTracker.State);
                hilt = root.transform.Find("RemoteMainHand");
                CheckSupport();
                for (int i = 0; i < 35; i++) { Step(false); CheckSupport(); }
                Assert.Less(Vector3.Distance(ready, hilt.position), .025f);
                var first = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                Step(false, first, first.Timing.Windup);
                restore.Invoke(view, null);
                view.BindBody(root.transform, model);
                Step(false);
                Assert.AreEqual("ready", view.SwordTracker.State);
                CheckSupport();
                Assert.Less(maxError, .003f, "Left palm lost the lower contact on the hilt.");
                Assert.Less(maxAxisError, 90f, "The grip reversed across a closed fist. " + worst);
                Assert.Less(distance, .10f, "The support wrist lost the hilt.");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
