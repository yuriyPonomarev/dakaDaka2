using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage), OrderLast = true)]
    public partial struct ChestOpenSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            foreach (var events in SystemAPI.Query<DynamicBuffer<InteractionDone>>())
            {
                for (int i = events.Length - 1; i >= 0; --i)
                {
                    var target = events[i].Target;
                    if (!SystemAPI.HasComponent<ChestState>(target)) continue;
                    SystemAPI.SetComponent(target, new ChestState { Open = true });
                    events.RemoveAt(i);
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    // Publish the post-transfer contents. A consumed pickup must never open a loot window.
    [UpdateInGroup(typeof(ItemStage), OrderLast = true), UpdateAfter(typeof(InventoryCommandSystem))]
    public partial struct LootSearchSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        private static bool Discovered(DynamicBuffer<SearchDiscovery> history, Entity viewer, ulong uid)
        {
            foreach (var entry in history)
                if (entry.Viewer == viewer && entry.Uid == uid) return true;
            return false;
        }

        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (focus, hold, access, found, shown, hp, actor) in SystemAPI.Query<RefRO<InteractionTarget>,
                         RefRO<HoldProgress>, RefRW<ContainerAccess>, DynamicBuffer<SearchProgress>, DynamicBuffer<RevealedAffix>, RefRO<Health>>().WithEntityAccess())
            {
                ref var view = ref access.ValueRW;
                var target = focus.ValueRO.Value;
                if (hp.ValueRO.Value <= 0 || !SystemAPI.HasComponent<ContainerInfo>(target) ||
                    SystemAPI.GetComponent<ContainerInfo>(target).Kind == ContainerKind.Bag ||
                    !SystemAPI.HasBuffer<InventoryItem>(target) ||
                    (SystemAPI.HasComponent<ChestState>(target) && !SystemAPI.GetComponent<ChestState>(target).Open))
                {
                    view = default;
                    found.Clear();
                    shown.Clear();
                    continue;
                }
                if (view.Target != target)
                {
                    view = default;
                    found.Clear();
                    shown.Clear();
                    if (!hold.ValueRO.Completed || hold.ValueRO.Target != target) continue;
                    var info = SystemAPI.GetComponent<ContainerInfo>(target);
                    view = new ContainerAccess { Kind = info.Kind, Number = info.Number, Target = target,
                        Width = info.Width, Height = info.Height, HasLoadout = info.HasLoadout };
                }
                if (hold.ValueRO.Completed && hold.ValueRO.Target == target)
                    view.Opened = hold.ValueRO.CompletedAt;
                view.Version = SystemAPI.GetComponent<InventoryVersion>(target).Value;
                var items = SystemAPI.GetBuffer<InventoryItem>(target);
                var history = view.Kind == ContainerKind.Ground ? default : SystemAPI.GetBuffer<SearchDiscovery>(target);
                for (int i = found.Length - 1; i >= 0; --i)
                    if (InventoryTransfer.Index(items, found[i].Uid) < 0)
                    {
                        for (int j = shown.Length-1; j >= 0; --j)
                            if (shown[j].Value.Uid == found[i].Uid) shown.RemoveAtSwapBack(j);
                        found.RemoveAt(i);
                    }

                bool waiting = false;
                foreach (var stack in items)
                {
                    int slot = 0;
                    while (slot < found.Length && found[slot].Uid != stack.Uid) ++slot;
                    if (slot == found.Length)
                    {
                        // Known stacks are visible even when an earlier, newly deposited stack is still hidden.
                        if (!history.IsCreated || !Discovered(history, actor, stack.Uid))
                        {
                            if (waiting) continue;
                            if (view.Searching != stack.Uid)
                            {
                                view.Searching = stack.Uid;
                                view.Next = now;
                                // Capture the viewer's speed at the start of each item. A gear change
                                // affects the next reveal without restarting this one or the opening hold.
                                if (view.Kind != ContainerKind.Ground && stack.SearchTicks > 0)
                                {
                                    float speed = SystemAPI.HasComponent<StatBlock>(actor)
                                        ? SystemAPI.GetComponent<StatBlock>(actor).SearchSpeed : 1f;
                                    if (!(speed > 0f) || !math.isfinite(speed)) speed = 1f;
                                    view.Next.Add((uint)math.max(1f, math.ceil(stack.SearchTicks / speed)));
                                }
                            }
                            if (view.Next.IsNewerThan(now)) { waiting = true; continue; }
                            view.Searching = 0;
                            if (history.IsCreated) history.Add(new SearchDiscovery { Viewer = actor, Uid = stack.Uid });
                        }
                        if (SystemAPI.HasBuffer<ItemAffix>(target))
                            foreach (var affix in SystemAPI.GetBufferLookup<ItemAffix>(true)[target])
                                if (affix.Uid == stack.Uid) shown.Add(new RevealedAffix { Value = affix });
                        found.Add(default);
                    }
                    found.ElementAt(slot) = new SearchProgress { Uid = stack.Uid, Item = stack.Item, Count = stack.Count,
                        Width = stack.Width, Height = stack.Height, X = stack.X, Y = stack.Y, Rarity = stack.Rarity };
                }
                if (!waiting) view.Searching = 0;
            }
        }
    }
}
