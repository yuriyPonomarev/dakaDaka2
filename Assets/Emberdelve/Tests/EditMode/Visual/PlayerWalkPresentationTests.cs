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

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void CommonBodyAbsorbsFootfallWithoutMovingBootsOrDelayingYaw(int hz)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            var model = Object.Instantiate(data.characterVisual);
            try
            {
                Animator animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var body = model.AddComponent<RemoteWeaponPresentation>();
                body.BindBody(model.transform, model);
                var settle = typeof(RemoteWeaponPresentation).GetMethod("SteadyWalkingPosture", Private);
                var reset = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Vector3 rest = hips.localPosition;
                float high = float.NegativeInfinity, low = float.PositiveInfinity;
                float dt = 1f / hz;
                body.PresentStance(false);
                for (int tick = 0; tick < hz; tick++)
                {
                    reset.Invoke(body, null);
                    hips.localPosition = rest;
                    model.transform.rotation = Quaternion.Euler(0f, tick < hz / 2 ? 0f : 90f, 0f);
                    // A 36 mm vertical oscillation at four footfalls per second.
                    hips.position += Vector3.up * (.018f * Mathf.Sin(tick * dt * 8f * Mathf.PI));
                    Vector3 a = left.position, b = right.position;
                    Vector3 forward = head.forward;
                    settle.Invoke(body, new object[] { dt });
                    if (tick < hz / 2) continue;
                    Assert.That(Vector3.Distance(a, left.position), Is.LessThan(.002f));
                    Assert.That(Vector3.Distance(b, right.position), Is.LessThan(.002f));
                    Assert.That(Vector3.Distance(forward, head.forward), Is.LessThan(.0001f));
                    high = Mathf.Max(high, head.position.y);
                    low = Mathf.Min(low, head.position.y);
                }
                Assert.That(high - low, Is.LessThan(.012f));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void HeadingChangesDoNotTwistTheChestBackBeforeTurning(int hz)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
            var actor = new GameObject("Heading change");
            try
            {
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                Set(motor, "controller", actor.GetComponent<CharacterController>());
                Set(rig, "movement", motor);
                Set(rig, "_class", data);
                motor.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = actor.GetComponent<PlayerAvatar>();
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var move = typeof(PlayerAvatar).GetMethod("PoseGroundMovement", Private);
                var clear = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var late = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
                var model = actor.transform.Find("ClassAvatar");
                var anim = model.GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                float dt = 1f / hz;
                const float speed = 3.8f;
                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                Assert.That(BodyFirstPersonView.EyeInHead(anim, model, data.standEyeHeight, out var inHead, out _), Is.True);
                void Track(Vector3 direction, float goal)
                {
                    float error = 180f;
                    Vector3 previous = Vector3.zero;
                    Vector3 delta = direction.normalized * (speed * dt);
                    for (int tick = 0; tick < hz; tick++)
                    {
                        clear.Invoke(body, null);
                        actor.transform.position += delta;
                        anim.Update(dt);
                        var frame = new SwingFrame(actor.transform.position + Vector3.up * data.standEyeHeight, actor.transform.rotation);
                        avatar.PresentCombat(weapon.weaponId, "", "", false, false, 0f, default, frame, bot: true);
                        move.Invoke(avatar, new object[] { delta, dt });
                        late.Invoke(body, new object[] { dt });
                        Vector3 eye = head.position + head.rotation * inHead - actor.transform.position;
                        if (tick >= hz / 2 && direction == Vector3.right)
                            Assert.That(Vector3.Distance(eye, previous), Is.LessThan(.015f),
                                $"Unstable lateral posture at {hz} Hz, tick {tick}");
                        previous = eye;
                        float yaw = Vector3.SignedAngle(actor.transform.forward, model.forward, Vector3.up);
                        float remaining = Mathf.Abs(Mathf.DeltaAngle(goal, yaw));
                        Assert.That(remaining, Is.LessThanOrEqualTo(error + .01f),
                            $"Chest reversed on {direction} at tick {tick}");
                        error = remaining;
                    }
                    Assert.That(error, Is.LessThan(.15f));
                }
                Track(Vector3.forward, 0f);
                Track(Vector3.right, 11f);
                Track(Vector3.back + Vector3.left, 45f);
            }
            finally { Object.DestroyImmediate(actor); }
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
