using Emberdelve.Combat;
using Emberdelve.Net;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace Emberdelve.Tests
{
    /// <summary>The owner's combat reaction travels as a kind, a length and an end in server time; it survives the wire and counts down on the owner.</summary>
    public class CombatReactionWireTests
    {
        [Test]
        public void ReactionSurvivesTheWireAndCountsDownOnTheOwner()
        {
            var state = new CombatReactionState(CombatReactionKind.Deflected, 1.0f, 1.267f);
            CombatReactionWire wire = CombatReactionWire.From(state, 100.0);
            Assert.IsTrue(wire.IsValid);

            using (var writer = new FastBufferWriter(64, Allocator.Temp))
            {
                writer.WriteValueSafe(wire);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadValueSafe(out CombatReactionWire decoded);
                    Assert.IsTrue(decoded.Equals(wire));
                    CombatReactionState seen = decoded.At(100.4);
                    Assert.AreEqual(CombatReactionKind.Deflected, seen.Kind);
                    Assert.AreEqual(0.6f, seen.Remaining, 1e-4f);
                    Assert.AreEqual(1.267f, seen.Duration, 1e-5f);
                    Assert.IsFalse(decoded.At(101.5).IsActive, "over at its end");
                }
            }
        }

        [Test]
        public void NoReactionAndMalformedWiresShowNothing()
        {
            Assert.AreEqual(0, CombatReactionWire.From(CombatReactionState.None, 5.0).Kind);
            Assert.IsTrue(default(CombatReactionWire).IsValid);
            Assert.IsFalse(default(CombatReactionWire).At(0.0).IsActive);
            Assert.IsFalse(new CombatReactionWire { Kind = 200, Duration = 1f, EndServerTime = 2.0 }.IsValid, "unknown kind");
            Assert.IsFalse(new CombatReactionWire { Kind = 4, Duration = float.NaN, EndServerTime = 2.0 }.IsValid);
            Assert.IsFalse(new CombatReactionWire { Kind = 4, Duration = 0f, EndServerTime = 2.0 }.IsValid, "a reaction has a length");
            Assert.IsFalse(new CombatReactionWire { Kind = 0, Duration = 1f, EndServerTime = 2.0 }.IsValid, "no reaction has no length");
            Assert.IsFalse(new CombatReactionWire { Kind = 4, Duration = 99f, EndServerTime = 2.0 }.At(1.0).IsActive, "absurd length rejected");
        }

        [Test]
        public void ServerDoesNotRewriteTheSameReactionForClockJitter()
        {
            var a = CombatReactionWire.From(new CombatReactionState(CombatReactionKind.BlockMid, 0.9f, 0.9f), 10.0);
            var later = CombatReactionWire.From(new CombatReactionState(CombatReactionKind.BlockMid, 0.6f, 0.9f), 10.32);
            Assert.IsTrue(a.SameReaction(later), "the same reaction seen 0.3 s later (2 ms of jitter)");
            var next = CombatReactionWire.From(new CombatReactionState(CombatReactionKind.BlockMid, 0.9f, 0.9f), 10.5);
            Assert.IsFalse(a.SameReaction(next), "a new block restarts the reaction");
            var other = CombatReactionWire.From(new CombatReactionState(CombatReactionKind.GuardBroken, 0.9f, 0.9f), 10.0);
            Assert.IsFalse(a.SameReaction(other));
        }
    }
}
