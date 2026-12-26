using Emberdelve.Player;
using NUnit.Framework;

namespace Emberdelve.Combat.Tests
{
    /// <summary>The shown hit-stop: the weapon all but stops for 0.22 s at x0.08 and catches up so the swing still ends on time.</summary>
    public sealed class HitStopTimeTests
    {
        [Test]
        public void TheShownWeaponStopsThenCatchesUpByTheEndOfTheSwing()
        {
            const float stop = 0.5f, total = 1.4f;
            Assert.AreEqual(0.3f, WeaponVisualRig.HitStopTime(0.3f, stop, total), 1e-6f, "before the hit the clock is untouched");
            Assert.AreEqual(stop + 0.1f * WeaponVisualRig.HitStopRate, WeaponVisualRig.HitStopTime(stop + 0.1f, stop, total), 1e-6f, "x0.08 during the stop");
            float afterStop = WeaponVisualRig.HitStopTime(stop + WeaponVisualRig.HitStopSeconds, stop, total);
            Assert.AreEqual(stop + WeaponVisualRig.HitStopSeconds * WeaponVisualRig.HitStopRate, afterStop, 1e-5f);
            Assert.AreEqual(total, WeaponVisualRig.HitStopTime(total, stop, total), 1e-5f, "the swing ends at the authority's time");
            Assert.AreEqual(2f, WeaponVisualRig.HitStopTime(2f, stop, total), 1e-6f, "after the end the clock is untouched");

            float previous = 0f;
            for (float t = 0f; t <= total; t += 0.01f)
            {
                float shown = WeaponVisualRig.HitStopTime(t, stop, total);
                Assert.GreaterOrEqual(shown, previous - 1e-6f, "the shown time never runs backwards");
                Assert.LessOrEqual(shown, t + 1e-5f, "the shown weapon is never ahead of the swing");
                previous = shown;
            }
        }

        [Test]
        public void SharedBodySlowsOnlyTheSwingAndLeavesRecoilAndMissesAlone()
        {
            Assert.AreEqual(.508f, WeaponVisualRig.BodySwingTime(.6f, .5f, .837f, false), 1e-6f);
            Assert.AreEqual(.6f, WeaponVisualRig.BodySwingTime(.6f, 0f, .837f, false));
            Assert.AreEqual(.6f, WeaponVisualRig.BodySwingTime(.6f, .5f, .837f, true));
        }

        [Test]
        public void NoStopOrALateStopLeavesTheClockAlone()
        {
            Assert.AreEqual(0.7f, WeaponVisualRig.HitStopTime(0.7f, -1f, 1.4f), 1e-6f, "no hit-stop yet");
            Assert.AreEqual(1.39f, WeaponVisualRig.HitStopTime(1.39f, 1.5f, 1.4f), 1e-6f, "a stop after the end does nothing");
            float nearEnd = WeaponVisualRig.HitStopTime(1.38f, 1.3f, 1.4f);
            Assert.Less(nearEnd, 1.38f, "a stop near the end still pauses");
            Assert.AreEqual(1.4f, WeaponVisualRig.HitStopTime(1.4f, 1.3f, 1.4f), 1e-5f, "and still ends on time");
        }
    }
}
