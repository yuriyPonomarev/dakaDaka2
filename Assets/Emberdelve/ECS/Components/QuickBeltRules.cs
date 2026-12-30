using UnityEngine;

namespace Emberdelve.Items
{
    public interface IBeltItem
    {
        bool IsHealingItem { get; }
        bool IsTorch { get; }
        int StackLimitForFootprint { get; }
    }

    /// <summary>Physical utility pockets use reserved cells beside the bag grid; each holds one stack.</summary>
    public static class QuickBeltRules
    {
        public const int SlotCount = LoadoutSnapshot.BeltSlotCount;
        public static bool IsUsable(Emberdelve.Data.IItemCard item) =>
            item != null && (item.healAmount > 0 || item.ammoGrant > 0 || CanStore(item));
        public static Vector2Int Cell(int slot, int bagWidth) => slot >= 0 && slot < SlotCount
            ? new Vector2Int(bagWidth + slot, 0) : new Vector2Int(-1, -1);
        public static bool TryGetSlot(Vector2Int cell, int bagWidth, out int slot)
        {
            slot = cell.x - bagWidth;
            return bagWidth > 0 && cell.y == 0 && slot >= 0 && slot < SlotCount;
        }
        public static bool CanStore(IBeltItem item) => item != null && (item.IsHealingItem || item.IsTorch);
        public static int StackLimit(IBeltItem item) => !CanStore(item) ? 0 :
            Mathf.Min(item.StackLimitForFootprint, item.IsHealingItem ? 5 : 1);
    }
}
