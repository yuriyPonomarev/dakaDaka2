using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Entities;

namespace Emberdelve.Simulation.Items
{
    // One writer calls these operations on the server. Validate both sides before changing either one.
    internal static class InventoryTransfer
    {
        internal static int Index(DynamicBuffer<InventoryItem> items, ulong id) => InventorySlots.Index(items, id);

        private static bool HasAffixes(DynamicBuffer<ItemAffix> properties, ulong id)
        {
            foreach (var affix in properties) if (affix.Uid == id) return true;
            return false;
        }

        private static bool Free(in ContainerInfo grid, DynamicBuffer<InventoryItem> items,
            in InventoryItem stack, int x, int y, int ignore = -1, int partner = -1)
        {
            if (!InventoryGridRules.Fits(grid.Width,grid.Height,x,y,stack.Width,stack.Height)) return false;
            for (int i = 0; i < items.Length; ++i)
            {
                if (i == ignore || i == partner) continue;
                var occupied = items[i];
                if (occupied.X < 0 || occupied.X >= grid.Width) continue;
                if (InventoryGridRules.Overlap(x,y,stack.Width,stack.Height,
                    occupied.X,occupied.Y,occupied.Width,occupied.Height)) return false;
            }
            return true;
        }

        internal static bool Grant(in ContainerInfo grid, DynamicBuffer<InventoryItem> items,
            DynamicBuffer<ItemAffix> properties, in LootGrant grant, ulong id)
        {
            var stack = grant.Stack;
            if (id == 0 || stack.Item == 0 || stack.Count < 1 || stack.Count > stack.Limit ||
                (!grant.Properties.IsEmpty && stack.Count != 1)) return false;
            for (int y = grant.Positioned ? stack.Y : 0; y < (grant.Positioned ? stack.Y + 1 : grid.Height); ++y)
            for (int x = grant.Positioned ? stack.X : 0; x < (grant.Positioned ? stack.X + 1 : grid.Width); ++x)
            {
                if (grant.Positioned && (x < 0 || x >= grid.Width))
                {
                    if (grid.Kind != ContainerKind.Bag) return false;
                    foreach (var existing in items) if (existing.X == x && existing.Y == y) return false;
                }
                else if (!Free(grid, items, stack, x, y)) continue;
                stack.X = x;
                stack.Y = y;
                stack.Uid = id;
                items.Add(stack);
                foreach (var property in grant.Properties)
                {
                    var affix = property;
                    affix.Uid = id;
                    properties.Add(affix);
                }
                return true;
            }
            return false;
        }

        internal static InventoryCode Within(in InventoryRequest cmd, in ContainerInfo grid,
            DynamicBuffer<InventoryItem> items, DynamicBuffer<ItemAffix> properties, ulong splitUid)
        {
            if (cmd.Container != 0 || cmd.OtherVersion != 0 || cmd.Source == 0 ||
                (cmd.Action != InventoryAction.Split && cmd.Amount != 0)) return InventoryCode.Invalid;
            int from = Index(items, cmd.Source);
            if (from < 0) return InventoryCode.Missing;
            var a = items[from];
            if ((a.X < 0 || a.X >= grid.Width) && cmd.Action != InventoryAction.Move) return InventoryCode.Invalid;
            if (cmd.Action == InventoryAction.Move || cmd.Action == InventoryAction.Split)
            {
                if (cmd.Target != 0) return InventoryCode.Invalid;
                bool split = cmd.Action == InventoryAction.Split;
                if (split && (cmd.Amount <= 0 || cmd.Amount >= a.Count || HasAffixes(properties,a.Uid)))
                    return InventoryCode.Invalid;
                if (!Free(grid, items, a, cmd.X, cmd.Y, split ? -1 : from)) return InventoryCode.Occupied;
                a.X = cmd.X;
                a.Y = cmd.Y;
                if (split)
                {
                    if (splitUid == 0) return InventoryCode.Exhausted;
                    a.Uid = splitUid;
                    a.Count = cmd.Amount;
                    items.Add(a);
                    items.ElementAt(from).Count -= cmd.Amount;
                }
                else items[from] = a;
                return InventoryCode.Applied;
            }
            if (cmd.Source == cmd.Target || cmd.Target == 0) return InventoryCode.Invalid;
            int to = Index(items,cmd.Target);
            if (to < 0) return InventoryCode.Missing;
            var b = items[to];
            if (b.X < 0 || b.X >= grid.Width) return InventoryCode.Invalid;
            if (cmd.X != b.X || cmd.Y != b.Y) return InventoryCode.Stale;
            if (cmd.Action == InventoryAction.Merge)
            {
                if (a.Item != b.Item || a.Limit != b.Limit || a.Rarity != b.Rarity ||
                    HasAffixes(properties,a.Uid) || HasAffixes(properties,b.Uid)) return InventoryCode.Invalid;
                int units = InventoryGridRules.MergeAmount(a.Count,b.Count,b.Limit);
                if (units == 0) return InventoryCode.Occupied;
                items.ElementAt(to).Count += units;
                if (units == a.Count) items.RemoveAt(from);
                else items.ElementAt(from).Count -= units;
                return InventoryCode.Applied;
            }
            if (cmd.Action != InventoryAction.Swap) return InventoryCode.Invalid;
            if (!Free(grid,items,a,b.X,b.Y,from,to) || !Free(grid,items,b,a.X,a.Y,from,to) ||
                InventoryGridRules.Overlap(b.X,b.Y,a.Width,a.Height,a.X,a.Y,b.Width,b.Height))
                return InventoryCode.Occupied;
            (a.X,b.X) = (b.X,a.X);
            (a.Y,b.Y) = (b.Y,a.Y);
            items[from] = a;
            items[to] = b;
            return InventoryCode.Applied;
        }

        internal static InventoryCode Transfer(in InventoryRequest cmd, in ContainerInfo destination,
            DynamicBuffer<InventoryItem> from, DynamicBuffer<ItemAffix> sourceAffixes,
            DynamicBuffer<InventoryItem> to, DynamicBuffer<ItemAffix> destAffixes)
        {
            if (cmd.Source == 0 || cmd.Target != 0 || cmd.Amount != 0) return InventoryCode.Invalid;
            int at = Index(from,cmd.Source);
            if (at < 0) return InventoryCode.Missing;
            var stack = from[at];
            if (stack.X < 0) return InventoryCode.Invalid;
            if (Index(to, stack.Uid) >= 0 || HasAffixes(destAffixes, stack.Uid)) return InventoryCode.Invalid;
            int x = cmd.X, y = cmd.Y;
            if (x == -1 && y == -1)
            {
                for (int slot = 0; slot < destination.Width * destination.Height; ++slot)
                    if (Free(destination, to, stack, slot % destination.Width, slot / destination.Width))
                    {
                        x = slot % destination.Width;
                        y = slot / destination.Width;
                        break;
                    }
            }
            if (!Free(destination,to,stack,x,y)) return InventoryCode.Occupied;
            stack.X = x;
            stack.Y = y;
            to.EnsureCapacity(to.Length + 1);
            destAffixes.EnsureCapacity(destAffixes.Length + sourceAffixes.Length);
            to.Add(stack);
            MoveAffixes(stack.Uid, sourceAffixes, destAffixes);
            from.RemoveAt(at);
            return InventoryCode.Applied;
        }

        internal static void MoveAffixes(ulong uid, DynamicBuffer<ItemAffix> source, DynamicBuffer<ItemAffix> destination)
        {
            for (int i = 0; i < source.Length;)
            {
                if (source[i].Uid != uid) { ++i; continue; }
                destination.Add(source[i]);
                source.RemoveAt(i);
            }
        }

        internal static InventoryCode Assign(in InventoryRequest cmd, in ContainerInfo bag,
            DynamicBuffer<InventoryItem> items, ref ItemBook book)
        {
            int at = Index(items, cmd.Source);
            if (at < 0) return InventoryCode.Missing;
            if (cmd.Target != 0 || cmd.Container != 0 || cmd.OtherVersion != 0 || cmd.Amount != 0) return InventoryCode.Invalid;
            var item = items[at];
            var spec = book.Lookup(item.Item);
            if (cmd.Action == InventoryAction.Belt)
            {
                if (cmd.X < 0 || cmd.X >= 6 || spec.BeltLimit < item.Count) return InventoryCode.Invalid;
                item.X = bag.Width + cmd.X;
                item.Y = 0;
            }
            else
            {
                int slot = cmd.X == 0 ? spec.Slot : cmd.X;
                bool accepts = spec.Slot == slot || (spec.Slot == 10 && slot == 11) ||
                    (spec.Slot == 1 && slot == 12) || (spec.Slot == 2 && slot == 13);
                if (slot < 1 || slot > 13 || !accepts || item.Count != 1) return InventoryCode.Invalid;
                item.X = -1;
                item.Y = slot;
            }
            foreach (var other in items)
                if (item.X == other.X && item.Y == other.Y) return InventoryCode.Occupied;
            items[at] = item;
            return InventoryCode.Applied;
        }
    }
}
