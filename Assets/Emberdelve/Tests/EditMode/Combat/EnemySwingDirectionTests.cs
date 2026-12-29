using Emberdelve.Data;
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
