using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class UnarmedPunchPoseTests
    {
        [TestCase("Archer", true)]
        [TestCase("Archer", false)]
        [TestCase("Warrior", false)]
        public void BareHandTravelsOutDuringTheActiveStepAndReturns(string bodyClass, bool startsWithBow)
        {
            var root = new GameObject("Unarmed presentation");
            try
            {
                var prefab = Resources.Load<GameObject>($"Emberdelve/PlayerVisuals/{bodyClass}LowPoly");
                var model = Object.Instantiate(prefab, root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Play("Base Layer.Idle", 0, .3f);
                animator.Update(0f);
                var wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var hand = FingerJointLimits.For(animator);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var fists = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_UnarmedFists.asset");
                var bow = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
                var pattern = fists.swingPatterns[0];
                var timing = fists.ComboTiming(0, pattern);
                var frame = new SwingFrame(head.position, root.transform.rotation);
                var pose = root.AddComponent<RemoteWeaponPresentation>();
                pose.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);

                Vector3 Sample(string weapon, bool swinging, float elapsed)
                {
                    restore.Invoke(pose, null);
                    pose.Present(weapon, "", swinging ? pattern.patternId : "", false, swinging, elapsed, timing, frame, bot: true);
                    pose.PoseNow();
                    return root.transform.InverseTransformPoint(wrist.position);
                }

                if (startsWithBow) Sample(bow.weaponId, false, 0f);
                Vector3 ready = Sample(fists.weaponId, false, 0f);
                float LeastBend(HumanBodyBones indexJoint)
                {
                    float least = float.PositiveInfinity;
                    for (int digit = 0; digit < 4; ++digit)
                    {
                        var joint = animator.GetBoneTransform(indexJoint + digit * 3);
                        Assert.That(hand.Measure(joint, out float bend, out _, out _), Is.True);
                        least = Mathf.Min(least, bend);
                    }
                    return least;
                }
                var elbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                var index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                var middleBase = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                var little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
                float handLength = Vector3.Distance(wrist.position, middleBase.position);

                void CheckClosedShape()
                {
                    Vector3 middleLine = (middleBase.position - wrist.position).normalized;
                    Vector3 thumbSide = (index.position - little.position).normalized;
                    Vector3 palm = Vector3.Cross(middleLine, thumbSide).normalized;
                    float maxGap = 0f;
                    for (int digit = 0; digit < 4; ++digit)
                    {
                        var baseBone = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal + 3 * digit);
                        var endBone = animator.GetBoneTransform(HumanBodyBones.RightIndexDistal + 3 * digit);
                        Assert.That(hand.SegmentEnd(endBone, out var tip), Is.True);
                        Vector3 relative = tip - baseBone.position;
                        maxGap = Mathf.Max(maxGap, Vector3.Dot(relative, palm));
                        Assert.That(Vector3.Dot(relative, (baseBone.position - wrist.position).normalized),
                            Is.LessThan(-.05f * handLength), "The tip must roll behind its knuckle, towards the wrist.");
                    }
                    Assert.That(maxGap, Is.LessThan(.40f * handLength), "The curled tips must lie near the palm plane.");
                    Assert.That(Vector3.Angle(wrist.position - elbow.position, middleLine), Is.LessThan(12f));
                    var indexMiddle = animator.GetBoneTransform(HumanBodyBones.RightIndexIntermediate);
                    var indexEnd = animator.GetBoneTransform(HumanBodyBones.RightIndexDistal);
                    Assert.That(hand.SegmentEnd(animator.GetBoneTransform(HumanBodyBones.RightThumbDistal), out var thumb), Is.True);
                    Vector3 segment = indexEnd.position - indexMiddle.position;
                    Vector3 nearest = indexMiddle.position + segment * Mathf.Clamp01(Vector3.Dot(thumb - indexMiddle.position, segment) / segment.sqrMagnitude);
                    Vector3 offset = thumb - nearest;
                    TestContext.WriteLine($"Palm-plane tip gap {maxGap * 1000f:F1} mm, thumb to curled index {offset.magnitude * 1000f:F1} mm, hand length {handLength * 1000f:F1} mm.");
                    Assert.That(offset.magnitude, Is.LessThan(.43f * handLength), "Thumb must stay beside the folded index.");
                    Assert.That(Vector3.Dot(offset, (thumbSide + palm).normalized), Is.GreaterThan(0f), "Thumb must stay on the outside of the fingers.");
                }
                float restKnuckle = LeastBend(HumanBodyBones.RightIndexProximal);
                float restMiddle = LeastBend(HumanBodyBones.RightIndexIntermediate);
                for (int strike = 0; strike < 2; ++strike)
                {
                    Vector3 prepared = Sample(fists.weaponId, true, timing.Windup);
                    Vector3 extended = Sample(fists.weaponId, true, timing.ActiveEnd);
                    Assert.That(extended.z - prepared.z, Is.GreaterThan(.12f), "The bare wrist must travel forward during the active stroke.");
                    float knuckle = LeastBend(HumanBodyBones.RightIndexProximal);
                    float middle = LeastBend(HumanBodyBones.RightIndexIntermediate);
                    if (strike == 0) TestContext.WriteLine($"Minimum finger flexion, knuckle/middle: ready {restKnuckle:F1}/{restMiddle:F1}, extended {knuckle:F1}/{middle:F1} deg.");
                    Assert.That(knuckle, Is.GreaterThan(68f), "All four striking fingers must bend into the palm at their knuckles.");
                    Assert.That(middle, Is.GreaterThan(85f), "All four fingers must curl at their middle joints.");
                    Assert.That(LeastBend(HumanBodyBones.RightIndexDistal), Is.GreaterThan(45f), "All four fingertips must fold back into the fist.");
                    CheckClosedShape();
                    Vector3 recovering = Sample(fists.weaponId, true, timing.ActiveEnd + timing.Recovery * .75f);
                    Assert.That(extended.z - recovering.z, Is.GreaterThan(.08f), "The arm must visibly return during recovery.");
                    Assert.That(Vector3.Distance(Sample(fists.weaponId, false, 0f), ready), Is.LessThan(.002f));
                }
                Sample(fists.weaponId, true, timing.ActiveEnd);
                Assert.That(Vector3.Distance(Sample("", true, timing.ActiveEnd), ready), Is.LessThan(.002f),
                    "A stale attack must not pose the wrist after switching off the unarmed item.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
