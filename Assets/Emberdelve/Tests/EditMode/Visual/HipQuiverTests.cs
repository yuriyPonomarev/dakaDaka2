using System.Linq;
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
    public sealed class HipQuiverTests
    {
        [TestCase("Archer")]
        [TestCase("Warrior")]
        public void HollowBowPickupAndReloadKeepBothHandsContinuous(string hero)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
            Assert.That(data && weapon, Is.True);
            var subject = EmberdelveAnatomyAudit.AuditBody(data.characterVisual, $"Class_{hero}", weapon, meshes: false);
            Assert.That(subject.Frames, Is.GreaterThan(100));
            for (int side = 0; side < 2; side++)
            {
                TestContext.WriteLine($"{subject.Name} side {side}: turn {subject.HandTurn[side]:F2} at {subject.HandTurnAt[side]}, " +
                    $"speed change {subject.HandJerk[side]:F2} at {subject.HandJerkAt[side]}.");
                Assert.That(subject.HandTurn[side], Is.LessThanOrEqualTo(AnatomyRangeTests.HandTurnLimit), subject.HandTurnAt[side]);
                Assert.That(subject.HandJerk[side], Is.LessThanOrEqualTo(AnatomyRangeTests.HandJerkLimit), subject.HandJerkAt[side]);
            }
        }

        [Test]
        public void ArcherQuiverStaysOnThePelvisAndTracksTheRightThigh()
        {
            var root = new GameObject("Hip quiver regression");
            var baked = new Mesh();
            try
            {
                var prefab = Resources.Load<GameObject>("Emberdelve/PlayerVisuals/ArcherLowPoly");
                Assert.That(prefab, Is.Not.Null);
                var model = Object.Instantiate(prefab, root.transform);
                var bow = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
                Assert.That(bow, Is.Not.Null);
                Assert.That(bow.CanBowGuard, Is.True);
                var anim = model.GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                var thigh = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                var knee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                var surfaces = model.GetComponentsInChildren<SkinnedMeshRenderer>().Where(renderer =>
                    renderer.enabled && (renderer.name == "Body" || renderer.name == "TrouserWool" ||
                        renderer.name == "CuirassJerkin" || renderer.name == "BeltPouches")).ToArray();
                Assert.That(surfaces.Any(surface => surface.name == "Body"), Is.True);
                Assert.That(surfaces.Any(surface => surface.name == "TrouserWool"), Is.True);
                var coveredBones = new[] { hips, thigh, knee, anim.GetBoneTransform(HumanBodyBones.Spine),
                    anim.GetBoneTransform(HumanBodyBones.Chest) };
                view.BindBody(root.transform, model);
                view.PresentStance(false);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var frame = new SwingFrame(Vector3.up * 1.64f, Quaternion.identity);
                Vector3 neutralHips = hips.position;
                Quaternion neutralThigh = thigh.rotation;

                Transform Pose(float thighPitch, float pelvisDrop)
                {
                    restore.Invoke(view, null);
                    anim.Update(0f);
                    hips.position = neutralHips - Vector3.up * pelvisDrop;
                    thigh.rotation = Quaternion.AngleAxis(thighPitch, root.transform.right) * neutralThigh;
                    view.Present(bow.weaponId, "", "", false, false, 0f, default, frame);
                    view.PoseNow();
                    var quiver = root.transform.Find("HipQuiver");
                    Assert.That(quiver, Is.Not.Null, "The presented Hollow Bow has no visible hip quiver.");
                    Assert.That(quiver.gameObject.activeSelf, Is.True);

                    var bodyAxis = (thigh.position - knee.position).normalized;
                    float separation = Vector3.Angle(quiver.up, bodyAxis);
                    float penetration = Penetration(quiver.Find("Case"));
                    TestContext.WriteLine($"Pitch {thighPitch:F0}°, pelvis drop {pelvisDrop:F2} m: case-to-thigh " +
                        $"{separation:F2}°, deepest sampled penetration {penetration * 1000f:F2} mm.");
                    Assert.That(separation, Is.LessThan(25f), $"Case-to-thigh angle at thigh pitch {thighPitch}°.");
                    Assert.That(penetration, Is.LessThan(.002f), $"The case intrudes into the visible Archer at thigh pitch {thighPitch}°.");
                    return quiver;
                }

                float Penetration(Transform box)
                {
                    float deepest = float.NegativeInfinity;
                    Vector3 size = box.localScale;
                    foreach (SkinnedMeshRenderer surface in surfaces)
                    {
                        surface.BakeMesh(baked);
                        Vector3[] vertices = baked.vertices;
                        BoneWeight[] weights = surface.sharedMesh.boneWeights;
                        Transform[] bones = surface.bones;
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            if (!coveredBones.Contains(bones[weights[i].boneIndex0])) continue;
                            Vector3 point = box.InverseTransformPoint(surface.transform.TransformPoint(vertices[i]));
                            float depth = Mathf.Min((.5f - Mathf.Abs(point.x)) * size.x,
                                Mathf.Min((.5f - Mathf.Abs(point.y)) * size.y, (.5f - Mathf.Abs(point.z)) * size.z));
                            deepest = Mathf.Max(deepest, depth);
                        }
                    }
                    Assert.That(float.IsInfinity(deepest), Is.False);
                    return deepest;
                }

                Vector3 Mouth(Transform quiver) => hips.InverseTransformPoint(quiver.TransformPoint(RemoteWeaponPresentation.QuiverMouth));
                Vector3 Bottom(Transform quiver) => hips.InverseTransformPoint(quiver.TransformPoint(Vector3.down * .18f));
                var standing = Pose(0f, 0f);
                Vector3 restMouth = Mouth(standing);
                Vector3 restBottom = Bottom(standing);
                var forward = Pose(-32f, 0f);
                Assert.That(Vector3.Distance(Mouth(forward), restMouth), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(Bottom(forward), restBottom), Is.GreaterThan(.12f));
                var back = Pose(22f, 0f);
                Assert.That(Vector3.Distance(Mouth(back), restMouth), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(Bottom(back), restBottom), Is.GreaterThan(.085f));
                var crouched = Pose(-58f, .20f);
                Assert.That(Vector3.Distance(Mouth(crouched), restMouth), Is.LessThan(.003f));
                Assert.That(crouched.TransformPoint(RemoteWeaponPresentation.QuiverMouth).y, Is.LessThan(1.02f));
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(root);
            }
        }
    }
}
