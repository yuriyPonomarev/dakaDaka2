using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    /// <summary>The skeleton archer (Hollow Bowman): ranged brain tactics, the ballistic aim, the bow presentation clock and its visual mapping.</summary>
    public sealed class EnemyArcherTests
    {
        private static readonly Vector3 Base = new Vector3(5000f, 0f, 5000f);   // far from any scene geometry (the level mask is 0 anyway)

        private sealed class Target : ICombatEntity
        {
            public Vector3 Center;
            public bool Dead;
            public EntityKind Kind => EntityKind.RemotePlayer;
            public int CombatId => 77;
            public int TeamId => 1;
            public Vector3 CombatCenter => Center;
            public Collider HeadCollider => null;
            public bool IsDead => Dead;
            public float CurrentHealth => 100;
            public float MaxHealth => 100;
            public void ApplyDamage(DamageInfo damage) { }
        }

        private sealed class NoWalk : INavigationProvider
        {
            public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path) { path.Clear(); path.Add(to); return true; }
            public bool IsWalkableWorld(Vector3 world) => false;
        }

        private EnemyData _data;
        private WeaponData _bow;

        [SetUp]
        public void SetUp()
        {
            _bow = ScriptableObject.CreateInstance<WeaponData>();
            _bow.kind = WeaponKind.Ranged;
            _bow.projectileSpeed = 30f;
            _bow.projectileGravity = 9.81f;
            _data = ScriptableObject.CreateInstance<EnemyData>();
            _data.attackWeapon = _bow;
            _data.sightRange = 22f; _data.sightCone = 360f; _data.hearingRange = 9f;
            _data.attackWindup = 1f; _data.attackCooldown = 2f;
            _data.rangedMinDistance = 6f; _data.rangedMaxDistance = 14f; _data.rangedFleeDistance = 3.5f;
            _data.chaseSpeed = 2.4f; _data.patrolSpeed = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_data);
            Object.DestroyImmediate(_bow);
        }

        private EnemyBrain Brain(INavigationProvider nav = null) => new EnemyBrain(_data, nav, Base, 0, startsDormant: false);
        private static BrainOrder Tick(EnemyBrain brain, float dt, ICombatEntity target) => brain.Tick(dt, Time.time, Base, Vector3.forward, target);
        private static Target At(float forward) => new Target { Center = Base + new Vector3(0f, 1.15f, forward) };
        private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        [Test]
        public void AnArcherRunningFromAPlayerBehindItKeepsRunningAway()
        {
            // Mirror probe (1 Dec 2026): once turned to run, the archer had the player outside its sight cone, walked back toward
            // where it had seen the player, turned, saw the player again and ran, shaking in place until its flee budget ran out.
            _data.sightCone = 120f; _data.rangedFleeDistance = 5f; _data.rangedMinDistance = 8f;
            EnemyBrain brain = Brain();
            float now = 300f;
            Target player = At(4.5f);
            BrainOrder order = brain.Tick(0.1f, now, Base, Vector3.forward, player);
            Assert.That(order.Speed, Is.GreaterThan(0f), "facing the player inside the flee distance it runs");
            Assert.That(Flat(order.MoveTo, player.Center), Is.GreaterThan(Flat(Base, player.Center)));
            for (int i = 0; i < 6; i++)
            {
                now += 0.1f;
                order = brain.Tick(0.1f, now, Base, Vector3.back, player);   // turned away: the player is behind, out of the cone
                Assert.That(order.Speed, Is.GreaterThan(0f), "it keeps running");
                Assert.That(Flat(order.MoveTo, player.Center), Is.GreaterThan(Flat(Base, player.Center)), "away from the player, not back toward the player");
            }
        }

        [Test]
        public void ArcherDataIsRangedAndWearsTheArcherVisual()
        {
            Assert.That(_data.IsArcher, Is.True, "a monster whose attack weapon is ranged is an archer");
            Assert.That(EnemyData.VisualVariantFor(_data, 0), Is.EqualTo(EnemyData.ArcherVisual));
            Assert.That(EnemyData.VisualVariantFor(_data, 1), Is.EqualTo(EnemyData.ArcherVisual), "the archer never alternates into a sword body");
            var melee = ScriptableObject.CreateInstance<EnemyData>();
            try
            {
                Assert.That(melee.IsArcher, Is.False);
                // a melee monster without a model of its own wears the skeleton axeman's body (owner, 8 Dec 2026)
                Assert.That(EnemyData.VisualVariantFor(melee, 0), Is.EqualTo(EnemyData.SkeletonAxemanVisual));
                Assert.That(EnemyData.VisualVariantFor(melee, 1), Is.EqualTo(EnemyData.SkeletonAxemanVisual));
            }
            finally { Object.DestroyImmediate(melee); }
        }

        [Test]
        public void TooCloseTargetMakesTheArcherBackOffInsteadOfShooting()
        {
            EnemyBrain brain = Brain();
            Target target = At(2f);
            BrainOrder order = Tick(brain, 0.1f, target);
            Assert.That(order.RequestAttack, Is.False);
            Assert.That(brain.IsWindingUp, Is.False, "no draw while the target is inside the flee distance and a retreat exists");
            Assert.That(Flat(order.MoveTo, target.Center), Is.GreaterThan(Flat(Base, target.Center) + 1f), "it steps away from the target");
            Assert.That(order.Speed, Is.GreaterThan(0f));
        }

        [Test]
        public void InBandTheArcherDrawsForTheWindupThenLoosesOnce()
        {
            EnemyBrain brain = Brain();
            Target target = At(10f);
            Assert.That(Tick(brain, 0.05f, target).RequestAttack, Is.False);   // chase -> attack state
            Assert.That(Tick(brain, 0.05f, target).RequestAttack, Is.False);   // the draw starts
            Assert.That(brain.IsWindingUp, Is.True, "the draw is the visible telegraph");
            BrainOrder holding = Tick(brain, 0.5f, target);
            Assert.That(holding.RequestAttack, Is.False, "still drawing");
            Assert.That(holding.Speed, Is.Zero, "an archer stands still while it draws");
            Assert.That(Tick(brain, 0.6f, target).RequestAttack, Is.True, "the arrow is loosed when the draw ends");
            Assert.That(brain.IsWindingUp, Is.False);
            for (int i = 0; i < 10; i++) Assert.That(Tick(brain, 0.1f, target).RequestAttack, Is.False, "one arrow per draw; the cooldown holds the next");
        }

        [Test]
        public void TargetBeyondTheBandIsApproachedWithoutDrawing()
        {
            EnemyBrain brain = Brain();
            Target target = At(20f);
            BrainOrder order = Tick(brain, 0.1f, target);
            Assert.That(order.RequestAttack, Is.False);
            Assert.That(brain.IsWindingUp, Is.False);
            Assert.That(Flat(order.MoveTo, target.Center), Is.LessThan(Flat(Base, target.Center)), "it closes to its preferred distance");
        }

        [Test]
        public void CorneredArcherShootsAtPointBlank()
        {
            EnemyBrain brain = Brain(new NoWalk());
            Target target = At(2f);
            Tick(brain, 0.05f, target);
            Assert.That(brain.IsCornered, Is.True, "no walkable retreat");
            Tick(brain, 0.05f, target);
            Assert.That(brain.IsWindingUp, Is.True, "cornered, it draws anyway");
            Assert.That(Tick(brain, 1.1f, target).RequestAttack, Is.True);
        }

        [Test]
        public void AFollowingTargetCannotKeepTheArcherFromShootingForever()
        {
            EnemyBrain brain = Brain();
            Target target = At(2f);
            float now = 100f;
            bool drew = false;
            // The player keeps pace at 2 m (the target follows the archer: its position is relative to the brain's fixed Base here).
            for (int i = 0; i < 40 && !drew; i++)
            {
                now += 0.1f;
                brain.Tick(0.1f, now, Base, Vector3.forward, target);
                drew = brain.IsWindingUp;
                if (!drew) Assert.That(now - 100f, Is.LessThanOrEqualTo(EnemyBrain.ArcherFleeBudget + 0.35f), "it only flees for the budget");
            }
            // Owner design (1 Dec 2026): it tries to break away; gaining no ground (a pursuer as fast as it is), it gives up
            // after ArcherFleeStall and shoots from where it stands instead of running for the whole budget.
            Assert.That(drew, Is.True, "a close, following target is shot at point blank");
            Assert.That(now - 100f, Is.GreaterThan(EnemyBrain.ArcherFleeStall), "it first tried to get away");
        }

        [Test]
        public void APlayerWhoFollowsForAMomentAndStopsDoesNotEndTheBreakaway()
        {
            // Mirror recording (1 Dec 2026): the player followed the fleeing archer for half a second and stopped; counting the ground
            // it gained from where its run began, the archer gave up and shot at point blank. It counts from the closest the player came.
            _data.sightCone = 360f;
            EnemyBrain brain = Brain();
            float now = 600f;
            Vector3 self = Base, player = Base + new Vector3(0f, 0f, 3f);
            float drewAt = -1f;
            for (int i = 0; i < 60 && drewAt < 0f; i++)
            {
                now += 0.1f;
                BrainOrder order = brain.Tick(0.1f, now, self, (self - player).normalized, new Target { Center = player + Vector3.up * 1.15f });
                if (brain.IsWindingUp) { drewAt = Flat(self, player); break; }
                Vector3 step = Vector3.ProjectOnPlane(order.MoveTo - self, Vector3.up);
                if (order.Speed > 0f && step.sqrMagnitude > 1e-6f) self += step.normalized * Mathf.Min(step.magnitude, order.Speed * 0.1f);
                // The player follows at 4 m/s for 0.6 s, then stands.
                Vector3 chase = Vector3.ProjectOnPlane(self - player, Vector3.up);
                if (i < 6 && chase.magnitude > 1f) player += chase.normalized * 0.4f;
            }
            Assert.That(drewAt, Is.GreaterThanOrEqualTo(_data.rangedMinDistance - 0.5f), "it kept going to its distance before it drew");
        }

        [Test]
        public void AnArcherThatLosesSightOfAPlayerInRangeTurnsBeforeItFollows()
        {
            // Mirror recording (1 Dec 2026): having walked off with the player behind it, the archer lost sight of the player 7 m away
            // and ran back toward where it last saw them before it turned and shot. In range, it first stands and turns.
            _data.sightCone = 120f; _data.memoryDuration = 10f;
            EnemyBrain brain = Brain();
            float now = 700f;
            Target player = At(9f);
            bool drew = false;
            for (int i = 0; i < 40; i++)
            {
                now += 0.1f;
                brain.Tick(0.1f, now, Base, Vector3.forward, player);
                if (brain.IsWindingUp) drew = true;
                else if (drew) break;
            }
            Assert.That(drew, Is.True, "it shot at the player in range");
            // It faces away: the player is out of its sight cone from now on.
            float turnedAt = now, movedAt = -1f;
            for (int i = 0; i < 70 && movedAt < 0f; i++)
            {
                now += 0.1f;
                BrainOrder order = brain.Tick(0.1f, now, Base, Vector3.back, player);
                if (order.Speed > 0f && Flat(order.MoveTo, Base) > 0.05f) movedAt = now;
            }
            Assert.That(movedAt, Is.GreaterThan(0f), "a player it cannot find again is followed in the end");
            Assert.That(movedAt - turnedAt, Is.GreaterThan(EnemyBrain.ArcherBehindMemory + EnemyBrain.ArcherTurnBack - 0.2f),
                "it stood and turned before it followed");
        }

        [Test]
        public void AnArcherNeverWalksBackToACloseHiddenPlayer()
        {
            // Mirror probe (1 Dec 2026): having run out of a close player's sight, the archer followed the player back inside its
            // flee distance, ran again and so circled the player. A hidden player who was close is waited for, not walked up to.
            _data.sightCone = 120f; _data.rangedFleeDistance = 5f; _data.rangedMinDistance = 8f; _data.memoryDuration = 10f;
            EnemyBrain brain = Brain();
            float now = 500f;
            Target player = At(4.5f);
            brain.Tick(0.1f, now, Base, Vector3.forward, player);   // seen, too close: it starts to run
            for (int i = 0; i < 60; i++)
            {
                now += 0.1f;
                BrainOrder order = brain.Tick(0.1f, now, Base, Vector3.back, player);   // turned away: the player stays out of its cone
                if (order.Speed > 0f)
                    Assert.That(Flat(order.MoveTo, player.Center), Is.GreaterThanOrEqualTo(Flat(Base, player.Center) - 0.01f),
                        $"at {i * 0.1f:F1} s it moves toward the player it no longer sees");
            }
        }

        [Test]
        public void InRangeTheArcherStandsBetweenShotsAndFollowsAPlayerWhoLeavesTheRange()
        {
            // Owner design (1 Dec 2026): from range it shoots standing and does not move between shots; a player who walks out of
            // range is followed until the archer is a little inside its range again.
            EnemyBrain brain = Brain();
            float now = 400f;
            BrainOrder order = brain.Tick(0.1f, now, Base, Vector3.forward, At(10f));
            Assert.That(order.Speed, Is.EqualTo(0f), "in range it stands");
            // It shoots, then its cooldown runs: it still stands, with the player at 5 m (closer than its preferred 6 m, outside the 3.5 m flee distance).
            for (int i = 0; i < 40; i++) { now += 0.1f; order = brain.Tick(0.1f, now, Base, Vector3.forward, At(10f)); }
            for (int i = 0; i < 10; i++)
            {
                now += 0.1f;
                order = brain.Tick(0.1f, now, Base, Vector3.forward, At(5f));
                Assert.That(order.Speed, Is.EqualTo(0f), "between shots it does not strafe or back off while the player is not close");
            }
            // The player walks off to 20 m: it follows.
            now += 0.1f;
            order = brain.Tick(0.1f, now, Base, Vector3.forward, At(20f));
            Assert.That(order.Speed, Is.GreaterThan(0f), "out of range it follows");
            Assert.That(Flat(order.MoveTo, At(20f).Center), Is.LessThan(Flat(Base, At(20f).Center)), "toward the player");
        }

        [Test]
        public void AnArcherThatBrokeAwayKeepsRunningToItsMinimumDistanceThenShoots()
        {
            // Owner request (30 Nov): a player who comes close makes the archer break the distance, then it shoots again.
            EnemyBrain brain = Brain();
            float now = 200f;
            BrainOrder order = brain.Tick(0.1f, now, Base, Vector3.forward, At(3f));
            Assert.That(order.Speed, Is.GreaterThan(0f), "inside the flee distance it runs");
            Assert.That(Flat(order.FaceTowards, At(3f).Center), Is.GreaterThan(Flat(Base, At(3f).Center)), "it turns and runs instead of backing away");
            // Now at 5 m: past the flee distance but short of the minimum, ready to shoot. It keeps running instead of drawing.
            for (int i = 0; i < 5; i++)
            {
                now += 0.1f;
                order = brain.Tick(0.1f, now, Base, Vector3.forward, At(5f));
                Assert.That(brain.IsWindingUp, Is.False, "it does not stop to draw before the distance is restored");
                Assert.That(order.Speed, Is.GreaterThan(0f));
            }
            // Distance restored: it draws on the next ticks.
            now += 0.1f; brain.Tick(0.1f, now, Base, Vector3.forward, At(9f));
            now += 0.1f; brain.Tick(0.1f, now, Base, Vector3.forward, At(9f));
            Assert.That(brain.IsWindingUp, Is.True, "back at its distance it draws again");
        }

        [Test]
        public void LosingTheTargetBreaksTheDrawWithoutAShot()
        {
            EnemyBrain brain = Brain();
            Target target = At(10f);
            Tick(brain, 0.05f, target);
            Tick(brain, 0.05f, target);
            Assert.That(brain.IsWindingUp, Is.True);
            target.Dead = true;
            Assert.That(Tick(brain, 1.2f, target).RequestAttack, Is.False);
            Assert.That(brain.IsWindingUp, Is.False);
        }

        [TestCase(8f, 0f)]
        [TestCase(14f, 0.4f)]
        [TestCase(25f, -0.6f)]
        public void BallisticPitchCarriesTheArrowThroughTheAimPoint(float distance, float rise)
        {
            Vector3 from = new Vector3(1f, 1.6f, 2f);
            Vector3 to = from + new Vector3(0.6f * distance, rise, 0.8f * distance);
            const float speed = 30f, gravity = 9.81f;
            Assert.That(EnemyAgent.TryBallisticPitch(from, to, speed, gravity, out float pitch), Is.True);
            Assert.That(pitch, Is.LessThan(5f), "the flat solution: aimed up (negative) or at most slightly down");

            // Fly it: the authority's convention, direction = Euler(pitch, yaw) * forward, gravity down.
            float yaw = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
            Vector3 velocity = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward * speed;
            float horizontal = new Vector2(velocity.x, velocity.z).magnitude;
            float time = new Vector2(to.x - from.x, to.z - from.z).magnitude / horizontal;
            float height = from.y + velocity.y * time - 0.5f * gravity * time * time;
            Assert.That(height, Is.EqualTo(to.y).Within(0.01f), "the arrow arrives at the aim point's height");
        }

        [Test]
        public void WithoutGravityTheAimIsTheStraightLine()
        {
            Vector3 from = Vector3.zero, to = new Vector3(0f, 2f, 10f);
            EnemyAgent.TryBallisticPitch(from, to, 30f, 0f, out float pitch);
            Assert.That(pitch, Is.EqualTo(-Mathf.Atan2(2f, 10f) * Mathf.Rad2Deg).Within(1e-3f));
        }

        [Test]
        public void OutOfBallisticReachReportsFalse()
        {
            Assert.That(EnemyAgent.TryBallisticPitch(Vector3.zero, new Vector3(0f, 0f, 200f), 30f, 9.81f, out _), Is.False);
        }

        [Test]
        public void BowClockHoldsTheFullDrawThroughALongWindupThenReleasesAndLowers()
        {
            const float windup = 1.8f;   // Hollow Bowman: arrow from the quiver and the draw, then 0.2 s held
            var draw = new EnemyAttackPhase(1, 0f, windup);
            Assert.That(draw.ArcherNormalizedTime(), Is.EqualTo(0f));
            var drawn = new EnemyAttackPhase(1, EnemyAttackPhase.ArcherDrawSeconds, windup);
            Assert.That(drawn.ArcherNormalizedTime(), Is.EqualTo(EnemyAttackPhase.ArcherDrawEnd).Within(1e-4f));
            var held = new EnemyAttackPhase(1, windup - 0.05f, windup);
            Assert.That(held.ArcherNormalizedTime(), Is.EqualTo(EnemyAttackPhase.ArcherDrawEnd).Within(1e-4f), "the rest of the windup holds the full draw");
            Assert.That(EnemyAttackPhase.ArcherBowDraw(EnemyAttackPhase.ArcherDrawEnd), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(EnemyAttackPhase.ArcherBowDraw(EnemyAttackPhase.ArcherDrawStart), Is.EqualTo(0f));

            var release = new EnemyAttackPhase(2, EnemyAttackPhase.ArcherReleaseSeconds, EnemyAttackPhase.ArcherReleaseSeconds);
            Assert.That(release.ArcherNormalizedTime(), Is.EqualTo(EnemyAttackPhase.ArcherReleaseEnd).Within(1e-4f));
            Assert.That(EnemyAttackPhase.ArcherBowDraw(EnemyAttackPhase.ArcherReleaseEnd), Is.EqualTo(0f), "the string is slack after the release");

            var lowered = new EnemyAttackPhase(3, EnemyAttackPhase.ArcherRecoverySeconds, EnemyAttackPhase.ArcherRecoverySeconds);
            Assert.That(lowered.ArcherNormalizedTime(), Is.EqualTo(EnemyAttackPhase.ArcherRecoveryEnd).Within(1e-4f));
            Assert.That(EnemyAttackPhase.ArcherBowRaise(0f), Is.EqualTo(0f));
            Assert.That(EnemyAttackPhase.ArcherBowRaise(EnemyAttackPhase.ArcherDrawStart), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(EnemyAttackPhase.ArcherBowRaise(EnemyAttackPhase.ArcherReleaseEnd), Is.EqualTo(1f));
            Assert.That(EnemyAttackPhase.ArcherBowRaise(EnemyAttackPhase.ArcherRecoveryEnd), Is.EqualTo(0f).Within(1e-4f));
        }
    }
}
