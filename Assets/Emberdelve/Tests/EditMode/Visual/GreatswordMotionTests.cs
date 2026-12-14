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
                void Step(bool guard, SwingPatternData attack = null, float elapsed = 0f)
                {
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
                    maxAxisError = Mathf.Max(maxAxisError, Mathf.Max(Vector3.Angle(hilt.up, axis), Vector3.Angle(hilt.up, other)));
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
                        if (attack.patternId == "great_slash_rl" && frame == Mathf.RoundToInt(.8f / dt))
                            CheckHighCut(attack.patternId);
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
                Assert.Less(maxAxisError, 90f, "The grip reversed across a closed fist.");
                Assert.Less(distance, .10f, "The support wrist lost the hilt.");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
