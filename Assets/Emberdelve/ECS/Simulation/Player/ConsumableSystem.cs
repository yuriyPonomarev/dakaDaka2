using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Simulation.Player
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage))]
    public partial struct ConsumableSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemRecipes>();

        public void OnUpdate(ref SystemState state)
        {
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (orders, use, heal, hp, items, version, actor) in SystemAPI.Query<DynamicBuffer<UseOrder>,
                         RefRW<ConsumableUse>, RefRW<HealOverTime>, RefRO<Health>, DynamicBuffer<InventoryItem>,
                         RefRO<InventoryVersion>>().WithAll<Simulate>().WithEntityAccess())
            {
                ref var channel = ref use.ValueRW;
                ref var hot = ref heal.ValueRW;
                if (!orders.IsEmpty)
                {
                    var order = orders[0];
                    orders.Clear();
                    int slot = InventorySlots.Index(items, order.Uid);
                    if (slot >= 0)
                        channel = new ConsumableUse { Uid = order.Uid, Hurt = order.Hurt, Version = order.Version,
                            Remaining = recipes.Book.Value.Lookup(items[slot].Item).Channel };
                }
                if (hp.ValueRO.Value <= 0) { channel = default; hot = default; continue; }
                if (channel.Uid != 0)
                {
                    int slot = InventorySlots.Index(items, channel.Uid);
                    if (slot < 0 || version.ValueRO.Value != channel.Version || hp.ValueRO.Hurt != channel.Hurt ||
                        hp.ValueRO.Value >= hp.ValueRO.Max) channel = default;
                    else if (--channel.Remaining <= 0)
                    {
                        var spec = recipes.Book.Value.Lookup(items[slot].Item);
                        SystemAPI.GetBuffer<UseDebit>(actor).Add(new UseDebit { Uid = channel.Uid });
                        hot = new HealOverTime { Left = spec.Heal, Ticks = math.max(1, spec.Duration) };
                        channel = default;
                    }
                }
                if (hot.Ticks <= 0) continue;
                float amount = hot.Left / hot.Ticks;
                hot.Left -= amount;
                --hot.Ticks;
                SystemAPI.GetBuffer<DamageEvent>(actor).Add(new DamageEvent { Amount = amount, Tick = now, Healing = true });
            }
        }
    }
}
