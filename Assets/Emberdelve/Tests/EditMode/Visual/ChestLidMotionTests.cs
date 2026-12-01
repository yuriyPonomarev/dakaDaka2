using System.Collections.Generic;
using Emberdelve.Feedback;
using Emberdelve.Interaction;
using NUnit.Framework;

namespace Emberdelve.Tests.Visual
{
    /// <summary>The chest lid opening curve and the per-kind opening sounds (owner, 30 Nov 2026).</summary>
    public sealed class ChestLidMotionTests
    {
        [Test]
        public void TheLidStartsClosedAndRestsOpen()
        {
            Assert.That(ChestLidMotion.Angle(0f, 115f), Is.EqualTo(0f));
            Assert.That(ChestLidMotion.Angle(-1f, 115f), Is.EqualTo(0f));
            Assert.That(ChestLidMotion.Angle(ChestLidMotion.Seconds, 115f), Is.EqualTo(115f));
            Assert.That(ChestLidMotion.Angle(10f, 115f), Is.EqualTo(115f), "an opened chest never closes again");
        }

        [Test]
        public void TheLatchGivesFirstThenTheLidSwingsPastAndSettles()
        {
            float hitch = ChestLidMotion.Angle(ChestLidMotion.Seconds * 0.12f, 115f);
            Assert.That(hitch, Is.EqualTo(ChestLidMotion.HitchDegrees).Within(0.01f), "the latch lifts the lid a few degrees first");

            float peak = 0f;
            for (int i = 0; i <= 300; i++) peak = System.Math.Max(peak, ChestLidMotion.Angle(ChestLidMotion.Seconds * i / 300f, 115f));
            Assert.That(peak, Is.GreaterThan(115f).And.LessThan(125f), "a small settle past the rest angle, not a bounce");

            Assert.That(ChestLidMotion.Angle(ChestLidMotion.Seconds * 0.5f, 115f), Is.GreaterThan(60f), "most of the swing happens early");
        }

        [Test]
        public void EveryChestKindHasItsOwnOpeningSound()
        {
            var cues = new HashSet<WorldSound>();
            foreach (ChestVariant kind in System.Enum.GetValues(typeof(ChestVariant)))
                Assert.That(cues.Add(ChestLidMotion.OpenSound(kind)), Is.True, kind + " shares its opening sound");
            Assert.That(cues.Contains(WorldSound.ChestOpen), Is.False, "the old shared cue is no longer used");
        }
    }
}
