using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Stats;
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

        [TestCase(1f)]
        [TestCase(-1f)]
        public void RaisingAndLoweringShieldKeepsAnOrdinaryWalkerInWalk(float travelSign)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            var shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
            var carrier = new GameObject("Shield guard walk");
            try
            {
                var rig = carrier.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var movement = carrier.GetComponent<PlayerMovement>();
                Set(movement, "controller", carrier.GetComponent<CharacterController>());
                Set(rig, "movement", movement);
                Set(rig, "_class", data);
                movement.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = carrier.GetComponent<PlayerAvatar>();
                var animator = carrier.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);

                float direction = travelSign * MovementModifierRules.BackwardFactor(0f, travelSign);
                float walking = direction * movement.ResolveGroundSpeed(false, false);
                Observe(avatar, animator, walking, "Walk");
                float blend = 1f - Mathf.Exp(-Time.deltaTime / .08f);
                float measured = walking;
                foreach (bool guarding in new[] { true, false })
                {
                    movement.SetGuardActive(guarding, shield.guardMoveMultiplier);
                    float actual = direction * movement.ResolveGroundSpeed(false, false);
                    for (int tick = 0; tick < 8; ++tick)
                    {
                        measured = Mathf.Lerp(measured, actual, blend);
                        Observe(avatar, animator, measured, "Walk");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(carrier);
            }
        }

        [TestCase(false, "Walk")]
        [TestCase(true, "Run")]
        public void ReplicatedShieldGuardInfersGaitWithoutOwnerInput(bool sprint, string expected)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_ArmingSword.asset");
            var shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
            var carrier = new GameObject("Observed shield guard");
            try
            {
                var rig = carrier.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                Set(rig, "_class", data);
                PlayerAvatar.Bind(rig);
                var avatar = carrier.GetComponent<PlayerAvatar>();
                var animator = carrier.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                avatar.PresentCombat(sword.weaponId, shield.weaponId, "", true, false, 0f, default, default);
                float held = CombatFlowRules.HeldFactor(sword, shield, true);
                float dex = AttributeCurveProfile.CaptureMovement(data.attributeCurveProfile).Evaluate(data.dexterity);
                float speed = (sprint ? data.sprintSpeed : data.moveSpeed) * held * dex * shield.guardMoveMultiplier;
                Observe(avatar, animator, speed, expected);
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
