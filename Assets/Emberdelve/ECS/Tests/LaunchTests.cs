using System;
using Emberdelve.App;
using Emberdelve.Components;
using NUnit.Framework;

namespace Emberdelve.Tests
{
    public sealed class LaunchTests
    {
        [TestCase("")]
        [TestCase("-batchmode -nographics -ember-ecs-proof")]
        [TestCase("-ember-net client -ember-port 7777")]
        [TestCase("-ember-net server")]
        [TestCase("-ember-net host")]
        [TestCase("-ember-ecs-loopback=false")]
        public void NormalLaunchLeavesNetworkingToTheLegacyGame(string flags)
        {
            var args = flags.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual(LaunchMode.Local, GameBootstrap.RequestedMode(args));
        }

        [Test]
        public void ProbeRequiresItsOwnExplicitSwitch()
        {
            var args = new[] { "EmberdelveNet.exe", "-ember-ecs-loopback", "-batchmode" };
            Assert.AreEqual(LaunchMode.Loopback, GameBootstrap.RequestedMode(args));
        }
    }
}
