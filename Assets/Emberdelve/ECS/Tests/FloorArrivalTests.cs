using Emberdelve.App;
using Emberdelve.Components;
using NUnit.Framework;

namespace Emberdelve.Tests
{
    public sealed class FloorArrivalTests
    {
        private FloorArrival gate;

        [SetUp]
        public void EnterFirstFloor()
        {
            gate = default;
            gate.Observe(new RaidSnapshot { Floor=1, Phase=RaidPhase.Running },1,0);
            Assert.IsFalse(gate.Active);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void WaitForBothSidesEvenIfTransitReportsDestination(int number)
        {
            gate.Observe(new RaidSnapshot { Floor=number, Phase=RaidPhase.Transit },1,1);
            Assert.AreEqual(2,gate.Destination);
            Assert.IsFalse(gate.TryEnter(2));
            gate.Observe(new RaidSnapshot { Floor=2, Phase=RaidPhase.Waiting },2,2);
            Assert.IsFalse(gate.TryEnter(2));
            gate.Observe(new RaidSnapshot { Floor=2, Phase=RaidPhase.Running },2,3);
            Assert.IsFalse(gate.TryEnter(1));
            Assert.IsTrue(gate.TryEnter(2));
            Assert.IsFalse(gate.Active);
            gate.Observe(new RaidSnapshot { Floor=3, Phase=RaidPhase.Running },2,5);
            Assert.AreEqual(3,gate.Destination);
            Assert.IsTrue(gate.TryEnter(3));
        }

        [Test]
        public void EarlyMapCannotUnlockOnOldSnapshotOrExtendDeadline()
        {
            var old = new RaidSnapshot { Floor=1, Phase=RaidPhase.Running };
            gate.Observe(old,2,12);
            Assert.IsTrue(gate.Active);
            gate.Observe(old,2,63);
            Assert.IsFalse(gate.TryEnter(2));
            Assert.IsFalse(gate.Expired(76));
            Assert.IsTrue(gate.Expired(77));
        }

        [Test]
        public void FailureYieldsToRaidResult()
        {
            gate.Observe(new RaidSnapshot { Floor=1, Phase=RaidPhase.Transit },1,1);
            gate.Observe(new RaidSnapshot { Floor=2, Phase=RaidPhase.Expired },2,60);
            Assert.IsFalse(gate.Active);
            Assert.IsFalse(gate.Expired(120));
        }
    }
}
