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
