using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    /// <summary>
    /// The melee brain winds up only when the authority will take the strike at the end of the windup, retries soon after a
    /// refusal, and closes in instead of swinging at a target that stands just outside its reach.
    /// </summary>
    public sealed class EnemyMeleeBrainTests
    {
        private static readonly Vector3 Base = new Vector3(6000f, 0f, 6000f);

        private sealed class Target : ICombatEntity
        {
            public Vector3 Center;
            public EntityKind Kind => EntityKind.RemotePlayer;
            public int CombatId => 91;
            public int TeamId => 1;
            public Vector3 CombatCenter => Center;
            public Collider HeadCollider => null;
            public bool IsDead => false;
            public float CurrentHealth => 100;
            public float MaxHealth => 100;
            public void ApplyDamage(DamageInfo damage) { }
        }

        private EnemyData _data;

        [SetUp]
        public void SetUp()
        {
            _data = ScriptableObject.CreateInstance<EnemyData>();
            _data.sightRange = 20f; _data.sightCone = 360f; _data.hearingRange = 8f;
            _data.attackRange = 2f; _data.attackWindup = 0.5f; _data.attackCooldown = 2f;
            _data.chaseSpeed = 3f; _data.patrolSpeed = 1f; _data.meleeRetreatSpeed = 0f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_data);

        private EnemyBrain Brain() => new EnemyBrain(_data, null, Base, 0, startsDormant: false);
        private static BrainOrder Tick(EnemyBrain brain, float dt, ICombatEntity target) => brain.Tick(dt, Time.time, Base, Vector3.forward, target);
        private static Target At(float forward) => new Target { Center = Base + new Vector3(0f, 1.15f, forward) };

        [Test]
        public void NoWindupWhileTheAuthorityWouldRefuseTheStrike()
        {
            EnemyBrain brain = Brain();
            Target target = At(1.5f);
            brain.AttackLockRemaining = 1.2f;   // e.g. parried: longer than the 0.5 s windup
            for (int i = 0; i < 5; i++) Tick(brain, 0.05f, target);
            Assert.That(brain.IsWindingUp, Is.False, "a telegraph that would end in a refused strike never starts");
            brain.AttackLockRemaining = 0.3f;   // over before the windup ends
            Tick(brain, 0.05f, target);
            Assert.That(brain.IsWindingUp, Is.True, "the windup starts once the lock ends within it");
        }

        [Test]
        public void ARefusedStrikeIsRetriedSoon()
        {
            EnemyBrain brain = Brain();
            Target target = At(1.5f);
            Tick(brain, 0.05f, target);
            Tick(brain, 0.05f, target);
            Assert.That(brain.IsWindingUp, Is.True);
            Assert.That(Tick(brain, 0.6f, target).RequestAttack, Is.True);
            brain.NotifyAttackRefused();
            float waited = 0f;
            while (!brain.IsWindingUp && waited < 3f) { Tick(brain, 0.05f, target); waited += 0.05f; }
            Assert.That(waited, Is.LessThanOrEqualTo(EnemyBrain.RefusedRetrySeconds + 0.11f), "not the full 2 s cooldown");
        }

        [Test]
        public void ATargetJustOutOfReachIsApproachedNotSwungAt()
        {
            EnemyBrain brain = Brain();
            Target near = At(1.5f);
            Tick(brain, 0.05f, near);
            Assert.That(brain.State, Is.EqualTo(EnemyState.Attack));
            Target outside = At(2.4f);   // inside the 1.35 x reach hold band, outside the 2 m reach
            BrainOrder order = Tick(brain, 0.05f, outside);
            Assert.That(brain.IsWindingUp, Is.False, "no swing at the air");
            Assert.That(order.Speed, Is.GreaterThan(0f), "it steps in");
        }
    }
}
