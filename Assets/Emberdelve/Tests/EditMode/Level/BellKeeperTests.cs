using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    /// <summary>The Bell Keeper (our design): flees and rings, and its calls rouse the monsters of its module only.</summary>
    public sealed class BellKeeperTests
    {
        private static readonly Vector3 Base = new Vector3(6000f, 0f, 6000f);

        private sealed class Target : ICombatEntity
        {
            public Vector3 Center;
            public bool Dead;
            public EntityKind Kind => EntityKind.RemotePlayer;
            public int CombatId => 91;
            public int TeamId => 1;
            public Vector3 CombatCenter => Center;
            public Collider HeadCollider => null;
            public bool IsDead => Dead;
            public float CurrentHealth => 100;
            public float MaxHealth => 100;
            public void ApplyDamage(DamageInfo damage) { }
        }

        private EnemyData _keeper, _servitor;

        [SetUp]
        public void SetUp()
        {
            _keeper = ScriptableObject.CreateInstance<EnemyData>();
            _keeper.ringsAlarm = true;
            _keeper.alarmInterval = 1.5f; _keeper.alarmSafeDistance = 14f;
            _keeper.sightRange = 18f; _keeper.sightCone = 360f; _keeper.hearingRange = 10f; _keeper.memoryDuration = 8f;
            _keeper.chaseSpeed = 3.1f; _keeper.patrolSpeed = .88f;
            _servitor = ScriptableObject.CreateInstance<EnemyData>();
            _servitor.sightRange = 15f; _servitor.hearingRange = 9f; _servitor.memoryDuration = 7f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_keeper);
            Object.DestroyImmediate(_servitor);
        }

        private static Target At(float forward) => new Target { Center = Base + new Vector3(0f, 1.15f, forward) };

        [Test]
        public void TheBellKeeperIsAnAlarmRingerWithItsOwnVisual()
        {
            Assert.That(_keeper.IsAlarmRinger, Is.True);
            Assert.That(_keeper.IsArcher, Is.False, "it has no weapon");
            Assert.That(EnemyData.VisualVariantFor(_keeper, 0), Is.EqualTo(EnemyData.BellKeeperVisual));
            Assert.That(EnemyData.VisualVariantFor(_keeper, 1), Is.EqualTo(EnemyData.BellKeeperVisual));
        }

        [Test]
        public void SeeingAPlayerItFleesRingsAndCallsTheModuleEveryInterval()
        {
            var brain = new EnemyBrain(_keeper, null, Base, 0, startsDormant: false);
            Target player = At(4f);
            float now = 10f;
            int calls = 0;
            BrainOrder order = default;
            for (int i = 0; i < 31; i++)   // 3.1 s
            {
                order = brain.Tick(0.1f, now, Base, Vector3.forward, player);
                if (brain.ConsumeAlarmCall()) calls++;
                now += 0.1f;
            }
            Assert.That(brain.IsRinging, Is.True);
            Assert.That(brain.IsWindingUp, Is.False, "it never attacks");
            Assert.That(order.RequestAttack, Is.False);
            Assert.That(order.Speed, Is.EqualTo(_keeper.chaseSpeed), "it runs");
            Vector3 away = order.MoveTo - Base, toPlayer = player.Center - Base;
            Assert.That(Vector3.Dot(new Vector3(away.x, 0f, away.z), new Vector3(toPlayer.x, 0f, toPlayer.z)), Is.LessThan(0f), "away from the player");
            Assert.That(calls, Is.InRange(2, 3), "one call at once, then one every alarm interval");
        }

        [Test]
        public void FarEnoughAwayItRingsStandingAndQuietsWhenThePlayerIsGone()
        {
            var brain = new EnemyBrain(_keeper, null, Base, 0, startsDormant: false);
            Target player = At(16f);   // seen (sight 18) but beyond the safe distance (14)
            BrainOrder order = brain.Tick(0.1f, 1f, Base, Vector3.forward, player);
            Assert.That(brain.IsRinging, Is.True);
            Assert.That(order.Speed, Is.Zero, "safe: it stands and rings");
            player.Dead = true;
            brain.Tick(0.1f, 2f, Base, Vector3.forward, player);
            Assert.That(brain.IsRinging, Is.False, "no player, no alarm");
        }

        [Test]
        public void AnAlarmWakesASleeperAndSendsAPatrollerAtThePlayer()
        {
            var sleeper = new EnemyBrain(_servitor, null, Base, 0, startsDormant: true);
            var patroller = new EnemyBrain(_servitor, null, Base, 0, startsDormant: false);
            Vector3 spot = Base + new Vector3(30f, 0f, 0f);   // far outside both brains' perception
            sleeper.NotifyAlarm(spot, 5f);
            patroller.NotifyAlarm(spot, 5f);
            Assert.That(sleeper.IsWaking, Is.True, "the bell wakes a dormant monster");
            Assert.That(patroller.State, Is.EqualTo(EnemyState.Chase));
            BrainOrder order = patroller.Tick(0.1f, 5.1f, Base, Vector3.forward, null);
            Assert.That(order.MoveTo, Is.EqualTo(spot), "it heads for the player the bell rang about");
            var ringer = new EnemyBrain(_keeper, null, Base, 0, startsDormant: false);
            ringer.NotifyAlarm(spot, 5f);
            Assert.That(ringer.State, Is.EqualTo(EnemyState.Patrol), "a bell keeper is not roused by another bell");
        }

        [Test]
        public void ModulesAreTheEighteenCellTilesOfTheFloorGrid()
        {
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            var other = ScriptableObject.CreateInstance<NavGridData>();
            try
            {
                grid.cellSize = 2f; grid.origin = new Vector3(-10f, 0f, 4f);
                float module = EnemyAgent.DungeonModuleCells * grid.cellSize;   // 36 m
                Vector3 a = grid.origin + new Vector3(1f, 0f, 1f);
                Assert.That(EnemyAgent.SameModule(grid, a, grid, a + new Vector3(module - 2f, 0f, module - 2f)), Is.True);
                Assert.That(EnemyAgent.SameModule(grid, a, grid, a + new Vector3(module, 0f, 0f)), Is.False, "the next module east");
                Assert.That(EnemyAgent.SameModule(grid, a, grid, a + new Vector3(0f, 0f, module)), Is.False, "the next module north");
                Assert.That(EnemyAgent.SameModule(grid, a, other, a), Is.False, "another floor never shares a module");
                Assert.That(EnemyAgent.SameModule(null, a, null, a), Is.False);
            }
            finally { Object.DestroyImmediate(grid); Object.DestroyImmediate(other); }
        }
    }
}
