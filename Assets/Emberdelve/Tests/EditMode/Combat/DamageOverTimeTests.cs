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
            public float Health = 100f;
            public System.Action DamageCallback;
            public bool IsDead => CurrentHealth <= 0f;
            public float CurrentHealth => Mathf.Max(0f, Health - Taken);
            public float MaxHealth => 100f;
            public void ApplyDamage(DamageInfo damage)
            {
                Taken += damage.Amount;
                Ticks++;
                LastType = damage.Type;
                if (IsDead) GetComponent<StatusComponent>().ClearStatuses();
                DamageCallback?.Invoke();
            }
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
        public void LethalTickClearsMultipleStatuses()
        {
            var (dummy, status, go) = Make(0f);
            try
            {
                dummy.Health = 2f;
                status.ApplyStatus(new StatusSpec(StatusKind.Slow, 3f, 0.5f), 0);
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);

                status.Tick(1f);

                Assert.IsTrue(dummy.IsDead);
                Assert.AreEqual(0, status.ActiveCount);
                Assert.AreEqual(1, status.DamageOverTimeTicks);
                Assert.AreEqual(2f, status.DamageOverTimeDealt, 1e-3f);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ClearAndReapplyDuringDamageLeavesNewStatusesForNextTick()
        {
            var (dummy, status, go) = Make(0f);
            try
            {
                status.ApplyStatus(new StatusSpec(StatusKind.Slow, 3f, 0.5f), 0);
                status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 3f, 6f), 0);
                dummy.DamageCallback = () =>
                {
                    dummy.DamageCallback = null;
                    status.ClearStatuses();
                    status.ApplyStatus(new StatusSpec(StatusKind.Bleed, 1.5f, 6f), 0);
                    status.ApplyStatus(new StatusSpec(StatusKind.Empowered, 2f, 1.25f), 0);
                    status.Tick(1f);
                };

                status.Tick(1f);

                Assert.AreEqual(2, status.ActiveCount);
                Assert.AreEqual(1.5f, status.RemainingOf(StatusKind.Bleed));
                Assert.AreEqual(2f, status.RemainingOf(StatusKind.Empowered));
                Assert.AreEqual(1, status.DamageOverTimeTicks);
                Assert.AreEqual(2f, status.DamageOverTimeDealt, 1e-3f);

                status.Tick(1f);
                Assert.AreEqual(0.5f, status.RemainingOf(StatusKind.Bleed));
                Assert.AreEqual(1f, status.RemainingOf(StatusKind.Empowered));
                Assert.AreEqual(2, status.DamageOverTimeTicks);
                Assert.AreEqual(6f, status.DamageOverTimeDealt, 1e-3f);

                status.Tick(0.5f);
                Assert.IsFalse(status.HasStatus(StatusKind.Bleed));
                Assert.AreEqual(3, status.DamageOverTimeTicks);
                Assert.AreEqual(8f, status.DamageOverTimeDealt, 1e-3f);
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
