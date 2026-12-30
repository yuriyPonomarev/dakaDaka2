using System;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using UnityEngine;

namespace Emberdelve.Items
{
    public interface IBagItem : IItemDescription
    {
        Guid Uid { get; }
    }

    public readonly struct BagEntry
    {
        public readonly IItemCard Item;
        public readonly IBagItem Instance;
        public readonly int Count;
        public readonly Vector2Int Origin, Size;
        public readonly ulong StackId;

        public BagEntry(IItemCard item, IBagItem instance, int count, Vector2Int origin, Vector2Int size, ulong stackId)
        {
            Item = item;
            Instance = instance;
            Count = count;
            Origin = origin;
            Size = size;
            StackId = stackId;
        }
    }

    public interface IBagView
    {
        int GridWidth { get; }
        int GridHeight { get; }
        int Capacity { get; }
        int UsedCells { get; }
        int FreeCells { get; }
        int CarriedValue { get; }
        ulong Revision { get; }
        int StackCount { get; }
        BagEntry EntryAt(int index);
        bool TryGetStack(ulong id, out BagEntry entry);
        bool TryGetBeltStack(int slot, out BagEntry entry);
        Vector2Int BeltCell(int slot);
        bool IsBeltCell(Vector2Int cell);
        bool IsCellOccupied(Vector2Int cell);
        bool CanPlaceItem(IItemCard item, int count, Vector2Int cell);
        bool HoldsInstanceUid(Guid uid);
        int IndexAtCell(Vector2Int cell);
        int IndexOfItem(IItemCard item);
        int IndexOfStack(ulong stack);
        Vector2Int FindFreeOrigin(Vector2Int size);
        bool RequestQuickStack(ulong stack, out string reason);
        bool TryAssign(int slot, ulong stack, out string reason);
        IInventoryAuthority CommandAuthority { get; }
    }

    public interface IWornView
    {
        int FilledCount { get; }
        IItemCard Equipped(EquipmentSlot slot);
        IBagItem EquippedInstance(EquipmentSlot slot);
        bool HoldsUid(Guid uid);
        bool IsEquipped(IItemCard item);
        bool TryChooseSlot(IItemCard item, EquipmentSlot requested, out EquipmentSlot slot, out string reason);
    }

    public interface IAssignmentWheel
    {
        bool WheelOpen { get; }
        bool OpenAssignmentWheel(int group, ulong stack);
    }

    public interface IBagOwner : IInspectionStats, ICharacterSheetSource
    {
        int PlayerId { get; }
        bool IsAlive { get; }
        bool IsExtracted { get; }
        IPreviewControls Input { get; }
        IAssignmentWheel Wheel { get; }
        IBagView Inventory { get; }
        IWornView Equipment { get; }
    }

    public interface IBagSession
    {
        RunState State { get; }
        RunState LocalPlayerState { get; }
        IBagOwner Player { get; }
        IBagView Inventory { get; }
        void SetInventoryOpen(bool open);
    }
}
