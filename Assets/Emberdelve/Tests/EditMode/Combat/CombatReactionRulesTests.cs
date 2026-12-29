using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>
    /// Combat reactions for presentation: the block strength names the same thresholds as the lockout, a broken guard wins over a
    /// parried attack over a block reaction, the state never carries nonsense, and the first-person knock-back is back at zero when
    /// the lockout ends.
    /// </summary>
    public sealed class CombatReactionRulesTests
    {
        [Test]
        public void BlockKindNamesTheSameThresholdsAsTheLockout()
        {
            var tuning = new CombatFlowTuning();
            (float power, float resist, CombatReactionKind kind)[] cases =
            {
                (10f, 15f, CombatReactionKind.BlockWeak),
                (12f, 15f, CombatReactionKind.BlockMid),
                (30f, 15f, CombatReactionKind.BlockHeavy),
                (0f, 15f, CombatReactionKind.BlockWeak),
                (20f, 0f, CombatReactionKind.BlockWeak),
                (float.NaN, 15f, CombatReactionKind.BlockWeak),
            };
            foreach (var c in cases)
            {
                CombatReactionKind kind = CombatReactionRules.BlockKind(c.power, c.resist, tuning);
                Assert.AreEqual(c.kind, kind, $"power {c.power} resist {c.resist}");
                Assert.AreEqual(CombatFlowRules.BlockReactionSeconds(c.power, c.resist, tuning),
                    CombatReactionRules.BlockSeconds(kind, tuning), 1e-6f, "the shown reaction lasts exactly the lockout");
            }
            Assert.AreEqual(0f, CombatReactionRules.BlockSeconds(CombatReactionKind.Deflected, tuning), "only block kinds have a block time");
        }

        [Test]
        public void BrokenGuardWinsOverParriedOverBlock()
        {
            var block = new CombatReactionState(CombatReactionKind.BlockMid, 0.5f, 0.9f);
            var deflected = new CombatReactionState(CombatReactionKind.Deflected, 1f, 1.267f);
            var broken = new CombatReactionState(CombatReactionKind.GuardBroken, 0.3f, 0.8f);
            Assert.AreEqual(CombatReactionKind.GuardBroken, CombatReactionRules.Pick(broken, deflected, block).Kind);
            Assert.AreEqual(CombatReactionKind.Deflected, CombatReactionRules.Pick(default, deflected, block).Kind);
            Assert.AreEqual(CombatReactionKind.BlockMid, CombatReactionRules.Pick(default, default, block).Kind);
            Assert.IsFalse(CombatReactionRules.Pick(default, default, default).IsActive);
        }

        [Test]
        public void StateRejectsNonsenseAndCountsDown()
        {
            Assert.IsFalse(new CombatReactionState(CombatReactionKind.Deflected, float.NaN, 1f).IsActive);
            Assert.IsFalse(new CombatReactionState(CombatReactionKind.Deflected, 1f, 0f).IsActive);
            Assert.IsFalse(new CombatReactionState(CombatReactionKind.Deflected, -0.1f, 1f).IsActive);
            Assert.IsFalse(new CombatReactionState(CombatReactionKind.None, 1f, 1f).IsActive);

            var s = new CombatReactionState(CombatReactionKind.Deflected, 5f, 1.25f);
            Assert.AreEqual(1.25f, s.Remaining, 1e-6f, "never more left than the whole reaction");
            Assert.AreEqual(0f, s.Progress, 1e-6f);

            var later = s.Advanced(0.5f);
            Assert.AreEqual(CombatReactionKind.Deflected, later.Kind);
            Assert.AreEqual(0.75f, later.Remaining, 1e-5f);
            Assert.AreEqual(0.4f, later.Progress, 1e-5f);
            Assert.IsFalse(s.Advanced(2f).IsActive, "it ends; it never wraps or turns into another reaction");
            Assert.AreEqual(s.Remaining, s.Advanced(float.NaN).Remaining, "a nonsense step changes nothing");
        }

        [Test]
        public void EnvelopeRisesHoldsAndIsZeroAtBothEnds()
        {
            Assert.AreEqual(0f, Emberdelve.Player.CombatReactionPose.Envelope(0f, 0.12f, 0.55f));
            Assert.AreEqual(0f, Emberdelve.Player.CombatReactionPose.Envelope(1f, 0.12f, 0.55f));
            Assert.AreEqual(1f, Emberdelve.Player.CombatReactionPose.Envelope(0.3f, 0.12f, 0.55f), 1e-6f);
            Assert.Less(Emberdelve.Player.CombatReactionPose.Envelope(0.06f, 0.12f, 0.55f), 1f);
            Assert.Greater(Emberdelve.Player.CombatReactionPose.Envelope(0.06f, 0.12f, 0.55f), 0f);
            Assert.Less(Emberdelve.Player.CombatReactionPose.Envelope(0.95f, 0.12f, 0.55f), 0.1f, "nearly back in pose just before the lockout ends");
            Assert.AreEqual(0f, Emberdelve.Player.CombatReactionPose.Envelope(float.NaN, 0.12f, 0.55f));
        }

        [Test]
        public void FirstPersonKnockBackFollowsTheReaction()
        {
            Assert.AreEqual(0f, CombatReactionPose.Sample(CombatReactionState.None, false).Weight);

            var parried = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.Deflected, 0.9f, 1.267f), false);
            Assert.Greater(parried.Weight, 0.99f);
            // Reference Deflected (first-person montage, 5 Dec 2026 study): the parried weapon drops below the picture.
            Assert.Less(parried.Right.y, -0.25f, "a parried weapon drops out of the picture");
            Assert.Less(parried.Right.z, 0f, "and does not go on towards the target");

            var weak = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.BlockWeak, 0.3f, 0.45f), false);
            var mid = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.BlockMid, 0.6f, 0.9f), false);
            var heavy = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.BlockHeavy, 0.87f, 1.3f), false);
            Assert.Less(weak.Right.z, 0f);
            Assert.Less(heavy.Right.z, weak.Right.z, "a heavy hit pushes the guard further back than a light one");
            Assert.Less(mid.Right.y, weak.Right.y, "a held hit pushes the guard down as well as back, more for a harder hit");
            Assert.Less(heavy.Right.y, mid.Right.y);
            Assert.Less(heavy.Right.y, -0.3f, "a heavy hit knocks the guard out of the picture");

            var rangedHeavy = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.BlockHeavy, 0.87f, 1.3f), false, rangedGuard: true);
            Assert.Less(rangedHeavy.Right.z, 0f, "a bow or crossbow guard is pushed straight back");
            Assert.Greater(rangedHeavy.Right.y, 0f);

            var shieldBlock = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.BlockHeavy, 0.87f, 1.3f), true);
            Assert.AreEqual(Vector3.zero, shieldBlock.Right, "with a shield the shield takes the push, not the sword hand");
            Assert.Less(shieldBlock.Left.z, 0f);

            var broken = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.GuardBroken, 0.6f, 0.8f), true);
            Assert.Less(broken.Left.y, 0f, "a broken shield guard is knocked down");
            Assert.Less(broken.Right.y, 0f);

            var ending = CombatReactionPose.Sample(new CombatReactionState(CombatReactionKind.Deflected, 0.001f, 1.267f), false);
            Assert.Less(ending.Right.magnitude, 0.001f, "the hands are back in their pose when the player can act again");

            var half = CombatReactionPose.Scale(heavy, 0.5f);
            Assert.AreEqual(heavy.Right.z * 0.5f, half.Right.z, 1e-6f);
            Assert.AreEqual(Quaternion.Angle(Quaternion.identity, heavy.RightTurn) * 0.5f,
                Quaternion.Angle(Quaternion.identity, half.RightTurn), 0.05f);
            Assert.AreEqual(0f, CombatReactionPose.Scale(heavy, 0f).Weight, "a riposte swing takes the hands back completely");
            Assert.AreEqual(0f, CombatReactionPose.Scale(heavy, float.NaN).Weight);
        }
    }
}
