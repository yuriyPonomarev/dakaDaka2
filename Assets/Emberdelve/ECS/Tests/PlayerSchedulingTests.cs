#if UNITY_EDITOR_WIN
using Emberdelve.App;
using NUnit.Framework;

namespace Emberdelve.Tests
{
    public sealed class PlayerSchedulingTests
    {
        private static byte[] Topology(int fast = 6, byte slower = 0)
        {
            const int stride = 32;
            var bytes = new byte[(fast * 2 + 4) * stride];
            for (int i = 0; i < bytes.Length / stride; ++i)
            {
                int offset = i * stride;
                bytes[offset] = stride;
                bytes[offset + 14] = (byte)i;
                bytes[offset + 15] = (byte)(i < 4 ? i : 4 + (i - 4) / 2);
                bytes[offset + 18] = i < 4 ? slower : (byte)1;
            }
            return bytes;
        }

        [Test]
        public void WorkersCountPhysicalCoresAndAllowBothThreads()
        {
            var bytes = Topology();
            Assert.IsTrue(PlayerScheduling.Select(bytes, bytes.Length, out ulong mask, out int workers));
            Assert.AreEqual(0xfff0UL, mask);
            Assert.AreEqual(5, workers);
        }

        [Test]
        public void UniformSmallReservedAndMultiGroupMachinesUseInheritedSettings()
        {
            void Skip(byte[] b) => Assert.IsFalse(PlayerScheduling.Select(b, b.Length, out _, out _));
            Skip(Topology(slower: 1));
            Skip(Topology(4));
            var group = Topology();
            group[12] = 1;
            Skip(group);
            var reserved = Topology();
            reserved[19] = 2;
            Skip(reserved);
            var truncated = Topology();
            Assert.IsFalse(PlayerScheduling.Select(truncated, truncated.Length - 1, out _, out _));
            truncated[0] = 0;
            Skip(truncated);
        }
    }
}
#endif
