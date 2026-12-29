using Emberdelve.Net.Rules;
using NUnit.Framework;

namespace Emberdelve.NetRules.Tests
{
    public sealed class PredictionStateTests
    {
        private static MoveParamsData Good()
        {
            return new MoveParamsData { Walk = 4.2f, Sprint = 6.4f, Crouch = 2f, StandHeight = 1.8f, CrouchHeight = 1.15f, JumpHeight = 1.1f, GroundMask = 1 << 8 };
        }

        [Test]
        public void MoveParams_Valid_AndEquality()
        {
            MoveParamsData a = Good();
            MoveParamsData b = Good();
            Assert.That(a.IsValid, Is.True);
            Assert.That(a.Equals(b), Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));

            b.Sprint = 6.5f;
            Assert.That(a.Equals(b), Is.False);
            b = Good();
            b.GroundMask = 3;
            Assert.That(a.Equals(b), Is.False);
        }

        [Test]
        public void MoveParams_Invalid_WhenZeroOrNonFinite()
        {
            Assert.That(default(MoveParamsData).IsValid, Is.False, "a never-written variable is not usable");

            MoveParamsData p = Good();
            p.Walk = float.NaN;
            Assert.That(p.IsValid, Is.False);

            p = Good();
            p.StandHeight = 0f;
            Assert.That(p.IsValid, Is.False);

            p = Good();
            p.Sprint = float.PositiveInfinity;
            Assert.That(p.IsValid, Is.False);
        }
    }
}
