using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Components
{
    public struct EntryLoadout : IComponentData
    {
        public int Preset;
        public uint Weapon;
        public bool PreparedAmmo;
        public int Loaded, Reserve;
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

    public struct ActiveWeapon : IComponentData
    {
        [GhostField] public uint Item, Weapon;
        // Public appearance only. Instance ids, rolls and backpack contents stay owner-only.
        [GhostField] public uint Head, Chest, Legs, Back, Hands, Feet;
        [GhostField] public int Set;
    }

    public struct EquipmentRevision : IComponentData { public uint Version, Weapon; public bool Unshielded; }
    public struct WeaponRef : IComponentData { public BlobAssetReference<CombatProfile> Kit; public uint Id; }
    public struct GuardShapeRef : IComponentData { public BlobAssetReference<CombatProfile> Kit; public bool Shield; }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct ConsumableUse : IComponentData
    {
        [GhostField] public ulong Uid;
        [GhostField] public int Remaining;
        public NetworkTick Hurt;
        public uint Version;
    }
    public struct HealOverTime : IComponentData { public float Left; public int Ticks; }
    public struct UseOrder : IBufferElementData { public ulong Uid; public NetworkTick Hurt; public uint Version; }
    public struct UseDebit : IBufferElementData { public ulong Uid; }
}
