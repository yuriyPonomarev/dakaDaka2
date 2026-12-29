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
                    if (grid.Kind != ContainerKind.Bag && !grid.HasLoadout) return false;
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

        private static bool CanStack(in InventoryItem row, DynamicBuffer<ItemAffix> properties) =>
            row.Limit > 1 && row.ProfileHigh == 0 && row.ProfileLow == 0 && row.Magazine == 0 &&
            !HasAffixes(properties,row.Uid);

        // Automatic Take tops up ordinary stacks, including compatible belt pockets.
        // An explicit drag only merges at the requested bag origin.
        private static void FillStacks(ref InventoryItem incoming, in ContainerInfo bag,
            DynamicBuffer<InventoryItem> items, DynamicBuffer<ItemAffix> properties,
            int x, int y, int beltLimit)
        {
            bool automatic = x == -1 && y == -1;
            for (int i = 0; i < items.Length && incoming.Count > 0; ++i)
            {
                var other = items[i];
                if (other.X < 0 || (!automatic && (other.X != x || other.Y != y)) ||
                    other.Item != incoming.Item || other.Rarity != incoming.Rarity ||
                    other.Limit != incoming.Limit || !CanStack(other,properties)) continue;
                int limit = other.X < bag.Width ? other.Limit : System.Math.Min(other.Limit,beltLimit);
                int units = InventoryGridRules.MergeAmount(incoming.Count,other.Count,limit);
                if (units == 0) continue;
                items.ElementAt(i).Count += units;
                incoming.Count -= units;
            }
        }

        internal static InventoryCode Transfer(in InventoryRequest cmd, in ContainerInfo destination,
            DynamicBuffer<InventoryItem> from, DynamicBuffer<ItemAffix> sourceAffixes,
            DynamicBuffer<InventoryItem> to, DynamicBuffer<ItemAffix> destAffixes, ItemRecipes recipes = default)
        {
            if (cmd.Source == 0 || cmd.Target != 0 || cmd.Amount != 0) return InventoryCode.Invalid;
            int at = Index(from,cmd.Source);
            if (at < 0) return InventoryCode.Missing;
            var stack = from[at];
            if (stack.X < 0 && cmd.Action != InventoryAction.Take) return InventoryCode.Invalid;
            if (Index(to, stack.Uid) >= 0 || HasAffixes(destAffixes, stack.Uid)) return InventoryCode.Invalid;
            to.EnsureCapacity(to.Length + 1);
            destAffixes.EnsureCapacity(destAffixes.Length + sourceAffixes.Length);
            int x = cmd.X, y = cmd.Y;
            // Take uses native slot coordinates. (-1,-1) requests automatic placement.
            bool wear = x == -1 && y > 0;
            bool belt = x >= destination.Width && y == 0;
            if (cmd.Action == InventoryAction.Take && (wear || belt))
            {
                if (destination.Kind != ContainerKind.Bag || !recipes.Book.IsCreated) return InventoryCode.Invalid;
                var code = AssignSlot(wear ? InventoryAction.Equip : InventoryAction.Belt, wear ? y : x - destination.Width,
                    destination, to, destAffixes, ref recipes.Book.Value, -1, stack);
                if (code != InventoryCode.Applied) return code;
            }
            else
            {
                if (cmd.Action == InventoryAction.Take && CanStack(stack,sourceAffixes))
                {
                    int beltLimit = recipes.Book.IsCreated ? recipes.Book.Value.Lookup(stack.Item).BeltLimit : 0;
                    FillStacks(ref stack,destination,to,destAffixes,x,y,beltLimit);
                    if (stack.Count == 0)
                    {
                        from.RemoveAt(at);
                        return InventoryCode.Applied;
                    }
                }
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
                if (!Free(destination,to,stack,x,y))
                {
                    // A partial pickup is committed. Keep the excess at its original
                    // location and UID so the next search shows exactly what remains.
                    if (stack.Count == from[at].Count) return InventoryCode.Occupied;
                    from.ElementAt(at).Count = stack.Count;
                    return InventoryCode.Applied;
                }
                stack.X = x;
                stack.Y = y;
                to.Add(stack);
            }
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

        private static int Worn(DynamicBuffer<InventoryItem> items, int slot)
        {
            for (int i = 0; i < items.Length; ++i)
                if (items[i].X == -1 && items[i].Y == slot) return i;
            return -1;
        }

        // Try the vacated footprint first. Check both displaced items together before writing
        // either one, including when a two-handed weapon also pushes a shield into the bag.
        private static bool Place(in ContainerInfo bag, DynamicBuffer<InventoryItem> items, int from,
            ref InventoryItem previous, ref InventoryItem shield)
        {
            int cells = bag.Width * bag.Height;
            var incoming = from >= 0 ? items[from] : default;
            for (int p = -1; p < (previous.Uid == 0 ? 0 : cells); ++p)
            {
                if (previous.Uid != 0)
                {
                    if (p < 0 && from < 0) continue; // An external item vacates no local cells.
                    previous.X = p < 0 ? incoming.X : p % bag.Width;
                    previous.Y = p < 0 ? incoming.Y : p / bag.Width;
                    if (!Free(bag,items,previous,previous.X,previous.Y,from)) continue;
                }
                if (shield.Uid == 0) return true;
                for (int s = 0; s < cells; ++s)
                {
                    shield.X = s % bag.Width;
                    shield.Y = s / bag.Width;
                    if (previous.Uid != 0 && InventoryGridRules.Overlap(previous.X,previous.Y,previous.Width,
                            previous.Height,shield.X,shield.Y,shield.Width,shield.Height)) continue;
                    if (Free(bag,items,shield,shield.X,shield.Y,from)) return true;
                }
            }
            return false;
        }

        internal static InventoryCode Assign(in InventoryRequest cmd, in ContainerInfo bag,
            DynamicBuffer<InventoryItem> items, DynamicBuffer<ItemAffix> properties, ref ItemBook book)
        {
            int at = Index(items, cmd.Source);
            if (at < 0) return InventoryCode.Missing;
            if (cmd.Target != 0 || cmd.Container != 0 || cmd.OtherVersion != 0 || cmd.Amount != 0) return InventoryCode.Invalid;
            return AssignSlot(cmd.Action, cmd.X, bag, items, properties, ref book, at, items[at]);
        }

        // at == -1 for a revealed external item. Validate displacement before moving any
        // gear. A failed transfer leaves both inventories, their versions and affixes intact.
        private static InventoryCode AssignSlot(InventoryAction action, int requested, in ContainerInfo bag,
            DynamicBuffer<InventoryItem> items, DynamicBuffer<ItemAffix> properties, ref ItemBook book,
            int at, InventoryItem item)
        {
            var spec = book.Lookup(item.Item);
            if (action == InventoryAction.Belt)
            {
                if (requested < 0 || requested >= 6 || spec.BeltLimit < item.Count) return InventoryCode.Invalid;
                item.X = bag.Width + requested;
                item.Y = 0;
                for (int i = 0; i < items.Length; ++i)
                {
                    var other = items[i];
                    if (item.X != other.X || item.Y != other.Y) continue;
                    if (at < 0 || at == i || item.Item != other.Item || item.Rarity != other.Rarity ||
                        item.ProfileLow != 0 || item.ProfileHigh != 0 || other.ProfileLow != 0 || other.ProfileHigh != 0 ||
                        HasAffixes(properties,item.Uid) || HasAffixes(properties,other.Uid)) return InventoryCode.Occupied;
                    int units = InventoryGridRules.MergeAmount(item.Count,other.Count,spec.BeltLimit);
                    if (units == 0) return InventoryCode.Occupied;
                    items.ElementAt(i).Count += units;
                    if (units == item.Count) items.RemoveAt(at);
                    else items.ElementAt(at).Count -= units;
                    return InventoryCode.Applied;
                }
            }
            else
            {
                int slot = requested == 0 ? spec.Slot : requested;
                if (requested == 0 && (slot == 10 || slot == 11))
                {
                    slot = Worn(items,10) < 0 ? 10 : 11;
                    if (Worn(items,slot) >= 0) return InventoryCode.Occupied;
                }
                bool accepts = spec.Slot == slot || ((spec.Slot == 10 || spec.Slot == 11) && (slot == 10 || slot == 11)) ||
                    (spec.Slot == 1 && slot == 12) || (spec.Slot == 2 && slot == 13);
                if (slot < 1 || slot > 13 || !accepts || item.Count != 1) return InventoryCode.Invalid;
                int old = Worn(items,slot);
                if (old >= 0 && old == at) return InventoryCode.Occupied;
                if (spec.Slot == 2)
                {
                    int main = Worn(items,slot - 1);
                    if (main >= 0 && book.Lookup(items[main].Item).TwoHanded) return InventoryCode.Unavailable;
                }
                int off = spec.TwoHanded ? Worn(items,slot + 1) : -1;
                var previous = old >= 0 ? items[old] : default;
                var shield = off >= 0 ? items[off] : default;
                bool swap = at >= 0 && old >= 0 && item.X == -1;
                if (swap)
                {
                    if (book.Lookup(previous.Item).TwoHanded && Worn(items,item.Y + 1) >= 0)
                        return InventoryCode.Unavailable;
                    previous.X = -1;
                    previous.Y = item.Y;
                }
                var displaced = swap ? default : previous;
                if ((old >= 0 || off >= 0) && !Place(bag,items,at,ref displaced,ref shield))
                    return InventoryCode.Occupied;
                if (old >= 0) items[old] = swap ? previous : displaced;
                if (off >= 0) items[off] = shield;
                item.X = -1;
                item.Y = slot;
            }
            if (at < 0) items.Add(item);
            else items[at] = item;
            return InventoryCode.Applied;
        }
    }
}
