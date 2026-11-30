using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Visual.Tests
{
    public sealed class OathbrokenKnightMixamoTests
    {
        private const string ModelPath =
            "Assets/Emberdelve/Art/Models/Original/OathbrokenKnightMixamoTest/OathbrokenKnight-Mixamo-Test";

        [Test]
        public void ImportAndControllerPlayTheOneImpactOnTheFittedRig()
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(ModelPath + ".fbx").OfType<AnimationClip>()
                .Single(candidate => candidate.name == "MixamoImpactTest");
            Assert.That(clip.isLooping, Is.False);
            Assert.That(clip.length, Is.EqualTo(53f / 30f).Within(.06f));

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            var instance = Object.Instantiate(prefab);
            try
            {
                var animator = instance.GetComponentInChildren<Animator>();
                Assert.That(animator, Is.Not.Null);
                Assert.That(animator.avatar, Is.Not.Null);
                Assert.That(animator.avatar.isValid, Is.True);
                Assert.That(animator.applyRootMotion, Is.False);
                Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
                Assert.That(animator.runtimeAnimatorController.animationClips, Is.EquivalentTo(new[] { clip }));

                var bones = instance.GetComponentsInChildren<Transform>();
                var head = bones.Single(bone => bone.name == "Head");
                var hand = bones.Single(bone => bone.name == "Hand_L");
                var sword = bones.Single(bone => bone.name == "SwordSocket");
                var foot = bones.Single(bone => bone.name == "Foot_L");

                clip.SampleAnimation(instance, 0f);
                Quaternion start = head.rotation;
                Vector3 grip = sword.InverseTransformPoint(hand.position);
                Vector3 sole = foot.position;
                float headSwing = 0f;
                for (int i = 0; i <= 48; ++i)
                {
                    clip.SampleAnimation(instance, clip.length * i / 48f);
                    headSwing = Mathf.Max(headSwing, Quaternion.Angle(start, head.rotation));
                    Assert.That(Vector3.Distance(grip, sword.InverseTransformPoint(hand.position)), Is.LessThan(.002f));
                    Assert.That(Vector3.Distance(sole, foot.position), Is.LessThan(.002f));
                }
                Assert.That(headSwing, Is.GreaterThan(20f));
                Assert.That(Quaternion.Angle(start, head.rotation), Is.LessThan(1f));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
