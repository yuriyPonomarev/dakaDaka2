using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Tests.Visual
{
    public sealed class GuardReactionPresentationTests
    {
        [Test]
        public void LocalRiposteShowsGroundWarningOnlyUnderBotControl()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
            var pattern = System.Array.Find(weapon.swingPatterns, p => p.patternId == "great_riposte_cut");
            var root = new GameObject("Riposte warning");
            try
            {
                var rig = root.AddComponent<PlayerRig>();
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.Bind(rig, root);
                var frame = new SwingFrame(Vector3.up * 1.65f, Quaternion.identity);
                view.Present(weapon.weaponId, "", pattern.patternId, false, true, pattern.Timing.Windup * .9f,
                    pattern.Timing, frame, bot: true);
                // EditMode normally hides the local body. Exercise the visible path used in Play.
                var update = typeof(RemoteWeaponPresentation).GetMethod("UpdateBotSwing", BindingFlags.NonPublic | BindingFlags.Instance);
                void Show(bool local)
                {
                    rig.AssignParty(0, local);
                    update.Invoke(view, new object[] { true });
                }

                Show(true);
                Assert.IsNull(root.GetComponentInChildren<AttackTelegraphVisual>(true));
                Show(false);
                var tell = root.GetComponentInChildren<AttackTelegraphVisual>();
                Assert.IsNotNull(tell);
                Assert.That(tell.LastLength, Is.EqualTo(pattern.EffectiveReach(weapon)));
                Show(true);
                Assert.IsFalse(tell.gameObject.activeSelf, "A previously displayed warning must go away too.");
            }
            finally
            {
                // Release the generated meshes and materials immediately in EditMode.
                foreach (var tell in root.GetComponentsInChildren<AttackTelegraphVisual>(true))
                {
                    foreach (var part in tell.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(part.sharedMesh);
                    foreach (var part in tell.GetComponentsInChildren<MeshRenderer>(true)) Object.DestroyImmediate(part.sharedMaterial);
                }
                Object.DestroyImmediate(root);
            }
        }

        [TestCase("Archer", 30)]
        [TestCase("Archer", 60)]
        [TestCase("Warrior", 60)]
        public void RapierHeavyBlockReturnsToHeldGuardWithoutDroppingTheHand(string hero, int rate)
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberRapier.asset");
            var root = new GameObject("Held rapier after impact");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/" + hero + "LowPoly"), root.transform);
                var anim = model.GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var body = HumanJointRanges.Body.From(anim);
                var readings = new float[HumanJointRanges.MotionCount * 2];
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var aim = new SwingFrame(Vector3.up * 1.65f, Quaternion.identity);
                float dt = 1f / rate;
                void Step(CombatReactionState state)
                {
                    restore.Invoke(view, null);
                    anim.Update(dt);
                    view.Present(weapon.weaponId, "", "", true, false, 0f, default, aim, bot: true);
                    view.PresentReaction(state);
                    view.PoseNow(dt);
                }
                for (int i = 0; i < rate; i++) Step(default);
                var held = root.transform.Find("RemoteMainHand");
                var fingers = new[] { HumanBodyBones.RightThumbDistal, HumanBodyBones.RightIndexDistal,
                    HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleDistal };
                Vector3 Contact(HumanBodyBones id) => Quaternion.Inverse(held.rotation) * (anim.GetBoneTransform(id).position - held.position);
                var grip = System.Array.ConvertAll(fingers, Contact);
                var start = body.Hand[0].position;
                var before = start;
                float duration = CombatReactionRules.BlockSeconds(CombatReactionKind.BlockHeavy, CombatFlowTuning.Default);
                float drop = 0f, drift = 0f, maxStep = 0f, peak = 0f, minBend = 180f;
                // Keep RMB held for another half second, including the table hand-over.
                for (int i = 0; i * dt < duration + .5f; i++)
                {
                    float t = i * dt;
                    Step(t < duration ? new CombatReactionState(CombatReactionKind.BlockHeavy, duration - t, duration) : default);
                    HumanJointRanges.Measure(body, readings);
                    for (var axis = HumanJointRanges.Motion.ArmBehind; axis <= HumanJointRanges.Motion.WristSide; axis++)
                    {
                        float angle = readings[HumanJointRanges.Slot(axis, 0)];
                        var limit = HumanJointRanges.For(axis);
                        Assert.That(angle, Is.InRange(limit.Min, limit.Max), $"Right {axis} at {t:F3} s");
                    }
                    minBend = Mathf.Min(minBend, readings[HumanJointRanges.Slot(HumanJointRanges.Motion.Elbow, 0)]);
                    peak = Mathf.Max(peak, readings[HumanJointRanges.Slot(HumanJointRanges.Motion.ArmRoll, 0)]);
                    var wrist = body.Hand[0].position;
                    drop = Mathf.Max(drop, start.y - wrist.y);
                    maxStep = Mathf.Max(maxStep, Vector3.Distance(wrist, before));
                    before = wrist;
                    for (int finger = 0; finger < fingers.Length; finger++)
                        drift = Mathf.Max(drift, Vector3.Distance(grip[finger], Contact(fingers[finger])));
                }
                TestContext.WriteLine($"Roll {peak:F2}, elbow min {minBend:F2}, drop {drop:F4}, step {maxStep:F4}, fingertips {drift:F5} m");
                Assert.That(minBend, Is.GreaterThanOrEqualTo(HumanJointRanges.BentEnough), "Roll must remain measurable");
                Assert.That(drop, Is.InRange(.02f, .12f), "Absorb the hit without dropping guard");
                Assert.That(maxStep, Is.LessThan(1.8f * dt), "Continuous return at the sampled rate");
                Assert.That(drift, Is.LessThan(.003f), "Five fingertips stay on the hilt");
                Assert.That(Vector3.Distance(before, start), Is.LessThan(.01f), "Return to the held pose");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("Archer", "EmberRapier")]
        [TestCase("Archer", "HollowBow")]
        [TestCase("Warrior", "EmberCrossbow")]
        public void HeldGuardAndLostGuardHaveDifferentPaths(string hero, string item)
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_" + item + ".asset");
            var heavy = Capture(CombatReactionKind.BlockHeavy);
            var lost = Capture(CombatReactionKind.GuardBroken);
            TestContext.WriteLine($"Held/drop during contact {heavy.drop:F3}/{lost.drop:F3} m; recovery error {lost.recovered:F3} m");
            var failures = new System.Collections.Generic.List<string>();
            float separation = lost.drop - heavy.drop;
            float recovery = lost.drop - lost.recovered;
            if (!(separation > .105f))
                failures.Add($"A lost guard must drop visibly farther: {separation:F5} m (required > 0.105 m).");
            if (!(recovery > .12f))
                failures.Add($"The lost guard must rise from its low point: {recovery:F5} m (required > 0.120 m).");
            if (!(heavy.fingerTravel < .075f))
                failures.Add($"The fingers of a heavy block moved {heavy.fingerTravel:F5} m (required < 0.075 m).");
            if (!(lost.fingerTravel < .075f))
                failures.Add($"The fingers of a lost guard moved {lost.fingerTravel:F5} m (required < 0.075 m).");
            if (item == "HollowBow")
            {
                if (!(heavy.limbDrop < .13f && heavy.frontDepth > .045f))
                    failures.Add($"The held bow must cover the upper torso: upper limb fell {heavy.limbDrop:F3} m, depth {heavy.frontDepth:F3} m.");
                if (!(lost.limbDrop - heavy.limbDrop > .16f && lost.limbDrop - lost.limbError > .15f))
                    failures.Add($"The lost bow must drop and lift its upper limb: drop {lost.limbDrop:F3} m, late deficit {lost.limbError:F3} m.");
            }
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));

            (float drop, float recovered, float fingerTravel, float limbDrop, float frontDepth, float limbError) Capture(CombatReactionKind kind)
            {
                var root = new GameObject("Armed reaction " + kind);
                try
                {
                    var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/" + hero + "LowPoly"), root.transform);
                    var anim = model.GetComponentInChildren<Animator>();
                    anim.Rebind(); anim.Update(0f);
                    var view = root.AddComponent<RemoteWeaponPresentation>();
                    view.BindBody(root.transform, model);
                    var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                    var aim = new SwingFrame(Vector3.up * 1.65f, Quaternion.identity);
                    const float dt = 1f / 60f;
                    void Next(bool guard, CombatReactionState state)
                    {
                        restore.Invoke(view, null);
                        anim.Update(dt);
                        view.Present(weapon.weaponId, "", "", guard, false, 0f, default, aim, bot:true);
                        view.PresentCrossbowLoaded(weapon.weaponId, weapon.CanCrossbowGuard);
                        view.PresentReaction(state);
                        view.PoseNow(dt);
                    }
                    for (int i = 0; i < 50; i++) Next(true, default);
                    // The marker is the actual hand carrying the bow/rapier, or the
                    // forward support hand on the intact crossbow. Both belong to the live rig.
                    Transform grip = anim.GetBoneTransform(item == "EmberRapier" ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                    Transform held = root.transform.Find("RemoteMainHand");
                    Assert.That(held, Is.Not.Null);
                    Transform[] fingers = item == "EmberCrossbow" ? new[] {
                        anim.GetBoneTransform(HumanBodyBones.LeftIndexDistal), anim.GetBoneTransform(HumanBodyBones.LeftLittleDistal),
                        anim.GetBoneTransform(HumanBodyBones.RightIndexDistal), anim.GetBoneTransform(HumanBodyBones.RightLittleDistal) }
                        : item == "HollowBow" ? new[] {anim.GetBoneTransform(HumanBodyBones.LeftIndexDistal),
                            anim.GetBoneTransform(HumanBodyBones.LeftLittleDistal)} : System.Array.Empty<Transform>();
                    Vector3 OnHeld(Transform joint) => Quaternion.Inverse(held.rotation) * (joint.position - held.position);
                    var restGrip = System.Array.ConvertAll(fingers, OnHeld);
                    float maxFingerTravel = 0f;
                    var bow = held.GetComponentInChildren<BowPresentation>();
                    var leftShoulder = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    var rightShoulder = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    Vector3 BowLimbFromShoulders() => bow.transform.TransformPoint(BowSolidGeometry.Curve(.75f, 1, bow.Draw))
                        - (leftShoulder.position + rightShoulder.position) * .5f;
                    float restLimb = bow ? BowLimbFromShoulders().y : 0f;
                    float limbDrop=0f, frontDepth=float.PositiveInfinity, limbError=0f;
                    float heldY = grip.position.y;
                    float maxDrop = 0f, recovered = 0f;
                    float duration = kind == CombatReactionKind.BlockHeavy
                        ? CombatReactionRules.BlockSeconds(kind, CombatFlowTuning.Default) : CombatFlowTuning.Default.guardStaggerSeconds;
                    for (int i = 0; i * dt < duration; i++)
                    {
                        float phase = i * dt / duration;
                        Next(kind == CombatReactionKind.BlockHeavy, new CombatReactionState(kind, duration - i * dt, duration));
                        for (int finger = 0; finger < fingers.Length; finger++)
                            maxFingerTravel = Mathf.Max(maxFingerTravel, Vector3.Distance(OnHeld(fingers[finger]), restGrip[finger]));
                        if (bow)
                        {
                            Vector3 limb = BowLimbFromShoulders();
                            if (phase >= .24f && phase <= .63f)
                            {
                                limbDrop = Mathf.Max(limbDrop, restLimb - limb.y);
                                frontDepth = Mathf.Min(frontDepth, Vector3.Dot(limb, root.transform.forward));
                            }
                            if (phase >= .88f && phase <= .95f) limbError = restLimb - limb.y;
                        }
                        if (phase >= .24f && phase <= .63f) maxDrop = Mathf.Max(maxDrop, heldY - grip.position.y);
                        if (phase >= .88f && phase <= .95f) recovered = heldY - grip.position.y;
                    }
                    TestContext.WriteLine($"{kind} maximum distal joint motion relative to held weapon {maxFingerTravel:F3} m");
                    if (bow) TestContext.WriteLine($"{kind} upper bow limb relative to shoulders: drop {limbDrop:F3}, forward depth {frontDepth:F3}, late deficit {limbError:F3} m");
                    return (maxDrop, recovered, maxFingerTravel, limbDrop, frontDepth, limbError);
                }
                finally { Object.DestroyImmediate(root); }
            }
        }
    }
}
