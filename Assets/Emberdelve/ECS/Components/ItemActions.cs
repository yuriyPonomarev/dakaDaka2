using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Components
{
    public struct EntryLoadout : IComponentData
    {
        public int Preset, Set;
        public uint Weapon;
        public bool PreparedAmmo;
        public int Loaded;
        public ulong MagazineUid;
        // The reserve is a projection of this ammunition's stacks. Only the weapon owns loaded rounds.
        public uint AmmoItem;

        public readonly int CountAmmo(DynamicBuffer<InventoryItem> bag)
        {
            if (AmmoItem == 0) return 0;
            int units = 0;
            foreach (var stack in bag)
                if (stack.Item == AmmoItem && stack.X >= 0) units += stack.Count;
            return units;
        }

        // Called once by the server on the completion tick. Repeated input, interrupted
        // reloads and prediction replays must never remove an extra item from the bag.
        public readonly int ReserveAmmo(DynamicBuffer<InventoryItem> bag, DynamicBuffer<UseDebit> debits, int wanted)
        {
            if (AmmoItem == 0 || MagazineUid == 0 || InventorySlots.Index(bag, MagazineUid) < 0) return 0;
            int taken = 0;
            for (int i = bag.Length - 1; i >= 0 && taken < wanted; --i)
            {
                var stack = bag[i];
                if (stack.Item != AmmoItem || stack.X < 0) continue;
                int units = math.min(stack.Count, wanted - taken);
                if (units <= 0) continue;
                debits.Add(new UseDebit { Uid = stack.Uid, Rounds = units });
                taken += units;
            }
            return taken;
        }
    }

    public struct LootRoom : IComponentData { public ulong Seed; public uint Serial; }
    // The item and its affixes already belong to this temporary entity.
    public struct PendingDrop : IComponentData { public float3 Position; }
    public struct ItemPlacement : IComponentData { public float3 Position; }
    public struct CorpseOwner : IComponentData { public int Player; public Entity Actor; }
    public struct CorpseTag : IComponentData { }
    public struct CorpseCreated : IComponentData { }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct NearbyLoot : IBufferElementData
    {
        [GhostField] public uint Number;
        // A loose pickup is visible before interaction. Container contents remain private.
        [GhostField] public uint GroundModel;
        [GhostField] public ContainerKind Kind;
        [GhostField(Quantization = 100)] public float3 Position;
        [GhostField] public bool Open;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct EquipmentSlotRef : IBufferElementData
    {
        [GhostField] public int Slot;
        [GhostField] public ulong Uid;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct BeltSlot : IBufferElementData
    {
        [GhostField] public int Slot;
        [GhostField] public ulong Uid;
    }

    // Prefab-local immutable lookup. The server and predicting client select the same
    // profile by replicated weapon ID. Class attributes and skills belong to the wearer.
    [InternalBufferCapacity(0)]
    public struct EquippableKit : IBufferElementData
    {
        public uint Weapon;
        public bool Ranged;
        public SliceLoadout Visual;
        public BlobAssetReference<CombatProfile> Value;

        public static bool TryFind(DynamicBuffer<EquippableKit> kits, uint weapon, out EquippableKit kit)
        {
            foreach (var row in kits)
                if (row.Weapon == weapon || (weapon == 0 && row.Visual == SliceLoadout.Fists))
                {
                    kit = row;
                    return true;
                }
            kit = default;
            return false;
        }
    }

    public struct ActiveWeapon : IComponentData
    {
        [GhostField] public uint Item, Weapon;
        [GhostField] public uint First, Second;
        [GhostField] public bool Equipped, FirstShield, SecondShield;
        public readonly uint WeaponAt(int set) => set == 1 ? Second : First;
        public readonly bool ShieldAt(int set) => set == 1 ? SecondShield : FirstShield;
        // Public appearance only. Instance ids, rolls and backpack contents stay owner-only.
        [GhostField] public uint Head, Chest, Legs, Back, Hands, Feet;
        [GhostField] public int Set;
    }

    public struct EquipmentRevision : IComponentData
    {
        public uint Version;
        public ulong MainUid, BeltWeapon;
        public ActiveWeapon Current;
        public bool Unshielded, BeltPending;
    }
    public struct GuardShapeRef : IComponentData { public BlobAssetReference<CombatProfile> Kit; public bool Shield; }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct ConsumableUse : IComponentData
    {
        [GhostField] public ulong Uid;
        [GhostField] public int Remaining;
        public NetworkTick Hurt;
        public uint Weapon;
        public int Set;
        public bool Unshielded;
    }

    // Observers see the prop and its clock. Stack identity stays with the owner.
    public struct UtilityAppearance : IComponentData
    {
        [GhostField] public uint Item;
        [GhostField] public NetworkTick Start;
        [GhostField] public int Duration;
        [GhostField] public bool Interruptible;
    }

    [InternalBufferCapacity(3)]
    public struct HealOverTime : IBufferElementData { public float Left; public int Ticks; }
    public struct UseOrder : IBufferElementData { public ulong Uid; public NetworkTick Hurt; public uint Version; }
    public struct UseDebit : IBufferElementData
    {
        public ulong Uid;
        // A reload reserves one or more units on a specific stack. Other uses consume one.
        public int Rounds;
    }

    // The authoritative floor receives a grant after a shot hits a supporting surface.
    public struct RecoveredRound : IBufferElementData
    {
        public float3 Position;
        public InventoryItem Stack;
    }
}
