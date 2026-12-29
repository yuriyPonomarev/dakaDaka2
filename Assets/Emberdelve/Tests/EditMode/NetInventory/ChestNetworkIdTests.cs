using Emberdelve.Interaction;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Level;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Tests.NetInventory
{
    public sealed class ChestNetworkIdTests
    {

        [TestCase("Chest_Supply_4_3_0")]
        [TestCase("Chest-Ember-12-7-2")]
        public void StableAuthoredIds_AreAccepted(string chestId)
        {
            Assert.IsTrue(ChestInteractable.IsValidNetworkChestId(chestId));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Chest Supply 4")]
        [TestCase("../Chest")]
        [TestCase("Chest_4/3")]
        [TestCase("Chest_é")]
        public void InvalidIds_AreRejected(string chestId)
        {
            Assert.IsFalse(ChestInteractable.IsValidNetworkChestId(chestId));
        }

        [Test]
        public void Ids_OverFixedStringCapacity_AreRejected()
        {
            Assert.IsFalse(ChestInteractable.IsValidNetworkChestId(new string('a', 65)));
        }

        [Test]
        public void ServerHoldLease_UsesServerDurationAndChestRevision()
        {
            Assert.IsTrue(Emberdelve.Net.Rules.ChestHoldWindow.TryStart("Chest-Ember-12-7-2", 10.0, 1.4f, 3, out var lease));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.TooEarly, lease.Evaluate("Chest-Ember-12-7-2", 3, 11.39));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.Valid, lease.Evaluate("Chest-Ember-12-7-2", 3, 11.4));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.WrongChest, lease.Evaluate("Chest-Supply-12-7-2", 3, 11.4));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.ChestChanged, lease.Evaluate("Chest-Ember-12-7-2", 4, 11.4));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.Expired, lease.Evaluate("Chest-Ember-12-7-2", 3, 13.41));
            Assert.IsFalse(Emberdelve.Net.Rules.ChestHoldWindow.TryStart("Chest", 0, 0, 0, out _));
            Assert.AreEqual(Emberdelve.Net.Rules.ChestHoldVerdict.TooEarly, lease.Evaluate("Chest-Ember-12-7-2", 3, 11.2),
                "an early Complete remains pending until the authoritative clock reaches the server duration");
            Assert.IsTrue(Emberdelve.Net.Rules.ChestHoldWindow.IsHeartbeatFresh(10.0, 10.8, 1.25),
                "reasonable RPC delay keeps the lease alive");
            Assert.IsFalse(Emberdelve.Net.Rules.ChestHoldWindow.IsHeartbeatFresh(10.0, 11.26, 1.25),
                "a stopped client cannot complete after the heartbeat lease expires");
        }
    }
}
