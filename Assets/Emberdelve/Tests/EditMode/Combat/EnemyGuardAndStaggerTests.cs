using System.Reflection;
using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>
    /// Monster stagger and shield guard (our design): a heavy enough blow staggers a monster once per immunity window, a monster
    /// without a stagger resist is never staggered, and the shipped data gives the shield only to the Ashen Warden.
    /// </summary>
    public sealed class EnemyGuardAndStaggerTests
    {
        private static EnemyAgent Make(float staggerResist, out GameObject go, out EnemyData data)
        {
            go = new GameObject("StaggerTest");
            var agent = go.AddComponent<EnemyAgent>();
            data = ScriptableObject.CreateInstance<EnemyData>();
            data.staggerImpactResist = staggerResist;
            data.staggerSeconds = 0.6f;
            data.staggerImmunitySeconds = 2.5f;
            typeof(EnemyAgent).GetField("data", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(agent, data);
            return agent;
        }

        [Test]
        public void AHeavyBlowStaggersOncePerImmunityWindow()
        {
            EnemyAgent agent = Make(12f, out GameObject go, out EnemyData data);
            try
            {
                Assert.IsFalse(agent.TryStagger(10f), "a short-sword cut (10) does not stagger a resist-12 skeleton");
                Assert.IsFalse(agent.IsStaggered);
                Assert.IsTrue(agent.TryStagger(13.2f), "an arming-sword overhead (11 x 1.2) does");
                Assert.IsTrue(agent.IsStaggered);
                Assert.IsFalse(agent.TryStagger(30f), "no stun-lock: a second stagger waits for the immunity window");
                Assert.IsFalse(agent.TryStagger(float.NaN));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(data); }
        }

        [Test]
        public void LighterHitsAddUpToAStaggerThroughTheEndurancePool()
        {
            EnemyAgent agent = Make(12f, out GameObject go, out EnemyData data);
            data.staggerEndurance = 20f;
            try
            {
                Assert.IsFalse(agent.TryStagger(10f), "the first short-sword cut drains the pool (10 of 20)");
                Assert.AreEqual(10f, agent.StaggerEnduranceLeft, 1e-5f);
                Assert.IsTrue(agent.TryStagger(10f), "the second empties it: the monster staggers");
                Assert.IsTrue(agent.IsStaggered);
                Assert.AreEqual(20f, agent.StaggerEnduranceLeft, 1e-5f, "a stagger refills the pool");
                Assert.IsFalse(agent.TryStagger(10f), "no stun-lock through the pool either");
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(data); }
        }

        [Test]
        public void ShippedMonstersCarryAnEndurancePoolOfFiveThirdsTheirResist()
        {
            foreach (string name in new[] { "Enemy_HollowServitor", "Enemy_HollowBowman", "Enemy_AshenWarden", "Enemy_CinderWarden" })
            {
                var enemy = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/Emberdelve/Data/" + name + ".asset");
                Assert.IsNotNull(enemy, name);
                Assert.AreEqual(Mathf.Round(enemy.staggerImpactResist * 5f / 3f), enemy.staggerEndurance, 1e-5f, name);
            }
        }

        [Test]
        public void AMonsterWithoutAResistIsNeverStaggered_AndHasNoGuardWithoutAShield()
        {
            EnemyAgent agent = Make(0f, out GameObject go, out EnemyData data);
            try
            {
                Assert.IsFalse(agent.TryStagger(999f));
                Assert.IsFalse(agent.IsGuardRaised, "blockReduction 0: no shield, no guard");
                var hit = new DamageInfo(20f, Vector3.zero, Vector3.back, Vector3.forward * 2f, 1, EntityKind.LocalPlayer, DamageType.Physical, false, false, 0f);
                Assert.IsFalse(agent.TryResolveGuard(hit, CombatFlowTuning.Default, out _));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(data); }
        }

        [Test]
        public void ShippedDataGivesTheShieldOnlyToTheAshenWarden()
        {
            string root = "Assets/Emberdelve/Data/";
            var warden = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>(root + "Enemy_AshenWarden.asset");
            var servitor = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>(root + "Enemy_HollowServitor.asset");
            var bowman = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>(root + "Enemy_HollowBowman.asset");
            Assert.NotNull(warden); Assert.NotNull(servitor); Assert.NotNull(bowman);
            Assert.AreEqual(1f, warden.blockReduction, 1e-6f);
            Assert.AreEqual(0f, servitor.blockReduction, 1e-6f);
            Assert.AreEqual(0f, bowman.blockReduction, 1e-6f);
            Assert.Greater(warden.staggerImpactResist, servitor.staggerImpactResist, "an elite resists more than a skeleton");
            Assert.Greater(servitor.staggerImpactResist, 0f);
        }
    }
}
