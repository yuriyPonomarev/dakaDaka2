using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Components
{
    public static class InventorySlots
    {
        public static int Index(DynamicBuffer<InventoryItem> items, ulong id)
        {
            for (int i = 0; i < items.Length; ++i) if (items[i].Uid == id) return i;
            return -1;
        }
    }

    public enum ContainerKind : byte { Bag, Chest, Corpse, Ground }
    public enum InventoryAction : byte { Move, Split, Merge, Swap, Take, Store, Equip, Belt, Use, Drop }
    public enum InventoryCode : byte
    {
        Applied, Duplicate, Throttled, Unauthorized, Stale, Missing, Unavailable, Occupied, Invalid, Exhausted
    }

    public struct ContainerInfo : IComponentData
    {
        [GhostField] public ContainerKind Kind;
        [GhostField] public int Width;
        [GhostField] public int Height;
        public uint Number;
        public bool HasLoadout;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct InventoryVersion : IComponentData
    {
        [GhostField] public uint Value;
    }

    // Only player bags are attached to a ghost. External containers use a per-viewer search projection.
    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct InventoryItem : IBufferElementData
    {
        [GhostField] public ulong Uid;
        [GhostField] public uint Item;
        [GhostField] public int Count;
        [GhostField] public int Limit;
        [GhostField] public int X;
        [GhostField] public int Y;
        [GhostField] public int Width;
        [GhostField] public int Height;
        [GhostField] public int Rarity;
        [GhostField] public int SearchTicks;
        [GhostField(SendData = false)] public ulong ProfileHigh, ProfileLow;
        [GhostField(SendData = false)] public int Magazine;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct ItemAffix : IBufferElementData
    {
        [GhostField] public ulong Uid;
        [GhostField] public uint Property;
        [GhostField] public int Stat;
        [GhostField] public float Value;
    }

    // Baked definitions and trusted loot producers only. RPCs never carry an item definition.
    [GhostComponent(PrefabType = GhostPrefabType.Server)]
    public struct LootGrant : IBufferElementData
    {
        public InventoryItem Stack;
        public FixedList128Bytes<ItemAffix> Properties;
        public bool Positioned;
        public ItemAffix Affix { set => Properties.Add(value); }
    }

    public struct ItemUid : IComponentData { public ulong Last, Reserved; }
    public struct BagDeparture : IBufferElementData { public Entity Actor; public int Player; }
    public struct RetainedBag : IComponentData { public int Player; }

    public struct InventoryRequest : IRpcCommand
    {
        public uint Sequence, Container, BagVersion, OtherVersion;
        public InventoryAction Action;
        public ulong Source, Target;
        public int X, Y, Amount;
    }
    public struct InventoryResult : IRpcCommand
    {
        public uint Sequence, BagVersion, OtherVersion;
        public InventoryCode Code;
    }
    public struct InventoryIntent : IBufferElementData
    {
        public Entity Connection, Actor;
        public InventoryRequest Request;
        public InventoryCode Validation;
    }
    public struct InventoryReply : IBufferElementData { public InventoryResult Result; }

    public struct Interactable : IComponentData { public float Reach; public int HoldTicks; }
    public struct InteractionTarget : IComponentData { public Entity Value; }
    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct HoldProgress : IComponentData
    {
        [GhostField] public int Ticks;
        // The container is server-only. Its marker number and the fallen actor's ghost identify the visible model.
        [GhostField] public uint FocusNumber;
        [GhostField] public Entity FocusBody;
        public Entity Target;
        public bool Completed;
        public NetworkTick CompletedAt;
    }
    public struct InteractionDone : IBufferElementData { public Entity Target; }
    public struct ChestState : IComponentData { [GhostField] public bool Open; }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct ContainerAccess : IComponentData
    {
        [GhostField] public uint Number;
        [GhostField] public ContainerKind Kind;
        [GhostField] public uint Version;
        [GhostField] public int Width;
        [GhostField] public int Height;
        [GhostField] public bool HasLoadout;
        [GhostField] public NetworkTick Opened;
        public Entity Target;
        public NetworkTick Next;
        public ulong Searching;
    }

    // Server-only on the chest or corpse. Its discoveries expire with the container on floor change.
    public struct SearchDiscovery : IBufferElementData
    {
        public Entity Viewer;
        public ulong Uid;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct RevealedAffix : IBufferElementData
    {
        // Exactly one ItemAffix, exposed only after this viewer finishes searching its stack.
        [GhostField] public ItemAffix Value;
    }

    [GhostComponent(OwnerSendType = SendToOwnerType.SendToOwner)]
    public struct SearchProgress : IBufferElementData
    {
        [GhostField] public ulong Uid;
        [GhostField] public uint Item;
        [GhostField] public int Count;
        [GhostField] public int X;
        [GhostField] public int Y;
        [GhostField] public int Width;
        [GhostField] public int Height;
        [GhostField] public int Rarity;
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)), UpdateAfter(typeof(AdmissionStage)), UpdateBefore(typeof(SpawnStage))]
    public partial class InteractionStage : ComponentSystemGroup { }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)), UpdateAfter(typeof(InteractionStage)), UpdateBefore(typeof(SpawnStage))]
    public partial class ItemStage : ComponentSystemGroup { }
}
