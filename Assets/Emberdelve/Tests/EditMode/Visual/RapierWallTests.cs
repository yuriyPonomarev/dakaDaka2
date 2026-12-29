using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.EditorTools;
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
        public void EarlierGuardKeepsTheLoadedPoseThenReturnsBothFeetAndArm()
        {
            var archer = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberRapier.asset");
            var pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>("Assets/Emberdelve/Data/Pattern_RapierDiagonalRL.asset");
            var root = new GameObject("Guard before predicted wall");
            try
            {
                root.transform.rotation = Quaternion.Euler(0, 252f, 0);
                var model = Object.Instantiate(archer.characterVisual, root.transform, false);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                view.PresentStance(true);
                var frame = new SwingFrame(Vector3.up * archer.standEyeHeight, root.transform.rotation);
                var timing = new SwingTiming(.58125f, .07142857f, .21429f, .625f);
                view.Present(weapon.weaponId, "", pattern.patternId, false, true, .6333332f, timing, frame);
                view.PoseNow();
                Assert.That(view.PosedFromTable);
                var hilt = root.transform.Find("RemoteMainHand");
                var animator = model.GetComponentInChildren<Animator>(true);
                Transform Bone(HumanBodyBones id) => animator.GetBoneTransform(id);
                var hand = Bone(HumanBodyBones.RightHand);
                var left = Bone(HumanBodyBones.LeftFoot);
                var right = Bone(HumanBodyBones.RightFoot);
                var hip = Bone(HumanBodyBones.Hips);
                var head = Bone(HumanBodyBones.Head);
                var tracked = new[] { left, right, hip, head, hand, hilt };
                Vector3[] Points() => System.Array.ConvertAll(tracked, t => t.position);
                var start = Points();
                var bones = root.GetComponentsInChildren<Transform>(true);
                var positions = System.Array.ConvertAll(bones, t => t.localPosition);
                var rotations = System.Array.ConvertAll(bones, t => t.localRotation);
                var grip = hand.InverseTransformPoint(hilt.position);
                var turn = Quaternion.Inverse(hand.rotation) * hilt.rotation;
                void Set(string key, object value) => typeof(RemoteWeaponPresentation).GetField(key, Private).SetValue(view, value);
                Set("_rapierPoint", new Vector3(-2.12567f, 1.072028f, -.78f));
                Set("_rapierNormal", Vector3.forward);
                Set("_rapierPlant", 1f);
                Set("_rapierSupport", 1f);
                typeof(RemoteWeaponPresentation).GetMethod("CarryRapier", Private)
                    .Invoke(view, new object[] { hilt, 1f, 1f, 1f });
                var loaded = Points();
                var anatomy = (HumanJointRanges.Body)typeof(RemoteWeaponPresentation).GetField("_anatomy", Private).GetValue(view);
                var rest = (Quaternion[])typeof(HumanJointRanges.Body).GetField("FootRest", Private).GetValue(anatomy);
                Vector3 Toe(int side) => anatomy.Foot[side].position + anatomy.Foot[side].rotation *
                    Quaternion.Inverse(rest[side]) * new Vector3(0f, -anatomy.RestAnkleHeight[side] - .003f, .21f);
                var support = new[] { Toe(0), Toe(1) };
                Assert.That(Vector3.Distance(loaded[0], start[0]) + Vector3.Distance(loaded[1], start[1]), Is.GreaterThan(.15f));
                var recover = typeof(RemoteWeaponPresentation).GetMethod("RecoverRapierGuard", Private);
                var last = loaded;
                Set("_recoil", true);
                // Replay one underlying table pose to isolate the added offset.
                // The live run separately verifies the moving recoil and actual block.
                for (int k = 0; k <= 75; k++)
                {
                    for (int i = 0; i < bones.Length; i++)
                        bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                    var guard = new MeleeSwingStatus(18, 1, default, SwingEndReason.GuardStop,
                        .6416664f + k / 120f, 50, 92, 49, null, comboStep: 2, timing: timing, presentationFrame: frame);
                    recover.Invoke(view, new object[] { hilt, guard.Pose });
                    var now = Points();
                    for (int i = 0; i < now.Length; i++)
                    {
                        float max = k == 0 ? .003f : i < 2 ? .035f : .085f;
                        Assert.That(Vector3.Distance(now[i], last[i]), Is.LessThan(max), $"step {k}, {tracked[i].name}");
                        if (i < 2 && k < 12)
                            Assert.That(Vector3.Distance(Toe(i), support[i]), Is.LessThan(.003f));
                    }
                    Assert.That(Vector3.Distance(grip, hand.InverseTransformPoint(hilt.position)), Is.LessThan(.0001f));
                    Assert.That(Quaternion.Angle(turn, Quaternion.Inverse(hand.rotation) * hilt.rotation), Is.LessThan(.1f));
                    last = now;
                }
                for (int i = 0; i < last.Length; i++)
                    Assert.That(Vector3.Distance(last[i], start[i]), Is.LessThan(.0001f));
            }
            finally { Object.DestroyImmediate(root); }
        }


        [TestCase(.88f)]
        [TestCase(.79f)]
        [TestCase(.776f)]
        public void DiagonalForecastFindsTheFirstWallSampleAndLeavesTheArmAndGripIntact(float distanceToCentre)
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
                wall.transform.position = origin + new Vector3(0f, 1.5f, -distanceToCentre);
                wall.AddComponent<BoxCollider>().size = new Vector3(8f, 3f, .2f);
                Physics.SyncTransforms();
                var model = Object.Instantiate(archer.characterVisual, root.transform, false);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                view.PresentStance(true);
                var frame = new SwingFrame(origin + Vector3.up * archer.standEyeHeight, root.transform.rotation);
                var timing = new SwingTiming(.58125f, .07142857f, .21429f, .625f);
                int count = SwingGeometry.SampleCount(pattern, weapon, 720f, timing.Active);
                var warning = BladeWarning.Describe(pattern, weapon, frame.Eye, 252f, 0f, null, count);
                int wallAt = 0;
                for (; wallAt <= count; wallAt++)
                {
                    warning.SegmentAt(frame, wallAt, out var start, out var end);
                    if (Physics.Linecast(start, end, 1 << wall.layer, QueryTriggerInteraction.Ignore)) break;
                }
                Assert.That(wallAt, Is.InRange(1, count));
                float sample = timing.Windup + wallAt / (float)count * timing.Active;
                // The contact path is relative to the posed shoulder. Enter the cut
                // from the live idle and arm layers rather than the prefab bind pose.
                var body = model.GetComponentInChildren<Animator>(true);
                var Step = WeaponContactBake.BeginPreview(body, view, weapon, pattern, timing, frame);
                for (int i = 1; i < 32 * wallAt / (float)count; i++)
                    Step(timing.Windup + i * timing.Active/32f, timing.Active/32f);
                float previous = Mathf.Ceil(32f * wallAt / count) - 1f;
                Step(sample, sample - timing.Windup - previous * timing.Active/32f);
                var predict = typeof(RemoteWeaponPresentation).GetMethod("PredictRapierContact", Private);
                bool Forecast(SwingFrame aim)
                {
                    var status = new MeleeSwingStatus(1, 1, default, default, sample, 0, count, -1,
                        null, timing: timing, presentationFrame: aim);
                    return (bool)predict.Invoke(view, new object[] { status.Pose });
                }
                Assert.That(Forecast(new SwingFrame(frame.Eye + Vector3.forward * 3f, frame.Rotation)), Is.False);
                Assert.That(Forecast(frame), Is.True);
                var point = (Vector3)typeof(RemoteWeaponPresentation).GetField("_rapierPoint", Private).GetValue(view);
                var touch = (float)typeof(RemoteWeaponPresentation).GetField("_rapierTouch", Private).GetValue(view);
                Assert.That(touch, Is.EqualTo(sample).Within(.00001f));
                var grid = typeof(RemoteWeaponPresentation).GetField("_rapierGrid", Private).GetValue(view);
                var shield = GuardShieldPose.Resolve(origin + new Vector3(-1.74f, 2.45f, -.60f),
                    Quaternion.Euler(0, 54f, 0));
                var earlier = grid.GetType().GetMethod("EarlierShield");
                var query = new object[] { frame, shield, warning.SweepRadius, wallAt, null };
                Assert.That((bool)earlier.Invoke(grid, query), Is.True);
                int guardAt = (int)query[3];
                Assert.That(guardAt, Is.InRange(0, wallAt - 1));
                warning.SegmentAt(frame, guardAt, out var a, out var b);
                Assert.That(shield.TrySweep(a, b, warning.SweepRadius, out float distance));
                var sphere = a + (b - a).normalized * distance;
                Assert.That(Vector3.Distance((Vector3)query[4], sphere), Is.LessThan(.001f));
                Assert.That((bool)earlier.Invoke(grid, query), Is.False, "Exclude contacts at or beyond the prior stop");

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Prefabs/Visual/Weapons/WV_kite_shield.prefab");
                var shieldView = Object.Instantiate(prefab, root.transform, false);
                GuardModel.ApplyShield(shieldView.transform, shield);
                typeof(RemoteWeaponPresentation).GetField("_offRenderers", Private)
                    .SetValue(view, shieldView.GetComponentsInChildren<Renderer>(true));
                var projection = new object[] { sphere, frame.Eye, null };
                Assert.That((bool)typeof(RemoteWeaponPresentation).GetMethod("TryShieldSurface", Private)
                    .Invoke(view, projection), Is.True);
                Vector3 contact = (Vector3)projection[2];
                float nearest = float.PositiveInfinity;
                foreach (var filter in shieldView.GetComponentsInChildren<MeshFilter>())
                foreach (var vertex in filter.sharedMesh.vertices)
                    nearest = Mathf.Min(nearest, Vector3.Distance(contact, filter.transform.TransformPoint(vertex)));
                Assert.That(nearest, Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(contact, sphere), Is.LessThan(.25f));

                warning.SegmentAt(frame, wallAt, out var from, out var to);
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
