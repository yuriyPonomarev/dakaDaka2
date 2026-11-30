using Emberdelve.Stats;
using NUnit.Framework;

namespace Emberdelve.Combat.Tests
{
    /// <summary>Reference movement modifiers: crouch x0.65, backpedal x0.6, landing x0.65 for 0.1 s after 0.4 s in the air, cap 500/300.</summary>
    public sealed class MovementModifierRulesTests
    {
        [Test]
        public void ABackpedalIsSlowedAndAStrafeIsNot()
        {
            Assert.AreEqual(1f, MovementModifierRules.BackwardFactor(0f, 1f), 1e-6f);
            Assert.AreEqual(1f, MovementModifierRules.BackwardFactor(1f, 0f), 1e-6f);
            Assert.AreEqual(1f, MovementModifierRules.BackwardFactor(0f, 0f), 1e-6f);
            Assert.AreEqual(0.6f, MovementModifierRules.BackwardFactor(0f, -1f), 1e-6f);
            // a half-strength backpedal is still a backpedal: the share, not the stick depth, decides
            Assert.AreEqual(0.6f, MovementModifierRules.BackwardFactor(0f, -0.5f), 1e-6f);
            float diagonal = MovementModifierRules.BackwardFactor(0.7071f, -0.7071f);
            Assert.That(diagonal, Is.GreaterThan(0.6f).And.LessThan(1f));
        }

        [Test]
        public void TheReferenceNumbers()
        {
            Assert.AreEqual(0.65f, MovementModifierRules.Crouch, 1e-6f);
            Assert.AreEqual(0.65f, MovementModifierRules.Landed, 1e-6f);
            Assert.AreEqual(0.4f, MovementModifierRules.LandingAirTime, 1e-6f);
            Assert.AreEqual(0.1f, MovementModifierRules.LandingSlowTime, 1e-6f);
            Assert.AreEqual(4.3f * 5f / 3f, AttributeRules.MaxMoveSpeed, 1e-4f);
            Assert.AreEqual(AttributeRules.MaxMoveSpeed, AttributeRules.ClampMoveSpeed(9f), 1e-6f);
        }
    }
}
