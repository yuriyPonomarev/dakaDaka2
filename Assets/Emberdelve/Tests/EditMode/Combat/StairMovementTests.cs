using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Movement;
using Emberdelve.Net.Rules;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class StairMovementTests
    {
        const float Speed = 5.245f;
        const float Dt = 1f / 30f;
        readonly Vector3 origin = new Vector3(330f, 100f, 330f);
        GameObject scene;
        CharacterClassData data;
        CharacterController cc;
        PlayerMovement motor;
        MoveInputFrame walk;

        [SetUp]
        public void SetUp()
        {
            scene = new GameObject("Stair test");
            var actor = new GameObject("Archer");
            actor.transform.SetParent(scene.transform);
            actor.transform.position = origin + new Vector3(-1f, .03f, 0f);
            cc = actor.AddComponent<CharacterController>();
            cc.skinWidth = .03f;
            cc.slopeLimit = 52f;
            cc.stepOffset = .32f;
            motor = actor.AddComponent<PlayerMovement>();
            typeof(PlayerMovement).GetField("controller", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(motor, cc);
            data = ScriptableObject.CreateInstance<CharacterClassData>();
            data.moveSpeed = Speed;
            data.standHeight = 1.75f;
            data.jumpHeight = 1.25f;
            motor.ApplyClass(data, 1 << 0);
            actor.layer = 2;
            walk = new MoveInputFrame { MoveY = 1f, Yaw = 90f };
            Floor(-4f, 0f, 0f);
        }

        void Floor(float start, float end, float top)
        {
            var tile = new GameObject("Floor");
            tile.transform.SetParent(scene.transform);
            tile.transform.position = origin + new Vector3((start + end) / 2f, top - .5f, 0f);
            tile.AddComponent<BoxCollider>().size = new Vector3(end - start, 1f, 3f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(scene);
            Object.DestroyImmediate(data);
        }

        void Stairs()
        {
            for (int i = 1; i <= 16; ++i) Floor(.36f * (i - 1), .36f * i, -.2f * i);
            Physics.SyncTransforms();
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void WalkDownCemeteryPitchWithoutSustainedFlight(int hz)
        {
            Stairs();
            int miss = 0, longest = 0;
            for (int i = 0; i < hz * 4 / 5; ++i)
            {
                motor.Step(in walk, 1f / hz);
                miss = (cc.collisionFlags & CollisionFlags.Below) == 0 ? miss + 1 : 0;
                longest = Mathf.Max(longest, miss);
            }
            Assert.That(cc.transform.position.x - origin.x, Is.InRange(2.6f, 3.3f));
            Assert.That(cc.transform.position.y - origin.y, Is.InRange(-1.9f, -1.2f));
            Assert.That(longest, Is.LessThanOrEqualTo(hz / 10), "Continuous time without actual Below must stay within 100 ms");
            Assert.That(motor.LandingSlowRemaining, Is.Zero);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void FlatApproachOnlyCarriesSpeedIntoCompatibleDirections(int hz)
        {
            Physics.SyncTransforms();
            float dt = 1f / hz;
            motor.CapturePredictionState(out var state);
            state.VerticalVelocity = -2f;
            state.PlanarVx = Speed;
            foreach (float yaw in new[] { 90f, 100f, 135f, 0f, -90f })
            {
                motor.RestorePredictionState(in state);
                var input = new MoveInputFrame { MoveY = 1f, Yaw = yaw };
                motor.Step(in input, dt);
                Vector3 desired = motor.DesiredMoveIntent;
                Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Assert.That(Vector3.Dot(desired.normalized, direction), Is.GreaterThan(.999f));
                if (yaw == 90f || yaw == 100f)
                    Assert.That(desired.magnitude, Is.EqualTo(Speed).Within(.0001f));
                else if (yaw == 135f)
                    Assert.That(desired.magnitude, Is.InRange(.7f * Speed, .95f * Speed));
                else
                    Assert.That(desired.magnitude, Is.EqualTo(Speed * 11f * dt).Within(.0001f));
            }

            motor.Step(default, dt);
            Assert.That(motor.DesiredMoveIntent, Is.EqualTo(Vector3.zero), "Do not coast on release");
        }

        // A diagonal push into a wall slides along it at the walk's share along the wall, at any frame rate.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void DiagonalPushIntoAWallSlidesAtTheProjectedSpeed(int hz)
        {
            Floor(0f, 8f, 0f);
            var wall = new GameObject("Wall");
            wall.transform.SetParent(scene.transform);
            wall.transform.position = origin + new Vector3(2f, 1f, 1.1f);
            wall.AddComponent<BoxCollider>().size = new Vector3(12f, 3f, 1f);
            Physics.SyncTransforms();
            var push = new MoveInputFrame { MoveY = 1f, Yaw = 45f };
            float dt = 1f / hz;
            for (int i = 0; i < hz * 2 / 5; ++i) motor.Step(in push, dt);
            float x0 = cc.transform.position.x;
            int frames = hz / 5;
            for (int i = 0; i < frames; ++i) motor.Step(in push, dt);
            float slide = (cc.transform.position.x - x0) / (frames * dt);
            Assert.That(cc.transform.position.z - origin.z, Is.LessThan(.6f), "the wall stops the push across it");
            Assert.That(slide, Is.EqualTo(Speed * Mathf.Cos(45f * Mathf.Deg2Rad)).Within(.06f * Speed),
                $"slide speed at {hz} Hz");
        }

        [Test]
        public void ReplayAfterTeleportFollowsSameTreads()
        {
            Stairs();
            for (int i = 0; i < 10; ++i) motor.Step(in walk, Dt);
            motor.CapturePredictionState(out var state);
            var position = cc.transform.position;
            for (int i = 0; i < 10; ++i) motor.Step(in walk, Dt);
            var expected = cc.transform.position;
            motor.TeleportTo(position);
            motor.RestorePredictionState(in state);
            for (int i = 0; i < 10; ++i) motor.Step(in walk, Dt);
            Assert.That(Vector3.Distance(cc.transform.position, expected), Is.LessThan(.005f));
        }

        [Test]
        public void JumpFromEdgeKeepsLaunchSpeed()
        {
            Stairs();
            for (int i = 0; i < 7; ++i) motor.Step(in walk, Dt);
            float y = cc.transform.position.y;
            walk.Flags = MoveInputFrame.FlagJump;
            motor.Step(in walk, Dt);
            Assert.That(cc.transform.position.y - y, Is.EqualTo((Mathf.Sqrt(38f * data.jumpHeight) - 19f * Dt) * Dt).Within(.002f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ContinuousSlopeAndItsFlatRunoutKeepGravity(bool runout)
        {
            // Centre the top face, or its downhill edge, under the starting root.
            // Both rays fit the step budget despite the smooth ramp.
            Vector3 lip = origin + Vector3.right * 2f;
            var ramp = new GameObject("Continuous slope");
            ramp.transform.SetParent(scene.transform);
            ramp.transform.rotation = Quaternion.Euler(0f, 0f, -30f);
            ramp.transform.position = lip - ramp.transform.up * .5f;
            if (runout)
            {
                ramp.transform.position -= ramp.transform.right;
                Floor(2f, 4f, 0f);
            }
            ramp.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 3f);
            motor.TeleportTo(lip + Vector3.up * .18f);
            motor.CapturePredictionState(out var state);
            state.PlanarVx = Speed;
            state.VerticalVelocity = -2f;
            motor.RestorePredictionState(in state);
            Physics.SyncTransforms();

            float y = cc.transform.position.y;
            motor.Step(in walk, Dt);
            Assert.That(motor.IsGrounded, Is.True);
            Assert.That(cc.transform.position.x - lip.x, Is.EqualTo(Speed * Dt).Within(.002f));
            Assert.That(y - cc.transform.position.y, Is.EqualTo((2f + 19f * Dt) * Dt).Within(.002f));
        }

        [TestCase(0f)]
        [TestCase(.6f)]
        [TestCase(float.PositiveInfinity)]
        public void FlatAndDeepEdgeKeepOriginalMotion(float drop)
        {
            if (!float.IsInfinity(drop)) Floor(0f, 5f, -drop);
            Physics.SyncTransforms();
            for (int i = 0; i < 8; ++i) motor.Step(in walk, Dt);
            float y = cc.transform.position.y;
            motor.Step(in walk, Dt);
            Assert.That(cc.transform.position.x - origin.x, Is.InRange(.22f, .33f), "Past the lip and still within one capsule radius");
            Assert.That(motor.IsGrounded, Is.True, "The broad pre-move check still overlaps the upper floor");
            float down = y - cc.transform.position.y;
            Assert.That(down, Is.EqualTo(drop == 0f ? 0f : (2f + 19f * Dt) * Dt).Within(.002f));
        }
    }
}
