using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Movement;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Tests.Visual
{
    public sealed class PlayerWalkPresentationTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("Warrior")]
        [TestCase("Archer")]
        public void NormalForwardTravelSelectsWalkingClipAndSprintSelectsRun(string className)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{className}.asset");
            Assert.That(data, Is.Not.Null);
            var carrier = new GameObject(className + " walking presentation");
            try
            {
                var rig = carrier.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var movement = carrier.GetComponent<PlayerMovement>();
                // EditMode does not call the runtime Awake that wires these references.
                Set(movement, "controller", carrier.GetComponent<CharacterController>());
                Set(rig, "movement", movement);
                Set(rig, "_class", data);
                movement.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = carrier.GetComponent<PlayerAvatar>();
                var animator = carrier.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var walkClip = Observe(avatar, animator, movement.ResolveGroundSpeed(false, false), "Walk");
                if (className == "Archer")
                {
                    var strideClip = Observe(avatar, animator, 5.245f, "Walk");
                    float cyclesPerSecond = animator.GetFloat("LocoScale") / strideClip.length;
                    Assert.That(cyclesPerSecond, Is.InRange(1.95f, 2.1f), "Normal geared travel should keep the longer walking step.");
                }
                var sprintClip = Observe(avatar, animator, movement.ResolveGroundSpeed(true, false), "Run");
                Assert.That(AssetDatabase.GetAssetPath(walkClip),
                    Is.EqualTo("Assets/Emberdelve/Art/Models/Meshy/CryptDelver/Animations/Walk.fbx"));
                Assert.That(sprintClip, Is.Not.SameAs(walkClip));
            }
            finally
            {
                Object.DestroyImmediate(carrier);
            }
        }

        private static AnimationClip Observe(PlayerAvatar avatar, Animator animator, float metresPerSecond, string expectedState)
        {
            // Begin at steady travel: the previous filtered velocity and the next observed
            // displacement agree, regardless of the Editor delta or its zero-delta frame.
            Vector3 velocity = avatar.transform.forward * metresPerSecond;
            Set(avatar, "_velocity", velocity);
            Set(avatar, "_lastPosition", avatar.transform.position - velocity * Time.deltaTime);
            typeof(PlayerAvatar).GetMethod("LateUpdate", Private).Invoke(avatar, null);
            animator.Update(0f);
            animator.Update(.25f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + expectedState), Is.True,
                $"Expected {expectedState} at {metresPerSecond:F2} m/s.");
            return animator.GetCurrentAnimatorClipInfo(0)[0].clip;
        }

        private static void Set(object target, string field, object value)
        {
            target.GetType().GetField(field, Private).SetValue(target, value);
        }
    }
}
