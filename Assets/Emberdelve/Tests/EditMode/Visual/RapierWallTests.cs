using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class RapierWallTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void DiagonalForecastFindsTheFirstWallSampleAndLeavesTheArmAndGripIntact()
        {
            var archer = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberRapier.asset");
            var pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>("Assets/Emberdelve/Data/Pattern_RapierDiagonalRL.asset");
            var root = new GameObject("Rapier side contact");
            var wall = new GameObject("Solid face");
            try
            {
                // A vertical flank and the same yaw as the recorded Solo cut.
                Vector3 origin = Vector3.up * 100f;
                root.transform.SetPositionAndRotation(origin, Quaternion.Euler(0, 252f, 0));
                wall.layer = LayerMask.NameToLayer(GameConfig.LevelLayerName);
                wall.transform.position = origin + new Vector3(0f, 1.5f, -.88f);
                wall.AddComponent<BoxCollider>().size = new Vector3(8f, 3f, .2f);
                Physics.SyncTransforms();
                var model = Object.Instantiate(archer.characterVisual, root.transform, false);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                view.PresentStance(true);
                var frame = new SwingFrame(origin + Vector3.up * archer.standEyeHeight, root.transform.rotation);
                var timing = new SwingTiming(.58125f, .07142857f, .21429f, .625f);
                const int count = 92;
                float sample = timing.Windup + 76f / count * timing.Active;
                view.Present(weapon.weaponId, "", pattern.patternId, false, true, sample, timing, frame);
                // The EditMode body preview has no PlayerRig or combat authority.
                Assert.DoesNotThrow(() => view.PoseNow());
                var predict = typeof(RemoteWeaponPresentation).GetMethod("PredictRapierContact", Private);
                bool Forecast(SwingFrame aim)
                {
                    var status = new MeleeSwingStatus(1, 1, default, default, sample, 0, count, -1,
                        null, timing: timing, presentationFrame: aim);
                    return (bool)predict.Invoke(view, new object[] { status });
                }
                Assert.That(Forecast(new SwingFrame(frame.Eye + Vector3.forward * 3f, frame.Rotation)), Is.False);
                Assert.That(Forecast(frame), Is.True);
                var point = (Vector3)typeof(RemoteWeaponPresentation).GetField("_rapierPoint", Private).GetValue(view);
                var touch = (float)typeof(RemoteWeaponPresentation).GetField("_rapierTouch", Private).GetValue(view);
                Assert.That(touch, Is.EqualTo(sample).Within(.00001f));
                SwingGeometry.PathSegment(frame, pattern, pattern.BladeLength(weapon), 76f / count, out var from, out var to);
                Assert.That(Physics.Linecast(from, to, out var actual, 1 << wall.layer, QueryTriggerInteraction.Ignore));
                Assert.That(Vector3.Distance(point, actual.point), Is.LessThan(.0001f));

                var animator = model.GetComponentInChildren<Animator>(true);
                Transform Bone(HumanBodyBones id) => animator.GetBoneTransform(id);
                var hand = Bone(HumanBodyBones.RightHand);
                var elbow = Bone(HumanBodyBones.RightLowerArm);
                var foot = Bone(HumanBodyBones.RightFoot);
                var hilt = root.transform.Find("RemoteMainHand");
                var grip = hand.InverseTransformPoint(hilt.position);
                var turn = Quaternion.Inverse(hand.rotation) * hilt.rotation;
                var wrist = hand.localRotation;
                float forearm = Vector3.Distance(elbow.position, hand.position);
                var rig = (HumanJointRanges.Body)typeof(RemoteWeaponPresentation).GetField("_anatomy", Private).GetValue(view);
                var rest = (Quaternion[])typeof(HumanJointRanges.Body).GetField("FootRest", Private).GetValue(rig);
                Vector3 support = Quaternion.Inverse(rest[0]) * new Vector3(0f, -rig.RestAnkleHeight[0] - .003f, .21f);
                var toe = foot.position + foot.rotation * support;
                typeof(RemoteWeaponPresentation).GetMethod("CarryRapier", Private)
                    .Invoke(view, new object[] { hilt, 1f, 1f, 1f });
                var tip = (Vector3)typeof(RemoteWeaponPresentation).GetMethod("HiltEnd", Private)
                    .Invoke(view, new object[] { hilt });
                Assert.That(Vector3.Distance(tip, actual.point), Is.LessThan(.003f), $"tip {tip:F5}, contact {actual.point:F5}, hips {rig.Hips.position:F5}, shoulder {rig.UpperArm[0].position:F5}");
                Assert.That(Vector3.Dot(tip - actual.point, actual.normal), Is.GreaterThanOrEqualTo(0f));
                Assert.That(Vector3.Distance(toe, foot.position + foot.rotation * support), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(elbow.position, hand.position), Is.EqualTo(forearm).Within(.0001f));
                Assert.That(Vector3.Distance(grip, hand.InverseTransformPoint(hilt.position)), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(turn, Quaternion.Inverse(hand.rotation) * hilt.rotation), Is.LessThan(.1f));
                Assert.That(Quaternion.Angle(wrist, hand.localRotation), Is.LessThan(.1f));
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(root);
            }
        }
    }
}
