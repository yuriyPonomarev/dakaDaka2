using System;
using System.IO;
using System.Linq;
using Emberdelve.Combat;
using Emberdelve.Net;
using Emberdelve.Net.Rules;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Tests
{
    public sealed class LegacyRaidTraceTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            Assert.IsNull(LegacyRaidTrace.Current);
            _root = Path.Combine(Application.temporaryCachePath, "ecs-test-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            LegacyRaidTrace.End();
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test]
        public void NoCaptureWithoutAnExplicitDestination()
        {
            LegacyRaidTrace.Begin("server", 1, null);
            Assert.IsNull(LegacyRaidTrace.Current);
            LegacyRaidTrace.End();
            Assert.IsFalse(Directory.Exists(_root));
        }

        private string[] Rows(string name) =>
            File.ReadAllLines(Path.Combine(Directory.GetDirectories(_root).Single(), name + ".csv")).Skip(1).ToArray();

        [Test]
        public void KeepsActualMovementAndBlockedHitsSeparateFromDeliveredDamage()
        {
            LegacyRaidTrace.Begin("server", 1, _root);
            var trace = LegacyRaidTrace.Current;
            trace.Timing("movement", 50, System.Diagnostics.Stopwatch.GetTimestamp());
            trace.Timing("server_update", 50, System.Diagnostics.Stopwatch.GetTimestamp());
            var input = new MoveInputFrame { Seq = 7, MoveX = .5f, Flags = MoveInputFrame.FlagSprint };
            trace.Step(50, 3, 2, MoveFrameSource.Repeated, in input, new Vector3(1, 2, 3));
            trace.Resolved(new CombatHitReport { AttackerId = 3, TargetId = 5, Blocked = true, Parried = true }, 12);
            trace.Resolved(new CombatHitReport { AttackerId = 4, TargetId = 5, Amount = 2.5f }, 0);
            LegacyRaidTrace.End();
            Assert.IsNull(LegacyRaidTrace.Current);
            Assert.AreEqual("50,3,2,Repeated,7,0.5,0,0,0,1,1,2,3", Rows("movement").Single());
            Assert.AreEqual(2, Rows("timings").Length);
            StringAssert.Contains(",12,3,5,", Rows("hits")[0]);
            StringAssert.EndsWith(",0,True,True,False,False", Rows("hits")[0]);
            StringAssert.Contains(",0,4,5,", Rows("hits")[1]);
            StringAssert.EndsWith(",2.5,False,False,False,False", Rows("hits")[1]);
            StringAssert.EndsWith(",False", Rows("session").Single());
        }

        [Test]
        public void RecordsFeedbackAndOnlyAppliedCorrectionsInCentimetres()
        {
            LegacyRaidTrace.Begin("client", 1, _root);
            var trace = LegacyRaidTrace.Current;
            var hit = new CombatHitWire { EventId = 12, Attacker = 1, Target = 2, Amount = 2.5f };
            trace.Received(in hit);
            foreach (ReconcileVerdict v in Enum.GetValues(typeof(ReconcileVerdict)))
            {
                var outcome = new ReconcileOutcome { Verdict = v, Error = v == ReconcileVerdict.Snap ? 2f : .25f };
                trace.Ack(3, 5, in outcome);
            }
            LegacyRaidTrace.End();
            StringAssert.Contains(",-1,12,1,2,", Rows("hits").Single());
            string[] corrections = Rows("corrections");
            Assert.AreEqual(2, corrections.Length);
            Assert.IsTrue(corrections.Any(s => s.EndsWith(",3,5,Blend,25", StringComparison.Ordinal)));
            Assert.IsTrue(corrections.Any(s => s.EndsWith(",3,5,Snap,200", StringComparison.Ordinal)));
        }
    }
}
