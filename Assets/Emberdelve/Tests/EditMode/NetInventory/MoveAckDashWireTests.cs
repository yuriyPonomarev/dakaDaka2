using Emberdelve.Net;
using Emberdelve.Net.Rules;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace Emberdelve.Tests
{
    /// <summary>The movement Ack carries a dash in progress, so a client replaying from it dashes too; a walking Ack stays as small as before.</summary>
    public class MoveAckDashWireTests
    {
        private static MoveAckWire RoundTrip(in MoveAckWire wire, out int bytes)
        {
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe(wire);
                bytes = writer.Length;
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadValueSafe(out MoveAckWire decoded);
                    return decoded;
                }
            }
        }

        [Test]
        public void ADashInProgressSurvivesTheWire()
        {
            var state = new PredictedState { X = 1f, Y = 2f, Z = 3f, CapsuleHeight = 1.8f, Crouched = true,
                DashRemaining = 0.18f, DashSpeed = 12f, DashDirX = 0.6f, DashDirZ = -0.8f };
            PredictedState back = RoundTrip(MoveAckWire.From(7, 40, state), out _).ToState();
            Assert.IsTrue(back.IsDashing);
            Assert.IsTrue(back.Crouched);
            Assert.AreEqual(0.18f, back.DashRemaining, 1e-6f);
            Assert.AreEqual(12f, back.DashSpeed, 1e-6f);
            Assert.AreEqual(0.6f, back.DashDirX, 1e-6f);
            Assert.AreEqual(-0.8f, back.DashDirZ, 1e-6f);
            Assert.IsTrue(back.IsFinite);
        }

        [Test]
        public void AWalkingAckCarriesNoDashNumbers()
        {
            var walking = new PredictedState { X = 1f, Y = 2f, Z = 3f, CapsuleHeight = 1.8f };
            var dashing = walking;
            dashing.DashRemaining = 0.2f; dashing.DashSpeed = 10f; dashing.DashDirX = 1f;
            PredictedState back = RoundTrip(MoveAckWire.From(1, 1, walking), out int walkBytes).ToState();
            RoundTrip(MoveAckWire.From(1, 1, dashing), out int dashBytes);
            Assert.IsFalse(back.IsDashing);
            Assert.AreEqual(0f, back.DashSpeed);
            Assert.AreEqual(walkBytes + 16, dashBytes, "the four dash floats are written only while dashing");
        }

        [Test]
        public void AirTimeAndTheLandingSlowdownSurviveTheWireOnlyWhenPresent()
        {
            var grounded = new PredictedState { X = 1f, Y = 2f, Z = 3f, CapsuleHeight = 1.8f };
            var falling = grounded;
            falling.AirTime = 0.55f;
            var landed = grounded;
            landed.LandingSlow = 0.06f;
            RoundTrip(MoveAckWire.From(1, 1, grounded), out int groundBytes);
            PredictedState fallBack = RoundTrip(MoveAckWire.From(1, 1, falling), out int fallBytes).ToState();
            PredictedState landBack = RoundTrip(MoveAckWire.From(1, 1, landed), out _).ToState();
            Assert.AreEqual(groundBytes + 8, fallBytes, "air time and the landing slowdown are written only off the ground or while slowed");
            Assert.AreEqual(0.55f, fallBack.AirTime, 1e-6f);
            Assert.AreEqual(0.06f, landBack.LandingSlow, 1e-6f);
            Assert.IsTrue(landBack.IsFinite);
        }
    }
}
