using Emberdelve.Player;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    /// <summary>
    /// The lean towards the view keeps the reference's aim offset: linear in the pitch, the shares per bone as decoded, the chain
    /// adding up to the view pitch (owner, 7 Dec 2026, option b; <see cref="BodyAimOffset"/>).
    /// </summary>
    public sealed class BodyAimOffsetTests
    {
        [Test]
        public void ALevelViewLeansNothing()
        {
            for (int bone = 0; bone < BodyAimOffset.Count; bone++)
            {
                Assert.That(BodyAimOffset.Turn(bone, 0f, false), Is.EqualTo(0f));
                Assert.That(BodyAimOffset.Turn(bone, 0f, true), Is.EqualTo(0f));
            }
        }

        [Test]
        public void HalfTheViewLeansHalfAsFar()
        {
            foreach (bool crouched in new[] { false, true })
                foreach (float pitch in new[] { 90f, -90f })
                    for (int bone = 0; bone < BodyAimOffset.Count; bone++)
                        Assert.That(BodyAimOffset.Turn(bone, pitch * .5f, crouched), Is.EqualTo(BodyAimOffset.Turn(bone, pitch, crouched) * .5f).Within(1e-4f));
        }

        [Test]
        public void TheChainTurnsTheUpperChestByTheView()
        {
            Assert.That(BodyAimOffset.Total(90f, false), Is.EqualTo(-89.9f).Within(.05f), "standing, looking up: leans back");
            Assert.That(BodyAimOffset.Total(-90f, false), Is.EqualTo(88.7f).Within(.05f), "standing, looking down: bends forward");
            Assert.That(BodyAimOffset.Total(90f, true), Is.EqualTo(-89.5f).Within(.05f));
            Assert.That(BodyAimOffset.Total(-90f, true), Is.EqualTo(90.3f).Within(.05f));
            Assert.That(BodyAimOffset.Total(120f, false), Is.EqualTo(BodyAimOffset.Total(90f, false)), "beyond the range the end sample holds");
        }

        [Test]
        public void TheSharesAreTheReferences()
        {
            // Standing, looking up: pelvis 37 %, spine 23 / 16 / 24 %; looking down: 15 / 28 / 46 / 9 %.
            Assert.That(BodyAimOffset.Turn(BodyAimOffset.Pelvis, 90f, false), Is.EqualTo(-33.0f).Within(1e-3f));
            Assert.That(BodyAimOffset.Turn(BodyAimOffset.UpperSpine, 90f, false), Is.EqualTo(-22.0f).Within(1e-3f));
            Assert.That(BodyAimOffset.Turn(BodyAimOffset.MidSpine, -90f, false), Is.EqualTo(41.2f).Within(1e-3f));
            Assert.That(BodyAimOffset.Turn(BodyAimOffset.Pelvis, -90f, false), Is.EqualTo(13.5f).Within(1e-3f));
        }

        [Test]
        public void PitchIsReadFromTheLook()
        {
            Assert.That(BodyAimOffset.PitchOf(Quaternion.Euler(-30f, 70f, 0f)), Is.EqualTo(30f).Within(1e-3f), "Unity's -x looks up");
            Assert.That(BodyAimOffset.PitchOf(Quaternion.Euler(45f, 0f, 0f)), Is.EqualTo(-45f).Within(1e-3f));
            Assert.That(BodyAimOffset.PitchOf(new Quaternion(0f, 0f, 0f, 0f)), Is.EqualTo(0f), "a frame never presented");
        }
    }
}
