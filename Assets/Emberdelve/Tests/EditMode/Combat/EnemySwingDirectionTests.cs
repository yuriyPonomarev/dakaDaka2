using Emberdelve.Data;
using Emberdelve.AI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>
    /// Sword_Attack chops from the right. The Ashen Warden has its own take from the left.
    /// Pin the sampled weapon directions independently of the serialized SwingKind.
    /// </summary>
    public sealed class EnemySwingDirectionTests
    {
        [Test]
        public void PresentationUsesClipWindowsAndRecoilsFromTheInterruptedSample()
        {
            var attack = new EnemyAttackPhase(2, 0.25f, 0.5f);
            var pattern = ScriptableObject.CreateInstance<SwingPatternData>();
            try
            {
                Assert.AreEqual(attack.NormalizedTime(0f, false, 1), attack.NormalizedTime(pattern, 1));
                pattern.enemyClipWindows = new Vector4(.1f, .3f, .7f, 1f);
                Assert.That(attack.NormalizedTime(pattern, 1), Is.EqualTo(.5f).Within(.0001f));
                var timing = new SwingTiming(.25f, .5f, .3f, .2f);
                var recoil = EnemyAttackPhase.Recovery(timing, .5f, true, 4, 8);
                Assert.AreEqual(4, recoil.Phase);
                Assert.That(recoil.Elapsed, Is.EqualTo(0f).Within(.0001f));
                Assert.That(recoil.NormalizedTime(pattern, 1, .1f), Is.EqualTo(recoil.RecoilStart / 2f).Within(.0001f));
            }
            finally { Object.DestroyImmediate(pattern); }
        }

        [TestCase("Assets/Emberdelve/Data/Pattern_ClawSlash.asset", SwingKind.HorizontalRightToLeft, 32.26f, -78.28f)]
        [TestCase("Assets/Emberdelve/Data/Pattern_MaulSweep.asset", SwingKind.HorizontalLeftToRight, -68.05f, 44.03f)]
        public void EnemySweepMatchesItsAttackClip(string path, SwingKind expected, float startYaw, float endYaw)
        {
            SwingPatternData pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>(path);
            Assert.That(pattern, Is.Not.Null, path);
            Assert.That(pattern.kind, Is.EqualTo(expected));
            Assert.That(pattern.keys, Has.Length.EqualTo(13));
            SwingKey first = pattern.keys[0];
            SwingKey last = pattern.keys[pattern.keys.Length - 1];
            float sign = expected == SwingKind.HorizontalLeftToRight ? 1f : -1f;
            Assert.That((last.basePos.x - first.basePos.x) * sign, Is.Positive, "hand follows the swing");
            Assert.That(first.basePos.y, Is.GreaterThan(last.basePos.y), "the chop comes down");
            Assert.That(first.bladeYaw, Is.EqualTo(startYaw).Within(.1f));
            Assert.That(last.bladeYaw, Is.EqualTo(endYaw).Within(.1f));
            Assert.That((last.bladeYaw - first.bladeYaw) * sign, Is.Positive, "blade follows the grip");
            for (int i = 1; i < pattern.keys.Length; ++i)
                Assert.That((pattern.keys[i].bladeYaw - pattern.keys[i - 1].bladeYaw) * sign,
                    Is.Positive, $"yaw reverses at clip sample {i}");
        }
    }
}
