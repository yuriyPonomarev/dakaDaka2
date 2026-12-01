using System.Linq;
using Emberdelve.Data;
using Emberdelve.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Net.Tests
{
    /// <summary>Loot search: items are found one at a time by rarity, per player, and only a found item can be taken.</summary>
    public sealed class LootSearchTests
    {
        private CorpseContainerModel _chest;
        private CorpseItemView[] _items;
        private const ulong Chest = 41;
        private const int Alice = 1, Bob = 2;

        [SetUp]
        public void SetUp()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Emberdelve/Data/EmberdelveItemCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            ItemData[] stacks = catalog.Items.Where(item => item != null && !item.IsEquippable).Take(3).ToArray();
            Assert.That(stacks.Length, Is.EqualTo(3));
            var drops = stacks.Select(item => new LootDrop(item, 1)).ToArray();
            Assert.That(CorpseContainerModel.TryCreateLoot("chest", "TEST CHEST", Vector3.zero, drops, catalog, out _chest, out string reason), Is.True, reason);
            _items = _chest.CopyEntries();
            Assert.That(_items.Length, Is.EqualTo(3));
        }

        private int Ordered(int k) => _items.Select((item, i) => (item, i)).OrderBy(p => p.item.EntryId).ElementAt(k).i;

        [Test]
        public void ItemsAreFoundOneAtATimeInEntryOrder()
        {
            var search = new LootSearchTracker(true);
            float step = LootSearchRules.SecondsFor((int)AffixRarity.Common);
            search.Begin(Alice, Chest, 100.0);
            float[] due = search.Schedule(Alice, Chest, _items, 100.0);
            Assert.AreEqual(step, due[Ordered(0)], 1e-4f);
            Assert.AreEqual(2f * step, due[Ordered(1)], 1e-4f);
            Assert.AreEqual(3f * step, due[Ordered(2)], 1e-4f);

            ulong first = _items[Ordered(0)].EntryId, second = _items[Ordered(1)].EntryId;
            Assert.IsFalse(search.IsFound(Alice, Chest, _items, first, 100.0 + step - 0.01), "not before its search ends");
            Assert.IsTrue(search.IsFound(Alice, Chest, _items, first, 100.0 + step + 0.01));
            Assert.IsFalse(search.IsFound(Alice, Chest, _items, second, 100.0 + step + 0.01), "the next one is still being searched");
            Assert.IsTrue(search.IsFound(Alice, Chest, _items, second, 100.0 + 2f * step + 0.01));
        }

        [Test]
        public void EachPlayerSearchesForThemselves()
        {
            var search = new LootSearchTracker(true);
            search.Begin(Alice, Chest, 0.0);
            ulong first = _items[Ordered(0)].EntryId;
            Assert.IsTrue(search.IsFound(Alice, Chest, _items, first, 10.0));
            Assert.IsFalse(search.IsFound(Bob, Chest, _items, first, 10.0), "Bob has not opened it");
            float[] bob = search.Schedule(Bob, Chest, _items, 10.0);
            Assert.That(bob.All(s => s > 0f), "a player who has not searched sees nothing found yet");
        }

        [Test]
        public void AnItemPutInByThePlayerNeedsNoSearch_AndTakesNoSearchTime()
        {
            var search = new LootSearchTracker(true);
            float step = LootSearchRules.SecondsFor((int)AffixRarity.Common);
            search.MarkFound(Alice, Chest, _items[Ordered(0)].EntryId, 0.0);
            float[] due = search.Schedule(Alice, Chest, _items, 0.0);
            Assert.AreEqual(0f, due[Ordered(0)]);
            Assert.AreEqual(step, due[Ordered(1)], 1e-4f);
        }

        [Test]
        public void WithTheSearchOffEverythingIsThereAtOnce()
        {
            var search = new LootSearchTracker(false);
            Assert.IsTrue(search.IsFound(Alice, Chest, _items, _items[0].EntryId, 0.0));
            Assert.That(search.Schedule(Alice, Chest, _items, 0.0).All(s => s == 0f));
        }

        [Test]
        public void RaritySetsTheSearchTime()
        {
            Assert.That(LootSearchRules.SecondsFor((int)AffixRarity.Uncommon), Is.GreaterThan(LootSearchRules.SecondsFor((int)AffixRarity.Common)));
            Assert.That(LootSearchRules.SecondsFor((int)AffixRarity.Rare), Is.GreaterThan(LootSearchRules.SecondsFor((int)AffixRarity.Uncommon)));
            Assert.That(LootSearchRules.SecondsFor((int)AffixRarity.Legendary), Is.GreaterThan(LootSearchRules.SecondsFor((int)AffixRarity.Epic)));
            Assert.That(LootSearchRules.SecondsFor(99), Is.EqualTo(LootSearchRules.SecondsFor((int)AffixRarity.Common)));
        }

        [Test]
        public void TheSnapshotCarriesThisPlayersSearchTimes()
        {
            var search = new LootSearchTracker(true);
            search.Begin(Alice, Chest, 0.0);
            Assert.That(CorpseContainerWire.TryCreate(Chest, _chest, search, Alice, 0.0, out CorpseContainerWire wire, out string reason), Is.True, reason);
            Assert.That(wire.TryRead(out CorpseContainerDocument doc, out reason), Is.True, reason);
            Assert.That(doc.entries.All(e => e.revealIn > 0f));
            Assert.That(CorpseContainerWire.TryCreate(Chest, _chest, search, Alice, 60.0, out wire, out reason), Is.True, reason);
            Assert.That(wire.TryRead(out doc, out reason), Is.True, reason);
            Assert.That(doc.entries.All(e => e.revealIn == 0f), "a minute later everything is found");
            Assert.That(CorpseContainerWire.TryCreate(Chest, _chest, out wire, out reason), Is.True, reason);
            Assert.That(wire.TryRead(out doc, out reason) && doc.entries.All(e => e.revealIn == 0f), "the plain snapshot has no search");
        }
    }
}
