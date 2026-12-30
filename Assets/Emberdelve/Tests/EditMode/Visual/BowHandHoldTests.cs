using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    /// <summary>
    /// The first-person bow hand holds the riser's grip (owner, 7 Dec 2026: "сейчас он вообще в рукоять не попадает"): at rest and
    /// at full draw its hold point is on the grip where other players' bodies hold it, the arm is not stretched to its length, no
    /// finger joint is inside the wood, and the glove's four fingers close onto the leather (their skin within 4 mm of it, none
    /// more than 1 mm into it). Before the fix the bow stood 72 cm ahead, the arm was straight and the hand 9.8 cm short.
    /// </summary>
    public sealed class BowHandHoldTests
    {
        [Test]
        public void BowsShareOnlyTheRigidRiserAndReleaseItAfterTheLastOwner()
        {
            WeaponData data = EmberdelveViewmodelPreview.FindWeapon("hollow_bow");
            var parent = new GameObject("Concurrent bows");
            try
            {
                var a = BowPresentation.Build(parent.transform, data);
                var b = BowPresentation.Build(parent.transform, data);
                Mesh Riser(BowPresentation bow) => bow.transform.Find("Riser").GetComponent<MeshFilter>().sharedMesh;
                var shared = Riser(a);
                Assert.IsTrue(shared);
                Assert.AreSame(shared, Riser(b));
                var limbs = b.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreNotSame(a.GetComponent<MeshFilter>().sharedMesh, limbs);
                var relaxed = limbs.vertices;
                var nock = b.Nock;
                a.SetDraw(1f);
                CollectionAssert.AreEqual(relaxed, limbs.vertices);
                Assert.AreEqual(nock, b.Nock);
                Object.DestroyImmediate(a.gameObject);
                Assert.IsTrue(shared);
                b.SetDraw(1f);
                Assert.AreNotEqual(nock, b.Nock);
                Assert.AreSame(shared, Riser(b));
                Object.DestroyImmediate(b.gameObject);
                Assert.IsTrue(shared == null);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void RepeatedDrawRestoresTheArrowAndUsesTheCurrentStringShape()
        {
            WeaponData data = EmberdelveViewmodelPreview.FindWeapon("hollow_bow");
            var parent = new GameObject("Bow draw fixture");
            try
            {
                var bow = BowPresentation.Build(parent.transform, data);
                Mesh limbs = bow.GetComponent<MeshFilter>().sharedMesh;
                Transform arrow = bow.transform.Find("NockedArrow");
                Vector3[] relaxed = limbs.vertices;
                Assert.That(limbs.bounds.size.y, Is.GreaterThan(.9f));
                bow.SetDraw(1f);
                Vector3[] drawn = limbs.vertices;
                CollectionAssert.AreNotEqual(relaxed, drawn);
                bow.SetDrawShape(0f, .30f);
                bow.PlaceArrow(Vector3.one, Quaternion.identity);
                bow.ShowArrow(false);
                bow.SetDraw(1f);
                Assert.That(arrow.gameObject.activeSelf, Is.True);
                Assert.That(arrow.localPosition, Is.EqualTo(bow.Nock));
                Assert.That(arrow.localPosition.z, Is.EqualTo(-.46f).Within(1e-6f));
                CollectionAssert.AreEqual(drawn, limbs.vertices);
                bow.SetDraw(0f);
                CollectionAssert.AreEqual(relaxed, limbs.vertices);
                Assert.That(arrow.gameObject.activeSelf, Is.False);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [TestCase("archer", 0f)]
        [TestCase("archer", 1f)]
        [TestCase("", 0f)]
        public void FirstPersonBowHandHoldsTheGrip(string classId, float draw)
        {
            WeaponData bowData = EmberdelveViewmodelPreview.FindWeapon("hollow_bow");
            WeaponViewModelSet set = WeaponViewModelSet.Load();
            Assert.That(bowData, Is.Not.Null);
            Assert.That(set, Is.Not.Null);
            var root = new GameObject("BowHandHoldCamera");
            try
            {
                root.transform.position = new Vector3(4000f, 1.66f, 4000f);
                Camera camera = root.AddComponent<Camera>();
                camera.fieldOfView = 70f;
                camera.aspect = 16f / 9f;
                var arms = (GameObject)PrefabUtility.InstantiatePrefab(set.ArmsFor(classId));
                arms.transform.SetParent(root.transform, false);
                FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                driver.Bind(null, camera, set);
                driver.SetWeapons(bowData, null);
                WeaponVisualRig rig = WeaponVisualBuilder.Build(bowData, root.transform, root.transform);
                driver.SetVisual(rig);
                AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState));
                EmberdelveFirstPersonArms.PoseInstance(arms, idle, .3f);
                rig.SetDrawProgress(draw);
                BowPresentation bow = rig.GetComponentInChildren<BowPresentation>();
                driver.PoseBow(root.transform, bow, draw, -1f);

                Animator animator = driver.Animator;
                Transform B(HumanBodyBones bone) => animator.GetBoneTransform(bone);
                Assert.That(BowHandFit.HoldPoint(B(HumanBodyBones.LeftHand), B(HumanBodyBones.LeftIndexProximal), B(HumanBodyBones.LeftMiddleProximal),
                    B(HumanBodyBones.LeftRingProximal), B(HumanBodyBones.LeftLittleProximal), true, out Vector3 hold, out _, out float indexAbove), Is.True);
                float miss = Vector3.Distance(hold, bow.transform.TransformPoint(BowHandFit.GripOnBow(indexAbove)));
                Assert.That(miss, Is.LessThan(.01f), "hold point off the grip by " + (miss * 100f).ToString("0.0") + " cm");

                Transform upper = B(HumanBodyBones.LeftUpperArm), lower = B(HumanBodyBones.LeftLowerArm), hand = B(HumanBodyBones.LeftHand);
                float stretch = Vector3.Distance(upper.position, hand.position)
                    / (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position));
                Assert.That(stretch, Is.LessThan(.985f), "bow arm straight (" + stretch.ToString("0.000") + " of its length)");

                for (var bone = HumanBodyBones.LeftThumbProximal; bone <= HumanBodyBones.LeftLittleDistal; bone++)
                {
                    Transform joint = B(bone);
                    if (joint == null) continue;
                    float clearance = BowHandFit.Clearance(bow.transform, joint.position);
                    Assert.That(clearance, Is.GreaterThan(0f), bone + " joint " + (-clearance * 1000f).ToString("0.0") + " mm inside the riser");
                }

                // The glove's skin: no finger sinks into the leather, and each of the four fingers closes onto it.
                var fingerOf = new Dictionary<Transform, int>();
                for (int finger = 0; finger < 4; finger++)
                    for (int joint = 0; joint < 3; joint++)
                    {
                        Transform bone = B(HumanBodyBones.LeftIndexProximal + finger * 3 + joint);
                        if (bone != null) fingerOf[bone] = finger;
                    }
                var deepest = new float[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue };
                foreach (SkinnedMeshRenderer skin in arms.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || skin.sharedMesh == null) continue;
                    var baked = new Mesh();
                    try
                    {
                        skin.BakeMesh(baked, true);
                        Vector3[] vertices = baked.vertices;
                        BoneWeight[] weights = skin.sharedMesh.boneWeights;
                        Transform[] bones = skin.bones;
                        Matrix4x4 toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                        for (int v = 0; v < vertices.Length && v < weights.Length; v++)
                        {
                            BoneWeight w = weights[v];
                            int most = w.boneIndex0;
                            float weight = w.weight0;
                            if (w.weight1 > weight) { most = w.boneIndex1; weight = w.weight1; }
                            if (w.weight2 > weight) { most = w.boneIndex2; weight = w.weight2; }
                            if (w.weight3 > weight) most = w.boneIndex3;
                            if (most < 0 || most >= bones.Length || bones[most] == null || !fingerOf.TryGetValue(bones[most], out int finger)) continue;
                            deepest[finger] = Mathf.Min(deepest[finger], BowHandFit.Clearance(bow.transform, toWorld.MultiplyPoint3x4(vertices[v])));
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(baked);
                    }
                }
                string[] names = { "index", "middle", "ring", "little" };
                for (int finger = 0; finger < 4; finger++)
                {
                    Assert.That(deepest[finger], Is.LessThan(float.MaxValue), names[finger] + " finger has no skin");
                    Assert.That(deepest[finger], Is.GreaterThan(-.001f), names[finger] + " finger " + (-deepest[finger] * 1000f).ToString("0.0") + " mm into the leather");
                    Assert.That(deepest[finger], Is.LessThan(.004f), names[finger] + " finger " + (deepest[finger] * 1000f).ToString("0.0") + " mm off the grip");
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
