using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Entities;

namespace Emberdelve.Simulation.Items
{
    // One writer calls these operations on the server. Validate both sides before changing either one.
    internal static class InventoryTransfer
    {
        internal static int Index(DynamicBuffer<InventoryItem> items, ulong id)
        {
            for (int i = 0; i < items.Length; ++i) if (items[i].Uid == id) return i;
            return -1;
        }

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
                (grant.Affix.Property != 0 && stack.Count != 1)) return false;
            for (int y = 0; y < grid.Height; ++y)
            for (int x = 0; x < grid.Width; ++x)
            {
                if (!Free(grid, items, stack, x, y)) continue;
                stack.X = x;
                stack.Y = y;
                stack.Uid = id;
                items.Add(stack);
                if (grant.Affix.Property != 0)
                {
                    var affix = grant.Affix;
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
            if (Index(to, stack.Uid) >= 0 || HasAffixes(destAffixes, stack.Uid)) return InventoryCode.Invalid;
            if (!Free(destination,to,stack,cmd.X,cmd.Y)) return InventoryCode.Occupied;

            stack.X = cmd.X;
            stack.Y = cmd.Y;
            to.EnsureCapacity(to.Length + 1);
            destAffixes.EnsureCapacity(destAffixes.Length + sourceAffixes.Length);
            to.Add(stack);
            for (int i = 0; i < sourceAffixes.Length;)
            {
                if (sourceAffixes[i].Uid != stack.Uid) { ++i; continue; }
                destAffixes.Add(sourceAffixes[i]);
                sourceAffixes.RemoveAt(i);
            }
            from.RemoveAt(at);
            return InventoryCode.Applied;
        }
    }
}
