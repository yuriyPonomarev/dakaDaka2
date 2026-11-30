using System.Collections.Generic;
using Emberdelve.Net;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace Emberdelve.Tests.NetInventory
{
    public sealed class RatNestWireTests
    {
        [TestCase(0)]
        [TestCase(8)]
        public void EventRoundTripsAtCurrentReaderPosition(int prefixBytes)
        {
            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                for (int i = 0; i < prefixBytes; i++) writer.WriteValueSafe((byte)42);
                NetRatNests.WriteEntry(writer, 0xDEADBEEF01UL, 3, true, -77);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.Seek(prefixBytes);
                    Assert.IsTrue(NetRatNests.TryReadEvent(reader, out ulong id, out int epoch, out bool scattered, out int seed));
                    Assert.AreEqual(0xDEADBEEF01UL, id); Assert.AreEqual(3, epoch); Assert.IsTrue(scattered); Assert.AreEqual(-77, seed);
                }
            }
        }

        [TestCase(0, 2, 1)]
        [TestCase(1, 1, 1)]
        [TestCase(0, 0, -1)]
        public void EventRejectsBadFlagNegativeEpochOrTrailingBytes(int trailingBytes, byte flag, int epoch)
        {
            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                writer.WriteValueSafe(5UL); writer.WriteValueSafe(epoch); writer.WriteValueSafe(flag); writer.WriteValueSafe(9);
                for (int i = 0; i < trailingBytes; i++) writer.WriteValueSafe((byte)42);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                    Assert.IsFalse(NetRatNests.TryReadEvent(reader, out _, out _, out _, out _));
            }
        }

        [Test]
        public void StateCarriesEveryEntryAndRejectsWrongLength()
        {
            var entries = new List<NetRatNests.Entry>();
            using (var writer = new FastBufferWriter(4 + 2 * NetRatNests.EntryBytes, Allocator.Temp))
            {
                writer.WriteValueSafe(2);
                NetRatNests.WriteEntry(writer, 11UL, 1, true, 100);
                NetRatNests.WriteEntry(writer, 22UL, 0, false, 0);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    Assert.IsTrue(NetRatNests.TryReadState(reader, entries));
                    Assert.AreEqual(2, entries.Count);
                    Assert.AreEqual(11UL, entries[0].Id); Assert.IsTrue(entries[0].Scattered); Assert.AreEqual(100, entries[0].Seed);
                    Assert.AreEqual(22UL, entries[1].Id); Assert.IsFalse(entries[1].Scattered);
                }
            }
            using (var writer = new FastBufferWriter(4 + NetRatNests.EntryBytes, Allocator.Temp))
            {
                writer.WriteValueSafe(2); // claims two entries, carries one
                NetRatNests.WriteEntry(writer, 11UL, 1, true, 100);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                    Assert.IsFalse(NetRatNests.TryReadState(reader, entries));
            }
        }
    }
}
