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
        public BlobArray<int> Search;
        public int ChestTable, EnemyTable;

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

    public struct LootRoll : IComponentData { public int Table; public ulong Seed; }
}
