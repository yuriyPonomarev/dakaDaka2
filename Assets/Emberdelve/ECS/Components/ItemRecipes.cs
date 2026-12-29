using Unity.Collections;
using Unity.Entities;
using Unity.Physics;

namespace Emberdelve.Components
{
    // Baked once per room. Item keys are stable content keys, never stack identities.
    public struct ItemRecipes : IComponentData
    {
        public BlobAssetReference<ItemBook> Book;
    }

    public struct ItemShapes : IComponentData
    {
        public BlobAssetReference<Collider> Chest, Parcel;
    }

    public struct ItemBook
    {
        public BlobArray<ItemSpec> Items;
        public BlobArray<DropTable> Tables;
        // Kept parallel to Items so an ItemSpec can still be returned by value.
        public BlobArray<BlobArray<DropProperty>> RivalProperties;
        public BlobArray<int> Search;
        public int ChestTable, EnemyTable;
        public uint Arrow, Bolt;

        public readonly bool IsAmmo(uint id) => id != 0 && (id == Arrow || id == Bolt);

        public ItemSpec Lookup(uint id)
        {
            int lo = 0, hi = Items.Length - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                var row = Items[mid];
                if (row.Stack.Item == id) return row;
                if (row.Stack.Item < id) lo = mid + 1;
                else hi = mid - 1;
            }
            return default;
        }
    }

    public struct ItemSpec
    {
        public FixedString128Bytes Name, Key;
        public InventoryItem Stack;
        public StatModifier Bonus;
        public Stats.AttributeBonuses Attributes;
        public int Slot, BeltLimit, Heal, Channel, Duration;
        public uint Weapon;
        public bool TwoHanded;
        public bool Bandage;
    }

    public struct DropTable
    {
        public int Rolls, Empty, Weight;
        public bool First;
        public BlobArray<DropEntry> Entries;
        public BlobArray<int> Ladder;
        public BlobArray<int> Counts;
    }

    public struct DropEntry
    {
        public InventoryItem Stack;
        public int Copies, Weight, Min, Max;
        public bool Gear;
        public BlobArray<DropProperty> Properties;
    }

    public struct DropProperty
    {
        public uint Id;
        public int Stat;
        public double Weight, Min, Step;
        public long Points;
    }

    public enum LootSource : uint { Chest = 1, Monster, Rival }

    public struct LootRoll : IComponentData
    {
        public int Table;
        public ulong Seed;

        // Same independent SplitMix64 forks, bounded integer rejection and 53-bit tickets as DeterministicRng.
        public struct Stream
        {
            private const ulong Step = 0x9E3779B97F4A7C15UL;
            private ulong state;
            public Stream(ulong seed, ulong channel) => state = Fork(seed, channel);
            internal static ulong Fork(ulong seed, ulong channel) =>
                Mix(unchecked(Mix(seed ^ Step) + channel + Step));
            private static ulong Mix(ulong x)
            {
                unchecked
                {
                    x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                    x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                    return x ^ (x >> 31);
                }
            }
            private ulong Bits() => Mix(unchecked(state += Step));
            internal double Fraction() => (Bits() >> 11) * (1.0 / 9007199254740992.0);
            public int Next(int count)
            {
                if (count <= 1) return 0;
                ulong bound = (uint)count, threshold = unchecked(0UL - bound) % bound;
                ulong bits;
                do { bits = Bits(); } while (bits < threshold);
                return (int)(bits % bound);
            }
        }

        // A room number or a monster spawn index can recur on the next floor.
        // Generate each roll independently of search order, player count and frame time.
        public static ulong SourceSeed(ulong raid, int floor, LootSource source, int id) =>
            Stream.Fork(Stream.Fork(raid, ((ulong)(uint)floor << 32) | (uint)source), unchecked((uint)id));

        public static LootGrant RollRivalGear(ref ItemBook book, int index, ulong seed)
        {
            ref var table = ref book.Tables[book.ChestTable];
            var tier = new Stream(seed, 4);
            var affix = new Stream(seed, 2);
            var grant = new LootGrant { Stack = book.Items[index].Stack };
            grant.Stack.Rarity = Rarity(ref table, ref tier);
            grant.Stack.SearchTicks = book.Search[grant.Stack.Rarity];
            Properties(ref book.RivalProperties[index], table.Counts[grant.Stack.Rarity], ref affix, ref grant);
            return grant;
        }

        public static int Rarity(ref DropTable table, ref Stream tier)
        {
            int ticket = tier.Next(table.Weight);
            for (int r = 0; r < table.Ladder.Length; ++r)
                if ((ticket -= table.Ladder[r]) < 0) return r;
            throw new System.InvalidOperationException("Invalid loot rarity ladder");
        }

        public static void Properties(ref BlobArray<DropProperty> pool, int count, ref Stream stream, ref LootGrant grant)
        {
            ulong used = 0;
            for (int draw = 0; draw < count; ++draw)
            {
                double total = 0;
                for (int i = 0; i < pool.Length; ++i)
                    if ((used & (1UL << i)) == 0) total += pool[i].Weight;
                double ticket = stream.Fraction() * total, sum = 0;
                int pick = -1;
                for (int i = 0; i < pool.Length; ++i)
                {
                    if ((used & (1UL << i)) != 0) continue;
                    pick = i;
                    if ((sum += pool[i].Weight) > ticket) break;
                }
                used |= 1UL << pick;
                var prop = pool[pick];
                long point = prop.Points <= int.MaxValue ? stream.Next((int)prop.Points)
                    : System.Math.Min(prop.Points - 1, (long)(stream.Fraction() * prop.Points));
                grant.Properties.Add(new ItemAffix { Property = prop.Id, Stat = prop.Stat,
                    Value = (float)(prop.Min + point * prop.Step) });
            }
        }
    }
}
