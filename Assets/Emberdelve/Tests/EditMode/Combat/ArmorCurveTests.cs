using Emberdelve.Combat;
using NUnit.Framework;

namespace Emberdelve.Combat.Tests
{
    /// <summary>The armor curve: reference breakpoints, 0 up to 10 armor (our choice), the 95 % cap, and penetration can only cancel it.</summary>
    public sealed class ArmorCurveTests
    {
        [Test]
        public void ReductionFollowsTheReferenceBreakpoints()
        {
            (float rating, float reduction)[] points =
            {
                (0f, 0f), (10f, 0f), (19f, 0.045f), (30f, 0.089f), (40f, 0.119f), (50f, 0.139f), (100f, 0.189f),
                (150f, 0.289f), (200f, 0.439f), (250f, 0.589f), (350f, 0.789f), (500f, 0.939f),
            };
            foreach (var p in points)
                Assert.AreEqual(p.reduction, DamageResolver.PhysicalDamageReduction(p.rating), 1e-5f, "rating " + p.rating);
            Assert.AreEqual(0.95f, DamageResolver.PhysicalDamageReduction(5000f), 1e-6f, "capped at the decoded 95 percent");
            Assert.AreEqual(0.949f, DamageResolver.PhysicalDamageReduction(510f), 1e-5f, "past 500 the last slope continues to the cap");
            Assert.AreEqual(0f, DamageResolver.PhysicalDamageReduction(-50f), "a negative claim counts as no armor");
            Assert.AreEqual(0f, DamageResolver.PhysicalDamageReduction(float.NaN));
        }

        [Test]
        public void PenetrationCancelsReductionButNeverAddsDamage()
        {
            Assert.AreEqual(1.0 - 0.189, DamageResolver.PhysicalDamageMultiplier(100f, 0f), 1e-6);
            Assert.AreEqual(1.0 - 0.189 * 0.5, DamageResolver.PhysicalDamageMultiplier(100f, 0.5f), 1e-6);
            Assert.AreEqual(1.0, DamageResolver.PhysicalDamageMultiplier(100f, 1f), 1e-6);
            Assert.AreEqual(1.0, DamageResolver.PhysicalDamageMultiplier(100f, 3f), 1e-6, "penetration above 1 is clamped");
            Assert.AreEqual(1.0, DamageResolver.PhysicalDamageMultiplier(0f, 0.5f), 1e-6, "nothing to penetrate");
        }
    }
}
