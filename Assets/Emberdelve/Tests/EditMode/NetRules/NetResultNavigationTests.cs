using Emberdelve.Core;
using NUnit.Framework;

namespace Emberdelve.NetRules.Tests
{
    public sealed class NetResultNavigationTests
    {
        [SetUp]
        public void SetUp() => NetLobbyBridge.ResetForTests();

        [TearDown]
        public void TearDown()
        {
            NetLobbyBridge.Register(null, null);
            NetLobbyBridge.ResetForTests();
        }

        [Test]
        public void RaidKitRejectsDuplicatesEmptySlotsAndOutOfPoolChoices()
        {
            uint valid = Net.Rules.SkillNetLimits.PackKit(3,0,2,3);
            Assert.That(valid, Is.Not.Zero);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(valid,4,4), Is.True);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(valid,3,4), Is.False);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(valid,4,3), Is.False);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(0x04030101u,4,4), Is.False);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(0x03030104u,4,4), Is.False);
            Assert.That(Net.Rules.SkillNetLimits.ValidKit(0x00030104u,4,4), Is.False);
        }

        [Test]
        public void LobbyTargetsNetworkFloorAndRejectsDuplicateHandoffs()
        {
            Assert.That(NetLobbyBridge.NetworkFloorPath, Does.EndWith("/NetworkFloor.unity"));
            int attempts = 0;
            NetLobbyBridge.Register((host, address, port, hero, slot) => { ++attempts; return ""; }, null);
            Assert.IsTrue(NetLobbyBridge.TryStart(true, "127.0.0.1", 7777, "warrior", out _));
            Assert.IsFalse(NetLobbyBridge.TryStart(false, "127.0.0.1", 7777, "archer", out _));
            Assert.IsFalse(NetLobbyBridge.AllowsOfflineTools);
            Assert.AreEqual(1,attempts);
        }

        [Test]
        public void OnlinePanelReportsBadInputAndHandsOffOneValidConnection()
        {
            var online = LobbyAccess.Online;
            Assert.NotNull(online);
            int changes = 0, attempts = 0, cancels = 0;
            string request = null;
            NetLobbyBridge.Register((host, address, port, hero, slot) =>
            {
                attempts++;
                request = $"{host}/{address}/{port}/{hero}";
                return "";
            }, () => cancels++);
            void Changed() => changes++;
            online.Changed += Changed;
            try
            {
                Assert.True(online.IsAvailable);
                online.StartSession(false, "127.0.0.1:7778", null);
                Assert.AreEqual(NetLobbyPhase.Failed, online.Phase);
                Assert.AreEqual("choose a class first", online.Status);
                online.StartSession(false, "127.0.0.1:0", "warrior");
                Assert.That(online.Status, Does.StartWith("invalid address"));
                Assert.Zero(attempts);
                online.StartSession(false, "127.0.0.1:7778", "warrior");
                online.StartSession(true, "127.0.0.1:7779", "archer");
                Assert.AreEqual(1, attempts);
                Assert.AreEqual("False/127.0.0.1/7778/warrior", request);
                Assert.True(online.ConnectingOrConnected);
                Assert.AreEqual(3, changes);
                online.Cancel();
                Assert.AreEqual(1, cancels);
            }
            finally { online.Changed -= Changed; }
            NetLobbyBridge.Report(NetLobbyPhase.Left, "disconnected");
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void RetryWaitsForShutdownAndPreservesDestinationExactlyOnce()
        {
            int starts = 0;
            NetLobbyBridge.Register((host, address, port, classId, slot) =>
            {
                starts++;
                Assert.IsFalse(host);
                Assert.AreEqual("127.0.0.1", address);
                Assert.AreEqual(7778, port);
                Assert.AreEqual("ranger", classId);
                Assert.AreEqual(NetLobbyBridge.SessionSlot, slot);
                return "";
            }, null);
            NetLobbyBridge.Report(NetLobbyPhase.Connected, "in raid");
            NetLobbyBridge.QueueRetry(false, "127.0.0.1", 7778, "ranger");
            NetLobbyBridge.StartPendingRetry();
            Assert.AreEqual(0, starts);
            NetLobbyBridge.Report(NetLobbyPhase.Left, "disconnected");
            NetLobbyBridge.StartPendingRetry();
            NetLobbyBridge.StartPendingRetry();
            Assert.AreEqual(1, starts);
        }

        [Test]
        public void FailedRetryReportsFailureWithoutAnAutomaticRetryLoop()
        {
            int starts = 0;
            NetLobbyBridge.Register((host, address, port, classId, slot) => { starts++; return "server unavailable"; }, null);
            NetLobbyBridge.QueueRetry(false, "127.0.0.1", 7777, "warrior");
            NetLobbyBridge.StartPendingRetry();
            NetLobbyBridge.StartPendingRetry();
            Assert.AreEqual(1, starts);
            Assert.AreEqual(NetLobbyPhase.Failed, NetLobbyBridge.Phase);
            Assert.AreEqual("server unavailable", NetLobbyBridge.Status);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResultNavigationPassesTheRequestedActionToSessionOwner(bool retry)
        {
            bool? received = null;
            NetLobbyBridge.Register(null, null, request => { received = request; return true; });
            Assert.IsTrue(NetLobbyBridge.NavigateResult(retry));
            Assert.AreEqual(retry, received);
        }
    }
}
