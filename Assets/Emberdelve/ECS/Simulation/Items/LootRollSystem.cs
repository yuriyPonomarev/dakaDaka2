using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderFirst = true), UpdateBefore(typeof(ItemIdentitySystem))]
    public partial struct LootRollSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemRecipes>();

        public void OnUpdate(ref SystemState state)
        {
            ref var book = ref SystemAPI.GetSingleton<ItemRecipes>().Book.Value;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (roll, grants, entity) in SystemAPI.Query<RefRO<LootRoll>, DynamicBuffer<LootGrant>>().WithEntityAccess())
            {
                Roll(ref book, roll.ValueRO.Table, roll.ValueRO.Seed, grants);
                ecb.RemoveComponent<LootRoll>(entity);
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }

        public static void Roll(ref ItemBook book, int index, ulong seed, DynamicBuffer<LootGrant> output)
        {
            ref var table = ref book.Tables[index];
            var shape = new LootRoll.Stream(seed, 1);
            var affix = new LootRoll.Stream(seed, 2);
            var tier = new LootRoll.Stream(seed, 4);
            var copies = new NativeArray<int>(table.Entries.Length, Allocator.Temp);
            for (int roll = table.First ? -1 : 0; roll < table.Rolls; ++roll)
            {
                int pick = 0;
                if (roll >= 0)
                {
                    int total = 0;
                    for (int i = 0; i < copies.Length; i++)
                        if (copies[i] < table.Entries[i].Copies) total += table.Entries[i].Weight;
                    if (total == 0) break;
                    int ticket = shape.Next(total + table.Empty);
                    for (; pick < copies.Length; ++pick)
                        if (copies[pick] < table.Entries[pick].Copies && (ticket -= table.Entries[pick].Weight) < 0) break;
                    if (pick == copies.Length) continue;
                }
                copies[pick]++;
                ref var entry = ref table.Entries[pick];
                int left = entry.Min + shape.Next(entry.Max - entry.Min + 1);
                while (left > 0)
                {
                    var grant = new LootGrant { Stack = entry.Stack };
                    grant.Stack.Count = entry.Gear ? 1 : System.Math.Min(left, entry.Stack.Limit);
                    left -= grant.Stack.Count;
                    if (entry.Gear)
                    {
                        if (table.Weight > 0) grant.Stack.Rarity = LootRoll.Rarity(ref table, ref tier);
                        LootRoll.Properties(ref entry.Properties, table.Counts[grant.Stack.Rarity], ref affix, ref grant);
                    }
                    grant.Stack.SearchTicks = book.Search[grant.Stack.Rarity];
                    output.Add(grant);
                }
            }
            copies.Dispose();
        }
    }
}
