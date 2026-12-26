using Emberdelve.Net;
using NUnit.Framework;
using UnityEngine;
using Unity.Collections;
using Unity.Netcode;

namespace Emberdelve.Tests.NetInventory
{
    public sealed class NetEnemyPresentationWireTests
    {
        [Test]
        public void EnemyPoseRequiresPositiveIdAndFinitePositionAndYaw()
        {
            Assert.That(Pose().IsValid, Is.True);
            Assert.That(Pose(enemy: 0).IsValid, Is.False);
            Assert.That(Pose(enemy: -1).IsValid, Is.False);

            float[] invalid = { float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            for (int i = 0; i < invalid.Length; i++)
            {
                float value = invalid[i];
                Assert.That(Pose(x: value).IsValid, Is.False, "X must be finite");
                Assert.That(Pose(y: value).IsValid, Is.False, "Y must be finite");
                Assert.That(Pose(z: value).IsValid, Is.False, "Z must be finite");
                Assert.That(Pose(yaw: value).IsValid, Is.False, "Yaw must be finite");
            }
        }

        [Test]
        public void AcceptsCurrentKnownPresentationAndDecodesFlags()
        {
            var state = new EnemyPresentationWire
            {
                Version = EnemyPresentationWire.CurrentVersion,
                Enemy = 42,
                VisualKind = 3,
                Flags = EnemyPresentationWire.WindingUpFlag,
                SwingsBegun = 7,
                HitSequence = 12,
                WindupSeconds = 0.65f
            };
            Assert.That(state.IsValid, Is.True);
            Assert.That(state.IsWindingUp, Is.True);
            Assert.That(state.IsDead, Is.False);
        }

        [Test]
        public void ProxyLoadsTheArcherVisualForTheArcherKind()
        {
            GameObject archer = NetEnemyViews.LoadVisual(EnemyPresentationWire.ArcherKind);
            Assert.That(archer, Is.Not.Null, "the archer visual is in Resources");
            Assert.That(archer.name, Does.EndWith("_Archer"), "the archer kind is not clamped to another body");
            Assert.That(archer.GetComponentInChildren<Animator>(true), Is.Not.Null, "the Saltmarsh Archer carries its bow, arrow and quiver in its own mesh");
            GameObject keeper = NetEnemyViews.LoadVisual(EnemyPresentationWire.BellKeeperKind);
            Assert.That(keeper, Is.Not.Null);
            Assert.That(keeper.name, Does.EndWith("_BellKeeper"));
            Assert.That(keeper.GetComponent<Emberdelve.AI.BellRingerAudio>(), Is.Not.Null, "the bell strikes follow the proxy's animator");
            Assert.That(NetEnemyViews.LoadVisual(EnemyPresentationWire.CinderWardenKind).name, Does.EndWith("_CinderWarden"));
            Assert.That(NetEnemyViews.LoadVisual(200).name, Does.EndWith("_Minion"), "an unknown kind falls back to the Minion");
        }

        [Test]
        public void CryptCasterKindsHaveTheirOwnVisualsAndNames()
        {
            Assert.That(EnemyPresentationWire.EmberKeeperKind, Is.EqualTo((byte)7));
            Assert.That(EnemyPresentationWire.TempleWidowKind, Is.EqualTo((byte)8));
            Assert.That(EnemyPresentationWire.NameOfVisual(EnemyPresentationWire.EmberKeeperKind), Is.EqualTo("EmberKeeper"));
            Assert.That(EnemyPresentationWire.NameOfVisual(EnemyPresentationWire.TempleWidowKind), Is.EqualTo("TempleWidow"));
            Assert.That(NetEnemyViews.LoadVisual(EnemyPresentationWire.EmberKeeperKind).name, Does.EndWith("_EmberKeeper"));
            Assert.That(NetEnemyViews.LoadVisual(EnemyPresentationWire.TempleWidowKind).name, Does.EndWith("_TempleWidow"));
            Assert.That(EnemyPresentationWire.MaxAttackVariant, Is.GreaterThanOrEqualTo((byte)2), "the widow's three attacks fit");
        }

        [Test]
        public void OathbrokenKnightKindIsNamedAndLoadsItsOwnVisual()
        {
            Assert.That(EnemyPresentationWire.OathbrokenKnightKind, Is.EqualTo((byte)9));
            Assert.That(EnemyPresentationWire.NameOfVisual(EnemyPresentationWire.OathbrokenKnightKind), Is.EqualTo("OathbrokenKnight"));
            Assert.That(Emberdelve.Data.EnemyData.OathbrokenKnightVisualVariant, Is.EqualTo("OathbrokenKnight"));
            GameObject prefab = NetEnemyViews.LoadVisual(EnemyPresentationWire.OathbrokenKnightKind);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.name, Does.EndWith("_OathbrokenKnight"));
            Assert.That(prefab.GetComponentInChildren<Emberdelve.AI.OathbrokenKnightVisual>(true), Is.Not.Null, "the proxy drives the knight's own presentation component");
            Assert.That(prefab.GetComponentInChildren<Animator>(true).runtimeAnimatorController, Is.Not.Null);
        }

        [Test]
        public void SkeletonAxemanKindIsNamedAndPlaysItsOwnAttackClips()
        {
            Assert.That(EnemyPresentationWire.SkeletonAxemanKind, Is.EqualTo((byte)10));
            Assert.That(EnemyPresentationWire.MaxVisualKind, Is.EqualTo(EnemyPresentationWire.SkeletonAxemanKind));
            Assert.That(EnemyPresentationWire.NameOfVisual(EnemyPresentationWire.SkeletonAxemanKind), Is.EqualTo("SkeletonAxeman"));
            GameObject prefab = NetEnemyViews.LoadVisual(EnemyPresentationWire.SkeletonAxemanKind);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.name, Does.EndWith("_SkeletonAxeman"));
            Animator animator = prefab.GetComponentInChildren<Animator>(true);
            for (int i = 0; i < Emberdelve.AI.SkeletonAxemanTimeline.Count; i++)
            {
                Emberdelve.Data.SwingPatternData own = Emberdelve.AI.SkeletonAxemanTimeline.Pattern(i);
                Assert.That(own.HasEnemyClipWindows, Is.True, own.enemyStateName);
                bool found = false;
                foreach (var layer in ((UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController).layers)
                    foreach (var state in layer.stateMachine.states)
                        if (state.state.name == own.enemyStateName)
                        {
                            found = true;
                            Assert.That(state.state.motion.averageDuration, Is.EqualTo(own.enemyClipSeconds).Within(.03f), own.enemyStateName + " clip length");
                        }
                Assert.That(found, Is.True, own.enemyStateName + " state");
            }
            Assert.That(EnemyPresentationWire.MaxAttackVariant + 1, Is.GreaterThanOrEqualTo(Emberdelve.AI.SkeletonAxemanTimeline.Count), "the three attacks fit");
        }

        [TestCase(11)]
        [TestCase(255)]
        public void RejectsUnsupportedVisualKinds(byte kind)
        {
            var state = Valid();
            state.VisualKind = kind;
            Assert.That(state.IsValid, Is.False);
        }

        [Test]
        public void AcceptsAllNamedVisualKinds()
        {
            Assert.That(EnemyPresentationWire.NameOfVisual(EnemyPresentationWire.ArcherKind), Is.EqualTo("Archer"));
            for (byte kind = 0; kind <= EnemyPresentationWire.MaxVisualKind; kind++)
            {
                var state = Valid();
                state.VisualKind = kind;
                Assert.That(state.IsValid, Is.True, "visual kind " + kind + " is a supported zero-based variant");
                Assert.That(state.VisualKindName, Is.Not.EqualTo("Unknown"));
            }
        }

        [Test]
        public void RejectsUnknownVersionFlagsAndInvalidNumbers()
        {
            var state = Valid();
            state.Version++;
            Assert.That(state.IsValid, Is.False, "wire version mismatch is rejected");
            state = Valid(); state.Flags = 0x80;
            Assert.That(state.IsValid, Is.False, "unknown action bits are rejected");
            state = Valid(); state.WindupSeconds = float.NaN;
            Assert.That(state.IsValid, Is.False, "non-finite timing cannot reach the animator");
            state = Valid(); state.WindupSeconds = 10.01f;
            Assert.That(state.IsValid, Is.False, "unbounded timing cannot reach the animator");
        }

        [TestCase("Minion")]
        [TestCase("Rogue")]
        [TestCase("Warrior")]
        [TestCase("Mage")]
        [TestCase("Archer")]
        [TestCase("EmberKeeper")]
        [TestCase("TempleWidow")]
        [TestCase("SkeletonAxeman")]
        public void ResourcesContainEachBoundSkeletonController(string variant)
        {
            GameObject prefab = Resources.Load<GameObject>("Emberdelve/NetEnemyVisuals/EnemyVisual_" + variant);
            Assert.That(prefab, Is.Not.Null, variant + " resource prefab exists");
            Animator animator = prefab.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, variant + " has an Animator");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null, variant + " uses its authored controller");
            Assert.That(animator.runtimeAnimatorController.name, Does.EndWith("_" + variant));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(-0.01f)]
        [TestCase(30.01f)]
        public void RejectsInvalidSwingDuration(float seconds)
        {
            var state = Valid();
            state.SwingSeconds = seconds;
            Assert.That(state.IsValid, Is.False);
        }

        [TestCase(true, 0.65f, 1.2f, 1.85f)]
        [TestCase(false, 0.65f, 1.2f, 1.2f)]
        [TestCase(true, 2f, 3f, 5f)]
        public void HostAndProxyPlaybackUseCompleteSwingWithoutSpeedClamping(bool telegraph, float windup, float swing, float expected)
        {
            Assert.That(Emberdelve.AI.EnemyVisualDriver.AttackPlaybackSeconds(telegraph, windup, swing),
                Is.EqualTo(expected).Within(0.0001f));
        }

        [Test]
        public void AttackPhasesMeetAtTheSweepBoundariesAndNeverPredictTheNextPhase()
        {
            var windup = new Emberdelve.AI.EnemyAttackPhase(1, 0f, 1f);
            var active = new Emberdelve.AI.EnemyAttackPhase(2, 0f, 0.3f);
            var recovery = new Emberdelve.AI.EnemyAttackPhase(3, 0f, 0.4f);
            Assert.That(windup.NormalizedTime(), Is.Zero);
            Assert.That(windup.NormalizedTime(100f), Is.EqualTo(active.NormalizedTime()));
            Assert.That(active.NormalizedTime(100f), Is.EqualTo(recovery.NormalizedTime()));
            Assert.That(recovery.NormalizedTime(100f), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.RecoveryEnd));
            Assert.That(default(Emberdelve.AI.EnemyAttackPhase).NormalizedTime(100f), Is.Zero);
            var late = new Emberdelve.AI.EnemyAttackPhase(2, 0.15f, 0.3f);
            Assert.That(late.NormalizedTime(), Is.EqualTo((Emberdelve.AI.EnemyAttackPhase.SweepStart +
                Emberdelve.AI.EnemyAttackPhase.SweepEnd) / 2f).Within(0.0001f));
        }

        [Test]
        public void RejectsInvalidPhaseClock()
        {
            var state = Valid(); state.AttackPhase = 5;
            Assert.That(state.IsValid, Is.False);
            state = Valid(); state.AttackPhase = 2;
            Assert.That(state.IsValid, Is.False, "active phase requires a duration");
            state = Valid(); state.PhaseElapsed = 1f;
            Assert.That(state.IsValid, Is.False, "elapsed cannot exceed duration");
            state = Valid(); state.RecoilStart = float.NaN;
            Assert.That(state.IsValid, Is.False);
            state = Valid(); state.RecoilStart = 1.01f;
            Assert.That(state.IsValid, Is.False);
            state = Valid(); state.SampleTime = double.NaN;
            Assert.That(state.IsValid, Is.False);
            state = Valid(); state.PhaseDuration = float.PositiveInfinity;
            Assert.That(state.IsValid, Is.False);
        }

        [TestCase(EnemyPresentationWire.EmberKeeperKind, 0, "Attack")]
        [TestCase(EnemyPresentationWire.EmberKeeperKind, 1, "AttackUnderhand")]
        [TestCase(EnemyPresentationWire.SkeletonAxemanKind, 0, "Cleave")]
        [TestCase(EnemyPresentationWire.SkeletonAxemanKind, 1, "Sweep")]
        [TestCase(EnemyPresentationWire.SkeletonAxemanKind, 2, "RisingSweep")]
        [TestCase(EnemyPresentationWire.TempleWidowKind, 2, "Spin")]
        public void WindupUsesTheServerAttackOnFreshAndLateProxies(byte kind, int variant, string expected)
        {
            foreach (bool late in new[] { false, true })
            {
                var root = new GameObject("Attack proxy");
                try
                {
                    var proxy = root.AddComponent<NetEnemyProxy>();
                    var state = new EnemyPresentationWire
                    {
                        Version = EnemyPresentationWire.CurrentVersion, Enemy = 13,
                        VisualKind = kind,
                        Flags = EnemyPresentationWire.WindingUpFlag, AttackVariant = (byte)variant,
                        AttackPhase = 1, PhaseDuration = 1.8f, WindupSeconds = 1.8f,
                        PhaseElapsed = late ? .9f : .1f
                    };
                    Assert.IsTrue(state.IsValid);
                    proxy.SetIdentity(state.Enemy, state.VisualKind);
                    // Bind the prefab animator directly. SetVisual removes the local driver
                    // with deferred Destroy, which is not supported in Edit Mode.
                    var model = Object.Instantiate(NetEnemyViews.LoadVisual(state.VisualKind), root.transform);
                    var animator = model.GetComponentInChildren<Animator>();
                    proxy.SetVisualAnimator(animator);
                    animator.Rebind();
                    animator.Update(0f);
                    proxy.ApplyPresentation(state, late);
                    animator.Update(0f);
                    var current = animator.GetCurrentAnimatorStateInfo(0);
                    Assert.AreEqual(Animator.StringToHash(expected), current.shortNameHash, "late=" + late);
                    Assert.That(current.normalizedTime, Is.GreaterThan(0f));
                }
                finally { Object.DestroyImmediate(root); }
            }
        }

        [Test]
        public void PhaseClockSurvivesNetworkSerialization()
        {
            var state = Valid();
            state.Flags = 0;
            state.AttackPhase = 4;
            state.RecoilStart = 0.5f;
            state.PhaseElapsed = 0.15f;
            state.PhaseDuration = 0.3f;
            state.SwingSeconds = 1.2f;
            state.SampleTime = 1234.567;
            using (var writer = new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteValueSafe(state);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadValueSafe(out EnemyPresentationWire decoded);
                    Assert.That(decoded.IsValid, Is.True);
                    Assert.That(decoded.AttackPhase, Is.EqualTo(state.AttackPhase));
                    Assert.That(decoded.PhaseElapsed, Is.EqualTo(state.PhaseElapsed));
                    Assert.That(decoded.PhaseDuration, Is.EqualTo(state.PhaseDuration));
                    Assert.That(decoded.RecoilStart, Is.EqualTo(state.RecoilStart));
                    Assert.That(decoded.SampleTime, Is.EqualTo(state.SampleTime));
                    Assert.That(decoded.SwingSeconds, Is.EqualTo(state.SwingSeconds));
                }
            }
        }

        [Test]
        public void AttackVariantSurvivesNetworkSerializationAndIsRangeChecked()
        {
            for (byte variant = 0; variant <= EnemyPresentationWire.MaxAttackVariant; variant++)
            {
                var state = Valid();
                state.Flags = 0;
                state.AttackPhase = 2;
                state.PhaseDuration = 0.25f;
                state.PhaseElapsed = 0.1f;
                state.AttackVariant = variant;
                using (var writer = new FastBufferWriter(256, Allocator.Temp))
                {
                    writer.WriteValueSafe(state);
                    using (var reader = new FastBufferReader(writer, Allocator.Temp))
                    {
                        reader.ReadValueSafe(out EnemyPresentationWire decoded);
                        Assert.That(decoded.IsValid, Is.True);
                        Assert.That(decoded.AttackVariant, Is.EqualTo(variant));
                    }
                }
            }

            var forged = Valid();
            forged.AttackVariant = (byte)(EnemyPresentationWire.MaxAttackVariant + 1);
            Assert.That(forged.IsValid, Is.False, "an attack variant no client animates is refused");
            Assert.That(EnemyPresentationWire.CurrentVersion, Is.GreaterThanOrEqualTo((byte)5), "the attack variant is a wire field since v5");
        }

        [Test]
        public void OverheadAttackHasItsOwnClockWindowAndAnimatorState()
        {
            var windup = new Emberdelve.AI.EnemyAttackPhase(1, 0f, 1f);
            var active = new Emberdelve.AI.EnemyAttackPhase(2, 0f, 0.3f);
            var recovery = new Emberdelve.AI.EnemyAttackPhase(3, 0f, 0.4f);
            int o = Emberdelve.AI.EnemyAttackPhase.OverheadVariant;
            Assert.That(windup.NormalizedTime(0f, false, o), Is.Zero);
            Assert.That(windup.NormalizedTime(100f, false, o), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.OverheadSweepStart).Within(1e-5f));
            Assert.That(active.NormalizedTime(100f, false, o), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.OverheadSweepEnd).Within(1e-5f));
            Assert.That(recovery.NormalizedTime(100f, false, o), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.OverheadRecoveryEnd).Within(1e-5f));
            Assert.That(active.NormalizedTime(100f, false, 0), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.SweepEnd).Within(1e-5f), "the diagonal window is unchanged");
            Assert.That(active.NormalizedTime(100f, true, o), Is.EqualTo(Emberdelve.AI.EnemyAttackPhase.ClubSweepEnd).Within(1e-5f), "the club never uses the overhead window");
            Assert.That(Emberdelve.AI.EnemyAttackPhase.StateName(o), Is.EqualTo("Overhead"));
            Assert.That(Emberdelve.AI.EnemyAttackPhase.StateName(0), Is.EqualTo("Attack"));
        }

        [Test]
        public void WallRecoveryUsesTheContactSampleAndRecoilDuration()
        {
            var status = new Emberdelve.Combat.MeleeSwingStatus(1, 1,
                Emberdelve.Combat.SwingPhase.Recovery, Emberdelve.Combat.SwingEndReason.WallStop,
                0.45f, 4, 10, 3, System.Array.Empty<Emberdelve.Combat.MeleeSwingHit>(),
                timing: new Emberdelve.Data.SwingTiming(0.2f, 0.5f, 0.8f, 0.3f));
            var phase = Emberdelve.AI.EnemyAttackPhase.Recovery(status);
            Assert.That(phase.Elapsed, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(phase.Duration, Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(phase.Phase, Is.EqualTo(4));
            float contactPose = Mathf.Lerp(Emberdelve.AI.EnemyAttackPhase.SweepStart,
                Emberdelve.AI.EnemyAttackPhase.SweepEnd, 0.3f);
            Assert.That(phase.RecoilStart, Is.EqualTo(contactPose).Within(0.0001f));
            Assert.That(phase.NormalizedTime(), Is.EqualTo(contactPose * (2f / 3f)).Within(0.0001f));
            Assert.That(phase.NormalizedTime(100f), Is.Zero);
        }

        [Test]
        public void DormancyAndWakeClockRoundTripWithoutImplyingDeath()
        {
            var state = Valid(); state.Flags=EnemyPresentationWire.WakingFlag; state.WakeElapsed=.625f;
            using(var writer=new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteValueSafe(state);
                using(var reader=new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadValueSafe(out EnemyPresentationWire copy);
                    Assert.That(copy.IsValid,Is.True); Assert.That(copy.IsDead,Is.False);
                    Assert.That(copy.IsWaking,Is.True); Assert.That(copy.WakeElapsed,Is.EqualTo(.625f));
                }
            }
            state.Flags=EnemyPresentationWire.DormantFlag;
            Assert.That(state.IsValid,Is.True); Assert.That(state.IsDormant,Is.True);
            state.Flags|=EnemyPresentationWire.WakingFlag;
            Assert.That(state.IsValid,Is.False,"Cannot be dormant and rising simultaneously.");
            state.Flags=EnemyPresentationWire.DormantFlag|EnemyPresentationWire.DeadFlag;
            Assert.That(state.IsValid,Is.False,"A fake corpse is not a dead combat entity.");
            state.Flags=EnemyPresentationWire.WakingFlag; state.WakeElapsed=float.NaN;
            Assert.That(state.IsValid,Is.False);
        }

        private static EnemyPresentationWire Valid()
        {
            return new EnemyPresentationWire
            {
                Version = EnemyPresentationWire.CurrentVersion,
                Enemy = 42,
                VisualKind = 0,
                Flags = EnemyPresentationWire.DeadFlag,
                WindupSeconds = 0.65f
            };
        }

        private static EnemyPoseWire Pose(int enemy = 42, float x = 1f, float y = 2f, float z = 3f, float yaw = 90f)
        {
            return new EnemyPoseWire { Enemy = enemy, X = x, Y = y, Z = z, Yaw = yaw };
        }
    }
}
