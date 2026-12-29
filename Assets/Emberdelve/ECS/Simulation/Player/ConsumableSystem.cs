using Emberdelve.Components;
using Emberdelve.Items;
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
            foreach (var (orders, use, heals, hp, items, appearance, actor) in SystemAPI.Query<DynamicBuffer<UseOrder>,
                         RefRW<ConsumableUse>, DynamicBuffer<HealOverTime>, RefRO<Health>, DynamicBuffer<InventoryItem>,
                         RefRW<UtilityAppearance>>().WithAll<Simulate>().WithEntityAccess())
            {
                if (use.ValueRO.Uid == 0 && orders.IsEmpty && heals.IsEmpty) continue;
                ref var channel = ref use.ValueRW;
                if (hp.ValueRO.Value <= 0)
                {
                    orders.Clear();
                    channel = default;
                    appearance.ValueRW = default;
                    heals.Clear();
                    continue;
                }

                if (!orders.IsEmpty || channel.Uid != 0)
                {
                    var weapon = SystemAPI.GetComponent<WeaponState>(actor);
                    bool busy = weapon.Phase != AttackPhase.Idle ||
                        SystemAPI.GetComponent<DrawState>(actor).Start.IsValid ||
                        SystemAPI.GetComponent<AmmoState>(actor).ReloadEnd.IsValid;
                    ref var visual = ref appearance.ValueRW;
                    if (!orders.IsEmpty)
                    {
                        var order = orders[0];
                        orders.Clear();
                        int at = InventorySlots.Index(items, order.Uid);
                        if (!busy && at >= 0 && SystemAPI.GetComponent<InventoryVersion>(actor).Value == order.Version)
                        {
                            uint item = items[at].Item;
                            var spec = recipes.Book.Value.Lookup(item);
                            channel = new ConsumableUse { Uid = order.Uid, Hurt = order.Hurt, Remaining = spec.Channel,
                                Weapon = weapon.Weapon, Set = weapon.Set, Unshielded = weapon.Unshielded };
                            visual = new UtilityAppearance { Item = item, Start = now, Duration = spec.Channel,
                                Interruptible = spec.Bandage };
                        }
                    }

                    if (channel.Uid != 0)
                    {
                        // Only the bandage is interrupted by movement, damage or changing hands.
                        bool interrupted = false;
                        if (visual.Interruptible)
                        {
                            float walk = SystemAPI.GetComponent<MovementStats>(actor).Walk;
                            float speed = SystemAPI.GetComponent<MoveState>(actor).Speed;
                            bool changed = SystemAPI.HasComponent<PlayerCommand>(actor) &&
                                SystemAPI.GetComponent<PlayerCommand>(actor).ChangeUtility.IsSet;
                            interrupted = busy || changed || hp.ValueRO.Hurt != channel.Hurt || weapon.Weapon != channel.Weapon ||
                                weapon.Set != channel.Set || weapon.Unshielded != channel.Unshielded ||
                                ConsumableRules.IsMovingTooFast(walk > 0f ? speed / walk : 0f);
                        }
                        int slot = InventorySlots.Index(items, channel.Uid);
                        if (interrupted || slot < 0 || items[slot].Item != visual.Item) channel = default;
                        else if (--channel.Remaining <= 0)
                        {
                            var spec = recipes.Book.Value.Lookup(visual.Item);
                            SystemAPI.GetBuffer<UseDebit>(actor).Add(new UseDebit { Uid = channel.Uid });
                            heals.Add(new HealOverTime { Left = spec.Heal, Ticks = math.max(1, spec.Duration) });
                            channel = default;
                        }
                        if (channel.Uid == 0) visual = default;
                    }
                }

                // Each completed drink pays out independently, including while drinking another.
                float amount = 0f;
                for (int i = heals.Length - 1; i >= 0; --i)
                {
                    ref var hot = ref heals.ElementAt(i);
                    float step = hot.Left / hot.Ticks;
                    amount += step;
                    hot.Left -= step;
                    if (--hot.Ticks == 0) heals.RemoveAtSwapBack(i);
                }
                if (amount > 0f)
                    SystemAPI.GetBuffer<DamageEvent>(actor).Add(new DamageEvent { Amount = amount, Tick = now, Healing = true });
            }
        }
    }
}
