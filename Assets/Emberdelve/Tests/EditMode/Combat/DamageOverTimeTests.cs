using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>Bleed and burn: the whole damage is dealt in one-second ticks, armor mitigates a bleed only, and a new hit refreshes instead of stacking.</summary>
    public sealed class DamageOverTimeTests
    {
        private sealed class Dummy : MonoBehaviour, IDamageable, IArmorRatingProvider
        {
            public float Armor;
            public float Taken;
            public int Ticks;
            public DamageType LastType;
            public bool IsDead => false;
            public float CurrentHealth => 100f;
            public float MaxHealth => 100f;
            public void ApplyDamage(DamageInfo damage) { Taken += damage.Amount; Ticks++; LastType = damage.Type; }
            public float GetArmorRating() => Armor;
        }

        private static (Dummy dummy, StatusComponent status, GameObject go) Make(float armor)
        {
            var go = new GameObject("DotTest");
            var dummy = go.AddComponent<Dummy>();
            dummy.Armor = armor;
            return (dummy, go.AddComponent<StatusComponent>(), go);
        }

        private static void Run(StatusComponent status, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.1f) status.Tick(0.1f);
        }

        [Test]
        public void ABleedDealsItsWholeDamageInOneSecondTicks()
        {
            var (dummy, status, go) = Make(0f);
            try
            {
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);
                Run(status, 0.85f);                      // nine steps: 0.9 s
                Assert.AreEqual(0, dummy.Ticks, "nothing before the first second");
                Run(status, 3f);
                Assert.AreEqual(6f, dummy.Taken, 1e-3f, "the whole bleed, no more");
                Assert.AreEqual(3, dummy.Ticks);
                Assert.AreEqual(DamageType.Physical, dummy.LastType);
                Assert.IsFalse(status.HasStatus(StatusKind.Bleed), "it ends");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ArmorMitigatesABleedButNotABurn()
        {
            var (bleedDummy, bleedStatus, a) = Make(100f);
            var (burnDummy, burnStatus, b) = Make(100f);
            try
            {
                bleedStatus.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 30f), 0);
                burnStatus.ApplyStatus(new StatusSpec(StatusKind.Burn, 3f, 30f), 0);
                Run(bleedStatus, 4f); Run(burnStatus, 4f);
                Assert.AreEqual(30f * (1f - 0.189f), bleedDummy.Taken, 1e-2f, "100 armor removes 18.9 percent of each bleed tick");
                Assert.AreEqual(30f, burnDummy.Taken, 1e-3f, "fire passes armor");
                Assert.AreEqual(DamageType.Fire, burnDummy.LastType);
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void ArmorNeverLiftsASmallBleedTickToOne()
        {
            var (dummy, status, go) = Make(350f);   // 78.9 percent reduction
            try
            {
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 3f), 0);   // 1 per second before armor
                Run(status, 4f);
                Assert.AreEqual(3, dummy.Ticks);
                Assert.AreEqual(3f * (1f - 0.789f), dummy.Taken, 1e-2f, "each 1-damage tick is reduced to 0.211, not floored at 1");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void AnotherHitRefreshesTheBleedInsteadOfStackingIt()
        {
            var (dummy, status, go) = Make(0f);
            try
            {
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);
                Run(status, 1.5f);                       // 2 dealt, about 3 left to come
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);   // refresh: 6 more over 3 s
                Run(status, 4f);
                Assert.AreEqual(2f + 6f, dummy.Taken, 0.05f, "the refresh replaces what was left; two bleeds never run at once");
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 1f), 0);   // weaker: ignored
                Run(status, 4f);
                Assert.AreEqual(14f, dummy.Taken, 0.05f, "a weaker bleed does not cut a stronger one short");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
